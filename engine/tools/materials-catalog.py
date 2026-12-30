"""Вкладка «Каталог» на странице engine/docs/materials/index.html: блок <script id="extra">.

Материалы, картинки Кодекса, стены и вещи страница читает из своих списков сама. Здесь собирается только то, чего в тех списках нет:
готовые паки природы, домов, рынка, поля и южный набор вещей. Запускать, когда в этих паках появились новые рисунки:
    python -X utf8 engine/tools/materials-catalog.py
"""
from pathlib import Path
import json, os, re, sys
from PIL import Image
import numpy as np

sys.stdout.reconfigure(encoding='utf-8')
engine = Path(__file__).resolve().parents[1]
page = engine / 'docs/materials/index.html'
art = engine / 'docs/materials/art'
composer = Path(os.environ.get('THEEND_ASSET_COMPOSER_ROOT', 'E:/vectoreditor/artifacts/asset-composer'))
about = json.loads((Path(__file__).with_name('materials-catalog.ru.json')).read_text('utf-8'))
out, nameless = [], []

def add(section, name, text, path, **more):
    out.append(dict(s=section, n=name, d=text, p=path, **more))

def pack(folder, section_of):
    for a in json.loads((engine / 'assets' / folder / 'manifest.json').read_text('utf-8'))['assets']:
        key = Path(a['file']).stem
        section = section_of(a, key)
        if not section: continue
        text = about.get(folder + '/' + key, '')
        if not text: nameless.append(folder + '/' + key)
        wide = a.get('worldWidth') or a.get('metres')
        name = {'basket_berries': 'Корзина ягод', 'basket_mushrooms': 'Корзина грибов'}.get(key, a['name'])
        more = {'w': round(wide, 1)} if wide and wide >= .1 else {}
        if key in ('vein_coal', 'ore_coal'): more['m'] = 'coal'
        add(section, name, text, f"engine/assets/{folder}/{a['file']}", **more)

FLOWERS = {'daisies', 'poppies', 'cornflowers', 'wildflowers', 'mushrooms', 'fly_agaric', 'reeds', 'crystal'}
def nature(a, key):
    group = a['group']
    if group in ('trees', 'bushes', 'mountains'): return group
    return 'flowers' if group in ('flowers', 'plants', 'mushrooms', 'grass', 'reeds') or key in FLOWERS or re.search(r'flowers|mushroom|reeds|grass|sedge|heather|lavender|lupine|primrose', key) else 'ground'
pack('nature-brush-v2', nature)
pack('nature-expansion-v1', nature)
pack('fantasy-village-v1', lambda a, k: {'buildings': 'houses', 'shops': 'houses', 'civic': 'houses', 'decor': 'yard', 'signs': 'yard'}.get(a['group']))
pack('telfaren-buildings-v1', lambda a, k: 'houses')
pack('telfaren-desert-v1', lambda a, k: 'bushes' if k == 'desert_scrub' else 'flowers' if a['group'] == 'flora' else 'ground')
# Наборы Тел'фарена для кистей: в каталоге одна карточка на набор, а не 295 отдельных деталей.
for section, name, text, path in (
    ('ground', "Тел'фарен: каменистые места", 'Набор для кисти, 95 деталей: красные и пепельные скалы, плиты, осыпи, трещины, кусты, три земли.', 'rock-field-v1/red_big_1'),
    ('mountains', "Тел'фарен: красные обрывы", 'Набор для кисти, 71 деталь: стены четырёх высот, кромки, осыпи, лестницы, подъёмы, арка, столбы.', 'ledge-kit-v1/redrock_outcrop_2'),
    ('mountains', "Тел'фарен: песчаные горы", 'Набор для кисти, 34 детали: вершины, гребни, бока, отроги, осыпи, две земли.', 'mountain-kit-v1/sand_peak_1'),
    ('mountains', "Тел'фарен: проходы", 'Набор для кисти, 60 деталей для песка, камня и травы. Кисть «Проход» в редакторе; лестницы и подъёмы ставятся щелчком по обрыву, арка — предмет библиотеки.', 'pass-kit-v1/sand_mouth_left_1'),
    ('mountains', 'Вулкан Старый', 'Огромный вулкан, 313 м. Собран из частей Кодекса, стоит на карте, дымит.', 'telfaren-volcano-v1/volcano_old'),
    ('mountains', 'Вулкан Близнец', 'Вулкан с двумя кратерами, 255 м. Стоит на карте, дымит.', 'telfaren-volcano-v1/volcano_twin'),
    ('mountains', 'Вулкан Малый', 'Низкий вулкан, 186 м. Стоит на карте, дымит.', 'telfaren-volcano-v1/volcano_low'),
    ('ground', 'Пепел', 'Бесшовная земля вокруг вулканов. Кисть «Пепел».', 'telfaren-volcano-v1/ground_ash'),
    ('ground', 'Застывшая лава', 'Бесшовная земля, опасная местность. Кисть «Застывшая лава».', 'telfaren-volcano-v1/ground_lava'),
    ('ground', 'Ветер пустыни', 'Смерчи, позёмка, перекати-поле, листья. Появляются в игре сами на сухой земле, вне городов и деревень.', 'telfaren-wind-v1/tumbleweed_2'),
    ('ground', 'Туман', 'Низкий плывущий туман, восемь кадров. Кисть «Туман», лежит на Поле Молчания.', 'telfaren-volcano-v1/silence_mist'),
    ('ground', "Тел'фарен: песчаная река", 'Набор, 22 детали: вода, русло, отмели, кромка берега, коряги, камыш, кости.', 'telfaren-river-v1/river_deadwood_1'),
    ('ground', "Тел'фарен: земля", 'Шесть бесшовных плиток: тёмный песок, красная глина, базальт, соль, костяной песок, песок-стекло.', 'telfaren-ground-v1/ground_desert_dusk'),
    ('mountains', "Тел'фарен: столбы и Лабиринт", 'Три каменных столба и четыре стены Лабиринта. Стены игра пока не умеет ставить.', 'telfaren-cliffs-v1/desert_pillar_1'),
): add(section, name, text, f'engine/assets/{path}.png')
pack('market-v1', lambda a, k: 'market')
pack('field-v1', lambda a, k: 'field')
pack('matter-fire-v1', lambda a, k: 'yard' if a['group'] in ('props', 'fire', 'icons', 'broken') or k == 'vein_empty' else 'yard' if k in ('vein_coal', 'ore_coal') else None)

# Южный набор: имена и слова берутся из кода игры, рисунок — клетка 4×2 с листа Composer.
code = (engine / 'src/TheEnd.Runtime/Library/SouthernKit.cs').read_text('utf-8')
sheets = {}
def cut(sheet, cell, key):
    image = sheets.setdefault(sheet, Image.open(composer / f'public/asset-packs/chibi-tokens-v1/{sheet}.png').convert('RGBA'))
    w, h = image.width // 4, image.height // 2
    part = image.crop((cell % 4 * w, cell // 4 * h, cell % 4 * w + w, cell // 4 * h + h))
    part.crop(part.getbbox()).save(art / f'south_{key}.png')
    return f'engine/docs/materials/art/south_{key}.png'
weapons = re.findall(r'Weapon\((\d), "(\w+)", "([^"]+)", "([^"]+)", (\d+), ([\d.]+)', code)
worn = re.findall(r'Worn\("(\w+)", (\d), "(\w+)", "([^"]+)", "([^"]+)", (\d+), ([\d.]+)', code)
assert len(weapons) == 8 and len(worn) == 24, (len(weapons), len(worn))
for cell, key, name, text, price, damage in weapons:
    add('magic' if 'staff' in key else 'weapon', name, f'{text} Урон {damage}, цена {price}.', cut('artalon_weapons', int(cell), 'w_' + key), lore=1)
for sheet, cell, key, name, text, price, armor in worn:
    section = {'artalon_armor': 'armor', 'telfaren_clothes': 'clothes', 'telfaren_headgear': 'helmet'}[sheet]
    add(section, name, f'{text} Защита {armor}, цена {price}.', cut(sheet, int(cell), key), lore=1)

# Стены нарисованы на розовом фоне: для каталога делаются прозрачные уменьшенные копии, исходники не меняются.
for folder in ('gemini-walls', 'codex-walls'):
    for f in sorted((engine / 'art-reviews' / folder).glob('*.png')):
        image = Image.open(f).convert('RGBA')
        image.thumbnail((420, 420), Image.LANCZOS)
        px = np.asarray(image).astype(float)
        r, g, b, alpha = (px[..., i] for i in range(4))
        pink = np.clip((np.minimum(r, b) - g - 12) / 200, 0, 1)
        if (pink > .9).mean() > .02:
            back = pink[..., None] * np.array([255., 0, 255.])
            px[..., :3] = np.clip((px[..., :3] - back) / np.maximum(1 - pink[..., None], .05), 0, 255)
            px[..., 3] = alpha * (1 - pink)
        image = Image.fromarray(px.round().astype('uint8'), 'RGBA')
        image.crop(image.getchannel('A').point(lambda v: 255 if v > 20 else 0).getbbox()).save(art / f'wall_{f.stem}.png')

names, actions = {}, {}
for folder in ('chibi-beasts-v1', 'chibi-farm-v1'):
    for s in json.loads((engine / 'assets' / folder / 'manifest.json').read_text('utf-8'))['species']: names[s['id']], actions[s['id']] = s['name'], s['actions']
names.update(wolf_grey='Серый волк', wolf_black='Чёрный волк', wolf_white='Белый волк')
wolves = json.loads((engine / 'assets/chibi-wolves-v1/manifest.json').read_text('utf-8'))['actions']
wolves = [w if isinstance(w, str) else w['id'] for w in wolves]
actions.update({k: wolves for k in names if k.startswith('wolf_')})

lost = [e['p'] for e in out if not (engine.parent / e['p']).exists()]
assert not lost, lost
lines = ',\n'.join(json.dumps(e, ensure_ascii=False) for e in out)
body = '\n{"animals":' + json.dumps(names, ensure_ascii=False) + ',\n"actions":' + json.dumps(actions) + ',\n"list":[\n' + lines + '\n]}\n'
raw = page.read_bytes().decode('utf-8')
eol = '\r\n' if '\r\n' in raw else '\n'
new, n = re.subn(r'(?ms)^(<script type="application/json" id="extra">).*?(^</script>)', lambda m: m[1] + body.replace('\n', eol) + m[2], raw)
assert n == 1, 'нет блока extra'
if new != raw: page.write_bytes(new.encode('utf-8'))
print('В каталоге из паков:', len(out), '· без описания:', len(nameless), *nameless)
