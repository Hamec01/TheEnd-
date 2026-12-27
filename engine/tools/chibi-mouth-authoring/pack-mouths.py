"""Prepare painted generated cels for native Composer. Pillow only measures alpha; ffmpeg crops/scales/packs existing pixels."""
from pathlib import Path
import json,shutil,subprocess,math
from PIL import Image

here=Path(__file__).parent
out=here.parents[1]/'assets/chibi-mouths-v1'
pack=Path('D:/asset-composer/artifacts/asset-composer/public/asset-packs/chibi-tokens-v1')
out.mkdir(parents=True,exist_ok=True);(out/'sources').mkdir(exist_ok=True);(out/'frames').mkdir(exist_ok=True)
jobs=json.loads((here/'jobs.json').read_text(encoding='utf-8'))
poses=['rest','m','a','e','o','f','clench','shout','surprise','gasp','pain','disgust']
widths=[25,24,24,27,15,23,27,27,13,18,26,25]
anchors=[.45,.45,.18,.28,.20,.40,.22,.18,.20,.15,.28,.32]
atlases=json.loads((pack/'atlases.json').read_text(encoding='utf-8'));models=[];evidence=[]
def ff(*args):subprocess.run(['ffmpeg','-v','error','-y',*map(str,args)],check=True)
for job in jobs:
 src=Path(job['source']);original=out/'sources'/('mouth_'+job['id']+'.png');shutil.copy2(src,original)
 im=Image.open(original);W,H=im.size;assert im.mode=='RGBA'
 key='mouth_'+job['id'];cells=[]
 for i,pose in enumerate(poses):
  col,row=i%4,i//4;left,top=round(col*W/4),round(row*H/3);right,bottom=round((col+1)*W/4),round((row+1)*H/3)
  alpha=im.getchannel('A').crop((left,top,right,bottom));box=alpha.point(lambda x:255 if x>20 else 0).getbbox();assert box,(job['id'],pose)
  x0,y0,x1,y1=box;x0=max(0,x0-2);y0=max(0,y0-2);x1=min(right-left,x1+2);y1=min(bottom-top,y1+2)
  bw,bh=x1-x0,y1-y0;tw=round(widths[i]*job.get('factor',1)*192/36);th=max(7,round(tw*bh/bw))
  if th>88:tw=round(tw*88/th);th=88
  px=round(96-tw/2);py=round(44-anchors[i]*th)
  target=out/'frames'/(key+'_'+pose+'.png')
  ff('-i',original,'-vf',f'crop={bw}:{bh}:{left+x0}:{top+y0},scale={tw}:{th}:flags=lanczos,pad=192:128:{px}:{py}:color=0x00000000','-frames:v','1',target)
  cells.append(target);evidence.append(dict(style=key,pose=pose,sourceRect=[left+x0,top+y0,bw,bh],size=[192,128],anchor=[96,44]))
 args=[]
 for cell in cells:args+=['-i',cell]
 ff(*args,'-filter_complex',''.join(f'[{i}:v]' for i in range(12))+'xstack=inputs=12:layout='+'|'.join(f'{i%4*192}_{i//4*128}' for i in range(12))+':fill=0x00000000[v]','-map','[v]','-frames:v','1',pack/(key+'.png'))
 shutil.copy2(pack/(key+'.png'),out/(key+'.png'))
 atlases[key]=dict(file=key+'.png',width=768,height=384,rects=[[i%4*192,i//4*128,192,128] for i in range(12)])
 models.append(dict(id=key,name=job['name'],atlas=key,index=0,slot='token_mouth',bone='head',category='face',width=36,height=24,x=12,y=-24))
(pack/'atlases.json').write_text(json.dumps(atlases,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
(pack/'mouths-v1.json').write_text(json.dumps(models,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
(out/'manifest.json').write_text(json.dumps(dict(id='chibi-mouths-v1',mode='built-in image_gen + native Composer',styles=models,poses=poses,frames=evidence),ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
(out/'prompts.json').write_text(json.dumps(jobs,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
print('Prepared',len(models),'mouth styles,',len(evidence),'painted cels')
