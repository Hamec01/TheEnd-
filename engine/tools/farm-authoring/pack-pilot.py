"""Convert painted source cels to fixed-size RGBA sheets; no generated motion."""
from pathlib import Path
from PIL import Image, ImageOps, ImageDraw
import json, hashlib, shutil, statistics

here = Path(__file__).parent
engine = here.parents[1]
out = engine / 'assets/chibi-farm-v1'
public = Path('E:/vectoreditor/artifacts/asset-composer/public/asset-packs/chibi-farm-v1')
review = engine / 'art-reviews/farm-pilot'
specs = json.loads((here / 'species.json').read_text('utf-8'))
ids = ['dog_mutt','cat_tabby','hen_brown','rooster_red','cow_spotted','pig_pink','sheep_white']
jobs = json.loads((here / 'pilot-jobs.json').read_text('utf-8'))
for folder in [out, out/'sources', out/'frames', public, public/'frames', review]:
    folder.mkdir(parents=True, exist_ok=True)
old=json.loads((out/'manifest.json').read_text('utf-8')) if (out/'manifest.json').exists() else {}
animations=[a for a in old.get('animations',[]) if a['action']!='idle']
species, calibration = [], {}
for id in ids:
    spec = next(s for s in specs if s['id'] == id)
    job = jobs[id]
    source = Path(job['source'])
    if not source.exists():
        source = out/'sources'/f'{id}-idle.png'
    image = Image.open(source).convert('RGBA')
    assert image.getchannel('A').getextrema()[0] == 0
    if source.resolve() != (out/'sources'/f'{id}-idle.png').resolve():
        shutil.copy2(source, out/'sources'/f'{id}-idle.png')
    cells, boxes = [], []
    for i in range(8):
        x,y = round(i%4*image.width/4),round(i//4*image.height/2)
        x2,y2 = round((i%4+1)*image.width/4),round((i//4+1)*image.height/2)
        cell = image.crop((x,y,x2,y2))
        b = cell.getchannel('A').point(lambda a:255 if a>24 else 0).getbbox()
        assert b and b[0]>2 and b[1]>2 and b[2]<cell.width-2 and b[3]<cell.height-2,(id,i,b)
        cells.append(cell); boxes.append(b)
    rw = statistics.median(b[2]-b[0] for b in boxes)
    rh = statistics.median(b[3]-b[1] for b in boxes)
    scale = min(spec['lengthMetres']*spec['pixelsPerMetre']/rw,spec['heightMetres']*spec['pixelsPerMetre']/rh)
    calibration[id] = {'scale':scale,'medianSourceBounds':[rw,rh],'method':'one fixed camera scale for all eight cels'}
    strips = {d:Image.new('RGBA',(4096,384)) for d in ['right','left']}
    for i,(cell,b) in enumerate(zip(cells,boxes)):
        b = (max(0,b[0]-2),max(0,b[1]-2),min(cell.width,b[2]+2),min(cell.height,b[3]+2))
        art = cell.crop(b).resize((round((b[2]-b[0])*scale),round((b[3]-b[1])*scale)),Image.Resampling.LANCZOS)
        x = round(256+(b[0]-cell.width/2)*scale); y = 336-art.height
        assert x>=4 and y>=4 and x+art.width<=508 and y+art.height<=380,(id,i,x,y,art.size)
        frame = Image.new('RGBA',(512,384)); frame.paste(art,(x,y))
        for d,im in [('right',frame),('left',ImageOps.mirror(frame))]:
            name=f'{id}_idle-{d}-{i}.png'; im.save(out/'frames'/name);shutil.copy2(out/'frames'/name,public/'frames'/name)
            strips[d].paste(im,(i*512,0))
    directions,hashes={},{}
    for d,strip in strips.items():
        name=f'{id}_idle-{d}.png'; strip.save(out/name);shutil.copy2(out/name,public/name)
        directions[d]=name;hashes[d]=hashlib.sha256((out/name).read_bytes()).hexdigest()
    animations.append(dict(id=id+'_idle',beast=id,action='idle',frames=8,frameWidth=512,frameHeight=384,sourceRects=[[i*512,0,512,384] for i in range(8)],pivot=[256,336],pixelsPerMetre=spec['pixelsPerMetre'],fps=6,durationMs=8000/6,loop=True,holdLast=False,directions=directions,sha256=hashes))
    species.append({**spec,'actions':['idle']+[a['action'] for a in animations if a['beast']==id and a['action']!='idle'],'plannedActions':spec['actions']})
    print('Packed',id)
manifest=dict(schemaVersion=1,id='chibi-farm-v1',name='THE END · Домашние животные · проба',status='pilot-art-review-pending',mode='built-in image_gen',frameSize=[512,384],pivot=[256,336],directions=['right','left'],leftMethod='mirror each frame once, preserve time order',species=species,calibration=calibration,animations=animations)
for folder in [out,public]:
    (folder/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n','utf-8')
(out/'prompts.json').write_text(json.dumps(jobs,ensure_ascii=False,indent=2)+'\n','utf-8')
for bg,color in [('grass','#5d7837'),('dark','#2f2a27')]:
    board=Image.new('RGB',(1400,300),color); draw=ImageDraw.Draw(board)
    for j,s in enumerate(species):
        frame=Image.open(out/'frames'/f'{s["id"]}_idle-right-0.png')
        # All animals at the same physical camera scale: 96 px/metre.
        ratio=96/s['pixelsPerMetre']; frame=frame.resize((round(512*ratio),round(384*ratio)),Image.Resampling.LANCZOS)
        x=j*200+100-round(256*ratio);y=250-round(336*ratio)
        board.paste(frame,(x,y),frame);draw.text((j*200+8,275),s['id'],fill='white')
    board.save(review/f'lineup-{bg}.png')
motion=[]
for i in range(8):
    board=Image.new('RGB',(1400,300),'#5d7837'); draw=ImageDraw.Draw(board)
    for j,s in enumerate(species):
        frame=Image.open(out/'frames'/f'{s["id"]}_idle-right-{i}.png');ratio=96/s['pixelsPerMetre']
        frame=frame.resize((round(512*ratio),round(384*ratio)),Image.Resampling.LANCZOS)
        board.paste(frame,(j*200+100-round(256*ratio),250-round(336*ratio)),frame)
        draw.text((j*200+8,275),s['id'],fill='white')
    motion.append(board)
motion[0].save(review/'idle-preview.webp',save_all=True,append_images=motion[1:],duration=167,loop=0,lossless=True)
