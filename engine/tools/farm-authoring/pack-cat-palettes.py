"""Package native palette variants while preserving every accepted base motion."""
from pathlib import Path
from PIL import Image,ImageChops,ImageOps
import json,copy,hashlib,subprocess,shutil,concurrent.futures,os,sys
ffmpeg=shutil.which('ffmpeg')
if not ffmpeg:
    import imageio_ffmpeg
    ffmpeg=imageio_ffmpeg.get_ffmpeg_exe()
engine=Path(__file__).resolve().parents[2];out=Path(sys.argv[1])if len(sys.argv)>1 else engine/'art-reviews/cat-palette-variants';pack=engine/'assets/chibi-farm-v1'
public=Path(os.environ.get('THEEND_ASSET_COMPOSER_ROOT','D:/asset-composer/artifacts/asset-composer'))/'public/asset-packs/chibi-farm-v1'
m=json.loads((pack/'manifest.json').read_text('utf-8'));palette=json.loads((out/'palette.json').read_text('utf-8'));baseId=next(iter(palette.values())).get('baseId','cat_tabby');motions=[a for a in m['animations']if a['beast']==baseId]
base=next(s for s in m['species']if s['id']==baseId);hashes=json.loads((out/'source-hashes.json').read_text('utf-8'));landmarks=json.loads((out/'landmarks.json').read_text('utf-8'))
for path,sha in hashes.items():assert hashlib.sha256(Path(path).read_bytes()).hexdigest()==sha
def mirror(args):
    key,action=args
    subprocess.run([ffmpeg,'-v','error','-y','-framerate','8','-start_number','0','-i',str(out/'frames'/f'{key}_{action}-right-%d.png'),'-vf','hflip','-pix_fmt','rgba','-frames:v','8','-start_number','0',str(out/'frames'/f'{key}_{action}-left-%d.png')],check=True)
with concurrent.futures.ThreadPoolExecutor(max_workers=4)as pool:list(pool.map(mirror,[(key,a['action'])for key in palette for a in motions]))
validation=[]
for key in palette:
    for motion in motions:
        action=motion['action'];pixels=[]
        for i in range(8):
            name=f'{key}_{action}';r=Image.open(out/'frames'/f'{name}-right-{i}.png');l=Image.open(out/'frames'/f'{name}-left-{i}.png');src=Image.open(pack/'frames'/f'{baseId}_{action}-right-{i}.png')
            assert r.size==(512,384) and r.mode=='RGBA';assert ImageOps.mirror(r).tobytes()==l.tobytes()
            diff=ImageChops.difference(src.getchannel('A'),r.getchannel('A')).getbbox()
            if key!='cat_ginger':assert diff is None,(name,i,diff)
            elif diff:
                pt=next(j['earNotch']for j in landmarks if j['id']==key and j['action']==action and j['frame']==i);assert pt
                assert diff[0]>=pt[0]-5 and diff[2]<=pt[0]+4 and diff[1]>=pt[1]-5 and diff[3]<=pt[1]+5,(name,i,diff,pt)
            b=r.getchannel('A').getbbox();assert b and min(b[0],b[1],512-b[2],384-b[3])>=4
            pixels.append(r.tobytes());validation.append(dict(id=key,action=action,frame=i,baseAlphaRetained=diff is None,onlyEarNotch=diff if diff else None,mirror=True))
        if action=='death':assert pixels[5]==pixels[6]==pixels[7]

def strips(args):
    key,action,direction=args;name=f'{key}_{action}-{direction}.png'
    subprocess.run([ffmpeg,'-v','error','-y','-framerate','8','-start_number','0','-i',str(out/'frames'/f'{key}_{action}-{direction}-%d.png'),'-vf','tile=8x1','-frames:v','1',str(out/name)],check=True)
    assert Image.open(out/name).size==(4096,384)
    return name
tasks=[(key,a['action'],d)for key in palette for a in motions for d in ['right','left']]
with concurrent.futures.ThreadPoolExecutor(max_workers=4)as pool:list(pool.map(strips,tasks))

for key,pal in palette.items():
    spec=copy.deepcopy(base);spec.update(id=key,name=pal['name'],variantOf=baseId,colourVariant=True,actions=[a['action']for a in motions],plannedActions=[a['action']for a in motions])
    spec['description']=pal.get('description','Рыжая шерсть, надорванное ухо; исходные движения cat_tabby.' if key=='cat_ginger'else 'Чёрная шерсть, сохранённые жёлтые глаза; исходные движения cat_tabby.')
    m['species']=[s for s in m['species']if s['id']!=key]+[spec]
    m['calibration'][key]={**copy.deepcopy(m['calibration'][baseId]),'method':'exact accepted '+baseId+' frames with native colour transfer','variantOf':baseId}
    for a in motions:
        record=copy.deepcopy(a);record.update(id=key+'_'+a['action'],beast=key,variantOf=a['id'],authoring='native SVG palette transfer; original frame geometry/timing')
        record['directions']={d:f'{key}_{a["action"]}-{d}.png'for d in ['right','left']}
        record['sha256']={d:hashlib.sha256((out/f).read_bytes()).hexdigest()for d,f in record['directions'].items()}
        m['animations']=[x for x in m['animations']if x['id']!=record['id']]+[record]
        for folder in [pack,public]:
            (folder/'frames').mkdir(parents=True,exist_ok=True)
            for f in record['directions'].values():shutil.copy2(out/f,folder/f)
            for i in range(8):
                for d in ['right','left']:
                    name=f'{record["id"]}-{d}-{i}.png';shutil.copy2(out/'frames'/name,folder/'frames'/name)
for folder in [pack,public]:(folder/'manifest.json').write_text(json.dumps(m,ensure_ascii=False,indent=2)+'\n','utf-8')
(out/'validation.json').write_text(json.dumps(dict(baseFramesUnchanged=len(hashes),newSpecies=list(palette),actionsPerSpecies=len(motions),frames=validation),ensure_ascii=False,indent=2)+'\n','utf-8')
print('Packed',len(palette),'palette variants,',len(motions)*len(palette),'actions; all original frames unchanged; HTML unchanged until native review')
