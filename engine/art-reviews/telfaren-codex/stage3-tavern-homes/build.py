"""Package the artist's 11 images; never modify the game or original references."""
from pathlib import Path
import json,base64,copy,hashlib
from PIL import Image,ImageDraw,ImageFont
import numpy as np

HERE=Path(__file__).resolve().parent
ENGINE=HERE.parents[2]
SRC=HERE/'sources';OUT=HERE/'delivery';REV=HERE/'review'
for d in (SRC,OUT,REV):d.mkdir(parents=True,exist_ok=True)
FONT=ImageFont.truetype('C:/Windows/Fonts/arial.ttf',22)
SMALL=ImageFont.truetype('C:/Windows/Fonts/arial.ttf',16)
specs=[
 ('plate_earthenware','Глиняная тарелка',128,128,.28,'tableware','market-v1/dough_bowl.png'),
 ('bowl_wooden','Деревянная миска',128,128,.24,'tableware','market-v1/dough_bowl.png'),
 ('mug_clay','Глиняная кружка',128,128,.14,'tableware','market-v1/wooden_mug.png'),
 ('mug_pewter','Оловянная кружка',128,128,.15,'tableware','market-v1/wooden_mug.png'),
 ('tavern_counter','Стойка таверны',640,384,3,'furniture','interiors-v1/table.png'),
 ('bed_broken','Сломанная кровать',384,384,1.8,'wreck','interiors-v1/bed.png'),
 ('table_broken','Сломанный стол',384,256,2,'wreck','interiors-v1/table.png'),
 ('chair_broken','Сломанный стул',256,256,.9,'wreck','interiors-v1/chair.png'),
 ('shelf_broken','Сломанная полка',384,320,1.9,'wreck','interiors-v1/shelf.png'),
 ('telfaren_meadow_house','Жилой дом лугов Тел’фарена',1200,1200,6,'building','telfaren-buildings-v1/telfaren_sandstone_house.png'),
 ('telfaren_waterside_house','Жилой дом у воды',1200,1200,6,'building','telfaren-buildings-v1/telfaren_sandstone_house.png')
]
def load(p):return Image.open(p).convert('RGBA')
assets=[];checks=[]
for key,name,mw,mh,ww,kind,ref in specs:
    p=SRC/(key+'.png')
    corrected=SRC/(key+'_v2.png')
    if corrected.exists():p=corrected
    if not p.exists():continue
    original=load(p)
    mask=original.getchannel('A').point(lambda a:255 if a>16 else 0)
    bbox=mask.getbbox();assert bbox,(key,'empty source')
    edge=bbox[0]==0 or bbox[1]==0 or bbox[2]==original.width or bbox[3]==original.height
    crop=original.crop((max(0,bbox[0]-3),max(0,bbox[1]-3),min(original.width,bbox[2]+3),min(original.height,bbox[3]+3)))
    crop.thumbnail((mw-32,mh-32),Image.Resampling.LANCZOS)
    final=Image.new('RGBA',(crop.width+32,crop.height+32));final.alpha_composite(crop,(16,16))
    filename=OUT/(key+'.png');final.save(filename)
    vb=final.getchannel('A').point(lambda a:255 if a>16 else 0).getbbox()
    ppm=(vb[2]-vb[0])/ww
    reference=ENGINE/'assets'/ref
    assets.append(dict(id=key,key=key,name=name,group=kind,file=filename.name,imageWidth=final.width,imageHeight=final.height,
        sourceRect=[0,0,final.width,final.height],pivot=[(vb[0]+vb[2])/2,vb[3]],visibleWorldWidth=ww,
        worldWidth=round(final.width/ppm,6),worldHeight=round(final.height/ppm,6),pixelsPerMetre=round(ppm,6),
        scaleStatus='artist-proposal-visible-width-not-game-collision',status='painted-awaiting-author-review',
        sha256=hashlib.sha256(filename.read_bytes()).hexdigest(),reference='engine/assets/'+ref,
        referenceSha256=hashlib.sha256(reference.read_bytes()).hexdigest()))
    checks.append(dict(key=key,sourceFile=p.name,sourceSize=original.size,sourceBounds=bbox,sourceClipped=edge,outputSize=final.size,
        visibleBounds=vb,transparentOuterMargin=16))

def panel(path,width,height,bg=(57,43,32)):
    im=load(path);bb=im.getchannel('A').point(lambda a:255 if a>16 else 0).getbbox();im=im.crop(bb)
    im.thumbnail((width-24,height-24),Image.Resampling.LANCZOS)
    canvas=Image.new('RGBA',(width,height),bg+(255,));canvas.alpha_composite(im,((width-im.width)//2,(height-im.height)//2));return canvas

if assets:
    contact=Image.new('RGB',(1024,((len(assets)+2)//3)*356),(37,29,25));draw=ImageDraw.Draw(contact)
    for i,a in enumerate(assets):
        x,y=(i%3)*340,(i//3)*356
        contact.paste(panel(OUT/a['file'],328,300).convert('RGB'),(x+6,y+34))
        draw.text((x+10,y+6),a['name'],font=SMALL,fill='#eed9b7')
    contact.save(REV/'all-assets.jpg')
    pairs=Image.new('RGB',(1024,4*330),(37,29,25));d=ImageDraw.Draw(pairs)
    for i,key in enumerate(('bed_broken','table_broken','chair_broken','shelf_broken')):
        a=next((x for x in assets if x['key']==key),None)
        if not a:continue
        y=i*330;d.text((16,y+5),a['name']+' · исходник / сломанная версия',font=FONT,fill='#eed9b7')
        pairs.paste(panel(ENGINE.parent/a['reference'],480,282).convert('RGB'),(8,y+40))
        pairs.paste(panel(OUT/a['file'],512,282).convert('RGB'),(500,y+40))
    pairs.save(REV/'furniture-comparison.jpg')
    houses=Image.new('RGB',(1600,860),(44,35,29));d=ImageDraw.Draw(houses)
    for i,key in enumerate(('telfaren_meadow_house','telfaren_waterside_house')):
        a=next((x for x in assets if x['key']==key),None)
        if a:
            houses.paste(panel(OUT/a['file'],780,790).convert('RGB'),(i*800+10,60));d.text((i*800+24,18),a['name'],font=FONT,fill='#eed9b7')
    houses.save(REV/'two-homes.jpg')

    native=json.loads((HERE.parent/'asset-composer-project.json').read_text('utf-8'))
    t=copy.deepcopy(native['templates'][0]);e=copy.deepcopy(native['entities'][0]);ident='tavern-telfaren-homes'
    t.update(id=ident,name='Таверна и два жилых дома Тел’фарена',previewWidth=2400,previewHeight=1800,bones=[t['bones'][0]],boneParts=[])
    e.update(id=ident,templateId=ident,name=t['name'])
    native.update(id=ident+'-project',name=t['name'],activeEntityId=ident,assets={},templates=[t],entities=[e])
    layout=[]
    for i,a in enumerate(assets):
        key=a['key'];p=OUT/a['file'];im=load(p)
        native['assets'][key]=dict(id=key,name=a['name'],mimeType='image/png',width=im.width,height=im.height,dataUri='data:image/png;base64,'+base64.b64encode(p.read_bytes()).decode())
        if a['group']=='building':
            cx,cy=650+1100*(key=='telfaren_waterside_house'),1260;box=(1000,950)
        else:
            cx,cy=300+(i%5)*450,220+(i//5)*400;box=(380,340)
        scale=min(box[0]/im.width,box[1]/im.height,1)
        w,h=im.width*scale,im.height*scale
        bone=copy.deepcopy(t['bones'][0]);bone.update(id='art_'+str(i),name=a['name'],parentId='root');bone['restPose'].update(tx=cx-1200,ty=cy-900)
        t['bones'].append(bone);t['boneParts'].append(dict(id='image_'+str(i),boneId=bone['id'],content=dict(kind='raster',assetId=key),naturalWidth=w,naturalHeight=h,localX=0,localY=0,zOffset=i))
        layout.append(dict(key=key,center=[cx,cy],size=[w,h]))
    (HERE/'asset-composer-project.json').write_text(json.dumps(native,ensure_ascii=False),encoding='utf-8')
    (REV/'placements.json').write_text(json.dumps(layout,indent=2),encoding='utf-8')

(OUT/'manifest.json').write_text(json.dumps(dict(schemaVersion=1,id='tavern-telfaren-homes-art',status='artist-delivery-not-installed',assets=assets),ensure_ascii=False,indent=2),encoding='utf-8')
(HERE/'source-validation.json').write_text(json.dumps(checks,indent=2),encoding='utf-8')
html='''<!doctype html><html lang="ru"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Таверна и дома Тел’фарена</title><style>body{background:#251e1a;color:#ecdecc;font:16px/1.5 system-ui;margin:0}main{max-width:1180px;padding:26px;margin:auto}section{padding:18px;border:1px solid #5f4939;margin:20px 0;border-radius:12px;background:#30261f}h1,h2{font-family:Georgia,serif}img{max-width:100%;height:auto}a{color:#e4b578}.grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(240px,1fr));gap:16px}.prop{max-height:300px;display:block;margin:auto}</style><main><h1>Таверна и два дома Тел’фарена</h1><p>Небольшой художественный пакет: тарелка, миска, две кружки, стойка, четыре сломанных предмета и два жилых дома для лугов и берега. Рисунки ждут просмотра автора; подключает программист.</p><p><a href="delivery/manifest.json">PNG и размеры</a> · <a href="asset-composer-project.json" download>Проект со слоями</a> · <a href="NEXT_STAGE.md">Сдача и проверки</a></p><section><h2>Два небольших дома</h2><img src="review/two-homes.jpg"></section><section><h2>Мебель: исходная и сломанная</h2><img src="review/furniture-comparison.jpg"></section><section><h2>Все рисунки</h2><div class="grid">'''
for a in assets:html+=f'<section><h2>{a["name"]}</h2><img class="prop" src="delivery/{a["file"]}"><p>{a["key"]}</p></section>'
html+='</div></section><p><a href="native-export/tavern-telfaren-homes.png">Контрольный экспорт Composer</a>. В проекте каждый предмет — отдельный растровый слой; схема комнат, кисти и коллизии относятся к подключению программистом.</p></main></html>'
(HERE/'index.html').write_text(html,encoding='utf-8')
print(json.dumps(dict(assets=len(assets),clipped=sum(c['sourceClipped'] for c in checks))))
