"""Regenerate all 4 smith-v1 probe armor parts strictly matching Asset Composer chibi armor style (armor_fantasy_2 / armor_fantasy_3)."""
from __future__ import annotations

import concurrent.futures
import subprocess
import sys
from pathlib import Path

GEN = Path(r"C:\theend\engine\art-reviews\telfaren-gemini\gen_image_api.py")
SRC = Path(r"C:\theend\engine\art-reviews\smith-v1-probe\sources")
REF2 = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\armor_fantasy_2.png")
REF3 = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\armor_fantasy_3.png")

STYLE = (
    "Match the EXACT 2D game art style of the reference images: clean bold dark ink outlines "
    "(dark charcoal-brown contour around every plate, edge, and strap), crisp stylized painted shading, "
    "stout chubby 3/4-right chibi torso proportions, readable bold shapes. "
    "NOT photorealistic, NOT thin/tall human torso, NOT noisy texture. "
    "Main steel is strictly neutral forged grey (no blue/yellow cast, no pure white glare). "
    "Solid flat bright magenta #FF00FF background filling the entire canvas to all four edges "
    "(NO white frame, NO border, NO drop shadow, NO text)."
)

JOBS = [
    (
        "cuirass_plain_v3.png",
        [REF2, REF3],
        f"{STYLE} "
        "Draw ONLY the bare steel cuirass torso (cuirass_plain) for a 3/4-right chibi character, "
        "matching the exact stout rounded-bottom silhouette, collar opening, and camera angle of reference 1 (armor_fantasy_2) "
        "and reference 2 (armor_fantasy_3). "
        "IMPORTANT: NO shoulder pauldrons, NO cape, NO scarf, NO waist belt, NO chest emblem — leave the shoulders bare/smooth "
        "with short dark charcoal-grey padded arm sleeves/openings and leave the waist smooth so separate modular pauldrons, "
        "belt, and chest crest can snap cleanly on top. "
        "Simple forged neutral-grey steel breastplate with subtle center ridge, beveled collar rim, and short rounded steel lower waist rim. "
        "Centered cleanly with generous magenta #FF00FF margin all around.",
    ),
    (
        "pauldrons_layers_v3.png",
        [REF2, REF3],
        f"{STYLE} "
        "Draw ONLY a matching pair of layered 3-plate forged neutral-grey steel shoulder pauldrons (pauldrons_layers) "
        "floating in their exact 3/4-right chibi wearing positions (empty magenta space between them where the chest goes — NO cuirass, NO collar, NO belt, NO cape!). "
        "Match the exact asymmetric 3/4-right perspective and bold ink-outlined painted style of the shoulder pauldrons in reference 1 (armor_fantasy_2) and reference 2 (armor_fantasy_3): "
        "the left (near-side) pauldron is larger and angled outward with 3 overlapping forged grey steel lames and rivets; "
        "the right (far-side) pauldron is smaller and foreshortened on the far shoulder. "
        "Pure neutral forged grey steel only (no gold trim). Centered with generous magenta #FF00FF margin.",
    ),
    (
        "belt_wide_v3.png",
        [REF3, REF2],
        f"{STYLE} "
        "Draw ONLY a wide curved chibi waist belt (belt_wide) in 3/4-right perspective, floating alone on solid magenta #FF00FF "
        "(NO cuirass, NO armor plates, NO torso above or below it!). "
        "Match the exact stout curved waist shape, thickness, and bold dark-ink painted style of the leather waist belt at the bottom of reference 1 (armor_fantasy_3): "
        "thick dark worn brown leather strap curving around a chubby 3/4-right chibi waist, with a sturdy chunky rectangular forged neutral-grey steel buckle "
        "slightly right of center (matching the 3/4-right torso midline) and small iron rivets. "
        "Centered with generous magenta #FF00FF margin.",
    ),
    (
        "crest_wolf_v3.png",
        [REF2, REF3],
        f"{STYLE} "
        "Draw ONLY a small sculpted wolf-head armor chest crest/medallion (crest_wolf) facing 3/4-right, "
        "floating alone on solid magenta #FF00FF (NO cuirass, NO armor behind it!). "
        "Match the crisp bold dark-ink outlined painted style of the metal details and clasps in the reference images: "
        "fierce relief-forged neutral-grey steel wolf head mounted on a compact shield-shaped dark iron backing with subtle warm gold outer trim rim. "
        "Clean readable silhouette that looks native when placed on the chest of a chibi cuirass. Centered with generous magenta #FF00FF margin.",
    ),
]


def run_job(fname: str, refs: list[Path], prompt: str) -> tuple[str, int, str]:
    out = SRC / fname
    cmd = [sys.executable, str(GEN), "--out", str(out), "--aspect", "1:1", "--size", "1K", "--prompt", prompt]
    for r in refs:
        cmd.extend(["--ref", str(r)])
    p = subprocess.run(cmd, capture_output=True, text=True)
    return fname, p.returncode, (p.stdout + "\n" + p.stderr).strip()


def main() -> None:
    with concurrent.futures.ThreadPoolExecutor(max_workers=4) as ex:
        futs = [ex.submit(run_job, *j) for j in JOBS]
        for f in concurrent.futures.as_completed(futs):
            fname, rc, out = f.result()
            print(f"[{fname}] RC={rc}\n{out}\n")


if __name__ == "__main__":
    main()
