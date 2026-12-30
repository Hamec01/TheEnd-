"""Build full heroic warhorse pack (horse-strips-v1) at true warhorse scale (PPM=84) + mounted warrior previews."""
from __future__ import annotations

import hashlib
import json
import shutil
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageOps

sys.path.insert(0, r"C:\theend\engine\art-reviews\telfaren-gemini")
from build_desert_fauna import FRAME_H, FRAME_W, FRAMES, PIVOT, slice_4x2

REPO = Path(r"C:\theend\engine")
ROOT = REPO / "art-reviews" / "horse-strips-gemini"
SRC = ROOT / "sources"
REV = ROOT / "review"
OUT_GAME = REPO / "assets" / "horse-strips-v1"
OUT_COMP = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\horse-strips-v1")

CHIBI_PATH = REPO / "art-reviews" / "telfaren-redrock-prototype" / "native" / "chibi" / "redrock-chibi-scale.png"
WOLF_PATH = REPO / "assets" / "chibi-wolves-v1" / "wolf_grey_idle-right.png"
GRASS_REF = REPO / "art-reviews" / "horse-retry-v2" / "scale-comparison.png"
WEAPONS_PATH = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\artalon_weapons.png")

# TRUE HEROIC WARHORSE SCALE: 84 px/m (so at 96 px/m in-game camera, a 512x384 warhorse renders ~1.14x larger -> ~350px tall warhorse vs 211px chibi!)
PPM = 84
TARGET_H_PX = 295.0
TARGET_W_PX = 365.0

ALL_ACTIONS = [
    ("idle",   6,  True,  False),
    ("walk",   8,  True,  False),
    ("trot",   10, True,  False),
    ("run",    12, True,  False),
    ("charge", 12, True,  False),
    ("stop",   10, False, False),
    ("jump",   10, False, False),
    ("rear",   10, False, False),
    ("attack", 12, False, False),
    ("hurt",   14, False, False),
    ("death",  8,  False, True),
    ("alert",  6,  True,  False),
    ("guard",  8,  True,  False),
    ("eat",    6,  True,  False),
    ("sleep",  4,  True,  False),
]


def sha256_file(p: Path) -> str:
    return hashlib.sha256(p.read_bytes()).hexdigest()


def load_font(size: int = 18):
    for p in (r"C:\Windows\Fonts\segoeui.ttf", r"C:\Windows\Fonts\arial.ttf"):
        if Path(p).exists():
            return ImageFont.truetype(p, size)
    return ImageFont.load_default()


def make_grass_bg(w: int, h: int) -> Image.Image:
    ref = Image.open(GRASS_REF).convert("RGBA")
    patch = ref.crop((0, 0, 200, 100))
    bg = Image.new("RGBA", (w, h))
    for y in range(0, h, patch.height):
        for x in range(0, w, patch.width):
            bg.paste(patch, (x, y))
    return bg


def detect_anchors(frame: Image.Image, action: str, frame_idx: int) -> tuple[list[int], list[int], float]:
    a = np.asarray(frame)[..., 3] > 64
    ys, xs = np.where(a)
    if len(xs) == 0:
        return [256, 200], [390, 150], 0.0
    x0, x1 = int(xs.min()), int(xs.max())
    y0, y1 = int(ys.min()), int(ys.max())
    bw, bh = max(1, x1 - x0), max(1, y1 - y0)

    if action == "rear" and frame_idx in (2, 3, 4, 5):
        sx = int(x0 + bw * 0.44)
        tilt = -22.0 if frame_idx in (3, 4) else -12.0
    elif action == "charge":
        sx = int(x0 + bw * 0.47)
        tilt = 14.0
    elif action == "run":
        sx = int(x0 + bw * 0.48)
        tilt = 9.0 if frame_idx in (2, 3, 4, 5) else 5.0
    elif action == "jump" and frame_idx in (2, 3, 4):
        sx = int(x0 + bw * 0.48)
        tilt = 12.0 if frame_idx == 2 else (4.0 if frame_idx == 3 else -6.0)
    elif action == "stop" and frame_idx in (2, 3, 4):
        sx = int(x0 + bw * 0.46)
        tilt = -12.0
    else:
        sx = int(x0 + bw * 0.48)
        tilt = 0.0

    col_tops = []
    for cx in range(max(x0, sx - 8), min(x1, sx + 9)):
        col_y = np.where(a[:, cx])[0]
        if len(col_y):
            col_tops.append(int(col_y.min()))
    sy = int(np.median(col_tops)) + 10 if col_tops else int(y0 + bh * 0.38)

    bx = int(x1 - bw * 0.06)
    by_col = np.where(a[:, max(x0, bx - 5):min(FRAME_W, bx + 6)])[0]
    by = int(np.percentile(by_col, 35)) if len(by_col) else int(y0 + bh * 0.28)
    return [sx, sy], [bx, by], tilt


def register_horse(cells: list[Image.Image], action: str) -> tuple[Image.Image, Image.Image, float, list[dict]]:
    bboxes = [c.getchannel("A").getbbox() for c in cells]
    valid_w = [bb[2] - bb[0] for bb in bboxes if bb is not None]
    valid_h = [bb[3] - bb[1] for bb in bboxes if bb is not None]
    med_w, med_h = float(np.median(valid_w)), float(np.median(valid_h))

    if action == "rear":
        scale = min((TARGET_W_PX * 1.05) / med_w, (PIVOT[1] - 12) / max(valid_h))
    elif action in ("sleep", "death"):
        scale = min((TARGET_W_PX * 0.98) / med_w, TARGET_H_PX / med_h)
    else:
        scale = min(TARGET_W_PX / med_w, TARGET_H_PX / med_h)

    max_allowed = min((FRAME_W - 16) / max(valid_w), (PIVOT[1] - 10) / max(valid_h))
    eff_scale = min(scale, max_allowed)

    strip_r = Image.new("RGBA", (FRAME_W * FRAMES, FRAME_H), (0, 0, 0, 0))
    strip_l = Image.new("RGBA", (FRAME_W * FRAMES, FRAME_H), (0, 0, 0, 0))
    reg = []

    for i, (cell, bb) in enumerate(zip(cells, bboxes)):
        crop = cell.crop(bb)
        nw, nh = max(1, round(crop.width * eff_scale)), max(1, round(crop.height * eff_scale))
        scaled = crop.resize((nw, nh), Image.Resampling.LANCZOS)
        air = 0
        if action in ("run", "charge") and i in (4, 5):
            air = 14
        elif action == "jump" and i in (2, 3, 4, 5):
            air = [0, 0, 26, 42, 36, 16, 0, 0][i]

        ox = max(8, min(FRAME_W - 8 - nw, round(PIVOT[0] - nw / 2.0)))
        oy = max(6, min(FRAME_H - 6 - nh, round(PIVOT[1] - nh - air)))

        fr_r = Image.new("RGBA", (FRAME_W, FRAME_H), (0, 0, 0, 0))
        fr_r.alpha_composite(scaled, (ox, oy))
        fr_l = ImageOps.mirror(fr_r)

        saddle, bit, tilt = detect_anchors(fr_r, action, i)
        strip_r.paste(fr_r, (i * FRAME_W, 0))
        strip_l.paste(fr_l, (i * FRAME_W, 0))
        reg.append(dict(
            sourceRect=[bb[0], bb[1], bb[2] - bb[0], bb[3] - bb[1]],
            scale=eff_scale,
            offset=[ox, oy],
            airbornePixels=air,
            saddle=saddle,
            bit=bit,
            saddleTiltDeg=tilt,
        ))
    return strip_r, strip_l, eff_scale, reg


def load_chibi_rider(ppm: int) -> Image.Image:
    im = Image.open(CHIBI_PATH).convert("RGBA")
    bb = im.getchannel("A").getbbox()
    im = im.crop(bb)
    target_h = round(2.2 * ppm)
    target_w = round(im.width * target_h / im.height)
    return im.resize((target_w, target_h), Image.Resampling.LANCZOS)


def load_spear(ppm: int) -> Image.Image | None:
    if not WEAPONS_PATH.exists():
        return None
    w_im = Image.open(WEAPONS_PATH).convert("RGBA")
    W, H = w_im.size
    # Col 2, Row 0 is the bronze-tipped war spear with red pennant!
    cell = w_im.crop((W // 2, 0, 3 * W // 4, H // 2))
    bb = cell.getchannel("A").getbbox()
    if not bb:
        return None
    sp = cell.crop(bb)
    target_h = round(2.5 * ppm)
    target_w = max(1, round(sp.width * target_h / sp.height))
    return sp.resize((target_w, target_h), Image.Resampling.LANCZOS)


def compose_rider_frame(
    horse_fr: Image.Image,
    chibi: Image.Image,
    reg_item: dict,
    spear: Image.Image | None = None,
    action: str = "idle",
    pad_top: int = 120,
) -> Image.Image:
    """Seat chibi DEEP in the saddle, layer horse's neck/mane in front, and arm rider with war spear & reins."""
    canvas = Image.new("RGBA", (horse_fr.width, horse_fr.height + pad_top), (0, 0, 0, 0))
    canvas.alpha_composite(horse_fr, (0, pad_top))

    sx, sy = reg_item["saddle"]
    bx, by = reg_item["bit"]
    sy_p, by_p = sy + pad_top, by + pad_top
    tilt = reg_item.get("saddleTiltDeg", 0.0)

    rider = chibi
    if abs(tilt) > 1.0:
        rider = chibi.rotate(-tilt * 0.65, resample=Image.Resampling.BICUBIC, expand=True)

    # Seat rider DEEP in the saddle dip (+34px overlap into saddle)
    rx = round(sx - rider.width / 2.0 + 2)
    ry = round(sy_p - rider.height + 34)
    canvas.alpha_composite(rider, (rx, ry))

    # Layer horse's front neck & mane OVER the right edge of the rider's torso so rider sits IN the horse!
    neck_x = sx + 26
    if neck_x < horse_fr.width:
        neck_overlay = horse_fr.crop((neck_x, 0, horse_fr.width, horse_fr.height))
        canvas.alpha_composite(neck_overlay, (neck_x, pad_top))

    # Leather rein from rider's left hand to horse's bit
    hand_x = rx + round(rider.width * 0.68)
    hand_y = ry + round(rider.height * 0.78)
    d = ImageDraw.Draw(canvas)
    d.line([(hand_x, hand_y), (bx, by_p)], fill=(48, 28, 16, 235), width=3)

    # War spear in rider's right hand (couched forward in charge/run, angled up in idle/walk/rear!)
    if spear is not None:
        angle = -78 if action == "charge" else (-55 if action in ("run", "jump") else -26)
        sp_rot = spear.rotate(angle, resample=Image.Resampling.BICUBIC, expand=True)
        px = rx + round(rider.width * 0.50) - sp_rot.width // 3
        py = ry + round(rider.height * 0.75) - sp_rot.height // 2
        canvas.alpha_composite(sp_rot, (px, py))

    return canvas


def main() -> None:
    REV.mkdir(parents=True, exist_ok=True)
    OUT_GAME.mkdir(parents=True, exist_ok=True)
    OUT_COMP.mkdir(parents=True, exist_ok=True)
    (OUT_COMP / "frames").mkdir(parents=True, exist_ok=True)

    grass_cell = make_grass_bg(FRAME_W, FRAME_H)
    chibi_horse = load_chibi_rider(PPM)
    spear_horse = load_spear(PPM)

    animations = []
    built_strips: dict[str, tuple[Image.Image, list[dict]]] = {}
    species_actions: dict[str, list[str]] = {"horse_common_bay": [], "horse_common_bay_tack": []}

    for variant in ("horse_common_bay", "horse_common_bay_tack"):
        for action, fps, loop, hold_last in ALL_ACTIONS:
            key = f"{variant}_{action}"
            src_file = SRC / f"{key}.png"
            if not src_file.exists():
                continue
            cells = slice_4x2(src_file)
            strip_r, strip_l, eff_scale, reg = register_horse(cells, action)
            out_r = OUT_GAME / f"{key}-right.png"
            out_l = OUT_GAME / f"{key}-left.png"
            strip_r.save(out_r, optimize=True)
            strip_l.save(out_l, optimize=True)
            shutil.copyfile(out_r, OUT_COMP / out_r.name)
            shutil.copyfile(out_l, OUT_COMP / out_l.name)

            frames_r = [strip_r.crop((i * FRAME_W, 0, (i + 1) * FRAME_W, FRAME_H)) for i in range(FRAMES)]
            frames_l = [strip_l.crop((i * FRAME_W, 0, (i + 1) * FRAME_W, FRAME_H)) for i in range(FRAMES)]
            for i, fr in enumerate(frames_r):
                fr.save(OUT_COMP / "frames" / f"{key}-right-{i}.png")

            # Contact sheet on dark background
            dark = Image.new("RGBA", (FRAME_W * 4, FRAME_H * 2), (24, 24, 28, 255))
            dr = ImageDraw.Draw(dark)
            for i, fr in enumerate(frames_r):
                r, c = divmod(i, 4)
                dark.alpha_composite(fr, (c * FRAME_W, r * FRAME_H))
                sx, sy = reg[i]["saddle"]
                dr.ellipse((c * FRAME_W + sx - 4, r * FRAME_H + sy - 4, c * FRAME_W + sx + 4, r * FRAME_H + sy + 4), outline=(255, 210, 60, 255), width=2)
                dr.text((c * FRAME_W + 12, r * FRAME_H + 10), f"{i+1}", fill=(220, 220, 220, 255))
            dark.convert("RGB").save(REV / f"{key}-right-frames.jpg", quality=90)

            dur_ms = round(1000 / fps)
            for side, flist in [("right", frames_r), ("left", frames_l)]:
                comp = []
                for fr in flist:
                    c = grass_cell.copy()
                    c.alpha_composite(fr)
                    comp.append(c)
                comp[0].save(REV / f"{key}-{side}.webp", save_all=True, append_images=comp[1:], duration=dur_ms, loop=0, quality=88)

            # Live mounted-warrior WebP for combat/riding actions
            if variant == "horse_common_bay_tack" and action in ("idle", "walk", "trot", "run", "charge", "stop", "jump", "rear", "hurt"):
                ride_bg = make_grass_bg(FRAME_W, FRAME_H + 120)
                ride_comp = []
                for i, fr in enumerate(frames_r):
                    c = ride_bg.copy()
                    c.alpha_composite(compose_rider_frame(fr, chibi_horse, reg[i], spear_horse, action=action, pad_top=120))
                    ride_comp.append(c)
                ride_comp[0].save(REV / f"ride_{action}-right.webp", save_all=True, append_images=ride_comp[1:], duration=dur_ms, loop=0, quality=88)

            built_strips[key] = (strip_r, reg)
            species_actions[variant].append(action)
            animations.append(dict(
                id=key,
                beast=variant,
                color="bay",
                action=action,
                frames=FRAMES,
                frameWidth=FRAME_W,
                frameHeight=FRAME_H,
                sourceRects=[[i * FRAME_W, 0, FRAME_W, FRAME_H] for i in range(FRAMES)],
                pivot=PIVOT,
                pixelsPerMetre=PPM,
                fps=fps,
                durationMs=1000.0 * FRAMES / fps,
                loop=loop,
                holdLast=hold_last,
                directions=dict(right=out_r.name, left=out_l.name),
                sha256=dict(right=sha256_file(out_r), left=sha256_file(out_l)),
                registration=reg,
            ))
            print(f"[BUILT] {key:30s} scale={eff_scale:.3f}")

    manifest = dict(
        schemaVersion=1,
        id="horse-strips-v1",
        name="THE END · Боевой гнедой конь (15 движений + верховой бой)",
        status="probe-v2-warhorse-scale",
        mode="built-in image_gen (whole painted strips + per-frame saddle/bit anchors)",
        frameSize=[FRAME_W, FRAME_H],
        pivot=PIVOT,
        directions=["right", "left"],
        leftMethod="mirror each frame once, preserve time order",
        species=[
            dict(id="horse_common_bay", name="Гнедой конь (без сбруи)", pixelsPerMetre=PPM, lengthMetres=2.7, heightMetres=1.9, actions=species_actions["horse_common_bay"], bones="bones_pile"),
            dict(id="horse_common_bay_tack", name="Гнедой боевой конь (сбруя)", pixelsPerMetre=PPM, lengthMetres=2.7, heightMetres=1.9, actions=species_actions["horse_common_bay_tack"], bones="bones_pile"),
        ],
        animations=animations,
    )
    payload = (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    (OUT_GAME / "manifest.json").write_bytes(payload)
    (OUT_COMP / "manifest.json").write_bytes(payload)

    # Heroic warhorse scale comparison at 96 px/m on grass!
    scene = make_grass_bg(1720, 620)
    ground_y = 545
    font = load_font(18)
    d = ImageDraw.Draw(scene)
    d.text((24, 16), "THE END · Боевой гнедой конь (PPM=84 -> 96 px/m): чиби 2,2 м | волк | наездник (idle) | натиск с копьём (charge) | дыбы (rear)", font=font, fill=(255, 250, 235, 255))

    chibi_96 = load_chibi_rider(96)
    scene.alpha_composite(chibi_96, (40, ground_y - chibi_96.height))
    d.text((65, ground_y + 14), "Чиби (2,2 м)", font=font, fill=(255, 250, 235, 255))

    if WOLF_PATH.exists():
        wolf = Image.open(WOLF_PATH).convert("RGBA").crop((0, 0, 512, 384)).resize((256, 192), Image.Resampling.LANCZOS)
        scene.alpha_composite(wolf, (180, ground_y - round(336 * 0.5)))
        d.text((260, ground_y + 14), "Волк", font=font, fill=(255, 250, 235, 255))

    s96 = 96.0 / PPM
    fw96, fh96, py96 = round(FRAME_W * s96), round(FRAME_H * s96), round(PIVOT[1] * s96)
    pad96 = round(120 * s96)

    slots = [
        ("horse_common_bay_tack_idle",   0, 355,  "Наездник (idle)"),
        ("horse_common_bay_tack_charge", 4, 805,  "Конный натиск (charge)"),
        ("horse_common_bay_tack_rear",   4, 1255, "Боевые дыбы (rear)"),
    ]
    for key, fidx, x_pos, caption in slots:
        if key in built_strips:
            st, rg = built_strips[key]
            act = key.rsplit("_", 1)[-1]
            comp = compose_rider_frame(st.crop((fidx * FRAME_W, 0, (fidx + 1) * FRAME_W, FRAME_H)), chibi_horse, rg[fidx], spear_horse, action=act, pad_top=120)
            comp_s = comp.resize((fw96, fh96 + pad96), Image.Resampling.LANCZOS)
            scene.alpha_composite(comp_s, (x_pos, ground_y - py96 - pad96))
            d.text((x_pos + fw96 // 2 - 80, ground_y + 14), caption, font=font, fill=(255, 250, 235, 255))

    scene.convert("RGB").save(REV / "horse-warhorse-combat-scale.jpg", quality=92)
    print(f"Saved {REV / 'horse-warhorse-combat-scale.jpg'}")


if __name__ == "__main__":
    main()
