"""Wrap existing painted pixels into seam-edit references; no new painting."""
from pathlib import Path
from PIL import Image
import base64
root=Path(__file__).resolve().parents[2]/'art-reviews/codex-walls/drafts'
for key in ['wall_face','wall_top','stone_foot']:
    source=root/(key+('-guided-v2-20261229.png' if key=='stone_foot' else '-tile-correction-20261229.png'))
    w,h=Image.open(source).size
    uri='data:image/png;base64,'+base64.b64encode(source.read_bytes()).decode()
    xs=[-w//2,w-w//2];ys=[-h//2,h-h//2] if key=='wall_top' else [0]
    svg=f'<svg xmlns="http://www.w3.org/2000/svg" width="{w}" height="{h}" viewBox="0 0 {w} {h}">'
    for x in xs:
        for y in ys:svg+=f'<image href="{uri}" x="{x}" y="{y}" width="{w}" height="{h}"/>'
    svg+='</svg>'
    (root/(key+'-wrapped-guide.svg')).write_text(svg,'utf-8')
print('Created two wrapped seam edit references from original pixels')
