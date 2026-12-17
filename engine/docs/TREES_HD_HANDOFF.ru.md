# Перерисовка деревьев nature-brush-v2

## Пак установлен

На основе `bb28c58` перерисованы оставшиеся 28 деревьев в четырёх группах из задания. PNG и метаданные установлены в `C:/theend/engine/assets/nature-brush-v2` и `E:/vectoreditor/artifacts/asset-composer/public/asset-packs/nature-brush-v2`. У четырёх деревьев пробы сохранены исходные байты и значения `trunks.json`. Все 44 записи манифеста вне новой партии, включая пробу, совпадают побайтно с состоянием до установки. В 28 обновлённых записях изменены `imageWidth`, `imageHeight`, `sourceRect`, `pivot` и `sha256`. Оба `trunks.json` содержат 32 записи. В текущем движке координаты из JSON имеют приоритет над прежней таблицей и входят в ресурсы сборки.

Длинная сторона всех новых рисунков — 1024 пикселя, вокруг рисунка по 4 прозрачных пикселя. Максимальное отклонение пропорций от оригинала — 4,30 %. Матовая подложка снята с новых рисунков, прозрачные пиксели получили цвет ближайшей непрозрачной области. Несколько новых рисунков при экспорте подогнаны по пропорциям. Неподходящие варианты кипариса, голубой ели и снежной пихты оставлены среди черновиков. Основания двух берёз перерисованы без поросли. Контуры всех четырёх групп осмотрены на зелёном, тёмном и розовом фоне, силуэты сверены с пробой на луговой траве.

- [Все 32 на луговой траве](../../scratch/trees-hd/continuation/checks/all-32-grass.jpg)
- [Края всех 32 на трёх фонах](../../scratch/trees-hd/continuation/checks/all-32-edges.png)
- [Новые спрайты](../../scratch/trees-hd/continuation/sprites), [запросы встроенного ImageGen и исходные рисунки](../../scratch/trees-hd/continuation/raw), [резервные PNG](../../scratch/trees-hd/originals) и [копии обоих манифестов и trunks.json до установки](../../scratch/trees-hd/continuation/pre-install)

Из `C:/theend`:

```powershell
node C:/theend/engine/scripts/sync-composer-assets.cjs
python scratch/trees-hd/install_remaining.py --verify
$files = Get-ChildItem engine/assets/nature-brush-v2/manifest.json |
    Get-Content -Raw -Encoding UTF8 | ConvertFrom-Json |
    Select-Object -ExpandProperty assets | Where-Object group -eq trees |
    ForEach-Object { "engine/assets/nature-brush-v2/$($_.file)" }
python engine/scripts/check-sprite-edges.py @files --long 1024 --sheet scratch/trees-hd/continuation/checks/all-32-edges.png
```

Синхронизация собрала каталог из 301 элемента. SHA-256 всех 32 деревьев совпали между паком, зеркалом и `sources.json`. Штатная проверка установленных PNG дала `32 из 32 годны`. Доля случайной полупрозрачности внутри и мусора за контуром в её отчёте — 0 % у всех 32. Проверка проводилась по установленным файлам и визуальным листам. Код движка и скрипты проверки и синхронизации не менялись. Коммитов и активных задач генерации нет.

## Как была сделана проба

Проба была подготовлена на основе `b510a9c`. Резервные копии всех 32 старых деревьев в `scratch/trees-hd/originals/` побайтно совпадали с PNG в паке и зеркале перед установкой пробы.

В [pilot](../../scratch/trees-hd/pilot) лежат четыре новых RGBA PNG, [манифест пробы](../../scratch/trees-hd/pilot/manifest.json) и [trunks.json](../../scratch/trees-hd/pilot/trunks.json). Поля `x`, `ground`, `radius` измерены по фактическому основанию и выражены в долях обрезанного рисунка. `pivot` использует ту же точку в пикселях относительно `sourceRect`. В манифесте пробы отличаются только `imageWidth`, `imageHeight`, `sourceRect`, `pivot`, `sha256`. Сливать записи по `id` с полным манифестом при установке.

| Спрайт | PNG с полями | Изменение пропорций | Яркость края к середине |
|---|---:|---:|---:|
| `cedar_atlas` | 1032 × 899 | +1,38 % | 0,60 |
| `oak_ancient` | 1032 × 760 | −0,29 % | 0,55 |
| `spruce_snow_heavy` | 1032 × 993 | +2,34 % | 0,56 |
| `cherry_pink` | 1032 × 928 | +2,56 % | 0,56 |

[Превью на игровой траве](../../scratch/trees-hd/checks/grass-and-hero.jpg) собрано с луговым тайлом из `terrain-pack-v1` и спрайтом `hero-right.png` при 55 пикселях на метр. Рост героя 2,22 м. Для типичного размера кисти применена та же нижняя граница высоты дерева 5,55 м, что в `CoverPlant.Stand`. Подрезка и тень под стволом на превью рассчитаны по формуле `CoverRoots.Bury` с новыми координатами ствола. [Края на трёх фонах](../../scratch/trees-hd/checks/edges.png) осмотрены визуально. Проверены поле ровно 4 пикселя по периметру, видимая длинная сторона 1024, пропорции, хеши, прозрачные просветы, отсечка альфы ниже 5 % и цвет ближайшей непрозрачной части в прозрачных пикселях.

Исходные рисунки лежат в `scratch/trees-hd/raw/`, запросы генерации и пути к исходным рендерам — в `scratch/trees-hd/generation.json`. Первый дуб вышел шире допуска, второй с длинными открытыми корнями. Оба исходника сохранены с пометкой `oak_rejected_*`. В пробе третий вариант с коротким основанием. Активных задач генерации нет.

Из `C:/theend`:

```powershell
python scratch/trees-hd/package_pilot.py
python scratch/trees-hd/package_pilot.py --metadata
python engine/scripts/check-sprite-edges.py scratch/trees-hd/pilot --long 1024 --sheet scratch/trees-hd/checks/edges.png
python scratch/trees-hd/preview_pilot.py scratch/trees-hd/checks/grass-and-hero.jpg
```

Последний запуск штатной проверки дал `4 из 4 годны`. Доля случайной полупрозрачности внутри и мусора за контуром в её отчёте — 0 % у всех четырёх.

Оригинальные четыре PNG и их метаданные остались в `scratch/trees-hd/pilot/` для сравнения с последующими партиями.
