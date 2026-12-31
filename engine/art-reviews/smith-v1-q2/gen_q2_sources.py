"""Generate all 47 remaining Queue 2 standard sword parts (15 blades + 16 guards + 16 hilts),
1 detail per image, >=15% empty #FF00FF margin, using 6 thread-safe parallel workers."""
from __future__ import annotations

import concurrent.futures
import sys
import threading
from pathlib import Path

sys.path.insert(0, r"C:\theend\engine\art-reviews\telfaren-gemini")
import gen_image_api as api  # noqa: E402

SRC = Path(r"C:\theend\engine\art-reviews\smith-v1-q2\sources")
REF_SW0 = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\swords_fantasy_0.png")
REF_SW1 = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\swords_fantasy_1.png")
REF_BLADE = Path(r"C:\theend\engine\art-reviews\smith-v1-probe\sources\blade_arming_v2.png")
REF_GUARD = Path(r"C:\theend\engine\art-reviews\smith-v1-probe\sources\guard_bar_v2.png")
REF_HILT = Path(r"C:\theend\engine\art-reviews\smith-v1-probe\sources\hilt_leather_brown_v2.png")

LOCK = threading.Lock()
_orig_load = api.load_spend
_orig_save = api.save_spend


def _locked_load():
    with LOCK:
        return _orig_load()


def _locked_save(d):
    with LOCK:
        return _orig_save(d)


api.load_spend = _locked_load
api.save_spend = _locked_save

BASE_STYLE = (
    "Match the EXACT 2D game art style of the reference sword images: "
    "clean smooth bold dark charcoal-brown outer ink outline (matching swords_fantasy) with crisp painterly dark-fantasy metal shading inside. "
    "BRIGHT neutral forged grey steel (medium-light steel grey ~150/255, NO blue tint, NO yellow tint, NO pure white glare). "
    "Freshly forged blacksmith work: subtle hammer sheen allowed, ZERO chips, ZERO cracks, ZERO notches, ZERO rust, ZERO blood. "
    "Light from top-left. Strictly flat straight-on side view, NO perspective tilt. "
    "Single isolated item centered with AT LEAST 15% empty solid bright magenta #FF00FF margin on all four sides "
    "(nothing touching or cropped by any edge, NO white frame, NO shadow, NO text)."
)

BLADE_PRE = (
    f"{BASE_STYLE} "
    "Draw ONLY a single sword BLADE standing vertically straight UP — NO crossguard, NO grip, NO pommel, ending cleanly at a flat horizontal shoulder at the bottom! "
    "Chunky readable chibi RPG proportions (substantial broad steel blade, NOT a thin needle, clearly readable at small game size!). "
    "The bottom quarter of the blade stands strictly vertical and straight on the center axis. "
)

GUARD_PRE = (
    f"{BASE_STYLE} "
    "Draw ONLY a single sword CROSSGUARD horizontal across the center — NO blade above, NO grip or handle below! "
    "MUST have a thick, sturdy, solid forged steel central hub/collar seamlessly integrated into the guard's own metal (tall and wide enough to hide blade & hilt joints). "
    "Bottom of the central hub ends cleanly so a sword grip fits underneath. "
)

HILT_PRE = (
    f"{BASE_STYLE} "
    "Draw ONLY a single sword HILT (grip + pommel together) standing vertically straight UP — NO crossguard, NO blade! "
    "Flat horizontal top edge where it meets the crossguard; top quarter stands straight on the vertical axis. "
    "CRITICAL: the ENTIRE pommel at the bottom MUST be 100% complete and uncropped with AT LEAST 20% empty magenta margin below it! "
)

JOBS: list[tuple[str, str, list[Path], str]] = [
    # --- 15 STANDARD BLADES (9:16) ---
    ("blade_short_plain.png", "9:16", [REF_SW0, REF_BLADE],
     BLADE_PRE + "Short sturdy straight double-edged blade (45 cm), broad chunky silhouette, NO fuller groove, clean central diamond ridge tapering to a strong point."),
    ("blade_long.png", "9:16", [REF_SW1, REF_BLADE],
     BLADE_PRE + "Long straight double-edged longsword blade (90 cm), broad solid base tapering gracefully to a sharp point, narrow central fuller running two-thirds up."),
    ("blade_gladius.png", "9:16", [REF_SW0, REF_BLADE],
     BLADE_PRE + "Short leaf-shaped Roman/fantasy gladius blade (50 cm), broadens gently into a leaf waist then tapers sharply to an acute stabbing tip, crisp central ridge."),
    ("blade_broad.png", "9:16", [REF_SW0, REF_BLADE],
     BLADE_PRE + "Wide heavy chopping broadsword blade (75 cm), broad parallel double edges staying wide all the way up to a rounded/blunt spatula-like tip, wide central fuller."),
    ("blade_narrow_thrust.png", "9:16", [REF_SW1, REF_BLADE],
     BLADE_PRE + "Slender faceted thrusting sword blade (85 cm), crisp four-sided diamond cross-section with bright faceted ridge down the center, NO fuller, tapering to a needle point."),
    ("blade_cutlass.png", "9:16", [REF_SW0, REF_BLADE],
     BLADE_PRE + "Short heavy maritime cutlass blade (60 cm), broad single-edged curved chopper curving smoothly right, thick spine on left, clipped-back sharp tip."),
    ("blade_backsword.png", "9:16", [REF_SW1, REF_BLADE],
     BLADE_PRE + "Heavy straight cavalry backsword blade (80 cm), single-edged with a thick strictly straight spine along the left and a wide sharp cutting edge on the right curving up to the tip."),
    ("blade_messer.png", "9:16", [REF_SW0, REF_BLADE],
     BLADE_PRE + "Big single-edged Kriegsmesser knife-sword blade (65 cm), wide stout blade with straight spine on left and an angled clipped-point diagonal bevel at the top tip."),
    ("blade_dagger.png", "9:16", [REF_SW0, REF_BLADE],
     BLADE_PRE + "Short chunky double-edged medieval dagger blade (28 cm), broad triangular base tapering quickly to a fierce sharp point, strong central diamond ridge."),
    ("blade_knife.png", "9:16", [REF_SW0, REF_BLADE],
     BLADE_PRE + "Short stout single-edged utility/combat knife blade (22 cm), straight thick spine on left, broad belly cutting edge on right curving cleanly to a sharp tip."),
    ("blade_seax.png", "9:16", [REF_SW0, REF_BLADE],
     BLADE_PRE + "Norse broken-back seax blade (40 cm), straight cutting edge on right, spine on left goes straight then breaks sharply at a steep diagonal angle down to the point."),
    ("blade_yatagan.png", "9:16", [REF_SW1, REF_BLADE],
     BLADE_PRE + "Distinctive single-edged yatagan blade (65 cm), graceful recurve double S-curve (curves slightly forward/right at middle then sweeps back to an upturned sharp tip)."),
    ("blade_great_plain.png", "9:16", [REF_SW1, REF_BLADE],
     BLADE_PRE + "Massive straight two-handed greatsword blade (115 cm), imposing broad double-edged blade with deep central fuller and clean long taper to a strong point."),
    ("blade_great_heavy.png", "9:16", [REF_SW0, REF_BLADE],
     BLADE_PRE + "Massive extra-wide heavy executioner/buster greatsword blade (105 cm), huge broad flat steel planes with bold beveled edges and heavy broad triangular tip."),
    ("blade_estoc.png", "9:16", [REF_SW1, REF_BLADE],
     BLADE_PRE + "Long two-handed faceted estoc thrusting blade (120 cm), slender rigid diamond-faceted armor-piercing spike tapering evenly to a sharp piercing tip, NO fuller."),

    # --- 16 STANDARD GUARDS (1:1) ---
    ("guard_bar_round.png", "1:1", [REF_GUARD, REF_SW0],
     GUARD_PRE + "Straight forged neutral-grey steel crossguard bar whose left and right tips end in chunky solid round steel balls/knobs, thick solid central hub."),
    ("guard_bar_flare.png", "1:1", [REF_GUARD, REF_SW0],
     GUARD_PRE + "Straight forged neutral-grey steel crossguard whose left and right arms flare outward into broad flat fan-shaped/flared ends, thick solid central hub."),
    ("guard_down.png", "1:1", [REF_GUARD, REF_SW0],
     GUARD_PRE + "Forged neutral-grey steel crossguard whose left and right quillons droop downward at ~30 degrees toward the grip (classic Viking/medieval downturned guard), solid central hub, open center below hub."),
    ("guard_up.png", "1:1", [REF_GUARD, REF_SW0],
     GUARD_PRE + "Forged neutral-grey steel crossguard whose left and right quillons sweep gracefully upward toward the blade (U-shaped upturned guard), solid central hub."),
    ("guard_s_curve.png", "1:1", [REF_GUARD, REF_SW0],
     GUARD_PRE + "Forged neutral-grey steel S-curved crossguard: left quillon curves gracefully upward toward the blade, right quillon curves downward toward the hilt, thick solid central hub."),
    ("guard_disc.png", "1:1", [REF_GUARD, REF_SW0],
     GUARD_PRE + "Compact round flat tsuba-style forged steel disc guard seen strictly edge-on/side-view: thick horizontal steel disc plate with beveled rim and sturdy integrated central hub collar."),
    ("guard_oval_small.png", "1:1", [REF_GUARD, REF_SW0],
     GUARD_PRE + "Small compact forged steel oval guard for a knife or dagger: short stout rounded oval crosspiece barely wider than the central hub, solid chunky collar."),
    ("guard_ring.png", "1:1", [REF_GUARD, REF_SW0],
     GUARD_PRE + "Straight forged steel crossguard bar with a sturdy circular steel side-ring loop projecting out from the front/center hub for finger protection, thick solid central hub."),
    ("guard_basket_simple.png", "1:1", [REF_GUARD, REF_SW0],
     GUARD_PRE + "Simple forged steel basket-hilt guard: solid top crosspiece and thick central hub, with THREE curved forged steel knuckle-guard bars fanning down on the right side to form a protective cage curving back at the bottom for a 22 cm hilt (NO grip inside!)."),
    ("guard_shell.png", "1:1", [REF_GUARD, REF_SW0],
     GUARD_PRE + "Forged steel crossguard with a fluted fan-like scalloped steel clam-shell plate rising cleanly over the center hub toward the blade, symmetrical quillons on left and right."),
    ("guard_boat.png", "1:1", [REF_GUARD, REF_SW0],
     GUARD_PRE + "Forged steel boat-shaped guard: wide curved hull-like steel plate whose outer left and right edges curl upward like a shallow boat/crescent dish, thick solid central hub."),
    ("guard_peasant.png", "1:1", [REF_GUARD, REF_SW0],
     GUARD_PRE + "Crude rustic blacksmith-forged iron bar guard (guard_peasant): rough slightly uneven thick hammered iron strip with visible bold hammer-peen dimples and blunt square ends, thick center."),
    ("guard_rivet.png", "1:1", [REF_GUARD, REF_SW0],
     GUARD_PRE + "Sturdy flat forged steel plate crossguard with a bolted central reinforcement collar and TWO large prominent round forged steel rivets (one left, one right of center)."),
    ("guard_twist.png", "1:1", [REF_GUARD, REF_SW0],
     GUARD_PRE + "Forged steel crossguard made of thick rope-twisted spiral steel bars extending left and right from a solid forged rectangular central hub collar."),
    ("guard_great_cross.png", "1:1", [REF_GUARD, REF_SW1],
     GUARD_PRE + "Wide imposing two-handed greatsword steel crossguard: long strong tapered straight quillons with faceted tips and a heavy thick forged steel central block hub."),
    ("guard_great_ring.png", "1:1", [REF_GUARD, REF_SW1],
     GUARD_PRE + "Wide imposing two-handed greatsword steel crossguard with TWO symmetrical circular steel side-rings flanking the heavy forged central hub block (one ring left, one ring right)."),

    # --- 16 STANDARD HILTS (9:16) ---
    ("hilt_leather_black.png", "9:16", [REF_HILT, REF_SW0],
     HILT_PRE + "One-handed sword hilt: thick charcoal-black wrapped leather grip ending in a COMPLETE round spherical forged neutral-grey steel ball pommel."),
    ("hilt_leather_red.png", "9:16", [REF_HILT, REF_SW0],
     HILT_PRE + "One-handed sword hilt: thick deep crimson-red wrapped leather grip ending in a COMPLETE faceted hexagonal/octagonal forged neutral-grey steel pommel."),
    ("hilt_leather_blue.png", "9:16", [REF_HILT, REF_SW1],
     HILT_PRE + "One-handed sword hilt: thick deep navy-blue wrapped leather grip ending in a COMPLETE smooth teardrop/pear-shaped forged neutral-grey steel pommel."),
    ("hilt_leather_green.png", "9:16", [REF_HILT, REF_SW0],
     HILT_PRE + "One-handed sword hilt: thick dark forest-green wrapped leather grip ending in a COMPLETE open ring-shaped forged neutral-grey steel pommel."),
    ("hilt_cord.png", "9:16", [REF_HILT, REF_SW0],
     HILT_PRE + "One-handed rustic sword hilt: thick tan-beige braided hemp rope/cord wrapped tightly around the grip, ending in a COMPLETE simple rounded forged steel butt-cap pommel."),
    ("hilt_wood_oak.png", "9:16", [REF_HILT, REF_SW0],
     HILT_PRE + "One-handed sword hilt: bare warm honey-brown carved oak wooden grip with TWO prominent round forged iron rivets along the middle, ending in a simple rounded iron cap."),
    ("hilt_wood_walnut.png", "9:16", [REF_HILT, REF_SW0],
     HILT_PRE + "One-handed sword hilt: rich dark carved walnut wood grip with a warm copper/bronze collar ring around the middle, ending in a COMPLETE rounded wooden & metal cap."),
    ("hilt_wood_ash.png", "9:16", [REF_HILT, REF_SW0],
     HILT_PRE + "One-handed sword hilt: pale light ash wood grip with a thin dark brown leather wrist-strap wrapped loosely around the lower half, simple clean steel butt-cap."),
    ("hilt_wire.png", "9:16", [REF_HILT, REF_SW0],
     HILT_PRE + "One-handed sword hilt: grip tightly wound with fine gleaming neutral-grey steel wire coils (crisp horizontal metallic ribs), ending in a COMPLETE beveled steel disc pommel."),
    ("hilt_bone_plain.png", "9:16", [REF_HILT, REF_SW0],
     HILT_PRE + "One-handed sword hilt: ivory-cream carved bone grip scales fastened with three small steel rivets, ending in a COMPLETE simple rounded steel pommel cap."),
    ("hilt_knife.png", "9:16", [REF_HILT, REF_SW0],
     HILT_PRE + "Short compact knife/dagger hilt (17 cm): stout warm oak wooden handle tapering slightly to a simple flat rounded iron butt-cap at the bottom."),
    ("hilt_knife_leather.png", "9:16", [REF_HILT, REF_SW0],
     HILT_PRE + "Short compact dagger hilt (17 cm): dark brown stitched leather grip ending in a COMPLETE small beveled forged steel disc pommel."),
    ("hilt_great_leather.png", "9:16", [REF_HILT, REF_SW1],
     HILT_PRE + "Long two-handed greatsword hilt (38 cm): tall slender brown leather-wrapped two-handed grip with a central raised leather waist ring, ending in a COMPLETE heavy thick steel wheel pommel."),
    ("hilt_great_red.png", "9:16", [REF_HILT, REF_SW1],
     HILT_PRE + "Long two-handed greatsword hilt (38 cm): tall dark crimson-red leather-wrapped two-handed grip with a sturdy forged steel divider ring right in the middle, ending in a COMPLETE heavy faceted steel pommel."),
    ("hilt_great_wood.png", "9:16", [REF_HILT, REF_SW1],
     HILT_PRE + "Long two-handed greatsword hilt (38 cm): tall warm brown wooden two-handed grip bound with three forged neutral-grey iron bands/rings, ending in a COMPLETE heavy steel scent-stopper pommel."),
    ("hilt_rag.png", "9:16", [REF_HILT, REF_SW0],
     HILT_PRE + "Poor rustic sword hilt: coarse frayed grey-beige linen cloth strips wrapped unevenly around the grip with a tiny tucked knot, ending in a plain blunt forged iron butt."),
]


def run_one(job: tuple[str, str, list[Path], str]) -> tuple[str, bool, str]:
    fname, aspect, refs, prompt = job
    out = SRC / fname
    if out.exists():
        return fname, True, "SKIP (exists)"
    try:
        api.generate_image(
            prompt=prompt,
            out_path=out,
            ref_paths=refs,
            aspect_ratio=aspect,
            image_size="1K",
        )
        return fname, True, "OK"
    except Exception as e:
        return fname, False, str(e)


def main() -> None:
    SRC.mkdir(parents=True, exist_ok=True)
    ok_cnt = 0
    fail_list = []
    with concurrent.futures.ThreadPoolExecutor(max_workers=6) as ex:
        futs = [ex.submit(run_one, j) for j in JOBS]
        for fut in concurrent.futures.as_completed(futs):
            fname, ok, msg = fut.result()
            if ok:
                ok_cnt += 1
                print(f"[{ok_cnt:2d}/{len(JOBS)}] {fname:28s} {msg}", flush=True)
            else:
                fail_list.append((fname, msg))
                print(f"[FAIL ] {fname:28s} {msg}", flush=True)
    spend = api.load_spend()
    print(f"\nDONE: {ok_cnt}/{len(JOBS)} ok | fails={len(fail_list)} | spend=${spend['totalSpentUsd']:.3f} / ${spend['maxBudgetUsd']:.2f}")
    if fail_list:
        sys.exit(1)


if __name__ == "__main__":
    main()
