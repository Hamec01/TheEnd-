"""Package all 95 Queue 8 parts (Parts 24, 24a, 25, 26, 27, 28: arrows/bolts, arrow shafts & fletching,
bows, crossbows, quivers, fist/thrown), update smith-v1/manifest.json (game + Asset Composer),
run check-sprite-edges.py, and build Queue 8 review sheet on #808080!"""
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
Q8_ROOT = REPO / "art-reviews" / "smith-v1-q8"
SRC = Q8_ROOT / "sources"
REV = Q8_ROOT / "review"
META_JSON = Q8_ROOT / "q8_items.json"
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
    if n > 1:
        cnts = np.bincount(lbls.ravel())
        if keep_largest:
            mx = int(cnts[1:].max())
            fg = fg & (cnts[lbls] >= max(35, int(mx * 0.02)))
        else:
            fg = fg & (cnts[lbls] >= 25)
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


def parse_canvas(s: str) -> tuple[int, int]:
    m = re.search(r"(\d+)\s*[×x]\s*(\d+)", s)
    return (int(m.group(1)), int(m.group(2))) if m else (512, 512)


def place_item(item: dict) -> tuple[Image.Image, list[int], str, dict]:
    sec, nm, desc = item["section"], item["id"], item["desc"]
    cw, ch = parse_canvas(item["canvas"])
    is_fletch = (sec == "24а." and "shaft" not in nm and "древк" not in desc.lower())
    raw = unmatte_magenta(Image.open(SRC / f"{nm}.png"), keep_largest=not is_fletch)
    crop = raw.crop(raw.getchannel("A").getbbox())

    if sec == "24.":  # Arrowheads 160x480, 16px/cm, bottom of socket at (80, 420)
        s = min((cw - 16) / crop.width, 320 / crop.height)
        rs = calibrate_steel(crop.resize((max(16, round(crop.width * s)), round(crop.height * s)), Image.Resampling.LANCZOS), 153.0, preserve_materials=True)
        canv = Image.new("RGBA", (cw, ch), (0, 0, 0, 0))
        canv.alpha_composite(rs, (cw // 2 - rs.width // 2, 420 - rs.height))
        return canv, [cw // 2, 420], "arrowhead", dict(pixelsPerCm=16)

    if sec == "24а.":
        if not is_fletch:  # Arrow/bolt shaft: 96x1300 or 96x700, top at (48, 40), width 16px
            lpx = ch - 80
            rs = calibrate_steel(crop.resize((16, lpx), Image.Resampling.LANCZOS), 152.0, preserve_materials=True)
            canv = Image.new("RGBA", (cw, ch), (0, 0, 0, 0))
            canv.alpha_composite(rs, (cw // 2 - 8, 40))
            return canv, [cw // 2, 40], "arrow_shaft", dict(pixelsPerCm=16)
        # Fletching 200x400: bottom of shaft at (100, 340), center 14px clear so shaft shows through!
        s = min((cw - 16) / crop.width, 300 / crop.height)
        rs = calibrate_steel(crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS), 152.0, preserve_materials=True)
        canv = Image.new("RGBA", (cw, ch), (0, 0, 0, 0))
        canv.alpha_composite(rs, (cw // 2 - rs.width // 2, 340 - rs.height))
        # Ensure center 14px channel is open so the shaft shows cleanly between the vanes
        ca = np.asarray(canv).copy()
        ca[:, cw // 2 - 7:cw // 2 + 7, 3] = 0
        return Image.fromarray(ca, mode="RGBA"), [cw // 2, 340], "fletching", dict(pixelsPerCm=16)

    if sec == "25.":  # Bows 480x1760, grip at (240, 880)
        s = min((cw - 24) / crop.width, (ch - 80) / crop.height)
        rs = calibrate_steel(crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS), 152.0, preserve_materials=True)
        canv = Image.new("RGBA", (cw, ch), (0, 0, 0, 0))
        canv.alpha_composite(rs, (cw // 2 - rs.width // 2, ch // 2 - rs.height // 2))
        return canv, [240, 880], "bow", dict(pixelsPerCm=8)

    if sec == "26.":  # Crossbows 1200x800, grip at (500, 460)
        s = min((cw - 40) / crop.width, (ch - 40) / crop.height)
        rs = calibrate_steel(crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS), 152.0, preserve_materials=True)
        canv = Image.new("RGBA", (cw, ch), (0, 0, 0, 0))
        canv.alpha_composite(rs, (cw // 2 - rs.width // 2, ch // 2 - rs.height // 2))
        return canv, [500, 460], "crossbow", dict(pixelsPerCm=8)

    if sec == "27.":  # Empty quivers
        s = min((cw - 24) / crop.width, (ch - 24) / crop.height)
        rs = calibrate_steel(crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS), 152.0, preserve_materials=True)
        canv = Image.new("RGBA", (cw, ch), (0, 0, 0, 0))
        canv.alpha_composite(rs, (cw // 2 - rs.width // 2, ch // 2 - rs.height // 2))
        return canv, [cw // 2, ch // 2], "quiver", dict(pixelsPerCm=8)

    if sec == "28.":  # Fist & throwing weapons
        s = min((cw - 24) / crop.width, (ch - 24) / crop.height)
        rs = calibrate_steel(crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS), 152.0, preserve_materials=True)
        canv = Image.new("RGBA", (cw, ch), (0, 0, 0, 0))
        canv.alpha_composite(rs, (cw // 2 - rs.width // 2, ch // 2 - rs.height // 2))
        return canv, [cw // 2, ch // 2], "thrown_or_fist", dict(pixelsPerCm=8)

    raise ValueError(sec)


def main() -> None:
    REV.mkdir(parents=True, exist_ok=True)
    items = json.loads(META_JSON.read_text("utf-8"))
    man_path = OUT / "manifest.json"
    manifest = json.loads(man_path.read_text("utf-8"))
    by_id = {rec["id"]: rec for rec in manifest["assets"]}
    edge_files = []
    by_sec: dict[str, list[str]] = {k: [] for k in ("24.", "24а.", "25.", "26.", "27.", "28.")}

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
            tier=("unique" if it["tier"] == "уникальная" else "standard"),
            sha256=sha256_file(p), **extra,
        )
    print(f"Packaged all {len(items)} Queue 8 assets!", flush=True)

    manifest["name"] = "THE END · Кузня (проба + очереди 1–8)"
    manifest["status"] = "q8-for-author-review"
    manifest["assets"] = list(by_id.values())
    payload = (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    man_path.write_bytes(payload)
    (OUT_COMP / "manifest.json").write_bytes(payload)

    r = subprocess.run([sys.executable, str(CHECK_EDGES), *edge_files], capture_output=True, text=True)
    print("check-sprite-edges RC:", r.returncode)
    out_lines = r.stdout.strip().splitlines()
    print(out_lines[-1] if out_lines else "")

    # Build Queue 8 showcase review sheet on #808080
    font, tfont = load_font(12), load_font(22)
    sh = Image.new("RGBA", (2040, 1280), (128, 128, 128, 255))
    d = ImageDraw.Draw(sh)
    d.rectangle([0, 0, sh.width, 54], fill=(38, 36, 34, 255))
    d.text((20, 14), "THE END · Кузня · Очередь 8 (части 24–28, 95 деталей): стрелы, луки, арбалеты, колчаны, кулачное и метательное на #808080", font=tfont, fill=(244, 240, 232, 255))

    # Row 1: 8 bows + 4 quivers
    row1 = by_sec["25."][:8] + by_sec["27."][:4]
    for i, nm in enumerate(row1):
        c = Image.open(OUT / f"{nm}.png").convert("RGBA")
        c = c.crop(c.getchannel("A").getbbox())
        c.thumbnail((150, 340), Image.Resampling.LANCZOS)
        sh.alpha_composite(c, (24 + i * 166 + (155 - c.width) // 2, 68 + (345 - c.height) // 2))
        d.text((24 + i * 166 + 4, 420), nm[:20], font=font, fill=(18, 18, 22, 255))

    # Row 2: 8 crossbows
    for i, nm in enumerate(by_sec["26."][:8]):
        c = Image.open(OUT / f"{nm}.png").convert("RGBA")
        c = c.crop(c.getchannel("A").getbbox())
        c.thumbnail((230, 220), Image.Resampling.LANCZOS)
        sh.alpha_composite(c, (24 + i * 248 + (236 - c.width) // 2, 465 + (225 - c.height) // 2))
        d.text((24 + i * 248 + 10, 698), nm[:26], font=font, fill=(18, 18, 22, 255))

    # Row 3: 10 arrowheads + 8 fist/thrown
    row3 = by_sec["24."][:10]
    for i, nm in enumerate(row3):
        c = Image.open(OUT / f"{nm}.png").convert("RGBA")
        c = c.crop(c.getchannel("A").getbbox())
        c.thumbnail((170, 210), Image.Resampling.LANCZOS)
        sh.alpha_composite(c, (24 + i * 198 + (180 - c.width) // 2, 740 + (215 - c.height) // 2))
        d.text((24 + i * 198 + 8, 960), nm[:22], font=font, fill=(18, 18, 22, 255))

    row4 = by_sec["28."][:10]
    for i, nm in enumerate(row4):
        c = Image.open(OUT / f"{nm}.png").convert("RGBA")
        c = c.crop(c.getchannel("A").getbbox())
        c.thumbnail((170, 210), Image.Resampling.LANCZOS)
        sh.alpha_composite(c, (24 + i * 198 + (180 - c.width) // 2, 1005 + (215 - c.height) // 2))
        d.text((24 + i * 198 + 8, 1228), nm[:22], font=font, fill=(18, 18, 22, 255))

    sh.convert("RGB").save(REV / "q8_ranged_and_thrown.jpg", quality=92)
    print("Saved Queue 8 review sheet to", REV / "q8_ranged_and_thrown.jpg")


if __name__ == "__main__":
    main()
