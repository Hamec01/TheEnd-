"""Redraw the 6 flagged helmets from t-smith-redo (helm_nasal, helm_spangen, helm_round_cheeks,
helm_dragon, helm_bull, helm_thorn) matching the exact gentle 3/4 head turn of helm_bascinet & helm_elf_leaf,
with a narrow nasal bar (<=44 px) strictly centered at x=675 BETWEEN both chibi eyes (x=620 and x=735, y=708),
completely open face/eyes/mouth with ZERO dark interior lining!"""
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

WORK = Path(r"C:\theend\engine\art-reviews\smith-v1-redo")
SRC = WORK / "sources_helms6"
REV = WORK / "review"
PACK = Path(r"C:\theend\engine\assets\smith-v1")
COMP = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\smith-v1")
REF_POSE = PACK / "helm_bascinet.png"
REF_POSE2 = PACK / "helm_elf_leaf.png"
HEAD_MASK_P = Path(r"C:\theend\engine\tools\smithy\head.png")

HELM_BASE = (
    "CRITICAL GEOMETRY & ANGLE INSTRUCTION: Match the EXACT gentle 3/4 right-facing head turn angle, dome proportion, "
    "crisp dark ink outline, neutral-grey forged steel (~150/255 luma) with warm-gold trim accents, and wide open face cutout of Reference 1 (helm_bascinet)! "
    "Look closely at Reference 1's brow peak: it sits clearly BETWEEN the left eye and right eye (about 60% from left edge of the dome, NOT pushed to the far right edge!). "
    "Draw this helmet turned at THAT EXACT GENTLE 3/4 ANGLE so that its NARROW vertical nasal guard bar drops straight down between the two eyes, "
    "leaving WIDE, CLEAR, OPEN symmetrical eye spaces on BOTH the left side AND the right side of the narrow nasal guard! "
    "ZERO dark interior lining inside the helmet opening — the ENTIRE face opening (both eyes, cheeks, mouth, and space behind the nasal bar) MUST be 100% EMPTY HOLLOW SOLID BRIGHT MAGENTA #FF00FF! "
    "NO face, NO head, NO hair inside. Single isolated helmet centered with >=12% empty #FF00FF margin on all sides."
)

HELMETS: list[tuple[str, str]] = [
    ("helm_nasal",
     "Draw a classic medieval CONICAL NORMAN NASAL HELMET (helm_nasal) matching Reference 1's exact gentle 3/4 turn: "
     "smooth conical riveted neutral-grey steel dome with subtle brow band and small brass rivets, "
     "and a SLIM NARROW vertical forged-steel nasal guard strip dropping cleanly from the brow center between the two eyes (leaving wide empty magenta #FF00FF openings for BOTH the left eye and the right eye, and fully open cheeks/mouth below)."),
    ("helm_spangen",
     "Draw a medieval SPANGENHELM (helm_spangen) matching Reference 1's exact gentle 3/4 turn: "
     "conical dome built from four riveted neutral-grey steel plates joined by warm-gold/steel vertical and brow bands (spangen) with studs, "
     "and a SLIM NARROW vertical nasal bar dropping cleanly from the brow center between the two eyes (wide empty magenta #FF00FF openings for BOTH eyes and mouth, short cheek flaps framing the sides, ZERO face obstruction)."),
    ("helm_round_cheeks",
     "Draw a medieval ROUND HELMET WITH CHEEK GUARDS (helm_round_cheeks) matching Reference 1's exact gentle 3/4 turn: "
     "rounded domed neutral-grey steel skull with riveted warm-gold brow rim, hinged rounded steel cheek plates framing the outer sides of the face, "
     "and a SLIM NARROW short nasal bar centered clearly between the two eyes (leaving wide open magenta #FF00FF space for BOTH left and right eyes and the mouth!)."),
    ("helm_dragon",
     "Draw a UNIQUE DRAGON-SCALE WAR HELMET (helm_dragon) matching Reference 1's exact gentle 3/4 turn (inspired by Reference 2's dragon scales & swept-back horns, rotated to Reference 1's gentle 3/4 angle!): "
     "overlapping sculpted steel dragon-scale dome with warm-gold trim, TWO curved dragon horns sweeping gracefully BACKWARD from the temples, "
     "and a small SLIM NARROW pointed brow-nasal crest centered cleanly between the two eyes (leaving wide open empty magenta #FF00FF space for BOTH eyes and mouth!)."),
    ("helm_bull",
     "Draw a UNIQUE BULL-HORNED WAR HELMET (helm_bull) matching Reference 1's exact gentle 3/4 turn (inspired by Reference 2's wide bull horns, rotated to Reference 1's gentle 3/4 angle!): "
     "sturdy riveted neutral-grey steel dome with warm-gold brow band, TWO bold wide curved bull horns sweeping outward and upward from the sides, "
     "and a SLIM NARROW vertical nasal guard dropping cleanly between the two eyes (leaving wide open empty magenta #FF00FF space for BOTH left and right eyes and mouth!)."),
    ("helm_thorn",
     "Draw a UNIQUE IRON CROWN-OF-THORNS HELMET (helm_thorn) matching Reference 1's exact gentle 3/4 turn (inspired by Reference 2's iron thorns, rotated to Reference 1's gentle 3/4 angle!): "
     "simple dark-edged neutral-grey steel skullcap encircled around the brow by a dramatic braided wreath of forged iron thorns and spikes, "
     "with a SLIM NARROW brow point / short nasal centered cleanly between the two eyes — leaving wide open empty magenta #FF00FF space for BOTH left and right eyes and the entire lower face!"),
]


def load_head_masks() -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """Load exact chibi head/eyes/mouth masks on 1240x1440 matching tools/smithy/seat.py!"""
    # In fit_art.py / seat.py: head.png (720x720 -> resized 1440x1440, cropped/placed to 1240x1440)
    # Exact spec in HTML: head width 536 centered at (620, 720), eyes at x=620 & x=735, y=708!
    raw = Image.open(HEAD_MASK_P).convert("RGB").resize((1440, 1440), Image.Resampling.NEAREST)
    arr = np.asarray(raw) > 128
    # Find where head.png sits in 1240x1440: in fit_art.py line 65: skull = Image.new("L", (1240,1440)); skull.paste(..., (0,0))
    head = arr[:, :1240, 0]
    eyes = arr[:, :1240, 1]
    mouth = arr[:, :1240, 2]
    ys_e, xs_e = np.where(eyes)
    ys_h, xs_h = np.where(head)
    print(f"Real head.png on 1240x1440: head x=[{xs_h.min()}..{xs_h.max()}] y=[{ys_h.min()}..{ys_h.max()}], eyes x=[{xs_e.min()}..{xs_e.max()}] y=[{ys_e.min()}..{ys_e.max()}]")
    return head, eyes, mouth


def strip_dark_interior(im: Image.Image) -> Image.Image:
    """Remove any accidental dark interior lining inside the lower-middle face opening (never touching outlines)."""
    arr = np.array(im)
    bb = im.getchannel("A").getbbox()
    if not bb:
        return im
    x0, y0, x1, y1 = bb
    bw, bh = x1 - x0, y1 - y0
    luma = 0.299 * arr[..., 0] + 0.587 * arr[..., 1] + 0.114 * arr[..., 2]
    sat = arr[..., :3].max(axis=-1) - arr[..., :3].min(axis=-1)
    # Only large interior dark blobs (> 500 px) in lower 55% of helmet
    roi = np.zeros(luma.shape, dtype=bool)
    roi[y0 + int(bh * 0.42):y1, x0 + int(bw * 0.20):x1 - int(bw * 0.05)] = True
    dark = roi & (arr[..., 3] > 128) & (luma < 62) & (sat < 36)
    core = ndi.distance_transform_edt(dark) > 6
    lbl, n = ndi.label(core)
    if n > 0:
        cnts = np.bincount(lbl.ravel())
        big = np.where(cnts[1:] > 220)[0] + 1
        if len(big):
            mask = ndi.binary_dilation(np.isin(lbl, big), iterations=7) & dark
            arr[mask, 3] = 0
    return Image.fromarray(arr, "RGBA")


def seat_helmet_exact(im: Image.Image, head: np.ndarray, eyes: np.ndarray, mouth: np.ndarray, name: str) -> Image.Image:
    """Place helmet on 1240x1440 maximizing skull fit while strictly keeping BOTH eyes (x=620, 735; y=708) and mouth open!"""
    crop = im.crop(im.getchannel("A").getbbox())
    # Use helm_bascinet's skull width (~574 px) as baseline; horned helmets (bull/dragon) are wider because of horns!
    if name == "helm_bull":
        target_w = 880
    elif name == "helm_dragon":
        target_w = 760
    elif name == "helm_thorn":
        target_w = 690
    elif name == "helm_spangen":
        target_w = 660
    else:
        target_w = 620

    # Grid-search small scale + (dx, dy) offsets around default placement to achieve 0% eye overlap + best skull cap fit!
    best_score = -1e9
    best_canv = None
    best_info = None

    # Reference eye centers from HTML spec: left eye ~620, right eye ~735, y ~708; head top ~452, head cx ~620
    # Compute eye boxes directly from real head.png mask too!
    elbl, en = ndi.label(eyes)
    # Dilate eyes slightly (8 px safety margin!) so nasal NEVER grazes the edge of either eye!
    eyes_safe = ndi.binary_dilation(eyes, iterations=10)
    mouth_safe = ndi.binary_dilation(mouth, iterations=8)
    head_ys, head_xs = np.where(head)
    head_top = int(head_ys.min())
    head_cx = float(head_xs.mean())
    skull_cap = head & (np.arange(1440)[:, None] < head_top + 175)

    for s_mul in (0.94, 1.00, 1.06, 1.12):
        tw = int(round(target_w * s_mul))
        sc = min(tw / crop.width, 920 / crop.height)
        rs = crop.resize((max(1, round(crop.width * sc)), max(1, round(crop.height * sc))), Image.Resampling.LANCZOS)
        ra = np.asarray(rs)[..., 3] > 90
        rh, rw = ra.shape
        # Center of dome roughly around 46% width (or 50% for bull), brow around 55% height
        base_ox = int(round(head_cx - rw * (0.50 if name == "helm_bull" else 0.48)))
        base_oy = int(round(head_top - rh * (0.28 if name in ("helm_nasal", "helm_spangen") else 0.22)))
        for dx in range(-70, 75, 10):
            for dy in range(-70, 75, 10):
                ox = base_ox + dx
                oy = base_oy + dy
                if ox < 16 or oy < 16 or ox + rw > 1224 or oy + rh > 1424:
                    continue
                # Evaluate mask overlap quickly via slicing
                eye_hit = int((ra & eyes_safe[oy:oy + rh, ox:ox + rw]).sum())
                mouth_hit = int((ra & mouth_safe[oy:oy + rh, ox:ox + rw]).sum())
                cap_cov = int((ra & skull_cap[oy:oy + rh, ox:ox + rw]).sum())
                # Also reward having nasal metal around x=665..685, y=680..740 (between the eyes!)
                nx0, nx1 = max(0, 660 - ox), min(rw, 692 - ox)
                ny0, ny1 = max(0, 670 - oy), min(rh, 735 - oy)
                nasal_mid = int(ra[ny0:ny1, nx0:nx1].sum()) if (nx1 > nx0 and ny1 > ny0) else 0
                score = cap_cov * 1.2 + nasal_mid * 0.6 - eye_hit * 14.0 - mouth_hit * 10.0 - abs(dx) * 0.5
                if score > best_score:
                    best_score = score
                    best_info = (s_mul, ox, oy, eye_hit, mouth_hit, cap_cov, nasal_mid)
                    canv = Image.new("RGBA", (1240, 1440), (0, 0, 0, 0))
                    canv.alpha_composite(rs, (ox, oy))
                    best_canv = canv

    assert best_canv is not None and best_info is not None
    print(f"  [SEAT] {name:18s} s={best_info[0]:.2f} pos=({best_info[1]},{best_info[2]}) eye_hit={best_info[3]} mouth_hit={best_info[4]} cap={best_info[5]} nasal_mid={best_info[6]}")
    return best_canv


def main() -> None:
    SRC.mkdir(parents=True, exist_ok=True)
    REV.mkdir(parents=True, exist_ok=True)
    head, eyes, mouth = load_head_masks()

    # 1. Generate all 6 in parallel (1K, $0.034 each = $0.20)
    def _gen(name: str, desc: str):
        out = SRC / f"{name}.png"
        if out.exists() and out.stat().st_size > 15_000:
            return name, out, False
        orig_ref = PACK / f"{name}.png"
        refs = [REF_POSE, orig_ref] if orig_ref.exists() else [REF_POSE]
        api.generate_image(prompt=f"{HELM_BASE} {desc}", out_path=out, ref_paths=refs, aspect_ratio="1:1", image_size="1K")
        return name, out, True

    newly = 0
    with ThreadPoolExecutor(max_workers=6) as ex:
        futs = {ex.submit(_gen, n, d): n for n, d in HELMETS}
        for fut in as_completed(futs):
            n, p, is_new = fut.result()
            if is_new:
                newly += 1
            print(f"[GEN {'NEW' if is_new else 'CACHED'}] {n}")

    # 2. Unmatte, calibrate steel, strip dark lining, seat precisely on chibi eyes, save to smith-v1 + Composer
    man_path = PACK / "manifest.json"
    manifest = json.loads(man_path.read_text("utf-8"))
    by_id = {a["id"]: a for a in manifest["assets"]}

    saved: dict[str, Image.Image] = {}
    for name, _ in HELMETS:
        raw = Image.open(SRC / f"{name}.png")
        rgba = strip_dark_interior(rwa.calibrate_steel(rwa.unmatte_magenta(raw), 152.0, preserve_materials=True))
        seated = seat_helmet_exact(rgba, head, eyes, mouth, name)
        out_p = PACK / f"{name}.png"
        seated.save(out_p, optimize=True)
        shutil.copy2(out_p, COMP / out_p.name)
        if name in by_id:
            by_id[name]["sha256"] = hashlib.sha256(out_p.read_bytes()).hexdigest()
        saved[name] = seated

    manifest["assets"] = list(by_id.values())
    payload = (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    man_path.write_bytes(payload)
    (COMP / "manifest.json").write_bytes(payload)

    # 3. Render review sheet showing ALL 6 + helm_bascinet + helm_elf_leaf on the REAL chibi head mask!
    sh = Image.new("RGBA", (2000, 1080), (112, 124, 102, 255))
    d = ImageDraw.Draw(sh)
    fb = ImageFont.truetype(r"C:\Windows\Fonts\segoeuib.ttf", 22)
    fl = ImageFont.truetype(r"C:\Windows\Fonts\segoeui.ttf", 19)
    d.text((24, 14), "6 исправленных шлемов + эталоны (bascinet, elf_leaf) на точной маске головы/глаз чиби (наносник по x=675)", font=fb, fill=(248, 245, 235, 255))

    # Build a crisp chibi head rendering from the exact head/eyes/mouth masks!
    chibi = Image.new("RGBA", (1240, 1440), (0, 0, 0, 0))
    ca = np.zeros((1440, 1240, 4), dtype="uint8")
    # Skin fill
    ca[head] = [236, 198, 162, 255]
    # Outline of head
    h_edge = head & ~ndi.binary_erosion(head, iterations=7)
    ca[h_edge] = [55, 38, 28, 255]
    # Green eyes!
    ca[eyes] = [52, 128, 56, 255]
    # Mouth
    ca[mouth] = [90, 52, 42, 255]
    chibi = Image.fromarray(ca, "RGBA")

    show = ["helm_bascinet", "helm_elf_leaf"] + [n for n, _ in HELMETS]
    for idx, hid in enumerate(show):
        r, c = divmod(idx, 4)
        x = 30 + c * 485
        y = 60 + r * 500
        comp = chibi.copy()
        # Draw subtle vertical guide line at x=675 before helmet? Better keep clean so we see eyes clearly!
        comp.alpha_composite(Image.open(PACK / f"{hid}.png").convert("RGBA"), (0, 0))
        comp.thumbnail((440, 450), Image.Resampling.LANCZOS)
        sh.alpha_composite(comp, (x, y))
        tag = f"{hid} (ЭТАЛОН)" if idx < 2 else hid
        d.text((x + 20, y + 455), tag, font=fl, fill=(248, 245, 235, 255))

    sh.convert("RGB").save(REV / "redo_6_helmets_on_chibi.jpg", quality=92)

    # 4. Run check-sprite-edges.py on all 6!
    files = [str(PACK / f"{n}.png") for n, _ in HELMETS]
    res = subprocess.run([sys.executable, r"C:\theend\engine\scripts\check-sprite-edges.py"] + files, capture_output=True, text=True)
    print("\n--- EDGE CHECK ---")
    print(res.stdout.strip())
    print(f"\nDONE 6 HELMETS ({newly} newly generated, est. ${newly * 0.034:.2f}). Sheet:", REV / "redo_6_helmets_on_chibi.jpg")


if __name__ == "__main__":
    main()
