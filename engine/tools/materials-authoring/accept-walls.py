"""Accept only the selected originals already inspected in native Composer."""
from pathlib import Path
from PIL import Image
import json,hashlib,shutil,re
engine=Path(__file__).resolve().parents[2];root=engine/'art-reviews/codex-walls'
review=root/'native-review-20261229'
selection=json.loads((review/'selection.json').read_text('utf-8'))
checkpoint=json.loads((root/'checkpoint.json').read_text('utf-8'))
accepted=['castle_stairs_side','castle_stairs_front','tower_ladder','palisade_gate_leaf',
          'palisade_watchtower','wall_tower','wall_gate_frame','wall_gate_leaf','stone_marks']
page=engine/'docs/materials/index.html';html=page.read_text('utf-8');report=[]
for key in accepted:
    row=next(a for a in checkpoint['assets'] if a['id']==key)
    chosen=selection[key];source=Path(chosen['path']);raw=source.read_bytes()
    assert hashlib.sha256(raw).hexdigest()==chosen['sha256']
    target=root/(key+'.png')
    if target.exists() and target.resolve()!=source.resolve():
        assert hashlib.sha256(target.read_bytes()).hexdigest()==row['sha256'],('shared original changed',key)
        backup=root/'drafts'/(key+'-before-20261229.png')
        if not backup.exists():shutil.copy2(target,backup)
    if source.resolve()!=target.resolve():shutil.copy2(source,target)
    image=Image.open(target)
    row.update(status='native-art-reviewed',file=target.name,size=list(image.size),mode=image.mode,
               sha256=chosen['sha256'],review='native-review-20261229/asset-composer-project.json')
    html,n=re.subn(r'^\[ \] \| '+key+r' \|','[x] | '+key+' |',html,flags=re.M)
    assert n==1 or re.search(r'^\[x\] \| '+key+r' \|',html,re.M),key
    report.append(dict(id=key,source=chosen['path'],file=target.as_posix(),sha256=chosen['sha256'],size=list(image.size)))
for key,reason in [('wall_face','visible horizontal-repeat seam'),('wall_top','visible repeat seams on both axes'),('stone_foot','strip height/proportion and repeat endpoints need correction')]:
    row=next(a for a in checkpoint['assets'] if a['id']==key)
    row.update(status='draft-needs-correction',candidate=selection[key]['path'],reason=reason)
    assert re.search(r'^\[ \] \| '+key+r' \|',html,re.M)
(root/'checkpoint.json').write_text(json.dumps(checkpoint,ensure_ascii=False,indent=2)+'\n','utf-8')
page.write_text(html,'utf-8')
(review/'accepted.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n','utf-8')
with (root/'README.ru.md').open('a',encoding='utf-8') as f:
    f.write('''

## Продолжение 29 декабря 2026: актуальное состояние

Предыдущая остановка отменена новым поручением автора. HTML перечитан, git pull —
already up to date. Восемь принятых рисунков Gemini не изменены (SHA-256 8/8).
Дополнительно приняты после осмотра в Asset Composer 12 оригиналов:
столб частокола, рама калитки, закрытый люк; две каменные лестницы, деревянная
лестница к открытому люку, створка частокола, четырёхногая вышка, круглая полевая
башня, каменная арка, дубовая створка с тремя полосами, шесть накладок старости.
Вместе с первыми тремя пробами готовы 15 из 18 позиций Кодекса.

Две лестницы теперь имеют 13 подъёмов и верхние площадки; геометрия рисовалась
по отдельным чертежам. Каменный проём шириной около своей высоты; дубовая створка
720×1440 по основному силуэту, без лишнего орнамента. У вышки четыре отдельные
опоры. В ранее выбранной tower_ladder фактически уже есть тусклый дневной свет
в проёме: прежнее замечание про магенту внутри него устарело, PNG сохранён.

Открыты wall_face и wall_top (швы видны на повторе), stone_foot (пропорция и
согласование концов). Исправленные черновики есть в drafts, но галочки им не
поставлены. Не принимать их по факту наличия файла.

Нативный проект и шесть экспортированных из интерфейса Composer контрольных
листов: native-review-20261229. selection.json содержит источники и хеши всех
показанных картинок, accepted.json — только принятые в этой дополнительной партии.
Исходные PNG не уменьшались, фон не вырезался, в engine/assets не переносились.
Предыдущие выбранные версии сохранены в drafts/*-before-20261229.png.
Точные запросы и источники генератора сохранены в *20261229.json. Все новые
рисунки сделаны встроенным image_gen. Геометрические SVG/PNG — только чертежи,
не финальные ассеты. Игровая интеграция стен остаётся задачей программиста.
''')
print('Accepted and ticked',len(report),'additional wall originals; 3 remain open')
