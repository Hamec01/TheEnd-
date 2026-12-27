from pathlib import Path
import json,copy,struct
engine=Path(__file__).resolve().parents[2];out=engine/'art-reviews/beasts-all';out.mkdir(parents=True,exist_ok=True)
species=json.loads((Path(__file__).parent/'species.json').read_text('utf-8'));result=None
for spec in species:
    p=json.loads((engine/'art-reviews'/spec['id']/'asset-composer-project.json').read_text('utf-8'))
    if result is None:result=p;continue
    result['assets'].update(p['assets'])
    for key in ['templates','animationClips','items','entities']:
        known={x['id'] for x in result[key]}
        for item in p[key]:
            if item['id'] in known:continue
            if key=='entities' and item['name']=='Чиби · сравнение масштаба':continue
            result[key].append(item);known.add(item['id'])
loot=json.loads((engine/'assets/materials-v1/manifest.json').read_text('utf-8'))['assets']
base=next(t for t in result['templates'] if t['id']=='chibi_beast_hare_grey')
entity=next(e for e in result['entities'] if e['id']=='chibi_beast_hare_grey__idle__right')
import base64
for a in loot:
    if a['id'] not in ['icon_meat','icon_antler','icon_tusk','icon_claw']:continue
    key='loot_'+a['id'];data=(engine/'assets/materials-v1'/a['file']).read_bytes();w,h=struct.unpack('>II',data[16:24])
    result['assets'][key]={'id':key,'name':a['name'],'mimeType':'image/png','width':w,'height':h,'dataUri':'data:image/png;base64,'+base64.b64encode(data).decode()}
    t=copy.deepcopy(base);t.update(id=key,name=a['name'],entityTypes=['item'],previewWidth=w,previewHeight=h)
    t['bones']=t['bones'][:1];t['boneParts']=[{'id':'icon','boneId':'root','content':{'kind':'raster','assetId':key},'naturalWidth':w,'naturalHeight':h,'localX':0,'localY':-h/2,'zOffset':0}]
    e=copy.deepcopy(entity);e.update(id=key,name=a['name'],templateId=key,entityType='item',activeAnimationClipId='',species='')
    result['templates'].append(t);result['entities'].append(e)
result['name']='THE END · Все новые звери, кости и добыча'
result['activeEntityId']='chibi_beast_bear_brown__idle__right'
(out/'asset-composer-project.json').write_text(json.dumps(result,ensure_ascii=False,separators=(',',':')),'utf-8')
print('Native project:',len(result['entities']),'objects;',len(result['animationClips']),'clips;',len(result['assets']),'embedded assets')
