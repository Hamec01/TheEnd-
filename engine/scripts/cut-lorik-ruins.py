"""Cuts the three ruins of Lorik out of their sheet by their own outlines. The sheet was sliced into equal thirds before, and the cuts went through the walls.
Also takes the pink of the backdrop out of the sand of the buried house. Run before make-lorik-pack.py."""
from pathlib import Path
import numpy as np
from PIL import Image
from scipy import ndimage as ndi
R = Path(__file__).resolve().parents[1] / 'art-reviews/quest-lorik'
def clean(rgb, solid, band):
    """Pink near the edge takes the colour of the nearest pixel without it; sand and stone always have less blue than green."""
    r, g, b = (rgb[..., k].astype(float) for k in range(3)); depth = ndi.distance_transform_edt(solid)
    pink = solid & (depth <= band) & (np.minimum(r, b) > g * .86) & (r - g > 14) | solid & (depth <= 2.5)
    good = solid & ~ndi.binary_dilation(pink, iterations=1); iy, ix = ndi.distance_transform_edt(~good, return_distances=False, return_indices=True)
    out = rgb.copy(); take = ~good; out[take] = rgb[iy[take], ix[take]]; keep = solid & ~pink; out[keep] = rgb[keep]
    # What still blushes there is bright sand under the glow of the backdrop: it gets the hue of sand and keeps its own light.
    c = out.astype(float); warm = c[..., 1] / np.maximum(1, c[..., 0]); red = np.maximum(np.clip((c[..., 2] / np.maximum(1, c[..., 1]) - .56) / .14, 0, 1) * np.clip((.74 - warm) / .08, 0, 1), np.clip((.62 - warm) / .06, 0, 1)) * np.clip((c[..., 0] - 175) / 25, 0, 1) * np.clip((band * 1.5 - depth) / (band * .5), 0, 1) * solid
    sand = np.dstack((c[..., 0], c[..., 0] * .70, c[..., 0] * .36)); out = (c + (sand - c) * red[..., None]).round().clip(0, 255).astype('uint8')
    return out, depth
sheet = np.asarray(Image.open(R / 'sources/ruins_3x1.png').convert('RGB')); r, g, b = (sheet[..., k].astype(float) for k in range(3))
solid = ndi.binary_fill_holes(np.minimum(r, b) - g < 60); marks, n = ndi.label(solid); sizes = np.bincount(marks.ravel()); sizes[0] = 0
big = sorted(np.argsort(sizes)[-3:], key=lambda k: ndi.center_of_mass(marks == k)[1]); far = [ndi.distance_transform_edt(marks != k) for k in big]; near = np.argmin(far, axis=0)
for i, name in enumerate(('ruin_wall_long', 'ruin_wall_corner', 'ruin_column')):
    mine = solid & (near == i) & (sizes[marks] > 30); rgb, depth = clean(sheet, mine, 24); a = np.clip((depth - .5) / 1.5, 0, 1); im = Image.fromarray(np.dstack((rgb, (a * 255).astype('uint8'))))
    x0, y0, x1, y1 = im.getchannel('A').getbbox(); im = im.crop((x0, y0, x1, y1)); pad = Image.new('RGBA', (im.width + 24, im.height + 24)); pad.paste(im, (12, 12)); pad.save(R / 'delivery' / f'{name}.png'); print(name, (x0, y0, x1, y1), im.size)
house = R / 'delivery/buried_house.png'; h = np.asarray(Image.open(house).convert('RGBA')); rgb, _ = clean(h[..., :3], h[..., 3] > 8, 60); Image.fromarray(np.dstack((rgb, h[..., 3]))).save(house)
