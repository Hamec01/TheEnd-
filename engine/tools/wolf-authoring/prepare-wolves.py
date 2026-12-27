"""Register and pack existing painted wolf cels. Pillow measures alpha only; FFmpeg edits existing pixels."""
from pathlib import Path
import json,shutil,subprocess,hashlib,math
from PIL import Image

here=Path(__file__).parent
engine=here.parents[1]
out=engine/'assets/chibi-wolves-v1'
pack=Path('D:/asset-composer/artifacts/asset-composer/public/asset-packs/chibi-wolves-v1')
jobs=json.loads((here/'jobs.json').read_text('utf-8'))+[json.loads(p.read_text('utf-8')) for p in sorted(here.glob('job-*.json'))]
assert len(jobs)>=18 and len({(j['color'],j['action']) for j in jobs})==len(jobs)
for directory in [out,out/'sources',out/'frames',pack,pack/'frames']:directory.mkdir(parents=True,exist_ok=True)
def ff(*args):subprocess.run(['ffmpeg','-v','error','-y',*map(str,args)],check=True)
previous=json.loads((out/'manifest.json').read_text('utf-8')) if (out/'manifest.json').exists() else {}
existing={a['id']:a for a in previous.get('animations',[])}
records=[]
for job in jobs:
    color,action=job['color'],job['action'];key='wolf_'+color+'_'+action
    old=existing.get(key)
    if old and all((out/f).exists() and hashlib.sha256((out/f).read_bytes()).hexdigest()==old['sha256'][d] for d,f in old['directions'].items()):
        records.append(old)
        continue
    source=out/'sources'/(color+'-'+action+'.png')
    if source.resolve()!=Path(job['source']).resolve():shutil.copy2(job['source'],source)
    image=Image.open(source);W,H=image.size;assert image.mode=='RGBA'
    # One shared scale for the entire action, never stretch individual frames.
    scale=.92*443.5/(W/4)
    evidence=[]
    for i in range(8):
        left,top=round(i%4*W/4),round(i//4*H/2)
        right,bottom=round((i%4+1)*W/4),round((i//4+1)*H/2)
        alpha=image.getchannel('A').crop((left,top,right,bottom))
        bounds=alpha.point(lambda x:255 if x>24 else 0).getbbox();assert bounds,(key,i)
        x0,y0,x1,y1=bounds
        assert x0>0 and y0>0 and x1<right-left and y1<bottom-top,('source touches a cell edge',key,i,bounds)
        x0=max(0,x0-2);y0=max(0,y0-2);x1=min(right-left,x1+2);y1=min(bottom-top,y1+2)
        width,height=x1-x0,y1-y0;tw,th=round(width*scale),round(height*scale)
        airborne=([0,0,0,14,8,18,0,6][i] if action=='run' else [0,0,7,24,8,0,0,0][i] if action=='attack' else 0)
        px=round(256+(x0-(right-left)/2)*scale);py=336-th-airborne
        assert px>=8 and py>=8 and px+tw<=504 and py+th<=376,(key,i,px,py,tw,th)
        filename=key+'-right-'+str(i)+'.png'
        ff('-i',source,'-vf',f'crop={width}:{height}:{left+x0}:{top+y0},scale={tw}:{th}:flags=lanczos,pad=512:384:{px}:{py}:color=0x00000000','-frames:v','1',out/'frames'/filename)
        ff('-i',out/'frames'/filename,'-vf','hflip','-frames:v','1',out/'frames'/(key+'-left-'+str(i)+'.png'))
        evidence.append(dict(sourceRect=[left+x0,top+y0,width,height],scale=scale,offset=[px,py],airbornePixels=airborne))
        for direction in ['right','left']:shutil.copy2(out/'frames'/(key+'-'+direction+'-'+str(i)+'.png'),pack/'frames'/(key+'-'+direction+'-'+str(i)+'.png'))
    files={}
    for direction in ['right','left']:
        inputs=[]
        for i in range(8):inputs+=['-i',out/'frames'/(key+'-'+direction+'-'+str(i)+'.png')]
        filename=key+'-'+direction+'.png'
        ff(*inputs,'-filter_complex_threads','1','-filter_complex',''.join(f'[{i}:v]' for i in range(8))+'xstack=inputs=8:layout='+'|'.join(f'{i*512}_0' for i in range(8))+':fill=0x00000000[v]','-map','[v]','-frames:v','1',out/filename)
        shutil.copy2(out/filename,pack/filename);files[direction]=filename
    records.append(dict(id=key,color=color,action=action,frames=8,frameWidth=512,frameHeight=384,sourceRects=[[i*512,0,512,384] for i in range(8)],pivot=[256,336],pixelsPerMetre=192,fps=job['fps'],durationMs=8000/job['fps'],loop=job['loop'],holdLast=not job['loop'],directions=files,sha256={d:hashlib.sha256((out/f).read_bytes()).hexdigest() for d,f in files.items()},registration=evidence))
manifest={**previous,**dict(schemaVersion=1,id='chibi-wolves-v1',name='THE END · Волки чиби',status='native-composer-review',mode='built-in image_gen',colors=['grey','black','white'],actions=list(dict.fromkeys(j['action'] for j in jobs)),directions=['right','left'],leftMethod='mirror each complete frame once; preserve time order',frameSize=[512,384],pivot=[256,336],pixelsPerMetre=192,animations=records)}
for root in [out,pack]:(root/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n','utf-8')
(out/'prompts.json').write_text(json.dumps(jobs,ensure_ascii=False,indent=2)+'\n','utf-8')
print('Packed',len(records),'actions;',len(records)*8,'painted cels;',len(records)*2,'directional strips;512x384,pivot256/336. Existing accepted strips retained.')
