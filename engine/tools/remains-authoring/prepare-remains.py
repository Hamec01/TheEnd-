"""Fit existing painted remains pixels to the requested game canvas."""
from pathlib import Path
import json,shutil,subprocess,hashlib,sys
from PIL import Image
here=Path(__file__).parent;engine=here.parents[1];out=engine/'assets/remains-v1';review=engine/'art-reviews/remains';review.mkdir(parents=True,exist_ok=True);(review/'sources').mkdir(exist_ok=True)
manifest=json.loads((out/'manifest.json').read_text('utf-8'))
ids=sys.argv[1:] or ['bones_human','bones_wolf','bones_hare']
for key in ids:
    jobfile=here/(key+'-correction.json') if (here/(key+'-correction.json')).exists() else here/(key+'.json')
    job=json.loads(jobfile.read_text('utf-8'));source=Path(job['source']);image=Image.open(source);assert image.mode=='RGBA'
    b=image.getchannel('A').point(lambda a:255 if a>16 else 0).getbbox();assert b
    x,y,x2,y2=b;w,h=x2-x,y2-y
    target=job.get('targetWidth',304 if key=='bones_wolf' else 280)
    scale=min(target/w,140/h);tw,th=round(w*scale),round(h*scale);px=round(160-tw/2);py=152-th
    existing=out/(key+'.png');backup=review/('temporary-'+existing.name)
    if existing.exists() and not backup.exists():shutil.copy2(existing,backup)
    subprocess.run(['ffmpeg','-v','error','-y','-i',str(source),'-vf',f'crop={w}:{h}:{x}:{y},scale={tw}:{th}:flags=lanczos,pad=320:192:{px}:{py}:color=0x00000000','-frames:v','1',str(existing)],check=True)
    shutil.copy2(source,review/'sources'/(key+'.png'))
    a=next((a for a in manifest['assets'] if a['id']==key),None)
    if a is None:a={'id':key,'file':key+'.png'};manifest['assets'].append(a)
    a.update(pixelsPerMetre=job['pixelsPerMetre'],pivot=[160,152],frameSize=[320,192],sha256=hashlib.sha256(existing.read_bytes()).hexdigest())
    (review/(key+'-authoring.json')).write_text(json.dumps({**job,'crop':b,'scale':scale,'offset':[px,py]},ensure_ascii=False,indent=2)+'\n','utf-8')
    print('Packed',key,'320x192, support160/152, ppm',job['pixelsPerMetre'])
manifest['note']='Painted old skeletons, transparent background, soft ground shadow. No blood. LEFT mirrors RIGHT.'
(out/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n','utf-8')
