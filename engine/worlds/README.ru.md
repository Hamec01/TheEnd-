# Карта мира (копия рабочей карты)

`materik/` — карта «Материк — Последняя Эпоха 1452», ревизия 317, снимок от 2026-12-22.
Редактор работает не с этой копией, а с папкой `%LOCALAPPDATA%\TheEnd\projects`: новые правки карты сами сюда не попадают.

- `materik/projects/` — сама карта с историей и собранный пакет игры. Чтобы восстановить: закрыть редактор и скопировать содержимое в `%LOCALAPPDATA%\TheEnd\projects`.
- `materik/asset-packs/` — набор героев `chibi-rig-v1` и его картинки. Место в Asset Composer: `artifacts/asset-composer/public/asset-packs`.

Без библиотеки Asset Composer (репозиторий `Hamec01/asset-composer`) карта открывается и играется, но земля рисуется ровным цветом, без травы.
Путь к Composer задаёт переменная `THEEND_ASSET_COMPOSER_ROOT`.
