"""Regenerate the 4 over-rotated helmets (nasal, spangen, round_cheeks, dragon) at a gentle ~15-deg 3/4 turn
(matching helm_thorn / helm_bull's true between-the-eyes nasal placement!), and seat ALL 6 cleanly onto
the exact chibi head.png mask with ZERO eye overlap, ZERO mouth overlap, and full right-cheek coverage!"""
from __future__ import annotations

import hashlib
import json
import shutil
import subprocess
import sys
from concurrent.futures import ThreadPoolExecutor, as_completed
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage as ndi

sys.path.insert(0, r"C:\theend\engine\art-reviews\telfaren-gemini")
sys.path.insert(0, r"C:\theend\engine\art-reviews\smith-v1-redo")
import gen_image_api as api  # noqa: E402
import redo_weapons_armor as rwa  # noqa: E402
import redo_6_helmets as r6  # noqa: E402

WORK = Path(r"C:\theend\engine\art-reviews\smith-v1-redo")
SRC = WORK / "sources_helms6"
REV = WORK / "review"
PACK = Path(r"C:\theend\engine\assets\smith-v1")
COMP = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\smith-v1")

# Use our newly generated helm_thorn (from sources_helms6) as the EXACT gentle ~15-deg turn angle reference!
# Its nasal bar sits cleanly BETWEEN both eyes (left opening ~55%, right opening ~45%), NOT pushed to the far right edge!
REF_ANGLE = SRC / "helm_thorn.png"
REF_STEEL = PACK / "helm_bascinet.png"

ANGLE_PROMPT = (
    "2D painted adult dark-fantasy RPG helmet sprite matching the crisp dark ink outline and neutral-grey forged steel (~150/255 luma) with warm-gold trim of Reference 2, "
    "AND matching the EXACT NEAR-FRONTAL GENTLE 15-DEGREE RIGHT TURN of Reference 1! "
    "CRITICAL FACE-OPENING PROPORTION: The helmet faces ALMOST STRAIGHT TOWARD THE VIEWER (turned only ~15 degrees to the right!). "
    "The NARROW vertical nasal guard bar sits near the CENTER of the face opening (55% from the left side of the dome, 45% from the right side — NEVER near the right silhouette edge!), "
    "creating TWO WIDE, CLEAR, OPEN EYE CUTOUT ARCHES on BOTH sides of the narrow nasal guard (the RIGHT eye opening MUST be almost as wide as the LEFT eye opening!). "
    "ZERO dark interior lining! The ENTIRE inside of the helmet opening (both eye arches, cheeks, mouth) MUST be 100% EMPTY SOLID BRIGHT MAGENTA #FF00FF! "
    "NO head, NO face, NO hair. Single isolated helmet centered with >=12% empty #FF00FF margin on all four sides."
)

REGEN_4 = [
    ("helm_nasal",
     "Draw a classic medieval CONICAL NORMAN NASAL HELMET (helm_nasal): tall smooth conical riveted neutral-grey steel dome with riveted brow band and subtle warm-gold rim, "
     "simple curved side-neck edges, and a SLIM NARROW vertical forged-steel nasal strip dropping straight down at 55% width right between two wide open eye arches (NO crown of thorns!)."),
    ("helm_spangen",
     "Draw a medieval SPANGENHELM (helm_spangen): domed conical helmet made of four neutral-grey steel plates joined by warm-gold/steel vertical and brow riveted straps (spangen) with small top finial, "
     "short side cheek-flaps, and a SLIM NARROW vertical nasal bar dropping straight down at 55% width right between two wide open eye arches (NO crown of thorns!)."),
    ("helm_round_cheeks",
     "Draw a medieval ROUND HELMET WITH CHEEK GUARDS (helm_round_cheeks): smooth rounded dome of neutral-grey steel with riveted warm-gold brow trim and central ridge, "
     "two symmetrical hinged rounded cheek-plates framing the outer left and right cheeks, and a SLIM NARROW short nasal guard dropping down at 55% width right between two wide open eye arches (NO crown of thorns!)."),
    ("helm_dragon",
     "Draw a UNIQUE DRAGON-SCALE WAR HELMET (helm_dragon): sculpted overlapping neutral-grey steel dragon scales covering the rounded dome with warm-gold brow trim, "
     "TWO curved dragon horns sweeping gracefully BACKWARD from the upper sides (symmetrical in near-frontal 15-degree view!), scaled cheek guards framing the outer sides, "
     "and a SLIM NARROW pointed brow-nasal dropping cleanly at 55% width right between two wide open eye arches (NO crown of thorns!)."),
]


def seat_helmet_v2(im: Image.Image, head: np.ndarray, eyes: np.ndarray, mouth: np.ndarray, name: str) -> Image.Image:
    """Seat helmet onto 1240x1440 maximizing full skull coverage (top + left + right) with ZERO eye/mouth overlap
    and nasal bar cleanly centered near x=675 between the two eyes!"""
    crop = im.crop(im.getchannel("A").getbbox())
    head_ys, head_xs = np.where(head)
    head_top, head_bot = int(head_ys.min()), int(head_ys.max())
    head_l, head_r = int(head_xs.min()), int(head_xs.max())
    head_cx = 0.5 * (head_l + head_r)  # ~619.5
    head_w = head_r - head_l            # ~527

    # Exact eye separation check: left eye x in [528..645], right eye x in [696..791], nasal gap x in [655..695]
    eyes_pad = ndi.binary_dilation(eyes, iterations=5)
    mouth_pad = ndi.binary_dilation(mouth, iterations=5)
    # Skull rim zones: top cap + upper-left temple + upper-right temple (so right side of skull never pokes out!)
    yy, xx = np.mgrid[0:1440, 0:1240]
    skull_top = head & (yy < head_top + 175)
    skull_right_temple = head & (xx > 790) & (yy < head_top + 260)
    skull_left_temple = head & (xx < 450) & (yy < head_top + 260)
    # Penalize helmet sticking too far outside head width on the face cheek level (keep snug like bascinet!)
    outside_cheek = (~ndi.binary_dilation(head, iterations=55)) & (yy > 560) & (yy < 980)

    # Target width calibrated to each silhouette (horns wider, plain domes snugger!)
    if name == "helm_bull":
        widths = [860, 910, 960, 1010]
    elif name == "helm_dragon":
        widths = [720, 770, 820, 870]
    elif name == "helm_thorn":
        widths = [680, 725, 770]
    else:
        widths = [575, 605, 635, 665]

    best_score = -1e12
    best_canv = None
    best_info = None

    for tw in widths:
        sc = min(tw / crop.width, 940 / crop.height)
        rs = crop.resize((max(1, round(crop.width * sc)), max(1, round(crop.height * sc))), Image.Resampling.LANCZOS)
        ra = np.asarray(rs)[..., 3] > 90
        rh, rw = ra.shape
        # Anchor search around dome center
        base_ox = int(round(head_cx - rw * 0.50))
        base_oy = int(round(head_top - rh * (0.28 if name in ("helm_nasal", "helm_spangen") else 0.20)))
        for dx in range(-80, 85, 8):
            for dy in range(-72, 76, 8):
                ox = base_ox + dx
                oy = base_oy + dy
                if ox < 16 or oy < 16 or ox + rw > 1224 or oy + rh > 1424:
                    continue
                eye_hit = int((ra & eyes_pad[oy:oy + rh, ox:ox + rw]).sum())
                mouth_hit = int((ra & mouth_pad[oy:oy + rh, ox:ox + rw]).sum())
                cap_cov = int((ra & skull_top[oy:oy + rh, ox:ox + rw]).sum())
                rt_cov = int((ra & skull_right_temple[oy:oy + rh, ox:ox + rw]).sum())
                lt_cov = int((ra & skull_left_temple[oy:oy + rh, ox:ox + rw]).sum())
                out_pen = int((ra & outside_cheek[oy:oy + rh, ox:ox + rw]).sum())
                # Reward nasal bar present strictly in x=[656..694], y=[655..745] (between both eyes!)
                nx0, nx1 = max(0, 656 - ox), min(rw, 694 - ox)
                ny0, ny1 = max(0, 655 - oy), min(rh, 745 - oy)
                nasal_mid = int(ra[ny0:ny1, nx0:nx1].sum()) if (nx1 > nx0 and ny1 > ny0) else 0

                score = (
                    cap_cov * 1.4
                    + rt_cov * 3.5
                    + lt_cov * 1.8
                    + nasal_mid * 4.0
                    - eye_hit * 28.0
                    - mouth_hit * 18.0
                    - out_pen * 1.2
                )
                if score > best_score:
                    best_score = score
                    best_info = (tw, ox, oy, eye_hit, mouth_hit, nasal_mid, rt_cov)
                    canv = Image.new("RGBA", (1240, 1440), (0, 0, 0, 0))
                    canv.alpha_composite(rs, (ox, oy))
                    best_canv = canv

    assert best_canv is not None and best_info is not None
    # Measure exact eye hit on un-dilated real eyes mask!
    ba = np.asarray(best_canv)[..., 3] > 90
    true_eye_hit = int((ba & eyes).sum())
    true_mouth_hit = int((ba & mouth).sum())
    # Measure nasal bar x-span at y=708 (between x=640 and x=710)
    row_mid = np.where(ba[708, 635:715])[0] + 635
    n_span = f"x=[{row_mid.min()}..{row_mid.max()}] (w={row_mid.max()-row_mid.min()+1})" if len(row_mid) else "none"
    print(f"  [SEAT v2] {name:18s} tw={best_info[0]} pos=({best_info[1]},{best_info[2]}) true_eye={true_eye_hit} true_mouth={true_mouth_hit} nasal@708={n_span}")
    return best_canv


def main() -> None:
    head, eyes, mouth = r6.load_head_masks()

    # 1. Regenerate the 4 over-turned helmets in parallel ($0.136 total)
    def _gen4(name: str, desc: str):
        out = SRC / f"{name}_v2.png"
        api.generate_image(
            prompt=f"{ANGLE_PROMPT} {desc}",
            out_path=out,
            ref_paths=[REF_ANGLE, REF_STEEL],
            aspect_ratio="1:1",
            image_size="1K",
        )
        return name, out

    with ThreadPoolExecutor(max_workers=4) as ex:
        futs = {ex.submit(_gen4, n, d): n for n, d in REGEN_4}
        for fut in as_completed(futs):
            n, p = fut.result()
            print(f"[REGEN v2] {n} -> {p.name}")

    # 2. Package ALL 6 (4 new v2 + bull & thorn re-seated cleanly!)
    man_path = PACK / "manifest.json"
    manifest = json.loads(man_path.read_text("utf-8"))
    by_id = {a["id"]: a for a in manifest["assets"]}

    all6 = [
        ("helm_nasal", SRC / "helm_nasal_v2.png"),
        ("helm_spangen", SRC / "helm_spangen_v2.png"),
        ("helm_round_cheeks", SRC / "helm_round_cheeks_v2.png"),
        ("helm_dragon", SRC / "helm_dragon_v2.png"),
        ("helm_bull", SRC / "helm_bull.png"),
        ("helm_thorn", SRC / "helm_thorn.png"),
    ]

    for name, src_p in all6:
        raw = Image.open(src_p)
        rgba = r6.strip_dark_interior(rwa.calibrate_steel(rwa.unmatte_magenta(raw), 152.0, preserve_materials=True))
        seated = seat_helmet_v2(rgba, head, eyes, mouth, name)
        out_p = PACK / f"{name}.png"
        seated.save(out_p, optimize=True)
        shutil.copy2(out_p, COMP / out_p.name)
        if name in by_id:
            by_id[name]["sha256"] = hashlib.sha256(out_p.read_bytes()).hexdigest()

    manifest["assets"] = list(by_id.values())
    payload = (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    man_path.write_bytes(payload)
    (COMP / "manifest.json").write_bytes(payload)

    # 3. Render v2 verification sheet on REAL chibi head mask!
    sh = Image.new("RGBA", (2000, 1080), (112, 124, 102, 255))
    d = ImageDraw.Draw(sh)
    fb = ImageFont.truetype(r"C:\Windows\Fonts\segoeuib.ttf", 22)
    fl = ImageFont.truetype(r"C:\Windows\Fonts\segoeui.ttf", 19)
    d.text((24, 14), "6 шлемов v2 + эталоны (bascinet, elf_leaf) на точной маске головы/глаз чиби (оба глаза открыты, наносник по x=675)", font=fb, fill=(248, 245, 235, 255))

    ca = np.zeros((1440, 1240, 4), dtype="uint8")
    ca[head] = [236, 198, 162, 255]
    ca[head & ~ndi.binary_erosion(head, iterations=7)] = [55, 38, 28, 255]
    ca[eyes] = [52, 128, 56, 255]
    ca[mouth] = [90, 52, 42, 255]
    chibi = Image.fromarray(ca, "RGBA")

    show = ["helm_bascinet", "helm_elf_leaf"] + [n for n, _ in all6]
    for idx, hid in enumerate(show):
        r, c = divmod(idx, 4)
        x = 30 + c * 485
        y = 60 + r * 500
        comp = chibi.copy()
        comp.alpha_composite(Image.open(PACK / f"{hid}.png").convert("RGBA"), (0, 0))
        comp.thumbnail((440, 450), Image.Resampling.LANCZOS)
        sh.alpha_composite(comp, (x, y))
        tag = f"{hid} (ЭТАЛОН)" if idx < 2 else hid
        d.text((x + 20, y + 455), tag, font=fl, fill=(248, 245, 235, 255))

    sh.convert("RGB").save(REV / "redo_6_helmets_v2_on_chibi.jpg", quality=92)

    files = [str(PACK / f"{n}.png") for n, _ in all6]
    res = subprocess.run([sys.executable, r"C:\theend\engine\scripts\check-sprite-edges.py"] + files, capture_output=True, text=True)
    print("\n--- EDGE CHECK ---")
    print(res.stdout.strip())
    print("Saved v2 sheet:", REV / "redo_6_helmets_v2_on_chibi.jpg")


if __name__ == "__main__":
    main()
