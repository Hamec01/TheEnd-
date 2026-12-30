"""Puts the tableware, the counter and the broken furniture of the artist into interiors-v1, and lets food of market-v1 be placed by the author.
Run again after a new delivery: entries are replaced, nothing is added twice."""
import hashlib, json, shutil
from pathlib import Path
from PIL import Image
ROOT = Path(__file__).resolve().parents[1]; SRC = ROOT / 'art-reviews/telfaren-codex/stage3-tavern-homes/delivery'; INTO = ROOT / 'assets/interiors-v1'; MARKET = ROOT / 'assets/market-v1'
# Visible width, metres before the scale of the rooms (1.35): a mug as large as the one the guests hold, a plate as large as a pie.
WARE = {'plate_earthenware': ('Глиняная тарелка', .40), 'bowl_wooden': ('Деревянная миска', .32), 'mug_clay': ('Глиняная кружка', .24), 'mug_pewter': ('Оловянная кружка', .2)}
FOOD = {'loaf': None, 'flatbread': None, 'pie_mushroom': None, 'pie_apple': None, 'pie_berry': None, 'vatrushka': None, 'wooden_mug': None, 'apple': None}
def sha(p): return hashlib.sha256(p.read_bytes()).hexdigest()
def save(path, data, raw): path.write_text(json.dumps(data, ensure_ascii=False, indent=2) + ('\n' if raw.endswith('\n') else ''), encoding='utf-8', newline='\r\n' if '\r\n' in raw else '\n')
def read(path): raw = path.open(encoding='utf-8', newline='').read(); return json.loads(raw), raw
def entry(name, title, group, wide):
    im = Image.open(INTO / (name + '.png')).convert('RGBA'); x0, y0, x1, y1 = im.getchannel('A').getbbox(); w, h = x1 - x0, y1 - y0
    return dict(id=name, name=title, group=group, file=name + '.png', imageWidth=im.width, imageHeight=im.height, sourceRect=[x0, y0, w, h], pivot=[w / 2, h], composerHeight=round(wide * h / w * 100, 1), worldWidth=wide, propKind='rock', collisionRadius=0, sha256=sha(INTO / (name + '.png')), touchesCanvasEdge=False)
for name in [*WARE, 'tavern_counter', 'bed_broken', 'table_broken', 'chair_broken', 'shelf_broken']: shutil.copyfile(SRC / (name + '.png'), INTO / (name + '.png'))
data, raw = read(INTO / 'manifest.json'); new = [entry(n, t, 'tableware', w) for n, (t, w) in WARE.items()] + [entry('tavern_counter', 'Стойка таверны', 'props', 3.0)]
data['assets'] = [a for a in data['assets'] if a['id'] not in {e['id'] for e in new}] + new; save(INTO / 'manifest.json', data, raw)
data, raw = read(MARKET / 'manifest.json')
for a in data['assets']:
    if a['id'] not in FOOD: continue
    x0, y0, x1, y1 = Image.open(MARKET / a['file']).convert('RGBA').getchannel('A').getbbox(); w, h = x1 - x0, y1 - y0
    a.update(category='environment', group='tableware', sourceRect=[x0, y0, w, h], pivot=[w / 2, h], worldWidth=w / 200, composerHeight=h / 2, collisionRadius=0, library=True)
save(MARKET / 'manifest.json', data, raw); print('ok')
