"""Generate horse_packs, horse_armor_light, horse_armor_medium, horse_armor_heavy (core actions) + horse_emblem_sun."""
import sys
from pathlib import Path
from PIL import Image

sys.path.insert(0, r"C:\theend\engine\art-reviews\telfaren-gemini")
from gen_image_api import generate_image

ROOT = Path(r"C:\theend\engine\art-reviews\horse-strips-gemini")
SRC = ROOT / "sources"
REF_TACK = SRC / "_horse_bay_tack_ref.png"

COMMON = (
    "CRITICAL DIRECTION: ALL 8 HORSES MUST FACE RIGHT (head on the right, tail on the left) — NEVER flip left! "
    "EXACT 4 columns by 2 rows = 8 sequential frames (top row 1-4 left-to-right, bottom row 5-8 left-to-right). "
    "EXACT SAME dark-fantasy hand-painted BAY WARHORSE from the reference image: mahogany-chestnut coat, black mane & tail, "
    "black lower legs, leather saddle & bridle (NO rider drawn). Elevated 3/4 side profile, warm upper-left lighting, crisp dark painted form edges. "
    "All 8 horses identical scale, generous 15% empty margins inside every cell. SOLID FLAT BRIGHT MAGENTA (#FF00FF) background everywhere. "
    "NO ground, NO grass, NO cast shadows, NO blood, NO grid lines, NO text, NO numbers."
)

ACTION_PROMPTS = {
    "idle":   "ANIMATION — CALM IDLE LOOP (6fps): standing on all 4 hooves on same ground line, gentle breathing, ears flicking, tail swishing softly across frames 1-8. Seamless loop.",
    "walk":   "ANIMATION — 4-BEAT WALK LOOP (8fps): natural four-beat horse walk in place, hooves lifting/planting sequentially, slight head nod, barding/straps swaying naturally. Seamless loop.",
    "run":    "ANIMATION — POWERFUL GALLOP LOOP (12fps): dynamic warhorse gallop in place with suspension moment frames 5-6, neck stretched forward, mane/tail/cloth streaming back. Seamless loop.",
    "charge": "ANIMATION — HEAVY KNIGHT CHARGE LOOP (12fps): aggressive battle charge, head lowered fiercely, neck thrust low and forward, ears pinned, dramatic flying strides. Seamless loop.",
    "rear":   "ANIMATION — REARING UP ON HIND LEGS (10fps one-shot): launches up frames 2-3, peak heroic rear high on hind legs pawing air frames 4-5, lands firmly on all 4 hooves by frame 8.",
    "hurt":   "ANIMATION — HIT RECOIL / HURT (14fps one-shot, NO blood): jolts sharply from blow frames 1-2, head tossing back, staggers frames 3-5, recovers stance frames 6-8. NO blood.",
    "death":  "ANIMATION — DEATH COLLAPSE ONTO SIDE (8fps one-shot, hold frame 8, NO blood): knees buckle frames 2-3, collapses onto side frames 4-5, lifeless flat on side with eyes shut on frame 8. NO blood.",
}

SETS = [
    (
        "horse_packs",
        "WEARING TRAVEL PACKS & SADDLEBAGS (horse_packs): two heavy weathered canvas saddlebags strapped tightly over the rump behind the leather saddle, a rolled wool blanket tied behind the cantle, coiled hemp rope, and simple leather bridle. ",
        ["idle", "walk", "run", "hurt", "death"],
    ),
    (
        "horse_armor_light",
        "WEARING LIGHT QUILTED CAPARISON BARDING (horse_armor_light): thick quilted off-white/pale-ivory cloth caparison draped cleanly over chest and rump down to knees (light neutral cloth so the game can tint faction colors), dark leather trim and straps, leather saddle and bridle. ",
        ["idle", "walk", "run", "charge", "rear", "hurt", "death"],
    ),
    (
        "horse_armor_medium",
        "WEARING MEDIUM BOILED-LEATHER & STEEL PLATE BARDING (horse_armor_medium): dark boiled leather armor with brass/iron rivets over chest and hindquarters, forged steel chanfron (faceplate) on head, riveted steel peytral breastplate, leather saddle and bridle. ",
        ["idle", "walk", "run", "charge", "rear", "hurt", "death"],
    ),
    (
        "horse_armor_heavy",
        "WEARING HEAVY KNIGHT FULL STEEL PLATE BARDING (horse_armor_heavy): gleaming weathered dark-steel knight horse armor — crested steel chanfron (headplate), overlapping steel crinet scales along the neck, massive steel peytral breastplate, armored steel crupper over the rump, dark cloth under-skirt, heavy war saddle and bridle. ",
        ["idle", "walk", "run", "charge", "rear", "hurt", "death"],
    ),
]

for prefix, gear_desc, acts in SETS:
    # Generate idle first to lock exact gear identity, then use its frame 0 as ref for all remaining actions of that gear!
    idle_out = SRC / f"{prefix}_idle.png"
    if not idle_out.exists():
        generate_image(
            prompt=gear_desc + COMMON + " " + ACTION_PROMPTS["idle"],
            out_path=idle_out,
            ref_paths=[REF_TACK],
            aspect_ratio="16:9",
            image_size="1K",
        )
    ref_gear = SRC / f"_{prefix}_ref.png"
    if not ref_gear.exists():
        im = Image.open(idle_out)
        w, h = im.size
        im.crop((0, 0, w // 4, h // 2)).save(ref_gear)

    for act in acts:
        if act == "idle":
            continue
        out = SRC / f"{prefix}_{act}.png"
        if out.exists():
            print(f"SKIP existing {out.name}")
            continue
        generate_image(
            prompt=gear_desc + COMMON + " " + ACTION_PROMPTS[act],
            out_path=out,
            ref_paths=[ref_gear],
            aspect_ratio="16:9",
            image_size="1K",
        )

# Heraldic overlay emblem: horse_emblem_sun ("всадник на фоне солнца" — знак бригады «Солнце Гирдельфора»)
emblem_out = SRC / "horse_emblem_sun.png"
if not emblem_out.exists():
    generate_image(
        prompt=(
            "Hand-painted dark-fantasy medieval heraldic fabric emblem / crest overlay (horse_emblem_sun) for the Sun of Girdelfor knight brigade: "
            "a bold golden-ochre blazing sun disc with rays behind a dark charcoal-iron silhouette of a charging mounted knight with lance facing right, "
            "painted like stitched/dyed heraldry on a clean emblem badge. Crisp dark outlines, warm medieval palette, NO shield frame background clutter, NO text, NO letters. "
            "Centered with generous 15% empty margin on a SOLID FLAT BRIGHT MAGENTA (#FF00FF) background."
        ),
        out_path=emblem_out,
        aspect_ratio="1:1",
        image_size="1K",
    )

print("ALL HORSE ARMOR, PACKS, AND SUN EMBLEM GENERATED!")
