"""Record native visual review and tick only the inspected existing art."""
from pathlib import Path
from PIL import Image
import hashlib, json, re, zipfile

engine=Path(__file__).resolve().parents[2]
out=engine/'art-reviews/materials-finish'
packing=json.loads((out/'packing.json').read_text('utf-8'))
manifest=json.loads((engine/'assets/materials-v1/manifest.json').read_text('utf-8'))
assets={a['id']:a for a in manifest['assets']}
for stem,label in [('zelya_igrovoy_razmer_128_px','potions'),('rudnye_vyhody_igrovoy_razmer_256_px','ore-outcrops')]:
    source=Path('C:/Users/ham/Downloads')/(stem+'_export.zip')
    with zipfile.ZipFile(source) as z:
        for suffix,ext in [('_preview.jpg','jpg'),('.png','png'),('.atlas.json','atlas.json')]:
            name=next(n for n in z.namelist() if n.endswith('/'+stem+suffix))
            (out/('native-'+label+'.'+ext)).write_bytes(z.read(name))

page=engine/'docs/materials/index.html'
html=page.read_text('utf-8')
for record in packing:
    key=record['id'];a=assets[key];path=engine/'assets/materials-v1'/a['file']
    im=Image.open(path)
    assert im.mode=='RGBA' and im.getchannel('A').getextrema()[0]==0
    assert max(im.size)==(128 if key.startswith('potion_') else 256), (key,im.size)
    assert hashlib.sha256(path.read_bytes()).hexdigest()==a['sha256']
    bbox=im.getchannel('A').getbbox()
    assert bbox and bbox[0]>0 and bbox[1]>0 and bbox[2]<im.width and bbox[3]<im.height
    record.update(reviewed=True,reviewMethod='Asset Composer native preview and export',
                  nativeReview='native-potions.png' if key.startswith('potion_') else 'native-ore-outcrops.png',
                  sha256=a['sha256'],alphaBounds=list(bbox))
    pattern=r'^\[ \] \| '+re.escape(key)+r' \|[^\n]*'
    html,n=re.subn(pattern,lambda m:m[0].replace('[ ]','[x]',1)+' | engine/assets/materials-v1/'+a['file'],html,flags=re.M)
    assert n==1 or re.search(r'^\[x\] \| '+re.escape(key)+r' \|',html,re.M),key

accepted=['palisade_post','palisade_gate_frame','tower_hatch']
checkpointPath=engine/'art-reviews/codex-walls/checkpoint.json'
checkpoint=json.loads(checkpointPath.read_text('utf-8'))
for key in accepted:
    source=engine/'art-reviews/codex-walls'/(key+'.png')
    row=next(a for a in checkpoint['assets'] if a['id']==key)
    assert row['sha256']==hashlib.sha256(source.read_bytes()).hexdigest()
    row.update(status='native-art-reviewed',review='materials-finish/asset-composer-project.json; preview beside accepted Gemini reference')
    html,n=re.subn(r'^\[ \] \| '+key+r' \|', '[x] | '+key+' |', html,flags=re.M)
    assert n==1 or re.search(r'^\[x\] \| '+key+r' \|',html,re.M),key
checkpointPath.write_text(json.dumps(checkpoint,ensure_ascii=False,indent=2)+'\n','utf-8')
page.write_text(html,'utf-8')
(out/'packing.json').write_text(json.dumps(packing,ensure_ascii=False,indent=2)+'\n','utf-8')
(out/'README.ru.md').write_text('''# Проверка существующих исходников в Asset Composer

Приняты 16 флаконов и 6 рудных выходов: игровые PNG в `engine/assets/materials-v1`,
в HTML отмечены 22 строки с путями. Исходные рисунки сделаны встроенным image_gen;
точные запросы и источники сохранены в `engine/tools/materials-authoring/*.json`,
копии полноразмерных PNG — в `sources`. `packing.json` содержит размеры, crop и SHA-256.

`asset-composer-project.json` — переносимый нативный проект: каждый рисунок отдельно,
два общих листа, сравнения стен с принятыми образцами и повтор кладки 3×2.
Листы `native-potions.*` и `native-ore-outcrops.*` экспортированы через интерфейс
Asset Composer, не собраны внешней рисовалкой. Визуально проверены все 22 предмета
на холсте. PNG проверены на размер, прозрачность, целый силуэт и совпадение хешей.

Также осмотрены три существующих оригинала стен: `palisade_post`,
`palisade_gate_frame`, `tower_hatch`; отмечены готовыми в `pictures-walls`.
Это полноразмерные сырые рисунки на магенте для программиста, не игровые спрайты:
фон не вырезался, размер не менялся, в `engine/assets` они не переносились.

Оставлены открытыми: лестницы (13 ступеней и площадки), `tower_ladder` (свет в люке),
створка частокола (пропорция 2:1), вышка (четыре опоры), `wall_face` (стыки повторения),
а также шесть ещё не нарисованных частей стен. Новые исправления проверять отдельно.
Проверки в игре этой партией не выполнялись.
''','utf-8')
print('Accepted and ticked:',len(packing),'materials,',len(accepted),'raw wall originals')
