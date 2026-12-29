"""Native editable recolour: even brown coat, original painted detail and motions."""
from pathlib import Path
from PIL import Image
import json,base64,hashlib,colorsys,copy,re

engine=Path(__file__).resolve().parents[2];pack=engine/'assets/chibi-farm-v1'
out=engine/'art-reviews/brown-cow-palette'
review=engine/'art-reviews/farm-final-20261229'
for p in [out,out/'svg',out/'frames',review]:p.mkdir(parents=True,exist_ok=True)
m=json.loads((pack/'manifest.json').read_text('utf-8'))
baseline=review/'baseline-manifest.json'
if not baseline.exists():baseline.write_text(json.dumps(m,ensure_ascii=False,indent=2)+'\n','utf-8')
motions=[a for a in m['animations']if a['beast']=='cow_spotted'];assert len(motions)==8
html=(engine/'docs/materials/index.html').read_text('utf-8')
for a in motions:assert re.search(r'^\[ \] \| cow_brown_'+a['action']+r' \|',html,re.M),a['action']
pal={'cow_brown':dict(name='Бурая корова',baseId='cow_spotted',description='Рыже-бурая корова со светлой мордой; исходные движения cow_spotted, прежние колокольчик, вымя и рисованная фактура. Окрас изменён нативным SVG-фильтром с мягким подъёмом тёмной шерсти.',r=[.025,.34,.44,.53,.65,.83],g=[.015,.15,.22,.29,.40,.65],b=[.01,.07,.11,.15,.25,.48])}
jobs=[];hashes={};landmarks=[]
def uri(raw,mime='image/png'):return 'data:'+mime+';base64,'+base64.b64encode(raw).decode()
for motion in motions:
 for i in range(8):
  src=pack/'frames'/f'cow_spotted_{motion["action"]}-right-{i}.png';raw=src.read_bytes();hashes[src.as_posix()]=hashlib.sha256(raw).hexdigest()
  im=Image.open(src).convert('RGBA');b=im.getchannel('A').getbbox();px=im.load();rects=[]
  for y in range(b[1],b[3]):
   run=None
   for x in range(b[0],b[2]+1):
    keep=False
    if x<b[2]:
     r,g,blue,a=px[x,y];h,s,v=colorsys.rgb_to_hsv(r/255,g/255,blue/255);rx=(x-b[0])/(b[2]-b[0]);ry=(y-b[1])/(b[3]-b[1])
     # Retain actual painted accessories and skin wherever their moving pixels are.
     keep=a>8 and (rx>.90 or (.042<h<.18 and s>.30) or (h<.043 and s>.25 and ry>.62 and .25<rx<.68))
    if keep and run is None:run=x
    if not keep and run is not None:rects.append(f'<rect x="{run}" y="{y}" width="{x-run}" height="1"/>');run=None
  mask=uri(('<svg xmlns="http://www.w3.org/2000/svg" width="512" height="384">'+''.join(rects)+'</svg>').encode(),'image/svg+xml')
  channels=''.join(f'<feFunc{c.upper()} type="table" tableValues="'+' '.join(map(str,pal['cow_brown'][c]))+'"/>'for c in ['r','g','b'])+'<feFuncA type="identity"/>'
  svg=f'''<svg xmlns="http://www.w3.org/2000/svg" width="512" height="384"><defs><filter id="brown-coat" x="0" y="0" width="1" height="1" color-interpolation-filters="sRGB">
<feColorMatrix in="SourceGraphic" type="saturate" values="0" result="grey"/>
<feComponentTransfer in="grey" result="coat">{channels}</feComponentTransfer>
<feImage href="{mask}" x="0" y="0" width="512" height="384" result="features"/>
<feComposite in="SourceGraphic" in2="features" operator="in" result="skin-and-bell"/>
<feComposite in="skin-and-bell" in2="coat" operator="atop"/>
</filter></defs><image href="{uri(raw)}" width="512" height="384" filter="url(#brown-coat)"/></svg>'''
  name=f'cow_brown_{motion["action"]}-right-{i}';file=out/'svg'/(name+'.svg');file.write_text(svg,'utf-8')
  jobs.append(dict(id='cow_brown',action=motion['action'],frame=i,svg=file.as_posix(),png=(out/'frames'/(name+'.png')).as_posix()))
  landmarks.append(dict(id='cow_brown',action=motion['action'],frame=i,earNotch=None))
for name,value in [('jobs',jobs),('source-hashes',hashes),('landmarks',landmarks),('palette',pal)]:
 (out/(name+'.json')).write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n','utf-8')
p=json.loads((engine/'art-reviews/spotted-pig-palette/asset-composer-project.json').read_text('utf-8'));base=copy.deepcopy(p['templates'][0]);ent=copy.deepcopy(p['entities'][0])
p.update(id='brown-cow-authoring',name='THE END · Корова · исходная и бурая',assets={},templates=[],entities=[],animationClips=[],items=[],spriteDocuments=[])
for action in [a['action']for a in motions]:
 parts=[]
 for col,key in enumerate(['cow_spotted','cow_brown']):
  if key=='cow_spotted':svg='<svg xmlns="http://www.w3.org/2000/svg" width="512" height="384"><image href="'+uri((pack/'frames'/f'cow_spotted_{action}-right-0.png').read_bytes())+'" width="512" height="384"/></svg>'
  else:svg=(out/'svg'/f'cow_brown_{action}-right-0.svg').read_text('utf-8')
  parts.append(dict(id=key,boneId='root',content=dict(kind='vector',svgData=svg),naturalWidth=512,naturalHeight=384,localX=(col-.5)*460,localY=-192,zOffset=0))
 t=copy.deepcopy(base);t.update(id=action,name=action+' · исходная и бурая',bones=t['bones'][:1],slots=[],anchors={},previewWidth=1000,previewHeight=430,thumbnailSvg='',boneParts=parts)
 p['templates'].append(t);e=copy.deepcopy(ent);e.update(id=action,name=t['name'],templateId=action,entityType='animal',activeAnimationClipId='',species='',slots=[]);p['entities'].append(e)
p['activeEntityId']='idle';(out/'asset-composer-project.json').write_text(json.dumps(p,ensure_ascii=False,separators=(',',':')),'utf-8')
print('Prepared 64 editable brown-cow SVG frames; original frame geometry and motions retained')
