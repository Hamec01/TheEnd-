"""Takes the white rim off the open book and its turning leaf: colourless light dots near the edge."""
import pathlib, numpy as np
from scipy import ndimage as nd
from PIL import Image
root = pathlib.Path(__file__).resolve().parent.parent / 'assets/books-v1'
def mend(im):
    a = np.array(im.convert('RGBA')); rgb = a[..., :3].astype(int); hi, lo = rgb.max(2), rgb.min(2)
    light = (hi > 95) & (hi - lo < 16) & (a[..., 3] > 0); out = a[..., 3] == 0
    # A thin dark line runs round the rim, so the rim is taken from a few dots within the edge.
    seed = nd.binary_dilation(out, iterations=7) & light; rim = nd.binary_propagation(seed, mask=light) & nd.binary_dilation(out, iterations=48)
    kept = ~out & ~nd.binary_dilation(rim, iterations=1); parts, n = nd.label(kept); size = np.bincount(parts.ravel()); size[0] = 0; kept = parts == size.argmax()
    gone = ~kept & (a[..., 3] > 0); a[gone] = 0; return Image.fromarray(a), int(gone.sum())
for name in ('open_book', 'book_turn'):
    im = Image.open(root / (name + '.png')); w = 1720; whole = Image.new('RGBA', im.size); n = 0
    for x in range(0, im.width, w): part, k = mend(im.crop((x, 0, x + w, im.height))); whole.paste(part, (x, 0)); n += k
    if n: whole.save(root / (name + '.png'), optimize=False)
    print(name, n)
