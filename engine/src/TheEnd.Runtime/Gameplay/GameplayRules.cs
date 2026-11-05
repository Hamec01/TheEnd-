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

        void ItemRef(string path, string id, string? kind = null)
        {
            if (!items.TryGetValue(id, out var item)) Error(path, $"Предмет «{id}» не существует.");
            else if (kind is not null && item.Kind != kind) Error(path, $"«{item.Name}» должен быть типа {kind}.");
        }
        foreach (var item in p.Items)
        {
            if (item.Kind == "weapon" && item.Attack is null) Error($"items[{item.Id}].attack", $"Оружию «{item.Name}» нужны параметры удара.");
            if (item.Kind == "consumable" && (item.Heal ?? 0) <= 0) Warn($"items[{item.Id}].heal", $"«{item.Name}» ничего не восстанавливает.");
            if (!string.IsNullOrEmpty(item.LinkedQuestId) && !questIds.Contains(item.LinkedQuestId))
                Error($"items[{item.Id}].linkedQuestId", $"Квестовый предмет «{item.Name}» ссылается на неизвестный квест «{item.LinkedQuestId}».");
        }
        foreach (var c in p.Characters)
        {
            if (c.WeaponItemId is { Length: > 0 } weapon) ItemRef($"characters[{c.Id}].weaponItemId", weapon, "weapon");
            foreach (var loot in c.LootItemIds) ItemRef($"characters[{c.Id}].lootItemIds", loot);
            foreach (var skill in c.SkillIds)
                if (!p.Skills.Any(s => s.Id == skill)) Error($"characters[{c.Id}].skillIds", $"У «{c.Name}» неизвестное умение «{skill}».");
            if (c.AssetId is { Length: > 0 } asset && !p.Assets.Any(a => a.Id == asset)) Error($"characters[{c.Id}].assetId", $"У «{c.Name}» отсутствует изображение.");
        }
        foreach (var a in p.Arenas)
        {
            foreach (var wave in a.Waves)
                if (!characters.TryGetValue(wave.CharacterId, out var c)) Error($"arenas[{a.Id}].waves", $"Арена «{a.Name}»: персонаж «{wave.CharacterId}» не существует.");
                else if (c.Role != "hostile") Error($"arenas[{a.Id}].waves", $"Арена «{a.Name}»: «{c.Name}» не враг (роль {c.Role}).");
            foreach (var item in a.RewardItemIds) ItemRef($"arenas[{a.Id}].rewardItemIds", item);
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
            else if (!items.ContainsKey(id) && !characters.ContainsKey(id) && !questIds.Contains(id) && !zoneIds.Contains(id) && !interactionIds.Contains(id))
                Error($"placements[{placement.Id}].links", $"Объект «{label}» ссылается на неизвестное определение «{id}».");
        }

        void CheckCondition(QuestCondition c, string path, string ownerName)
        {
            if (c.Type is "questCompleted" or "questNotCompleted" or "questActive" or "questFailed" or "questUnavailable")
            {
                if (string.IsNullOrEmpty(c.TargetId) || !questIds.Contains(c.TargetId))
                    Error(path, $"«{ownerName}»: условие ссылается на неизвестный квест.");
            }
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
            else if (c.Type is "npcAlive" or "npcDead")
            {
                if (string.IsNullOrEmpty(c.TargetId) || !characters.ContainsKey(c.TargetId))
                    Error(path, $"«{ownerName}»: условие ссылается на неизвестного персонажа.");
            }
        }

        void CheckEffect(QuestEffect eff, string path, string ownerName)
        {
            switch (eff.Type)
            {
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
                case "spawn_npc" or "despawn_npc" or "kill_npc":
                    if (!characters.ContainsKey(eff.TargetId)) Error(path, $"«{ownerName}»: эффект '{eff.Type}' ссылается на неизвестного персонажа «{eff.TargetId}».");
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
                switch (o.Type)
                {
                    case "talk" or "defeat" or "kill" or "escort" when !characters.ContainsKey(o.TargetId): Error(at, $"Квест «{q.Name}»: персонаж «{o.TargetId}» не существует."); break;
                    case "talk" when !placedCharacters.Contains(o.TargetId): Error(at, $"Квест «{q.Name}»: с «{characters[o.TargetId].Name}» не поговорить — его нет на карте."); break;
                    case "winArena" when !arenas.ContainsKey(o.TargetId): Error(at, $"Квест «{q.Name}»: арена «{o.TargetId}» не существует."); break;
                    case "winArena" when !placedArenas.Contains(o.TargetId): Error(at, $"Квест «{q.Name}»: арена «{arenas[o.TargetId].Name}» не поставлена на карту."); break;
                    case "collect" when !items.ContainsKey(o.TargetId): Error(at, $"Квест «{q.Name}»: предмет «{o.TargetId}» не существует."); break;
                }
                if (o.Type is "defeat" or "kill")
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

        foreach (var z in p.Zones)
        {
            var at = $"zones[{z.Id}]";
            if (z.Shape == "polygon" && z.Points.Count < 3) Error(at, $"Зона «{z.Name}»: у многоугольника меньше трёх точек.");
            if (z.Shape == "circle" && (z.Radius ?? 0) <= 0 || z.Shape == "rect" && ((z.Width ?? 0) <= 0 || (z.Depth ?? 0) <= 0)) Error(at, $"Зона «{z.Name}»: не задан размер.");
            foreach (var quest in new[] { z.RequiredQuestId, z.LaunchQuestId, z.VisibleWhenQuestId }.Concat(z.RandomQuestIds).OfType<string>().Where(x => x.Length > 0))
                if (p.Quests.All(x => x.Id != quest)) Error(at, $"Зона «{z.Name}»: неизвестный квест «{quest}».");
            if (z.RequiredItemId is { Length: > 0 } item && !items.ContainsKey(item)) Error(at, $"Зона «{z.Name}»: неизвестный предмет.");
        }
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
            if (i.LinkedQuestId == id) result.Add("предмет " + i.Name);
        foreach (var c in p.Characters)
            if (c.WeaponItemId == id || c.LootItemIds.Contains(id) || c.SkillIds.Contains(id)) result.Add("персонаж " + c.Name);
        foreach (var a in p.Arenas)
            if (a.Waves.Any(w => w.CharacterId == id) || a.RewardItemIds.Contains(id)) result.Add("арена " + a.Name);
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
        return result;
    }
}
