"""Checks cut-out pictures before they go into a pack: pale rim (leftover of a white background), holes inside, dirt around, size.
Usage: python check-sprite-edges.py <folder or file.png ...> [--long 1024] [--sheet out.png]
--long: the longer side must have at least this many points. --sheet: every picture on grass green, dark and magenta, to look at.
Exit code 1 when a picture fails. Reads only; pictures stay as they are."""
import argparse, sys
from pathlib import Path
import numpy as np
from PIL import Image


def steps(mask, limit):
    """How many points deep each point lies inside the mask, up to limit."""
    depth, left = np.zeros(mask.shape, int), mask.copy()
    for _ in range(limit):
        depth += left
        p = np.pad(left, 1)
        left = left & p[:-2, 1:-1] & p[2:, 1:-1] & p[1:-1, :-2] & p[1:-1, 2:]
    return depth


def look(path, long_side):
    a = np.asarray(Image.open(path).convert('RGBA')).astype(float); alpha = a[..., 3]; light = a[..., :3] @ [.299, .587, .114]
    problems = []
    if (alpha > 8).sum() == 0: return ['пустая картинка'], {}
    body = alpha >= 128; unit = max(1, round(max(body.shape) / 400))  # a point of a 400 px picture
    depth = steps(body, unit * 8)
    rim, inside = (depth >= 1) & (depth <= unit), depth >= unit * 6
    ratio = light[rim].mean() / max(1, light[inside].mean()) if inside.any() else 0
    holes = float((alpha[inside] < 235).mean()) if inside.any() else 0
    near = body.copy()
    for _ in range(unit * 3):
        p = np.pad(near, 1); near = near | p[:-2, 1:-1] | p[2:, 1:-1] | p[1:-1, :-2] | p[1:-1, 2:]
    dirt = float(((alpha > 4) & ~near).sum() / body.sum())
    edge = np.concatenate([alpha[0], alpha[-1], alpha[:, 0], alpha[:, -1]]).max()
    if ratio > 1.1: problems.append(f'светлая кайма: край в {ratio:.2f} раза светлее середины')
    if holes > .02: problems.append(f'просвечивает внутри: {holes:.0%} точек')
    if dirt > .002: problems.append(f'грязь или ореол вокруг: {dirt:.1%}')
    if edge > 24: problems.append('рисунок касается края картинки')
    if long_side and max(body.shape) < long_side: problems.append(f'мелко: {max(body.shape)} точек, нужно от {long_side}')
    return problems, {'rim': ratio, 'holes': holes, 'dirt': dirt}


def main():
    sys.stdout.reconfigure(encoding='utf-8')
    p = argparse.ArgumentParser(); p.add_argument('paths', nargs='+'); p.add_argument('--long', type=int, default=0); p.add_argument('--sheet'); o = p.parse_args()
    files = [f for s in o.paths for f in (sorted(Path(s).glob('*.png')) if Path(s).is_dir() else [Path(s)])]; bad = 0
    for f in files:
        problems, n = look(f, o.long); bad += bool(problems)
        print(f"{'ПЛОХО' if problems else 'ok   '} {f.stem:28} " + (f"край {n['rim']:.2f}  дыры {n['holes']:.1%}  грязь {n['dirt']:.2%}  " if n else '') + '; '.join(problems))
    print(f'{len(files) - bad} из {len(files)} годны')
    if o.sheet:
        cell = 360; sheet = Image.new('RGB', (cell * 3, cell * len(files)))
        for i, f in enumerate(files):
            im = Image.open(f).convert('RGBA'); im.thumbnail((cell - 16, cell - 16), Image.LANCZOS)
            for k, color in enumerate([(86, 120, 30), (24, 26, 32), (255, 0, 255)]):
                sheet.paste(color, (k * cell, i * cell, (k + 1) * cell, (i + 1) * cell)); sheet.paste(im, (k * cell + 8, i * cell + 8), im)
        sheet.save(o.sheet)
    return 1 if bad else 0


if __name__ == '__main__': sys.exit(main())
