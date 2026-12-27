"""Register already painted mouth cels and update the downloadable native pack."""
from pathlib import Path
import json,shutil,zipfile,hashlib,subprocess

here=Path(__file__).parent
out=here.parents[1]/'assets/chibi-mouths-v1'
pack=Path('D:/asset-composer/artifacts/asset-composer/public/asset-packs/chibi-tokens-v1')
mouths=json.loads((pack/'mouths-v1.json').read_text('utf-8'))
ids={m['id'] for m in mouths}
modules=json.loads((pack/'modules.json').read_text('utf-8'))
modules=[m for m in modules if m['id'] not in ids]+mouths
(pack/'modules.json').write_text(json.dumps(modules,ensure_ascii=False,indent=2)+'\n','utf-8')
added=['modules.json','atlases.json','animations.json','asset-composer-project.json','mouths-v1.json','mouths-animated-project.json','README-mouths.ru.md']
for m in mouths:
    key=m['id']
    # Existing painted rest cell; SVG is the native atlas crop, not a redrawing.
    shutil.copy2(out/'frames'/(key+'_rest.png'),pack/'modules'/(key+'.png'))
    svg=f'<svg xmlns="http://www.w3.org/2000/svg" width="36" height="24" viewBox="0 0 192 128"><image href="../{key}.png" width="768" height="384"/></svg>'
    (pack/'modules'/(key+'.svg')).write_text(svg,'utf-8')
    added += [key+'.png','modules/'+key+'.png','modules/'+key+'.svg']
readme='''# Рты и губы для рисованного чиби

Восемь вариантов: мужской тонкий, мужской широкий, женский тонкий, женский
с мягким изгибом, полные мягкие, полные розовые, со шрамом, крестьянский
с неровными зубами. Каждый содержит 12 нарисованных кадров на RGBA-атласе.

Открыть `mouths-animated-project.json` в Asset Composer, затем
«Внешность → Инструменты → Изменить чиби → Рот».
Анимации: «Рот · разговор», «Рот · злость», «Рот · удивление»,
«Рот · боль», «Рот · неприязнь». «Форма рта» позволяет выбрать кадр вручную.
Направления RIGHT/LEFT используют один рисунок с отражением всей фигуры.

Кадры: покой; М/Б/П; А; Э/И; О/У; Ф/В; стиснутые зубы; крик;
удивление; изумление; боль; неприязнь. Речевая последовательность идёт
по времени клипа; синхронизации с фонемами конкретной аудиозаписи пока нет.

Без выбранного рта чиби получает тонкий мужской или женский рот по умолчанию.
Чтобы явно скрыть его, снимите «Показывать рот». Закрытый шлем скрывает рот.
Выбранный стиль не заменяется общим ртом при смене эмоции.

Рисунки: built-in image_gen. Примерка и анимация: native Asset Composer.
Подготовка PNG: только обрезка, масштабирование и упаковка исходных пикселей
через FFmpeg. Исходники и точные промпты сохранены в engine/assets/chibi-mouths-v1.
'''
(pack/'README-mouths.ru.md').write_text(readme,'utf-8')
(out/'README.ru.md').write_text(readme,'utf-8')
manifest=json.loads((out/'manifest.json').read_text('utf-8'))
manifest.update(animationProject='review/asset-composer-project.json',preview='review/preview.webp',fps=24,cellSize=[192,128],atlasSize=[768,384],clips=['face_talk','face_angry','face_surprised','face_pain','face_disgust'],sha256={m['id']+'.png':hashlib.sha256((out/(m['id']+'.png')).read_bytes()).hexdigest() for m in mouths})
(out/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n','utf-8')
# Keep the native source in the game's workspace as well as the live Composer checkout.
composer=pack.parents[2]
source=out/'composer-source'
changed=['src/components/workbench/ChibiPackDialog.tsx','src/data/chibiTokenPack.ts','src/data/chibiTokenAnimations.ts','src/domain/types.ts','src/domain/schema.ts','src/lib/chibiEquipment.ts','src/lib/chibiFace.ts','src/lib/evaluationPipeline.ts','src/lib/theEndRigPack.ts','tests/chibiTokenPack.test.ts','tests/chibiFace.test.ts','tests/chibiAnimationDuplicates.test.ts','tests/exportChibiRig.test.ts']
new=['src/data/chibiMouths.ts','src/data/tokenFaceAnimations.ts','src/lib/theEndRigMouths.ts','tests/mouthComposer.test.ts']
for path in changed+new:
    target=source/path;target.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(composer/path,target)
(out/'composer-integration.patch').write_bytes(subprocess.check_output(['git','diff','--',*changed],cwd=composer))
for file in ['mouths-v1.json','atlases.json']:
    data=json.loads((pack/file).read_text('utf-8'))
    if file=='atlases.json':data={key:value for key,value in data.items() if key in ids}
    (out/('composer-'+file)).write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n','utf-8')
rig=pack.parent/'chibi-rig-v1'
rig_manifest=json.loads((rig/'manifest.json').read_text('utf-8'))
assert len(rig_manifest['looks'])==8
rig_out=out/'rig-export';(rig_out/'looks').mkdir(parents=True,exist_ok=True)
for file in ['manifest.json']+['animations-'+age+'.json' for age in ['child','teen','adult','elder']]:shutil.copy2(rig/file,rig_out/file)
for look in rig_manifest['looks']:
    for key in ['sheet','mouthSheet']:shutil.copy2(rig/look[key],rig_out/look[key])
archive=pack/'chibi-tokens-v1.zip'
pending=pack/'chibi-tokens-v1-mouths.pending.zip'
with zipfile.ZipFile(archive) as source,zipfile.ZipFile(pending,'w',zipfile.ZIP_DEFLATED,compresslevel=1) as dest:
    for entry in source.infolist():
        if entry.filename not in added:dest.writestr(entry,source.read(entry.filename))
    for path in added:dest.write(pack/path,path)
pending.replace(archive)
with zipfile.ZipFile(archive) as verify:
    assert len(verify.namelist())==len(set(verify.namelist()))
    for path in added:assert verify.read(path)==(pack/path).read_bytes(),path
print('Registered',len(mouths),'mouth styles;',len(modules),'total modules; ZIP contents verified')
