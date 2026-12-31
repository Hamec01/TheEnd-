"""Package all 126 Queue 6 parts (Parts 14-18, 22, 23: axes, hammers, backs, tops, collars, hafts, butts),
update smith-v1/manifest.json (game + Asset Composer), run check-sprite-edges.py on all 126,
and build the required Queue 6 review sheet: 16 assembled axes/halberds/warhammers on #808080 + parts catalog!"""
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
Q6_ROOT = REPO / "art-reviews" / "smith-v1-q6"
SRC = Q6_ROOT / "sources"
REV = Q6_ROOT / "review"
META_JSON = Q6_ROOT / "q6_items.json"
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


def calibrate_steel(im: Image.Image, target_mean: float = 152.0, preserve_materials: bool = False) -> tuple[Image.Image, float]:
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
        final_mean = float(nl.mean())
    else:
        final_mean = 0.0
    clear = a < 16
    if clear.any() and (~clear).any():
        iy, ix = ndi.distance_transform_edt(a < 128, return_distances=False, return_indices=True)
        arr[clear, :3] = arr[iy[clear], ix[clear], :3]
        arr[clear, 3] = 0
    return Image.fromarray(arr.clip(0, 255).round().astype("uint8"), mode="RGBA"), final_mean


def extract_cm(desc: str, default_cm: int) -> int:
    m = re.search(r"(\d+)\s*см", desc)
    return int(m.group(1)) if m else default_cm


def place_item(item: dict) -> tuple[Image.Image, list[int], str, dict]:
    sec = item["section"]
    nm = item["id"]
    desc = item["desc"]
    raw = unmatte_magenta(Image.open(SRC / f"{nm}.png"))
    crop = raw.crop(raw.getchannel("A").getbbox())
    preserve_mat = any(k in desc.lower() for k in ("золот", "кост", "рог", "дерев", "кожа", "верев", "верёв", "мех", "ткань", "бархат", "ясень", "дуб", "орех", "бронз", "мед", "железн"))

    if sec == 14:  # Axe blades RIGHT from x=400 on 800x800
        cm = extract_cm(desc, 24)
        th = max(110, min(390, cm * 8))
        s = min(350 / crop.width, th / crop.height)
        rs = crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS)
        rs, _ = calibrate_steel(rs, target_mean=153.0, preserve_materials=preserve_mat)
        canv = Image.new("RGBA", (800, 800), (0, 0, 0, 0))
        py = max(16, min(784 - rs.height, 490 - rs.height // 2))
        canv.alpha_composite(rs, (400, py))
        return canv, [400, 420], "axe_blade", dict(bladeCm=cm)

    if sec == 15:  # Hammer heads RIGHT from x=400 on 800x800
        s = min(240 / crop.width, 190 / crop.height)
        rs = crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS)
        rs, _ = calibrate_steel(rs, target_mean=153.0, preserve_materials=preserve_mat)
        canv = Image.new("RGBA", (800, 800), (0, 0, 0, 0))
        canv.alpha_composite(rs, (400, 490 - rs.height // 2))
        return canv, [400, 420], "hammer_head", {}

    if sec == 16:  # Back spikes/peens LEFT from x=400 on 800x800
        s = min(230 / crop.width, 180 / crop.height)
        rs = crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS)
        rs, _ = calibrate_steel(rs, target_mean=153.0, preserve_materials=preserve_mat)
        canv = Image.new("RGBA", (800, 800), (0, 0, 0, 0))
        canv.alpha_composite(rs, (400 - rs.width, 490 - rs.height // 2))
        return canv, [400, 420], "polearm_back", {}

    if sec == 17:  # Top spikes UP from (400, 450) on 800x800
        cm = extract_cm(desc, 14)
        th = max(64, min(360, cm * 8))
        s = min(140 / crop.width, th / crop.height)
        rs = crop.resize((max(42, round(crop.width * s)), round(crop.height * s)), Image.Resampling.LANCZOS)
        rs, _ = calibrate_steel(rs, target_mean=153.0, preserve_materials=preserve_mat)
        canv = Image.new("RGBA", (800, 800), (0, 0, 0, 0))
        canv.alpha_composite(rs, (400 - rs.width // 2, 454 - rs.height))
        return canv, [400, 450], "polearm_top", dict(lengthCm=cm)

    if sec == 18:  # Collars centered at (400, 490) on 800x800, >= 80px wide, y=436..546
        s = min(145 / crop.width, 155 / crop.height)
        nw = max(86, round(crop.width * s))
        nh = max(112, round(crop.height * s))
        rs = crop.resize((nw, nh), Image.Resampling.LANCZOS)
        rs, _ = calibrate_steel(rs, target_mean=152.0, preserve_materials=preserve_mat)
        canv = Image.new("RGBA", (800, 800), (0, 0, 0, 0))
        canv.alpha_composite(rs, (400 - rs.width // 2, 490 - rs.height // 2))
        return canv, [400, 490], "polearm_collar", {}

    if sec == 22:  # Hafts 320x1600, top at (160, 60), thickness 34..40px
        cm = extract_cm(desc, 90)
        lpx = max(440, min(1480, cm * 8))
        # Preserve natural shaft width (~36-40px), slightly thicker if wrapped/unique
        ra = np.asarray(crop.getchannel("A"))
        mid_ws = [int(np.where(ra[y] > 25)[0][-1] - np.where(ra[y] > 25)[0][0] + 1) for y in range(int(crop.height * 0.2), int(crop.height * 0.8)) if (ra[y] > 25).any()]
        raw_w = float(np.median(mid_ws)) if mid_ws else crop.width
        sx = 38.0 / max(1.0, raw_w)
        nw = max(32, min(110, round(crop.width * sx)))
        rs = crop.resize((nw, lpx), Image.Resampling.LANCZOS)
        rs, _ = calibrate_steel(rs, target_mean=152.0, preserve_materials=True)
        canv = Image.new("RGBA", (320, 1600), (0, 0, 0, 0))
        canv.alpha_composite(rs, (160 - rs.width // 2, 60))
        return canv, [160, 60], "haft", dict(lengthCm=cm)

    if sec == 23:  # Butt caps 240x320, top at (120, 60), upper 60px socket 44..54px wide
        ra = np.asarray(crop.getchannel("A"))
        top_ws = [int(np.where(ra[y] > 25)[0][-1] - np.where(ra[y] > 25)[0][0] + 1) for y in range(int(crop.height * 0.05), int(crop.height * 0.30)) if (ra[y] > 25).any()]
        raw_tw = float(np.median(top_ws)) if top_ws else crop.width * 0.6
        sx = 48.0 / max(1.0, raw_tw)
        nw = max(44, min(120, round(crop.width * sx)))
        nh = max(110, min(230, round(crop.height * sx)))
        rs = crop.resize((nw, nh), Image.Resampling.LANCZOS)
        rs, _ = calibrate_steel(rs, target_mean=152.0, preserve_materials=preserve_mat)
        canv = Image.new("RGBA", (240, 320), (0, 0, 0, 0))
        canv.alpha_composite(rs, (120 - rs.width // 2, 60))
        return canv, [120, 60], "haft_butt", {}

    raise ValueError(sec)


def assemble_polearm(haft: Image.Image, haft_len_px: int, butt: Image.Image | None, back: Image.Image | None, head: Image.Image, top: Image.Image | None, collar: Image.Image) -> Image.Image:
    W, H = 900, 1950
    hx0, hy0 = 50, 80
    canv = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    haft_x, haft_y = hx0 + 400 - 160, hy0 + 420 - 60
    canv.alpha_composite(haft, (haft_x, haft_y))
    if butt is not None:
        # Butt top (120, 60) slips over haft bottom (160, 60 + haft_len_px - 45)
        bx = hx0 + 400 - 120
        by = haft_y + 60 + haft_len_px - 105
        canv.alpha_composite(butt, (bx, by))
    if back is not None:
        canv.alpha_composite(back, (hx0, hy0))
    canv.alpha_composite(head, (hx0, hy0))
    if top is not None:
        canv.alpha_composite(top, (hx0, hy0))
    canv.alpha_composite(collar, (hx0, hy0))
    return canv


def main() -> None:
    REV.mkdir(parents=True, exist_ok=True)
    items = json.loads(META_JSON.read_text("utf-8"))
    man_path = OUT / "manifest.json"
    manifest = json.loads(man_path.read_text("utf-8"))
    by_id = {rec["id"]: rec for rec in manifest["assets"]}
    edge_files = []

    by_sec: dict[int, list[str]] = {s: [] for s in (14, 15, 16, 17, 18, 22, 23)}
    haft_lens: dict[str, int] = {"haft_long_ash": 960}

    for it in items:
        im, joint, cat, extra = place_item(it)
        nm = it["id"]
        p = OUT / f"{nm}.png"
        im.save(p, optimize=True)
        (OUT_COMP / p.name).write_bytes(p.read_bytes())
        edge_files.append(str(p))
        by_sec[it["section"]].append(nm)
        if it["section"] == 22:
            haft_lens[nm] = extra.get("lengthCm", 90) * 8
        by_id[nm] = dict(
            id=nm, file=p.name, category=cat,
            imageWidth=im.width, imageHeight=im.height, joint=joint,
            pixelsPerCm=8, tier=("unique" if it["tier"] == "уникальная" else "standard"),
            sha256=sha256_file(p), **extra,
        )
    print(f"Packaged all {len(items)} Queue 6 assets!", flush=True)

    manifest["name"] = "THE END · Кузня (проба + очереди 1–6)"
    manifest["status"] = "q6-for-author-review"
    manifest["assets"] = list(by_id.values())
    payload = (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    man_path.write_bytes(payload)
    (OUT_COMP / "manifest.json").write_bytes(payload)

    # Edge audit on all 126 new PNGs!
    r = subprocess.run([sys.executable, str(CHECK_EDGES), *edge_files], capture_output=True, text=True)
    print("check-sprite-edges RC:", r.returncode)
    out_lines = r.stdout.strip().splitlines()
    bad = [l for l in out_lines if l.startswith("ПЛОХО") or "FAIL" in l]
    print(out_lines[-1] if out_lines else "")
    if bad:
        print("BAD EDGES:\n" + "\n".join(bad[:15]))

    # =========================================================================
    # REQUIRED REVIEW SHEET: 16 ASSEMBLED AXES, HALBERDS & WARHAMMERS ON #808080
    # =========================================================================
    axes = by_sec[14]
    hams = by_sec[15]
    backs = by_sec[16]
    tops = by_sec[17]
    cols = by_sec[18]
    hafts = by_sec[22]
    butts = by_sec[23]

    # Pick 16 diverse showcase assemblies (8 axes/halberds + 8 warhammers, mixing standard & unique!)
    combos = []
    for i in range(8):
        combos.append((
            hafts[(i * 3) % len(hafts)],
            butts[i % len(butts)],
            backs[(i * 2) % len(backs)],
            axes[(i * 4) % len(axes)],
            tops[i % len(tops)],
            cols[i % len(cols)],
        ))
    for i in range(8):
        combos.append((
            hafts[(i * 3 + 1) % len(hafts)],
            butts[(i + 4) % len(butts)],
            backs[(i * 2 + 1) % len(backs)],
            hams[(i * 2) % len(hams)],
            tops[(i + 3) % len(tops)],
            cols[(i + 3) % len(cols)],
        ))

    font = load_font(12)
    tfont = load_font(22)
    cw, ch = 250, 440
    sh = Image.new("RGBA", (cw * 8 + 40, ch * 2 + 76), (128, 128, 128, 255))
    d = ImageDraw.Draw(sh)
    d.rectangle([0, 0, sh.width, 54], fill=(38, 36, 34, 255))
    d.text((20, 14), "THE END · Кузня · Очередь 6 (части 14–18, 22, 23): 16 собранных топоров, секир и молотов (126 новых деталей) на #808080", font=tfont, fill=(244, 240, 232, 255))

    for idx, (hn, btn, bkn, hdn, tpn, cln) in enumerate(combos):
        r_i, c_i = idx // 8, idx % 8
        w = assemble_polearm(
            Image.open(OUT / f"{hn}.png").convert("RGBA"),
            haft_lens.get(hn, 720),
            Image.open(OUT / f"{btn}.png").convert("RGBA"),
            Image.open(OUT / f"{bkn}.png").convert("RGBA"),
            Image.open(OUT / f"{hdn}.png").convert("RGBA"),
            Image.open(OUT / f"{tpn}.png").convert("RGBA"),
            Image.open(OUT / f"{cln}.png").convert("RGBA"),
        )
        wc = w.crop(w.getchannel("A").getbbox())
        wc.thumbnail((cw - 20, ch - 52), Image.Resampling.LANCZOS)
        x = 20 + c_i * cw + (cw - wc.width) // 2
        y = 64 + r_i * ch + (ch - 42 - wc.height) // 2
        sh.alpha_composite(wc, (x, y))
        d.text((20 + c_i * cw + 6, 64 + r_i * ch + ch - 30), f"{hdn} + {bkn.replace('back_','')}"[:34], font=font, fill=(18, 18, 22, 255))
    sh.convert("RGB").save(REV / "q6_16_axes_hammers.jpg", quality=92)
    print("Saved Queue 6 review sheet to", REV / "q6_16_axes_hammers.jpg")


if __name__ == "__main__":
    main()
