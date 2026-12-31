"""Generate 8 single-item fix sources:
- 3 probe hilts with full intact pommels & >=15% margin (hilt_leather_brown_v2, hilt_sabre_bent_v2, hilt_scale_v2)
- 5 warm clean-palette smithy stations matching interiors-v1/hearth.png, interiors-v1/table.png, matter-fire-v1/barrel.png
  (forge_hearth_v3, quench_water_v2, forge_bellows_v2, grindstone_v2, anvil_v2).
"""
from __future__ import annotations

import subprocess
import sys
from pathlib import Path

GEN = Path(r"C:\theend\engine\art-reviews\telfaren-gemini\gen_image_api.py")
PROBE_SRC = Path(r"C:\theend\engine\art-reviews\smith-v1-probe\sources")
Q1_SRC = Path(r"C:\theend\engine\art-reviews\smith-v1-q1\sources")

REF_SW0 = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\swords_fantasy_0.png")
REF_SW1 = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\swords_fantasy_1.png")
REF_HEARTH_GAME = Path(r"C:\theend\engine\assets\interiors-v1\hearth.png")
REF_TABLE_GAME = Path(r"C:\theend\engine\assets\interiors-v1\table.png")
REF_BARREL_GAME = Path(r"C:\theend\engine\assets\matter-fire-v1\barrel.png")

HILT_STYLE = (
    "Match the EXACT 2D game art style of the reference sword images: "
    "clean smooth bold dark charcoal-brown outer ink outline (zero jagged stair-steps) with crisp painterly shading inside. "
    "Neutral forged grey steel fittings (medium-light steel grey, NO blue/yellow tint, NO pure white glare). "
    "Light from top-left. Strictly straight-on flat side view, vertical straight UP. "
    "Draw ONLY the sword grip and pommel — NO crossguard, NO blade! "
    "CRITICAL: the ENTIRE pommel at the bottom MUST be 100% complete and uncropped with AT LEAST 20% empty solid bright magenta #FF00FF margin below the pommel and on all four sides "
    "(NO flat cut bottom, NO white frame, NO shadow, NO text)."
)

WOOD_STYLE = (
    "Match the EXACT warm, clean, readable 2D painted RPG style and color palette of the game reference furniture (table.png and barrel.png): "
    "WARM HONEY-BROWN oak wood with broad clean planks, calm smooth planes, crisp dark-brown wood grain, and only 2-3 clear marks — "
    "ZERO grey-brown grime, ZERO dense tiny scratch/crack noise, ZERO muddy dirt! "
    "Keep the EXACT silhouette and front-facing camera angle of reference 1 (our previous prop shape), only upgrading its wood color, cleanliness, and clarity to match the game's barrel and table. "
    "Light from top-left. Solid flat bright magenta #FF00FF background with AT LEAST 15% empty margin on all four sides, NO ground shadow, NO floor, NO text."
)

JOBS = [
    # --- 3 FULL-POMMEL PROBE HILTS ---
    (
        PROBE_SRC / "hilt_leather_brown_v2.png", "9:16", [REF_SW0, REF_SW1],
        f"{HILT_STYLE} "
        "Draw a sturdy medieval one-handed sword HILT (hilt_leather_brown): "
        "straight thick warm brown ribbed leather-wrapped grip at top (flat horizontal top edge where it enters a crossguard), "
        "ending in a COMPLETE, fully round beveled neutral-grey steel wheel/disc pommel at the bottom with a central peen rivet.",
    ),
    (
        PROBE_SRC / "hilt_sabre_bent_v2.png", "9:16", [REF_SW0, REF_SW1],
        f"{HILT_STYLE} "
        "Draw a medieval cavalry SABRE HILT (hilt_sabre_bent): "
        "top third vertical and straight (flat horizontal top edge), then curving smoothly slightly left into a thick dark-brown leather grip "
        "with subtle grip ridges, ending in a COMPLETE curved neutral-grey steel sabre cap/beak pommel curving gently forward at the bottom.",
    ),
    (
        PROBE_SRC / "hilt_scale_v2.png", "9:16", [REF_SW1, REF_SW0],
        f"{HILT_STYLE} "
        "Draw a unique DRAGON-SCALE SWORD HILT (hilt_scale): "
        "straight thick dark-grey overlapping dragon-scale wrapped grip (flat horizontal top edge), "
        "ending at the bottom in a COMPLETE ornate neutral-grey steel pommel with warm yellow-gold trim where three sculpted dragon claws "
        "wrap around an EMPTY circular metal bezel socket (NO gem inside — leave the round socket dark empty metal!).",
    ),
    # --- 5 CLEAN WARM-PALETTE SMITHY STATIONS ---
    (
        PROBE_SRC / "forge_hearth_v3.png", "1:1", [PROBE_SRC / "forge_hearth_v2.png", REF_HEARTH_GAME],
        "Keep the EXACT front-facing shape, wide open empty coal trough, iron bands, and finished chimney cap of reference 1 (forge_hearth_v2), "
        "but match the CLEAN, BRIGHTER stonework brightness and clarity of reference 2 (interiors-v1/hearth.png)! "
        "Use clean MEDIUM-LIGHT COOL-NEUTRAL GREY stone blocks (noticeably lighter than reference 1 — medium grey stone around brightness 95/255, NOT near-black!), "
        "larger cleaner dressed stone blocks with crisp readable mortar joints and calm surfaces (no muddy noise). "
        "Black soot ONLY inside the recessed coal bowl and directly under the dark inner arch! Heavy riveted iron straps in clean dark iron. "
        "Strictly front-facing horizontal base edge, EMPTY dark ash trough (NO fire, NO coals). "
        "Solid flat bright magenta #FF00FF background with >=12% empty margin on all four sides, NO floor, NO shadow, NO text.",
    ),
    (
        Q1_SRC / "quench_water_v2.png", "1:1", [REF_BARREL_GAME, Q1_SRC / "quench_water.png"],
        f"{WOOD_STYLE} "
        "Draw an open medieval oak QUENCHING WATER BARREL (quench_water) with the EXACT warm honey-brown wooden staves, clean plank shading, and riveted iron hoops of reference 1 (barrel.png), "
        "except open at the top and filled with clean cool blue-grey water with gentle ripples visible inside the wooden rim (as in reference 2). "
        "Front-facing slightly top-down camera.",
    ),
    (
        Q1_SRC / "forge_bellows_v2.png", "1:1", [Q1_SRC / "forge_bellows.png", REF_TABLE_GAME, REF_BARREL_GAME],
        f"{WOOD_STYLE} "
        "Draw the medieval blacksmith DOUBLE-WOODEN BELLOWS on timber stand with vertical pull-lever handle on the right and iron blast nozzle pointing left (exact silhouette & open inflated pose of reference 1), "
        "re-rendered in clean WARM HONEY-BROWN oak wood (matching table.png and barrel.png) with clean warm chestnut-brown pleated accordion leather and crisp dark iron rivets. "
        "Zero muddy dirt, zero tiny crack noise.",
    ),
    (
        Q1_SRC / "grindstone_v2.png", "1:1", [Q1_SRC / "grindstone.png", REF_TABLE_GAME, REF_BARREL_GAME],
        f"{WOOD_STYLE} "
        "Draw the medieval blacksmith PEDAL GRINDSTONE on wooden trough frame with iron axle crank and foot pedal (exact silhouette & angle of reference 1), "
        "re-rendered with clean WARM HONEY-BROWN oak timber frame (matching table.png and barrel.png) and a clean light warm-grey circular sandstone sharpening wheel. "
        "Zero muddy dirt, zero tiny scratch noise.",
    ),
    (
        PROBE_SRC / "anvil_v2.png", "1:1", [PROBE_SRC / "anvil.png", REF_TABLE_GAME, REF_BARREL_GAME],
        f"{WOOD_STYLE} "
        "Draw the medieval blacksmith ANVIL ON A SHORT OAK STUMP (exact steel anvil head pointing right and short stout tree-stump shape of reference 1), "
        "with a clean medium-light forged steel anvil head resting on a clean WARM HONEY-BROWN oak wooden stump (matching the warm honey-brown wood color and clean bark planes of table.png and barrel.png, NOT grey-brown muddy wood!). "
        "Short sturdy stump so the whole anvil+stump is compact and stout.",
    ),
]


def main() -> None:
    for out, aspect, refs, prompt in JOBS:
        out.parent.mkdir(parents=True, exist_ok=True)
        cmd = [sys.executable, str(GEN), "--out", str(out), "--aspect", aspect, "--size", "1K", "--prompt", prompt]
        for r in refs:
            cmd.extend(["--ref", str(r)])
        print(f"=== Generating {out.name} ({aspect}) ===", flush=True)
        p = subprocess.run(cmd, capture_output=True, text=True)
        print(p.stdout.strip(), flush=True)
        if p.returncode != 0:
            print("ERR:", p.stderr.strip(), flush=True)
            sys.exit(p.returncode)


if __name__ == "__main__":
    main()
