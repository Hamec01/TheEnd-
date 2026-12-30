"""Unmatte, audit, package, and preview telfaren-landmarks-v1 (Abyss Tower + Artalon/Telfaren landmarks)."""
from __future__ import annotations

import hashlib
import json
import shutil
import subprocess
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage as ndi

REPO = Path(r"C:\theend\engine")
ROOT = REPO / "art-reviews" / "telfaren-landmarks"
SRC = ROOT / "sources"
REV = ROOT / "review"
OUT_GAME = REPO / "assets" / "telfaren-landmarks-v1"
OUT_COMP = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\telfaren-landmarks-v1")
CHECK_EDGES = REPO / "scripts" / "check-sprite-edges.py"
SAND_TILE = Path(r"C:\theend\scratch\ledges\material-desert_sand.png")
CHIBI_PATH = REPO / "art-reviews" / "telfaren-redrock-prototype" / "native" / "chibi" / "redrock-chibi-scale.png"

SPECS = [
    # (key, name, group, world_w, world_h, max_px, open_top, extra)
    ("abyss_tower_base",       "Башня Бездны · основание (без крыши)",      "abyss_tower", 18.0, 26.0, 1400, True,  dict(entrance=[0.5, 0.90], hideRoofFromGround=True)),
    ("abyss_tower_shaft",      "Башня Бездны · ствол (повторяемый ярус)",   "abyss_tower", 18.0, 20.0, 1400, True,  dict(tileY=True)),
    ("abyss_tower_summit",     "Башня Бездны · круглая вершина (игровая)",  "abyss_tower", 18.0, 18.0, 1400, False, dict(walkableCircleRadiusM=7.2, stairExit=[0.30, 0.34], revealOnAscend=True)),
    ("knowledge_tower_base",   "Башня Знания · основание (без крыши)",      "landmarks",   18.0, 26.0, 1400, True,  dict(entrance=[0.5, 0.90], hideRoofFromGround=True)),
    ("knowledge_tower_summit", "Башня Знания · круглая вершина (игровая)",  "landmarks",   18.0, 18.0, 1400, False, dict(walkableCircleRadiusM=7.0, stairExit=[0.32, 0.34], revealOnAscend=True)),
    ("aurelia_garden_temple",  "Сад Аурелии · Центральный Храм (Школа Жизни)", "landmarks", 26.0, 22.0, 1500, False, dict(entrance=[0.5, 0.88])),
    ("gildenfort_palace",      "Гилденфорт · Дворец Короны Арталона",       "gildenfort",  34.0, 26.0, 1500, False, dict(entrance=[0.5, 0.88])),
    ("gildenfort_gate",        "Гилденфорт · Главные врата",                "gildenfort",  16.0, 13.0, 1200, False, dict(entrance=[0.5, 0.88])),
    ("drakkenholm_forge",      "Драккенхольм · Великая Кузница",            "drakkenholm", 26.0, 20.0, 1400, False, dict(entrance=[0.5, 0.88])),
    ("drakkenholm_gate",       "Драккенхольм · Врата цитадели",             "drakkenholm", 18.0, 14.0, 1200, False, dict(entrance=[0.5, 0.88])),
    ("harrowdell_lighthouse",  "Харроуделл · Портовый маяк",                "harrowdell",   9.0, 22.0, 1300, False, dict(entrance=[0.5, 0.92])),
]


def load_font(size: int = 18):
    for p in (r"C:\Windows\Fonts\segoeui.ttf", r"C:\Windows\Fonts\arial.ttf"):
        if Path(p).exists():
            return ImageFont.truetype(p, size)
    return ImageFont.load_default()


def unmatte_landmark(src_path: Path) -> Image.Image:
    """Remove ALL exterior & interior #FF00FF magenta holes and despill pink rims."""
    rgb = np.asarray(Image.open(src_path).convert("RGB"), dtype="float32")
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    mag = np.minimum(r, b) - g

    # Protect subtle dark-violet fissure glow on Abyss Tower (where luma is dark and B > R)
    is_bright_mag = (mag > 52.0) & (r > 135.0) & (b > 135.0) & (g < 140.0)
    bg = is_bright_mag.copy()
    fg = ~bg
    # Remove 2px pink halo right next to magenta
    fringe = fg & ndi.binary_dilation(bg, iterations=2) & (mag > 16.0) & (r > 110.0)
    fg = fg & ~fringe
    bg = ~fg

    # Keep only the main building component (drops any stray floating generation artifacts in corners)
    lbls, n_comp = ndi.label(fg)
    if n_comp > 1:
        cnts = np.bincount(lbls.ravel())
        max_cnt = int(cnts[1:].max())
        fg = fg & (cnts[lbls] >= max(500, int(max_cnt * 0.08)))
    bg = ~fg

    dist = ndi.distance_transform_edt(fg)
    alpha = np.clip(dist / 1.5, 0.0, 1.0)
    alpha[bg] = 0.0

    clean = rgb.copy()
    rim = fg & (dist <= 3.5)
    if rim.any():
        spill = np.maximum(0.0, np.minimum(clean[..., 0], clean[..., 2]) - clean[..., 1])
        ms = rim & (spill > 6.0)
        clean[ms, 0] = np.minimum(clean[ms, 0], clean[ms, 1] + 5.0)
        clean[ms, 2] = np.minimum(clean[ms, 2], clean[ms, 1] + 5.0)

    alpha_u8 = (alpha * 255.0).round().clip(0, 255).astype("uint8")
    alpha_u8[alpha_u8 < 16] = 0
    clear = alpha_u8 == 0
    if clear.any() and (~clear).any():
        iy, ix = ndi.distance_transform_edt(alpha_u8 < 128, return_distances=False, return_indices=True)
        clean[clear] = clean[iy[clear], ix[clear]]
    return Image.fromarray(np.dstack((clean.clip(0, 255).round().astype("uint8"), alpha_u8)), mode="RGBA")


def main() -> None:
    REV.mkdir(parents=True, exist_ok=True)
    OUT_GAME.mkdir(parents=True, exist_ok=True)
    OUT_COMP.mkdir(parents=True, exist_ok=True)

    records = []
    closed_files = []
    packaged: dict[str, Image.Image] = {}

    for key, name, group, ww, wh, max_px, open_top, extra in SPECS:
        src_p = SRC / f"{key}.png"
        if not src_p.exists():
            print(f"[SKIP] missing {src_p}")
            continue
        rgba = unmatte_landmark(src_p)
        bb = rgba.getchannel("A").getbbox()
        assert bb is not None, key
        crop = rgba.crop(bb)

        # Downscale cleanly if larger than max_px
        if max(crop.width, crop.height) > max_px:
            crop.thumbnail((max_px, max_px), Image.Resampling.LANCZOS)

        pad_lr, pad_b = 12, 12
        pad_t = 0 if open_top else 12
        out_im = Image.new("RGBA", (crop.width + pad_lr * 2, crop.height + pad_t + pad_b), (0, 0, 0, 0))
        out_im.paste(crop, (pad_lr, pad_t))

        fname = f"{key}.png"
        out_g = OUT_GAME / fname
        out_c = OUT_COMP / fname
        out_im.save(out_g, optimize=True)
        shutil.copyfile(out_g, out_c)
        packaged[key] = out_im
        if not open_top:
            closed_files.append(str(out_g))

        rec = dict(
            id=f"telfaren_landmarks_v1_{key}",
            key=key,
            name=name,
            group=group,
            file=fname,
            imageWidth=out_im.width,
            imageHeight=out_im.height,
            worldWidth=ww,
            worldHeight=wh,
            pivot=[round(out_im.width / 2.0, 1), round(out_im.height * (0.52 if "summit" in key else 0.90), 1)],
            openTop=open_top,
            sha256=hashlib.sha256(out_g.read_bytes()).hexdigest(),
            **extra,
        )
        records.append(rec)
        print(f"[PACKAGED] {fname:28s} {out_im.width}x{out_im.height} ({ww}x{wh}m)")

    manifest = dict(
        schemaVersion=1,
        id="telfaren-landmarks-v1",
        name="THE END · Башня Бездны и монументальные здания Тел’фарена и Арталона",
        assets=records,
    )
    payload = (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    (OUT_GAME / "manifest.json").write_bytes(payload)
    (OUT_COMP / "manifest.json").write_bytes(payload)

    # Edge audit on closed-silhouette landmarks
    if closed_files:
        r = subprocess.run([sys.executable, str(CHECK_EDGES), *closed_files], capture_output=True, text=True)
        print("check-sprite-edges RC:", r.returncode)
        print(r.stdout)

    # 1. Dark background audit sheet of all 11 landmarks (4x3)
    audit = Image.new("RGBA", (365 * 4 + 30, 385 * 3 + 30), (20, 20, 24, 255))
    font = load_font(15)
    dr = ImageDraw.Draw(audit)
    for i, (key, im) in enumerate(packaged.items()):
        r_idx, c_idx = divmod(i, 4)
        th = im.copy()
        th.thumbnail((340, 330), Image.Resampling.LANCZOS)
        x = 15 + c_idx * 365 + (350 - th.width) // 2
        y = 15 + r_idx * 385 + (335 - th.height) // 2
        audit.alpha_composite(th, (x, y))
        dr.text((15 + c_idx * 365 + 8, 15 + r_idx * 385 + 342), key, font=font, fill=(225, 225, 235, 255))
    audit.convert("RGB").save(REV / "check_all_landmarks_dark.jpg", quality=92)

    # 2. Abyss Tower Gameplay Preview: LEFT = ground approach (no roof visible!), RIGHT = walkable summit!
    tile = Image.open(SAND_TILE).convert("RGBA").resize((256, 256), Image.Resampling.LANCZOS)
    scene = Image.new("RGBA", (1600, 900), (16, 14, 22, 255))
    # Left half: desert sand ground
    for ty in range(0, 900, 256):
        for tx in range(0, 800, 256):
            scene.paste(tile, (tx, ty))
    # Right half: dark stormy abyssal sky around the high circular summit
    sky = Image.new("RGBA", (800, 900), (18, 15, 26, 255))
    scene.paste(sky, (800, 0))

    chibi = Image.open(CHIBI_PATH).convert("RGBA")
    chibi = chibi.crop(chibi.getchannel("A").getbbox())
    # At ~34 px/m: 18m tower = 612px wide, 2.2m chibi = 75px tall!
    ch_h = 75
    ch_w = round(chibi.width * ch_h / chibi.height)
    chibi_s = chibi.resize((ch_w, ch_h), Image.Resampling.LANCZOS)

    if "abyss_tower_base" in packaged:
        tb = packaged["abyss_tower_base"]
        tw = 620
        th = round(tb.height * tw / tb.width)
        tb_s = tb.resize((tw, th), Image.Resampling.LANCZOS)
        # Anchor base near bottom-center so top of tower rises straight past top of screen!
        scene.alpha_composite(tb_s, (400 - tw // 2, 780 - th))
        # Place chibi walking up to the single Byzantine portal
        scene.alpha_composite(chibi_s, (400 - ch_w // 2, 755))

    if "abyss_tower_summit" in packaged:
        ts = packaged["abyss_tower_summit"]
        sw = 680
        sh = round(ts.height * sw / ts.width)
        ts_s = ts.resize((sw, sh), Image.Resampling.LANCZOS)
        scene.alpha_composite(ts_s, (1200 - sw // 2, 460 - sh // 2))
        # Place chibi walking freely on the open circular summit arena!
        scene.alpha_composite(chibi_s, (1200 - ch_w // 2 + 20, 460 - ch_h // 2 + 10))

    d2 = ImageDraw.Draw(scene)
    tfont = load_font(22)
    d2.rectangle((0, 0, 1600, 44), fill=(14, 12, 18, 200))
    d2.text((20, 10), "1. Вид на карте: Башня Бездны уходит за верх экрана (крыши не видно), один вход", font=tfont, fill=(245, 238, 225, 255))
    d2.text((820, 10), "2. Когда поднялся наверх: круглая вершина-арена для прогулки и боя", font=tfont, fill=(245, 238, 225, 255))
    d2.line([(800, 0), (800, 900)], fill=(90, 80, 110, 255), width=3)

    scene.convert("RGB").save(REV / "abyss_tower_gameplay_preview.jpg", quality=92)
    print(f"Saved {REV / 'check_all_landmarks_dark.jpg'} and {REV / 'abyss_tower_gameplay_preview.jpg'}")


if __name__ == "__main__":
    main()
