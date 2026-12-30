"""Generate all raw art sheets for Quest 'И нету веры в павших' (quest-lorik) via Gemini API."""
import sys
from pathlib import Path

sys.path.insert(0, r"C:\theend\engine\art-reviews\telfaren-gemini")
from gen_image_api import generate_image

ROOT = Path(r"C:\theend\engine\art-reviews\quest-lorik")
SRC = ROOT / "sources"
SRC.mkdir(parents=True, exist_ok=True)

SANDSTONE_REF = Path(r"C:\theend\engine\assets\telfaren-buildings-v1\telfaren_sandstone_house.png")
CHIBI_REF = Path(r"C:\theend\engine\art-reviews\telfaren-redrock-prototype\native\chibi\redrock-chibi-scale.png")

STYLE = (
    "Hand-painted dark-fantasy 2D RPG game sprite for THE END: gritty painterly brushwork, crisp dark brown-black ink outlines, "
    "warm upper-left sunlight, NOT childish or cartoonish. NO text, NO labels, NO ground shadow, NO white halo. "
    "SOLID FLAT BRIGHT MAGENTA (#FF00FF) background everywhere."
)

# --- SECTION 1: MILESANA'S SKELETON PARTS ---
JOBS = [
    # 4 skull expressions in 2x2 grid (matching chibi large-head proportions, facing right!)
    (
        "skeleton_heads_2x2", "1:1", "2K", [CHIBI_REF],
        STYLE + " EXACT 2 columns by 2 rows grid (4 separate sprites, generous 15% magenta margin inside each cell) of a FEMALE HUMAN SKULL in chibi-head proportions (matching the reference chibi's head scale and right-facing 3/4 profile — NO body, ONLY the weathered old yellowish-ivory skull of Milesana, a woman who died 40 years ago, delicate feminine cheekbones, NO hair, NO smile): "
        "Top-left (neutral): mouth/jaw closed, dark empty hollow eye sockets, somber quiet look. "
        "Top-right (angry): lower jaw hinged wide open in silent shriek, eerie cold pale-greenish-cyan ghostly light glowing brightly inside both eye sockets! "
        "Bottom-left (pain): head jolted slightly back with jaw knocked slightly askew to the side, cracked brow, faint flickering eye light. "
        "Bottom-right (sad): tilted gently downward, pale ghostly eye-socket glow almost completely faded out to a tiny dying spark. "
        "All 4 skulls facing RIGHT, identical size, centered in cells on flat #FF00FF magenta."
    ),
    # Torso: ribs, spine, pelvis, tattered 40-year-old dress scraps + LILY PETAL PENDANT at neck!
    (
        "skeleton_body", "1:1", "1K", [CHIBI_REF],
        STYLE + " SINGLE isolated chibi-proportion SKELETON TORSO ONLY (NO skull, NO arms, NO legs — matching the compact torso proportions of the reference chibi facing RIGHT in 3/4 profile): "
        "weathered yellowish-ivory human ribcage, curved spine, and pelvis draped with tattered faded sage-green/dusty-cream ragged scraps of an old woman's dress; "
        "PROMINENTLY hanging around the upper neck/collarbone on a thin tarnished silver chain is a distinctive LILY-PETAL PENDANT (a delicate pale ivory-gold carved lily petal charm so the player recognizes Milesana!). "
        "Centered with generous 15% empty flat #FF00FF magenta margin on all 4 sides."
    ),
    # 4 bony hands in 2x2 grid
    (
        "skeleton_hands_2x2", "1:1", "1K", [],
        STYLE + " EXACT 2 columns by 2 rows grid (4 separate bony skeleton hands, facing right, generous 18% magenta margin inside each cell): "
        "Top-left: clenched bony skeleton fist (fist). "
        "Top-right: bony skeleton hand curled in weapon-gripping pose (grip). "
        "Bottom-left: bony skeleton hand with clawed skeletal fingers splayed wide open (open). "
        "Bottom-right: relaxed loose bony skeleton hand (relaxed). "
        "Old weathered yellowish-ivory bone, crisp dark outlines, flat #FF00FF magenta background."
    ),
    # 2 detached flying forearms in 1x2 stacked grid (elbow to hand, fingers pointing RIGHT!)
    (
        "skeleton_arms_fly_1x2", "4:3", "1K", [],
        STYLE + " EXACT 1 column by 2 rows (top and bottom, generous 18% magenta margin around each) of a DETACHED SKELETON FOREARM FROM ELBOW TO HAND, oriented horizontally with elbow on the LEFT and bony hand pointing RIGHT: "
        "Top row: bony forearm ending in a tightly clenched bony FIST pointing right. "
        "Bottom row: identical bony forearm ending in splayed clawed OPEN bony fingers reaching right. "
        "Old weathered yellowish-ivory bones, crisp dark outlines, flat #FF00FF magenta background."
    ),
    # 5 loose scattered bones in 3x2 grid (5 bones + 1 empty or 5 distinct)
    (
        "skeleton_bones_3x2", "16:9", "1K", [],
        STYLE + " EXACT 3 columns by 2 rows grid (generous 20% magenta margin inside each cell) of individual weathered yellowish-ivory human skeleton bones: "
        "Top-left: single curved rib bone. Top-center: single chunky vertebra bone. Top-right: weathered pelvic hip bone. "
        "Bottom-left: single humerus upper-arm bone. Bottom-center: cracked jagged bone shard/fragment. Bottom-right: single slender forearm ulna bone. "
        "Crisp dark outlines, old dry desert bone color, flat #FF00FF magenta background."
    ),

    # --- SECTION 2: HOUSE IN THE SAND & RUINS ---
    (
        "buried_house", "4:3", "2K", [SANDSTONE_REF],
        STYLE + " Matching the exact elevated 3/4 RPG camera angle, warm sandstone blocks, and hand-painted brushwork of the reference house: "
        "AN OLD SANDSTONE DESERT HOUSE BURIED IN GOLDEN DESERT SAND ALMOST UP TO THE ROOF (buried_house, 7m wide). "
        "Warm golden-amber desert sand dunes (#f7b245) piled high over the right side and back walls almost reaching the flat parapet; part of the weathered wooden-beam roof has caved in leaving a jagged dark collapse; "
        "at the BOTTOM-LEFT FRONT, a dark rectangular doorway entrance is clearly open and visible, with a cleared sloping hollow/trench dug down through the sand leading right to the dark entrance! "
        "The golden sand drifts around the outer perimeter fade softly and irregularly (NO rectangular ground base!). Generous 10% flat #FF00FF magenta margin on all 4 sides."
    ),
    (
        "ruins_3x1", "16:9", "1K", [SANDSTONE_REF],
        STYLE + " EXACT 3 columns by 1 row (3 completely separate desert sandstone ruin props, generous 15% magenta margin around each) matching the sandstone style and 3/4 RPG camera of the reference house: "
        "Left: a 3m long broken sandstone wall section half-buried in golden sand (#f7b245). "
        "Center: a 2.5m ruined sandstone house corner half-buried in golden sand. "
        "Right: a 1m broken weathered sandstone pillar/column stub sticking out of golden sand. "
        "Soft irregular sand edges, NO rectangular base, flat #FF00FF magenta background."
    ),
    (
        "floor_sandstone", "1:1", "1K", [SANDSTONE_REF],
        "Top-down seamless 2D RPG interior floor texture tile (1024x1024, MUST tile seamlessly on all 4 edges: top=bottom, left=right): "
        "weathered ancient warm sandstone flagstones with fine cracks, dusty joints, and scattered soft drifts of golden-amber desert sand (#f7b245) swept across parts of the stone slabs. "
        "Hand-painted gritty dark-fantasy 2D RPG style, even top-left lighting, NO vignette, NO border, NO text, fills 100% of frame edge-to-edge."
    ),
    (
        "wall_in_sandstone", "4:3", "1K", [SANDSTONE_REF],
        "Hand-painted 2D RPG interior rear wall texture (horizontally seamless left-to-right): "
        "aged dusty sandstone masonry wall with vertical and diagonal structural cracks, flaking warm plaster, dark recessed mortar joints, and subtle dusty cobweb shadows near the base. "
        "Gritty dark-fantasy RPG style matching the reference stone, NO windows, NO doors, NO text, fills 100% of frame edge-to-edge."
    ),
    (
        "interior_props_2x1", "16:9", "1K", [SANDSTONE_REF],
        STYLE + " EXACT 2 columns by 1 row (2 completely separate interior props, generous 15% magenta margin around each, elevated 3/4 RPG view): "
        "Left (sand_drift_in): a natural sloped mound/drift of warm golden-amber desert sand (#f7b245) piled against an invisible rear wall, irregular soft edges. "
        "Right (cage_old): an OLD RUSTED IRON PRISON CAGE (1.6m tall) with bent corroded iron bars, weathered dark metal frame, and its heavy iron door swung WIDE OPEN on rusted hinges (empty inside). "
        "Flat #FF00FF magenta background everywhere."
    ),

    # --- SECTION 3: MAGE & ITEMS ---
    (
        "mage_bodies_2x1", "16:9", "1K", [CHIBI_REF],
        STYLE + " EXACT 2 columns by 1 row (2 completely separate sprites, generous 15% magenta margin around each, elevated 3/4 RPG view, chibi proportions with NO legs, lying on its side facing RIGHT): "
        "Left (mage_body): a desiccated 40-year-old mummified desert mage corpse lying lifelessly on its side facing right, wearing a faded dusty-green linen exile robe with a leather belt and a small lily-petal clasp, shriveled papery skin, closed sunken eyes, white-grey wispy hair, NO blood. "
        "Right (mage_body_bare): the EXACT SAME desiccated mummified mage corpse lying in the exact same pose on its side facing right, AFTER the green robe has been removed — now only in pale tattered dusty-cream linen under-tunic, thin dry ribs visible under cloth, NO blood. "
        "Flat #FF00FF magenta background everywhere."
    ),
    (
        "exile_robe", "1:1", "1K", [CHIBI_REF],
        STYLE + " SINGLE isolated chibi-torso clothing armor overlay sprite (exile_robe, NO head, NO arms, NO legs — matching the compact torso shape of the reference chibi facing RIGHT): "
        "a weathered faded sage-green linen exile mage robe/tunic with worn leather belt, a delicate tarnished silver LILY-PETAL CLASP at the collar, and a clearly visible frayed torn-off patch of loose threads on the chest where the School of Life emblem was ripped off! "
        "Centered with generous 15% flat #FF00FF magenta margin."
    ),
    (
        "milesana_staff", "1:4", "1K", [],
        STYLE + " SINGLE isolated vertical fantasy magic staff sprite (milesana_staff, straight vertical orientation, centered): "
        "a graceful hand-carved PALE WOOD druid/healer staff whose top branches twist organically upward to cradle a luminous warm golden-honey chunk of TREE AMBER with a delicate pale WHITE LILY PETAL preserved inside the amber! "
        "Weathered natural pale wood grain, subtle dark leather grip wrap in the middle, crisp dark outlines. Generous flat #FF00FF magenta margin on all sides."
    ),
    (
        "mage_notebook", "1:1", "1K", [],
        STYLE + " SINGLE isolated 2D RPG inventory icon / world item (mage_notebook): a battered, sand-worn old leather-bound field notebook/journal tied with a frayed twine cord, dog-eared yellowed parchment pages sticking out slightly, subtle pressed dry lily leaf bookmark peeking from the pages. "
        "Centered with 15% flat #FF00FF magenta margin."
    ),

    # --- SECTION 4: HEALING VFX & SKILL ICON ---
    (
        "heal_cast_3x2", "16:9", "1K", [],
        "Hand-painted 2D RPG magic spell VFX sprite sheet (EXACT 3 columns by 2 rows = 6 sequential animation frames, left-to-right top row 1-3, bottom row 4-6) on SOLID PURE BLACK (#000000) background for additive blending: "
        "SOFT GOLDEN-GREEN HEALING LIGHT GATHERING INTO A SMALL LUMINOUS ORB (heal_cast, NO hand drawn, pure magic light): "
        "Frame 1 faint warm emerald-gold motes swirling inward; Frame 2-3 bright golden-green wisps converging; Frame 4-5 glowing warm spring-green and gold core blooming with gentle sparkles; Frame 6 peak concentrated soft golden-green healing orb ready to release. "
        "Generous 20% pure black margin inside every cell, NO text, NO borders."
    ),
    (
        "heal_burst_4x3", "4:3", "2K", [],
        "Hand-painted 2D RPG magic spell VFX sprite sheet (EXACT 4 columns by 3 rows = 12 sequential animation frames, left-to-right top-to-bottom) on SOLID PURE BLACK (#000000) background for additive blending: "
        "HEALING LIGHT BURST RISING AROUND A CHARACTER WITH FLOATING WHITE LILY PETALS (heal_burst, NO character drawn, pure magic VFX): "
        "Frames 1-3 warm golden-green circular light ring ignites at bottom center and sweeps upward; Frames 4-7 tall luminous column of soft golden-emerald ribbons rises gracefully as delicate pale white-gold LILY PETALS spiral upward; Frames 8-10 golden-green light dissolves into drifting warm sparkles and rising lily petals; Frames 11-12 final faint floating petals and motes fading softly out to nearly dark. "
        "Generous 15% pure black margin inside every cell, NO text, NO borders."
    ),
    (
        "skill_heal", "1:1", "1K", [],
        "Hand-painted dark-fantasy 2D RPG square skill icon (skill_heal, fills frame cleanly with subtle dark forest-emerald vignette background, NO UI border frame, NO text): "
        "an open human palm lifted gracefully upward, cradling a single luminous white LILY PETAL radiating warm golden-green healing light and soft rising motes. Crisp painterly dark-fantasy RPG icon style."
    ),
]

for key, aspect, size, refs, prompt in JOBS:
    out = SRC / f"{key}.png"
    if out.exists():
        print(f"SKIP existing {out.name}")
        continue
    generate_image(prompt=prompt, out_path=out, ref_paths=refs, aspect_ratio=aspect, image_size=size)

print("ALL 17 QUEST-LORIK RAW ART SHEETS GENERATED!")
