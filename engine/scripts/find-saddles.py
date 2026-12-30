"""Where the saddle really is in every frame of the horse strips: the marks of the manifest only guess it. Run from engine/ after mend-strips.py.

The saddle of a horse's first standing frame is looked for in its other frames, turned and scaled. The answer goes to horse-strips-v1/saddles.json:
animation id -> per frame [x, y, degrees clockwise, scale against the standing horse]. The rider and the bags are put there.
"""
import json
from pathlib import Path
import cv2
import numpy as np

PACK = Path('assets/horse-strips-v1'); W, H = 512, 384
MOVES = ('idle', 'walk', 'trot', 'run', 'jump', 'eat')
def frames(name):
    a = cv2.imdecode(np.frombuffer((PACK / f'{name}-right.png').read_bytes(), np.uint8), cv2.IMREAD_UNCHANGED).astype(np.float32)
    shown = a[..., 3:] / 255; a = a[..., :3] * shown + np.array([110, 150, 120], np.float32) * (1 - shown)
    return [a[:, i * W:(i + 1) * W] for i in range(a.shape[1] // W)]
def template(first, saddle, turn, scale):
    m = cv2.getRotationMatrix2D((float(saddle[0]), float(saddle[1])), -turn, scale); m[0, 2] += 80 - saddle[0]; m[1, 2] += 80 - saddle[1]
    patch = cv2.warpAffine(first, m, (160, 160)); area = np.zeros((H, W), np.float32); area[saddle[1] - 24:saddle[1] + 62, saddle[0] - 50:saddle[0] + 28] = 1
    area = cv2.warpAffine(area, m, (160, 160)); return patch, (area > .5).astype(np.float32)
if __name__ == '__main__':
    entries = {x['id']: x for x in json.loads((PACK / 'manifest.json').read_text('utf8'))['animations']}; out = {}
    for look in [k[:-5] for k in entries if k.endswith('_idle') and entries[k].get('registration')]:
        base = entries[look + '_idle']['registration'][0]; first = frames(look + '_idle')[0]; saddle = base['saddle']; ready = {}
        for move in MOVES:
            entry = entries.get(f'{look}_{move}')
            if not entry: continue
            scale = entry['registration'][0]['scale'] / base['scale']; turns = range(-32, 33, 4) if move == 'jump' else range(-12, 13, 3); found = []
            for frame, mark in zip(frames(entry['id']), entry['registration']):
                wide = cv2.copyMakeBorder(frame, 80, 80, 80, 80, cv2.BORDER_REPLICATE); x, y = mark['saddle']; best = None
                left, top = x - 45, y - 45; window = wide[max(0, top):top + 90 + 160, max(0, left):left + 90 + 160]
                for turn in turns:
                    key = (turn, round(scale, 3))
                    if key not in ready: ready[key] = template(first, saddle, turn, scale)
                    patch, area = ready[key]; score = cv2.matchTemplate(window, patch, cv2.TM_SQDIFF, mask=area) / area.sum(); low, _, at, _ = cv2.minMaxLoc(score)
                    if best is None or low < best[0]: best = (low, max(0, left) + at[0], max(0, top) + at[1], turn)
                found.append([best[1], best[2], best[3], round(scale, 3)])
            out[entry['id']] = found
        print(look, {m: [f[:3] for f in out[f'{look}_{m}']][:8] for m in ('run', 'jump') if f'{look}_{m}' in out})
    (PACK / 'saddles.json').write_text('{\n' + ',\n'.join(f'  "{k}": {json.dumps(v)}' for k, v in out.items()) + '\n}\n', 'utf8')
