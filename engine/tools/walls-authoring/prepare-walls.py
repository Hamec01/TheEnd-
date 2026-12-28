"""
Makes the wall pictures of the game out of the artist's originals (magenta ground, never changed here): the stakes of the palisade packed in one row,
the stones of the castle as tiles, and every other part cut out, shrunk to its size in metres. The round tower is cut in two at the height of the walkway.
"""
from pathlib import Path
from PIL import Image
import json
import numpy as np

ROOT = Path(__file__).resolve().parents[2]
REVIEWS, OUT = ROOT / 'art-reviews', ROOT / 'assets/walls-v1'
PER_METRE, STAKE_METRES = 96, 1.75

def cut(name, folder='gemini-walls'):
    a = np.array(Image.open(REVIEWS / folder / f'{name}.png').convert('RGB')).astype(float); r, g, b = a[..., 0], a[..., 1], a[..., 2]
    spill = np.minimum(r, b) - g; alpha = np.clip(1 - (np.clip(spill / 255, 0, 1) - .12) / .6, 0, 1); dirty = spill > 12
    a[..., 0] = np.where(dirty, r - spill * .9, r); a[..., 2] = np.where(dirty, b - spill * .9, b)
    return np.dstack([a.clip(0, 255), alpha * 255])

def shrink(a, scale, rim=(70, 46, 28)):
    """Resized with the colour weighed by its cover, so no magenta or black creeps into the rim."""
    size = (max(1, round(a.shape[1] * scale)), max(1, round(a.shape[0] * scale))); cover = a[..., 3:] / 255
    part = lambda x: np.array(Image.fromarray(x.astype('float32')).resize(size, Image.BOX if scale < .5 else Image.LANCZOS))
    alpha = part(cover[..., 0]).clip(0, 1); colour = np.dstack([part(a[..., i] * cover[..., 0]) for i in range(3)]) / np.maximum(alpha, 1e-4)[..., None]
    colour[alpha < .02] = rim
    return np.dstack([colour.clip(0, 255), alpha * 255]).round().astype('uint8')

# Name, folder, width in metres. The height follows from the picture.
PARTS = [('castle_tower', 'gemini-walls', 6.0), ('castle_gatehouse', 'gemini-walls', 8.0), ('castle_merlon_front', 'gemini-walls', 1.3), ('castle_merlon_side', 'gemini-walls', .55),
         ('castle_gate_leaf', 'gemini-walls', 1.3), ('tower_floor', 'codex-walls', 5.46), ('tower_jamb', 'codex-walls', .5), ('castle_door', 'codex-walls', 1.3),
         ('tower_ladder', 'codex-walls', 1.1), ('tower_hatch', 'codex-walls', 1.1), ('palisade_post', 'codex-walls', .34), ('palisade_gate_frame', 'codex-walls', 3.6),
         ('palisade_gate_leaf', 'codex-walls', 1.05), ('palisade_watchtower', 'codex-walls', 3.2)]
# Name and metres one repeat covers across.
TILES = [('castle_face', 8.9), ('castle_walkway', 4.0)]
# The tower: its walkway is 5 m above the lowest point of its foot; the cut follows the near rim of the round floor.
WALK_METRES, RIM_HALF, RIM_DEEP = 5.0, 2.73, 2.1

def parts():
    made = {}
    for name, folder, metres in PARTS:
        a = cut(name, folder); solid = a[..., 3] > 128; xs, ys = np.flatnonzero(solid.sum(0) > 2), np.flatnonzero(solid.sum(1) > 2)
        a = a[ys[0]:ys[-1] + 1, xs[0]:xs[-1] + 1]; small = shrink(a, metres * PER_METRE / a.shape[1], (96, 88, 74))
        if name == 'castle_tower':
            h, w = small.shape[:2]; x = (np.arange(w) + .5 - w / 2) / PER_METRE / RIM_HALF; edge = h - WALK_METRES * PER_METRE - RIM_DEEP * PER_METRE * (1 - np.sqrt(np.clip(1 - x * x, 0, 1)))
            below = (np.arange(h)[:, None] + .5 >= edge[None, :]) & (np.abs(x) <= 1)[None, :]; low, top = small.copy(), small.copy(); low[..., 3] = np.where(below, low[..., 3], 0); top[..., 3] = np.where(below, 0, top[..., 3])
            pictures = {'castle_tower_low': low, 'castle_tower_top': top}
        else: pictures = {name: small}
        for key, picture in pictures.items():
            Image.fromarray(picture, 'RGBA').save(OUT / f'{key}.png', optimize=True); made[key] = {'width': round(picture.shape[1] / PER_METRE, 3), 'height': round(picture.shape[0] / PER_METRE, 3)}
    for name, metres in TILES:
        picture = Image.open(REVIEWS / 'gemini-walls' / f'{name}.png').convert('RGB'); width = round(metres * PER_METRE); height = round(picture.height * width / picture.width)
        picture.resize((width, height), Image.LANCZOS).save(OUT / f'{name}.png', optimize=True); made[name] = {'width': round(width / PER_METRE, 3), 'height': round(height / PER_METRE, 3)}
    return made

def main():
    whole = cut('palisade_stakes'); columns = (whole[..., 3] > 128).any(0); edges = np.flatnonzero(np.diff(np.r_[0, columns.astype(int), 0]))
    stakes = []
    for a, b in zip(edges[::2], edges[1::2]):
        if b - a <= 20: continue
        rows = np.flatnonzero((whole[:, a:b, 3] > 128).any(1)); stakes.append(whole[rows[0]:rows[-1] + 1, a:b])
    scale = STAKE_METRES * PER_METRE / max(s.shape[0] for s in stakes); stakes = [shrink(s, scale) for s in stakes]
    width, height = max(s.shape[1] for s in stakes) + 4, max(s.shape[0] for s in stakes) + 4
    sheet = np.zeros((height, width * len(stakes), 4), 'uint8'); sheet[..., :3] = (70, 46, 28)
    for i, s in enumerate(stakes):
        x = i * width + (width - s.shape[1]) // 2; sheet[height - 2 - s.shape[0]:height - 2, x:x + s.shape[1]] = s
    OUT.mkdir(parents=True, exist_ok=True); Image.fromarray(sheet, 'RGBA').save(OUT / 'palisade_stakes.png', optimize=True)
    manifest = {'schemaVersion': 1, 'id': 'walls-v1', 'name': 'THE END · Стены', 'pixelsPerMetre': PER_METRE, 'sheets': {'palisade_stakes': {'cells': len(stakes), 'cellWidth': width, 'cellHeight': height, 'foot': height - 2}}, 'parts': parts()}
    (OUT / 'manifest.json').write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + '\n', encoding='utf-8', newline='\n'); print(manifest['parts'], [round(s.shape[1] / PER_METRE, 2) for s in stakes])

if __name__ == '__main__': main()
