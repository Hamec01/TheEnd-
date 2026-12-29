"""Install the three native compositions inspected in Composer at original size."""
from pathlib import Path
from PIL import Image
import json,shutil,hashlib,re,zipfile
import numpy as np
engine=Path(__file__).resolve().parents[2];root=engine/'art-reviews/codex-walls';source=root/'tile-seam-authoring'
checkpoint=json.loads((root/'checkpoint.json').read_text('utf-8'));page=engine/'docs/materials/index.html';html=page.read_text('utf-8');report=[]
with zipfile.ZipFile('C:/Users/ham/Downloads/batch_3entities_export.zip') as z:
    for name in z.namelist():
        if not name.endswith('/'):(source/('native-'+Path(name).name)).write_bytes(z.read(name))
for key in ['wall_face','wall_top','stone_foot']:
    file=source/(key+'.png');im=Image.open(file);w,h=im.size
    assert im.mode=='RGBA' and im.getchannel('A').getextrema()==(255,255)
    original=root/'drafts'/(key+'-wrapped-guide.png');assert Image.open(original).size==(w,h)
    a=np.asarray(im.convert('RGB')).astype(float)
    lr=float(np.abs(a[:,0]-a[:,-1]).mean());normal=float(np.abs(a[:,1:]-a[:,:-1]).mean());tb=float(np.abs(a[0]-a[-1]).mean())
    assert lr<normal*1.25+.5,(key,lr,normal)
    if key=='wall_top':assert tb<float(np.abs(a[1:]-a[:-1]).mean())*1.25+.5
    row=next(a for a in checkpoint['assets']if a['id']==key);target=root/(key+'.png')
    sha=hashlib.sha256(file.read_bytes()).hexdigest()
    if target.exists() and hashlib.sha256(target.read_bytes()).hexdigest()!=sha:
        assert hashlib.sha256(target.read_bytes()).hexdigest()==row['sha256']
        backup=root/'drafts'/(key+'-before-seam-composition-20261229.png')
        if not backup.exists():shutil.copy2(target,backup)
    shutil.copy2(file,target)
    row.update(status='native-art-reviewed',file=target.name,size=[w,h],mode=im.mode,sha256=sha,review='tile-seam-authoring/asset-composer-project.json',authoring='tile-seam-authoring/'+key+'.svg')
    row.pop('reason',None);row.pop('candidate',None)
    html,n=re.subn(r'^\[ \] \| '+key+r' \|','[x] | '+key+' |',html,flags=re.M)
    assert n==1 or re.search(r'^\[x\] \| '+key+r' \|',html,re.M)
    report.append(dict(id=key,size=[w,h],sha256=sha,leftRightDifference=lr,normalDifference=normal,topBottomDifference=tb,method='image_gen local painted repair, native Composer SVG composition; original dimensions'))
(source/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n','utf-8')
(root/'checkpoint.json').write_text(json.dumps(checkpoint,ensure_ascii=False,indent=2)+'\n','utf-8');page.write_text(html,'utf-8')
with (root/'README.ru.md').open('a',encoding='utf-8')as f:
    f.write('''

## Последние три позиции завершены

`wall_face`, `wall_top`, `stone_foot` исправлены и проверены в Asset Composer.
Теперь в pictures-walls готовы все 18 позиций Кодекса; 8 образцов Gemini сохранены.
Текстуры проверены повтором 3×2 и 2×2, основание — повтором 3×1.
Граница повторения по разности соседних пикселей теперь сопоставима с обычным
переходом внутри изображения; измерения в tile-seam-authoring/acceptance.json.

Правка выполнена локально: исходные рисованные пиксели циклически сдвинуты без
масштабирования, image_gen дорисовал нарушенные стыки, затем нарисованные участки
совмещены с оригиналом масками в нативных SVG Asset Composer. Остальные части
живописи сохранены. Для верхней текстуры сохранена исходная непрерывность всех
четырёх границ. SVG, исходники, точные запросы и переносимый проект сохранены.
Финальные PNG остаются в исходном разрешении: 1774×887, 1254×1254, 2172×724.
Полоса основания имеет высоту нарисованной части около 217 пикселей, отношение
длины к высоте около 10:1; верх и низ PNG оставлены с магентой для программиста.
Магента не вырезана в прозрачность, игровые версии в engine/assets не создавались.
Три контрольных PNG повторов экспортированы из интерфейса Composer и сохранены
в tile-seam-authoring/native-*.png. Для следующей работы читать актуальный HTML,
а не старые замечания этого дневника. Игровая интеграция не проверялась.
''')
print('All 18 Codex wall art rows complete; 3 native tile compositions accepted')
