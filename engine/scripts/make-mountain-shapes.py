"""Outlines of the mountain pictures: for every column the top and the bottom of what is drawn. The rules stop people exactly there.
Writes assets/mountain-shapes.json, which is built into TheEnd.Runtime. Run again when a mountain picture is added or changed."""
import base64, json, os, sys
from PIL import Image, ImageFilter
here = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'assets'); COLUMNS = 128; out = {}
for pack in ('nature-expansion-v1', 'nature-brush-v2', 'mountain-kit-v1', 'telfaren-volcano-v1'):
    for a in json.load(open(os.path.join(here, pack, 'manifest.json'), encoding='utf-8'))['assets']:
        if a['group'] != 'mountains' or a.get('role') in ('scree', 'ground'): continue
        x, y, w, h = a['sourceRect']
        alpha = Image.open(os.path.join(here, pack, a['file'])).convert('RGBA').crop((x, y, x + w, y + h)).getchannel('A')
        mask = alpha.point(lambda v: 255 if v > 150 else 0).resize((COLUMNS, 254), Image.BOX).point(lambda v: 255 if v > 110 else 0)
        px = mask.load(); data = bytearray()
        for c in range(COLUMNS):
            solid = [r for r in range(254) if px[c, r]]
            data += bytes((solid[0], solid[-1] + 1)) if solid else bytes((255, 0))
        out[a['id']] = base64.b64encode(bytes(data)).decode()
with open(os.path.join(here, 'mountain-shapes.json'), 'w', encoding='utf-8', newline='\n') as f: json.dump({'columns': COLUMNS, 'rows': 254, 'shapes': out}, f, indent=1); f.write('\n')
print(len(out), 'mountains')
