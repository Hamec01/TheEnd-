"""Pack original generated still art, preserve accepted rows and update the material manifest."""
from pathlib import Path
import json,re,hashlib,subprocess,shutil,sys
from PIL import Image
sys.stdout.reconfigure(encoding='utf-8')
here=Path(__file__).parent;engine=here.parents[1];repo=engine.parent;out=engine/'assets/materials-v1';review=engine/'art-reviews/materials-finish';review.mkdir(parents=True,exist_ok=True);(review/'sources').mkdir(exist_ok=True)
page=engine/'docs/materials/index.html';html=page.read_text('utf-8');data=json.loads(re.search(r'^<script type="application/json" id="data">(.*?)</script>',html,re.M|re.S).group(1))
names={m['id']:m.get('name',m['id']) for m in data.get('materials',[])};potions={m['id']:m.get('name',m['id']) for m in data.get('potions',[])}
updates={};report=[];selected=set(sys.argv[1:])
for path in sorted(here.glob('*.json')):
    j=json.loads(path.read_text('utf-8'));key=j['id']
    if selected and key not in selected:continue
    if not re.search(r'^\[ \] \| '+re.escape(key)+r' \|',page.read_text('utf-8'),re.M):continue
    source=Path(j['source']);image=Image.open(source);assert image.mode=='RGBA' and image.getchannel('A').getextrema()[0]==0,('not transparent',key)
    b=image.getchannel('A').point(lambda a:255 if a>24 else 0).getbbox();assert b,('empty art',key)
    x,y,x2,y2=b;assert x>0 and y>0 and x2<image.width and y2<image.height,('source clipped',key,b)
    w,h=x2-x,y2-y;scale=(j['size']-8)/max(w,h);tw,th=round(w*scale),round(h*scale)
    file=out/(key+'.png');backup=review/('previous-'+key+'.png')
    if file.exists() and not backup.exists():shutil.copy2(file,backup)
    subprocess.run(['ffmpeg','-v','error','-y','-i',str(source),'-vf',f'crop={w}:{h}:{x}:{y},scale={tw}:{th}:flags=lanczos,pad={tw+8}:{th+8}:4:4:color=0x00000000','-frames:v','1',str(file)],check=True)
    shutil.copy2(source,review/'sources'/(key+'.png'))
    prefix,material=key.split('_',1);tree=prefix=='tree';bush=prefix=='bush';world=j['kind']=='мир'
    height=(7 if any(t in j['description'] for t in ['огромн','высок']) else 3 if 'низк' in j['description'] else 5) if tree else 1 if world and prefix in ['node','vein','bush'] else 1.5 if 'высок' in j['description'] else .7 if world else .12
    name=potions.get(material,j['description']) if prefix=='potion' else names.get(material,j['description'])
    updates[key]={'id':key,'name':name,'group':'trees' if tree else 'bushes' if bush else 'materials','file':file.name,'imageWidth':tw+8,'imageHeight':th+8,'sourceRect':[4,4,tw,th],'pivot':[tw/2,th],'composerHeight':round(height*100,3),'worldWidth':round(tw/th*height,3),'propKind':'tree' if tree else 'bush' if bush else 'rock','collisionRadius':0,'sha256':hashlib.sha256(file.read_bytes()).hexdigest(),'touchesCanvasEdge':False}
    report.append({'id':key,'source':j['source'],'crop':b,'scale':scale,'frameSize':[tw+8,th+8],'mode':'built-in image_gen','reviewed':False})
manifest=json.loads((out/'manifest.json').read_text('utf-8'));records={a['id']:a for a in manifest['assets']};records.update(updates);manifest['assets']=list(records.values());(out/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n','utf-8')
old=json.loads((review/'packing.json').read_text('utf-8')) if (review/'packing.json').exists() else []
merged={r['id']:r for r in old};merged.update({r['id']:r for r in report});(review/'packing.json').write_text(json.dumps(list(merged.values()),ensure_ascii=False,indent=2)+'\n','utf-8')
print('Packed',len(updates),'new material assets; checklist unchanged until native review')
