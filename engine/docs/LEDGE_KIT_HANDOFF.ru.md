# Уступы для кисти · ledge-kit-v1

## Установленный пак

Пак из 215 PNG и шести палитр установлен в [THE END](../assets/ledge-kit-v1) и в `E:/vectoreditor/artifacts/asset-composer/public/asset-packs/ledge-kit-v1`. При установке сначала собрана копия Composer, затем пересобран каталог THE END. База рабочего дерева `749e04f`. Совпадение всех SHA-256 в двух паках и каталоге проверено.

| Вид | PNG | Отдельные спрайты | Пикселей | Сборка |
|---|---:|---:|---:|---|
| Земля | 37 | 22 из 22 | 2 858 666 | [18 и 120 м](../../scratch/ledges/preview/earth-assembly.jpg) |
| Камень | 37 | 22 из 22 | 2 817 543 | [18 и 120 м](../../scratch/ledges/preview/stone/stone-assembly.jpg) |
| Снег | 37 | 22 из 22 | 2 948 140 | [18 и 120 м](../../scratch/ledges/preview/snow/snow-assembly.jpg) |
| Песчаник | 37 | 22 из 22 | 2 945 297 | [18 и 120 м](../../scratch/ledges/preview/sandstone/sandstone-assembly.jpg) |
| Берег | 30 | 18 из 18 | 1 724 550 | [18 и 120 м](../../scratch/ledges/preview/bank/bank-assembly.jpg) |
| Глина | 37 | 22 из 22 | 2 946 537 | [18 и 120 м](../../scratch/ledges/preview/clay/clay-assembly.jpg) |

У берега высоты 1,2 и 2,5 м. У остальных видов дополнительно есть 5 м. В установленных файлах прошли проверку края все 128 отдельных PNG, а 87 полос проверены в тройном повторении и со смешанными четвертями.

У четырёх высоких концов гранита центральные 155 пикселей стыковочного столбца совпадают со стенкой по RGB. Цвет применяется один раз, с плавным переходом внутрь склона. Светлый верх гранита и более тёмная стенка сохранены. Для снега выпущен светлый карниз с холодной тенью, он продолжается на склоне. Яркие пиксели подняты внутрь снежного края, чтобы внешняя граница не давала светлой каймы. [Высокие стыки гранита крупнее](../../scratch/ledges/checks/stone/high-ends-zoom.png)

[Общий лист пяти новых видов](../../scratch/ledges/preview/five-biomes.jpg) · [Проверки полос и краёв](../../scratch/ledges/checks) · [Исходники и запросы ImageGen](../../scratch/ledges/raw)

Сборку для отдельного вида можно воспроизвести, подставив его ID вместо `snow`:

```powershell
python scratch/ledges/package_earth.py --biome snow
python scratch/ledges/package_earth.py --biome snow --verify
python scratch/ledges/assemble.py --biome snow
```

Финальная проверка установки из `C:/theend`:

```powershell
python scratch/ledges/publish_ledge.py
node C:/theend/engine/scripts/sync-composer-assets.cjs
python scratch/ledges/publish_ledge.py --verify
$dir = 'engine/assets/ledge-kit-v1'
$files = (Get-Content "$dir/manifest.json" -Raw -Encoding UTF8 | ConvertFrom-Json).assets |
    Where-Object { !$_.tile } | ForEach-Object { "$dir/$($_.file)" }
python engine/scripts/check-sprite-edges.py @files
```

Синхронизация собрала каталог из 516 элементов. Изменения в `engine` относятся к ассетам, их каталогу и регистрации пака в скрипте синхронизации. Визуальная проверка сделана в `scratch/ledges/assemble.py`. Коммитов и активных задач генерации нет.

## Как была сделана проба earth

На основе `a2333b8` собран земляной вид `earth` по [заданию](PROMPT_LEDGES.ru.md). Художественный образец и все 37 частей нарисованы встроенным ImageGen. [Исходники и запросы](../../scratch/ledges/raw) сохранены рядом с [палитрой из 12 цветов](../../scratch/ledges/earth-palette.json). Начальную палитру уточнили по фактуре земли и луговой плитке при экспорте.

- [Картина 1536 × 1536](../../scratch/ledges/preview/earth-concept.png) с дугой и тропой, чиби высотой 107 пикселей.
- [Обычный вид на 18 м](../../scratch/ledges/preview/earth-18m.png) с земляным уступом высотой 2,5 м, тропой и игровым чиби.
- [Дальний вид на 120 м](../../scratch/ledges/preview/earth-120m.png) с дугой, кольцом, S-изгибом, проходом и примерами трёх высот. На дальней стороне кольца видна кромка.
- [37 PNG и манифест](../../scratch/ledges/pilot). Общий объём — 2 858 666 пикселей. Стенки занимают 58, 120 и 240 пикселей по высоте при 48 пикселях на метр. В отдельных спрайтах прозрачное поле 4 пикселя.

В [сборке](../../scratch/ledges/assemble.py) использованы луговая плитка, земля и чиби проекта. Масштаб меняет только камера. Стенка следует кривой с вертикальным перепадом, направление меняет яркость, отвороты скрывают её за кромкой. Четверти чередуются, а концы, осыпь и отдельные детали дополняют стенку. Минимальный радиус кривой в сценах — 4,13 м.

Первый просмотр показал заметный стык на переходе от стенки к склону. В окончательной пробе дёрн и осыпь продолжаются в рисунках концов. Высокие стенки перерисованы более глубокими слоями вместо узкой полосы из первых черновиков.

## Как проверить

Из `C:/theend`:

```powershell
python scratch/ledges/package_earth.py
python scratch/ledges/package_earth.py --verify
python scratch/ledges/assemble.py
$pilot = 'scratch/ledges/pilot'
$files = (Get-Content "$pilot/manifest.json" -Raw -Encoding UTF8 | ConvertFrom-Json).assets |
    Where-Object { !$_.tile } | ForEach-Object { "$pilot/$($_.file)" }
python engine/scripts/check-sprite-edges.py @files --sheet scratch/ledges/checks/earth-isolated-edges.png
```

Штатная проверка дала `22 из 22 годны`. У 15 полос совпадают граничные колонки всех четвертей и полных полос внутри одной группы. Сборка проверяет 12 стыков концов по высоте. [Листы тройного повторения и смешанных четвертей](../../scratch/ledges/checks) включают все пары вариантов. [Лист отдельных спрайтов](../../scratch/ledges/checks/earth-isolated-edges.png) показывает края на зелёном, тёмном и розовом.

Архив первоначальной пробы сохранён в `scratch/ledges/pilot`. Её PNG вошли в установленный пак с прежними SHA-256.
