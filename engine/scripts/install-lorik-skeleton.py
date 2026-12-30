# Puts the drawn parts of the skeleton (art-reviews/quest-lorik/delivery) in place of the stand-ins of make-skeleton-parts.py.
# The drawn movements (skeleton_*.png strips) are not connected yet: the engine still moves the parts itself.
import json
from pathlib import Path
from PIL import Image
ROOT = Path(__file__).resolve().parents[1]; FROM = ROOT / 'art-reviews/quest-lorik/delivery'; OUT = ROOT / 'assets/skeleton-v1'
# name in the game: file, width in metres, where it is held (shares of the picture)
PARTS = {'skull': ('head_neutral', 1.12, .5, .9), 'skull_angry': ('head_angry', 1.12, .5, .9), 'skull_sad': ('head_sad', 1.12, .5, .9), 'skull_pain': ('head_pain', 1.12, .5, .9), 'ribs': ('body', .72, .5, 1),
 'arm': ('arm_fly_open', .8, .05, .5), 'arm_fist': ('arm_fly_fist', .8, .05, .5), 'bone': ('bone_1', .42, .5, .5), **{f'bone_{i}': (f'bone_{i}', .42, .5, .5) for i in range(1, 6)}}
parts = {}
for name, (file, metres, px, py) in PARTS.items():
    im = Image.open(FROM / f'skeleton_{file}.png').convert('RGBA'); im = im.crop(im.getchannel('A').point(lambda v: 255 if v > 24 else 0).getbbox()); im.thumbnail((256, 256), Image.LANCZOS); pad = Image.new('RGBA', (im.width + 8, im.height + 8)); pad.paste(im, (4, 4)); pad.save(OUT / (name + '.png'))
    parts[name] = dict(file=name + '.png', pivot=[round(4 + im.width * px, 1), round(4 + im.height * py, 1)], metres=metres)
(OUT / 'manifest.json').write_text(json.dumps(dict(pack='skeleton-v1', parts=parts), indent=1), encoding='utf-8', newline='\n'); print(len(parts), 'parts')
