"""Package all 68 Queue 4 sword parts (Part 11: 28 blades, Part 12: 20 guards, Part 13: 20 hilts),
merge into smith-v1/manifest.json (game + Asset Composer), run check-sprite-edges.py on all 68,
and build the Queue 4 review sheets (12 mixed standard+unique new swords + full catalog on #808080)."""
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
Q4_ROOT = REPO / "art-reviews" / "smith-v1-q4"
SRC = Q4_ROOT / "sources"
REV = Q4_ROOT / "review"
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
            fg = fg & (cnts[lbls] >= max(50, int(mx * 0.02)))
        else:
            fg = fg & (cnts[lbls] >= 25)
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
    arr = np.asarray(im.convert("RGBA"), dtype="float32")
    r, g, b, a = arr[..., 0], arr[..., 1], arr[..., 2], arr[..., 3]
    fg = a > 40
    luma = 0.299 * r + 0.587 * g + 0.114 * b
    sat = np.maximum(np.maximum(r, g), b) - np.minimum(np.minimum(r, g), b)
    ink = fg & (luma < 52.0)
    keep = (ink | (fg & (sat > 18.0))) if preserve_materials else ink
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


def place_blade_q4(src_path: Path, length_cm: int, target_base_w: int, preserve_mat: bool = False) -> tuple[Image.Image, float, int]:
    raw = unmatte_magenta(Image.open(src_path), keep_largest=True)
    bb = raw.getchannel("A").getbbox()
    crop = raw.crop(bb)
    length_px = length_cm * 8
    sy = length_px / crop.height
    nw = max(36, min(304, round(crop.width * sy)))
    rs = crop.resize((nw, length_px), Image.Resampling.LANCZOS)

    ra = np.asarray(rs.getchannel("A"))
    bot_ws = [int(np.where(r > 25)[0][-1] - np.where(r > 25)[0][0] + 1) for r in ra[max(0, length_px - 35):length_px] if (r > 25).any()]
    cur_bw = int(np.median(bot_ws)) if bot_ws else nw
    sx = max(0.45, min(1.45, target_base_w / max(1, cur_bw)))
    nw2 = max(36, min(304, round(rs.width * sx)))
    rs = rs.resize((nw2, length_px), Image.Resampling.LANCZOS)
    rs, sm = calibrate_steel(rs, target_mean=153.0, preserve_materials=preserve_mat)

    ra = np.asarray(rs.getchannel("A"))
    bot_xs = np.where(ra[max(0, rs.height - 60):rs.height] > 25)[1]
    base_cx = float(bot_xs.mean()) if len(bot_xs) else rs.width / 2.0

    canv = Image.new("RGBA", (320, 1200), (0, 0, 0, 0))
    d = ImageDraw.Draw(canv)
    d.rectangle([150, 1098, 170, 1140], fill=(125, 125, 125, 255))
    d.rectangle([153, 1098, 167, 1140], fill=(155, 155, 155, 255))
    px = max(2, min(318 - rs.width, round(160 - base_cx)))
    canv.alpha_composite(rs, (px, 1106 - rs.height))

    ca = np.asarray(canv.getchannel("A"))
    ws = [int(np.where(ca[y] > 25)[0][-1] - np.where(ca[y] > 25)[0][0] + 1) for y in range(1060, 1096) if (ca[y] > 25).any()]
    return canv, sm, (int(np.median(ws)) if ws else 0)


def place_guard_q4(src_path: Path, name: str) -> tuple[Image.Image, float]:
    raw = unmatte_magenta(Image.open(src_path), keep_largest=True)
    bb = raw.getchannel("A").getbbox()
    crop = raw.crop(bb)
    canv = Image.new("RGBA", (480, 400), (0, 0, 0, 0))

    if name == "guard_swept":
        ca = np.asarray(crop.getchannel("A"))
        top_band = ca[:int(crop.height * 0.25)]
        col_h = (top_band > 25).sum(axis=0)
        hub_cols = np.where(col_h >= col_h.max() * 0.78)[0]
        hub_cx_raw = float(hub_cols.mean()) if len(hub_cols) else crop.width * 0.36
        sy = 224 / crop.height
        sx = min(290 / crop.width, sy * 1.08)
        rs = crop.resize((round(crop.width * sx), round(crop.height * sy)), Image.Resampling.LANCZOS)
        rs, sm = calibrate_steel(rs, target_mean=152.0)
        canv.alpha_composite(rs, (round(240 - hub_cx_raw * sx), 136))
        return canv, sm

    preserve_mat = name in ("guard_crown",)
    if name == "guard_none_collar":
        tw, th = 140, 88
    elif name == "guard_short_block":
        tw, th = 220, 96
    elif name == "guard_cup":
        tw, th = 320, 170
    elif name in ("guard_chain", "guard_bat", "guard_spider"):
        tw, th = 450, 195
    else:
        tw, th = 450, 175

    s = min(tw / crop.width, th / crop.height)
    rs = crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS)
    rs, sm = calibrate_steel(rs, target_mean=152.0, preserve_materials=preserve_mat)

    if name in ("guard_cup", "guard_bat", "guard_chain", "guard_raven"):
        py = 136
    elif name in ("guard_crown", "guard_gear", "guard_crescent_small", "guard_ship", "guard_flame_iron", "guard_hook_down"):
        py = 214 - rs.height
    else:
        py = 176 - rs.height // 2
    py = max(12, min(390 - rs.height, py))
    canv.alpha_composite(rs, (240 - rs.width // 2, py))
    return canv, sm


def place_hilt_q4(src_path: Path, length_cm: int) -> tuple[Image.Image, float, int, int]:
    raw = unmatte_magenta(Image.open(src_path), keep_largest=True)
    bb = raw.getchannel("A").getbbox()
    crop = raw.crop(bb)
    a = np.asarray(crop.getchannel("A"))
    h, w = a.shape
    grip_ws = [int(np.where(a[y] > 25)[0][-1] - np.where(a[y] > 25)[0][0] + 1) for y in range(int(h * 0.12), int(h * 0.50)) if (a[y] > 25).any()]
    raw_gw = float(np.median(grip_ws)) if grip_ws else w * 0.5

    total_px = length_cm * 8
    sx = 38.0 / max(1.0, raw_gw)
    nw = max(54, min(108, round(w * sx)))
    rs = crop.resize((nw, total_px), Image.Resampling.LANCZOS)
    rs, sm = calibrate_steel(rs, target_mean=152.0, preserve_materials=True)

    ra = np.asarray(rs.getchannel("A"))
    top_xs = np.where(ra[:30] > 25)[1]
    cx = float(top_xs.mean()) if len(top_xs) else rs.width / 2.0

    canv = Image.new("RGBA", (240, 560), (0, 0, 0, 0))
    canv.alpha_composite(rs, (round(120 - cx), 40))

    ca = np.asarray(canv.getchannel("A"))
    gw = [int(np.where(ca[y] > 25)[0][-1] - np.where(ca[y] > 25)[0][0] + 1) for y in range(55, min(140, 40 + total_px - 45)) if (ca[y] > 25).any()]
    pw = [int(np.where(ca[y] > 25)[0][-1] - np.where(ca[y] > 25)[0][0] + 1) for y in range(40 + total_px - 70, 40 + total_px + 2) if (ca[y] > 25).any()]
    return canv, sm, (int(np.median(gw)) if gw else 0), (max(pw) if pw else 0)


def assemble_sword(blade: Image.Image, guard: Image.Image, hilt: Image.Image) -> Image.Image:
    W, H = 880, 1620
    gx, gy = 200, 1100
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
            id=name, file=p.name, category=category,
            imageWidth=im.width, imageHeight=im.height, joint=joint,
            sha256=sha256_file(p), **extra,
        )

    blade_specs = [
        # 14 standard
        ("blade_spatha",       75, 76, "standard", False), ("blade_viking",      78, 82, "standard", False),
        ("blade_bastard",      95, 78, "standard", False), ("blade_rapier",      95, 48, "standard", False),
        ("blade_smallsword",   75, 50, "standard", False), ("blade_katana",      72, 58, "standard", False),
        ("blade_tachi",        85, 58, "standard", False), ("blade_scimitar",    72, 62, "standard", False),
        ("blade_shotel",       70, 62, "standard", False), ("blade_khopesh",     60, 60, "standard", False),
        ("blade_kopis",        60, 68, "standard", False), ("blade_machete",     50, 74, "standard", False),
        ("blade_kris",         35, 68, "standard", False), ("blade_great_curved",110,76, "standard", False),
        # 14 unique
        ("blade_feather",      80, 74, "unique",   False), ("blade_thorn",       75, 74, "unique",   False),
        ("blade_wave_sea",     78, 72, "unique",   False), ("blade_spine",       85, 76, "unique",   False),
        ("blade_key",          80, 72, "unique",   False), ("blade_comb",        70, 74, "unique",   False),
        ("blade_tower",        70, 82, "unique",   False), ("blade_moth",        75, 74, "unique",   False),
        ("blade_chain",        90, 74, "unique",   False), ("blade_hook",        80, 72, "unique",   False),
        ("blade_twin",         75, 76, "unique",   False), ("blade_executioner", 85, 84, "unique",   False),
        ("blade_great_wing",  120, 80, "unique",   False), ("blade_great_tooth",115, 82, "unique",   True),
    ]
    for nm, lcm, tbw, tier, pmat in blade_specs:
        im, sm, fbw = place_blade_q4(SRC / f"{nm}.png", lcm, tbw, preserve_mat=pmat)
        save_asset(nm, im, [160, 1100], "blade", tangBottomY=1140, pixelsPerCm=8, lengthCm=lcm, tier=tier)
        print(f"[BLADE] {nm:20s} {lcm:3d}cm | base_w={fbw:2d}px | steel={sm:.1f}")

    guard_specs = [
        ("guard_none_collar", "standard"), ("guard_short_block", "standard"), ("guard_square_plate", "standard"),
        ("guard_cup", "standard"), ("guard_swept", "standard"), ("guard_hook_down", "standard"),
        ("guard_crescent_small", "standard"), ("guard_langet", "standard"),
        ("guard_eagle", "unique"), ("guard_hands", "unique"), ("guard_bat", "unique"), ("guard_crown", "unique"),
        ("guard_thorns", "unique"), ("guard_raven", "unique"), ("guard_ship", "unique"), ("guard_eye", "unique"),
        ("guard_gear", "unique"), ("guard_spider", "unique"), ("guard_chain", "unique"), ("guard_flame_iron", "unique"),
    ]
    for nm, tier in guard_specs:
        im, sm = place_guard_q4(SRC / f"{nm}.png", nm)
        save_asset(nm, im, dict(blade=[240, 160], hilt=[240, 200]), "guard", pixelsPerCm=8, tier=tier)
        print(f"[GUARD] {nm:20s} | steel={sm:.1f}")

    hilt_specs = [
        ("hilt_antler", 22, "standard"), ("hilt_fishskin", 22, "standard"), ("hilt_strap", 22, "standard"),
        ("hilt_ringpommel", 22, "standard"), ("hilt_wheel", 22, "standard"), ("hilt_mushroom", 22, "standard"),
        ("hilt_rapier", 22, "standard"), ("hilt_great_cord", 38, "standard"),
        ("hilt_bear", 22, "unique"), ("hilt_eagle_claw", 22, "unique"), ("hilt_mermaid", 22, "unique"),
        ("hilt_skull_small", 22, "unique"), ("hilt_key_ring", 22, "unique"), ("hilt_bell", 22, "unique"),
        ("hilt_owl", 22, "unique"), ("hilt_tentacle", 22, "unique"), ("hilt_rope_gold", 22, "unique"),
        ("hilt_frost", 22, "unique"), ("hilt_great_bone", 38, "unique"), ("hilt_great_tree", 38, "unique"),
    ]
    for nm, lcm, tier in hilt_specs:
        im, sm, gw, pw = place_hilt_q4(SRC / f"{nm}.png", lcm)
        save_asset(nm, im, [120, 40], "hilt", pixelsPerCm=8, lengthCm=lcm, tier=tier)
        print(f"[HILT ] {nm:20s} {lcm:2d}cm | grip={gw:2d}px | pommel={pw:2d}px | steel={sm:.1f}")

    manifest["name"] = "THE END · Кузня (проба + очереди 1–4)"
    manifest["status"] = "q4-for-author-review"
    manifest["assets"] = list(by_id.values())
    payload = (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    man_path.write_bytes(payload)
    (OUT_COMP / "manifest.json").write_bytes(payload)

    r = subprocess.run([sys.executable, str(CHECK_EDGES), *edge_files], capture_output=True, text=True)
    print("check-sprite-edges RC:", r.returncode)
    print(r.stdout)

    # =========================================================================
    # REVIEW SHEET 1: 12 NEW MIXED SWORDS (standard + unique mixed!) ON #808080
    # =========================================================================
    mixed_12 = [
        ("blade_viking",       "guard_ship",          "hilt_strap"),
        ("blade_rapier",       "guard_cup",           "hilt_rapier"),
        ("blade_katana",       "guard_none_collar",   "hilt_fishskin"),
        ("blade_scimitar",     "guard_crescent_small","hilt_rope_gold"),
        ("blade_khopesh",      "guard_eye",           "hilt_antler"),
        ("blade_feather",      "guard_eagle",         "hilt_owl"),
        ("blade_thorn",        "guard_thorns",        "hilt_great_tree"),
        ("blade_wave_sea",     "guard_hands",         "hilt_mermaid"),
        ("blade_key",          "guard_gear",          "hilt_key_ring"),
        ("blade_executioner",  "guard_crown",         "hilt_wheel"),
        ("blade_twin",         "guard_bat",           "hilt_skull_small"),
        ("blade_great_tooth",  "guard_flame_iron",    "hilt_great_bone"),
    ]
    font = load_font(13)
    tfont = load_font(22)
    cw, ch = 280, 440
    sh = Image.new("RGBA", (cw * 6 + 40, ch * 2 + 74), (128, 128, 128, 255))
    d = ImageDraw.Draw(sh)
    d.rectangle([0, 0, sh.width, 54], fill=(38, 36, 34, 255))
    d.text((20, 14), "THE END · Кузня · Очередь 4 (лист 1): 12 новых мечей (части 11–13, стандартные вперемешку с уникальными) на #808080", font=tfont, fill=(244, 240, 232, 255))
    for i, (bn, gn, hn) in enumerate(mixed_12):
        r_i, c_i = i // 6, i % 6
        sw = assemble_sword(
            Image.open(OUT / f"{bn}.png").convert("RGBA"),
            Image.open(OUT / f"{gn}.png").convert("RGBA"),
            Image.open(OUT / f"{hn}.png").convert("RGBA"),
        )
        sw_c = sw.crop(sw.getchannel("A").getbbox())
        sw_c.thumbnail((cw - 24, ch - 52), Image.Resampling.LANCZOS)
        x = 20 + c_i * cw + (cw - sw_c.width) // 2
        y = 64 + r_i * ch + (ch - 42 - sw_c.height) // 2
        sh.alpha_composite(sw_c, (x, y))
        lbl = f"{bn.replace('blade_','')}+{gn.replace('guard_','')}+{hn.replace('hilt_','')}"
        d.text((20 + c_i * cw + 8, 64 + r_i * ch + ch - 30), lbl[:36], font=font, fill=(18, 18, 22, 255))
    sh.convert("RGB").save(REV / "q4_12_mixed_swords.jpg", quality=92)

    # =========================================================================
    # REVIEW SHEET 2: FULL CATALOG OF ALL 68 NEW PARTS ON #808080
    # =========================================================================
    sh2 = Image.new("RGBA", (2200, 1480), (128, 128, 128, 255))
    d2 = ImageDraw.Draw(sh2)
    d2.rectangle([0, 0, 2200, 52], fill=(38, 36, 34, 255))
    d2.text((20, 13), "THE END · Кузня · Очередь 4 (лист 2): полный каталог всех 68 новых деталей (28 клинков, 20 гард, 20 рукоятей) на #808080", font=tfont, fill=(244, 240, 232, 255))
    # 28 blades in 2 rows x 14
    for i, (bn, *_) in enumerate(blade_specs):
        r_i, c_i = i // 14, i % 14
        im = Image.open(OUT / f"{bn}.png").convert("RGBA")
        c = im.crop(im.getchannel("A").getbbox())
        c.thumbnail((135, 210), Image.Resampling.LANCZOS)
        sh2.alpha_composite(c, (22 + c_i * 154 + (140 - c.width) // 2, 64 + r_i * 245 + (215 - c.height) // 2))
        d2.text((22 + c_i * 154 + 4, 64 + r_i * 245 + 218), bn.replace("blade_", "")[:16], font=load_font(11), fill=(20, 20, 24, 255))
    # 20 guards in 2 rows x 10
    for i, (gn, _) in enumerate(guard_specs):
        r_i, c_i = i // 10, i % 10
        im = Image.open(OUT / f"{gn}.png").convert("RGBA")
        c = im.crop(im.getchannel("A").getbbox())
        c.thumbnail((190, 145), Image.Resampling.LANCZOS)
        sh2.alpha_composite(c, (22 + c_i * 215 + (200 - c.width) // 2, 570 + r_i * 195 + (155 - c.height) // 2))
        d2.text((22 + c_i * 215 + 10, 570 + r_i * 195 + 162), gn.replace("guard_", "")[:18], font=load_font(12), fill=(20, 20, 24, 255))
    # 20 hilts in 2 rows x 10
    for i, (hn, *_) in enumerate(hilt_specs):
        r_i, c_i = i // 10, i % 10
        im = Image.open(OUT / f"{hn}.png").convert("RGBA")
        c = im.crop(im.getchannel("A").getbbox())
        c.thumbnail((140, 195), Image.Resampling.LANCZOS)
        sh2.alpha_composite(c, (22 + c_i * 215 + (200 - c.width) // 2, 980 + r_i * 240 + (200 - c.height) // 2))
        d2.text((22 + c_i * 215 + 10, 980 + r_i * 240 + 206), hn.replace("hilt_", "")[:18], font=load_font(12), fill=(20, 20, 24, 255))
    sh2.convert("RGB").save(REV / "q4_all_68_parts_catalog.jpg", quality=90)
    print("Saved Queue 4 review sheets to", REV)


if __name__ == "__main__":
    main()
