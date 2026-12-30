"""Package ImageGen art for review only. Never writes game or Composer files."""
from pathlib import Path
import json, hashlib
import base64,copy
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
SRC = HERE / 'sources'
OUT = HERE / 'delivery'
REVIEW = HERE / 'review'
for p in (SRC, OUT, REVIEW):
    p.mkdir(parents=True, exist_ok=True)
assets, checks = [], []
FONT = ImageFont.truetype('C:/Windows/Fonts/arial.ttf', 20)

def load(p):
    return Image.open(p).convert('RGBA')

def save(im, key, **meta):
    path = OUT / (key + '.png')
    im.save(path)
    assets.append(dict(key=key, file=path.name, imageWidth=im.width,
        imageHeight=im.height, sha256=hashlib.sha256(path.read_bytes()).hexdigest(), **meta))

def periodic(a):
    a = a.copy()
    for axis in (0, 1):
        z = np.swapaxes(a, 0, axis)
        for i in range(32):
            t = (1 - i / 32) ** 2 / 2
            l, r = z[i].copy(), z[-1-i].copy()
            z[i] = l * (1-t) + r*t
            z[-1-i] = r * (1-t) + l*t
        z[-1] = z[0]
    return a

def tile_check(key, arr):
    x = int(np.abs(arr[:,0].astype(int)-arr[:,-1].astype(int)).max())
    y = int(np.abs(arr[0].astype(int)-arr[-1].astype(int)).max())
    assert x == y == 0, (key, x, y)
    checks.append(dict(key=key, edgeMaxX=x, edgeMaxY=y))

def board(tiles, label, file):
    n = 256
    b = Image.new('RGB',(n*4,n*3+42),(30,26,27))
    for j in range(3):
        for i in range(4):
            b.paste(tiles[(j*3+i)%len(tiles)].convert('RGB').resize((n,n)),(i*n,42+j*n))
    ImageDraw.Draw(b).text((12,8),label,font=FONT,fill='white')
    b.save(REVIEW/file)

families = []
packs = [('telfaren-ground-v1','*.png'), ('telfaren-river-v1','ground*.png'),
         ('rock-field-v1','ground*.png'), ('mountain-kit-v1','sand_ground*.png')]
for pack, glob in packs:
    for basefile in sorted((ROOT/'assets'/pack).glob(glob)):
        key = basefile.stem
        newfile = SRC/(key+'.png')
        if not newfile.exists():
            continue
        original = load(basefile)
        base = np.array(original, dtype=float)
        original_hash = hashlib.sha256(basefile.read_bytes()).hexdigest()
        assert np.array_equal(base[:,0],base[:,-1]) and np.array_equal(base[0],base[-1]),key
        art = np.array(load(newfile).resize(original.size,Image.Resampling.LANCZOS),dtype=float)
        n = original.width
        yy, xx = np.mgrid[:n,:n]
        edge = np.minimum.reduce([xx,yy,n-1-xx,n-1-yy])
        w = np.clip((edge-40)/120,0,1)
        w = (w*w*(3-2*w))[:,:,None]*.82
        tiles = [Image.fromarray(base.astype('uint8'),'RGBA')]
        for variant, shift in [(2,(0,0)),(3,(313,509))]:
            detail = np.roll(art,shift,axis=(0,1))[:,:,:3]
            for c in range(3):
                ch, target = detail[:,:,c], base[:,:,c]
                contrast = min(target.std()*1.1, ch.std())
                detail[:,:,c] = (ch-ch.mean())/(ch.std()+1e-6)*contrast+target.mean()
            z = base.copy()
            z[:,:,:3] = np.clip(base[:,:,:3]*(1-w)+detail*w,0,255)
            z[:,:,3] = 255
            z = z.round().astype('uint8')
            z[-1] = z[0]; z[:,-1] = z[:,0]
            name=f'{key}_v{variant}'
            im=Image.fromarray(z,'RGBA')
            save(im,name,kind='tile',tile=True,family=key,pixelsPerMetre=48,
                sourceBase=str(basefile.relative_to(ROOT.parent)).replace('\\','/'),
                sourceBaseSha256=original_hash,worldWidth=n/48,worldHeight=n/48)
            tile_check(name,z)
            tiles.append(im)
        a=[np.array(t) for t in tiles]
        max_pair=max(int(np.abs(x[:,0].astype(int)-y[:,-1].astype(int)).max()) for x in a for y in a)
        max_pair=max(max_pair,max(int(np.abs(x[0].astype(int)-y[-1].astype(int)).max()) for x in a for y in a))
        assert max_pair==0
        checks.append(dict(family=key,crossVariantMax=max_pair,meanRgb=[np.array(t)[:,:,:3].mean((0,1)).round(2).tolist() for t in tiles]))
        board(tiles,key+' : base / v2 / v3',key+'-mixed.jpg')
        families.append((key,tiles))

for key in ('ground_ash','ground_lava'):
    p=SRC/(key+'.png')
    if not p.exists(): continue
    arr=np.array(load(p).resize((1024,1024)),dtype=float)
    arr=periodic(arr).round().astype('uint8');arr[:,:,3]=255
    im=Image.fromarray(arr,'RGBA')
    save(im,key,kind='tile',tile=True,pixelsPerMetre=48,worldWidth=1024/48,worldHeight=1024/48)
    tile_check(key,arr)
    board([im],key+' : repeat 4 x 3',key+'-repeat.jpg')

def grid_parts(file,cols,rows,names):
    im=load(SRC/file)
    parts=[]
    components=None
    if file in ('volcano_kit.png','volcano_smoke_v2.png'):
        rgba=np.array(im)
        threshold=80 if file=='volcano_kit.png' else 12
        labels,count=ndimage.label(rgba[:,:,3]>threshold)
        sizes=ndimage.sum(rgba[:,:,3]>threshold,labels,range(1,count+1))
        ids=(np.argsort(sizes)[-len(names):]+1).tolist()
        boxes=ndimage.find_objects(labels)
        ids.sort(key=lambda i: boxes[i-1][0].start+boxes[i-1][0].stop)
        ids=[i for j in range(rows) for i in sorted(ids[j*cols:(j+1)*cols],key=lambda i:boxes[i-1][1].start)]
        components=[(i,boxes[i-1]) for i in ids]
    for i,name in enumerate(names):
        col,row=i%cols,i//cols
        rect=(round(im.width*col/cols),round(im.height*row/rows),round(im.width*(col+1)/cols),round(im.height*(row+1)/rows))
        if components:
            component_id,(sy,sx)=components[i]
            rect=(max(0,sx.start-4),max(0,sy.start-4),min(im.width,sx.stop+4),min(im.height,sy.stop+4))
            keep=ndimage.binary_dilation(labels==component_id,iterations=3)
            isolated=rgba.copy();isolated[~keep]=0
            part=Image.fromarray(isolated,'RGBA').crop(rect)
        else:
            part=im.crop(rect)
        mask=part.getchannel('A').point(lambda a: 255 if a>12 else 0)
        bbox=mask.getbbox()
        if bbox is None: raise ValueError('Empty cell: '+name)
        clipped=bbox[0]==0 or bbox[1]==0 or bbox[2]==part.width or bbox[3]==part.height
        part=part.crop(bbox)
        framed=Image.new('RGBA',(part.width+32,part.height+32))
        framed.alpha_composite(part,(16,16))
        checks.append(dict(key=name,sourceCell=list(rect),sourceTouchesCell=clipped))
        parts.append(framed)
    return parts

if (SRC/'volcano_kit.png').exists():
    names=['volcano_caldera','volcano_flank_left','volcano_flank_right','volcano_foot','volcano_lava_channel','volcano_caldera_secondary']
    parts=grid_parts('volcano_kit.png',3,2,names)
    for key,im in zip(names,parts):
        save(im,key,kind='modular-rock',pivot=[im.width/2,im.height-16],status='art-prototype')
    # Editable placement list accompanies the assembled art study.
    canvas=Image.new('RGBA',(4096,2500))
    placement=[]
    def put(index,x,y,scale):
        p=parts[index]; w,h=round(p.width*scale),round(p.height*scale)
        canvas.alpha_composite(p.resize((w,h),Image.Resampling.LANCZOS),(x,y))
        placement.append(dict(key=names[index],x=x,y=y,width=w,height=h))
    for x in (350,1200,2050): put(3,x,1600,2.4)
    for x in (400,950): put(1,x,1050,2.2)
    for x in (2040,2520): put(2,x,1050,2.2)
    put(1,800,550,2.15);put(2,2050,550,2.15)
    put(0,1320,300,2.4)
    put(4,1800,1300,1.8)
    canvas.save(REVIEW/'volcano-assembly.png')
    thumbnail=canvas.copy();thumbnail.thumbnail((1440,1000));thumbnail.save(REVIEW/'volcano-overview.png')
    study=Image.new('RGBA',canvas.size,(61,48,45,255));study.alpha_composite(canvas)
    draw=ImageDraw.Draw(study)
    # Explicit measured scale reference rather than a giant decorative icon.
    ppm=4096/180
    hero_height=round(2.2*ppm)
    draw.line((350,2230,350+round(20*ppm),2230),fill='#e8d0a6',width=4)
    draw.text((350,2244),'20 m; human reference 2.2 m',font=FONT,fill='#e8d0a6')
    draw.line((300,2230,300,2230-hero_height),fill='#e8d0a6',width=9)
    study.thumbnail((1440,1000));study.convert('RGB').save(REVIEW/'volcano-scale.jpg')
    (REVIEW/'volcano-placements.json').write_text(json.dumps(dict(canvas=[4096,2500],proposedWorldWidthMetres=180,status='scale-and-art-study',parts=placement),indent=2),encoding='utf8')
    native=json.loads((HERE.parent/'telfaren-astra/asset-composer-project.json').read_text('utf-8'))
    template=copy.deepcopy(native['templates'][0]);entity=copy.deepcopy(native['entities'][0])
    ident='telfaren-codex-volcano-study'
    template.update(id=ident,name='Тел’фарен · огромный вулкан · проба',previewWidth=4096,previewHeight=2500,boneParts=[],bones=[template['bones'][0]])
    entity.update(id=ident,templateId=ident,name=template['name'])
    native.update(id=ident+'-project',name=template['name'],activeEntityId=ident,assets={},templates=[template],entities=[entity],animationClips=[],items=[],stateMachines=[])
    for i,pl in enumerate(placement):
        key=pl['key'];im=load(OUT/(key+'.png'))
        if key not in native['assets']:
            native['assets'][key]=dict(id=key,name=key,mimeType='image/png',width=im.width,height=im.height,dataUri='data:image/png;base64,'+base64.b64encode((OUT/(key+'.png')).read_bytes()).decode())
        bone=copy.deepcopy(template['bones'][0]);bone.update(id='volcano_layer_'+str(i),name=key,parentId='root')
        bone['restPose'].update(tx=pl['x']+pl['width']/2-2048,ty=pl['y']+pl['height']/2-1250)
        template['bones'].append(bone)
        template['boneParts'].append(dict(id='volcano_part_'+str(i),boneId=bone['id'],content=dict(kind='raster',assetId=key),naturalWidth=pl['width'],naturalHeight=pl['height'],localX=0,localY=0,zOffset=i))
    (HERE/'asset-composer-project.json').write_text(json.dumps(native,ensure_ascii=False),encoding='utf-8')

for key,cols,rows,n,w,h in [('silence_mist',4,2,8,768,384),('volcano_smoke',4,3,12,384,768)]:
    source_key=key+'_v2' if (SRC/(key+'_v2.png')).exists() else key
    if not (SRC/(source_key+'.png')).exists(): continue
    parts=grid_parts(source_key+'.png',cols,rows,[key+str(i) for i in range(n)])
    selected=[0,1,2,3] if key=='silence_mist' else [0,1,4,6,8,11]
    parts=[parts[i] for i in selected]
    frames=[]
    scale=min((w-32)/max(p.width for p in parts),(h-32)/max(p.height for p in parts))
    for p in parts:
        p=p.resize((round(p.width*scale),round(p.height*scale)),Image.Resampling.LANCZOS)
        frame=Image.new('RGBA',(w,h));frame.alpha_composite(p,((w-p.width)//2,h-16-p.height));frames.append(frame)
    phases=frames
    frames=[]
    for i,p in enumerate(phases):
        frames.extend([p,Image.blend(p,phases[(i+1)%len(phases)],.5)])
    strip=Image.new('RGBA',(w*n,h))
    for i,p in enumerate(frames): strip.alpha_composite(p,(i*w,0))
    save(strip,key,kind='effect-strip',frames=n,frameWidth=w,frameHeight=h,fps=8,loop=True,
        pivot=[w/2,h-16],status='art-candidate-loop-needs-motion-review')
    preview=[]
    for p in frames:
        bg=Image.new('RGBA',p.size,(61,48,45,255));bg.alpha_composite(p);preview.append(bg.convert('RGB'))
    preview[0].save(REVIEW/(key+'.webp'),save_all=True,append_images=preview[1:],duration=125,loop=0,quality=88)
    contact=Image.new('RGB',(w*cols,h*rows),(61,48,45))
    for i,p in enumerate(preview): contact.paste(p,((i%cols)*w,(i//cols)*h))
    contact.thumbnail((1600,1000));contact.save(REVIEW/(key+'-frames.jpg'))

if families:
    thumb=224
    contact=Image.new('RGB',(thumb*3, len(families)*(thumb+26)),(27,24,24))
    draw=ImageDraw.Draw(contact)
    for i,(key,tiles) in enumerate(families):
        draw.text((8,i*(thumb+26)),key,font=FONT,fill='white')
        for j,t in enumerate(tiles):contact.paste(t.resize((thumb,thumb)).convert('RGB'),(j*thumb,i*(thumb+26)+26))
    contact.save(REVIEW/'all-ground-families.jpg')

(OUT/'manifest.json').write_text(json.dumps(dict(schemaVersion=1,id='telfaren-codex-art-stage1',status='artist-delivery-not-installed',assets=assets),ensure_ascii=False,indent=2),encoding='utf-8')
(HERE/'validation.json').write_text(json.dumps(dict(assetCount=len(assets),families=len(families),checks=checks),ensure_ascii=False,indent=2),encoding='utf-8')
import html
tiles=''.join(f'<section><h2>{html.escape(key)}</h2><img loading="lazy" src="review/{key}-mixed.jpg"></section>' for key,_ in families)
gallery='''<!doctype html><html lang="ru"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Тел’фарен · художественная сдача</title>
<style>body{margin:0;background:#211b1b;color:#e3d6c3;font:16px/1.5 system-ui}main{max-width:1180px;margin:auto;padding:28px}h1,h2{font-family:Georgia,serif}img{max-width:100%;height:auto}section{margin:24px 0;padding:16px;border:1px solid #55433a;border-radius:10px;background:#302726}a{color:#e0b486}.effects{display:flex;flex-wrap:wrap;gap:12px}.effects img{max-height:430px;max-width:48%}p{max-width:850px}</style>
<main><h1>Тел’фарен · вулканы, грунты, Поле Молчания</h1><p>Художественная проба. Кисти и подключение к игре выполняет программист. В каждом семействе ниже слева исходный грунт, затем два новых варианта; проверочная раскладка смешивает их. Общие кромки действуют внутри семейства.</p>
<p><a href="delivery/manifest.json">Файлы и размеры</a> · <a href="delivery-validation.json">Проверки сдачи</a> · <a href="asset-composer-project.json" download>Проект Asset Composer</a> · <a href="NEXT_STAGE.md">Состояние и передача</a></p>
<p><a href="stage2-wind-fauna/index.html">Продолжение: ветер, перекати-поле и песчаная гадюка</a></p>
<section><h2>Огромный вулкан · пробная сборка</h2><p>Сборка из шести частей. Предложенная ширина массива 180 м; окончательную шкалу и геометрию гор определяет программист с автором.</p><img src="review/volcano-overview.png"></section>
<section><h2>Туман и дым · кандидаты лент</h2><div class="effects"><img src="review/silence_mist.webp"><img src="review/volcano_smoke.webp"></div><p>Циклы требуют художественного просмотра в движении; статус в manifest сохраняет это ограничение.</p></section>
<section><h2>Пепел и лава · повтор</h2><img src="review/ground_ash-repeat.jpg"><img src="review/ground_lava-repeat.jpg"></section>'''+tiles+'</main></html>'
(HERE/'index.html').write_text(gallery,encoding='utf-8')
print(json.dumps(dict(assets=len(assets),families=len(families),checks=len(checks))))
