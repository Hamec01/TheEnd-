"""Mends strips that came from the artist with a fault. Run once from engine/; a mended strip is left as it is.

- jump of the four common horses: the hurdle painted into the frames goes, the muzzle cut off by the edge of the cell is put back;
- sleep of the common horses and the lizard: the animal was drawn twice, one above the other, the lower one stays;
- sleep of the monitor: one frame had the tail half and the next the head half, they are joined;
- every strip: a tip of a tail or a muzzle that the cut left in the neighbour's frame goes back to its own;
- bags.png: the saddlebag and the bedroll lifted off horse_packs, worn by any coat; its mark is the saddle of the strips.
The left strip is the right one mirrored, as everywhere in these packs.
"""
import hashlib, json
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage

HORSES, DESERT = Path('assets/horse-strips-v1'), Path('assets/chibi-desert-beasts-v1')
W, H = 512, 384

def read(pack, name): return np.asarray(Image.open(pack / f'{name}-right.png').convert('RGBA')).copy()
def write(pack, name, a, manifest):
    left = np.concatenate([a[:, i * W:(i + 1) * W][:, ::-1] for i in range(a.shape[1] // W)], 1)
    entry = next(x for x in manifest['animations'] if x['id'] == name)
    for side, picture in (('right', a), ('left', left)):
        path = pack / f'{name}-{side}.png'; Image.fromarray(picture).save(path, optimize=True)
        if side in entry.get('sha256', {}): entry['sha256'][side] = hashlib.sha256(path.read_bytes()).hexdigest()
    print('mended', name)

def pieces(solid):
    """Connected parts of one frame, largest first."""
    labels, n = ndimage.label(solid, np.ones((3, 3))); boxes = ndimage.find_objects(labels)
    return sorted((np.argwhere(labels[b] == i + 1) + (b[0].start, b[1].start) for i, b in enumerate(boxes)), key=len, reverse=True)
def mask(part): m = np.zeros((H, W), bool); m[part[:, 0], part[:, 1]] = True; return m
def grown(m, by):
    for _ in range(by): m = m | np.roll(m, 1, 0) | np.roll(m, -1, 0) | np.roll(m, 1, 1) | np.roll(m, -1, 1)
    return m

def jump_plan(a, marks):
    """What to clear and what to move, found on one coat: all four are the same drawing."""
    clear, moves = [np.zeros((H, W), bool) for _ in range(8)], []
    frame = lambda i: a[:, i * W:(i + 1) * W]
    hurdle = None
    for i in range(6):
        for part in pieces(frame(i)[..., 3] > 0):
            y0, x0 = part.min(0); y1, x1 = part.max(0)
            if len(part) > 2500 and 60 < x1 - x0 < 110 and 90 < y1 - y0 < 130: clear[i] |= mask(part); hurdle = mask(part)[y0:y1 + 1, x0:x1 + 1]
    # In the sixth a leg crosses the hurdle: it is found by its post and leaves everything the leg covers.
    rest = [i for i in range(6) if not clear[i].any()]
    for i in rest:
        solid = frame(i)[..., 3] > 60; best = max(((solid[y:y + hurdle.shape[0], x:x + hurdle.shape[1]] == hurdle)[:, :60].sum(), y, x) for y in range(200, H - hurdle.shape[0]) for x in range(120, 340)); _, y, x = best
        spot = np.zeros((H, W), bool); spot[y:y + hurdle.shape[0], x:x + hurdle.shape[1]] = hurdle; spot = grown(spot, 2)
        clear[i] |= spot
        if i == 5: clear[i] &= ~LEG(x, y)
    # The muzzle beyond the right edge of a cell lies at the left edge of the next frame.
    for i in (5, 6):
        x0 = marks[i]['offset'][0]; s = marks[i]['scale']
        for part in pieces((frame(i)[..., 3] > 0) & ~clear[i])[1:]:
            if part[:, 1].min() > x0 + 2 or part[:, 1].max() > x0 + 30: continue
            m, before = mask(part), marks[i - 1]; clear[i] |= m
            to_x = round(before['offset'][0] + before['sourceRect'][2] * s) - part[:, 1].min(); to_y = round((before['offset'][1] - before['sourceRect'][1] * s) - (marks[i]['offset'][1] - marks[i]['sourceRect'][1] * s))
            moves.append((i, m, i - 1, to_y, to_x))
    return clear, moves
def LEG(x, y):
    """The foreleg over the right end of the hurdle, by eye."""
    im = Image.new('1', (W, H)); ImageDraw.Draw(im).polygon([(x + a, y + b) for a, b in ((66, -8), (71, 8), (77, 24), (84, 44), (90, 60), (95, 80), (140, 80), (140, -8))], fill=1); return np.asarray(im)

def lower_only(a):
    rows = (a[..., 3] > 60).any(1); foot = np.flatnonzero(rows)[-1]; top = foot
    while top > 0 and rows[top]: top -= 1
    if not rows[:top].any(): return False
    a[:top + 1] = 0; return True

def join_monitor(a):
    a = a.copy(); lower_only(a); out = np.zeros_like(a); size = 400
    for pair in range(4):
        tail, head = a[:, pair * 2 * W:(pair * 2 + 1) * W], a[:, (pair * 2 + 1) * W:(pair * 2 + 2) * W]
        end = np.flatnonzero((tail[..., 3] > 60).any(0))[-1]; start = np.flatnonzero((head[..., 3] > 60).any(0))[0]
        edge = lambda p, x: np.flatnonzero(p[:, x, 3] > 60)[[0, -1]].mean()
        whole = np.zeros((H + 40, 2 * W, 4), np.uint8); whole[20:20 + H, :end + 1] = tail[:, :end + 1]
        dy = round(edge(tail, end - 1) - edge(head, start + 1)); part = head[:, start + 1:]; whole[20 + dy:20 + dy + H, end + 1:end + 1 + part.shape[1]] = part
        im = Image.fromarray(whole); im = im.crop(im.getbbox()); im = im.convert('RGBa').resize((size, round(im.height * size / im.width)), Image.LANCZOS).convert('RGBA')
        for k in (0, 1): f = Image.new('RGBA', (W, H)); f.paste(im, ((W - size) // 2, 336 - im.height)); out[:, (pair * 2 + k) * W:(pair * 2 + k + 1) * W] = np.asarray(f)
    return out

def bags(marks):
    """Cut by hand along the outline; drawn four times larger, mark = the saddle of the first frame."""
    src = Image.open(HORSES / 'horse_packs_idle-right.png').convert('RGBA').crop((0, 0, W, H)); at = lambda points: [(round(x + 130 * 4), round(y + 60 * 4)) for x, y in points]
    im = Image.new('L', (W * 4, H * 4)); d = ImageDraw.Draw(im)
    d.polygon(at(((158, 262), (240, 262), (330, 284), (338, 300), (336, 330), (332, 400), (326, 462), (296, 484), (240, 480), (170, 464), (128, 438), (124, 420), (138, 340), (140, 300))), fill=255)
    d.polygon(at(((184, 160), (210, 150), (262, 146), (320, 130), (400, 134), (436, 150), (444, 212), (420, 214), (396, 180), (366, 160), (338, 168), (318, 196), (318, 236), (330, 262), (300, 270), (262, 268), (206, 262), (188, 236), (180, 200))), fill=255)
    a = np.asarray(im.resize((W, H), Image.LANCZOS)).astype(float) / 255; p = np.asarray(src).copy(); p[..., 3] = (p[..., 3] * a).astype(np.uint8); out = Image.fromarray(p); box = out.getbbox()
    out.crop(box).save(HORSES / 'bags.png', optimize=True); saddle = marks[0]['saddle']; print('bags', box, 'mark', [saddle[0] - box[0], saddle[1] - box[1]])

def strays(a, entry):
    """A piece at the very edge of its cell is the end of the neighbour, cut off with the sheet."""
    marks = entry.get('registration'); n = entry['frames']
    if not marks or not isinstance(marks, list) or len(marks) != n: return []
    cell = max(k['sourceRect'][0] + k['sourceRect'][2] for k in marks); found = []; old = a.copy()
    edge = lambda k, x: k['offset'][0] + (x - k['sourceRect'][0]) * k['scale']; level = lambda k: k['offset'][1] - k['sourceRect'][1] * k['scale']
    for i, k in enumerate(marks):
        f = old[:, i * W:(i + 1) * W]; parts = pieces(f[..., 3] > 0)
        for part in parts[1:]:
            if len(part) < 6 or len(part) > len(parts[0]) * .12: continue
            x0, x1 = part[:, 1].min(), part[:, 1].max(); right = abs(x1 + 1 - edge(k, cell)) <= 3; left = abs(x0 - edge(k, 0)) <= 3
            if not right and not left: continue
            j = i + 1 if right else i - 1; a[part[:, 0], i * W + part[:, 1]] = 0; back = False
            if 0 <= j < n:
                o = marks[j]; dx = round(edge(o, 0) if right else edge(o, cell)) - (x1 + 1 if right else x0); dy = round(level(o) - level(k)); ys, xs = part[:, 0] + dy, part[:, 1] + dx
                g = old[:, j * W:(j + 1) * W, 3] > 0; near = (np.abs(np.argwhere(g)[:, None, :] - np.array([[ys.mean(), xs.max() if right else xs.min()]])).max(2) <= 14).any()
                if near and ys.min() >= 0 and ys.max() < H and xs.min() >= 0 and xs.max() < W:
                    empty = a[ys, j * W + xs, 3] == 0; a[ys[empty], j * W + xs[empty]] = old[part[empty, 0], i * W + part[empty, 1]]; back = True
            found.append((i, 'right' if right else 'left', len(part), 'back' if back else 'gone'))
    return found
def all_strays(pack, m):
    for entry in m['animations']:
        if entry['id'].endswith(('_tack_jump', '_tack_sleep')) or entry['id'] in ('lizard_sand_sleep', 'monitor_grey_sleep'): continue  # already put right above
        a = read(pack, entry['id']); found = strays(a, entry)
        if found: write(pack, entry['id'], a, m); print('   ', found)

if __name__ == '__main__':
    path = HORSES / 'manifest.json'; m = json.loads(path.read_text('utf8')); marks = lambda n: next(x for x in m['animations'] if x['id'] == n)['registration']
    bags(marks('horse_packs_idle')); coats = ['bay', 'black', 'chestnut', 'grey']; first = read(HORSES, 'horse_common_bay_tack_jump')
    if m.get('mended') is None:
        clear, moves = jump_plan(first, marks('horse_common_bay_tack_jump'))
        for coat in coats:
            name = f'horse_common_{coat}_tack_jump'; a = read(HORSES, name); old = a.copy()
            for i, c in enumerate(clear): a[:, i * W:(i + 1) * W][c] = 0
            for i, part, to, dy, dx in moves:
                ys, xs = np.nonzero(part); ok = (ys + dy >= 0) & (ys + dy < H) & (xs + dx < W); a[ys[ok] + dy, to * W + xs[ok] + dx] = old[ys[ok], i * W + xs[ok]]
            write(HORSES, name, a, m)
            name = f'horse_common_{coat}_tack_sleep'; a = read(HORSES, name)
            if lower_only(a): write(HORSES, name, a, m)
        m['mended'] = ['jump without the hurdle', 'one sleeper']; path.write_text(json.dumps(m, ensure_ascii=False, indent=2), 'utf8')
    path = DESERT / 'manifest.json'; m = json.loads(path.read_text('utf8'))
    if m.get('mended') is None:
        a = read(DESERT, 'lizard_sand_sleep')
        if lower_only(a): write(DESERT, 'lizard_sand_sleep', a, m)
        write(DESERT, 'monitor_grey_sleep', join_monitor(read(DESERT, 'monitor_grey_sleep')), m)
        m['mended'] = ['one sleeping lizard', 'the monitor in one piece']; path.write_text(json.dumps(m, ensure_ascii=False, indent=2), 'utf8')
    for pack in (HORSES, DESERT):
        path = pack / 'manifest.json'; m = json.loads(path.read_text('utf8'))
        if 'no strays' not in m['mended']: all_strays(pack, m); m['mended'].append('no strays'); path.write_text(json.dumps(m, ensure_ascii=False, indent=2), 'utf8')
