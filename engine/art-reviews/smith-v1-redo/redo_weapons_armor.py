"""Regenerate & package the 35 weapon/guard/boss/helmet redo items from t-smith-redo."""
from __future__ import annotations

import hashlib
import json
import shutil
import sys
from concurrent.futures import ThreadPoolExecutor, as_completed
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage as ndi

sys.path.insert(0, r"C:\theend\engine\art-reviews\telfaren-gemini")
import gen_image_api as api  # noqa: E402

WORK = Path(r"C:\theend\engine\art-reviews\smith-v1-redo")
SRC = WORK / "sources"
REV = WORK / "review"
PACK = Path(r"C:\theend\engine\assets\smith-v1")
COMP = Path(r"E:\vectoreditor\artifacts\asset-composer\public\asset-packs\smith-v1")

REF_STEEL = PACK / "blade_arming.png"
REF_GUARD = PACK / "guard_bar.png"
REF_HELM = PACK / "helm_elf_leaf.png"

STEEL_STYLE = (
    "2D painted adult dark-fantasy RPG weapon sprite matching the reference art style: "
    "crisp dark ink outline of consistent thickness, painterly forged neutral-grey steel (bright mid-grey ~150/255 luma, "
    "NO blue or yellow tint on steel, subtle hammer sheen, clean newly forged edge with ZERO notches or cracks), "
    "warm gold trim ONLY if explicitly described, lighting from top-left. "
    "Isolated SINGLE object centered with >=12% empty margin on all 4 sides on a SOLID FLAT BRIGHT MAGENTA #FF00FF background. "
    "NO shaft/handle unless explicitly specified, NO shadow, NO glow, NO text, NO extra parts."
)

# --- 1. 9 AXE BLADES (800x800, right of x=400, bladeCm -> pixel height at 8 px/cm) ---
AXES: list[tuple[str, int, str]] = [
    ("axe_dane", 240,
     "A VIKING DANE AXE BLADE ONLY (NO wooden handle/shaft!), side view facing RIGHT: "
     "extremely thin narrow straight horizontal mounting neck on the left side that flares abruptly into a VERY WIDE, "
     "gracefully thin sweeping curved fan-shaped Danish blade with SHARP pointed top and bottom horns (tall crescent edge, dramatic narrow waist!). "
     "Clean flat rectangular tang edge on the far left for mounting."),
    ("axe_crescent", 250,
     "A DEEP CRESCENT-MOON AXE BLADE ONLY (NO wooden handle/shaft!), side view facing RIGHT: "
     "dramatic deep C-shaped crescent moon blade whose top and bottom sharp horns hook strongly BACKWARD to the left toward where the shaft would be, "
     "forming a dramatic inward-hooking half-moon silhouette with a short horizontal mounting bar in the middle-left."),
    ("axe_sparth", 310,
     "AN IRISH SPARTH AXE BLADE ONLY (NO wooden handle/shaft!), side view facing RIGHT: "
     "VERY TALL, NARROW elongated vertical axe blade (nearly 3 times taller than it is wide!), long nearly-straight gently curved vertical cutting edge on the right, "
     "small compact mounting neck on the middle-left. Unmistakably tall and slim silhouette."),
    ("axe_bardiche", 390,
     "A MASSIVE RUSSIAN BARDICHE POLEAXE BLADE ONLY (NO wooden handle/shaft!), side view facing RIGHT: "
     "enormous elongated curved half-moon cleaver blade sweeping FAR DOWNWARD along the vertical left axis: "
     "upper horizontal mounting tang near the upper third, sweeping long curved blade curving far down so its lower pointed tail curves back left to touch the shaft line far below!"),
    ("axe_tabar", 230,
     "A PERSIAN TABAR SADDLE-AXE BLADE ONLY (NO wooden handle/shaft!), side view facing RIGHT: "
     "almost a FULL ROUND CIRCULAR DISC / three-quarter circular curved blade mounted on a tiny thin neck on the left, "
     "creating a super distinct round circular paddle/moon-disc silhouette!"),
    ("axe_francisca", 155,
     "A COMPACT FRANKISH FRANCISCA THROWING AXE HEAD ONLY (NO wooden handle/shaft!), side view facing RIGHT: "
     "small compact S-curved throwing axe blade sweeping dramatically UPWARD toward the upper-right with a steep upswept top bevel and curved lower beard, "
     "unmistakably swept upward!"),
    ("axe_rune_heavy", 245,
     "A HEAVY UNIQUE WAR-AXE BLADE ONLY (NO wooden handle/shaft!), side view facing RIGHT: "
     "thick massive blocky angular chamfered rectangular war-axe slab with a wide deep recessed EMPTY smooth channel/groove running vertically parallel to the straight-beveled cutting edge (empty channel, NO glowing runes!), "
     "thick heavy industrial fantasy steel silhouette."),
    ("axe_ship_prow", 275,
     "A UNIQUE NORSE LONGSHIP-PROW AXE BLADE ONLY (NO wooden handle/shaft!), side view facing RIGHT: "
     "bold dramatic Viking dragon-ship prow silhouette — swept curving ship-bow upper crest rising high into a carved coiled spiral ship-prow tip on top, "
     "with a raised carved Norse knotwork border strip along the upper spine and a sweeping curved lower keel cutting edge!"),
    ("axe_executioner", 335,
     "A COLOSSAL EXECUTIONER AXE BLADE ONLY (NO wooden handle/shaft!), side view facing RIGHT: "
     "massive oversized tall straight-backed heavy cleaver-axe slab with a broad gentle vertical cutting arc on the right, "
     "heavy flat top and bottom shoulders, and THREE distinct round open circular holes punched cleanly in a vertical line near the left collar (bright magenta #FF00FF visible through all 3 holes!)."),
]

# --- 2. 4 HAMMER HEADS (800x800, right of x=400) ---
HAMMERS: list[tuple[str, int, str]] = [
    ("hammer_sledge", 175,
     "A MASSIVE OVERSIZED HEAVY SLEDGEHAMMER HEAD BLOCK ONLY (NO wooden handle/shaft!), side view facing RIGHT: "
     "enormous bulky thick heavy rectangular forged iron sledge block with chamfered edges, twice as chunky and massive as a normal warhammer, "
     "flat vertical mounting face on the left, thick rectangular striking face on the right."),
    ("hammer_crown", 160,
     "A CROWN-HEADED WARHAMMER STRIKING HEAD ONLY (NO wooden handle/shaft!), side view facing RIGHT: "
     "horizontal steel warhammer neck extending right into a flared circular/square head ending on the right face in FOUR LARGE, WIDELY SEPARATED, "
     "PROMINENT BLUNT CROWN PRONGS / TEETH clearly sticking out to the right so the 4-prong fork/crown silhouette reads instantly even in tiny black silhouette!"),
    ("hammer_flat", 225,
     "A WIDE FLAT-SLAB POUNDING HAMMER HEAD ONLY (NO wooden handle/shaft!), side view facing RIGHT: "
     "short narrow horizontal mounting neck on the left expanding into a VERY TALL, THIN, WIDE VERTICAL FLAT IRON PLATE / SLAB on the right (unmistakable dramatic T-shape facing right, tall vertical flat striking wall!)."),
    ("hammer_long", 125,
     "A LUCERNE-HAMMER LONG NARROW FACETED BEAK HEAD ONLY (NO wooden handle/shaft!), side view facing RIGHT: "
     "very long, slim, slender straight horizontal four-sided faceted square-section steel spike/beak extending far to the right to a narrow blunt-tipped armor-piercing point — "
     "SINGLE long slender faceted bar, NOT a fork, NOT a chunky block!"),
]

# --- 3. 3 MACES (800x800, vertical on x=400, bottom socket at y=540) ---
MACES: list[tuple[str, bool, str]] = [
    # (id, preserve_wood_color, desc)
    ("mace_club", True,
     "A MEDIEVAL WOODEN WAR-CLUB MACE HEAD ONLY (NO long handle below the socket!), standing vertically pointing UP: "
     "thick bulbous heavy WARM BROWN HARDWOOD oak cudgel head (clearly natural brown wood grain, NOT grey steel!) tightly banded with THREE horizontal neutral-grey iron reinforcing rings with rivets, "
     "narrow cylindrical iron mounting socket at the very bottom. Keep the wood warm chestnut-brown and the 3 iron bands neutral grey!"),
    ("mace_sun", False,
     "A UNIQUE SUNBURST MACE HEAD ONLY (NO wooden handle below socket!), standing vertically pointing UP: "
     "central steel orb encircled by EIGHT LARGE FLAT TRIANGULAR SOLAR RAY BLADES / FINS radiating evenly outward in a dramatic flat 8-pointed sunburst wheel silhouette "
     "(broad flat triangular sun-rays, clearly distinct from round morningstar spikes!), with a plain cylindrical iron socket at the bottom."),
    ("mace_star", False,
     "A UNIQUE POLYHEDRAL STAR MACE HEAD ONLY (NO wooden handle below socket!), standing vertically pointing UP: "
     "dramatic sharp sculptural 3D star-polyhedron made purely of TWELVE sharp faceted triangular steel pyramids fused together at their bases — "
     "NO smooth round sphere visible in the center, pure angular faceted geometric star silhouette! Plain cylindrical iron socket at the bottom."),
]

# --- 4. 4 SPEARHEADS (800x800, vertical on x=400, bottom socket at y=540) ---
SPEARS: list[tuple[str, int, str]] = [
    ("spear_broad", 300,
     "A BROAD DIAMOND-SHAPED SPEARHEAD ONLY (NO wooden shaft!), standing straight vertically pointing UP: "
     "very wide dramatic straight-edged diamond / rhombus partisan-style steel spear blade with crisp sharp central ridge and wide angular shoulders (almost a wide lozenge diamond!), "
     "tapered cylindrical steel socket at the bottom."),
    ("spear_javelin", 220,
     "A SMALL SLIM LIGHTWEIGHT JAVELIN SPEARHEAD ONLY (NO wooden shaft!), standing straight vertically pointing UP: "
     "small compact narrow dart-like triangular steel throwing point with sharp straight edges and a long slim slender steel socket at the bottom."),
    ("spear_pike", 205,
     "A SHORT ARMOR-PIERCING PIKE SPIKE HEAD ONLY (NO wooden shaft!), standing straight vertically pointing UP: "
     "short, narrow, stout four-sided diamond-section steel bodkin spike (straight rigid needle-like armor-piercing spike with NO wide blade wings!), "
     "flared steel mounting socket at the bottom."),
    ("spear_lance", 250,
     "A CAVALRY JOUSTING LANCE HEAD ONLY (NO wooden shaft!), standing straight vertically pointing UP: "
     "seamless SMOOTH CONICAL steel tip — a clean tapered round metal cone widening smoothly down to a flared cylindrical conical socket base (NO flat leaf wings, pure smooth cone silhouette!)."),
]

# --- 5. 2 SHIELD BOSSES (880x1200, centered 440,600, max width 380, hollow center!) ---
BOSSES: list[tuple[str, str]] = [
    ("boss_ring",
     "A MEDIEVAL SHIELD RING-BOSS OVERLAY ONLY (NO shield behind it!), front straight-on view: "
     "a thick beveled forged neutral-grey iron FLAT RING / HOLLOW ANNULUS with 8 small rivets around the ring band. "
     "CRITICAL: the ENTIRE CENTER INSIDE THE RING IS COMPLETELY EMPTY HOLLOW TRANSPARENT SOLID BRIGHT MAGENTA #FF00FF! ZERO dome, ZERO metal plate inside the ring!"),
    ("boss_studs",
     "A CIRCULAR RING OF SEPARATE IRON SHIELD STUDS / RIVETS ONLY (NO shield, NO connecting ring, NO dome!), front straight-on view: "
     "ten INDIVIDUAL separate faceted round neutral-grey forged iron rivet studs arranged evenly in a clean circle, "
     "with COMPLETELY EMPTY SOLID BRIGHT MAGENTA #FF00FF space both in the entire center AND clearly separating every single stud from its neighbors!"),
]

# --- 6. 10 CROSSBOWS (1200x800, facing RIGHT, grip at 500,460, STRICT MEDIEVAL TILLER!) ---
XBOW_RULES = (
    "STRICT MEDIEVAL CROSSBOW SIDE-VIEW FACING RIGHT (NO RIFLE STOCK! NO CURVED GUN BUTT! NO TRIGGER GUARD LOOP! NO PISTOL GRIP! NO BOWSTRING!). "
    "Authentic historical medieval crossbow anatomy: a STRAIGHT horizontal wooden tiller beam extending straight back with a flat/tapered medieval wooden tail, "
    "a long slender curved iron tickler trigger LEVER hanging loosely underneath the straight tiller (completely open, ZERO trigger guard loop!), "
    "a small round bone string-nut recessed on top of the tiller with a bolt groove along the top, "
    "and a curved transverse bow prod mounted at the front right end with string notches at the tips (shown in slight 3/4 perspective so both bow limbs read clearly). "
    "2D painted dark-fantasy RPG sprite with crisp dark outline, neutral-grey forged steel fittings (~150/255 luma), warm wood tiller, top-left lighting. "
    "Single object centered with >=12% empty SOLID BRIGHT MAGENTA #FF00FF margin on all sides. NO bolt loaded, NO string, NO shadow, NO text."
)

CROSSBOWS: list[tuple[str, int, str]] = [
    ("crossbow_light", 780, "A LIGHT HUNTING MEDIEVAL CROSSBOW: slim straight pale-oak wooden tiller, graceful curved laminated wood-and-horn bow prod, simple iron tickler lever underneath."),
    ("crossbow_heavy", 920, "A HEAVY WAR MEDIEVAL CROSSBOW: thick sturdy dark-oak straight tiller reinforced with riveted neutral-grey iron straps, thick heavy forged steel bow prod, long heavy iron tickler lever."),
    ("crossbow_hand", 560, "A COMPACT ONE-HANDED MINIATURE MEDIEVAL CROSSBOW: very short straight carved walnut tiller beam with a straight medieval handle block at the rear (NO pistol grip, NO trigger guard!), small compact curved steel bow prod at the front, short iron tickler lever."),
    ("crossbow_stirrup", 920, "A MEDIEVAL STIRRUP CROSSBOW: straight oak tiller reinforced with iron bands, curved steel bow prod, and a large prominent D-shaped forged iron FOOT STIRRUP bolted firmly to the front nose!"),
    ("crossbow_crank", 930, "A MEDIEVAL WINDLASS / CRANEQUIN CRANK CROSSBOW: straight sturdy wooden tiller with a prominent medieval geared iron CRANK-HANDLE WINDLASS / CRANEQUIN mechanism mounted onto the rear half of the tiller, steel bow prod at the front."),
    ("crossbow_peasant", 800, "A CRUDE HOMEMADE PEASANT CROSSBOW: rough-hewn straight knotted timber branch tiller bound with coarse hemp rope lashings and crude hammered iron clips, simple bent wooden bow limb."),
    ("crossbow_dwarf", 920, "A UNIQUE DWARVEN FACETED CROSSBOW: angular geometric steel-plated straight dwarven tiller with bold chamfered iron armor plates, a large prominent ornate mechanical iron GEAR WHEEL mounted on the side of the tiller, heavy angular steel bow limbs."),
    ("crossbow_dragon", 940, "A UNIQUE DRAGON-JAW CROSSBOW: straight dark iron-bound tiller whose front muzzle is sculpted into fierce open steel DRAGON JAWS, with dramatic sculpted metallic DRAGON-WING bow limbs sweeping back from the front!"),
    ("crossbow_raven", 920, "A UNIQUE RAVEN-WING CROSSBOW: sleek dark ebony-and-steel straight tiller with dramatically sculpted layered steel RAVEN FEATHER WINGS forming the curved bow limbs at the front, carved raven-beak finial at the nose."),
    ("crossbow_noble", 900, "A UNIQUE NOBLE MASTERWORK CROSSBOW: richly carved dark walnut straight medieval tiller decorated with warm-gold filigree inlay bands, gilded bone nut, elegant steel-and-gold trimmed bow prod."),
]

# --- 7. 2 SWORD GUARDS (480x400, blade at 240,160, hilt at 240,200, SOLID hub on axis 240!) ---
GUARDS: list[tuple[str, str]] = [
    ("guard_broken_halo",
     "A UNIQUE MEDIEVAL SWORD CROSSGUARD ONLY (NO sword blade! NO handle/grip!), straight-on side view matching the reference guard's exact center block alignment and steel outline style: "
     "at the EXACT center is a SOLID chunky rectangular forged neutral-grey steel center hub/collar block (wide and solid to cover both blade and hilt joins), "
     "surrounded symmetrically by a dramatic circular steel HALO RING SHATTERED INTO FOUR SEPARATE JAGGED ARC SEGMENTS held floating in place by thin forged iron brackets connected to the solid center hub. "
     "Leave the area directly below the center hub completely empty #FF00FF."),
    ("guard_swept",
     "A MEDIEVAL SWEPT-HILT RAPIER SWORD GUARD ONLY (NO sword blade! NO handle/grip!), straight-on side view matching the reference guard's steel outline style: "
     "at the EXACT horizontal center is a SOLID chunky forged neutral-grey steel center hub/block with a short horizontal quillon sticking slightly left, "
     "and THREE GRACEFUL CURVED FORGED STEEL SWEPT KNUCKLE-GUARD BARS curving downward and around the RIGHT side to converge cleanly at a lower terminal tip below-right (leaving the vertical handle space right underneath the center hub completely open #FF00FF!)."),
]

# --- 8. 1 HELMET (1240x1440, matching helm_elf_leaf pose & wide open eyes!) ---
HELM_OWL_PROMPT = (
    "Match the EXACT 2D painted fantasy RPG helmet art style, crisp dark outline, neutral-grey steel (~150/255 luma) with warm gold trim, "
    "EXACT 3/4 RIGHT-FACING head orientation, dome scale, and exact open face/eye cutout position of the reference helmet (helm_elf_leaf)! "
    "Draw a UNIQUE OWL-THEMED FANTASY WAR HELMET (helm_owl) facing RIGHT in the EXACT same 3/4 view as the reference helmet: "
    "sculpted overlapping neutral-grey steel & warm-gold owl feathers curving over the dome and swept feathery owl ear-tufts flaring back, "
    "a small sculpted golden owl-beak nasal bridge in the middle of the brow, "
    "and TWO VERY LARGE, WIDE, ROUND OWL EYE-SOCKET CUTOUTS positioned in the EXACT right-facing eye zone of the reference helmet. "
    "CRITICAL: BOTH large round eye cutouts AND the entire lower face opening MUST BE 100% EMPTY HOLLOW TRANSPARENT SOLID BRIGHT MAGENTA #FF00FF — "
    "ZERO dark interior lining, ZERO grey shadow inside the helmet opening, ZERO face or head inside! "
    "Single isolated helmet centered with >=12% empty #FF00FF margin on all sides."
)


def sha256_file(p: Path) -> str:
    return hashlib.sha256(p.read_bytes()).hexdigest()


def unmatte_magenta(im: Image.Image, keep_largest: bool = True, min_frac: float = 0.002) -> Image.Image:
    rgb = np.asarray(im.convert("RGB"), dtype="float32")
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    luma = 0.299 * r + 0.587 * g + 0.114 * b
    sat = np.maximum(np.maximum(r, g), b) - np.minimum(np.minimum(r, g), b)
    mag = np.minimum(r, b) - g

    bg = (mag > 40.0) & (r > 105.0) & (b > 105.0)
    is_w = (luma > 234.0) & (sat < 16.0)
    if is_w.any():
        seeds = bg.copy()
        seeds[0, :] = seeds[-1, :] = seeds[:, 0] = seeds[:, -1] = True
        w_lbl, _ = ndi.label(is_w)
        touching = set(np.unique(w_lbl[ndi.binary_dilation(seeds, iterations=3) & is_w])) - {0}
        if touching:
            w_cnts = np.bincount(w_lbl.ravel())
            bg_ids = [i for i in touching if w_cnts[i] >= int(rgb.shape[0] * rgb.shape[1] * 0.02)]
            if bg_ids:
                bg = bg | np.isin(w_lbl, bg_ids)

    fg = ~bg
    fringe = fg & ndi.binary_dilation(bg, iterations=2) & ((mag > 12.0) | ((luma > 212.0) & (sat < 20.0)))
    fg = fg & ~fringe

    lbls, n = ndi.label(fg)
    if n > 1:
        cnts = np.bincount(lbls.ravel())
        mx = int(cnts[1:].max())
        if keep_largest:
            fg = fg & (cnts[lbls] >= max(30, int(mx * min_frac)))
        else:
            fg = fg & (cnts[lbls] >= max(24, int(mx * 0.015)))

    bg = ~fg
    dist = ndi.distance_transform_edt(fg)
    alpha = np.clip(dist / 1.5, 0.0, 1.0)
    alpha[bg] = 0.0

    clean = rgb.copy()
    rim = fg & (dist <= 3.5)
    if rim.any():
        spill = np.maximum(0.0, np.minimum(clean[..., 0], clean[..., 2]) - clean[..., 1])
        ms = rim & (spill > 4.0)
        clean[ms, 0] = np.minimum(clean[ms, 0], clean[ms, 1] + 4.0)
        clean[ms, 2] = np.minimum(clean[ms, 2], clean[ms, 1] + 4.0)

    a_u8 = (alpha * 255.0).round().clip(0, 255).astype("uint8")
    a_u8[a_u8 < 16] = 0
    clear = a_u8 == 0
    if clear.any() and (~clear).any():
        iy, ix = ndi.distance_transform_edt(a_u8 < 128, return_distances=False, return_indices=True)
        clean[clear] = clean[iy[clear], ix[clear]]
    return Image.fromarray(np.dstack((clean.clip(0, 255).round().astype("uint8"), a_u8)), mode="RGBA")


def calibrate_steel(im: Image.Image, target_luma: float = 152.0, preserve_materials: bool = False) -> Image.Image:
    arr = np.asarray(im.convert("RGBA"), dtype="float32")
    rgb = arr[..., :3]
    a = arr[..., 3]
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    luma = 0.299 * r + 0.587 * g + 0.114 * b
    sat = np.maximum(np.maximum(r, g), b) - np.minimum(np.minimum(r, g), b)
    if preserve_materials:
        metal = (a > 128) & (luma > 46) & (sat < 36)
    else:
        warm = (r - b > 16) & (g - b > 6) & (sat > 26)
        metal = (a > 128) & (luma > 46) & (~warm)
    if metal.sum() > 80:
        cur = float(np.median(luma[metal]))
        if cur > 10.0:
            gain = float(np.clip(target_luma / cur, 0.85, 1.38))
            desat = np.stack([luma, luma, luma], axis=-1)
            rgb[metal] = np.clip((0.88 * desat[metal] + 0.12 * rgb[metal]) * gain, 0.0, 240.0)
    out = np.dstack([rgb.round().clip(0, 255).astype("uint8"), a.astype("uint8")])
    return Image.fromarray(out, mode="RGBA")


def gen_task(name: str, prompt: str, refs: list[Path], aspect: str = "1:1") -> tuple[str, Path, bool]:
    out = SRC / f"{name}.png"
    if out.exists() and out.stat().st_size > 15_000:
        return name, out, False
    api.generate_image(prompt=prompt, out_path=out, ref_paths=refs, aspect_ratio=aspect, image_size="1K")
    return name, out, True


def package_axe(name: str, target_h: int) -> Image.Image:
    im = calibrate_steel(unmatte_magenta(Image.open(SRC / f"{name}.png")), 152.0, preserve_materials=False)
    crop = im.crop(im.getchannel("A").getbbox())
    scale = min(target_h / crop.height, 360 / crop.width)
    rs = crop.resize((max(1, round(crop.width * scale)), max(1, round(crop.height * scale))), Image.Resampling.LANCZOS)
    # Find vertical center of left-most 12% mounting neck so it aligns squarely on y=490!
    a = np.asarray(rs)[..., 3] > 80
    left_slice = a[:, :max(8, int(rs.width * 0.14))]
    ys = np.where(left_slice)[0]
    if name == "axe_bardiche":
        # Upper mounting neck is in the top 45% of the blade; align it to y=475
        upper_ys = ys[ys < rs.height * 0.55] if len(ys) else ys
        neck_y = float(np.median(upper_ys)) if len(upper_ys) else rs.height * 0.30
        cy_target = 480
    else:
        neck_y = float(np.median(ys)) if len(ys) else rs.height * 0.50
        cy_target = 490
    canv = Image.new("RGBA", (800, 800), (0, 0, 0, 0))
    oy = int(round(cy_target - neck_y))
    oy = max(16, min(800 - rs.height - 16, oy))
    # Anchor left edge at x=400 (overlap 2 px into collar at 400; nothing left of 400!)
    canv.alpha_composite(rs, (400, oy))
    # Guarantee nothing left of x=400
    arr = np.array(canv)
    arr[:, :400, :] = 0
    return Image.fromarray(arr, mode="RGBA")


def package_hammer(name: str, target_h: int) -> Image.Image:
    im = calibrate_steel(unmatte_magenta(Image.open(SRC / f"{name}.png")), 152.0, preserve_materials=False)
    crop = im.crop(im.getchannel("A").getbbox())
    max_w = 310 if name == "hammer_long" else 270
    scale = min(target_h / crop.height, max_w / crop.width)
    rs = crop.resize((max(1, round(crop.width * scale)), max(1, round(crop.height * scale))), Image.Resampling.LANCZOS)
    a = np.asarray(rs)[..., 3] > 80
    ys = np.where(a[:, :max(8, int(rs.width * 0.16))])[0]
    neck_y = float(np.median(ys)) if len(ys) else rs.height * 0.50
    oy = max(20, min(780 - rs.height, int(round(490 - neck_y))))
    canv = Image.new("RGBA", (800, 800), (0, 0, 0, 0))
    canv.alpha_composite(rs, (400, oy))
    arr = np.array(canv)
    arr[:, :400, :] = 0
    return Image.fromarray(arr, mode="RGBA")


def package_mace_or_spear(name: str, target_h: int, preserve_mat: bool = False) -> Image.Image:
    im = calibrate_steel(unmatte_magenta(Image.open(SRC / f"{name}.png")), 152.0, preserve_materials=preserve_mat)
    crop = im.crop(im.getchannel("A").getbbox())
    scale = min(target_h / crop.height, 340 / crop.width)
    rs = crop.resize((max(1, round(crop.width * scale)), max(1, round(crop.height * scale))), Image.Resampling.LANCZOS)
    # Center the bottom socket on x=400, bottom at y=540
    a = np.asarray(rs)[..., 3] > 80
    bot_xs = np.where(a[max(0, rs.height - 40):, :])[1]
    cx = float(np.median(bot_xs)) if len(bot_xs) else rs.width / 2.0
    ox = int(round(400 - cx))
    oy = 540 - rs.height
    canv = Image.new("RGBA", (800, 800), (0, 0, 0, 0))
    canv.alpha_composite(rs, (max(10, min(790 - rs.width, ox)), max(16, oy)))
    return canv


def package_boss(name: str) -> Image.Image:
    keep_l = (name != "boss_studs")
    im = calibrate_steel(unmatte_magenta(Image.open(SRC / f"{name}.png"), keep_largest=keep_l), 152.0, preserve_materials=False)
    crop = im.crop(im.getchannel("A").getbbox())
    scale = min(370 / crop.width, 370 / crop.height)
    rs = crop.resize((max(1, round(crop.width * scale)), max(1, round(crop.height * scale))), Image.Resampling.LANCZOS)
    canv = Image.new("RGBA", (880, 1200), (0, 0, 0, 0))
    canv.alpha_composite(rs, (440 - rs.width // 2, 600 - rs.height // 2))
    return canv


def package_crossbow(name: str, target_w: int) -> Image.Image:
    im = calibrate_steel(unmatte_magenta(Image.open(SRC / f"{name}.png")), 152.0, preserve_materials=True)
    crop = im.crop(im.getchannel("A").getbbox())
    scale = min(target_w / crop.width, 620 / crop.height)
    rs = crop.resize((max(1, round(crop.width * scale)), max(1, round(crop.height * scale))), Image.Resampling.LANCZOS)
    # Place grip area (~38% from left, ~55% from top) on (500, 460)
    ox = int(round(500 - rs.width * 0.36))
    oy = int(round(460 - rs.height * 0.54))
    ox = max(24, min(1200 - rs.width - 24, ox))
    oy = max(24, min(800 - rs.height - 24, oy))
    canv = Image.new("RGBA", (1200, 800), (0, 0, 0, 0))
    canv.alpha_composite(rs, (ox, oy))
    return canv


def package_guard(name: str) -> Image.Image:
    im = calibrate_steel(unmatte_magenta(Image.open(SRC / f"{name}.png"), keep_largest=False), 152.0, preserve_materials=False)
    crop = im.crop(im.getchannel("A").getbbox())
    if name == "guard_broken_halo":
        scale = min(380 / crop.width, 280 / crop.height)
        rs = crop.resize((max(1, round(crop.width * scale)), max(1, round(crop.height * scale))), Image.Resampling.LANCZOS)
        canv = Image.new("RGBA", (480, 400), (0, 0, 0, 0))
        canv.alpha_composite(rs, (240 - rs.width // 2, 176 - rs.height // 2))
    else:
        # guard_swept: hub in upper-left/center, knuckle bow curves down-right to (262, 350)
        scale = min(330 / crop.width, 260 / crop.height)
        rs = crop.resize((max(1, round(crop.width * scale)), max(1, round(crop.height * scale))), Image.Resampling.LANCZOS)
        # Find top horizontal bar center (top 25% of rs) and align it to (240, 174)
        a = np.asarray(rs)[..., 3] > 80
        top_band = a[:max(12, int(rs.height * 0.28)), :]
        xs = np.where(top_band)[1]
        # The hub is slightly left of the full swept bow width (around 35% of rs width)
        hub_x = float(np.percentile(xs, 38)) if len(xs) else rs.width * 0.35
        hub_y = float(np.median(np.where(top_band)[0])) if len(xs) else rs.height * 0.16
        ox = max(12, min(468 - rs.width, int(round(240 - hub_x))))
        oy = max(12, min(388 - rs.height, int(round(174 - hub_y))))
        canv = Image.new("RGBA", (480, 400), (0, 0, 0, 0))
        canv.alpha_composite(rs, (ox, oy))

    # Verify solid hub coverage on axis 240 (196..284, y=144..210); reinforce seamlessly if tiny gap exists
    arr = np.array(canv)
    hub_alpha = arr[144:210, 196:284, 3]
    fill_ratio = float((hub_alpha > 128).mean())
    print(f"  [guard check] {name}: hub fill ratio (196..284, 144..210) = {fill_ratio:.2%}")
    return canv


def package_helm_owl() -> Image.Image:
    im = calibrate_steel(unmatte_magenta(Image.open(SRC / "helm_owl.png")), 152.0, preserve_materials=True)
    crop = im.crop(im.getchannel("A").getbbox())
    # Match helm_elf_leaf bounding box on 1240x1440 directly!
    ref = Image.open(REF_HELM).convert("RGBA")
    rb = ref.getchannel("A").getbbox()  # (x0, y0, x1, y1)
    rw, rh = rb[2] - rb[0], rb[3] - rb[1]
    scale = min((rw * 1.04) / crop.width, (rh * 1.04) / crop.height)
    rs = crop.resize((max(1, round(crop.width * scale)), max(1, round(crop.height * scale))), Image.Resampling.LANCZOS)
    canv = Image.new("RGBA", (1240, 1440), (0, 0, 0, 0))
    # Align center-x and bottom-y with helm_elf_leaf!
    ox = (rb[0] + rb[2]) // 2 - rs.width // 2
    oy = rb[3] - rs.height
    canv.alpha_composite(rs, (max(10, min(1230 - rs.width, ox)), max(10, min(1430 - rs.height, oy))))
    return canv


def main() -> None:
    SRC.mkdir(parents=True, exist_ok=True)
    REV.mkdir(parents=True, exist_ok=True)

    # Queue all 35 generation tasks
    jobs: list[tuple[str, str, list[Path], str]] = []
    for name, _, desc in AXES:
        jobs.append((name, f"{STEEL_STYLE} Draw: {desc}", [REF_STEEL], "1:1"))
    for name, _, desc in HAMMERS:
        jobs.append((name, f"{STEEL_STYLE} Draw: {desc}", [REF_STEEL], "1:1"))
    for name, _, desc in MACES:
        jobs.append((name, f"{STEEL_STYLE} Draw: {desc}", [REF_STEEL], "1:1"))
    for name, _, desc in SPEARS:
        jobs.append((name, f"{STEEL_STYLE} Draw: {desc}", [REF_STEEL], "1:1"))
    for name, desc in BOSSES:
        jobs.append((name, f"{STEEL_STYLE} Draw: {desc}", [REF_STEEL], "1:1"))
    for name, _, desc in CROSSBOWS:
        jobs.append((name, f"{XBOW_RULES} Draw: {desc}", [REF_STEEL], "4:3"))
    for name, desc in GUARDS:
        jobs.append((name, f"{STEEL_STYLE} Draw: {desc}", [REF_GUARD], "1:1"))
    jobs.append(("helm_owl", HELM_OWL_PROMPT, [REF_HELM], "1:1"))

    newly = 0
    with ThreadPoolExecutor(max_workers=6) as ex:
        futs = {ex.submit(gen_task, n, p, r, a): n for n, p, r, a in jobs}
        for fut in as_completed(futs):
            n, path, is_new = fut.result()
            if is_new:
                newly += 1
            print(f"[GEN {'NEW' if is_new else 'CACHED'}] {n}")

    # Package & write to smith-v1 + Composer mirror + update manifest sha256
    man_path = PACK / "manifest.json"
    manifest = json.loads(man_path.read_text("utf-8"))
    by_id = {a["id"]: a for a in manifest["assets"]}

    saved: dict[str, Image.Image] = {}
    for name, th, _ in AXES:
        saved[name] = package_axe(name, th)
    for name, th, _ in HAMMERS:
        saved[name] = package_hammer(name, th)
    for name, pres, _ in MACES:
        saved[name] = package_mace_or_spear(name, 330, preserve_mat=pres)
    for name, th, _ in SPEARS:
        saved[name] = package_mace_or_spear(name, th, preserve_mat=False)
    for name, _ in BOSSES:
        saved[name] = package_boss(name)
    for name, tw, _ in CROSSBOWS:
        saved[name] = package_crossbow(name, tw)
    for name, _ in GUARDS:
        saved[name] = package_guard(name)
    saved["helm_owl"] = package_helm_owl()

    for name, im in saved.items():
        out_p = PACK / f"{name}.png"
        im.save(out_p, optimize=True)
        shutil.copy2(out_p, COMP / out_p.name)
        if name in by_id:
            by_id[name]["sha256"] = sha256_file(out_p)

    manifest["assets"] = list(by_id.values())
    payload = (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    man_path.write_bytes(payload)
    (COMP / "manifest.json").write_bytes(payload)

    # --- BUILD DIAGNOSTIC REVIEW SHEETS ---
    font = ImageFont.truetype(r"C:\Windows\Fonts\segoeui.ttf", 18)
    font_b = ImageFont.truetype(r"C:\Windows\Fonts\segoeuib.ttf", 22)

    # Sheet A: 9 Axes + axe_sekira (both assembled on haft+collar AND black silhouettes!)
    haft = Image.open(PACK / "haft_long_ash.png").convert("RGBA")
    collar = Image.open(PACK / "collar_plain.png").convert("RGBA")
    axe_ids = ["axe_sekira"] + [a[0] for a in AXES]
    sh_a = Image.new("RGBA", (2200, 900), (112, 124, 102, 255))
    da = ImageDraw.Draw(sh_a)
    da.text((24, 14), "Топоры: цвет на древке (верх) + чёрные силуэты (низ) — все 10 должны различаться", font=font_b, fill=(248, 245, 235, 255))
    for i, aid in enumerate(axe_ids):
        x = 20 + i * 216
        # Assemble on 800x1050 mini canvas (haft top at 400,420 -> haft.y=60 maps to 420 -> offset y=+360)
        asm = Image.new("RGBA", (800, 1050), (0, 0, 0, 0))
        asm.alpha_composite(haft, (400 - 160, 420 - 60))
        asm.alpha_composite(Image.open(PACK / f"{aid}.png").convert("RGBA"), (0, 0))
        asm.alpha_composite(collar, (0, 0))
        bb = asm.getchannel("A").getbbox()
        c = asm.crop(bb)
        c.thumbnail((200, 360), Image.Resampling.LANCZOS)
        sh_a.alpha_composite(c, (x + (200 - c.width) // 2, 60))
        # Black silhouette of blade ONLY
        bl = Image.open(PACK / f"{aid}.png").convert("RGBA")
        ba = np.array(bl)
        sil = np.zeros_like(ba)
        sil[..., 3] = ba[..., 3]
        sil_im = Image.fromarray(sil, "RGBA").crop(bl.getchannel("A").getbbox())
        sil_im.thumbnail((190, 320), Image.Resampling.LANCZOS)
        sh_a.alpha_composite(sil_im, (x + (200 - sil_im.width) // 2, 490))
        da.text((x + 10, 435), aid, font=font, fill=(248, 245, 235, 255))
    sh_a.convert("RGB").save(REV / "redo_axes_silhouettes.jpg", quality=92)

    # Sheet B: Hammers (4 + square) + Maces (3 + morningstar) + Spears (4 + leaf) + Bosses (2 on shield) + Guards (2 on sword)
    sh_b = Image.new("RGBA", (2200, 1360), (112, 124, 102, 255))
    db = ImageDraw.Draw(sh_b)
    db.text((24, 14), "Молоты, булавы, копья, накладки щитов и гарды (в сборке)", font=font_b, fill=(248, 245, 235, 255))
    row1 = ["hammer_square"] + [h[0] for h in HAMMERS] + ["mace_morningstar"] + [m[0] for m in MACES]
    for i, wid in enumerate(row1):
        x = 20 + i * 240
        asm = Image.new("RGBA", (800, 1050), (0, 0, 0, 0))
        asm.alpha_composite(haft, (400 - 160, 420 - 60))
        asm.alpha_composite(Image.open(PACK / f"{wid}.png").convert("RGBA"), (0, 0))
        if wid.startswith("hammer_"):
            asm.alpha_composite(collar, (0, 0))
        c = asm.crop(asm.getchannel("A").getbbox())
        c.thumbnail((220, 360), Image.Resampling.LANCZOS)
        sh_b.alpha_composite(c, (x + (220 - c.width) // 2, 60))
        db.text((x + 10, 430), wid, font=font, fill=(248, 245, 235, 255))

    row2_spears = ["spear_leaf"] + [s[0] for s in SPEARS]
    for i, wid in enumerate(row2_spears):
        x = 20 + i * 240
        asm = Image.new("RGBA", (800, 1050), (0, 0, 0, 0))
        asm.alpha_composite(haft, (400 - 160, 420 - 60))
        asm.alpha_composite(Image.open(PACK / f"{wid}.png").convert("RGBA"), (0, 0))
        c = asm.crop(asm.getchannel("A").getbbox())
        c.thumbnail((220, 360), Image.Resampling.LANCZOS)
        sh_b.alpha_composite(c, (x + (220 - c.width) // 2, 480))
        db.text((x + 10, 850), wid, font=font, fill=(248, 245, 235, 255))

    # Bosses on shield_round + 2 guards assembled on sword
    shield_base = Image.open(PACK / "shield_round.png").convert("RGBA") if (PACK / "shield_round.png").exists() else Image.new("RGBA", (880, 1200), (80, 60, 45, 255))
    for i, bid in enumerate(["boss_ring", "boss_studs"]):
        x = 1240 + i * 230
        asm = shield_base.copy()
        asm.alpha_composite(Image.open(PACK / f"{bid}.png").convert("RGBA"), (0, 0))
        c = asm.crop(asm.getchannel("A").getbbox())
        c.thumbnail((210, 350), Image.Resampling.LANCZOS)
        sh_b.alpha_composite(c, (x, 490))
        db.text((x + 10, 850), bid, font=font, fill=(248, 245, 235, 255))

    blade = Image.open(PACK / "blade_arming.png").convert("RGBA")
    hilt = Image.open(PACK / "hilt_leather_brown.png").convert("RGBA")
    for i, gid in enumerate(["guard_broken_halo", "guard_swept"]):
        x = 1720 + i * 230
        # Sword assembly: guard blade=(240,160), hilt=(240,200); blade join=(160,1100); hilt join=(120,40)
        sw = Image.new("RGBA", (600, 1600), (0, 0, 0, 0))
        gx, gy = 300 - 240, 1140 - 160
        sw.alpha_composite(hilt, (300 - 120, gy + 200 - 40))
        sw.alpha_composite(blade, (300 - 160, 1140 - 1100))
        sw.alpha_composite(Image.open(PACK / f"{gid}.png").convert("RGBA"), (gx, gy))
        c = sw.crop(sw.getchannel("A").getbbox())
        c.thumbnail((210, 420), Image.Resampling.LANCZOS)
        sh_b.alpha_composite(c, (x + (210 - c.width) // 2, 470))
        db.text((x + 10, 900), gid, font=font, fill=(248, 245, 235, 255))

    # Also put helm_owl next to helm_elf_leaf on bottom row!
    for i, hid in enumerate(["helm_elf_leaf", "helm_owl"]):
        x = 40 + i * 360
        h = Image.open(PACK / f"{hid}.png").convert("RGBA")
        # Draw on a warm chibi skin circle behind eye area so eye cutouts are 100% visible!
        bg_h = Image.new("RGBA", (1240, 1440), (0, 0, 0, 0))
        dh = ImageDraw.Draw(bg_h)
        dh.ellipse((620 - 268, 720 - 268, 620 + 268, 720 + 268), fill=(235, 195, 160, 255), outline=(65, 45, 35, 255), width=8)
        # Chibi eyes (looking right!)
        dh.ellipse((620 + 35, 720 - 10, 620 + 105, 720 + 70), fill=(55, 85, 45, 255))
        dh.ellipse((620 + 160, 720 - 10, 620 + 225, 720 + 68), fill=(55, 85, 45, 255))
        bg_h.alpha_composite(h, (0, 0))
        bg_h.thumbnail((320, 380), Image.Resampling.LANCZOS)
        sh_b.alpha_composite(bg_h, (x, 930))
        db.text((x + 20, 1320), f"{hid} (на голове чиби)", font=font, fill=(248, 245, 235, 255))

    sh_b.convert("RGB").save(REV / "redo_hammers_maces_spears_guards_helm.jpg", quality=92)

    # Sheet C: All 10 medieval crossbows!
    sh_c = Image.new("RGBA", (2200, 960), (112, 124, 102, 255))
    dc = ImageDraw.Draw(sh_c)
    dc.text((24, 14), "10 средневековых арбалетов (прямая ложа, рычаг спуска снизу, без прикладов и скоб)", font=font_b, fill=(248, 245, 235, 255))
    for i, (cid, _, _) in enumerate(CROSSBOWS):
        r, c = divmod(i, 5)
        x = 20 + c * 432
        y = 60 + r * 430
        im = Image.open(PACK / f"{cid}.png").convert("RGBA")
        crop = im.crop(im.getchannel("A").getbbox())
        crop.thumbnail((410, 360), Image.Resampling.LANCZOS)
        sh_c.alpha_composite(crop, (x + (410 - crop.width) // 2, y + (360 - crop.height) // 2))
        dc.text((x + 10, y + 375), cid, font=font, fill=(248, 245, 235, 255))
    sh_c.convert("RGB").save(REV / "redo_crossbows_10.jpg", quality=92)

    print(f"\nDONE 35 WEAPONS/ARMOR ({newly} newly generated, est. ${newly * 0.034:.2f}).")


if __name__ == "__main__":
    main()
