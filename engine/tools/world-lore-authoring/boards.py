"""Diagnostic contact sheets only; game sprites remain unchanged."""
from pathlib import Path
from PIL import Image,ImageDraw,ImageFilter
import json
engine=Path(__file__).resolve().parents[2];out=engine/'art-reviews/world-lore-v1';records=json.loads((out/'packing.json').read_text('utf-8'));folder=out/'boards';folder.mkdir(exist_ok=True)
groups={};alpha=[];index=[]
for r in records:
    prefix=r['id'].split('_')[0];family=prefix if prefix in ['vein','tree','node']else'flora';groups.setdefault(family,[]).append(r)
    im=Image.open(r['png']);a=im.getchannel('A');core=a.point(lambda v:255 if v>128 else 0).filter(ImageFilter.MinFilter(5));hist=a.histogram(mask=core);n=sum(hist);alpha.append(dict(id=r['id'],interiorPixels=n,interiorAlphaAtLeast250=sum(hist[250:])/n if n else None))
for family,items in groups.items():
    cols,cell,perpage=(4,480,8)if family=='tree'else(4,288,12)if family=='flora'else(3,288,12)
    for start in range(0,len(items),perpage):
        batch=items[start:start+perpage];rows=(len(batch)+cols-1)//cols
        for bg,col in [('grass','#5d7837'),('dark','#344037'),('pink','#ac668a')]:
            canvas=Image.new('RGB',(cols*cell,rows*cell),col);d=ImageDraw.Draw(canvas)
            for i,r in enumerate(batch):
                im=Image.open(r['png']);x=i%cols*cell+(cell-im.width)//2;y=(i//cols+1)*cell-12-im.height;canvas.paste(im,(x,y),im);d.text((i%cols*cell+8,i//cols*cell+5),r['id'],fill='white')
            file=folder/f'{family}-{start//perpage+1}-{bg}.jpg';canvas.save(file,quality=95);index.append(dict(file=file.as_posix(),ids=[r['id']for r in batch],background=bg))
(out/'board-index.json').write_text(json.dumps(index,indent=2)+'\n','utf-8');(out/'alpha-diagnostics.json').write_text(json.dumps(alpha,indent=2)+'\n','utf-8');print('Prepared',len(index),'diagnostic sheets for',len(records),'paintings')
