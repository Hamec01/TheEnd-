"""Pack original painted animal cels. Pillow measures alpha; FFmpeg crops/scales/mirrors/packs."""
from pathlib import Path
import json,shutil,subprocess,hashlib,statistics,sys
from PIL import Image
sys.stdout.reconfigure(encoding='utf-8')
here=Path(__file__).parent;engine=here.parents[1];out=engine/'assets/chibi-farm-v1'
public=Path('D:/asset-composer/artifacts/asset-composer/public/asset-packs/chibi-farm-v1')
specs=json.loads((here/'species.json').read_text('utf-8'))
selected=sys.argv[1:] or [s['id'] for s in specs]
for d in [out,out/'frames',out/'sources',public,public/'frames']:d.mkdir(parents=True,exist_ok=True)
old=json.loads((out/'manifest.json').read_text('utf-8')) if (out/'manifest.json').exists() else {}
records={a['id']:a for a in old.get('animations',[])};calibration=old.get('calibration',{})
def ff(*args):subprocess.run(['ffmpeg','-v','error','-y',*map(str,args)],check=True)
def bounds(image,i):
    w,h=image.size;x,y=round(i%4*w/4),round(i//4*h/2);x2,y2=round((i%4+1)*w/4),round((i//4+1)*h/2)
    b=image.getchannel('A').crop((x,y,x2,y2)).point(lambda a:255 if a>24 else 0).getbbox()
    assert b and b[0]>0 and b[1]>0 and b[2]<x2-x and b[3]<y2-y,('clipped source',i,b)
    return (x,y,x2,y2),b
for spec in specs:
    beast=spec['id']
    if beast not in selected:continue
    raw_jobs=[json.loads(p.read_text('utf-8')) for p in sorted(here.glob(beast+'-*.json'),key=lambda p:('correction' in p.stem,len(p.stem),p.name))]
    jobs=list({j['action']:j for j in raw_jobs}.values())
    if not jobs:continue
    idle=next(j for j in jobs if j['action']=='idle');im=Image.open(idle['source']);assert im.mode=='RGBA'
    if beast not in calibration:
        boxes=[bounds(im,i)[1] for i in range(8)]
        rw=statistics.median(b[2]-b[0] for b in boxes);rh=statistics.median(b[3]-b[1] for b in boxes)
        scale=min(spec['lengthMetres']*spec['pixelsPerMetre']/rw,spec['heightMetres']*spec['pixelsPerMetre']/rh)
        calibration[beast]=dict(normalizedScale=scale*(im.width/4),sourceIdle=idle['source'],idleMedianBounds=[rw,rh],targetMetres=[spec['lengthMetres'],spec['heightMetres']],method='one fixed camera scale from idle, reused for all actions')
    for action in spec['actions']:
        job=next((j for j in jobs if j['action']==action),None)
        if not job:continue
        key=beast+'_'+action
        source=out/'sources'/(beast+'-'+action+'.png')
        if key in records and source.exists() and hashlib.sha256(source.read_bytes()).digest()==hashlib.sha256(Path(job['source']).read_bytes()).digest():
            record=records[key]
            if all((out/f).exists() and hashlib.sha256((out/f).read_bytes()).hexdigest()==record['sha256'][d] for d,f in record['directions'].items()):continue
        shutil.copy2(job['source'],source);image=Image.open(source);assert image.mode=='RGBA'
        scale=calibration[beast]['normalizedScale']/(image.width/4);evidence=[]
        for i in range(8):
            cell,b=bounds(image,i);x,y,x2,y2=cell;x0,y0,x1,y1=b
            x0=max(0,x0-2);y0=max(0,y0-2);x1=min(x2-x,x1+2);y1=min(y2-y,y1+2)
            w,h=x1-x0,y1-y0;tw,th=round(w*scale),round(h*scale)
            airborne=([0,0,20,0,0,16,0,0][i] if action=='run' else [0,0,8,0,0,0,0,0][i] if action=='walk' and beast=='hare_grey' else 0)
            px=round(256+(x0-(x2-x)/2)*scale);py=336-th-airborne
            assert px>=6 and py>=6 and px+tw<=506 and py+th<=378,('output clips',key,i,px,py,tw,th)
            r=out/'frames'/(key+'-right-'+str(i)+'.png');l=out/'frames'/(key+'-left-'+str(i)+'.png')
            ff('-i',source,'-vf',f'crop={w}:{h}:{x+x0}:{y+y0},scale={tw}:{th}:flags=lanczos,pad=512:384:{px}:{py}:color=0x00000000','-frames:v','1',r)
            ff('-i',r,'-vf','hflip','-frames:v','1',l)
            for f in [r,l]:shutil.copy2(f,public/'frames'/f.name)
            evidence.append(dict(sourceRect=[x+x0,y+y0,w,h],scale=scale,offset=[px,py],airbornePixels=airborne))
        directions={}
        for d in ['right','left']:
            inputs=[]
            for i in range(8):inputs+=['-i',out/'frames'/(key+'-'+d+'-'+str(i)+'.png')]
            file=key+'-'+d+'.png';ff(*inputs,'-filter_complex_threads','1','-filter_complex',''.join(f'[{i}:v]' for i in range(8))+'xstack=inputs=8:layout='+'|'.join(f'{i*512}_0' for i in range(8))+':fill=0x00000000[v]','-map','[v]','-frames:v','1',out/file)
            shutil.copy2(out/file,public/file);directions[d]=file
        records[key]=dict(id=key,beast=beast,color=beast.split('_')[-1],action=action,frames=8,frameWidth=512,frameHeight=384,sourceRects=[[i*512,0,512,384] for i in range(8)],pivot=[256,336],pixelsPerMetre=spec['pixelsPerMetre'],fps=job['fps'],durationMs=8000/job['fps'],loop=job['loop'],holdLast=not job['loop'],directions=directions,sha256={d:hashlib.sha256((out/f).read_bytes()).hexdigest() for d,f in directions.items()},registration=evidence)
        print('Packed',key)
manifest={**old,'schemaVersion':1,'id':'chibi-farm-v1','name':'THE END · Домашние животные чиби','status':'native-composer-review','mode':'built-in image_gen','frameSize':[512,384],'pivot':[256,336],'directions':['right','left'],'leftMethod':'mirror each frame once, preserve time order','species':[s for s in specs if any(a['beast']==s['id'] for a in records.values())],'calibration':calibration,'animations':list(records.values())}
for directory in [out,public]:(directory/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n','utf-8')
jobs=[json.loads(p.read_text('utf-8')) for p in here.glob('*-*.json') if p.name!='species.json']
(out/'prompts.json').write_text(json.dumps(jobs,ensure_ascii=False,indent=2)+'\n','utf-8')
print('Total',len(records),'actions',len(records)*2,'strips')
