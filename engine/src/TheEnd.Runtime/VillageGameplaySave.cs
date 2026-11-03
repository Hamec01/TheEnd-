using TheEnd.Contracts;

namespace TheEnd.Runtime;

public sealed partial class VillageSession
{
    private void RestoreGameplay(VillageState source)
    {
        var c = Project.Content!;
        void Check([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool valid) { if (!valid) throw new InvalidDataException("Сохранение содержит неверные предметы, материалы, квесты, работу или распорядок NPC."); }
        Check(source.Bag is not null && source.Materials is not null && source.Quests is not null && source.Npcs is not null && source.ShopPurchases is not null);
        Check(source.Bag!.Select(e => e.ItemId).Distinct().Count() == source.Bag.Count && source.Bag.All(e => e.Quantity is > 0 and <= 100000 && c.Items.Any(i => i.Id == e.ItemId)));
        Check(source.Materials!.Select(e => e.Id).Distinct().Count() == source.Materials.Count && source.Materials.All(e => e.Quantity is > 0 and <= 100000 && c.Materials.Any(m => m.Id == e.Id)));
        Check(source.EquippedWeaponId is null || c.Items.Any(i => i.Id == source.EquippedWeaponId && i.Slot == "Weapon"));
        Check(source.EquippedBodyId is null || c.Items.Any(i => i.Id == source.EquippedBodyId && i.Slot == "Body"));
        Check(source.Quests!.Select(q => q.Id).Distinct().Count() == source.Quests.Count);
        foreach (var q in source.Quests)
        {
            var definition = c.Quests.SingleOrDefault(d => d.Id == q.Id);
            Check(definition is not null && q.Status is "active" or "completed" && q.Progress is not null);
            Check(q.Progress!.All(kv => definition!.Objectives.Any(o => o.Id == kv.Key && kv.Value >= 0 && kv.Value <= o.Count)));
            if (q.Status == "completed") Check(definition!.Objectives.All(o => q.Progress.GetValueOrDefault(o.Id) == o.Count));
        }
        Check(source.Npcs!.Count == State.Npcs.Count && source.Npcs.Select(n => n.ObjectId).Distinct().Count() == source.Npcs.Count);
        foreach (var n in source.Npcs)
        {
            var obj = Project.Objects.SingleOrDefault(o => o.Id == n.ObjectId); var def = obj is null ? null : Definition(obj);
            Check(def is not null && State.Npcs.Any(a => a.ObjectId == n.ObjectId) && VillageProjects.Walkable(Project, n.Position) && n.Step >= 0 && n.Step < Math.Max(1, def.Routine.Count) && double.IsFinite(n.Remaining) && n.Remaining is >= 0 and <= 300);
        }
        if (source.Craft is { } job)
        {
            var recipe = c.Recipes.SingleOrDefault(r => r.Id == job.RecipeId); var obj = Project.Objects.SingleOrDefault(o => o.Id == job.TargetId);
            Check(recipe is not null && obj is not null && double.IsFinite(job.Remaining) && job.Remaining > 0 && job.Remaining <= recipe.Seconds && (job.Maker == "player" && obj.Kind == "forge" || job.Maker == "npc" && Definition(obj)?.RecipeIds.Contains(job.RecipeId) == true));
        }
        Check(source.ShopPurchases!.All(kv => c.Shops.Any(s => s.Items.Any(i => $"{s.Id}/{i.Id}" == kv.Key && kv.Value >= 0 && kv.Value <= i.Quantity))));
        State.Materials = VillageProjects.Copy(source.Materials); State.Quests = VillageProjects.Copy(source.Quests); State.Npcs = VillageProjects.Copy(source.Npcs);
        State.EquippedBodyId = source.EquippedBodyId; State.WellLooted = source.WellLooted; State.Craft = VillageProjects.Copy(source.Craft); State.ShopPurchases = VillageProjects.Copy(source.ShopPurchases);
    }
}
