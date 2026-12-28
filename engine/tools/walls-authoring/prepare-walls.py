"""Cuts Gemini's palisade stakes out of the magenta and packs them in one row: equal cells, every stake standing on the lower edge in the middle of its cell."""
from pathlib import Path
from PIL import Image
import json
import numpy as np

ROOT = Path(__file__).resolve().parents[2]
SOURCE, OUT = ROOT / 'art-reviews/gemini-walls', ROOT / 'assets/walls-v1'
PER_METRE, STAKE_METRES = 96, 1.75

def cut(name):
    a = np.array(Image.open(SOURCE / f'{name}.png').convert('RGB')).astype(float); r, g, b = a[..., 0], a[..., 1], a[..., 2]
    spill = np.minimum(r, b) - g; alpha = np.clip(1 - (np.clip(spill / 255, 0, 1) - .12) / .6, 0, 1); dirty = spill > 12
    a[..., 0] = np.where(dirty, r - spill * .9, r); a[..., 2] = np.where(dirty, b - spill * .9, b)
    return np.dstack([a.clip(0, 255), alpha * 255])

def shrink(a, scale):
    """Resized with the colour weighed by its cover, so no magenta or black creeps into the rim."""
    size = (max(1, round(a.shape[1] * scale)), max(1, round(a.shape[0] * scale))); cover = a[..., 3:] / 255
    part = lambda x: np.array(Image.fromarray(x.astype('float32')).resize(size, Image.BOX if scale < .5 else Image.LANCZOS))
    alpha = part(cover[..., 0]).clip(0, 1); colour = np.dstack([part(a[..., i] * cover[..., 0]) for i in range(3)]) / np.maximum(alpha, 1e-4)[..., None]
    colour[alpha < .02] = (70, 46, 28)
    return np.dstack([colour.clip(0, 255), alpha * 255]).round().astype('uint8')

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
    manifest = {'schemaVersion': 1, 'id': 'walls-v1', 'name': 'THE END · Стены', 'pixelsPerMetre': PER_METRE, 'sheets': {'palisade_stakes': {'cells': len(stakes), 'cellWidth': width, 'cellHeight': height, 'foot': height - 2}}}
    (OUT / 'manifest.json').write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + '\n', encoding='utf-8', newline='\n'); print(manifest['sheets'], [round(s.shape[1] / PER_METRE, 2) for s in stakes])

if __name__ == '__main__': main()
