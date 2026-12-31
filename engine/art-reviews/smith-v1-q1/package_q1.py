"""Package all 22 Queue 1 smith-v1 assets (4 pixel-exact coals, 3 stations, 7 blanks/scrap, 9 VFX strips),
merge into smith-v1/manifest.json (game + Asset Composer), run edge checks, and build Queue 1 review sheets."""
from __future__ import annotations

import hashlib
import json
import math
import subprocess
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont
from scipy import ndimage as ndi

REPO = Path(r"C:\theend\engine")
Q1_ROOT = REPO / "art-reviews" / "smith-v1-q1"
SRC = Q1_ROOT / "sources"
REV = Q1_ROOT / "review"
PROBE_SRC = REPO / "art-reviews" / "smith-v1-probe" / "sources"
OUT = REPO / "assets" / "smith-v1"
OUT_COMP = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\smith-v1")
CHECK_EDGES = REPO / "scripts" / "check-sprite-edges.py"
CHIBI_PATH = REPO / "art-reviews" / "telfaren-redrock-prototype" / "native" / "chibi" / "redrock-chibi-scale.png"
FLOOR_STONE = REPO / "assets" / "interiors-v1" / "floor_stone.png"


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


def calibrate_steel(im: Image.Image, target_mean: float = 150.0, is_burnt: bool = False) -> tuple[Image.Image, float]:
    arr = np.asarray(im.convert("RGBA"), dtype="float32")
    r, g, b, a = arr[..., 0], arr[..., 1], arr[..., 2], arr[..., 3]
    fg = a > 40
    luma = 0.299 * r + 0.587 * g + 0.114 * b
    ink = fg & (luma < 50.0)
    steel = fg & ~ink
    if steel.any():
        cur_mean = float(luma[steel].mean())
        if is_burnt:
            # Burnt scrap stays dark charred grey-black (mean ~75)
            nl = np.clip(luma[steel] * (78.0 / max(1.0, cur_mean)), 22.0, 175.0)
        else:
            gain = np.clip(target_mean / max(1.0, cur_mean), 0.85, 1.85)
            nl = luma[steel] * gain
            nl = np.where(nl > 215.0, 215.0 + (nl - 215.0) * 0.35, nl)
            nl = np.clip(nl, 50.0, 236.0)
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


def fit_bottom(im: Image.Image, tw: int, th: int, pad_lr: int = 8, pad_top: int = 6) -> Image.Image:
    bb = im.getchannel("A").getbbox()
    crop = im.crop(bb)
    s = min((tw - pad_lr * 2) / crop.width, (th - pad_top) / crop.height)
    nw, nh = max(1, round(crop.width * s)), max(1, round(crop.height * s))
    rs = crop.resize((nw, nh), Image.Resampling.LANCZOS)
    canv = Image.new("RGBA", (tw, th), (0, 0, 0, 0))
    canv.alpha_composite(rs, ((tw - nw) // 2, th - nh))
    return canv


# =============================================================================
# 1. FOUR PIXEL-EXACT COAL HEAT STATES (300x120)
# =============================================================================
def build_four_coals() -> dict[str, Image.Image]:
    base_yellow = fit_bottom(unmatte_magenta(Image.open(PROBE_SRC / "forge_coals_yellow_v2.png"), keep_largest=True), 300, 120, pad_lr=6, pad_top=4)
    arr = np.asarray(base_yellow, dtype="float32")
    r, g, b, a = arr[..., 0], arr[..., 1], arr[..., 2], arr[..., 3]
    fg = a > 16
    luma = 0.299 * r + 0.587 * g + 0.114 * b

    # Compute smooth core distance inside the coal mound (0 at edge, 1 at center)
    dist = ndi.distance_transform_edt(fg)
    d_norm = dist / max(1.0, float(dist.max()))
    # Original glow intensity (bright warm pixels in yellow source)
    warm = np.clip((r - b) / 180.0, 0.0, 1.0) * np.clip((luma - 55.0) / 180.0, 0.0, 1.0)
    # Dark chunk texture mask (chunks have low luma in yellow source)
    chunk_dark = np.clip((115.0 - luma) / 90.0, 0.0, 1.0)

    # 1) COLD: 0% glowing — dark charcoal-black coal chunks with subtle cool-grey facets
    cold = arr.copy()
    c_val = np.where(warm > 0.2, 30.0 + (luma - 120.0) * 0.16, luma * 0.62 + 12.0)
    c_val = np.clip(c_val, 14.0, 92.0)
    cold[..., 0] = c_val * 0.98
    cold[..., 1] = c_val * 0.98
    cold[..., 2] = c_val * 1.04
    cold[..., 3] = a

    # 2) RED: ~1/3 glowing deep cherry-red in the deepest core
    red = cold.copy()
    red_heat = np.clip((d_norm * 0.55 + warm * 0.65 - 0.56) / 0.42, 0.0, 1.0) * (1.0 - chunk_dark * 0.65)
    red[..., 0] = np.clip(cold[..., 0] * (1 - red_heat) + (185.0 + 60.0 * red_heat) * red_heat, 0, 255)
    red[..., 1] = np.clip(cold[..., 1] * (1 - red_heat) + (28.0 + 48.0 * (red_heat ** 1.6)) * red_heat, 0, 255)
    red[..., 2] = np.clip(cold[..., 2] * (1 - red_heat) + (10.0 + 16.0 * (red_heat ** 2.0)) * red_heat, 0, 255)
    red[..., 3] = a

    # 3) YELLOW: ~2/3 glowing (exact base_yellow!)
    yellow = arr.copy()

    # 4) WHITE: incandescent white-hot everywhere except the outermost black rim chunks!
    white = arr.copy()
    w_heat = np.clip((d_norm * 0.72 + warm * 0.55 - 0.16) / 0.55, 0.0, 1.0) * (1.0 - chunk_dark * 0.42)
    white[..., 0] = np.clip(arr[..., 0] * (1 - w_heat) + 255.0 * w_heat, 0, 255)
    white[..., 1] = np.clip(arr[..., 1] * (1 - w_heat) + (242.0 + 13.0 * w_heat) * w_heat, 0, 255)
    white[..., 2] = np.clip(arr[..., 2] * (1 - w_heat) + (195.0 + 58.0 * (w_heat ** 1.3)) * w_heat, 0, 255)
    white[..., 3] = a

    out = {
        "forge_coals_cold": Image.fromarray(cold.clip(0, 255).round().astype("uint8"), mode="RGBA"),
        "forge_coals_red": Image.fromarray(red.clip(0, 255).round().astype("uint8"), mode="RGBA"),
        "forge_coals_yellow": base_yellow,
        "forge_coals_white": Image.fromarray(white.clip(0, 255).round().astype("uint8"), mode="RGBA"),
    }
    # Assert 100.0% pixel-exact identical alpha contour across all 4!
    ref_a = np.asarray(out["forge_coals_yellow"])[..., 3]
    for k, im in out.items():
        assert np.array_equal(np.asarray(im)[..., 3], ref_a), f"Coal contour mismatch on {k}!"
    return out


# =============================================================================
# 2. ANIMATED SMITHY STATIONS: forge_bellows (8x 360x300) & grindstone (6x 280x280)
# =============================================================================
def build_bellows_strip(src_path: Path) -> Image.Image:
    base = fit_bottom(unmatte_magenta(Image.open(src_path), keep_largest=True), 360, 300, pad_lr=12, pad_top=14)
    arr = np.asarray(base)
    fw, fh = 360, 300
    n_frames = 8
    strip = Image.new("RGBA", (fw * n_frames, fh), (0, 0, 0, 0))
    # Keep bottom stand (y >= 205) anchored; smoothly compress upper bellows + lever (y < 205) down and back up!
    anchor_y = 205
    for f in range(n_frames):
        # Smooth loop: 0 (open) -> 1 (compressed at f=4) -> 0 (open)
        t = 0.5 - 0.5 * math.cos(2.0 * math.pi * f / n_frames)
        # Compress top section vertically by up to 24% while anchoring at anchor_y
        top = base.crop((0, 0, fw, anchor_y))
        bot = base.crop((0, anchor_y, fw, fh))
        new_top_h = max(40, round(anchor_y * (1.0 - 0.24 * t)))
        top_s = top.resize((fw, new_top_h), Image.Resampling.LANCZOS)
        frame = Image.new("RGBA", (fw, fh), (0, 0, 0, 0))
        frame.alpha_composite(bot, (0, anchor_y))
        frame.alpha_composite(top_s, (0, anchor_y - new_top_h))
        strip.alpha_composite(frame, (f * fw, 0))
    return strip


def build_grindstone_strip(src_path: Path) -> Image.Image:
    base = fit_bottom(unmatte_magenta(Image.open(src_path), keep_largest=True), 280, 280, pad_lr=10, pad_top=10)
    arr = np.asarray(base)
    fw, fh = 280, 280
    n_frames = 6
    # Detect bright neutral sandstone wheel pixels in upper 62% of sprite (strictly excluding dark iron crank/axle!)
    r, g, b, a = arr[..., 0].astype("float32"), arr[..., 1].astype("float32"), arr[..., 2].astype("float32"), arr[..., 3]
    sat = np.maximum(np.maximum(r, g), b) - np.minimum(np.minimum(r, g), b)
    luma = 0.299 * r + 0.587 * g + 0.114 * b
    yy, xx = np.mgrid[0:fh, 0:fw]
    stone = (a > 128) & (sat < 30) & (luma > 105) & (yy < int(fh * 0.62))
    # Keep only the largest connected stone wheel component
    slbl, sn = ndi.label(stone)
    if sn > 0:
        scnts = np.bincount(slbl.ravel())
        stone = slbl == (1 + int(np.argmax(scnts[1:])))
    ys, xs = np.where(stone)
    cx, cy = (float(xs.mean()), float(ys.mean())) if len(xs) > 100 else (fw * 0.48, fh * 0.34)
    # Build subtle rotating stone-grain speckles & radial wear marks strictly INSIDE the clean stone mask (no ghost crank!)
    rng = np.random.default_rng(77)
    ang_grid = np.arctan2(yy - cy, xx - cx)
    rad_grid = np.hypot(xx - cx, yy - cy)
    # 12 subtle radial stone grain striations + pores that visibly spin clockwise each frame
    strip = Image.new("RGBA", (fw * n_frames, fh), (0, 0, 0, 0))
    for f in range(n_frames):
        fa = arr.copy()
        phase = f * (2.0 * math.pi / n_frames)
        # Rotating surface grain modulation strictly inside stone pixels
        wave = (
            np.sin(ang_grid * 6.0 - phase) * 0.55
            + np.sin(ang_grid * 12.0 - phase * 2.0 + rad_grid * 0.18) * 0.45
        )
        # Subtle stone chips/speckles along the wheel face rotating cleanly
        delta = np.zeros((fh, fw), dtype="float32")
        delta[stone] = wave[stone] * 14.0
        for c in range(3):
            fa[..., c] = np.clip(fa[..., c].astype("float32") + delta, 0, 255).astype("uint8")
        # Also draw 2 subtle rotating sandstone notch marks along the outer wheel edge
        fr_im = Image.fromarray(fa, mode="RGBA")
        fd = ImageDraw.Draw(fr_im)
        for k in range(4):
            a_mark = phase + k * (math.pi / 2.0)
            mx = cx + math.cos(a_mark) * 32.0
            my = cy + math.sin(a_mark) * 32.0
            if 0 <= int(my) < fh and 0 <= int(mx) < fw and stone[int(my), int(mx)]:
                fd.ellipse([mx - 3, my - 2, mx + 3, my + 2], fill=(108, 104, 98, 150))
        fa = np.asarray(fr_im).copy()
        # Subtle 3px vertical bob on the bottom foot pedal (y > 228) in sync with wheel spin
        dy = round(3.0 * math.sin(2.0 * math.pi * f / n_frames))
        if dy != 0:
            ped = fa[228:, :, :].copy()
            fa[228:, :, :] = 0
            if dy > 0:
                fa[228 + dy:, :, :] = ped[:-dy, :, :]
            else:
                fa[228:fh + dy, :, :] = ped[-dy:, :, :]
        strip.alpha_composite(Image.fromarray(fa, mode="RGBA"), (f * fw, 0))
    return strip


# =============================================================================
# 3. PART 6: BLANKS & SCRAP (320x1200, joint [160, 1100])
# =============================================================================
def place_blank(src_path: Path, length_px: int, target_w: int, is_burnt: bool = False) -> tuple[Image.Image, float]:
    raw = unmatte_magenta(Image.open(src_path), keep_largest=True)
    bb = raw.getchannel("A").getbbox()
    crop = raw.crop(bb)
    s = min((target_w * 1.45) / crop.width, length_px / crop.height)
    nw, nh = max(32, min(260, round(crop.width * s))), length_px
    rs = crop.resize((nw, nh), Image.Resampling.LANCZOS)
    rs, sm = calibrate_steel(rs, target_mean=148.0, is_burnt=is_burnt)
    ra = np.asarray(rs.getchannel("A"))
    bot_xs = np.where(ra[max(0, rs.height - 60):rs.height] > 25)[1]
    cx = float(bot_xs.mean()) if len(bot_xs) else rs.width / 2.0

    canv = Image.new("RGBA", (320, 1200), (0, 0, 0, 0))
    # Tang stub down to 1140 for tongs/alignment
    d = ImageDraw.Draw(canv)
    d.rectangle([150, 1098, 170, 1140], fill=(95, 95, 95, 255))
    canv.alpha_composite(rs, (round(160 - cx), 1104 - rs.height))
    return canv, sm


# =============================================================================
# 4. PART 9: 9 PROCEDURAL PAINTERLY FORGING VFX STRIPS (hit point = [W/2, H*2/3])
# =============================================================================
def draw_glow(canv: Image.Image, cx: float, cy: float, radius: float, rgb: tuple[int, int, int], alpha: float) -> None:
    if radius < 1 or alpha <= 0.01:
        return
    r = int(math.ceil(radius))
    x0, y0 = max(0, int(cx) - r), max(0, int(cy) - r)
    x1, y1 = min(canv.width, int(cx) + r + 1), min(canv.height, int(cy) + r + 1)
    if x1 <= x0 or y1 <= y0:
        return
    yy, xx = np.mgrid[y0:y1, x0:x1]
    d = np.hypot(xx - cx, yy - cy) / max(1.0, radius)
    fall = np.clip(1.0 - d, 0.0, 1.0) ** 2.2 * alpha
    patch = np.zeros((y1 - y0, x1 - x0, 4), dtype="uint8")
    patch[..., 0] = rgb[0]
    patch[..., 1] = rgb[1]
    patch[..., 2] = rgb[2]
    patch[..., 3] = np.clip(fall * 255.0, 0, 255).astype("uint8")
    canv.alpha_composite(Image.fromarray(patch, mode="RGBA"), (x0, y0))


def build_vfx_strips() -> dict[str, tuple[Image.Image, int, int, int, int, bool]]:
    """Return {name: (strip_im, fw, fh, frames, fps, loop)} with hit/origin strictly at [fw//2, int(fh*2/3)]."""
    res = {}

    # 1. fx_strike: 8 frames 320x320, orange sparks fanning out
    fw, fh, nf = 320, 320, 8
    ox, oy = fw // 2, round(fh * 2 / 3)
    rng = np.random.default_rng(101)
    sparks = [(rng.uniform(-math.pi * 0.92, -math.pi * 0.08), rng.uniform(90, 210), rng.uniform(2.0, 4.2)) for _ in range(34)]
    st = Image.new("RGBA", (fw * nf, fh), (0, 0, 0, 0))
    for f in range(nf):
        t = f / (nf - 1)
        fr = Image.new("RGBA", (fw, fh), (0, 0, 0, 0))
        if f < 4:
            draw_glow(fr, ox, oy, 58 * (1 - t * 1.4), (255, 160, 45), 0.72 * (1 - t * 1.5))
            draw_glow(fr, ox, oy, 24 * (1 - t * 1.5), (255, 240, 180), 0.90 * (1 - t * 1.6))
        d = ImageDraw.Draw(fr)
        for ang, spd, sz in sparks:
            tt = min(1.0, t * 1.15)
            x = ox + math.cos(ang) * spd * tt
            y = oy + math.sin(ang) * spd * tt + 68 * (tt ** 2)
            px = ox + math.cos(ang) * spd * max(0.0, tt - 0.14)
            py = oy + math.sin(ang) * spd * max(0.0, tt - 0.14) + 68 * (max(0.0, tt - 0.14) ** 2)
            al = int(255 * max(0.0, 1.0 - (t ** 1.4)))
            if al > 10:
                d.line([(px, py), (x, y)], fill=(255, 130, 25, al), width=max(2, round(sz)))
                d.ellipse([x - sz, y - sz, x + sz, y + sz], fill=(255, 235, 145, al))
        st.alpha_composite(fr, (f * fw, 0))
    res["fx_strike"] = (st, fw, fh, nf, 16, False)

    # 2. fx_perfect: 10 frames 384x384, golden sparks + bright crisp flash + shockwave ring
    fw, fh, nf = 384, 384, 10
    ox, oy = fw // 2, round(fh * 2 / 3)
    rng = np.random.default_rng(202)
    sparks = [(rng.uniform(-math.pi * 0.98, -math.pi * 0.02), rng.uniform(110, 250), rng.uniform(2.4, 4.8)) for _ in range(44)]
    st = Image.new("RGBA", (fw * nf, fh), (0, 0, 0, 0))
    for f in range(nf):
        t = f / (nf - 1)
        fr = Image.new("RGBA", (fw, fh), (0, 0, 0, 0))
        if f < 5:
            fl = math.sin(math.pi * (f + 0.5) / 5.0)
            draw_glow(fr, ox, oy, 95 * (0.5 + t), (255, 210, 65), 0.85 * fl)
            draw_glow(fr, ox, oy, 42 * (0.6 + t), (255, 252, 220), 0.95 * fl)
        d = ImageDraw.Draw(fr)
        # Expanding golden ring
        if 0 < f < 7:
            rad = 22 + 120 * (f / 6.0)
            ra = int(210 * (1.0 - f / 7.0))
            d.ellipse([ox - rad, oy - rad * 0.72, ox + rad, oy + rad * 0.72], outline=(255, 225, 110, ra), width=max(2, 6 - f))
        for ang, spd, sz in sparks:
            x = ox + math.cos(ang) * spd * t
            y = oy + math.sin(ang) * spd * t + 55 * (t ** 2)
            px = ox + math.cos(ang) * spd * max(0.0, t - 0.13)
            py = oy + math.sin(ang) * spd * max(0.0, t - 0.13) + 55 * (max(0.0, t - 0.13) ** 2)
            al = int(255 * max(0.0, 1.0 - (t ** 1.3)))
            if al > 10:
                d.line([(px, py), (x, y)], fill=(255, 198, 42, al), width=max(2, round(sz)))
                d.ellipse([x - sz, y - sz, x + sz, y + sz], fill=(255, 250, 195, al))
        st.alpha_composite(fr, (f * fw, 0))
    res["fx_perfect"] = (st, fw, fh, nf, 18, False)

    # 3. fx_cold: 6 frames 320x320, dull grey crumbs/chips, NO fire
    fw, fh, nf = 320, 320, 6
    ox, oy = fw // 2, round(fh * 2 / 3)
    rng = np.random.default_rng(303)
    crumbs = [(rng.uniform(-math.pi * 0.9, -math.pi * 0.1), rng.uniform(55, 145), rng.integers(3, 8), rng.integers(80, 145)) for _ in range(26)]
    st = Image.new("RGBA", (fw * nf, fh), (0, 0, 0, 0))
    for f in range(nf):
        t = f / (nf - 1)
        fr = Image.new("RGBA", (fw, fh), (0, 0, 0, 0))
        d = ImageDraw.Draw(fr)
        for ang, spd, sz, gval in crumbs:
            x = ox + math.cos(ang) * spd * t
            y = oy + math.sin(ang) * spd * t + 95 * (t ** 2)
            al = int(245 * max(0.0, 1.0 - t * 0.9))
            d.polygon([(x - sz, y), (x, y - sz * 0.8), (x + sz, y + 1), (x - 1, y + sz * 0.9)], fill=(int(gval), int(gval), int(gval), al), outline=(35, 35, 38, al))
        st.alpha_composite(fr, (f * fw, 0))
    res["fx_cold"] = (st, fw, fh, nf, 14, False)

    # 4. fx_burning: 8 frames 320x320 LOOP, spiky white-hot burning metal sparks
    fw, fh, nf = 320, 320, 8
    ox, oy = fw // 2, round(fh * 2 / 3)
    rng = np.random.default_rng(404)
    jets = [(rng.uniform(-math.pi * 0.95, -math.pi * 0.05), rng.uniform(75, 165), rng.uniform(0, 1)) for _ in range(28)]
    st = Image.new("RGBA", (fw * nf, fh), (0, 0, 0, 0))
    for f in range(nf):
        fr = Image.new("RGBA", (fw, fh), (0, 0, 0, 0))
        draw_glow(fr, ox, oy, 46, (255, 248, 225), 0.72)
        d = ImageDraw.Draw(fr)
        for ang, spd, ph in jets:
            t = (f / nf + ph) % 1.0
            x = ox + math.cos(ang) * spd * t
            y = oy + math.sin(ang) * spd * t + 35 * (t ** 2)
            px = ox + math.cos(ang) * spd * max(0.0, t - 0.16)
            py = oy + math.sin(ang) * spd * max(0.0, t - 0.16) + 35 * (max(0.0, t - 0.16) ** 2)
            al = int(255 * math.sin(math.pi * t))
            if al > 12:
                d.line([(px, py), (x, y)], fill=(255, 250, 232, al), width=3)
                # Spiky star-branch tip characteristic of burning steel!
                if t > 0.35:
                    for da in (-0.7, 0.0, 0.7):
                        bx = x + math.cos(ang + da) * 14
                        by = y + math.sin(ang + da) * 14
                        d.line([(x, y), (bx, by)], fill=(255, 255, 255, al), width=2)
        st.alpha_composite(fr, (f * fw, 0))
    res["fx_burning"] = (st, fw, fh, nf, 16, True)

    # 5. fx_scale: 6 frames 320x320, black forge scale flakes flying off
    fw, fh, nf = 320, 320, 6
    ox, oy = fw // 2, round(fh * 2 / 3)
    rng = np.random.default_rng(505)
    flakes = [(rng.uniform(-math.pi * 0.92, -math.pi * 0.08), rng.uniform(70, 170), rng.integers(5, 11), rng.uniform(0, 6.28)) for _ in range(28)]
    st = Image.new("RGBA", (fw * nf, fh), (0, 0, 0, 0))
    for f in range(nf):
        t = f / (nf - 1)
        fr = Image.new("RGBA", (fw, fh), (0, 0, 0, 0))
        d = ImageDraw.Draw(fr)
        for ang, spd, sz, rot0 in flakes:
            x = ox + math.cos(ang) * spd * t
            y = oy + math.sin(ang) * spd * t + 115 * (t ** 2)
            a0 = rot0 + t * 5.0
            al = int(250 * max(0.0, 1.0 - t * 0.85))
            pts = [
                (x + math.cos(a0) * sz, y + math.sin(a0) * sz * 0.55),
                (x + math.cos(a0 + 1.6) * sz * 0.7, y + math.sin(a0 + 1.6) * sz * 0.6),
                (x + math.cos(a0 + 3.2) * sz, y + math.sin(a0 + 3.2) * sz * 0.55),
                (x + math.cos(a0 + 4.8) * sz * 0.6, y + math.sin(a0 + 4.8) * sz * 0.5),
            ]
            d.polygon(pts, fill=(32, 30, 32, al), outline=(72, 68, 70, al))
        st.alpha_composite(fr, (f * fw, 0))
    res["fx_scale"] = (st, fw, fh, nf, 14, False)

    # 6. fx_alloy: 12 frames 384x384, strictly NEUTRAL-WHITE light wave (game tints it!)
    fw, fh, nf = 384, 384, 12
    ox, oy = fw // 2, round(fh * 2 / 3)
    rng = np.random.default_rng(606)
    motes = [(rng.uniform(0, 2 * math.pi), rng.uniform(55, 165), rng.uniform(2.5, 5.5)) for _ in range(36)]
    st = Image.new("RGBA", (fw * nf, fh), (0, 0, 0, 0))
    for f in range(nf):
        t = f / (nf - 1)
        env = math.sin(math.pi * t)
        fr = Image.new("RGBA", (fw, fh), (0, 0, 0, 0))
        draw_glow(fr, ox, oy, 30 + 135 * t, (255, 255, 255), 0.78 * env)
        d = ImageDraw.Draw(fr)
        for k in (0.0, 0.22):
            tt = max(0.0, min(1.0, (t - k) / (1.0 - k)))
            if tt > 0:
                rad = 18 + 155 * tt
                ra = int(230 * (1.0 - tt))
                d.ellipse([ox - rad, oy - rad * 0.68, ox + rad, oy + rad * 0.68], outline=(255, 255, 255, ra), width=max(2, round(7 * (1 - tt))))
        for ang, spd, sz in motes:
            x = ox + math.cos(ang) * spd * t
            y = oy + math.sin(ang) * spd * t * 0.72 - 35 * t
            al = int(245 * env)
            if al > 8:
                d.ellipse([x - sz, y - sz, x + sz, y + sz], fill=(255, 255, 255, al))
        st.alpha_composite(fr, (f * fw, 0))
    res["fx_alloy"] = (st, fw, fh, nf, 18, False)

    # 7. fx_steam: 12 frames 384x512, rising white steam column over water barrel
    fw, fh, nf = 384, 512, 12
    ox, oy = fw // 2, round(fh * 2 / 3)
    rng = np.random.default_rng(707)
    puffs = [(rng.uniform(-42, 42), rng.uniform(0.0, 0.35), rng.uniform(220, 320), rng.uniform(24, 48)) for _ in range(28)]
    st = Image.new("RGBA", (fw * nf, fh), (0, 0, 0, 0))
    for f in range(nf):
        t = f / (nf - 1)
        fr = Image.new("RGBA", (fw, fh), (0, 0, 0, 0))
        for dx0, delay, rise, r0 in puffs:
            lt = (t - delay) / max(0.2, 1.0 - delay)
            if lt <= 0 or lt >= 1.0:
                continue
            env = math.sin(math.pi * lt)
            cx = ox + dx0 * (0.4 + 1.15 * lt) + 12 * math.sin(lt * 5.0 + dx0)
            cy = oy - rise * lt
            rad = r0 * (0.65 + 1.35 * lt)
            draw_glow(fr, cx, cy, rad, (238, 242, 246), 0.44 * env)
        st.alpha_composite(fr, (f * fw, 0))
    res["fx_steam"] = (st, fw, fh, nf, 14, False)

    # 8. fx_oil: 10 frames 384x512, oil quench flare: low flame + black smoke
    fw, fh, nf = 384, 512, 10
    ox, oy = fw // 2, round(fh * 2 / 3)
    rng = np.random.default_rng(808)
    smokes = [(rng.uniform(-45, 45), rng.uniform(0.05, 0.35), rng.uniform(210, 310), rng.uniform(28, 54)) for _ in range(26)]
    flames = [(rng.uniform(-52, 52), rng.uniform(55, 130), rng.uniform(20, 42)) for _ in range(16)]
    st = Image.new("RGBA", (fw * nf, fh), (0, 0, 0, 0))
    for f in range(nf):
        t = f / (nf - 1)
        fr = Image.new("RGBA", (fw, fh), (0, 0, 0, 0))
        # Dark billowing black smoke rising above
        for dx0, delay, rise, r0 in smokes:
            lt = (t - delay) / max(0.2, 1.0 - delay)
            if lt <= 0 or lt >= 1.0:
                continue
            env = math.sin(math.pi * lt)
            cx = ox + dx0 * (0.5 + 1.1 * lt)
            cy = oy - 25 - rise * lt
            draw_glow(fr, cx, cy, r0 * (0.7 + 1.2 * lt), (28, 26, 26), 0.65 * env)
        # Low orange-amber oil flame flare at base (peaks early f=1..4)
        if f < 7:
            fl_env = math.sin(math.pi * (f + 0.5) / 7.0)
            draw_glow(fr, ox, oy - 12, 72, (245, 110, 20), 0.78 * fl_env)
            for dx0, rise, r0 in flames:
                cx = ox + dx0 * (0.6 + 0.4 * (f / 6.0))
                cy = oy - rise * (0.35 + 0.65 * fl_env)
                draw_glow(fr, cx, cy, r0 * fl_env, (255, 168, 35), 0.62 * fl_env)
                draw_glow(fr, cx, cy + 8, r0 * 0.55 * fl_env, (255, 240, 145), 0.72 * fl_env)
        st.alpha_composite(fr, (f * fw, 0))
    res["fx_oil"] = (st, fw, fh, nf, 16, False)

    # 9. fx_grind: 6 frames 320x240 LOOP, continuous stream of sparks shooting right
    fw, fh, nf = 320, 240, 6
    ox, oy = fw // 2, round(fh * 2 / 3)
    rng = np.random.default_rng(909)
    stream = [(rng.uniform(-0.32, 0.28), rng.uniform(95, 165), rng.uniform(0, 1), rng.uniform(1.8, 3.6)) for _ in range(32)]
    st = Image.new("RGBA", (fw * nf, fh), (0, 0, 0, 0))
    for f in range(nf):
        fr = Image.new("RGBA", (fw, fh), (0, 0, 0, 0))
        draw_glow(fr, ox, oy, 28, (255, 185, 55), 0.68)
        d = ImageDraw.Draw(fr)
        for ang, spd, ph, sz in stream:
            t = (f / nf + ph) % 1.0
            x = ox + math.cos(ang) * spd * t
            y = oy + math.sin(ang) * spd * t + 24 * (t ** 2)
            px = ox + math.cos(ang) * spd * max(0.0, t - 0.18)
            py = oy + math.sin(ang) * spd * max(0.0, t - 0.18) + 24 * (max(0.0, t - 0.18) ** 2)
            al = int(255 * (1.0 - t * 0.85))
            if al > 12:
                d.line([(px, py), (x, y)], fill=(255, 148, 28, al), width=max(2, round(sz)))
                d.ellipse([x - sz * 0.8, y - sz * 0.8, x + sz * 0.8, y + sz * 0.8], fill=(255, 242, 165, al))
        st.alpha_composite(fr, (f * fw, 0))
    res["fx_grind"] = (st, fw, fh, nf, 18, True)

    return res


def main() -> None:
    OUT.mkdir(parents=True, exist_ok=True)
    OUT_COMP.mkdir(parents=True, exist_ok=True)
    REV.mkdir(parents=True, exist_ok=True)

    # Load existing probe manifest and merge cleanly (replace any re-saved IDs, keep all 17 probe items!)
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

    # --- 1. 4 COALS (pixel-exact 300x120) ---
    coals = build_four_coals()
    for nm, im in coals.items():
        save_asset(nm, im, [150, 120], "forge", pixelsPerMetre=200, worldWidth=1.5)
        print(f"[COALS] {nm:20s} {im.size} (pixel-exact contour verified)")

    # --- 2. 3 SMITHY STATIONS ---
    quench_im = fit_bottom(unmatte_magenta(Image.open(SRC / "quench_water.png"), keep_largest=True), 240, 260, pad_lr=10, pad_top=10)
    bellows_strip = build_bellows_strip(SRC / "forge_bellows.png")
    grind_strip = build_grindstone_strip(SRC / "grindstone.png")

    save_asset("quench_water", quench_im, [120, 260], "forge", pixelsPerMetre=200, worldWidth=1.2)
    save_asset("forge_bellows", bellows_strip, [180, 300], "forge", pixelsPerMetre=200, frameWidth=360, frameHeight=300, frames=8, fps=10, loop=True)
    save_asset("grindstone", grind_strip, [140, 280], "forge", pixelsPerMetre=200, frameWidth=280, frameHeight=280, frames=6, fps=12, loop=True)
    print(f"[STATN] quench_water={quench_im.size} forge_bellows={bellows_strip.size} (8f) grindstone={grind_strip.size} (6f)")

    # --- 3. 7 BLANKS & SCRAP (320x1200) ---
    blank_specs = [
        ("blank_bar",     300, 95, False),
        ("blank_drawn",   460, 82, False),
        ("blank_rough",   640, 74, False),  # 80 cm
        ("blank_folded",  380, 92, False),
        ("scrap_bent",    540, 120, False),
        ("scrap_cracked", 580, 76, False),
        ("scrap_burnt",   540, 78, True),
    ]
    blanks = {}
    for nm, lpx, tw, burnt in blank_specs:
        im, sm = place_blank(SRC / f"{nm}.png", lpx, tw, is_burnt=burnt)
        blanks[nm] = im
        save_asset(nm, im, [160, 1100], "blank", check_edge=True, tangBottomY=1140, pixelsPerCm=8)
        print(f"[BLANK] {nm:16s} {im.size} | steel_mean={sm:.1f}")

    # --- 4. 9 VFX STRIPS ---
    vfx = build_vfx_strips()
    for nm, (strip, fw, fh, nf, fps, lp) in vfx.items():
        save_asset(nm, strip, [fw // 2, round(fh * 2 / 3)], "vfx", frameWidth=fw, frameHeight=fh, frames=nf, fps=fps, loop=lp)
        print(f"[VFX  ] {nm:14s} {strip.size} ({nf}f x {fw}x{fh}, {fps}fps, loop={lp})")

    # Save updated manifest.json
    manifest["name"] = "THE END · Кузня (проба + очередь 1)"
    manifest["status"] = "q1-for-author-review"
    manifest["assets"] = list(by_id.values())
    payload = (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    man_path.write_bytes(payload)
    (OUT_COMP / "manifest.json").write_bytes(payload)

    # Edge audit on all 7 blanks/scrap
    r = subprocess.run([sys.executable, str(CHECK_EDGES), *edge_files], capture_output=True, text=True)
    print("check-sprite-edges RC:", r.returncode)
    print(r.stdout)

    # =========================================================================
    # REVIEW SHEET 1: 4 COALS + 3 STATIONS ON floor_stone + 7 BLANKS/SCRAP
    # =========================================================================
    font = load_font(15)
    tfont = load_font(22)
    sh1 = Image.new("RGBA", (1840, 1180), (128, 128, 128, 255))
    d1 = ImageDraw.Draw(sh1)
    d1.rectangle([0, 0, 1840, 56], fill=(38, 36, 34, 255))
    d1.text((22, 14), "THE END · Кузня · Очередь 1 (лист 1): угли (4 цвета, один контур), меха/бочка/точило на floor_stone, заготовки и брак (часть 6)", font=tfont, fill=(242, 238, 230, 255))

    # Top row: 4 coals side by side
    d1.text((24, 68), "Угли 300×120 (контур совпадает точка в точку):", font=load_font(17), fill=(20, 20, 24, 255))
    for i, (cn, cim) in enumerate(coals.items()):
        x = 30 + i * 330
        d1.rectangle([x - 4, 100, x + 304, 224], fill=(42, 38, 36, 255))
        sh1.alpha_composite(cim, (x, 102))
        d1.text((x + 60, 230), cn, font=font, fill=(20, 20, 24, 255))

    # Middle-left panel: Stations on floor_stone next to 1.7m hero
    fl = Image.open(FLOOR_STONE).convert("RGBA").resize((300, 300), Image.Resampling.LANCZOS)
    for ty in range(270, 650, 300):
        for tx in range(24, 1816, 300):
            sh1.alpha_composite(fl.crop((0, 0, min(300, 1816 - tx), min(300, 650 - ty))), (tx, ty))
    gy = 610
    chibi = Image.open(CHIBI_PATH).convert("RGBA")
    chibi = chibi.crop(chibi.getchannel("A").getbbox())
    ch_h = 340
    ch_200 = chibi.resize((round(chibi.width * ch_h / chibi.height), ch_h), Image.Resampling.LANCZOS)
    sh1.alpha_composite(ch_200, (55, gy - ch_200.height))
    sh1.alpha_composite(quench_im, (275, gy - quench_im.height))
    # Bellows frame 0 (open) & frame 4 (compressed)
    sh1.alpha_composite(bellows_strip.crop((0, 0, 360, 300)), (545, gy - 300))
    sh1.alpha_composite(bellows_strip.crop((360 * 4, 0, 360 * 5, 300)), (915, gy - 300))
    # Grindstone frame 0 & frame 3
    sh1.alpha_composite(grind_strip.crop((0, 0, 280, 280)), (1290, gy - 280))
    sh1.alpha_composite(grind_strip.crop((280 * 3, 0, 280 * 4, 280)), (1540, gy - 280))
    d1.rectangle([24, 616, 1816, 650], fill=(32, 30, 28, 220))
    d1.text((80, 624), "Герой (1,7 м)", font=font, fill=(240, 236, 228, 255))
    d1.text((315, 624), "quench_water (240×260)", font=font, fill=(240, 236, 228, 255))
    d1.text((620, 624), "forge_bellows (к.0 раскрыты)", font=font, fill=(240, 236, 228, 255))
    d1.text((990, 624), "forge_bellows (к.4 сжаты)", font=font, fill=(240, 236, 228, 255))
    d1.text((1340, 624), "grindstone (к.0)", font=font, fill=(240, 236, 228, 255))
    d1.text((1590, 624), "grindstone (к.3)", font=font, fill=(240, 236, 228, 255))

    # Bottom row: all 7 blanks & scrap on #808080 grey
    d1.text((24, 668), "Часть 6 — Заготовки и брак (320×1200, стык [160, 1100]) на среднем сером #808080:", font=load_font(17), fill=(20, 20, 24, 255))
    for i, (bn, bim) in enumerate(blanks.items()):
        x = 40 + i * 255
        bb = bim.getchannel("A").getbbox()
        bc = bim.crop(bb)
        bc.thumbnail((210, 410), Image.Resampling.LANCZOS)
        sh1.alpha_composite(bc, (x + (210 - bc.width) // 2, 1120 - bc.height))
        d1.text((x + 40, 1134), bn, font=font, fill=(20, 20, 24, 255))
    sh1.convert("RGB").save(REV / "q1_coals_stations_blanks.jpg", quality=92)

    # =========================================================================
    # REVIEW SHEET 2: ALL 9 VFX STRIPS (frames side-by-side on dark bg)
    # =========================================================================
    sh2 = Image.new("RGBA", (1840, 1520), (26, 24, 24, 255))
    d2 = ImageDraw.Draw(sh2)
    d2.rectangle([0, 0, 1840, 56], fill=(42, 38, 36, 255))
    d2.text((22, 14), "THE END · Кузня · Очередь 1 (лист 2): все 9 лент эффектов (часть 9, точка удара — середина нижней трети)", font=tfont, fill=(242, 238, 230, 255))
    row_h = 158
    for r_i, (nm, (strip, fw, fh, nf, fps, lp)) in enumerate(vfx.items()):
        ry = 68 + r_i * row_h
        d2.text((20, ry + 56), f"{nm}\n{nf}к · {fw}×{fh}\n{fps} fps" + ("\nпо кругу" if lp else ""), font=load_font(14), fill=(225, 220, 212, 255))
        cell_w = min(132, (1620 // nf) - 4)
        for f in range(nf):
            fr = strip.crop((f * fw, 0, (f + 1) * fw, fh))
            fr_s = fr.copy()
            fr_s.thumbnail((cell_w, row_h - 14), Image.Resampling.LANCZOS)
            fx = 190 + f * (cell_w + 4) + (cell_w - fr_s.width) // 2
            fy = ry + (row_h - 10 - fr_s.height) // 2
            d2.rectangle([190 + f * (cell_w + 4), ry + 4, 190 + f * (cell_w + 4) + cell_w, ry + row_h - 8], outline=(58, 54, 52, 255))
            sh2.alpha_composite(fr_s, (fx, fy))
    sh2.convert("RGB").save(REV / "q1_vfx_strips.jpg", quality=92)
    print("Saved Queue 1 review sheets to", REV)


if __name__ == "__main__":
    main()
