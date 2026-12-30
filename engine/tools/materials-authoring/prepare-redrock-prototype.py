"""Lay out the approval painting and the existing chibi in a native Composer project.

No production terrain is replaced. PNG pixels are painted by image_gen or exported
by Composer; this script only describes native layers, placement and scale.
"""
from pathlib import Path
import base64, copy, hashlib, json
from PIL import Image

engine = Path(__file__).resolve().parents[2]
out = engine / 'art-reviews/telfaren-redrock-prototype'
project = json.loads((engine / 'art-reviews/wooden-mug/native/asset-composer-project.json').read_text('utf-8'))
template = copy.deepcopy(project['templates'][1])
template.update(id='telfaren-redrock-prototype', name='Тел’фарен · красная столовая гора · проба',
                description='Две ступени, лестница и готовый чиби 107 px. Только проба манеры, не набор для кисти.',
                entityTypes=['static_object'], previewWidth=2048, previewHeight=2048)
template['bones'][0]['name'] = 'Вся пробная сцена'
template['boneParts'] = []
assets = {}

def asset(key, name, path):
    im = Image.open(path)
    assets[key] = dict(id=key, name=name, mimeType='image/png', width=im.width, height=im.height,
                       dataUri='data:image/png;base64,' + base64.b64encode(path.read_bytes()).decode())
    return im

background = out / 'sources/redrock-v2.png'
asset('redrock_painting', 'Красная гора · исходный рисунок', background)
template['boneParts'].append(dict(id='redrock_background', boneId='root',
    content=dict(kind='raster', assetId='redrock_painting'), naturalWidth=2048, naturalHeight=2048,
    localX=0, localY=0, zOffset=0))

chibi = out / 'native/chibi/redrock-chibi-scale.png'
im = asset('canonical_chibi', 'Готовый чиби · экспорт Composer', chibi)
box = im.getchannel('A').getbbox()
scale = 107 / (box[3] - box[1])
foot_x, foot_y = 1155, 1448
cx = foot_x - 1024 - ((box[0] + box[2]) / 2 - im.width / 2) * scale
cy = foot_y - 1024 - (box[3] - im.height / 2) * scale
template['boneParts'].append(dict(id='chibi_on_stairs', boneId='root',
    content=dict(kind='raster', assetId='canonical_chibi'), naturalWidth=im.width * scale,
    naturalHeight=im.height * scale, localX=cx, localY=cy, zOffset=20))

entity = copy.deepcopy(project['entities'][1])
entity.update(id=template['id'], templateId=template['id'], name=template['name'], activeAnimationClipId='')
project.update(id='theend-telfaren-redrock-prototype', name=template['name'], description=template['description'],
               templates=[template], entities=[entity], assets=assets, items=[], animationClips=[],
               itemFitProfiles=[], stateMachines=[], activeEntityId=entity['id'])
native = out / 'native'; native.mkdir(parents=True, exist_ok=True)
(native / 'asset-composer-project.json').write_text(json.dumps(project, ensure_ascii=False), 'utf-8')
report = dict(status='prototype-awaiting-author-approval', canvas=[2048,2048], pixelsPerMetre=48,
              paintingSourceSize=list(Image.open(background).size),
              sourceNote='Native layout scales the concept source to the 2048px review canvas; it is not a production terrain part.',
              chibiVisibleHeight=107, chibiMetres=107/48, chibiFoot=[foot_x,foot_y],
              chibiAlphaBounds=list(box), chibiAsset='native/chibi/redrock-chibi-scale.png',
              sourceSha256=hashlib.sha256(background.read_bytes()).hexdigest(),
              changedProductionAssets=False)
(out / 'layout.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n','utf-8')
print('Native review project prepared: 2048px scene, canonical chibi 107px on the lower staircase')
