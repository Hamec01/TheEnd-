"""Package all 47 new Queue 2 standard sword parts (15 blades + 16 guards + 16 hilts),
merge into smith-v1/manifest.json (game + Asset Composer), run check-sprite-edges.py on all 47,
and build the Queue 2 review sheets (all 18 standard blades x 3 different guards & hilts = 54 swords on #808080)."""
from __future__ import annotations

import hashlib
import json
import subprocess
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage as ndi

REPO = Path(r"C:\theend\engine")
Q2_ROOT = REPO / "art-reviews" / "smith-v1-q2"
SRC = Q2_ROOT / "sources"
REV = Q2_ROOT / "review"
OUT = REPO / "assets" / "smith-v1"
OUT_COMP = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\smith-v1")
CHECK_EDGES = REPO / "scripts" / "check-sprite-edges.py"


def sha256_file(p: Path) -> str:
    return hashlib.sha256(p.read_bytes()).hexdigest()


def load_font(size: int = 16):
    for p in (r"C:\Windows\Fonts\segoeui.ttf", r"C:\Windows\Fonts\arial.ttf"):
        if Path(p).exists():
            return ImageFont.truetype(p, size)
    return ImageFont.load_default()


def unmatte_magenta(im: Image.Image, keep_largest: bool = True) -> Image.Image:
    rgb = np.asarray(im.convert("RGB"), dtype="float32")
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    luma = 0.299 * r + 0.587 * g + 0.114 * b
    sat = np.maximum(np.maximum(r, g), b) - np.minimum(np.minimum(r, g), b)
    mag = np.minimum(r, b) - g
    bg = (mag > 44.0) & (r > 115.0) & (b > 115.0)

    is_w = (luma > 228.0) & (sat < 20.0)
    if is_w.any():
        seeds = bg.copy()
        seeds[0, :] = seeds[-1, :] = seeds[:, 0] = seeds[:, -1] = True
        w_lbl, _ = ndi.label(is_w)
        touching = set(np.unique(w_lbl[ndi.binary_dilation(seeds, iterations=3) & is_w])) - {0}
        if touching:
            w_cnts = np.bincount(w_lbl.ravel())
            bg_ids = [i for i in touching if w_cnts[i] >= int(rgb.shape[0] * rgb.shape[1] * 0.02)]
            if bg_ids:
                bg = bg | np.isin(w_lbl, bg_ids)

    fg = ~bg
    fringe = fg & ndi.binary_dilation(bg, iterations=2) & ((mag > 14.0) | ((luma > 205.0) & (sat < 22.0)))
    fg = fg & ~fringe

    lbls, n = ndi.label(fg)
    if n > 0:
        cnts = np.bincount(lbls.ravel())
        if keep_largest and n > 1:
            mx = int(cnts[1:].max())
            fg = fg & (cnts[lbls] >= max(60, int(mx * 0.03)))
        else:
            fg = fg & (cnts[lbls] >= 30)
    bg = ~fg

    dist = ndi.distance_transform_edt(fg)
    alpha = np.clip(dist / 1.5, 0.0, 1.0)
    alpha[bg] = 0.0

    clean = rgb.copy()
    rim = fg & (dist <= 3.5)
    if rim.any():
        spill = np.maximum(0.0, np.minimum(clean[..., 0], clean[..., 2]) - clean[..., 1])
        ms = rim & (spill > 4.0)
        clean[ms, 0] = np.minimum(clean[ms, 0], clean[ms, 1] + 4.0)
        clean[ms, 2] = np.minimum(clean[ms, 2], clean[ms, 1] + 4.0)

    a_u8 = (alpha * 255.0).round().clip(0, 255).astype("uint8")
    a_u8[a_u8 < 16] = 0
    clear = a_u8 == 0
    if clear.any() and (~clear).any():
        iy, ix = ndi.distance_transform_edt(a_u8 < 128, return_distances=False, return_indices=True)
        clean[clear] = clean[iy[clear], ix[clear]]
    return Image.fromarray(np.dstack((clean.clip(0, 255).round().astype("uint8"), a_u8)), mode="RGBA")


def calibrate_steel(im: Image.Image, target_mean: float = 152.0, preserve_materials: bool = False) -> tuple[Image.Image, float]:
    """Neutralize grey forged steel to mean ~152/255 (140..165), peak <= 238, dark ink outline intact.
    When preserve_materials=True (for hilts), keeps colored leather/wood/cord/bone/copper pixels untouched."""
    arr = np.asarray(im.convert("RGBA"), dtype="float32")
    r, g, b, a = arr[..., 0], arr[..., 1], arr[..., 2], arr[..., 3]
    fg = a > 40
    luma = 0.299 * r + 0.587 * g + 0.114 * b
    sat = np.maximum(np.maximum(r, g), b) - np.minimum(np.minimum(r, g), b)
    ink = fg & (luma < 52.0)

    if preserve_materials:
        # Preserve any non-grey material (leather, wood, cord, bone, red/blue/green wrap, copper ring)
        keep = ink | (fg & (sat > 18.0))
    else:
        keep = ink

    steel = fg & ~keep
    if steel.any():
        cur_mean = float(luma[steel].mean())
        gain = np.clip(target_mean / max(1.0, cur_mean), 0.85, 1.85)
        nl = luma[steel] * gain
        nl = np.where(nl > 215.0, 215.0 + (nl - 215.0) * 0.35, nl)
        nl = np.clip(nl, 52.0, 238.0)
        arr[steel, 0] = nl
        arr[steel, 1] = nl
        arr[steel, 2] = nl
        final_mean = float(nl.mean())
    else:
        final_mean = 0.0

    clear = a < 16
    if clear.any() and (~clear).any():
        iy, ix = ndi.distance_transform_edt(a < 128, return_distances=False, return_indices=True)
        arr[clear, :3] = arr[iy[clear], ix[clear], :3]
        arr[clear, 3] = 0
    return Image.fromarray(arr.clip(0, 255).round().astype("uint8"), mode="RGBA"), final_mean


def place_blade_q2(src_path: Path, length_cm: int, target_base_w: int, max_w: int = 120) -> tuple[Image.Image, float, int]:
    """Place Q2 wider chibi blade on 320x1200, joint [160, 1100], 20px tang to 1140, base <= 84px, widest 80..120px."""
    raw = unmatte_magenta(Image.open(src_path), keep_largest=True)
    bb = raw.getchannel("A").getbbox()
    crop = raw.crop(bb)
    a = np.asarray(crop.getchannel("A"))
    h, w = a.shape
    row_w = np.array([(np.where(a[y] > 25)[0][-1] - np.where(a[y] > 25)[0][0] + 1) if (a[y] > 25).any() else 0 for y in range(h)])

    # Trim any narrow tang stub if present at bottom
    ref_w = float(np.percentile(row_w[int(h * 0.45):int(h * 0.85)], 85))
    shoulder_y = h - 1
    for y in range(h - 1, int(h * 0.55), -1):
        if row_w[y] >= ref_w * 0.55:
            shoulder_y = y
            break
    crop = crop.crop((0, 0, w, shoulder_y + 1))

    length_px = length_cm * 8
    sy = length_px / crop.height
    nw = max(36, round(crop.width * sy))
    rs = crop.resize((nw, length_px), Image.Resampling.LANCZOS)

    # Measure bottom-30px width & widest width; adjust X-scale cleanly to hit chunky chibi width
    ra = np.asarray(rs.getchannel("A"))
    bot_ws = [int(np.where(r > 25)[0][-1] - np.where(r > 25)[0][0] + 1) for r in ra[max(0, length_px - 30):length_px] if (r > 25).any()]
    cur_bw = int(np.median(bot_ws)) if bot_ws else nw
    sx = target_base_w / max(1, cur_bw)
    # Allow taller blades (broad, great_plain, great_heavy, estoc) to narrow cleanly to target base width without overflowing guards!
    sx = max(0.42, min(1.55, sx))
    nw2 = max(36, min(280, round(rs.width * sx)))
    rs = rs.resize((nw2, length_px), Image.Resampling.LANCZOS)
    rs, sm = calibrate_steel(rs, target_mean=153.0, preserve_materials=False)

    ra = np.asarray(rs.getchannel("A"))
    bot_xs = np.where(ra[max(0, rs.height - 60):rs.height] > 25)[1]
    base_cx = float(bot_xs.mean()) if len(bot_xs) else rs.width / 2.0

    canv = Image.new("RGBA", (320, 1200), (0, 0, 0, 0))
    d = ImageDraw.Draw(canv)
    d.rectangle([150, 1098, 170, 1140], fill=(125, 125, 125, 255))
    d.rectangle([153, 1098, 167, 1140], fill=(155, 155, 155, 255))
    canv.alpha_composite(rs, (round(160 - base_cx), 1106 - rs.height))

    ca = np.asarray(canv.getchannel("A"))
    ws = [int(np.where(ca[y] > 25)[0][-1] - np.where(ca[y] > 25)[0][0] + 1) for y in range(1060, 1096) if (ca[y] > 25).any()]
    return canv, sm, (int(np.median(ws)) if ws else 0)


def place_guard_q2(src_path: Path, name: str) -> tuple[Image.Image, float]:
    """Place Q2 standard guard on 480x400: blade (240,160), hilt (240,200), ZERO pasted grey rectangles."""
    raw = unmatte_magenta(Image.open(src_path), keep_largest=True)
    bb = raw.getchannel("A").getbbox()
    crop = raw.crop(bb)
    canv = Image.new("RGBA", (480, 400), (0, 0, 0, 0))

    if name == "guard_basket_simple":
        ca = np.asarray(crop.getchannel("A"))
        top_band = ca[:int(crop.height * 0.25)]
        col_h = (top_band > 25).sum(axis=0)
        hub_cols = np.where(col_h >= col_h.max() * 0.78)[0]
        hub_cx_raw = float(hub_cols.mean()) if len(hub_cols) else crop.width * 0.38
        sy = 226 / crop.height
        sx = min(290 / crop.width, sy * 1.08)
        rs = crop.resize((round(crop.width * sx), round(crop.height * sy)), Image.Resampling.LANCZOS)
        rs, sm = calibrate_steel(rs, target_mean=152.0)
        canv.alpha_composite(rs, (round(240 - hub_cx_raw * sx), 136))
        return canv, sm

    # Choose clean target width/height by guard category so each guard's own hub sits squarely on y=140..212
    if name in ("guard_great_cross", "guard_great_ring"):
        tw, th = 456, 140
    elif name in ("guard_oval_small", "guard_disc"):
        tw, th = 220, 96
    elif name in ("guard_down", "guard_up", "guard_s_curve", "guard_shell", "guard_boat", "guard_ring"):
        tw, th = 410, 155
    else:
        tw, th = 410, 106

    s = min(tw / crop.width, th / crop.height)
    rs = crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS)
    rs, sm = calibrate_steel(rs, target_mean=152.0)

    # Align hub vertically around y=176 (for downturned guards, align top of hub near y=136 so arms droop cleanly without blocking grip!)
    if name == "guard_down":
        py = 136
    elif name in ("guard_up", "guard_shell", "guard_boat", "guard_ring"):
        py = 214 - rs.height
    else:
        py = 176 - rs.height // 2
    canv.alpha_composite(rs, (240 - rs.width // 2, py))

    # Keep bottom dark ink contour intact (only clear genuine long overhangs below y=224!)
    if name not in ("guard_ring",):
        ca2 = np.asarray(canv).copy()
        ca2[224:, 196:284, 3] = 0
        canv = Image.fromarray(ca2, mode="RGBA")
    return canv, sm


def place_hilt_q2(src_path: Path, length_cm: int) -> tuple[Image.Image, float, int, int]:
    """Place Q2 standard hilt on 240x560, top at (120, 40). Exact cm lengths: 1H=22cm(176), knife=17cm(136), 2H=38cm(304)."""
    raw = unmatte_magenta(Image.open(src_path), keep_largest=True)
    bb = raw.getchannel("A").getbbox()
    crop = raw.crop(bb)
    a = np.asarray(crop.getchannel("A"))
    h, w = a.shape
    grip_ws = [int(np.where(a[y] > 25)[0][-1] - np.where(a[y] > 25)[0][0] + 1) for y in range(int(h * 0.12), int(h * 0.55)) if (a[y] > 25).any()]
    raw_gw = float(np.median(grip_ws)) if grip_ws else w * 0.5

    total_px = length_cm * 8
    target_gw = 36.0 if length_cm == 17 else 38.0
    sx = target_gw / max(1.0, raw_gw)
    nw = max(48, min(84, round(w * sx)))
    rs = crop.resize((nw, total_px), Image.Resampling.LANCZOS)
    rs, sm = calibrate_steel(rs, target_mean=152.0, preserve_materials=True)

    ra = np.asarray(rs.getchannel("A"))
    top_xs = np.where(ra[:30] > 25)[1]
    cx = float(top_xs.mean()) if len(top_xs) else rs.width / 2.0

    canv = Image.new("RGBA", (240, 560), (0, 0, 0, 0))
    canv.alpha_composite(rs, (round(120 - cx), 40))

    ca = np.asarray(canv.getchannel("A"))
    gw = [int(np.where(ca[y] > 25)[0][-1] - np.where(ca[y] > 25)[0][0] + 1) for y in range(55, min(140, 40 + total_px - 40)) if (ca[y] > 25).any()]
    pw = [int(np.where(ca[y] > 25)[0][-1] - np.where(ca[y] > 25)[0][0] + 1) for y in range(40 + total_px - 65, 40 + total_px + 2) if (ca[y] > 25).any()]
    return canv, sm, (int(np.median(gw)) if gw else 0), (max(pw) if pw else 0)


def assemble_sword(blade: Image.Image, guard: Image.Image, hilt: Image.Image) -> Image.Image:
    W, H = 880, 1600
    gx, gy = 200, 1080
    canv = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    canv.alpha_composite(hilt, (gx + 240 - 120, gy + 200 - 40))
    canv.alpha_composite(blade, (gx + 240 - 160, gy + 160 - 1100))
    canv.alpha_composite(guard, (gx, gy))
    return canv


def main() -> None:
    REV.mkdir(parents=True, exist_ok=True)
    man_path = OUT / "manifest.json"
    manifest = json.loads(man_path.read_text("utf-8"))
    by_id = {rec["id"]: rec for rec in manifest["assets"]}
    edge_files = []

    def save_asset(name: str, im: Image.Image, joint: list[int] | dict, category: str, **extra):
        p = OUT / f"{name}.png"
        im.save(p, optimize=True)
        (OUT_COMP / p.name).write_bytes(p.read_bytes())
        edge_files.append(str(p))
        by_id[name] = dict(
            id=name,
            file=p.name,
            category=category,
            imageWidth=im.width,
            imageHeight=im.height,
            joint=joint,
            sha256=sha256_file(p),
            **extra,
        )

    # --- 15 NEW STANDARD BLADES ---
    blade_specs = [
        ("blade_short_plain",   45, 76),
        ("blade_long",          90, 78),
        ("blade_gladius",       50, 74),
        ("blade_broad",         75, 82),
        ("blade_narrow_thrust", 85, 58),
        ("blade_cutlass",       60, 78),
        ("blade_backsword",     80, 78),
        ("blade_messer",        65, 80),
        ("blade_dagger",        28, 66),
        ("blade_knife",         22, 56),
        ("blade_seax",          40, 72),
        ("blade_yatagan",       65, 72),
        ("blade_great_plain",  115, 84),
        ("blade_great_heavy",  105, 92),
        ("blade_estoc",        120, 62),
    ]
    for nm, lcm, tbw in blade_specs:
        im, sm, fbw = place_blade_q2(SRC / f"{nm}.png", lcm, tbw)
        save_asset(nm, im, [160, 1100], "blade", tangBottomY=1140, pixelsPerCm=8, lengthCm=lcm, tier="standard")
        print(f"[BLADE] {nm:20s} {lcm:3d}cm | base_w={fbw:2d}px | steel={sm:.1f}")

    # --- 16 NEW STANDARD GUARDS ---
    guard_names = [
        "guard_bar_round", "guard_bar_flare", "guard_down", "guard_up",
        "guard_s_curve", "guard_disc", "guard_oval_small", "guard_ring",
        "guard_basket_simple", "guard_shell", "guard_boat", "guard_peasant",
        "guard_rivet", "guard_twist", "guard_great_cross", "guard_great_ring",
    ]
    for nm in guard_names:
        im, sm = place_guard_q2(SRC / f"{nm}.png", nm)
        save_asset(nm, im, dict(blade=[240, 160], hilt=[240, 200]), "guard", pixelsPerCm=8, tier="standard")
        print(f"[GUARD] {nm:20s} | steel={sm:.1f}")

    # --- 16 NEW STANDARD HILTS ---
    hilt_specs = [
        ("hilt_leather_black", 22), ("hilt_leather_red",   22), ("hilt_leather_blue",  22), ("hilt_leather_green", 22),
        ("hilt_cord",          22), ("hilt_wood_oak",      22), ("hilt_wood_walnut",   22), ("hilt_wood_ash",      22),
        ("hilt_wire",          22), ("hilt_bone_plain",    22), ("hilt_knife",         17), ("hilt_knife_leather", 17),
        ("hilt_great_leather", 38), ("hilt_great_red",     38), ("hilt_great_wood",    38), ("hilt_rag",           22),
    ]
    for nm, lcm in hilt_specs:
        im, sm, gw, pw = place_hilt_q2(SRC / f"{nm}.png", lcm)
        save_asset(nm, im, [120, 40], "hilt", pixelsPerCm=8, lengthCm=lcm, tier="standard")
        print(f"[HILT ] {nm:20s} {lcm:2d}cm | grip={gw:2d}px | pommel={pw:2d}px | steel={sm:.1f}")

    # Save updated manifest.json
    manifest["name"] = "THE END · Кузня (проба + очередь 1 + очередь 2)"
    manifest["status"] = "q2-for-author-review"
    manifest["assets"] = list(by_id.values())
    payload = (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    man_path.write_bytes(payload)
    (OUT_COMP / "manifest.json").write_bytes(payload)

    # Edge check all 47 new PNGs!
    r = subprocess.run([sys.executable, str(CHECK_EDGES), *edge_files], capture_output=True, text=True)
    print("check-sprite-edges RC:", r.returncode)
    print(r.stdout)

    # =========================================================================
    # REVIEW SHEET 1: ALL 18 STANDARD BLADES x 3 DIFFERENT GUARDS & HILTS (54 SWORDS ON #808080)
    # =========================================================================
    all_18_blades = [
        "blade_short_plain", "blade_arming", "blade_long", "blade_gladius", "blade_broad", "blade_narrow_thrust",
        "blade_sabre", "blade_falchion", "blade_cutlass", "blade_backsword", "blade_messer", "blade_dagger",
        "blade_knife", "blade_seax", "blade_yatagan", "blade_great_plain", "blade_great_heavy", "blade_estoc",
    ]
    all_18_guards = [
        "guard_bar", "guard_bar_round", "guard_bar_flare", "guard_down", "guard_up", "guard_s_curve",
        "guard_disc", "guard_oval_small", "guard_ring", "guard_sabre_bow", "guard_basket_simple", "guard_shell",
        "guard_boat", "guard_peasant", "guard_rivet", "guard_twist", "guard_great_cross", "guard_great_ring",
    ]
    all_18_hilts = [
        "hilt_leather_brown", "hilt_leather_black", "hilt_leather_red", "hilt_leather_blue", "hilt_leather_green", "hilt_cord",
        "hilt_wood_oak", "hilt_wood_walnut", "hilt_wood_ash", "hilt_wire", "hilt_bone_plain", "hilt_sabre_bent",
        "hilt_knife", "hilt_knife_leather", "hilt_great_leather", "hilt_great_red", "hilt_great_wood", "hilt_rag",
    ]
    img_cache = {nm: Image.open(OUT / f"{nm}.png").convert("RGBA") for nm in all_18_blades + all_18_guards + all_18_hilts}

    # Layout: 6 rows x 9 columns = 54 swords (each blade gets 3 consecutive columns with 3 different guards & hilts!)
    font = load_font(12)
    tfont = load_font(22)
    cw, ch = 220, 380
    sh = Image.new("RGBA", (cw * 9 + 40, ch * 6 + 74), (128, 128, 128, 255))
    d = ImageDraw.Draw(sh)
    d.rectangle([0, 0, sh.width, 54], fill=(38, 36, 34, 255))
    d.text((20, 14), "THE END · Кузня · Очередь 2 (стандартные мечи): все 18 клинков × по 3 разных гарды и рукояти (54 меча на #808080)", font=tfont, fill=(244, 240, 232, 255))

    for b_idx, bn in enumerate(all_18_blades):
        row = b_idx // 3
        blk = b_idx % 3
        # Match knife/great blades to appropriate hilts/guards in slot 0, then mix!
        for k in range(3):
            col = blk * 3 + k
            gn = all_18_guards[(b_idx + k * 5) % 18]
            hn = all_18_hilts[(b_idx + k * 7) % 18]
            if bn in ("blade_dagger", "blade_knife") and k == 0:
                gn, hn = "guard_oval_small", ("hilt_knife" if bn == "blade_knife" else "hilt_knife_leather")
            elif bn in ("blade_great_plain", "blade_great_heavy", "blade_estoc") and k == 0:
                gn = "guard_great_cross" if bn != "blade_estoc" else "guard_great_ring"
                hn = ["hilt_great_leather", "hilt_great_red", "hilt_great_wood"][b_idx - 15]
            sw = assemble_sword(img_cache[bn], img_cache[gn], img_cache[hn])
            bb = sw.getchannel("A").getbbox()
            sw_c = sw.crop(bb)
            sw_c.thumbnail((cw - 18, ch - 46), Image.Resampling.LANCZOS)
            x = 20 + col * cw + (cw - sw_c.width) // 2
            y = 62 + row * ch + (ch - 38 - sw_c.height) // 2
            sh.alpha_composite(sw_c, (x, y))
            lbl = f"{bn.replace('blade_','')}+{gn.replace('guard_','')[:9]}+{hn.replace('hilt_','')[:9]}"
            d.text((20 + col * cw + 6, 62 + row * ch + ch - 26), lbl[:30], font=font, fill=(20, 20, 24, 255))
        # Subtle divider between each 3-sword blade group
        if blk < 2:
            gx_line = 20 + (blk + 1) * 3 * cw - 2
            d.line([(gx_line, 62 + row * ch), (gx_line, 62 + (row + 1) * ch - 8)], fill=(96, 96, 96, 255), width=2)
    sh.convert("RGB").save(REV / "q2_standard_swords.jpg", quality=90)

    # =========================================================================
    # REVIEW SHEET 2: CATALOG OF ALL 16 NEW GUARDS & 16 NEW HILTS ON #808080
    # =========================================================================
    sh2 = Image.new("RGBA", (1840, 1040), (128, 128, 128, 255))
    d2 = ImageDraw.Draw(sh2)
    d2.rectangle([0, 0, 1840, 54], fill=(38, 36, 34, 255))
    d2.text((20, 14), "THE END · Кузня · Очередь 2 (лист 2): 16 новых стандартных гард и 16 новых стандартных рукоятей на #808080", font=tfont, fill=(244, 240, 232, 255))
    for i, gn in enumerate(guard_names):
        r_i, c_i = i // 8, i % 8
        c = img_cache[gn].crop(img_cache[gn].getchannel("A").getbbox())
        c.thumbnail((200, 165), Image.Resampling.LANCZOS)
        x = 24 + c_i * 224 + (200 - c.width) // 2
        y = 70 + r_i * 215 + (170 - c.height) // 2
        sh2.alpha_composite(c, (x, y))
        d2.text((28 + c_i * 224, 70 + r_i * 215 + 178), gn, font=load_font(13), fill=(20, 20, 24, 255))
    for i, (hn, _) in enumerate(hilt_specs):
        r_i, c_i = i // 8, i % 8
        c = img_cache[hn].crop(img_cache[hn].getchannel("A").getbbox())
        c.thumbnail((150, 200), Image.Resampling.LANCZOS)
        x = 24 + c_i * 224 + (200 - c.width) // 2
        y = 520 + r_i * 250 + (205 - c.height) // 2
        sh2.alpha_composite(c, (x, y))
        d2.text((28 + c_i * 224, 520 + r_i * 250 + 214), hn, font=load_font(13), fill=(20, 20, 24, 255))
    sh2.convert("RGB").save(REV / "q2_parts_catalog.jpg", quality=92)
    print("Saved Queue 2 review sheets to", REV)


if __name__ == "__main__":
    main()
