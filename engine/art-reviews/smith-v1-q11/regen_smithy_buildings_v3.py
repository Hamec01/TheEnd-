"""Regenerate village_smithy (v3) and army_smithy (v3) strictly matching the EXACT chunky, warm, clean,
storybook-fantasy 2D building style of the game's top-row houses (fantasy-village-v1)!"""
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

USER_REF = Path(r"C:/Users/Ham_h/.gemini/antigravity/brain/d3a69914-4795-4e39-b13e-343d2dbc7133/.user_uploaded/media_1798715356385_2e6586ac.jpg")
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
    # Crop ONLY the top row of the user's uploaded image (the 3 real game houses!) so the model matches ONLY them!
    ur = Image.open(USER_REF).convert("RGB")
    uw, uh = ur.size
    top_row = ur.crop((0, 0, uw, round(uh * 0.49)))
    ref_path = Q11_SRC / "_ref_top_row_game_houses.png"
    top_row.save(ref_path)

    style = (
        "Match the EXACT 2D painted fantasy RPG building art style, camera angle, chunky chibi-world proportions, "
        "warm inviting color palette, clean warm-brown outlines, chunky rounded dressed light-grey/warm-beige stone blocks, "
        "rich honey-brown/chestnut timber beams, warm glowing amber leaded windows, and crisp clean painterly shading of the 3 reference buildings! "
        "ZERO gritty black crosshatching, ZERO dark muddy grimdark gloom, ZERO mossy black clutter — keep the exact clean, readable, warm-toned painted style of the 3 reference buildings! "
        "Solid flat bright magenta #FF00FF background filling all four edges with >=12% empty margin, NO ground grass patch, NO drop shadow, NO text."
    )

    jobs = [
        (
            "village_smithy", 1600, 1500,
            f"{style} Draw a medieval VILLAGE SMITHY (village_smithy, 8 m wide) that looks like it belongs right next to the 3 reference houses: "
            "chunky warm-grey stone foundation and cream-plaster/half-timber walls with thick honey-brown wooden beams, "
            "a warm terracotta-brown/dark-red shingled pitched roof with a chunky stone chimney, "
            "an open front timber awning/porch supported by thick wooden posts (COMPLETELY EMPTY inside the open awning — no anvil, no forge, no clutter!), "
            "and a neat stacked firewood woodpile sheltered under a small side roof on the right.",
        ),
        (
            "army_smithy", 2200, 1800,
            f"{style} Draw a grand medieval ARMY / GARRISON SMITHY (army_smithy, 11 m wide) that looks like it belongs right next to the 3 reference houses (especially matching the sturdy stonework & warm copper/terracotta/timber feel of the 1st and 3rd reference houses!): "
            "long chunky dressed warm-grey stone hall with thick honey-brown timber framing, warm dark-slate/terracotta tiled roof, "
            "TWO chunky stone chimneys with warm terracotta/stone caps, wide double iron-bound honey-brown wooden wagon gates at the front, and warm glowing amber workshop windows.",
        ),
    ]

    man_path = OUT / "manifest.json"
    manifest = json.loads(man_path.read_text("utf-8"))
    by_id = {rec["id"]: rec for rec in manifest["assets"]}

    saved = {}
    for nm, tw, th, prompt in jobs:
        out_src = Q11_SRC / f"{nm}_v3.png"
        api.generate_image(prompt=prompt, out_path=out_src, ref_paths=[ref_path], aspect_ratio="1:1", image_size="1K")
        im = fit_bottom(unmatte_magenta(Image.open(out_src)), tw, th)
        p = OUT / f"{nm}.png"
        im.save(p, optimize=True)
        (OUT_COMP / p.name).write_bytes(p.read_bytes())
        by_id[nm]["sha256"] = sha256_file(p)
        saved[nm] = im
        print(f"[REBUILT v3] {nm} {im.size}")

    manifest["assets"] = list(by_id.values())
    payload = (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    man_path.write_bytes(payload)
    (OUT_COMP / "manifest.json").write_bytes(payload)

    # Build comparison sheet on the EXACT same sage-green background as the user's screenshot!
    sh = Image.new("RGBA", (1840, 1120), (112, 124, 102, 255))
    d = ImageDraw.Draw(sh)
    font = ImageFont.truetype(r"C:\Windows\Fonts\segoeui.ttf", 20)
    # Paste top row reference at top
    tr_s = top_row.resize((1760, round(top_row.height * 1760 / top_row.width)), Image.Resampling.LANCZOS)
    sh.paste(tr_s, (40, 20))
    # Paste our 2 new v3 smithies right below on the exact same sage-green bg!
    v_c = saved["village_smithy"].crop(saved["village_smithy"].getchannel("A").getbbox())
    v_c.thumbnail((620, 500), Image.Resampling.LANCZOS)
    a_c = saved["army_smithy"].crop(saved["army_smithy"].getchannel("A").getbbox())
    a_c.thumbnail((840, 520), Image.Resampling.LANCZOS)
    sh.alpha_composite(v_c, (140, 560))
    sh.alpha_composite(a_c, (880, 540))
    d.text((310, 1075), "village_smithy (v3, 8 м)", font=font, fill=(245, 242, 232, 255))
    d.text((1180, 1075), "army_smithy (v3, 11 м)", font=font, fill=(245, 242, 232, 255))
    sh.convert("RGB").save(Q11_REV / "q11_buildings_v3_comparison.jpg", quality=92)
    print("Saved v3 comparison sheet:", Q11_REV / "q11_buildings_v3_comparison.jpg")


if __name__ == "__main__":
    main()
