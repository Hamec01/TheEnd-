"""Fits the artist's helmets, crests, belts and small arms to the chibi and to one another.

Reads the drawings as they were handed in (kept in art-reviews/smith-v1-fit/original, made on the first run) and the
magenta sources beside them, writes the fitted ones to assets/smith-v1 and to Asset Composer, and notes in both
manifests what the game needs: where a crest stands on a helmet, how big a small thing is. Safe to run again.
"""
import hashlib, importlib.util, json, os, shutil, sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
import numpy as np
from PIL import Image, ImageChops, ImageDraw
from scipy import ndimage as ndi
import seat as seating

ROOT = Path(__file__).resolve().parents[2]
PACK, REVIEW = ROOT / "assets/smith-v1", ROOT / "art-reviews"
COMPOSER = Path(os.environ.get("ASSET_COMPOSER", r"E:\vectoreditor\artifacts\asset-composer")) / "public/asset-packs/smith-v1"
KEPT = REVIEW / "smith-v1-fit/original"

def artist(path):
    spec = importlib.util.spec_from_file_location(Path(path).stem, REVIEW / path); m = importlib.util.module_from_spec(spec); spec.loader.exec_module(m); return m
Q12, Q10 = artist("smith-v1-q12/package_q12.py"), artist("smith-v1-q10-armor/package_q10_armor.py")

DONE = KEPT.parent / "fitted.json"                     # what this script wrote last: anything else in the pack is a new drawing
fitted = json.loads(DONE.read_text("utf-8")) if DONE.exists() else {}
def sha(path): return hashlib.sha256(path.read_bytes()).hexdigest()
def original(name):
    kept, now = KEPT / f"{name}.png", PACK / f"{name}.png"
    if kept.exists() and sha(now) not in (sha(kept), fitted.get(name)):
        n = 1
        while (old := KEPT / f"{name}.{n}.png").exists(): n += 1
        kept.rename(old)
    if not kept.exists(): kept.parent.mkdir(parents=True, exist_ok=True); shutil.copy2(now, kept)
    return Image.open(kept).convert("RGBA")
def box(im): return im.getchannel("A").point(lambda v: 255 if v > 40 else 0).getbbox()
def scaled(im, sx, sy=None): return im.resize((round(im.width * sx), round(im.height * (sy or sx))), Image.Resampling.LANCZOS)
def laid(im, size, x, y):
    out = Image.new("RGBA", size); out.paste(im, (round(x), round(y))); return out

# ---- Helmets: 4 points to a unit of the chibi, the middle of the head at 620, 720. The face shows through the open ones. ----
CLOSED = {"great", "armet", "gladiator", "visor_grid", "skull", "dwarf_face"}
BOWLS = {"skullcap", "kettle"}                       # drawn from below: the near edge would lie across the face
LEFT = {"gladiator", "visor_grid", "dragon", "skull", "owl"}   # drawn looking left; the chibi looks right
DARK = {"leather_cap"}                               # the helmet itself is dark: only what lies under its band is the inside
# The far cheek piece is seen from its inside, so it hangs behind the face: its boxes, in shares of the drawing.
INNER = {"nasal": [(.94, .52, 1, .75), (.66, .745, 1, 1)], "spangen": [(.9, .7, 1, 1), (.72, .795, 1, 1)], "round_cheeks": [(.84, .55, 1, 1), (.76, .69, 1, 1)],
    "leather_cap": [(.7, .56, 1, 1)], "thorn": [(.78, .66, 1, 1), (.68, .78, 1, 1)],
    "bull": [(.72, .66, 1, 1), (.815, .47, 1, 1)], "crown_war": [(.84, .5, 1, 1)], "sun": [(.8, .66, 1, 1)]}
ONE = {"sallet", "wolf", "leather_cap"}               # only the opening for the face is cut: a slit or an eye above it stays dark
CREST = {"skullcap", "nasal", "kettle", "bascinet", "sallet", "great", "burgonet", "leather_cap", "round_cheeks", "armet", "visor_grid", "barbute"}

WIPE = {"sallet": [[(562, 880), (611, 880), (611, 938), (562, 938)], [(752, 824), (830, 824), (830, 1040), (752, 1040)]], "spangen": [[(530, 852), (752, 852), (752, 955), (546, 955)], [(240, 966), (262, 878), (300, 966)]]}   # threads left on the canvas after the cut
def opening(im, thin, under=False, one=False):
    """How far every point is from the dark inside; the inside of the face alone; both None when there is none."""
    a = np.asarray(im).astype(float); dark = (a[..., 3] > 200) & (a[..., :3] @ [.299, .587, .114] < 76) & (a[..., :3].max(-1) - a[..., :3].min(-1) < 45)
    core = ndi.distance_transform_edt(dark) > thin
    names, n = ndi.label(core); sizes = np.bincount(names.ravel()); sizes[0] = 0; big = np.where(sizes > 700)[0]
    if under and len(big): floor = np.where(names == sizes.argmax())[0].min(); big = [i for i in big if np.where(names == i)[0].min() > floor - 5]
    if one and len(big): big = [sizes.argmax()]
    return (ndi.distance_transform_edt(~np.isin(names, big)), names == sizes.argmax()) if len(big) else (None, None)
def helmet(name, ask=False):
    # What is set by hand above is for one drawing: a new one of the artist's is taken as it comes.
    mine = seating.seats.get(name, {}).get("hand") == sha(KEPT / f"helm_{name}.png")[:16] if (KEPT / f"helm_{name}.png").exists() else False
    left, one, inner, wipe = (name in LEFT, name in ONE, INNER.get(name), WIPE.get(name, [])) if mine else (False, False, None, [])
    im = original(f"helm_{name}")
    if left: im = im.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
    far, face = opening(im, 6 if name in CLOSED else 12, name in DARK, one); alpha = np.asarray(im)[..., 3] / 255; inside = np.clip(8 - far, 0, 1) if far is not None else np.zeros(alpha.shape)
    if name in CLOSED: front, back, hang = alpha, np.zeros(alpha.shape), np.zeros(alpha.shape)
    else:
        cut = 1 - inside
        if name in BOWLS:
            for x in np.where((inside > 0).any(0))[0]: cut[np.argmax(inside[:, x] > 0):, x] = 0
        solid = (cut > 0) & (alpha > .16); thick = ndi.distance_transform_edt(solid) > 7; keep = ndi.distance_transform_edt(~thick) < 12
        names, n = ndi.label(solid & keep); sizes = np.bincount(names.ravel()); sizes[0] = 0; keep &= sizes[names] > sizes.max() * .02
        if name in BOWLS: keep &= names == sizes.argmax()
        front, back, hang = alpha * cut * keep, np.zeros(alpha.shape), np.zeros(alpha.shape)
        if name not in BOWLS and name != "sallet":
            back = alpha * (1 - cut * keep)
            if inner:
                l, t, r, b = box(im); behind = np.zeros(alpha.shape)
                for x0, y0, x1, y1 in inner: behind[int(t + (b - t) * y0):int(t + (b - t) * y1) + 2, int(l + (r - l) * x0):int(l + (r - l) * x1) + 2] = 1
                front, hang = front * (1 - behind), alpha * behind
    hole = inside > .5
    if name in BOWLS: hole = np.zeros(alpha.shape, bool)
    job = (name, sha(KEPT / f"helm_{name}.png")[:16] + repr((left, name in BOWLS, one, inner)), im, front > .5, hole, name in CLOSED)
    if ask: return job
    p = seating.seat(*job)
    def layer(weight): a = np.asarray(im).copy(); a[..., 3] = (weight * 255).round().astype("uint8"); return seating.onto(Image.fromarray(a), p)
    out = layer(front)
    # What is behind the head is seen only beside it.
    skull = Image.new("L", out.size); skull.paste(Image.fromarray((seating.FACE[..., 0] * 255).astype("uint8")).resize((1440, 1440), Image.Resampling.BICUBIC), (0, 0)); skull = np.asarray(skull) / 255.
    for weight, lowest in ((hang, 1440), (back, 960)):
        if not weight.any(): continue
        under = layer(weight); a = np.asarray(under).copy(); a[..., 3] = (a[..., 3] * (1 - skull)).astype("uint8"); a[lowest:, :, 3] = 0; under = Image.fromarray(a); under.alpha_composite(out); out = under
    for spot in wipe:
        gone = Image.new("L", out.size, 255); ImageDraw.Draw(gone).polygon(spot, fill=0); out.putalpha(ImageChops.multiply(out.getchannel("A"), gone))
    more = {}
    if name in CREST:
        a = np.asarray(out)[..., 3] > 128; tops = np.where(a.any(0), a.argmax(0), 9999); at = int(np.median(np.where(tops <= tops.min() + 3)[0])); more = {"crest": [at, int(tops.min())]}
    return f"helm_{name}", out, more

# ---- Crests: whole, from the source; the joint is the foot that stands on "crest" of a helmet. ----
def crest(name):
    im = Q12.calibrate_steel(Q12.unmatte_magenta(Image.open(Q12.SRC / f"plume_{name}.png")), 152.0, preserve_materials=True)
    original(f"plume_{name}"); art = im.crop(im.getchannel("A").getbbox()); s = min(520 / art.width, 330 / art.height); art = scaled(art, s)
    a = np.asarray(art)[..., 3] > 128; foot = FEET.get(name)
    if foot: fx, fy = foot[0] * art.width, foot[1] * art.height
    else: low = a[int(art.height * .97):]; fx, fy = float(np.where(low)[1].mean()), art.height
    return f"plume_{name}", laid(art, (1240, 1440), 620 - fx, 460 - fy + 22), {"joint": [620, 460]}
FEET = {"red": (.17, .86), "black": (.17, .8), "white": (.88, .97), "horns_ram": (.63, .4), "brush": (.6, .95)}

# ---- Belts: the back of the ring is behind the body. Edge of the front, waist and lowest point in the source. ----
LOW, FLAT = 1150, .88                               # where the body ends, and how much shorter it is than it was drawn
def cuirass(name):
    im = original(name); b = box(im); art = scaled(im.crop(b), 1, FLAT); return name, laid(art, (1120, 1240), b[0], LOW - art.height), {}
def pauldrons(name):
    im = original(name); out = Image.new("RGBA", (1120, 1240))
    for x0, x1, at in ((0, 560, 46), (560, 1120, None)):
        half = im.crop((x0, 0, x1, 1240)); art = scaled(half.crop(box(half)), 1.14, 1.06); x = at if at is not None else 1086 - art.width; out.alpha_composite(art, (x, 338 if at is not None else 330))
    return name, out, {}
BELTS = {
    "wide": None, "cloth": None,
    "leather": [(46, 350), (130, 425), (250, 468), (400, 482), (498, 484), (508, 415), (750, 398), (790, 400), (880, 378), (900, 392), (945, 352), (990, 335)],
    "skirt_plates": [(180, 160), (250, 200), (370, 218), (570, 220), (578, 204), (720, 190), (760, 192), (800, 186), (850, 160)],
    "skirt_mail": [(128, 180), (200, 228), (330, 256), (500, 258), (592, 256), (600, 228), (770, 214), (800, 212), (870, 200), (890, 168), (930, 168)],
    "skirt_leather": [(155, 150), (230, 206), (370, 230), (560, 231), (648, 228), (656, 212), (800, 198), (870, 192), (890, 162), (925, 155)],
    "trophy": [(150, 215), (190, 252), (300, 282), (500, 293), (528, 262), (600, 222), (720, 208), (800, 226), (856, 262), (900, 222)],
    "noble": [(195, 120), (240, 152), (340, 168), (450, 172), (480, 146), (560, 132), (650, 116), (730, 132), (800, 160), (850, 122)],
}
def belt(name):
    if not BELTS[name]: im = original(f"belt_{name}"); b = box(im); return f"belt_{name}", laid(im.crop(b), (1120, 1240), b[0], b[1] + 48), {}
    original(f"belt_{name}"); im = Q10.calibrate_steel(Q10.unmatte_magenta(Image.open(Q10.SRC / f"belt_{name}.png"), keep_largest=False), 153.0, preserve_materials=True)
    edge = BELTS[name]; a = np.asarray(im).copy(); xs = np.arange(a.shape[1]); top = np.interp(xs, *zip(*edge))
    a[..., 3] = (a[..., 3] * np.clip(np.arange(a.shape[0])[:, None] - top, 0, 1)).astype("uint8")
    names, n = ndi.label(a[..., 3] > 0); sizes = np.bincount(names.ravel()); sizes[0] = 0; a[..., 3][sizes[names] < 4000] = 0
    im = Image.fromarray(a); b = im.getchannel("A").getbbox(); art = im.crop(b); left, right = edge[0][0], edge[-1][0]
    sx = 700 / (right - left); at = 812; sy = min(sx, (1228 - at) / art.height) if name != "leather" else sx * .62
    art = scaled(art, sx, sy); return f"belt_{name}", laid(art, (1120, 1240), 580 - ((left + right) / 2 - b[0]) * sx, at), {}

def badge(name):
    # Below the chin and above the belt: higher up the head hides it.
    im = original(f"crest_{name}"); art = scaled(im.crop(box(im)), .9)
    if name == "wolf": art = art.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
    return f"crest_{name}", laid(art, (1120, 1240), 600 - art.width / 2, 655 - art.height / 2), {}

# ---- Guards whose sleeve lay under the joint, so that the blade hung in the air above it, or above the hilt: moved onto it. ----
UP = {"bat": 46, "raven": 24, "sabre_bow": -13, "vine": -11}
def guard(name):
    im = original(f"guard_{name}"); return f"guard_{name}", laid(im, im.size, 0, -UP[name]), {}

# Heads of the tools: the mouth of the socket as drawn and the slant of its axis; all stand upright on the haft, the mouth at 400, 512.
TOOLS = {"pickaxe": (288, 499, 40), "shovel": (328, 501, 28), "scythe": (504, 512, 13), "rake": (474, 507, -13), "hoe": (533, 505, 0), "adze": (445, 499, 22), "sickle": (448, 510, 0), "mining_hammer": (408, 510, 0), "mattock": (384, 512, 0)}
def tool(name):
    im = original(f"tool_{name}"); x, y, turn = TOOLS[name]; wide = Image.new("RGBA", (1600, 1600)); wide.paste(im, (800 - x, 800 - y))
    if turn: wide = wide.rotate(turn, Image.Resampling.BICUBIC)
    return f"tool_{name}", wide.crop((400, 288, 1200, 1088)), {}
def moon():
    # The belly of a bow looks right, the string is on the left: this one was handed in the other way round.
    return "bow_moon", original("bow_moon").transpose(Image.Transpose.FLIP_LEFT_RIGHT), {}

# ---- Patterns laid over steel: these were too faint to be seen at the size of the game. ----
FAINT = {"leaf": 3.2, "sun": 3.2, "scale": 2.2, "crack": 2.4}
def pattern(name):
    a = np.asarray(original(f"pattern_{name}")).copy(); a[..., 3] = np.clip(a[..., 3] * FAINT[name], 0, 235).astype("uint8"); return f"pattern_{name}", Image.fromarray(a), {}

# ---- How long the thing is, in cm: each was drawn to fill its canvas. ----
CM = {"small_knuckles": 13, "small_claws": 26, "small_punch_dagger": 24, "small_katar": 36, "small_throwing_knife": 24, "small_throwing_star": 12, "small_chakram": 24, "small_throwing_axe": 36, "small_dart": 28,
    "small_bolas": 40, "small_sai": 42, "small_stiletto": 32, "small_sickle_war": 42, "small_caltrops": 14, "small_bear_claws": 26, "small_bat_star": 18, "small_moon_ring": 36, "small_fang_dagger": 30,
    "tool_horseshoe": 14, "tool_nails": 9, "tool_drawknife": 36, "tool_saw": 55}

def main(only=()):
    """All of them, or only the ones named: fit_art.py helm_sallet tool_hoe."""
    path = PACK / "manifest.json"; book = json.loads(path.read_text("utf-8")); rows = {a["id"]: a for a in book["assets"]}
    jobs = [(helmet, i[5:]) for i in rows if i.startswith("helm_")] + [(crest, i[6:]) for i in rows if i.startswith("plume_")] + [(belt, n) for n in BELTS] + [(tool, n) for n in TOOLS] + [(cuirass, i) for i in rows if i.startswith("cuirass_") or i == "smith_apron"] + [(pauldrons, i) for i in rows if i.startswith("pauldrons_")] + [(badge, i[6:]) for i in rows if i.startswith("crest_")] + [(pattern, n) for n in FAINT] + [(guard, n) for n in UP] + [(lambda _: moon(), None)]
    todo = [helmet(i[5:], True) for i in rows if i.startswith("helm_")]; seating.many([j for j in todo if seating.seats.get(j[0], {}).get("key") != j[1]])
    if only: jobs = [j for j in jobs if any(o.endswith(f"_{j[1]}") for o in only)]
    with ThreadPoolExecutor(6) as pool:
        for name, im, more in pool.map(lambda j: j[0](j[1]), jobs):
            for folder in (PACK, COMPOSER): im.save(folder / f"{name}.png")
            fitted[name] = sha(PACK / f"{name}.png")
            DONE.write_text(json.dumps(fitted, indent=1), "utf-8", newline="\n")   # at once: a broken run must not take its own work for a new drawing
            if "sha256" in rows[name]: rows[name]["sha256"] = fitted[name]
            rows[name].pop("crest", None); rows[name].update(more)
    for name, cm in CM.items():
        b = box(Image.open(PACK / f"{name}.png").convert("RGBA")); rows[name]["pixelsPerCm"] = round(max(b[2] - b[0], b[3] - b[1]) / cm, 1); rows[name]["lengthCm"] = cm
    text = json.dumps(book, ensure_ascii=False, indent=2) + "\n"
    for folder in (PACK, COMPOSER): (folder / "manifest.json").write_text(text, "utf-8", newline="\n")
    seating.keep(); DONE.write_text(json.dumps(fitted, indent=1), "utf-8", newline="\n")
    print(f"{len(jobs)} drawings fitted, {len(CM)} sizes noted")
if __name__ == "__main__": main(sys.argv[1:])
