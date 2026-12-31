"""Generate all 68 Queue 4 sword parts (Part 11: 28 blades, Part 12: 20 guards, Part 13: 20 hilts),
1 detail per image, >=15% empty #FF00FF margin, 6 parallel workers."""
from __future__ import annotations

import concurrent.futures
import sys
import threading
from pathlib import Path

sys.path.insert(0, r"C:\theend\engine\art-reviews\telfaren-gemini")
import gen_image_api as api  # noqa: E402

SRC = Path(r"C:\theend\engine\art-reviews\smith-v1-q4\sources")
REF_SW0 = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\swords_fantasy_0.png")
REF_SW1 = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\chibi-tokens-v1\modules\swords_fantasy_1.png")
REF_BLADE = Path(r"C:\theend\engine\art-reviews\smith-v1-probe\sources\blade_arming_v2.png")
REF_GUARD_S = Path(r"C:\theend\engine\art-reviews\smith-v1-probe\sources\guard_bar_v2.png")
REF_GUARD_U = Path(r"C:\theend\engine\art-reviews\smith-v1-probe\sources\guard_dragon_v2.png")
REF_HILT_S = Path(r"C:\theend\engine\art-reviews\smith-v1-probe\sources\hilt_leather_brown_v2.png")
REF_HILT_U = Path(r"C:\theend\engine\art-reviews\smith-v1-probe\sources\hilt_scale_v2.png")

LOCK = threading.Lock()
_orig_load, _orig_save = api.load_spend, api.save_spend
api.load_spend = lambda: (LOCK.acquire(), res := _orig_load(), LOCK.release())[1]  # type: ignore


def _locked_save(d):
    with LOCK:
        return _orig_save(d)


api.save_spend = _locked_save

BASE_STYLE = (
    "Match the EXACT 2D game art style of the reference sword images: "
    "clean smooth bold dark charcoal-brown outer ink outline (matching swords_fantasy) with crisp painterly dark-fantasy metal shading inside. "
    "BRIGHT neutral forged grey steel (medium-light steel grey ~150/255, NO blue tint, NO yellow tint, NO pure white glare). "
    "Freshly forged clean edges (ZERO unwanted chips/rust/blood/magic glow/gems). "
    "Light from top-left. Strictly flat straight-on side view, NO perspective tilt. "
    "Single isolated item centered with AT LEAST 15% empty solid bright magenta #FF00FF margin on all four sides "
    "(nothing touching or cropped by any edge, NO white frame, NO shadow, NO text)."
)

BLADE_PRE = (
    f"{BASE_STYLE} "
    "Draw ONLY a single sword BLADE standing vertically straight UP — NO crossguard, NO grip, NO pommel, ending cleanly at a flat horizontal shoulder at the bottom! "
    "Chunky readable chibi RPG proportions. Bottom section stands strictly vertical and straight on the center axis. "
)

GUARD_PRE = (
    f"{BASE_STYLE} "
    "Draw ONLY a single sword CROSSGUARD horizontal across the center — NO blade above, NO grip or handle below! "
    "MUST have a thick, sturdy, solid forged steel central hub seamlessly integrated into the guard's own metal. "
    "Bottom of the central hub ends cleanly so a sword grip fits underneath. "
)

HILT_PRE = (
    f"{BASE_STYLE} "
    "Draw ONLY a single sword HILT (grip + pommel together) standing vertically straight UP — NO crossguard, NO blade! "
    "Flat horizontal top edge where it meets the crossguard; top quarter stands straight on the vertical axis. "
    "CRITICAL: the ENTIRE pommel at the bottom MUST be 100% complete and uncropped with AT LEAST 20% empty magenta margin below it! "
)

JOBS: list[tuple[str, str, list[Path], str]] = [
    # --- PART 11: 14 STANDARD BLADES ---
    ("blade_spatha.png", "9:16", [REF_SW0, REF_BLADE], BLADE_PRE + "Roman spatha straight double-edged blade (75 cm): strictly parallel straight edges all the way up to a short sharp triangular point."),
    ("blade_viking.png", "9:16", [REF_SW0, REF_BLADE], BLADE_PRE + "Wide straight Viking sword blade (78 cm): broad blade with a very wide shallow central fuller and a gently rounded spatulate point."),
    ("blade_bastard.png", "9:16", [REF_SW1, REF_BLADE], BLADE_PRE + "Hand-and-a-half bastard sword blade (95 cm): broad solid base tapering smoothly and evenly all the way up to a crisp thrusting point, central ridge."),
    ("blade_rapier.png", "9:16", [REF_SW1, REF_BLADE], BLADE_PRE + "Slender faceted rapier blade (95 cm): crisp narrow faceted steel blade with a distinct slightly narrower flat ricasso heel at the bottom."),
    ("blade_smallsword.png", "9:16", [REF_SW1, REF_BLADE], BLADE_PRE + "Light smallsword blade (75 cm): crisp hollow-ground triangular faceted blade tapering sharply by mid-length into a sleek piercing point."),
    ("blade_katana.png", "9:16", [REF_SW1, REF_BLADE], BLADE_PRE + "Katana single-edged blade (72 cm): clean gentle backward curve, crisp subtle hamon-like bevel line, distinct diagonal chisel-cut kissaki tip."),
    ("blade_tachi.png", "9:16", [REF_SW1, REF_BLADE], BLADE_PRE + "Long cavalry tachi single-edged blade (85 cm): graceful sweep curving more strongly in the lower half near the base, sleek diagonal point."),
    ("blade_scimitar.png", "9:16", [REF_SW0, REF_BLADE], BLADE_PRE + "Desert scimitar single-edged blade (72 cm): dramatic sweeping curve to the right, flaring noticeably wider in the upper third before sweeping to a fierce tip."),
    ("blade_shotel.png", "9:16", [REF_SW0, REF_BLADE], BLADE_PRE + "Sickle-curved shotel blade (70 cm): dramatic deep crescent curve almost forming a half-circle hook, sharpened along the inner concave edge."),
    ("blade_khopesh.png", "9:16", [REF_SW0, REF_BLADE], BLADE_PRE + "Ancient sickle-sword khopesh blade (60 cm): straight vertical lower stem for the first third, then curving abruptly forward into a bold crescent sickle hook."),
    ("blade_kopis.png", "9:16", [REF_SW0, REF_BLADE], BLADE_PRE + "Heavy forward-curved Greek kopis blade (60 cm): single-edged blade curving forward/right with a wide heavy belly near the top end."),
    ("blade_machete.png", "9:16", [REF_SW0, REF_BLADE], BLADE_PRE + "Stout chopping machete blade (50 cm): strictly straight spine on the left, broad bellied cutting edge on the right curving up to a blunt rounded chopping tip."),
    ("blade_kris.png", "9:16", [REF_SW0, REF_BLADE], BLADE_PRE + "Wavy asymmetrical kris dagger blade (35 cm): broad flared base tapering through THREE smooth soft sinuous waves to a sharp point."),
    ("blade_great_curved.png", "9:16", [REF_SW1, REF_BLADE], BLADE_PRE + "Massive two-handed curved odachi/kriegsmesser greatsword blade (110 cm): single-edged sweeping curved heavy blade broadening subtly toward the powerful top end."),

    # --- PART 11: 14 UNIQUE BLADES ---
    ("blade_feather.png", "9:16", [REF_SW1, REF_BLADE], BLADE_PRE + "UNIQUE feather blade (80 cm): central raised steel quill shaft running straight up the middle, with bold angled diagonal feather-barb notches sculpted along both edges."),
    ("blade_thorn.png", "9:16", [REF_SW1, REF_BLADE], BLADE_PRE + "UNIQUE briar-thorn blade (75 cm): dark sculpted metallic thorny vine coiling tightly around the lower half of the blade, with FOUR large curved iron thorns jutting outward left and right."),
    ("blade_wave_sea.png", "9:16", [REF_SW1, REF_BLADE], BLADE_PRE + "UNIQUE ocean-wave blade (78 cm): spine on left sculpted like a rolling surging sea wave crest curling into an unmistakable spiral scroll right near the tip, smooth cutting edge on right."),
    ("blade_spine.png", "9:16", [REF_SW0, REF_BLADE], BLADE_PRE + "UNIQUE vertebra-spine blade (85 cm): left back edge formed from bold sculpted chunky metallic backbone vertebrae notches, right cutting edge straight and razor-smooth."),
    ("blade_key.png", "9:16", [REF_SW0, REF_BLADE], BLADE_PRE + "UNIQUE giant skeleton-key blade (80 cm): broad straight steel blade whose top tip is squared off flat, with TWO bold square-cut key bit teeth projecting from the right side near the top."),
    ("blade_comb.png", "9:16", [REF_SW0, REF_BLADE], BLADE_PRE + "UNIQUE sword-breaker comb blade (70 cm): straight stout blade with a dramatic row of deep square-cut blade-catching comb slots carved along the left spine."),
    ("blade_tower.png", "9:16", [REF_SW0, REF_BLADE], BLADE_PRE + "UNIQUE dwarven stepped-tower broad blade (70 cm): heavy wide geometric steel blade narrowing in THREE bold architectural stepped tiers like a fortress tower up to a flat-angled point."),
    ("blade_moth.png", "9:16", [REF_SW1, REF_BLADE], BLADE_PRE + "UNIQUE elven moth-wing blade (75 cm): slender graceful leaf blade with TWO delicate pierced filigree steel moth wings flaring outward at the base (showing magenta #FF00FF through small cutouts)."),
    ("blade_chain.png", "9:16", [REF_SW1, REF_BLADE], BLADE_PRE + "UNIQUE segmented fishbone/chain blade (90 cm): FIVE distinct angular interlocking steel blade-links stacked along a central spine rod, giving a bold serrated fish-skeleton silhouette."),
    ("blade_hook.png", "9:16", [REF_SW0, REF_BLADE], BLADE_PRE + "UNIQUE wicked hook blade (80 cm): stout blade whose top end curves all the way back into a full sharp grappling hook curving downward on the left."),
    ("blade_twin.png", "9:16", [REF_SW1, REF_BLADE], BLADE_PRE + "UNIQUE twin-blade (75 cm): TWO parallel slender steel blades rising side-by-side with a crisp 14px vertical magenta #FF00FF gap between them, fusing cleanly together at the sharp top point."),
    ("blade_executioner.png", "9:16", [REF_SW0, REF_BLADE], BLADE_PRE + "UNIQUE executioner greatsword blade (85 cm): very wide parallel straight double-edged blade with a strictly flat squared-off chopped tip and THREE clean round holes near the top (showing magenta #FF00FF through them)."),
    ("blade_great_wing.png", "9:16", [REF_SW1, REF_BLADE], BLADE_PRE + "UNIQUE two-handed winged greatsword blade (120 cm): massive straight blade with a bold sculpted iron wing made of FOUR large layered feathers flaring dramatically out from the middle of one edge."),
    ("blade_great_tooth.png", "9:16", [REF_SW0, REF_BLADE], BLADE_PRE + "UNIQUE two-handed beast-jaw greatsword blade (115 cm): massive heavy dark-steel framed blade lined along both outer edges with large jagged ivory-bone beast teeth set in riveted iron sockets."),

    # --- PART 12: 8 STANDARD GUARDS ---
    ("guard_none_collar.png", "1:1", [REF_GUARD_S, REF_SW0], GUARD_PRE + "Minimalist collar-only guard (NO crosspiece arms at all!): just a sturdy beveled neutral-grey steel ferrule collar slightly wider than a sword blade."),
    ("guard_short_block.png", "1:1", [REF_GUARD_S, REF_SW0], GUARD_PRE + "Short thick rectangular forged steel block guard for a shortsword: compact chunky rectangular bar barely extending past the central hub."),
    ("guard_square_plate.png", "1:1", [REF_GUARD_S, REF_SW0], GUARD_PRE + "Square forged steel plate guard seen from the front/side: bold rectangular beveled steel shield-plate with crisp decorative vertical slots on left and right."),
    ("guard_cup.png", "1:1", [REF_GUARD_S, REF_SW1], GUARD_PRE + "Solid deep forged steel cup-hilt rapier guard: smooth hemispherical steel bowl curving downward to shelter the hand, with short straight quillons sticking out left and right at the rim."),
    ("guard_swept.png", "1:1", [REF_GUARD_S, REF_SW1], GUARD_PRE + "Swept-hilt rapier steel guard: solid central hub with THREE graceful curved steel bars sweeping down on the right side and converging toward the pommel (NO grip inside!)."),
    ("guard_hook_down.png", "1:1", [REF_GUARD_S, REF_SW0], GUARD_PRE + "Asymmetrical forged steel crossguard: left bar straight, right bar curving sharply upward into a bold blade-catching hook toward the blade."),
    ("guard_crescent_small.png", "1:1", [REF_GUARD_S, REF_SW0], GUARD_PRE + "Compact small crescent forged steel guard: tight stout little U-shaped half-moon curving upward toward the blade, sturdy solid center."),
    ("guard_langet.png", "1:1", [REF_GUARD_S, REF_SW0], GUARD_PRE + "Straight forged steel crossguard with prominent tapered triangular steel langet tabs extending both UP onto the blade center and slightly DOWN at the hub (ending cleanly by hub bottom)."),

    # --- PART 12: 12 UNIQUE GUARDS ---
    ("guard_eagle.png", "1:1", [REF_GUARD_U, REF_SW1], GUARD_PRE + "UNIQUE eagle crossguard: sculpted forged steel eagle head with hooked beak facing right on the right arm, and fanned sculpted steel tail feathers spreading out on the left arm."),
    ("guard_hands.png", "1:1", [REF_GUARD_U, REF_SW0], GUARD_PRE + "UNIQUE iron-hands crossguard: TWO sculpted gauntleted neutral-grey steel hands extending from left and right, firmly clasping the solid central hub."),
    ("guard_bat.png", "1:1", [REF_GUARD_U, REF_SW0], GUARD_PRE + "UNIQUE bat-wing crossguard: TWO dark sculpted neutral-grey steel webbed bat wings folded/swept downward to left and right from a solid central hub (leaving center below hub open for grip!)."),
    ("guard_crown.png", "1:1", [REF_GUARD_U, REF_SW1], GUARD_PRE + "UNIQUE royal crown crossguard: forged neutral-grey steel crown with FIVE bold pointed crown prongs rising upward toward the blade, warm yellow-gold trim along the top rim."),
    ("guard_thorns.png", "1:1", [REF_GUARD_U, REF_SW0], GUARD_PRE + "UNIQUE briar-thorn ring crossguard: intertwined forged steel thorny branches forming a horizontal wreath/ring around the solid hub with sharp metal thorns pointing outward."),
    ("guard_raven.png", "1:1", [REF_GUARD_U, REF_SW0], GUARD_PRE + "UNIQUE twin-raven crossguard: TWO sculpted forged steel ravens perched back-to-back at the central hub, their heads turned outward with sharp beaks angling downward."),
    ("guard_ship.png", "1:1", [REF_GUARD_U, REF_SW0], GUARD_PRE + "UNIQUE Norse longship crossguard: forged steel Viking ship hull forming the crosspiece — fierce carved dragon-prow bow rising on the right, curled stern rising on the left."),
    ("guard_eye.png", "1:1", [REF_GUARD_U, REF_SW1], GUARD_PRE + "UNIQUE all-seeing eye crossguard: wide sculpted forged steel almond-shaped eyelids forming the crossguard, framing a large EMPTY circular metal gem socket in the center (NO gem/iris inside!)."),
    ("guard_gear.png", "1:1", [REF_GUARD_U, REF_SW0], GUARD_PRE + "UNIQUE dwarven cogwheel crossguard: heavy forged steel half-gear semi-circle with SIX chunky square mechanical gear teeth radiating upward toward the blade."),
    ("guard_spider.png", "1:1", [REF_GUARD_U, REF_SW0], GUARD_PRE + "UNIQUE spider crossguard: sculpted forged steel spider body forming the solid central hub, with THREE sharp jointed metal spider legs arching outward on the left and THREE on the right."),
    ("guard_chain.png", "1:1", [REF_GUARD_U, REF_SW0], GUARD_PRE + "UNIQUE heavy-chain crossguard: sturdy central steel hub with THREE chunky forged iron chain links draping down slightly on the left and THREE on the right (leaving center below hub open for grip!)."),
    ("guard_flame_iron.png", "1:1", [REF_GUARD_U, REF_SW1], GUARD_PRE + "UNIQUE iron-flame crossguard: dramatic sculpted forged neutral-grey steel tongues of flame licking outward and upward to left and right (pure cold forged steel, NO real fire or glow!)."),

    # --- PART 13: 8 STANDARD HILTS ---
    ("hilt_antler.png", "9:16", [REF_HILT_S, REF_SW0], HILT_PRE + "One-handed rustic antler hilt (22 cm): natural pale-tan textured deer antler shaft slightly curved, ending in a COMPLETE sturdy riveted forged steel butt cap."),
    ("hilt_fishskin.png", "9:16", [REF_HILT_S, REF_SW0], HILT_PRE + "One-handed maritime hilt (22 cm): textured cool-grey pebbled fishskin/shagreen grip, ending in a COMPLETE warm burnished copper/bronze rounded pommel cap."),
    ("hilt_strap.png", "9:16", [REF_HILT_S, REF_SW0], HILT_PRE + "One-handed wooden hilt (22 cm): warm oak wood handle bound with a dark brown leather strap wrapped cleanly in bold criss-cross X-pattern, simple rounded steel butt cap."),
    ("hilt_ringpommel.png", "9:16", [REF_HILT_S, REF_SW0], HILT_PRE + "One-handed ring-pommel hilt (22 cm): dark charcoal leather-wrapped grip ending in a COMPLETE large bold open circular forged steel ring pommel (magenta #FF00FF visible inside the ring!)."),
    ("hilt_wheel.png", "9:16", [REF_HILT_S, REF_SW0], HILT_PRE + "One-handed wheel-pommel hilt (22 cm): rich brown ribbed leather grip ending in a COMPLETE extra-thick chunky beveled medieval steel wheel pommel."),
    ("hilt_mushroom.png", "9:16", [REF_HILT_S, REF_SW0], HILT_PRE + "One-handed wooden hilt (22 cm): smooth turned warm walnut wood grip ending in a COMPLETE broad flared mushroom-cap forged steel pommel."),
    ("hilt_rapier.png", "9:16", [REF_HILT_S, REF_SW1], HILT_PRE + "One-handed rapier hilt (22 cm): sleek slightly slender grip wound tightly with gleaming twisted steel wire, ending in a COMPLETE smooth spherical forged steel ball pommel."),
    ("hilt_great_cord.png", "9:16", [REF_HILT_S, REF_SW1], HILT_PRE + "Long two-handed greatsword hilt (38 cm): tall hemp-rope cord-wrapped two-handed grip with TWO prominent raised Turk's-head rope knots dividing the grip, plain heavy forged steel pommel."),

    # --- PART 13: 12 UNIQUE HILTS ---
    ("hilt_bear.png", "9:16", [REF_HILT_U, REF_SW0], HILT_PRE + "UNIQUE bear-paw one-handed hilt (22 cm): thick dark fur-trimmed leather grip ending at the bottom in a COMPLETE sculpted forged steel bear paw clutching a solid round iron ball."),
    ("hilt_eagle_claw.png", "9:16", [REF_HILT_U, REF_SW1], HILT_PRE + "UNIQUE eagle-talon one-handed hilt (22 cm): dark wrapped grip ending at the bottom in a COMPLETE sculpted forged steel bird-of-prey talon with closed curved claws pointing downward."),
    ("hilt_mermaid.png", "9:16", [REF_HILT_U, REF_SW1], HILT_PRE + "UNIQUE mermaid-tail one-handed hilt (22 cm): overlapping sea-scale metal-and-teal-leather grip tapering into a COMPLETE sculpted flaring forged steel fish/mermaid tail fin pommel."),
    ("hilt_skull_small.png", "9:16", [REF_HILT_U, REF_SW0], HILT_PRE + "UNIQUE skull-pommel one-handed hilt (22 cm): ribbed black leather grip ending at the bottom in a COMPLETE crisp sculpted forged steel miniature human skull pommel."),
    ("hilt_key_ring.png", "9:16", [REF_HILT_U, REF_SW1], HILT_PRE + "UNIQUE ornate-key one-handed hilt (22 cm): fluted neutral-grey iron shaft grip ending at the bottom in a COMPLETE ornate filigree gothic key bow ring pommel."),
    ("hilt_bell.png", "9:16", [REF_HILT_U, REF_SW0], HILT_PRE + "UNIQUE temple-bell one-handed hilt (22 cm): tightly wound black braided cord grip ending at the bottom in a COMPLETE heavy cast forged steel bell pommel (hollow dark rim underneath, NO clapper)."),
    ("hilt_owl.png", "9:16", [REF_HILT_U, REF_SW1], HILT_PRE + "UNIQUE owl one-handed hilt (22 cm): overlapping sculpted feathered grip pointing downward, ending at the bottom in a COMPLETE sculpted forged steel owl head pommel."),
    ("hilt_tentacle.png", "9:16", [REF_HILT_U, REF_SW0], HILT_PRE + "UNIQUE kraken-tentacle one-handed hilt (22 cm): weathered dark wood core tightly coiled by a sculpted forged steel octopus tentacle with suckers, curling into a COMPLETE coiled tip pommel."),
    ("hilt_rope_gold.png", "9:16", [REF_HILT_U, REF_SW1], HILT_PRE + "UNIQUE royal-silk one-handed hilt (22 cm): rich crimson-red silk wrapped grip bound with gleaming warm yellow-gold diagonal cord, ending in a COMPLETE steel cap with a short crimson-and-gold tassel."),
    ("hilt_frost.png", "9:16", [REF_HILT_U, REF_SW1], HILT_PRE + "UNIQUE frost-fang one-handed hilt (22 cm): clean off-white leather wrapped grip ending at the bottom in a COMPLETE angular sharp icicle-tooth pommel forged from bright neutral-grey steel (NO magic glow!)."),
    ("hilt_great_bone.png", "9:16", [REF_HILT_U, REF_SW0], HILT_PRE + "UNIQUE two-handed bone greatsword hilt (38 cm): tall carved ivory-cream long femur bone shaft bound with three forged neutral-grey iron rings, ending in the COMPLETE natural flared bone knuckle pommel."),
    ("hilt_great_tree.png", "9:16", [REF_HILT_U, REF_SW1], HILT_PRE + "UNIQUE two-handed living-sapling greatsword hilt (38 cm): tall gnarled dark-bark young tree trunk grip ending at the bottom in a COMPLETE tangled sculpted root-ball pommel."),
]


def run_one(job: tuple[str, str, list[Path], str]) -> tuple[str, bool, str]:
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
        futs = [ex.submit(run_one, j) for j in JOBS]
        for fut in concurrent.futures.as_completed(futs):
            fname, ok, msg = fut.result()
            if ok:
                ok_cnt += 1
                print(f"[{ok_cnt:2d}/{len(JOBS)}] {fname:26s} {msg}", flush=True)
            else:
                fails.append((fname, msg))
                print(f"[FAIL ] {fname:26s} {msg}", flush=True)
    print(f"\nDONE: {ok_cnt}/{len(JOBS)} ok | fails={len(fails)}")
    if fails:
        sys.exit(1)


if __name__ == "__main__":
    main()
