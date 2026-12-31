"""Rebuild the 4 bold two-tone seamless metal patterns + 4 painterly VFX strips from t-smith-redo."""
from __future__ import annotations

import hashlib
import json
import math
import random
import shutil
import sys
from concurrent.futures import ThreadPoolExecutor, as_completed
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont
from scipy import ndimage as ndi

sys.path.insert(0, r"C:\theend\engine\art-reviews\telfaren-gemini")
import gen_image_api as api  # noqa: E402

WORK = Path(r"C:\theend\engine\art-reviews\smith-v1-redo")
SRC = WORK / "sources"
REV = WORK / "review"
PACK = Path(r"C:\theend\engine\assets\smith-v1")
COMP = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\smith-v1")
REF_FIRE = Path(r"C:\theend\engine\assets\matter-fire-v1\flame_big.png")


def sha256_file(p: Path) -> str:
    return hashlib.sha256(p.read_bytes()).hexdigest()


def _wrap_line(draw: ImageDraw.ImageDraw, x0: float, y0: float, x1: float, y1: float, color, width: int, S: int = 512) -> None:
    for ox in (-S, 0, S):
        for oy in (-S, 0, S):
            draw.line([(x0 + ox, y0 + oy), (x1 + ox, y1 + oy)], fill=color, width=width)


def _wrap_poly(draw: ImageDraw.ImageDraw, pts: list[tuple[float, float]], fill, S: int = 512) -> None:
    for ox in (-S, 0, S):
        for oy in (-S, 0, S):
            draw.polygon([(x + ox, y + oy) for x, y in pts], fill=fill)


def _wrap_ellipse(draw: ImageDraw.ImageDraw, cx: float, cy: float, rx: float, ry: float, fill, S: int = 512) -> None:
    for ox in (-S, 0, S):
        for oy in (-S, 0, S):
            draw.ellipse((cx - rx + ox, cy - ry + oy, cx + rx + ox, cy + ry + oy), fill=fill)


def make_pattern_fold() -> Image.Image:
    """Damascus folded steel: bold 2x-larger flowing layers, crisp two-tone dark (~70) + bright (~226)."""
    S = 512
    yy, xx = np.mgrid[0:S, 0:S].astype("float32")
    u = xx / S * 2.0 * math.pi
    v = yy / S * 2.0 * math.pi
    # Seamless doubly-periodic organic Damascus wave field
    warp = 0.65 * np.sin(u + np.cos(v)) + 0.35 * np.cos(2 * u - v) + 0.22 * np.sin(u + 2 * v)
    phase = 3.0 * v + 2.2 * warp + 1.0 * np.sin(u)
    w = np.sin(phase)
    # Crisp two-tone bands: bold dark etched bands (luma 68) adjacent to bright silver highlights (luma 228)
    dark_mask = np.clip((w - 0.38) / 0.28, 0.0, 1.0)
    light_mask = np.clip((-w - 0.38) / 0.28, 0.0, 1.0)
    # Add secondary crisp edge ridge between bands for unmistakable embossed depth
    ridge = np.clip(1.0 - np.abs(w - 0.12) / 0.14, 0.0, 1.0) * 0.85

    alpha = np.clip(np.maximum(dark_mask, np.maximum(light_mask, ridge)), 0.0, 1.0)
    # Smoothly map color: dark ~68, bright ~226
    is_light = light_mask + ridge * 0.9 > dark_mask
    luma = np.where(is_light, 226.0, 68.0).astype("float32")
    # Blend transition
    a_u8 = (alpha * 228.0).round().clip(0, 255).astype("uint8")
    l_u8 = luma.round().clip(0, 255).astype("uint8")
    rgba = np.dstack([l_u8, l_u8, l_u8, a_u8])
    return Image.fromarray(rgba, mode="RGBA")


def make_pattern_star() -> Image.Image:
    """Bold star-metal flecks: large crisp 4-point star motes + bright specks, two-tone dark (~70) + bright (~228)."""
    S = 512
    rng = random.Random(42)
    dark_l = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    light_l = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    dd = ImageDraw.Draw(dark_l)
    dl = ImageDraw.Draw(light_l)

    # 10 large bold 4-pointed forge stars + 18 medium diamond flecks
    stars = []
    for _ in range(11):
        for _try in range(40):
            cx, cy = rng.uniform(0, S), rng.uniform(0, S)
            if all(min(abs(cx - sx), S - abs(cx - sx)) ** 2 + min(abs(cy - sy), S - abs(cy - sy)) ** 2 > 110 ** 2 for sx, sy, _ in stars):
                stars.append((cx, cy, rng.uniform(34, 54)))
                break

    for cx, cy, rad in stars:
        # Dark etched backing shifted +4,+4 and slightly wider
        r_in = rad * 0.28
        pts_d = []
        pts_l = []
        for k in range(8):
            ang = k * math.pi / 4.0
            rr = rad if k % 2 == 0 else r_in
            pts_d.append((cx + 4 + math.cos(ang) * (rr + 5), cy + 4 + math.sin(ang) * (rr + 5)))
            pts_l.append((cx + math.cos(ang) * rr, cy + math.sin(ang) * rr))
        _wrap_poly(dd, pts_d, (68, 68, 68, 225), S)
        _wrap_poly(dl, pts_l, (228, 228, 228, 240), S)
        # Small dark ring dot around center
        _wrap_ellipse(dd, cx + 3, cy + 3, rad * 0.22, rad * 0.22, (66, 66, 66, 200), S)
        _wrap_ellipse(dl, cx, cy, rad * 0.16, rad * 0.16, (232, 232, 232, 245), S)

    for _ in range(22):
        cx, cy = rng.uniform(0, S), rng.uniform(0, S)
        r = rng.uniform(8, 16)
        _wrap_ellipse(dd, cx + 3, cy + 3, r + 3, r + 3, (70, 70, 70, 210), S)
        _wrap_ellipse(dl, cx, cy, r, r, (226, 226, 226, 235), S)

    out = Image.alpha_composite(dark_l, light_l)
    return out


def make_pattern_frost() -> Image.Image:
    """Bold branching crystalline frost/ice veins: 2x larger crisp dark (~70) + bright (~228) frost crystals."""
    S = 512
    rng = random.Random(107)
    dark_l = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    light_l = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    dd = ImageDraw.Draw(dark_l)
    dl = ImageDraw.Draw(light_l)

    centers = [(110, 120), (370, 140), (240, 340), (450, 420), (70, 410)]
    for cx, cy in centers:
        arms = 6
        base_ang = rng.uniform(0, math.pi / 3)
        for a in range(arms):
            ang = base_ang + a * (2 * math.pi / arms) + rng.uniform(-0.12, 0.12)
            length = rng.uniform(95, 145)
            x1 = cx + math.cos(ang) * length
            y1 = cy + math.sin(ang) * length
            _wrap_line(dd, cx + 4, cy + 4, x1 + 4, y1 + 4, (68, 68, 68, 230), 11, S)
            _wrap_line(dl, cx, cy, x1, y1, (228, 228, 228, 240), 7, S)
            # Crystalline side branches (60 deg)
            for frac in (0.40, 0.72):
                bx = cx + math.cos(ang) * length * frac
                by = cy + math.sin(ang) * length * frac
                blen = length * (0.42 if frac < 0.5 else 0.30)
                for side in (-1, 1):
                    bang = ang + side * (math.pi / 3.2)
                    ex = bx + math.cos(bang) * blen
                    ey = by + math.sin(bang) * blen
                    _wrap_line(dd, bx + 4, by + 4, ex + 4, ey + 4, (70, 70, 70, 220), 9, S)
                    _wrap_line(dl, bx, by, ex, ey, (226, 226, 226, 235), 5, S)

    return Image.alpha_composite(dark_l, light_l)


def make_pattern_storm() -> Image.Image:
    """Bold jagged lightning veins: 2x larger crisp forked bolts, two-tone dark (~68) + bright (~228)."""
    S = 512
    rng = random.Random(313)
    dark_l = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    light_l = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    dd = ImageDraw.Draw(dark_l)
    dl = ImageDraw.Draw(light_l)

    # 3 bold seamless spanning bolts (wrap cleanly top-to-bottom and left-to-right!)
    for start_x, dx_total, w_main in [(90, 512, 10), (290, 512, 9), (440, -512, 8)]:
        steps = 8
        pts = []
        for s in range(steps + 1):
            t = s / steps
            px = start_x + dx_total * t + (0 if s in (0, steps) else rng.uniform(-42, 42))
            py = S * t + (0 if s in (0, steps) else rng.uniform(-18, 18))
            pts.append((px, py))
        for i in range(len(pts) - 1):
            x0, y0 = pts[i]
            x1, y1 = pts[i + 1]
            _wrap_line(dd, x0 + 5, y0 + 5, x1 + 5, y1 + 5, (66, 66, 66, 235), w_main + 6, S)
            _wrap_line(dl, x0, y0, x1, y1, (228, 228, 228, 245), w_main, S)
            # Fork branch every other vertex
            if i % 2 == 1:
                ang = math.atan2(y1 - y0, x1 - x0) + rng.choice([-0.85, 0.85])
                fx1 = x0 + math.cos(ang) * rng.uniform(55, 95)
                fy1 = y0 + math.sin(ang) * rng.uniform(55, 95)
                ang2 = ang + rng.uniform(-0.6, 0.6)
                fx2 = fx1 + math.cos(ang2) * rng.uniform(40, 70)
                fy2 = fy1 + math.sin(ang2) * rng.uniform(40, 70)
                for (a0, b0, a1, b1, ww) in [(x0, y0, fx1, fy1, 7), (fx1, fy1, fx2, fy2, 5)]:
                    _wrap_line(dd, a0 + 4, b0 + 4, a1 + 4, b1 + 4, (68, 68, 68, 220), ww + 5, S)
                    _wrap_line(dl, a0, b0, a1, b1, (226, 226, 226, 235), ww, S)

    return Image.alpha_composite(dark_l, light_l)


def unmatte_vfx_magenta(im: Image.Image, preserve_white: bool = True) -> Image.Image:
    """Clean magenta background removal tailored for painterly steam, oil-flame, scale, and spark VFX."""
    rgb = np.asarray(im.convert("RGB"), dtype="float32")
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    mag = np.minimum(r, b) - g

    # Pure magenta bg has mag ~ 255; soft painterly edges blend toward magenta
    # Compute smooth alpha from magenta-ness: mag > 95 -> 0, mag < 18 -> 1
    alpha = np.clip((92.0 - mag) / (92.0 - 16.0), 0.0, 1.0)
    # Also ensure non-magenta pixels (r or b low) stay solid
    not_mag_hue = (r < 95.0) | (b < 95.0)
    alpha[not_mag_hue & (mag < 28.0)] = 1.0
    alpha[(mag > 55.0) & (r > 130.0) & (b > 130.0)] = 0.0

    # Despill magenta from semi-transparent / rim pixels
    clean = rgb.copy()
    spill = np.maximum(0.0, np.minimum(clean[..., 0], clean[..., 2]) - clean[..., 1])
    ms = (alpha > 0.02) & (spill > 6.0)
    if ms.any():
        clean[ms, 0] = np.minimum(clean[ms, 0], clean[ms, 1] + 6.0)
        clean[ms, 2] = np.minimum(clean[ms, 2], clean[ms, 1] + 6.0)

    a_u8 = (alpha * 255.0).round().clip(0, 255).astype("uint8")
    a_u8[a_u8 < 18] = 0
    clear = a_u8 == 0
    if clear.any() and (~clear).any():
        iy, ix = ndi.distance_transform_edt(a_u8 < 96, return_distances=False, return_indices=True)
        clean[clear] = clean[iy[clear], ix[clear]]
    return Image.fromarray(np.dstack((clean.clip(0, 255).round().astype("uint8"), a_u8)), mode="RGBA")


# (id, cols, rows, fw, fh, joint_x, joint_y, aspect, prompt)
VFX_SPECS = [
    (
        "fx_steam", 4, 3, 384, 512, 192, 341, "4:3",
        "Match the crisp hand-painted storybook-fantasy 2D VFX illustration quality, sculpted painterly brushwork, and clean silhouette readability of the reference fire strip! "
        "Draw a 12-frame animation SPRITE SHEET arranged in a clean 4 columns by 3 rows grid (left-to-right, top-to-bottom, ZERO grid lines, ZERO frames/boxes, ZERO text, generous empty solid bright magenta #FF00FF gap between every single frame!): "
        "A thick, lush, sculpted painterly STEAM COLUMN rising from quenching hot iron in water! "
        "Frames 1-3 (top row left): dense wide billowing white-and-warm-grey painterly cloud puffs bursting wide across the base; "
        "Frames 4-8 (middle): tall billowing sculpted painterly steam plume swirling upward with rich warm-cream highlights and cool slate-grey cloud shading (clear hand-painted cloud shapes, ZERO blurry Gaussian blobs!); "
        "Frames 9-12 (bottom row): rising steam column stretching upward, splitting into curling hand-painted wispy steam curls and fading away cleanly. "
        "SOLID FLAT BRIGHT MAGENTA #FF00FF background everywhere."
    ),
    (
        "fx_oil", 5, 2, 384, 512, 192, 341, "16:9",
        "Match the EXACT crisp hand-painted fantasy 2D fire illustration style, glowing licking flame tongues, rich golden-white cores, fiery orange edges, and clean brushwork of the reference fire strip! "
        "Draw a 10-frame animation SPRITE SHEET arranged in a clean 5 columns by 2 rows grid (left-to-right, top-to-bottom, ZERO grid lines, ZERO boxes, ZERO text, generous empty solid bright magenta #FF00FF gap between every frame!): "
        "AN OIL-QUENCH FLASH: fiery low flames + dark oily smoke! "
        "Frames 1-4 (top row): sudden low wide flare of crisp painterly licking amber-orange-gold flame tongues (just like the reference flame!) erupting upward with curling dark charcoal smoke rising above the flames; "
        "Frames 5-8 (bottom row left): flames shrinking down to hot flickering orange tongues while thick sculpted painterly dark charcoal-black oil smoke billows upward with warm orange under-lighting; "
        "Frames 9-10 (bottom row right): last curling dark painterly smoke wisps dissipating cleanly. "
        "ZERO round cartoon balls! SOLID FLAT BRIGHT MAGENTA #FF00FF background everywhere."
    ),
    (
        "fx_scale", 3, 2, 320, 320, 160, 213, "3:2",
        "Match the crisp hand-painted 2D dark-fantasy RPG VFX style and clean painterly brushwork of the reference strip! "
        "Draw a 6-frame animation SPRITE SHEET arranged in a clean 3 columns by 2 rows grid (left-to-right, top-to-bottom, ZERO grid lines, ZERO boxes, ZERO text, generous empty solid bright magenta #FF00FF gap between every frame!): "
        "HOT BLACKSMITH FORGE SCALE FLAKING OFF HAMMERED IRON! "
        "Irregular, ragged, torn, varied-size dark charcoal-black jagged flat iron scale flakes/shards with glowing hot orange-red crust edges (clearly visible on both grass and stone, varied organic ragged shard shapes — ZERO uniform geometric diamonds!): "
        "Frames 1-2: tight burst of jagged dark-iron flakes with glowing orange edges snapping outward from the lower-center impact point; "
        "Frames 3-4: ragged varied-size black-and-ember scale chips tumbling outward in arcs; "
        "Frames 5-6: scattered cooling dark flakes falling downward and fading out. "
        "SOLID FLAT BRIGHT MAGENTA #FF00FF background everywhere."
    ),
    (
        "fx_burning", 4, 2, 320, 320, 160, 213, "16:9",
        "Match the crisp hand-painted 2D fantasy RPG fire/spark VFX style of the reference strip! "
        "Draw an 8-frame SEAMLESS LOOPING animation SPRITE SHEET arranged in a clean 4 columns by 2 rows grid (ZERO grid lines, ZERO boxes, ZERO text, generous empty solid bright magenta #FF00FF gap between every frame!): "
        "OVERHEATED BURNING STEEL SPARKS — short, sharp, spiky, needle-thin white-hot and pale-yellow-gold spark streaks and jagged crackling spark darts shooting sharply outward in all directions from the lower-center point (like real burning high-carbon steel in a forge: crisp short razor-sharp white spark dashes & tiny forked spark needles — ZERO snowflakes, ZERO soft blurry dots!). "
        "All 8 frames stay lively and energetic for seamless looping. SOLID FLAT BRIGHT MAGENTA #FF00FF background everywhere."
    ),
]


def slice_grid_to_strip(src_path: Path, cols: int, rows: int, fw: int, fh: int, jx: int, jy: int, vfx_id: str) -> Image.Image:
    raw = Image.open(src_path).convert("RGB")
    rgba = unmatte_vfx_magenta(raw)
    W, H = rgba.size
    cw = W / cols
    ch = H / rows
    n_frames = cols * rows
    strip = Image.new("RGBA", (fw * n_frames, fh), (0, 0, 0, 0))

    # Measure max content size across all cells so relative animation growth/shrink is preserved!
    cells: list[Image.Image] = []
    bboxes: list[tuple[int, int, int, int] | None] = []
    for r in range(rows):
        for c in range(cols):
            x0, y0 = int(round(c * cw)), int(round(r * ch))
            x1, y1 = int(round((c + 1) * cw)), int(round((r + 1) * ch))
            cell = rgba.crop((x0, y0, x1, y1))
            # Trim 3% border of each cell just in case neighbor bled slightly
            mx, my = max(2, int(cell.width * 0.025)), max(2, int(cell.height * 0.025))
            arr = np.array(cell)
            arr[:my, :, 3] = 0
            arr[-my:, :, 3] = 0
            arr[:, :mx, 3] = 0
            arr[:, -mx:, 3] = 0
            cell = Image.fromarray(arr, "RGBA")
            cells.append(cell)
            bboxes.append(cell.getchannel("A").getbbox())

    # Global uniform scale from cell size -> frame size (preserving each frame's relative scale & motion!)
    pad_w = fw * 0.88
    pad_h = fh * 0.88
    max_cw = max((b[2] - b[0] for b in bboxes if b), default=1)
    max_ch = max((b[3] - b[1] for b in bboxes if b), default=1)
    gscale = min(pad_w / max_cw, pad_h / max_ch)

    for idx, (cell, bb) in enumerate(zip(cells, bboxes)):
        if bb is None:
            continue
        # Preserve each cell's relative vertical anchor:
        # For rising effects (steam, oil), anchor bottom near lower third (jy + 90) so plumes rise upward!
        # For radial bursts (scale, burning), center around (jx, jy)!
        crop = cell.crop(bb)
        nw = max(1, round(crop.width * gscale))
        nh = max(1, round(crop.height * gscale))
        rs = crop.resize((nw, nh), Image.Resampling.LANCZOS)
        # Preserve relative offset inside original cell for organic rising/bursting motion
        cell_cx = (bb[0] + bb[2]) / 2.0 - cell.width / 2.0
        ox = int(round(jx - nw / 2.0 + cell_cx * gscale * 0.35))
        if vfx_id in ("fx_steam", "fx_oil"):
            # Anchor lower edge relative to cell bottom so later frames drift higher smoothly!
            cell_bot_shift = (cell.height - bb[3]) / cell.height
            oy = int(round((fh - 28) - nh - cell_bot_shift * fh * 0.45))
        else:
            cell_cy = (bb[1] + bb[3]) / 2.0 - cell.height / 2.0
            oy = int(round(jy - nh / 2.0 + cell_cy * gscale * 0.35))
        ox = max(4, min(fw - nw - 4, ox))
        oy = max(4, min(fh - nh - 4, oy))
        strip.alpha_composite(rs, (idx * fw + ox, oy))
    return strip


def main() -> None:
    SRC.mkdir(parents=True, exist_ok=True)
    REV.mkdir(parents=True, exist_ok=True)

    man_path = PACK / "manifest.json"
    manifest = json.loads(man_path.read_text("utf-8"))
    by_id = {a["id"]: a for a in manifest["assets"]}

    # 1. Build 4 bold two-tone seamless patterns
    patterns = {
        "pattern_fold": make_pattern_fold(),
        "pattern_star": make_pattern_star(),
        "pattern_frost": make_pattern_frost(),
        "pattern_storm": make_pattern_storm(),
    }
    for pid, pim in patterns.items():
        p = PACK / f"{pid}.png"
        pim.save(p, optimize=True)
        shutil.copy2(p, COMP / p.name)
        if pid in by_id:
            by_id[pid]["sha256"] = sha256_file(p)
        print(f"[PATTERN] {pid} saved {pim.size}")

    # 2. Generate 4 painterly VFX grids in parallel (2K, $0.051 each = $0.20)
    def _gen_vfx(spec):
        vid, _, _, _, _, _, _, aspect, prompt = spec
        out = SRC / f"{vid}_grid.png"
        if out.exists() and out.stat().st_size > 30_000:
            return vid, out, False
        api.generate_image(prompt=prompt, out_path=out, ref_paths=[REF_FIRE], aspect_ratio=aspect, image_size="2K")
        return vid, out, True

    newly = 0
    with ThreadPoolExecutor(max_workers=4) as ex:
        futs = {ex.submit(_gen_vfx, s): s[0] for s in VFX_SPECS}
        for fut in as_completed(futs):
            vid, out, is_new = fut.result()
            if is_new:
                newly += 1
            print(f"[VFX GEN {'NEW' if is_new else 'CACHED'}] {vid}")

    strips = {}
    for spec in VFX_SPECS:
        vid, cols, rows, fw, fh, jx, jy, _, _ = spec
        st = slice_grid_to_strip(SRC / f"{vid}_grid.png", cols, rows, fw, fh, jx, jy, vid)
        out_p = PACK / f"{vid}.png"
        st.save(out_p, optimize=True)
        shutil.copy2(out_p, COMP / out_p.name)
        if vid in by_id:
            by_id[vid]["sha256"] = sha256_file(out_p)
        strips[vid] = st
        print(f"[VFX PKG] {vid} strip={st.size}")

    manifest["assets"] = list(by_id.values())
    payload = (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    man_path.write_bytes(payload)
    (COMP / "manifest.json").write_bytes(payload)

    # 3. Build review sheet: 4 patterns on grey steel (full + 100px mini) AND all 4 VFX strips!
    sh = Image.new("RGBA", (2200, 1520), (62, 68, 58, 255))
    d = ImageDraw.Draw(sh)
    fb = ImageFont.truetype(r"C:\Windows\Fonts\segoeuib.ttf", 22)
    fl = ImageFont.truetype(r"C:\Windows\Fonts\segoeui.ttf", 18)
    d.text((24, 14), "Узоры на серой стали (luma 150) — крупно + в размере игры + 4 ленты VFX", font=fb, fill=(248, 245, 235, 255))

    blade = Image.open(PACK / "blade_arming.png").convert("RGBA")
    ba = np.array(blade)
    for i, pid in enumerate(["pattern_fold", "pattern_star", "pattern_frost", "pattern_storm"]):
        x = 30 + i * 535
        pat = patterns[pid]
        # Tile 512x512 on grey 150 swatch (340x240)
        sw = Image.new("RGBA", (340, 240), (150, 150, 150, 255))
        sw.alpha_composite(pat.resize((256, 256), Image.Resampling.LANCZOS), (0, 0))
        sw.alpha_composite(pat.resize((256, 256), Image.Resampling.LANCZOS), (256, 0))
        sh.alpha_composite(sw, (x, 56))
        # Also apply clipped to blade_arming!
        bl_ov = Image.new("RGBA", blade.size, (0, 0, 0, 0))
        p_sm = pat.resize((256, 256), Image.Resampling.LANCZOS)
        for ty in range(0, blade.height, 256):
            for tx in range(0, blade.width, 256):
                bl_ov.alpha_composite(p_sm, (tx, ty))
        ova = np.array(bl_ov)
        ova[..., 3] = np.minimum(ova[..., 3], (ba[..., 3] * 0.85).astype("uint8"))
        bl_res = Image.alpha_composite(blade, Image.fromarray(ova, "RGBA"))
        bl_crop = bl_res.crop(blade.getchannel("A").getbbox())
        bl_crop.thumbnail((140, 240), Image.Resampling.LANCZOS)
        sh.alpha_composite(bl_crop, (x + 365, 56))
        d.text((x, 304), f"{pid} (плитка + клинок)", font=fl, fill=(248, 245, 235, 255))

    y = 355
    for vid in ["fx_steam", "fx_oil", "fx_scale", "fx_burning"]:
        st = strips[vid]
        d.text((24, y), f"{vid} ({st.width}x{st.height})", font=fl, fill=(248, 245, 235, 255))
        bar = Image.new("RGBA", (2152, 240), (96, 108, 88, 255))
        st_s = st.copy()
        st_s.thumbnail((2140, 230), Image.Resampling.LANCZOS)
        bar.alpha_composite(st_s, (6, (240 - st_s.height) // 2))
        sh.alpha_composite(bar, (24, y + 26))
        y += 285

    sh.convert("RGB").save(REV / "redo_patterns_and_vfx.jpg", quality=92)
    print(f"\nDONE 4 PATTERNS + 4 VFX ({newly} newly generated 2K, est. ${newly * 0.051:.2f}).")


if __name__ == "__main__":
    main()
