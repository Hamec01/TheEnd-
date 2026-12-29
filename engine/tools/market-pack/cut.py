"""Cuts the pictures of the market, the bakery and the orchard out of the author's Planetki sheets and draws the few that are missing."""
import sys,json,os,hashlib,math
from pathlib import Path
from PIL import Image,ImageDraw,ImageFilter
import numpy as np
from scipy import ndimage as nd
S=Path(sys.argv[1]); OUT=Path(sys.argv[2]); OUT.mkdir(parents=True,exist_ok=True); ENG=OUT.parent
P=200
def sheet(k):
    d=json.loads((S/f'{k}.json').read_text()); return Image.open(d['file']).convert('RGBA'),d['parts'],d['file']
def part(k,i,box=None):
    im,parts,_=sheet(k); a=np.array(im); lab,_n=nd.label(nd.binary_dilation(a[:,:,3]>40,iterations=3))
    x0,y0,x1,y1,l=parts[i]; x0-=2;y0-=2;x1+=2;y1+=2; x0=max(0,x0);y0=max(0,y0); c=a[y0:y1,x0:x1].copy(); c[lab[y0:y1,x0:x1]!=l]=0; r=Image.fromarray(c)
    if box: r=r.crop((box[0]-x0,box[1]-y0,box[2]-x0,box[3]-y0)); r=keep(r)
    return r.crop(r.getchannel('A').point(lambda v:255 if v>8 else 0).getbbox())
def keep(im):
    a=np.array(im); lab,n=nd.label(a[:,:,3]>40)
    if n>1:
        big=1+int(np.argmax(nd.sum(np.ones_like(lab),lab,range(1,n+1)))); a[(nd.binary_dilation(lab==big,iterations=2))==0]=0
    return Image.fromarray(a)
made=[]
def save(name,im,title,metres,source,**more):
    w=round(metres*P)
    if im.width>w: im=im.resize((w,max(1,round(im.height*w/im.width))),Image.LANCZOS)
    pad=4; c=Image.new('RGBA',(im.width+2*pad,im.height+2*pad)); c.paste(im,(pad,pad)); f=OUT/f'{name}.png'; c.save(f,optimize=True)
    made.append(dict(id=name,name=title,file=f.name,width=c.width,height=c.height,metres=round(metres,3),pivot=[c.width/2,c.height-pad],source=source,sha256=hashlib.sha256(f.read_bytes()).hexdigest(),**more))
def lib(name,im,title,group,height,source,category='building'):
    im.thumbnail((900,900),Image.LANCZOS); pad=8; c=Image.new('RGBA',(im.width+16,im.height+16)); c.paste(im,(pad,pad)); f=OUT/f'{name}.png'; c.save(f,optimize=True)
    made.append(dict(id='market_v1_'+name,name=title,category=category,group=group,file=f.name,imageWidth=c.width,imageHeight=c.height,sourceRect=[pad,pad,im.width,im.height],pivot=[im.width/2,im.height],composerHeight=round(height*100),worldWidth=round(height*im.width/im.height,2),collisionRadius=1,library=True,source=source,sha256=hashlib.sha256(f.read_bytes()).hexdigest()))
B,T,F,A,R=[ 'Planetki/Assets/buildings/foraging/'+os.path.basename(sheet(k)[2]) for k in ('bake','tools','fruit','tree','props')]
# --- what stands on the map ---
for a in [('oven','bake',0,'Хлебная печь','settlement',4.0,B),('wood_shed','bake',1,'Дровяной навес','settlement',3.6,B),('flour_store','bake',2,'Навес с мукой','settlement',3.8,B),('water_jar','bake',3,'Кувшин с водой','props',2.0,B,'environment'),
 ('bread_stall','bake',6,'Прилавок с навесом','shops',4.4,B),('canopy_stall','fruit',5,'Навес торговца','shops',3.8,F),('fruit_shed','fruit',6,'Фруктовая лавка','shops',4.2,F),
 ('apple_tree','tree',1,'Яблоня','orchard',6.6,A,'environment'),('scarecrow','props',21,'Пугало','props',2.6,R,'environment'),('ladder','fruit',0,'Садовая лестница','props',2.8,F,'environment')]: lib(a[0],part(a[1],a[2]),*a[3:])
im=Image.open(Path(sheet('bake')[2]).parent/'extracted'/'seed_store.png').convert('RGBA'); lib('granary',im.crop(im.getchannel('A').point(lambda v:255 if v>8 else 0).getbbox()),'Амбар','settlement',9.5,'Planetki/Assets/buildings/foraging/extracted/seed_store.png')
# --- wares and tools ---
save('dough_table',part('bake',4),'Стол для теста',1.7,B)
save('basket_loaves',part('tools',13,(508,1040,660,1200)),'Корзина хлеба',.62,T); save('basket_long',part('tools',13,(656,1008,848,1200)),'Корзина батонов',.66,T)
save('tray_loaves',part('tools',13,(822,1018,1074,1214)),'Лоток хлеба',.85,T); save('tray_buns',part('tools',13,(1026,1028,1250,1210)),'Лоток булок',.8,T)
save('basket_apples',part('fruit',1),'Корзина яблок',.72,F); save('crate_apples',part('fruit',10),'Ящик яблок',.72,F); save('basket_empty',part('props',43),'Корзина',.5,R)
save('peel',part('tools',7),'Хлебная лопата',1.45,T); save('dough_bowl',part('tools',10),'Миска теста',.42,T)
# a single apple of the tree, by its round
im,_,_=sheet('tree'); r=im.crop((672,612,728,674)); m=Image.new('L',r.size,0); ImageDraw.Draw(m).ellipse((1,5,54,60),fill=255); ImageDraw.Draw(m).ellipse((20,0,36,14),fill=255); m=m.filter(ImageFilter.GaussianBlur(.7)); r.putalpha(Image.fromarray(np.minimum(np.array(m),np.array(r.getchannel('A'))))); save('apple',r,'Яблоко',.24,A)
# a single flatbread off the slab
im,_,_=sheet('tools'); r=im.crop((497,163,596,222)); m=Image.new('L',r.size,0); ImageDraw.Draw(m).ellipse((2,2,96,56),fill=255); r.putalpha(m.filter(ImageFilter.GaussianBlur(.7))); flat=r
stack=Image.new('RGBA',(110,100))
for i in range(5): stack.alpha_composite(flat,(5+(i%2)*3,38-i*9+0))
save('flatbread',flat,'Лепёшка',.42,T); save('stack_flatbread',stack.crop(stack.getbbox()),'Стопка лепёшек',.46,T)
# a single round loaf off the rack
im,_,_=sheet('tools'); a=part('tools',13,(822,1018,1074,1214)); r=im.crop((933,1034,1015,1092)); m=Image.new('L',r.size,0); ImageDraw.Draw(m).ellipse((2,1,79,49),fill=255); r.putalpha(m.filter(ImageFilter.GaussianBlur(.7))); save('loaf',r,'Хлеб',.4,T)
# --- drawn here until an artist draws them: three pies and the curd bun ---
rng=np.random.default_rng(7)
def pie(fill,lattice,seed,bun=False):
    k=4; W,H=150*k,96*k; im=Image.new('RGBA',(W,H)); d=ImageDraw.Draw(im); line=(58,30,16,255); cx,cy=W/2,40*k; rx,ry=60*k,33*k; g=np.random.default_rng(seed)
    def oval(x,y,a,b,c,o=None,w=0): d.ellipse((x-a,y-b,x+a,y+b),fill=c,outline=o,width=w)
    deep=20*k if not bun else 13*k
    # the side
    oval(cx,cy+deep,rx*.9,ry*.88,(150,84,34,255),line,3*k); d.polygon([(cx-rx,cy),(cx+rx,cy),(cx+rx*.9,cy+deep),(cx-rx*.9,cy+deep)],fill=(176,104,44,255)); d.line([(cx-rx,cy),(cx-rx*.9,cy+deep)],fill=line,width=3*k); d.line([(cx+rx,cy),(cx+rx*.9,cy+deep)],fill=line,width=3*k)
    oval(cx,cy+deep-3*k,rx*.88,ry*.84,(176,104,44,255))
    # the crimped edge
    n=22 if not bun else 16
    for i in sorted(range(n),key=lambda i:math.sin(i*math.tau/n)):
        t=i*math.tau/n; x,y=cx+math.cos(t)*rx*.92,cy+math.sin(t)*ry*.9; q=10*k if not bun else 13*k; oval(x,y,q,q*.78,(206,136,62,255),line,2*k); oval(x-2*k,y-2.5*k,q*.55,q*.36,(240,190,112,255))
    oval(cx,cy,rx*.8,ry*.76,(120,60,28,255)); oval(cx,cy+k,rx*.76,ry*.72,fill[0])
    for _ in range(70 if not bun else 34):
        t=g.uniform(0,math.tau); s=math.sqrt(g.uniform(0,1)); x,y=cx+math.cos(t)*rx*.68*s,cy+math.sin(t)*ry*.62*s; q=g.uniform(4.5,7.5)*k; c=fill[1+int(g.integers(len(fill)-1))]; oval(x,y,q,q*.78,c,tuple(int(v*.55) for v in c[:3])+(255,),k); oval(x-q*.3,y-q*.3,q*.28,q*.2,(255,255,255,120))
    if lattice:
        lay=Image.new('RGBA',(W,H)); e=ImageDraw.Draw(lay)
        for s in (-1,1):
            for o in (-.52,-.17,.17,.52):
                x0,y0=cx+o*rx*1.3-rx*.7,cy-s*ry*1.0; x1,y1=cx+o*rx*1.3+rx*.7,cy+s*ry*1.0
                e.line((x0,y0,x1,y1),fill=line,width=11*k); e.line((x0,y0,x1,y1),fill=(218,150,74,255),width=7*k); e.line((x0,y0-1.6*k,x1,y1-1.6*k),fill=(244,198,122,255),width=2*k)
        m=Image.new('L',(W,H)); ImageDraw.Draw(m).ellipse((cx-rx*.8,cy-ry*.76,cx+rx*.8,cy+ry*.76),fill=255); lay.putalpha(Image.fromarray(np.minimum(np.array(lay.getchannel('A')),np.array(m)))); im.alpha_composite(lay)
    a=np.array(im).astype(float); a[:,:,:3]*=1+rng.normal(0,.035,a.shape[:2])[:,:,None]; im=Image.fromarray(np.clip(a,0,255).astype('uint8')).resize((W//k*2,H//k*2),Image.LANCZOS); return im.crop(im.getbbox())
OWN='нарисовано программой, ждёт художника'
save('pie_berry',pie([(92,20,44,255),(156,28,58,255),(112,24,86,255),(190,44,60,255)],True,1),'Ягодный пирог',.52,OWN,temporary=True)
save('pie_apple',pie([(206,142,52,255),(238,196,96,255),(228,170,74,255),(214,120,56,255)],True,2),'Яблочный пирог',.52,OWN,temporary=True)
save('pie_mushroom',pie([(112,76,44,255),(176,132,88,255),(146,98,60,255),(206,174,130,255)],False,3),'Грибной пирог',.52,OWN,temporary=True)
save('vatrushka',pie([(246,232,200,255),(252,244,222,255),(248,226,180,255),(176,36,62,255)],False,4,True),'Ватрушка',.38,OWN,temporary=True)
# baskets of berries and of mushrooms: the empty one, filled
for n,ic in (('berries','icon_berries'),('mushrooms','icon_mushrooms')):
    f=next(ENG.glob(f'**/{ic}.png'),None); print(n,f)
    if f is None: continue
    b=part('props',43).copy(); q=Image.open(f).convert('RGBA'); q=q.crop(q.getbbox()); q.thumbnail((40,40),Image.LANCZOS); g=np.random.default_rng(5); top=Image.new('RGBA',b.size)
    cx,cy=b.width*.5,b.height*.47
    for i in range(16): t=g.uniform(0,math.tau); s=math.sqrt(g.uniform(0,1)); top.alpha_composite(q.rotate(g.uniform(-30,30),expand=True),(max(0,int(cx+math.cos(t)*22*s-20)),max(0,int(cy+math.sin(t)*9*s-22))))
    b.alpha_composite(top); save('basket_'+n,b,'Корзина: '+n,.5,R)
json.dump(dict(schemaVersion=1,id='market-v1',name='THE END · Рынок и пекарня',pixelsPerMetre=P,assets=made),open(OUT/'manifest.json','w',encoding='utf8'),ensure_ascii=False,indent=2)
W=Image.new('RGB',(1500,1150),(120,150,110)); x=y=0; d=ImageDraw.Draw(W)
for a in made:
    q=Image.open(OUT/a['file']); q.thumbnail((205,180)); W.paste(q,(x,y),q); d.text((x,y+182),a['id']+' %dx%d'%(a.get('width',a.get('imageWidth')),a.get('height',a.get('imageHeight'))),fill='white'); x+=213
    if x>1300: x=0;y+=205
W.save(S/'cut.jpg')
