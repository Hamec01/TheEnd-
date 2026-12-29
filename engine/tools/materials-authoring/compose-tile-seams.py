"""Editable Composer SVG composition of painted seam patches over wrapped originals.

No stones are synthesized by code; image_gen paints each repair. Unchanged border
pixels stay from the wrapped original so another generation cannot break tiling.
"""
from pathlib import Path
from PIL import Image
import json,copy,base64
engine=Path(__file__).resolve().parents[2];root=engine/'art-reviews/codex-walls';drafts=root/'drafts'
out=root/'tile-seam-authoring';out.mkdir(exist_ok=True)
p=json.loads((engine/'art-reviews/broken-props/asset-composer-project.json').read_text('utf-8'))
base,ent=copy.deepcopy(p['templates'][0]),copy.deepcopy(p['entities'][0])
p.update(id='wall-tile-seams',name='THE END · Камень · локальная правка стыков',assets={},templates=[],entities=[],animationClips=[],items=[],spriteDocuments=[])

def uri(path):return 'data:image/png;base64,'+base64.b64encode(path.read_bytes()).decode()
def add(key,name,svg,w,h):
    t=copy.deepcopy(base);t.update(id=key,name=name,bones=t['bones'][:1],slots=[],anchors={},previewWidth=w+40,previewHeight=h+40,thumbnailSvg='',boneParts=[dict(id=key,boneId='root',content=dict(kind='vector',svgData=svg),naturalWidth=w,naturalHeight=h,localX=0,localY=-h/2,zOffset=0)])
    p['templates'].append(t);e=copy.deepcopy(ent);e.update(id=key,name=name,templateId=key,entityType='static_object',activeAnimationClipId='',species='',slots=[]);p['entities'].append(e)

for key in ['wall_face','wall_top','stone_foot']:
    original=drafts/(key+'-wrapped-guide.png');patch=drafts/(key+'-seam-paint-20261229.png')
    w,h=Image.open(original).size;assert Image.open(patch).size==(w,h)
    grad=f'<linearGradient id="v" gradientUnits="userSpaceOnUse" x1="{w/2-200}" x2="{w/2+200}"><stop offset="0" stop-color="black"/><stop offset=".2" stop-color="white"/><stop offset=".8" stop-color="white"/><stop offset="1" stop-color="black"/></linearGradient>'
    cross=f'<rect width="{w}" height="{h}" fill="url(#v)"/>'
    if key=='wall_top':
        grad+=f'<linearGradient id="h" gradientUnits="userSpaceOnUse" x1="0" y1="{h/2-200}" x2="0" y2="{h/2+200}"><stop offset="0" stop-color="black"/><stop offset=".2" stop-color="white"/><stop offset=".8" stop-color="white"/><stop offset="1" stop-color="black"/></linearGradient>'
        cross+=f'<rect width="{w}" height="{h}" fill="url(#h)"/>'
    # Transparent ends allow the two repair bands to form a portable SVG union.
    grad=grad.replace('stop-color="black"','stop-color="white" stop-opacity="0"')
    defs=grad+f'<mask id="cross" maskUnits="userSpaceOnUse" x="0" y="0" width="{w}" height="{h}">{cross}</mask>'
    border=''
    if key=='wall_top':
        for axis,length in [('x',w),('y',h)]:
            coords=f'x1="0" y1="0" x2="{w}" y2="0"' if axis=='x' else f'x1="0" y1="0" x2="0" y2="{h}"'
            defs+=f'<linearGradient id="b{axis}" gradientUnits="userSpaceOnUse" {coords}><stop offset="0" stop-color="black"/><stop offset="{48/length}" stop-color="white"/><stop offset="{1-48/length}" stop-color="white"/><stop offset="1" stop-color="black"/></linearGradient><mask id="m{axis}" maskUnits="userSpaceOnUse" x="0" y="0" width="{w}" height="{h}"><rect width="{w}" height="{h}" fill="url(#b{axis})"/></mask>'
        border='<g mask="url(#mx)"><g mask="url(#my)">'
    drawing=f'<image href="{uri(original)}" width="{w}" height="{h}"/>'+border+f'<image href="{uri(patch)}" width="{w}" height="{h}" mask="url(#cross)"/>' + ('</g></g>' if border else '')
    svg=f'<svg xmlns="http://www.w3.org/2000/svg" width="{w}" height="{h}" viewBox="0 0 {w} {h}"><defs>{defs}</defs>{drawing}</svg>'
    (out/(key+'.svg')).write_text(svg,'utf-8')
    add(key,key+' · стык дорисован',svg,w,h)
    cols,rows=(3,1) if key=='stone_foot' else (3,2) if key=='wall_face' else (2,2)
    fullw,fullh=w*cols,h*rows;dw,dh=900,900*fullh/fullw
    uses=''.join(f'<use href="#tile" x="{x*w}" y="{y*h}"/>'for y in range(rows)for x in range(cols))
    repeat=f'<svg xmlns="http://www.w3.org/2000/svg" width="{dw}" height="{dh}" viewBox="0 0 {fullw} {fullh}"><defs>{defs}<g id="tile">{drawing}</g></defs>{uses}</svg>'
    (out/(key+'-repeat.svg')).write_text(repeat,'utf-8')
    add(key+'_repeat',key+' · проверка повтора',repeat,dw,dh)
p['activeEntityId']='wall_face_repeat'
(out/'asset-composer-project.json').write_text(json.dumps(p,ensure_ascii=False,separators=(',',':')),'utf-8')
print('Native tile composition:',len(p['entities']),'editable SVG entities; full-resolution originals preserved')
