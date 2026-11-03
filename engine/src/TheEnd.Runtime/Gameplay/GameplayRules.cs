using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>Reference checks for game content. Drafts may be incomplete; Publish is blocked with path and reason.</summary>
public static class GameplayRules
{
    public static GameplayDiagnostics Diagnose(ProjectDocument p)
    {
        var errors = new List<Diagnostic>(); var warnings = new List<Diagnostic>();
        void Error(string path, string message) => errors.Add(new() { Code = "gameplay.reference", Path = path, Message = message });
        void Warn(string path, string message) => warnings.Add(new() { Code = "gameplay.warning", Path = path, Message = message });
        var items = p.Items.ToDictionary(i => i.Id); var characters = p.Characters.ToDictionary(c => c.Id); var arenas = p.Arenas.ToDictionary(a => a.Id);
        void ItemRef(string path, string id, string? kind = null)
        {
            if (!items.TryGetValue(id, out var item)) Error(path, $"Предмет «{id}» не существует.");
            else if (kind is not null && item.Kind != kind) Error(path, $"«{item.Name}» должен быть типа {kind}.");
        }
        foreach (var item in p.Items)
        {
            if (item.Kind == "weapon" && item.Attack is null) Error($"items[{item.Id}].attack", $"Оружию «{item.Name}» нужны параметры удара.");
            if (item.Kind == "consumable" && (item.Heal ?? 0) <= 0) Warn($"items[{item.Id}].heal", $"«{item.Name}» ничего не восстанавливает.");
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
            else if (!items.ContainsKey(id) && !characters.ContainsKey(id)) Error($"placements[{placement.Id}].links", $"Объект «{label}» ссылается на неизвестное определение «{id}».");
        }
        foreach (var q in p.Quests)
        {
            var path = $"quests[{q.Id}]";
            if (!characters.ContainsKey(q.GiverCharacterId)) Error(path + ".giverCharacterId", $"Квест «{q.Name}»: квестодатель не существует.");
            else if (!placedCharacters.Contains(q.GiverCharacterId)) Error(path + ".giverCharacterId", $"Квест «{q.Name}»: квестодатель «{characters[q.GiverCharacterId].Name}» не поставлен на карту (NPC со ссылкой на персонажа).");
            var placementIds = p.Placements.Select(x => x.Id).ToHashSet();
            var zoneIds = p.Zones.Select(x => x.Id).ToHashSet();
            foreach (var step in q.Steps)
            {
                foreach (var target in new[] { step.NextStepId, step.FailureStepId }.OfType<string>().Where(x => x.Length > 0))
                    if (q.Steps.All(s => s.Id != target)) Error($"{path}.steps[{step.Id}]", $"Квест «{q.Name}»: этап «{step.Title}» ведёт на несуществующий этап.");
            }
            foreach (var t in q.Triggers)
                if (t.Type switch { "talk" or "defeat" => !characters.ContainsKey(t.TargetId), "enterZone" => !zoneIds.Contains(t.TargetId), "useItem" => !items.ContainsKey(t.TargetId), "inspect" => !placementIds.Contains(t.TargetId), _ => true })
                    Error($"{path}.triggers", $"Квест «{q.Name}»: запуск ссылается на отсутствующую цель «{t.TargetId}».");
            foreach (var c in q.Conditions.Where(c => c.Type is "questCompleted" or "questNotCompleted" or "questActive"))
                if (p.Quests.All(x => x.Id != c.TargetId)) Error($"{path}.conditions", $"Квест «{q.Name}»: условие ссылается на неизвестный квест.");
            foreach (var c in q.Conditions.Where(c => c.Type is "hasItem" or "hasNotItem"))
                if (!items.ContainsKey(c.TargetId ?? "")) Error($"{path}.conditions", $"Квест «{q.Name}»: условие ссылается на неизвестный предмет.");
            foreach (var o in q.Steps.SelectMany(s => s.Objectives).Where(o => o.Type is "enterZone" or "inspect" or "useItem" or "payGold" or "deliver"))
            {
                var bad = o.Type switch { "enterZone" => !zoneIds.Contains(o.TargetId), "inspect" => !placementIds.Contains(o.TargetId), "payGold" => !placedCharacters.Contains(o.TargetId), _ => !items.ContainsKey(o.TargetId) };
                if (bad) Error($"{path}.objectives[{o.Id}]", $"Квест «{q.Name}»: цель «{o.Text}» ссылается на отсутствующую цель.");
            }
            foreach (var o in q.Objectives.Concat(q.Steps.SelectMany(s => s.Objectives)))
            {
                var at = $"{path}.objectives[{o.Id}]";
                switch (o.Type)
                {
                    case "talk" or "defeat" when !characters.ContainsKey(o.TargetId): Error(at, $"Квест «{q.Name}»: персонаж «{o.TargetId}» не существует."); break;
                    case "talk" when !placedCharacters.Contains(o.TargetId): Error(at, $"Квест «{q.Name}»: с «{characters[o.TargetId].Name}» не поговорить — его нет на карте."); break;
                    case "winArena" when !arenas.ContainsKey(o.TargetId): Error(at, $"Квест «{q.Name}»: арена «{o.TargetId}» не существует."); break;
                    case "winArena" when !placedArenas.Contains(o.TargetId): Error(at, $"Квест «{q.Name}»: арена «{arenas[o.TargetId].Name}» не поставлена на карту."); break;
                    case "collect" when !items.ContainsKey(o.TargetId): Error(at, $"Квест «{q.Name}»: предмет «{o.TargetId}» не существует."); break;
                }
            }
            foreach (var item in q.RewardItemIds) ItemRef(path + ".rewardItemIds", item);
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
        foreach (var c in p.Characters)
            if (c.WeaponItemId == id || c.LootItemIds.Contains(id) || c.SkillIds.Contains(id)) result.Add("персонаж " + c.Name);
        foreach (var a in p.Arenas)
            if (a.Waves.Any(w => w.CharacterId == id) || a.RewardItemIds.Contains(id)) result.Add("арена " + a.Name);
        foreach (var q in p.Quests)
            if (q.GiverCharacterId == id || q.Objectives.Concat(q.Steps.SelectMany(s => s.Objectives)).Any(o => o.TargetId == id) || q.RewardItemIds.Contains(id)
                || q.Triggers.Any(t => t.TargetId == id) || q.Conditions.Any(c => c.TargetId == id)) result.Add("квест " + q.Name);
        foreach (var z in p.Zones)
            if (z.RequiredQuestId == id || z.RequiredItemId == id || z.LaunchQuestId == id || z.VisibleWhenQuestId == id || z.RandomQuestIds.Contains(id) || z.ParentZoneId == id) result.Add("зона " + z.Name);
        if (p.Gameplay is { } g && (g.PlayerCharacterId == id || g.StartingItemIds.Contains(id))) result.Add("настройки игрока");
        foreach (var placement in p.Placements)
            if ((placement.Overrides?.Links?.DefinitionId ?? p.Prefabs.SingleOrDefault(x => x.Id == placement.PrefabId)?.Components.Links?.DefinitionId) == id)
                result.Add("объект на карте " + (placement.Name ?? placement.Id));
        return result;
    }
}
