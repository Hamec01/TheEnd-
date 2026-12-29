"""Editable Composer recolour of the accepted pig; source paint supplies the markings."""
from pathlib import Path
from PIL import Image
import base64, colorsys, copy, hashlib, json, re

engine = Path(__file__).resolve().parents[2]
pack = engine / 'assets/chibi-farm-v1'
out = engine / 'art-reviews/spotted-pig-palette'
for folder in [out, out/'svg', out/'frames']:
    folder.mkdir(parents=True, exist_ok=True)
manifest = json.loads((pack/'manifest.json').read_text('utf-8'))
motions = [a for a in manifest['animations'] if a['beast']=='pig_pink']
assert len(motions)==8
page = (engine/'docs/materials/index.html').read_text('utf-8')
for a in motions:
    assert re.search(r'^\[ \] \| pig_spotted_'+a['action']+r' \|',page,re.M), a['action']
baseline = out/'baseline-manifest.json'
if not baseline.exists():
    baseline.write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n','utf-8')

def uri(raw, mime='image/png'):
    return 'data:'+mime+';base64,'+base64.b64encode(raw).decode()

def mask_uri(rows):
    # Run-length SVG masks remain editable and do not resample any source pixel.
    rects=[]
    for y,row in enumerate(rows):
        x=0
        while x<len(row):
            value=row[x];end=x+1
            while end<len(row) and row[end]==value:end+=1
            if value:rects.append(f'<rect x="{x}" y="{y}" width="{end-x}" height="1" opacity="{value/255:.5f}"/>')
            x=end
    return uri(('<svg xmlns="http://www.w3.org/2000/svg" width="512" height="384">'+''.join(rects)+'</svg>').encode(),'image/svg+xml')

def channels(values):
    return ''.join(f'<feFunc{c} type="table" tableValues="'+ ' '.join(map(str,vs))+'"/>' for c,vs in zip('RGB',values))+'<feFuncA type="identity"/>'

def clamp(x):return max(0,min(1,x))

cream=[0,.19,.43,.70,.90,1]
coal=[0,.025,.055,.105,.18,.29]
palette={'pig_spotted':dict(name='Пятнистая свинья',baseId='pig_pink',description='Светлая шкура с угольно-чёрными пятнами; сохранены рисованная фактура, розовые уши и пятачок, исходные позы pig_pink.',r=cream,g=[v*.97 for v in cream],b=[v*.91 for v in cream])}
jobs=[];hashes={};landmarks=[]
for motion in motions:
    for i in range(8):
        source=pack/'frames'/f'pig_pink_{motion["action"]}-right-{i}.png'
        raw=source.read_bytes();hashes[source.as_posix()]=hashlib.sha256(raw).hexdigest()
        image=Image.open(source).convert('RGBA');bounds=image.getchannel('A').getbbox();px=image.load()
        spots=[[0]*512 for _ in range(384)];skin=[[0]*512 for _ in range(384)]
        for y in range(bounds[1],bounds[3]):
            for x in range(bounds[0],bounds[2]):
                r,g,b,a=px[x,y]
                if a<8:continue
                h,s,v=colorsys.rgb_to_hsv(r/255,g/255,b/255)
                rx=(x-bounds[0])/(bounds[2]-bounds[0]);ry=(y-bounds[1])/(bounds[3]-bounds[1])
                # Brown painted pigmentation follows the actual skin in each cel.
                # Its brushy boundary is the mask, never a screen-space moving oval.
                weight=clamp((h-.043)/.013)*clamp((.77-v)/.15)*clamp((s-.12)/.12)
                if rx<.65 and ry>.24:spots[y][x]=round(weight*255)
                # Keep the original rose-coloured snout and interior ear paint.
                # The snout can rise above the ear during hurt/voice: do not
                # constrain its mask to the lower portion of the image.
                if rx>.88:skin[y][x]=255
                elif .46<rx<.82 and ry<.53 and h<.032 and s>.23:skin[y][x]=255
        spotMask=mask_uri(spots);skinMask=mask_uri(skin)
        light=channels([cream,[v*.97 for v in cream],[v*.91 for v in cream]])
        dark=channels([coal,[v*1.04 for v in coal],[v*1.08 for v in coal]])
        svg=f'''<svg xmlns="http://www.w3.org/2000/svg" width="512" height="384" viewBox="0 0 512 384"><defs>
<filter id="spotted-coat" x="0" y="0" width="1" height="1" color-interpolation-filters="sRGB">
<feColorMatrix in="SourceGraphic" type="saturate" values="0" result="grey"/>
<feComponentTransfer in="grey" result="cream">{light}</feComponentTransfer>
<feComponentTransfer in="grey" result="coal">{dark}</feComponentTransfer>
<feImage href="{spotMask}" x="0" y="0" width="512" height="384" result="markings"/>
<feComposite in="coal" in2="markings" operator="in" result="spotted"/>
<feComposite in="spotted" in2="cream" operator="atop" result="coat"/>
<feImage href="{skinMask}" x="0" y="0" width="512" height="384" result="pink-mask"/>
<feComposite in="SourceGraphic" in2="pink-mask" operator="in" result="skin"/>
<feComposite in="skin" in2="coat" operator="atop"/>
</filter></defs><image href="{uri(raw)}" width="512" height="384" filter="url(#spotted-coat)"/></svg>'''
        name=f'pig_spotted_{motion["action"]}-right-{i}'
        file=out/'svg'/(name+'.svg');file.write_text(svg,'utf-8')
        jobs.append(dict(id='pig_spotted',action=motion['action'],frame=i,svg=file.as_posix(),png=(out/'frames'/(name+'.png')).as_posix()))
        landmarks.append(dict(id='pig_spotted',action=motion['action'],frame=i,earNotch=None,markingPixels=sum(v>127 for row in spots for v in row)))
for name,value in [('jobs',jobs),('source-hashes',hashes),('landmarks',landmarks),('palette',palette)]:
    (out/(name+'.json')).write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n','utf-8')

# Native editable source/variant comparison, using the existing Composer schema.
p=json.loads((engine/'art-reviews/cat-palette-variants/asset-composer-project.json').read_text('utf-8'))
base=copy.deepcopy(p['templates'][0]);ent=copy.deepcopy(p['entities'][0])
p.update(id='spotted-pig-authoring',name='THE END · Свинья · перекраска готовых движений',assets={},templates=[],entities=[],animationClips=[],items=[],spriteDocuments=[])
for action in [a['action']for a in motions]:
    parts=[]
    for col,key in enumerate(['pig_pink','pig_spotted']):
        if key=='pig_pink':
            svg='<svg xmlns="http://www.w3.org/2000/svg" width="512" height="384"><image href="'+uri((pack/'frames'/f'pig_pink_{action}-right-0.png').read_bytes())+'" width="512" height="384"/></svg>'
        else:svg=(out/'svg'/f'pig_spotted_{action}-right-0.svg').read_text('utf-8')
        parts.append(dict(id=key,boneId='root',content=dict(kind='vector',svgData=svg),naturalWidth=512,naturalHeight=384,localX=(col-.5)*430,localY=-192,zOffset=0))
    t=copy.deepcopy(base);t.update(id=action,name=action+' · исходная и пятнистая',bones=t['bones'][:1],slots=[],anchors={},previewWidth=960,previewHeight=430,thumbnailSvg='',boneParts=parts)
    p['templates'].append(t);e=copy.deepcopy(ent);e.update(id=action,name=t['name'],templateId=action,entityType='animal',activeAnimationClipId='',species='',slots=[]);p['entities'].append(e)
p['activeEntityId']='idle'
(out/'asset-composer-project.json').write_text(json.dumps(p,ensure_ascii=False,separators=(',',':')),'utf-8')
print('Prepared',len(jobs),'editable SVG recolours; source poses and alpha retained')
