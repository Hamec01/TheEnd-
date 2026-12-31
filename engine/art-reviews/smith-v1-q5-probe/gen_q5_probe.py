"""Generate the 9 Queue 5 Library Probe parts (1 detail per image, >=15% #FF00FF margin, 6 parallel workers)."""
from __future__ import annotations

import concurrent.futures
import sys
import threading
from pathlib import Path

sys.path.insert(0, r"C:\theend\engine\art-reviews\telfaren-gemini")
import gen_image_api as api  # noqa: E402

SRC = Path(r"C:\theend\engine\art-reviews\smith-v1-q5-probe\sources")
REF_AXE = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\axes_fantasy_0.png")
REF_MACE = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\arsenal_morningstar_0.png")
REF_SPEAR = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\weapons_1.png")
REF_SW0 = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\swords_fantasy_0.png")

LOCK = threading.Lock()
_orig_load, _orig_save = api.load_spend, api.save_spend
api.load_spend = lambda: (LOCK.acquire(), res := _orig_load(), LOCK.release())[1]  # type: ignore


def _locked_save(d):
    with LOCK:
        return _orig_save(d)


api.save_spend = _locked_save

STYLE = (
    "Match the EXACT 2D game art style of the reference weapon images: "
    "clean smooth bold dark charcoal-brown outer ink outline with crisp painterly dark-fantasy shading inside. "
    "BRIGHT neutral forged grey steel (medium-light steel grey ~150/255, NO blue tint, NO yellow tint, NO pure white glare). "
    "Freshly forged blacksmith work: subtle hammer sheen allowed, ZERO chips, ZERO cracks, ZERO notches, ZERO rust, ZERO blood. "
    "Light from top-left. Strictly flat straight-on side view, NO perspective tilt. "
    "Single isolated item centered with AT LEAST 15% empty solid bright magenta #FF00FF margin on all four sides "
    "(nothing touching or cropped by any edge, NO white frame, NO shadow, NO text)."
)

JOBS = [
    ("haft_long_ash.png", "9:16", [REF_SPEAR, REF_AXE],
     f"{STYLE} Draw ONLY a straight vertical two-handed wooden POLEARM HAFT/SHAFT (haft_long_ash) — NO axe head, NO spearhead, NO iron butt cap! "
     "Straight cylindrical pale warm-tan ash wood shaft of even thickness, clean wood grain, strictly flat horizontal top and bottom ends, plain unadorned upper section."),
    ("axe_sekira.png", "1:1", [REF_AXE],
     f"{STYLE} Draw ONLY the forged neutral-grey steel BATTLE-AXE BLADE HEAD (axe_sekira) facing RIGHT — NO wooden shaft, NO collar/socket, NO back spike! "
     "Left side ends cleanly in a flat straight vertical steel mounting tang/neck; flares dramatically to the RIGHT into a wide sweeping curved sekira battle-axe crescent blade with deep curved upper and lower cutouts and a crisp bright beveled cutting edge."),
    ("hammer_square.png", "1:1", [REF_AXE, REF_SW0],
     f"{STYLE} Draw ONLY a medieval forged neutral-grey steel WARHAMMER HEAD facing RIGHT — NO wooden shaft, NO collar, NO back spike! "
     "Left side ends cleanly in a flat straight vertical mounting neck, extending RIGHT along a sturdy tapered steel neck to a compact chunky square-faced beveled forged steel hammer head."),
    ("back_spike_down.png", "1:1", [REF_AXE, REF_SW0],
     f"{STYLE} Draw ONLY a forged neutral-grey steel WARHAMMER/POLEAXE BACK-SPIKE BEAK (back_spike_down, клевец) pointing LEFT — NO wooden shaft, NO collar, NO axe blade! "
     "Right side ends cleanly in a flat straight vertical mounting neck; curves gracefully to the LEFT and downward into a fierce faceted armor-piercing crow's-beak spike."),
    ("top_spike_short.png", "1:1", [REF_SPEAR, REF_SW0],
     f"{STYLE} Draw ONLY a short stout forged neutral-grey steel POLEARM TOP SPIKE (top_spike_short) pointing straight UP — NO shaft, NO axe blade! "
     "Compact four-sided diamond-faceted pyramid/obelisk steel thrusting spike with a flat horizontal bottom mounting base."),
    ("collar_plain.png", "1:1", [REF_AXE, REF_SW0],
     f"{STYLE} Draw ONLY a plain sturdy forged neutral-grey steel POLEARM SOCKET COLLAR/BAND (collar_plain) — NO wooden shaft, NO axe blade, NO spikes! "
     "Solid vertical rectangular-cylindrical forged steel sleeve/langet collar with beveled top/bottom rims and two subtle iron rivets, clean bright neutral steel."),
    ("mace_morningstar.png", "1:1", [REF_MACE],
     f"{STYLE} Draw ONLY the forged neutral-grey steel MORNINGSTAR HEAD WITH INTEGRATED SOCKET (mace_morningstar) pointing straight UP — NO wooden shaft below the socket! "
     "Chunky forged neutral-grey steel sphere studded with large bold symmetrical four-sided steel spikes (like reference, pure neutral-grey steel with NO gold rings), mounted seamlessly onto a solid vertical steel sleeve socket at the bottom."),
    ("spear_leaf.png", "9:16", [REF_SPEAR],
     f"{STYLE} Draw ONLY the forged neutral-grey steel LEAF-SHAPED SPEARHEAD WITH INTEGRATED SOCKET (spear_leaf) pointing straight UP — NO wooden shaft below the socket! "
     "Broad graceful leaf-shaped double-edged steel spearhead with crisp central diamond ridge (matching reference proportions), tapering cleanly into a sturdy vertical forged steel mounting socket at the bottom."),
    ("arrow_bodkin.png", "9:16", [REF_SPEAR, REF_SW0],
     f"{STYLE} Draw ONLY a medieval armor-piercing forged neutral-grey steel BODKIN ARROWHEAD (arrow_bodkin) pointing straight UP — NO wooden arrow shaft, NO feathers! "
     "Sleek four-sided diamond-faceted steel bodkin spike tapering sharply to a piercing needle point, with a clean cylindrical forged steel socket collar at the bottom."),
]


def run_one(job):
    fname, aspect, refs, prompt = job
    out = SRC / fname
    if out.exists():
        return fname, True, "SKIP"
    try:
        api.generate_image(prompt=prompt, out_path=out, ref_paths=refs, aspect_ratio=aspect, image_size="1K")
        return fname, True, "OK"
    except Exception as e:
        return fname, False, str(e)


def main() -> None:
    SRC.mkdir(parents=True, exist_ok=True)
    ok_cnt = 0
    fails = []
    with concurrent.futures.ThreadPoolExecutor(max_workers=6) as ex:
        for fut in concurrent.futures.as_completed([ex.submit(run_one, j) for j in JOBS]):
            fname, ok, msg = fut.result()
            if ok:
                ok_cnt += 1
                print(f"[{ok_cnt}/{len(JOBS)}] {fname:24s} {msg}", flush=True)
            else:
                fails.append((fname, msg))
                print(f"[FAIL] {fname:24s} {msg}", flush=True)
    print(f"\nDONE: {ok_cnt}/{len(JOBS)} ok | fails={len(fails)}")
    if fails:
        sys.exit(1)


if __name__ == "__main__":
    main()
