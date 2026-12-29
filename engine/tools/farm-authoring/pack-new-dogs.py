"""Pack complete new animal identities at one camera scale, preserving accepted art."""
from pathlib import Path
from PIL import Image
import json,re,statistics,hashlib,copy,subprocess,shutil,concurrent.futures,os,argparse
ffmpeg=shutil.which('ffmpeg')
if not ffmpeg:
    import imageio_ffmpeg
    ffmpeg=imageio_ffmpeg.get_ffmpeg_exe()
parser=argparse.ArgumentParser();parser.add_argument('--species',nargs='+',default=['dog_shepherd','dog_hound']);parser.add_argument('--source',default='continuation-20261229');parser.add_argument('--review',default='farm-continuation-20261229');parser.add_argument('--batch',default='20261229-dogs')
args=parser.parse_args()
engine=Path(__file__).resolve().parents[2];here=Path(__file__).parent/args.source
pack=engine/'assets/chibi-farm-v1';review=engine/'art-reviews'/args.review
public=Path(os.environ.get('THEEND_ASSET_COMPOSER_ROOT','D:/asset-composer/artifacts/asset-composer'))/'public/asset-packs/chibi-farm-v1'
for p in [review,review/'frames']:p.mkdir(parents=True,exist_ok=True)
page=engine/'docs/materials/index.html';html=page.read_text('utf-8');m=json.loads((pack/'manifest.json').read_text('utf-8'))
baseMotions={a['action']:a for a in m['animations']if a['beast']=='dog_mutt'};base=next(s for s in m['species']if s['id']=='dog_mutt')
packing=[];finished=[];pending=[]

def cells(path):
    im=Image.open(path);assert im.mode=='RGBA'and im.getchannel('A').getextrema()[0]==0,('not transparent',str(path))
    result=[]
    for i in range(8):
        x,y=round(i%4*im.width/4),round(i//4*im.height/2);x2,y2=round((i%4+1)*im.width/4),round((i//4+1)*im.height/2)
        cell=im.crop((x,y,x2,y2));b=cell.getchannel('A').point(lambda a:255 if a>24 else 0).getbbox()
        assert b and b[0]>2 and b[1]>2 and b[2]<cell.width-2 and b[3]<cell.height-2,('source clipped',path.name,i,b)
        b=[max(0,b[0]-2),max(0,b[1]-2),min(cell.width,b[2]+2),min(cell.height,b[3]+2)]
        result.append(dict(cellOrigin=[x,y],cellSize=list(cell.size),bounds=b))
    return im.size,result

for key in args.species:
    actions=re.findall(r'^\[[ x]\] \| '+key+r'_(\w+) \|',html,re.M)
    missing=[a for a in actions if not(here/(key+'-'+a+'.png')).exists()or not(here/(key+'-'+a+'.json')).exists()]
    if missing:pending.append(dict(id=key,missing=missing));continue
    if any(re.search(r'^\[x\] \| '+key+'_'+a+r' \|',html,re.M)for a in actions):
        pending.append(dict(id=key,reason='HTML already contains accepted art; preserve it'));continue
    spec=json.loads((here/(key+'-idle.json')).read_text('utf-8'));idleSize,idleCells=cells(here/(key+'-idle.png'))
    rw=statistics.median(c['bounds'][2]-c['bounds'][0]for c in idleCells);rh=statistics.median(c['bounds'][3]-c['bounds'][1]for c in idleCells)
    camera=min(spec['lengthMetres']*spec['pixelsPerMetre']/rw,spec['heightMetres']*spec['pixelsPerMetre']/rh)
    jobs=[];records=[]
    for action in actions:
        meta=json.loads((here/(key+'-'+action+'.json')).read_text('utf-8'));src=here/(key+'-'+action+'.png');size,frames=cells(src);scale=camera*idleSize[0]/size[0]
        assert action in baseMotions
        for i,c in enumerate(frames):
            x,y,x2,y2=c['bounds'];w,h=x2-x,y2-y;tw,th=round(w*scale),round(h*scale)
            px=round(256+(x-c['cellSize'][0]/2)*scale);air=([0,0,14,0,0,12,0,0][i]if action=='run'else 0);py=336-th-air
            assert min(px,py)>=4 and px+tw<=508 and py+th<=380,('output clipped',key,action,i,[px,py,tw,th])
            frame=review/'frames'/f'{key}_{action}-right-{i}.png'
            vf=f'crop={w}:{h}:{x+c["cellOrigin"][0]}:{y+c["cellOrigin"][1]},format=gbrap,premultiply=inplace=1,scale={tw}:{th}:flags=lanczos,unpremultiply=inplace=1,format=rgba,pad=512:384:{px}:{py}:color=0x00000000'
            jobs.append((src,vf,frame));packing.append(dict(id=key,action=action,frame=i,source=src.as_posix(),scale=scale,crop=[x+c['cellOrigin'][0],y+c['cellOrigin'][1],w,h],placement=[px,py,tw,th]))
        a=copy.deepcopy(baseMotions[action]);a.update(id=key+'_'+action,beast=key,pixelsPerMetre=spec['pixelsPerMetre'],authoringBatch=args.batch)
        a.pop('variantOf',None);records.append(a)
    def render(job):
        src,vf,frame=job;subprocess.run([ffmpeg,'-v','error','-y','-i',str(src),'-vf',vf,'-frames:v','1',str(frame)],check=True)
    with concurrent.futures.ThreadPoolExecutor(max_workers=4)as pool:list(pool.map(render,jobs))
    if 'death'in actions:
        for i in [6,7]:shutil.copy2(review/'frames'/f'{key}_death-right-5.png',review/'frames'/f'{key}_death-right-{i}.png')
    def make_strips(a):
        action=a['action']
        subprocess.run([ffmpeg,'-v','error','-y','-framerate','8','-start_number','0','-i',str(review/'frames'/f'{key}_{action}-right-%d.png'),'-vf','hflip','-pix_fmt','rgba','-frames:v','8','-start_number','0',str(review/'frames'/f'{key}_{action}-left-%d.png')],check=True)
        for d in ['right','left']:
            file=f'{key}_{action}-{d}.png'
            subprocess.run([ffmpeg,'-v','error','-y','-framerate','8','-start_number','0','-i',str(review/'frames'/f'{key}_{action}-{d}-%d.png'),'-vf','tile=8x1','-frames:v','1',str(review/file)],check=True)
        return a
    with concurrent.futures.ThreadPoolExecutor(max_workers=4)as pool:list(pool.map(make_strips,records))
    # Register only after every action of this identity passed preparation.
    for a in records:
        a['directions']={d:f'{a["id"]}-{d}.png'for d in ['right','left']};a['sha256']={d:hashlib.sha256((review/f).read_bytes()).hexdigest()for d,f in a['directions'].items()}
        m['animations']=[old for old in m['animations']if old['id']!=a['id']]+[a]
        for folder in [pack,public]:
            (folder/'frames').mkdir(parents=True,exist_ok=True)
            for f in a['directions'].values():shutil.copy2(review/f,folder/f)
            for i in range(8):
                for d in ['right','left']:
                    file=f'{a["id"]}-{d}-{i}.png';shutil.copy2(review/'frames'/file,folder/'frames'/file)
    for folder in [pack,public]:
        (folder/'sources').mkdir(parents=True,exist_ok=True)
        for action in actions:shutil.copy2(here/(key+'-'+action+'.png'),folder/'sources'/(key+'-'+action+'.png'))
    new=copy.deepcopy(base);new.update({k:spec[k]for k in ['id','name','pixelsPerMetre','heightMetres','lengthMetres','kind','description']});new.update(actions=actions,plannedActions=actions,openActions=actions,bones=base['bones']if spec['kind']=='dog'else 'bones_pile',authoringBatch=args.batch)
    m['species']=[s for s in m['species']if s['id']!=key]+[new];m['calibration'][key]=dict(scale=camera,medianSourceBounds=[rw,rh],method='one fixed camera for all actions; normalized by source width')
    finished.append(key)
if finished:
    for folder in [pack,public]:(folder/'manifest.json').write_text(json.dumps(m,ensure_ascii=False,indent=2)+'\n','utf-8')
(review/'packing.json').write_text(json.dumps(dict(prepared=finished,pending=pending,frames=packing),ensure_ascii=False,indent=2)+'\n','utf-8')
print('Prepared:',finished,'Pending:',pending,'HTML unchanged until native review')
