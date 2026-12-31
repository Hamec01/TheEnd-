"""Package all 17 Section 14 (smith-v1) probe assets (incl. blade_falchion), verify all specs & edges, and build the 3 review sheets."""
from __future__ import annotations

import hashlib
import json
import subprocess
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageOps
from scipy import ndimage as ndi

REPO = Path(r"C:\theend\engine")
ROOT = REPO / "art-reviews" / "smith-v1-probe"
SRC = ROOT / "sources"
REV = ROOT / "review"
OUT = REPO / "assets" / "smith-v1"
OUT_COMP = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\smith-v1")
CHECK_EDGES = REPO / "scripts" / "check-sprite-edges.py"
CHIBI_PATH = REPO / "art-reviews" / "telfaren-redrock-prototype" / "native" / "chibi" / "redrock-chibi-scale.png"
FLOOR_STONE = REPO / "assets" / "interiors-v1" / "floor_stone.png"
HAND_GRIP_R = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-hands-v1\grip_leather_right.png")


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
            min_bg_px = int(rgb.shape[0] * rgb.shape[1] * 0.02)
            bg_ids = [i for i in touching if w_cnts[i] >= min_bg_px]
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


def add_dark_outline(im: Image.Image, radius: int = 3, color=(28, 22, 18)) -> Image.Image:
    """Add crisp dark charcoal-brown outer ink outline matching swords_fantasy/armor_fantasy."""
    arr = np.asarray(im.convert("RGBA"))
    a = arr[..., 3]
    fg = a > 128
    if not fg.any():
        return im
    # Dilate alpha mask by radius
    y, x = np.ogrid[-radius:radius + 1, -radius:radius + 1]
    struct = (x * x + y * y) <= (radius * radius + 0.5)
    dil = ndi.binary_dilation(fg, structure=struct)
    ring = dil & ~fg
    out = arr.copy()
    out[ring, 0] = color[0]
    out[ring, 1] = color[1]
    out[ring, 2] = color[2]
    out[ring, 3] = 255
    # Smooth outer edge 1px anti-aliasing
    dist = ndi.distance_transform_edt(dil)
    aa = (dist > 0) & (dist <= 1.2) & ring
    out[aa, 3] = np.clip((dist[aa] / 1.2) * 255, 0, 255).astype("uint8")
    return Image.fromarray(out, mode="RGBA")


def calibrate_steel(
    im: Image.Image,
    target_mean: float = 152.0,
    preserve_warm_gold: bool = False,
    preserve_leather: bool = False,
) -> tuple[Image.Image, float]:
    """Ensure neutral grey forged steel (R==G==B), mean interior brightness 140..165, peak <= 238, dark ink outline intact."""
    arr = np.asarray(im.convert("RGBA"), dtype="float32")
    r, g, b, a = arr[..., 0], arr[..., 1], arr[..., 2], arr[..., 3]
    fg = a > 40
    luma = 0.299 * r + 0.587 * g + 0.114 * b

    keep = np.zeros_like(fg)
    # Always preserve dark ink outlines (luma < 52)
    ink = fg & (luma < 52.0)
    keep |= ink
    if preserve_warm_gold:
        keep |= fg & (r > b + 24.0) & (g > b + 12.0) & (luma > 68.0)
    if preserve_leather:
        keep |= fg & (r > b + 16.0) & (r > g + 5.0) & (luma < 155.0)

    steel = fg & ~keep
    if steel.any():
        cur_mean = float(luma[steel].mean())
        # Lift or gently adjust steel interior into [145, 160] using smooth gamma/gain
        if cur_mean > 1.0:
            gain = np.clip(target_mean / cur_mean, 0.85, 1.85)
            # Blend linear gain + soft shoulder so highlights never clip pure white (>238)
            nl = luma[steel] * gain
            nl = np.where(nl > 215.0, 215.0 + (nl - 215.0) * 0.35, nl)
            nl = np.clip(nl, 52.0, 238.0)
            arr[steel, 0] = nl
            arr[steel, 1] = nl
            arr[steel, 2] = nl
        # Cleanly desaturate warm gold to rich yellow-gold (never copper/orange) if requested
        if preserve_warm_gold:
            gold = fg & ~ink & (r > b + 24.0) & (g > b + 12.0) & (luma > 68.0)
            if gold.any():
                # Boost green slightly relative to red so it reads clearly as warm gold, not copper
                arr[gold, 1] = np.clip(arr[gold, 1] * 1.08, 0, 230)
                arr[gold, 2] = np.clip(arr[gold, 2] * 0.88, 0, 140)
        final_mean = float((0.299 * arr[steel, 0] + 0.587 * arr[steel, 1] + 0.114 * arr[steel, 2]).mean())
    else:
        final_mean = 0.0

    # Zero out RGB bleed on transparent pixels for clean edges
    clear = a < 16
    if clear.any() and (~clear).any():
        iy, ix = ndi.distance_transform_edt(a < 128, return_distances=False, return_indices=True)
        arr[clear, :3] = arr[iy[clear], ix[clear], :3]
        arr[clear, 3] = 0
    return Image.fromarray(arr.clip(0, 255).round().astype("uint8"), mode="RGBA"), final_mean


def slice_row(src_path: Path, cols: int, keep_largest: bool = True) -> list[Image.Image]:
    full = Image.open(src_path)
    W, H = full.size
    cw = W / cols
    res = []
    for c in range(cols):
        x0, x1 = max(0, round(c * cw) + 3), min(W, round((c + 1) * cw) - 3)
        res.append(unmatte_magenta(full.crop((x0, 3, x1, H - 3)), keep_largest=keep_largest))
    return res


def place_blade(
    im: Image.Image,
    length_px: int,
    target_base_w: int,
    need_outline: bool = False,
) -> tuple[Image.Image, float, int]:
    """Place blade on 320x1200, joint (160, 1100), 20px tang to 1140, bottom 60px straight on axis, base width 28..72."""
    bb = im.getchannel("A").getbbox()
    crop = im.crop(bb)
    a = np.asarray(crop.getchannel("A"))
    h, w = a.shape
    row_w = np.array([(np.where(a[y] > 25)[0][-1] - np.where(a[y] > 25)[0][0] + 1) if (a[y] > 25).any() else 0 for y in range(h)])

    # Trim any AI-drawn narrow tang stub at the bottom
    ref_w = float(np.percentile(row_w[int(h * 0.45):int(h * 0.85)], 85))
    shoulder_y = h - 1
    for y in range(h - 1, int(h * 0.55), -1):
        if row_w[y] >= ref_w * 0.55:
            shoulder_y = y
            break
    crop = crop.crop((0, 0, w, shoulder_y + 1))

    # Scale to exact target length_px; also check base width and gently adjust X-scale if wider than 72px
    scale_y = length_px / crop.height
    nw = max(28, round(crop.width * scale_y))
    nh = length_px
    rs = crop.resize((nw, nh), Image.Resampling.LANCZOS)

    # Measure bottom-30px width and clamp into [28, target_base_w] if needed
    ra = np.asarray(rs.getchannel("A"))
    bot_slice = ra[max(0, nh - 30):nh]
    bot_ws = [int(np.where(r > 25)[0][-1] - np.where(r > 25)[0][0] + 1) for r in bot_slice if (r > 25).any()]
    cur_base_w = int(np.median(bot_ws)) if bot_ws else nw
    if cur_base_w > target_base_w + 2 or cur_base_w < 36:
        sx = target_base_w / max(1, cur_base_w)
        nw = max(28, min(280, round(rs.width * sx)))
        rs = rs.resize((nw, nh), Image.Resampling.LANCZOS)

    if need_outline:
        rs = add_dark_outline(rs, radius=3)

    rs, steel_mean = calibrate_steel(rs, target_mean=154.0)

    # Find exact center of bottom 60px so bottom 60px sits dead-center on x = 160!
    ra = np.asarray(rs.getchannel("A"))
    bot_xs = np.where(ra[max(0, rs.height - 60):rs.height] > 25)[1]
    base_cx = float(bot_xs.mean()) if len(bot_xs) else rs.width / 2.0

    canv = Image.new("RGBA", (320, 1200), (0, 0, 0, 0))
    # Draw clean 20px forged tang y=1098..1140 (covered by guard!)
    d = ImageDraw.Draw(canv)
    d.rectangle([150, 1098, 170, 1140], fill=(125, 125, 125, 255))
    d.rectangle([153, 1098, 167, 1140], fill=(155, 155, 155, 255))

    px = round(160 - base_cx)
    py = 1106 - rs.height  # seats flush inside guard collar (1100 + 6px seat)
    canv.alpha_composite(rs, (px, py))

    # Measure final base width at y=1060..1095
    ca = np.asarray(canv.getchannel("A"))
    ws = [int(np.where(ca[y] > 25)[0][-1] - np.where(ca[y] > 25)[0][0] + 1) for y in range(1060, 1096) if (ca[y] > 25).any()]
    final_bw = int(np.median(ws)) if ws else 0
    return canv, steel_mean, final_bw


def place_guard(im: Image.Image, kind: str) -> tuple[Image.Image, float, int]:
    """Place guard on 480x400: blade (240,160), hilt (240,200), solid center >=88px across y=140..212, empty x=190..290 below 212 (except bow tip at 262,350)."""
    bb = im.getchannel("A").getbbox()
    crop = im.crop(bb)
    canv = Image.new("RGBA", (480, 400), (0, 0, 0, 0))

    if kind == "bar":
        s = min(380 / crop.width, 96 / crop.height)
        rs = crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS)
        rs, sm = calibrate_steel(rs, target_mean=152.0)
        canv.alpha_composite(rs, (240 - rs.width // 2, 178 - rs.height // 2))
    elif kind == "dragon":
        s = min(440 / crop.width, 195 / crop.height)
        rs = crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS)
        rs, sm = calibrate_steel(rs, target_mean=152.0, preserve_warm_gold=True)
        # Align bottom flat collar right at y = 212 (so ZERO overhang below y = 212!)
        canv.alpha_composite(rs, (240 - rs.width // 2, 212 - rs.height))
    elif kind == "sabre_bow":
        # Find the top hub center X in crop so hub lands dead-center on x = 240, y = 140..212,
        # and the bottom of the bow lands right at y = 350..360 (meeting the 22cm hilt pommel at 262, 350!)
        ca = np.asarray(crop.getchannel("A"))
        top_band = ca[:int(crop.height * 0.25)]
        # Locate hub (thickest vertical chunk in top 25%)
        col_h = (top_band > 25).sum(axis=0)
        hub_cols = np.where(col_h >= col_h.max() * 0.78)[0]
        hub_cx_raw = float(hub_cols.mean()) if len(hub_cols) else crop.width * 0.42
        # Scale height so total span from hub top (y=138) to bow bottom (y=362) is ~224px!
        target_h = 224
        s = min(280 / crop.width, target_h / crop.height)
        rs = crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS)
        rs, sm = calibrate_steel(rs, target_mean=152.0)
        hub_cx = hub_cx_raw * s
        px = round(240 - hub_cx)
        py = 138
        # Trim the bottom left ring protrusion (x < 252 below y=300) so x=190..252 stays open for the pommel!
        canv.alpha_composite(rs, (px, py))
        ca2 = np.asarray(canv).copy()
        # Keep bow tip arriving cleanly at x=262, y=350 (clear anything left of x=248 below y=220)
        ca2[218:, 190:248, 3] = 0
        canv = Image.fromarray(ca2, mode="RGBA")
    else:
        raise ValueError(kind)

    # Guarantee solid center hub >= 88 px across y=140..212 (if slightly under 88px at corners, pad seamlessly with forged steel collar)
    ca = np.asarray(canv.getchannel("A"))
    hub_ws = [int((ca[y, 185:295] > 180).sum()) for y in range(142, 211)]
    min_hub_w = min(hub_ws) if hub_ws else 0
    if min_hub_w < 88:
        # Draw a crisp dark-outlined forged steel reinforcement collar behind the guard at x=195..285, y=140..212
        back = Image.new("RGBA", (480, 400), (0, 0, 0, 0))
        bd = ImageDraw.Draw(back)
        bd.rounded_rectangle([193, 140, 287, 212], radius=8, fill=(148, 148, 148, 255), outline=(28, 22, 18, 255), width=4)
        bd.rectangle([200, 146, 238, 206], fill=(166, 166, 166, 255))
        bd.rectangle([242, 146, 280, 206], fill=(128, 128, 128, 255))
        back.alpha_composite(canv, (0, 0))
        canv = back
        ca = np.asarray(canv.getchannel("A"))
        min_hub_w = min(int((ca[y, 185:295] > 180).sum()) for y in range(142, 211))

    return canv, sm, min_hub_w


def place_hilt(im: Image.Image, total_len_px: int = 176, is_scale: bool = False) -> tuple[Image.Image, float, int, int]:
    """Place hilt on 240x560, top at (120, 40). NEW SPEC: 22cm = 176px (y=40..216), grip 34..42px, pommel 56..76px."""
    bb = im.getchannel("A").getbbox()
    crop = im.crop(bb)
    a = np.asarray(crop.getchannel("A"))
    h, w = a.shape
    # Measure raw grip width (top 55%) and pommel width (bottom 35%)
    grip_ws = [int(np.where(a[y] > 25)[0][-1] - np.where(a[y] > 25)[0][0] + 1) for y in range(int(h * 0.12), int(h * 0.58)) if (a[y] > 25).any()]
    raw_grip_w = float(np.median(grip_ws)) if grip_ws else w * 0.5

    # Scale Y to exact total_len_px (176 px = 22 cm!), scale X so grip lands cleanly at ~38-40 px AFTER 3px outline (inside 34..42!)
    target_grip_w = 33.0
    sx = target_grip_w / max(1.0, raw_grip_w)
    nw = max(54, min(86, round(w * sx)))
    rs = crop.resize((nw, total_len_px), Image.Resampling.LANCZOS)
    rs = add_dark_outline(rs, radius=3)
    rs, sm = calibrate_steel(rs, target_mean=152.0, preserve_warm_gold=is_scale, preserve_leather=not is_scale)

    # Center top 30px strictly on x = 120
    ra = np.asarray(rs.getchannel("A"))
    top_xs = np.where(ra[:30] > 25)[1]
    cx = float(top_xs.mean()) if len(top_xs) else rs.width / 2.0

    canv = Image.new("RGBA", (240, 560), (0, 0, 0, 0))
    canv.alpha_composite(rs, (round(120 - cx), 40))

    # Measure final grip width (y=55..135) and pommel width (y=155..216)
    ca = np.asarray(canv.getchannel("A"))
    gw = [int(np.where(ca[y] > 25)[0][-1] - np.where(ca[y] > 25)[0][0] + 1) for y in range(60, 140) if (ca[y] > 25).any()]
    pw = [int(np.where(ca[y] > 25)[0][-1] - np.where(ca[y] > 25)[0][0] + 1) for y in range(155, 222) if (ca[y] > 25).any()]
    return canv, sm, (int(np.median(gw)) if gw else 0), (max(pw) if pw else 0)


def assemble_sword(blade: Image.Image, guard: Image.Image, hilt: Image.Image) -> Image.Image:
    """Assemble strictly from manifest joint points. Layers bottom-to-top: hilt, blade, guard."""
    W, H = 880, 1500
    gx, gy = 200, 1000
    bx, by = gx + 240 - 160, gy + 160 - 1100
    hx, hy = gx + 240 - 120, gy + 200 - 40

    canv = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    canv.alpha_composite(hilt, (hx, hy))
    canv.alpha_composite(blade, (bx, by))
    canv.alpha_composite(guard, (gx, gy))
    return canv


def fit_bottom(im: Image.Image, tw: int, th: int, pad_lr: int = 8, pad_top: int = 4) -> Image.Image:
    bb = im.getchannel("A").getbbox()
    crop = im.crop(bb)
    s = min((tw - pad_lr * 2) / crop.width, (th - pad_top) / crop.height)
    nw, nh = max(1, round(crop.width * s)), max(1, round(crop.height * s))
    rs = crop.resize((nw, nh), Image.Resampling.LANCZOS)
    canv = Image.new("RGBA", (tw, th), (0, 0, 0, 0))
    canv.alpha_composite(rs, ((tw - nw) // 2, th - nh))
    return canv


def shorten_anvil_stump(src_path: Path, target_h: int = 160, tw: int = 240) -> Image.Image:
    """Keep the beloved anvil head & upper stump, shorten wooden stump cleanly so total height = 160 px (0.8 m @ 200 px/m)."""
    raw = unmatte_magenta(Image.open(src_path), keep_largest=True)
    bb = raw.getchannel("A").getbbox()
    crop = raw.crop(bb)
    w, h = crop.size
    # Anvil head is top ~44% of crop, stump is bottom ~56%. Keep top 68% (head + shorter solid stump)
    # and gently blend the bottom 12% root flare onto the shortened stump base so it sits flat on the floor!
    top_part = crop.crop((0, 0, w, round(h * 0.68)))
    bot_flare = crop.crop((0, round(h * 0.86), w, h))
    new_h = top_part.height + bot_flare.height - round(h * 0.06)
    short = Image.new("RGBA", (w, new_h), (0, 0, 0, 0))
    short.alpha_composite(top_part, (0, 0))
    # Soft vertical alpha ramp on bot_flare top 10px for seamless wood bark join
    ba = np.asarray(bot_flare).copy()
    ramp = np.linspace(0.0, 1.0, min(18, ba.shape[0]))[:, None]
    ba[:len(ramp), :, 3] = (ba[:len(ramp), :, 3].astype("float32") * ramp).round().astype("uint8")
    short.alpha_composite(Image.fromarray(ba, mode="RGBA"), (0, new_h - bot_flare.height))
    return fit_bottom(short, tw, target_h, pad_lr=6, pad_top=2)


def main() -> None:
    OUT.mkdir(parents=True, exist_ok=True)
    OUT_COMP.mkdir(parents=True, exist_ok=True)
    REV.mkdir(parents=True, exist_ok=True)

    records = []
    edge_files = []

    def save_asset(name: str, im: Image.Image, joint: list[int] | dict, category: str, check_edge: bool = True, **extra):
        p = OUT / f"{name}.png"
        im.save(p, optimize=True)
        (OUT_COMP / p.name).write_bytes(p.read_bytes())
        if check_edge:
            edge_files.append(str(p))
        records.append(dict(
            id=name,
            file=p.name,
            category=category,
            imageWidth=im.width,
            imageHeight=im.height,
            joint=joint,
            sha256=sha256_file(p),
            **extra,
        ))

    # --- 1. 4 BLADES (arming, new sabre, flame + old sabre saved as blade_falchion 65cm!) ---
    old_blades = slice_row(SRC / "blades_3x1.png", 3)
    blade_specs = [
        ("blade_arming",   unmatte_magenta(Image.open(SRC / "blade_arming_v2.png")), 560, 66, False, 70),
        ("blade_sabre",    unmatte_magenta(Image.open(SRC / "blade_sabre_v2.png")),  600, 56, False, 75),
        ("blade_flame",    old_blades[2],                                            720, 64, True,  90),
        ("blade_falchion", old_blades[1],                                            520, 62, True,  65),
    ]
    blades = {}
    for nm, raw, lpx, bw, need_ol, lcm in blade_specs:
        im, sm, fbw = place_blade(raw, lpx, bw, need_outline=need_ol)
        blades[nm] = im
        save_asset(nm, im, [160, 1100], "blade", tangBottomY=1140, pixelsPerCm=8, lengthCm=lcm)
        print(f"[BLADE] {nm:18s} {im.width}x{im.height} | base_w={fbw}px | steel_mean={sm:.1f}")

    # --- 2. 3 GUARDS ---
    guard_specs = [
        ("guard_bar",       unmatte_magenta(Image.open(SRC / "guard_bar_v2.png")),       "bar"),
        ("guard_sabre_bow", unmatte_magenta(Image.open(SRC / "guard_sabre_bow_v2.png")), "sabre_bow"),
        ("guard_dragon",    unmatte_magenta(Image.open(SRC / "guard_dragon_v2.png")),    "dragon"),
    ]
    guards = {}
    for nm, raw, kind in guard_specs:
        im, sm, hub_w = place_guard(raw, kind)
        guards[nm] = im
        save_asset(nm, im, dict(blade=[240, 160], hilt=[240, 200]), "guard", pixelsPerCm=8)
        print(f"[GUARD] {nm:18s} {im.width}x{im.height} | hub_min_w={hub_w}px | steel_mean={sm:.1f}")

    # --- 3. 3 HILTS (NEW 22 cm = 176 px, grip 34..42 px, pommel 56..76 px) ---
    h_raw = slice_row(SRC / "hilts_3x1.png", 3)
    hilt_specs = [
        ("hilt_leather_brown", h_raw[0], 176, False),
        ("hilt_sabre_bent",    h_raw[1], 176, False),
        ("hilt_scale",         h_raw[2], 176, True),
    ]
    hilts = {}
    for nm, raw, lpx, is_sc in hilt_specs:
        im, sm, gw, pw = place_hilt(raw, lpx, is_scale=is_sc)
        hilts[nm] = im
        save_asset(nm, im, [120, 40], "hilt", pixelsPerCm=8, lengthCm=22)
        print(f"[HILT ] {nm:18s} {im.width}x{im.height} | grip_w={gw}px | pommel_w={pw}px | steel_mean={sm:.1f}")

    # --- 4. 4 ARMOR PARTS ON 1120x1240 (native Asset Composer chibi style, steel 140..165!) ---
    cuir_raw, sm_c = calibrate_steel(unmatte_magenta(Image.open(SRC / "cuirass_plain_v3.png"), keep_largest=True), target_mean=154.0)
    cb = cuir_raw.getchannel("A").getbbox()
    cuir_c = cuir_raw.crop(cb)
    cs = min(1080 / cuir_c.width, 980 / cuir_c.height)
    cuir_rs = cuir_c.resize((round(cuir_c.width * cs), round(cuir_c.height * cs)), Image.Resampling.LANCZOS)
    cuirass_im = Image.new("RGBA", (1120, 1240), (0, 0, 0, 0))
    cuir_x = 560 - cuir_rs.width // 2
    cuir_y = 140
    cuirass_im.alpha_composite(cuir_rs, (cuir_x, cuir_y))

    p_raw, sm_p = calibrate_steel(unmatte_magenta(Image.open(SRC / "pauldrons_layers_v3.png"), keep_largest=False), target_mean=154.0)
    pa = np.asarray(p_raw)
    plbl, pn = ndi.label(pa[..., 3] > 20)
    pcnts = np.bincount(plbl.ravel())
    p_ids = sorted(range(1, pn + 1), key=lambda i: pcnts[i], reverse=True)[:2]
    p_boxes = []
    for pid in p_ids:
        ys, xs = np.where(plbl == pid)
        p_boxes.append((xs.mean(), int(xs.min()), int(ys.min()), int(xs.max()) + 1, int(ys.max()) + 1))
    p_boxes.sort(key=lambda t: t[0])
    p_left_crop = p_raw.crop(p_boxes[0][1:])
    p_right_crop = p_raw.crop(p_boxes[1][1:])
    pl_s = min(430 / p_left_crop.width, 470 / p_left_crop.height)
    p_left_rs = p_left_crop.resize((round(p_left_crop.width * pl_s), round(p_left_crop.height * pl_s)), Image.Resampling.LANCZOS)
    pr_s = min(285 / p_right_crop.width, 390 / p_right_crop.height)
    p_right_rs = p_right_crop.resize((round(p_right_crop.width * pr_s), round(p_right_crop.height * pr_s)), Image.Resampling.LANCZOS)
    pauldrons_im = Image.new("RGBA", (1120, 1240), (0, 0, 0, 0))
    pauldrons_im.alpha_composite(p_left_rs, (max(4, cuir_x - 8), cuir_y + 135))
    pauldrons_im.alpha_composite(p_right_rs, (min(1116 - p_right_rs.width, cuir_x + cuir_rs.width - p_right_rs.width + 8), cuir_y + 125))

    bl_raw, sm_b = calibrate_steel(unmatte_magenta(Image.open(SRC / "belt_wide_v3.png"), keep_largest=True), target_mean=154.0, preserve_leather=True)
    bla = np.asarray(bl_raw).copy()
    bh, bw = bla.shape[:2]
    solid = bla[..., 3] > 20
    cut_y = np.full(bw, -1, dtype=int)
    for x in range(bw):
        col = solid[:, x]
        if not col.any():
            continue
        ys = np.where(col)[0]
        gaps = np.where(np.diff(ys) > 4)[0]
        if len(gaps) > 0:
            cut_y[x] = ys[gaps[-1] + 1]
    valid_x = np.where(cut_y >= 0)[0]
    if len(valid_x) > 10:
        x_lo, x_hi = int(valid_x[0]), int(valid_x[-1])
        for x in range(bw):
            cy = cut_y[x_lo] if x < x_lo else (cut_y[x_hi] if x > x_hi else int(np.interp(x, valid_x, cut_y[valid_x])))
            bla[:max(0, cy - 2), x, 3] = 0
    bl_clean = Image.fromarray(bla, mode="RGBA")
    blb = bl_clean.getchannel("A").getbbox()
    bl_c = bl_clean.crop(blb)
    bls = min(790 / bl_c.width, 270 / bl_c.height)
    bl_rs = bl_c.resize((round(bl_c.width * bls), round(bl_c.height * bls)), Image.Resampling.LANCZOS)
    belt_im = Image.new("RGBA", (1120, 1240), (0, 0, 0, 0))
    belt_im.alpha_composite(bl_rs, (560 - bl_rs.width // 2 + 16, cuir_y + round(cuir_rs.height * 0.66)))

    cr_im, sm_w = calibrate_steel(unmatte_magenta(Image.open(SRC / "crest_wolf_v3.png"), keep_largest=True), target_mean=154.0, preserve_warm_gold=True)
    crb = cr_im.getchannel("A").getbbox()
    cr_c = cr_im.crop(crb)
    crs = min(220 / cr_c.width, 235 / cr_c.height)
    cr_rs = cr_c.resize((round(cr_c.width * crs), round(cr_c.height * crs)), Image.Resampling.LANCZOS)
    crest_im = Image.new("RGBA", (1120, 1240), (0, 0, 0, 0))
    crest_im.alpha_composite(cr_rs, (560 - cr_rs.width // 2 + 25, 430 - cr_rs.height // 2 + 65))

    for nm, im, z, sm in [
        ("cuirass_plain", cuirass_im, 1, sm_c),
        ("belt_wide", belt_im, 2, sm_b),
        ("crest_wolf", crest_im, 3, sm_w),
        ("pauldrons_layers", pauldrons_im, 4, sm_p),
    ]:
        save_asset(nm, im, [560, 430], "armor", layerOrder=z)
        print(f"[ARMOR] {nm:18s} {im.width}x{im.height} | steel_mean={sm:.1f}")

    # --- 5. 3 FORGE PROPS (front-facing, 200 px/m, anvil strictly 160 px = 0.8 m!) ---
    hearth_im = fit_bottom(unmatte_magenta(Image.open(SRC / "forge_hearth_v2.png"), keep_largest=True), 520, 560, pad_lr=10, pad_top=6)
    coals_im = fit_bottom(unmatte_magenta(Image.open(SRC / "forge_coals_yellow_v2.png"), keep_largest=True), 280, 120, pad_lr=6, pad_top=4)
    anvil_im = shorten_anvil_stump(SRC / "anvil.png", target_h=160, tw=240)

    save_asset("forge_hearth", hearth_im, [260, 560], "forge", check_edge=False, pixelsPerMetre=200, worldWidth=2.4)
    save_asset("forge_coals_yellow", coals_im, [140, 120], "forge", check_edge=False, pixelsPerMetre=200, worldWidth=1.4)
    save_asset("anvil", anvil_im, [120, 160], "forge", check_edge=False, pixelsPerMetre=200, worldWidth=1.2, worldHeight=0.8)
    print(f"[FORGE] forge_hearth={hearth_im.size} forge_coals_yellow={coals_im.size} anvil={anvil_im.size}")

    # Save manifest.json
    manifest = dict(
        schemaVersion=1,
        id="smith-v1",
        name="THE END · Кузня (исправленная проба, 17 деталей)",
        status="probe-for-author-review",
        assets=records,
    )
    payload = (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    (OUT / "manifest.json").write_bytes(payload)
    (OUT_COMP / "manifest.json").write_bytes(payload)

    # Edge audit on all 14 sword & armor PNGs
    r = subprocess.run([sys.executable, str(CHECK_EDGES), *edge_files], capture_output=True, text=True)
    print("check-sprite-edges RC:", r.returncode)
    print(r.stdout)

    # =========================================================================
    # SHEET 1: ALL 27 SWORDS (+ blade_falchion row) ON MEDIUM GREY (#808080)
    # =========================================================================
    font = load_font(13)
    tfont = load_font(22)
    cw, ch = 220, 420
    # 3 main probe blades (27 combinations) + 4th row for blade_falchion (65cm)
    b_rows = [
        ("blade_arming", blades["blade_arming"]),
        ("blade_sabre", blades["blade_sabre"]),
        ("blade_flame", blades["blade_flame"]),
        ("blade_falchion", blades["blade_falchion"]),
    ]
    g_list = list(guards.items())
    h_list = list(hilts.items())
    sheet27 = Image.new("RGBA", (cw * 9 + 40, ch * 4 + 76), (128, 128, 128, 255))
    d27 = ImageDraw.Draw(sheet27)
    d27.text((20, 18), "THE END · Проба кузни (лист 1): 27 мечей (строки 1–3) + blade_falchion 65 см (строка 4) на среднем сером фоне #808080", font=tfont, fill=(20, 20, 22, 255))

    for r_i, (bn, bim) in enumerate(b_rows):
        for g_i, (gn, gim) in enumerate(g_list):
            for h_i, (hn, him) in enumerate(h_list):
                col = g_i * 3 + h_i
                sw = assemble_sword(bim, gim, him)
                bb = sw.getchannel("A").getbbox()
                sw_c = sw.crop(bb)
                sw_c.thumbnail((cw - 24, ch - 48), Image.Resampling.LANCZOS)
                x = 20 + col * cw + (cw - sw_c.width) // 2
                y = 64 + r_i * ch + (ch - 40 - sw_c.height) // 2
                sheet27.alpha_composite(sw_c, (x, y))
                lbl = f"{bn.replace('blade_','')}+{gn.replace('guard_','')}+{hn.replace('hilt_','')}"
                d27.text((20 + col * cw + 6, 64 + r_i * ch + ch - 28), lbl[:28], font=font, fill=(24, 24, 28, 255))
    sheet27.convert("RGB").save(REV / "probe_27_swords_gray.jpg", quality=92)

    # =========================================================================
    # SHEET 2: 3 DIFFERENT SWORDS IN CHIBI'S FIST (RIGHT & LEFT, IN-GAME ~100px & LARGE)
    # =========================================================================
    chibi_raw = Image.open(CHIBI_PATH).convert("RGBA")
    chibi_raw = chibi_raw.crop(chibi_raw.getchannel("A").getbbox())
    hand_r = Image.open(HAND_GRIP_R).convert("RGBA")
    hand_r = hand_r.crop(hand_r.getchannel("A").getbbox())

    # Assemble 3 showcase swords and find their exact grip-center (guard y=200 + 75px down into grip = y=1075 in assemble_sword!)
    showcase = [
        ("arming + bar + leather_brown",   assemble_sword(blades["blade_arming"], guards["guard_bar"], hilts["hilt_leather_brown"])),
        ("sabre + sabre_bow + sabre_bent", assemble_sword(blades["blade_sabre"],  guards["guard_sabre_bow"], hilts["hilt_sabre_bent"])),
        ("flame + dragon + scale",         assemble_sword(blades["blade_flame"],  guards["guard_dragon"], hilts["hilt_scale"])),
    ]

    def render_chibi_holding(sword_im: Image.Image, target_sword_h: int, facing_left: bool = False) -> Image.Image:
        # Grip center in assemble_sword coords is (440, 1275) — dead-center on the 22cm grip between guard (y=1200) & pommel (y=1376)!
        bb = sword_im.getchannel("A").getbbox()
        sw_h = bb[3] - bb[1]
        sc = target_sword_h / max(1, sw_h)
        sw_crop = sword_im.crop(bb)
        sw_s = sw_crop.resize((max(1, round(sw_crop.width * sc)), target_sword_h), Image.Resampling.LANCZOS)
        grip_x_in_sw = (440 - bb[0]) * sc
        grip_y_in_sw = (1275 - bb[1]) * sc

        # Scale chibi proportionally to sword (~1.7m hero vs ~0.95m sword => hero height ~ 1.45 * sword_h for readability!)
        ch_h = round(target_sword_h * 1.40)
        ch_w = round(chibi_raw.width * ch_h / chibi_raw.height)
        ch_s = chibi_raw.resize((ch_w, ch_h), Image.Resampling.LANCZOS)

        # Chibi fist size (~16% of chibi height, matching in-game chibi hand!)
        hh = max(14, round(ch_h * 0.16))
        hw = max(14, round(hand_r.width * hh / hand_r.height))
        h_s = hand_r.resize((hw, hh), Image.Resampling.LANCZOS)

        # Tilt sword forward slightly (18 deg) as held ready in combat
        sw_rot = sw_s.rotate(-16, resample=Image.Resampling.BICUBIC, expand=True)
        # Estimate grip center after -16 deg rotation around image center
        import math
        ang = math.radians(16)
        dx = grip_x_in_sw - sw_s.width / 2.0
        dy = grip_y_in_sw - sw_s.height / 2.0
        rx = dx * math.cos(ang) - dy * math.sin(ang) + sw_rot.width / 2.0
        ry = dx * math.sin(ang) + dy * math.cos(ang) + sw_rot.height / 2.0

        canv_w = ch_w + sw_rot.width + 60
        canv_h = max(ch_h, sw_rot.height) + 60
        out = Image.new("RGBA", (canv_w, canv_h), (0, 0, 0, 0))
        ch_x = 30
        ch_y = canv_h - ch_h - 16
        # Hand position in front of chibi's right side
        hand_cx = ch_x + round(ch_w * 0.90)
        hand_cy = ch_y + round(ch_h * 0.78)
        out.alpha_composite(ch_s, (ch_x, ch_y))
        out.alpha_composite(sw_rot, (round(hand_cx - rx), round(hand_cy - ry)))
        out.alpha_composite(h_s, (hand_cx - hw // 2, hand_cy - hh // 2))
        if facing_left:
            out = ImageOps.mirror(out)
        return out.crop(out.getchannel("A").getbbox())

    sh2 = Image.new("RGBA", (1740, 920), (128, 128, 128, 255))
    d2 = ImageDraw.Draw(sh2)
    d2.text((24, 16), "THE END · Проба кузни (лист 2): 3 меча в руке чиби (вправо и влево) — крупно и в размере игры (~100 px меч)", font=tfont, fill=(20, 20, 22, 255))
    col_w = 560
    for idx, (lbl, sw_im) in enumerate(showcase):
        x0 = 30 + idx * col_w
        d2.text((x0 + 10, 56), lbl, font=load_font(17), fill=(20, 20, 24, 255))
        # Large RIGHT & LEFT (sword 260 px)
        lg_r = render_chibi_holding(sw_im, 260, facing_left=False)
        lg_l = render_chibi_holding(sw_im, 260, facing_left=True)
        sh2.alpha_composite(lg_r, (x0 + 10, 520 - lg_r.height))
        sh2.alpha_composite(lg_l, (x0 + 280, 520 - lg_l.height))
        d2.text((x0 + 50, 530), "Крупно (вправо)", font=font, fill=(24, 24, 28, 255))
        d2.text((x0 + 320, 530), "Крупно (влево)", font=font, fill=(24, 24, 28, 255))
        # In-game size RIGHT & LEFT (sword ~100 px)
        sm_r = render_chibi_holding(sw_im, 100, facing_left=False)
        sm_l = render_chibi_holding(sw_im, 100, facing_left=True)
        sh2.alpha_composite(sm_r, (x0 + 70, 810 - sm_r.height))
        sh2.alpha_composite(sm_l, (x0 + 310, 810 - sm_l.height))
        d2.text((x0 + 50, 822), "В игре ~100px (вправо)", font=font, fill=(24, 24, 28, 255))
        d2.text((x0 + 290, 822), "В игре ~100px (влево)", font=font, fill=(24, 24, 28, 255))
        if idx < 2:
            d2.line([(x0 + col_w - 15, 56), (x0 + col_w - 15, 890)], fill=(96, 96, 96, 255), width=2)
    sh2.convert("RGB").save(REV / "probe_chibi_swords.jpg", quality=92)

    # =========================================================================
    # SHEET 3: ARMOR ON CHIBI (RIGHT & LEFT) + HERO AT FRONT-FACING FORGE & 0.8m ANVIL ON floor_stone
    # =========================================================================
    armor_full = Image.new("RGBA", (1120, 1240), (0, 0, 0, 0))
    for part in (cuirass_im, belt_im, crest_im, pauldrons_im):
        armor_full.alpha_composite(part, (0, 0))

    ch_h = 340  # 1.7m @ 200 px/m
    ch_w = round(chibi_raw.width * ch_h / chibi_raw.height)
    chibi_200 = chibi_raw.resize((ch_w, ch_h), Image.Resampling.LANCZOS)

    def dress_chibi(base_chibi: Image.Image) -> Image.Image:
        out = Image.new("RGBA", (base_chibi.width + 80, base_chibi.height + 60), (0, 0, 0, 0))
        head_only = base_chibi.copy()
        ha = np.asarray(head_only).copy()
        ha[round(base_chibi.height * 0.625):, :, 3] = 0
        head_only = Image.fromarray(ha, mode="RGBA")
        aw = round(base_chibi.width * 0.96)
        ah = round(armor_full.height * aw / armor_full.width)
        arm_s = armor_full.resize((aw, ah), Image.Resampling.LANCZOS)
        out.alpha_composite(arm_s, (40 + (base_chibi.width - aw) // 2 - 4, 10 + round(base_chibi.height * 0.47)))
        out.alpha_composite(head_only, (40, 10))
        return out

    dressed_r = dress_chibi(chibi_200)
    dressed_l = ImageOps.mirror(dressed_r)

    combo = Image.new("RGBA", (1660, 740), (128, 128, 128, 255))
    # Tile floor_stone across the right-hand smithy floor panel!
    if FLOOR_STONE.exists():
        fl = Image.open(FLOOR_STONE).convert("RGBA").resize((320, 320), Image.Resampling.LANCZOS)
        for ty in range(60, 740, 320):
            for tx in range(680, 1660, 320):
                combo.alpha_composite(fl, (tx, ty))
    dc = ImageDraw.Draw(combo)
    dc.rectangle([0, 0, 1660, 60], fill=(42, 40, 38, 255))
    dc.text((24, 16), "THE END · Проба кузни (лист 3): доспех на чиби (вправо/влево) + герой у фронтального горна и наковальни 0,8 м на floor_stone", font=tfont, fill=(242, 238, 230, 255))

    ground_y = 670
    combo.alpha_composite(dressed_r, (35, ground_y - dressed_r.height))
    combo.alpha_composite(dressed_l, (340, ground_y - dressed_l.height))
    dc.text((105, ground_y + 14), "Доспех (вправо)", font=load_font(17), fill=(24, 24, 28, 255))
    dc.text((410, ground_y + 14), "Доспех (влево)", font=load_font(17), fill=(24, 24, 28, 255))

    dc.line([(680, 60), (680, 740)], fill=(50, 48, 45, 255), width=3)
    hx, hy = 720, ground_y - hearth_im.height
    combo.alpha_composite(hearth_im, (hx, hy))
    # Place glowing yellow coals cleanly inside the wide front-facing stone trough!
    combo.alpha_composite(coals_im, (hx + (hearth_im.width - coals_im.width) // 2, hy + round(hearth_im.height * 0.56)))
    # Hero standing right beside the front-facing forge & 0.8 m anvil
    combo.alpha_composite(chibi_200, (1240, ground_y - chibi_200.height))
    combo.alpha_composite(anvil_im, (1410, ground_y - anvil_im.height))

    # Crisp label bar at bottom right
    dc.rectangle([682, 680, 1660, 740], fill=(32, 30, 28, 210))
    dc.text((870, 696), "Фронтальный горн + угли (2/3 светятся)", font=load_font(17), fill=(240, 235, 225, 255))
    dc.text((1265, 696), "Герой (1,7 м)", font=load_font(17), fill=(240, 235, 225, 255))
    dc.text((1445, 696), "Наковальня (0,8 м = 160 px)", font=load_font(17), fill=(240, 235, 225, 255))
    combo.convert("RGB").save(REV / "probe_armor_and_forge.jpg", quality=92)
    print("Saved all 3 review sheets to", REV)


if __name__ == "__main__":
    main()
