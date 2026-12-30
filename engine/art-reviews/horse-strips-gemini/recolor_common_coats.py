"""Create 3 common horse coats (black, dappled grey, chestnut with white socks) from horse_common_bay_tack strips.

Preserves leather saddle, cream felt saddlecloth, metal stirrups, and eyes while recoloring coat/mane/lower legs.
"""
from __future__ import annotations

from pathlib import Path
import numpy as np
from PIL import Image
from scipy import ndimage as ndi

GAME_DIR = Path(r"C:\theend\engine\assets\horse-strips-v1")
REV_DIR = Path(r"C:\theend\engine\art-reviews\horse-strips-gemini\review")
REV_DIR.mkdir(parents=True, exist_ok=True)

ACTIONS = [
    "idle", "walk", "trot", "run", "charge", "stop", "jump", "rear",
    "attack", "hurt", "death", "alert", "guard", "eat", "sleep",
]


def build_dapple_field(h: int, w: int) -> np.ndarray:
    """Smooth organic dappled pattern for dappled grey coat."""
    yy, xx = np.mgrid[0:h, 0:w].astype("float32")
    d = (
        np.sin(xx * 0.24 + np.sin(yy * 0.17) * 1.4) *
        np.cos(yy * 0.26 + np.cos(xx * 0.15) * 1.4)
    )
    return np.clip((d + 1.0) * 0.5, 0.0, 1.0)


def recolor_strip(im: Image.Image, coat: str) -> Image.Image:
    arr = np.asarray(im.convert("RGBA"), dtype="float32")
    r, g, b, a = arr[..., 0], arr[..., 1], arr[..., 2], arr[..., 3]
    fg = a > 12

    # Separate bay coat pixels (warm reddish-brown: R clearly > G > B) from cream saddlecloth (high G & B) and dark mane/hooves
    sat = np.maximum(np.maximum(r, g), b) - np.minimum(np.minimum(r, g), b)
    luma = 0.299 * r + 0.587 * g + 0.114 * b

    # Cream/tan felt saddlecloth is bright & less red-dominant than mahogany bay coat
    is_cloth = fg & (luma > 135) & (g > 115) & ((r - b) < 75)
    # Bay horse coat: warm mahogany-reddish (R > G*1.18 and R > B*1.65)
    is_bay = fg & ~is_cloth & (r > g * 1.15) & (r > b * 1.55) & (luma > 28)
    # Smooth coat weight so transitions around outlines/mane stay natural
    coat_w = ndi.gaussian_filter(is_bay.astype("float32"), sigma=0.8) * fg.astype("float32")

    out = arr.copy()
    if coat == "black":
        # Sleek obsidian-black warhorse with subtle cool blue-charcoal muscular sheen
        tr = luma * 0.34 + 6.0
        tg = luma * 0.35 + 7.0
        tb = luma * 0.40 + 10.0
        out[..., 0] = r * (1 - coat_w) + tr * coat_w
        out[..., 1] = g * (1 - coat_w) + tg * coat_w
        out[..., 2] = b * (1 - coat_w) + tb * coat_w
    elif coat == "grey":
        # Dappled silver-grey horse (серая в яблоках)
        dapple = build_dapple_field(arr.shape[0], arr.shape[1])
        # Lighter dappled spots on mid-tones, darker slate shading in shadows
        base = np.clip(luma * 1.48 + 26.0, 20.0, 232.0)
        mod = 0.84 + 0.22 * dapple
        tr = base * mod * 0.98
        tg = base * mod * 0.99
        tb = base * mod * 1.03
        out[..., 0] = r * (1 - coat_w) + tr * coat_w
        out[..., 1] = g * (1 - coat_w) + tg * coat_w
        out[..., 2] = b * (1 - coat_w) + tb * coat_w
    elif coat == "chestnut":
        # Bright golden-copper chestnut with white lower leg socks (рыжая с белыми чулками)
        tr = np.clip(r * 1.18 + 14.0, 0, 250)
        tg = np.clip(g * 1.16 + 8.0, 0, 220)
        tb = np.clip(b * 0.95, 0, 170)
        out[..., 0] = r * (1 - coat_w) + tr * coat_w
        out[..., 1] = g * (1 - coat_w) + tg * coat_w
        out[..., 2] = b * (1 - coat_w) + tb * coat_w
        # White socks on lower legs (y between 275 and 322, dark leg pixels just above hooves)
        h, w = arr.shape[:2]
        yy = np.arange(h)[:, None]
        sock_band = fg & (yy >= 278) & (yy <= 322) & (luma < 95) & (luma > 18)
        sw = ndi.gaussian_filter(sock_band.astype("float32"), sigma=1.0) * fg.astype("float32")
        out[..., 0] = out[..., 0] * (1 - sw) + np.clip(luma * 2.2 + 125.0, 130, 240) * sw
        out[..., 1] = out[..., 1] * (1 - sw) + np.clip(luma * 2.15 + 120.0, 125, 236) * sw
        out[..., 2] = out[..., 2] * (1 - sw) + np.clip(luma * 2.05 + 112.0, 118, 228) * sw

    out[..., :3] = np.clip(out[..., :3], 0, 255)
    return Image.fromarray(out.round().astype("uint8"), mode="RGBA")


def main() -> None:
    preview = Image.new("RGBA", (512 * 4, 384), (24, 24, 28, 255))
    bay_idle = Image.open(GAME_DIR / "horse_common_bay_tack_idle-right.png").crop((0, 0, 512, 384))
    preview.alpha_composite(bay_idle, (0, 0))

    for col, coat in enumerate(["black", "grey", "chestnut"], start=1):
        for act in ACTIONS:
            for side in ("right", "left"):
                src = GAME_DIR / f"horse_common_bay_tack_{act}-{side}.png"
                if not src.exists():
                    continue
                dst = GAME_DIR / f"horse_common_{coat}_tack_{act}-{side}.png"
                rec = recolor_strip(Image.open(src), coat)
                rec.save(dst, optimize=True)
                if act == "idle" and side == "right":
                    preview.alpha_composite(rec.crop((0, 0, 512, 384)), (col * 512, 0))
        print(f"Generated all 15 actions RIGHT/LEFT for horse_common_{coat}_tack")

    preview.convert("RGB").save(REV_DIR / "check_4_common_coats.jpg", quality=92)
    print(f"Saved {REV_DIR / 'check_4_common_coats.jpg'}")


if __name__ == "__main__":
    main()
