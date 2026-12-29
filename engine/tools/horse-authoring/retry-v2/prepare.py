"""Frame the new painted pieces with Composer's native SVG renderer.

No coat is repainted: torso and neck splits share exactly the same painting.
The alpha threshold removes the generator's low-alpha coloured backdrop.
"""
from pathlib import Path
from PIL import Image
import json,base64,subprocess,hashlib,shutil
here=Path(__file__).parent
engine=here.parents[2]
review=engine/'art-reviews/horse-retry-v2'
out=engine/'assets/horse-rig-v1/prototypes/bay-v2'
public=Path('E:/vectoreditor/artifacts/asset-composer/public/asset-packs/horse-rig-v1/prototypes/bay-v2')
for d in [out/'parts',review/'svg',public/'parts']:d.mkdir(parents=True,exist_ok=True)
jobs=[];parts={}
def add(key,source,box,clip=None,darken=False):
    x,y,x2,y2=box;w,h=x2-x,y2-y
    data='data:image/png;base64,'+base64.b64encode(source.read_bytes()).decode()
    defs=f'<filter id="alpha" filterUnits="userSpaceOnUse" x="0" y="0" width="{w}" height="{h}" color-interpolation-filters="sRGB"><feComponentTransfer><feFuncA type="discrete" tableValues="0 1"/></feComponentTransfer></filter>'
    body=f'<g filter="url(#alpha)"><svg x="0" y="0" width="{w}" height="{h}" viewBox="{x} {y} {w} {h}" overflow="hidden"><image href="{data}" x="0" y="0" width="{Image.open(source).width}" height="{Image.open(source).height}"/></svg></g>'
    if clip:
        cx,cy,cw,ch=clip;defs+=f'<clipPath id="piece"><rect x="{cx*w}" y="{cy*h}" width="{cw*w}" height="{ch*h}"/></clipPath>';body=f'<g clip-path="url(#piece)">{body}</g>'
    if darken:
        defs+='<filter id="shade" color-interpolation-filters="sRGB"><feComponentTransfer><feFuncR type="linear" slope=".82"/><feFuncG type="linear" slope=".82"/><feFuncB type="linear" slope=".82"/></feComponentTransfer></filter>';body=f'<g filter="url(#shade)">{body}</g>'
    svg=review/'svg'/(key+'.svg');png=out/'parts'/(key+'.png')
    svg.write_text(f'<svg xmlns="http://www.w3.org/2000/svg" width="{w}" height="{h}" viewBox="0 0 {w} {h}"><defs>{defs}</defs>{body}</svg>','utf-8')
    jobs.append(dict(id=key,svg=svg.as_posix(),png=png.as_posix()))
    parts[key]=dict(file='parts/'+key+'.png',width=w,height=h,source=source.as_posix(),sourceRect=list(box),nativeMask=clip,farShade=darken)
for family in ['body','legs','face','tail']:
    j=json.loads((here/(family+'.json')).read_text('utf-8'));source=Path(j['portableSource']);im=Image.open(source);assert im.mode=='RGBA'
    for i,key in enumerate(j['parts']):
        x,y=round(i%j['columns']*im.width/j['columns']),round(i//j['columns']*im.height/j['rows'])
        x2,y2=round((i%j['columns']+1)*im.width/j['columns']),round((i//j['columns']+1)*im.height/j['rows'])
        b=im.getchannel('A').crop((x,y,x2,y2)).point(lambda a:255 if a>128 else 0).getbbox()
        assert b and b[0]>2 and b[1]>2 and b[2]<x2-x-2 and b[3]<y2-y-2,(key,b)
        bx,by,bx2,by2=b;box=(x+bx-3,y+by-3,x+bx2+3,y+by2+3)
        if key=='torso':
            add('chest',source,box,(.4,0,.6,1));add('rump',source,box,(0,0,.6,1))
        elif key=='neck':
            add('neck_lower',source,box,(0,.42,1,.58));add('neck_upper',source,box,(0,0,1,.72))
        elif key=='jaw':continue # The head painting supplies a perfectly matching lip instead.
        elif key=='head':
            add('head',source,box);add('jaw',source,box,(.42,.82,.58,.18))
        else:
            add(key,source,box)
            if key.startswith(('front_','hind_'))and key.endswith('_near'):add(key.replace('_near','_far'),source,box,darken=True)
(review/'packing.json').write_text(json.dumps(jobs,indent=2),'utf-8')
subprocess.run(['node',str(engine/'tools/world-lore-authoring/render.mjs'),str(review)],check=True)
for key,a in parts.items():
    file=out/a['file'];assert Image.open(file).getchannel('A').getbbox(),('empty native mask',key)
    a['sha256']=hashlib.sha256(file.read_bytes()).hexdigest();shutil.copy2(file,public/a['file'])
m=dict(schemaVersion=1,id='horse-bay-retry-v2',name='THE END · Гнедая · повторная проба',status='draft-needs-visual-review',unitsPerMetre=100,parts=parts)
for path in [out/'parts.json',public/'parts.json'] :path.write_text(json.dumps(m,ensure_ascii=False,indent=2)+'\n','utf-8')
print('Prepared',len(parts),'painted components in a separate prototype; original preserved')
