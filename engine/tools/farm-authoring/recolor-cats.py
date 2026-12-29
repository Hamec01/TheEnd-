"""Native SVG palette variants of the accepted cat; no newly generated poses."""
from pathlib import Path
from PIL import Image
import json,base64,copy,hashlib,sys

engine=Path(__file__).resolve().parents[2];pack=engine/'assets/chibi-farm-v1'
out=engine/'art-reviews/cat-palette-variants';out.mkdir(exist_ok=True)
for folder in ['svg','frames']:(out/folder).mkdir(exist_ok=True)
m=json.loads((pack/'manifest.json').read_text('utf-8'))
motions=[a for a in m['animations']if a['beast']=='cat_tabby']
palette={
 'cat_ginger':{'name':'Рыжая кошка','r':[.008,.19,.42,.67,.91,1],'g':[.005,.06,.18,.36,.65,.95],'b':[.003,.018,.035,.075,.22,.85]},
 'cat_black':{'name':'Чёрная кошка','r':[.008,.025,.055,.095,.15,.23],'g':[.01,.03,.065,.11,.17,.25],'b':[.012,.035,.075,.125,.19,.275]},
}
jobs=[];sourceHashes={};landmarks=[]

def features(im):
    rgba=im.convert('RGBA');b=rgba.getchannel('A').getbbox()
    if not b:return [],None
    px=rgba.load();candidates=set()
    for y in range(b[1],min(b[3],b[1]+round((b[3]-b[1])*.68))):
        for x in range(b[0]+round((b[2]-b[0])*.58),b[2]):
            r,g,blue,a=px[x,y]
            if a>180 and r-blue>55 and g-blue>43 and g>85:candidates.add((x,y))
    eyes=[]
    while candidates:
        todo=[candidates.pop()];component=[]
        while todo:
            q=todo.pop();component.append(q);x,y=q
            for n in [(x-1,y),(x+1,y),(x,y-1),(x,y+1)]:
                if n in candidates:candidates.remove(n);todo.append(n)
        if 2<=len(component)<=70:eyes+=component
    if not eyes:return [],None
    ex=sum(x for x,y in eyes)/len(eyes);ey=sum(y for x,y in eyes)/len(eyes)
    ear=[]
    for y in range(max(b[1],int(ey-50)),max(b[1],int(ey-10))):
        for x in range(max(b[0],int(ex-40)),min(b[2],int(ex+2))):
            if px[x,y][3]>180:ear.append((x,y))
    notch=None
    if ear:
        top=min(y for x,y in ear);row=[x for x,y in ear if top+5<=y<=top+7]
        if row and ey-top>15:notch=[max(row),top+6]
    return eyes,notch

for motion in motions:
    for frame in range(8):
        src=pack/'frames'/f'cat_tabby_{motion["action"]}-right-{frame}.png'
        raw=src.read_bytes();sourceHashes[src.as_posix()]=hashlib.sha256(raw).hexdigest()
        im=Image.open(src);assert im.size==(512,384)
        eyePixels,notch=features(im)
        # A hidden/closed eye has no retained yellow pixels and no inferred notch.
        eyeClip=''.join(f'<rect x="{x}" y="{y}" width="1" height="1"/>'for x,y in eyePixels)
        image=f'<image href="data:image/png;base64,{base64.b64encode(raw).decode()}" width="512" height="384"/>'
        for key,pal in palette.items():
            notchHere=notch if key=='cat_ginger' and motion['action'] not in ['death','sleep','eat'] else None
            mask=''
            if notchHere:
                x,y=notchHere
                mask=f'<mask id="ear"><rect width="512" height="384" fill="white"/><path d="M{x+3} {y-4}L{x-4} {y}L{x+3} {y+4}Z" fill="black"/></mask>'
            channels=''.join(f'<feFunc{c.upper()} type="table" tableValues="'+ ' '.join(map(str,pal[c]))+'"/>'for c in ['r','g','b'])
            eyeSvg='<svg xmlns="http://www.w3.org/2000/svg" width="512" height="384">'+eyeClip+'</svg>'
            eyeUri='data:image/svg+xml;base64,'+base64.b64encode(eyeSvg.encode()).decode()
            defs=f'<filter id="coat" x="0" y="0" width="1" height="1" color-interpolation-filters="sRGB"><feColorMatrix in="SourceGraphic" type="saturate" values="0" result="grey"/><feComponentTransfer in="grey" result="fur">{channels}<feFuncA type="identity"/></feComponentTransfer><feImage href="{eyeUri}" x="0" y="0" width="512" height="384" result="eyeMask"/><feComposite in="SourceGraphic" in2="eyeMask" operator="in" result="eyes"/><feComposite in="eyes" in2="fur" operator="atop"/></filter>'+mask
            drawing=f'<g filter="url(#coat)">{image}</g>'
            if notchHere:drawing='<g mask="url(#ear)">'+drawing+'</g>'
            svg=f'<svg xmlns="http://www.w3.org/2000/svg" width="512" height="384" viewBox="0 0 512 384"><defs>{defs}</defs>{drawing}</svg>'
            name=f'{key}_{motion["action"]}-right-{frame}'
            (out/'svg'/(name+'.svg')).write_text(svg,'utf-8')
            jobs.append(dict(id=key,action=motion['action'],frame=frame,svg=(out/'svg'/(name+'.svg')).as_posix(),png=(out/'frames'/(name+'.png')).as_posix()))
            landmarks.append(dict(id=key,action=motion['action'],frame=frame,yellowEyePixels=len(eyePixels),earNotch=notchHere))

(out/'jobs.json').write_text(json.dumps(jobs,ensure_ascii=False,indent=2)+'\n','utf-8')
(out/'source-hashes.json').write_text(json.dumps(sourceHashes,indent=2)+'\n','utf-8')
(out/'landmarks.json').write_text(json.dumps(landmarks,ensure_ascii=False,indent=2)+'\n','utf-8')
(out/'palette.json').write_text(json.dumps(palette,ensure_ascii=False,indent=2)+'\n','utf-8')

# Native authoring proof: exact same accepted pose, original and two SVG recolours.
p=json.loads((engine/'art-reviews/broken-props/asset-composer-project.json').read_text('utf-8'));base=copy.deepcopy(p['templates'][0]);ent=copy.deepcopy(p['entities'][0])
p.update(id='cat-palette-authoring',name='THE END · Та же кошка · три окраса',assets={},templates=[],entities=[],animationClips=[],items=[],spriteDocuments=[])
for action in ['idle','walk','run','attack','sleep','death']:
    parts=[]
    for column,key in enumerate(['cat_tabby','cat_ginger','cat_black']):
        if key=='cat_tabby':
            raw=(pack/'frames'/f'cat_tabby_{action}-right-0.png').read_bytes();svg='<svg xmlns="http://www.w3.org/2000/svg" width="512" height="384"><image href="data:image/png;base64,'+base64.b64encode(raw).decode()+'" width="512" height="384"/></svg>'
        else:svg=(out/'svg'/f'{key}_{action}-right-0.svg').read_text('utf-8')
        parts.append(dict(id=key,boneId='root',content=dict(kind='vector',svgData=svg),naturalWidth=512,naturalHeight=384,localX=(column-1)*420,localY=-192,zOffset=0))
    t=copy.deepcopy(base);t.update(id=action,name=action+' · исходная, рыжая, чёрная',bones=t['bones'][:1],slots=[],anchors={},previewWidth=1360,previewHeight=430,thumbnailSvg='',boneParts=parts)
    p['templates'].append(t);e=copy.deepcopy(ent);e.update(id=action,name=t['name'],templateId=action,entityType='animal',activeAnimationClipId='',species='',slots=[]);p['entities'].append(e)
p['activeEntityId']='idle';(out/'asset-composer-project.json').write_text(json.dumps(p,ensure_ascii=False,separators=(',',':')),'utf-8')
print('Prepared',len(jobs),'SVG colour variants from',len(motions),'existing motions; original poses and alpha retained except small ginger ear notch')
