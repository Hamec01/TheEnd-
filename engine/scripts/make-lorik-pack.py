"""The things of the quest "И нету веры в павших": quest-lorik-v1. What the artist has delivered is taken as it is; the rest is put together from what
the packs already have, so that the quest can be played before the drawings come. Run again after every delivery: ids stay, only pictures change."""
import hashlib, json, math, os, sys
from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter
ROOT = Path(__file__).resolve().parents[1]; A = ROOT / 'assets'; OUT = A / 'quest-lorik-v1'; GIVEN = ROOT / 'art-reviews/quest-lorik/delivery'; OUT.mkdir(exist_ok=True)
def load(p): return Image.open(A / p).convert('RGBA')
def cut(im): return im.crop(im.getchannel('A').point(lambda v: 255 if v > 8 else 0).getbbox())
def wide(im, w): return im.resize((round(w), round(im.height * w / im.width)), Image.LANCZOS)
D = 'telfaren-desert-v1/'
def buried_house():
    house = wide(cut(load('telfaren-buildings-v1/telfaren_sandstone_house.png')), 820); W, H = 1000, house.height + 40; im = Image.new('RGBA', (W, H)); im.alpha_composite(house, (90, 20))
    # The sand lies over the corners and the roof edge; the door stays free.
    for name, w, x, y in (('dune_mound', 470, 560, .60), ('dune_ridge_s', 430, 580, .78), ('dune_mound', 300, -30, .74), ('sand_ripples', 330, -20, .88)):
        d = wide(cut(load(D + name + '.png')), w); im.alpha_composite(d, (max(0, x), min(H - d.height, round(H * y)))) if x >= 0 else im.alpha_composite(d.crop((-x, 0, d.width, d.height)), (0, min(H - d.height, round(H * y))))
    return im
def bricks(w, h, top, seed=3):
    """A piece of an old wall, course upon course of sandstone."""
    import random; r = random.Random(seed); im = Image.new('RGBA', (w, h), (92, 62, 40, 255)); d = ImageDraw.Draw(im); y = 0; row = 0
    while y < h:
        tall = r.randint(30, 40); x = -r.randint(0, 50)
        while x < w:
            long = r.randint(48, 84); k = r.randint(-16, 14); base = (212 + k, 174 + k, 122 + k); d.rounded_rectangle((x + 2, y + 2, x + long - 2, y + tall - 2), 6, fill=base + (255,)); d.line((x + 8, y + 5, x + long - 9, y + 5), fill=(236 + k // 2, 204 + k // 2, 154 + k // 2, 255), width=3); d.line((x + 8, y + tall - 6, x + long - 8, y + tall - 6), fill=(172 + k, 132 + k, 86 + k, 255), width=4)
            for _ in range(3): px, py = r.randint(x + 6, x + long - 8), r.randint(y + 7, y + tall - 9); d.ellipse((px, py, px + 3, py + 2), fill=(178 + k, 138 + k, 92 + k, 255))
            x += long
        y += tall; row += 1
    im = im.filter(ImageFilter.GaussianBlur(.8))
    m = Image.new('L', (w, h)); pts = [(0, h), (0, round(h * top(0)))]; n = 9
    for k in range(1, n + 1):
        x = round(w * k / n); pts += [(x, pts[-1][1]), (x, round(h * min(.92, max(.02, top(k / n) + r.uniform(-.06, .06)))))]
    ImageDraw.Draw(m).polygon(pts + [(w, h)], fill=255); im.putalpha(m); edge = Image.new('RGBA', im.size, (62, 40, 26, 255)); inner = m.filter(ImageFilter.MinFilter(7)); edge.putalpha(Image.composite(Image.new('L', m.size, 0), m, inner)); im.alpha_composite(edge)
    pad = Image.new('RGBA', (w + 60, h + 30)); pad.alpha_composite(im, (30, 0)); foot = wide(cut(load(D + 'sand_pebbles.png')), w + 60); pad.alpha_composite(foot.crop((0, 0, foot.width, min(foot.height, 110))), (0, pad.height - min(foot.height, 110))); return pad
def mage_body():
    bones = cut(load('remains-v1/bones_human.png'))
    im = Image.new('RGBA', (bones.width + 40, bones.height + 40)); cloth = Image.new('L', im.size); d = ImageDraw.Draw(cloth); w, h = im.size
    d.polygon([(w * .12, h * .62), (w * .3, h * .38), (w * .55, h * .34), (w * .68, h * .5), (w * .66, h * .78), (w * .5, h * .9), (w * .34, h * .84), (w * .22, h * .93), (w * .1, h * .82)], fill=255); cloth = cloth.filter(ImageFilter.GaussianBlur(2))
    robe = Image.new('RGBA', im.size, (98, 112, 92, 255)); shade = ImageDraw.Draw(robe)
    for k in range(9): shade.line([(w * (.14 + k * .06), h * .9), (w * (.22 + k * .055), h * .36)], fill=(70, 82, 66, 255) if k % 2 else (122, 136, 112, 255), width=5)
    robe = robe.filter(ImageFilter.GaussianBlur(2)); robe.putalpha(cloth); rim = Image.new('RGBA', im.size, (40, 44, 34, 255)); rim.putalpha(cloth.filter(ImageFilter.MaxFilter(5))); im.alpha_composite(rim); im.alpha_composite(robe); im.alpha_composite(bones, (20, 14)); return im
def cage_old():
    im = Image.new('RGBA', (420, 440)); d = ImageDraw.Draw(im); dark, iron, lit = (38, 28, 24, 255), (104, 84, 70, 255), (150, 124, 100, 255)
    for y in (60, 230, 400): d.rounded_rectangle((20, y - 14, 400, y + 14), 8, fill=dark); d.rounded_rectangle((25, y - 9, 395, y + 9), 6, fill=iron); d.line((30, y - 5, 390, y - 5), fill=lit, width=3)
    for k in range(8):
        x = 40 + k * 48; bend = 26 if k in (4, 5) else 0; pts = [(x, 60), (x + (bend if k == 5 else -bend), 230), (x, 400)]; d.line(pts, fill=dark, width=18, joint='curve'); d.line(pts, fill=iron, width=11, joint='curve'); d.line([(a - 2, b) for a, b in pts], fill=lit, width=3)
    return im
def drift(name, w): return lambda: wide(cut(load(D + name + '.png')), w)
def column():
    im = bricks(110, 330, lambda t: .08 + .12 * t, 5); return im
def alone(im):
    # Pieces of the neighbours on the sheet stand at the edges of some delivered pictures: only the largest piece is kept.
    from scipy import ndimage; import numpy as np
    a = np.array(im); marks, n = ndimage.label(a[..., 3] > 24); sizes = ndimage.sum(np.ones(marks.shape), marks, range(1, n + 1)); a[marks != 1 + int(np.argmax(sizes)), 3] = 0; return Image.fromarray(a)
# id: title, group, metres wide, how it is made
THINGS = {'buried_house': ('Дом, занесённый песком', 'buildings', 7.0, buried_house), 'ruin_wall_long': ('Обломок длинной стены', 'stones', 5.0, lambda: bricks(560, 200, lambda t: .15 + .5 * t)),
 'ruin_wall_corner': ('Угол старой стены', 'stones', 3.6, lambda: bricks(340, 260, lambda t: .05 + .75 * t, 8)), 'ruin_column': ('Обломок столба', 'stones', 1.1, column),
 'mage_body': ('Останки мага', 'remains', 1.6, mage_body), 'cage_old': ('Погнутая клетка', 'cage', 1.7, cage_old), 'sand_drift_in': ('Нанос песка', 'flat', 2.6, drift('dune_mound', 520))}
assets = []
for id, (title, group, metres, make) in THINGS.items():
    given = GIVEN / (id + '.png'); im = cut(alone(Image.open(given).convert('RGBA'))) if given.exists() else cut(make()); pad = Image.new('RGBA', (im.width + 16, im.height + 16)); pad.paste(im, (8, 8)); pad.save(OUT / (id + '.png')); w, h = im.size
    assets.append(dict(id=id, name=title, group=group, file=id + '.png', imageWidth=pad.width, imageHeight=pad.height, sourceRect=[8, 8, w, h], pivot=[w / 2, h], worldWidth=metres, composerHeight=round(metres * h / w * 200, 1), standIn=not given.exists(), sha256=hashlib.sha256((OUT / (id + '.png')).read_bytes()).hexdigest()))
# The movement of healing: six frames of the gesture's light and twelve of the light over the body; drawn here until the painted ones come.
def heal(frames, size, burst):
    sheet = Image.new('RGBA', (frames * size, size))
    for f in range(frames):
        t = (f + .5) / frames; g = Image.new('RGBA', (size, size)); d = ImageDraw.Draw(g); c = size / 2; base = size * .56
        if burst:
            r = size * (.12 + .3 * min(1, t * 1.6)); a = round(210 * (1 - t) ** .8); d.ellipse((c - r, base - r * .34, c + r, base + r * .34), outline=(214, 236, 150, a), width=max(3, round(size * .022 * (1 - t) + 2)))
            for k in range(14):
                u = (k * .618) % 1; v = (k * .377 + .2) % 1; x = c + (v - .5) * size * .5 + math.sin(t * 5 + k) * size * .02; y = base - ((t * 1.15 + u * .5) % 1.2) * size * .5; s = size * .013 * (1.4 - t); aa = round(255 * max(0, math.sin(min(1, t * 1.05) * math.pi)))
                d.ellipse((x - s, y - s * 2, x + s, y + s * 2), fill=(250, 240, 170, aa) if k % 3 else (255, 214, 226, aa))
            for k in range(6): # petals of the lily open and go
                an = k * math.tau / 6 + .3; q = size * (.05 + .17 * min(1, t * 1.8)); px, py = c + math.cos(an) * q, base - size * .16 + math.sin(an) * q * .7; w = size * .03; aa = round(235 * max(0, 1 - abs(t - .35) / .5)); d.ellipse((px - w, py - w * .7, px + w, py + w * .7), fill=(255, 236, 240, aa), outline=(228, 160, 180, aa), width=2)
        else:
            r = size * (.34 - .22 * t); a = round(80 + 150 * t); d.ellipse((c - r, c - r, c + r, c + r), outline=(206, 232, 140, a), width=4); q = size * (.03 + .06 * t); d.ellipse((c - q, c - q, c + q, c + q), fill=(255, 246, 196, a))
        glow = g.filter(ImageFilter.GaussianBlur(size * .02)); glow.alpha_composite(g); sheet.paste(glow, (f * size, 0))
    return sheet
effects = {}
for id, frames, size, pivot, per in (('heal_cast', 6, 224, [112, 112], 128), ('heal_burst', 12, 448, [224, 252], 96)):
    given = GIVEN / (id + '.png'); im = Image.open(given).convert('RGBA') if given.exists() else heal(frames, size, id == 'heal_burst'); im.save(OUT / (id + '.png')); effects[id] = dict(file=id + '.png', frames=frames, cell=size, pivot=pivot, pixelsPerMetre=per)
icon = GIVEN / 'skill_heal.png'; (A / 'skill-icons-v1').mkdir(exist_ok=True)
if icon.exists(): Image.open(icon).convert('RGBA').resize((256, 256), Image.LANCZOS).save(A / 'skill-icons-v1/skill_heal.png')
else:
    im = Image.new('RGBA', (256, 256), (44, 62, 40, 255)); d = ImageDraw.Draw(im); 
    for r in range(120, 0, -4): d.ellipse((128 - r, 128 - r, 128 + r, 128 + r), fill=(44 + (120 - r), 62 + (120 - r), 40 + (120 - r) // 3, 255))
    for k in range(6):
        p = Image.new('RGBA', (256, 256)); q = ImageDraw.Draw(p); q.polygon([(128, 128), (98, 80), (128, 26), (158, 80)], fill=(255, 240, 238, 255), outline=(196, 120, 142, 255)); q.line((128, 118, 128, 50), fill=(232, 176, 190, 255), width=3); im.alpha_composite(p.rotate(k * 60, Image.BICUBIC, center=(128, 128)))
    d = ImageDraw.Draw(im); d.ellipse((108, 108, 148, 148), fill=(250, 214, 96, 255), outline=(170, 120, 40, 255), width=4); im.save(A / 'skill-icons-v1/skill_heal.png')
(OUT / 'manifest.json').write_text(json.dumps(dict(schemaVersion=1, id='quest-lorik-v1', assets=assets, effects=effects), ensure_ascii=False, indent=1), encoding='utf-8', newline='\n')
print([a['id'] for a in assets if a['standIn']], 'are stand-ins')
