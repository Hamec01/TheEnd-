"""Build an editable native Composer project from existing painted PNGs only."""
from pathlib import Path
import base64, copy, json, struct

engine = Path(__file__).resolve().parents[2]
out = engine / 'art-reviews/materials-finish'
out.mkdir(parents=True, exist_ok=True)
p = json.loads((engine / 'art-reviews/broken-props/asset-composer-project.json').read_text('utf-8'))
base, ent = copy.deepcopy(p['templates'][0]), copy.deepcopy(p['entities'][0])
p.update(id='materials-and-walls-review', name='THE END · Зелья, руда и проверка стен',
         assets={}, templates=[], entities=[], animationClips=[], items=[], spriteDocuments=[])
records = {a['id']: a for a in json.loads((engine / 'assets/materials-v1/manifest.json').read_text('utf-8'))['assets']}
packed = json.loads((out / 'packing.json').read_text('utf-8'))

def asset(key, path):
    raw = path.read_bytes()
    w, h = struct.unpack('>II', raw[16:24])
    p['assets'][key] = dict(id=key, name=key, mimeType='image/png', width=w, height=h,
        dataUri='data:image/png;base64,' + base64.b64encode(raw).decode())
    return w, h

def entity(key, label, parts, width, height):
    t = copy.deepcopy(base)
    t.update(id=key, name=label, description='Проверка существующего рисованного оригинала; масштаб просмотра не меняет PNG.',
             bones=t['bones'][:1], slots=[], anchors={}, previewWidth=width, previewHeight=height,
             thumbnailSvg='', boneParts=parts)
    p['templates'].append(t)
    e = copy.deepcopy(ent)
    e.update(id=key, name=label, templateId=key, entityType='static_object', activeAnimationClipId='', species='', slots=[])
    p['entities'].append(e)

def part(key, w, h, x=0, y=None, suffix=''):
    return dict(id=key+suffix, boneId='root', content=dict(kind='raster', assetId=key),
                naturalWidth=w, naturalHeight=h, localX=x, localY=-h/2 if y is None else y, zOffset=0)

for r in packed:
    key = r['id']
    w, h = asset(key, engine / 'assets/materials-v1' / records[key]['file'])
    entity(key, key+' · '+records[key]['name'], [part(key,w,h)], max(320,w+40), max(256,h+40))

for prefix, cols, cell, label in [('potion_',4,144,'Зелья · игровой размер 128 px'), ('vein_',3,280,'Рудные выходы · игровой размер 256 px')]:
    keys = [r['id'] for r in packed if r['id'].startswith(prefix)]
    rows = (len(keys)+cols-1)//cols
    parts = []
    for i, key in enumerate(keys):
        a = p['assets'][key]
        parts.append(part(key,a['width'],a['height'],(i%cols-(cols-1)/2)*cell,(i//cols-rows+.5)*cell))
    entity(prefix+'review',label,parts,cols*cell+40,rows*cell+40)

for key, ref in [('palisade_post','palisade_stakes'),('palisade_gate_frame','palisade_stakes'),
                 ('palisade_gate_leaf','castle_gate_leaf'),('palisade_watchtower','palisade_stakes'),
                 ('tower_hatch','castle_walkway')]:
    parts=[]
    for i, (name, folder) in enumerate([(ref,'gemini-walls'),(key,'codex-walls')]):
        aid='wall_'+name
        w,h=asset(aid,engine/'art-reviews'/folder/(name+'.png'))
        scale=min(350/w,430/h)
        w,h=w*scale,h*scale
        parts.append(part(aid,w,h,-190 if i==0 else 190,-225))
    entity(key+'_review',key+' · слева принятый образец, справа черновик',parts,780,490)

w,h=asset('wall_face',engine/'art-reviews/codex-walls/wall_face.png')
tilew,tileh=300,300*h/w
entity('wall_face_repeat','wall_face · повтор 3 × 2, проверить стыки',
       [part('wall_face',tilew,tileh,(col-1)*tilew,(row-1.5)*tileh,f'-{row}-{col}')
        for row in range(2) for col in range(3)],940,tileh*2+40)
p['activeEntityId']='potion_review'
(out/'asset-composer-project.json').write_text(json.dumps(p,ensure_ascii=False,separators=(',',':')),'utf-8')
print('Native review:',len(p['entities']),'entities;',len(p['assets']),'original raster assets')
