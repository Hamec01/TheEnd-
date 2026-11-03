# EDITOR-03: prefab/instance и компонентный инспектор

Дата среза: 2026-10-22.

Статус: реализован в коде, ручная приёмка интерфейса пользователем ещё не выполнена.

## Действие автора

1. Выбрать object, NPC или spawn на общем canvas либо в дереве слоёв.
2. Создать из placement общий prefab, назначить существующий prefab или создать независимый вариант.
3. Выбрать область редактирования: общий prefab либо overrides только выбранного instance.
4. Настроить графику и клип Composer, collider, interaction area, поведение NPC/spawn, sound/VFX bindings и связи с definition, placement или destination.
5. Сохранить изменения. Asset Composer работает в отдельном связанном окне; кнопка «Редактировать исходник в Composer» переводит это окно к связанному source asset.

## Сохранённые данные

- `ProjectDocument.prefabs` хранит переиспользуемые определения с типом и компонентами.
- Placement хранит `prefabId` и независимые покомпонентные overrides; изменение общего prefab доходит до всех instance, а overridden компонент остаётся локальным.
- Graphics хранит asset, default clip и autoplay; physics — box/circle и solid; interaction — action/prompt/radius/target; behavior — режим, скорость и дальность; audio/VFX/links хранят стабильные ID.
- Удаление используемого prefab и ссылка на отсутствующий placement отклоняются. Несуществующий animation clip отклоняется до записи новой revision.
- Создание prefab вместе с назначением placement выполняется одной batch-командой и одним Undo.
- Каждый клик «Использовать в THE END» создаёт новый instance общего prefab. Совпадающие точки автоматически немного раздвигаются, а viewport фокусирует новый объект; это сохраняет реальный масштаб объекта даже на мире 6400×6400 м.

## Исполнение в C#

- `ProjectRepository` сохраняет и проверяет prefab, instance override, graphics asset, clip и placement links.
- `ProjectPresentation.ResolveComponents` объединяет template и whole-component overrides и передаёт итоговый `ResolvedPlacement` в C# draw list.
- MonoGame рисует collider и interaction radius выбранного объекта непосредственно на canvas.
- Для Composer atlas C# загружает сохранённый manifest, выбирает default clip и проигрывает frame rect/pivot с заданным FPS и loop. TypeScript не участвует в игровом кадре.
- Behavior, sound, VFX и definition/destination links уже доступны C# как resolved components; их игровые исполнители добавляются вместе с соответствующими definitions в `EDITOR-04…05`.

## Проверка

- Проверки создают prefab, назначают instance override, обновляют общий компонент и подтверждают, что override не потерян.
- Отдельно проверяется запрет удаления используемого prefab без изменения revision.
- Composer-проверка назначает `idle` через prefab и подтверждает передачу manifest, clip и autoplay в C# draw list; неизвестный clip отклоняется без изменения revision.
- Сборка C# проходит без предупреждений и ошибок; полный набор содержит 207 проверок, включая 116 сравнений пространственной логики TS/C#.
- TypeScript typecheck, целевой ESLint и production build выполняются перед передачей на ручную UI-приёмку.

## Ручная приёмка

Автору нужно выполнить сценарий из `engine/docs/WORLD_EDITOR_GUIDE.ru.md`: создать два instance одного prefab, изменить общий collider, задать одному instance override, выбрать Composer clip, сохранить, переоткрыть проект и проверить анимацию/контуры в native viewport.
