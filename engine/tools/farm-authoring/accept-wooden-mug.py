"""Install the reviewed painted cup, preserving the existing market and HTML rows."""
from pathlib import Path
from PIL import Image
import json,hashlib,re,shutil,sys
assert '--reviewed' in sys.argv,'Review the 64px image and the native Composer fitting first.'
engine=Path(__file__).resolve().parents[2];out=engine/'art-reviews/wooden-mug';pack=engine/'assets/market-v1';source=out/'wooden_mug.png'
im=Image.open(source);b=im.getchannel('A').getbbox();assert im.mode=='RGBA'and im.size==(64,64)and min(b[0],b[1],64-b[2],64-b[3])>=4
sha=hashlib.sha256(source.read_bytes()).hexdigest();packing=json.loads((out/'packing.json').read_text('utf-8'));assert sha==packing['sha256']
target=pack/'wooden_mug.png'
if target.exists():assert target.read_bytes()==source.read_bytes(),'Do not replace an independently completed asset'
m=json.loads((pack/'manifest.json').read_text('utf-8'));before=len(m['assets']);assert not any(a['id']=='wooden_mug'for a in m['assets'])
m['assets'].append(dict(id='wooden_mug',name='Деревянная кружка',file='wooden_mug.png',width=64,height=64,metres=.32,pivot=[32,60],source='engine/tools/farm-authoring/continuation-final-20261229/wooden_mug.png',sha256=sha,temporary=False))
shutil.copy2(source,target);(pack/'manifest.json').write_text(json.dumps(m,ensure_ascii=False,indent=2)+'\n','utf-8')
page=engine/'docs/materials/index.html';text=page.read_text('utf-8')
text,n=re.subn(r'^\[ \] \| wooden_mug \|[^\n]*',lambda match:match[0].replace('[ ]','[x]',1),text,flags=re.M);assert n==1
page.write_text(text,'utf-8')
(out/'accepted.json').write_text(json.dumps(dict(id='wooden_mug',file=target.as_posix(),sha256=sha,artistReviewed=True,authorApprovalPending=True,sourceMode='built-in image_gen',nativeFraming='editable SVG plus native Resvg',nativeFitting='existing chibi rig and existing grip_light_right palm; no new hands',priorMarketEntriesPreserved=before),ensure_ascii=False,indent=2)+'\n','utf-8')
print('Installed and ticked wooden_mug, 64x64 RGBA; existing market assets preserved')
