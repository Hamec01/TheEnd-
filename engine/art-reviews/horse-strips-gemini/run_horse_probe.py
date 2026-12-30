"""Generate Probe 1 for horse_common_bay (bareback + saddled horse_tack: idle, walk, run, rear)."""
import sys
from pathlib import Path
from PIL import Image

sys.path.insert(0, r"C:\theend\engine\art-reviews\telfaren-gemini")
from gen_image_api import generate_image

ROOT = Path(r"C:\theend\engine\art-reviews\horse-strips-gemini")
SRC = ROOT / "sources"
SRC.mkdir(parents=True, exist_ok=True)

# Crop Frame 0 (facing RIGHT!) as the exact identity reference
idle_raw = Image.open(SRC / "horse_common_bay_idle.png")
W, H = idle_raw.size
ref_bare = SRC / "_horse_bay_ref.png"
if not ref_bare.exists():
    idle_raw.crop((0, 0, W // 4, H // 2)).save(ref_bare)

COMMON_RULES = (
    "CRITICAL DIRECTION: ALL 8 HORSES MUST FACE RIGHT (head on the right, tail on the left) — NEVER flip left! "
    "EXACT 4 columns by 2 rows = 8 sequential frames (top row 1-4 left-to-right, bottom row 5-8 left-to-right). "
    "EXACT SAME dark-fantasy hand-painted BAY RIDING HORSE from the reference image: rich warm mahogany-chestnut bay coat, "
    "black mane, black forelock, flowing black tail, black lower legs with dark hooves, noble serious head, sturdy RPG proportions. "
    "Elevated 3/4 side profile view, warm upper-left lighting, crisp dark painted form edges. "
    "All 8 horses identical scale, generous 15% empty margins inside every cell, NO hooves/ears/tail touching cell edges. "
    "SOLID FLAT BRIGHT MAGENTA (#FF00FF) background everywhere. NO ground, NO grass, NO cast shadows, NO grid lines, NO text, NO numbers."
)

BARE_JOBS = [
    ("horse_common_bay_idle", "BAREBACK (NO saddle, NO bridle). " + COMMON_RULES +
     " ANIMATION — CALM IDLE LOOP (6fps): standing on all 4 hooves on the same ground line, gentle breathing, ears flicking slightly, black tail swishing softly across frames 1-8. Seamless loop."),
    ("horse_common_bay_walk", "BAREBACK (NO saddle, NO bridle). " + COMMON_RULES +
     " ANIMATION — NATURAL 4-BEAT WALK LOOP (8fps): realistic four-beat horse walk in place, hooves lifting and planting sequentially across frames 1-8, slight natural head nod, flowing black mane and tail swaying softly. Seamless loop."),
    ("horse_common_bay_run", "BAREBACK (NO saddle, NO bridle). " + COMMON_RULES +
     " ANIMATION — FULL POWERFUL GALLOP LOOP (12fps): dynamic realistic horse gallop in place! Frames 1-2 hind legs pushing off; Frame 3-4 stretched forward stride; Frame 5-6 full suspension moment with all 4 legs gathered off ground, neck extended forward, black mane and tail streaming back in the wind; Frames 7-8 front hooves landing and gathering smoothly back to Frame 1. Seamless loop."),
    ("horse_common_bay_rear", "BAREBACK (NO saddle, NO bridle). " + COMMON_RULES +
     " ANIMATION — REARING UP ON HIND LEGS (10fps one-shot): Frame 1 crouches slightly to launch; Frames 2-3 front body rises high into the air on strong hind legs; Frames 4-5 peak heroic rear high on hind legs, forelegs pawing/striking the air, mouth open whinnying, black mane flying; Frames 6-7 forelegs dropping smoothly back down; Frame 8 lands firmly on all 4 hooves facing right."),
]

# 1. Generate bareback 4 actions (overwriting idle because frames 2-8 were flipped left!)
for key, prompt in BARE_JOBS:
    out = SRC / f"{key}.png"
    generate_image(prompt=prompt, out_path=out, ref_paths=[ref_bare], aspect_ratio="16:9", image_size="1K")

# 2. Generate saddled (horse_tack) idle first, extract its frame 0 as saddled ref, then walk/run/rear!
TACK_DESC = (
    "WEARING SIMPLE MEDIEVAL LEATHER TACK (horse_tack): worn brown leather riding saddle with muted cream-tan felt saddlecloth underneath, "
    "leather girth strap around belly, short empty dark metal stirrups hanging cleanly, and simple dark brown leather bridle with iron bit and slack leather reins (NO rider yet — saddle is empty!). "
)

saddled_idle = SRC / "horse_common_bay_tack_idle.png"
generate_image(
    prompt=TACK_DESC + COMMON_RULES +
    " ANIMATION — CALM IDLE LOOP (6fps) WITH SADDLE & BRIDLE: standing calm on all 4 hooves facing right, gentle breathing, ears flicking, tail swishing softly across frames 1-8. Empty leather saddle clearly seated on back. Seamless loop.",
    out_path=saddled_idle,
    ref_paths=[ref_bare],
    aspect_ratio="16:9",
    image_size="1K",
)

s_im = Image.open(saddled_idle)
sw, sh = s_im.size
ref_tack = SRC / "_horse_bay_tack_ref.png"
s_im.crop((0, 0, sw // 4, sh // 2)).save(ref_tack)

TACK_JOBS = [
    ("horse_common_bay_tack_walk", TACK_DESC + COMMON_RULES +
     " ANIMATION — NATURAL 4-BEAT WALK LOOP (8fps) WITH SADDLE & BRIDLE: realistic four-beat horse walk in place, hooves lifting/planting sequentially, gentle head nod, empty saddle and short stirrups swaying naturally with the walk. Seamless loop."),
    ("horse_common_bay_tack_run", TACK_DESC + COMMON_RULES +
     " ANIMATION — FULL POWERFUL GALLOP LOOP (12fps) WITH SADDLE & BRIDLE: dynamic realistic gallop in place with suspension phase on frames 5-6, neck stretched forward, mane and tail streaming back, empty leather saddle securely strapped on back. Seamless loop."),
    ("horse_common_bay_tack_rear", TACK_DESC + COMMON_RULES +
     " ANIMATION — REARING UP ON HIND LEGS (10fps one-shot) WITH SADDLE & BRIDLE: launches up frames 2-3, peak rear high on hind legs pawing air frames 4-5 with empty leather saddle and bridle, lands firmly on all 4 hooves by frame 8."),
]

for key, prompt in TACK_JOBS:
    out = SRC / f"{key}.png"
    generate_image(prompt=prompt, out_path=out, ref_paths=[ref_tack], aspect_ratio="16:9", image_size="1K")

print("ALL 8 HORSE PROBE SHEETS GENERATED!")
