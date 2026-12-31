"""Seats a helmet on the chibi's head: looks for the size, slant and place at which both eyes are seen, the skull is
covered and nothing gapes. What was found is kept in seats.json and holds until the drawing changes."""
import json
from pathlib import Path
import numpy as np
from PIL import Image
from scipy import ndimage as ndi
from scipy.optimize import minimize

HERE = Path(__file__).parent
BOOK = HERE / "seats.json"
seats = json.loads(BOOK.read_text("utf-8")) if BOOK.exists() else {}
# head.png: 360 by 360 units, 2 points to a unit; red the head, green the eyes, blue the mouth. The head bone is at 155, 243.
FACE = np.asarray(Image.open(HERE / "head.png")) > 128
SMALL = FACE[::4, ::4]; Y, X = np.mgrid[0:SMALL.shape[0], 0:SMALL.shape[1]] * 2; UX, UY = X - 155, Y - 243   # 2 units to a point
HEAD, EYES, MOUTH = (SMALL[..., i] for i in range(3))

def matrix(p):
    """From a unit of the head to a point of the drawing, measured from its middle."""
    s, stretch, turn, dx, dy = p; c, z = np.cos(np.radians(turn)), np.sin(np.radians(turn))
    return np.array([[c / (s * stretch), z / (s * stretch)], [-z / s, c / s]]), np.array([dx, dy])

def seat(name, key, im, solid, hole, closed, limits=None):
    """im: the drawing; solid: where it is opaque; hole: the opening for the face, for a closed one its dark slits."""
    if seats.get(name, {}).get("key") == key: return seats[name]["seat"]
    k = 4; layers = [ndi.uniform_filter(a.astype("float32"), k)[::k, ::k] for a in (solid, hole)]
    middle = np.array([solid.shape[1], solid.shape[0]]) / 2
    def cost(p):
        m, d = matrix(p); u = np.stack([(UX - d[0]).ravel(), (UY - d[1]).ravel()]); at = (m @ u + middle[:, None]) / k
        cover, gap = (ndi.map_coordinates(l, [at[1], at[0]], order=1, cval=0).reshape(HEAD.shape) for l in layers)
        bare = HEAD * (1 - cover); total = .07 * (cover * ~HEAD).sum() + 2200 * (p[1] - 1) ** 2 + .012 * p[2] ** 2 * 10
        if closed: total += 3 * (bare * (UY < -14)).sum() + 2.5 * (EYES * (1 - gap)).sum()
        else:
            total += 9 * (EYES * cover).sum() + 5 * (bare * ((UY < -92) | (UX > 46) & (UY < -84))).sum() + .7 * (bare * (UX < -30) * (UY > -88) * (UY < -30)).sum()
            if hole.any(): total += .9 * (bare * (1 - gap) * (UX > 20) * (UY > -92) * (UY < -34)).sum()
            total += 2 * (gap * ~HEAD * (UY < -30)).sum() + 1.2 * (MOUTH * cover).sum()
        return total + 1e4 * max(0, abs(p[2]) - 8) + 1e4 * max(0, abs(p[1] - 1) - .2)
    ys, xs = np.where(hole if hole.any() else solid); hx, hy = np.median(xs) - middle[0], np.median(ys) - middle[1]; best = None
    for s in (.155, .18, .21):
        for turn in (-7, 0, 7):
            start = [s, 1, turn, 12 - hx * s, -60 - hy * s]
            r = minimize(cost, start, method="Nelder-Mead", options={"maxiter": 260, "xatol": .02, "fatol": .5, "initial_simplex": np.array([start] + [[start[j] + (d if i == j else 0) for j in range(5)] for i, d in enumerate((.02, .05, 5, 7, 7))])})
            if best is None or r.fun < best.fun: best = r
    seats[name] = {"hand": seats.get(name, {}).get("hand", ""), "key": key, "seat": [round(float(v), 4) for v in best.x], "cost": round(float(best.fun))}
    return seats[name]["seat"]

def many(jobs):
    """Seats several at once; every core its own."""
    from concurrent.futures import ProcessPoolExecutor
    with ProcessPoolExecutor(6) as pool:
        for name, found in zip([j[0] for j in jobs], pool.map(alone, jobs)): seats[name] = found
def alone(job): seat(*job); return seats[job[0]]
def keep(): BOOK.write_text(json.dumps(dict(sorted(seats.items())), indent=1), "utf-8", newline="\n")

def onto(layer, p, size=(1240, 1440), points=4, bone=(620, 972)):
    """The drawing or a mask laid on the canvas of the helmets, smoothly. The bone of the head is 63 units under 620, 720."""
    m, d = matrix(p); middle = np.array([layer.width, layer.height]) / 2; o = 2
    a = m / (points * o); b = m @ (-np.array(bone) / points - d) + middle
    big = layer.transform((size[0] * o, size[1] * o), Image.Transform.AFFINE, (a[0, 0], a[0, 1], b[0], a[1, 0], a[1, 1], b[1]), Image.Resampling.BICUBIC)
    return big.resize(size, Image.Resampling.BOX)
