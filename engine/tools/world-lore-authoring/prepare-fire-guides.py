"""Spatial guides only: existing painting, unmodified, on canonical cells."""
from pathlib import Path
from PIL import Image
import base64,json,subprocess
engine=Path(__file__).resolve().parents[2];out=engine/'art-reviews/world-lore-v1/fire-authoring';out.mkdir(exist_ok=True)
src=out.parent/'drafts/tree_feralas_dance.png';im=Image.open(src);w,h=im.size
a=im.getchannel('A');b=a.point(lambda v:255 if v>128 else 0).getbbox();xs=[]
for y in range(b[3]-3,b[3]):xs.extend(x for x in range(w)if a.getpixel((x,y))>128)
baseX=(min(xs)+max(xs))/2;baseY=b[3];dx=225-baseX;dy=446-baseY
uri='data:image/png;base64,'+base64.b64encode(src.read_bytes()).decode()
jobs=[]
for name,n in [('reference-square',1),('reference-eight',8)]:
 W,H=(450,450)if n==1 else(1800,900)
 art=''.join(f'<image href="{uri}" x="{i%4*450+dx}" y="{i//4*450+dy}" width="{w}" height="{h}"/>'for i in range(n))
 svg=out/(name+'.svg');svg.write_text(f'<svg xmlns="http://www.w3.org/2000/svg" width="{W}" height="{H}">{art}</svg>','utf-8');jobs.append(dict(id=name,svg=svg.as_posix(),png=(out/(name+'.png')).as_posix()))
(out/'packing.json').write_text(json.dumps(jobs,indent=2)+'\n','utf-8');(out/'reference-placement.json').write_text(json.dumps(dict(cellSize=[450,450],pivot=[225,446],staticPng=src.as_posix(),staticOffset=[dx,dy]),indent=2)+'\n','utf-8')
subprocess.run(['node',str(Path(__file__).with_name('render.mjs')),str(out)],check=True)
