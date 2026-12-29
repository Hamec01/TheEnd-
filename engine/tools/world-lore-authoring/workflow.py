"""Package original painted world art and build native Composer review projects."""
from pathlib import Path
from PIL import Image
import argparse,base64,copy,hashlib,html,json,re,subprocess,os

engine=Path(__file__).resolve().parents[2]
here=Path(__file__).parent
review=engine/'art-reviews/world-lore-v1'
pack=engine/'assets/materials-v1'
composer=Path(os.environ.get('THEEND_ASSET_COMPOSER_ROOT','E:/vectoreditor/artifacts/asset-composer'))
queue=json.loads((here/'queue.json').read_text('utf-8'))
specs={a['id']:a for a in queue}
parser=argparse.ArgumentParser();parser.add_argument('action',choices=['prepare','project','accept','verify']);parser.add_argument('ids',nargs='*');args=parser.parse_args()
ids=args.ids or list(specs)
assert set(ids)<=set(specs)
for folder in [review/'svg',review/'drafts',review/'native',review/'sources']:folder.mkdir(parents=True,exist_ok=True)
indexfile=review/'packing.json'
records={a['id']:a for a in json.loads(indexfile.read_text('utf-8'))}if indexfile.exists()else {}
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def save(path,data):path.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n','utf-8')

if args.action=='prepare':
    count=0
    for key in ids:
        jobfile=here/(key+'.json')
        if not jobfile.exists():continue
        j=json.loads(jobfile.read_text('utf-8'));src=Path(j['portableSource']);im=Image.open(src)
        assert im.mode=='RGBA'and im.getchannel('A').getextrema()[0]==0,('not RGBA/transparent',key)
        b=im.getchannel('A').point(lambda a:255 if a>24 else 0).getbbox();assert b,('empty',key)
        x,y,x2,y2=b;assert x>2 and y>2 and x2<im.width-2 and y2<im.height-2,('source clipped',key,b)
        x=max(0,x-2);y=max(0,y-2);x2=min(im.width,x2+2);y2=min(im.height,y2+2)
        w,h=x2-x,y2-y;s=(j['size']-8)/max(w,h);tw,th=round(w*s),round(h*s)
        if j.get('preserveCanvas'):
            assert im.size==(j['size'],j['size']),('canonical canvas size',key)
            x=y=4;x2=y2=j['size']-4;s=1;tw=th=j['size']-8
        data='data:image/png;base64,'+base64.b64encode(src.read_bytes()).decode()
        svg=f'<svg xmlns="http://www.w3.org/2000/svg" width="{tw+8}" height="{th+8}" viewBox="0 0 {tw+8} {th+8}"><defs><clipPath id="frame"><rect x="4" y="4" width="{tw}" height="{th}"/></clipPath></defs><g clip-path="url(#frame)"><image href="{data}" x="{4-x*s}" y="{4-y*s}" width="{im.width*s}" height="{im.height*s}"/></g></svg>'
        target=review/'drafts'/(key+'.png');svgpath=review/'svg'/(key+'.svg');svgpath.write_text(svg,'utf-8')
        previous=records.get(key,{})
        records[key]={**previous,'id':key,'source':src.as_posix(),'sourceSha256':sha(src),'svg':svgpath.as_posix(),'png':target.as_posix(),'crop':[x,y,x2,y2],'scale':s,'size':[tw+8,th+8],'reviewed':previous.get('reviewed',False)if previous.get('sourceSha256')==sha(src)else False}
        count+=1
    save(indexfile,list(records.values()));subprocess.run(['node',str(here/'render.mjs'),str(review)],check=True)
    print('Prepared',count,'original paintings; not installed or ticked until review')

if args.action=='project':
    selected=[records[k]for k in ids if k in records]
    old=json.loads((engine/'art-reviews/broken-props/asset-composer-project.json').read_text('utf-8'))
    template,entity=copy.deepcopy(old['templates'][0]),copy.deepcopy(old['entities'][0])
    p=copy.deepcopy(old);p.update(id='world-lore-v1-review',name='THE END · Лоровый мир · проверка',assets={},templates=[],entities=[],animationClips=[],items=[],spriteDocuments=[])
    def raster(key,file):
        im=Image.open(file);p['assets'][key]={'id':key,'name':key,'mimeType':'image/png','width':im.width,'height':im.height,'dataUri':'data:image/png;base64,'+base64.b64encode(file.read_bytes()).decode()};return im.size
    def part(key,w,h,x=0,y=None,z=0):return dict(id=key,boneId='root',content=dict(kind='raster',assetId=key),naturalWidth=w,naturalHeight=h,localX=x,localY=-h/2 if y is None else y,zOffset=z)
    def add(key,name,parts,w,h):
        t=copy.deepcopy(template);t.update(id=key,name=name,description='Оригинальная рисованная графика. Контроль размера и края.',bones=t['bones'][:1],slots=[],anchors={},previewWidth=w,previewHeight=h,thumbnailSvg='',boneParts=parts)
        e=copy.deepcopy(entity);e.update(id=key,name=name,templateId=key,entityType='static_object',activeAnimationClipId='',species='',slots=[])
        p['templates'].append(t);p['entities'].append(e)
    for r in selected:
        w,h=raster(r['id'],Path(r['png']));add(r['id'],r['id'],[part(r['id'],w,h)],max(320,w+40),max(256,h+40))
    groups={}
    for r in selected:groups.setdefault(r['id'].split('_')[0],[]).append(r)
    for prefix,items in groups.items():
        cols,cell,perpage=(4,480,8)if prefix=='tree'else(3,288,12)
        for start in range(0,len(items),perpage):
            batch=items[start:start+perpage];rows=(len(batch)+cols-1)//cols;W,H=cols*cell,rows*cell
            for label,colour in [('grass','#5d7837'),('dark','#344037'),('pink','#ac668a')]:
                names=''.join(f'<text x="{i%cols*cell+8}" y="{i//cols*cell+18}" font-size="12" font-family="sans-serif" fill="#ffffff">{html.escape(r["id"])}</text>'for i,r in enumerate(batch))
                svg=f'<svg xmlns="http://www.w3.org/2000/svg" width="{W}" height="{H}" viewBox="0 0 {W} {H}"><rect width="{W}" height="{H}" fill="{colour}"/>{names}</svg>'
                parts=[dict(id='background',boneId='root',content=dict(kind='vector',svgData=svg),naturalWidth=W,naturalHeight=H,localX=0,localY=-H/2,zOffset=-100)]
                for i,r in enumerate(batch):
                    a=p['assets'][r['id']];w,h=a['width'],a['height'];parts.append(part(r['id'],w,h,(i%cols+.5)*cell-W/2,-H+(i//cols+1)*cell-12-h/2))
                key=f'board_{prefix}_{start//perpage+1}_{label}';add(key,key,parts,W+40,H+40)
    # Opening an object may create an editable artwork document in Composer.
    # Start on an individual painting so review-board geometry stays untouched.
    p['activeEntityId']=p['entities'][0]['id']
    save(review/'native/asset-composer-project.json',p);save(review/'native/selection.json',[r['id']for r in selected]);print('Native project:',len(selected),'paintings,',len(p['entities'])-len(selected),'three-background review boards')

if args.action=='accept':
    assert args.ids,'Accept only explicit visually reviewed IDs'
    manifestText=(pack/'manifest.json').read_text('utf-8');manifest=json.loads(manifestText);assets={a['id']:a for a in manifest['assets']}
    page=engine/'docs/materials/index.html';text=page.read_text('utf-8');block=re.search(r'^<script type="text/plain" id="pictures">(.*?)</script>',text,re.S|re.M);body=block[1]
    for key in ids:
        r=records[key];j=specs[key];file=Path(r['png']);im=Image.open(file);b=im.getchannel('A').getbbox();assert im.mode=='RGBA'and max(im.size)==j['size']and b
        assert min(b[0],b[1],im.width-b[2],im.height-b[3])>=4,(key,b)
        target=pack/(key+'.png')
        if target.exists()and sha(target)!=sha(file):
            backup=review/'previous';backup.mkdir(exist_ok=True);target.rename(backup/target.name)
        import shutil
        shutil.copy2(file,target)
        prefix=key.split('_')[0];tree=prefix=='tree';bush=prefix=='bush';height=(10 if 'огромн'in j['description']else 7 if 'высок'in j['description']else 3 if 'низк'in j['description']else 5)if tree else 1 if prefix in ['node','vein']else 1.5 if 'высок'in j['description']else .7
        tw,th=im.width-8,im.height-8
        data=json.loads(re.search(r'^<script type="application/json" id="data">(.*?)</script>',text,re.S|re.M)[1]);names={m['id']:m.get('name',m['id'])for m in data.get('materials',[])}
        label={'tree':'Дерево','vein':'Жила','node':'Месторождение','bush':'Куст','plant':'Растение','cactus':'Кактус','moss':'Мох','mushroom':'Гриб'}[prefix]+': '+names.get(j['material'],j['material'])
        pivot=[tw/2,th]
        if tree:
            alpha=im.getchannel('A');strong=alpha.point(lambda v:255 if v>128 else 0).getbbox();xs=[]
            for row in range(max(strong[1],strong[3]-3),strong[3]):xs.extend(col for col in range(im.width)if alpha.getpixel((col,row))>128)
            authored=json.loads((here/(key+'.json')).read_text('utf-8'))
            baseX,baseY=authored.get('pivotPixels',[(min(xs)+max(xs))/2,strong[3]])
            pivot=[baseX-4,baseY-4]
            trunkfile=review/'trunks.json';trunks=json.loads(trunkfile.read_text('utf-8'))if trunkfile.exists()else{}
            trunks['pic_'+key]=dict(x=baseX/im.width,ground=baseY/im.height,radius=(max(xs)-min(xs)+1)/2/im.width);save(trunkfile,trunks)
        assets[key]=dict(id=key,name=label,description=j['description'],group='trees'if tree else'bushes'if bush else'materials',file=target.name,imageWidth=im.width,imageHeight=im.height,sourceRect=[4,4,tw,th],pivot=pivot,composerHeight=height*100,worldWidth=round(tw/th*height,3),propKind='tree'if tree else'bush'if bush else'rock',collisionRadius=0,sha256=sha(target),touchesCanvasEdge=False)
        r.update(reviewed=True,sha256=sha(target),alphaBounds=list(b),reviewMethod='normal painted art reviewed at final size on grass, dark and pink; native Composer project')
        body,n=re.subn(r'^\[ \] \| '+re.escape(key)+r' \|[^\n]*',lambda m:m[0].replace('[ ]','[x]',1)+' | engine/assets/materials-v1/'+target.name,body,flags=re.M)
        assert n==1 or re.search(r'^\[x\] \| '+re.escape(key)+r' \|',body,re.M),(key,n)
    assert page.read_text('utf-8')==text,'HTML changed concurrently; retry this explicit acceptance list'
    assert (pack/'manifest.json').read_text('utf-8')==manifestText,'Manifest changed concurrently; retry this explicit acceptance list'
    manifest['assets']=list(assets.values());save(pack/'manifest.json',manifest);page.write_text(text[:block.start(1)]+body+text[block.end(1):],'utf-8');save(indexfile,list(records.values()));print('Installed and ticked',len(ids),'reviewed paintings')

if args.action=='verify':
    manifest=json.loads((pack/'manifest.json').read_text('utf-8'));assets={a['id']:a for a in manifest['assets']};old=json.loads((review/'baseline-manifest.json').read_text('utf-8'))
    changed=set(specs)
    for a in old['assets']:
        if a['id']not in changed:assert a==assets[a['id']],('changed accepted record',a['id']);assert sha(pack/a['file'])==a['sha256']
    accepted=[]
    for r in records.values():
        if not r.get('reviewed'):continue
        a=assets[r['id']];file=pack/a['file'];im=Image.open(file);b=im.getchannel('A').getbbox()
        assert im.mode=='RGBA'and max(im.size)==specs[r['id']]['size']and sha(file)==a['sha256']==r['sha256']
        assert b and min(b[0],b[1],im.width-b[2],im.height-b[3])>=4
        accepted.append(r['id'])
    save(review/'validation.json',dict(accepted=accepted,pending=[k for k in specs if k not in accepted],baselineRecordsUnchanged=len(old['assets']),checks=['RGBA','long-side','4px-margin','SHA256','baseline-preserved']))
    print('Validated',len(accepted),'of',len(specs),'world paintings; previous',len(old['assets']),'records preserved')
