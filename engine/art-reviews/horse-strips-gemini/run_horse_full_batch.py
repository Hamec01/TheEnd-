"""Generate the full 10 remaining battle & life animations for horse_common_bay_tack."""
import sys
from pathlib import Path

sys.path.insert(0, r"C:\theend\engine\art-reviews\telfaren-gemini")
from gen_image_api import generate_image

ROOT = Path(r"C:\theend\engine\art-reviews\horse-strips-gemini")
SRC = ROOT / "sources"
REF_TACK = SRC / "_horse_bay_tack_ref.png"

COMMON = (
    "CRITICAL DIRECTION: ALL 8 HORSES MUST FACE RIGHT (head on the right, tail on the left) — NEVER flip left! "
    "EXACT 4 columns by 2 rows = 8 sequential frames (top row 1-4 left-to-right, bottom row 5-8 left-to-right). "
    "EXACT SAME dark-fantasy hand-painted BAY WARHORSE WEARING MEDIEVAL LEATHER SADDLE & BRIDLE from the reference image: "
    "rich warm mahogany-chestnut bay coat, black mane, flowing black tail, black lower legs with dark hooves, "
    "brown leather saddle with cream-tan felt saddlecloth, girth, short empty stirrups, dark leather bridle (NO rider drawn). "
    "Elevated 3/4 side profile view, warm upper-left lighting, crisp dark painted form edges. "
    "All 8 horses identical scale, generous 15% empty margins inside every cell, NO hooves/ears/tail touching cell edges. "
    "SOLID FLAT BRIGHT MAGENTA (#FF00FF) background everywhere. NO ground, NO grass, NO cast shadows, NO blood, NO grid lines, NO text, NO numbers."
)

JOBS = [
    ("horse_common_bay_tack_trot", COMMON +
     " ANIMATION — BRISK TROT LOOP (10fps): crisp diagonal two-beat horse trot in place (front-right + hind-left together, then front-left + hind-right together), neck arched proudly, mane and tail bouncing rhythmically across frames 1-8. Seamless loop."),
    ("horse_common_bay_tack_stop", COMMON +
     " ANIMATION — HARD HALT / SLIDING STOP (10fps one-shot): Frames 1-2 rushing forward then bracing hard; Frames 3-5 sitting deep back onto haunches/hind legs with front legs stiffly extended forward braking, head yanked up high, mane flying forward; Frames 6-8 settles firmly onto all 4 hooves standing still facing right."),
    ("horse_common_bay_tack_jump", COMMON +
     " ANIMATION — OBSTACLE JUMP (10fps one-shot): Frame 1 crouches low gathering hind legs; Frame 2 powerful launch upward-right; Frames 3-5 soaring airborne over obstacle with front legs tucked tightly under chest and hind legs extending cleanly, neck arched forward; Frames 6-7 front hooves reaching down and landing; Frame 8 absorbed landing stride on all 4 hooves."),
    ("horse_common_bay_tack_attack", COMMON +
     " ANIMATION — REAR HOOF KICK ATTACK (12fps one-shot, strike on frames 3-5): Frames 1-2 shifts weight heavily onto front hooves, ears pinned back angrily, hindquarters tensing; Frames 3-5 (STRIKE) violently kicks BOTH hind legs straight backward-upward with deadly force, tail whipping high; Frames 6-8 hind hooves drop cleanly back to ground into tense combat stance."),
    ("horse_common_bay_tack_hurt", COMMON +
     " ANIMATION — HIT RECOIL / HURT (14fps one-shot, NO blood): Frames 1-2 jolts sharply from blow, head tossing upward-back with ears pinned and mouth open in pain, front hoof lifting off ground; Frames 3-5 staggers slightly sideways regaining balance; Frames 6-8 plants all 4 hooves back into alert fighting stance facing right. NO blood."),
    ("horse_common_bay_tack_death", COMMON +
     " ANIMATION — DEATH / COLLAPSE ONTO SIDE (8fps one-shot, hold frame 8, NO blood): Frame 1 staggers fatally, head dropping; Frames 2-3 front knees buckle sharply downward; Frames 4-5 heavy body collapses onto its side on the ground; Frames 6-7 head drops flat onto ground, legs relax limp, eyes closing; Frame 8 (FINAL HELD POSE) completely lifeless bay warhorse with saddle lying flat on its side facing right, eyes shut. NO blood."),
    ("horse_common_bay_tack_alert", COMMON +
     " ANIMATION — WATCHFUL ALERT LOOP (6fps): standing frozen and tense on all 4 hooves, neck raised tall and straight, ears pricked sharply forward, nostrils flared, subtle alert breathing across frames 1-8. Seamless loop."),
    ("horse_common_bay_tack_guard", COMMON +
     " ANIMATION — ANGRY GUARD / PAWING GROUND LOOP (8fps): aggressive warning posture — ears pinned flat back, head shaking menacingly, right front hoof repeatedly raising and pawing/scraping the ground impatiently across frames 1-8, tail swishing sharply. Seamless loop."),
    ("horse_common_bay_tack_eat", COMMON +
     " ANIMATION — GRAZING / EATING LOOP (6fps, NO grass drawn): neck lowered all the way down to ground level, muzzle nibbling and chewing gently across frames 1-8, ears relaxed, tail swishing softly. NO grass drawn. Seamless loop."),
    ("horse_common_bay_tack_sleep", COMMON +
     " ANIMATION — SLEEPING LYING DOWN LOOP (4fps, NO Zzz): bay warhorse lying peacefully down on the ground with legs folded neatly underneath belly, neck lowered and head resting calm with eyes CLOSED, subtle slow ribcage breathing across frames 1-8. Seamless loop."),
]

for key, prompt in JOBS:
    out = SRC / f"{key}.png"
    if out.exists():
        print(f"SKIP existing {out.name}")
        continue
    generate_image(prompt=prompt, out_path=out, ref_paths=[REF_TACK], aspect_ratio="16:9", image_size="1K")

print("ALL 10 ADDITIONAL WARHORSE ANIMATIONS GENERATED!")
