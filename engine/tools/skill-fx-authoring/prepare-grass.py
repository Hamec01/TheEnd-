"""Crop, register and pack existing painted pixels; do not generate artwork in code."""
from pathlib import Path
import json,shutil,subprocess,hashlib,math
from PIL import Image

here=Path(__file__).parent
engine=here.parents[1]
out=engine/'assets/skill-fx-v1'
review=engine/'art-reviews/leap-grass'
review.mkdir(parents=True,exist_ok=True)
jobs=json.loads((here/'grass-prompts.json').read_text('utf-8'))
(review/'sources').mkdir(exist_ok=True)
(review/'frames').mkdir(exist_ok=True)

def ff(*args):subprocess.run(['ffmpeg','-v','error','-y',*map(str,args)],check=True)
for key in ['crack','burst']:
    shutil.copy2(jobs[key]['source'],review/'sources'/('grass-'+key+'.png'))
    old=out/('ground_'+key+'_grass.png')
    backup=review/('temporary-'+old.name)
    if not backup.exists():shutil.copy2(old,backup)

ff('-i',jobs['crack']['source'],'-vf','scale=307:307:flags=lanczos,pad=448:448:70:59:color=0x00000000','-frames:v','1',out/'ground_crack_grass.png')
for index,source in enumerate(jobs['burst']['sourceFrameOrder']):
    x,y=source%3*418,source//3*418
    ff('-i',jobs['burst']['source'],'-vf',f'crop=418:418:{x}:{y},scale=301:301:flags=lanczos,crop=301:300:0:1,pad=448:448:74:0:color=0x00000000','-frames:v','1',review/'frames'/f'burst-{index:02}.png')
inputs=[]
for i in range(9):inputs+=['-i',review/'frames'/f'burst-{i:02}.png']
ff(*inputs,'-filter_complex_threads','1','-filter_complex',''.join(f'[{i}:v]' for i in range(9))+'xstack=inputs=9:layout='+'|'.join(f'{i*448}_0' for i in range(9))+':fill=0x00000000[v]','-map','[v]','-frames:v','1',out/'ground_burst_grass.png')
manifest=json.loads((out/'manifest.json').read_text('utf-8'))
for asset in manifest['assets']:
    if asset['id'] not in ['ground_crack_grass','ground_burst_grass']:continue
    image=Image.open(out/asset['file']);assert image.mode=='RGBA'
    assert image.size==(448*asset['frames'],448)
    assert asset['pivot']==[224,252] and asset['radius']==154
    assert asset['fps']==(18 if asset['frames']==9 else 1)
    for frame in range(asset['frames']):
        alpha=image.getchannel('A').crop((frame*448,0,(frame+1)*448,448))
        bounds=alpha.point(lambda x:255 if x>8 else 0).getbbox()
        assert bounds and bounds[0]>0 and bounds[1]>0 and bounds[2]<448 and bounds[3]<448,(asset['id'],frame,bounds)
    asset['sha256']=hashlib.sha256((out/asset['file']).read_bytes()).hexdigest()
(out/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n','utf-8')
(review/'authoring.json').write_text(json.dumps(jobs,ensure_ascii=False,indent=2)+'\n','utf-8')
print('Grass pair packed:448x448 +4032x448; pivot224,252;9 frames at18fps. Other terrain files untouched.')
