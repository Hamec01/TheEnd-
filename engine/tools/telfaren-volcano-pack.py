"""Puts the first Tel'faren set of Codex (art-reviews/telfaren-codex/delivery) into the engine: ground variants, ash and lava, the mist
and the smoke cut into short sheets, and three volcanoes put together from its parts. Run again when the artist changes the set."""
import json, os, shutil
from PIL import Image, ImageChops
E = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..'); D = os.path.join(E, 'art-reviews', 'telfaren-codex', 'delivery')
V, O = os.path.join(E, 'assets', 'telfaren-variants-v1'), os.path.join(E, 'assets', 'telfaren-volcano-v1')
for d in (V, O): os.makedirs(d, exist_ok=True)
man = {a['key']: a for a in json.load(open(os.path.join(D, 'manifest.json'), encoding='utf-8'))['assets']}
USED = ('ground_basalt', 'ground_bone_sand', 'ground_desert_dusk', 'ground_red_clay', 'ground_salt', 'ground_rock_ash', 'ground_rock_red', 'ground_rock_sand', 'sand_ground_base', 'sand_ground_high')
tiles = []
for k, a in man.items():
    if a.get('family') in USED: shutil.copyfile(os.path.join(D, a['file']), os.path.join(V, a['file'])); tiles.append({'id': 'telfaren_variants_v1_' + k, 'key': k, 'file': a['file'], 'of': a['family'], 'group': 'ground'})
json.dump({'schemaVersion': 1, 'id': 'telfaren-variants-v1', 'name': 'Тел’фарен · варианты земли', 'pixelsPerMetre': 48, 'assets': tiles}, open(os.path.join(V, 'manifest.json'), 'w', encoding='utf-8', newline='\n'), ensure_ascii=False, indent=1)
for k in ('ground_ash', 'ground_lava'): shutil.copyfile(os.path.join(D, k + '.png'), os.path.join(O, k + '.png'))
def sheet(key, columns, scale, melt=0):  # a strip wider than a graphics card takes becomes rows
    a = man[key]; w, h, n = a['frameWidth'], a['frameHeight'], a['frames']; src = Image.open(os.path.join(D, a['file'])).convert('RGBA'); fw, fh = int(w * scale), int(h * scale)
    out = Image.new('RGBA', (fw * columns, fh * -(-n // columns)))
    for i in range(n): out.paste(src.crop((i * w, 0, (i + 1) * w, h)).resize((fw, fh), Image.LANCZOS), (i % columns * fw, i // columns * fh))
    if melt:  # the column comes out of the dark of the crater, not off a cut
        fade = Image.linear_gradient('L').transpose(Image.FLIP_TOP_BOTTOM).resize((fw, int(fh * melt))); mask = Image.new('L', (fw, fh), 255); mask.paste(fade, (0, fh - fade.height)); whole = Image.new('L', out.size)
        for i in range(n): whole.paste(mask, (i % columns * fw, i // columns * fh))
        out.putalpha(ImageChops.multiply(out.getchannel('A'), whole))
    out.save(os.path.join(O, key + '.png'), optimize=True)
sheet('silence_mist', 4, .5); sheet('volcano_smoke', 6, .75, .3)
part = {k: Image.open(os.path.join(D, f'volcano_{k}.png')).convert('RGBA') for k in ('caldera', 'caldera_secondary', 'flank_left', 'flank_right', 'foot', 'lava_channel')}
# The artist's own assembly (review/volcano-placements.json, 4096 points wide), and what is changed in it for each mountain. Nothing is
# mirrored: the light falls from the upper left everywhere. (part, left, top, width) in the artist's points; back to front.
FEET = [('foot', 350, 1600, 1536), ('foot', 1200, 1600, 1536), ('foot', 2050, 1600, 1536)]
LOW = [('flank_left', 400, 1050, 1388), ('flank_left', 950, 1050, 1388), ('flank_right', 2040, 1050, 1324), ('flank_right', 2520, 1050, 1324)]
HIGH = [('flank_left', 800, 550, 1357), ('flank_right', 2050, 550, 1294)]
LAYOUTS = {
    'old': FEET + LOW + HIGH + [('caldera', 1320, 300, 1565), ('lava_channel', 1800, 1300, 1300), ('lava_channel', 820, 1560, 1050)],
    'twin': FEET + [('foot', 2700, 1560, 1300)] + LOW + [('flank_right', 2820, 1130, 1150), ('flank_left', 2080, 1120, 1000), ('caldera_secondary', 2330, 900, 1130)] + HIGH[:1] + [('flank_right', 1980, 620, 1180), ('caldera', 1180, 330, 1420), ('lava_channel', 1500, 1360, 1150), ('foot', 2500, 1790, 1200)],
    'low': FEET + [('flank_left', 560, 1150, 1300), ('flank_right', 2150, 1150, 1300), ('flank_left', 950, 1000, 1250), ('flank_right', 1900, 1000, 1250), ('caldera_secondary', 1180, 830, 1760), ('lava_channel', 1250, 1500, 1050)],
}
def build(name, title, metres, ppm):
    """metres: how wide the mountain stands in the world; ppm: points of the finished picture in a metre."""
    k = 1.0; layout = LAYOUTS[name]; wide = max(l + w for _, l, _, w in layout) - min(l for _, l, _, _ in layout); k = metres * ppm / wide
    left0 = min(l for _, l, _, _ in layout); top0 = min(t for _, _, t, _ in layout); im = Image.new('RGBA', (round(wide * k) + 4, round(2300 * k)))
    crater = []
    for key, l, t_, w in layout:
        p = part[key]; size = (round(w * k), round(w * k * p.height / p.width)); at = (round((l - left0) * k), round((t_ - top0) * k)); im.alpha_composite(p.resize(size, Image.LANCZOS), at)
        if key.startswith('caldera'): crater.append((at[0] + size[0] * .5, at[1] + size[1] * .5, w * k / ppm))
    box = im.getchannel('A').point(lambda v: 255 if v > 8 else 0).getbbox(); im = im.crop(box); im.save(os.path.join(O, f'volcano_{name}.png'), optimize=True)
    return {'id': 'telfaren_volcano_v1_' + name, 'key': 'volcano_' + name, 'name': title, 'group': 'mountains', 'file': f'volcano_{name}.png', 'sourceRect': [0, 0, *im.size], 'pivot': [im.width / 2, im.height], 'worldWidth': round(im.width / ppm, 2),
            'craters': [[round((x - box[0]) / im.width, 4), round((y - box[1]) / im.height, 4), round(w * .5, 1)] for x, y, w in crater]}
all_ = [build('old', 'Вулкан Старый', 320, 7), build('twin', 'Вулкан Близнец', 260, 8), build('low', 'Вулкан Малый', 190, 10)]
json.dump({'schemaVersion': 1, 'id': 'telfaren-volcano-v1', 'name': 'Тел’фарен · вулканы, пепел и туман', 'assets': all_}, open(os.path.join(O, 'manifest.json'), 'w', encoding='utf-8', newline='\n'), ensure_ascii=False, indent=1)
for a in all_: print(a)
