"""Build ALL horse breeds, coats, armor tiers, packs, donkey, and Sun emblem into horse-strips-v1 (game + Composer)."""
from __future__ import annotations

import hashlib
import json
import shutil
import sys
from pathlib import Path

from PIL import Image, ImageDraw

sys.path.insert(0, r"C:\theend\engine\art-reviews\telfaren-gemini")
from build_desert_fauna import FRAME_H, FRAME_W, FRAMES, PIVOT, slice_4x2, unmatte_magenta
sys.path.insert(0, r"C:\theend\engine\art-reviews\horse-strips-gemini")
from build_horse_probe import detect_anchors, load_chibi_rider, load_font, make_grass_bg, register_horse

REPO = Path(r"C:\theend\engine")
ROOT = REPO / "art-reviews" / "horse-strips-gemini"
SRC = ROOT / "sources"
REV = ROOT / "review"
OUT_GAME = REPO / "assets" / "horse-strips-v1"
OUT_COMP = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\horse-strips-v1")

ACTION_META = {
    "idle":   (6,  True,  False),
    "walk":   (8,  True,  False),
    "trot":   (10, True,  False),
    "run":    (12, True,  False),
    "charge": (12, True,  False),
    "stop":   (10, False, False),
    "jump":   (10, False, False),
    "rear":   (10, False, False),
    "attack": (12, False, False),
    "hurt":   (14, False, False),
    "death":  (8,  False, True),
    "alert":  (6,  True,  False),
    "guard":  (8,  True,  False),
    "eat":    (6,  True,  False),
    "sleep":  (4,  True,  False),
    "kneel":  (8,  False, True),
}

# (id, Russian name, build_type, ppm, length_m, height_m, actions)
CATALOG = [
    ("horse_common_bay",           "Гнедой конь (без сбруи)",           "riding", 84,  2.7, 1.9, ["idle", "walk", "run", "rear"]),
    ("horse_common_bay_tack",      "Гнедой боевой конь",                "riding", 84,  2.7, 1.9, ["idle", "walk", "trot", "run", "charge", "stop", "jump", "rear", "attack", "hurt", "death", "alert", "guard", "eat", "sleep"]),
    ("horse_common_black_tack",    "Вороной боевой конь",               "riding", 84,  2.7, 1.9, ["idle", "walk", "trot", "run", "charge", "stop", "jump", "rear", "attack", "hurt", "death", "alert", "guard", "eat", "sleep"]),
    ("horse_common_grey_tack",     "Серый в яблоках конь",              "riding", 84,  2.7, 1.9, ["idle", "walk", "trot", "run", "charge", "stop", "jump", "rear", "attack", "hurt", "death", "alert", "guard", "eat", "sleep"]),
    ("horse_common_chestnut_tack", "Рыжий конь с белыми чулками",       "riding", 84,  2.7, 1.9, ["idle", "walk", "trot", "run", "charge", "stop", "jump", "rear", "attack", "hurt", "death", "alert", "guard", "eat", "sleep"]),
    ("horse_packs",                "Конь с вьюками",                    "riding", 84,  2.7, 1.9, ["idle", "walk", "run", "hurt", "death"]),
    ("horse_armor_light",          "Конь · лёгкая попона",              "riding", 84,  2.7, 1.9, ["idle", "walk", "run", "charge", "rear", "hurt", "death"]),
    ("horse_armor_medium",         "Конь · средняя броня (кожа/сталь)", "riding", 84,  2.7, 1.9, ["idle", "walk", "run", "charge", "rear", "hurt", "death"]),
    ("horse_armor_heavy",          "Конь · тяжёлые латы",               "riding", 84,  2.7, 1.9, ["idle", "walk", "run", "charge", "rear", "hurt", "death"]),
    ("horse_dune",                 "Золотая Дюна (Тел’фарен)",          "light",  84,  2.7, 1.9, ["idle", "walk", "trot", "run", "charge", "rear", "hurt", "death", "kneel"]),
    ("horse_steppe",               "Кваррийский степняк",               "light",  86,  2.6, 1.85, ["idle", "walk", "trot", "run", "charge", "rear", "hurt", "death"]),
    ("horse_greenmane",            "Зеленогрив (Илар’аэн)",             "riding", 76,  3.0, 2.1, ["idle", "walk", "trot", "run", "charge", "rear", "hurt", "death"]),
    ("horse_sunrunner",            "Солнечный Бегун (Мирил’нуар)",      "small",  102, 2.2, 1.55, ["idle", "walk", "trot", "run", "charge", "rear", "hurt", "death"]),
    ("horse_titan",                "Горный Титан (Терамор)",            "heavy",  68,  3.3, 2.35, ["idle", "walk", "trot", "run", "charge", "rear", "hurt", "death"]),
    ("horse_whitemist",            "Странник Белого Тумана",            "riding", 82,  2.8, 1.95, ["idle", "walk", "trot", "run", "charge", "rear", "hurt", "death"]),
    ("donkey_grey",                "Серый осёл с вьюками",              "small",  112, 1.9, 1.35, ["idle", "walk", "run", "hurt", "death", "eat", "sleep"]),
]


def sha256_file(p: Path) -> str:
    return hashlib.sha256(p.read_bytes()).hexdigest()


def main() -> None:
    REV.mkdir(parents=True, exist_ok=True)
    OUT_GAME.mkdir(parents=True, exist_ok=True)
    OUT_COMP.mkdir(parents=True, exist_ok=True)
    (OUT_COMP / "frames").mkdir(parents=True, exist_ok=True)

    species_records = []
    animations = []
    showcase_frames: list[tuple[str, Image.Image, int]] = []

    # Cache registration for bay_tack so recolored coats reuse exact saddle/bit coordinates!
    bay_reg_cache: dict[str, list[dict]] = {}

    for sp_id, sp_name, build_type, ppm, len_m, h_m, acts in CATALOG:
        built_acts = []
        is_recolor = sp_id in ("horse_common_black_tack", "horse_common_grey_tack", "horse_common_chestnut_tack")

        for act in acts:
            fps, loop, hold_last = ACTION_META[act]
            key = f"{sp_id}_{act}"
            out_r = OUT_GAME / f"{key}-right.png"
            out_l = OUT_GAME / f"{key}-left.png"

            if is_recolor:
                if not (out_r.exists() and out_l.exists()):
                    continue
                strip_r = Image.open(out_r).convert("RGBA")
                shutil.copyfile(out_r, OUT_COMP / out_r.name)
                shutil.copyfile(out_l, OUT_COMP / out_l.name)
                reg = bay_reg_cache.get(act, [])
                for i in range(FRAMES):
                    fr = strip_r.crop((i * FRAME_W, 0, (i + 1) * FRAME_W, FRAME_H))
                    fr.save(OUT_COMP / "frames" / f"{key}-right-{i}.png")
                    if not reg:
                        s, b, t = detect_anchors(fr, act, i)
                        reg.append(dict(sourceRect=[i * FRAME_W, 0, FRAME_W, FRAME_H], scale=1.0, offset=[0, 0], airbornePixels=0, saddle=s, bit=b, saddleTiltDeg=t))
            else:
                src_file = SRC / f"{key}.png"
                if not src_file.exists():
                    print(f"[SKIP] missing {src_file.name}")
                    continue
                cells = slice_4x2(src_file)
                strip_r, strip_l, eff_scale, reg = register_horse(cells, act)
                strip_r.save(out_r, optimize=True)
                strip_l.save(out_l, optimize=True)
                shutil.copyfile(out_r, OUT_COMP / out_r.name)
                shutil.copyfile(out_l, OUT_COMP / out_l.name)
                for i in range(FRAMES):
                    strip_r.crop((i * FRAME_W, 0, (i + 1) * FRAME_W, FRAME_H)).save(OUT_COMP / "frames" / f"{key}-right-{i}.png")
                if sp_id == "horse_common_bay_tack":
                    bay_reg_cache[act] = reg

            if act == "idle":
                showcase_frames.append((sp_name, strip_r.crop((0, 0, FRAME_W, FRAME_H)), ppm))

            built_acts.append(act)
            animations.append(dict(
                id=key,
                beast=sp_id,
                build=build_type,
                action=act,
                frames=FRAMES,
                frameWidth=FRAME_W,
                frameHeight=FRAME_H,
                sourceRects=[[i * FRAME_W, 0, FRAME_W, FRAME_H] for i in range(FRAMES)],
                pivot=PIVOT,
                pixelsPerMetre=ppm,
                fps=fps,
                durationMs=1000.0 * FRAMES / fps,
                loop=loop,
                holdLast=hold_last,
                directions=dict(right=out_r.name, left=out_l.name),
                sha256=dict(right=sha256_file(out_r), left=sha256_file(out_l)),
                registration=reg,
            ))

        species_records.append(dict(
            id=sp_id,
            name=sp_name,
            build=build_type,
            pixelsPerMetre=ppm,
            lengthMetres=len_m,
            heightMetres=h_m,
            actions=built_acts,
            bones="bones_pile",
        ))
        print(f"[PACKAGED] {sp_id:28s}: {len(built_acts)} actions")

    # Package horse_emblem_sun.png (256x256 transparent RGBA overlay)
    emblems = []
    em_src = SRC / "horse_emblem_sun.png"
    if em_src.exists():
        em = unmatte_magenta(Image.open(em_src))
        bb = em.getchannel("A").getbbox()
        if bb:
            em = em.crop(bb)
        em.thumbnail((236, 236), Image.Resampling.LANCZOS)
        em_canv = Image.new("RGBA", (256, 256), (0, 0, 0, 0))
        em_canv.alpha_composite(em, ((256 - em.width) // 2, (256 - em.height) // 2))
        em_out = OUT_GAME / "horse_emblem_sun.png"
        em_canv.save(em_out, optimize=True)
        shutil.copyfile(em_out, OUT_COMP / em_out.name)
        emblems.append(dict(id="horse_emblem_sun", name="Знак бригады «Солнце Гирдельфора»", file=em_out.name, width=256, height=256, sha256=sha256_file(em_out)))
        print(f"[EMBLEM] horse_emblem_sun -> {em_out}")

    manifest = dict(
        schemaVersion=1,
        id="horse-strips-v1",
        name="THE END · Лошади, породы, осёл и конская броня",
        status="ready-for-author-review",
        mode="built-in image_gen (whole painted strips + per-frame saddle/bit anchors)",
        frameSize=[FRAME_W, FRAME_H],
        pivot=PIVOT,
        directions=["right", "left"],
        leftMethod="mirror each frame once, preserve time order",
        species=species_records,
        emblems=emblems,
        animations=animations,
    )
    payload = (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    (OUT_GAME / "manifest.json").write_bytes(payload)
    (OUT_COMP / "manifest.json").write_bytes(payload)

    # Grand 4x4 showcase of all 16 mounts/armor tiers on grass!
    cols, rows = 4, 4
    cw, ch = 420, 340
    board = make_grass_bg(cols * cw, rows * ch + 50)
    font = load_font(16)
    title_font = load_font(22)
    d = ImageDraw.Draw(board)
    d.text((20, 12), f"THE END · Все породы лошадей, масти, осёл и конская броня ({len(species_records)} видов · {len(animations)} анимаций)", font=title_font, fill=(255, 250, 235, 255))

    for idx, (label, fr, ppm) in enumerate(showcase_frames[:16]):
        r, c = divmod(idx, cols)
        # Scale proportionally to 72 px/m so Titan looks colossal and Donkey/Sunrunner look compact!
        s = 72.0 / ppm
        nw, nh = round(FRAME_W * s), round(FRAME_H * s)
        fr_s = fr.resize((nw, nh), Image.Resampling.LANCZOS)
        x = c * cw + (cw - nw) // 2
        y = 50 + r * ch + (ch - 32) - round(PIVOT[1] * s)
        board.alpha_composite(fr_s, (x, y))
        d.text((c * cw + 16, 50 + r * ch + ch - 28), label, font=font, fill=(255, 250, 235, 255))

    board.convert("RGB").save(REV / "all-horses-and-armor-showcase.jpg", quality=92)
    print(f"DONE! Total: {len(species_records)} mounts/armor sets, {len(animations)} animations -> {OUT_GAME}")


if __name__ == "__main__":
    main()
