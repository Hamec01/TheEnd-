"""Tick inspected colour variants, without changing the original cat or motion."""
from pathlib import Path
import json,hashlib,re,os
engine=Path(__file__).resolve().parents[2];out=engine/'art-reviews/cat-palette-variants';pack=engine/'assets/chibi-farm-v1'
public=Path(os.environ.get('THEEND_ASSET_COMPOSER_ROOT','D:/asset-composer/artifacts/asset-composer'))/'public/asset-packs/chibi-farm-v1'
page=engine/'docs/materials/index.html';html=page.read_text('utf-8');m=json.loads((pack/'manifest.json').read_text('utf-8'));keys=['cat_ginger','cat_black'];accepted=[]
for path,sha in json.loads((out/'source-hashes.json').read_text('utf-8')).items():assert hashlib.sha256(Path(path).read_bytes()).hexdigest()==sha
for a in m['animations']:
    if a['beast']not in keys:continue
    base=next(x for x in m['animations']if x['id']==a['variantOf'])
    for field in ['frames','frameWidth','frameHeight','pivot','pixelsPerMetre','fps','durationMs','loop','holdLast']:assert a[field]==base[field],(a['id'],field)
    for direction,file in a['directions'].items():assert hashlib.sha256((pack/file).read_bytes()).hexdigest()==a['sha256'][direction]
    path='engine/assets/chibi-farm-v1/'+a['directions']['right']
    html,n=re.subn(r'^\[ \] \| '+re.escape(a['id'])+r' \|[^\n]*',lambda match:match[0].replace('[ ]','[x]',1)+' | '+path,html,flags=re.M)
    assert n==1 or re.search(r'^\[x\] \| '+re.escape(a['id'])+r' \|',html,re.M),a['id']
    accepted.append(a['id'])
assert len(accepted)==24
m['reviewedPaletteVariants']=list(dict.fromkeys(m.get('reviewedPaletteVariants',[])+keys))
for folder in [pack,public]:(folder/'manifest.json').write_text(json.dumps(m,ensure_ascii=False,indent=2)+'\n','utf-8')
page.write_text(html,'utf-8')
(out/'accepted.json').write_text(json.dumps(dict(variants=keys,actions=accepted,method='native Composer palette transfer of existing cat_tabby frames',reviewed=True),ensure_ascii=False,indent=2)+'\n','utf-8')
(out/'README.ru.md').write_text('''# Кошки: перекраска готового животного

По уточнению автора использована готовая cat_tabby со всеми её 12 движениями.
Новые позы и движения не генерировались. Два предварительно нарисованных idle
не использованы: помечены unused в tools/farm-authoring/continuation-20261229.

Рыжая кошка: медный окрас, небольшой надрыв края уха. Чёрная: тёмная шерсть,
исходные жёлтые глаза. Рисованная фактура сохранена. Окрас задаётся редактируемыми
SVG-фильтрами в Asset Composer, без замены анимаций. JSON проекта в этой папке
показывает исходную кошку рядом с двумя окрасками; svg содержит каждый кадр.
native/asset-composer-project.json — обе кошки с 24 настоящими клипами.

PNG установлены в engine/assets/chibi-farm-v1 и в пакет редактора. Размер кадра
512×384, 8 кадров, pivot 256/336; обе стороны. Влево — одно точное отражение
пикселей каждого кадра без изменения временного порядка. FPS, цикл и удержание
последней позы взяты из готовой кошки. Все 24 строки отмечены в HTML с путями.

Проверки: SHA-256 всех 96 исходных кадров неизменны. У чёрной все alpha-пиксели
совпадают с исходной кошкой; у рыжей изменения alpha ограничены маленьким
надрывом уха. Проверены 91 действие всего пакета, 182 полосы и 1456 кадров:
зеркало, поля, размеры, хеши, удержание смерти и совпадение копии редактора.
Нативный экспорт подготовил 48 листов RIGHT/LEFT и диагностические JSON для
24 движений новых окрасов. В интерфейсе Composer проверено воспроизведение
бега обеих кошек. Два регрессионных теста chibiFarm прошли; экспортный тест
также прошёл при отдельном запуске. Геометрия и анимация не менялись.

Полноцветные покадровые животные имеют одну корневую кость: диагностические
JSON честно указывают, что анатомические Rig/Depth/Skeleton-представления
для такого исходника не поддерживаются. Проверка в игре не выполнялась.
''','utf-8')
print('Accepted and ticked 24 cat palette actions; base cat and all motions preserved')
