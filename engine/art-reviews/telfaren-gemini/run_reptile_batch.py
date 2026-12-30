"""Generate all actions + skeleton for lizard_sand or monitor_grey using clean Frame 0 as identity ref."""
import sys
from pathlib import Path
from PIL import Image
from gen_image_api import generate_image
from build_desert_fauna import build_species

SPECIES = sys.argv[1] if len(sys.argv) > 1 else "lizard_sand"
REROLL_IDLE = "--reroll-idle" in sys.argv
ROOT = Path(r"C:\theend\engine\art-reviews\telfaren-gemini") / SPECIES
SRC = ROOT / "sources"
SRC.mkdir(parents=True, exist_ok=True)

idle_path = SRC / f"{SPECIES}_idle.png"
ref_path = SRC / f"_{SPECIES}_ref.png"
if not ref_path.exists():
    idle_im = Image.open(idle_path)
    W, H = idle_im.size
    idle_im.crop((0, 0, W // 4, H // 2)).save(ref_path)

if SPECIES == "lizard_sand":
    DESC = (
        "EXACT SAME FAST MOTTLED DESERT LIZARD shown in the reference image: lean agile reptilian body with mottled "
        "sandy-tan and dark brown-speckled scales, angular head, cold amber eyes, four slender clawed sprawling legs, "
        "and ONE single long tapering whip-like tail (never two tails!)."
    )
    BONES_ID = "bones_lizard"
    BONES_DESC = "old bleached desert lizard skeleton (delicate reptilian skull, slender ribcage, 4 clawed bony limbs, long tapering bony tail)"
else:
    DESC = (
        "EXACT SAME HEAVY DESERT MONITOR LIZARD (monitor_grey, 2.0m long, 0.6m high) shown in the reference image: "
        "heavy muscular grey-brown scaly body with weathered scars, thick loose skin folds on the neck, "
        "strong long snout with dark forked tongue, cold pale yellow reptile eyes, four heavy thick clawed legs, "
        "and ONE thick heavy tapering muscular tail."
    )
    BONES_ID = "bones_monitor"
    BONES_DESC = "old bleached giant monitor lizard skeleton (heavy elongated reptilian skull with sharp teeth, massive ribcage, 4 thick clawed bony limbs, long heavy bony tail)"

BASE = (
    f"Hand-painted dark-fantasy 2D RPG game animation sprite sheet (EXACT 4 columns by 2 rows = 8 sequential frames, "
    f"left-to-right top row 1-4, bottom row 5-8) of the {DESC} "
    "NOT cute, NOT cartoon, NO smile. Facing RIGHT in elevated 3/4 RPG map view, warm upper-left lighting, crisp dark painted form edges. "
    "EXACT 4 columns x 2 rows grid, 8 separate complete reptiles of the EXACT SAME scale, generous 15% empty margins inside every cell, "
    "NO tail, tongue, or feet touching cell edges or neighboring frames. SOLID FLAT BRIGHT MAGENTA (#FF00FF) background everywhere. "
    "NO ground, NO sand, NO cast shadows, NO grid lines, NO text, NO numbers."
)

JOBS = []
if REROLL_IDLE:
    JOBS.append(("idle", "16:9", "1K", BASE + " ANIMATION — IDLE LOOP (6fps): standing poised on all 4 clawed legs, ONE tail resting gently curved behind body in the same general position across all 8 frames (never flipping or detaching!), subtle ribcage breathing and slight head tilt across frames 1-8. Seamless loop."))

JOBS.extend([
    ("walk", "16:9", "1K", BASE + " ANIMATION — REPTILIAN WALK LOOP (8fps): classic alternating sprawling lizard gait stepping in place, body undulating gently left-right as diagonal legs step cleanly, tail swaying smoothly behind across frames 1-8. Seamless loop."),
    ("run", "16:9", "1K", BASE + " ANIMATION — FAST SPRINT RUN LOOP (12fps): rapid wide-stride sprawling reptile sprint in place, head thrust low forward, body undulating dynamically, long tail lifted slightly straight behind for balance across frames 1-8. Seamless loop."),
    ("death", "16:9", "1K", BASE + " ANIMATION — DEATH COLLAPSE (10fps one-shot, hold frame 8, NO blood): Frame 1 jolts in spasm; Frames 2-4 legs give out as body rolls heavily onto its side; Frames 5-7 head drops flat to ground, eyes close, tail goes limp; Frame 8 completely lifeless reptile lying flat on its side facing right, eyes shut. NO blood."),
    ("hurt", "16:9", "1K", BASE + " ANIMATION — HURT HIT RECOIL (16fps one-shot, NO blood): Frames 1-2 flinches sharply backward from side blow, head snapping back with jaws open, front leg lifting off ground; Frames 3-5 lands and steadies; Frames 6-8 recovers into poised stance facing right. NO blood."),
    ("sleep", "16:9", "1K", BASE + " ANIMATION — SLEEPING LOOP (4fps, NO Zzz): belly pressed flat on ground, limbs sprawled relaxed, head resting flat on ground facing right with eyes CLOSED, tail curled softly behind, very subtle slow breathing rise frames 1-4 and exhale frames 5-8. Seamless loop."),
    ("eat", "16:9", "1K", BASE + " ANIMATION — FEEDING LOOP (6fps, NO prey drawn): head lowered close to ground facing right; Frames 1-2 snaps jaws downward at unseen ground food; Frames 3-5 lifts chin slightly gulping and chewing rhythmically; Frames 6-8 lowers head smoothly back to Frame 1. NO prey or food drawn."),
    ("alert", "16:9", "1K", BASE + " ANIMATION — WATCHFUL ALERT LOOP (6fps): front legs braced pushing chest and head up high, tense vigilant gaze forward-right, thin forked tongue darting out on frames 3-5, tail tense and slightly raised. Seamless loop."),
    ("guard", "16:9", "1K", BASE + " ANIMATION — THREATENING GUARD LOOP (8fps): defensive intimidation display — body propped up high, throat/neck puffed out, jaws wide open hissing fiercely showing sharp little teeth, tail arched tensely ready to whip across frames 1-8. Seamless loop."),
    ("attack", "16:9", "1K", BASE + " ANIMATION — FEROCIOUS BITE LUNGE ATTACK (12fps one-shot, NO blood VFX, keep entire reptile including tail inside each cell with 15% margin): Frames 1-2 (WIND-UP) crouches back tightly on hind legs, jaws opening wide; Frames 3-5 (STRIKE — CRITICAL) lunges violently forward-right snapping sharp jaws wide open on frame 3 and clamping down hard at peak reach on frames 4-5; Frames 6-8 (RECOVERY) recoils back cleanly onto all 4 legs into combat stance."),
])

for act, aspect, size, prompt in JOBS:
    out = SRC / f"{SPECIES}_{act}.png"
    if out.exists() and not (act == "idle" and REROLL_IDLE):
        print(f"SKIP existing {out.name}")
        continue
    generate_image(prompt=prompt, out_path=out, ref_paths=[ref_path], aspect_ratio=aspect, image_size=size)

bones_out = SRC / f"{BONES_ID}.png"
if not bones_out.exists():
    generate_image(
        prompt=(
            f"Hand-painted dark-fantasy 2D RPG game sprite of an {BONES_DESC} ({BONES_ID}) matching the reptile in the reference image. "
            "Lying flat on its side facing right in a natural collapsed pose. Weathered old yellowish-grey desert bones, warm upper-left lighting, crisp painted edges. "
            "NO flesh, NO skin, NO blood, NO ground, NO sand, NO cast shadow, NO text. "
            "Centered with generous 15% empty margin on a SOLID FLAT BRIGHT MAGENTA (#FF00FF) background."
        ),
        out_path=bones_out,
        ref_paths=[ref_path],
        aspect_ratio="4:3",
        image_size="1K",
    )

build_species(SPECIES)
