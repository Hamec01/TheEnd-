"""Build, unmatte, register, mirror, verify, and preview Telfaren desert fauna (6 species).

Outputs:
  - Game strips + manifest: C:/theend/engine/assets/chibi-desert-beasts-v1/
  - Remains + manifest:     C:/theend/engine/assets/remains-v1/ (preserving existing entries)
  - Review sheets & WebPs:  C:/theend/engine/art-reviews/telfaren-gemini/<species>/review/
"""
from __future__ import annotations

import hashlib
import json
import shutil
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageOps
from scipy import ndimage as ndi

REPO = Path(r"C:\theend\engine")
GEMINI_ROOT = REPO / "art-reviews" / "telfaren-gemini"
CODEX_VIPER_DELIVERY = REPO / "art-reviews" / "telfaren-codex" / "stage2-wind-fauna" / "delivery"
GAME_BEASTS = REPO / "assets" / "chibi-desert-beasts-v1"
GAME_REMAINS = REPO / "assets" / "remains-v1"
SAND_TILE = Path(r"C:\theend\scratch\ledges\material-desert_sand.png")
CHIBI_REF = REPO / "art-reviews" / "telfaren-codex" / "stage2-wind-fauna" / "review" / "viper-chibi-scale.jpg"

FRAME_W, FRAME_H = 512, 384
PIVOT = [256, 336]
FRAMES = 8

ACTION_SPECS = {
    "idle":   dict(fps=6,  loop=True,  holdLast=False),
    "walk":   dict(fps=8,  loop=True,  holdLast=False),
    "run":    dict(fps=12, loop=True,  holdLast=False),
    "death":  dict(fps=10, loop=False, holdLast=True),
    "hurt":   dict(fps=16, loop=False, holdLast=False),
    "sleep":  dict(fps=4,  loop=True,  holdLast=False),
    "eat":    dict(fps=6,  loop=True,  holdLast=False),
    "alert":  dict(fps=6,  loop=True,  holdLast=False),
    "guard":  dict(fps=8,  loop=True,  holdLast=False),
    "attack": dict(fps=12, loop=False, holdLast=False, strikeFrames=[3, 4, 5]),
    "burrow": dict(fps=10, loop=False, holdLast=True),
}

SPECIES_SPECS = {
    "viper_sand": dict(
        id="viper_sand",
        name="Песчаная гадюка",
        color="sand",
        pixelsPerMetre=384,
        lengthMetres=1.1,
        heightMetres=0.25,
        rearedHeightMetres=0.6,
        actions=["idle", "walk", "run", "death", "hurt", "sleep", "eat", "alert", "guard", "attack", "burrow"],
        bones="bones_viper",
    ),
    "cobra_black": dict(
        id="cobra_black",
        name="Чёрная кобра",
        color="black",
        pixelsPerMetre=256,
        lengthMetres=1.6,
        heightMetres=0.3,
        rearedHeightMetres=1.0,
        actions=["idle", "walk", "run", "death", "hurt", "sleep", "eat", "alert", "guard", "attack"],
        bones="bones_cobra",
    ),
    "scorpion_amber": dict(
        id="scorpion_amber",
        name="Янтарный скорпион",
        color="amber",
        pixelsPerMetre=384,
        lengthMetres=0.8,
        heightMetres=0.4,
        actions=["idle", "walk", "run", "death", "hurt", "sleep", "eat", "alert", "guard", "attack", "burrow"],
        bones="shell_scorpion_amber",
    ),
    "scorpion_black": dict(
        id="scorpion_black",
        name="Чёрный скорпион",
        color="black",
        pixelsPerMetre=192,
        lengthMetres=1.8,
        heightMetres=0.9,
        actions=["idle", "walk", "run", "death", "hurt", "sleep", "eat", "alert", "guard", "attack", "burrow"],
        bones="shell_scorpion_black",
    ),
    "lizard_sand": dict(
        id="lizard_sand",
        name="Пустынная ящерица",
        color="sand",
        pixelsPerMetre=384,
        lengthMetres=0.7,
        heightMetres=0.2,
        actions=["idle", "walk", "run", "death", "hurt", "sleep", "eat", "alert", "guard", "attack"],
        bones="bones_lizard",
    ),
    "monitor_grey": dict(
        id="monitor_grey",
        name="Пустынный варан",
        color="grey",
        pixelsPerMetre=192,
        lengthMetres=2.0,
        heightMetres=0.6,
        actions=["idle", "walk", "run", "death", "hurt", "sleep", "eat", "alert", "guard", "attack"],
        bones="bones_monitor",
    ),
}


def sha256_file(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def unmatte_magenta(im: Image.Image) -> Image.Image:
    """Remove exterior and interior #FF00FF magenta, despill pink rims, clean AA edge."""
    if im.mode == "RGBA":
        arr = np.asarray(im)
        if (arr[..., 3] == 0).sum() > arr.shape[0] * arr.shape[1] * 0.25:
            return im
    rgb = np.asarray(im.convert("RGB"), dtype="float32")
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    mag_score = np.minimum(r, b) - g

    is_mag = (mag_score > 46.0) & (r > 120.0) & (b > 120.0)
    bg = is_mag.copy()
    fg = ~bg
    # Remove 2px pink fringe next to magenta
    fringe = fg & ndi.binary_dilation(bg, iterations=2) & (mag_score > 14.0)
    fg = fg & ~fringe
    bg = ~fg

    # Drop tiny isolated border dust specks (< 25 px)
    lbls, _ = ndi.label(fg)
    cnts = np.bincount(lbls.ravel())
    fg = fg & (cnts[lbls] >= 25)
    bg = ~fg

    dist = ndi.distance_transform_edt(fg)
    alpha = np.clip(dist / 1.5, 0.0, 1.0)
    alpha[bg] = 0.0

    clean = rgb.copy()
    rim = fg & (dist <= 4.5)
    if rim.any():
        spill = np.maximum(0.0, np.minimum(clean[..., 0], clean[..., 2]) - clean[..., 1])
        ms = rim & (spill > 5.0)
        clean[ms, 0] = np.minimum(clean[ms, 0], clean[ms, 1] + 5.0)
        clean[ms, 2] = np.minimum(clean[ms, 2], clean[ms, 1] + 5.0)
        # Extra warm-sand despill for golden sand rims (e.g. burrow)
        warm_pink = rim & (clean[..., 0] > 170.0) & (clean[..., 2] > clean[..., 1] * 0.65)
        if warm_pink.any():
            clean[warm_pink, 2] = np.minimum(clean[warm_pink, 2], clean[warm_pink, 1] * 0.56)

    alpha_u8 = (alpha * 255.0).round().clip(0, 255).astype("uint8")
    alpha_u8[alpha_u8 < 16] = 0
    clear = alpha_u8 == 0
    if clear.any() and (~clear).any():
        iy, ix = ndi.distance_transform_edt(alpha_u8 < 128, return_distances=False, return_indices=True)
        clean[clear] = clean[iy[clear], ix[clear]]
    return Image.fromarray(np.dstack((clean.clip(0, 255).round().astype("uint8"), alpha_u8)), mode="RGBA")


def slice_4x2(src_path: Path) -> list[Image.Image]:
    """Slice a 4x2 source sheet into 8 unmatted RGBA frames."""
    full = Image.open(src_path)
    W, H = full.size
    cw, ch = W / 4.0, H / 2.0
    cells = []
    for row in range(2):
        for col in range(4):
            # Trim 2px inward margin to avoid bleeding across cell boundaries
            x0 = max(0, round(col * cw) + 2)
            y0 = max(0, round(row * ch) + 2)
            x1 = min(W, round((col + 1) * cw) - 2)
            y1 = min(H, round((row + 1) * ch) - 2)
            cells.append(unmatte_magenta(full.crop((x0, y0, x1, y1))))
    return cells


def register_strip(
    cells: list[Image.Image],
    target_w_px: float,
    target_h_px: float | None = None,
    pivot_y: int = 336,
    allow_empty_last: bool = False,
) -> tuple[Image.Image, Image.Image, float, list[dict]]:
    """Place 8 frames into 4096x384 RIGHT and mirrored LEFT strips with one fixed scale per action."""
    bboxes = [c.getchannel("A").getbbox() for c in cells]
    valid_w = [bb[2] - bb[0] for bb in bboxes if bb is not None]
    valid_h = [bb[3] - bb[1] for bb in bboxes if bb is not None]
    if not valid_w:
        raise RuntimeError("All 8 frames are empty after unmatting!")

    med_w = float(np.median(valid_w))
    med_h = float(np.median(valid_h))
    if target_h_px is not None:
        scale = min(target_w_px / med_w, target_h_px / med_h)
    else:
        scale = target_w_px / med_w

    # Safety clamp so the largest frame always fits inside 512x384 with >= 8px margins
    max_w = max(valid_w)
    max_h = max(valid_h)
    max_allowed = min((FRAME_W - 16) / max_w, (pivot_y - 12) / max_h)
    eff_scale = min(scale, max_allowed)

    strip_r = Image.new("RGBA", (FRAME_W * FRAMES, FRAME_H), (0, 0, 0, 0))
    strip_l = Image.new("RGBA", (FRAME_W * FRAMES, FRAME_H), (0, 0, 0, 0))
    reg = []

    for i, (cell, bb) in enumerate(zip(cells, bboxes)):
        if bb is None:
            if not allow_empty_last:
                raise RuntimeError(f"Frame {i} is unexpectedly empty")
            reg.append(dict(sourceRect=[0, 0, 0, 0], scale=eff_scale, offset=[PIVOT[0], pivot_y], airbornePixels=0))
            continue
        crop = cell.crop(bb)
        nw = max(1, round(crop.width * eff_scale))
        nh = max(1, round(crop.height * eff_scale))
        scaled = crop.resize((nw, nh), Image.Resampling.LANCZOS)

        ox = round(PIVOT[0] - nw / 2.0)
        oy = round(pivot_y - nh)
        ox = max(8, min(FRAME_W - 8 - nw, ox))
        oy = max(8, min(FRAME_H - 8 - nh, oy))

        frame_r = Image.new("RGBA", (FRAME_W, FRAME_H), (0, 0, 0, 0))
        frame_r.alpha_composite(scaled, (ox, oy))
        frame_l = ImageOps.mirror(frame_r)

        strip_r.paste(frame_r, (i * FRAME_W, 0))
        strip_l.paste(frame_l, (i * FRAME_W, 0))
        reg.append(dict(
            sourceRect=[bb[0], bb[1], bb[2] - bb[0], bb[3] - bb[1]],
            scale=eff_scale,
            offset=[ox, oy],
            airbornePixels=0,
        ))
    return strip_r, strip_l, eff_scale, reg


def make_sand_bg(w: int, h: int) -> Image.Image:
    tile = Image.open(SAND_TILE).convert("RGBA").resize((256, 256), Image.Resampling.LANCZOS)
    bg = Image.new("RGBA", (w, h))
    for y in range(0, h, 256):
        for x in range(0, w, 256):
            bg.paste(tile, (x, y))
    return bg


def save_review_artifacts(
    species: str,
    action: str,
    strip_r: Image.Image,
    strip_l: Image.Image,
    fps: int,
    review_dir: Path,
) -> dict:
    review_dir.mkdir(parents=True, exist_ok=True)
    frames_r = [strip_r.crop((i * FRAME_W, 0, (i + 1) * FRAME_W, FRAME_H)) for i in range(FRAMES)]
    frames_l = [strip_l.crop((i * FRAME_W, 0, (i + 1) * FRAME_W, FRAME_H)) for i in range(FRAMES)]

    # 1. Contact sheet 4x2 on dark background
    dark_sheet = Image.new("RGBA", (FRAME_W * 4, FRAME_H * 2), (24, 24, 28, 255))
    draw = ImageDraw.Draw(dark_sheet)
    for i, fr in enumerate(frames_r):
        r, c = divmod(i, 4)
        dark_sheet.alpha_composite(fr, (c * FRAME_W, r * FRAME_H))
        draw.text((c * FRAME_W + 12, r * FRAME_H + 10), f"{i+1}", fill=(220, 220, 220, 255))
    dark_sheet.convert("RGB").save(review_dir / f"{species}_{action}-right-frames.jpg", quality=90)

    # 2. Animated WebP on sand tile (RIGHT and LEFT)
    sand_cell = make_sand_bg(FRAME_W, FRAME_H)
    dur_ms = round(1000 / fps)
    for side, flist in [("right", frames_r), ("left", frames_l)]:
        comp = []
        for fr in flist:
            c = sand_cell.copy()
            c.alpha_composite(fr)
            comp.append(c.convert("RGBA"))
        comp[0].save(
            review_dir / f"{species}_{action}-{side}.webp",
            save_all=True,
            append_images=comp[1:],
            duration=dur_ms,
            loop=0,
            quality=85,
        )

    # 3. Verify margins, mirror equality, and motion delta
    arrs_r = [np.asarray(f) for f in frames_r]
    arrs_l = [np.asarray(f) for f in frames_l]
    edges_clean = all(
        not a[0, :, 3].any() and not a[-1, :, 3].any() and not a[:, 0, 3].any() and not a[:, -1, 3].any()
        for a in arrs_r
    )
    mirror_exact = all(
        np.array_equal(np.asarray(ImageOps.mirror(frames_r[i])), arrs_l[i])
        for i in range(FRAMES)
    )
    motion_deltas = [
        round(float(np.abs(arrs_r[i].astype("float32") - arrs_r[(i + 1) % FRAMES].astype("float32")).mean()), 3)
        for i in range(FRAMES)
    ]
    return dict(
        edgesClean=edges_clean,
        mirrorExact=mirror_exact,
        motionMeanDelta=round(float(np.mean(motion_deltas)), 3),
        motionDeltas=motion_deltas,
    )


def package_remains(src_path: Path, remains_id: str, ppm: int) -> Path:
    """Unmatte and center remains into 320x192 with pivot [160, 152] and soft ground shadow."""
    im = unmatte_magenta(Image.open(src_path))
    bb = im.getchannel("A").getbbox()
    assert bb is not None, remains_id
    crop = im.crop(bb)
    scale = min(280 / crop.width, 140 / crop.height)
    nw, nh = max(1, round(crop.width * scale)), max(1, round(crop.height * scale))
    scaled = crop.resize((nw, nh), Image.Resampling.LANCZOS)

    canvas = Image.new("RGBA", (320, 192), (0, 0, 0, 0))
    # Soft dark-brown ground shadow under remains
    shadow = Image.new("RGBA", (320, 192), (0, 0, 0, 0))
    sd = ImageDraw.Draw(shadow)
    sx0 = max(16, 160 - nw // 2 - 6)
    sx1 = min(304, 160 + nw // 2 + 6)
    sy0 = max(100, 152 - nh // 5)
    sy1 = min(176, 152 + 16)
    sd.ellipse((sx0, sy0, sx1, sy1), fill=(26, 18, 12, 95))
    sh_arr = np.asarray(shadow, dtype="float32")
    sh_arr[..., 3] = ndi.gaussian_filter(sh_arr[..., 3], sigma=5.0)
    canvas.alpha_composite(Image.fromarray(sh_arr.clip(0, 255).astype("uint8"), mode="RGBA"))

    ox = 160 - nw // 2
    oy = min(158 - nh, 160 - nh)
    canvas.alpha_composite(scaled, (ox, max(12, oy)))

    out_path = GAME_REMAINS / f"{remains_id}.png"
    canvas.save(out_path, optimize=True)

    # Update remains-v1/manifest.json preserving all existing entries
    mpath = GAME_REMAINS / "manifest.json"
    m = json.loads(mpath.read_text("utf-8"))
    entry = dict(
        id=remains_id,
        file=f"{remains_id}.png",
        pixelsPerMetre=ppm,
        pivot=[160, 152],
        frameSize=[320, 192],
        sha256=sha256_file(out_path),
    )
    existing = [a for a in m["assets"] if a["id"] != remains_id]
    existing.append(entry)
    m["assets"] = existing
    mpath.write_text(json.dumps(m, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    return out_path


def build_species(species: str) -> None:
    spec = SPECIES_SPECS[species]
    sp_dir = GEMINI_ROOT / species
    src_dir = sp_dir / "sources"
    rev_dir = sp_dir / "review"
    GAME_BEASTS.mkdir(parents=True, exist_ok=True)
    sp_dir.mkdir(parents=True, exist_ok=True)
    src_dir.mkdir(parents=True, exist_ok=True)
    rev_dir.mkdir(parents=True, exist_ok=True)

    # Load or init game manifest
    mpath = GAME_BEASTS / "manifest.json"
    if mpath.exists():
        manifest = json.loads(mpath.read_text("utf-8"))
    else:
        manifest = dict(
            schemaVersion=1,
            id="chibi-desert-beasts-v1",
            name="THE END · Живность пустыни Тел’фарена",
            status="artist-review-gemini",
            mode="built-in image_gen",
            frameSize=[FRAME_W, FRAME_H],
            pivot=PIVOT,
            directions=["right", "left"],
            leftMethod="mirror each frame once, preserve time order",
            species=[],
            calibration={},
            animations=[],
            reviewedSpecies=[],
        )

    target_len_px = spec["lengthMetres"] * spec["pixelsPerMetre"]
    fixed_scale = None
    validation = dict(species=species, actions={}, remains=None)

    # Keep or update species entry
    manifest["species"] = [s for s in manifest["species"] if s["id"] != species]
    manifest["species"].append(dict(
        id=species,
        name=spec["name"],
        pixelsPerMetre=spec["pixelsPerMetre"],
        lengthMetres=spec["lengthMetres"],
        heightMetres=spec["heightMetres"],
        actions=spec["actions"],
        bones=spec["bones"],
    ))

    # Remove old animations for this species so we rebuild cleanly
    manifest["animations"] = [a for a in manifest["animations"] if a["beast"] != species]

    for action in spec["actions"]:
        aspec = ACTION_SPECS[action]
        src_candidates = [
            src_dir / f"{species}_{action}.png",
            src_dir / f"{species}_{action}.jpg",
        ]
        src_file = next((p for p in src_candidates if p.exists()), None)

        # Special case: viper_sand_idle reuses Codex's clean probe directly if no override in src_dir
        if species == "viper_sand" and action == "idle" and src_file is None:
            codex_r = CODEX_VIPER_DELIVERY / "viper_sand_idle-right.png"
            codex_l = CODEX_VIPER_DELIVERY / "viper_sand_idle-left.png"
            if codex_r.exists() and codex_l.exists():
                out_r = GAME_BEASTS / f"{species}_{action}-right.png"
                out_l = GAME_BEASTS / f"{species}_{action}-left.png"
                shutil.copyfile(codex_r, out_r)
                shutil.copyfile(codex_l, out_l)
                strip_r = Image.open(out_r).convert("RGBA")
                strip_l = Image.open(out_l).convert("RGBA")
                reg = [dict(sourceRect=[i * FRAME_W, 0, FRAME_W, FRAME_H], scale=1.0, offset=[0, 0], airbornePixels=0) for i in range(FRAMES)]
                val = save_review_artifacts(species, action, strip_r, strip_l, aspec["fps"], rev_dir)
                validation["actions"][action] = val
                anim = dict(
                    id=f"{species}_{action}",
                    beast=species,
                    color=spec["color"],
                    action=action,
                    frames=FRAMES,
                    frameWidth=FRAME_W,
                    frameHeight=FRAME_H,
                    sourceRects=[[i * FRAME_W, 0, FRAME_W, FRAME_H] for i in range(FRAMES)],
                    pivot=PIVOT,
                    pixelsPerMetre=spec["pixelsPerMetre"],
                    fps=aspec["fps"],
                    durationMs=1000.0 * FRAMES / aspec["fps"],
                    loop=aspec["loop"],
                    holdLast=aspec["holdLast"],
                    directions=dict(right=out_r.name, left=out_l.name),
                    sha256=dict(right=sha256_file(out_r), left=sha256_file(out_l)),
                    registration=reg,
                )
                manifest["animations"].append(anim)
                print(f"[REUSED CODEX] {species}_{action}: motion={val['motionMeanDelta']} edges={val['edgesClean']} mirror={val['mirrorExact']}")
                continue

        if src_file is None:
            print(f"[PENDING] {species}_{action} (missing source in {src_dir})")
            continue

        cells = slice_4x2(src_file)
        # Match target bounding width to real-world species length so every action keeps identical scale
        if action == "sleep":
            tw, th = target_len_px * 0.80, None
        elif action == "guard":
            tw, th = target_len_px * 0.92, None
        elif action == "alert":
            tw, th = target_len_px * 0.92, None
        elif action == "attack":
            tw, th = target_len_px * 1.05, None
        else:
            tw, th = target_len_px, None
        strip_r, strip_l, eff_scale, reg = register_strip(
            cells,
            target_w_px=tw,
            target_h_px=th,
            allow_empty_last=(action == "burrow"),
        )
        if action == "idle" or species not in manifest["calibration"]:
            manifest["calibration"][species] = dict(
                fixedScale=eff_scale,
                targetMetres=[spec["lengthMetres"], spec["heightMetres"]],
                pixelsPerMetre=spec["pixelsPerMetre"],
                method="fixed camera scale anchored at pivot [256, 336]",
            )

        out_r = GAME_BEASTS / f"{species}_{action}-right.png"
        out_l = GAME_BEASTS / f"{species}_{action}-left.png"
        strip_r.save(out_r, optimize=True)
        strip_l.save(out_l, optimize=True)

        val = save_review_artifacts(species, action, strip_r, strip_l, aspec["fps"], rev_dir)
        if action == "attack":
            val["animationXray"] = "XRAY_UNSUPPORTED (full-frame painted strip without anatomical rig)"
        validation["actions"][action] = val

        anim = dict(
            id=f"{species}_{action}",
            beast=species,
            color=spec["color"],
            action=action,
            frames=FRAMES,
            frameWidth=FRAME_W,
            frameHeight=FRAME_H,
            sourceRects=[[i * FRAME_W, 0, FRAME_W, FRAME_H] for i in range(FRAMES)],
            pivot=PIVOT,
            pixelsPerMetre=spec["pixelsPerMetre"],
            fps=aspec["fps"],
            durationMs=1000.0 * FRAMES / aspec["fps"],
            loop=aspec["loop"],
            holdLast=aspec["holdLast"],
            directions=dict(right=out_r.name, left=out_l.name),
            sha256=dict(right=sha256_file(out_r), left=sha256_file(out_l)),
            registration=reg,
        )
        if "strikeFrames" in aspec:
            anim["strikeFrames"] = aspec["strikeFrames"]
        manifest["animations"].append(anim)
        print(f"[BUILT] {species}_{action}: scale={eff_scale:.3f} motion={val['motionMeanDelta']} edges={val['edgesClean']} mirror={val['mirrorExact']}")

    # Remains
    bones_id = spec["bones"]
    bones_src = next((p for p in [src_dir / f"{bones_id}.png", src_dir / f"{bones_id}.jpg"] if p.exists()), None)
    if bones_src is not None:
        out_bones = package_remains(bones_src, bones_id, spec["pixelsPerMetre"])
        validation["remains"] = dict(id=bones_id, file=str(out_bones), sha256=sha256_file(out_bones))
        print(f"[REMAINS] {bones_id} -> {out_bones}")

    mpath.write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    (sp_dir / "validation.json").write_text(json.dumps(validation, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

    # Side-by-side scale comparison on desert sand next to 2.2m chibi at 96 px/m
    hero_path = REPO / "art-reviews" / "telfaren-redrock-prototype" / "native" / "chibi" / "redrock-chibi-scale.png"
    if hero_path.exists():
        hero = Image.open(hero_path).convert("RGBA")
        hb = hero.getchannel("A").getbbox()
        hero = hero.crop(hb)
        hero = hero.resize((round(hero.width * 211 / hero.height), 211), Image.Resampling.LANCZOS)
        scene = make_sand_bg(1280, 560)
        ground_y = 430
        scene.alpha_composite(hero, (120, ground_y - hero.height))
        ppm = spec["pixelsPerMetre"]
        scale_96 = 96.0 / ppm
        fw_96 = round(FRAME_W * scale_96)
        fh_96 = round(FRAME_H * scale_96)
        py_96 = round(PIVOT[1] * scale_96)
        show_actions = [a for a in ("idle", "walk", "run", "guard", "attack", "alert", "hurt", "death") if a in validation["actions"]]
        x_cur = 310
        d = ImageDraw.Draw(scene)
        d.text((24, 18), f"Tel'faren: human 2.2 m vs {species} ({spec['lengthMetres']} m @ {ppm} px/m -> 96 px/m)", fill=(35, 22, 12, 255))
        for act in show_actions:
            strip = Image.open(GAME_BEASTS / f"{species}_{act}-right.png").convert("RGBA")
            fidx = 3 if act == "attack" else (2 if act == "walk" else 0)
            fr = strip.crop((fidx * FRAME_W, 0, (fidx + 1) * FRAME_W, FRAME_H))
            fr_s = fr.resize((fw_96, fh_96), Image.Resampling.LANCZOS)
            scene.alpha_composite(fr_s, (x_cur, ground_y - py_96))
            d.text((x_cur + fw_96 // 2 - 20, ground_y + 12), act, fill=(35, 22, 12, 255))
            x_cur += max(fw_96 + 10, 125)
            if x_cur + fw_96 > 1260:
                break
        scene.convert("RGB").save(rev_dir / f"{species}-chibi-scale.jpg", quality=92)
        print(f"Saved scale sheet: {rev_dir / f'{species}-chibi-scale.jpg'}")

    print(f"Updated {mpath} ({len(manifest['animations'])} total animations)")


if __name__ == "__main__":
    targets = sys.argv[1:] or ["viper_sand"]
    for sp in targets:
        build_species(sp)
