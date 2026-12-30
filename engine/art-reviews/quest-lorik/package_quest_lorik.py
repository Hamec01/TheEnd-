"""Slice, unmatte, compose Milesana's 10 special animation strips, verify, and package quest-lorik/delivery."""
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
ROOT = REPO / "art-reviews" / "quest-lorik"
SRC = ROOT / "sources"
OUT = ROOT / "delivery"
REV = ROOT / "review"
CHECK_EDGES = REPO / "scripts" / "check-sprite-edges.py"


def sha256_file(p: Path) -> str:
    return hashlib.sha256(p.read_bytes()).hexdigest()


def load_font(size: int = 16):
    for p in (r"C:\Windows\Fonts\segoeui.ttf", r"C:\Windows\Fonts\arial.ttf"):
        if Path(p).exists():
            return ImageFont.truetype(p, size)
    return ImageFont.load_default()


def unmatte_magenta(im: Image.Image, keep_largest: bool = False, warm_sand: bool = False) -> Image.Image:
    rgb = np.asarray(im.convert("RGB"), dtype="float32")
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    mag = np.minimum(r, b) - g

    is_mag = (mag > 48.0) & (r > 125.0) & (b > 125.0)
    if warm_sand:
        warm = (r > b + 35.0) & (g > b + 10.0)
        bg = ((mag > 22.0) & (b > 95.0) & (b > g - 20.0)) & ~warm
    else:
        bg = is_mag.copy()

    fg = ~bg
    fringe = fg & ndi.binary_dilation(bg, iterations=2) & (mag > 14.0)
    fg = fg & ~fringe

    lbls, n = ndi.label(fg)
    if n > 0:
        cnts = np.bincount(lbls.ravel())
        if keep_largest and n > 1:
            mx = int(cnts[1:].max())
            fg = fg & (cnts[lbls] >= max(100, int(mx * 0.04)))
        else:
            fg = fg & (cnts[lbls] >= 35)
    bg = ~fg

    dist = ndi.distance_transform_edt(fg)
    alpha = np.clip(dist / (4.5 if warm_sand else 1.5), 0.0, 1.0)
    alpha[bg] = 0.0

    clean = rgb.copy()
    rim = fg & (dist <= (14.0 if warm_sand else 3.5))
    if rim.any():
        spill = np.maximum(0.0, np.minimum(clean[..., 0], clean[..., 2]) - clean[..., 1])
        ms = rim & (spill > 5.0)
        clean[ms, 0] = np.minimum(clean[ms, 0], clean[ms, 1] + 5.0)
        clean[ms, 2] = np.minimum(clean[ms, 2], clean[ms, 1] + 5.0)
        if warm_sand:
            wp = rim & (clean[..., 0] > 165.0) & (clean[..., 2] > clean[..., 1] * 0.65)
            clean[wp, 2] = np.minimum(clean[wp, 2], clean[wp, 1] * 0.55)

    a_u8 = (alpha * 255.0).round().clip(0, 255).astype("uint8")
    a_u8[a_u8 < 16] = 0
    clear = a_u8 == 0
    if clear.any() and (~clear).any():
        iy, ix = ndi.distance_transform_edt(a_u8 < 128, return_distances=False, return_indices=True)
        clean[clear] = clean[iy[clear], ix[clear]]
    return Image.fromarray(np.dstack((clean.clip(0, 255).round().astype("uint8"), a_u8)), mode="RGBA")


def black_to_alpha(im: Image.Image) -> Image.Image:
    """Convert luminous spell VFX on pure black (#000000) into crisp transparent RGBA."""
    rgb = np.asarray(im.convert("RGB"), dtype="float32")
    mx = rgb.max(axis=-1)
    # Soft threshold so pure black becomes alpha 0 while bright golden-green light stays vivid
    alpha = np.clip((mx - 10.0) / 215.0, 0.0, 1.0)
    alpha = np.power(alpha, 0.82)
    safe = np.maximum(alpha, 1e-4)
    unpre = np.clip(rgb / np.power(safe[..., None], 0.55), 0.0, 255.0)
    a_u8 = (alpha * 255.0).round().clip(0, 255).astype("uint8")
    a_u8[a_u8 < 8] = 0
    return Image.fromarray(np.dstack((unpre.round().astype("uint8"), a_u8)), mode="RGBA")


def slice_grid(src_path: Path, cols: int, rows: int, mode: str = "magenta", warm_sand: bool = False) -> list[Image.Image]:
    full = Image.open(src_path)
    W, H = full.size
    cw, ch = W / cols, H / rows
    out = []
    for r in range(rows):
        for c in range(cols):
            x0, y0 = max(0, round(c * cw) + 2), max(0, round(r * ch) + 2)
            x1, y1 = min(W, round((c + 1) * cw) - 2), min(H, round((r + 1) * ch) - 2)
            cell = full.crop((x0, y0, x1, y1))
            if mode == "black":
                out.append(black_to_alpha(cell))
            else:
                out.append(unmatte_magenta(cell, keep_largest=True, warm_sand=warm_sand))
    return out


def fit_canvas(im: Image.Image, tw: int, th: int, pad: int = 12, align_y: str = "center") -> Image.Image:
    bb = im.getchannel("A").getbbox()
    if not bb:
        return Image.new("RGBA", (tw, th), (0, 0, 0, 0))
    crop = im.crop(bb)
    s = min((tw - pad * 2) / crop.width, (th - pad * 2) / crop.height)
    nw, nh = max(1, round(crop.width * s)), max(1, round(crop.height * s))
    rs = crop.resize((nw, nh), Image.Resampling.LANCZOS)
    canv = Image.new("RGBA", (tw, th), (0, 0, 0, 0))
    ox = (tw - nw) // 2
    oy = (th - pad - nh) if align_y == "bottom" else (th - nh) // 2
    canv.alpha_composite(rs, (ox, oy))
    return canv


def fit_width(im: Image.Image, target_w: int, pad: int = 8) -> Image.Image:
    bb = im.getchannel("A").getbbox()
    crop = im.crop(bb) if bb else im
    s = (target_w - pad * 2) / max(1, crop.width)
    nw = target_w - pad * 2
    nh = max(1, round(crop.height * s))
    rs = crop.resize((nw, nh), Image.Resampling.LANCZOS)
    canv = Image.new("RGBA", (target_w, nh + pad * 2), (0, 0, 0, 0))
    canv.alpha_composite(rs, (pad, pad))
    return canv


def make_seamless(im: Image.Image, tile_x: bool = True, tile_y: bool = True, size: tuple[int, int] = (1024, 1024)) -> Image.Image:
    """Apply smooth edge cross-blend so floor/wall tiles repeat seamlessly without seams."""
    arr = np.asarray(im.convert("RGB").resize(size, Image.Resampling.LANCZOS), dtype="float32")
    h, w, _ = arr.shape
    if tile_x:
        blend = w // 8
        shifted = np.roll(arr, w // 2, axis=1)
        wx = np.ones(w, dtype="float32")
        ramp = 0.5 * (1.0 - np.cos(np.pi * np.linspace(0, 1, blend)))
        wx[:blend] = ramp
        wx[-blend:] = ramp[::-1]
        arr = arr * wx[None, :, None] + shifted * (1.0 - wx[None, :, None])
    if tile_y:
        blend = h // 8
        shifted = np.roll(arr, h // 2, axis=0)
        wy = np.ones(h, dtype="float32")
        ramp = 0.5 * (1.0 - np.cos(np.pi * np.linspace(0, 1, blend)))
        wy[:blend] = ramp
        wy[-blend:] = ramp[::-1]
        arr = arr * wy[:, None, None] + shifted * (1.0 - wy[:, None, None])
    return Image.fromarray(arr.clip(0, 255).round().astype("uint8"), mode="RGB")


def paste_rot(canvas: Image.Image, part: Image.Image, cx: float, cy: float, angle_deg: float = 0.0, scale: float = 1.0) -> None:
    if scale != 1.0:
        part = part.resize((max(1, round(part.width * scale)), max(1, round(part.height * scale))), Image.Resampling.LANCZOS)
    if abs(angle_deg) > 0.2:
        part = part.rotate(-angle_deg, resample=Image.Resampling.BICUBIC, expand=True)
    canvas.alpha_composite(part, (round(cx - part.width / 2.0), round(cy - part.height / 2.0)))


def build_milesana_strips(parts: dict[str, Image.Image]) -> list[dict]:
    """Compose all 10 special Milesana animations (512x384, pivot [256, 336], 128 px/m) from her exact modular parts."""
    FW, FH = 512, 384
    PX, PY = 256, 336

    # Scale modular parts to chibi-at-128px/m proportions (total standing height ~255 px)
    def crop_part(im, target_h):
        bb = im.getchannel("A").getbbox()
        c = im.crop(bb) if bb else im
        s = target_h / max(1, c.height)
        return c.resize((max(1, round(c.width * s)), target_h), Image.Resampling.LANCZOS)

    h_neu = crop_part(parts["skeleton_head_neutral"], 145)
    h_ang = crop_part(parts["skeleton_head_angry"], 148)
    h_sad = crop_part(parts["skeleton_head_sad"], 145)
    body = crop_part(parts["skeleton_body"], 108)
    hand_r = crop_part(parts["skeleton_hand_relaxed"], 46)
    hand_o = crop_part(parts["skeleton_hand_open"], 48)
    hand_f = crop_part(parts["skeleton_hand_fist"], 46)
    arm_f = crop_part(parts["skeleton_arm_fly_fist"], 62)
    arm_o = crop_part(parts["skeleton_arm_fly_open"], 64)
    bones = [crop_part(parts[f"skeleton_bone_{i}"], 42) for i in range(1, 6)]

    strip_records = []

    def save_strip(name: str, frames: list[Image.Image], fps: int, loop: bool, hold_last: bool = False):
        n = len(frames)
        st = Image.new("RGBA", (FW * n, FH), (0, 0, 0, 0))
        for i, fr in enumerate(frames):
            st.paste(fr, (i * FW, 0))
        out_p = OUT / f"{name}.png"
        st.save(out_p, optimize=True)
        # Animated WebP preview on dark stone background
        dark_frames = []
        for fr in frames:
            bg = Image.new("RGBA", (FW, FH), (34, 30, 28, 255))
            bg.alpha_composite(fr)
            dark_frames.append(bg)
        dark_frames[0].save(REV / f"{name}.webp", save_all=True, append_images=dark_frames[1:], duration=round(1000 / fps), loop=0, quality=86)
        strip_records.append(dict(
            id=name,
            file=out_p.name,
            imageWidth=st.width,
            imageHeight=st.height,
            frameWidth=FW,
            frameHeight=FH,
            frames=n,
            fps=fps,
            loop=loop,
            holdLast=hold_last,
            pivot=[PX, PY],
            pixelsPerMetre=128,
            worldWidth=4.0,
            sha256=sha256_file(out_p),
        ))
        print(f"[STRIP] {name:28s} {n}f @ {fps}fps -> {out_p.name}")

    # 1. skeleton_sit_guard (12 frames, loop, 8fps): crouched guarding mage, gentle sway
    frames = []
    for i in range(12):
        t = 2 * math.pi * i / 12
        fr = Image.new("RGBA", (FW, FH), (0, 0, 0, 0))
        sway = math.sin(t) * 4.0
        bob = math.cos(t * 2) * 2.5
        paste_rot(fr, hand_r, PX - 50 + sway * 0.5, PY - 28 + bob, 10)
        paste_rot(fr, body, PX + sway * 0.6, PY - 56 + bob, 8 + sway * 0.7)
        paste_rot(fr, h_neu, PX + 10 + sway, PY - 156 + bob, 10 + sway * 1.1)
        paste_rot(fr, hand_r, PX + 54 + sway * 0.8, PY - 26 + bob, -12)
        frames.append(fr)
    save_strip("skeleton_sit_guard", frames, 8, True)

    # 2. skeleton_notice (10 frames, one-shot, 10fps): raises head, eyes ignite angry, stands up
    frames = []
    for i in range(10):
        u = i / 9.0
        e = u * u * (3 - 2 * u)
        fr = Image.new("RGBA", (FW, FH), (0, 0, 0, 0))
        rise = e * 24.0
        head_im = h_neu if i < 4 else h_ang
        paste_rot(fr, hand_o if i >= 5 else hand_r, PX - 54, PY - 30 - rise * 0.8, 12 - e * 28)
        paste_rot(fr, body, PX, PY - 56 - rise * 0.7, 8 * (1 - e))
        paste_rot(fr, head_im, PX + 8 - e * 6, PY - 156 - rise, 12 * (1 - e) - e * 4)
        paste_rot(fr, hand_o if i >= 5 else hand_r, PX + 58 + e * 10, PY - 28 - rise * 1.2, -12 - e * 22)
        frames.append(fr)
    save_strip("skeleton_notice", frames, 10, False)

    # 3 & 4. skeleton_scatter & skeleton_scatter_one_arm (12 frames, one-shot, 12fps)
    for suffix, two_arms in [("", True), ("_one_arm", False)]:
        frames = []
        bone_targets = [(-135, 0, -55), (-72, 4, 35), (85, 2, -40), (142, 0, 62), (24, 6, 85)]
        for i in range(12):
            u = i / 11.0
            arc = math.sin(min(1.0, u * 1.25) * math.pi)
            fall = min(1.0, u * 1.15)
            fr = Image.new("RGBA", (FW, FH), (0, 0, 0, 0))
            for bi, (bx_t, by_off, brot) in enumerate(bone_targets):
                bx = PX + bx_t * fall
                by = (PY - 80) * (1 - fall) + (PY - 18 + by_off) * fall - arc * (55 + (bi % 3) * 18)
                paste_rot(fr, bones[bi], bx, by, brot * fall * 2.2)
            # Torso collapses forward-left
            paste_rot(fr, body, PX - 38 * fall, (PY - 72) * (1 - fall) + (PY - 32) * fall - arc * 32, -72 * fall)
            # Skull tumbles right and bounces
            bounce = abs(math.sin(max(0.0, u - 0.55) * math.pi * 2.2)) * (1 - u) * 24
            paste_rot(fr, h_ang if i < 4 else h_sad, PX + 68 * fall, (PY - 175) * (1 - fall) + (PY - 46) * fall - arc * 48 - bounce, 58 * fall)
            # Hands
            paste_rot(fr, hand_o, PX + 115 * fall, (PY - 60) * (1 - fall) + (PY - 16) * fall - arc * 44, 110 * fall)
            if two_arms:
                paste_rot(fr, hand_f, PX - 110 * fall, (PY - 65) * (1 - fall) + (PY - 16) * fall - arc * 40, -95 * fall)
            frames.append(fr)
        save_strip(f"skeleton_scatter{suffix}", frames, 12, False, hold_last=True)

        # 5 & 6. skeleton_gather & skeleton_gather_one_arm (14 frames, one-shot, 12fps)
        g_frames = []
        for i in range(14):
            u = 1.0 - (i / 13.0)
            e = u * u * (3 - 2 * u)
            lift = math.sin(e * math.pi) * 24.0
            fr = Image.new("RGBA", (FW, FH), (0, 0, 0, 0))
            if e > 0.08:
                for bi, (bx_t, by_off, brot) in enumerate(bone_targets):
                    bx = PX + bx_t * e
                    by = (PY - 72) * (1 - e) + (PY - 18 + by_off) * e - lift * 0.6
                    paste_rot(fr, bones[bi], bx, by, brot * e, scale=min(1.0, 0.5 + e * 0.6))
            paste_rot(fr, body, PX - 38 * e, (PY - 72) * (1 - e) + (PY - 32) * e - lift * 0.4, -72 * e)
            paste_rot(fr, h_neu if i < 10 else h_ang, PX + 68 * e, (PY - 178) * (1 - e) + (PY - 46) * e - lift, 58 * e)
            paste_rot(fr, hand_o, PX + 58 * (1 - e) + 115 * e, (PY - 60) * (1 - e) + (PY - 16) * e - lift * 0.7, 110 * e)
            if two_arms:
                paste_rot(fr, hand_f, PX - 56 * (1 - e) - 110 * e, (PY - 62) * (1 - e) + (PY - 16) * e - lift * 0.7, -95 * e)
            g_frames.append(fr)
        save_strip(f"skeleton_gather{suffix}", g_frames, 12, False)

    # 7. skeleton_flee (10 frames, loop, 12fps): armless hurrying away, glancing back!
    frames = []
    for i in range(10):
        t = 2 * math.pi * i / 10
        hop = abs(math.sin(t)) * 18.0
        lean = 16.0 + math.sin(t) * 6.0
        fr = Image.new("RGBA", (FW, FH), (0, 0, 0, 0))
        paste_rot(fr, body, PX, PY - 68 - hop, lean)
        # Head glancing back on frames 4-7
        head_rot = -14.0 if 3 <= i <= 6 else 8.0
        paste_rot(fr, h_sad if 3 <= i <= 6 else h_neu, PX + 14, PY - 170 - hop, head_rot)
        frames.append(fr)
    save_strip("skeleton_flee", frames, 12, True)

    # 8. skeleton_crawl (12 frames, loop, 10fps): armless crawling/inching on floor
    frames = []
    for i in range(12):
        t = 2 * math.pi * i / 12
        inch = math.sin(t) * 14.0
        arch = max(0.0, math.cos(t)) * 12.0
        fr = Image.new("RGBA", (FW, FH), (0, 0, 0, 0))
        paste_rot(fr, body, PX - 26 + inch * 0.5, PY - 38 - arch, 74 - arch * 1.1)
        paste_rot(fr, h_sad, PX + 54 + inch, PY - 64 - arch * 0.4, 22 - arch * 0.8)
        frames.append(fr)
    save_strip("skeleton_crawl", frames, 10, True)

    # 9. skeleton_last (14 frames, one-shot holdLast, 8fps): gently lays head next to mage and goes still
    frames = []
    for i in range(14):
        u = min(1.0, i / 11.0)
        e = u * u * (3 - 2 * u)
        fr = Image.new("RGBA", (FW, FH), (0, 0, 0, 0))
        paste_rot(fr, body, PX - 34 * e, (PY - 58) * (1 - e) + (PY - 36) * e, 10 + 62 * e)
        paste_rot(fr, h_neu if i < 6 else h_sad, PX + 12 + 54 * e, (PY - 156) * (1 - e) + (PY - 48) * e, 12 + 28 * e)
        frames.append(fr)
    save_strip("skeleton_last", frames, 8, False, hold_last=True)

    # 10. skeleton_arm_swoop (8 frames, one-shot, 14fps): detached arm strikes forward on 3-5 and returns
    frames = []
    # x_off, y_off, rot, use_open
    arm_keys = [
        (-45, -10, -14, False),
        (-68, -22, -26, False),
        (18,  -8,   4,  True),
        (82,   4,  10,  False),
        (68,   0,   6,  False),
        (18, -12,  -6,  True),
        (-22,-14, -12,  True),
        (-42,-10, -14,  False),
    ]
    for dx, dy, rot, is_open in arm_keys:
        fr = Image.new("RGBA", (FW, FH), (0, 0, 0, 0))
        paste_rot(fr, arm_o if is_open else arm_f, PX + dx, PY - 120 + dy, rot)
        frames.append(fr)
    save_strip("skeleton_arm_swoop", frames, 14, False)

    return strip_records


def main() -> None:
    OUT.mkdir(parents=True, exist_ok=True)
    REV.mkdir(parents=True, exist_ok=True)

    records = []
    edge_check_files = []
    parts: dict[str, Image.Image] = {}

    def save_static(name: str, im: Image.Image, world_w: float, pivot: list[float], check_edge: bool = True, **extra):
        p = OUT / f"{name}.png"
        im.save(p, optimize=True)
        if check_edge:
            edge_check_files.append(str(p))
        records.append(dict(
            id=name,
            file=p.name,
            imageWidth=im.width,
            imageHeight=im.height,
            pivot=pivot,
            worldWidth=world_w,
            sha256=sha256_file(p),
            **extra,
        ))
        print(f"[STATIC] {name:28s} {im.width}x{im.height} ({world_w}m)")

    # --- 1. MILESANA SKELETON PARTS ---
    heads = slice_grid(SRC / "skeleton_heads_2x2.png", 2, 2)
    for nm, im in zip(["skeleton_head_neutral", "skeleton_head_angry", "skeleton_head_pain", "skeleton_head_sad"], heads):
        fit = fit_canvas(im, 560, 640, pad=18)
        parts[nm] = fit
        save_static(nm, fit, 1.4, [280, 560])

    body_im = fit_canvas(unmatte_magenta(Image.open(SRC / "skeleton_body.png"), keep_largest=True), 281, 236, pad=10)
    parts["skeleton_body"] = body_im
    save_static("skeleton_body", body_im, 0.9, [140, 210])

    hands = slice_grid(SRC / "skeleton_hands_2x2.png", 2, 2)
    for nm, im in zip(["skeleton_hand_fist", "skeleton_hand_grip", "skeleton_hand_open", "skeleton_hand_relaxed"], hands):
        fit = fit_canvas(im, 128, 128, pad=8)
        parts[nm] = fit
        save_static(nm, fit, 0.35, [64, 64])

    arms = slice_grid(SRC / "skeleton_arms_fly_1x2.png", 1, 2)
    for nm, im in zip(["skeleton_arm_fly_fist", "skeleton_arm_fly_open"], arms):
        fit = fit_canvas(im, 384, 160, pad=10)
        parts[nm] = fit
        save_static(nm, fit, 0.7, [192, 80])

    bones = slice_grid(SRC / "skeleton_bones_3x2.png", 3, 2)
    for idx in range(5):
        nm = f"skeleton_bone_{idx + 1}"
        fit = fit_canvas(bones[idx], 160, 160, pad=10)
        parts[nm] = fit
        save_static(nm, fit, 0.4, [80, 80])

    # Build all 10 special Milesana animations
    records.extend(build_milesana_strips(parts))

    # --- 2. HOUSE IN SAND, RUINS, INTERIOR ---
    bh = fit_width(unmatte_magenta(Image.open(SRC / "buried_house.png"), keep_largest=True, warm_sand=True), 1000, pad=8)
    save_static("buried_house", bh, 7.0, [500, round(bh.height * 0.88)], check_edge=False)

    ruins = slice_grid(SRC / "ruins_3x1.png", 3, 1, warm_sand=True)
    for nm, im, pw, ww in [
        ("ruin_wall_long", ruins[0], 460, 3.0),
        ("ruin_wall_corner", ruins[1], 400, 2.5),
        ("ruin_column", ruins[2], 220, 1.0),
    ]:
        fit = fit_width(im, pw, pad=8)
        save_static(nm, fit, ww, [round(fit.width / 2), round(fit.height * 0.88)], check_edge=False)

    fl = make_seamless(Image.open(SRC / "floor_sandstone.png"), tile_x=True, tile_y=True, size=(1024, 1024))
    save_static("floor_sandstone", fl, 4.0, [512, 512], check_edge=False, tileX=True, tileY=True)

    wl = make_seamless(Image.open(SRC / "wall_in_sandstone.png"), tile_x=True, tile_y=False, size=(1024, 768))
    save_static("wall_in_sandstone", wl, 4.0, [512, 768], check_edge=False, tileX=True)

    iprops = slice_grid(SRC / "interior_props_2x1.png", 2, 1, warm_sand=True)
    sd = fit_width(iprops[0], 380, pad=8)
    save_static("sand_drift_in", sd, 2.0, [round(sd.width / 2), round(sd.height * 0.88)], check_edge=False)
    cg = fit_width(unmatte_magenta(Image.open(SRC / "interior_props_2x1.png").crop((Image.open(SRC / "interior_props_2x1.png").width // 2 + 2, 2, Image.open(SRC / "interior_props_2x1.png").width - 2, Image.open(SRC / "interior_props_2x1.png").height - 2)), keep_largest=True), 340, pad=8)
    save_static("cage_old", cg, 1.6, [round(cg.width / 2), round(cg.height * 0.90)])

    # --- 3. MAGE & ITEMS ---
    # mage_bodies_2x1 generated 2 identical rows per column; take cleanly the top row (1 single body each!)
    mb_raw = Image.open(SRC / "mage_bodies_2x1.png")
    mb_top = mb_raw.crop((0, 0, mb_raw.width, mb_raw.height // 2))
    mw = mb_top.width
    mbodies = [
        unmatte_magenta(mb_top.crop((2, 2, mw // 2 - 2, mb_top.height - 2)), keep_largest=True),
        unmatte_magenta(mb_top.crop((mw // 2 + 2, 2, mw - 2, mb_top.height - 2)), keep_largest=True),
    ]
    for nm, im in [("mage_body", mbodies[0]), ("mage_body_bare", mbodies[1])]:
        fit = fit_width(im, 512, pad=8)
        save_static(nm, fit, 1.6, [256, round(fit.height * 0.82)])

    robe = fit_canvas(unmatte_magenta(Image.open(SRC / "exile_robe.png"), keep_largest=True), 281, 258, pad=10)
    save_static("exile_robe", robe, 0.9, [140, 220])

    staff = fit_canvas(unmatte_magenta(Image.open(SRC / "milesana_staff.png"), keep_largest=True), 160, 1024, pad=12)
    save_static("milesana_staff", staff, 1.55, [80, 512])

    nb = fit_canvas(unmatte_magenta(Image.open(SRC / "mage_notebook.png"), keep_largest=True), 256, 256, pad=12)
    save_static("mage_notebook", nb, 0.4, [128, 128])

    # --- 4. HEALING VFX & SKILL ICON ---
    hc_cells = slice_grid(SRC / "heal_cast_3x2.png", 3, 2, mode="black")
    hc_strip = Image.new("RGBA", (224 * 6, 224), (0, 0, 0, 0))
    for i, c in enumerate(hc_cells):
        hc_strip.paste(c.resize((224, 224), Image.Resampling.LANCZOS), (i * 224, 0))
    hc_p = OUT / "heal_cast.png"
    hc_strip.save(hc_p, optimize=True)
    records.append(dict(id="heal_cast", file=hc_p.name, imageWidth=hc_strip.width, imageHeight=hc_strip.height, frameWidth=224, frameHeight=224, frames=6, fps=12, loop=False, pivot=[112, 112], worldWidth=1.2, sha256=sha256_file(hc_p)))
    print(f"[VFX] heal_cast.png 6f 224x224")

    hb_cells = slice_grid(SRC / "heal_burst_4x3.png", 4, 3, mode="black")
    hb_strip = Image.new("RGBA", (448 * 12, 448), (0, 0, 0, 0))
    for i, c in enumerate(hb_cells):
        hb_strip.paste(c.resize((448, 448), Image.Resampling.LANCZOS), (i * 448, 0))
    hb_p = OUT / "heal_burst.png"
    hb_strip.save(hb_p, optimize=True)
    records.append(dict(id="heal_burst", file=hb_p.name, imageWidth=hb_strip.width, imageHeight=hb_strip.height, frameWidth=448, frameHeight=448, frames=12, fps=18, loop=False, pivot=[224, 252], pixelsPerMetre=96, worldWidth=4.67, sha256=sha256_file(hb_p)))
    print(f"[VFX] heal_burst.png 12f 448x448")

    sk = Image.open(SRC / "skill_heal.png").convert("RGBA").resize((256, 256), Image.Resampling.LANCZOS)
    save_static("skill_heal", sk, 0.5, [128, 128], check_edge=False)

    # Write manifest.json
    manifest = dict(
        schemaVersion=1,
        id="quest-lorik-v1",
        name="THE END · Квест «И нету веры в павших»",
        assets=records,
    )
    (OUT / "manifest.json").write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

    # Edge audit on crisp transparent sprites
    if edge_check_files:
        r = subprocess.run([sys.executable, str(CHECK_EDGES), *edge_check_files], capture_output=True, text=True)
        print("check-sprite-edges RC:", r.returncode)
        print(r.stdout)

    # Visual audit board (all key sprites on dark background)
    show_keys = [
        "skeleton_head_neutral", "skeleton_head_angry", "skeleton_head_pain", "skeleton_head_sad",
        "skeleton_body", "skeleton_arm_fly_fist", "skeleton_arm_fly_open", "skeleton_hand_open",
        "buried_house", "cage_old", "mage_body", "mage_body_bare",
        "exile_robe", "milesana_staff", "mage_notebook", "skill_heal",
    ]
    board = Image.new("RGBA", (320 * 4 + 40, 290 * 4 + 40), (22, 22, 26, 255))
    font = load_font(14)
    dr = ImageDraw.Draw(board)
    for idx, k in enumerate(show_keys):
        r_i, c_i = divmod(idx, 4)
        im = Image.open(OUT / f"{k}.png").convert("RGBA")
        im.thumbnail((290, 240), Image.Resampling.LANCZOS)
        x = 20 + c_i * 320 + (300 - im.width) // 2
        y = 15 + r_i * 290 + (245 - im.height) // 2
        board.alpha_composite(im, (x, y))
        dr.text((20 + c_i * 320 + 6, 15 + r_i * 290 + 252), k, font=font, fill=(225, 225, 235, 255))
    board.convert("RGB").save(REV / "quest_lorik_audit_dark.jpg", quality=92)
    print(f"DONE! {len(records)} assets packaged into {OUT}")


if __name__ == "__main__":
    main()
