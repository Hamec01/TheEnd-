"""Artist-only wind/animal image packing. Does not write game assets or code."""
from pathlib import Path
import json, hashlib, base64, copy
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageOps

HERE=Path(__file__).resolve().parent
ENGINE=HERE.parents[2]
SRC=HERE/'sources';OUT=HERE/'delivery';REV=HERE/'review'
for d in (SRC,OUT,REV,OUT/'frames'):d.mkdir(parents=True,exist_ok=True)
FONT=ImageFont.truetype('C:/Windows/Fonts/arial.ttf',18)
records=[];diagnostics=[]

def load(p):return Image.open(p).convert('RGBA')
def put(im,key,**meta):
    p=OUT/(key+'.png');im.save(p)
    records.append(dict(key=key,file=p.name,imageWidth=im.width,imageHeight=im.height,
        sha256=hashlib.sha256(p.read_bytes()).hexdigest(),**meta))

def cells(key,cols,rows,threshold=16):
    im=load(SRC/(key+'.png'));out=[]
    for i in range(cols*rows):
        x,y=i%cols,i//cols
        rect=(round(x*im.width/cols),round(y*im.height/rows),round((x+1)*im.width/cols),round((y+1)*im.height/rows))
        p=im.crop(rect);mask=p.getchannel('A').point(lambda a:255 if a>threshold else 0)
        b=mask.getbbox()
        if not b and key.startswith('sand_gust') and i==7:
            b=(p.width//2,p.height//2,p.width//2+1,p.height//2+1)
        if not b:raise ValueError((key,i,'empty source'))
        clipped=b[0]==0 or b[1]==0 or b[2]==p.width or b[3]==p.height
        diagnostics.append(dict(key=key,frame=i,sourceRect=rect,bounds=b,sourceClipped=clipped))
        out.append((p,b))
    return out

def preview(key,frames,fps,loop,cols=4):
    backgrounds=[(111,72,48),(38,33,38)]
    anim=[]
    for frame in frames:
        im=Image.new('RGBA',(frame.width*2,frame.height))
        for j,color in enumerate(backgrounds):
            bg=Image.new('RGBA',frame.size,color+(255,));bg.alpha_composite(frame);im.alpha_composite(bg,(j*frame.width,0))
        im.thumbnail((1200,650));anim.append(im.convert('RGB'))
    anim[0].save(REV/(key+'.webp'),save_all=True,append_images=anim[1:],duration=round(1000/fps),loop=0 if loop else 1,quality=90)
    w,h=frames[0].size;rows=(len(frames)+cols-1)//cols
    board=Image.new('RGB',(cols*w,rows*(h+24)),backgrounds[0])
    for i,frame in enumerate(frames):
        x,y=i%cols*w,i//cols*(h+24)
        board.paste(frame,(x,y),frame)
        ImageDraw.Draw(board).text((x+6,y+h),str(i+1),font=FONT,fill='white')
    board.thumbnail((1600,1300));board.save(REV/(key+'-frames.jpg'))

def strip(key,frames,fps,loop,**props):
    w,h=frames[0].size
    im=Image.new('RGBA',(w*len(frames),h))
    for i,p in enumerate(frames):
        im.alpha_composite(p,(i*w,0));p.save(OUT/'frames'/f'{key}-{i}.png')
    put(im,key,kind='effect',frames=len(frames),frameWidth=w,frameHeight=h,fps=fps,
        loop=loop,pivot=[w/2,h-16],status='art-candidate',**props)
    preview(key,frames,fps,loop)

specs=[('dust_devil',4,3,256,512,12,True,2,4),
       ('sand_drift',4,2,1024,256,8,True,8,1.3),
       ('sand_gust',4,2,1024,256,12,False,8,1.3),
       ('blown_leaf',2,2,256,256,8,True,.3,.3),
       ('blown_rag',2,2,256,256,8,True,.3,.3)]
for key,cols,rows,w,h,fps,loop,ww,wh in specs:
    source_key=key+'_v2' if (SRC/(key+'_v2.png')).exists() else key
    if not (SRC/(source_key+'.png')).exists():continue
    parts=cells(source_key,cols,rows)
    maxw=max(b[2]-b[0] for _,b in parts);maxh=max(b[3]-b[1] for _,b in parts)
    scale=min((w-32)/maxw,(h-32)/maxh)
    frames=[]
    for p,b in parts:
        p=p.crop(b);p=p.resize((max(1,round(p.width*scale)),max(1,round(p.height*scale))),Image.Resampling.LANCZOS)
        f=Image.new('RGBA',(w,h));f.alpha_composite(p,((w-p.width)//2,h-16-p.height));frames.append(f)
    if key=='sand_gust':
        envelope=[.12,.4,.8,1,.75,.35,.1,0]
        for i,p in enumerate(frames):p.putalpha(p.getchannel('A').point(lambda a:round(a*envelope[i])))
    strip(key,frames,fps,loop,worldWidth=ww,worldHeight=wh)

if (SRC/'sandstorm_wall.png').exists():
    source_key='sandstorm_wall_v2' if (SRC/'sandstorm_wall_v2.png').exists() else 'sandstorm_wall'
    parts=cells(source_key,2,4);frames=[]
    for p,b in parts:
        # A horizontal weather ribbon intentionally reaches left/right edges.
        trim=round((b[2]-b[0])*.15)
        p=p.crop((b[0]+trim,0,b[2]-trim,p.height))
        p=p.resize((1024,512),Image.Resampling.LANCZOS)
        a=np.array(p,dtype=float)
        for i in range(96):
            t=.5*(1-i/96)**2
            l,r=a[:,i].copy(),a[:,-1-i].copy()
            a[:,i]=l*(1-t)+r*t;a[:,-1-i]=r*(1-t)+l*t
        yy=np.arange(512)
        fade=np.clip(np.minimum(yy,511-yy)/96,0,1)
        fade=fade*fade*(3-2*fade)
        a[:,:,3]*=fade[:,None]
        a=a.round().clip(0,255).astype('uint8');a[:,-1]=a[:,0]
        frames.append(Image.fromarray(a,'RGBA'))
    strip('sandstorm_wall',frames,8,True,tileX=True,worldWidth=24,worldHeight=12)
    repeat=Image.new('RGBA',(2048,512),(55,40,34,255))
    repeat.alpha_composite(frames[0],(0,0));repeat.alpha_composite(frames[0],(1024,0));repeat.convert('RGB').save(REV/'sandstorm-repeat.jpg')

for key in ('tumbleweed_1','tumbleweed_2','tumbleweed_3'):
    if not (SRC/(key+'.png')).exists():continue
    p=load(SRC/(key+'.png'));b=p.getchannel('A').point(lambda a:255 if a>16 else 0).getbbox()
    p=p.crop(b);p.thumbnail((224,224),Image.Resampling.LANCZOS)
    im=Image.new('RGBA',(256,256));im.alpha_composite(p,((256-p.width)//2,(256-p.height)//2))
    put(im,key,kind='prop',worldWidth=.9,worldHeight=.9,pivot=[128,128],status='art-candidate')

props=Image.new('RGBA',(1280,300),(70,49,38,255));draw=ImageDraw.Draw(props)
for i,key in enumerate(('tumbleweed_1','tumbleweed_2','tumbleweed_3','blown_leaf','blown_rag')):
    if (OUT/(key+'.png')).exists():
        props.alpha_composite(load(OUT/(key+'.png')).crop((0,0,256,256)),(i*256,30))
        draw.text((i*256+8,8),key,font=FONT,fill='white')
props.convert('RGB').save(REV/'wind-props.jpg')

# Fauna is authored at a fixed camera scale calibrated once from idle.
viper_actions=[a for a in ('idle','walk') if (SRC/('viper_sand_'+a+'.png')).exists()]
if viper_actions:
    idle=cells('viper_sand_idle',4,2)
    medianw=float(np.median([b[2]-b[0] for _,b in idle]))
    idle_scale=422.4/medianw
    reference_cell_width=idle[0][0].width
    for action in viper_actions:
        parts=idle if action=='idle' else cells('viper_sand_'+action,4,2)
        # Preserve calibrated scale when source sheet pixel dimensions differ.
        scale=idle_scale*reference_cell_width/parts[0][0].width
        right=[]
        for p,b in parts:
            x0,y0,x1,y1=b
            art=p.crop(b);art=art.resize((round(art.width*scale),round(art.height*scale)),Image.Resampling.LANCZOS)
            x=round(256+(x0-p.width/2)*scale);y=336-art.height
            assert x>=8 and y>=8 and x+art.width<=504,(action,b,art.size,x,y)
            frame=Image.new('RGBA',(512,384));frame.alpha_composite(art,(x,y));right.append(frame)
        for direction,frames in [('right',right),('left',[ImageOps.mirror(p) for p in right])]:
            key='viper_sand_'+action+'-'+direction
            im=Image.new('RGBA',(4096,384))
            for i,p in enumerate(frames):im.alpha_composite(p,(i*512,0));p.save(OUT/'frames'/f'{key}-{i}.png')
            put(im,key,kind='animal-strip',species='viper_sand',action=action,frames=8,
                frameWidth=512,frameHeight=384,pivot=[256,336],pixelsPerMetre=384,
                fps=6 if action=='idle' else 8,loop=True,direction=direction,scale=scale,status='pilot-not-accepted')
            preview(key,frames,6 if action=='idle' else 8,True)
    # Existing chibi art is only a scale reference, never repainted.
    hero_path=ENGINE/'art-reviews/telfaren-redrock-prototype/native/chibi/redrock-chibi-scale.png'
    hero=load(hero_path);hb=hero.getchannel('A').getbbox();hero=hero.crop(hb)
    hero=hero.resize((round(hero.width*211/hero.height),211),Image.Resampling.LANCZOS)
    ground=load(ENGINE/'assets/telfaren-ground-v1/ground_desert_dusk.png')
    scene=Image.new('RGBA',(1280,640));scene.alpha_composite(ground.crop((0,0,1024,640)))
    scene.alpha_composite(ground.crop((0,0,256,640)),(1024,0))
    # Animal source PPM 384 -> review PPM 96. Human 2.2 m -> 211 pixels.
    animal=load(OUT/'frames/viper_sand_idle-right-0.png').resize((128,96),Image.Resampling.LANCZOS)
    scene.alpha_composite(hero,(400,360-211));scene.alpha_composite(animal,(650,360-84))
    d=ImageDraw.Draw(scene);d.text((24,24),'Tel\u2019faren: human 2.2 m / sand viper 1.1 m / 96 px per metre',font=FONT,fill='#efdbc3')
    scene.convert('RGB').save(REV/'viper-chibi-scale.jpg')

(OUT/'manifest.json').write_text(json.dumps(dict(schemaVersion=1,id='telfaren-wind-viper-art-stage2',status='artist-review-not-installed',assets=records),ensure_ascii=False,indent=2),encoding='utf-8')
(HERE/'source-validation.json').write_text(json.dumps(diagnostics,ensure_ascii=False,indent=2),encoding='utf-8')

# Native artist board with movable layers. No registration in the game's library.
if records:
    native=json.loads((HERE.parent/'asset-composer-project.json').read_text('utf-8'))
    t=copy.deepcopy(native['templates'][0]);e=copy.deepcopy(native['entities'][0])
    ident='telfaren-wind-viper-pilot'
    t.update(id=ident,name='Тел’фарен · ветер и гадюка · проба',previewWidth=2016,previewHeight=1152,bones=[t['bones'][0]],boneParts=[])
    e.update(id=ident,templateId=ident,name=t['name'])
    native.update(id=ident+'-project',name=t['name'],activeEntityId=ident,assets={},templates=[t],entities=[e])
    placements=[]
    def layer(key,path,x,y,w=None,h=None):
        im=load(path);w=w or im.width;h=h or im.height
        if key not in native['assets']:
            native['assets'][key]=dict(id=key,name=key,mimeType='image/png',width=im.width,height=im.height,dataUri='data:image/png;base64,'+base64.b64encode(path.read_bytes()).decode())
        i=len(placements);bone=copy.deepcopy(t['bones'][0]);bone.update(id='art_layer_'+str(i),name=key,parentId='root')
        bone['restPose'].update(tx=x+w/2-1008,ty=y+h/2-576);t['bones'].append(bone)
        t['boneParts'].append(dict(id='art_part_'+str(i),boneId=bone['id'],content=dict(kind='raster',assetId=key),naturalWidth=w,naturalHeight=h,localX=0,localY=0,zOffset=i))
        placements.append(dict(key=key,x=x,y=y,width=w,height=h))
    ground=load(ENGINE/'assets/telfaren-ground-v1/ground_desert_dusk.png')
    bg=Image.new('RGBA',(2016,1152))
    for y in range(0,1152,1024):
        for x in range(0,2016,1024):bg.alpha_composite(ground,(x,y))
    bg.save(REV/'scene-ground.png');layer('ground',REV/'scene-ground.png',0,0)
    for i,key in enumerate(('dust_devil','sand_drift','sand_gust')):
        f=OUT/'frames'/f'{key}-2.png'
        if f.exists():
            sizes=[(192,384),(768,192),(768,192)]
            w,h=sizes[i];layer(key,f,[1150,80,900][i],[320,850,870][i],w,h)
    for i,key in enumerate(('tumbleweed_1','tumbleweed_2','tumbleweed_3')):
        if (OUT/(key+'.png')).exists():layer(key,OUT/(key+'.png'),400+i*240,720,86,86)
    hero_path=ENGINE/'art-reviews/telfaren-redrock-prototype/native/chibi/redrock-chibi-scale.png'
    hero=load(hero_path);hb=hero.getchannel('A').getbbox();ratio=211/(hb[3]-hb[1])
    layer('existing-chibi',hero_path,720-hb[0]*ratio,780-hb[3]*ratio,hero.width*ratio,hero.height*ratio)
    if viper_actions:layer('viper',OUT/'frames/viper_sand_idle-right-0.png',1030,720,128,96)
    (HERE/'asset-composer-project.json').write_text(json.dumps(native,ensure_ascii=False),encoding='utf-8')
    (REV/'placements.json').write_text(json.dumps(placements,indent=2),encoding='utf-8')

import html
gallery='''<!doctype html><html lang="ru"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Тел’фарен · ветер и гадюка</title>
<style>body{background:#241c1a;color:#ecdecb;font:16px/1.5 system-ui;margin:0}main{max-width:1180px;padding:24px;margin:auto}section{padding:18px;border:1px solid #5b453a;border-radius:12px;margin:18px 0;background:#312521}h1,h2{font-family:Georgia,serif}img{max-width:100%;height:auto}a{color:#e1b77c}.props{display:flex;flex-wrap:wrap;gap:12px}.props img{width:230px}</style>
<main><h1>Тел’фарен · ветер и первая живность</h1><p>Художественная проба: рисунки и ленты. Программные кисти и игра не менялись.</p>
<p><a href="delivery/manifest.json">PNG, размеры и точки опоры</a> · <a href="asset-composer-project.json" download>Проект со слоями</a> · <a href="NEXT_STAGE.md">Состояние и передача</a></p>'''
    # end of fixed intro
native_image=HERE/'native-export/telfaren-wind-viper-pilot.png'
if native_image.exists():
    native_preview=load(native_image);native_preview=native_preview.crop(native_preview.getchannel('A').getbbox())
    native_preview.convert('RGB').save(REV/'native-scene.jpg')
    gallery+='<section><h2>Проба на песке рядом с чиби · экспорт Composer</h2><img src="review/native-scene.jpg"></section>'
for key,title in [('dust_devil','Небольшой пылевой вихрь'),('sand_drift','Позёмка: ветер гонит песок'),('sand_gust','Короткий порыв с затуханием'),('sandstorm_wall','Стена песчаной бури'),('blown_leaf','Сухой пальмовый лист'),('blown_rag','Выцветший лоскут')]:
    if (REV/(key+'.webp')).exists():gallery+=f'<section><h2>{title}</h2><p>Слева песчаная подложка, справа тёмная. Кандидат на просмотр движения автором.</p><img src="review/{key}.webp"><details><summary>Все кадры</summary><img src="review/{key}-frames.jpg"></details></section>'
gallery+='<section><h2>Перекати-поле: три разных силуэта</h2><div class="props">'+''.join(f'<img src="delivery/tumbleweed_{i}.png">' for i in range(1,4) if (OUT/f'tumbleweed_{i}.png').exists())+'</div></section>'
if viper_actions:
    gallery+='<section><h2>Песчаная гадюка · проба размера</h2><img src="review/viper-chibi-scale.jpg"><p>Чиби 2,2 м; длина гадюки 1,1 м. Пилот ещё не принят автором.</p></section>'
    for action in viper_actions:
        for direction in ('right','left'):
            key='viper_sand_'+action+'-'+direction
            gallery+=f'<section><h2>{html.escape(key)}</h2><img src="review/{key}.webp"><details><summary>Кадры</summary><img src="review/{key}-frames.jpg"></details></section>'
gallery+='</main></html>'
(HERE/'index.html').write_text(gallery,encoding='utf-8')
print(json.dumps(dict(assets=len(records),sourceFrames=len(diagnostics),clipped=sum(d['sourceClipped'] for d in diagnostics))))
