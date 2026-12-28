from pathlib import Path
import json,copy,struct,base64
engine=Path(__file__).resolve().parents[2];out=engine/'art-reviews/broken-props';p=json.loads((engine/'art-reviews/hare_grey/asset-composer-project.json').read_text('utf-8'));base=copy.deepcopy(p['templates'][0]);ent=copy.deepcopy(p['entities'][0])
p.update(name='THE END · Сломанные вещи и добыча',assets={},templates=[],entities=[],animationClips=[],items=[])
sets=[('matter-fire-v1',['bench_broken','notice_board_broken','market_cart_broken']),('materials-v1',['icon_meat','icon_antler','icon_tusk','icon_claw'])]
for folder,keys in sets:
 m=json.loads((engine/'assets'/folder/'manifest.json').read_text('utf-8'))
 for key in keys:
  a=next(x for x in m['assets'] if x['id']==key);data=(engine/'assets'/folder/a['file']).read_bytes();w,h=struct.unpack('>II',data[16:24])
  p['assets'][key]={'id':key,'name':a['name'],'mimeType':'image/png','width':w,'height':h,'dataUri':'data:image/png;base64,'+base64.b64encode(data).decode()}
  t=copy.deepcopy(base);t.update(id=key,name=a['name'],bones=t['bones'][:1],slots=[],anchors={},previewWidth=320,previewHeight=256,thumbnailSvg='',boneParts=[{'id':key,'boneId':'root','content':{'kind':'raster','assetId':key},'naturalWidth':w,'naturalHeight':h,'localX':0,'localY':-h/2,'zOffset':0}]);p['templates'].append(t)
  e=copy.deepcopy(ent);e.update(id=key,name=a['name'],templateId=key,entityType='static_object',activeAnimationClipId='',species='',slots=[]);p['entities'].append(e)
p['activeEntityId']='bench_broken';(out/'asset-composer-project.json').write_text(json.dumps(p,ensure_ascii=False,separators=(',',':')),'utf-8');print('Native review:',len(p['entities']),'objects')
