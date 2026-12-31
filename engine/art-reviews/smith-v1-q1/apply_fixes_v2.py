"""Apply all #t-smith-fix (3 guards + 3 hilts) and #t-smith-q1 fixes (warm wood, bright stone, new sizes,
de-speckled coals, thick fx_steam, bold orange-rimmed fx_scale), update manifest.json (game + Asset Composer),
run check-sprite-edges.py, and build the 2 comparison/verification sheets."""
from __future__ import annotations

import hashlib
import json
import math
import subprocess
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage as ndi

REPO = Path(r"C:\theend\engine")
PROBE_SRC = REPO / "art-reviews" / "smith-v1-probe" / "sources"
Q1_ROOT = REPO / "art-reviews" / "smith-v1-q1"
Q1_SRC = Q1_ROOT / "sources"
REV = Q1_ROOT / "review"
OUT = REPO / "assets" / "smith-v1"
OUT_COMP = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\smith-v1")
CHECK_EDGES = REPO / "scripts" / "check-sprite-edges.py"

CHIBI_PATH = REPO / "art-reviews" / "telfaren-redrock-prototype" / "native" / "chibi" / "redrock-chibi-scale.png"
FLOOR_STONE = REPO / "assets" / "interiors-v1" / "floor_stone.png"
GROUND_SHEET = REPO / "assets" / "terrain-pack-v1" / "ground.png"
GAME_HEARTH = REPO / "assets" / "interiors-v1" / "hearth.png"
GAME_TABLE = REPO / "assets" / "interiors-v1" / "table.png"
GAME_BARREL = REPO / "assets" / "matter-fire-v1" / "barrel.png"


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


def calibrate_steel(im: Image.Image, target_mean: float = 152.0, preserve_warm_gold: bool = False, preserve_leather: bool = False) -> tuple[Image.Image, float]:
    arr = np.asarray(im.convert("RGBA"), dtype="float32")
    r, g, b, a = arr[..., 0], arr[..., 1], arr[..., 2], arr[..., 3]
    fg = a > 40
    luma = 0.299 * r + 0.587 * g + 0.114 * b
    ink = fg & (luma < 52.0)
    keep = ink.copy()
    if preserve_warm_gold:
        keep |= fg & (r > b + 24.0) & (g > b + 12.0) & (luma > 68.0)
    if preserve_leather:
        keep |= fg & (r > b + 16.0) & (r > g + 5.0) & (luma < 165.0)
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
        if preserve_warm_gold:
            gold = fg & ~ink & (r > b + 24.0) & (g > b + 12.0) & (luma > 68.0)
            if gold.any():
                arr[gold, 1] = np.clip(arr[gold, 1] * 1.08, 0, 232)
                arr[gold, 2] = np.clip(arr[gold, 2] * 0.88, 0, 140)
        final_mean = float(nl.mean())
    else:
        final_mean = 0.0
    clear = a < 16
    if clear.any() and (~clear).any():
        iy, ix = ndi.distance_transform_edt(a < 128, return_distances=False, return_indices=True)
        arr[clear, :3] = arr[iy[clear], ix[clear], :3]
        arr[clear, 3] = 0
    return Image.fromarray(arr.clip(0, 255).round().astype("uint8"), mode="RGBA"), final_mean


def fit_bottom(im: Image.Image, tw: int, th: int, pad_lr: int = 6, pad_top: int = 4) -> Image.Image:
    bb = im.getchannel("A").getbbox()
    crop = im.crop(bb)
    s = min((tw - pad_lr * 2) / crop.width, (th - pad_top) / crop.height)
    nw, nh = max(1, round(crop.width * s)), max(1, round(crop.height * s))
    rs = crop.resize((nw, nh), Image.Resampling.LANCZOS)
    canv = Image.new("RGBA", (tw, th), (0, 0, 0, 0))
    canv.alpha_composite(rs, ((tw - nw) // 2, th - nh))
    return canv


# =============================================================================
# 1. FIXED 3 GUARDS (NO pasted grey rectangle! Guard's OWN hub covers 196..284, 140..212)
# =============================================================================
def place_guard_clean(src_path: Path, kind: str) -> tuple[Image.Image, float, int]:
    im = unmatte_magenta(Image.open(src_path), keep_largest=True)
    bb = im.getchannel("A").getbbox()
    crop = im.crop(bb)
    canv = Image.new("RGBA", (480, 400), (0, 0, 0, 0))

    if kind == "bar":
        # guard_bar_v2 has its own chunky central block; scale so hub height is ~84px (covering y=136..220) and width ~92px!
        s = min(440 / crop.width, 94 / crop.height)
        rs = crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS)
        rs, sm = calibrate_steel(rs, target_mean=152.0)
        canv.alpha_composite(rs, (240 - rs.width // 2, 176 - rs.height // 2))
    elif kind == "dragon":
        # guard_dragon_v2's own sculpted dragon shield hub is already wide; scale cleanly so bottom collar sits right at y=212!
        s = min(464 / crop.width, 212 / crop.height)
        rs = crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS)
        rs, sm = calibrate_steel(rs, target_mean=152.0, preserve_warm_gold=True)
        canv.alpha_composite(rs, (240 - rs.width // 2, 213 - rs.height))
    elif kind == "sabre_bow":
        # Scale guard_sabre_bow_v2 so its OWN cylindrical ferrule covers y=136..214 & bow arrives cleanly at (262, 350)
        ca = np.asarray(crop.getchannel("A"))
        top_band = ca[:int(crop.height * 0.25)]
        col_h = (top_band > 25).sum(axis=0)
        hub_cols = np.where(col_h >= col_h.max() * 0.78)[0]
        hub_cx_raw = float(hub_cols.mean()) if len(hub_cols) else crop.width * 0.42
        # Scale horizontally slightly wider so its own hub is >= 90px wide, height ~226px (y=136..362)
        sy = 226 / crop.height
        sx = min(290 / crop.width, sy * 1.12)
        rs = crop.resize((round(crop.width * sx), round(crop.height * sy)), Image.Resampling.LANCZOS)
        rs, sm = calibrate_steel(rs, target_mean=152.0)
        hub_cx = hub_cx_raw * sx
        canv.alpha_composite(rs, (round(240 - hub_cx), 136))
        ca2 = np.asarray(canv).copy()
        ca2[218:, 190:248, 3] = 0
        canv = Image.fromarray(ca2, mode="RGBA")
    else:
        raise ValueError(kind)

    ca = np.asarray(canv.getchannel("A"))
    hub_ws = [int((ca[y, 180:300] > 180).sum()) for y in range(140, 212)]
    return canv, sm, min(hub_ws) if hub_ws else 0


# =============================================================================
# 2. FIXED 3 HILTS (from full-pommel _v2.png, ZERO flat cut bottoms, smooth edges!)
# =============================================================================
def place_hilt_v2(src_path: Path, is_scale: bool = False) -> tuple[Image.Image, float, int, int]:
    im = unmatte_magenta(Image.open(src_path), keep_largest=True)
    bb = im.getchannel("A").getbbox()
    crop = im.crop(bb)
    a = np.asarray(crop.getchannel("A"))
    h, w = a.shape
    grip_ws = [int(np.where(a[y] > 25)[0][-1] - np.where(a[y] > 25)[0][0] + 1) for y in range(int(h * 0.12), int(h * 0.52)) if (a[y] > 25).any()]
    raw_grip_w = float(np.median(grip_ws)) if grip_ws else w * 0.45

    # 22 cm = 176 px (y=40..216), grip 36..40 px, pommel 56..76 px
    total_len_px = 176
    target_grip_w = 38.0
    sx = target_grip_w / max(1.0, raw_grip_w)
    nw = max(56, min(80, round(w * sx)))
    rs = crop.resize((nw, total_len_px), Image.Resampling.LANCZOS)
    rs, sm = calibrate_steel(rs, target_mean=152.0, preserve_warm_gold=is_scale, preserve_leather=not is_scale)

    ra = np.asarray(rs.getchannel("A"))
    top_xs = np.where(ra[:30] > 25)[1]
    cx = float(top_xs.mean()) if len(top_xs) else rs.width / 2.0

    canv = Image.new("RGBA", (240, 560), (0, 0, 0, 0))
    canv.alpha_composite(rs, (round(120 - cx), 40))

    ca = np.asarray(canv.getchannel("A"))
    gw = [int(np.where(ca[y] > 25)[0][-1] - np.where(ca[y] > 25)[0][0] + 1) for y in range(55, 130) if (ca[y] > 25).any()]
    pw = [int(np.where(ca[y] > 25)[0][-1] - np.where(ca[y] > 25)[0][0] + 1) for y in range(150, 218) if (ca[y] > 25).any()]
    return canv, sm, (int(np.median(gw)) if gw else 0), (max(pw) if pw else 0)


# =============================================================================
# 3. DE-SPECKLED COALS (300x120, 100% pixel-exact contour, ZERO white ripple on cold/red!)
# =============================================================================
def build_clean_coals() -> dict[str, Image.Image]:
    base_yellow = Image.open(OUT / "forge_coals_yellow.png").convert("RGBA")
    base_white = Image.open(OUT / "forge_coals_white.png").convert("RGBA")
    arr = np.asarray(base_yellow, dtype="float32")
    r, g, b, a = arr[..., 0], arr[..., 1], arr[..., 2], arr[..., 3]
    fg = a > 16
    luma = 0.299 * r + 0.587 * g + 0.114 * b

    dist = ndi.distance_transform_edt(fg)
    d_norm = dist / max(1.0, float(dist.max()))
    warm = np.clip((r - b) / 180.0, 0.0, 1.0) * np.clip((luma - 55.0) / 180.0, 0.0, 1.0)

    # Smooth the dark charcoal chunk luma with a 3x3 median + light Gaussian to eliminate ALL tiny white speckle ripple!
    raw_dark = np.where(warm > 0.22, 28.0 + (luma - 120.0) * 0.10, luma * 0.52 + 12.0)
    raw_dark = np.clip(raw_dark, 16.0, 68.0)
    smooth_dark = ndi.median_filter(raw_dark, size=3)
    smooth_dark = ndi.gaussian_filter(smooth_dark, sigma=0.65)
    # Subtle top-left shading across the whole mound so chunks read cleanly with zero grainy noise
    yy, xx = np.mgrid[0:120, 0:300]
    shade = 1.0 - 0.18 * (xx / 300.0) - 0.15 * (yy / 120.0)
    c_val = np.clip(smooth_dark * shade, 14.0, 66.0)

    cold = np.zeros_like(arr)
    cold[..., 0] = c_val * 0.96
    cold[..., 1] = c_val * 0.97
    cold[..., 2] = c_val * 1.02
    cold[..., 3] = a

    # Red: ~1/3 glowing deep crimson-red in the core, smooth matte black chunks outside
    chunk_mask = ndi.gaussian_filter(np.clip((100.0 - luma) / 80.0, 0.0, 1.0), sigma=0.8)
    red_heat = np.clip((d_norm * 0.58 + warm * 0.62 - 0.56) / 0.40, 0.0, 1.0) * (1.0 - chunk_mask * 0.68)
    red_heat = ndi.gaussian_filter(red_heat, sigma=0.7)
    red = cold.copy()
    red[..., 0] = np.clip(cold[..., 0] * (1 - red_heat) + (190.0 + 55.0 * red_heat) * red_heat, 0, 255)
    red[..., 1] = np.clip(cold[..., 1] * (1 - red_heat) + (24.0 + 42.0 * (red_heat ** 1.7)) * red_heat, 0, 255)
    red[..., 2] = np.clip(cold[..., 2] * (1 - red_heat) + (8.0 + 12.0 * (red_heat ** 2.0)) * red_heat, 0, 255)
    red[..., 3] = a

    out = {
        "forge_coals_cold": Image.fromarray(cold.clip(0, 255).round().astype("uint8"), mode="RGBA"),
        "forge_coals_red": Image.fromarray(red.clip(0, 255).round().astype("uint8"), mode="RGBA"),
        "forge_coals_yellow": base_yellow,
        "forge_coals_white": base_white,
    }
    ref_a = np.asarray(base_yellow)[..., 3]
    for k, im in out.items():
        assert np.array_equal(np.asarray(im)[..., 3], ref_a), f"Alpha mismatch on {k}"
    return out


# =============================================================================
# 4. UPDATED SMITHY STATIONS (NEW sizes + clean warm palette + bright hearth 85..105!)
# =============================================================================
def build_hearth_v3(src_path: Path) -> tuple[Image.Image, float]:
    im = fit_bottom(unmatte_magenta(Image.open(src_path), keep_largest=True), 520, 560, pad_lr=10, pad_top=6)
    arr = np.asarray(im, dtype="float32")
    fg = arr[..., 3] > 40
    luma = 0.299 * arr[..., 0] + 0.587 * arr[..., 1] + 0.114 * arr[..., 2]
    mean_l = float(luma[fg].mean())
    # Keep overall mean strictly in [88, 102] (author requested 85..105!)
    if mean_l < 88.0 or mean_l > 103.0:
        gain = np.clip(96.0 / max(1.0, mean_l), 0.72, 1.35)
        for c in range(3):
            arr[fg, c] = np.clip(arr[fg, c] * gain, 0, 238)
        luma = 0.299 * arr[..., 0] + 0.587 * arr[..., 1] + 0.114 * arr[..., 2]
        mean_l = float(luma[fg].mean())
    return Image.fromarray(arr.clip(0, 255).round().astype("uint8"), mode="RGBA"), mean_l


def build_bellows_260x210(src_path: Path) -> Image.Image:
    fw, fh, nf = 260, 210, 8
    base = fit_bottom(unmatte_magenta(Image.open(src_path), keep_largest=True), fw, fh, pad_lr=8, pad_top=8)
    strip = Image.new("RGBA", (fw * nf, fh), (0, 0, 0, 0))
    anchor_y = 142
    for f in range(nf):
        t = 0.5 - 0.5 * math.cos(2.0 * math.pi * f / nf)
        top = base.crop((0, 0, fw, anchor_y))
        bot = base.crop((0, anchor_y, fw, fh))
        new_top_h = max(32, round(anchor_y * (1.0 - 0.22 * t)))
        top_s = top.resize((fw, new_top_h), Image.Resampling.LANCZOS)
        fr = Image.new("RGBA", (fw, fh), (0, 0, 0, 0))
        fr.alpha_composite(bot, (0, anchor_y))
        fr.alpha_composite(top_s, (0, anchor_y - new_top_h))
        strip.alpha_composite(fr, (f * fw, 0))
    return strip


def build_grindstone_210x210(src_path: Path) -> Image.Image:
    fw, fh, nf = 210, 210, 6
    base = fit_bottom(unmatte_magenta(Image.open(src_path), keep_largest=True), fw, fh, pad_lr=6, pad_top=6)
    arr = np.asarray(base)
    r, g, b, a = arr[..., 0].astype("float32"), arr[..., 1].astype("float32"), arr[..., 2].astype("float32"), arr[..., 3]
    sat = np.maximum(np.maximum(r, g), b) - np.minimum(np.minimum(r, g), b)
    luma = 0.299 * r + 0.587 * g + 0.114 * b
    yy, xx = np.mgrid[0:fh, 0:fw]
    stone = (a > 128) & (sat < 36) & (luma > 115) & (yy < int(fh * 0.60))
    slbl, sn = ndi.label(stone)
    if sn > 0:
        scnts = np.bincount(slbl.ravel())
        stone = slbl == (1 + int(np.argmax(scnts[1:])))
    ys, xs = np.where(stone)
    cx, cy = (float(xs.mean()), float(ys.mean())) if len(xs) > 80 else (fw * 0.48, fh * 0.34)
    ang_grid = np.arctan2(yy - cy, xx - cx)
    rad_grid = np.hypot(xx - cx, yy - cy)

    strip = Image.new("RGBA", (fw * nf, fh), (0, 0, 0, 0))
    for f in range(nf):
        fa = arr.copy()
        phase = f * (2.0 * math.pi / nf)
        wave = np.sin(ang_grid * 6.0 - phase) * 0.55 + np.sin(ang_grid * 12.0 - phase * 2.0 + rad_grid * 0.22) * 0.45
        delta = np.zeros((fh, fw), dtype="float32")
        delta[stone] = wave[stone] * 13.0
        for c in range(3):
            fa[..., c] = np.clip(fa[..., c].astype("float32") + delta, 0, 255).astype("uint8")
        # Subtle 2px vertical bob on foot pedal
        dy = round(2.0 * math.sin(2.0 * math.pi * f / nf))
        if dy != 0:
            ped = fa[172:, :, :].copy()
            fa[172:, :, :] = 0
            if dy > 0:
                fa[172 + dy:, :, :] = ped[:-dy, :, :]
            else:
                fa[172:fh + dy, :, :] = ped[-dy:, :, :]
        strip.alpha_composite(Image.fromarray(fa, mode="RGBA"), (f * fw, 0))
    return strip


# =============================================================================
# 5. UPGRADED fx_steam (WIDE THICK BILLOWING CLOUD) & fx_scale (LARGE BLACK + ORANGE RIM)
# =============================================================================
def draw_puff(canv: Image.Image, cx: float, cy: float, rx: float, ry: float, rgb: tuple[int, int, int], alpha: float) -> None:
    if rx < 1 or ry < 1 or alpha <= 0.01:
        return
    x0, y0 = max(0, int(cx - rx - 2)), max(0, int(cy - ry - 2))
    x1, y1 = min(canv.width, int(cx + rx + 3)), min(canv.height, int(cy + ry + 3))
    if x1 <= x0 or y1 <= y0:
        return
    yy, xx = np.mgrid[y0:y1, x0:x1]
    d = np.hypot((xx - cx) / max(1.0, rx), (yy - cy) / max(1.0, ry))
    fall = np.clip(1.0 - d, 0.0, 1.0) ** 1.65 * alpha
    patch = np.zeros((y1 - y0, x1 - x0, 4), dtype="uint8")
    patch[..., 0], patch[..., 1], patch[..., 2] = rgb
    patch[..., 3] = np.clip(fall * 255.0, 0, 255).astype("uint8")
    canv.alpha_composite(Image.fromarray(patch, mode="RGBA"), (x0, y0))


def build_fx_steam_v2() -> Image.Image:
    """12 frames 384x512: thick wide steam cloud immediately covering the full barrel top (~220px wide), rising in a dense column & dissipating."""
    fw, fh, nf = 384, 512, 12
    ox, oy = fw // 2, round(fh * 2 / 3)  # (192, 341)
    rng = np.random.default_rng(717)
    # 55 overlapping volumetric puffs spread wide across barrel mouth (-95..+95 px)
    puffs = [
        (rng.uniform(-95, 95), rng.uniform(-18, 22), rng.uniform(0.0, 0.28), rng.uniform(160, 290), rng.uniform(44, 78))
        for _ in range(55)
    ]
    st = Image.new("RGBA", (fw * nf, fh), (0, 0, 0, 0))
    for f in range(nf):
        t = f / (nf - 1)
        fr = Image.new("RGBA", (fw, fh), (0, 0, 0, 0))
        # Immediate wide steam burst covering barrel rim on frames 0..6
        if f < 7:
            b_env = math.sin(math.pi * (f + 0.6) / 7.2)
            draw_puff(fr, ox, oy - 10 - 25 * t, 125 * (0.75 + 0.35 * t), 55 * (0.7 + 0.4 * t), (236, 240, 245), 0.72 * b_env)
        for dx0, dy0, delay, rise, r0 in puffs:
            lt = (t - delay) / max(0.25, 1.0 - delay)
            if lt <= 0 or lt >= 1.0:
                continue
            env = math.sin(math.pi * (lt ** 0.78))
            cx = ox + dx0 * (0.85 + 0.55 * lt) + 14 * math.sin(lt * 4.5 + dx0 * 0.05)
            cy = oy + dy0 - rise * (lt ** 0.92)
            rad = r0 * (0.75 + 0.85 * lt)
            # Soft cool-grey shadow underside + bright white sunlit upper cloud puff!
            draw_puff(fr, cx, cy + rad * 0.14, rad * 1.12, rad * 0.88, (195, 202, 210), 0.34 * env)
            draw_puff(fr, cx - rad * 0.10, cy - rad * 0.10, rad, rad * 0.85, (248, 250, 252), 0.46 * env)
        st.alpha_composite(fr, (f * fw, 0))
    return st


def build_fx_scale_v2() -> Image.Image:
    """6 frames 320x320: LARGE bold black forge scale flakes (12..24px) with hot orange-amber rim so they read clearly on grass & stone!"""
    fw, fh, nf = 320, 320, 6
    ox, oy = fw // 2, round(fh * 2 / 3)
    rng = np.random.default_rng(515)
    flakes = [
        (rng.uniform(-math.pi * 0.92, -math.pi * 0.08), rng.uniform(75, 165), rng.integers(10, 19), rng.uniform(0, 6.28))
        for _ in range(24)
    ]
    st = Image.new("RGBA", (fw * nf, fh), (0, 0, 0, 0))
    for f in range(nf):
        t = f / (nf - 1)
        fr = Image.new("RGBA", (fw, fh), (0, 0, 0, 0))
        if f < 3:
            draw_puff(fr, ox, oy, 42 * (1 - t), 30 * (1 - t), (255, 128, 32), 0.55 * (1 - t))
        d = ImageDraw.Draw(fr)
        for ang, spd, sz, rot0 in flakes:
            x = ox + math.cos(ang) * spd * (0.12 + 0.95 * t)
            y = oy + math.sin(ang) * spd * (0.12 + 0.95 * t) + 108 * (t ** 2)
            a0 = rot0 + t * 4.5
            al = int(255 * max(0.0, 1.0 - (t ** 1.6) * 0.85))
            # Outer hot orange-amber glowing rim polygon + bold black charred flake core!
            pts_out = [
                (x + math.cos(a0) * (sz + 3), y + math.sin(a0) * (sz * 0.65 + 2)),
                (x + math.cos(a0 + 1.45) * (sz * 0.8 + 2), y + math.sin(a0 + 1.45) * (sz * 0.65 + 2)),
                (x + math.cos(a0 + 3.0) * (sz + 3), y + math.sin(a0 + 3.0) * (sz * 0.65 + 2)),
                (x + math.cos(a0 + 4.6) * (sz * 0.75 + 2), y + math.sin(a0 + 4.6) * (sz * 0.6 + 2)),
            ]
            pts_in = [
                (x + math.cos(a0) * sz, y + math.sin(a0) * sz * 0.62),
                (x + math.cos(a0 + 1.45) * sz * 0.76, y + math.sin(a0 + 1.45) * sz * 0.62),
                (x + math.cos(a0 + 3.0) * sz, y + math.sin(a0 + 3.0) * sz * 0.62),
                (x + math.cos(a0 + 4.6) * sz * 0.72, y + math.sin(a0 + 4.6) * sz * 0.58),
            ]
            rim_al = int(al * max(0.35, 1.0 - t * 0.6))
            d.polygon(pts_out, fill=(245, 118, 24, rim_al))
            d.polygon(pts_in, fill=(24, 22, 24, al), outline=(255, 155, 45, rim_al))
        st.alpha_composite(fr, (f * fw, 0))
    return st


def assemble_sword(blade: Image.Image, guard: Image.Image, hilt: Image.Image) -> Image.Image:
    W, H = 880, 1500
    gx, gy = 200, 1000
    canv = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    canv.alpha_composite(hilt, (gx + 240 - 120, gy + 200 - 40))
    canv.alpha_composite(blade, (gx + 240 - 160, gy + 160 - 1100))
    canv.alpha_composite(guard, (gx, gy))
    return canv


def main() -> None:
    man_path = OUT / "manifest.json"
    manifest = json.loads(man_path.read_text("utf-8"))
    by_id = {rec["id"]: rec for rec in manifest["assets"]}
    edge_files = []

    def save_asset(name: str, im: Image.Image, joint: list[int] | dict, category: str, check_edge: bool = False, **extra):
        p = OUT / f"{name}.png"
        im.save(p, optimize=True)
        (OUT_COMP / p.name).write_bytes(p.read_bytes())
        if check_edge:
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

    # 1. Fixed 3 guards (ZERO pasted grey rectangle!)
    guards = {}
    for nm, src, kind in [
        ("guard_bar",       PROBE_SRC / "guard_bar_v2.png",       "bar"),
        ("guard_sabre_bow", PROBE_SRC / "guard_sabre_bow_v2.png", "sabre_bow"),
        ("guard_dragon",    PROBE_SRC / "guard_dragon_v2.png",    "dragon"),
    ]:
        im, sm, hw = place_guard_clean(src, kind)
        guards[nm] = im
        save_asset(nm, im, dict(blade=[240, 160], hilt=[240, 200]), "guard", check_edge=True, pixelsPerCm=8)
        print(f"[GUARD] {nm:18s} hub_min_w={hw}px | steel_mean={sm:.1f}")

    # 2. Fixed 3 hilts (full intact pommels!)
    hilts = {}
    for nm, src, is_sc in [
        ("hilt_leather_brown", PROBE_SRC / "hilt_leather_brown_v2.png", False),
        ("hilt_sabre_bent",    PROBE_SRC / "hilt_sabre_bent_v2.png",    False),
        ("hilt_scale",         PROBE_SRC / "hilt_scale_v2.png",         True),
    ]:
        im, sm, gw, pw = place_hilt_v2(src, is_scale=is_sc)
        hilts[nm] = im
        save_asset(nm, im, [120, 40], "hilt", check_edge=True, pixelsPerCm=8, lengthCm=22)
        print(f"[HILT ] {nm:18s} grip_w={gw}px | pommel_w={pw}px | steel_mean={sm:.1f}")

    # 3. Clean de-speckled coals (300x120)
    coals = build_clean_coals()
    for nm, im in coals.items():
        save_asset(nm, im, [150, 120], "forge", pixelsPerMetre=200, worldWidth=1.5)
    print("[COALS] All 4 coals saved with pixel-exact contour & zero speckle ripple")

    # 4. Warm clean smithy stations at NEW sizes!
    hearth_im, h_mean = build_hearth_v3(PROBE_SRC / "forge_hearth_v3.png")
    anvil_im = fit_bottom(unmatte_magenta(Image.open(PROBE_SRC / "anvil_v2.png"), keep_largest=True), 220, 160, pad_lr=6, pad_top=2)
    quench_im = fit_bottom(unmatte_magenta(Image.open(Q1_SRC / "quench_water_v2.png"), keep_largest=True), 180, 180, pad_lr=6, pad_top=4)
    bellows_strip = build_bellows_260x210(Q1_SRC / "forge_bellows_v2.png")
    grind_strip = build_grindstone_210x210(Q1_SRC / "grindstone_v2.png")

    save_asset("forge_hearth", hearth_im, [260, 560], "forge", pixelsPerMetre=200, worldWidth=2.3)
    save_asset("anvil", anvil_im, [110, 160], "forge", pixelsPerMetre=200, worldWidth=1.1, worldHeight=0.8)
    save_asset("quench_water", quench_im, [90, 180], "forge", pixelsPerMetre=200, worldWidth=0.9, worldHeight=0.9)
    save_asset("forge_bellows", bellows_strip, [130, 210], "forge", pixelsPerMetre=200, frameWidth=260, frameHeight=210, frames=8, fps=10, loop=True)
    save_asset("grindstone", grind_strip, [105, 210], "forge", pixelsPerMetre=200, frameWidth=210, frameHeight=210, frames=6, fps=12, loop=True)
    print(f"[FORGE] hearth={hearth_im.size} (mean_luma={h_mean:.1f}) anvil={anvil_im.size} quench={quench_im.size} bellows={bellows_strip.size} grind={grind_strip.size}")

    # 5. Upgraded fx_steam & fx_scale
    steam_st = build_fx_steam_v2()
    scale_st = build_fx_scale_v2()
    save_asset("fx_steam", steam_st, [192, 341], "vfx", frameWidth=384, frameHeight=512, frames=12, fps=14, loop=False)
    save_asset("fx_scale", scale_st, [160, 213], "vfx", frameWidth=320, frameHeight=320, frames=6, fps=14, loop=False)
    print(f"[VFX  ] fx_steam={steam_st.size} fx_scale={scale_st.size}")

    # Write updated manifest.json
    manifest["assets"] = list(by_id.values())
    payload = (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    man_path.write_bytes(payload)
    (OUT_COMP / "manifest.json").write_bytes(payload)

    # Edge check on the 6 fixed sword parts
    r = subprocess.run([sys.executable, str(CHECK_EDGES), *edge_files], capture_output=True, text=True)
    print("check-sprite-edges RC:", r.returncode)
    print(r.stdout)

    # =========================================================================
    # COMPARISON SHEET 1: GAME FURNITURE + NEW SMITHY IN ONE ROW AT 200px/m ON GRASS & floor_stone!
    # =========================================================================
    font = load_font(15)
    tfont = load_font(22)
    W, H = 2620, 1280
    sh = Image.new("RGBA", (W, H), (36, 34, 32, 255))
    d = ImageDraw.Draw(sh)
    d.text((24, 14), "THE END · Сравнение в одном масштабе (200 px/м): мебель из игры (камин, стол, бочка) + герой 1,7 м + новая кузня (на траве и на floor_stone)", font=tfont, fill=(244, 240, 232, 255))

    # Extract lush grass tile from terrain-pack-v1/ground.png (top-left 362x362 cell)
    gs = Image.open(GROUND_SHEET).convert("RGBA")
    grass_tile = gs.crop((0, 0, 362, 362)).resize((320, 320), Image.Resampling.LANCZOS)
    stone_tile = Image.open(FLOOR_STONE).convert("RGBA").resize((320, 320), Image.Resampling.LANCZOS)

    # Load game reference props scaled cleanly to 200 px/m (hearth ~2.4m=480px, table ~0.8m=160px, barrel ~0.9m=180px, hero 1.7m=340px)
    def load_scaled_h(p: Path, target_h: int) -> Image.Image:
        im = Image.open(p).convert("RGBA")
        im = im.crop(im.getchannel("A").getbbox())
        return im.resize((round(im.width * target_h / im.height), target_h), Image.Resampling.LANCZOS)

    g_hearth = load_scaled_h(GAME_HEARTH, 480)
    g_table = load_scaled_h(GAME_TABLE, 155)
    g_barrel = load_scaled_h(GAME_BARREL, 180)
    chibi_200 = load_scaled_h(CHIBI_PATH, 340)

    # Build hearth + yellow coals composite
    hearth_lit = hearth_im.copy()
    hearth_lit.alpha_composite(coals["forge_coals_yellow"], ((520 - 300) // 2, round(560 * 0.56)))

    items = [
        ("Камин (игра)", g_hearth),
        ("Стол (игра)", g_table),
        ("Бочка (игра)", g_barrel),
        ("Герой 1,7 м", chibi_200),
        ("Горн + угли", hearth_lit),
        ("Наковальня 0,8м", anvil_im),
        ("Бочка 0,9м", quench_im),
        ("Меха 1,05м", bellows_strip.crop((0, 0, 260, 210))),
        ("Точило 1,05м", grind_strip.crop((0, 0, 210, 210))),
    ]

    for row_idx, (bg_lbl, tile) in enumerate([("ТРАВА (terrain-pack-v1)", grass_tile), ("КАМЕННЫЙ ПОЛ (floor_stone)", stone_tile)]):
        y_top = 60 + row_idx * 610
        y_bot = y_top + 595
        for ty in range(y_top, y_bot, 320):
            for tx in range(0, W, 320):
                sh.alpha_composite(tile.crop((0, 0, min(320, W - tx), min(320, y_bot - ty))), (tx, ty))
        d.rectangle([0, y_top, 310, y_top + 32], fill=(28, 26, 24, 210))
        d.text((14, y_top + 6), bg_lbl, font=font, fill=(242, 238, 228, 255))
        gy = y_bot - 42
        d.rectangle([0, gy + 4, W, y_bot], fill=(28, 26, 24, 215))
        cx = 22
        for lbl, im in items:
            sh.alpha_composite(im, (cx, gy - im.height))
            d.text((cx + max(0, (im.width - len(lbl) * 8) // 2), gy + 12), lbl, font=font, fill=(242, 238, 228, 255))
            cx += im.width + 20
        # Draw subtle divider between game props and new smithy props
        div_x = 22 + g_hearth.width + 20 + g_table.width + 20 + g_barrel.width + 10
        d.line([(div_x, y_top + 40), (div_x, gy)], fill=(255, 240, 180, 180), width=2)

    sh.convert("RGB").save(REV / "q1_fixes_comparison.jpg", quality=92)

    # =========================================================================
    # VERIFICATION SHEET 2: FIXED GUARDS + HILTS + DE-SPECKLED COALS + NEW fx_steam & fx_scale
    # =========================================================================
    sh2 = Image.new("RGBA", (1840, 1180), (128, 128, 128, 255))
    d2 = ImageDraw.Draw(sh2)
    d2.rectangle([0, 0, 1840, 56], fill=(38, 36, 34, 255))
    d2.text((22, 14), "THE END · Проверка правок: 3 гарды (без пластинки), 3 рукояти (целые навершия), 4 угля (без ряби), fx_steam и fx_scale", font=tfont, fill=(244, 240, 232, 255))

    # Top-left: 3 guards + 3 hilts + 3 assembled swords on #808080
    b_arm = Image.open(OUT / "blade_arming.png").convert("RGBA")
    b_sab = Image.open(OUT / "blade_sabre.png").convert("RGBA")
    b_flm = Image.open(OUT / "blade_flame.png").convert("RGBA")
    for i, (gn, gim) in enumerate(guards.items()):
        c = gim.crop(gim.getchannel("A").getbbox())
        c.thumbnail((220, 160), Image.Resampling.LANCZOS)
        sh2.alpha_composite(c, (30 + i * 240 + (220 - c.width) // 2, 85 + (150 - c.height) // 2))
        d2.text((65 + i * 240, 242), gn, font=font, fill=(20, 20, 24, 255))
    for i, (hn, him) in enumerate(hilts.items()):
        c = him.crop(him.getchannel("A").getbbox())
        c.thumbnail((140, 180), Image.Resampling.LANCZOS)
        sh2.alpha_composite(c, (60 + i * 240 + (140 - c.width) // 2, 285))
        d2.text((45 + i * 240, 472), hn, font=font, fill=(20, 20, 24, 255))
    for i, (lbl, sw) in enumerate([
        ("arming+bar+leather", assemble_sword(b_arm, guards["guard_bar"], hilts["hilt_leather_brown"])),
        ("sabre+bow+bent",     assemble_sword(b_sab, guards["guard_sabre_bow"], hilts["hilt_sabre_bent"])),
        ("flame+dragon+scale", assemble_sword(b_flm, guards["guard_dragon"], hilts["hilt_scale"])),
    ]):
        c = sw.crop(sw.getchannel("A").getbbox())
        c.thumbnail((180, 410), Image.Resampling.LANCZOS)
        sh2.alpha_composite(c, (790 + i * 195 + (180 - c.width) // 2, 74 + (400 - c.height) // 2))
        d2.text((795 + i * 195, 480), lbl, font=font, fill=(20, 20, 24, 255))

    # Top-right: 4 de-speckled coals
    for i, (cn, cim) in enumerate(coals.items()):
        y = 75 + i * 106
        d2.rectangle([1420, y, 1790, y + 96], fill=(42, 38, 36, 255))
        c_s = cim.resize((220, 88), Image.Resampling.LANCZOS)
        sh2.alpha_composite(c_s, (1430, y + 4))
        d2.text((1660, y + 36), cn.replace("forge_coals_", ""), font=font, fill=(240, 236, 228, 255))

    # Bottom panel 1: fx_steam (all 12 frames over barrel silhouette on dark charcoal)
    d2.rectangle([20, 520, 1820, 810], fill=(32, 30, 30, 255))
    d2.text((34, 528), "fx_steam (12 кадров 384×512 — широкое густое облако над бочкой):", font=load_font(16), fill=(240, 236, 228, 255))
    for f in range(12):
        fr = steam_st.crop((f * 384, 0, (f + 1) * 384, 512))
        fr.thumbnail((142, 235), Image.Resampling.LANCZOS)
        sh2.alpha_composite(fr, (32 + f * 148, 560))

    # Bottom panel 2: fx_scale (6 frames on GRASS left + 6 frames on STONE right!)
    for i in range(6):
        fx = 24 + i * 148
        sh2.alpha_composite(grass_tile.crop((0, 0, 142, 280)), (fx, 860))
        fr = scale_st.crop((i * 320, 0, (i + 1) * 320, 320))
        fr.thumbnail((142, 142), Image.Resampling.LANCZOS)
        sh2.alpha_composite(fr, (fx, 920))
    for i in range(6):
        fx = 940 + i * 148
        sh2.alpha_composite(stone_tile.crop((0, 0, 142, 280)), (fx, 860))
        fr = scale_st.crop((i * 320, 0, (i + 1) * 320, 320))
        fr.thumbnail((142, 142), Image.Resampling.LANCZOS)
        sh2.alpha_composite(fr, (fx, 920))
    d2.rectangle([24, 830, 910, 858], fill=(32, 30, 28, 220))
    d2.text((34, 834), "fx_scale (6 кадров 320×320, крупные чешуйки с рыжим краем) — на ТРАВЕ:", font=font, fill=(242, 238, 228, 255))
    d2.rectangle([940, 830, 1824, 858], fill=(32, 30, 28, 220))
    d2.text((950, 834), "fx_scale (те же 6 кадров) — на КАМЕННОМ ПОЛУ:", font=font, fill=(242, 238, 228, 255))

    sh2.convert("RGB").save(REV / "q1_fixes_details.jpg", quality=92)
    print("Saved q1_fixes_comparison.jpg and q1_fixes_details.jpg")


if __name__ == "__main__":
    main()
