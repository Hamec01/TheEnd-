"""Register the native Composer exports. --accept updates the equipment checklist after visual review."""
from pathlib import Path
import json, hashlib, shutil, sys, base64, copy
from PIL import Image

engine = Path(__file__).resolve().parents[2]
out = engine / 'assets/chibi-equipment-v1'
composer = Path('D:/asset-composer/artifacts/asset-composer')
pack = composer / 'public/asset-packs/chibi-tokens-v1'

def read(p): return json.loads(p.read_text(encoding='utf-8-sig'))
def write(p, data): p.write_text(json.dumps(data, ensure_ascii=False, indent=2)+'\n', encoding='utf-8')

atlases = read(pack/'atlases.json')
atlases['materials_crossbow'] = dict(file='materials_crossbow.png', width=544, height=276, rects=[[8,8,528,260]])
write(pack/'atlases.json', atlases)
models = read(pack/'materials-equipment-v1.json')
for m in models:
    if m['id']=='materials_crossbow': m['atlas']='materials_crossbow'
write(pack/'materials-equipment-v1.json', models)
write(out/'composer-modules.json', models)
write(out/'composer-atlases.json', {k:v for k,v in atlases.items() if k.startswith(('materials_','ranged_'))})
modules = read(pack/'modules.json')
for model in models:
    existing = next((x for x in modules if x['id']==model['id']), None)
    if existing is None: modules.append(dict(model, mirror=False))
    else: existing.update(model)
write(pack/'modules.json', modules)

manifest = read(out/'manifest.json')
new = [dict(id='item_crossbow',name='Арбалет',file='item_crossbow.png',sourceRect=[8,8,528,260],pivot=[200,196],composerHeight=65,worldWidth=1.32,visualModuleId='materials_crossbow',composerSlot='token_main',review='animation-review/materials_crossbow-right-review.png'),
       dict(id='item_crossbow_bolt',name='Арбалетный болт',file='item_crossbow_bolt.png',sourceRect=[4,4,248,48],pivot=[4,24],composerHeight=9.625,worldWidth=.44,composerAtlas='ranged_bolt',composerPartId='ranged-projectile',review='animation-review/materials_crossbow-right-review.png')]
for a in new:
    file=out/a['file']; im=Image.open(file); w,h=im.size
    alpha=im.getchannel('A'); box=alpha.getbbox()
    a.update(group='equipment',imageWidth=w,imageHeight=h,propKind='rock',collisionRadius=0,sha256=hashlib.sha256(file.read_bytes()).hexdigest(),touchesCanvasEdge=bool(box and (box[0]==0 or box[1]==0 or box[2]==w or box[3]==h)))
    manifest['assets']=[x for x in manifest['assets'] if x['id']!=a['id']]+[a]
manifest['blocked']=[]
manifest['status']='composer-animated-and-reviewed'
manifest['animationProject']='animation-review/asset-composer-project.json'
manifest['animationReview']='animation-review/module-motions.json'
write(out/'manifest.json',manifest)

# Keep the reference pixels and renderer dependencies with the authoring evidence.
source=out/'composer-sources'; source.mkdir(exist_ok=True)
for k,a in atlases.items():
    if k.startswith('ranged_') or k=='materials_crossbow': shutil.copy2(pack/a['file'],source/a['file'])
project=out/'animation-review/asset-composer-project.json'
if project.exists():
    p=read(project)
    definitions=out/'animation-review/equipment-project-definitions.json'
    audit=out/'animation-review/equipment-animation-audit.json'
    if definitions.exists(): p.update(read(definitions))
    if audit.exists():
        extra=read(audit)['entities']
        # Keep one actor per shooting clip/profile, then append every other action in both profiles.
        shooting={'crossbow_shoot_reload','longbow_shoot','bow_attack'}
        actors=[];seen=set()
        for e in p['entities']:
            name=(e.get('activeAnimationClipId') or '').split('__')[-1]
            view=e.get('appearance',{}).get('view','right')
            if name not in shooting or (name,view) in seen:continue
            seen.add((name,view));c=next(c for c in p['animationClips'] if c['name']==name)
            e['name']=c['label']+' · '+view.upper();actors.append(e)
        for e in extra:
            for view in ['right','left']:
                who=copy.deepcopy(e);who['id']+='-'+view;who['name']+=' · '+view.upper();who['appearance']['view']=view;actors.append(who)
        p['entities']=actors
    for k in ['materials_crossbow']:
        a=atlases[k]; p['assets']['token_atlas_'+k]=dict(id='token_atlas_'+k,name=k,width=a['width'],height=a['height'],mimeType='image/png',dataUri='data:image/png;base64,'+base64.b64encode((pack/a['file']).read_bytes()).decode())
    project.write_text(json.dumps(p,ensure_ascii=False),encoding='utf-8')
    shutil.copy2(project,pack/'equipment-animations-project.json')

if '--accept' in sys.argv:
    html=engine/'docs/materials/index.html'; text=html.read_text(encoding='utf-8')
    text=text.replace('[ ] | crossbow | Арбалет | |','[x] | crossbow | Арбалет | materials_crossbow | Исходник пользователя, примерка и анимация в Composer')
    html.write_text(text,encoding='utf-8')
    shutil.copy2(out/'item_crossbow.png',engine/'docs/materials/art/mod_materials_crossbow.png')
    audit=out/'animation-review/equipment-animation-audit.json'
    if audit.exists():
        a=read(audit)
        for row in a['equipment']:
            if row['id']=='crossbow': row['state']='[x]'
        write(audit,a)
print('Registered crossbow, bolt and native animation evidence')
