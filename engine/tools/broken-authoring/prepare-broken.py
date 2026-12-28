from pathlib import Path
import json,shutil,hashlib,subprocess,re
from PIL import Image
here=Path(__file__).parent;engine=here.parents[1];out=engine/'assets/matter-fire-v1';review=engine/'art-reviews/broken-props';review.mkdir(parents=True,exist_ok=True)
manifest=json.loads((out/'manifest.json').read_text('utf-8'));records={a['id']:a for a in manifest['assets']}
page=(engine/'docs/materials/index.html').read_text('utf-8')
for path in here.glob('*.json'):
 j=json.loads(path.read_text('utf-8'));key=j['id']
 if not re.search(r'^\[ \] \| '+key+r' \|',page,re.M):continue
 source=Path(j['source']);im=Image.open(source);assert im.mode=='RGBA';b=im.getchannel('A').point(lambda a:255 if a>16 else 0).getbbox();assert b and b[0]>0 and b[1]>0 and b[2]<im.width and b[3]<im.height
 x,y,x2,y2=b;w,h=x2-x,y2-y;scale=248/max(w,h);tw,th=round(w*scale),round(h*scale);file=out/(key+'.png')
 subprocess.run(['ffmpeg','-v','error','-y','-i',str(source),'-vf',f'crop={w}:{h}:{x}:{y},scale={tw}:{th}:flags=lanczos,pad={tw+8}:{th+8}:4:4:color=0x00000000','-frames:v','1',str(file)],check=True)
 shutil.copy2(source,review/(key+'-source.png'))
 records[key]={'id':key,'name':{'bench_broken':'Сломанная скамья','notice_board_broken':'Сломанная доска объявлений','market_cart_broken':'Сломанная повозка'}[key],'group':'broken','file':file.name,'imageWidth':tw+8,'imageHeight':th+8,'sourceRect':[4,4,tw,th],'pivot':[tw/2,th],'composerHeight':45,'worldWidth':2.5,'propKind':'rock','collisionRadius':0,'sha256':hashlib.sha256(file.read_bytes()).hexdigest(),'touchesCanvasEdge':False}
 (review/(key+'-authoring.json')).write_text(json.dumps({**j,'crop':b,'scale':scale},ensure_ascii=False,indent=2)+'\n','utf-8');print('Packed',key,tw+8,th+8)
ordered=[]
for a in manifest['assets']:
 if a['id'] in ['bench_broken','notice_board_broken','market_cart_broken']:continue
 ordered.append(a)
 if a['id']=='barrel_broken':ordered.extend(records[k] for k in ['bench_broken','notice_board_broken','market_cart_broken'] if k in records)
manifest['assets']=ordered;(out/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n','utf-8')
