"""The artist's grindstone set turning: his sheet had one and the same picture six times. The stone's face is unrolled and turned, chips run over its rim,
the crank goes round, the rod and the treadle go with it. Made from the first cell of the sheet as it was in git, kept beside this script.
python -X utf8 tools/smithy/grindstone.py  -> assets/smith-v1/grindstone.png and its row in the manifest."""
import hashlib, json, math, os
import numpy as np
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__)); PACK = os.path.join(HERE, '..', '..', 'assets', 'smith-v1'); STILL = os.path.join(HERE, 'grindstone-still.png')
CELL, FRAMES, FPS, BIG = 210, 12, 16, 4
FACE, RX, RY, BACK = (114.5, 65.0), 43.0, 55.5, (-16.5, -3.5)        # The stone's face, and where its other side lies.
PIVOT, CRANK = (140.0, 72.0), 13.0                                   # The end of the shaft and the length of the crank.
PEDAL, HINGE, TIP = [(94, 163), (103, 156), (143, 171), (141, 181), (127, 186), (94, 170)], 96.0, (137.0, 181.0)
CHIPS = [(0.2, .30, 1.0), (1.35, .20, .7), (2.3, .34, 1.0), (3.3, .18, .8), (4.2, .28, 1.0), (5.3, .22, .7)]   # Angle, how deep into the face, how far over the rim.

if not os.path.exists(STILL): Image.open(os.path.join(PACK, 'grindstone.png')).convert('RGBA').crop((0, 0, CELL, CELL)).save(STILL)
still = np.array(Image.open(STILL).convert('RGBA')).astype(float) / 255
yy, xx = np.mgrid[0:CELL, 0:CELL].astype(float)

def sample(a, x, y):
    x = np.clip(x, 0, CELL - 1.001); y = np.clip(y, 0, CELL - 1.001); x0 = x.astype(int); y0 = y.astype(int); fx = (x - x0)[..., None]; fy = (y - y0)[..., None]
    return (a[y0, x0] * (1 - fx) + a[y0, x0 + 1] * fx) * (1 - fy) + (a[y0 + 1, x0] * (1 - fx) + a[y0 + 1, x0 + 1] * fx) * fy
def poly(points, blur=0):
    m = Image.new('L', (CELL * BIG,) * 2); ImageDraw.Draw(m).polygon([(x * BIG, y * BIG) for x, y in points], fill=255); return np.array(m.resize((CELL, CELL), Image.LANCZOS)) / 255
def over(a, b, m=1.0):
    """b over a, colours not multiplied."""
    ba = b[..., 3:] * (m if np.isscalar(m) else m[..., None]); out = ba + a[..., 3:] * (1 - ba); rgb = (b[..., :3] * ba + a[..., :3] * a[..., 3:] * (1 - ba)) / np.maximum(out, 1e-6); return np.concatenate([rgb, out], 2)

# ---------- The frame without crank and rod: along the grain of the wood from one side of them to the other ----------
bare = still.copy(); multiplied = still.copy(); multiplied[..., :3] *= multiplied[..., 3:]
for y in range(77, 190):
    if y < 112: left, right = 133.5, 143.5
    else: left, right = 136 - (y - 112) * .1, 151 - (y - 112) * .11
    if 100 <= y < 121: right = 152
    if y > 168: left = 132
    slope = -.23 if y < 126 else 0
    if y > 168: continue  # Down there the rod's foot lies on the treadle, which is laid anew.
    for x in range(int(left), int(right) + 1):
        t = (x - left) / (right - left); ends = [multiplied[min(209, max(0, round(y + slope * (e - x)))), int(e)] for e in (left - 1, right + 1)]; v = ends[0] * (1 - t) + ends[1] * t; bare[y, x] = [*(v[:3] / max(v[3], 1e-6)), v[3]]
treadle = still.copy(); treadle[..., 3] *= poly(PEDAL)
for y in range(150, 190):  # The wood of the treadle under the rod.
    for x in range(132, 144):
        if treadle[y, x, 3] > 0: treadle[y, x, :3] = still[min(189, y), 128 + (x - 132) // 4, :3] if still[min(189, y), 128 + (x - 132) // 4, 3] > .5 else still[176, 122, :3]
gone = poly(PEDAL); gone[:, :95] = 0; bare[..., 3] *= 1 - np.maximum(gone, ((yy > 160) & (xx > 131) & (xx < 146) & (yy < 190)).astype(float))

# ---------- The face unrolled, angle by radius; what hides it is filled from the same ring ----------
u = (xx - FACE[0]) / RX; v = (yy - FACE[1]) / RY; radius = np.hypot(u, v); angle = np.arctan2(v, u)
grey = still[..., :3]; light = grey.mean(2); warm = grey[..., 0] - grey[..., 2]
hidden = (still[..., 3] < .98) | (light < .42) | (warm > .30); hidden |= (yy > 60) & (xx > 104) & (xx < 152) & (yy > 50); hidden |= yy > 101 - .235 * (xx - 62)
A, R = 720, 110; angles = np.linspace(0, 2 * math.pi, A, endpoint=False); disc = np.zeros((A, R, 3)); known = np.zeros((A, R), bool)
for r in range(R):
    q = r / (R - 1) * .985; X = FACE[0] + RX * q * np.cos(angles); Y = FACE[1] + RY * q * np.sin(angles); disc[:, r] = sample(grey, X, Y); known[:, r] = ~hidden[np.round(Y).astype(int).clip(0, 209), np.round(X).astype(int).clip(0, 209)]
for r in range(R):
    good = np.nonzero(known[:, r])[0]
    if len(good) < 40: disc[:, r] = np.nan; continue
    # The visible arc is laid into the gap mirrored, so the ring closes without a seam.
    gap = np.nonzero(~known[:, r])[0]; start = good[np.argmax(np.diff(np.concatenate([good, [good[0] + A]])))]; n = 0
    run = [(start - k) % A for k in range(A) if known[(start - k) % A, r]]
    for k in range(1, A):
        at = (start + k) % A
        if known[at, r]: break
        disc[at, r] = disc[run[n % len(run)], r]; n += 1
    for at in gap:
        if not np.isfinite(disc[at, r]).all(): disc[at, r] = disc[good[len(good) // 2], r]
fine = [r for r in range(R) if np.isfinite(disc[:, r]).all()]
for r in range(R):
    if r not in fine: disc[:, r] = disc[:, min(fine, key=lambda f: abs(f - r))]
def smooth(a, n): k = np.ones(n) / n; return np.stack([np.stack([np.convolve(np.concatenate([a[-n:, r, c], a[:, r, c], a[:n, r, c]]), k, 'same')[n:-n] for c in range(3)], -1) for r in range(R)], 1)
soft = smooth(disc, 9); mean = disc.mean(axis=0, keepdims=True); disc = mean + (soft - mean) * 1.25

stone_seen = (~hidden | ((yy > 48) & (xx > 100) & (xx < 152))) & (still[..., 3] > .5) & (yy < 101 - .235 * (xx - 62))
wood_line = np.clip((99.5 - .235 * (xx - 62)) - yy, 0, 1)            # The trough stands before the stone.
iron = (light < .47) & (still[..., 3] > .5) & (((xx - 117) / 13) ** 2 + ((yy - 65) / 15) ** 2 < 1.15) | (light < .62) & (xx > 113) & (xx < 146) & (yy > 60) & (yy < 82) & (warm < .13) & (((yy - 60) > (xx - 113) * .15)) & ~((yy > 78) & (xx < 118))
iron_soft = np.array(Image.fromarray((iron * 255).astype('uint8')).resize((CELL * 2,) * 2, Image.BILINEAR).resize((CELL, CELL), Image.BOX)) / 255
clear = (xx > 146) & (yy > 68); iron_soft[clear] = 0

def frame(k):
    turn = 2 * math.pi * k / FRAMES; out = bare.copy()
    # Face.
    a = ((angle - turn) % (2 * math.pi)) / (2 * math.pi) * A; a0 = a.astype(int) % A; fa = (a - a.astype(int))[..., None]; r0 = np.clip((radius / .985 * (R - 1)).round().astype(int), 0, R - 1)
    face = np.concatenate([disc[a0, r0] * (1 - fa) + disc[(a0 + 1) % A, r0] * fa, np.ones((CELL, CELL, 1))], 2)
    mask = np.clip((.985 - radius) * RX * .8, 0, 1) * wood_line * (1 - iron_soft); out = over(out, face, mask)
    # Chips: over the face's edge and on across the rim.
    big = Image.new('RGBA', (CELL * BIG,) * 2); d = ImageDraw.Draw(big)
    def P(q, t, back=0): return ((FACE[0] + RX * q * math.cos(t) + BACK[0] * back) * BIG, (FACE[1] + RY * q * math.sin(t) + BACK[1] * back) * BIG)
    for at, deep, far in CHIPS:
        t = at + turn; w = .055 + .05 * deep
        d.polygon([P(1, t - w), P(1 - deep * .45, t - w * .3), P(1 - deep * .6, t + w * .4), P(1, t + w)], fill=(118, 98, 78, 215)); d.line([P(1, t - w), P(1 - deep * .45, t - w * .3), P(1 - deep * .6, t + w * .4)], fill=(72, 56, 44, 235), width=5)
        if math.cos(t) < .35: d.polygon([P(1, t - w), P(1, t + w), P(1, t + w * .5, .75 * far), P(1, t - w * .2, .9 * far)], fill=(140, 118, 94, 225)); d.line([P(1, t - w), P(1, t - w * .2, .9 * far)], fill=(84, 66, 52, 235), width=5)
    marks = np.array(big.resize((CELL, CELL), Image.LANCZOS)).astype(float) / 255; out = over(out, marks, (still[..., 3] > .5) * wood_line * (1 - iron_soft) * ((radius < 1.0) | stone_seen))
    # Treadle, rod, crank.
    t = turn + math.pi / 2; pin = (PIVOT[0] + CRANK * RX / RY * math.cos(t), PIVOT[1] + CRANK * math.sin(t)); lift = CRANK * (1 - math.sin(t)); share = np.clip((xx - HINGE) / (TIP[0] - HINGE), 0, 1.1)
    out = over(out, sample(treadle, xx, yy + share * lift)); tip = (TIP[0], TIP[1] - lift)
    big = Image.new('RGBA', (CELL * BIG,) * 2); d = ImageDraw.Draw(big); B = lambda p, x=0, y=0: ((p[0] + x) * BIG, (p[1] + y) * BIG)
    def bar(p, q, w): d.line([B(p), B(q)], fill=(26, 22, 22, 255), width=round(w * BIG)); d.line([B(p), B(q)], fill=(84, 80, 80, 255), width=round((w - 2) * BIG)); d.line([B(p, -.8), B(q, -.8)], fill=(142, 136, 132, 255), width=round(1.1 * BIG))
    def nut(p, w): d.ellipse([*B(p, -w, -w), *B(p, w, w)], fill=(26, 22, 22, 255)); d.ellipse([*B(p, 1.1 - w, 1.1 - w), *B(p, w - 1.1, w - 1.1)], fill=(92, 87, 86, 255)); d.ellipse([*B(p, -1.6, -1.9), *B(p, .8, .5)], fill=(188, 182, 176, 255))
    bar(pin, tip, 4.6); nut(tip, 3.8); bar(PIVOT, pin, 6.6); nut(PIVOT, 4.6); nut(pin, 4.4)
    return over(out, np.array(big.resize((CELL, CELL), Image.LANCZOS)).astype(float) / 255)

sheet = Image.new('RGBA', (CELL * FRAMES, CELL))
for k in range(FRAMES): sheet.paste(Image.fromarray((frame(k).clip(0, 1) * 255 + .5).astype('uint8')), (k * CELL, 0))
target = os.path.join(PACK, 'grindstone.png'); sheet.save(target)
book = os.path.join(PACK, 'manifest.json'); text = open(book, encoding='utf8').read(); data = json.loads(text)
row = next(a for v in data.values() if isinstance(v, list) for a in v if isinstance(a, dict) and a.get('id') == 'grindstone')
row.update(imageWidth=CELL * FRAMES, frames=FRAMES, fps=FPS, sha256=hashlib.sha256(open(target, 'rb').read()).hexdigest())
open(book, 'w', encoding='utf8', newline='\r\n' if '\r\n' in open(book, 'rb').read(4000).decode('utf8', 'ignore') else '\n').write(json.dumps(data, ensure_ascii=False, indent=2) + ('\n' if text.endswith('\n') else ''))
print('grindstone', sheet.size)
