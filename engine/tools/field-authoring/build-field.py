"""Pictures of the wheat field from art that already exists: six ages of wheat and the sheaf are cut out, cleaned and brought to one scale;
the furrows are pressed into the terrain pack's own earth, so a ploughed bed keeps the look of the land around it.
  python -X utf8 tools/field-authoring/build-field.py <Planetki> <asset-composer>
"""
from pathlib import Path
from PIL import Image, ImageDraw
import hashlib, json, sys
import numpy as np
from scipy import ndimage

engine = Path(__file__).resolve().parents[2]; planetki, composer = map(Path, sys.argv[1:3]); out = engine / 'assets/field-v1'; out.mkdir(parents=True, exist_ok=True)
PIXELS = 200  # a metre
assets = []

def tidy(im):
    """Without the scraps of neighbouring pictures: only what is near the main body stays."""
    a = np.array(im.convert('RGBA')); solid = a[..., 3] > 40
    near, count = ndimage.label(ndimage.binary_dilation(solid, iterations=max(3, im.width // 16)))
    if count > 1:
        sizes = ndimage.sum(solid, near, range(1, count + 1)); a[near != 1 + int(np.argmax(sizes))] = 0
    im = Image.fromarray(a); return im.crop(im.getchannel('A').point(lambda v: 255 if v > 12 else 0).getbbox())

def save(im, name, what, metres, pivot, source):
    im.save(out / (name + '.png'), optimize=True)
    assets.append(dict(id=name, name=what, file=name + '.png', width=im.width, height=im.height, metres=metres, pivot=pivot, source=source, sha256=hashlib.sha256((out / (name + '.png')).read_bytes()).hexdigest()))

# How tall each age stands, metres.
for age, (what, tall) in enumerate([('Всходы', .28), ('Зелень', .5), ('Пшеница в рост', .72), ('Колос наливается', .92), ('Спелая пшеница', 1.0), ('Стерня', .34)], 1):
    src = f'Assets/buildings/foraging/extracted/wheat_field_stage_{age}.png'; im = tidy(Image.open(planetki / src))
    scale = tall * PIXELS / im.height; im = im.resize((round(im.width * scale), round(im.height * scale)), Image.LANCZOS)
    save(im, f'wheat_{age}', what, round(im.width / PIXELS, 3), [im.width / 2, im.height - 4], 'Planetki/' + src)

rig = json.loads((engine / 'assets/chibi-mouths-v1/rig-export/manifest.json').read_text('utf-8')); q = rig['modules']['work_tools_7']; x, y, w, h = q['rect']
im = tidy(Image.open(composer / 'public/asset-packs/chibi-tokens-v1/work_tools.png').convert('RGBA').crop((x, y, x + w, y + h))); im = im.resize((round(im.width * .9 * PIXELS / im.height), round(.9 * PIXELS)), Image.LANCZOS)
save(im, 'sheaf', 'Сноп пшеницы', round(im.width / PIXELS, 3), [im.width / 2, im.height - 6], 'chibi-tokens-v1/work_tools_7')

# The flail in its two parts, so the beater swings on its cord; the quern and its handle apart, so the handle goes round.
def cut(im, corners):
    big = Image.new('L', (im.width * 4, im.height * 4)); ImageDraw.Draw(big).polygon([(x * 4, y * 4) for x, y in corners], fill=255)
    a = np.array(im.convert('RGBA')); a[..., 3] = a[..., 3].astype(int) * np.asarray(big.resize(im.size, Image.LANCZOS)) // 255; im = Image.fromarray(a); return im.crop(im.getchannel('A').point(lambda v: 255 if v > 12 else 0).getbbox())
def upright(im, degrees):
    im = im.rotate(degrees, Image.BICUBIC, expand=True); return im.crop(im.getchannel('A').point(lambda v: 255 if v > 24 else 0).getbbox())
def tall(im, metres): return im.resize((max(1, round(im.width * metres * PIXELS / im.height)), round(metres * PIXELS)), Image.LANCZOS)
tools = Image.open(planetki / 'Assets/composer/settlement-buildings-v1/farm_tools.png').convert('RGBA').crop((30, 520, 384, 900))
stick = tall(upright(cut(tools, [(10, 325), (180, 30), (215, 18), (236, 40), (228, 78), (62, 350), (30, 350)]), 31), 1.15); save(stick, 'flail_handle', 'Рукоять цепа', round(stick.width / PIXELS, 3), [stick.width / 2, stick.height * .9], 'Planetki/farm_tools')
beater = tall(upright(cut(tools, [(236, 26), (262, 60), (288, 84), (282, 112), (242, 316), (194, 304), (240, 100), (240, 60)]), 12), .72); save(beater, 'flail_beater', 'Било цепа', round(beater.width / PIXELS, 3), [beater.width / 2, 4], 'Planetki/farm_tools')

q = rig['modules']['work_stations_4']; x, y, w, h = q['rect']; stones = Image.open(composer / 'public/asset-packs/chibi-tokens-v1/work_stations.png').convert('RGBA').crop((x, y, x + w, y + h))
peg = cut(stones, [(165, 5), (175, 0), (190, 0), (193, 6), (187, 76), (180, 82), (164, 80), (161, 74)])
a = np.array(stones); middle = 114; left, right = 158, 197; a[:86, left:right] = a[:86, [2 * middle - i for i in range(left, right)]]; stones = Image.fromarray(a)
k = 190 / stones.width; stones = stones.resize((190, round(stones.height * k)), Image.LANCZOS); save(stones, 'quern', 'Ручной жернов', .95, [95, stones.height - 14], 'chibi-tokens-v1/work_stations_4')
peg = peg.resize((round(peg.width * k), round(peg.height * k)), Image.LANCZOS); save(peg, 'quern_handle', 'Рукоять жернова', round(peg.width / PIXELS, 3), [peg.width / 2, peg.height - 4], 'chibi-tokens-v1/work_stations_4')

# A sack of grain and a whiter one of flour.
src = Image.open(engine / 'assets/matter-fire-v1/sack.png').convert('RGBA'); sack = tall(tidy(src), .62); save(sack, 'sack_grain', 'Мешок зерна', round(sack.width / PIXELS, 3), [sack.width / 2, sack.height - 5], 'matter-fire-v1/sack')
a = np.array(sack).astype(float); grey = a[..., :3] @ [.3, .59, .11]; a[..., :3] = np.clip((a[..., :3] * .35 + grey[..., None] * .65) * 1.38 * [1.02, 1, .95] + 12, 0, 252); save(Image.fromarray(a.astype(np.uint8), 'RGBA'), 'sack_flour', 'Мешок муки', round(sack.width / PIXELS, 3), [sack.width / 2, sack.height - 5], 'matter-fire-v1/sack')

# Threshed straw: strands thrown on a heap, in the colours of the sheaf's stalks, with the dark line round it that all of these pictures have.
rng = np.random.default_rng(5); big = 4; heap = Image.new('RGBA', (300 * big, 190 * big)); pen = ImageDraw.Draw(heap); tones = [(120, 78, 22), (168, 114, 34), (204, 146, 48), (228, 176, 74), (246, 206, 112)]
for i in range(1500):
    up = (i / 1499) ** .75; x = float(np.clip(rng.normal(0, .5), -1.15, 1.15)) * 112; top = 112 * max(0, 1 - (x / 134) ** 2) ** .8; y = 170 - top * up * rng.uniform(.75, 1) + rng.uniform(-3, 5) * (1 - up)
    long = rng.uniform(16, 34); lean = np.clip(x / 134, -1, 1) * .55 + rng.normal(0, .5); dx, dy = np.cos(lean) * long / 2, np.sin(lean) * long / 2
    tone = np.array(tones[int(np.clip(rng.normal(.9 + 2.9 * up - .5 * (x > 60), .8), 0, 4))]); ends = [((150 + x - dx) * big, (y - dy) * big), ((150 + x + dx) * big, (y + dy) * big)]
    pen.line(ends, fill=(74, 46, 14, 255), width=round(4.2 * big)); pen.line(ends, fill=(*map(int, tone), 255), width=round(2.5 * big))
heap = heap.resize((300, 190), Image.LANCZOS); body = np.asarray(heap.getchannel('A')) > 90; rim = ndimage.binary_dilation(body, iterations=2)
line = Image.fromarray(np.dstack([np.full(rim.shape, 52), np.full(rim.shape, 32), np.full(rim.shape, 12), rim * 255]).astype(np.uint8), 'RGBA'); line.alpha_composite(heap); heap = tidy(line)
save(heap, 'straw', 'Копна соломы', round(heap.width / PIXELS, 3), [heap.width / 2, heap.height - 12], 'нарисовано по цветам chibi-tokens-v1/work_tools_7')

# The tools as they lie in the bag: the same ones the ploughman holds.
for module, name, what, size in (('props_3', 'hoe', 'Мотыга', 1.2), ('work_tools_6', 'scythe', 'Коса', 1.2)):
    q = rig['modules'][module]; x, y, w, h = q['rect']; im = tidy(Image.open(composer / f"public/asset-packs/chibi-tokens-v1/{q['atlas']}.png").convert('RGBA').crop((x, y, x + w, y + h)))
    im = tall(im, size); save(im, name, what, round(im.width / PIXELS, 3), [im.width / 2, im.height - 4], f'chibi-tokens-v1/{module}')
flail = Image.new('RGBA', (300, 270)); swung = beater.rotate(26, Image.BICUBIC, expand=True); leaned = stick.rotate(-22, Image.BICUBIC, expand=True)
flail.alpha_composite(swung, (leaned.width - 24, 2)); flail.alpha_composite(leaned, (0, 12)); flail = tidy(flail)
save(flail, 'flail', 'Цеп', round(flail.width / PIXELS, 3), [flail.width / 2, flail.height - 4], 'chibi farm_tools.png')

# Two metres of ploughed land and a soft edge round it.
pack = composer / 'public/asset-packs/terrain-pack-v1'; pack = pack if pack.exists() else engine / 'assets/terrain-pack-v1'
m = json.loads((pack / 'manifest.json').read_text('utf-8')); earth = next(a for a in m['assets'] if a['id'] == 'terrain_v1_earth'); x, y, w, h = earth['sourceRect']
soil = Image.open(pack / m['atlases'][earth['atlas']]['file']).convert('RGB').crop((x + 6, y + 6, x + w - 6, y + h - 6)); side = 288; edge = 16
soil = np.asarray(soil.crop((0, 0, min(soil.size), min(soil.size))).resize((side, side), Image.LANCZOS)).astype(float)
yy, xx = np.mgrid[0:side, 0:side]; core = side - 2 * edge; rng = np.random.default_rng(7)
wave = ndimage.gaussian_filter(rng.standard_normal((side, side)), (5, 22)); wave /= np.abs(wave).max(); clods = ndimage.gaussian_filter(rng.standard_normal((side, side)), 2.2); clods /= np.abs(clods).max()
phase = (yy - edge) / core * 5 + wave * .22  # five furrows to a bed; beds side by side join
ridge = np.sin(phase * 2 * np.pi); light = .60 + .20 * np.clip(ridge, -1, 1) + .12 * clods + .10 * np.clip(-np.cos(phase * 2 * np.pi), 0, 1)
rgb = np.clip(soil * light[..., None] * np.array([1.0, .93, .86]), 0, 255)
away = np.minimum.reduce([xx, yy, side - 1 - xx, side - 1 - yy]) + ndimage.gaussian_filter(rng.standard_normal((side, side)), 4) * 28
alpha = np.clip(away / edge, 0, 1) * 255
save(Image.fromarray(np.dstack([rgb, alpha]).astype(np.uint8), 'RGBA'), 'bed_plowed', 'Вспаханная грядка', round(2 * side / core, 4), [side / 2, side / 2], 'terrain-pack-v1/terrain_v1_earth')
(out / 'manifest.json').write_text(json.dumps(dict(schemaVersion=1, id='field-v1', name='THE END · Поле', pixelsPerMetre=PIXELS, assets=assets), ensure_ascii=False, indent=2) + '\n', 'utf-8')
print(len(assets), 'pictures')
