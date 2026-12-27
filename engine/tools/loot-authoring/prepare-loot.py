from pathlib import Path
import json,shutil,hashlib,subprocess
from PIL import Image
here=Path(__file__).parent;engine=here.parents[1];out=engine/'assets/materials-v1';review=engine/'art-reviews/beast-loot';review.mkdir(parents=True,exist_ok=True);(review/'sources').mkdir(exist_ok=True)
manifest=json.loads((out/'manifest.json').read_text('utf-8'));records={a['id']:a for a in manifest['assets']}
for path in sorted(here.glob('icon_*.json')):
    j=json.loads(path.read_text('utf-8'));key=j['id'];source=Path(j['source']);image=Image.open(source);assert image.mode=='RGBA'
    b=image.getchannel('A').point(lambda a:255 if a>16 else 0).getbbox();assert b
    x,y,x2,y2=b;w,h=x2-x,y2-y;scale=120/max(w,h);tw,th=round(w*scale),round(h*scale)
    file=out/(key+'.png')
    subprocess.run(['ffmpeg','-v','error','-y','-i',str(source),'-vf',f'crop={w}:{h}:{x}:{y},scale={tw}:{th}:flags=lanczos,pad={tw+8}:{th+8}:4:4:color=0x00000000','-frames:v','1',str(file)],check=True)
    shutil.copy2(source,review/'sources'/(key+'.png'))
    records[key]={'id':key,'name':j['name'],'group':'materials','file':file.name,'imageWidth':tw+8,'imageHeight':th+8,'sourceRect':[4,4,tw,th],'pivot':[tw/2,th],'composerHeight':12,'worldWidth':.12,'propKind':'rock','collisionRadius':0,'sha256':hashlib.sha256(file.read_bytes()).hexdigest(),'touchesCanvasEdge':False}
    (review/(key+'-authoring.json')).write_text(json.dumps({**j,'crop':b,'scale':scale},ensure_ascii=False,indent=2)+'\n','utf-8')
    print('Packed',key,tw+8,th+8)
manifest['assets']=list(records.values());(out/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n','utf-8')
