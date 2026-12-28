from pathlib import Path
import json,sys
from PIL import Image
here=Path(__file__).parent
jobs={}
for path in sorted(here.glob('*-*.json'),key=lambda p:('correction' in p.stem,len(p.stem),p.name)):
    j=json.loads(path.read_text('utf-8'));jobs[(j['beast'],j['action'])]=j
bad=[]
for (beast,action),j in jobs.items():
    image=Image.open(j['source']);w,h=image.size
    for i in range(8):
        x,y=round(i%4*w/4),round(i//4*h/2);x2,y2=round((i%4+1)*w/4),round((i//4+1)*h/2)
        b=image.getchannel('A').crop((x,y,x2,y2)).point(lambda a:255 if a>24 else 0).getbbox()
        if not b or b[0]<=0 or b[1]<=0 or b[2]>=x2-x or b[3]>=y2-y:
            bad.append(dict(beast=beast,action=action,frame=i,bounds=b,source=j['source']))
out=here.parents[1]/'art-reviews/beast-source-validation.json';out.write_text(json.dumps({'actions':len(jobs),'clipped':bad},indent=2)+'\n','utf-8')
print('Source actions:',len(jobs),'clipped cells:',len(bad))
for b in bad:print(b['beast'],b['action'],b['frame'],b['bounds'])
