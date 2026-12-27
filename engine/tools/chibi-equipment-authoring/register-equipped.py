from pathlib import Path
import json,sys,shutil
from PIL import Image
v=Path(__file__).parent
p=Path('D:/asset-composer/artifacts/asset-composer/public/asset-packs/chibi-tokens-v1')
e=Path('D:/TheEnd/engine/assets/chibi-equipment-v1')
t=json.loads(Path(sys.argv[1]).read_text(encoding='utf-8-sig'))[0]
id,name,kind,detail,height,gx,gy,ref=t['job']
key='materials_'+id.removeprefix('item_')
f=e/(id+'.png');w,h=Image.open(f).size
atlas=json.loads((p/'atlases.json').read_bytes())
meta=json.loads((p/'materials-equipment-v1.json').read_bytes())
assert key not in atlas
atlas[key]=dict(file=key+'.png',width=w,height=h,rects=[[4,4,w-8,h-8]])
shutil.copy2(f,p/(key+'.png'))
width=height*(w-8)/(h-8)
slots=dict(main=('token_main','token_weapon','weapon_main'),off=('token_off','token_offhand','shield'),projectile=('token_projectile','token_arrow','weapon_main'),head=('token_headgear','head','head_cover'),torso=('token_torso','chest','torso'),lower=('token_lower','chest','legs'),gloves=('token_gloves','token_weapon','hands'))
slot,bone,cat=slots[kind]
x=(.5-gx)*width;y=(.5-gy)*height
if kind=='torso':width=130;y=0
if kind=='head':width=150;height=151;y=-72
if kind=='off':x=0;y=0
if kind=='lower':width=120;y=29
meta.append(dict(id=key,name=name+' · материалы',atlas=key,index=0,slot=slot,bone=bone,category=cat,width=width,height=height,x=x,y=y))
(p/'atlases.json').write_text(json.dumps(atlas,ensure_ascii=False,indent=2)+'\n',encoding='utf8')
(p/'materials-equipment-v1.json').write_text(json.dumps(meta,ensure_ascii=False,indent=2)+'\n',encoding='utf8')
print('Registered',key,slot,width,height)
