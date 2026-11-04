# P0-001 — карта модулей

Снято с `bfcd9f4` (`C:\theend`) и `9168f4b` (`E:\vectoreditor`), 2026-11-04. Команды и их результаты: [P0-001-TEST-RESULTS.md](P0-001-TEST-RESULTS.md). Риски R-xx: [P0-001-CODEBASE-AUDIT.ru.md](P0-001-CODEBASE-AUDIT.ru.md).

**Статусы:**
- `verified` — есть выполненный сценарий или проверка;
- `implemented-not-validated` — код есть, но нет запуска или ручной приёмки;
- `partial` — работает часть;
- `planned` — нет реализации;
- `legacy-only` — логика есть только в старом TS.

`verified` в этой таблице означает автоматическую проверку. Ручная приёмка UI и анимации остаётся открытой для всех строк.

## Проекты и зависимости

| Проект | Цель | Ссылается на | Строк C# | Роль |
| --- | --- | --- | --- | --- |
| `TheEnd.Contracts` | net10.0 | — | 1315 | Типы контрактов; `Generated/Foundation.g.cs` |
| `TheEnd.Runtime` | net10.0 | Contracts | 3901 | Репозиторий, сессии, три исполнителя правил, библиотека паков |
| `TheEnd.EditorBridge` | net10.0, Web SDK | Runtime | 314 | HTTP-эндпоинты и отдельный хост |
| `TheEnd.EditorHost` | net10.0-windows, WPF, AvalonDock, WebView2, MonoGame | EditorBridge | 3173 | Нативный редактор |
| `TheEnd.WorldLab` | net10.0-windows | Runtime | 470 | Старый стенд сцены |
| `TheEnd.Tools` | net10.0 | Runtime | 39 | Консольные команды |
| `TheEnd.Checks` | net10.0 | Runtime | 1206 | Проверки |

Граф ациклический. В файлах проектов и в поиске по исходникам `Runtime` и `Contracts` нет ссылок на WPF и MonoGame: совпадения дали только `.pdb` и бинарные файлы в `bin/obj`. Это соответствует требованию о независимом от платформы ядре. Запуск под другой ОС не проверялся.

## Подсистемы

| Подсистема | Источник истины | Потребители | Формат | Тесты | Проблемы | Статус |
| --- | --- | --- | --- | --- | --- | --- |
| Контракты | `engine/schemas/v1/foundation.schema.json` → `generate-foundation-contracts.py` | C#, TS | JSON Schema, генерация | `--check` в `check.ps1` | `schemaVersion` закреплён на 1 при росте схемы (R-06) | `verified` |
| Авторский проект | `ProjectRepository`, `project.json` (`formatVersion` 2) + `history/` | EditorSession, FoundationEndpoints, PackageSessions | JSON + снимки по SHA-256 | FoundationChecks | Открытие может перезаписать файл (R-08); лишние снимки истории (R-09) | `verified` |
| Команды редактора | `ProjectRepository.Apply` (`editor.batch/undo/redo`) | Панели WPF, веб-панель, скрипты через HTTP | `EditorCommand`, квитанции | FoundationChecks, SceneAuthoringChecks, срез | Undo хранит полные снимки (до 20); загрузка ассетов вне ревизии (R-10) | `verified` |
| Публикация | `PackageSessions.Publish`, `packages/`, `packages/blobs` | Play, сохранения | Неизменяемый пакет с хешем | GameplayChecks, срез | Часть визуала берётся мимо пакета (R-04) | `partial` |
| Правила Play | **`GameWorld`** (`Runtime/Gameplay`) | PackageSessions, NativeViewport, HUD | `GameSave.World` | Gameplay, Skill, ZoneQuest Checks; бот | Один из трёх исполнителей (R-02) | `verified` автоматически |
| Движение по сцене | `WorldRuntime` / `WorldRules` | WorldLab, NavigationChecks, WorldLoadChecks | `WorldScene` (`*.world.json`) | NavigationChecks | Выносливость и поверхности отсутствуют в `GameWorld` | `partial` (стенд) |
| Деревня | `VillageSession` (partial: `VillageGameplay`, `VillageOrders`, `VillageGameplaySave`) | `EditorBridge/VillageEndpoints.cs` | Village-проект и сохранения | Village, Inventory, Order, NpcVisual, SceneAuthoring Checks | Свои бой, квесты и магазин; в EditorHost не подключена | `partial` (стенд) |
| Пространство и чанки | `Contracts/WorldPartition.cs`, `WorldSpatialIndex`, `SimulationScheduler` | Только `WorldLoadProbe`, Tools, WorldLoadChecks | В памяти | WorldLoadChecks, benchmark | **Не подключено к `GameWorld`** (R-03) | `partial` (прототип) |
| Чанки проекта | `ProjectDocument.chunks` | Repository | Схема допускает ровно 1 space и 1 chunk | — | Нет потоковой подгрузки и интерьеров | `planned` |
| Живая симуляция | Backend `worldsim/*`, `WorldSimulationAdmin.tsx`; данные `content.worldSim` | Старая игра | JSON контента | Часть тестов бэкенда | В C# нет | `legacy-only` |
| Бой и умения | `GameWorld.cs` (`ResolveHits:266`, формула `:288`) | Play | `SkillDefinition`, `CharacterDefinition` | SkillChecks, GameplayChecks, бот | Нет статусов и ресурсов; старые школы и руны только в TS | `partial` |
| Квесты | `GameWorld.Quests.cs`, определения в `ProjectDocument.quests` | Панель «Квесты», HUD | Контракт `QuestDefinition`, `QuestStep` | ZoneQuestChecks, бот | Панель не принята руками; 12 старых квестов не перенесены | `implemented-not-validated` (UI) |
| Зоны | `GameWorld.Zones.cs`, `ProjectDocument.zones` | Панель и режим Z, Play | `ZoneDefinition` | ZoneQuestChecks | RNG невоспроизводим (R-05); музыка, королевство, город, фракция только хранятся (R-07) | `implemented-not-validated` (UI) |
| Сохранения | `PackageSessions.Save/Restore`, `GameWorld.Restore` | HTTP; веб-панель | `GameSave` (JSON) | GameplayChecks, срез | Жёстко привязано к хешу пакета, миграции нет, 1 файл на сессию (R-06); нет кнопок в нативном редакторе | `partial` |
| Такт игры | `FoundationEndpoints.cs:102` (`PeriodicTimer` 30 Гц) | Все сессии | — | Срез: 30.2–30.4 Гц | Нет догоняющего накопителя (R-05) | `partial` |
| Законы мира | `Runtime/Library/WorldLaw.cs`, `WORLD_LAWS.ru.md` | Библиотека, Play, команда приведения | Константы | LibraryChecks | Предложенная команда приведения к законам не применялась к настоящим мирам (только dry-run) | `verified` (константы) |
| Библиотека Composer | `ComposerPackLibrary` читает `public/asset-packs/*/manifest.json` | Панель «Библиотека», кисть, `/api/library` | Манифесты, атласы | LibraryChecks, срез | 3 из 11 паков молча не индексируются (R-11) | `verified` (8 паков) |
| Импорт ZIP Composer | `ProjectRepository.ImportComposerPackage` | Веб-панель | ZIP + `.atlas.json` | FoundationChecks | Весь путь от браузера не запускался | `implemented-not-validated` |
| Рендер | `NativeViewport*` (MonoGame) | Редактор, Play | Draw list, текстуры | Срез (метрики, снимки) | В коде Play есть привязка клипов к именам; приёмка глазами открыта | `verified` (малый мир) |
| Вид чиби | `NativeViewport.Play.cs:105,155-157` — только зеркало по `FacingX` | Play | Клипы `chibi-tokens-v1` (`side_view`, `east`) | — | Зеркало верно по решению автора, FRONT не нужен; у нуля теряется сторона, клипы без лица (R-12) | `partial` |
| Экипировка на чиби | `ChibiEquipmentRules`, Composer | Village, EquipmentChecks | — | EquipmentChecks | В Play foundation не показывается | `partial` |
| Предметы, инвентарь | `GameWorld` (сумка, weapon/armor), старые `items.ts`, `inventory.ts` | Play | `ItemDefinition` | GameplayChecks | Нет экземпляров, составов, сетов; 257 предметов и 155 материалов не перенесены | `partial` |
| NPC и диалоги | Старые `NpcsPage`, `DialoguesPage`; в C# — только реплики квестов | Старая игра | Контент: 38 NPC, 28 диалогов | Старые тесты | Нет графа диалогов и распорядка | `legacy-only` |
| Торговля, крафт, лут | Старые `shop.ts`, рецепты; Village-магазин как стенд | Старая игра | 8 торговцев, 41 рецепт | Тесты домена и бэкенда | В foundation нет | `legacy-only` |
| Профессии, древа | `admin/professions/*`, `professionSkills` (107) | Старая игра | Контент | Старые тесты | В C# нет. **Удалять нельзя** | `legacy-only` |
| Мини-игры | `mini-games/` (Carpenter-Mini-Game, Gemstone-Miner, Profession-Game-Maker, Woodcutter-Mini, kuznec, mini-game), `features/blacksmith`, `professions/carpenter` | Старая игра | Свои проекты | Частично | В C# нет. **Удалять нельзя** | `legacy-only` |
| Звук | Старые `SoundsPage`; 32 звука в контенте; в движке только ID в зонах | — | ID | — | Нет звуковой системы | `planned` |
| VFX | Пак `combat-vfx-v1` (`art-candidate`, не закоммичен), `make_vfx_pack.py` | Play | Атласы | Срез | Читается мимо пакета (R-04); пак вне git (R-01) | `partial` |
| Нативный редактор | `EditorShell`, `EditorSession`, `EditorPanels`, `EditorContentPanels` | Автор | Раскладка в `%LOCALAPPDATA%` | Сборка, срез через API | Полная ручная приёмка не закрыта | `implemented-not-validated` |
| Временная веб-панель | `apps/frontend/src/admin/pages/ProjectPage.tsx`, `GameContentPanel`, `PlayPanel` | Редактор через WebView2 | React → HTTP | Тесты и типы фронтенда | Без `dist` редактор не стартует (R-13) | `partial` |
| Старая админка | 41 файл в `apps/frontend/src/admin/pages` | Источник логики | TS/React | 171 + 125 + 89 тестов | Источник и оракул, не исполнитель | `legacy-only` |
| Старый контент | `apps/backend/data/theend_content.local.json` (3.4 МБ, не закоммичены правки) | Backend, скрипты аудита | JSON schema 2 | `content:validate` | Импорта в проект нет (R-01) | `legacy-only` |
| Asset Composer | `E:\vectoreditor\artifacts\asset-composer` | Паки | TS/React | 458 прошли, 5 упали | Один стабильный сбой; 370 незакоммиченных записей | `partial` |
| Отдельная игра | — | — | — | — | Запуск только через редактор | `planned` |
| Единая проверка и CI | `engine/check.ps1`, `content-validation.yml` | — | — | Выполнено | `check.ps1` не вызывает TS и Composer, CI не собирает движок (R-14) | `partial` |

## Соответствие концептов мастер-плана (4.2) текущим типам

| Концепт | Сейчас | Примечание |
| --- | --- | --- |
| `EntityDefinition`, `PrefabDefinition` | `CharacterDefinition`, `ItemDefinition`, prefab + components | Единого типа нет |
| `WorldPlacement` | `Placement` в `ProjectDocument` | Есть |
| `EntityRuntimeState` | `GameWorld.Actor` → `GameSave.World.Actors` | Есть только для акторов |
| `WorldSpaceId`, `ChunkId` | `spaces[0]`, `chunks[0]` | Заглушка из одного элемента |
| `GameCommand` | `PlayerInput` | Команды только игрока |
| `GameEvent` | Текстовый журнал `Event(kind, text)` и внутренние триггеры квестов | Типизированной шины нет |
| `SaveGame` | `GameSave` | Есть |
| `FacingPolicy` | Composer `domain/types.ts:26` (`profile_mirror`, `directional_4/5/8`) `profile_mirror` совпадает с решением автора; в движке этого типа нет |
| `AnimationClipRef` | Строковые ID `chibi_<clip>` | Правило зашито во вьюпорте |
| `ImportReceipt` | `ComposerImports` в проекте | Есть для ZIP, нет для кадров библиотеки |
| `ContentPackageManifest` | `ContentPackage` | Есть |
| `MigrationReport` | Dry-run `WorldLawCommand`, скрипты `plan-open-world-migration.py`, `inventory-protected-content.py` | Единого формата нет |
