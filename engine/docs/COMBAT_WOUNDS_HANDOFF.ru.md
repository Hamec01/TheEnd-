# combat-wounds-v1 — передача этапа

## Цель и результат

Подготовлены четыре листа следов боя для наложения на чиби: `wound_blood`, `wound_pierce`, `wound_cut`, `wound_scrape`. Каждый лист содержит шесть отдельных вариантов, не анимацию. PNG RGBA и `manifest.json` находятся в `engine/assets/combat-wounds-v1/`. Те же файлы лежат в `E:/vectoreditor/artifacts/asset-composer/public/asset-packs/combat-wounds-v1/`; побайтовое совпадение проверено.

Исходники SVG находятся в Composer в `public/asset-packs/combat-wounds-v1/source/`. Команда `node scripts/build-combat-wounds.mjs` из корня Composer воспроизводит PNG и манифест через установленный в Composer `@resvg/resvg-js`. В меню редактора «Чиби → Персонажи» добавлена кнопка «Следы боя · 24»: она импортирует четыре SVG как рисунки в библиотеку и открывает её. Импорт через окно браузера не удалось проверить из-за недоступного browser webview; TypeScript и сборка проходят.

## Проверки

- `python scratch/combat-wounds-v1/verify.py` — OK: 4 листа, 24 разных варианта; правильные размеры, поля ≥ 4 px, ширина рисунков, SHA-256 и точное совпадение паков.
- `npm run typecheck` в Composer — exit 0.
- `npm run build:theend` в Composer — exit 0; предупреждения Vite о sourcemap и больших чанках, сборка успешна.
- Визуальный просмотр всех 24 вариантов поверх существующих головы и одежды чиби на траве и тёмной земле: `scratch/combat-wounds-v1/on-chibi-grass.jpg`, `on-chibi-dark.jpg`.

## Состояние и продолжение

База THE END: `5690208`. Файлы текущего этапа не закоммичены: `engine/assets/combat-wounds-v1/`, `scratch/combat-wounds-v1/`, этот документ; в Composer — `public/asset-packs/combat-wounds-v1/`, `scripts/build-combat-wounds.mjs`, правка `src/components/workbench/WorkbenchShell.tsx`. В обоих репозиториях есть чужие незакоммиченные файлы; их не менять и не включать в этот этап.

Следующий шаг при доступном окне редактора: нажать «Следы боя · 24», убедиться, что в библиотеке появились четыре SVG-рисунка и каждый открывается. Игровую интеграцию этого набора не меняли; код отображения ран уже был в `engine/src/TheEnd.EditorHost/NativeViewport.Marks.cs`. Активных задач после этапа нет. Для проверки импорта и упаковки достаточно medium; при неожиданном конфликте формата перейти к xhigh.
