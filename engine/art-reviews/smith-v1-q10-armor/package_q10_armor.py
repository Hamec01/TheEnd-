"""Package all 36 Queue 10 modular chibi armor parts onto identical 1120x1240 canvases (chest [560, 430]),
update smith-v1/manifest.json (game + Asset Composer), run check-sprite-edges.py,
and build Queue 10 review sheet: 12 complete modular chibi armor sets dressed on the chibi!"""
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
Q10_ROOT = REPO / "art-reviews" / "smith-v1-q10-armor"
SRC = Q10_ROOT / "sources"
REV = Q10_ROOT / "review"
META_JSON = Q10_ROOT / "q10_items.json"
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
            fg = fg & (cnts[lbls] >= max(50, int(mx * 0.03)))
        else:
            fg = fg & (cnts[lbls] >= 35)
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


def place_armor(item: dict) -> tuple[Image.Image, int]:
    nm = item["id"]
    canv = Image.new("RGBA", (1120, 1240), (0, 0, 0, 0))

    if nm.startswith("cuirass_"):
        raw = calibrate_steel(unmatte_magenta(Image.open(SRC / f"{nm}.png"), keep_largest=True), 153.0, preserve_materials=True)
        crop = raw.crop(raw.getchannel("A").getbbox())
        s = min(1080 / crop.width, 980 / crop.height)
        rs = crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS)
        canv.alpha_composite(rs, (560 - rs.width // 2, 140))
        return canv, 1

    if nm.startswith("pauldrons_"):
        raw = calibrate_steel(unmatte_magenta(Image.open(SRC / f"{nm}.png"), keep_largest=False), 153.0, preserve_materials=True)
        pa = np.asarray(raw)
        plbl, pn = ndi.label(pa[..., 3] > 20)
        pcnts = np.bincount(plbl.ravel())
        if pn >= 2:
            p_ids = sorted(range(1, pn + 1), key=lambda i: pcnts[i], reverse=True)[:2]
            boxes = []
            for pid in p_ids:
                ys, xs = np.where(plbl == pid)
                boxes.append((xs.mean(), int(xs.min()), int(ys.min()), int(xs.max()) + 1, int(ys.max()) + 1))
            boxes.sort(key=lambda t: t[0])
            pl = raw.crop(boxes[0][1:])
            pr = raw.crop(boxes[1][1:])
            pls = min(430 / pl.width, 470 / pl.height)
            prs = min(295 / pr.width, 410 / pr.height)
            pl_rs = pl.resize((round(pl.width * pls), round(pl.height * pls)), Image.Resampling.LANCZOS)
            pr_rs = pr.resize((round(pr.width * prs), round(pr.height * prs)), Image.Resampling.LANCZOS)
            canv.alpha_composite(pl_rs, (22, 270))
            canv.alpha_composite(pr_rs, (1120 - 22 - pr_rs.width, 260))
        else:
            crop = raw.crop(raw.getchannel("A").getbbox())
            s = min(1080 / crop.width, 480 / crop.height)
            rs = crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS)
            canv.alpha_composite(rs, (560 - rs.width // 2, 265))
        return canv, 4

    if nm.startswith("belt_"):
        raw = calibrate_steel(unmatte_magenta(Image.open(SRC / f"{nm}.png"), keep_largest=True), 153.0, preserve_materials=True)
        # Strip any accidental back-ring arch above inner transparent gap
        bla = np.asarray(raw).copy()
        bh, bw = bla.shape[:2]
        solid = bla[..., 3] > 20
        cut_y = np.full(bw, -1, dtype=int)
        for x in range(bw):
            ys = np.where(solid[:, x])[0]
            if len(ys) > 10:
                gaps = np.where(np.diff(ys) > 12)[0]
                if len(gaps) > 0 and ys[gaps[-1]] < bh * 0.45:
                    cut_y[x] = ys[gaps[-1] + 1]
        vx = np.where(cut_y >= 0)[0]
        if len(vx) > bw * 0.25:
            x0, x1 = int(vx[0]), int(vx[-1])
            for x in range(bw):
                cy = cut_y[x0] if x < x0 else (cut_y[x1] if x > x1 else int(np.interp(x, vx, cut_y[vx])))
                bla[:max(0, cy - 2), x, 3] = 0
        raw = Image.fromarray(bla, mode="RGBA")
        crop = raw.crop(raw.getchannel("A").getbbox())
        is_skirt = "skirt" in nm or "cloth" in nm
        s = min(840 / crop.width, (420 if is_skirt else 270) / crop.height)
        rs = crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS)
        canv.alpha_composite(rs, (560 - rs.width // 2 + 12, 785))
        return canv, 2

    if nm.startswith("crest_"):
        raw = calibrate_steel(unmatte_magenta(Image.open(SRC / f"{nm}.png"), keep_largest=True), 153.0, preserve_materials=True)
        crop = raw.crop(raw.getchannel("A").getbbox())
        s = min(225 / crop.width, 235 / crop.height)
        rs = crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS)
        canv.alpha_composite(rs, (560 - rs.width // 2 + 25, 495 - rs.height // 2))
        return canv, 3

    raise ValueError(nm)


def main() -> None:
    REV.mkdir(parents=True, exist_ok=True)
    items = json.loads(META_JSON.read_text("utf-8"))
    man_path = OUT / "manifest.json"
    manifest = json.loads(man_path.read_text("utf-8"))
    by_id = {rec["id"]: rec for rec in manifest["assets"]}
    edge_files = []

    for it in items:
        im, z = place_armor(it)
        nm = it["id"]
        p = OUT / f"{nm}.png"
        im.save(p, optimize=True)
        (OUT_COMP / p.name).write_bytes(p.read_bytes())
        edge_files.append(str(p))
        by_id[nm] = dict(
            id=nm, file=p.name, category="armor",
            imageWidth=1120, imageHeight=1240, joint=[560, 430], layerOrder=z,
            tier=("unique" if it["tier"] == "уникальная" else "standard"),
            sha256=sha256_file(p),
        )
    print(f"Packaged all {len(items)} Queue 10 armor parts!", flush=True)

    manifest["name"] = "THE END · Кузня (проба + очереди 1–8 + броня)"
    manifest["status"] = "q10-armor-for-review"
    manifest["assets"] = list(by_id.values())
    payload = (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    man_path.write_bytes(payload)
    (OUT_COMP / "manifest.json").write_bytes(payload)

    r = subprocess.run([sys.executable, str(CHECK_EDGES), *edge_files], capture_output=True, text=True)
    print("check-sprite-edges RC:", r.returncode)
    out_lines = r.stdout.strip().splitlines()
    print(out_lines[-1] if out_lines else "")

    # Build review sheet: 12 complete modular chibi armor sets dressed on chibi!
    cuirs = ["cuirass_plain"] + [it["id"] for it in items if it["id"].startswith("cuirass_")]
    pauls = ["pauldrons_layers"] + [it["id"] for it in items if it["id"].startswith("pauldrons_")]
    belts = ["belt_wide"] + [it["id"] for it in items if it["id"].startswith("belt_")]
    crests = ["crest_wolf"] + [it["id"] for it in items if it["id"].startswith("crest_")]

    chibi = Image.open(CHIBI_PATH).convert("RGBA")
    chibi = chibi.crop(chibi.getchannel("A").getbbox())
    ch_h = 300
    ch_w = round(chibi.width * ch_h / chibi.height)
    ch_s = chibi.resize((ch_w, ch_h), Image.Resampling.LANCZOS)
    head_only = ch_s.copy()
    ha = np.asarray(head_only).copy()
    ha[round(ch_h * 0.625):, :, 3] = 0
    head_only = Image.fromarray(ha, mode="RGBA")

    font, tfont = load_font(12), load_font(22)
    sh = Image.new("RGBA", (1840, 860), (128, 128, 128, 255))
    d = ImageDraw.Draw(sh)
    d.rectangle([0, 0, sh.width, 54], fill=(38, 36, 34, 255))
    d.text((20, 14), "THE END · Кузня · Очередь 10 (часть 4, все 40 деталей брони): 12 модульных комплектов на чиби (слои в 0,0) на #808080", font=tfont, fill=(244, 240, 232, 255))

    for i in range(12):
        r_i, c_i = i // 6, i % 6
        arm = Image.new("RGBA", (1120, 1240), (0, 0, 0, 0))
        cn, bn, crn, pn = cuirs[i], belts[i % len(belts)], crests[i % len(crests)], pauls[i]
        for nm in (cn, bn, crn, pn):
            arm.alpha_composite(Image.open(OUT / f"{nm}.png").convert("RGBA"), (0, 0))
        aw = round(ch_w * 0.96)
        ah = round(1240 * aw / 1120)
        arm_s = arm.resize((aw, ah), Image.Resampling.LANCZOS)
        x0 = 40 + c_i * 295
        y0 = 70 + r_i * 385
        sh.alpha_composite(arm_s, (x0 + (ch_w - aw) // 2 - 4, y0 + round(ch_h * 0.47)))
        sh.alpha_composite(head_only, (x0, y0))
        d.text((x0 - 8, y0 + 345), f"{cn.replace('cuirass_','')}+{pn.replace('pauldrons_','')}"[:32], font=font, fill=(18, 18, 22, 255))
    sh.convert("RGB").save(REV / "q10_12_armor_sets.jpg", quality=92)
    print("Saved Queue 10 armor sheet to", REV / "q10_12_armor_sets.jpg")


if __name__ == "__main__":
    main()
