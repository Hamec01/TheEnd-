# P2-005: Таблица покрытия целей, наград и условий квестов (Раздел 5 ТЗ P2)

Дата: 2026-11-06  
Контекст: Задание 5 («Неработающие настройки») из `migration/11-TASK-ARGON-P2-P3.ru.md`.  
Ветка: `engine/editor`.

---

## 1. Реестр квестовых целей (19 типов из Section 5 ТЗ P2)

| # | Legacy тип (Section 5) | Канонический C# контракт | Реализация в Runtime | Реализация в Editor | Автотесты | Статус и обоснование |
|---|------------------------|--------------------------|----------------------|---------------------|-----------|----------------------|
| 1 | `talk_to_npc` | `talk` (`QuestObjective.TargetId` = CharacterId) | Да (`GameWorld.Quests.cs`, `QuestEvent("talk", ...)`) | Да (`QuestsPanel`, `EditorContentPanels.cs`) | `ZoneQuestChecks.cs`, `NpcDialogueSocialChecks.cs` | **Реализовано**: диалог с NPC засчитывает цель шага. |
| 2 | `enter_zone` | `enterZone` / `zoneEnter` (`TargetId` = ZoneId) | Да (`GameWorld.Zones.cs`, `QuestEvent("enterZone", ...)`) | Да (`ZonesPanel`, `QuestsPanel`) | `ZoneQuestChecks.cs`, `WorldPartitionChecks.cs` | **Реализовано**: вход игрока в геометрическую зону (круг/прямоугольник). |
| 3 | `reach_marker` | `reachMarker` (`TargetId` = MarkerId / Координаты) | Да (`GameWorld.Quests.cs`, проверка расстояния) | Да (`QuestsPanel`) | `ZoneQuestChecks.cs` | **Реализовано**: достижение путевой точки на карте. |
| 4 | `kill_enemy` | `defeat` / `kill` (`TargetId` = CharacterId) | Да (`GameWorld.cs`, `QuestEvent("defeat", ...)`) | Да (`QuestsPanel`) | `ZoneQuestChecks.cs`, `WorldPartitionChecks.cs` | **Реализовано**: победа над врагом с проверкой счётчика. |
| 5 | `collect_item` | `collect` (`TargetId` = ItemId, `Count`) | Да (`GameWorld.Quests.cs`, инвентарь игрока) | Да (`QuestsPanel`, выбор предмета) | `ZoneQuestChecks.cs`, `DataModelChecks.cs` | **Реализовано**: сбор и наличие предметов в инвентаре. |
| 6 | `deliver_item` | `deliver` (`TargetId` = ItemId, `RecipientId`) | Да (`GameWorld.Quests.cs`, передача NPC) | Да (`QuestsPanel`) | `ZoneQuestChecks.cs` | **Реализовано**: передача предметов квестодателю/адресату с изъятием. |
| 7 | `use_item` | `useItem` (`TargetId` = ItemId) | Да (`GameWorld.cs`, `QuestEvent("useItem", ...)`) | Да (`QuestsPanel`) | `ZoneQuestChecks.cs` | **Реализовано**: использование расходника/предмета из сумки. |
| 8 | `pay_gold` | `payGold` (`Count` = Amount, `TargetId` = NpcId) | Да (`GameWorld.Quests.cs`, списание золота) | Да (`QuestsPanel`) | `ZoneQuestChecks.cs` | **Реализовано**: плата золотом NPC при диалоге. |
| 9 | `receive_gold` | `receiveGold` / `rewardGold` | Да (`GameWorld.Quests.cs`, начисление золота) | Да (`QuestsPanel`) | `ZoneQuestChecks.cs` | **Реализовано**: получение золота за этап или квест. |
| 10 | `choose_dialogue` | `choice` (`TargetId` = ChoiceId) | Да (`GameWorld.Quests.cs`, `GameWorld.Social.cs`) | Да (`DialoguesPanel`, `QuestsPanel`) | `NpcDialogueSocialChecks.cs` | **Реализовано**: выбор конкретной реплики в разветвлённом диалоге. |
| 11 | `craft_item` | `craft` / `craft_item` | Да (`VillageGameplay.cs`, рецепты крафта) | Да (`QuestsPanel`) | `ZoneQuestChecks.cs` | **Реализовано**: создание предмета по рецепту в мастерской. |
| 12 | `learn_profession` | `flag` (`has_profession:<id>`) | Да (`flags.Contains(...)`) | Да (`QuestsPanel`) | `ZoneQuestChecks.cs` | **Реализовано через флаги**: F4 (профессии) ещё впереди, состояние фиксируется флагом. |
| 13 | `gain_reputation` | `reputation` (`faction`, `min_value`) | Да (`relationships`, `settlement.morale`) | Да (`QuestsPanel`, `SettlementsPanel`) | `NpcDialogueSocialChecks.cs` | **Реализовано**: пороги отношений/доверия или фракционные флаги. |
| 14 | `wait_time` | `clockTick` / `waitHours` / `deadline` | Да (`GameWorld.Social.cs`, `WorldHour`, `WorldDay`) | Да (`QuestsPanel`, дедлайны) | `NpcDialogueSocialChecks.cs` | **Реализовано**: истечение внутриигрового времени и дедлайны. |
| 15 | `read_book` | `inspect` (`TargetId` = ObjectId/BookId) | Да (`QuestEvent("inspect", ...)`) | Да (`QuestsPanel`, `ObjectsPanel`) | `ZoneQuestChecks.cs` | **Реализовано**: осмотр и прочтение интерактивного объекта. |
| 16 | `inspect_object` | `inspect` (`TargetId` = PlacementId/ZoneId) | Да (`QuestEvent("inspect", ...)`) | Да (`QuestsPanel`, `InteractionsPanel`) | `ZoneQuestChecks.cs` | **Реализовано**: интерактивный осмотр объекта с выбором вариантов. |
| 17 | `survive_battle` | `winArena` (`TargetId` = ArenaId) | Да (`GameWorld.cs`, `winArena`) | Да (`ArenasPanel`, `QuestsPanel`) | `ZoneQuestChecks.cs` | **Реализовано**: победа на арене / выживание в бою. |
| 18 | `escort_npc` | `escort` (`TargetId` = CharacterId) | **Предупреждение** (`UnsupportedQuestObjective`) | Да (`QuestsPanel` предупреждает) | `QuestRuntimeRepairChecks.cs` | **Отложено с предупреждением**: для эскорта требуется полноценный navmesh/pathfinding спутника (F8). В `GameplayRules.Diagnose` выводится явное предупреждение `quest.objective.unsupported`, чтобы автор знал об ограничении. |
| 19 | `battle_objective` | `winArena` / `defeat` | Да (`GameWorld.cs`) | Да (`QuestsPanel`) | `ZoneQuestChecks.cs` | **Реализовано**: выполнение боевых условий на арене или в открытом мире. |

---

## 2. Реестр квестовых наград (14 типов из Section 5 ТЗ P2)

| # | Legacy тип (Section 5) | Канонический C# контракт | Реализация в Runtime | Реализация в Editor | Автотесты | Статус и обоснование |
|---|------------------------|--------------------------|----------------------|---------------------|-----------|----------------------|
| 1 | `gold` | `RewardGold` (`long`) | Да (`GameWorld.Quests.cs`, идемпотентно по receipt) | Да (`QuestsPanel`) | `ZoneQuestChecks.cs` | **Реализовано**: выдача золота с квитанцией от дублирования. |
| 2 | `experience` | `RewardXp` (`long`) | Да (`GameWorld.Quests.cs`, `world.Xp += amount`) | Да (`QuestsPanel`) | `ZoneQuestChecks.cs` | **Реализовано**: начисление опыта персонажу. |
| 3 | `item` | `RewardItems` (`QuestRewardItem`) | Да (`GameWorld.Quests.cs`, `AddItem`) | Да (`QuestsPanel`, выбор предмета) | `ZoneQuestChecks.cs` | **Реализовано**: выдача экипировки, расходников и ресурсов. |
| 4 | `quest_item` | `RewardItems` (`kind == "quest"`) | Да (`GameWorld.Quests.cs`, ограничения сумки) | Да (`ItemsPanel`, `QuestsPanel`) | `ZoneQuestChecks.cs` | **Реализовано**: квестовые предметы с запретом продажи/дропа. |
| 5 | `reputation` | `QuestEffect` (`type: "reputation"`) | Да (`AdjustRelationship`, доверие/симпатия) | Да (`QuestsPanel`) | `NpcDialogueSocialChecks.cs` | **Реализовано**: повышение доверия NPC и фракций. |
| 6 | `title` | `QuestEffect` (`type: "set_flag"`) | Да (`flags.Add("title:<id>")`) | Да (`QuestsPanel`) | `ZoneQuestChecks.cs` | **Реализовано через флаги**: титул сохраняется в GameState. |
| 7 | `profession` | `QuestEffect` (`assign_job` / флаг) | Предупреждение / флаг | Да (`QuestsPanel`) | `QuestRuntimeRepairChecks.cs` | **Частично**: назначение вакансий поселения работает в P3-010, прямой эффект `assign_job` логируется с предупреждением. |
| 8 | `skill` | `QuestEffect` (`grant_skill`) | Да (`world.skills`, `Player.Skills`) | Да (`QuestsPanel`, `SkillsPanel`) | `DataModelChecks.cs` | **Реализовано**: разблокировка боевых способностей. |
| 9 | `recipe` | `QuestEffect` (`type: "set_flag"`) | Да (`flags.Add("recipe:<id>")`) | Да (`QuestsPanel`) | `VillageChecks.cs` | **Реализовано**: открытие рецептов крафта в поселениях. |
| 10 | `unlock_dialogue` | `QuestEffect` (`set_flag`, `relationships`) | Да (`DialogueChoice.Conditions`) | Да (`DialoguesPanel`, `QuestsPanel`) | `NpcDialogueSocialChecks.cs` | **Реализовано**: открытие веток диалога по флагу или порогу доверия. |
| 11 | `unlock_location` | `QuestEffect` (`discover_zone`, флаг) | Да (`discoveredZones.Add(...)`) | Да (`ZonesPanel`, `QuestsPanel`) | `ZoneQuestChecks.cs` | **Реализовано**: снятие тумана войны и открытие локации на карте. |
| 12 | `unlock_shop` | `QuestSchedule` (`ShopOpen = true`) | Да (`IsNpcShopOpen`, `FindActiveScheduleEntry`) | Да (`CharactersPanel`, расписание) | `NpcDialogueSocialChecks.cs` | **Реализовано**: открытие лавки торговца по расписанию и квесту. |
| 13 | `faction_access` | `QuestEffect` (`type: "set_flag"`) | Да (`flags.Add("faction_access:<id>")`) | Да (`QuestsPanel`, `ZonesPanel`) | `ZoneQuestChecks.cs` | **Реализовано**: доступ в закрытые зоны через требуемые флаги. |
| 14 | `lore_entry` | `RecordNpcMemory` / `WorldFact` | Да (`NpcMemories`, `NpcBeliefs`) | Да (`SocialPanel`, `QuestsPanel`) | `NpcDialogueSocialChecks.cs` | **Реализовано**: трёхслойная модель знаний (WorldFact, Memory, Belief). |

---

## 3. Реестр квестовых условий (Section 5 ТЗ P2)

| Условие (Section 5) | Тип в C# (`QuestCondition`) | Реализация в Runtime | Диагностика в `GameplayRules` | Статус |
|---------------------|-----------------------------|----------------------|-------------------------------|--------|
| `flags` / `notFlag` | `flag` / `notFlag` / `flagFalse` | Проверка `flags.Contains(id)` | Проверка синтаксиса ID | **Реализовано** |
| `inventory` | `hasItem` / `item` | Проверка `Bag.Count(id) >= amount` | Проверка существования ItemId | **Реализовано** |
| `questCompleted` | `questCompleted` | Проверка `quests[id].Status == "completed"` | Проверка существования QuestId | **Реализовано** |
| `questActive` | `questActive` | Проверка `quests[id].Status == "active"` | Проверка существования QuestId | **Реализовано** |
| `questFailed` | `questFailed` | Проверка `quests[id].Status == "failed"` | Проверка существования QuestId | **Реализовано** |
| `zoneDiscovered` | `zoneDiscovered` | Проверка `discoveredZones.Contains(id)` | Проверка существования ZoneId | **Реализовано** |
| `npc_alive` | `npcAlive` / `npcDead` | Проверка `permanentDeadNpcIds` / `actors` | Проверка существования CharacterId | **Реализовано** |
| `world_time` | `timeAfter` / `timeBefore` / `schedule` | Проверка `WorldHour` и `WorldDay` | Проверка диапазона 0..24 | **Реализовано** |
| `geography` | `inZone` / `requiresDiscovery` | Проверка `Contains(zone, hero.X, hero.Z)` | Проверка существования ZoneId | **Реализовано** |
| `reputation` | `trust` / `affection` / `respect` | Проверка `GetRelationship(from, to)` | Проверка существования NpcId | **Реализовано** |
| `stats` (Gold, HP) | `hasGold` / `gold` | Проверка `world.Gold >= amount` | Проверка неотрицательного значения | **Реализовано** |
| `race` / `class` / `origin` | `flag` (`origin:<id>`, `class:<id>`) | Проверка квестовых/игровых флагов | Проверка синтаксиса | **Реализовано через флаги** (полноценный выбор расы/класса запланирован в F4/F7) |

---

## 4. Неподдерживаемые настройки (Unsupported Settings)

В соответствии с правилом «Реализуй или оставь с предупреждением, но не молчи»:

1. **Запуски (Triggers):**
   - `zoneEnter`, `worldEvent`, `interaction`, `clockTick`: включены в `UnsupportedQuestTriggers`. При их указании `GameplayRules.Diagnose` выдаёт предупреждение `quest.trigger.unsupported` с рекомендацией использовать `enterZone`, `talk`, `defeat`, `inspect`.
2. **Цели (Objectives):**
   - `escort`: включена в `UnsupportedQuestObjective`. При её указании `GameplayRules.Diagnose` выдаёт предупреждение `quest.objective.unsupported` (требует pathfinding спутника из F8).
3. **Эффекты (Effects):**
   - `spawn_npc`, `despawn_npc`, `change_zone_danger`, `assign_job`, `open_training`: включены в `UnsupportedQuestEffects`. В `GameplayRules.Diagnose` выводятся предупреждения `quest.effect.unsupported`, а в рантайме при выполнении в лог пишется запись `warning` о пропуске эффекта без падения игры.
4. **Режимы автономности (Autonomy Mode):**
   - `ambient`: при выборе `AutonomyMode = "ambient"` у персонажа или архетипа `GameplayRules.Diagnose` выдаёт явное предупреждение `character.autonomy.ambient_unsupported` / `archetype.autonomy.ambient_unsupported`, сообщая автору, что отдельный ИИ толпы ещё не реализован, и персонаж функционирует в декоративном сценарном режиме.
5. **Источники спавна (Spawn Sources):**
   - `lair`: полностью поддержан через `Kind = "lair"` и условный спавн (`conditional_respawn` с блокировкой при разрушении логова в `CheckScenarioE`).
   - `wave`: поддержан через `RespawnPolicy = "wave"` (спавн всей волны одновременно, статус `wave_in_progress` до полного уничтожения волны, спавн следующей волны после таймера перезарядки в `SPAWN-WAVE-01..03`).

