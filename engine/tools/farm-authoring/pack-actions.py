"""Convert generated farm motion cels and register only complete source sheets."""
from pathlib import Path
from PIL import Image,ImageOps,ImageDraw
import json,shutil,hashlib,sys

here=Path(__file__).parent;engine=here.parents[1]
out=engine/'assets/chibi-farm-v1'
public=Path('E:/vectoreditor/artifacts/asset-composer/public/asset-packs/chibi-farm-v1')
review=engine/'art-reviews/farm-actions';review.mkdir(parents=True,exist_ok=True)
manifest=json.loads((out/'manifest.json').read_text('utf-8'))
records={a['id']:a for a in manifest['animations']}
failures=[]
jobs={}
for path in sorted((here/'selected').glob('*.json'),key=lambda p:('correction' in p.name,len(p.name),p.name)):
    job=json.loads(path.read_text('utf-8'));jobs[(job['id'],job['action'])]=job
for job in jobs.values():
    id,action=job['id'],job['action'];key=id+'_'+action
    source=Path(job['source']);saved=out/'sources'/f'{id}-{action}.png'
    if not source.exists():source=saved
    image=Image.open(source).convert('RGBA');cells=[];boxes=[]
    for i in range(8):
        cell=image.crop((round(i%4*image.width/4),round(i//4*image.height/2),round((i%4+1)*image.width/4),round((i//4+1)*image.height/2)))
        b=cell.getchannel('A').point(lambda a:255 if a>24 else 0).getbbox()
        cells.append(cell);boxes.append(b)
    if any(not b or b[0]<=2 or b[1]<=2 or b[2]>=cells[i].width-2 or b[3]>=cells[i].height-2 for i,b in enumerate(boxes)):
        failures.append({'id':key,'reason':'source background/cell edge','bounds':boxes});continue
    # One physical camera scale per species, normalized for the source sheet resolution.
    idle_source=Image.open(out/'sources'/f'{id}-idle.png')
    scale=manifest['calibration'][id]['scale']*idle_source.width/image.width
    frames=[]
    for i,(cell,b) in enumerate(zip(cells,boxes)):
        b=(max(0,b[0]-2),max(0,b[1]-2),min(cell.width,b[2]+2),min(cell.height,b[3]+2))
        art=cell.crop(b).resize((round((b[2]-b[0])*scale),round((b[3]-b[1])*scale)),Image.Resampling.LANCZOS)
        x=round(256+(b[0]-cell.width/2)*scale)
        airborne=([0,0,14,0,0,12,0,0][i] if action=='run' else 0)
        y=336-art.height-airborne
        if x<4 or y<4 or x+art.width>508 or y+art.height>380:
            failures.append({'id':key,'reason':'output edge','frame':i,'bounds':[x,y,*art.size]});break
        frame=Image.new('RGBA',(512,384));frame.paste(art,(x,y));frames.append(frame)
    if len(frames)!=8:continue
    if source.resolve()!=saved.resolve():shutil.copy2(source,saved)
    directions,hashes={},{}
    for d in ['right','left']:
        strip=Image.new('RGBA',(4096,384))
        for i,frame in enumerate(frames):
            im=frame if d=='right' else ImageOps.mirror(frame)
            filename=f'{key}-{d}-{i}.png';im.save(out/'frames'/filename);shutil.copy2(out/'frames'/filename,public/'frames'/filename)
            strip.paste(im,(i*512,0))
        filename=f'{key}-{d}.png';strip.save(out/filename);shutil.copy2(out/filename,public/filename)
        directions[d]=filename;hashes[d]=hashlib.sha256((out/filename).read_bytes()).hexdigest()
    spec=next(s for s in manifest['species'] if s['id']==id)
    if action not in spec['actions']:spec['actions'].append(action)
    records[key]=dict(id=key,beast=id,action=action,frames=8,frameWidth=512,frameHeight=384,sourceRects=[[i*512,0,512,384] for i in range(8)],pivot=[256,336],pixelsPerMetre=spec['pixelsPerMetre'],fps=job['fps'],durationMs=8000/job['fps'],loop=job['loop'],holdLast=not job['loop'],directions=directions,sha256=hashes)
    for bg,color in [('grass','#5d7837'),('dark','#2f2a27')]:
        board=Image.new('RGB',(1024,768),color);draw=ImageDraw.Draw(board)
        for i,frame in enumerate(frames):
            im=frame.resize((256,192),Image.Resampling.LANCZOS)
            x=i%4*256;y=i//4*384;board.paste(im,(x,y+80),im);draw.text((x+8,y+300),f'{key} {i+1}',fill='white')
        board.save(review/f'{key}-{bg}.png')
    frames_rgb=[]
    for frame in frames:
        bg=Image.new('RGBA',frame.size,'#344037');bg.alpha_composite(frame);frames_rgb.append(bg.convert('RGB'))
    frames_rgb[0].save(review/f'{key}.webp',save_all=True,append_images=frames_rgb[1:],duration=round(1000/job['fps']),loop=0,lossless=True)
    print('Packed',key)
manifest['animations']=list(records.values())
for folder in [out,public]:(folder/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n','utf-8')
(review/'packing-failures.json').write_text(json.dumps(failures,indent=2)+'\n','utf-8')
print('Actions',len(records),'failed',len(failures))
if failures:print(json.dumps(failures,indent=2));sys.exit(1)
