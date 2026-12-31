"""Regenerate village_smithy and army_smithy strictly matching the gritty dark-fantasy 2D ink-and-painterly
game building style of settlement_bakery (bakery.png), package them to smith-v1 + Asset Composer, and build comparison sheet."""
from __future__ import annotations

import hashlib
import json
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage as ndi

sys.path.insert(0, r"C:\theend\engine\art-reviews\telfaren-gemini")
import gen_image_api as api  # noqa: E402

BAKERY = Path(r"C:\theend\engine\output\migration-archives\20261022T053308Z\restore-rehearsal\composer-workspace\artifacts\asset-composer\public\asset-packs\settlement-buildings-v1\bakery.png")
Q11_SRC = Path(r"C:\theend\engine\art-reviews\smith-v1-q11\sources")
Q11_REV = Path(r"C:\theend\engine\art-reviews\smith-v1-q11\review")
OUT = Path(r"C:\theend\engine\assets\smith-v1")
OUT_COMP = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\smith-v1")


def sha256_file(p: Path) -> str:
    return hashlib.sha256(p.read_bytes()).hexdigest()


def unmatte_magenta(im: Image.Image) -> Image.Image:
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
    if n > 1:
        cnts = np.bincount(lbls.ravel())
        mx = int(cnts[1:].max())
        fg = fg & (cnts[lbls] >= max(60, int(mx * 0.02)))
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


def fit_bottom(im: Image.Image, tw: int, th: int) -> Image.Image:
    crop = im.crop(im.getchannel("A").getbbox())
    s = min((tw - 20) / crop.width, (th - 16) / crop.height)
    rs = crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS)
    canv = Image.new("RGBA", (tw, th), (0, 0, 0, 0))
    canv.alpha_composite(rs, ((tw - rs.width) // 2, th - rs.height))
    return canv


def main() -> None:
    # Crop just the completed top-right building from bakery.png as a crystal-clear single reference!
    bk_full = Image.open(BAKERY).convert("RGBA")
    bw, bh = bk_full.size
    bk_ref = bk_full.crop((round(bw * 0.65), 0, bw, round(bh * 0.52)))
    bk_ref_path = Q11_SRC / "_ref_settlement_bakery.png"
    bk_ref.save(bk_ref_path)

    style = (
        "Match the EXACT 2D gritty adult dark-fantasy RPG building art style, camera angle, earthy muted palette, "
        "fine hand-drawn dark ink pen outlines, rough weathered timber posts, mossy fieldstone masonry, and textured painterly shading of the reference building (settlement_bakery). "
        "NOT bright orange cartoon Warcraft style! Earthy, grounded, weathered medieval realism matching the reference building 1-to-1. "
        "Solid flat bright magenta #FF00FF background filling all four edges with >=12% empty margin, NO ground grass/dirt skirt, NO drop shadow, NO text."
    )

    jobs = [
        (
            "village_smithy", 1600, 1500,
            f"{style} Draw a medieval VILLAGE SMITHY (village_smithy, 8 m wide): weathered rough fieldstone and dark timber-framed workshop, "
            "an open front timber lean-to awning/porch (COMPLETELY EMPTY inside the open awning — no anvil, no forge, no clutter so the game places furniture!), "
            "a sturdy stone chimney rising from the weathered dark shingle roof, and a neatly stacked firewood woodpile sheltered on the side.",
        ),
        (
            "army_smithy", 2200, 1800,
            f"{style} Draw a long medieval ARMY / GARRISON SMITHY (army_smithy, 11 m wide): long heavy rough fieldstone and dark weathered timber military forge hall, "
            "TWO tall sturdy stone chimneys rising from the weathered dark slate/shingle roof, and wide double iron-bound timber wagon gates at the front.",
        ),
    ]

    man_path = OUT / "manifest.json"
    manifest = json.loads(man_path.read_text("utf-8"))
    by_id = {rec["id"]: rec for rec in manifest["assets"]}

    saved = {}
    for nm, tw, th, prompt in jobs:
        out_src = Q11_SRC / f"{nm}_v2.png"
        api.generate_image(prompt=prompt, out_path=out_src, ref_paths=[bk_ref_path], aspect_ratio="1:1", image_size="1K")
        im = fit_bottom(unmatte_magenta(Image.open(out_src)), tw, th)
        p = OUT / f"{nm}.png"
        im.save(p, optimize=True)
        (OUT_COMP / p.name).write_bytes(p.read_bytes())
        by_id[nm]["sha256"] = sha256_file(p)
        saved[nm] = im
        print(f"[REBUILT] {nm} {im.size}")

    manifest["assets"] = list(by_id.values())
    payload = (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    man_path.write_bytes(payload)
    (OUT_COMP / "manifest.json").write_bytes(payload)

    # Build side-by-side comparison sheet: settlement_bakery (ref) | village_smithy v2 | army_smithy v2!
    sh = Image.new("RGBA", (1860, 680), (128, 128, 128, 255))
    d = ImageDraw.Draw(sh)
    font = ImageFont.truetype(r"C:\Windows\Fonts\segoeui.ttf", 20)
    d.rectangle([0, 0, 1860, 54], fill=(38, 36, 34, 255))
    d.text((20, 14), "Сравнение зданий кузницы (v2) рядом с референсом игры settlement_bakery", font=font, fill=(244, 240, 232, 255))
    for i, (lbl, im) in enumerate([
        ("Референс игры: settlement_bakery", bk_ref),
        ("village_smithy (v2, 8 м)", saved["village_smithy"]),
        ("army_smithy (v2, 11 м)", saved["army_smithy"]),
    ]):
        c = im.crop(im.getchannel("A").getbbox())
        c.thumbnail((560, 540), Image.Resampling.LANCZOS)
        sh.alpha_composite(c, (30 + i * 600 + (560 - c.width) // 2, 72 + (545 - c.height) // 2))
        d.text((120 + i * 600, 632), lbl, font=font, fill=(18, 18, 22, 255))
    sh.convert("RGB").save(Q11_REV / "q11_buildings_vs_bakery.jpg", quality=92)
    print("Saved comparison sheet:", Q11_REV / "q11_buildings_vs_bakery.jpg")


if __name__ == "__main__":
    main()
