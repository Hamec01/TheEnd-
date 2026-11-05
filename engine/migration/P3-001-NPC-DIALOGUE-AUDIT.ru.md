# P3-001: Аудит переноса NPC, диалогов и живой социальной симуляции

**Дата:** 05.11.2026  
**Ветка:** `engine/editor` (базовый локальный коммит: `4f2f2ab`, после P2)  
**Прогон проверок перед P3:** `powershell -NoProfile -ExecutionPolicy Bypass -File engine/check.ps1` — **700 PASS** (0 предупреждений, 0 ошибок)  
**Соблюдение правил владельца:**
- **Р13:** чиби используют только левый и правый профили с зеркалом (вид спереди и сзади не требуются как обязательные ошибки ассета).
- **Р16:** старые данные `theend_content.local.json` не импортируются автоматически в новые чистые миры и не удаляются; совместимость проверяется неразрушающим адаптером `LegacyNpcDialogueImporter` на тестовых фикстурах.

---

## 1. Единая матрица возможностей P3 (`feature` / `legacy` / `C#` / `gap` / `priority`)

| Возможность | Legacy тип (`apps/frontend/src/types/*`) | Legacy исполнитель | Схема `foundation.schema.json` (до P3) | C# Runtime (`GameWorld`) (до P3) | Нативный редактор (`TheEnd.EditorHost`) | Сохранение (`GameWorldState`) | Автотесты (`TheEnd.Checks`) | Пробел (Gap) и решение в P3 | Приоритет |
|---|---|---|---|---|---|---|---|---|---|
| **Граф диалогов и узлы** | `DialogueDefinition`, `DialogueNode`, `DialogueChoice` (`dialogue.ts`) | `dialogueRuntime.ts`, `dialogueRunner.ts` | Отсутствует (только однострочные реплики в `CharacterDefinition.Dialogue` и `QuestInteractionDefinition`) | `Talk` пишет одну строку в лог | Только поле `Dialogue` в `CharactersPanel` | Нет `ActiveDialogue` | Нет графа диалогов | **P3-002/004/005/006:** добавить `DialogueDefinition`, `DialogueNode`, `DialogueChoice`, `ActiveDialogue`, панель `DialoguesPanel` и окно беседы в `PlayPanel` | Высокий (Волна 2) |
| **Контекстные шаблоны фраз (P3-Q1 = Б)** | Нет (только статический `text`) | Нет | Отсутствует | Нет | Нет | Нет | Нет | **P3-004:** подстановка `{speaker.name}`, `{relationship.greeting}`, `{rumor.subject}`, `{rumor.when}`, `{shop.next_open_time}`, `{settlement.needed_job}` с fallback и запретом чтения неизвестных NPC фактов | Высокий (Волна 2) |
| **Доступность ответов и идемпотентные действия** | `hiddenIfConditionsFail`, `disabledIfConditionsFail`, `DialogueAction` | `dialogueRuntime.ts` (в `localStorage`) | Частично в `QuestCondition` / `QuestEffect` | `Condition` и `ApplyEffects` в `GameWorld.Quests.cs` | В `QuestsPanel` | `rewardReceiptIds` | `QUEST-02/03` | **P3-003/004:** объединить условия/эффекты диалогов с P2 (`rewardReceiptIds`), поддерживать `Available`, `DisabledWithReason`, `Hidden` и пометку `Unsupported/Pending` для систем будущих фаз | Высокий (Волна 1–2) |
| **Шаблоны жителей (Archetypes) и стабильная личность (`npcId`)** | `NpcDefinition` (`npc.ts`), `VillageNpcDefinition.cs` | `npcRepository.ts`, `npcMapRuntime.ts` | `CharacterDefinition` + `WorldPlacement` | `Actor` создаётся из `WorldPlacement` | `CharactersPanel` | `ActorState` | Базовые проверки NPC | **P3-002/007:** добавить `NpcArchetypeDefinition`, постоянный `NpcSocialState` с уникальным `NpcId` (отличным от `templateId` и `placementId`) и детерминированным seed (`worldSeed + sourceId + generationIndex`) | Высокий (Волна 3) |
| **Характер, потребности, цели и режимы автономности (P3-Q2 = В)** | `personality: string` в `NpcWorldBehaviorEditor.tsx` | Декоративная строка | Отсутствует | Нет | Нет | Нет | Нет | **P3-008:** типизированный профиль `NpcPersonalityProfile`, `NpcCapabilities`, `AutonomyMode` (`scripted`, `guided`, `autonomous`, `ambient`), потребности `NpcNeedsState` и планировщик задач с hysteresis | Высокий (Волна 3) |
| **Расписание, физический путь на работу и часы лавки** | `worldRoutine` (смещения `x/z`, `seconds`), `NpcBehaviorData` | Только локальное смещение | `BehaviorComponent` (idle/patrol) | Только `HomeX/HomeZ` у врагов | Нет | Нет `WorldClock` | Нет | **P3-009:** игровые часы `WorldClock` (тик → час суток), расписание `NpcScheduleEntry` (сон ночью, путь на работу утром, работа днём, отдых вечером), часы работы магазина (`ShopOpenHour`/`ShopCloseHour`) и fallback при разрушении рабочего места | Высокий (Волна 3) |
| **Поселения, дефицит и назначение на вакансии** | `cityId`, `professionTrainer`, `workshopId` | Статические ссылки | Отсутствует | Нет | Нет | Нет | Нет | **P3-010:** `SettlementDefinition`, `SettlementRuntimeState`, вакансии `SettlementVacancy`, добровольный и принудительный приём на работу (`voluntary` vs `forced` с падением удовлетворённости и ростом обиды) | Высокий (Волна 4) |
| **Направленные отношения (любовь, дружба, ссоры)** | `defaultDisposition`, `reputationValue` | Только к игроку | Отсутствует | Только `Team` (`ally`/`neutral`/`hostile`) | Нет | Нет | Нет | **P3-011:** направленные рёбра `RelationshipEdge` (`FromNpcId → ToNpcId`: `trust`, `affection`, `respect`, `fear`, `resentment`, `familiarity`, `kind`: `friend`, `partner`, `rival`, `colleague`, `authority`) | Высокий (Волна 4) |
| **Трёхслойная память и слухи (P3-Q4 = Б, P3-Q5 = Б)** | Нет | Нет | `WorldFactState`, `HeroKnowledgeState` (из P2) | `worldFacts`, `heroKnowledge` | Нет | Сохраняется для героя | `KNOW-01..03` | **P3-012:** добавить `NpcMemoryFact` и `NpcBeliefState` (каналы `direct_observation`, `conversation`, `rumor`, `letter`, `official_announcement`, `trade_route`, `scripted_delivery`, искажения/ложь `isIntentionalLie`, ограничение скорости слухов и опровержение уликами) | Высокий (Волна 4) |
| **Смерть жителей vs Respawn мобов vs Spawn Zones (P3-Q3)** | `isUnique`, `canRespawn`, `respawnSeconds`, `NpcMapBinding` | Частично в `GameWorld.Die()` (`actor.Respawn = 90`) | Нет `MortalityPolicy` и `SpawnSourceDefinition` | `Die()` ставит `Respawn = 90` всем неаренным мобам без P2-политики | Нет | `ActorState.Respawn` | `STORY-01..03` | **P3-013/014:** разделить `MortalityPolicy` (`permanent_death` для жителей, `timed_respawn` 90с по умолчанию для мобов, `conditional_respawn`, `script_controlled`, `spawn_replacement`) и генераторы `SpawnSourceDefinition` / `SpawnLedgerEntry` | Высокий (Волна 5) |
| **Масштабирование симуляции по уровням (P3-Q6 = Б)** | `useWorldSimulation.ts` | Внешний таймер | `SimulationTier` в `TheEnd.Contracts` | `SimulationScheduler.cs` изолирован от `GameWorld` | Нет | Нет | Тесты `SimulationScheduler` | **P3-016/018:** интегрировать уровни `active` / `nearby` / `distant` / `paused` в `GameWorld` без потери личности и памяти при переключении уровней, провести нагрузочные замеры (Сценарий F) | Высокий (Волна 6) |

---

## 2. Анализ ключевых точек существующего C# ядра

1. **`GameWorld.Brain`, `GameWorld.Die`, `GameWorld.Revive`, `GameWorld.Talk` (`engine/src/TheEnd.Runtime/Gameplay/GameWorld.cs`):**
   - `Brain` сейчас управляет только боем `hostile` акторов против героя и союзников (`ally`). Для мирных жителей (`neutral` / `ally`) в `GameWorld` вызывается новый планировщик расписания и социальной жизни `UpdateSocialSimulation(dt)`, опирающийся на игровое время и бюджеты уровней симуляции.
   - `Die` проверяет сюжетную защиту P2 (`IsCharacterProtected`) до фиксации смерти. Сейчас всем неаренным акторам без P2-политики назначается `actor.Respawn = 90`. В P3:
     - если у персонажа `MortalityPolicy == "permanent_death"` (значение по умолчанию для всех мирных жителей/граждан), `actor.Respawn = 0`, фиксируется `PermanentDeadNpcIds`, освобождается рабочая вакансия в поселении и (если включён `spawn_replacement`) открывается возможность прибытия **нового** жителя с новым `npcId`;
     - если у персонажа `MortalityPolicy == "timed_respawn"` (значение по умолчанию для обычных враждебных мобов `Role == "hostile"`), сохраняется прежний `Respawn = RespawnSeconds ?? 90`;
     - если `MortalityPolicy == "conditional_respawn"`, возрождение происходит только пока выполняются `RespawnConditions` (например, логово не разрушено).
   - `Talk` сейчас выводит одну строку `CharacterDefinition.Dialogue` и проверяет квесты. В P3 `Talk`:
     1. Проверяет доступность собеседника по его текущему занятию (сон, работа вне часов лавки, бегство/бой) с учётом флага `CanInterruptForDialogue`.
     2. Если у NPC есть подходящий по условиям и приоритету `DialogueDefinition`, открывает полноценную сессию диалога `ActiveDialogue` с подстановкой контекстных шаблонов только из известных этому NPC фактов (`NpcBeliefs` / `NpcMemories`).
     3. Сохраняет полную обратную совместимость с однострочным `CharacterDefinition.Dialogue` и квестовыми триггерами P0–P2, если граф диалога не задан.

2. **Связь `CharacterDefinition` ↔ `NpcArchetypeDefinition` ↔ `WorldPlacement` ↔ `NpcSocialState`:**
   - Чтобы не ломать существующие 700 проверок и контракты P0–P2, `CharacterDefinition` остаётся каноническим определением персонажа и получает необязательные P3-поля личности, расписания, профессии, привязки к поселению, диалогам и политике смерти/возрождения.
   - Дополнительно в `ProjectDocument` вводятся `NpcArchetypes`, `Dialogues`, `Settlements` и `SpawnSources`.
   - В `GameWorldState` каждый житель получает запись `NpcSocialState` с постоянным `NpcId` (для размещённых на карте жителей — стабильный ID на основе размещения/определения, для сгенерированных и замен — новый уникальный ID `npc_{sourceId}_{genIndex}`, никогда не переиспользующий ID умерших).

---

## 3. План коммитов и проверок P3

1. **Волна 0–1 (`P3-001..P3-003`):** Аудит `P3-001-NPC-DIALOGUE-AUDIT.ru.md`, `ADR-011-p3-npc-dialogue-social.ru.md`, расширение схемы `foundation.schema.json`, генерация контрактов C#/TS, команды `ProjectRepository`, сохранение `PackageHash`.
2. **Волна 2 (`P3-004..P3-006`):** Исполнитель графов диалогов и контекстных шаблонов в `GameWorld`, валидация диалогов в `GameplayRules`, нативная панель `DialoguesPanel` и интерфейс диалога в `PlayPanel`.
3. **Волна 3–4 (`P3-007..P3-012`):** Игровые часы, расписания, потребности, автономность, поселения и вакансии, направленные отношения, память, убеждения и слухи.
4. **Волна 5 (`P3-013..P3-015`):** Политики смерти/возрождения (`permanent_death`, `timed_respawn`, `conditional_respawn`, `spawn_replacement`), генераторы `SpawnSourceDefinition` (Spawn Point / Spawn Zone), нативные панели `CharactersPanel` (расширение) и `SettlementsPanel` (поселения, социум, спавн).
5. **Волна 6 (`P3-016..P3-018`):** Неразрушающий адаптер `LegacyNpcDialogueImporter` (Р16), автотесты всех продуктовых сценариев **A–F** и инвариантов раздела 14 в `NpcDialogueSocialChecks.cs`, замеры производительности симуляции 1000+ NPC по уровням детализации.

