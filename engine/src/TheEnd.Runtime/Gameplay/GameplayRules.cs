using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>Reference checks for game content. Drafts may be incomplete; Publish is blocked with path and reason.</summary>
public static class GameplayRules
{
    public static GameplayDiagnostics Diagnose(ProjectDocument p)
    {
        var errors = new List<Diagnostic>(); var warnings = new List<Diagnostic>();
        void Error(string path, string message, string code = "gameplay.reference") => errors.Add(new() { Code = code, Path = path, Message = message });
        void Warn(string path, string message, string code = "gameplay.warning") => warnings.Add(new() { Code = code, Path = path, Message = message });
        var items = p.Items.ToDictionary(i => i.Id); var characters = p.Characters.ToDictionary(c => c.Id); var arenas = p.Arenas.ToDictionary(a => a.Id);
        var placementIds = p.Placements.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        var zoneIds = p.Zones.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        var questIds = p.Quests.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        var interactionIds = p.QuestInteractions.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        var sceneIds = p.Scenes.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        var dialogueIds = p.Dialogues.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        var archetypeIds = p.NpcArchetypes.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        var settlementIds = p.Settlements.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        var spawnSourceIds = p.SpawnSources.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);

        void ItemRef(string path, string id, string? kind = null)
        {
            var item = items.GetValueOrDefault(id) ?? TheEnd.Runtime.Library.Goods.Given.FirstOrDefault(g => g.Id == id);
            if (item is null) Error(path, $"Предмет «{id}» не существует.");
            else if (kind is not null && item.Kind != kind) Error(path, $"«{item.Name}» должен быть типа {kind}.");
        }
        foreach (var item in p.Items)
        {
            if (item.Kind == "weapon" && item.Attack is null) Error($"items[{item.Id}].attack", $"Оружию «{item.Name}» нужны параметры удара.");
            if (InventoryRules.LacksRecipe(item)) Error($"items[{item.Id}].composition", $"У «{item.Name}» нет рецепта: укажите, из чего вещь сделана, или отметьте её артефактом.", "item.recipe.missing");
            foreach (var ammo in item.Attacks.Select(a => a.AmmoItemId).OfType<string>().Distinct()) ItemRef($"items[{item.Id}].attacks", ammo, "material");
            foreach (var part in item.Composition?.Parts ?? [])
            {
                ItemRef($"items[{item.Id}].composition", part.MaterialId, "material");
                if (items.TryGetValue(part.MaterialId, out var material) && material.MassGrams is null) Warn($"items[{part.MaterialId}].massGrams", $"У материала «{material.Name}» не указан вес.");
            }
            if (item.Kind == "consumable" && (item.Heal ?? 0) <= 0 && !TheEnd.Runtime.Library.Potions.Is(item.Id)) Warn($"items[{item.Id}].heal", $"«{item.Name}» ничего не восстанавливает.");
            if (!string.IsNullOrEmpty(item.LinkedQuestId) && !questIds.Contains(item.LinkedQuestId))
                Error($"items[{item.Id}].linkedQuestId", $"Квестовый предмет «{item.Name}» ссылается на неизвестный квест «{item.LinkedQuestId}».");
        }
        foreach (var s in p.Skills.Where(s => s.Shape == GameWorld.Leap && (s.Radius <= 0 || s.Range <= 0))) Error($"skills[{s.Id}].radius", $"Прыжку «{s.Name}» нужны дальность и круг удара больше нуля.");
        foreach (var s in p.Skills.Where(s => s.Shape == GameWorld.Slam && (s.Radius <= 0 || s.Range <= 0))) Error($"skills[{s.Id}].radius", $"Удару «{s.Name}» нужны дальность и круг удара больше нуля.");
        foreach (var s in p.Skills.Where(s => SkillRules.IsPassive(s) && s is not ({ RunSpeed: > 0 } or { RunSaving: > 0 } or { EveryShot: > 1, ShotFactor: > 1 }))) Warn($"skills[{s.Id}]", $"Пассивное умение «{s.Name}» ничего не меняет.");
        foreach (var s in p.Skills.Where(s => s.Shape == GameWorld.Heal && (s.HealShare ?? 0) <= 0)) Error($"skills[{s.Id}].healShare", $"Лечение «{s.Name}» ничего не возвращает: задайте долю здоровья.");
        foreach (var c in p.Characters.Where(c => c.Rises?.DiesBesideId is { Length: > 0 } beside && !p.Placements.Any(q => q.Id == beside))) Error($"characters[{c.Id}].rises.diesBesideId", $"«{c.Name}» должен умереть рядом с тем, чего нет на карте.");
        foreach (var c in p.Characters)
        {
            if (c.Role == "hostile" && c.RewardXp > 0 && c.Level is null) Warn($"characters[{c.Id}].level", $"У врага «{c.Name}» не задан уровень: он считается врагом 1 уровня, и опыт за него падает, как только герой вырастет.");
            if (c.WeaponItemId is { Length: > 0 } weapon) ItemRef($"characters[{c.Id}].weaponItemId", weapon, "weapon");
            foreach (var worn in c.WornItemIds) { ItemRef($"characters[{c.Id}].wornItemIds", worn); if (items.TryGetValue(worn, out var on) && EquipmentSlots.Of(on) is null or EquipmentSlots.MainHand) Warn($"characters[{c.Id}].wornItemIds", $"«{on.Name}» нельзя надеть на «{c.Name}»: у вещи нет места на теле."); }
            foreach (var loot in c.LootItemIds) ItemRef($"characters[{c.Id}].lootItemIds", loot);
            foreach (var skill in c.SkillIds)
                if (!p.Skills.Any(s => s.Id == skill)) Error($"characters[{c.Id}].skillIds", $"У «{c.Name}» неизвестное умение «{skill}».");
            if (c.AssetId is { Length: > 0 } asset && !p.Assets.Any(a => a.Id == asset)) Error($"characters[{c.Id}].assetId", $"У «{c.Name}» отсутствует изображение.");
            if (c.ArchetypeId is { Length: > 0 } arch && !archetypeIds.Contains(arch))
                Error($"characters[{c.Id}].archetypeId", $"У «{c.Name}» неизвестный архетип «{arch}».", "npc.archetype.missing");
            if (c.SettlementId is { Length: > 0 } settl && !settlementIds.Contains(settl))
                Error($"characters[{c.Id}].settlementId", $"У «{c.Name}» неизвестное поселение «{settl}».", "npc.settlement.missing");
            if (c.HomePlacementId is { Length: > 0 } home && !placementIds.Contains(home))
                Error($"characters[{c.Id}].homePlacementId", $"У «{c.Name}» отсутствует место дома «{home}».", "npc.home.missing");
            if (c.WorkplacePlacementId is { Length: > 0 } work && !placementIds.Contains(work) && !zoneIds.Contains(work))
                Error($"characters[{c.Id}].workplacePlacementId", $"У «{c.Name}» отсутствует место работы «{work}».", "npc.workplace.missing");
            foreach (var dlgId in c.DialogueIds)
                if (!dialogueIds.Contains(dlgId)) Error($"characters[{c.Id}].dialogueIds", $"У «{c.Name}» неизвестный диалог «{dlgId}».", "npc.dialogue.missing");
            foreach (var sched in c.Schedule)
            {
                if (sched.StartHour is < 0 or > 23 || sched.EndHour is < 0 or > 24)
                    Error($"characters[{c.Id}].schedule[{sched.Id}]", $"У «{c.Name}» некорректное время в расписании «{sched.Id}».", "npc.schedule.hours");
                if (sched.TargetPlacementId is { Length: > 0 } tp && !placementIds.Contains(tp))
                    Error($"characters[{c.Id}].schedule[{sched.Id}].targetPlacementId", $"Расписание «{c.Name}» ссылается на несуществующий объект «{tp}».", "npc.schedule.target_missing");
                if (sched.TargetZoneId is { Length: > 0 } tz && !zoneIds.Contains(tz))
                    Error($"characters[{c.Id}].schedule[{sched.Id}].targetZoneId", $"Расписание «{c.Name}» ссылается на несуществующую зону «{tz}».", "npc.schedule.zone_missing");
            }
            if (c.Capabilities is { IsScriptCritical: true, CanAbandonRole: true })
                Error($"characters[{c.Id}].capabilities", $"Критичный для сюжета NPC «{c.Name}» не может иметь разрешение бросать роль (canAbandonRole).", "npc.capabilities.conflict");
        }
        foreach (var a in p.Arenas)
        {
            foreach (var wave in a.Waves)
                if (!characters.TryGetValue(wave.CharacterId, out var c)) Error($"arenas[{a.Id}].waves", $"Арена «{a.Name}»: персонаж «{wave.CharacterId}» не существует.");
                else if (c.Role != "hostile") Error($"arenas[{a.Id}].waves", $"Арена «{a.Name}»: «{c.Name}» не враг (роль {c.Role}).");
            foreach (var item in a.RewardItemIds) ItemRef($"arenas[{a.Id}].rewardItemIds", item);
            if (a.MasterId is { } master && !characters.ContainsKey(master)) Error($"arenas[{a.Id}].masterId", $"Арена «{a.Name}»: распорядителя «{master}» не существует.");
        }
        // Placement links give definitions a body in the world.
        var placedCharacters = new HashSet<string>(); var placedArenas = new HashSet<string>();
        foreach (var placement in p.Placements)
        {
            var prefab = placement.PrefabId is null ? null : p.Prefabs.SingleOrDefault(x => x.Id == placement.PrefabId);
            if (ProjectPresentation.ResolveComponents(placement, prefab).Links?.DefinitionId is not { Length: > 0 } id) continue;
            var label = placement.Name ?? placement.Id;
            if (placement.Kind == "npc")
            {
                if (characters.ContainsKey(id)) placedCharacters.Add(id);
                else Error($"placements[{placement.Id}].links", $"NPC «{label}» ссылается на неизвестного персонажа «{id}».");
            }
            else if (arenas.ContainsKey(id)) placedArenas.Add(id);
            else if (!items.ContainsKey(id) && !characters.ContainsKey(id) && !questIds.Contains(id) && !zoneIds.Contains(id) && !interactionIds.Contains(id) && !dialogueIds.Contains(id) && !settlementIds.Contains(id) && !spawnSourceIds.Contains(id))
                Error($"placements[{placement.Id}].links", $"Объект «{label}» ссылается на неизвестное определение «{id}».");
        }

        void CheckCondition(QuestCondition c, string path, string ownerName)
        {
            if (c.Type is "worldFact" or "notWorldFact" or "heroKnowledge" or "notHeroKnowledge" && string.IsNullOrEmpty(c.TargetId))
                Error(path, $"«{ownerName}»: условие '{c.Type}' не указывает факт.");
            if (c.Type is "clockAfterTick" or "clockBeforeTick" && c.Value is null)
                Error(path, $"«{ownerName}»: условие '{c.Type}' не указывает момент времени.");
            if (c.Type == "shopIsOpen" && !string.IsNullOrEmpty(c.TargetId) && !characters.ContainsKey(c.TargetId))
                Error(path, $"«{ownerName}»: условие ссылается на неизвестного торговца.");
            if (c.Type is "questCompleted" or "questNotCompleted" or "questActive" or "questFailed" or "questUnavailable")
            {
                if (string.IsNullOrEmpty(c.TargetId) || !questIds.Contains(c.TargetId))
                    Error(path, $"«{ownerName}»: условие ссылается на неизвестный квест.");
            }
            else if (c.Type is "bookRead") { if (!TheEnd.Runtime.Library.Books.Is(c.TargetId ?? "")) Error(path, "Такой книги нет."); }
            else if (c.Type is "hasItem" or "hasNotItem")
            {
                if (string.IsNullOrEmpty(c.TargetId) || !items.ContainsKey(c.TargetId))
                    Error(path, $"«{ownerName}»: условие ссылается на неизвестный предмет.");
            }
            else if (c.Type is "zoneDiscovered" or "zoneNotDiscovered")
            {
                if (string.IsNullOrEmpty(c.TargetId) || !zoneIds.Contains(c.TargetId))
                    Error(path, $"«{ownerName}»: условие ссылается на неизвестную зону.");
            }
            else if (c.Type is "npcAlive" or "npcDead" or "npcRelationshipMin" or "npcRelationshipMax" or "npcRelationshipKind")
            {
                if (string.IsNullOrEmpty(c.TargetId) || !characters.ContainsKey(c.TargetId))
                    Error(path, $"«{ownerName}»: условие ссылается на неизвестного персонажа.");
            }
            else if (c.Type is "npcHasMemory" or "npcBelieves" or "npcNotBelieves")
            {
                if (!string.IsNullOrEmpty(c.SecondaryId) && !characters.ContainsKey(c.SecondaryId))
                    Error(path, $"«{ownerName}»: условие памяти/убеждения ссылается на неизвестного персонажа «{c.SecondaryId}».");
            }
            else if (c.Type is "settlementHasVacancy" or "settlementNeedBelow")
            {
                if (string.IsNullOrEmpty(c.TargetId) || !settlementIds.Contains(c.TargetId))
                    Error(path, $"«{ownerName}»: условие ссылается на неизвестное поселение.");
            }
            else if (c.Type is "spawnSourceActive" or "spawnSourceCleared")
            {
                if (string.IsNullOrEmpty(c.TargetId) || !spawnSourceIds.Contains(c.TargetId))
                    Error(path, $"«{ownerName}»: условие ссылается на неизвестный источник спавна.");
            }
        }

        void CheckEffect(QuestEffect eff, string path, string ownerName)
        {
            if (GameWorld.UnsupportedQuestEffects.Contains(eff.Type))
                Warn(path, $"«{ownerName}»: эффект '{eff.Type}' пока не работает: в игре он ничего не сделает.", "quest.effect.unsupported");
            switch (eff.Type)
            {
                case "set_weather" when eff.TargetId is not ("rain" or "clear" or "auto"):
                    Error(path, $"«{ownerName}»: погода бывает rain (дождь), clear (ясно) или auto (сама по себе), а не «{eff.TargetId}».");
                    break;
                case "grant_item" or "remove_item":
                    if (!items.ContainsKey(eff.TargetId)) Error(path, $"«{ownerName}»: эффект '{eff.Type}' ссылается на неизвестный предмет «{eff.TargetId}».");
                    break;
                case "start_quest" or "offer_quest" or "complete_quest" or "fail_quest" or "advance_quest_step":
                    if (!questIds.Contains(eff.TargetId)) Error(path, $"«{ownerName}»: эффект '{eff.Type}' ссылается на неизвестный квест «{eff.TargetId}».");
                    else if (eff.Type == "advance_quest_step" && !string.IsNullOrEmpty(eff.Value))
                    {
                        var tq = p.Quests.First(x => x.Id == eff.TargetId);
                        if (tq.Steps.All(s => s.Id != eff.Value))
                            Error(path, $"«{ownerName}»: эффект '{eff.Type}' ссылается на несуществующий шаг «{eff.Value}».");
                    }
                    break;
                case "spawn_npc" or "despawn_npc" or "kill_npc" or "change_relationship" or "trigger_quarrel" or "reconcile_npcs" or "change_npc_goal" or "record_npc_memory":
                    if (!characters.ContainsKey(eff.TargetId)) Error(path, $"«{ownerName}»: эффект '{eff.Type}' ссылается на неизвестного персонажа «{eff.TargetId}».");
                    break;
                case "start_dialogue":
                    if (!dialogueIds.Contains(eff.TargetId)) Error(path, $"«{ownerName}»: эффект 'start_dialogue' ссылается на неизвестный диалог «{eff.TargetId}».");
                    break;
                case "follow_hero" or "hunt_hero" when !characters.ContainsKey(eff.TargetId): Error(path, $"«{ownerName}»: эффект '{eff.Type}' ссылается на неизвестного персонажа «{eff.TargetId}»."); break;
                case "play_scene" when !sceneIds.Contains(eff.TargetId): Error(path, $"«{ownerName}»: сцены «{eff.TargetId}» нет."); break;
                case "hunt_hero" when !string.IsNullOrEmpty(eff.SecondaryId) && !sceneIds.Contains(eff.SecondaryId): Error(path, $"«{ownerName}»: сцены «{eff.SecondaryId}» нет."); break;
                case "open_vacancy" or "assign_vacancy" or "change_settlement_metric":
                    if (!settlementIds.Contains(eff.TargetId)) Error(path, $"«{ownerName}»: эффект '{eff.Type}' ссылается на неизвестное поселение «{eff.TargetId}».");
                    break;
                case "enable_spawn_source" or "disable_spawn_source":
                    if (!spawnSourceIds.Contains(eff.TargetId)) Error(path, $"«{ownerName}»: эффект '{eff.Type}' ссылается на неизвестный источник спавна «{eff.TargetId}».");
                    break;
                case "change_zone_danger":
                    if (!zoneIds.Contains(eff.TargetId)) Error(path, $"«{ownerName}»: эффект '{eff.Type}' ссылается на неизвестную зону «{eff.TargetId}».");
                    break;
            }
            if (eff.NotificationPolicy == "on_region_entry" && (string.IsNullOrEmpty(eff.DiscoveryZoneId) || !zoneIds.Contains(eff.DiscoveryZoneId)))
                Error(path, $"«{ownerName}»: политика 'on_region_entry' требует существующую зону discoveryZoneId.");
            if (eff.NotificationPolicy == "on_message" && (string.IsNullOrEmpty(eff.DiscoveryItemId) || !items.ContainsKey(eff.DiscoveryItemId)))
                Error(path, $"«{ownerName}»: политика 'on_message' требует существующий предмет discoveryItemId.");
        }

        void CheckDeadline(QuestDeadline dl, string path, string ownerName, HashSet<string> stepIds, HashSet<string> outcomeIds)
        {
            if (dl.Outcome is "alternate_path" or "skip_step")
            {
                if (string.IsNullOrEmpty(dl.TargetStepId) || !stepIds.Contains(dl.TargetStepId))
                    Error(path + ".targetStepId", $"«{ownerName}»: просрочка '{dl.Outcome}' ведёт на несуществующий шаг «{dl.TargetStepId}».", "quest.deadline.step_missing");
            }
            if (!string.IsNullOrEmpty(dl.OutcomeId) && !outcomeIds.Contains(dl.OutcomeId))
                Error(path + ".outcomeId", $"«{ownerName}»: просрочка ссылается на неизвестный исход «{dl.OutcomeId}».", "quest.deadline.outcome_missing");
            foreach (var rItem in dl.AlternateRewardItemIds)
                ItemRef(path + ".alternateRewardItemIds", rItem);
            for (var i = 0; i < dl.Effects.Count; i++)
                CheckEffect(dl.Effects[i], $"{path}.effects[{i}]", ownerName);
        }

        var allPolicies = new List<(string QuestId, QuestDependencyPolicy Policy, HashSet<string> RequiredDone)>();
        var lethalTargets = new List<(string QuestId, string TargetId, string SourcePath, HashSet<string> RequiredDone)>();

        foreach (var q in p.Quests)
        {
            var path = $"quests[{q.Id}]";
            if (!characters.ContainsKey(q.GiverCharacterId)) Error(path + ".giverCharacterId", $"Квест «{q.Name}»: квестодатель не существует.");
            else if (!placedCharacters.Contains(q.GiverCharacterId)) Error(path + ".giverCharacterId", $"Квест «{q.Name}»: квестодатель «{characters[q.GiverCharacterId].Name}» не поставлен на карту (NPC со ссылкой на персонажа).");

            var requiredDone = q.Conditions.Where(c => c.Type == "questCompleted" && !string.IsNullOrEmpty(c.TargetId)).Select(c => c.TargetId!).ToHashSet(StringComparer.Ordinal);
            var stepIds = q.Steps.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
            var outcomeIds = q.Outcomes.Select(o => o.Id).ToHashSet(StringComparer.Ordinal);

            if (q.Steps.Count != stepIds.Count)
                Error(path + ".steps", $"Квест «{q.Name}»: дублируются ID шагов.", "quest.step.duplicate");

            foreach (var step in q.Steps)
            {
                foreach (var target in new[] { step.NextStepId, step.FailureStepId }.OfType<string>().Where(x => x.Length > 0))
                    if (!stepIds.Contains(target)) Error($"{path}.steps[{step.Id}]", $"Квест «{q.Name}»: этап «{step.Title}» ведёт на несуществующий этап.", "quest.step.missing");
                if (!string.IsNullOrEmpty(step.OutcomeId) && !outcomeIds.Contains(step.OutcomeId))
                    Error($"{path}.steps[{step.Id}].outcomeId", $"Квест «{q.Name}»: этап «{step.Title}» ссылается на несуществующий исход «{step.OutcomeId}».");
                if (step.Deadline is not null)
                    CheckDeadline(step.Deadline, $"{path}.steps[{step.Id}].deadline", q.Name, stepIds, outcomeIds);

                var trIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var tr in step.Transitions)
                {
                    var trPath = $"{path}.steps[{step.Id}].transitions[{tr.Id}]";
                    if (!trIds.Add(tr.Id)) Error(trPath, $"Квест «{q.Name}»: дублируется переход «{tr.Id}».", "quest.transition.duplicate");
                    if (string.IsNullOrEmpty(tr.TargetStepId) && string.IsNullOrEmpty(tr.OutcomeId) && string.IsNullOrEmpty(tr.TerminalStatus))
                        Error(trPath, $"Квест «{q.Name}»: переход «{tr.Id}» не указывает ни шаг, ни финал.", "quest.transition.no_target");
                    if (!string.IsNullOrEmpty(tr.TargetStepId) && !stepIds.Contains(tr.TargetStepId))
                        Error(trPath, $"Квест «{q.Name}»: переход «{tr.Id}» ведёт на несуществующий этап «{tr.TargetStepId}».", "quest.step.missing");
                    if (!string.IsNullOrEmpty(tr.OutcomeId) && !outcomeIds.Contains(tr.OutcomeId))
                        Error(trPath, $"Квест «{q.Name}»: переход «{tr.Id}» ссылается на несуществующий исход «{tr.OutcomeId}».", "quest.outcome.missing");
                    foreach (var cond in tr.Conditions)
                        CheckCondition(cond, trPath + ".conditions", q.Name);
                    for (var i = 0; i < tr.Effects.Count; i++)
                    {
                        CheckEffect(tr.Effects[i], $"{trPath}.effects[{i}]", q.Name);
                        if (tr.Effects[i].Type == "kill_npc") lethalTargets.Add((q.Id, tr.Effects[i].TargetId, trPath, requiredDone));
                    }
                }
                for (var i = 0; i < step.OnEnterEffects.Count; i++)
                {
                    CheckEffect(step.OnEnterEffects[i], $"{path}.steps[{step.Id}].onEnterEffects[{i}]", q.Name);
                    if (step.OnEnterEffects[i].Type == "kill_npc") lethalTargets.Add((q.Id, step.OnEnterEffects[i].TargetId, $"{path}.steps[{step.Id}]", requiredDone));
                }
                for (var i = 0; i < step.OnCompleteEffects.Count; i++)
                {
                    CheckEffect(step.OnCompleteEffects[i], $"{path}.steps[{step.Id}].onCompleteEffects[{i}]", q.Name);
                    if (step.OnCompleteEffects[i].Type == "kill_npc") lethalTargets.Add((q.Id, step.OnCompleteEffects[i].TargetId, $"{path}.steps[{step.Id}]", requiredDone));
                }
            }

            // Reachability and unguarded cycle check for multi-step quests (P2-008 / STORY-08)
            if (q.Steps.Count > 1 && q.Steps.Count == stepIds.Count)
            {
                var stepMap = q.Steps.ToDictionary(s => s.Id, StringComparer.Ordinal);
                var reachable = new HashSet<string>(StringComparer.Ordinal);
                var queue = new Queue<string>();
                void Enqueue(string? sId)
                {
                    if (!string.IsNullOrEmpty(sId) && stepMap.ContainsKey(sId) && reachable.Add(sId))
                        queue.Enqueue(sId);
                }
                Enqueue(q.Steps[0].Id);
                foreach (var dep in q.Dependencies) Enqueue(dep.AlternateStepId);
                if (q.Deadline is not null) Enqueue(q.Deadline.TargetStepId);

                while (queue.Count > 0)
                {
                    var curId = queue.Dequeue();
                    var cur = stepMap[curId];
                    var idx = q.Steps.FindIndex(x => x.Id == curId);
                    Enqueue(cur.NextStepId);
                    Enqueue(cur.FailureStepId);
                    if (cur.Deadline is not null) Enqueue(cur.Deadline.TargetStepId);
                    foreach (var tr in cur.Transitions) Enqueue(tr.TargetStepId);
                    if (string.IsNullOrEmpty(cur.NextStepId) && cur.Transitions.Count == 0 && cur.IsTerminal != true && string.IsNullOrEmpty(cur.OutcomeId) && string.IsNullOrEmpty(cur.TerminalStatus) && idx + 1 < q.Steps.Count)
                        Enqueue(q.Steps[idx + 1].Id);
                }
                foreach (var step in q.Steps)
                    if (!reachable.Contains(step.Id))
                        Error($"{path}.steps[{step.Id}]", $"Квест «{q.Name}»: этап «{step.Title}» ({step.Id}) недостижим из начального шага.", "quest.step.unreachable");

                foreach (var startStep in q.Steps)
                {
                    var visited = new HashSet<string>(StringComparer.Ordinal);
                    var cur = startStep.Id;
                    while (!string.IsNullOrEmpty(cur) && stepMap.TryGetValue(cur, out var st))
                    {
                        if (!visited.Add(cur))
                        {
                            if (cur == startStep.Id)
                                Error($"{path}.steps[{startStep.Id}]", $"Квест «{q.Name}»: бесконечный цикл переходов в этапе «{startStep.Title}».", "quest.step.cycle");
                            break;
                        }
                        var instant = st.Transitions.FirstOrDefault(t => t.RequireObjectives == false && t.Conditions.Count == 0 && !string.IsNullOrEmpty(t.TargetStepId));
                        cur = instant?.TargetStepId ?? (st.Transitions.Count == 0 ? st.NextStepId : null);
                    }
                }
            }

            foreach (var t in q.Triggers)
            {
                var badTrigger = t.Type switch
                {
                    "talk" or "defeat" => !characters.ContainsKey(t.TargetId),
                    "enterZone" or "zoneEnter" => !zoneIds.Contains(t.TargetId),
                    "useItem" or "itemAcquire" => !items.ContainsKey(t.TargetId),
                    "inspect" => !placementIds.Contains(t.TargetId) && !zoneIds.Contains(t.TargetId) && !interactionIds.Contains(t.TargetId),
                    "interaction" => !interactionIds.Contains(t.TargetId),
                    "worldEvent" or "clockTick" => string.IsNullOrEmpty(t.TargetId),
                    _ => true
                };
                if (badTrigger) Error($"{path}.triggers", $"Квест «{q.Name}»: запуск ссылается на отсутствующую цель «{t.TargetId}».");
                if (GameWorld.UnsupportedQuestTriggers.Contains(t.Type))
                    Warn($"{path}.triggers", $"Квест «{q.Name}»: запуск '{t.Type}' пока не работает: так квест не начнётся.", "quest.trigger.unsupported");
            }
            foreach (var c in q.Conditions) CheckCondition(c, $"{path}.conditions", q.Name);
            foreach (var rc in q.RevealConditions) CheckCondition(rc, $"{path}.revealConditions", q.Name);

            foreach (var o in q.Steps.SelectMany(s => s.Objectives).Where(o => o.Type is "enterZone" or "discoverZone" or "inspect" or "interact" or "useItem" or "payGold" or "deliver" or "choice" or "reachMarker"))
            {
                var bad = o.Type switch
                {
                    "enterZone" or "discoverZone" => !zoneIds.Contains(o.TargetId),
                    "inspect" or "interact" => !placementIds.Contains(o.TargetId) && !zoneIds.Contains(o.TargetId) && !interactionIds.Contains(o.TargetId) && !characters.ContainsKey(o.TargetId),
                    "payGold" => !placedCharacters.Contains(o.TargetId),
                    "choice" => string.IsNullOrEmpty(o.TargetId),
                    "reachMarker" => !zoneIds.Contains(o.TargetId) && !placementIds.Contains(o.TargetId) && (o.TargetX is null || o.TargetZ is null),
                    _ => !items.ContainsKey(o.TargetId)
                };
                if (bad) Error($"{path}.objectives[{o.Id}]", $"Квест «{q.Name}»: цель «{o.Text}» ссылается на отсутствующую цель.");
            }
            foreach (var o in q.Objectives.Concat(q.Steps.SelectMany(s => s.Objectives)))
            {
                var at = $"{path}.objectives[{o.Id}]";
                if (o.Type == "escort" && (o.TargetX is null || o.TargetZ is null)) Error(at, $"Квест «{q.Name}»: у цели «{o.Text}» не сказано, куда вести.", "quest.objective.escort_where");
                switch (o.Type)
                {
                    case "talk" or "defeat" or "kill" or "escort" when !characters.ContainsKey(o.TargetId) && !(o.Type == "kill" && o.TargetId.StartsWith(GameWorld.KindTarget, StringComparison.Ordinal) && characters.Values.Any(c => Library.Beasts.BeastOf(c.MotionSet) is { } b && GameWorld.KindTarget + Library.Beasts.KindOf(b) == o.TargetId)): Error(at, $"Квест «{q.Name}»: персонаж «{o.TargetId}» не существует."); break;
                    case "talk" when !placedCharacters.Contains(o.TargetId): Error(at, $"Квест «{q.Name}»: с «{characters[o.TargetId].Name}» не поговорить — его нет на карте."); break;
                    case "winArena" when !arenas.ContainsKey(o.TargetId): Error(at, $"Квест «{q.Name}»: арена «{o.TargetId}» не существует."); break;
                    case "winArena" when !placedArenas.Contains(o.TargetId): Error(at, $"Квест «{q.Name}»: арена «{arenas[o.TargetId].Name}» не поставлена на карту."); break;
                    case "collect" when !items.ContainsKey(o.TargetId): Error(at, $"Квест «{q.Name}»: предмет «{o.TargetId}» не существует."); break;
                }
                if (o.Type is "defeat" or "kill" && characters.ContainsKey(o.TargetId))
                    lethalTargets.Add((q.Id, o.TargetId, at, requiredDone));
            }

            foreach (var dep in q.Dependencies)
            {
                var depPath = $"{path}.dependencies[{dep.Id}]";
                var okTarget = dep.TargetKind switch
                {
                    "character" or "npc" => characters.ContainsKey(dep.TargetId),
                    "zone" or "settlement" => zoneIds.Contains(dep.TargetId),
                    "placement" or "object" => placementIds.Contains(dep.TargetId),
                    _ => false
                };
                if (!okTarget) Error(depPath, $"Квест «{q.Name}»: зависимость «{dep.Id}» ссылается на несуществующий объект «{dep.TargetId}».", "quest.dependency.target_missing");
                if (dep.Policy == "alternate_path" && (string.IsNullOrEmpty(dep.AlternateStepId) || !stepIds.Contains(dep.AlternateStepId)))
                    Error(depPath + ".alternateStepId", $"Квест «{q.Name}»: политика 'alternate_path' требует существующий шаг alternateStepId.", "quest.dependency.alternate_missing");
                if (dep.Scope == "until_step" && (string.IsNullOrEmpty(dep.UntilStepId) || !stepIds.Contains(dep.UntilStepId)))
                    Error(depPath + ".untilStepId", $"Квест «{q.Name}»: область 'until_step' требует существующий шаг untilStepId.", "quest.dependency.until_missing");
                if (dep.NotificationPolicy == "on_region_entry" && (string.IsNullOrEmpty(dep.DiscoveryZoneId) || !zoneIds.Contains(dep.DiscoveryZoneId)))
                    Error(depPath + ".discoveryZoneId", $"Квест «{q.Name}»: политика 'on_region_entry' требует существующую зону discoveryZoneId.", "quest.dependency.zone_missing");
                if (dep.NotificationPolicy == "on_message" && (string.IsNullOrEmpty(dep.DiscoveryItemId) || !items.ContainsKey(dep.DiscoveryItemId)))
                    Error(depPath + ".discoveryItemId", $"Квест «{q.Name}»: политика 'on_message' требует существующий предмет discoveryItemId.", "quest.dependency.item_missing");
                allPolicies.Add((q.Id, dep, requiredDone));
            }

            if (q.Deadline is not null)
                CheckDeadline(q.Deadline, path + ".deadline", q.Name, stepIds, outcomeIds);

            foreach (var outDef in q.Outcomes)
            {
                var outPath = $"{path}.outcomes[{outDef.Id}]";
                foreach (var rItem in outDef.RewardItemIds) ItemRef(outPath + ".rewardItemIds", rItem);
                for (var i = 0; i < outDef.Effects.Count; i++)
                {
                    CheckEffect(outDef.Effects[i], $"{outPath}.effects[{i}]", q.Name);
                    if (outDef.Effects[i].Type == "kill_npc") lethalTargets.Add((q.Id, outDef.Effects[i].TargetId, outPath, requiredDone));
                }
            }
            for (var i = 0; i < q.CompletionEffects.Count; i++)
            {
                CheckEffect(q.CompletionEffects[i], $"{path}.completionEffects[{i}]", q.Name);
                if (q.CompletionEffects[i].Type == "kill_npc") lethalTargets.Add((q.Id, q.CompletionEffects[i].TargetId, path, requiredDone));
            }
            foreach (var item in q.RewardItemIds) ItemRef(path + ".rewardItemIds", item);
        }

        // Cross-quest & intra-quest Story Dependency Policy Conflict Check (ADR-P2-01 / P2-008)
        static bool CanCoexist(string qA, HashSet<string> reqA, string qB, HashSet<string> reqB) =>
            qA == qB || (!reqA.Contains(qB) && !reqB.Contains(qA));

        for (var i = 0; i < allPolicies.Count; i++)
        {
            var (qA, depA, reqA) = allPolicies[i];
            var kindA = depA.TargetKind is "character" or "npc" ? "character" : depA.TargetKind;
            for (var j = i + 1; j < allPolicies.Count; j++)
            {
                var (qB, depB, reqB) = allPolicies[j];
                var kindB = depB.TargetKind is "character" or "npc" ? "character" : depB.TargetKind;
                if (kindA == kindB && depA.TargetId == depB.TargetId && depA.Policy != depB.Policy && CanCoexist(qA, reqA, qB, reqB))
                {
                    if (depA.Policy == "protected" || depB.Policy == "protected")
                        Error($"quests[{qA}].dependencies[{depA.Id}]",
                            $"Конфликт политик сюжетной зависимости для «{depA.TargetId}»: квест «{qA}» требует '{depA.Policy}', а квест «{qB}» — '{depB.Policy}'.",
                            "quest.dependency.conflict");
                }
            }
            if (depA.Policy == "protected" && kindA == "character")
            {
                foreach (var (lethalQ, targetId, srcPath, lethalReq) in lethalTargets)
                {
                    if (targetId == depA.TargetId && CanCoexist(qA, reqA, lethalQ, lethalReq) && (qA != lethalQ || depA.Scope != "until_step"))
                        Error($"quests[{qA}].dependencies[{depA.Id}]",
                            $"Конфликт сюжетной защиты NPC «{depA.TargetId}»: квест «{qA}» защищает персонажа (protected), но '{srcPath}' требует его гибели.",
                            "quest.dependency.conflict");
                }
            }
        }

        // Validate QuestInteractions (P2-003)
        foreach (var inter in p.QuestInteractions)
        {
            var iPath = $"questInteractions[{inter.Id}]";
            var okTarget = inter.TriggerType switch
            {
                "zone_inspect" or "zone_enter" or "marker_reached" => zoneIds.Contains(inter.TargetId),
                "object_interact" => placementIds.Contains(inter.TargetId) || zoneIds.Contains(inter.TargetId),
                "item_use" => items.ContainsKey(inter.TargetId),
                "npc_interact" => characters.ContainsKey(inter.TargetId),
                _ => false
            };
            if (!okTarget) Error(iPath + ".targetId", $"Взаимодействие «{inter.Name}» ссылается на отсутствующий объект «{inter.TargetId}».");
            if (!string.IsNullOrEmpty(inter.LinkedQuestId))
            {
                var lq = p.Quests.FirstOrDefault(x => x.Id == inter.LinkedQuestId);
                if (lq is null) Error(iPath + ".linkedQuestId", $"Взаимодействие «{inter.Name}» ссылается на неизвестный квест «{inter.LinkedQuestId}».");
                else if (!string.IsNullOrEmpty(inter.LinkedStepId) && lq.Steps.All(s => s.Id != inter.LinkedStepId))
                    Error(iPath + ".linkedStepId", $"Взаимодействие «{inter.Name}» ссылается на неизвестный этап «{inter.LinkedStepId}».");
            }
            foreach (var c in inter.Conditions) CheckCondition(c, iPath + ".conditions", inter.Name);
            foreach (var ch in inter.Choices)
            {
                var cPath = $"{iPath}.choices[{ch.Id}]";
                foreach (var c in ch.Conditions) CheckCondition(c, cPath + ".conditions", inter.Name);
                for (var i = 0; i < ch.Effects.Count; i++) CheckEffect(ch.Effects[i], $"{cPath}.effects[{i}]", inter.Name);
            }
        }

        // Validate DynamicQuestTemplates (ADR-P2-05 / P2-011)
        var allowedTokens = new HashSet<string>(StringComparer.Ordinal) { "subject", "zone", "giver", "item", "count", "character" };
        void CheckPlaceholders(string text, string path, DynamicQuestTemplate tpl)
        {
            var pos = 0;
            while ((pos = text.IndexOf('{', pos)) >= 0)
            {
                var end = text.IndexOf('}', pos + 1);
                if (end < 0) { Error(path, $"Шаблон «{tpl.Name}»: незакрытая скобка параметра.", "dynamic_template.placeholder"); break; }
                var token = text[(pos + 1)..end];
                if (!allowedTokens.Contains(token))
                    Error(path, $"Шаблон «{tpl.Name}»: неизвестный параметр '{{{token}}}'.", "dynamic_template.placeholder");
                pos = end + 1;
            }
        }
        foreach (var tpl in p.DynamicQuestTemplates)
        {
            var tPath = $"dynamicQuestTemplates[{tpl.Id}]";
            if (!string.IsNullOrEmpty(tpl.GiverCharacterId) && !characters.ContainsKey(tpl.GiverCharacterId))
                Error(tPath + ".giverCharacterId", $"Шаблон «{tpl.Name}»: квестодатель «{tpl.GiverCharacterId}» не существует.");
            if (!string.IsNullOrEmpty(tpl.TargetZoneId) && !zoneIds.Contains(tpl.TargetZoneId))
                Error(tPath + ".targetZoneId", $"Шаблон «{tpl.Name}»: зона «{tpl.TargetZoneId}» не существует.");
            if (!string.IsNullOrEmpty(tpl.TargetItemId) && !items.ContainsKey(tpl.TargetItemId))
                Error(tPath + ".targetItemId", $"Шаблон «{tpl.Name}»: предмет «{tpl.TargetItemId}» не существует.");
            if (!string.IsNullOrEmpty(tpl.TargetCharacterId) && !characters.ContainsKey(tpl.TargetCharacterId))
                Error(tPath + ".targetCharacterId", $"Шаблон «{tpl.Name}»: персонаж «{tpl.TargetCharacterId}» не существует.");
            foreach (var rItem in tpl.RewardItemIds) ItemRef(tPath + ".rewardItemIds", rItem);
            foreach (var c in tpl.Conditions) CheckCondition(c, tPath + ".conditions", tpl.Name);
            CheckPlaceholders(tpl.TitleTemplate, tPath + ".titleTemplate", tpl);
            CheckPlaceholders(tpl.OfferTextTemplate, tPath + ".offerTextTemplate", tpl);
            CheckPlaceholders(tpl.ProgressTextTemplate, tPath + ".progressTextTemplate", tpl);
            CheckPlaceholders(tpl.CompleteTextTemplate, tPath + ".completeTextTemplate", tpl);
        }

        // Validate NpcArchetypes (P3-002 / P3-007)
        foreach (var arch in p.NpcArchetypes)
        {
            var aPath = $"npcArchetypes[{arch.Id}]";
            foreach (var sched in arch.DefaultSchedule)
            {
                if (sched.StartHour is < 0 or > 23 || sched.EndHour is < 0 or > 24)
                    Error($"{aPath}.defaultSchedule[{sched.Id}]", $"Архетип «{arch.Name}»: некорректные часы расписания.", "npc.schedule.hours");
                if (sched.TargetPlacementId is { Length: > 0 } tp && !placementIds.Contains(tp))
                    Error($"{aPath}.defaultSchedule[{sched.Id}].targetPlacementId", $"Архетип «{arch.Name}»: объект расписания «{tp}» не найден.", "npc.schedule.target_missing");
                if (sched.TargetZoneId is { Length: > 0 } tz && !zoneIds.Contains(tz))
                    Error($"{aPath}.defaultSchedule[{sched.Id}].targetZoneId", $"Архетип «{arch.Name}»: зона расписания «{tz}» не найдена.", "npc.schedule.zone_missing");
            }
        }

        foreach (var told in p.Scenes)
        {
            foreach (var line in told.Lines) if (!string.IsNullOrEmpty(line.SpeakerCharacterId) && !characters.ContainsKey(line.SpeakerCharacterId)) Error($"scenes[{told.Id}]", $"Сцена «{told.Name}»: говорит неизвестный персонаж «{line.SpeakerCharacterId}».");
            for (var i = 0; i < told.EndEffects.Count; i++) CheckEffect(told.EndEffects[i], $"scenes[{told.Id}].endEffects[{i}]", told.Name);
        }
        foreach (var home in p.Placements) if (home.Overrides?.Presence is { } lives) foreach (var place in lives.Places) foreach (var c in place.Conditions) CheckCondition(c, $"placements[{home.Id}].presence", home.Name ?? home.Id);
        // Validate Dialogues (P3-004 / P3-005 / DLG-01..DLG-06)
        var allowedDialogueTokens = new HashSet<string>(StringComparer.Ordinal)
        {
            "speaker.name", "player.name", "relationship.greeting", "rumor.subject", "rumor.when",
            "shop.next_open_time", "settlement.needed_job", "world.hour", "world.day", "settlement.name", "npc.role", "npc.job"
        };
        void CheckDialogueTemplate(string text, string path, string dlgName)
        {
            var pos = 0;
            while ((pos = text.IndexOf('{', pos)) >= 0)
            {
                var end = text.IndexOf('}', pos + 1);
                if (end < 0) { Error(path, $"Диалог «{dlgName}»: незакрытая скобка шаблона.", "dialogue.template.invalid"); break; }
                var token = text[(pos + 1)..end];
                if (!allowedDialogueTokens.Contains(token))
                    Error(path, $"Диалог «{dlgName}»: неизвестный токен шаблона '{{{token}}}'.", "dialogue.template.invalid");
                pos = end + 1;
            }
        }
        foreach (var dlg in p.Dialogues)
        {
            var dPath = $"dialogues[{dlg.Id}]";
            if (!string.IsNullOrEmpty(dlg.NpcCharacterId) && !characters.ContainsKey(dlg.NpcCharacterId))
                Error(dPath + ".npcCharacterId", $"Диалог «{dlg.Name}»: персонаж «{dlg.NpcCharacterId}» не существует.", "dialogue.npc.missing");
            if (dlg.Nodes.Count == 0)
            {
                Error(dPath + ".nodes", $"Диалог «{dlg.Name}» не содержит узлов.", "dialogue.nodes.empty");
                continue;
            }
            var nodeIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var n in dlg.Nodes)
                if (!nodeIds.Add(n.Id))
                    Error($"{dPath}.nodes[{n.Id}]", $"Диалог «{dlg.Name}»: дублируется ID узла «{n.Id}».", "dialogue.node.duplicate");

            if (!nodeIds.Contains(dlg.StartNodeId))
                Error(dPath + ".startNodeId", $"Диалог «{dlg.Name}»: стартовый узел «{dlg.StartNodeId}» не существует.", "dialogue.start.missing");

            foreach (var n in dlg.Nodes)
            {
                var nPath = $"{dPath}.nodes[{n.Id}]";
                CheckDialogueTemplate(n.Text, nPath + ".text", dlg.Name);
                if (!string.IsNullOrEmpty(n.SpeakerCharacterId) && !characters.ContainsKey(n.SpeakerCharacterId))
                    Error(nPath + ".speakerCharacterId", $"Диалог «{dlg.Name}»: в узле «{n.Id}» говорит неизвестный персонаж «{n.SpeakerCharacterId}».", "dialogue.npc.missing");
                if (!string.IsNullOrEmpty(n.NextNodeId) && !nodeIds.Contains(n.NextNodeId))
                    Error(nPath + ".nextNodeId", $"Диалог «{dlg.Name}»: узел «{n.Id}» ведёт на несуществующий узел «{n.NextNodeId}».", "dialogue.node.missing");
                foreach (var cond in n.Conditions)
                    CheckCondition(cond, nPath + ".conditions", dlg.Name);
                for (var i = 0; i < n.OnEnterEffects.Count; i++)
                {
                    CheckEffect(n.OnEnterEffects[i], $"{nPath}.onEnterEffects[{i}]", dlg.Name);
                    if (n.OnEnterEffects[i].Type == "kill_npc") lethalTargets.Add((dlg.Id, n.OnEnterEffects[i].TargetId, nPath, []));
                }

                var choiceIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var ch in n.Choices)
                {
                    var cPath = $"{nPath}.choices[{ch.Id}]";
                    if (!choiceIds.Add(ch.Id))
                        Error(cPath, $"Диалог «{dlg.Name}»: дублируется ответ «{ch.Id}» в узле «{n.Id}».", "dialogue.choice.duplicate");
                    CheckDialogueTemplate(ch.Text, cPath + ".text", dlg.Name);
                    if (!string.IsNullOrEmpty(ch.NextNodeId) && !nodeIds.Contains(ch.NextNodeId))
                        Error(cPath + ".nextNodeId", $"Диалог «{dlg.Name}»: ответ «{ch.Id}» ведёт на несуществующий узел «{ch.NextNodeId}».", "dialogue.node.missing");
                    if (ch.ActionType is "open_mine" or "change_citizenship" or "open_custom_ui")
                        Warn(cPath + ".actionType", $"Диалог «{dlg.Name}»: действие '{ch.ActionType}' относится к будущей фазе и пока не активно в рантайме.", "dialogue.action.pending");
                    foreach (var cond in ch.Conditions)
                        CheckCondition(cond, cPath + ".conditions", dlg.Name);
                    foreach (var vcond in ch.VisibilityConditions)
                        CheckCondition(vcond, cPath + ".visibilityConditions", dlg.Name);
                    for (var i = 0; i < ch.Effects.Count; i++)
                    {
                        CheckEffect(ch.Effects[i], $"{cPath}.effects[{i}]", dlg.Name);
                        if (ch.Effects[i].Type == "kill_npc") lethalTargets.Add((dlg.Id, ch.Effects[i].TargetId, cPath, []));
                    }
                }
            }

            if (nodeIds.Count == dlg.Nodes.Count && nodeIds.Contains(dlg.StartNodeId))
            {
                var nodeMap = dlg.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
                var reachable = new HashSet<string>(StringComparer.Ordinal);
                var queue = new Queue<string>();
                void EnqueueNode(string? id)
                {
                    if (!string.IsNullOrEmpty(id) && nodeMap.ContainsKey(id) && reachable.Add(id))
                        queue.Enqueue(id);
                }
                EnqueueNode(dlg.StartNodeId);
                if (nodeMap[dlg.StartNodeId].Conditions.Count > 0)
                {
                    foreach (var cn in dlg.Nodes.Where(n => n.Conditions.Count > 0))
                        EnqueueNode(cn.Id);
                }
                while (queue.Count > 0)
                {
                    var cur = nodeMap[queue.Dequeue()];
                    EnqueueNode(cur.NextNodeId);
                    foreach (var ch in cur.Choices) EnqueueNode(ch.NextNodeId);
                }
                foreach (var n in dlg.Nodes)
                    if (!reachable.Contains(n.Id))
                        Error($"{dPath}.nodes[{n.Id}]", $"Диалог «{dlg.Name}»: узел «{n.Id}» недостижим из стартового узла.", "dialogue.node.unreachable");

                foreach (var startNode in dlg.Nodes)
                {
                    var visited = new HashSet<string>(StringComparer.Ordinal);
                    var cur = startNode.Id;
                    while (!string.IsNullOrEmpty(cur) && nodeMap.TryGetValue(cur, out var nd))
                    {
                        if (!visited.Add(cur))
                        {
                            if (cur == startNode.Id)
                                Error($"{dPath}.nodes[{startNode.Id}]", $"Диалог «{dlg.Name}»: бесконечный цикл автопереходов без условий в узле «{startNode.Id}».", "dialogue.node.cycle");
                            break;
                        }
                        cur = nd.Choices.Count == 0 && nd.IsTerminal != true && nd.Conditions.Count == 0 ? nd.NextNodeId : null;
                    }
                }
            }
        }

        // Validate Settlements (P3-010)
        foreach (var st in p.Settlements)
        {
            var sPath = $"settlements[{st.Id}]";
            if (!string.IsNullOrEmpty(st.ZoneId) && !zoneIds.Contains(st.ZoneId))
                Error(sPath + ".zoneId", $"Поселение «{st.Name}»: зона «{st.ZoneId}» не существует.", "settlement.zone.missing");
            if (!string.IsNullOrEmpty(st.LeaderCharacterId) && !characters.ContainsKey(st.LeaderCharacterId))
                Error(sPath + ".leaderCharacterId", $"Поселение «{st.Name}»: лидер «{st.LeaderCharacterId}» не существует.", "settlement.leader.missing");
            var vacIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var v in st.Vacancies)
            {
                var vPath = $"{sPath}.vacancies[{v.Id}]";
                if (!vacIds.Add(v.Id))
                    Error(vPath, $"Поселение «{st.Name}»: дублируется вакансия «{v.Id}».", "settlement.vacancy.duplicate");
                if (!string.IsNullOrEmpty(v.WorkplacePlacementId) && !placementIds.Contains(v.WorkplacePlacementId) && !zoneIds.Contains(v.WorkplacePlacementId))
                    Error(vPath + ".workplacePlacementId", $"Поселение «{st.Name}»: рабочее место вакансии «{v.WorkplacePlacementId}» не существует.", "settlement.workplace.missing");
                if (!string.IsNullOrEmpty(v.HolderCharacterId) && !characters.ContainsKey(v.HolderCharacterId))
                    Error(vPath + ".holderCharacterId", $"Поселение «{st.Name}»: занимающий вакансию NPC «{v.HolderCharacterId}» не существует.", "settlement.holder.missing");
                if (!string.IsNullOrEmpty(v.ReplacementArchetypeId) && !archetypeIds.Contains(v.ReplacementArchetypeId))
                    Error(vPath + ".replacementArchetypeId", $"Поселение «{st.Name}»: архетип замены «{v.ReplacementArchetypeId}» не существует.", "settlement.archetype.missing");
            }
        }

        // Validate SpawnSources & Mortality Policy Conflicts (P3-013 / P3-014)
        var protectedNpcIds = allPolicies
            .Where(x => x.Policy.Policy == "protected" && x.Policy.TargetKind is "character" or "npc")
            .Select(x => x.Policy.TargetId)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var c in p.Characters)
        {
            if (protectedNpcIds.Contains(c.Id) && c.MortalityPolicy == "allow_permanent_loss")
                Error($"characters[{c.Id}].mortalityPolicy", $"Конфликт политики смертности NPC «{c.Name}»: персонаж защищён квестом (protected), но его mortalityPolicy = 'allow_permanent_loss'.", "npc.mortality.conflict");
            if (c.AutonomyMode == "ambient")
                Warn($"characters[{c.Id}].autonomyMode", $"Персонаж «{c.Name}»: режим автономности 'ambient' пока не имеет отдельного ИИ толпы и работает как декоративный сценарный режим.", "character.autonomy.ambient_unsupported");
        }
        foreach (var arch in p.NpcArchetypes)
        {
            if (arch.AutonomyMode == "ambient")
                Warn($"npcArchetypes[{arch.Id}].autonomyMode", $"Шаблон NPC «{arch.Name}»: режим автономности 'ambient' пока не имеет отдельного ИИ толпы и работает как декоративный сценарный режим.", "archetype.autonomy.ambient_unsupported");
        }

        foreach (var wall in p.Walls)
            if (wall.Points.Any(at => at.X < 0 || at.Z < 0 || at.X > p.Spaces[0].Width || at.Z > p.Spaces[0].Depth)) Warn($"walls[{wall.Id}].points", $"{TheEnd.Runtime.Library.Walls.KindOf(wall.Kind).Name}: часть стены стоит за краем карты.");
        foreach (var habitat in p.Habitats)
        {
            var at = $"habitats[{habitat.Id}]";
            if (habitat.Range.Count == 0 && habitat.Den.Count == 0) Warn(at + ".range", $"Ареал «{habitat.Name}» ещё не нарисован: в нём никто не появится.");
            if (habitat.Members.Sum(m => m.Count + (m.Young ?? 0)) == 0) Warn(at + ".members", $"В ареале «{habitat.Name}» никто не живёт: добавьте животных.");
            if (habitat.Members.GroupBy(m => m.CharacterId).Any(g => g.Count() > 1)) Error(at + ".members", $"Ареал «{habitat.Name}»: одно животное указано дважды.", "habitat.member.twice");
            foreach (var member in habitat.Members)
                if (!characters.TryGetValue(member.CharacterId, out var lives)) Error(at + ".members", $"Ареал «{habitat.Name}»: персонаж «{member.CharacterId}» не существует.", "habitat.member.missing");
                else if (lives.Role == "player") Error(at + ".members", $"Ареал «{habitat.Name}»: герой не может жить в ареале.", "habitat.member.hero");
        }
        foreach (var sp in p.SpawnSources)
        {
            var spPath = $"spawnSources[{sp.Id}]";
            if (!string.IsNullOrEmpty(sp.ZoneId) && !zoneIds.Contains(sp.ZoneId))
                Error(spPath + ".zoneId", $"Источник спавна «{sp.Name}»: зона «{sp.ZoneId}» не существует.", "spawn.zone.missing");
            if (sp.MaxAlive <= 0 || sp.MinAlive > sp.MaxAlive)
                Error(spPath + ".maxAlive", $"Источник спавна «{sp.Name}»: некорректные лимиты (minAlive={sp.MinAlive}, maxAlive={sp.MaxAlive}).", "spawn.limits.invalid");
            if (sp.Entries.Count == 0)
                Error(spPath + ".entries", $"Источник спавна «{sp.Name}» не содержит ни одного шаблона спавна.", "spawn.entries.empty");
            foreach (var entry in sp.Entries)
            {
                var ePath = $"{spPath}.entries[{entry.Id}]";
                if (entry.Weight <= 0)
                    Error(ePath + ".weight", $"Источник спавна «{sp.Name}»: вес записи «{entry.Id}» должен быть больше 0.", "spawn.entry.weight");
                if (string.IsNullOrEmpty(entry.CharacterId) && string.IsNullOrEmpty(entry.ArchetypeId))
                    Error(ePath, $"Источник спавна «{sp.Name}»: запись «{entry.Id}» не указывает ни characterId, ни archetypeId.", "spawn.entry.empty");
                if (!string.IsNullOrEmpty(entry.CharacterId))
                {
                    if (!characters.TryGetValue(entry.CharacterId, out var ch))
                        Error(ePath + ".characterId", $"Источник спавна «{sp.Name}»: персонаж «{entry.CharacterId}» не существует.", "spawn.entry.character_missing");
                    else
                    {
                        if (protectedNpcIds.Contains(ch.Id) && (sp.MaxAlive > 1 || sp.RespawnPolicy == "timed_respawn"))
                            Error(ePath + ".characterId", $"Источник спавна «{sp.Name}»: сюжетно защищённый персонаж «{ch.Name}» не может спавниться потоком или по таймеру.", "spawn.policy.conflict");
                        if (ch.Role != "hostile" && (ch.MortalityPolicy == "permanent_death" || ch.MortalityPolicy is null) && sp.RespawnPolicy == "timed_respawn" && string.IsNullOrEmpty(entry.ArchetypeId))
                            Error(ePath + ".characterId", $"Источник спавна «{sp.Name}»: постоянный житель «{ch.Name}» (permanent_death) не может воскрешаться с тем же ID через timed_respawn; используйте spawn_replacement или архетип.", "spawn.policy.conflict");
                    }
                }
                if (!string.IsNullOrEmpty(entry.ArchetypeId) && !archetypeIds.Contains(entry.ArchetypeId))
                    Error(ePath + ".archetypeId", $"Источник спавна «{sp.Name}»: архетип «{entry.ArchetypeId}» не существует.", "spawn.entry.archetype_missing");
            }
            foreach (var cond in sp.Conditions)
                CheckCondition(cond, spPath + ".conditions", sp.Name);
        }

        foreach (var z in p.Zones)
        {
            var at = $"zones[{z.Id}]";
            if (z.Shape == "polygon" && z.Points.Count < 3) Error(at, $"Зона «{z.Name}»: у многоугольника меньше трёх точек.");
            if (z.Shape == "circle" && (z.Radius ?? 0) <= 0 || z.Shape == "rect" && ((z.Width ?? 0) <= 0 || (z.Depth ?? 0) <= 0)) Error(at, $"Зона «{z.Name}»: не задан размер.");
            foreach (var quest in new[] { z.RequiredQuestId, z.LaunchQuestId, z.VisibleWhenQuestId }.Concat(z.RandomQuestIds).OfType<string>().Where(x => x.Length > 0))
                if (p.Quests.All(x => x.Id != quest)) Error(at, $"Зона «{z.Name}»: неизвестный квест «{quest}».");
            if (z.RequiredItemId is { Length: > 0 } item && !items.ContainsKey(item)) Error(at, $"Зона «{z.Name}»: неизвестный предмет.");
        }
        foreach (var placement in p.Placements)
            foreach (var thing in placement.Overrides?.Pouch?.Items ?? []) ItemRef($"placements[{placement.Id}].overrides.pouch", thing.ItemId);
        foreach (var placement in p.Placements)
        {
            foreach (var thing in placement.Overrides?.Contents?.Items ?? []) ItemRef($"placements[{placement.Id}].overrides.contents", thing.ItemId);
            foreach (var note in placement.Overrides?.Board?.Notes ?? []) if (note.QuestId is { Length: > 0 } job && p.Quests.All(q => q.Id != job)) Error($"placements[{placement.Id}].overrides.board", $"Записка «{note.Title}»: неизвестный квест «{job}».");
        }
        foreach (var empty in p.Placements.Where(x => x.Overrides?.Pouch is { Items.Count: 0 })) Warn($"placements[{empty.Id}].overrides.pouch", $"Мешочек «{empty.Name ?? empty.Id}» пуст: в игре его не будет.");
        if (p.Gameplay is { } g)
        {
            if (!characters.TryGetValue(g.PlayerCharacterId, out var hero)) Error("gameplay.playerCharacterId", "Персонаж игрока не выбран или удалён.");
            else if (hero.Role != "player") Error("gameplay.playerCharacterId", $"«{hero.Name}» должен иметь роль «игрок».");
            foreach (var item in g.StartingItemIds) ItemRef("gameplay.startingItemIds", item);
        }
        if (!p.Placements.Any(x => x.Kind == "spawn")) Warn("placements", "Нет точки появления героя: герой появится в центре карты.");
        return new() { Errors = errors, Warnings = warnings };
    }

    /// <summary>Who still uses a definition. Removal is refused while anything refers to it.</summary>
    public static List<string> Usages(ProjectDocument p, string id)
    {
        var result = new List<string>();
        foreach (var i in p.Items)
            if (i.LinkedQuestId == id || i.Attacks.Any(a => a.AmmoItemId == id) || i.Composition is { } made && made.Parts.Any(part => part.MaterialId == id)) result.Add("предмет " + i.Name);
        foreach (var c in p.Characters)
            if (c.WeaponItemId == id || c.WornItemIds.Contains(id) || c.LootItemIds.Contains(id) || c.SkillIds.Contains(id) || c.ArchetypeId == id || c.SettlementId == id || c.DialogueIds.Contains(id)) result.Add("персонаж " + c.Name);
        foreach (var dlg in p.Dialogues)
            if (dlg.NpcCharacterId == id || dlg.Nodes.Any(n => n.SpeakerCharacterId == id)) result.Add("диалог " + dlg.Name);
        foreach (var st in p.Settlements)
            if (st.ZoneId == id || st.LeaderCharacterId == id || st.Vacancies.Any(v => v.HolderCharacterId == id || v.ReplacementArchetypeId == id)) result.Add("поселение " + st.Name);
        foreach (var sp in p.SpawnSources)
            if (sp.ZoneId == id || sp.Entries.Any(e => e.CharacterId == id || e.ArchetypeId == id)) result.Add("спавнер " + sp.Name);
        foreach (var h in p.Habitats)
            if (h.Members.Any(m => m.CharacterId == id)) result.Add("ареал " + h.Name);
        foreach (var a in p.Arenas)
            if (a.Waves.Any(w => w.CharacterId == id) || a.MasterId == id || a.RewardItemIds.Contains(id)) result.Add("арена " + a.Name);
        foreach (var q in p.Quests)
            if (q.GiverCharacterId == id || q.Objectives.Concat(q.Steps.SelectMany(s => s.Objectives)).Any(o => o.TargetId == id) || q.RewardItemIds.Contains(id)
                || q.Triggers.Any(t => t.TargetId == id) || q.Conditions.Any(c => c.TargetId == id) || q.Dependencies.Any(d => d.TargetId == id)
                || q.Outcomes.Any(o => o.RewardItemIds.Contains(id))) result.Add("квест " + q.Name);
        foreach (var inter in p.QuestInteractions)
            if (inter.TargetId == id || inter.LinkedQuestId == id) result.Add("взаимодействие " + inter.Name);
        foreach (var tpl in p.DynamicQuestTemplates)
            if (tpl.GiverCharacterId == id || tpl.TargetZoneId == id || tpl.TargetItemId == id || tpl.TargetCharacterId == id || tpl.RewardItemIds.Contains(id))
                result.Add("шаблон квеста " + tpl.Name);
        foreach (var z in p.Zones)
            if (z.RequiredQuestId == id || z.RequiredItemId == id || z.LaunchQuestId == id || z.VisibleWhenQuestId == id || z.RandomQuestIds.Contains(id) || z.ParentZoneId == id) result.Add("зона " + z.Name);
        if (p.Gameplay is { } g && (g.PlayerCharacterId == id || g.StartingItemIds.Contains(id))) result.Add("настройки игрока");
        foreach (var placement in p.Placements)
            if ((placement.Overrides?.Links?.DefinitionId ?? p.Prefabs.SingleOrDefault(x => x.Id == placement.PrefabId)?.Components.Links?.DefinitionId) == id)
                result.Add("объект на карте " + (placement.Name ?? placement.Id));
            else if (placement.Overrides?.Pouch is { } pouch && pouch.Items.Any(thing => thing.ItemId == id))
                result.Add("мешочек на карте " + (placement.Name ?? placement.Id));
            else if (placement.Overrides?.Contents?.Items.Any(thing => thing.ItemId == id) == true || placement.Overrides?.Board?.Notes.Any(note => note.QuestId == id) == true)
                result.Add("вещь на карте " + (placement.Name ?? placement.Id));
        return result;
    }
}
