"""Builds asset-packs/combat-vfx-v1: frame strips for skill effects plus a manifest the engine library reads.
Effects face +X (right); the engine rotates them along the cast direction."""
import hashlib, json, math, random, sys
from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter

OUT = Path(sys.argv[1]); OUT.mkdir(parents=True, exist_ok=True)
S = 128
rng = random.Random(7)

def glow(img, radius):
    # Soft halo under crisp shapes; alpha blend keeps hue (additive blending burned fire to yellow).
    halo = img.filter(ImageFilter.GaussianBlur(radius))
    out = Image.new('RGBA', img.size); out.alpha_composite(halo); out.alpha_composite(halo); out.alpha_composite(img)
    return out

def blob(draw, cx, cy, r, color):
    draw.ellipse([cx - r, cy - r, cx + r, cy + r], fill=color)

def fire_bolt(i, n):
    img = Image.new('RGBA', (S, S)); d = ImageDraw.Draw(img)
    for k in range(14):  # trailing embers
        t = k / 14; x = 88 - t * 70 + math.sin(i * 1.7 + k) * 3; y = 64 + math.sin(k * 2.1 + i) * (4 + t * 10)
        blob(d, x, y, 14 * (1 - t) + 2, (int(240 - 60 * t), int(90 + 40 * (1 - t)), 25, int(210 * (1 - t))))
    blob(d, 90, 64, 18, (235, 80, 20, 255)); blob(d, 91, 64, 12, (255, 160, 50, 255)); blob(d, 93, 64, 6, (255, 240, 200, 255))
    return glow(img, 6)

def fire_impact(i, n):
    img = Image.new('RGBA', (S, S)); d = ImageDraw.Draw(img); t = i / (n - 1)
    r = 12 + t * 46; a = int(255 * (1 - t) ** .7)
    blob(d, 64, 64, r, (200, 50, 15, a)); blob(d, 64, 64, r * .7, (250, 120, 30, a)); blob(d, 64, 64, r * .45, (255, 200, 90, a)); blob(d, 64, 64, r * .3 * (1 - t), (255, 250, 220, a))
    for k in range(10):
        ang = k / 10 * math.tau + .3; dist = r * (1.05 + .15 * rng.random())
        blob(d, 64 + math.cos(ang) * dist, 64 + math.sin(ang) * dist, 4 * (1 - t) + 1, (255, 180, 60, a))
    return glow(img, 5)

def quake(i, n):
    img = Image.new('RGBA', (S, S)); d = ImageDraw.Draw(img); t = i / (n - 1)
    a = int(255 * (1 - t * .8))
    d.ellipse([64 - 58 * t - 6, 64 - 40 * t - 4, 64 + 58 * t + 6, 64 + 40 * t + 4], outline=(214, 170, 96, a), width=5)
    for k in range(9):  # cracks
        ang = k / 9 * math.tau + .2; length = 10 + 48 * min(1, t * 1.6)
        pts = [(64, 64)]
        for s in range(1, 5):
            f = s / 4; pts.append((64 + math.cos(ang + math.sin(s * 3 + k) * .25) * length * f, 64 + math.sin(ang + math.sin(s * 3 + k) * .25) * length * f * .7))
        d.line(pts, fill=(255, 150, 60, a), width=3)
    for k in range(12):  # rocks thrown up
        ang = rng.random() * math.tau; dist = 20 + 30 * t; h = math.sin(t * math.pi) * 18
        blob(d, 64 + math.cos(ang) * dist, 64 + math.sin(ang) * dist * .7 - h, 3, (120, 92, 66, a))
    return glow(img, 3)

def slash(i, n):
    img = Image.new('RGBA', (S, S)); d = ImageDraw.Draw(img); t = i / (n - 1)
    sweep = -60 + 120 * min(1, t * 1.4); a = int(255 * (1 - max(0, t - .5) * 2))
    for w, color in ((14, (80, 150, 230, a // 2)), (7, (170, 215, 255, a)), (2, (250, 252, 255, a))):
        d.arc([14, 14, 114, 114], start=-60, end=sweep, fill=color, width=w)
    return glow(img, 4)

def dash_trail(i, n):
    img = Image.new('RGBA', (S, S)); d = ImageDraw.Draw(img); t = i / (n - 1)
    for k in range(6):
        y = 40 + k * 10; length = (60 + 30 * math.sin(k * 1.3) ** 2) * (1 - t * .6); a = int(200 * (1 - t))
        for seg in range(8):  # tail fades out
            x0 = 110 - length * (seg + 1) / 8; x1 = 110 - length * seg / 8
            d.line([(x0, y), (x1, y)], fill=(120, 190, 255, int(a * (1 - seg / 8))), width=3)
    blob(d, 108, 64, 10 * (1 - t) + 2, (200, 235, 255, int(255 * (1 - t))))
    return glow(img, 4)

EFFECTS = [
    ("vfx_fire_bolt", "Огненная стрела · полёт", fire_bolt, 6, 14, True, 1.6),
    ("vfx_fire_impact", "Огненная стрела · взрыв", fire_impact, 8, 18, False, 2.4),
    ("vfx_quake", "Разлом земли", quake, 8, 14, False, 4.0),
    ("vfx_slash", "Рассекающий удар", slash, 6, 20, False, 3.2),
    ("vfx_dash", "Рывок · след", dash_trail, 6, 18, False, 2.4),
]
assets, files = [], {}
for key, name, fn, frames, fps, loop, world in EFFECTS:
    strip = Image.new('RGBA', (S * frames, S))
    for i in range(frames): strip.paste(fn(i, frames), (i * S, 0))
    file = key + '.png'; strip.save(OUT / file, optimize=True)
    data = (OUT / file).read_bytes(); files[file] = hashlib.sha256(data).hexdigest()
    assets.append({"id": key, "name": name, "group": "vfx", "file": file, "frameWidth": S, "frameHeight": S, "frames": frames,
                   "fps": fps, "loop": loop, "pivot": [S / 2, S / 2], "worldWidth": world, "facing": "right"})
manifest = {"schemaVersion": 1, "id": "combat-vfx-v1", "name": "THE END · Эффекты умений", "status": "art-candidate",
            "generator": "procedural (Pillow), engine/scripts via make_vfx_pack.py", "assets": assets, "files": files,
            "notes": ["Effects face right; the engine rotates them along the cast direction.",
                      "Art candidate: compare with painted chibi/buildings before accepting final style."]}
(OUT / 'manifest.json').write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
print('written', len(assets), 'effects to', OUT)
