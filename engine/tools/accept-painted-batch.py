"""Mark only reviewed, present assets in the artist checklist. Preserve every other line."""
from pathlib import Path
import json,re,hashlib,sys,shutil,subprocess
from PIL import Image,ImageChops
engine=Path(__file__).resolve().parents[1];repo=engine.parent
page=engine/'docs/materials/index.html';text=page.read_text('utf-8');kind=sys.argv[1];files={}
if kind=='fx':
    manifest=json.loads((engine/'assets/skill-fx-v1/manifest.json').read_text('utf-8'))
    for a in manifest['assets']:
        if a['id'] not in ['ground_'+k+s for k in ['crack','burst'] for s in ['','_sand','_stone','_snow']]:continue
        file=engine/'assets/skill-fx-v1'/a['file'];assert hashlib.sha256(file.read_bytes()).hexdigest()==a['sha256'];files[a['id']]=file
    assert len(files)==8
elif kind=='remains':
    for key in sys.argv[2:]:
        file=engine/'assets/remains-v1'/(key+'.png');im=Image.open(file);assert im.mode=='RGBA' and im.size==(320,192);files[key]=file
elif kind=='pictures':
    for folder in ['matter-fire-v1','materials-v1']:
        out=engine/'assets'/folder;m=json.loads((out/'manifest.json').read_text('utf-8'))
        for a in m['assets']:
            if a['id'] not in sys.argv[2:]:continue
            file=out/a['file'];assert hashlib.sha256(file.read_bytes()).hexdigest()==a['sha256'];im=Image.open(file);assert im.mode=='RGBA'
            b=im.getchannel('A').point(lambda a:255 if a>24 else 0).getbbox();assert b and b[0]>0 and b[1]>0 and b[2]<im.width and b[3]<im.height
            files[a['id']]=file
    assert set(files)==set(sys.argv[2:])
elif kind=='beast':
    beast=sys.argv[2];out=engine/'assets/chibi-beasts-v1';m=json.loads((out/'manifest.json').read_text('utf-8'));spec=next(s for s in m['species'] if s['id']==beast)
    animations=[a for a in m['animations'] if a['beast']==beast];assert {a['action'] for a in animations}==set(spec['actions'])
    validation=[]
    for a in animations:
        for d,f in a['directions'].items():
            file=out/f;assert hashlib.sha256(file.read_bytes()).hexdigest()==a['sha256'][d];im=Image.open(file);assert im.mode=='RGBA' and im.size==(4096,384)
        for i in range(8):
            r=Image.open(out/'frames'/(a['id']+'-right-'+str(i)+'.png'));l=Image.open(out/'frames'/(a['id']+'-left-'+str(i)+'.png'))
            assert r.transpose(Image.Transpose.FLIP_LEFT_RIGHT).tobytes()==l.tobytes(),('RGBA mirror mismatch',a['id'],i)
            b=r.getchannel('A').point(lambda a:255 if a>24 else 0).getbbox();assert b and b[0]>0 and b[1]>0 and b[2]<512 and b[3]<384
            validation.append(dict(id=a['id'],frame=i,bounds=b))
        files[a['id']]=out/a['directions']['right']
    m.setdefault('reviewedSpecies',[])
    if beast not in m['reviewedSpecies']:m['reviewedSpecies'].append(beast)
    m['status']='native-composer-reviewed' if len(m['reviewedSpecies'])==6 else 'native-composer-review-in-progress'
    for directory in [out,Path('D:/asset-composer/artifacts/asset-composer/public/asset-packs/chibi-beasts-v1')]:
        (directory/'manifest.json').write_text(json.dumps(m,ensure_ascii=False,indent=2)+'\n','utf-8')
    folder=engine/'art-reviews'/beast
    assert (folder/'asset-composer-project.json').exists() and (folder/'validation.json').exists()
    (folder/'pixel-validation.json').write_text(json.dumps(validation,indent=2)+'\n','utf-8')
    subprocess.run(['ffmpeg','-v','error','-y','-framerate','24','-i',str(folder/'motion/%03d.png'),'-c:v','libwebp_anim','-quality','83','-loop','0',str(folder/'preview.webp')],check=True)
    bones=spec['bones'];file=engine/'assets/remains-v1'/(bones+'.png');assert file.exists();files[bones]=file
for key,file in files.items():
    path=file.relative_to(repo).as_posix();pattern=r'^\[ \] \| '+re.escape(key)+r' \|[^\n]*';match=re.search(pattern,text,re.M)
    if not match:
        assert re.search(r'^\[x\] \| '+re.escape(key)+r' \|',text,re.M),('missing row',key)
        continue
    text=text[:match.start()]+match[0].rstrip('\r').replace('[ ]','[x]',1)+' | '+path+text[match.end():]
page.write_text(text,'utf-8')
print('Marked',len(files),'reviewed checklist rows:',','.join(files))
