"""Package all 58 Queue 12 + Part 10 module items (Part 29: 16 labor tools on 800x800, Part 30: 28 chibi helmets on 1240x1440,
Part 31: 12 helmet crests on 1240x1440, Part 10: work_tongs_open + smith_apron), update manifest.json (game + Asset Composer),
run check-sprite-edges.py, and build the Queue 12 review sheet!"""
from __future__ import annotations

import hashlib
import json
import subprocess
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage as ndi

REPO = Path(r"C:\theend\engine")
Q12_ROOT = REPO / "art-reviews" / "smith-v1-q12"
SRC = Q12_ROOT / "sources"
REV = Q12_ROOT / "review"
META_JSON = Q12_ROOT / "q12_items.json"
OUT = REPO / "assets" / "smith-v1"
OUT_COMP = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\smith-v1")
CHECK_EDGES = REPO / "scripts" / "check-sprite-edges.py"
CHIBI_PATH = REPO / "art-reviews" / "telfaren-redrock-prototype" / "native" / "chibi" / "redrock-chibi-scale.png"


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


def place_item(item: dict) -> tuple[Image.Image, list[int], str, dict]:
    sec, nm = item["section"], item["id"]
    raw = calibrate_steel(unmatte_magenta(Image.open(SRC / f"{nm}.png")), 152.0, preserve_materials=True)
    crop = raw.crop(raw.getchannel("A").getbbox())

    if sec == 29:  # Labor tool heads on 800x800, socket y=420..540
        s = min(380 / crop.width, 380 / crop.height)
        rs = crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS)
        canv = Image.new("RGBA", (800, 800), (0, 0, 0, 0))
        canv.alpha_composite(rs, (400 - rs.width // 2, 540 - rs.height))
        return canv, [400, 420], "labor_tool_head", dict(pixelsPerCm=8)

    if sec == 30:  # Chibi helmets on 1240x1440, head center [620, 720]
        s = min(980 / crop.width, 980 / crop.height)
        rs = crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS)
        canv = Image.new("RGBA", (1240, 1440), (0, 0, 0, 0))
        canv.alpha_composite(rs, (620 - rs.width // 2, 740 - rs.height // 2))
        return canv, [620, 720], "helmet", {}

    if sec == 31:  # Helmet crests on 1240x1440, mounted cleanly on top of helmet dome (y ~ 120..420)
        s = min(760 / crop.width, 460 / crop.height)
        rs = crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS)
        canv = Image.new("RGBA", (1240, 1440), (0, 0, 0, 0))
        canv.alpha_composite(rs, (620 - rs.width // 2, 410 - rs.height))
        return canv, [620, 720], "helmet_crest", {}

    if nm == "work_tongs_open":
        s = min(220 / crop.width, 520 / crop.height)
        rs = crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS)
        canv = Image.new("RGBA", (256, 560), (0, 0, 0, 0))
        canv.alpha_composite(rs, (128 - rs.width // 2, 540 - rs.height))
        return canv, [128, 420], "chibi_module", {}

    if nm == "smith_apron":
        s = min(1080 / crop.width, 980 / crop.height)
        rs = crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS)
        canv = Image.new("RGBA", (1120, 1240), (0, 0, 0, 0))
        canv.alpha_composite(rs, (560 - rs.width // 2, 140))
        return canv, [560, 430], "chibi_module", {}

    raise ValueError((sec, nm))


def main() -> None:
    REV.mkdir(parents=True, exist_ok=True)
    items = json.loads(META_JSON.read_text("utf-8"))
    man_path = OUT / "manifest.json"
    manifest = json.loads(man_path.read_text("utf-8"))
    by_id = {rec["id"]: rec for rec in manifest["assets"]}
    edge_files = []
    tools, helmets, crests = [], [], []

    for it in items:
        im, joint, cat, extra = place_item(it)
        nm = it["id"]
        p = OUT / f"{nm}.png"
        im.save(p, optimize=True)
        (OUT_COMP / p.name).write_bytes(p.read_bytes())
        edge_files.append(str(p))
        if cat == "labor_tool_head":
            tools.append(nm)
        elif cat == "helmet":
            helmets.append(nm)
        elif cat == "helmet_crest":
            crests.append(nm)
        by_id[nm] = dict(
            id=nm, file=p.name, category=cat,
            imageWidth=im.width, imageHeight=im.height, joint=joint,
            tier=("unique" if it["tier"] == "уникальная" else "standard"),
            sha256=sha256_file(p), **extra,
        )
    print(f"Packaged all {len(items)} Queue 12 + Part 10 module assets!", flush=True)

    manifest["name"] = "THE END · Кузня (проба + очереди 1–8, 10–12)"
    manifest["status"] = "q12-for-review"
    manifest["assets"] = list(by_id.values())
    payload = (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    man_path.write_bytes(payload)
    (OUT_COMP / "manifest.json").write_bytes(payload)

    r = subprocess.run([sys.executable, str(CHECK_EDGES), *edge_files], capture_output=True, text=True)
    print("check-sprite-edges RC:", r.returncode)
    out_lines = r.stdout.strip().splitlines()
    print(out_lines[-1] if out_lines else "")

    # Review sheet: 12 helmets + crests on chibi + 16 labor tools + smith_apron & work_tongs_open
    font, tfont = load_font(12), load_font(22)
    sh = Image.new("RGBA", (2040, 1220), (128, 128, 128, 255))
    d = ImageDraw.Draw(sh)
    d.rectangle([0, 0, sh.width, 54], fill=(38, 36, 34, 255))
    d.text((20, 14), "THE END · Кузня · Очередь 12 (части 29–31 + модули кузнеца, 58 деталей): шлемы с верхами, мирный инструмент, фартук и клещи", font=tfont, fill=(244, 240, 232, 255))

    # Rows 1-2: 20 helmets (first 12 paired with the 12 helmet crests!)
    for i in range(min(20, len(helmets))):
        r_i, c_i = i // 10, i % 10
        h_im = Image.open(OUT / f"{helmets[i]}.png").convert("RGBA")
        if i < len(crests):
            h_im.alpha_composite(Image.open(OUT / f"{crests[i]}.png").convert("RGBA"), (0, 0))
            lbl = f"{helmets[i].replace('helm_','')}+{crests[i].replace('crest_','').replace('helm_top_','')}"
        else:
            lbl = helmets[i].replace("helm_", "")
        c = h_im.crop(h_im.getchannel("A").getbbox())
        c.thumbnail((175, 220), Image.Resampling.LANCZOS)
        sh.alpha_composite(c, (24 + c_i * 200 + (185 - c.width) // 2, 68 + r_i * 265 + (225 - c.height) // 2))
        d.text((24 + c_i * 200 + 4, 68 + r_i * 265 + 232), lbl[:24], font=font, fill=(18, 18, 22, 255))

    # Row 3: 16 labor tools (2 rows x 8) + smith_apron & work_tongs_open on right
    for i, nm in enumerate(tools):
        r_i, c_i = i // 8, i % 8
        c = Image.open(OUT / f"{nm}.png").convert("RGBA")
        c = c.crop(c.getchannel("A").getbbox())
        c.thumbnail((160, 220), Image.Resampling.LANCZOS)
        sh.alpha_composite(c, (24 + c_i * 195 + (175 - c.width) // 2, 620 + r_i * 285 + (230 - c.height) // 2))
        d.text((24 + c_i * 195 + 8, 620 + r_i * 285 + 240), nm[:22], font=font, fill=(18, 18, 22, 255))

    # Right column: smith_apron + work_tongs_open
    for j, nm in enumerate(("smith_apron", "work_tongs_open")):
        c = Image.open(OUT / f"{nm}.png").convert("RGBA")
        c = c.crop(c.getchannel("A").getbbox())
        c.thumbnail((260, 250), Image.Resampling.LANCZOS)
        sh.alpha_composite(c, (1660 + (320 - c.width) // 2, 620 + j * 285 + (240 - c.height) // 2))
        d.text((1740, 620 + j * 285 + 250), nm, font=load_font(15), fill=(18, 18, 22, 255))

    sh.convert("RGB").save(REV / "q12_helmets_tools_modules.jpg", quality=92)
    print("Saved Queue 12 review sheet to", REV / "q12_helmets_tools_modules.jpg")


if __name__ == "__main__":
    main()
