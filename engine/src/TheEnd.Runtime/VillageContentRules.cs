using TheEnd.Contracts;

namespace TheEnd.Runtime;

public static class VillageContentRules
{
    private static void Require([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool valid, string error) { if (!valid) throw new InvalidDataException(error); }
    private static void Ids(IEnumerable<string> ids, string label)
    {
        var values = ids.ToArray();
        Require(values.Length <= 500 && values.All(s => !string.IsNullOrWhiteSpace(s) && s.Length <= 120) && values.Distinct().Count() == values.Length, $"{label}: неверные или повторяющиеся ID.");
    }
    public static void Validate(VillageProject p)
    {
        if (p.Content is not { } c) return;
        Require(c.Version == 1 && c.Materials is not null && c.Items is not null && c.Recipes is not null && c.Dialogues is not null && c.Quests is not null && c.Shops is not null, "Повреждён каталог новой игры.");
        Ids(c.Materials!.Select(x => x.Id), "Материалы"); Ids(c.Items!.Select(x => x.Id), "Предметы"); Ids(c.Recipes!.Select(x => x.Id), "Рецепты"); Ids(c.Dialogues!.Select(x => x.Id), "Диалоги"); Ids(c.Quests!.Select(x => x.Id), "Квесты"); Ids(c.Shops!.Select(x => x.Id), "Магазины");
        void Stacks(List<WorldStack> stacks, IEnumerable<string> allowed, string label, bool required = false)
        {
            Require(stacks is not null && (!required || stacks.Count > 0), $"{label}: пустой состав.");
            Ids(stacks!.Select(s => s.Id), label);
            Require(stacks.All(s => s.Quantity is > 0 and <= 1000 && allowed.Contains(s.Id)), $"{label}: неизвестный материал/предмет или количество.");
        }
        var mats = c.Materials.Select(m => m.Id).ToArray(); var items = c.Items.Select(i => i.Id).ToArray();
        foreach (var m in c.Materials) Require(!string.IsNullOrWhiteSpace(m.Name) && !string.IsNullOrWhiteSpace(m.Description) && new[] { m.Hardness, m.Density, m.Durability, m.DamageMultiplier, m.ArmorMultiplier }.All(n => double.IsFinite(n) && n >= 0 && n <= 100), $"{m.Id}: проверьте описание и свойства материала.");
        foreach (var i in c.Items)
        {
            Stacks(i.Composition, mats, i.Name, true);
            Require(i.Slot is "Weapon" or "Body" or "none" && double.IsFinite(i.Damage) && double.IsFinite(i.Armor) && i.Damage is >= 0 and <= 1000 && i.Armor is >= 0 and <= 90 && i.Price is >= 0 and <= 100000, $"{i.Name}: неверные характеристики/слот.");
        }
        foreach (var r in c.Recipes)
        {
            Stacks(r.Inputs, mats, r.Name, true); Stacks(r.OutputMaterials, mats, r.Name); Stacks(r.OutputItems, items, r.Name);
            Require(r.OutputMaterials.Count + r.OutputItems.Count > 0 && r.Gold is >= 0 and <= 10000 && double.IsFinite(r.Seconds) && r.Seconds is >= 1 and <= 300, $"{r.Name}: неверный результат/стоимость/время.");
            foreach (var result in r.OutputItems)
                foreach (var part in c.Items.Single(i => i.Id == result.Id).Composition)
                    Require(r.Inputs.Any(s => s.Id == part.Id && s.Quantity >= part.Quantity * result.Quantity), $"{r.Name}: рецепт не покрывает материальный состав предмета.");
        }
        foreach (var q in c.Quests)
        {
            Require(q.Objectives is { Count: > 0 and <= 30 } && q.RewardGold is >= 0 and <= 10000, $"{q.Title}: неверные цели/награда.");
            Ids(q.Objectives!.Select(o => o.Id), q.Title); Stacks(q.RewardItems, items, q.Title);
            foreach (var o in q.Objectives) Require(o.Count is > 0 and <= 100 && o.Type is "collect_item" or "craft_item" or "survive_battle" && (o.Type == "survive_battle" || items.Contains(o.TargetId)), $"{q.Title}: неподдерживаемая цель {o.Type} или ссылка.");
        }
        foreach (var d in c.Dialogues)
        {
            Ids(d.Nodes.Select(n => n.Id), d.Id); Require(d.Nodes.Any(n => n.Id == d.StartNodeId), $"{d.Id}: отсутствует стартовый узел.");
            foreach (var node in d.Nodes)
            {
                Ids(node.Choices.Select(ch => ch.Id), node.Id);
                foreach (var choice in node.Choices)
                {
                    Require(choice.NextNodeId is null || d.Nodes.Any(n => n.Id == choice.NextNodeId), "Переход диалога ведёт в отсутствующий узел.");
                    foreach (var cond in choice.Conditions) Require(cond.Type is "quest_not_started" or "quest_active" or "quest_completed" or "quest_ready" && c.Quests.Any(q => q.Id == cond.Key), "Неизвестное условие диалога/квест.");
                    foreach (var action in choice.Actions) Require(action.Type is "start_quest" or "complete_quest" && c.Quests.Any(q => q.Id == action.QuestId), "Неизвестное действие диалога/квест.");
                }
            }
        }
        foreach (var shop in c.Shops)
        {
            Stacks(shop.Items, items, shop.Id); Ids(shop.Materials.Select(m => m.Id), shop.Id);
            Require(shop.Materials.All(m => mats.Contains(m.Id) && m.Price is > 0 and <= 10000), "Неверный материал или цена магазина.");
        }
        Require(mats.Contains(c.MineMaterialId) && items.Contains(c.WellItemId) && c.MineCapacity is > 0 and <= 10000 && p.NpcDefinitions.Any(n => n.Id == c.ArenaNpcId), "Не настроены руда, предмет колодца или противник арены.");
        foreach (var n in p.NpcDefinitions)
        {
            Require(n.DialogueId is null || c.Dialogues.Any(d => d.Id == n.DialogueId), $"{n.Name}: нет диалога.");
            Require(n.ShopId is null || c.Shops.Any(s => s.Id == n.ShopId), $"{n.Name}: нет магазина.");
            Require(n.RecipeIds.All(id => c.Recipes.Any(r => r.Id == id)), $"{n.Name}: нет рецепта.");
            Require(double.IsFinite(n.Hp) && n.Hp is > 0 and <= 10000 && double.IsFinite(n.Damage) && n.Damage is >= 0 and <= 1000 && double.IsFinite(n.AggressionRadius) && n.AggressionRadius is >= 0 and <= 30 && double.IsFinite(n.FleeAtHpPercent) && n.FleeAtHpPercent is >= 0 and <= 100, $"{n.Name}: неверные боевые параметры.");
            Require(n.Routine.Count <= 12 && n.Routine.All(r => double.IsFinite(r.Seconds) && r.Seconds is >= 1 and <= 300 && double.IsFinite(r.Offset.X) && double.IsFinite(r.Offset.Z)), $"{n.Name}: неверный распорядок.");
            foreach (var obj in p.Objects.Where(o => o.NpcId == n.Id))
                foreach (var step in n.Routine)
                    Require(VillageProjects.Walkable(p, new(obj.Position.X + step.Offset.X, obj.Position.Z + step.Offset.Z)), $"{n.Name}: точка распорядка «{step.Activity}» на препятствии. Переместите NPC или измените смещение в админке.");
        }
    }
    public static double Damage(VillageProject p, VillageState s) => p.Content is { } c ? c.Items.SingleOrDefault(i => i.Id == s.EquippedWeaponId)?.Damage ?? 0 : VillageInventoryRules.Damage(s);
    public static double Armor(VillageProject p, VillageState s) => p.Content?.Items.SingleOrDefault(i => i.Id == s.EquippedBodyId)?.Armor ?? 0;
}
