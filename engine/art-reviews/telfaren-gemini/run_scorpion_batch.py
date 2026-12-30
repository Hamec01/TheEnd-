"""Generate remaining 10 actions (incl. burrow) + empty carapace shell for scorpion_amber or scorpion_black."""
import sys
from pathlib import Path
from PIL import Image
from gen_image_api import generate_image
from build_desert_fauna import build_species

SPECIES = sys.argv[1] if len(sys.argv) > 1 else "scorpion_amber"
ROOT = Path(r"C:\theend\engine\art-reviews\telfaren-gemini") / SPECIES
SRC = ROOT / "sources"
SRC.mkdir(parents=True, exist_ok=True)

idle_im = Image.open(SRC / f"{SPECIES}_idle.png")
W, H = idle_im.size
ref_path = SRC / f"_{SPECIES}_ref.png"
idle_im.crop((0, 0, W // 4, H // 2)).save(ref_path)

if SPECIES == "scorpion_amber":
    DESC = (
        "EXACT SAME AMBER DESERT SCORPION shown in the reference image: weathered amber-ochre and burnt-sienna "
        "segmented chitin carapace with dark cracks, two large heavy serrated pincers, eight jointed legs, "
        "arched segmented tail with sharp dark venomous stinger, tiny cold gleaming black eyes."
    )
    SHELL_ID = "shell_scorpion_amber"
    SHELL_DESC = "empty weathered amber-ochre chitin scorpion carapace shell"
else:
    DESC = (
        "EXACT SAME GIANT ANCIENT BLACK SCORPION shown in the reference image: massive obsidian-black and dark charcoal "
        "chitin carapace with deep weathered battle cracks and scars, huge jagged pincers, eight heavy armored legs, "
        "thick arched segmented tail with massive curved venomous stinger, cold pale gleaming eyes."
    )
    SHELL_ID = "shell_scorpion_black"
    SHELL_DESC = "empty cracked ancient obsidian-black giant scorpion carapace shell"

BASE = (
    f"Hand-painted dark-fantasy 2D RPG game animation sprite sheet (EXACT 4 columns by 2 rows = 8 sequential frames, "
    f"left-to-right top row 1-4, bottom row 5-8) of the {DESC} "
    "NOT cute, NOT cartoon, NO smile. Facing RIGHT in elevated 3/4 RPG map view, warm upper-left lighting, crisp dark painted form edges. "
    "EXACT 4 columns x 2 rows grid, 8 separate complete scorpions of the EXACT SAME scale, generous 15% empty margins inside every cell, "
    "NO legs, pincers, or tail touch cell edges or neighboring frames. SOLID FLAT BRIGHT MAGENTA (#FF00FF) background everywhere. "
    "NO ground, NO sand, NO cast shadows, NO grid lines, NO text, NO numbers."
)

JOBS = [
    ("walk", "16:9", "1K", BASE + " ANIMATION — SCUTTLING WALK LOOP (8fps): alternating insect leg gait stepping cleanly in place across frames 1-8, body swaying subtly low to ground, pincers held forward bobbing slightly, arched tail balancing smoothly. Seamless loop."),
    ("run", "16:9", "1K", BASE + " ANIMATION — FAST AGGRESSIVE SCUTTLE RUN LOOP (12fps): rapid wide-stride leg cycling across frames 1-8, body leaning aggressively forward-right, pincers thrust wide forward, arched tail pitched forward ready to strike. Seamless loop."),
    ("death", "16:9", "1K", BASE + " ANIMATION — DEATH COLLAPSE (10fps one-shot, hold frame 8, NO blood): Frame 1 recoils upward in spasm; Frames 2-4 legs curl inward as armored body collapses heavily downward; Frames 5-7 tail uncurls slack onto ground, pincers drop limp; Frame 8 completely lifeless scorpion collapsed flat with curled legs and limp uncurled tail on ground. NO blood."),
    ("hurt", "16:9", "1K", BASE + " ANIMATION — HURT HIT RECOIL (16fps one-shot, NO blood): Frames 1-2 jolts sharply backward from impact, front legs lifting slightly, pincers flinching wide, tail snapping back; Frames 3-5 lands back on legs regaining balance; Frames 6-8 recovers into poised combat stance facing right. NO blood."),
    ("sleep", "16:9", "1K", BASE + " ANIMATION — RESTING / SLEEPING LOOP (4fps, NO Zzz): body pressed flat and low to ground, legs tucked tightly against carapace, pincers folded close in front of mouth, tail lowered and curled neatly resting flat behind/alongside back, very subtle slow breathing rise frames 1-4 and settle frames 5-8. Seamless loop."),
    ("eat", "16:9", "1K", BASE + " ANIMATION — FEEDING LOOP (6fps, NO prey drawn): head and pincers lowered toward ground; Frames 1-4 alternating pincers pinch and bring unseen food to mouthparts (chelicerae) chewing rhythmically; Frames 5-8 pincers lower and repeat smoothly. NO prey or meat drawn."),
    ("alert", "16:9", "1K", BASE + " ANIMATION — WATCHFUL ALERT LOOP (6fps): body raised slightly higher on taut legs, pincers lifted forward-right opening slightly, arched tail raised high and quivering alertly across frames 1-8. Seamless loop."),
    ("guard", "16:9", "1K", BASE + " ANIMATION — THREATENING GUARD LOOP (8fps): defensive intimidation stance — massive pincers raised wide and open snapping rhythmically, tail arched very high and forward over carapace trembling ready to strike across frames 1-8. Seamless loop."),
    ("attack", "16:9", "1K", BASE + " ANIMATION — VENOMOUS TAIL STRIKE ATTACK (12fps one-shot, NO venom/blood VFX, keep entire scorpion inside each cell with 15% margin): Frames 1-2 (WIND-UP) pincers brace forward while armored tail cocks far back high over carapace; Frames 3-5 (TAIL STRIKE — CRITICAL) tail whips violently forward OVER the scorpion's head stabbing downward-right with the curved venomous stinger at peak reach on frames 3-5; Frames 6-8 (RECOVERY) tail retracts smoothly back into arched poise over back."),
    ("burrow", "16:9", "1K", BASE + " ANIMATION — BURROW INTO GOLDEN SAND (10fps one-shot, game reverses it to emerge): Frame 1 full scorpion on surface; Frames 2-4 legs digging rapidly as lower body sinks into a small localized warm golden-amber sand ridge (#f7b245); Frames 5-6 carapace half-buried in small golden sand mound, pincers and tail sinking; Frame 7 only top of carapace edge, pincer tips, and stinger tip peeking out; Frame 8 almost completely hidden under a small low golden sand disturbance ridge with just the stinger tip barely visible. Keep flat #FF00FF magenta outside the tiny sand ridge."),
]

for act, aspect, size, prompt in JOBS:
    out = SRC / f"{SPECIES}_{act}.png"
    if out.exists():
        print(f"SKIP existing {out.name}")
        continue
    generate_image(prompt=prompt, out_path=out, ref_paths=[ref_path], aspect_ratio=aspect, image_size=size)

shell_out = SRC / f"{SHELL_ID}.png"
if not shell_out.exists():
    generate_image(
        prompt=(
            f"Hand-painted dark-fantasy 2D RPG game sprite of an {SHELL_DESC} ({SHELL_ID}) matching the scorpion in the reference image. "
            "Lying empty and lifeless flat on the ground facing right: cracked, hollowed-out dry chitin backplates, broken empty pincer husks, curled brittle legs, and dry segmented tail shell. "
            "Weathered sun-bleached muted chitin, warm upper-left lighting, crisp painted edges. NO flesh, NO blood, NO ground, NO sand, NO cast shadow, NO text. "
            "Centered with generous 15% empty margin on a SOLID FLAT BRIGHT MAGENTA (#FF00FF) background."
        ),
        out_path=shell_out,
        ref_paths=[ref_path],
        aspect_ratio="4:3",
        image_size="1K",
    )

build_species(SPECIES)
