"""Native editable review of full-resolution wall originals; no PNG mutation."""
from pathlib import Path
import json,base64,copy,struct,hashlib

engine=Path(__file__).resolve().parents[2]
root=engine/'art-reviews/codex-walls'
out=root/'native-review-20261229';out.mkdir(exist_ok=True)
jobs=json.loads((root/'all-prompts.json').read_text('utf-8'))
p=json.loads((engine/'art-reviews/broken-props/asset-composer-project.json').read_text('utf-8'))
base,ent=copy.deepcopy(p['templates'][0]),copy.deepcopy(p['entities'][0])
p.update(id='wall-review-20261229',name='THE END · Стены · проверка оригиналов',assets={},templates=[],entities=[],animationClips=[],items=[],spriteDocuments=[])
selection={}

def load(key,path):
    raw=path.read_bytes();w,h=struct.unpack('>II',raw[16:24])
    p['assets'][key]=dict(id=key,name=key,mimeType='image/png',width=w,height=h,dataUri='data:image/png;base64,'+base64.b64encode(raw).decode())
    selection[key]=dict(path=path.as_posix(),sha256=hashlib.sha256(raw).hexdigest(),size=[w,h])

def part(key,x,y,w=None,h=None,suffix=''):
    a=p['assets'][key]
    return dict(id=key+suffix,boneId='root',content=dict(kind='raster',assetId=key),naturalWidth=w or a['width'],naturalHeight=h or a['height'],localX=x,localY=y,zOffset=0)

def add(key,name,parts,w,h):
    t=copy.deepcopy(base);t.update(id=key,name=name,description='Полноразмерный оригинал на магенте; не игровой PNG.',bones=t['bones'][:1],slots=[],anchors={},previewWidth=w,previewHeight=h,thumbnailSvg='',boneParts=parts)
    p['templates'].append(t)
    e=copy.deepcopy(ent);e.update(id=key,name=name,templateId=key,entityType='static_object',activeAnimationClipId='',species='',slots=[])
    p['entities'].append(e)

for job in jobs:
    key=job['id']
    candidates=[root/'drafts'/(key+'-guided-v2-20261229.png'),root/'drafts'/(key+'-tile-correction-20261229.png'),root/'drafts'/(key+'-proportion-correction-20261229.png'),root/'drafts'/(key+'-guided-20261229.png'),root/'drafts'/(key+'-20261229.png'),root/(key+'.png')]
    path=next((x for x in candidates if x.exists()),None)
    if path is None:continue
    # Unguided staircase attempt is explicitly rejected; never select it.
    if key=='castle_stairs_side':assert '-guided-' in path.name
    load(key,path);a=p['assets'][key]
    add(key,key,[part(key,0,-a['height']/2)],a['width']+80,a['height']+80)

for key in ['castle_face','castle_walkway','castle_tower','palisade_stakes']:
    load('ref_'+key,engine/'art-reviews/gemini-walls'/(key+'.png'))

def board(key,label,keys,cols,cellw,cellh):
    keys=[k for k in keys if k in p['assets']];rows=(len(keys)+cols-1)//cols;parts=[]
    for i,k in enumerate(keys):
        a=p['assets'][k];s=min((cellw-20)/a['width'],(cellh-20)/a['height'])
        parts.append(part(k,(i%cols-(cols-1)/2)*cellw,(i//cols-rows+.5)*cellh,a['width']*s,a['height']*s))
    add(key,label,parts,cols*cellw+40,rows*cellh+40)

board('castle_review','Крепость · 13 ступеней и люк',['castle_stairs_side','castle_stairs_front','tower_ladder','tower_hatch','ref_castle_face','ref_castle_walkway'],3,290,300)
board('palisade_review','Частокол · столб, калитка, вышка',['palisade_post','palisade_gate_frame','palisade_gate_leaf','palisade_watchtower','ref_palisade_stakes'],3,290,320)
board('fieldstone_review','Дикий камень · стена, башня, ворота',['wall_face','wall_top','wall_tower','wall_gate_frame','wall_gate_leaf','ref_castle_face'],3,290,300)
board('common_review','Камни у стены и следы старости',['stone_foot','stone_marks'],1,720,350)
for key,label,cols,rows,tw in [('wall_face','Кладка · повтор 3 × 2',3,2,300),('wall_top','Крышка стены · повтор 2 × 2',2,2,300)]:
    if key not in p['assets']:continue
    a=p['assets'][key];th=tw*a['height']/a['width']
    add(key+'_repeat',label,[part(key,(c-(cols-1)/2)*tw,(r-rows+.5)*th,tw,th,f'-{r}-{c}')for r in range(rows)for c in range(cols)],cols*tw+40,rows*th+40)
p['activeEntityId']='castle_review'
(out/'selection.json').write_text(json.dumps(selection,ensure_ascii=False,indent=2)+'\n','utf-8')
(out/'asset-composer-project.json').write_text(json.dumps(p,ensure_ascii=False,separators=(',',':')),'utf-8')
print('Native walls:',len(p['entities']),'entities,',len(selection),'full-resolution PNGs')
