"""Generate the 10 single-item Queue 1 sources (7 blanks/scrap + 3 smithy stations) via Gemini API, >=15% margin each."""
from __future__ import annotations

import subprocess
import sys
from pathlib import Path

GEN = Path(r"C:\theend\engine\art-reviews\telfaren-gemini\gen_image_api.py")
SRC = Path(r"C:\theend\engine\art-reviews\smith-v1-q1\sources")
REF_BLADE = Path(r"C:\theend\engine\art-reviews\smith-v1-probe\sources\blade_arming_v2.png")
REF_HEARTH = Path(r"C:\theend\engine\art-reviews\smith-v1-probe\sources\forge_hearth_v2.png")
REF_ANVIL = Path(r"C:\theend\engine\art-reviews\smith-v1-probe\sources\anvil.png")
REF_TABLE = Path(r"C:\theend\engine\assets\interiors-v1\table.png")

BLANK_STYLE = (
    "Match the EXACT 2D game art style of the reference blade image: "
    "bold clean dark charcoal-brown outer ink outline with painterly dark-fantasy forged metal shading inside. "
    "BRIGHT neutral forged grey steel (medium-light neutral grey, NO blue tint, NO yellow tint, NO pure white blowouts). "
    "Light from top-left. Strictly flat straight-on side view standing vertically straight UP. "
    "Single isolated item centered with AT LEAST 15% empty solid bright magenta #FF00FF margin on all four sides "
    "(NO white frame, NO shadow, NO text, NO guard, NO handle)."
)

PROP_STYLE = (
    "Dark gritty adult medieval fantasy 2D RPG interior prop, painterly illustrated style matching the stone/iron/wood rendering of the references. "
    "Camera: strictly FRONT-FACING, slightly top-down (matching interiors-v1/table.png and the front-facing hearth — front base edge strictly horizontal, NOT angled in isometric 3/4!). "
    "Light from top-left. Single isolated item centered with AT LEAST 15% empty solid bright magenta #FF00FF margin on all four sides "
    "(NO ground patch, NO floor, NO drop shadow, NO text)."
)

JOBS = [
    # --- PART 6: 7 BLANKS & SCRAP (standing vertically, 9:16) ---
    (
        "blank_bar.png", "9:16", [REF_BLADE],
        f"{BLANK_STYLE} "
        "Draw a raw blacksmith forged steel BILLET BAR (blank_bar) standing vertically straight UP: "
        "a thick rectangular forged neutral-grey steel ingot bar (about 40% as tall as a sword blade) with slightly rounded forged corners, "
        "subtle hammer facets, and a short narrow steel tang stub at the bottom for gripping with blacksmith tongs.",
    ),
    (
        "blank_drawn.png", "9:16", [REF_BLADE],
        f"{BLANK_STYLE} "
        "Draw a DRAWN-OUT steel forging billet (blank_drawn) standing vertically straight UP: "
        "longer and slightly flatter than a raw bar (about 65% of sword length), hammered out with visible circular hammer peen dimples "
        "and slightly irregular hand-forged edges, tapering subtly toward a blunt rounded top, with a narrow tang stub at the bottom.",
    ),
    (
        "blank_rough.png", "9:16", [REF_BLADE],
        f"{BLANK_STYLE} "
        "Draw a ROUGH-FORGED unfinished sword blade blank (blank_rough) standing vertically straight UP: "
        "recognizably sword-shaped (~80 cm long) with a rough blunt point and thick unsharpened bevels, "
        "matte dull grey forged steel with hammer marks and NO polished shine and NO sharp shiny edge yet, straight flat bottom shoulder.",
    ),
    (
        "blank_folded.png", "9:16", [REF_BLADE],
        f"{BLANK_STYLE} "
        "Draw a FOLDED-IN-HALF steel forging billet (blank_folded) standing vertically straight UP: "
        "a thick forged steel bar folded lengthwise back over itself with a clear dark vertical forge-weld seam line running down the side "
        "and a rounded folded loop at the top end, subtle hammer marks, narrow tang stub at the bottom.",
    ),
    (
        "scrap_bent.png", "9:16", [REF_BLADE],
        f"{BLANK_STYLE} "
        "Draw a RUINED BENT & TWISTED rough-forged steel blade scrap (scrap_bent) standing vertically: "
        "a rough dull grey unfinished sword blade that is badly warped, bent sideways in an ugly S-kink and twisted in the middle, "
        "uneven hammered thickness, clearly a failed forging.",
    ),
    (
        "scrap_cracked.png", "9:16", [REF_BLADE],
        f"{BLANK_STYLE} "
        "Draw a RUINED CRACKED rough-forged steel blade scrap (scrap_cracked) standing vertically straight UP: "
        "a rough dull grey unfinished sword blade split by several deep jagged dark quench cracks running across the blade "
        "and a broken chipped corner near the upper edge, clearly ruined during quenching.",
    ),
    (
        "scrap_burnt.png", "9:16", [REF_BLADE],
        f"{BLANK_STYLE} "
        "Draw a RUINED OVERHEATED BURNT steel blade scrap (scrap_burnt) standing vertically straight UP: "
        "a rough unfinished sword blade ruined in the forge fire — dark charred black-grey pitted/spongy slag surface, "
        "heavy flaking black forge scale, and a melted sagging blistered upper edge (NO glowing fire, cold ruined burnt metal).",
    ),
    # --- PART 8 (QUEUE 1): 3 SMITHY STATIONS (front-facing, 1:1) ---
    (
        "quench_water.png", "1:1", [REF_ANVIL, REF_TABLE],
        f"{PROP_STYLE} "
        "Draw a medieval blacksmith QUENCHING WATER BARREL (quench_water): "
        "a sturdy round dark oak wooden barrel bound with three heavy riveted wrought-iron hoops, "
        "open at the top showing clear cool dark-blue-grey water inside with subtle surface ripples and damp dark wood rim. "
        "Strictly front-facing slightly top-down view so the water surface inside the top is clearly visible.",
    ),
    (
        "forge_bellows.png", "1:1", [REF_HEARTH, REF_ANVIL],
        f"{PROP_STYLE} "
        "Draw a heavy medieval blacksmith DOUBLE-WOODEN BELLOWS (forge_bellows) mounted on a sturdy timber stand with a vertical wooden pull-lever handle on the right side: "
        "dark oak wooden teardrop-shaped boards, thick weathered brown pleated accordion leather sides studded with iron tacks, "
        "and a short iron blast nozzle pointing left toward the forge. Drawn fully inflated/open, side-front profile view.",
    ),
    (
        "grindstone.png", "1:1", [REF_ANVIL, REF_TABLE],
        f"{PROP_STYLE} "
        "Draw a medieval blacksmith PEDAL GRINDSTONE (grindstone): "
        "a large thick circular pale-grey sandstone sharpening wheel mounted upright in a sturdy dark oak wooden trough frame, "
        "with an iron axle crank and a wooden foot-treadle pedal underneath, front-3/4 slightly top-down view with the flat face of the round stone wheel clearly visible so it can spin.",
    ),
]


def main() -> None:
    SRC.mkdir(parents=True, exist_ok=True)
    for fname, aspect, refs, prompt in JOBS:
        out = SRC / fname
        if out.exists():
            print(f"[SKIP] {fname} already exists")
            continue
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
