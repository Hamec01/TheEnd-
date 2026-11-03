using TheEnd.Contracts;

namespace TheEnd.Runtime;

public sealed partial class VillageSession
{
    private VillageNpcDefinition? Definition(VillagePlacement obj) => Project.NpcDefinitions.SingleOrDefault(n => n.Id == obj.NpcId);
    private WorldPoint ActorPosition(VillagePlacement obj) => State.Npcs.SingleOrDefault(n => n.ObjectId == obj.Id)?.Position ?? obj.Position;
    private static void AddStack(List<WorldStack> list, string id, int count)
    {
        var entry = list.SingleOrDefault(s => s.Id == id);
        if (entry is null) list.Add(new() { Id = id, Quantity = count }); else entry.Quantity += count;
    }
    private void AddItem(string id, int count = 1)
    {
        for (var i = 0; i < count; i++) VillageInventoryRules.Add(State, id);
    }
    private bool HasItem(string id) => State.EquippedWeaponId == id || State.EquippedBodyId == id || State.Bag.Any(e => e.ItemId == id && e.Quantity > 0);
    private bool Ready(WorldQuest q, WorldQuestState run) => q.Objectives.All(o => run.Progress.GetValueOrDefault(o.Id) >= o.Count && (o.Type != "collect_item" || State.Bag.Any(e => e.ItemId == o.TargetId && e.Quantity >= o.Count)));
    private void QuestEvent(string type, string target)
    {
        foreach (var run in State.Quests.Where(q => q.Status == "active"))
            foreach (var objective in Project.Content!.Quests.Single(q => q.Id == run.Id).Objectives.Where(o => o.Type == type && (o.TargetId == target || type == "survive_battle")))
                run.Progress[objective.Id] = Math.Min(objective.Count, run.Progress.GetValueOrDefault(objective.Id) + 1);
    }
    private bool Condition(WorldCondition cond)
    {
        var run = State.Quests.SingleOrDefault(q => q.Id == cond.Key);
        return cond.Type switch
        {
            "quest_not_started" => run is null,
            "quest_active" => run?.Status == "active",
            "quest_completed" => run?.Status == "completed",
            "quest_ready" => run?.Status == "active" && Ready(Project.Content!.Quests.Single(q => q.Id == cond.Key), run),
            _ => false
        };
    }
    private void BeginDialogue(VillagePlacement obj)
    {
        State.DialogueObjectId = obj.Id;
        State.DialogueNodeId = Project.Content?.Dialogues.SingleOrDefault(d => d.Id == Definition(obj)?.DialogueId)?.StartNodeId;
    }
    private bool GameplayCommand(VillageInput input)
    {
        if (Project.Content is not { } c) return false;
        if (input.Action == "equip")
        {
            var item = c.Items.SingleOrDefault(i => i.Id == input.ItemId && i.Slot is "Weapon" or "Body");
            var entry = State.Bag.SingleOrDefault(i => i.ItemId == input.ItemId && i.Quantity > 0);
            if (item is null || entry is null) { Message("Предмета нет в сумке или его нельзя надеть."); return true; }
            var previous = item.Slot == "Weapon" ? State.EquippedWeaponId : State.EquippedBodyId;
            entry.Quantity--; if (entry.Quantity == 0) State.Bag.Remove(entry);
            if (previous is not null) AddItem(previous);
            if (item.Slot == "Weapon") State.EquippedWeaponId = item.Id; else State.EquippedBodyId = item.Id;
            Message($"Надето: {item.Name}."); return true;
        }
        if (input.Action == "unequip")
        {
            var body = input.ItemId == "Body"; var id = body ? State.EquippedBodyId : State.EquippedWeaponId;
            if (id is not null) AddItem(id);
            if (body) State.EquippedBodyId = null; else State.EquippedWeaponId = null;
            Message("Предмет возвращён в сумку."); return true;
        }
        if (input.Action == "closeDialogue") { State.DialogueObjectId = null; State.DialogueNodeId = null; return true; }
        var obj = Project.Objects.SingleOrDefault(o => o.Id == input.TargetId);
        if (State.ArenaActive || obj is null || Distance(ActorPosition(obj), State.Player) > 2.5)
        { Message("Подойдите к персонажу или рабочему месту; услуги недоступны во время боя."); return true; }
        var npc = Definition(obj);
        switch (input.Action)
        {
            case "talk": BeginDialogue(obj); Message(npc?.Personality ?? "..."); break;
            case "dialogueChoice":
                var dialogue = c.Dialogues.SingleOrDefault(d => d.Id == npc?.DialogueId);
                var choice = dialogue?.Nodes.SingleOrDefault(n => n.Id == State.DialogueNodeId)?.Choices.SingleOrDefault(ch => ch.Id == input.ChoiceId);
                if (State.DialogueObjectId != obj.Id || choice is null || !choice.Conditions.All(Condition)) { Message("Эта реплика сейчас недоступна."); break; }
                // Preflight every action before any side effect, including quest completion.
                if (choice.Actions.Any(a => a.Type == "start_quest" ? State.Quests.Any(q => q.Id == a.QuestId) : !State.Quests.Any(q => q.Id == a.QuestId && q.Status == "active" && Ready(c.Quests.Single(d => d.Id == q.Id), q)))) { Message("Условия задания ещё не выполнены."); break; }
                foreach (var action in choice.Actions)
                {
                    var q = c.Quests.Single(q => q.Id == action.QuestId);
                    if (action.Type == "start_quest")
                    {
                        var run = new WorldQuestState { Id = q.Id }; State.Quests.Add(run);
                        foreach (var goal in q.Objectives.Where(o => o.Type == "collect_item")) run.Progress[goal.Id] = Math.Min(goal.Count, State.Bag.SingleOrDefault(e => e.ItemId == goal.TargetId)?.Quantity ?? 0);
                        Message($"Задание принято: {q.Title}.");
                    }
                    else
                    {
                        var run = State.Quests.Single(s => s.Id == q.Id); run.Status = "completed";
                        foreach (var goal in q.Objectives.Where(o => o.Type == "collect_item")) { var entry = State.Bag.Single(e => e.ItemId == goal.TargetId); entry.Quantity -= goal.Count; if (entry.Quantity == 0) State.Bag.Remove(entry); }
                        State.Gold += q.RewardGold; foreach (var item in q.RewardItems) AddItem(item.Id, item.Quantity);
                        Message($"Задание выполнено: {q.Title}. Награда: {q.RewardGold} монет.");
                    }
                }
                State.DialogueNodeId = choice.NextNodeId ?? dialogue!.StartNodeId; break;
            case "well" when obj.Kind == "well":
                if (State.WellLooted) { Message("На дне больше ничего нет."); break; }
                if (!State.Quests.Any(q => q.Status == "active" && c.Quests.Single(d => d.Id == q.Id).Objectives.Any(o => o.Type == "collect_item" && o.TargetId == c.WellItemId))) { Message("Внизу виден старый клинок. Сначала спросите о нём старика."); break; }
                if (!Project.Objects.Any(o => o.Kind == "elder" && o.QuestTargetId == obj.Id)) { Message("Это другой колодец."); break; }
                AddItem(c.WellItemId); State.WellLooted = true; QuestEvent("collect_item", c.WellItemId); Message("Меч поднят из колодца и помещён в сумку."); break;
            case "mine" when obj.Kind == "mine":
                if (State.MineRemaining <= 0 || State.MineCooldown > 0) { Message("Жила пуста или удар киркой ещё не завершён."); break; }
                State.MineRemaining--; State.MineCooldown = .8; AddStack(State.Materials, c.MineMaterialId, 1); Message($"Добыто: {c.Materials.Single(m => m.Id == c.MineMaterialId).Name}."); break;
            case "buyMaterial":
                var offer = c.Shops.SingleOrDefault(s => s.Id == npc?.ShopId)?.Materials.SingleOrDefault(m => m.Id == input.ItemId);
                if (offer is null || State.Gold < offer.Price) { Message("Материала нет в продаже или не хватает монет."); break; }
                State.Gold -= offer.Price; AddStack(State.Materials, offer.Id, 1); Message("Материал куплен и помещён в сумку."); break;
            case "buyWeapon":
                var stock = c.Shops.SingleOrDefault(s => s.Id == npc?.ShopId)?.Items.SingleOrDefault(i => i.Id == input.ItemId);
                var product = c.Items.SingleOrDefault(i => i.Id == stock?.Id);
                var purchaseKey = $"{npc?.ShopId}/{product?.Id}";
                if (stock is null || product is null || State.Gold < product.Price || State.ShopPurchases.GetValueOrDefault(purchaseKey) >= stock.Quantity) { Message("Нет товара в наличии или не хватает монет."); break; }
                State.Gold -= product.Price; State.ShopPurchases[purchaseKey] = State.ShopPurchases.GetValueOrDefault(purchaseKey) + 1; AddItem(product.Id); Message($"Куплено: {product.Name}. Наденьте вручную из сумки."); break;
            case "craft":
                var recipe = c.Recipes.SingleOrDefault(r => r.Id == input.RecipeId);
                var own = input.Maker == "player" && obj.Kind == "forge";
                var commissioned = input.Maker == "npc" && npc?.RecipeIds.Contains(input.RecipeId ?? "") == true;
                if (State.Craft is not null || recipe is null || (!own && !commissioned)) { Message("Рецепт или рабочее место недоступны; завершите текущую работу."); break; }
                var fee = commissioned ? recipe.Gold : 0;
                if (State.Gold < fee || recipe.Inputs.Any(s => !State.Materials.Any(m => m.Id == s.Id && m.Quantity >= s.Quantity))) { Message("Для ковки не хватает материалов или оплаты кузнецу."); break; }
                foreach (var part in recipe.Inputs) { var held = State.Materials.Single(m => m.Id == part.Id); held.Quantity -= part.Quantity; if (held.Quantity == 0) State.Materials.Remove(held); }
                State.Gold -= fee; State.Craft = new() { RecipeId = recipe.Id, TargetId = obj.Id, Maker = input.Maker!, Remaining = recipe.Seconds }; ClearOrder(); State.DialogueObjectId = null; State.DialogueNodeId = null;
                Message($"Начата работа: {recipe.Name}. Оставайтесь у рабочего места."); break;
            case "arena": return false;
            default: Message("Действие не назначено этому персонажу."); break;
        }
        return true;
    }
    private void UpdateWorld(double dt)
    {
        if (Project.Content is not { } c) return;
        foreach (var actor in State.Npcs)
        {
            var obj = Project.Objects.Single(o => o.Id == actor.ObjectId); var definition = Definition(obj)!;
            if (State.DialogueObjectId == obj.Id || State.OrderKind == "interact" && State.OrderTargetId == obj.Id) { actor.Activity = "Разговаривает"; continue; }
            if (State.Craft?.TargetId == obj.Id) { actor.Activity = "Куёт заказ"; continue; }
            if (definition.Routine.Count == 0) continue;
            var step = definition.Routine[actor.Step]; var target = new WorldPoint(obj.Position.X + step.Offset.X, obj.Position.Z + step.Offset.Z);
            if (Distance(actor.Position, target) > .08)
            {
                actor.Activity = $"Идёт: {step.Activity.ToLowerInvariant()}";
                if (!npcRoutes.TryGetValue(actor.ObjectId, out var path) || path.Count == 0)
                { path = new Queue<WorldPoint>(VillageNavigation.Find(Project, actor.Position, target, p => VillageProjects.Walkable(Project, p)) ?? []); npcRoutes[actor.ObjectId] = path; }
                if (path.TryPeek(out var point))
                {
                    var d = Direction(actor.Position, point); var distance = Math.Min(Distance(actor.Position, point), dt * .7);
                    actor.Position = new(actor.Position.X + d.X * distance, actor.Position.Z + d.Z * distance); if (Math.Abs(d.X) > .01) actor.FacingLeft = d.X < 0;
                    if (Distance(actor.Position, point) < .02) path.Dequeue();
                }
            }
            else
            {
                actor.Activity = step.Activity; actor.Speech = step.Speech; actor.Remaining -= dt;
                if (actor.Remaining <= 0) { actor.Step = (actor.Step + 1) % definition.Routine.Count; actor.Remaining = definition.Routine[actor.Step].Seconds; npcRoutes.Remove(actor.ObjectId); }
            }
        }
        if (State.Craft is { } job && Distance(State.Player, ActorPosition(Project.Objects.Single(o => o.Id == job.TargetId))) <= 2.8)
        {
            job.Remaining -= dt;
            if (job.Remaining <= 0)
            {
                var recipe = c.Recipes.Single(r => r.Id == job.RecipeId);
                foreach (var result in recipe.OutputMaterials) AddStack(State.Materials, result.Id, result.Quantity);
                foreach (var result in recipe.OutputItems) { AddItem(result.Id, result.Quantity); QuestEvent("craft_item", result.Id); }
                State.Craft = null; Message($"Готово: {recipe.Name}. Результат в сумке.");
            }
        }
    }
    private readonly Dictionary<string, Queue<WorldPoint>> npcRoutes = [];
}
