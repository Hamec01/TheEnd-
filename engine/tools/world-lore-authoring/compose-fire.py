"""Native SVG composition: painted trunk plus the game's existing flame cels."""
from pathlib import Path
from PIL import Image,ImageOps
import argparse,base64,json,hashlib,subprocess,copy,shutil
engine=Path(__file__).resolve().parents[2];here=Path(__file__).parent;out=engine/'art-reviews/world-lore-v1/fire-authoring/composition';out.mkdir(parents=True,exist_ok=True)
parser=argparse.ArgumentParser();parser.add_argument('--install',choices=['A','B']);args=parser.parse_args()
def uri(p):return'data:image/png;base64,'+base64.b64encode(p.read_bytes()).decode()
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def save(p,v):p.write_text(json.dumps(v,ensure_ascii=False,indent=2)+'\n','utf-8')
trunk=out.parent/'trunk-source.png';im=Image.open(trunk);alpha=im.getchannel('A');b=alpha.getbbox();solid=alpha.point(lambda v:255 if v>128 else 0).getbbox();xs=[]
for y in range(solid[3]-3,solid[3]):xs.extend(x for x in range(im.width)if alpha.getpixel((x,y))>128)
scale=450/max(im.size);dx=225-(min(xs)+max(xs))/2*scale;dy=445-b[3]*scale
wood=f'<image href="{uri(trunk)}" x="{dx}" y="{dy}" width="{im.width*scale}" height="{im.height*scale}"/>'
small=engine/'assets/matter-fire-v1/flame_small.png';big=engine/'assets/matter-fire-v1/flame_big.png'
defs=f'<defs><image id="small" href="{uri(small)}" width="1024" height="128"/><image id="big" href="{uri(big)}" width="2048" height="256"/></defs>'
# x/y are branch anchors; widths/heights/rotation are native layer transforms.
large=[(258,112,120,125,-8,0),(212,150,124,130,-22,3),(292,168,130,128,18,6),(166,197,140,132,-30,1),(327,213,132,125,24,4),(122,245,140,120,-32,7),(231,239,145,140,-2,2),(306,261,140,118,22,5),(120,287,145,118,-18,4),(176,283,130,115,-10,0),(270,285,146,118,12,6),(348,285,140,115,24,2)]
tips=[(261,92,112,112,-4,0),(222,130,115,115,-18,2),(298,157,110,110,20,5),(180,181,125,125,-25,7),(329,207,110,110,23,1),(108,240,115,115,-28,3),(220,229,125,125,-5,4),(308,255,110,110,20,6),(112,281,110,110,-24,0),(165,278,120,120,-15,3),(272,277,125,125,18,5),(355,278,110,110,23,7),(145,227,110,110,-20,2),(286,204,120,120,12,4),(209,188,115,115,-8,1),(350,243,100,100,22,6)]
def flame(frame,variant):
    result=[]
    layers=[('big',large)]if variant=='A'else[('big',large[::2]),('small',tips)]
    for kind,spots in layers:
        cell,pivot=(256,252)if kind=='big'else(128,124)
        for x,y,w,h,angle,phase in spots:
            i=(frame+phase)%8
            result.append(f'<g transform="translate({x} {y}) rotate({angle})"><svg x="{-w/2}" y="{-pivot/cell*h}" width="{w}" height="{h}" viewBox="0 0 {cell} {cell}" overflow="hidden"><use href="#{kind}" x="{-i*cell}"/></svg></g>')
    return''.join(result)
def svg(art,overscan=False):return f'<svg xmlns="http://www.w3.org/2000/svg" width="{650 if overscan else 450}" height="{650 if overscan else 450}" viewBox="{-100 if overscan else 0} {-100 if overscan else 0} {650 if overscan else 450} {650 if overscan else 450}">{defs}{art}</svg>'
jobs=[]
def add(name,art,over=False):
    path=out/(name+'.svg');path.write_text(svg(art,over),'utf-8');jobs.append(dict(id=name,svg=path.as_posix(),png=(out/(name+'.png')).as_posix()))
add('trunk',wood)
for variant in ['A','B']:
    for i in range(8):add(f'overscan-{variant}-{i}',flame(i,variant),True)
save(out/'packing.json',jobs);subprocess.run(['node',str(here/'render.mjs'),str(out)],check=True)
fits={}
for variant in ['A','B']:
    boxes=[Image.open(out/f'overscan-{variant}-{i}.png').getchannel('A').getbbox()for i in range(8)]
    lo=min(b[0]for b in boxes)-100;hi=max(b[2]for b in boxes)-100;top=min(b[1]for b in boxes)-100
    s=min(1,438/(hi-lo));left=225+s*(lo-225);right=225+s*(hi-225);tx=max(6-left,min(0,444-right));ty=max(0,6-(200+s*(top-200)))
    fits[variant]=dict(scale=s,translate=[tx,ty])
    for i in range(8):
        art=f'<g transform="translate({tx} {ty}) translate(225 200) scale({s}) translate(-225 -200)">{flame(i,variant)}</g>'
        add(f'flames-{variant}-{i}',art);add(f'composite-{variant}-{i}',art+wood)
save(out/'packing.json',jobs);save(out/'placement.json',dict(pivot=[225,446],trunkTransform=[scale,dx,dy],flameFits=fits,large=large,small=tips,sources={str(big):sha(big),str(small):sha(small),str(trunk):sha(trunk)}));subprocess.run(['node',str(here/'render.mjs'),str(out)],check=True)
for variant in ['A','B']:
    for i in range(8):
        for kind in ['flames','composite']:
            im=Image.open(out/f'{kind}-{variant}-{i}.png');b=im.getchannel('A').getbbox();assert b and min(b[0],b[1],450-b[2],450-b[3])>=4,(variant,kind,i,b)
print('Native flame compositions prepared: A and B, eight fixed-camera frames each')
if args.install:
    v=args.install;pack=engine/'assets/materials-v1';basefile=pack/'tree_feralas_dance_trunk.png';shutil.copy2(out/'trunk.png',basefile)
    frames=[]
    for i in range(8):frames.append(Image.open(out/f'flames-{v}-{i}.png'))
    sheet=Image.new('RGBA',(3600,450))
    for i,im in enumerate(frames):sheet.paste(im,(450*i,0))
    firefile=pack/'tree_feralas_dance_flames.png';sheet.save(firefile)
    manifest=dict(schemaVersion=1,id='tree_feralas_dance',frameWidth=450,frameHeight=450,frames=8,fps=16,loop=True,layout='horizontal',pivot=[225,446],baseFile=basefile.name,overlayFile=firefile.name,overlayLayer='behind-wood',sha256={basefile.name:sha(basefile),firefile.name:sha(firefile)},authoring='Native SVG composition of generated painted wood and existing matter-fire-v1 flame cels; fixed phase offsets, no procedural painting')
    save(pack/'tree_feralas_dance.animation.json',manifest)
    source=engine/'art-reviews/world-lore-v1/sources/tree_feralas_dance.png';backup=out.parent/'initial-tree-source.png'
    if not backup.exists():shutil.copy2(source,backup)
    shutil.copy2(out/f'composite-{v}-0.png',source)
    job=here/'tree_feralas_dance.json';j=json.loads(job.read_text('utf-8'));j.update(nativeComposition=True,preserveCanvas=True,pivotPixels=[225,446],compositionManifest=(pack/'tree_feralas_dance.animation.json').as_posix(),compositionVariant=v);save(job,j)
    # A portable native animation project, with separately editable wood/fire.
    old=json.loads((engine/'art-reviews/farm-current/native/asset-composer-project.json').read_text('utf-8'));p=copy.deepcopy(old);t=copy.deepcopy(p['templates'][0]);e=copy.deepcopy(p['entities'][0]);c=copy.deepcopy(p['animationClips'][0]);root=copy.deepcopy(t['bones'][0]);fire=copy.deepcopy(root);fire.update(id='fire',name='Пламя',parentId='root')
    key='tree_feralas_dance_animated';assets={}
    for aid,path in [('wood',basefile)]+[(f'fire_{i}',out/f'flames-{v}-{i}.png')for i in range(8)]:assets[aid]=dict(id=aid,name=aid,mimeType='image/png',width=450,height=450,dataUri=uri(path))
    def part(aid,bone,content,z):return dict(id=aid,boneId=bone,content=content,naturalWidth=450,naturalHeight=450,localX=0,localY=-221,zOffset=z)
    trunkPart=part('wood','root',dict(kind='raster',assetId='wood'),1);firePart=part('fire','fire',dict(kind='raster',assetId='fire_0'),0);firePart['attachments']={f'fire_{i}':dict(kind='raster',assetId=f'fire_{i}')for i in range(8)}
    firePart['attachmentFrameMode']='preserve'
    t.update(id=key,name='Танец Фераласа · пламя отдельно',bones=[root,fire],boneParts=[trunkPart,firePart],slots=[],anchors={},previewWidth=450,previewHeight=450,thumbnailSvg='')
    duration=500;c.update(id=key+'__fire',templateId=key,name='flame_loop',label='Пламя · 8 кадров',durationMs=duration,fps=16,loops=True,layers=[dict(mask='full_body',tracks=[dict(boneId=bone,keyframes=[dict(timeMs=time,easing='linear',transform=dict(tx=0,ty=0,rotation=0,scaleX=1,scaleY=1))for time in [0,duration]])for bone in ['root','fire']])],attachments=[dict(boneId='fire',keyframes=[dict(timeMs=i*62.5,name=f'fire_{i}')for i in range(8)])],reviewMarkers=[dict(timeMs=i*62.5,label=str(i+1))for i in range(8)])
    e.update(id=key,name=t['name'],templateId=key,entityType='static_object',activeAnimationClipId=c['id'],species='',slots=[])
    p.update(id=key,name='THE END · Танец Фераласа · отдельное пламя',assets=assets,templates=[t],entities=[e],animationClips=[c],items=[],spriteDocuments=[],activeEntityId=key)
    save(engine/'art-reviews/world-lore-v1/native/fire-project.json',p);print('Installed separate wood, eight-frame flame strip, timing manifest and native animation project')
