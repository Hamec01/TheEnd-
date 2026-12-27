# Воспроизведение примерки

Рабочий Composer находится в D:/asset-composer/artifacts/asset-composer. Новые рисунки и данные лежат в engine/assets/chibi-equipment-v1. Палитра cloth добавлена в обе локальные копии chibi-hands-v1.

Файл composer-integration.patch содержит изменения исходников Composer относительно его HEAD. При переносе работы нужны также новые файлы materials_*.png, materials-equipment-v1.json, записи из composer-atlases.json и текущий materialsEquipmentCurrent.test.ts в папке tests. Патч не включает бинарные изображения.

Проверяемая примерка запускается из папки Composer.

```powershell
$env:MATERIALS_EQUIPMENT_REVIEW='1'
$env:MATERIALS_EQUIPMENT_OUT='D:/TheEnd/engine/assets/chibi-equipment-v1/review-current'
pnpm exec vitest run tests/materialsEquipmentCurrent.test.ts --testTimeout=120000
```

Контрольный проект содержит встроенные изображения. Его можно открыть в Composer без отдельного импорта PNG.

В scripts register-equipped.py и pack-cloth.cjs сохранены операции регистрации и подготовки размеров. Они используют пути этой рабочей машины. Для повторного запуска на другой машине пути нужно заменить.

Материалы для существующих моделей с отметкой [x] повторно не создаются. Арбалет собран из рисунка пользователя, новый болт создан встроенным image_gen.

Текущий проект с анимациями находится в `engine/assets/chibi-equipment-v1/animation-review/asset-composer-project.json`. Прежний review-current сохраняет начальную статическую примерку.

В `composer-source` сохранены новые файлы реализации и проверки. В composer-integration.patch находятся изменения отслеживаемых файлов Composer. Изображения и метаданные диапазонов атласов лежат в assets/chibi-equipment-v1/composer-sources и composer-atlases.json.

```powershell
$env:RANGED_REVIEW='D:/TheEnd/engine/assets/chibi-equipment-v1/animation-review'
pnpm exec vitest run tests/rangedEquipment.test.ts --testTimeout=900000
$env:EQUIPMENT_ACTION_REVIEW=$env:RANGED_REVIEW
$env:EQUIPMENT_RIG_EXPORT='1'
pnpm exec vitest run tests/equipmentAnimationAudit.test.ts tests/exportEquipmentRig.test.ts
```

После экспорта `finalize-ranged.py` регистрирует отдельный прозрачный модуль арбалета и болт. Параметр `--accept` ставит отметку в equipment после визуальной проверки. Копии восьми прежних голов и внешностей при экспорте поз не перерисовываются.
