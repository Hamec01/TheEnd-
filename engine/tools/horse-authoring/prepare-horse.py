from pathlib import Path
import json,shutil,subprocess,hashlib
from PIL import Image
here=Path(__file__).parent;engine=here.parents[1];out=engine/'assets/horse-rig-v1';public=Path('D:/asset-composer/artifacts/asset-composer/public/asset-packs/horse-rig-v1');review=engine/'art-reviews/horse-prototype'
for d in [out,out/'parts',public,public/'parts',review,review/'sources']:d.mkdir(parents=True,exist_ok=True)
parts={}
for name in ['body','face','legs','tail']:
 j=json.loads((here/(name+'.json')).read_text('utf-8'));image=Image.open(j['source']);assert image.mode=='RGBA';shutil.copy2(j['source'],review/'sources'/(name+'.png'))
 for i,key in enumerate(j['parts']):
  x,y=round(i%j['columns']*image.width/j['columns']),round(i//j['columns']*image.height/j['rows']);x2,y2=round((i%j['columns']+1)*image.width/j['columns']),round((i//j['columns']+1)*image.height/j['rows'])
  b=image.getchannel('A').crop((x,y,x2,y2)).point(lambda a:255 if a>24 else 0).getbbox();assert b and b[0]>0 and b[1]>0 and b[2]<x2-x and b[3]<y2-y,(key,b)
  bx,by,bx2,by2=b;bx=max(0,bx-2);by=max(0,by-2);bx2=min(x2-x,bx2+2);by2=min(y2-y,by2+2);w,h=bx2-bx,by2-by
  file=out/'parts'/(key+'.png');subprocess.run(['ffmpeg','-v','error','-y','-i',j['source'],'-vf',f'crop={w}:{h}:{x+bx}:{y+by}','-frames:v','1',str(file)],check=True);shutil.copy2(file,public/'parts'/file.name)
  parts[key]={'file':'parts/'+file.name,'width':w,'height':h,'sha256':hashlib.sha256(file.read_bytes()).hexdigest(),'sourceRect':[x+bx,y+by,w,h]}
m={'schemaVersion':1,'id':'horse-rig-v1','name':'THE END · Horse prototype','status':'prototype-pending-native-review','mode':'segmented-native-composer','unitsPerMetre':100,'looks':['horse_common_bay'],'parts':parts,'directions':['right','left'],'leftMethod':'single root mirror'}
for d in [out,public]:(d/'parts.json').write_text(json.dumps(m,ensure_ascii=False,indent=2)+'\n','utf-8')
print('Packed',len(parts),'independent painted horse parts')
