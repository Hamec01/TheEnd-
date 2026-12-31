"""Generate the 7 single-item probe fix sources (1 detail per image, >=10% empty magenta margin on all sides)."""
from __future__ import annotations

import subprocess
import sys
from pathlib import Path

GEN = Path(r"C:\theend\engine\art-reviews\telfaren-gemini\gen_image_api.py")
SRC = Path(r"C:\theend\engine\art-reviews\smith-v1-probe\sources")
REF_SW0 = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\swords_fantasy_0.png")
REF_SW1 = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\swords_fantasy_1.png")
REF_HEARTH = Path(r"C:\theend\engine\assets\interiors-v1\hearth.png")
REF_ANVIL = SRC / "anvil.png"

SWORD_STYLE = (
    "Match the EXACT 2D game art style of the reference sword images: "
    "bold clean dark charcoal-brown outer ink outline (matching the outline weight of the reference swords) "
    "with crisp painterly dark-fantasy metal shading inside. "
    "BRIGHT neutral forged grey steel (medium-light steel grey, NO blue tint, NO yellow tint, NO pure white blowouts). "
    "Brand-new freshly forged blacksmith work: subtle hammer sheen allowed, ZERO chips, ZERO cracks, ZERO notches, ZERO rust, ZERO blood. "
    "Light from top-left. Strictly flat straight-on side view, NO perspective tilt. "
    "Single isolated item centered with AT LEAST 15% empty solid bright magenta #FF00FF margin on all four sides "
    "(nothing touching or cropped by any edge, NO white frame, NO shadow, NO text)."
)

JOBS = [
    (
        "blade_arming_v2.png",
        "9:16",
        [REF_SW1, REF_SW0],
        f"{SWORD_STYLE} "
        "Draw ONLY a single straight medieval arming sword BLADE (blade_arming), pointing strictly straight UP. "
        "NO guard, NO crossguard, NO grip, NO pommel — just the steel blade ending cleanly at a flat horizontal shoulder at the bottom! "
        "Slender, well-proportioned double-edged blade (narrow, NOT a wide slab/plank!), gently tapering smoothly from the flat bottom shoulder up to a crisp spear-point tip, "
        "with a clean central fuller groove and crisp beveled edges. Smooth intact freshly-forged edges with zero nicks.",
    ),
    (
        "blade_sabre_v2.png",
        "9:16",
        [REF_SW1, REF_SW0],
        f"{SWORD_STYLE} "
        "Draw ONLY a single true cavalry SABRE BLADE (blade_sabre), pointing UP. "
        "NO guard, NO crossguard, NO grip, NO pommel — just the steel blade ending at a flat horizontal shoulder at the bottom! "
        "Narrow, even-width single-edged blade (does NOT flare wide near the tip!), starting strictly vertical and straight for the bottom quarter, "
        "then sweeping in a graceful smooth single-edged curve to a sleek sharp point at the top, with a narrow fuller along the spine. "
        "Smooth intact freshly-forged edge with zero notches.",
    ),
    (
        "guard_bar_v2.png",
        "1:1",
        [REF_SW0, REF_SW1],
        f"{SWORD_STYLE} "
        "Draw ONLY a single symmetrical medieval forged steel BAR CROSSGUARD (guard_bar), horizontal across the center of the image. "
        "NO blade above, NO grip or handle below! "
        "Simple sturdy forged neutral-grey steel bar: BOTH left and right ends are symmetrically rounded and finished (with generous 20% empty magenta space beyond both ends so NOTHING is cut off!). "
        "Thick solid rectangular central collar/hub in the middle (tall enough to hide blade and hilt joints). "
        "Clean freshly-forged steel with ZERO cracks, ZERO chips, ZERO notches.",
    ),
    (
        "guard_dragon_v2.png",
        "1:1",
        [REF_SW1, REF_SW0],
        f"{SWORD_STYLE} "
        "Draw ONLY a single unique winged DRAGON CROSSGUARD (guard_dragon), horizontal across the center of the image. "
        "NO blade above, NO grip or handle below! "
        "Symmetrical sculpted forged neutral-grey steel bat/dragon wings spreading cleanly to left and right (BOTH wings 100% complete with 20% empty magenta margin beyond both wingtips!), "
        "meeting at a solid sculpted dragon-head/shield central hub with subtle decorative peak going slightly upward. "
        "CRITICAL: the bottom edge of the central hub MUST end cleanly and horizontally — NO dragon tail, NO hanging ornament, NOTHING dangling below the hub so a sword grip fits cleanly underneath! "
        "Bright neutral-grey forged steel main body with WARM YELLOW-GOLD trim along the wing edges and ridges (warm gold, NOT orange/copper!).",
    ),
    (
        "guard_sabre_bow_v2.png",
        "1:1",
        [REF_SW0, REF_SW1],
        f"{SWORD_STYLE} "
        "Draw ONLY a single forged steel SABRE KNUCKLE-BOW GUARD (guard_sabre_bow), floating alone on solid magenta #FF00FF. "
        "NO blade above, NO wooden/leather grip inside! "
        "Horizontal crosspiece at the top with a thick solid central hub/ferrule collar (covering blade and hilt joints cleanly), "
        "a small curved rear quillon on the left, and a LONG graceful steel D-shaped knuckle-bow sweeping from the right side of the crosspiece "
        "all the way down on the right and curving back left at the bottom to form a generous tall open space for a 22 cm sword handle. "
        "Pure bright neutral-grey forged steel (no gold trim). At least 15% empty magenta margin on all four sides.",
    ),
    (
        "forge_hearth_v2.png",
        "1:1",
        [REF_HEARTH, REF_ANVIL],
        "Dark gritty adult medieval fantasy 2D RPG interior prop, painterly illustrated style matching the stonework and forged iron of reference 2 (the anvil), "
        "and matching the EXACT front-facing slightly top-down camera angle of reference 1 (interiors-v1/hearth.png): "
        "STRICTLY FRONT-FACING — the front base edge of the stone forge hearth is completely horizontal and parallel to the bottom of the image (NOT angled in isometric 3/4!). "
        "Draw a heavy medieval blacksmith STONE FORGE HEARTH: dark soot-stained grey stone blocks held together by heavy riveted iron bands, "
        "a wide open front-facing recessed stone coal trough/basin at waist height (EMPTY dark ash bed inside — NO fire and NO glowing coals, those are added separately!), "
        "an arched iron-strapped stone hood above, tapering up into a chimney with a FINISHED stone cap/rim at the top (NOT cut off!). "
        "Flat solid bright magenta #FF00FF background filling all four edges with at least 12% empty margin around the entire forge, NO ground patch, NO drop shadow, NO text.",
    ),
    (
        "forge_coals_yellow_v2.png",
        "16:9",
        [REF_ANVIL],
        "Dark gritty adult medieval fantasy 2D RPG prop, painterly illustrated style matching the reference. "
        "Strictly FRONT-FACING slightly top-down view (front edge horizontal, matching a front-facing blacksmith forge trough). "
        "Draw ONLY a wide mound/pile of hot blacksmith FORGE COALS (forge_coals_yellow) glowing intensely: "
        "about TWO-THIRDS of the entire coal pile is glowing bright incandescent yellow and hot golden-orange from within, "
        "with dark charred black coal chunks around the outer rim and scattered across the surface. "
        "NO hearth stones, NO bricks, NO tall flames, NO smoke — just the glowing yellow-hot coal mound itself. "
        "Solid flat bright magenta #FF00FF background with at least 15% empty margin on all four sides, NO shadow, NO text.",
    ),
]


def main() -> None:
    # Run sequentially so api_spend_log.json never races (7 fast 1K calls ~ 1.5 min total)
    for fname, aspect, refs, prompt in JOBS:
        out = SRC / fname
        cmd = [sys.executable, str(GEN), "--out", str(out), "--aspect", aspect, "--size", "1K", "--prompt", prompt]
        for r in refs:
            cmd.extend(["--ref", str(r)])
        print(f"=== Generating {fname} ({aspect}) ===", flush=True)
        p = subprocess.run(cmd, capture_output=True, text=True)
        print(p.stdout.strip(), flush=True)
        if p.returncode != 0:
            print("ERR:", p.stderr.strip(), flush=True)
            sys.exit(p.returncode)


if __name__ == "__main__":
    main()
