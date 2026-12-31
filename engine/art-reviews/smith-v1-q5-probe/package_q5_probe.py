"""Package the 9 Queue 5 Library Probe parts per exact #t-smith-arsenal geometry,
update smith-v1/manifest.json (game + Asset Composer), run check-sprite-edges.py,
and build the required comparison review sheet:
assembled sekira, warhammer, morningstar, spear (standalone + in chibi hand) alongside game's axes_fantasy_0, arsenal_morningstar_0, weapons_1 + arrow_bodkin!"""
from __future__ import annotations

import hashlib
import json
import math
import subprocess
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageOps
from scipy import ndimage as ndi

REPO = Path(r"C:\theend\engine")
Q5_ROOT = REPO / "art-reviews" / "smith-v1-q5-probe"
SRC = Q5_ROOT / "sources"
REV = Q5_ROOT / "review"
OUT = REPO / "assets" / "smith-v1"
OUT_COMP = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\smith-v1")
CHECK_EDGES = REPO / "scripts" / "check-sprite-edges.py"

CHIBI_PATH = REPO / "art-reviews" / "telfaren-redrock-prototype" / "native" / "chibi" / "redrock-chibi-scale.png"
HAND_GRIP_R = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-hands-v1\grip_leather_right.png")
GAME_AXE = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\axes_fantasy_0.png")
GAME_MACE = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\arsenal_morningstar_0.png")
GAME_SPEAR = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\weapons_1.png")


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
        fg = fg & (cnts[lbls] >= max(50, int(mx * 0.03)))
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


def assemble_polearm(haft: Image.Image, parts_800: list[Image.Image]) -> Image.Image:
    """Assemble polearm strictly per #t-smith-arsenal: haft top (160, 60) -> head (400, 420)."""
    W, H = 900, 1850
    hx0, hy0 = 50, 50  # head canvas top-left
    # Haft top (160, 60) maps to head (400, 420) => haft top-left = (hx0 + 400 - 160, hy0 + 420 - 60)
    canv = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    canv.alpha_composite(haft, (hx0 + 400 - 160, hy0 + 420 - 60))
    for p in parts_800:
        canv.alpha_composite(p, (hx0, hy0))
    return canv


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

    # 1. haft_long_ash: 320x1600, top at (160, 60), length 120cm = 960px (y=60..1020), thickness 36px!
    raw = unmatte_magenta(Image.open(SRC / "haft_long_ash.png"))
    crop = raw.crop(raw.getchannel("A").getbbox())
    haft_rs = crop.resize((36, 960), Image.Resampling.LANCZOS)
    haft_im = Image.new("RGBA", (320, 1600), (0, 0, 0, 0))
    haft_im.alpha_composite(haft_rs, (160 - 18, 60))
    save_asset("haft_long_ash", haft_im, [160, 60], "haft", pixelsPerCm=8, lengthCm=120, tier="standard")
    print("[HAFT  ] haft_long_ash 320x1600 (120cm=960px, w=36px)")

    # 2. axe_sekira: 800x800, RIGHT from x=400, tongue y=450..530 at x=400, NOTHING left of 400, blade edge 30cm = 240px
    raw = unmatte_magenta(Image.open(SRC / "axe_sekira.png"))
    crop = raw.crop(raw.getchannel("A").getbbox())
    s = min(310 / crop.width, 250 / crop.height)
    rs = crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS)
    rs, sm = calibrate_steel(rs, target_mean=153.0)
    axe_im = Image.new("RGBA", (800, 800), (0, 0, 0, 0))
    axe_im.alpha_composite(rs, (400, 490 - rs.height // 2))
    save_asset("axe_sekira", axe_im, [400, 420], "axe_blade", pixelsPerCm=8, bladeCm=30, tier="standard")
    print(f"[AXE   ] axe_sekira 800x800 | steel={sm:.1f}")

    # 3. hammer_square: 800x800, RIGHT from x=400, centered on y=490, NOTHING left of 400
    raw = unmatte_magenta(Image.open(SRC / "hammer_square.png"))
    crop = raw.crop(raw.getchannel("A").getbbox())
    s = min(195 / crop.width, 125 / crop.height)
    rs = crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS)
    rs, sm = calibrate_steel(rs, target_mean=153.0)
    ham_im = Image.new("RGBA", (800, 800), (0, 0, 0, 0))
    ham_im.alpha_composite(rs, (400, 490 - rs.height // 2))
    save_asset("hammer_square", ham_im, [400, 420], "hammer_head", pixelsPerCm=8, tier="standard")
    print(f"[HAMMER] hammer_square 800x800 | steel={sm:.1f}")

    # 4. back_spike_down: 800x800, LEFT from x=400, NOTHING right of 400
    raw = unmatte_magenta(Image.open(SRC / "back_spike_down.png"))
    crop = raw.crop(raw.getchannel("A").getbbox())
    s = min(190 / crop.width, 130 / crop.height)
    rs = crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS)
    rs, sm = calibrate_steel(rs, target_mean=153.0)
    back_im = Image.new("RGBA", (800, 800), (0, 0, 0, 0))
    back_im.alpha_composite(rs, (400 - rs.width, 452))
    save_asset("back_spike_down", back_im, [400, 420], "polearm_back", pixelsPerCm=8, tier="standard")
    print(f"[BACK  ] back_spike_down 800x800 | steel={sm:.1f}")

    # 5. top_spike_short: 800x800, base at (400, 450) going UP, 8cm = 64px (base 44..52px)
    raw = unmatte_magenta(Image.open(SRC / "top_spike_short.png"))
    crop = raw.crop(raw.getchannel("A").getbbox())
    rs = crop.resize((48, 72), Image.Resampling.LANCZOS)
    rs, sm = calibrate_steel(rs, target_mean=153.0)
    top_im = Image.new("RGBA", (800, 800), (0, 0, 0, 0))
    top_im.alpha_composite(rs, (400 - rs.width // 2, 454 - rs.height))
    save_asset("top_spike_short", top_im, [400, 450], "polearm_top", pixelsPerCm=8, lengthCm=8, tier="standard")
    print(f"[TOP   ] top_spike_short 800x800 | steel={sm:.1f}")

    # 6. collar_plain: 800x800, center (400, 490), solid >= 80px wide from y=436..546!
    raw = unmatte_magenta(Image.open(SRC / "collar_plain.png"))
    crop = raw.crop(raw.getchannel("A").getbbox())
    rs = crop.resize((88, 114), Image.Resampling.LANCZOS)
    rs, sm = calibrate_steel(rs, target_mean=152.0)
    col_im = Image.new("RGBA", (800, 800), (0, 0, 0, 0))
    col_im.alpha_composite(rs, (400 - rs.width // 2, 490 - rs.height // 2))
    save_asset("collar_plain", col_im, [400, 490], "polearm_collar", pixelsPerCm=8, tier="standard")
    print(f"[COLLAR] collar_plain 800x800 | steel={sm:.1f}")

    # 7. mace_morningstar: 800x800, socket on axis x=400 y=420..540 (no collar needed!)
    raw = unmatte_magenta(Image.open(SRC / "mace_morningstar.png"))
    crop = raw.crop(raw.getchannel("A").getbbox())
    s = min(310 / crop.width, 330 / crop.height)
    rs = crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS)
    rs, sm = calibrate_steel(rs, target_mean=152.0)
    mace_im = Image.new("RGBA", (800, 800), (0, 0, 0, 0))
    mace_im.alpha_composite(rs, (400 - rs.width // 2, 540 - rs.height))
    save_asset("mace_morningstar", mace_im, [400, 420], "mace_head", pixelsPerCm=8, tier="standard")
    print(f"[MACE  ] mace_morningstar 800x800 | steel={sm:.1f}")

    # 8. spear_leaf: 800x800, socket on axis x=400 y=420..540, blade 22cm = 176px above socket (~296px total!)
    raw = unmatte_magenta(Image.open(SRC / "spear_leaf.png"))
    crop = raw.crop(raw.getchannel("A").getbbox())
    s = min(130 / crop.width, 296 / crop.height)
    rs = crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS)
    rs, sm = calibrate_steel(rs, target_mean=153.0)
    spear_im = Image.new("RGBA", (800, 800), (0, 0, 0, 0))
    spear_im.alpha_composite(rs, (400 - rs.width // 2, 540 - rs.height))
    save_asset("spear_leaf", spear_im, [400, 420], "spear_head", pixelsPerCm=8, bladeCm=22, tier="standard")
    print(f"[SPEAR ] spear_leaf 800x800 | steel={sm:.1f}")

    # 9. arrow_bodkin: 160x480, 16 px/cm, socket bottom at (80, 420), socket width 18..24px!
    raw = unmatte_magenta(Image.open(SRC / "arrow_bodkin.png"))
    crop = raw.crop(raw.getchannel("A").getbbox())
    s = min(56 / crop.width, 210 / crop.height)
    rs = crop.resize((round(crop.width * s), round(crop.height * s)), Image.Resampling.LANCZOS)
    rs, sm = calibrate_steel(rs, target_mean=153.0)
    arr_im = Image.new("RGBA", (160, 480), (0, 0, 0, 0))
    arr_im.alpha_composite(rs, (80 - rs.width // 2, 420 - rs.height))
    save_asset("arrow_bodkin", arr_im, [80, 420], "arrowhead", pixelsPerCm=16, tier="standard")
    print(f"[ARROW ] arrow_bodkin 160x480 | steel={sm:.1f}")

    # Save updated manifest.json
    manifest["name"] = "THE END · Кузня (проба + очереди 1–4 + проба библиотеки)"
    manifest["status"] = "q5-probe-for-author-review"
    manifest["assets"] = list(by_id.values())
    payload = (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    man_path.write_bytes(payload)
    (OUT_COMP / "manifest.json").write_bytes(payload)

    r = subprocess.run([sys.executable, str(CHECK_EDGES), *edge_files], capture_output=True, text=True)
    print("check-sprite-edges RC:", r.returncode)
    print(r.stdout)

    # =========================================================================
    # REQUIRED REVIEW SHEET:
    # Assembled sekira, warhammer, morningstar, spear (standalone + in chibi hand)
    # alongside game's axes_fantasy_0, arsenal_morningstar_0, weapons_1 + arrow_bodkin!
    # =========================================================================
    w_sekira = assemble_polearm(haft_im, [back_im, axe_im, top_im, col_im])
    w_hammer = assemble_polearm(haft_im, [back_im, ham_im, top_im, col_im])
    w_mace = assemble_polearm(haft_im, [mace_im])
    w_spear = assemble_polearm(haft_im, [spear_im])

    chibi = Image.open(CHIBI_PATH).convert("RGBA")
    chibi = chibi.crop(chibi.getchannel("A").getbbox())
    hand_r = Image.open(HAND_GRIP_R).convert("RGBA")
    hand_r = hand_r.crop(hand_r.getchannel("A").getbbox())

    def render_chibi_polearm(weap: Image.Image, target_weap_h: int = 290) -> Image.Image:
        bb = weap.getchannel("A").getbbox()
        wc = weap.crop(bb)
        sc = target_weap_h / max(1, wc.height)
        ws = wc.resize((max(1, round(wc.width * sc)), target_weap_h), Image.Resampling.LANCZOS)
        # Grip point at ~62% down the polearm shaft
        gx = (450 - bb[0]) * sc
        gy = ws.height * 0.65
        ch_h = 260
        ch_w = round(chibi.width * ch_h / chibi.height)
        cs = chibi.resize((ch_w, ch_h), Image.Resampling.LANCZOS)
        hh = round(ch_h * 0.16)
        hw = round(hand_r.width * hh / hand_r.height)
        hs = hand_r.resize((hw, hh), Image.Resampling.LANCZOS)

        wrot = ws.rotate(-14, resample=Image.Resampling.BICUBIC, expand=True)
        ang = math.radians(14)
        dx, dy = gx - ws.width / 2.0, gy - ws.height / 2.0
        rx = dx * math.cos(ang) - dy * math.sin(ang) + wrot.width / 2.0
        ry = dx * math.sin(ang) + dy * math.cos(ang) + wrot.height / 2.0

        out = Image.new("RGBA", (ch_w + wrot.width + 60, max(ch_h, wrot.height) + 60), (0, 0, 0, 0))
        ch_x, ch_y = 20, out.height - ch_h - 14
        hcx, hcy = ch_x + round(ch_w * 0.88), ch_y + round(ch_h * 0.78)
        out.alpha_composite(cs, (ch_x, ch_y))
        out.alpha_composite(wrot, (round(hcx - rx), round(hcy - ry)))
        out.alpha_composite(hs, (hcx - hw // 2, hcy - hh // 2))
        return out.crop(out.getchannel("A").getbbox())

    font = load_font(14)
    tfont = load_font(22)
    sh = Image.new("RGBA", (2040, 1080), (128, 128, 128, 255))
    d = ImageDraw.Draw(sh)
    d.rectangle([0, 0, sh.width, 54], fill=(38, 36, 34, 255))
    d.text((20, 14), "THE END · Проба большой библиотеки (9 деталей): секира, молот, моргенштерн, копьё (отдельно и в руке чиби) + сравнение с игрой + arrow_bodkin", font=tfont, fill=(244, 240, 232, 255))

    # Top row: our 4 assembled polearms + arrow_bodkin | divider | 3 game reference polearms!
    top_items = [
        ("Секира (сборка)", w_sekira),
        ("Молот (сборка)",  w_hammer),
        ("Моргенштерн",     w_mace),
        ("Копьё (сборка)",  w_spear),
        ("arrow_bodkin 16px/cm", arr_im),
    ]
    for i, (lbl, im) in enumerate(top_items):
        c = im.crop(im.getchannel("A").getbbox())
        c.thumbnail((220, 420), Image.Resampling.LANCZOS)
        x = 30 + i * 245 + (220 - c.width) // 2
        y = 75 + (425 - c.height) // 2
        sh.alpha_composite(c, (x, y))
        d.text((40 + i * 245, 512), lbl, font=font, fill=(18, 18, 22, 255))

    d.line([(1275, 68), (1275, 535)], fill=(255, 240, 180, 200), width=3)
    game_items = [
        ("Игра: axes_fantasy_0", Image.open(GAME_AXE).convert("RGBA")),
        ("Игра: morningstar_0",  Image.open(GAME_MACE).convert("RGBA")),
        ("Игра: weapons_1",      Image.open(GAME_SPEAR).convert("RGBA")),
    ]
    for i, (lbl, im) in enumerate(game_items):
        c = im.crop(im.getchannel("A").getbbox())
        c.thumbnail((220, 420), Image.Resampling.LANCZOS)
        x = 1300 + i * 240 + (220 - c.width) // 2
        y = 75 + (425 - c.height) // 2
        sh.alpha_composite(c, (x, y))
        d.text((1315 + i * 240, 512), lbl, font=font, fill=(18, 18, 22, 255))

    # Bottom row: our 4 assembled polearms IN CHIBI'S HAND!
    d.line([(20, 550), (2020, 550)], fill=(96, 96, 96, 255), width=2)
    for i, (lbl, im) in enumerate([
        ("Секира в руке чиби", w_sekira),
        ("Молот в руке чиби",  w_hammer),
        ("Моргенштерн в руке чиби", w_mace),
        ("Копьё в руке чиби",  w_spear),
    ]):
        ch_im = render_chibi_polearm(im, 320)
        x = 60 + i * 485 + (440 - ch_im.width) // 2
        y = 1020 - ch_im.height
        sh.alpha_composite(ch_im, (x, y))
        d.text((150 + i * 485, 1035), lbl, font=load_font(16), fill=(18, 18, 22, 255))

    sh.convert("RGB").save(REV / "q5_library_probe.jpg", quality=92)
    print("Saved Queue 5 probe sheet to", REV / "q5_library_probe.jpg")


if __name__ == "__main__":
    main()
