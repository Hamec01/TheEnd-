"""Generate pixel-aligned emissive night-glow overlays (*_glow.png) for Abyss Tower and Knowledge Tower.

Outputs:
  - Game & Composer: abyss_tower_{base,shaft,summit}_glow.png, knowledge_tower_{base,summit}_glow.png
  - Updated manifest.json with `glowFile` and `glowPulse` fields
  - Review: abyss_tower_night_preview.jpg (Day vs Night comparison) + abyss_tower_night_pulse.webp
"""
from __future__ import annotations

import hashlib
import json
import shutil
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage as ndi

REPO = Path(r"C:\theend\engine")
OUT_GAME = REPO / "assets" / "telfaren-landmarks-v1"
OUT_COMP = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\telfaren-landmarks-v1")
REV = REPO / "art-reviews" / "telfaren-landmarks" / "review"
SAND_TILE = Path(r"C:\theend\scratch\ledges\material-desert_sand.png")
CHIBI_PATH = REPO / "art-reviews" / "telfaren-redrock-prototype" / "native" / "chibi" / "redrock-chibi-scale.png"


def load_font(size: int = 20):
    for p in (r"C:\Windows\Fonts\segoeui.ttf", r"C:\Windows\Fonts\arial.ttf"):
        if Path(p).exists():
            return ImageFont.truetype(p, size)
    return ImageFont.load_default()


def build_glow_rgba(core_mask: np.ndarray, aura_mask: np.ndarray, core_rgb, mid_rgb, outer_rgb, core_gain=1.0, mid_gain=0.75, outer_gain=0.42) -> Image.Image:
    """Compose a 3-layer emissive bloom (crisp bright core + medium neon halo + wide soft night aura)."""
    h, w = core_mask.shape
    c0 = np.clip(ndi.gaussian_filter(core_mask, sigma=1.2) * core_gain, 0.0, 1.0)
    c1 = np.clip(ndi.gaussian_filter(aura_mask, sigma=8.0) * mid_gain, 0.0, 1.0)
    c2 = np.clip(ndi.gaussian_filter(aura_mask, sigma=26.0) * outer_gain, 0.0, 1.0)

    rgb = np.zeros((h, w, 3), dtype="float32")
    for ch in range(3):
        rgb[..., ch] = (
            c2 * outer_rgb[ch]
            + c1 * mid_rgb[ch]
            + c0 * core_rgb[ch]
        )
    alpha = np.clip(np.maximum(c0, np.maximum(c1 * 0.92, c2 * 0.78)), 0.0, 1.0)
    # Normalize premultiplied color gently so alpha blending looks luminous, never muddy
    safe_a = np.maximum(alpha, 1e-4)
    rgb = np.clip(rgb / np.power(safe_a[..., None], 0.45), 0.0, 255.0)
    rgba = np.dstack((rgb.round().astype("uint8"), (alpha * 255.0).round().clip(0, 255).astype("uint8")))
    return Image.fromarray(rgba, mode="RGBA")


def make_abyss_base_glow(im: Image.Image) -> Image.Image:
    arr = np.asarray(im.convert("RGBA"), dtype="float32")
    r, g, b, a = arr[..., 0], arr[..., 1], arr[..., 2], arr[..., 3]
    fg = a > 128
    h, w = a.shape
    yy, xx = np.mgrid[0:h, 0:w].astype("float32")
    luma = 0.299 * r + 0.587 * g + 0.114 * b

    # 1. Existing violet fissure at base (strongest glow!)
    violet = fg & (b > g * 1.18) & (b > 42) & ((r + b) > g * 2.1)
    fissure = violet.astype("float32") * np.clip((b - g) / 45.0, 0.0, 1.0) * 1.6

    # 2. Carved runes & inscriptions along pilasters and frieze bands (fine etched grooves inside tower silhouette)
    inner = ndi.binary_erosion(fg, iterations=14)
    dog = ndi.gaussian_filter(luma, sigma=1.0) - ndi.gaussian_filter(luma, sigma=3.2)
    # Etched runes are sharp dark grooves (negative DoG) on medium stone, excluding deepest black doorway interior
    etched = inner & (dog < -4.8) & (luma > 24) & (luma < 115)
    # Focus runes on the horizontal inscription bands + vertical carved pilasters (not random rocky rubble at bottom)
    rune_zone = (yy < h * 0.80) & (yy > h * 0.02)
    runes = (etched & rune_zone).astype("float32") * 0.85

    # 3. Ominous cold-violet portal mist emanating cleanly from inside the single arched doorway
    portal_cx, portal_cy = w * 0.35, h * 0.77
    p_dist = np.sqrt(((xx - portal_cx) / (w * 0.055)) ** 2 + ((yy - portal_cy) / (h * 0.065)) ** 2)
    portal_dark = fg & (luma < 24) & (p_dist < 0.95)
    portal_glow = ndi.gaussian_filter(portal_dark.astype("float32"), sigma=7.0) * 0.65

    core = np.clip(fissure * 1.2 + runes * 0.85 + portal_glow * 0.55, 0.0, 1.0)
    aura = np.clip(fissure * 1.4 + runes * 0.55 + portal_glow * 0.90, 0.0, 1.0)
    return build_glow_rgba(
        core, aura,
        core_rgb=(235, 195, 255),   # bright cold lavender-white core
        mid_rgb=(155, 72, 255),     # vivid eldritch amethyst
        outer_rgb=(92, 28, 190),    # deep abyssal purple night aura
        core_gain=1.15, mid_gain=0.95, outer_gain=0.55,
    )


def make_abyss_shaft_glow(im: Image.Image) -> Image.Image:
    arr = np.asarray(im.convert("RGBA"), dtype="float32")
    r, g, b, a = arr[..., 0], arr[..., 1], arr[..., 2], arr[..., 3]
    fg = a > 128
    luma = 0.299 * r + 0.587 * g + 0.114 * b
    inner = ndi.binary_erosion(fg, iterations=12)
    dog = ndi.gaussian_filter(luma, sigma=1.0) - ndi.gaussian_filter(luma, sigma=3.0)
    etched = inner & (dog < -5.2) & (luma > 25) & (luma < 120)
    runes = etched.astype("float32") * 0.78
    return build_glow_rgba(
        runes, runes * 0.85,
        core_rgb=(225, 185, 255),
        mid_rgb=(145, 65, 245),
        outer_rgb=(85, 25, 180),
        core_gain=1.0, mid_gain=0.75, outer_gain=0.40,
    )


def make_abyss_summit_glow(im: Image.Image) -> Image.Image:
    arr = np.asarray(im.convert("RGBA"), dtype="float32")
    r, g, b, a = arr[..., 0], arr[..., 1], arr[..., 2], arr[..., 3]
    fg = a > 128
    h, w = a.shape
    yy, xx = np.mgrid[0:h, 0:w].astype("float32")
    luma = 0.299 * r + 0.587 * g + 0.114 * b

    # 1. Exact violet-etched concentric runic ring on the obsidian summit floor!
    violet = fg & (b > g * 1.07) & (b > 75) & ((b - g) > 10)
    ring_dist = np.sqrt(((xx - w * 0.53) / (w * 0.34)) ** 2 + ((yy - h * 0.49) / (h * 0.32)) ** 2)
    in_arena = ring_dist < 1.05
    rune_ring = (violet & in_arena).astype("float32") * np.clip((b - g) / 22.0, 0.45, 1.35)

    # 2. Bright carved rune letters inside the ring
    dog = ndi.gaussian_filter(luma, sigma=0.9) - ndi.gaussian_filter(luma, sigma=2.6)
    rune_letters = (fg & in_arena & (ring_dist > 0.15) & (ring_dist < 0.92) & (dog > 5.0) & (b > g + 4)).astype("float32") * 1.15

    core = np.clip(rune_ring * 0.95 + rune_letters * 1.15, 0.0, 1.0)
    aura = np.clip(rune_ring * 1.15 + rune_letters * 0.90, 0.0, 1.0)
    return build_glow_rgba(
        core, aura,
        core_rgb=(240, 205, 255),
        mid_rgb=(162, 78, 255),
        outer_rgb=(98, 32, 200),
        core_gain=1.20, mid_gain=0.95, outer_gain=0.52,
    )


def make_knowledge_glow(im: Image.Image, is_summit: bool) -> Image.Image:
    """Warm golden-cyan arcane glow for Knowledge Tower at night."""
    arr = np.asarray(im.convert("RGBA"), dtype="float32")
    r, g, b, a = arr[..., 0], arr[..., 1], arr[..., 2], arr[..., 3]
    fg = a > 128
    h, w = a.shape
    yy, xx = np.mgrid[0:h, 0:w].astype("float32")
    luma = 0.299 * r + 0.587 * g + 0.114 * b

    if is_summit:
        ring_dist = np.sqrt(((xx - w * 0.48) / (w * 0.34)) ** 2 + ((yy - h * 0.50) / (h * 0.32)) ** 2)
        dog = ndi.gaussian_filter(luma, sigma=1.0) - ndi.gaussian_filter(luma, sigma=3.0)
        inlay = (fg & (ring_dist < 0.92) & (dog < -6.0) & (luma > 90) & (luma < 185)).astype("float32") * 0.85
        core, aura = inlay, inlay * 0.9
    else:
        # Warm lantern glow from entrance arch and upper gallery arches
        cx, cy = w * 0.47, h * 0.72
        arch = np.exp(-(((xx - cx) / (w * 0.11)) ** 2 + ((yy - cy) / (h * 0.08)) ** 2)) * fg.astype("float32")
        core, aura = arch * 0.85, arch * 1.1

    return build_glow_rgba(
        core, aura,
        core_rgb=(255, 245, 200),
        mid_rgb=(110, 215, 255),
        outer_rgb=(50, 140, 220),
        core_gain=1.0, mid_gain=0.85, outer_gain=0.45,
    )


def apply_night_grade(im: Image.Image, darkness: float = 0.26) -> Image.Image:
    """Tint a daytime scene into deep moonlit desert night (cool indigo-blue shadows)."""
    arr = np.asarray(im.convert("RGBA"), dtype="float32")
    arr[..., 0] *= darkness * 0.72
    arr[..., 1] *= darkness * 0.82
    arr[..., 2] *= darkness * 1.25
    return Image.fromarray(arr.clip(0, 255).round().astype("uint8"), mode="RGBA")


def main() -> None:
    REV.mkdir(parents=True, exist_ok=True)
    mpath_g = OUT_GAME / "manifest.json"
    m = json.loads(mpath_g.read_text("utf-8"))

    glow_builders = {
        "abyss_tower_base":       make_abyss_base_glow,
        "abyss_tower_shaft":      make_abyss_shaft_glow,
        "abyss_tower_summit":     make_abyss_summit_glow,
        "knowledge_tower_base":   lambda im: make_knowledge_glow(im, False),
        "knowledge_tower_summit": lambda im: make_knowledge_glow(im, True),
    }

    glow_imgs: dict[str, Image.Image] = {}
    for rec in m["assets"]:
        key = rec["key"]
        if key not in glow_builders:
            continue
        base_im = Image.open(OUT_GAME / rec["file"]).convert("RGBA")
        glow_im = glow_builders[key](base_im)
        gname = f"{key}_glow.png"
        out_g = OUT_GAME / gname
        out_c = OUT_COMP / gname
        glow_im.save(out_g, optimize=True)
        shutil.copyfile(out_g, out_c)
        glow_imgs[key] = glow_im

        rec["glowFile"] = gname
        rec["glowSha256"] = hashlib.sha256(out_g.read_bytes()).hexdigest()
        rec["glowBlend"] = "screen"
        rec["glowNightIntensity"] = 1.0
        rec["glowDayIntensity"] = 0.15
        rec["glowPulsePeriodSec"] = 3.2
        print(f"[GLOW] {gname:32s} {glow_im.width}x{glow_im.height}")

    payload = (json.dumps(m, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    mpath_g.write_bytes(payload)
    (OUT_COMP / "manifest.json").write_bytes(payload)

    # Render NIGHT PREVIEW (Abyss Tower base on moonlit sand + Abyss Tower summit at night!)
    tile = Image.open(SAND_TILE).convert("RGBA").resize((256, 256), Image.Resampling.LANCZOS)
    day_left = Image.new("RGBA", (800, 900))
    for ty in range(0, 900, 256):
        for tx in range(0, 800, 256):
            day_left.paste(tile, (tx, ty))

    chibi = Image.open(CHIBI_PATH).convert("RGBA")
    chibi = chibi.crop(chibi.getchannel("A").getbbox())
    ch_h = 75
    ch_w = round(chibi.width * ch_h / chibi.height)
    chibi_s = chibi.resize((ch_w, ch_h), Image.Resampling.LANCZOS)

    tb = Image.open(OUT_GAME / "abyss_tower_base.png").convert("RGBA")
    tb_g = glow_imgs["abyss_tower_base"]
    tw = 620
    th = round(tb.height * tw / tb.width)
    tb_s = tb.resize((tw, th), Image.Resampling.LANCZOS)
    tb_gs = tb_g.resize((tw, th), Image.Resampling.LANCZOS)

    day_left.alpha_composite(tb_s, (400 - tw // 2, 780 - th))
    day_left.alpha_composite(chibi_s, (400 - ch_w // 2, 755))
    night_left = apply_night_grade(day_left, darkness=0.28)
    night_left.alpha_composite(tb_gs, (400 - tw // 2, 780 - th))

    # Right half: Abyss Tower Summit at night with glowing runic floor!
    night_right = Image.new("RGBA", (800, 900), (8, 7, 16, 255))
    ts = Image.open(OUT_GAME / "abyss_tower_summit.png").convert("RGBA")
    ts_g = glow_imgs["abyss_tower_summit"]
    sw = 680
    sh = round(ts.height * sw / ts.width)
    ts_s = ts.resize((sw, sh), Image.Resampling.LANCZOS)
    ts_gs = ts_g.resize((sw, sh), Image.Resampling.LANCZOS)

    summit_layer = Image.new("RGBA", (800, 900), (0, 0, 0, 0))
    summit_layer.alpha_composite(ts_s, (400 - sw // 2, 460 - sh // 2))
    summit_layer.alpha_composite(chibi_s, (400 - ch_w // 2 + 20, 460 - ch_h // 2 + 10))
    night_right.alpha_composite(apply_night_grade(summit_layer, darkness=0.34))
    night_right.alpha_composite(ts_gs, (400 - sw // 2, 460 - sh // 2))

    # Combine side-by-side night preview
    night_scene = Image.new("RGBA", (1600, 900), (8, 7, 16, 255))
    night_scene.paste(night_left, (0, 0))
    night_scene.paste(night_right, (800, 0))
    d = ImageDraw.Draw(night_scene)
    f = load_font(21)
    d.rectangle((0, 0, 1600, 44), fill=(6, 5, 12, 210))
    d.text((20, 10), "НОЧЬ · Башня Бездны (abyss_tower_base_glow.png): руны, портал и разлом светятся в темноте", font=f, fill=(235, 215, 255, 255))
    d.text((820, 10), "НОЧЬ · Вершина Башни Бездны (abyss_tower_summit_glow.png): горящий рунический круг", font=f, fill=(235, 215, 255, 255))
    d.line([(800, 0), (800, 900)], fill=(70, 50, 110, 255), width=3)
    night_scene.convert("RGB").save(REV / "abyss_tower_night_preview.jpg", quality=92)

    # Animated pulsing night WebP (12 frames smooth breathing glow!)
    pulse_frames = []
    nl_base = apply_night_grade(day_left, darkness=0.28).resize((480, 540), Image.Resampling.LANCZOS)
    nr_base = Image.new("RGBA", (800, 900), (8, 7, 16, 255))
    nr_base.alpha_composite(apply_night_grade(summit_layer, darkness=0.34))
    nr_base = nr_base.resize((480, 540), Image.Resampling.LANCZOS)

    gl_l = Image.new("RGBA", (800, 900), (0, 0, 0, 0))
    gl_l.alpha_composite(tb_gs, (400 - tw // 2, 780 - th))
    gl_l = gl_l.resize((480, 540), Image.Resampling.LANCZOS)

    gl_r = Image.new("RGBA", (800, 900), (0, 0, 0, 0))
    gl_r.alpha_composite(ts_gs, (400 - sw // 2, 460 - sh // 2))
    gl_r = gl_r.resize((480, 540), Image.Resampling.LANCZOS)

    for i in range(12):
        amp = 0.55 + 0.45 * np.sin(2.0 * np.pi * i / 12.0)
        fr = Image.new("RGBA", (960, 540), (8, 7, 16, 255))
        fr.paste(nl_base, (0, 0))
        fr.paste(nr_base, (480, 0))
        for gx, g_im in [(0, gl_l), (480, gl_r)]:
            ga = np.asarray(g_im, dtype="float32").copy()
            ga[..., 3] = np.clip(ga[..., 3] * amp, 0, 255)
            fr.alpha_composite(Image.fromarray(ga.round().astype("uint8"), mode="RGBA"), (gx, 0))
        pulse_frames.append(fr)

    pulse_frames[0].save(
        REV / "abyss_tower_night_pulse.webp",
        save_all=True,
        append_images=pulse_frames[1:],
        duration=160,
        loop=0,
        quality=88,
    )
    print(f"Saved {REV / 'abyss_tower_night_preview.jpg'} and {REV / 'abyss_tower_night_pulse.webp'}")


if __name__ == "__main__":
    main()
