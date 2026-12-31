"""Generate all 33 remaining Queue 3 UNIQUE sword parts (11 blades + 11 guards + 11 hilts),
1 detail per image, >=15% empty #FF00FF margin, bold unmistakable silhouettes, 6 parallel workers."""
from __future__ import annotations

import concurrent.futures
import sys
import threading
from pathlib import Path

sys.path.insert(0, r"C:\theend\engine\art-reviews\telfaren-gemini")
import gen_image_api as api  # noqa: E402

SRC = Path(r"C:\theend\engine\art-reviews\smith-v1-q3\sources")
REF_SW0 = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\swords_fantasy_0.png")
REF_SW1 = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\swords_fantasy_1.png")
REF_BLADE = Path(r"C:\theend\engine\art-reviews\smith-v1-probe\sources\blade_arming_v2.png")
REF_GUARD = Path(r"C:\theend\engine\art-reviews\smith-v1-probe\sources\guard_dragon_v2.png")
REF_HILT = Path(r"C:\theend\engine\art-reviews\smith-v1-probe\sources\hilt_scale_v2.png")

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
    "Warm yellow-gold ONLY for trim/accents where explicitly requested. NO gems, NO magic glow, NO runes, NO fire, NO blood. "
    "Light from top-left. Strictly flat straight-on side view, NO perspective tilt. "
    "UNIQUE NAMED-WEAPON SILHOUETTE: instantly recognizable from afar even as a solid black silhouette! "
    "Single isolated item centered with AT LEAST 15% empty solid bright magenta #FF00FF margin on all four sides "
    "(nothing touching or cropped by any edge, NO white frame, NO shadow, NO text)."
)

BLADE_PRE = (
    f"{BASE_STYLE} "
    "Draw ONLY a single UNIQUE sword BLADE standing vertically straight UP — NO crossguard, NO grip, NO pommel, ending cleanly at a flat horizontal shoulder at the bottom! "
    "Chunky readable chibi RPG proportions. The bottom section stands strictly vertical and straight on the center axis. "
)

GUARD_PRE = (
    f"{BASE_STYLE} "
    "Draw ONLY a single UNIQUE sword CROSSGUARD horizontal across the center — NO blade above, NO grip or handle below! "
    "MUST have a thick, sturdy, solid forged steel central hub seamlessly integrated into the guard's own metal. "
    "Bottom of the central hub ends cleanly so a sword grip fits underneath (NOTHING dangling down into the grip area!). "
)

HILT_PRE = (
    f"{BASE_STYLE} "
    "Draw ONLY a single UNIQUE sword HILT (grip + pommel together) standing vertically straight UP — NO crossguard, NO blade! "
    "Flat horizontal top edge where it meets the crossguard; top quarter stands straight on the vertical axis. "
    "CRITICAL: the ENTIRE pommel at the bottom MUST be 100% complete and uncropped with AT LEAST 20% empty magenta margin below it! "
)

JOBS: list[tuple[str, str, list[Path], str]] = [
    # --- 11 UNIQUE BLADES (9:16) ---
    ("blade_great_flame.png", "9:16", [REF_SW1, REF_BLADE],
     BLADE_PRE + "Massive two-handed flamberge greatsword blade (120 cm): bottom quarter is straight and narrower, right above it TWO bold curved steel parrying hooks/lugs jutting outward left and right, and above them large bold symmetrical wavy flame curves running all the way up to the sharp point."),
    ("blade_fang.png", "9:16", [REF_SW0, REF_BLADE],
     BLADE_PRE + "Unique beast-fang sword blade (60 cm): tapers sharply and curves forward/right like a predator's fang; along the back spine on the left are FIVE large fierce saw-like beast teeth/barbs like a jaw; the cutting edge on the right is smooth and razor-clean."),
    ("blade_crescent.png", "9:16", [REF_SW1, REF_BLADE],
     BLADE_PRE + "Unique crescent-moon curved blade (70 cm): sweeping dramatically into almost a quarter-circle arc to the right, with ONE long bold open cutout slot running along the spine so the bright magenta #FF00FF background is clearly visible right through the blade."),
    ("blade_split.png", "9:16", [REF_SW1, REF_BLADE],
     BLADE_PRE + "Unique forked/split-tip blade (80 cm): stout straight lower two-thirds, then the upper third splits cleanly into TWO distinct sharp points of unequal length (left point taller than right point) with a narrow crisp vertical magenta #FF00FF slit between them."),
    ("blade_rune.png", "9:16", [REF_SW1, REF_BLADE],
     BLADE_PRE + "Unique austere runic greatsword-style blade (85 cm): straight, noble, crisp beveled edges, with a DEEP wide empty central channel/groove (16px wide) running two-thirds up the center of the blade — leave the groove completely EMPTY dark-shaded steel (NO glowing runes, NO carved letters!)."),
    ("blade_leaf_elf.png", "9:16", [REF_SW1, REF_BLADE],
     BLADE_PRE + "Unique elven leaf-shaped blade (80 cm): slender near the base, swelling gracefully wider into a willow-leaf belly at the middle, then tapering to a sleek elegant tip; delicate engraved vine-and-leaf motif running along the central ridge."),
    ("blade_rock_dwarf.png", "9:16", [REF_SW0, REF_BLADE],
     BLADE_PRE + "Unique dwarven geometric stone-cut steel blade (65 cm): heavy, chunky, angular chiseled facets like cut crystal/basalt rock, top tip sheared off at a bold sharp diagonal angle — ZERO smooth curves, purely crisp straight angular facets!"),
    ("blade_dragon.png", "9:16", [REF_SW1, REF_BLADE],
     BLADE_PRE + "Unique dragon-spine blade (90 cm): back spine on the left covered in large bold sculpted dragon scales/plates, TWO fierce forward-curving steel spikes jutting out near the base, while the cutting edge on the right is smooth, bright, and clean."),
    ("blade_sun.png", "9:16", [REF_SW1, REF_BLADE],
     BLADE_PRE + "Unique solar blade (80 cm): straight noble blade; rising upward from the base are short forged steel sun-rays fanning out along the lower blade, framing a round EMPTY circular steel gem-socket bezel (NO gem inside — leave empty dark metal socket!)."),
    ("blade_bone_edge.png", "9:16", [REF_SW0, REF_BLADE],
     BLADE_PRE + "Unique ancient excavated relic blade (75 cm): archaic forgotten broad silhouette with dramatic deep battle-worn notches, large missing jagged chips along both edges, and pitted ancient patina like an archaeological relic (deliberate ancient wear IS the design!)."),
    ("blade_shard.png", "9:16", [REF_SW1, REF_BLADE],
     BLADE_PRE + "Unique segmented shard blade (95 cm): forged blade split into FIVE distinct floating angular steel blade segments separated by crisp 8px diagonal gaps showing the bright magenta #FF00FF background, held together down the center by a thin continuous inner steel spine/core rod."),

    # --- 11 UNIQUE GUARDS (1:1) ---
    ("guard_wings.png", "1:1", [REF_GUARD, REF_SW1],
     GUARD_PRE + "Unique angelic winged crossguard: TWO grand outstretched sculpted forged neutral-grey steel feathered wings sweeping upward and outward left and right, each with three distinct layered rows of bold sculpted steel feathers meeting at a solid central shield hub."),
    ("guard_wolf.png", "1:1", [REF_GUARD, REF_SW0],
     GUARD_PRE + "Unique twin-wolf crossguard: TWO sculpted forged neutral-grey steel wolf heads facing outward left and right with jaws firmly closed, their sculpted fur manes flowing together into a solid forged central hub."),
    ("guard_skull.png", "1:1", [REF_GUARD, REF_SW0],
     GUARD_PRE + "Unique skull-and-bones crossguard: a stark sculpted neutral-grey steel human skull facing straight forward as the solid central hub, with two clean forged steel femur bones extending horizontally left and right (NO horns, NO extra fangs!)."),
    ("guard_sun.png", "1:1", [REF_GUARD, REF_SW1],
     GUARD_PRE + "Unique solar disc crossguard: bold circular forged steel sun disc with EIGHT thick pointed rays radiating outward (with warm yellow-gold trim along the outer ray edges), and a large round EMPTY metal gem socket in the center (NO gem inside!)."),
    ("guard_moon.png", "1:1", [REF_GUARD, REF_SW1],
     GUARD_PRE + "Unique crescent-moon crossguard: sleek smooth forged neutral-grey steel horizontal crescent moon with its sharp slender horns curving gracefully upward toward the blade, solid thickened crescent belly at center."),
    ("guard_vine.png", "1:1", [REF_GUARD, REF_SW1],
     GUARD_PRE + "Unique elven intertwined-vine metallic crossguard: TWO gracefully braided forged neutral-grey steel vine stems twisting outward left and right from a solid central knot, each tip ending in three crisp sculpted metallic leaves."),
    ("guard_anvil.png", "1:1", [REF_GUARD, REF_SW0],
     GUARD_PRE + "Unique dwarven anvil-shaped crossguard: heavy faceted angular forged neutral-grey steel block shaped unmistakably like a blacksmith's anvil — blunt square heel on the left, pointed tapered anvil horn on the right, chunky faceted center."),
    ("guard_antlers.png", "1:1", [REF_GUARD, REF_SW0],
     GUARD_PRE + "Unique stag-antler crossguard: sturdy neutral-grey forged iron central hub with TWO natural ivory-tan bone stag antlers branching outward and upward left and right, each antler having three distinct tines (antlers in natural warm bone color, center hub in grey iron!)."),
    ("guard_serpent.png", "1:1", [REF_GUARD, REF_SW1],
     GUARD_PRE + "Unique coiled-serpent crossguard: a sculpted forged neutral-grey steel snake coiling tightly once around the solid central hub, its fanged serpent head extending to the right and its tapered tail curling gracefully to the left."),
    ("guard_wave.png", "1:1", [REF_GUARD, REF_SW1],
     GUARD_PRE + "Unique twin-sea-wave crossguard: TWO bold sculpted forged neutral-grey steel ocean waves surging outward left and right from the solid center hub, their foaming metal crests curling upward toward the blade."),
    ("guard_broken_halo.png", "1:1", [REF_GUARD, REF_SW1],
     GUARD_PRE + "Unique shattered-halo crossguard: a circular forged steel halo ring framing the solid central hub, dramatically cracked into FOUR distinct angular ring arcs with small magenta gaps, held together by thin bolted iron staples/clamps."),

    # --- 11 UNIQUE HILTS (9:16) ---
    ("hilt_horn.png", "9:16", [REF_HILT, REF_SW0],
     HILT_PRE + "Unique twisted dark-horn one-handed hilt (22 cm): spiral-grooved dark charcoal-brown ram/bull horn grip with deep comfortable spiral ridges for fingers, ending in a COMPLETE pale ivory-bone rounded butt cap."),
    ("hilt_wolf_tail.png", "9:16", [REF_HILT, REF_SW0],
     HILT_PRE + "Unique wolf-pommel one-handed hilt (22 cm): dark charcoal leather grip wrapped in bold criss-cross X-straps, ending at the bottom in a COMPLETE sculpted neutral-grey steel wolf head pommel pointing downward."),
    ("hilt_lion.png", "9:16", [REF_HILT, REF_SW1],
     HILT_PRE + "Unique lion-pommel one-handed hilt (22 cm): grip wrapped neatly in rich warm golden-yellow braided cord, ending at the bottom in a COMPLETE sculpted neutral-grey steel lion head pommel with flowing mane and subtle warm gold trim."),
    ("hilt_elf_root.png", "9:16", [REF_HILT, REF_SW1],
     HILT_PRE + "Unique elven living-root one-handed hilt (22 cm): warm organic twisted dark-wood living roots intertwining around themselves to form the grip, ending in a COMPLETE curled root knot pommel with two tiny green-bronze sculpted leaves."),
    ("hilt_dwarf_stone.png", "9:16", [REF_HILT, REF_SW0],
     HILT_PRE + "Unique dwarven cut-stone one-handed hilt (22 cm): dark faceted basalt-stone grip bound tightly by three forged neutral-grey iron hoops, ending in a COMPLETE chunky hexagonal faceted forged steel pommel."),
    ("hilt_bone_hand.png", "9:16", [REF_HILT, REF_SW0],
     HILT_PRE + "Unique skeletal-hand one-handed hilt (22 cm): dark leather-wrapped upper grip gripped firmly from below by a pale ivory-bone skeletal hand whose closed bony fingers wrap around the lower hilt, with the bony wrist forming the COMPLETE pommel at the bottom."),
    ("hilt_ray.png", "9:16", [REF_HILT, REF_SW1],
     HILT_PRE + "Unique rayskin katana-style one-handed hilt (22 cm): pale off-white pebbled rayskin grip wrapped over with crisp black cloth cord in classic diamond tsuka-ito pattern, ending in a COMPLETE simple clean forged steel cap."),
    ("hilt_crystal.png", "9:16", [REF_HILT, REF_SW1],
     HILT_PRE + "Unique empty-crystal-claw one-handed hilt (22 cm): dark stitched leather grip ending at the bottom in FOUR curved forged neutral-grey iron claw prongs cradling an EMPTY hollow bezel socket for a large crystal (CRITICAL: NO crystal or gem inside — leave the socket completely empty!)."),
    ("hilt_snake.png", "9:16", [REF_HILT, REF_SW0],
     HILT_PRE + "Unique snakeskin one-handed hilt (22 cm): patterned olive-brown diamond-scaled snakeskin grip, ending at the bottom in a COMPLETE coiled neutral-grey steel serpent tail curled neatly into a tight spiral ring pommel."),
    ("hilt_great_dragon.png", "9:16", [REF_HILT, REF_SW1],
     HILT_PRE + "Unique two-handed dragon greatsword hilt (38 cm): tall slender dark dragon-scale wrapped two-handed grip with a bold forged neutral-grey steel divider ring in the middle, ending at the bottom in a COMPLETE sculpted neutral-grey steel dragon head pommel."),
    ("hilt_great_noble.png", "9:16", [REF_HILT, REF_SW1],
     HILT_PRE + "Unique two-handed royal noble greatsword hilt (38 cm): tall rich royal-blue velvet grip spiral-bound with gleaming warm yellow-gold wire, ending at the bottom in a COMPLETE sculpted forged steel & warm gold royal crown pommel."),
]


def run_one(job: tuple[str, str, list[Path], str]) -> tuple[str, bool, str]:
    fname, aspect, refs, prompt = job
    out = SRC / fname
    if out.exists():
        return fname, True, "SKIP (exists)"
    try:
        api.generate_image(prompt=prompt, out_path=out, ref_paths=refs, aspect_ratio=aspect, image_size="1K")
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
                print(f"[{ok_cnt:2d}/{len(JOBS)}] {fname:26s} {msg}", flush=True)
            else:
                fail_list.append((fname, msg))
                print(f"[FAIL ] {fname:26s} {msg}", flush=True)
    print(f"\nDONE: {ok_cnt}/{len(JOBS)} ok | fails={len(fail_list)}")
    if fail_list:
        sys.exit(1)


if __name__ == "__main__":
    main()
