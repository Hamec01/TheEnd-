"""Frame the original painted mug through native SVG and prepare actual chibi fitting."""
from pathlib import Path
from PIL import Image
import json,base64,copy,hashlib,subprocess,os
engine=Path(__file__).resolve().parents[2];out=engine/'art-reviews/wooden-mug'
for p in [out,out/'svg',out/'sources',out/'native']:p.mkdir(parents=True,exist_ok=True)
src=engine/'tools/farm-authoring/continuation-final-20261229/wooden_mug.png';raw=src.read_bytes();(out/'sources/wooden_mug.png').write_bytes(raw)
im=Image.open(src);assert im.mode=='RGBA'and im.getchannel('A').getextrema()[0]==0
b=im.getchannel('A').point(lambda a:255 if a>24 else 0).getbbox();x,y,x2,y2=b;assert min(x,y,im.width-x2,im.height-y2)>4
x-=2;y-=2;x2+=2;y2+=2;scale=56/max(x2-x,y2-y);w=(x2-x)*scale;h=(y2-y)*scale;left=(64-w)/2;top=60-h
def uri(raw):return 'data:image/png;base64,'+base64.b64encode(raw).decode()
svg=f'<svg xmlns="http://www.w3.org/2000/svg" width="64" height="64"><defs><clipPath id="crop"><rect x="{left}" y="{top}" width="{w}" height="{h}"/></clipPath></defs><g clip-path="url(#crop)"><image href="{uri(raw)}" x="{left-x*scale}" y="{top-y*scale}" width="{im.width*scale}" height="{im.height*scale}"/></g></svg>'
file=out/'svg/wooden_mug.svg';file.write_text(svg,'utf-8')
(out/'jobs.json').write_text(json.dumps([dict(svg=file.as_posix(),png=(out/'wooden_mug.png').as_posix())],indent=2),'utf-8')
subprocess.run(['node',str(engine/'tools/farm-authoring/render-cat-palettes.mjs'),str(out)],check=True)
png=(out/'wooden_mug.png').read_bytes();final=Image.open(out/'wooden_mug.png');b=final.getchannel('A').getbbox();assert final.size==(64,64)and min(b[0],b[1],64-b[2],64-b[3])>=4
(out/'packing.json').write_text(json.dumps(dict(source=src.as_posix(),sourceSha256=hashlib.sha256(raw).hexdigest(),crop=[x,y,x2,y2],scale=scale,size=[64,64],pivot=[32,60],bounds=b,sha256=hashlib.sha256(png).hexdigest()),indent=2)+'\n','utf-8')
p=json.loads((engine/'art-reviews/chibi-seated/asset-composer-project.json').read_text('utf-8'))
p.update(id='wooden-mug-review',name='THE END · Деревянная кружка · примерка на чиби',spriteDocuments=[])
p['assets']['wooden_mug_review']=dict(id='wooden_mug_review',name='Кружка · готовые 64 px',mimeType='image/png',width=64,height=64,dataUri=uri(png))
p['templates'][0]['boneParts']=[part for part in p['templates'][0]['boneParts']if part['id']!='review_bench']
item=copy.deepcopy(next(i for i in p['items']if 'token_main'in i.get('allowedSlots',[])))
item.update(id='wooden_mug_fit',name='Деревянная кружка · примерка',description='Рисованная кружка из market-v1, только примерка без замены готовых модулей.',tags=['mug','review'],anchorRules={})
part=copy.deepcopy(item['parts'][0]);part.update(id='wooden_mug_fit_part',boneId='token_weapon',content=dict(kind='vector',svgData='<svg xmlns="http://www.w3.org/2000/svg" width="64" height="64" viewBox="0 0 64 64"><image href="'+uri(png)+'" width="64" height="64"/></svg>'),metrics=dict(viewBoxX=0,viewBoxY=0,viewBoxWidth=64,viewBoxHeight=64,visualMinX=0,visualMinY=0,visualWidth=64,visualHeight=64),pivot=dict(x=0,y=0,preset='custom'),localTransform=dict(x=-64,y=20,rotation=0,scaleX=.65,scaleY=.65),zOffset=0)
composer=Path(os.environ.get('THEEND_ASSET_COMPOSER_ROOT','D:/asset-composer/artifacts/asset-composer'))
hand=composer/'public/asset-packs/chibi-hands-v1/grip_light_right.png'
p['assets']['mug_existing_grip']=dict(id='mug_existing_grip',name='Готовая ладонь · хват · светлая кожа',mimeType='image/png',width=128,height=128,dataUri=uri(hand.read_bytes()))
palm=copy.deepcopy(part)
palm.update(id='mug_existing_grip',content=dict(kind='raster',assetId='mug_existing_grip'),metrics=dict(viewBoxX=0,viewBoxY=0,viewBoxWidth=128,viewBoxHeight=128,visualMinX=0,visualMinY=0,visualWidth=128,visualHeight=128),pivot=dict(x=0,y=0,preset='custom'),localTransform=dict(x=-41.08,y=24.48,rotation=0,scaleX=.22,scaleY=.22),zOffset=1)
item['parts']=[part,palm];p['items'].append(item)
p['entities']=[e for e in p['entities']if e['name']=='adult · одежда · right']
for e in p['entities']:
 e['id']='mug_'+e['appearance']['tokenAge']+'_'+e['appearance']['view'];e['name']='Кружка · '+e['appearance']['tokenAge']+' · '+e['appearance']['view'];e['activeAnimationClipId']='chibi_token_skin_1__idle'
 for slot in e['slots']:
  if slot['slotId']=='token_main':slot['itemId']='wooden_mug_fit'
  if slot['slotId']in ['token_off','token_station','token_support']:slot['itemId']=None
static=json.loads((engine/'art-reviews/broken-props/asset-composer-project.json').read_text('utf-8'));t=copy.deepcopy(static['templates'][0]);e=copy.deepcopy(static['entities'][0])
t.update(id='mug-scale-board',name='Кружка · 64 px и увеличение',bones=t['bones'][:1],slots=[],anchors={},boneParts=[],previewWidth=560,previewHeight=380,baseBodyLayers=[],thumbnailSvg='')
for i,zoom in enumerate([1,2,4]):
 t['boneParts'].append(dict(id='mug_'+str(zoom),boneId='root',content=dict(kind='raster',assetId='wooden_mug_review'),naturalWidth=64*zoom,naturalHeight=64*zoom,localX=[-190,-65,130][i],localY=-160,zOffset=0))
e.update(id=t['id'],name=t['name'],templateId=t['id'],entityType='static_object',activeAnimationClipId='',species='',slots=[])
p['templates'].append(t);p['entities'].append(e);p['activeEntityId']='mug_adult_right'
# Keep only the actual fitting dependencies, rather than every weapon/face atlas.
usedItems={s.get('itemId')for e in p['entities']for s in e.get('slots',[])if s.get('itemId')}
p['items']=[item for item in p['items']if item['id']in usedItems]
p['animationClips']=[clip for clip in p['animationClips']if clip['id']=='chibi_token_skin_1__idle']
needed=set()
def collect(value):
 if isinstance(value,dict):
  if value.get('kind')=='raster':needed.add(value['assetId'])
  for k,v in value.items():
   if k!='assets':collect(v)
 elif isinstance(value,list):
  for v in value:collect(v)
collect(p);p['assets']={key:value for key,value in p['assets'].items()if key in needed}
(out/'native/asset-composer-project.json').write_text(json.dumps(p,ensure_ascii=False,separators=(',',':')),'utf-8')
print('Prepared 64px native mug and chibi fitting project; engine asset/HTML unchanged until review')
