"""Package all 33 new Queue 3 UNIQUE sword parts (11 blades + 11 guards + 11 hilts),
merge into smith-v1/manifest.json (game + Asset Composer), run check-sprite-edges.py on all 33,
and build the required Queue 3 review sheet: 12 unique named swords + black silhouette shadows side by side!"""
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
Q3_ROOT = REPO / "art-reviews" / "smith-v1-q3"
SRC = Q3_ROOT / "sources"
REV = Q3_ROOT / "review"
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
    if n > 0:
        cnts = np.bincount(lbls.ravel())
        if keep_largest and n > 1:
            mx = int(cnts[1:].max())
            fg = fg & (cnts[lbls] >= max(60, int(mx * 0.02)))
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


def calibrate_steel(im: Image.Image, target_mean: float = 152.0, preserve_materials: bool = False) -> tuple[Image.Image, float]:
    arr = np.asarray(im.convert("RGBA"), dtype="float32")
    r, g, b, a = arr[..., 0], arr[..., 1], arr[..., 2], arr[..., 3]
    fg = a > 40
    luma = 0.299 * r + 0.587 * g + 0.114 * b
    sat = np.maximum(np.maximum(r, g), b) - np.minimum(np.minimum(r, g), b)
    ink = fg & (luma < 52.0)

    if preserve_materials:
        keep = ink | (fg & (sat > 18.0))
    else:
        keep = ink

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


def place_blade_q3(src_path: Path, length_cm: int, target_base_w: int, multi_part: bool = False) -> tuple[Image.Image, float, int]:
    raw = unmatte_magenta(Image.open(src_path), keep_largest=not multi_part)
    bb = raw.getchannel("A").getbbox()
    crop = raw.crop(bb)
    length_px = length_cm * 8
    sy = length_px / crop.height
    nw = max(44, min(300, round(crop.width * sy)))
    rs = crop.resize((nw, length_px), Image.Resampling.LANCZOS)

    ra = np.asarray(rs.getchannel("A"))
    bot_ws = [int(np.where(r > 25)[0][-1] - np.where(r > 25)[0][0] + 1) for r in ra[max(0, length_px - 35):length_px] if (r > 25).any()]
    cur_bw = int(np.median(bot_ws)) if bot_ws else nw
    sx = max(0.48, min(1.35, target_base_w / max(1, cur_bw)))
    nw2 = max(44, min(304, round(rs.width * sx)))
    rs = rs.resize((nw2, length_px), Image.Resampling.LANCZOS)
    rs, sm = calibrate_steel(rs, target_mean=153.0, preserve_materials=False)

    ra = np.asarray(rs.getchannel("A"))
    bot_xs = np.where(ra[max(0, rs.height - 60):rs.height] > 25)[1]
    base_cx = float(bot_xs.mean()) if len(bot_xs) else rs.width / 2.0

    canv = Image.new("RGBA", (320, 1200), (0, 0, 0, 0))
    d = ImageDraw.Draw(canv)
    d.rectangle([150, 1098, 170, 1140], fill=(125, 125, 125, 255))
    d.rectangle([153, 1098, 167, 1140], fill=(155, 155, 155, 255))
    px = max(2, min(318 - rs.width, round(160 - base_cx)))
    canv.alpha_composite(rs, (px, 1106 - rs.height))

    ca = np.asarray(canv.getchannel("A"))
    ws = [int(np.where(ca[y] > 25)[0][-1] - np.where(ca[y] > 25)[0][0] + 1) for y in range(1060, 1096) if (ca[y] > 25).any()]
    return canv, sm, (int(np.median(ws)) if ws else 0)


def place_guard_q3(src_path: Path, name: str) -> tuple[Image.Image, float]:
    multi = name in ("guard_broken_halo",)
    raw = unmatte_magenta(Image.open(src_path), keep_largest=not multi)
    bb = raw.getchannel("A").getbbox()
    crop = raw.crop(bb)
    canv = Image.new("RGBA", (480, 400), (0, 0, 0, 0))

    preserve_mat = name in ("guard_sun", "guard_antlers")
    tw, th = (460, 210) if name in ("guard_wings", "guard_antlers", "guard_sun", "guard_broken_halo", "guard_moon", "guard_wave") else (450, 175)
    s = min(tw / crop.width, th / crop.height)
    rs = crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS)
    rs, sm = calibrate_steel(rs, target_mean=152.0, preserve_materials=preserve_mat)

    if name in ("guard_wings", "guard_antlers", "guard_moon", "guard_wave"):
        py = 214 - rs.height
    else:
        py = min(216 - rs.height, 176 - rs.height // 2)
    py = max(12, py)
    canv.alpha_composite(rs, (240 - rs.width // 2, py))
    return canv, sm


def place_hilt_q3(src_path: Path, length_cm: int) -> tuple[Image.Image, float, int, int]:
    raw = unmatte_magenta(Image.open(src_path), keep_largest=True)
    bb = raw.getchannel("A").getbbox()
    crop = raw.crop(bb)
    a = np.asarray(crop.getchannel("A"))
    h, w = a.shape
    grip_ws = [int(np.where(a[y] > 25)[0][-1] - np.where(a[y] > 25)[0][0] + 1) for y in range(int(h * 0.12), int(h * 0.50)) if (a[y] > 25).any()]
    raw_gw = float(np.median(grip_ws)) if grip_ws else w * 0.5

    total_px = length_cm * 8
    sx = 38.0 / max(1.0, raw_gw)
    nw = max(56, min(104, round(w * sx)))
    rs = crop.resize((nw, total_px), Image.Resampling.LANCZOS)
    rs, sm = calibrate_steel(rs, target_mean=152.0, preserve_materials=True)

    ra = np.asarray(rs.getchannel("A"))
    top_xs = np.where(ra[:30] > 25)[1]
    cx = float(top_xs.mean()) if len(top_xs) else rs.width / 2.0

    canv = Image.new("RGBA", (240, 560), (0, 0, 0, 0))
    canv.alpha_composite(rs, (round(120 - cx), 40))

    ca = np.asarray(canv.getchannel("A"))
    gw = [int(np.where(ca[y] > 25)[0][-1] - np.where(ca[y] > 25)[0][0] + 1) for y in range(55, min(140, 40 + total_px - 45)) if (ca[y] > 25).any()]
    pw = [int(np.where(ca[y] > 25)[0][-1] - np.where(ca[y] > 25)[0][0] + 1) for y in range(40 + total_px - 70, 40 + total_px + 2) if (ca[y] > 25).any()]
    return canv, sm, (int(np.median(gw)) if gw else 0), (max(pw) if pw else 0)


def assemble_sword(blade: Image.Image, guard: Image.Image, hilt: Image.Image) -> Image.Image:
    W, H = 880, 1620
    gx, gy = 200, 1100
    canv = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    canv.alpha_composite(hilt, (gx + 240 - 120, gy + 200 - 40))
    canv.alpha_composite(blade, (gx + 240 - 160, gy + 160 - 1100))
    canv.alpha_composite(guard, (gx, gy))
    return canv


def to_black_silhouette(im: Image.Image) -> Image.Image:
    arr = np.asarray(im.convert("RGBA")).copy()
    arr[..., 0] = 16
    arr[..., 1] = 16
    arr[..., 2] = 18
    return Image.fromarray(arr, mode="RGBA")


def main() -> None:
    REV.mkdir(parents=True, exist_ok=True)
    man_path = OUT / "manifest.json"
    manifest = json.loads(man_path.read_text("utf-8"))
    by_id = {rec["id"]: rec for rec in manifest["assets"]}
    edge_files = []

    def save_asset(name: str, im: Image.Image, joint: list[int] | dict, category: str, **extra):
        p = OUT / f"{name}.png"
        im.save(p, optimize=True)
        (OUT_COMP / p.name).write_bytes(p.read_bytes())
        edge_files.append(str(p))
        by_id[name] = dict(
            id=name, file=p.name, category=category,
            imageWidth=im.width, imageHeight=im.height, joint=joint,
            sha256=sha256_file(p), **extra,
        )

    blade_specs = [
        ("blade_great_flame", 120, 76, False),
        ("blade_fang",         60, 74, False),
        ("blade_crescent",     70, 72, False),
        ("blade_split",        80, 74, False),
        ("blade_rune",         85, 76, False),
        ("blade_leaf_elf",     80, 68, False),
        ("blade_rock_dwarf",   65, 82, False),
        ("blade_dragon",       90, 76, False),
        ("blade_sun",          80, 76, False),
        ("blade_bone_edge",    75, 78, False),
        ("blade_shard",        95, 74, True),
    ]
    for nm, lcm, tbw, mp in blade_specs:
        im, sm, fbw = place_blade_q3(SRC / f"{nm}.png", lcm, tbw, multi_part=mp)
        save_asset(nm, im, [160, 1100], "blade", tangBottomY=1140, pixelsPerCm=8, lengthCm=lcm, tier="unique")
        print(f"[BLADE] {nm:20s} {lcm:3d}cm | base_w={fbw:2d}px | steel={sm:.1f}")

    guard_names = [
        "guard_wings", "guard_wolf", "guard_skull", "guard_sun", "guard_moon",
        "guard_vine", "guard_anvil", "guard_antlers", "guard_serpent", "guard_wave", "guard_broken_halo",
    ]
    for nm in guard_names:
        im, sm = place_guard_q3(SRC / f"{nm}.png", nm)
        save_asset(nm, im, dict(blade=[240, 160], hilt=[240, 200]), "guard", pixelsPerCm=8, tier="unique")
        print(f"[GUARD] {nm:20s} | steel={sm:.1f}")

    hilt_specs = [
        ("hilt_horn",         22), ("hilt_wolf_tail",   22), ("hilt_lion",         22),
        ("hilt_elf_root",     22), ("hilt_dwarf_stone", 22), ("hilt_bone_hand",    22),
        ("hilt_ray",          22), ("hilt_crystal",     22), ("hilt_snake",        22),
        ("hilt_great_dragon", 38), ("hilt_great_noble", 38),
    ]
    for nm, lcm in hilt_specs:
        im, sm, gw, pw = place_hilt_q3(SRC / f"{nm}.png", lcm)
        save_asset(nm, im, [120, 40], "hilt", pixelsPerCm=8, lengthCm=lcm, tier="unique")
        print(f"[HILT ] {nm:20s} {lcm:2d}cm | grip={gw:2d}px | pommel={pw:2d}px | steel={sm:.1f}")

    manifest["name"] = "THE END · Кузня (проба + очереди 1–3)"
    manifest["status"] = "q3-for-author-review"
    manifest["assets"] = list(by_id.values())
    payload = (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    man_path.write_bytes(payload)
    (OUT_COMP / "manifest.json").write_bytes(payload)

    r = subprocess.run([sys.executable, str(CHECK_EDGES), *edge_files], capture_output=True, text=True)
    print("check-sprite-edges RC:", r.returncode)
    print(r.stdout)

    # =========================================================================
    # REQUIRED REVIEW SHEET: 12 UNIQUE NAMED SWORDS + BLACK SILHOUETTES SIDE BY SIDE ON #808080
    # =========================================================================
    pairs = [
        ("1. Дракон",    "blade_dragon",      "guard_dragon",      "hilt_scale"),
        ("2. Пламя 2H",  "blade_great_flame", "guard_wings",       "hilt_great_dragon"),
        ("3. Клык",      "blade_fang",        "guard_wolf",        "hilt_wolf_tail"),
        ("4. Серп",      "blade_crescent",    "guard_moon",        "hilt_ray"),
        ("5. Вилка",     "blade_split",       "guard_serpent",     "hilt_snake"),
        ("6. Руна",      "blade_rune",        "guard_broken_halo", "hilt_crystal"),
        ("7. Эльф",      "blade_leaf_elf",    "guard_vine",        "hilt_elf_root"),
        ("8. Гном",      "blade_rock_dwarf",  "guard_anvil",       "hilt_dwarf_stone"),
        ("9. Солнце",    "blade_sun",         "guard_sun",         "hilt_lion"),
        ("10. Древний",  "blade_bone_edge",   "guard_skull",       "hilt_bone_hand"),
        ("11. Осколок",  "blade_shard",       "guard_wave",        "hilt_great_noble"),
        ("12. Пламень",  "blade_flame",       "guard_antlers",     "hilt_horn"),
    ]
    font = load_font(14)
    tfont = load_font(22)
    # 2 rows x 6 sword pairs (each pair = full color sword on left + black silhouette right next to it!)
    pair_w, row_h = 340, 490
    sh = Image.new("RGBA", (pair_w * 6 + 40, row_h * 2 + 76), (128, 128, 128, 255))
    d = ImageDraw.Draw(sh)
    d.rectangle([0, 0, sh.width, 54], fill=(38, 36, 34, 255))
    d.text((20, 14), "THE END · Кузня · Очередь 3 (уникальные мечи): 12 именных мечей и рядом их силуэты чёрными пятнами на #808080", font=tfont, fill=(244, 240, 232, 255))

    for idx, (title, bn, gn, hn) in enumerate(pairs):
        row, col = idx // 6, idx % 6
        x0 = 20 + col * pair_w
        y0 = 66 + row * row_h
        sw = assemble_sword(
            Image.open(OUT / f"{bn}.png").convert("RGBA"),
            Image.open(OUT / f"{gn}.png").convert("RGBA"),
            Image.open(OUT / f"{hn}.png").convert("RGBA"),
        )
        sw_c = sw.crop(sw.getchannel("A").getbbox())
        sw_c.thumbnail((156, 420), Image.Resampling.LANCZOS)
        sil = to_black_silhouette(sw_c)
        sh.alpha_composite(sw_c, (x0 + (160 - sw_c.width) // 2, y0 + (424 - sw_c.height) // 2))
        sh.alpha_composite(sil,  (x0 + 168 + (160 - sil.width) // 2, y0 + (424 - sil.height) // 2))
        d.text((x0 + 10, y0 + 432), f"{title}", font=load_font(15), fill=(18, 18, 22, 255))
        d.text((x0 + 10, y0 + 454), f"{bn.replace('blade_','')}+{gn.replace('guard_','')}+{hn.replace('hilt_','')}", font=load_font(12), fill=(30, 30, 34, 255))
        if col < 5:
            d.line([(x0 + pair_w - 4, y0), (x0 + pair_w - 4, y0 + row_h - 10)], fill=(96, 96, 96, 255), width=2)
    sh.convert("RGB").save(REV / "q3_unique_swords_and_silhouettes.jpg", quality=92)
    print("Saved Queue 3 review sheet to", REV / "q3_unique_swords_and_silhouettes.jpg")


if __name__ == "__main__":
    main()
