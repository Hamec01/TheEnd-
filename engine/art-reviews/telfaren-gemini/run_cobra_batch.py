"""Generate remaining 9 actions + bones_cobra for cobra_black using cobra_black_idle frame 0 as identity ref."""
from pathlib import Path
from PIL import Image
from gen_image_api import generate_image
from build_desert_fauna import build_species

ROOT = Path(r"C:\theend\engine\art-reviews\telfaren-gemini\cobra_black")
SRC = ROOT / "sources"
SRC.mkdir(parents=True, exist_ok=True)

# Extract clean frame 0 from cobra_black_idle as identity reference
idle_im = Image.open(SRC / "cobra_black_idle.png")
W, H = idle_im.size
ref_path = SRC / "_cobra_ref.png"
idle_im.crop((0, 0, W // 4, H // 2)).save(ref_path)

BASE = (
    "Hand-painted dark-fantasy 2D RPG game animation sprite sheet (EXACT 4 columns by 2 rows = 8 sequential frames, "
    "left-to-right top row 1-4, bottom row 5-8) of the EXACT SAME BLACK DESERT COBRA shown in the reference image: "
    "matte charcoal-black obsidian scales with subtle weathered scars, pale creamy-ivory ventral belly scales, "
    "flared dark hood with subtle pale bone markings, cold gleaming amber-gold slit eyes, NO horns, NO legs, NO smile, NOT cute. "
    "Facing RIGHT in elevated 3/4 RPG map view, warm upper-left lighting, crisp dark painted form edges. "
    "EXACT 4 columns x 2 rows grid, 8 separate complete cobras of the EXACT SAME scale, generous 15% empty margins inside every cell, "
    "NO snake touches cell edges or neighboring frames. SOLID FLAT BRIGHT MAGENTA (#FF00FF) background everywhere. "
    "NO ground, NO sand, NO cast shadows, NO grid lines, NO text, NO numbers."
)

JOBS = [
    ("walk", "16:9", "1K", BASE + " ANIMATION — SLITHERING WALK LOOP (8fps): hood lowered/narrowed, long sleek black body extended low across the ground gliding forward with a CLEAR traveling S-wave moving from neck to tail across frames 1-8, head low and steady facing right, forked tongue flick on frame 4. Seamless loop."),
    ("run", "16:9", "1K", BASE + " ANIMATION — FAST AGGRESSIVE SLITHER RUN LOOP (12fps): hood streamlined, long black body whipping rapidly in high-amplitude muscular S-waves across frames 1-8, head thrust aggressively forward low to the ground, tail snapping cleanly. Seamless loop."),
    ("death", "16:9", "1K", BASE + " ANIMATION — DEATH COLLAPSE (10fps one-shot, hold frame 8, NO blood): Frame 1 fatal spasm with hood recoiling and mouth open; Frames 2-4 body collapsing downward and twisting slack onto its side showing pale ivory belly scales; Frames 5-7 head dropping flat to ground, hood going limp, eyes closing; Frame 8 completely lifeless black cobra lying flat on the ground facing right, eyes shut. NO blood."),
    ("hurt", "16:9", "1K", BASE + " ANIMATION — HURT HIT RECOIL (16fps one-shot, NO blood): Frames 1-2 jolts sharply backward from blow, hood flinching back, eyes wincing, jaws open in pain hiss; Frames 3-5 body whips sideways then drops back onto ground; Frames 6-8 recovers into poised reared cobra stance facing right. NO blood."),
    ("sleep", "16:9", "1K", BASE + " ANIMATION — SLEEPING LOOP (4fps, NO Zzz): hood completely relaxed and flat, long black body coiled neatly in a low flat spiral resting on the ground, head tucked flat on front coil facing right, eyes CLOSED, subtle slow breathing rise frames 1-4 and exhale frames 5-8. Seamless loop."),
    ("eat", "16:9", "1K", BASE + " ANIMATION — FEEDING / SWALLOWING LOOP (6fps, NO prey drawn): hood lowered, head dipped low close to ground facing right; Frames 1-2 head dips and jaws open wide biting at unseen ground prey; Frames 3-5 head lifts slightly gulping and working jaws with subtle throat pulse; Frames 6-8 tongue flicks and settles back to Frame 1. NO prey or food drawn."),
    ("alert", "16:9", "1K", BASE + " ANIMATION — WATCHFUL ALERT LOOP (6fps): reared up tall (~0.8m) on grounded coils, hood half-flared, mouth CLOSED, cold amber eyes scanning sharply forward-right, thin forked tongue darting out on frames 3-5, tail tip twitching subtly. Seamless loop."),
    ("guard", "16:9", "1K", BASE + " ANIMATION — REARED HISSING GUARD LOOP (8fps): reared up very tall (~1.0m) on taut grounded coils, hood FLARED WIDE showing pale markings, jaws wide open hissing fiercely with curved white fangs visible, menacing rhythmic sway across frames 1-8. Seamless loop."),
    ("attack", "16:9", "1K", BASE + " ANIMATION — VENOMOUS STRIKE ATTACK (12fps one-shot, NO venom/blood VFX): Frames 1-2 (WIND-UP) reared high with wide flared hood cocked back in a tight S-spring, fangs bared; Frames 3-5 (STRIKE) explosive forward lunge to the right, neck shoots straight out horizontally with wide-open fanged jaws biting at max reach on frame 4 and follow-through on frame 5; Frames 6-8 (RECOVERY) smoothly pulls back into reared hooded combat stance facing right."),
]

for act, aspect, size, prompt in JOBS:
    out = SRC / f"cobra_black_{act}.png"
    if out.exists():
        print(f"SKIP existing {out.name}")
        continue
    generate_image(prompt=prompt, out_path=out, ref_paths=[ref_path], aspect_ratio=aspect, image_size=size)

bones_out = SRC / "bones_cobra.png"
if not bones_out.exists():
    generate_image(
        prompt=(
            "Hand-painted dark-fantasy 2D RPG game sprite of an OLD BLEACHED COBRA SKELETON (bones_cobra) matching the black cobra in the reference image. "
            "Lying flat on its side facing right in a long loose lifeless S-curve: sleek fang-bearing cobra skull (NO horns) on the right, elongated curved spine and wide hood-rib section tapering into a long bony tail on the left. "
            "Weathered old yellowish-grey desert bones, warm upper-left lighting, crisp painted edges. NO meat, NO skin, NO blood, NO ground, NO sand, NO cast shadow, NO text. "
            "Centered with generous 15% empty margin on a SOLID FLAT BRIGHT MAGENTA (#FF00FF) background."
        ),
        out_path=bones_out,
        ref_paths=[ref_path],
        aspect_ratio="4:3",
        image_size="1K",
    )

build_species("cobra_black")
