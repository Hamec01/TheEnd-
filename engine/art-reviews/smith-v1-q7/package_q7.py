"""Package all 72 Queue 7 parts (Parts 19-21: maces, flails/chains, spears),
update smith-v1/manifest.json (game + Asset Composer), run check-sprite-edges.py,
and build the Queue 7 review sheet: 16 assembled maces/flails/spears on #808080!"""
from __future__ import annotations

import hashlib
import json
import re
import subprocess
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage as ndi

REPO = Path(r"C:\theend\engine")
Q7_ROOT = REPO / "art-reviews" / "smith-v1-q7"
SRC = Q7_ROOT / "sources"
REV = Q7_ROOT / "review"
META_JSON = Q7_ROOT / "q7_items.json"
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
        fg = fg & (cnts[lbls] >= max(40, int(mx * 0.02)))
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


def calibrate_steel(im: Image.Image, target_mean: float = 152.0, preserve_materials: bool = False) -> Image.Image:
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
    clear = a < 16
    if clear.any() and (~clear).any():
        iy, ix = ndi.distance_transform_edt(a < 128, return_distances=False, return_indices=True)
        arr[clear, :3] = arr[iy[clear], ix[clear], :3]
        arr[clear, 3] = 0
    return Image.fromarray(arr.clip(0, 255).round().astype("uint8"), mode="RGBA")


def extract_cm(desc: str, default_cm: int) -> int:
    m = re.search(r"(\d+)\s*см", desc)
    return int(m.group(1)) if m else default_cm


def parse_canvas(s: str) -> tuple[int, int]:
    m = re.search(r"(\d+)\s*[×x]\s*(\d+)", s)
    return (int(m.group(1)), int(m.group(2))) if m else (800, 800)


def place_item(item: dict) -> tuple[Image.Image, list[int], str, dict]:
    sec, nm, desc = item["section"], item["id"], item["desc"]
    cw, ch = parse_canvas(item["canvas"])
    raw = unmatte_magenta(Image.open(SRC / f"{nm}.png"))
    crop = raw.crop(raw.getchannel("A").getbbox())
    preserve_mat = any(k in desc.lower() for k in ("золот", "кост", "рог", "дерев", "кожа", "камен", "бронз", "мед"))

    if sec == 19:  # Maces 800x800, socket on axis x=400 y=420..540
        s = min(320 / crop.width, 360 / crop.height)
        rs = calibrate_steel(crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS), 152.0, preserve_mat)
        canv = Image.new("RGBA", (cw, ch), (0, 0, 0, 0))
        canv.alpha_composite(rs, (cw // 2 - rs.width // 2, 540 - rs.height))
        return canv, [cw // 2, 420], "mace_head", {}

    if sec == 20:  # Flails & chain links
        if cw < 400:  # Chain link sprite
            s = min((cw - 16) / crop.width, (ch - 16) / crop.height)
            rs = calibrate_steel(crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS), 152.0, preserve_mat)
            canv = Image.new("RGBA", (cw, ch), (0, 0, 0, 0))
            canv.alpha_composite(rs, (cw // 2 - rs.width // 2, ch // 2 - rs.height // 2))
            return canv, [cw // 2, ch // 2], "chain_link", {}
        # Flail weight on 800x800: eye-ring at (400, 420), hangs DOWN!
        s = min(280 / crop.width, 310 / crop.height)
        rs = calibrate_steel(crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS), 152.0, preserve_mat)
        canv = Image.new("RGBA", (cw, ch), (0, 0, 0, 0))
        canv.alpha_composite(rs, (cw // 2 - rs.width // 2, 420))
        return canv, [cw // 2, 420], "flail_head", {}

    if sec == 21:  # Spearheads & polearm heads 800x800, socket y=420..540, blade UP!
        cm = extract_cm(desc, 30)
        th = max(210, min(520, cm * 8 + 110))
        s = min(300 / crop.width, th / crop.height)
        rs = calibrate_steel(crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS), 153.0, preserve_mat)
        canv = Image.new("RGBA", (cw, ch), (0, 0, 0, 0))
        canv.alpha_composite(rs, (cw // 2 - rs.width // 2, 540 - rs.height))
        return canv, [cw // 2, 420], "spear_head", dict(bladeCm=cm)

    raise ValueError(sec)


def main() -> None:
    REV.mkdir(parents=True, exist_ok=True)
    items = json.loads(META_JSON.read_text("utf-8"))
    man_path = OUT / "manifest.json"
    manifest = json.loads(man_path.read_text("utf-8"))
    by_id = {rec["id"]: rec for rec in manifest["assets"]}
    edge_files = []
    by_sec: dict[int, list[str]] = {19: [], 20: [], 21: []}

    for it in items:
        im, joint, cat, extra = place_item(it)
        nm = it["id"]
        p = OUT / f"{nm}.png"
        im.save(p, optimize=True)
        (OUT_COMP / p.name).write_bytes(p.read_bytes())
        edge_files.append(str(p))
        by_sec[it["section"]].append(nm)
        by_id[nm] = dict(
            id=nm, file=p.name, category=cat,
            imageWidth=im.width, imageHeight=im.height, joint=joint,
            pixelsPerCm=8, tier=("unique" if it["tier"] == "уникальная" else "standard"),
            sha256=sha256_file(p), **extra,
        )
    print(f"Packaged all {len(items)} Queue 7 assets!", flush=True)

    manifest["name"] = "THE END · Кузня (проба + очереди 1–7)"
    manifest["status"] = "q7-for-author-review"
    manifest["assets"] = list(by_id.values())
    payload = (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    man_path.write_bytes(payload)
    (OUT_COMP / "manifest.json").write_bytes(payload)

    r = subprocess.run([sys.executable, str(CHECK_EDGES), *edge_files], capture_output=True, text=True)
    print("check-sprite-edges RC:", r.returncode)
    out_lines = r.stdout.strip().splitlines()
    print(out_lines[-1] if out_lines else "")

    # Build 16 assembled showcase (8 maces + 8 spears on hafts, plus flails!) on #808080
    haft_s = Image.open(OUT / "haft_mid_oak.png").convert("RGBA")
    haft_l = Image.open(OUT / "haft_long_ash.png").convert("RGBA")
    font, tfont = load_font(12), load_font(22)
    cw, ch = 250, 440
    sh = Image.new("RGBA", (cw * 8 + 40, ch * 2 + 76), (128, 128, 128, 255))
    d = ImageDraw.Draw(sh)
    d.rectangle([0, 0, sh.width, 54], fill=(38, 36, 34, 255))
    d.text((20, 14), "THE END · Кузня · Очередь 7 (части 19–21): 16 собранных булав, кистеней и копий (72 новые детали) на #808080", font=tfont, fill=(244, 240, 232, 255))

    picks = [(by_sec[19][(i * 3) % len(by_sec[19])], haft_s) for i in range(6)]
    flails_800 = [n for n in by_sec[20] if Image.open(OUT / f"{n}.png").width == 800]
    picks += [(flails_800[i % len(flails_800)], haft_s) for i in range(2)]
    picks += [(by_sec[21][(i * 4) % len(by_sec[21])], haft_l) for i in range(8)]

    for idx, (nm, h_im) in enumerate(picks):
        r_i, c_i = idx // 8, idx % 8
        canv = Image.new("RGBA", (900, 1850), (0, 0, 0, 0))
        canv.alpha_composite(h_im, (50 + 400 - 160, 50 + 420 - 60))
        canv.alpha_composite(Image.open(OUT / f"{nm}.png").convert("RGBA"), (50, 50))
        wc = canv.crop(canv.getchannel("A").getbbox())
        wc.thumbnail((cw - 20, ch - 52), Image.Resampling.LANCZOS)
        sh.alpha_composite(wc, (20 + c_i * cw + (cw - wc.width) // 2, 64 + r_i * ch + (ch - 42 - wc.height) // 2))
        d.text((20 + c_i * cw + 8, 64 + r_i * ch + ch - 30), nm[:30], font=font, fill=(18, 18, 22, 255))
    sh.convert("RGB").save(REV / "q7_16_maces_flails_spears.jpg", quality=92)
    print("Saved Queue 7 review sheet to", REV / "q7_16_maces_flails_spears.jpg")


if __name__ == "__main__":
    main()
