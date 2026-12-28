"""Pack painted death cels at one camera scale; preserve every idle byte."""
from pathlib import Path
from PIL import Image,ImageOps,ImageDraw
import json,shutil,hashlib

here=Path(__file__).parent;engine=here.parents[1]
out=engine/'assets/chibi-farm-v1'
public=Path('E:/vectoreditor/artifacts/asset-composer/public/asset-packs/chibi-farm-v1')
review=engine/'art-reviews/farm-death';review.mkdir(parents=True,exist_ok=True)
manifest=json.loads((out/'manifest.json').read_text('utf-8'))
jobs=json.loads((here/'death-jobs.json').read_text('utf-8'))
records={a['id']:a for a in manifest['animations']}
idle_hashes={a['id']:a['sha256'] for a in manifest['animations'] if a['action']=='idle'}
report=[]
for job in jobs:
    id=job['id'];key=id+'_death';dest=out/'sources'/f'{id}-death.png'
    source=Path(job['source'])
    if not source.exists():source=dest
    if source.resolve()!=dest.resolve():shutil.copy2(source,dest)
    image=Image.open(dest).convert('RGBA');cells=[];boxes=[]
    for i in range(8):
        cell=image.crop((round(i%4*image.width/4),round(i//4*image.height/2),round((i%4+1)*image.width/4),round((i//4+1)*image.height/2)))
        b=cell.getchannel('A').point(lambda a:255 if a>24 else 0).getbbox()
        assert b and b[0]>2 and b[1]>2 and b[2]<cell.width-2 and b[3]<cell.height-2,(id,i,b)
        cells.append(cell);boxes.append(b)
    idle=Image.open(out/'frames'/f'{id}_idle-right-0.png')
    ib=idle.getchannel('A').point(lambda a:255 if a>24 else 0).getbbox()
    # Frame 1 is standing and matches the idle length. Apply the same scale to every falling cel.
    scale=(ib[2]-ib[0])/(boxes[0][2]-boxes[0][0])
    strips={d:Image.new('RGBA',(4096,384)) for d in ['right','left']}
    evidence=[]
    for i in range(8):
        selected=min(i,5)  # settle at frame six and hold the exact same pixels thereafter
        cell,b=cells[selected],boxes[selected]
        b=(max(0,b[0]-2),max(0,b[1]-2),min(cell.width,b[2]+2),min(cell.height,b[3]+2))
        art=cell.crop(b).resize((round((b[2]-b[0])*scale),round((b[3]-b[1])*scale)),Image.Resampling.LANCZOS)
        x=round(256+(b[0]-cell.width/2)*scale);y=336-art.height
        assert x>=4 and y>=4 and x+art.width<=508 and y+art.height<=380,(id,i,x,y,art.size)
        frame=Image.new('RGBA',(512,384));frame.paste(art,(x,y))
        for d,im in [('right',frame),('left',ImageOps.mirror(frame))]:
            name=f'{key}-{d}-{i}.png';im.save(out/'frames'/name);shutil.copy2(out/'frames'/name,public/'frames'/name)
            strips[d].paste(im,(i*512,0))
        evidence.append({'sourceFrame':selected,'bounds':list(frame.getchannel('A').getbbox()),'scale':scale})
    files,hashes={},{}
    for d,im in strips.items():
        name=f'{key}-{d}.png';im.save(out/name);shutil.copy2(out/name,public/name)
        files[d]=name;hashes[d]=hashlib.sha256((out/name).read_bytes()).hexdigest()
    spec=next(s for s in manifest['species'] if s['id']==id)
    if 'death' not in spec['actions']:spec['actions'].append('death')
    records[key]=dict(id=key,beast=id,action='death',frames=8,frameWidth=512,frameHeight=384,sourceRects=[[i*512,0,512,384] for i in range(8)],pivot=[256,336],pixelsPerMetre=spec['pixelsPerMetre'],fps=10,durationMs=800,loop=False,holdLast=True,directions=files,sha256=hashes,registration=evidence)
    report.append({'id':id,'scale':scale,'lastThreeIdentical':True})
    print('Packed',key)
manifest['animations']=list(records.values())
manifest['status']='idle-and-death-art-review'
for a in manifest['animations']:
    if a['action']=='idle':assert a['sha256']==idle_hashes[a['id']]
    for d,f in a['directions'].items():
        data=(out/f).read_bytes();assert data==(public/f).read_bytes();assert hashlib.sha256(data).hexdigest()==a['sha256'][d]
for directory in [out,public]:(directory/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n','utf-8')
(out/'death-prompts.json').write_text(json.dumps(jobs,ensure_ascii=False,indent=2)+'\n','utf-8')
(review/'validation.json').write_text(json.dumps({'animals':report,'oldIdleStripsUnchanged':14,'totalActions':len(records)},indent=2)+'\n','utf-8')
for bg,color in [('grass','#5d7837'),('dark','#2f2a27')]:
    board=Image.new('RGB',(1400,300),color);draw=ImageDraw.Draw(board)
    for j,s in enumerate(manifest['species']):
        frame=Image.open(out/'frames'/f'{s["id"]}_death-right-7.png');ratio=96/s['pixelsPerMetre']
        frame=frame.resize((round(512*ratio),round(384*ratio)),Image.Resampling.LANCZOS)
        board.paste(frame,(j*200+100-round(256*ratio),250-round(336*ratio)),frame)
        draw.text((j*200+8,275),s['id'],fill='white')
    board.save(review/f'last-frame-{bg}.png')
motion=[]
for i in list(range(8))+[7]*8:
    board=Image.new('RGB',(1400,300),'#5d7837');draw=ImageDraw.Draw(board)
    for j,s in enumerate(manifest['species']):
        frame=Image.open(out/'frames'/f'{s["id"]}_death-right-{i}.png');ratio=96/s['pixelsPerMetre']
        frame=frame.resize((round(512*ratio),round(384*ratio)),Image.Resampling.LANCZOS)
        board.paste(frame,(j*200+100-round(256*ratio),250-round(336*ratio)),frame)
        draw.text((j*200+8,275),s['id'],fill='white')
    motion.append(board)
motion[0].save(review/'death-preview.webp',save_all=True,append_images=motion[1:],duration=100,loop=0,lossless=True)
