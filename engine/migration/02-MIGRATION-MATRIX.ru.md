# 02. Инвентаризация и матрица переноса

Дата чтения: 21.10.2026. Корень путей, если не указан другой: `C:/theend`. Эта матрица связывает новый план с настоящим проектом. Основание: чтение маршрутов админки, моделей, ключевых runtime/хранилищ, имеющегося C# и [предыдущего подробного аудита](../LEGACY_EDITOR_AUDIT.ru.md). Это не повторное полное UI-тестирование каждого старого сценария.

## Исполнение 22.10.2026

SYS-01/02/35 — `in-progress`: реализованы ProjectPage → ProjectRepository.Apply/Create/Open/Save, PackageSessions.Publish/Play/Save/Restore и generated foundation DTO. Проверки/semantic boundaries: [MIG-003…006](audit/MIG-003-006.ru.md), [ADR-001](ADR-001-foundation.ru.md). Общая замена legacy UI/storage не выполнена. SYS-29/30/33 — `in-progress` только в части архива и graph/source inventory: [MIG-002](audit/MIG-002.ru.md); правила мини-игр/деревьев не объявляются перенесёнными. Остальные SYS-ID остаются `not-started` в новом протоколе приёмки; существующие заготовки не получают verified автоматически.

## 1. Что существует сейчас

### 1.1 Подсчитанный локальный каталог

Источник: `apps/backend/data/theend_content.local.json`, envelope `content`. API/БД и localStorage перед миграцией сверить отдельно.

| Коллекции | Записей |
| --- | --- |
| items / materials / craftingRecipes | 257 / 155 / 41 |
| npcs / dialogues / quests | 38 / 28 / 12 |
| merchants / lootTables / itemSets | 8 / 0 / 1 |
| skills / visualFx / battleMaps | 17 / 3 / 5 |
| cities / locations | 7 / 4 |
| worldMap.zones / regions / questMarkers | 17 / 3 / 2 |
| Отдельные questMarkers / questItems / questInteractions | 5 / 4 / 1 |
| diplomaticActors / globalRelations | 5 / 8 |
| professionSkills / carpenterItemTemplates / professionWorkshops | 107 / 74 / 4 |
| trees / biomes | 12 / 6 |
| images / imageSheets / sounds | 579 / 10 / 32 |
| recipeVisualProfiles / runeComplexes | 9 / 0 |
| blacksmithForgeTiers / Modules / Tools / QualityTiers | 2 / 2 / 3 / 4 |
| blacksmithVisualPresets / Balance / ItemTemplates / ItemWorkActions | 1 / 1 / 0 / 0 |
| spriteBodyTemplates / spriteAnimationSets / equipmentVisualBindings / spriteProfiles | 7 / 6 / 9 / 3 |
| spriteVectorDocuments / spriteVisualAssets / skillAnimationBindings / runtimeAssemblyRules | 0 / 0 / 0 / 0 |

Нулевая коллекция не означает отсутствия механизма. Например, loot editor, item-work и runtime assembly имеют собственные контракты. Обратно: много записей не доказывает работоспособную механику. 38 NPC включают добавленные визуальные заготовки деревни; это не 38 перенесённых C# персонажей.

### 1.2 Карта источников

| Источник | Что хранит | Действие R00 |
| --- | --- | --- |
| Nest content API, локальный JSON, возможный Prisma ContentStore | Авторские definitions, разный режим загрузки/сохранения | Зафиксировать активный storage mode, экспорт, checksum и расхождения; выбрать источник на коллекцию |
| `apps/backend/prisma/schema.prisma` и runtime local files | Accounts, characters, equipment, item instances, старые игровые сессии | Отдельный архив прохождений, без смешивания с контентом и без копирования секретов в документацию |
| `services/miningRepository.ts` | `theend.mining.mines`, depths, blockTables, hazards, hazardTables, lootTables, tools | Экспорт из используемого browser origin с provenance, проверка пустого/непрочитанного storage |
| `professionBranchRepository.ts` | `theend.professionBranches.v1`, seed/merge defaults | Архив веток; исключить повторное засевание старого после нового reset |
| `playerItemInstances.ts`, character scoped storage | Экземпляры/снимки вещей, состояние конкретного персонажа | Отдельные save migration inputs; никакого добавления instances в ItemDefinitions |
| `questRuntime.ts`, `dialogueRuntime.ts`, progress stores | Флаги, прогресс, завершённые диалоги, числовые поля localStorage | Отделить runtime values от правил; новый runtime исполняет в C# |
| `worldmap/*`, settings/discovery | Карта, редакторные настройки, exploration, старый locationView | Разнести project/preferences/save; сохранить подложку и геометрию |
| `Resurse/assets`, `apps/frontend/public/assets`, uploads | Реальные файлы по ссылкам из JSON | Asset inventory + refs + hashes; shared refs не удалять по имени папки |
| `Lore/*` и корневые документы проекта | Лор, школы, металлы/деревья, история/места, прежние ТЗ | Read-only справочник дизайна; источники лора привязать к новым definitions |
| `E:/vectoreditor/artifacts/asset-composer` | Авторские модули чиби, окружение, export evaluator | Подключить пакетный обмен; исходный инструмент сохранить |
| `E:/Planetki` | Визуальный ориентир и некоторые ассеты/экспорты | Не источник игровой логики THE END; копировать только проверенные ресурсы с provenance |

Старые источники могут содержать одинаковую сущность с разными полями. Отчёт должен показывать конфликт по ID и источнику; «последний файл победил» без объяснения не принимается.

## 2. Матрица подсистем

Обозначения: **P** — сохранить смысл и перенести поведение; **R** — переделать по новому дизайну; **U** — сохранить UI, заменить владельца правил/состояния; **A** — архивировать старое наполнение/адаптер. Во всех строках новые definitions создаются через UI, а не кодовый seed, кроме тестовых fixtures.

| ID | Подсистема / исходники | Решение и целевой модуль | Приёмка / этап |
| --- | --- | --- | --- |
| SYS-01 | Admin routing/layout: `apps/frontend/src/admin/AdminApp.tsx`, `AdminLayout.tsx`; contentApi/models | U. Сохранить навигацию и формы; C# project/editor services, typed client и capability registry | Пустой и заполненный проект, ошибка связи не уничтожает данные; R01/R12 |
| SYS-02 | Backup/import: `admin/pages/BackupPage.tsx`, backend `content/*` | P/U. Полный manifest, dry-run, merge, replace, conflict/ref report, атомарная публикация | Round trip всех коллекций/ресурсов, включая mining/local storage; R00/R01/R12 |
| SYS-03 | Zone Editor: `WorldMapScreen.tsx`, `WorldMapCanvas.tsx`, `ZoneEditorPanel.tsx`, `zoneGeometry.ts`, `zoneEditorStorage.ts` | U/R. Единый authoring canvas, свободные placements + logical zones; reference PNG сохранить. **P2 (05.11.2026):** перенесены все типы зон и слои проходимости (`walkable`, `road`, `sand`, `swamp`, `slow`, `water`, `blocked`), приоритет перекрытия, `speedMultiplier`, панель `ZonesPanel` | Создать карту/объект/зону, Undo/Redo, перезапуск, Play; `NAV-01`; R03/P2 |
| SYS-04 | Проходимость: `worldmap/regionPaintSystem.ts`, backend `worldsim/world-region-path.adapter.ts` | P/R. Legacy traversal profiles, новые static colliders и nav costs в World/Navigation | Смешанные разрешения/границы, отдельные player/NPC semantics; R04/R09 |
| SYS-05 | Движение/взаимодействия: `movementSystem.ts`, `useWorldRuntimeController.ts`, `worldInteractionCommands.ts`, `zoneSystem.ts` | R. Приказы MoveTo/Interact/AttackTarget, approach/stand anchors; C# actor state | Мышь, обход, недостижимая точка, interaction после перемещения NPC; R04/R06 |
| SYS-06 | Миникарта/discovery: `worldMapExploration.ts`, `zoneVisibility.ts`, map UI | P/U. Projection текущего мира + save discovery, marker conditions. **P2 (05.11.2026):** `QuestMapMarker` (`exact_marker`, `approximate_area`, `text_only`, `hidden`), фильтр игрока, отрисовка на карте и миникарте в `NativeViewport.Play.cs` | Маркер следует объекту, hidden/discovered сохраняется; `NAV-02`; R03/R09/P2 |
| SYS-07 | Города: `CitiesPage.tsx`, `types/city.ts`, `cityRepository.ts` | P/R. Settlement data/ownership/population и physical areas, без перехода во внешний city screen | Вход в город не грузит сцену, территория влияет на сервисы; R09/R11 |
| SYS-08 | Локации: `LocationsPage.tsx`, `types/location.ts`, `zoneLocationLinking.ts` | P/R. Location/area/state + portals/interior instances; requirements через общий Condition runtime | Два дома с независимыми состояниями, возврат после save; R09 |
| SYS-09 | Asset Composer: `AssetEditorPage.tsx`, внешние `chibiTokenPack`, `exportFrames` | U. Composer package adapter, library registration/reimport, stable IDs | Новый персонаж/атлас в игре после импорта без ручной правки URLs; R03 |
| SYS-10 | Images/sheets: `ImagesPage.tsx`, `imageService.ts`, `gameImageRefs.ts` | P/U. Source art + import settings + atlas/manifest, alpha/grid/manual preview | Полное тело, padding/pivot, reimport не теряет связи; R03/R12 |
| SYS-11 | Sprite Studio contracts: `packages/rpg-domain/src/sprite-studio.ts`, старые страницы/данные | A/R. Сохранить полезные схемы bindings/animation, UI заменить Composer; не плодить второй редактор | Legacy adapter/report неподдержанного, одинаковый preview/runtime; R03 |
| SYS-12 | Character/stats: `stats.ts`, `derived-stats.ts`, `races.ts`, `progression.ts`, `character-rules.ts`; backend `characters/*` | P/R. Runtime/Rpg stats/progression; валидировать различие старых stat names | Распределение очков, уровень, derived stats, ограничения и save; R05/R10 |
| SYS-13 | Items/materials: `ItemsPage.tsx`, `MaterialsPage.tsx`, `content.types.ts`, `rpg-domain/items.ts` | U/R. Новые составные материалы/ItemDefinition/ItemInstance, formulas и provenance | Состав виден в UI и влияет на свойства по роли; R05 |
| SYS-14 | Инвентарь/instances: `inventory.ts`, `playerItemInstances.ts`, `InventoryPanel.tsx`, `playerInventory` | P/U/R. C# transactional inventory, bag/manual equip, сравнение runtime | Buy/craft→bag→compare→equip, full bag/retry/save; R05 |
| SYS-15 | Equipment/sets: `equipment.ts`, `ItemSetsPage.tsx`, C# `Equipment.cs`/`ChibiEquipmentRules.cs` | R. Чиби slots, 3–6 pieces, requirements/2H policy, modifiers | Нет старых запрещённых слотов, duplicate piece не увеличивает set; R05/R10 |
| SYS-16 | Рецепты: `CraftingRecipesPage.tsx`, crafting types/visual profiles | P/R/U. Recipes, inputs/outputs/chance/failure/tools/stations/requirements → production service | Комиссия и self-work, материал не тратится дважды; R05/R08/R11 |
| SYS-17 | Кузнечная мини-игра: `features/blacksmith/*`, `admin/blacksmith/*`, `rpg-domain/blacksmith-session.ts`, backend `blacksmith/*` | P/U, баланс R позднее. Сохранить стадии и редакторы, C# work session, проверенные command inputs | Тот же trace действий/quality/defects, save на этапе heat, новые материалы; R05/R08 |
| SYS-18 | Магазины: `MerchantsPage.tsx`, `rpg-domain/shop.ts`, `merchants.ts` | P/U. Quote/transaction/stock/restock, роли NPC, material trade | Сток/деньги/инвентарь атомарны, повтор не покупает дважды; R05 |
| SYS-19 | Loot tables: `LootTablesPage.tsx`, контракты loot | P/U. RNG tables, weights/counts/conditions, single loot entitlement | Воспроизводимость seed, смерть даёт награду один раз; R07/R10 |
| SYS-20 | NPC: `NpcsPage.tsx`, `types/npc.ts`, npcRepository/Validator/MapRuntime/CombatAdapter | U/R. Definitions/placements/states, reusable capabilities и behavior templates. **P3 (05.11.2026):** `GameWorld.Social.cs`, `CharactersPanel`, `SettlementsAndSpawnsPanel`, `LegacyNpcDialogueImporter` — архетипы, характер, потребности, расписания, вакансии поселений (добровольные и принудительные), направленные отношения, 3-слойная память/убеждения/слухи/улики, политики смертности (`permanent_death` для жителей, `spawn_replacement` с новым `npcId`, `SpawnSourceDefinition` для врагов и логов), эшелоны симуляции (`active`/`nearby`/`distant`/`paused` на 1000+ NPC) | Новому NPC можно назначить магазин/работу/квест без special kind; `CHAR-01`, `SCHED-01..02`, `SIM-01..05`, `REL-01..02`, `MEM-01..05`, `LIFE-01..06`, `SPAWN-01..02`, `SCALE-01..02`; R06/R09/P3 |
| SYS-21 | Диалоги: `DialoguesPage.tsx`, `types/dialogue.ts`, dialogueRunner/Runtime/Validator/ProgressStore | P/U/R. Graph + общий conditions/actions runtime; browser state убрать. **P3 (05.11.2026):** `DialogueDefinition`/`DialogueNode`/`DialogueChoice`, контекстные шаблоны со строгой изоляцией знаний говорящего и `FallbackText`, валидатор `GameplayRules` (циклы, недостижимые узлы, токены), нативная панель `DialoguesPanel` и окно диалога в `PlayPanel` | Ветвление, disabled reason, atomic effects, save, trace; `DLG-01..06`, `MIG-01`, `SAVE-01`; R06/R10/P3 |
| SYS-22 | Квесты: `QuestsPage.tsx`, `types/quest.ts`, questRuntime/Validator/Repository | P/U/R. Graph/step/objective runs, событие/транзакция/награда; не терять шаги. **P2 (05.11.2026):** `GameWorld.Quests.cs`, `GameplayRules.cs`, `QuestsPanel` — ветвления `Transitions`, финалы `Outcomes`, политики зависимостей `Dependencies`, режимы старта, дедлайны, `WorldFacts`/`HeroKnowledge`, `DynamicQuestTemplates`, неразрушающий адаптер `LegacyQuestZoneImporter` | Последовательные и параллельные цели, ветвления, провал/повтор, один reward; `STORY-01..09`, `QUEST-01..04`, `DYN-01..04`, `KNOW-01..03`, `TIME-01..05`; R06/R10/P2 |
| SYS-23 | Quest items/interactions/markers: отдельные страницы, questInteractionRuntime/questMapRepository/questDialogueHooks | P/U/R. Общий ItemInstance restrictions, reusable interactions, marker overlay. **P2 (05.11.2026):** защита квестовых предметов (`CanDrop`/`CanSell`/`CanTrade`/`RemoveOnQuestComplete`), `QuestInteractionDefinition` с выбором вариантов и `ConsumeOnUse`, `QuestMapMarker` | Inspect well, consume quest item, conditions, persistence; `QUEST-01..04`, `NAV-02`; R06/R08/P2 |
| SYS-24 | Бой: `combat*.ts`, `damage*.ts`, `arena-battle.ts`, backend `combat`, `arena`, `pvp` | R. Real-time actions/hit geometry; формулы как проверяемые исходники, turn loop не переносить буквально | Меч/снаряд, промах/стена/контроль/death, награды; R04 spike/R07 |
| SYS-25 | Skills/magic: `admin/skills/*`, `skills/skill.*`, `skills.ts`, `runes.ts`, `combat-status-*` | R/U. Skill/effect/status runtime; школы/условия из лора и матрицы | Автор создаёт новый поддержанный навык, preview реальной геометрии; R07/R10 |
| SYS-26 | Battle maps/encounters: `BattleMapsPage.tsx`, `BattleMapEditor.tsx`, `battle-map.ts`, objective emitters | R/U. Наружная encounter area или интерьер; spawns/traps/objectives полезны | Арена находится в мире, профили сложности и count в данных; R07/R08 |
| SYS-27 | World simulation: backend `worldsim/*`, `WorldSimulationAdmin.tsx`, `useWorldSimulation.ts` | P/R/U. Сохранять archetypes/routes/spawn rules, физические NPC и LOD AI | 1000+persistent, 250active, изменение tiers без clones/teleports; R09 |
| SYS-28 | Diplomacy/civic: `DiplomacyPage.tsx`, `rpg-domain/diplomacy.ts`, `playerCivicRuntime.ts` | P/R/U. Directed relations, kingdom/faction/reputation/law, UI условий | Враг/союзник/доступ/реплики согласованы, save; R06 basis/R11 |
| SYS-29 | Mining: `admin/mining/*`, `types/mining.ts`, miningRepository/Runtime/CareerStats; `mini-games/Gemstone-Miner` | P/U/R. Export old data, C# resources/hazards/session; UI adapter | Глубина/инструмент/запас/опасность/награда/save, не бесконечная кнопка ore++; R08 basic/R11 full |
| SYS-30 | Все профессии и древа: `admin/professions/*`, professionBranchRepository/professionSkillsService/professionSkillTreeUtils, `features/professions/SkillTree*`, `rpg-domain/professions.ts` | P/U. **Обязательно сохранить все деревья**, nodes/edges/ranks/requirements/exclusivity/effects/layout и прогресс | Все деревья сопоставлены по ID, правила изучения/эффекты проходят паритет; R01 foundation/R05 кузнец/R11 все |
| SYS-31 | Деревья/биомы: `LivingWorldPage.tsx`, `TreeWoodProfileEditor.tsx`, tree/biome models | P/U/R. Resource definitions/instances, material inheritance, respawn/regrowth, pools | Дерево срублено→ресурс→состав древесины→не возродилось при reload; R09/R11 |
| SYS-32 | Плотник/мастерские/транспорт: Carpentry* tabs, workshop contracts, carpenter templates | P/U/R. Component crafting, аренда/доступ, inputs/traits, persistent work | Компонент в кузнечном изделии сохраняет происхождение; R11 |
| SYS-33 | Все мини-игры: весь `mini-games/`, встроенные `professions/carpenter`, `features/blacksmith`, mining | **P/U, обязательный перенос функционала всех игр.** Учесть standalone и embedded варианты, правила перенести в C#, UI сохранить | Start/input/result/cancel/resume, поведение/quality/rewards/skills parity, [реестр](06-MINIGAMES-AND-TREES.ru.md); R05/R11 |
| SYS-34 | VFX/audio: `VisualFxPage.tsx`, visual-fx, `SoundsPage.tsx`, SoundSlotsPanel, `worldAudioSettings.ts` | P/U/R. Registry и adapters presentation, bindings к подтверждённым событиям | Attach/lifetime/distance/cap, replay не дублирует звук; R07/R12 |
| SYS-35 | Сохранения/профиль/настройки: frontend character storage, backend local runtime/Prisma | R/P для экспортируемых данных. Save отдельно от authoring, миграции/архив | Save во время боя/работы/перехода, restart, package mismatch; R01 basis/R12 |
| SYS-36 | Auth/аккаунты/PvP | A для локальной первой версии. Админка без прежнего входа; не уничтожать старые аккаунты как часть reset NPC | Локальный запуск без логина. При новом сетевом ТЗ отдельная граница доступа; R12 |

### 2.1 Обязательный список квестовых возможностей

Из `types/quest.ts`: talk_to_npc, enter_zone, reach_marker, kill_enemy, collect_item, deliver_item, use_item, pay_gold, receive_gold, choose_dialogue, craft_item, learn_profession, gain_reputation, wait_time, read_book, inspect_object, survive_battle, escort_npc, battle_objective.

R06 поддерживает минимальный объявленный набор для деревни. R10 классифицирует и реализует оставшиеся необходимые типы по одному: schema + UI + executor + test. Нельзя назвать «квесты перенесены» при работающих только collect_item/craft_item/survive_battle.

Награды из старого контракта: gold, experience, item, quest_item, reputation, title, profession, skill, recipe, unlock_dialogue/location/shop, faction_access, lore_entry. Условия включают расу, класс, профессию, королевство, происхождение, репутацию, жизнь NPC, время, географию, stats/flags/инвентарь. Их наличие в JSON без исполнителя не считается переносом.

## 3. Что использовать из нового C#, а что переработать

| Найдено | Ценность | Ограничение / следующий шаг |
| --- | --- | --- |
| `WorldSpatialIndex`, `SimulationScheduler`, `WorldLoadProbe` | Sparse spatial queries, tiers, синтетическая нагрузка | Не подключены как доказанный полный world/AI/combat pipeline; замеры заново R09 |
| `LegacyMapImport`, `SceneFiles`, `WorldNavigation`, geometry tests | Сохранение исходной карты, правила и проверки | Архив зоны ≠ исполнение квестовых/локационных правил; использовать в R00–R04 |
| `WorldAssets`, sprite importer/bridge | Каталог, рамки, pivot, tooling | Нет полного asset lifecycle/reimport/анимационной приёмки; R03 |
| `Equipment.cs`, `ChibiEquipmentRules` | Направление новых слотов/комплектов | Ring1–3 не является подтверждением числа колец; полная статистика и instances впереди |
| `VillageProjects`, `VillageMap`, `gameCamera.ts` | Свободный ограниченный стенд, transforms, близкая камера | Размер 24–96/целый snapshot и DOM не архитектура большого мира; сохранить удобные UI операции |
| `VillageSession`, Orders/Skills/InventoryRules | Рабочие эксперименты команд/ударов/вещей | Хардкоды и special kinds не масштабировать в основной runtime; разложить на общие сервисы |
| `VillageContent`, Gameplay/Save/Rules | Незавершённая новая цепочка контента | Не полный RPG-контракт; узкие типы, worldRules конкретной деревни, много невалидированных краевых случаев |
| `worldContent.ts` | Попытка чтения админских записей в стенд | Flatten шагов, вычисление урона в TS, фильтр `new-world-v1` — временные обходы; compiler должен стать C# и сообщать неподдержанное |
| EditorBridge `/api/editor/village/*` | Локальная доставка команд/пробный preview | Глобальный lock/полный JSON/тик от запросов, нет production streaming/deltas/revisions/idempotence |
| `WorldLab` WPF | Диагностическая оболочка | Не продолжать отдельный конкурирующий редактор |
| `rebuild-village-content.py` и output/content-rebuild | Архив и черновик нового лорного набора | Не запускать reset автоматически; references cleanup слишком узок для всей RPG; migration report обязателен |

## 4. Стратегия удаления и сохранения

Пользователь разрешил пересоздать NPC, картинки, материалы, оружие и магию. Последняя задача — только ТЗ, поэтому **сейчас ничего не удаляется**. При реализации не тратить месяцы на перенос каждого старого предмета ради сохранения количества; переносить системы и нужные данные.

### Сохранить обязательно

- Оригинал карты мира, геометрию зон/регионов/маркеров и mapping к городам/локациям; snapshots до любого преобразования.
- Лор, история/королевства/места, UI и редакторские механизмы, поддержанные игровые идеи.
- Asset Composer и исходные используемые пакеты чиби/terrain/окружения; permission очистить картинки не означает вычищать внешний инструмент.
- Кузнечную мини-игру, UI/исходники и framework/balance/config, включая нужную графику/звук мини-игры. Legacy item/material bindings архивировать и перепривязать.
- **Все остальные мини-игры и все древа навыков**: их исходники, нужную графику/звук, настройки/узлы/связи/условия/эффекты и существующий progression. Их нельзя удалить под видом очистки старой магии, картинок или предметов.
- Исходные saves/аккаунты отдельным архивом, если миграция не поддержана. Новое прохождение может начинаться с нуля; не выдавать это за перенос старых saves.

### Пересоздать в новом authoring project

Новый небольшой каталог материалов/предметов/рецептов, NPC/диалогов/квестов и тестовых action definitions для проверочного сценария. **Существующие деревья и их узлы сохраняем**, боевые skills заменяем через explicit mapping, не `skills=[]`. Имена и значения из незавершённого `nw_*` набора — предложения, не канон, утверждённый пользователем. Числовые множители зептирита и фиксированные цены не следуют из лора автоматически.

### Удалять по графу зависимостей

Порядок: export+hash → restore rehearsal → whitelist protected refs → usage graph → dry-run конкретного списка → archive старого каталога → отдельный новый project → проверка отсутствия dangling refs → физическая чистка только подтверждённых неиспользуемых файлов. Карта может ссылаться на изображение из общей коллекции images, поэтому `images=[]` без manifest недопустимо. Не удалять shared image только потому, что одного NPC больше нет.

Автоматические defaults/seed/legacy migrations не должны вернуть старый каталог при следующем запуске. R00 фиксирует такие пути. Новое clean project не должно зависеть от присутствия старой базы.

## 5. Поля, требующие семантического решения

| Старое | Новое правило |
| --- | --- |
| `gloves`, `boots`, `legs`, `belt`, `outerwear` | Слоты не переносятся автоматически. Архив/explicit replacement; решение по belt/outerwear отдельно, не создавать скрытые новые слоты |
| `leftHand/rightHand` | Назначение Weapon/Shield определяется типом и хватом, не анатомией и не строкой «левая» |
| `ring` | Тип украшения; конкретный slot ID назначает equipment operation |
| `durationTurns`, `on_turn_start/end` | Duration/periodic/action events по новой механике; отсутствие честного mapping — diagnostic |
| city/location modal IDs | Space/physical area/interaction panel, не автоматическая смена наружной сцены |
| quest step list | State machine шагов/веток; flat objectives недопустимы как общий перенос |
| `materialId` и generic `data` | Типизированный состав/роль/формула; неизвестное data сохраняется в архиве, а не объявляется выполненным |
| `endurance/constitution`, `speed/perception` в разных слоях | Сверить реальный смысл и единицы; не механическое переименование статов |
| `damageMin/max`, armorValue | Новая pipeline damage/mitigation; benchmark balance отдельно от fidelity импортера |

## 6. Как поддерживать матрицу

Агент на каждом этапе добавляет для затронутых SYS-ID: точный source symbol, target symbol, status, semantic changes, executable test IDs, UI evidence, deferred fields и причину. Статусы: `not-started`, `in-progress`, `verified`, `blocked-by-decision`, `retired-by-design`. Ни одна текущая строка этого пакета автоматически не имеет `verified`.

Все 36 строк обязательны для проверки полноты. Официально исключённая из первой версии возможность остаётся в матрице с решением, а не исчезает из отчёта. Для завершения всей миграции нет необъяснённых `not-started`/потерянных полей; для первого milestone допустим явный ограниченный набор.
