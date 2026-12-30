"""Generate final 3 mounts: horse_titan (heavy draft), horse_whitemist (winter), donkey_grey (pack donkey)."""
import sys
from pathlib import Path
from PIL import Image

sys.path.insert(0, r"C:\theend\engine\art-reviews\telfaren-gemini")
from gen_image_api import generate_image

ROOT = Path(r"C:\theend\engine\art-reviews\horse-strips-gemini")
SRC = ROOT / "sources"
STYLE_REF = SRC / "_horse_bay_tack_ref.png"

COMMON = (
    "CRITICAL DIRECTION: ALL 8 ANIMALS MUST FACE RIGHT (head on the right, tail on the left) — NEVER flip left! "
    "EXACT 4 columns by 2 rows = 8 sequential frames (top row 1-4 left-to-right, bottom row 5-8 left-to-right). "
    "Hand-painted dark-fantasy 2D RPG style matching the reference camera angle, warm upper-left lighting, and crisp dark painted form edges. "
    "NO magic sparkles, NO glow, NO cartoon look, NO rider drawn. "
    "All 8 animals identical scale, generous 15% empty margins inside every cell, NO hooves/ears/tail touching cell edges. "
    "SOLID FLAT BRIGHT MAGENTA (#FF00FF) background everywhere. NO ground, NO snow, NO grass, NO cast shadows, NO blood, NO grid lines, NO text."
)

ACTION_PROMPTS = {
    "idle":   "ANIMATION — CALM IDLE LOOP (6fps): standing grounded on all 4 hooves on same ground line, gentle breathing, ears flicking, tail swishing softly across frames 1-8. Seamless loop.",
    "walk":   "ANIMATION — 4-BEAT WALK LOOP (8fps): natural heavy four-beat walk in place, hooves lifting/planting sequentially, slight head nod, mane and tail swaying. Seamless loop.",
    "trot":   "ANIMATION — BRISK TROT LOOP (10fps): crisp diagonal two-beat trot in place, proud neck, mane and tail bouncing rhythmically. Seamless loop.",
    "run":    "ANIMATION — FULL GALLOP LOOP (12fps): powerful gallop in place with suspension moment frames 5-6, neck stretched forward, mane and tail streaming back. Seamless loop.",
    "charge": "ANIMATION — HEAVY BATTLE CHARGE LOOP (12fps): fierce thundering charge, head lowered, thick neck thrust forward, dramatic flying strides. Seamless loop.",
    "rear":   "ANIMATION — REARING UP ON HIND LEGS (10fps one-shot): launches up frames 2-3, peak heroic rear high on hind legs pawing air frames 4-5, lands firmly on all 4 hooves by frame 8.",
    "hurt":   "ANIMATION — HIT RECOIL / HURT (14fps one-shot, NO blood): jolts sharply from blow frames 1-2, head tossing back, staggers frames 3-5, recovers stance frames 6-8. NO blood.",
    "death":  "ANIMATION — DEATH COLLAPSE ONTO SIDE (8fps one-shot, hold frame 8, NO blood): knees buckle frames 2-3, collapses onto side frames 4-5, lifeless flat on side with eyes shut on frame 8. NO blood.",
    "eat":    "ANIMATION — GRAZING / EATING LOOP (6fps, NO grass drawn): head lowered to ground level nibbling and chewing gently across frames 1-8. NO grass drawn. Seamless loop.",
    "sleep":  "ANIMATION — SLEEPING LYING DOWN LOOP (4fps, NO Zzz): lying peacefully down on ground with legs folded underneath, eyes CLOSED, subtle slow breathing frames 1-8. Seamless loop.",
}

BREEDS = [
    (
        "horse_titan",
        "MOUNTAIN TITAN HEAVY DRAFT WARHORSE (horse_titan, Teramor 2.0m colossal destrier): MASSIVE heavily muscled dark-copper-bronze draft warhorse, bulging shoulders and thick bull neck, thick dark shaggy mane, heavy feathered hair tufts above broad stone-worn hooves, wearing heavy rugged leather war saddle and bridle. ",
        ["idle", "walk", "trot", "run", "charge", "rear", "hurt", "death"],
    ),
    (
        "horse_whitemist",
        "WHITE MIST WINTER STEED (horse_whitemist, Ailas'sil snow breed): thick long shaggy winter-white and pale frost-grey fur coat with delicate tiny icicle fringe along lower belly/fetlocks, cloven ice-gripping dark hooves, faint cold breath mist at nostrils (NO magic sparkles), wearing fur-trimmed leather winter saddle and bridle. ",
        ["idle", "walk", "trot", "run", "charge", "rear", "hurt", "death"],
    ),
    (
        "donkey_grey",
        "STURDY GREY PACK DONKEY (donkey_grey, 1.15m): stocky weathered ash-grey donkey with BIG LONG EARS, dark dorsal stripe down back and shoulders, pale cream-white muzzle and belly, thin tufted tail, wearing simple rustic pack saddle with canvas saddlebags and rope halter. ",
        ["idle", "walk", "run", "hurt", "death", "eat", "sleep"],
    ),
]

for prefix, desc, acts in BREEDS:
    idle_out = SRC / f"{prefix}_idle.png"
    if not idle_out.exists():
        generate_image(
            prompt=desc + "Reference image is ONLY a style and camera angle reference — draw THIS DISTINCT ANIMAL silhouette, NOT the bay horse! " + COMMON + " " + ACTION_PROMPTS["idle"],
            out_path=idle_out,
            ref_paths=[STYLE_REF],
            aspect_ratio="16:9",
            image_size="1K",
        )
    ref_b = SRC / f"_{prefix}_ref.png"
    if not ref_b.exists():
        im = Image.open(idle_out)
        w, h = im.size
        im.crop((0, 0, w // 4, h // 2)).save(ref_b)

    for act in acts:
        if act == "idle":
            continue
        out = SRC / f"{prefix}_{act}.png"
        if out.exists():
            print(f"SKIP existing {out.name}")
            continue
        generate_image(
            prompt=f"EXACT SAME ANIMAL from the reference image ({desc}) " + COMMON + " " + ACTION_PROMPTS[act],
            out_path=out,
            ref_paths=[ref_b],
            aspect_ratio="16:9",
            image_size="1K",
        )

print("ALL 3 FINAL BREEDS (TITAN, WHITEMIST, DONKEY) GENERATED!")
