"""Generate all 16 raw probe assets for Section 14 (smith-v1) via Gemini API."""
import sys
from pathlib import Path

sys.path.insert(0, r"C:\theend\engine\art-reviews\telfaren-gemini")
from gen_image_api import generate_image

ROOT = Path(r"C:\theend\engine\art-reviews\smith-v1-probe")
SRC = ROOT / "sources"
SRC.mkdir(parents=True, exist_ok=True)

ARMOR_REF = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\armor_fantasy_2.png")
SWORDS_REF = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\swords_fantasy.png")

STYLE = (
    "Gritty adult dark-fantasy painterly 2D RPG game asset for THE END. Rich hand-painted steel/leather/stone brushwork, "
    "NO cartoon look, NO flat vector, NO thick black ink outline, NO text, NO labels, NO ground shadow, NO glow/runes/blood/gems. "
    "CRITICAL METAL COLOR RULE: main forged metal MUST be STRICTLY NEUTRAL GREY (no blue tint, no yellow tint, value range from dark charcoal to bright silver-grey, NO pure white highlights). "
    "SOLID FLAT BRIGHT MAGENTA (#FF00FF) background everywhere."
)

JOBS = [
    # 1. 3 Blades in 3x1 vertical columns (straight up, tip at TOP, base at BOTTOM, bottom straight along vertical center axis!)
    (
        "blades_3x1", "4:3", "2K", [SWORDS_REF],
        STYLE + " EXACT 3 columns by 1 row (3 completely separate isolated SWORD BLADES ONLY — NO guards, NO hilts, NO handles! Generous 15% magenta margin around each blade). "
        "Every blade stands STRAIGHT VERTICAL with pointed tip at TOP and flat base shoulder at BOTTOM (bottom quarter strictly vertical along center axis, neutral grey forged steel with realistic subtle hammer marks and bevels): "
        "Left column (blade_arming): classic sturdy double-edged medieval arming sword blade with a clean central fuller running halfway up, simple working blacksmith steel. "
        "Center column (blade_sabre): single-edged curved sabre blade — bottom third strictly vertical, smoothly curving to the RIGHT toward the sharp upper tip, neutral grey forged steel. "
        "Right column (blade_flame): unique iconic flamberge sword blade with bold rhythmic even wavy flame-curves along BOTH edges from base to tip, unmistakable silhouette even in black shadow, neutral grey forged steel."
    ),
    # 2. 3 Guards in 3x1 row (isolated guards ONLY — NO blade, NO hilt!)
    (
        "guards_3x1", "16:9", "2K", [SWORDS_REF],
        STYLE + " EXACT 3 columns by 1 row (3 completely separate isolated SWORD CROSSGUARDS ONLY — NO blades, NO handles/hilts! Generous 18% magenta margin around each guard). "
        "Every guard has a solid sturdy central block (wide enough to cover blade & hilt joints cleanly), strict side-profile view, neutral grey forged steel: "
        "Left (guard_bar): simple heavy forged neutral-grey steel straight bar crossguard with subtle chamfered hammer marks. "
        "Center (guard_sabre_bow): neutral-grey steel sabre crossguard with a curved D-shaped knuckle-bow looping cleanly DOWNWARD on the RIGHT side to protect fingers (empty space inside the bow, NO handle drawn!). "
        "Right (guard_dragon): unique sculpted dark-fantasy DRAGON crossguard — neutral grey steel with warm gold edge trim, sculpted dragon head facing straight UP at center and fierce dragon wings sweeping out to left and right."
    ),
    # 3. 3 Hilts in 3x1 row (isolated sword hilts with pommels ONLY — NO guard, NO blade!)
    (
        "hilts_3x1", "4:3", "2K", [SWORDS_REF],
        STYLE + " EXACT 3 columns by 1 row (3 completely separate isolated ONE-HANDED SWORD HILTS WITH POMMELS ONLY — NO guards, NO blades! Generous 20% magenta margin around each hilt). "
        "Every hilt stands vertical with its top neck straight along the vertical axis: "
        "Left (hilt_leather_brown): worn dark-brown leather cord-wrapped grip ending in a heavy neutral-grey steel disc wheel pommel. "
        "Center (hilt_sabre_bent): dark-brown leather-wrapped sabre grip — top straight, gently canted/curved slightly left toward a hooked neutral-grey steel cap pommel. "
        "Right (hilt_scale): unique dark-fantasy dragon-scale textured dark-leather/steel grip ending in a sculpted neutral-grey steel & warm-gold claw pommel holding an EMPTY round bezel socket (NO gem inside!)."
    ),
    # 4. Armor base: cuirass_plain (matching armor_fantasy_2 silhouette & torso angle!)
    (
        "cuirass_plain", "1:1", "2K", [ARMOR_REF],
        STYLE + " Reference image shows the EXACT chibi torso 3/4 shape, camera angle, and body width — DO NOT copy the red cape, pauldrons, or belt! "
        "Draw ONLY a standalone smooth forged NEUTRAL-GREY STEEL BREASTPLATE CUIRASS (cuirass_plain, NO pauldrons, NO cape, NO belt, NO chest emblem, NO head, NO arms): "
        "clean heavy medieval steel chestplate with subtle forged ridges, neck rim, and hammered steel brushwork, strictly neutral grey steel (no blue/yellow tint, no thick black cartoon outline). "
        "Matching the exact torso silhouette of the reference on a SOLID FLAT BRIGHT MAGENTA (#FF00FF) background."
    ),
    # 5. Armor parts: pauldrons_layers, belt_wide, crest_wolf in 3x1 row (isolated parts matching armor_fantasy_2 angle!)
    (
        "armor_parts_3x1", "16:9", "2K", [ARMOR_REF],
        STYLE + " EXACT 3 columns by 1 row (3 completely separate isolated armor components matching the 3/4 chibi torso camera angle of the reference armor — NO cuirass body drawn! Generous 15% magenta margin around each): "
        "Left (pauldrons_layers): a matched PAIR of layered 3-plate overlapping NEUTRAL-GREY STEEL PAULDRONS (left and right shoulder guards positioned at exact shoulder spacing with empty magenta space between them where the chest goes). "
        "Center (belt_wide): a wide worn dark-brown leather knight's waist belt studded with riveted NEUTRAL-GREY iron plates and a sturdy iron buckle, curved cleanly to wrap a chibi torso waist. "
        "Right (crest_wolf): a unique sculpted dark-fantasy WOLF HEAD CHEST CREST medallion (ferocious snarling wolf relief in neutral-grey forged steel with subtle warm-gold trim, clean iconic silhouette)."
    ),
    # 6. Forge hearth (empty dark trough, NO coals/fire!), yellow coals (exact trough shape!), and anvil on oak stump!
    (
        "forge_hearth", "1:1", "2K", [],
        STYLE + " 2D RPG interior workshop prop (front-slightly-above camera matching interiors-v1, NO ground patch, NO cast shadow): "
        "A HEAVY MEDIEVAL STONE BLACKSMITH FORGE HEARTH WITH CHIMNEY HOOD (forge_hearth, 2.4m wide): "
        "weathered dark-grey forged fieldstone masonry base with soot marks, heavy dark iron brackets, brick-lined archway hood rising into a chimney above, and an EMPTY DARK ASH-COVERED STONE FIREBED TROUGH in the center (NO coals, NO fire, NO glow inside!). "
        "Bottom of stone base sits flat and level. Generous 10% flat #FF00FF magenta margin on all 4 sides."
    ),
    (
        "forge_coals_yellow", "16:9", "1K", [],
        STYLE + " ISOLATED PILE OF GLOWING YELLOW-HOT BLACKSMITH FORGE COALS (forge_coals_yellow, front-slightly-above interior camera): "
        "a low compact mound of jagged charred black charcoal chunks burning intensely BRIGHT YELLOW-ORANGE-WHITE in the crevices and core, ready to sit inside an empty stone forge trough. "
        "NO stone hearth, NO chimney, NO smoke cloud, NO ground shadow. Generous 15% flat #FF00FF magenta margin on all 4 sides."
    ),
    (
        "anvil", "1:1", "1K", [],
        STYLE + " ISOLATED MEDIEVAL BLACKSMITH ANVIL ON A STOUT OAK STUMP (anvil, front-slightly-above interior camera, NO ground patch, NO cast shadow): "
        "a heavy weathered dark-grey forged iron blacksmith anvil with its pointed tapered horn pointing strictly to the RIGHT, flat scarred working face on top, bolted with iron straps onto a thick rough-hewn weathered oak tree-stump base. "
        "Generous 12% flat #FF00FF magenta margin on all 4 sides."
    ),
]

for key, aspect, size, refs, prompt in JOBS:
    out = SRC / f"{key}.png"
    if out.exists():
        print(f"SKIP existing {out.name}")
        continue
    generate_image(prompt=prompt, out_path=out, ref_paths=refs, aspect_ratio=aspect, image_size=size)

print("ALL 8 SMITH PROBE RAW SHEETS (16 ASSETS) GENERATED!")
