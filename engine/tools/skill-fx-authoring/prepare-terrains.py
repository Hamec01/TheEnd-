"""Register material edits of the accepted grass FX; only FFmpeg transforms existing art."""
from pathlib import Path
import json,shutil,subprocess,hashlib,sys
from PIL import Image
sys.stdout.reconfigure(encoding='utf-8')
here=Path(__file__).parent;engine=here.parents[1];out=engine/'assets/skill-fx-v1'
def ff(*args):subprocess.run(['ffmpeg','-v','error','-y',*map(str,args)],check=True)
manifest=json.loads((out/'manifest.json').read_text('utf-8'))
for material in sys.argv[1:] or ['soil','sand','stone','snow']:
    review=engine/'art-reviews'/('leap-'+material);review.mkdir(parents=True,exist_ok=True)
    (review/'frames').mkdir(exist_ok=True);(review/'sources').mkdir(exist_ok=True)
    jobs={kind:json.loads((here/f'job-{material}-{kind}.json').read_text('utf-8')) for kind in ['crack','burst']}
    suffix=jobs['crack']['suffix']
    for kind,j in jobs.items():
        shutil.copy2(j['source'],review/'sources'/(material+'-'+kind+'.png'))
        file=out/('ground_'+kind+suffix+'.png');backup=review/('temporary-'+file.name)
        if not backup.exists():shutil.copy2(file,backup)
    ff('-i',jobs['crack']['source'],'-vf','scale=448:448:flags=lanczos','-frames:v','1',out/('ground_crack'+suffix+'.png'))
    image=Image.open(jobs['burst']['source']);w,h=image.size;assert image.mode=='RGBA'
    for i in range(9):
        x,y=round(i%3*w/3),round(i//3*h/3);x2,y2=round((i%3+1)*w/3),round((i//3+1)*h/3)
        ff('-i',jobs['burst']['source'],'-vf',f'crop={x2-x}:{y2-y}:{x}:{y},scale=448:448:flags=lanczos','-frames:v','1',review/'frames'/f'burst-{i:02}.png')
    inputs=[]
    for i in range(9):inputs+=['-i',review/'frames'/f'burst-{i:02}.png']
    ff(*inputs,'-filter_complex_threads','1','-filter_complex',''.join(f'[{i}:v]' for i in range(9))+'xstack=inputs=9:layout='+'|'.join(f'{i*448}_0' for i in range(9))+':fill=0x00000000[v]','-map','[v]','-frames:v','1',out/('ground_burst'+suffix+'.png'))
    report=[]
    for kind in ['crack','burst']:
        key='ground_'+kind+suffix;a=next(a for a in manifest['assets'] if a['id']==key)
        image=Image.open(out/a['file']);assert image.mode=='RGBA' and image.size==(448*a['frames'],448)
        assert a['pivot']==[224,252] and a['radius']==154 and a['fps']==(18 if kind=='burst' else 1)
        bounds=[]
        for i in range(a['frames']):
            alpha=image.getchannel('A').crop((i*448,0,(i+1)*448,448));b=alpha.point(lambda x:255 if x>16 else 0).getbbox()
            if b:assert b[0]>0 and b[1]>0 and b[2]<448 and b[3]<448,(key,i,b)
            bounds.append(b)
        a['sha256']=hashlib.sha256((out/a['file']).read_bytes()).hexdigest();report.append(dict(id=key,bounds=bounds,sha256=a['sha256']))
    (review/'authoring.json').write_text(json.dumps(jobs,ensure_ascii=False,indent=2)+'\n','utf-8')
    (review/'pixel-validation.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n','utf-8')
    print('Packed',material,'448² +4032×448, origin224/252, burst9@18fps')
(out/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n','utf-8')
