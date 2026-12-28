"""A heap of old bones out of the painted bone icon, for every animal without a skeleton of its own. Until the artist paints one: same file, same size."""
import hashlib, json, math, random
from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter
engine = Path(__file__).resolve().parents[2]; out = engine / 'assets/remains-v1'
bone = Image.open(engine / 'assets/materials-v1/icon_bone.png').convert('RGBA').crop((4, 4, 124, 97)).rotate(-38, Image.BICUBIC, expand=True)
bone = bone.crop(bone.getbbox()); dice = random.Random(12)
S = 2; heap = Image.new('RGBA', (320 * S, 192 * S))
shade = Image.new('RGBA', heap.size); ImageDraw.Draw(shade).ellipse((22 * S, 118 * S, 298 * S, 164 * S), fill=(20, 16, 10, 95)); heap.alpha_composite(shade.filter(ImageFilter.GaussianBlur(9 * S)))
rows = [(5, 40, 92), (7, 66, 104), (8, 88, 117), (9, 104, 131), (7, 92, 143)]  # how many, half width, height of the row on the picture
for count, half, y in rows:
    for i in range(count):
        size = dice.uniform(.62, .95); one = bone.resize((int(bone.width * size * S * .8), int(bone.height * size * S * .62)), Image.LANCZOS)
        one = one.rotate(dice.choice([-1, 1]) * dice.uniform(4, 42), Image.BICUBIC, expand=True)
        dark = dice.uniform(.72, .98); r, g, b, a = one.split(); one = Image.merge('RGBA', (r.point(lambda v: int(v * dark)), g.point(lambda v: int(v * dark * .98)), b.point(lambda v: int(v * dark * .92)), a))
        x = 160 + (-half + 2 * half * (i + .5) / count) + dice.uniform(-6, 6); at = (int(x * S - one.width / 2), int((y + dice.uniform(-5, 5)) * S - one.height / 2))
        heap.alpha_composite(one, (max(0, at[0]), max(0, at[1])))
heap = heap.resize((320, 192), Image.LANCZOS); heap.save(out / 'bones_pile.png')
path = out / 'manifest.json'; manifest = json.loads(path.read_text('utf-8'))
manifest['assets'] = [a for a in manifest['assets'] if a['id'] != 'bones_pile'] + [{'id': 'bones_pile', 'file': 'bones_pile.png', 'pixelsPerMetre': 192, 'pivot': [160, 152], 'frameSize': [320, 192], 'sha256': hashlib.sha256((out / 'bones_pile.png').read_bytes()).hexdigest()}]
path.write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + '\n', 'utf-8', newline='\n')
print(heap.getbbox())
