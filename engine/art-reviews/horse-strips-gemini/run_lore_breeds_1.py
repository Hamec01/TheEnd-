"""Generate 4 lore horse breeds: horse_dune (with kneel!), horse_steppe, horse_greenmane, horse_sunrunner."""
import sys
from pathlib import Path
from PIL import Image

sys.path.insert(0, r"C:\theend\engine\art-reviews\telfaren-gemini")
from gen_image_api import generate_image

ROOT = Path(r"C:\theend\engine\art-reviews\horse-strips-gemini")
SRC = ROOT / "sources"
STYLE_REF = SRC / "_horse_bay_tack_ref.png"

COMMON = (
    "CRITICAL DIRECTION: ALL 8 HORSES MUST FACE RIGHT (head on the right, tail on the left) — NEVER flip left! "
    "EXACT 4 columns by 2 rows = 8 sequential frames (top row 1-4 left-to-right, bottom row 5-8 left-to-right). "
    "Hand-painted dark-fantasy 2D RPG style matching the reference camera angle, warm upper-left lighting, and crisp dark painted form edges. "
    "NO magic sparkles, NO glow, NO cartoon look, NO rider drawn. "
    "All 8 horses identical scale, generous 15% empty margins inside every cell, NO hooves/ears/tail touching cell edges. "
    "SOLID FLAT BRIGHT MAGENTA (#FF00FF) background everywhere. NO ground, NO sand, NO grass, NO cast shadows, NO blood, NO grid lines, NO text."
)

ACTION_PROMPTS = {
    "idle":   "ANIMATION — CALM IDLE LOOP (6fps): standing noble on all 4 hooves on same ground line, gentle breathing, ears flicking, tail swishing softly across frames 1-8. Seamless loop.",
    "walk":   "ANIMATION — 4-BEAT WALK LOOP (8fps): natural four-beat walk in place, hooves lifting/planting sequentially, slight head nod, mane and tail swaying softly. Seamless loop.",
    "trot":   "ANIMATION — BRISK TROT LOOP (10fps): crisp diagonal two-beat trot in place, proud arched neck, mane and tail bouncing rhythmically. Seamless loop.",
    "run":    "ANIMATION — FULL GALLOP LOOP (12fps): dynamic realistic gallop in place with suspension moment frames 5-6, neck stretched forward, mane and tail streaming back. Seamless loop.",
    "charge": "ANIMATION — BATTLE CHARGE GALLOP LOOP (12fps): fierce aggressive charge, head lowered, neck thrust forward, dramatic flying strides. Seamless loop.",
    "rear":   "ANIMATION — REARING UP ON HIND LEGS (10fps one-shot): launches up frames 2-3, peak heroic rear high on hind legs pawing air frames 4-5, lands firmly on all 4 hooves by frame 8.",
    "hurt":   "ANIMATION — HIT RECOIL / HURT (14fps one-shot, NO blood): jolts sharply from blow frames 1-2, head tossing back, staggers frames 3-5, recovers stance frames 6-8. NO blood.",
    "death":  "ANIMATION — DEATH COLLAPSE ONTO SIDE (8fps one-shot, hold frame 8, NO blood): knees buckle frames 2-3, collapses onto side frames 4-5, lifeless flat on side with eyes shut on frame 8. NO blood.",
    "kneel":  "ANIMATION — NOBLE KNEELING BOW (8fps one-shot, hold frame 8): Frames 1-3 steps gracefully and bends one front knee downward; Frames 4-6 lowers chest and bows proud head reverently while kneeling cleanly on one front knee; Frames 7-8 holds noble bowing kneel pose on one knee facing right.",
}

BREEDS = [
    (
        "horse_dune",
        "GOLDEN DUNE DESERT STEED (horse_dune, Telfaren elven desert breed): slender, proud arched neck, warm sunlit golden-palomino coat with subtle warm sheen (NO magic glow), pale cream-blonde flowing mane and tail, broad wide desert hooves built for sand, wearing sleek desert leather riding saddle and bridle. ",
        ["idle", "walk", "trot", "run", "charge", "rear", "hurt", "death", "kneel"],
    ),
    (
        "horse_steppe",
        "KVARRIAN STEPPE NOMAD HORSE (horse_steppe, Telfaren desert nomad steed): lean elongated athletic body, short dusty sandy-dun and weathered grey-beige coat, dark mane and tail, wide soft hooves, sharp intelligent dark eyes, wearing worn nomad leather saddle and bridle. ",
        ["idle", "walk", "trot", "run", "charge", "rear", "hurt", "death"],
    ),
    (
        "horse_greenmane",
        "GREENMANE FOREST WARHORSE (horse_greenmane, Ilar'aen deep forest breed): tall noble riding horse with deep muted forest-emerald mossy-greenish-dark coat (earthy dark forest tone, NOT neon!), VERY LONG lush flowing deep-emerald mane and tail, sturdy dark hooves, wearing dark forest leather saddle and bridle. ",
        ["idle", "walk", "trot", "run", "charge", "rear", "hurt", "death"],
    ),
    (
        "horse_sunrunner",
        "SUNRUNNER PLAINS PONY-HORSE (horse_sunrunner, Miril'nuar compact sturdy runner): smaller compact powerfully built muscular horse, gleaming burnished copper-chestnut coat, short thick powerful legs, thick auburn mane and tail, wearing sturdy leather riding saddle and bridle. ",
        ["idle", "walk", "trot", "run", "charge", "rear", "hurt", "death"],
    ),
]

for prefix, desc, acts in BREEDS:
    idle_out = SRC / f"{prefix}_idle.png"
    if not idle_out.exists():
        generate_image(
            prompt=desc + "Reference image is ONLY a style and camera angle reference — draw THIS DISTINCT BREED silhouette, NOT the bay horse! " + COMMON + " " + ACTION_PROMPTS["idle"],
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
            prompt=f"EXACT SAME HORSE from the reference image ({desc}) " + COMMON + " " + ACTION_PROMPTS[act],
            out_path=out,
            ref_paths=[ref_b],
            aspect_ratio="16:9",
            image_size="1K",
        )

print("ALL 4 LORE BREEDS BATCH 1 GENERATED!")
