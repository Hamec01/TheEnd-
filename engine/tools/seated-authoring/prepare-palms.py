from pathlib import Path
import sys
if '--activate-draft' not in sys.argv:
 raise SystemExit('Unused alternative only. Active seated hands reuse chibi-hands-v1; run use-existing-palms.py.')
import json,shutil,hashlib,subprocess
from PIL import Image
here=Path(__file__).parent;engine=here.parents[1];j=json.loads((here/'palms.json').read_text('utf-8'));im=Image.open(j['source']);assert im.mode=='RGBA'
public=Path('D:/asset-composer/artifacts/asset-composer/public/asset-packs');hands=public/'chibi-hands-v1';tokens=public/'chibi-tokens-v1';manifest=json.loads((hands/'manifest.json').read_text('utf-8'));records={a['id']:a for a in manifest['assets']}
review=engine/'art-reviews/chibi-seated';review.mkdir(parents=True,exist_ok=True);shutil.copy2(j['source'],review/'palms-source.png')
evidence=[]
for i,palette in enumerate(j['palettes']):
 x,y=round(i%3*im.width/3),round(i//3*im.height/2);x2,y2=round((i%3+1)*im.width/3),round((i//3+1)*im.height/2)
 b=im.getchannel('A').crop((x,y,x2,y2)).point(lambda a:255 if a>24 else 0).getbbox();assert b and b[0]>0 and b[1]>0 and b[2]<x2-x and b[3]<y2-y
 bx,by,bx2,by2=b;w,h=bx2-bx,by2-by;scale=112/max(w,h);tw,th=round(w*scale),round(h*scale)
 right=hands/('lap_'+palette+'_right.png');left=hands/('lap_'+palette+'_left.png')
 subprocess.run(['ffmpeg','-v','error','-y','-i',j['source'],'-vf',f'crop={w}:{h}:{x+bx}:{y+by},scale={tw}:{th}:flags=lanczos,pad=128:128:{(128-tw)//2}:{(128-th)//2}:color=0x00000000','-frames:v','1',str(right)],check=True)
 subprocess.run(['ffmpeg','-v','error','-y','-i',str(right),'-vf','hflip','-frames:v','1',str(left)],check=True)
 shutil.copy2(right,tokens/('seated_palm_'+palette+'.png'))
 for direction,file in [('right',right),('left',left)]:
  key='hand_lap_'+palette+'_'+direction;records[key]={'id':key,'file':file.name,'pose':'lap','poseName':'Ладонь на коленях','usage':'Посадка и покой на скамье','palette':palette,'direction':direction,'imageWidth':128,'imageHeight':128,'wristPivot':[34,26] if direction=='right' else [94,26],'worldWidth':.44,'sha256':hashlib.sha256(file.read_bytes()).hexdigest()}
 evidence.append({'palette':palette,'sourceRect':[x+bx,y+by,w,h],'scale':scale})
manifest['assets']=list(records.values());manifest['poses']=[p for p in manifest['poses'] if p['id']!='lap']+[{'id':'lap','name':'Ладони на коленях','usage':'Сидит'}];(hands/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n','utf-8')
target=engine/'assets/chibi-hands-v1';target.mkdir(parents=True,exist_ok=True)
for file in hands.glob('lap_*.png'):shutil.copy2(file,target/file.name)
existing=json.loads((target/'manifest.json').read_text('utf-8'));existing['assets']=[a for a in existing['assets'] if a['pose']!='lap']+[a for a in manifest['assets'] if a['pose']=='lap'];existing['poses']=[p for p in existing['poses'] if p['id']!='lap']+[p for p in manifest['poses'] if p['id']=='lap'];(target/'manifest.json').write_text(json.dumps(existing,ensure_ascii=False,indent=2)+'\n','utf-8')
(review/'palms-packing.json').write_text(json.dumps(evidence,indent=2)+'\n','utf-8');print('Packed six palms, both profiles')
