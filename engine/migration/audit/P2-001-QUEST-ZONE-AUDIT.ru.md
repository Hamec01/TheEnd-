# P2-001: Аудит подсистем квестов, зон, взаимодействий, последствий, знаний и сроков (F2.1)

Дата: 2026-11-05  
Ветка: рабочая ветка `engine/editor` (после завершения этапов F0 и F1 / P1-010)  
Базовая проверка перед изменениями: `engine/check.ps1` — **0 предупреждений, 0 ошибок, 662 проверки пройдено** (включая 116 пространственных сверук TS/C#).

---

## 1. Сверка состояния ветки со снимком из ТЗ P2 и решениями владельца (Р13, Р16)

1. **Детерминированный ГСЧ в `GameWorld.Zones.cs`:**
   - В ТЗ P2 (раздел 2.2, пункт 5) отмечено, что на снимке `main` (`6534e11`) в `GameWorld.Zones.cs` использовался `HashCode.Combine(seed, Tick, zone.Id)`.
   - На текущей рабочей ветке (после выполнения `P0-004`) в `engine/src/TheEnd.Runtime/Gameplay/GameWorld.Zones.cs` уже внедрён кроссплатформенный детерминированный `64-bit FNV-1a` (`Roll(string key)` по `seed`, `Tick` и ключу). Этот механизм будет переиспользован для динамических квестов (`ADR-P2-05`) и вероятностных переходов.
2. **Решение владельца Р16 (`09-WORK-PLAN.ru.md`):**
   - Согласно решению владельца **Р16**, старый контент (квесты, предметы, NPC, зоны, диалоги) в чистые рабочие миры массово не переносится — контент создаётся заново в новом редакторе, при этом старые файлы не удаляются.
   - Для выполнения инженерных критериев **P2-006 (F2.6)** будет реализован изолированный, неразрушающий адаптер и отчёт совместимости (`LegacyQuestZoneImporter`), который переводит и проверяет структуры из формата `apps/frontend/src/types/quest.ts` (`imported` / `skipped` / `unsupported` / `missing_reference`) на тестовых фикстурах в `TheEnd.Checks`, не засоряя рабочие проекты пользователя.
3. **Решение владельца Р13 (`09-WORK-PLAN.ru.md`):**
   - Персонажи Chibi используют только два ракурса (`LEFT` и `RIGHT` с зеркалированием), `FRONT` не требуется.

---

## 2. Матрица покрытия (Legacy TS / Спецификация P2 → Текущий C# Движок и Редактор)

| Подсистема / Требование P2 | Источник в Legacy TS / ТЗ P2 | Контракты C# (`Foundation.g.cs`) | Рантайм (`TheEnd.Runtime`) | Редактор и Play UI (`TheEnd.EditorHost`) | Тесты (`TheEnd.Checks`) | Статус на старте P2 |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **Базовые определения зон (`ZoneDefinition`)** | `WorldZone` (`types/quest.ts`) | `ZoneDefinition` (`circle`/`rect`, `type`, `terrainMaterial`, `dangerLevel`, `requiresDiscovery`, `encounterCharacterIds`, `itemDrops`, `respawnTicks`) | `GameWorld.Zones.cs` (вход/выход, урон `hazard`, спавн `encounter`/`spawn`, дроп `loot`, открытие `location`) | `ZonesPanel` (`EditorContentPanels.cs`), отрисовка и ручки в `NativeViewport.Zones.cs` | `ZoneQuestChecks.cs` | **Готово (база)** |
| **Кисть проходимости и слои навигации (P2-004 / F2.4)** | `regionPaintSystem.ts`, `TraversalRules.cs` | `NavigationCell`, `TerrainStroke`, `ZoneDefinition` | `TraversalRules`, `RegionRaster`, `WorldPainting` в `TheEnd.Runtime`, учёт `water` в `GameWorld.Zones.cs` | Кисть рельефа в `TerrainPanel`, но нет явного разделения материала поверхности, проходимости (`walkable`/`blocked`/`water`/`swamp`/`road`/`danger`), множителя скорости и приоритета перекрытия зон в `GameWorld` | `NavigationChecks.cs` (116 точек TS/C#) | **Частично** |
| **Граф шагов квеста и ветвление (P2-002 / ADR-P2-02)** | `QuestStep`, `nextStepId`, `failureStepId` (`types/quest.ts`) | `QuestDefinition`, `QuestStep` (`NextStepId`, `FailureStepId`), `QuestObjective` | `GameWorld.Quests.cs` — только линейный `NextStepId` и `FailureStepId`, все цели строго через `AND` (`All`) | `QuestsPanel` (`EditorContentPanels.cs`) — таблица шагов и целей | `ZoneQuestChecks.cs` | **Частично** (нет `transitions[]`, приоритетов, `AND`/`OR`, эффектов переходов и взаимоисключающих финалов) |
| **Способ старта квеста (P2-003 / ADR-P2-03)** | `triggers`, разговор с `GiverCharacterId` | `QuestDefinition.Triggers`, `GiverCharacterId` | `Talk()` сразу запускает квест (`status = "active"`), если `Triggers.Count == 0`; нет состояния предложения (`offered`) и скрытого старта (`hidden_start`) | В `PlayPanel` клик по NPC сразу запускает квест без окна принятия/отказа | `ZoneQuestChecks.cs` | **Частично** (нет `OfferAndAccept`, `AutoStart`, `HiddenStart` и `revealConditions`) |
| **Защита сюжетных зависимостей (P2-002, P2-008 / ADR-P2-01)** | Раздел 3.1 / 4.2 (`Protected`, `AlternatePath`, `AllowPermanentLoss`) | Нет в `foundation.schema.json` | При гибели квестового NPC квест с целью `talk` зависает в `active` навсегда; нет защиты NPC от урона и нет перехода на `AlternatePath` / `Failed` / `Unavailable` | Нет полей политики зависимостей в `QuestsPanel` и диагностики конфликтов политик | Нет | **Нет** |
| **Квестовые предметы и ограничения сумки (P2-003 / F2.3)** | `QuestItemsPage.tsx` (`linkedQuestId`, `canDrop`, `canSell`, `canTrade`, `removeOnQuestComplete`, `showInQuestInventory`) | `ItemDefinition` (только `kind: "quest"`, без флагов ограничений и привязки к квесту) | В `GameWorld` нет запрета выбросить/продать/передать квестовый предмет и нет автоочистки при завершении квеста | `ItemsPanel` (`EditorDefinitionPanels.cs`) не содержит настроек квестового предмета | Нет | **Частично** |
| **Сценарные взаимодействия и развилки выбора (P2-003 / F2.3)** | `QuestInteractionsPage.tsx`, `questInteractionRuntime.ts` (`QuestInteraction`, `choices`, `effects`, `consumeOnUse`) | Нет `QuestInteractionDefinition` в `foundation.schema.json` | В `GameWorld` есть только базовый `interact` с объектом/NPC (`flag:<id>`); нет диалоговых/сценарных выборов с проверкой условий и применением эффектов | Нет панели взаимодействий в редакторе и окна выбора вариантов в `PlayPanel` | Нет | **Нет** |
| **Единый реестр условий и действий + идемпотентность наград (P2-007)** | `QuestCondition`, `QuestTrigger`, `QuestReward`, `questRuntime.ts` | `QuestCondition` (`flag`/`notFlag`/`item`/`questCompleted`/`zoneDiscovered`), `QuestTrigger` | `Complete()` выдаёт награду напрямую без квитанции (`rewardReceiptIds`); при повторном срабатывании или внешнем триггере нет защиты на уровне квитанций шага/финала | Ограниченный набор типов в выпадающих списках `QuestsPanel` | Частично в `ZoneQuestChecks.cs` | **Частично** |
| **Валидатор целостности графа и безопасная деградация (P2-008)** | Раздел 4.2, 4.9 (`GameplayRules.Diagnose`) | `GameplayDiagnostic`, `GameplayDiagnosticsResponse` | `GameplayRules.Diagnose` проверяет базовые ссылки, но не проверяет недостижимые шаги, тупики без финала, циклы без условия выхода, конфликты политик `Protected`/`AllowPermanentLoss`; `RestoreQuests` падает при удалённом определении квеста | Список ошибок в `QuestsPanel` без быстрого перехода к проблемному узлу | Частично в `DataModelChecks.cs` | **Частично** |
| **Динамические квесты из шаблонов (P2-011 / ADR-P2-05)** | Раздел 3.5, 4.6 (`DynamicQuestTemplate`, `DynamicQuestInstance`, `QuestOffer`) | Нет в `foundation.schema.json` | Нет конвейера `WorldEvent → Eligibility → Instantiate → Offer/AutoStart/HiddenStart`, нет дедупликации и лимитов активных экземпляров | Нет редактора шаблонов динамических квестов | Нет | **Нет** |
| **Разделение фактов мира и знаний героя (P2-012 / ADR-P2-06)** | Раздел 3.6, 4.7 (`WorldFact`, `HeroKnowledge`, `NotificationPolicy`) | В `GameWorldState` только плоский список `Flags` и `DiscoveredZoneIds` | Любое изменение состояния мира сразу видно в журнале и состоянии квеста; нет политик уведомления (`Immediate`, `OnWitness`, `OnDiscovery`, `OnMessage`, `OnRumor`, `OnRegionEntry`, `Silent`) | Журнал в `PlayPanel` читает напрямую `session.World.Quests` | Нет | **Нет** |
| **Внутриигровые сроки и планировщик времени (P2-013 / ADR-P2-07)** | Раздел 3.7, 4.8 (`WorldClock`, `DeadlineMode`, `DeadlineOutcome`) | В `SessionSnapshot` есть только `WorldTick` | Нет дедлайнов у квестов/шагов/предложений, нет исходов просрочки (`Fail`, `Unavailable`, `AlternatePath`, `SkipStep`, `ChangeReward`) | Нет отображения сроков в журнале и настроек сроков в `QuestsPanel` | Нет | **Нет** |
| **Журнал квестов, маркеры на карте и миникарта (P2-005 / ADR-P2-04)** | Раздел 3.4, 4.5 (`ExactMarker`, `ApproximateArea`, `TextOnly`, `Hidden`) | Нет `NavigationHint` на шагах/целях и настройки подсказок игрока | Нет расчёта видимых маркеров с учётом открытых знаний и режима подсказок | В `PlayPanel` только плоский текстовый список `Quests`; в `NativeViewport.Play.cs` есть простая миникарта без открытых зон, маркеров `!` у квестодателей и областей поиска | Нет | **Частично** |

---

## 3. Архитектурные инварианты и защита от регрессий

1. **Единый источник контрактов (`engine/schemas/v1/foundation.schema.json`):**
   - Все изменения схемы проводятся исключительно через `foundation.schema.json` с последующей генерацией `Foundation.g.cs` и `foundation.ts` скриптом `python engine/scripts/generate-foundation-contracts.py`.
2. **Совместимость хешей пакетов (`PackageSessions.PackageHash`):**
   - Чтобы существующие тесты `DataModelChecks` и `CompositeChecks` (`empty lists change no package made before them`) оставались зелёными, все новые необязательные поля в `ProjectDocument`, `QuestDefinition`, `QuestStep`, `QuestObjective`, `ItemDefinition`, `ZoneDefinition` должны:
     - либо иметь тип `nullable` (сериализатор пропускает `null` благодаря `JsonIgnoreCondition.WhenWritingNull`),
     - либо, если это списки (`List<T>`), очищаться при `Count == 0` внутри `PackageSessions.PackageHash` перед расчётом SHA-256.
3. **Чистота слоёв (`engine/scripts/check-architecture.py`):**
   - `TheEnd.Contracts` и `TheEnd.Runtime` не зависят от WPF / MonoGame / WebView2.
   - Вся логика квестов, зон, взаимодействий, шаблонов, знаний и сроков размещается в `TheEnd.Runtime/Gameplay`.
4. **Тихий режим живых проверок (`THEEND_QUIET_WINDOW=1`):**
   - Любые живые запуски `TheEnd.EditorHost` выполняются только на изолированном каталоге `THEEND_PROJECTS_ROOT` и `THEEND_SETTINGS_ROOT` с `THEEND_QUIET_WINDOW=1`, без перехвата фокуса и без захвата рабочего стола пользователя.

---

## 4. Порядок реализации P2

В соответствии с утверждённым ТЗ P2 (раздел 5.1) работы выполняются в следующем порядке:
1. **P2-001** — Базовый аудит и матрица покрытия (выполнено в настоящем документе).
2. **P2-002 + P2-008 + P2-013 + P2-007 + P2-003 + P2-011 + P2-012 + P2-004** — Расширение схемы `foundation.schema.json`, контрактов, `ProjectRepository`, `PackageSessions`, `GameplayRules` (валидатор графа, конфликтов политик, шаблонов и сроков) и `GameWorld` (ветвящийся граф, политики `Protected`/`AlternatePath`/`AllowPermanentLoss`, режимы старта `OfferAndAccept`/`AutoStart`/`HiddenStart`, квестовые предметы, сценарные взаимодействия с выборами, идемпотентные награды по квитанциям, динамические квесты из шаблонов, разделение `WorldFact` и `HeroKnowledge` с `NotificationPolicy`, планировщик сроков `WorldClock`, слои проходимости и приоритет зон).
3. **P2-005 + панели редактора** — Обновление нативных панелей редактора (`QuestsPanel`, `ItemsPanel`, `ZonesPanel`, новая панель `InteractionsPanel` / шаблоны) и игрового режима (`PlayPanel` с журналом, фильтрами, принятием/отказом от квеста, окном выбора в сценарных взаимодействиях, настройкой навигационных подсказок; `NativeViewport.Play.cs` с маркерами `!`/`?`, целевыми маркерами, областями поиска и открытыми зонами на миникарте).
4. **P2-006** — Неразрушающий адаптер и отчёт совместимости legacy-квестов/зон/взаимодействий (с учётом решения **Р16**).
5. **P2-009 + P2-010** — Вертикальный срез «Пропажа каравана», полный набор регрессионных тестов (`STORY-01..09`, `QUEST-01..04`, `NAV-01`, `DATA-01`, `DYN-01..04`, `KNOW-01..03`, `TIME-01..05`) в `TheEnd.Checks`, проверка `engine/check.ps1` и обновление документации (`09-WORK-PLAN.ru.md`, `02-MIGRATION-MATRIX.ru.md`).

