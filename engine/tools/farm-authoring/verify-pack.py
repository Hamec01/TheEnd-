from pathlib import Path
from PIL import Image,ImageOps
import json,hashlib,os
engine=Path(__file__).resolve().parents[2]
p=engine/'assets/chibi-farm-v1';q=Path(os.environ.get('THEEND_ASSET_COMPOSER_ROOT','D:/asset-composer/artifacts/asset-composer'))/'public/asset-packs/chibi-farm-v1'
m=json.loads((p/'manifest.json').read_text('utf-8'));assert (p/'manifest.json').read_bytes()==(q/'manifest.json').read_bytes()
required={'idle','walk','run','eat','sleep','hurt','death'}
report=[]
for s in m['species']:
    actions={a['action'] for a in m['animations'] if a['beast']==s['id']}
    assert required<=actions,(s['id'],required-actions)
    assert set(s['plannedActions'])<=actions,(s['id'],'remaining',set(s['plannedActions'])-actions)
    if s['id'] in ['dog_mutt','cat_tabby','rooster_red']:assert {'attack','guard'}<=actions
for a in m['animations']:
    assert a['frames']==8 and a['frameWidth']==512 and a['frameHeight']==384 and a['pivot']==[256,336]
    for d,f in a['directions'].items():
        b=(p/f).read_bytes();assert b==(q/f).read_bytes();assert hashlib.sha256(b).hexdigest()==a['sha256'][d]
        im=Image.open(p/f);assert im.mode=='RGBA' and im.size==(4096,384)
    pixels=[]
    for i in range(8):
        r=Image.open(p/'frames'/f'{a["id"]}-right-{i}.png');l=Image.open(p/'frames'/f'{a["id"]}-left-{i}.png')
        assert ImageOps.mirror(r).tobytes()==l.tobytes()
        for d in ['right','left']:
            f=f'{a["id"]}-{d}-{i}.png';assert (p/'frames'/f).read_bytes()==(q/'frames'/f).read_bytes()
        b=r.getchannel('A').getbbox();assert b and min(b[0],b[1],512-b[2],384-b[3])>=4,(a['id'],i,b)
        pixels.append(r.tobytes())
    if a['action']=='death':assert pixels[5]==pixels[6]==pixels[7] and not a['loop'] and a['holdLast']
    elif a['action'] in ['idle','walk','run','eat','sleep','guard','sit','alert']:assert a['loop']
    elif a['action'] in ['attack','hurt','voice']:assert not a['loop']
    report.append({'id':a['id'],'hashesAndMirror':True,'margin':True,'uniqueFrames':len(set(pixels))})
out=engine/'art-reviews/farm-actions';out.mkdir(parents=True,exist_ok=True)
(out/'validation.json').write_text(json.dumps(report,indent=2)+'\n','utf-8')
print(len(report),'actions;',len(report)*2,'strips;',len(report)*16,'frames: OK')
