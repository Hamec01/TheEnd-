"""Package all 62 Queue 11 parts (Parts 5 & 32: 40 shields/bosses on 880x1200, Part 7: 12 seamless transparent 512x512 metal patterns,
Part 8: 10 warm clean smithy props & 2 buildings), update manifest.json (game + Asset Composer), run edge checks, and build review sheet!"""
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
Q11_ROOT = REPO / "art-reviews" / "smith-v1-q11"
SRC = Q11_ROOT / "sources"
REV = Q11_ROOT / "review"
META_JSON = Q11_ROOT / "q11_items.json"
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


def calibrate_steel(im: Image.Image, target_mean: float = 152.0, preserve_materials: bool = True) -> Image.Image:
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


def make_seamless_pattern(src_path: Path, size: int = 512) -> Image.Image:
    """Convert generated metal texture into a seamless 512x512 RGBA overlay (mid-grey transparent, markings opaque!)."""
    im = Image.open(src_path).convert("RGB").resize((size, size), Image.Resampling.LANCZOS)
    arr = np.asarray(im, dtype="float32")
    # Make strictly seamless via 4-way mirror/offset cross-fade across wrap seams
    half = size // 2
    rolled = np.roll(np.roll(arr, half, axis=0), half, axis=1)
    yy, xx = np.mgrid[0:size, 0:size]
    wx = np.sin(np.pi * xx / size) ** 2
    wy = np.sin(np.pi * yy / size) ** 2
    w = (wx * wy)[..., None]
    seam = arr * w + rolled * (1.0 - w)

    # Estimate median background color; pixels deviating from median become visible overlay alpha!
    med = np.median(seam.reshape(-1, 3), axis=0)
    diff = np.linalg.norm(seam - med, axis=-1)
    alpha = np.clip((diff - 10.0) / 55.0, 0.0, 1.0) * 215.0
    out = np.dstack((seam.clip(0, 255).round().astype("uint8"), alpha.clip(0, 255).round().astype("uint8")))
    return Image.fromarray(out, mode="RGBA")


def parse_canvas(s: str) -> tuple[int, int]:
    m = re.search(r"(\d+)\s*[×x]\s*(\d+)", s)
    return (int(m.group(1)), int(m.group(2))) if m else (512, 512)


def fit_bottom(im: Image.Image, tw: int, th: int, pad_lr: int = 8, pad_top: int = 6) -> Image.Image:
    bb = im.getchannel("A").getbbox()
    crop = im.crop(bb)
    s = min((tw - pad_lr * 2) / crop.width, (th - pad_top) / crop.height)
    nw, nh = max(1, round(crop.width * s)), max(1, round(crop.height * s))
    rs = crop.resize((nw, nh), Image.Resampling.LANCZOS)
    canv = Image.new("RGBA", (tw, th), (0, 0, 0, 0))
    canv.alpha_composite(rs, ((tw - nw) // 2, th - nh))
    return canv


def place_item(item: dict) -> tuple[Image.Image, list[int], str, bool, dict]:
    sec, nm = item["section"], item["id"]
    cw, ch = parse_canvas(item["canvas"])

    if sec in (5, 32):  # Shields & bosses on 880x1200, center [440, 600], boss <= 400px wide!
        raw = calibrate_steel(unmatte_magenta(Image.open(SRC / f"{nm}.png")), 152.0, preserve_materials=True)
        crop = raw.crop(raw.getchannel("A").getbbox())
        canv = Image.new("RGBA", (880, 1200), (0, 0, 0, 0))
        if nm.startswith("boss_"):
            s = min(380 / crop.width, 380 / crop.height)
            rs = crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS)
            canv.alpha_composite(rs, (440 - rs.width // 2, 600 - rs.height // 2))
            return canv, [440, 600], "shield_boss", True, {}
        s = min(820 / crop.width, 1120 / crop.height)
        rs = crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS)
        canv.alpha_composite(rs, (440 - rs.width // 2, 600 - rs.height // 2))
        return canv, [440, 600], "shield_base", True, {}

    if sec == 7:  # Seamless 512x512 transparent metal pattern
        im = make_seamless_pattern(SRC / f"{nm}.png", 512)
        return im, [256, 256], "metal_pattern", False, dict(seamless=True)

    if sec == 8:  # Smithy props & 2 buildings, bottom flush!
        raw = unmatte_magenta(Image.open(SRC / f"{nm}.png"))
        im = fit_bottom(raw, cw, ch, pad_lr=10, pad_top=8)
        return im, [cw // 2, ch], "forge", False, dict(pixelsPerMetre=200)

    raise ValueError(sec)


def main() -> None:
    REV.mkdir(parents=True, exist_ok=True)
    items = json.loads(META_JSON.read_text("utf-8"))
    man_path = OUT / "manifest.json"
    manifest = json.loads(man_path.read_text("utf-8"))
    by_id = {rec["id"]: rec for rec in manifest["assets"]}
    edge_files = []
    shields, bosses, patterns, props = [], [], [], []

    for it in items:
        im, joint, cat, do_edge, extra = place_item(it)
        nm = it["id"]
        p = OUT / f"{nm}.png"
        im.save(p, optimize=True)
        (OUT_COMP / p.name).write_bytes(p.read_bytes())
        if do_edge:
            edge_files.append(str(p))
        if cat == "shield_base":
            shields.append(nm)
        elif cat == "shield_boss":
            bosses.append(nm)
        elif cat == "metal_pattern":
            patterns.append(nm)
        else:
            props.append(nm)
        by_id[nm] = dict(
            id=nm, file=p.name, category=cat,
            imageWidth=im.width, imageHeight=im.height, joint=joint,
            tier=("unique" if it["tier"] == "уникальная" else "standard"),
            sha256=sha256_file(p), **extra,
        )
    print(f"Packaged all {len(items)} Queue 11 assets!", flush=True)

    manifest["name"] = "THE END · Кузня (проба + очереди 1–8, 10, 11)"
    manifest["status"] = "q11-for-review"
    manifest["assets"] = list(by_id.values())
    payload = (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    man_path.write_bytes(payload)
    (OUT_COMP / "manifest.json").write_bytes(payload)

    r = subprocess.run([sys.executable, str(CHECK_EDGES), *edge_files], capture_output=True, text=True)
    print("check-sprite-edges RC:", r.returncode)
    out_lines = r.stdout.strip().splitlines()
    print(out_lines[-1] if out_lines else "")

    # Review sheet: 12 assembled shields (base + boss) + 10 smithy props/buildings + 12 patterns
    font, tfont = load_font(12), load_font(22)
    sh = Image.new("RGBA", (2040, 1280), (128, 128, 128, 255))
    d = ImageDraw.Draw(sh)
    d.rectangle([0, 0, sh.width, 54], fill=(38, 36, 34, 255))
    d.text((20, 14), "THE END · Кузня · Очередь 11 (части 5, 7, 8, 32 — 62 детали): щиты с накладками, узоры металла, обстановка и здания кузницы", font=tfont, fill=(244, 240, 232, 255))

    # Row 1: 10 assembled shields (base + boss at 0,0)
    for i in range(min(10, len(shields))):
        base_im = Image.open(OUT / f"{shields[i]}.png").convert("RGBA")
        boss_im = Image.open(OUT / f"{bosses[i % len(bosses)]}.png").convert("RGBA")
        comb = base_im.copy()
        comb.alpha_composite(boss_im, (0, 0))
        c = comb.crop(comb.getchannel("A").getbbox())
        c.thumbnail((175, 290), Image.Resampling.LANCZOS)
        sh.alpha_composite(c, (24 + i * 200 + (185 - c.width) // 2, 68 + (295 - c.height) // 2))
        d.text((24 + i * 200 + 4, 368), f"{shields[i].replace('shield_','')}+{bosses[i%len(bosses)].replace('boss_','')}"[:24], font=font, fill=(18, 18, 22, 255))

    # Row 2: 10 smithy props & 2 buildings
    for i, nm in enumerate(props):
        im = Image.open(OUT / f"{nm}.png").convert("RGBA")
        c = im.crop(im.getchannel("A").getbbox())
        c.thumbnail((185, 270), Image.Resampling.LANCZOS)
        sh.alpha_composite(c, (24 + i * 200 + (185 - c.width) // 2, 420 + (275 - c.height) // 2))
        d.text((24 + i * 200 + 8, 702), nm[:22], font=font, fill=(18, 18, 22, 255))

    # Row 3: 12 metal patterns over neutral steel #969696 squares
    for i, nm in enumerate(patterns):
        px = 24 + i * 166
        d.rectangle([px, 760, px + 152, 912], fill=(152, 152, 152, 255), outline=(40, 40, 44, 255))
        pim = Image.open(OUT / f"{nm}.png").convert("RGBA").resize((152, 152), Image.Resampling.LANCZOS)
        sh.alpha_composite(pim, (px, 760))
        d.text((px + 4, 920), nm.replace("pattern_", ""), font=font, fill=(18, 18, 22, 255))

    # Row 4: Remaining 10 shields
    for i in range(10, min(20, len(shields))):
        j = i - 10
        base_im = Image.open(OUT / f"{shields[i]}.png").convert("RGBA")
        boss_im = Image.open(OUT / f"{bosses[i % len(bosses)]}.png").convert("RGBA")
        comb = base_im.copy()
        comb.alpha_composite(boss_im, (0, 0))
        c = comb.crop(comb.getchannel("A").getbbox())
        c.thumbnail((175, 270), Image.Resampling.LANCZOS)
        sh.alpha_composite(c, (24 + j * 200 + (185 - c.width) // 2, 965 + (275 - c.height) // 2))
        d.text((24 + j * 200 + 4, 1246), f"{shields[i].replace('shield_','')}+{bosses[i%len(bosses)].replace('boss_','')}"[:24], font=font, fill=(18, 18, 22, 255))

    sh.convert("RGB").save(REV / "q11_shields_patterns_props.jpg", quality=92)
    print("Saved Queue 11 review sheet to", REV / "q11_shields_patterns_props.jpg")


if __name__ == "__main__":
    main()
