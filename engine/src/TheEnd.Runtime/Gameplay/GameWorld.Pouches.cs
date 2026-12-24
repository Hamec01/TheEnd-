using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>Things on the ground: they lie in pouches or on the bodies of the dead, wait to be taken and vanish with time. Pouches the author put on the map wait for ever.</summary>
public sealed partial class GameWorld
{
    /// <summary>From how far the hero takes things out of a pouch, metres.</summary>
    public const double PouchReach = 1.2;
    private sealed class Pouch
    {
        public required string Id; public required double X, Z; public long Age, Far; public bool Placed; public string? BodyId; public List<ItemStack> Stacks = [];
    }
    private readonly List<Pouch> pouches = [];
    /// <summary>The author's pouches the hero has emptied: they do not fill again.</summary>
    private readonly HashSet<string> emptiedPouches = new(StringComparer.Ordinal);
    private Pouch? PouchOf(string? id) => pouches.FirstOrDefault(p => p.Id == id);

    private void PlacePouches()
    {
        foreach (var (placement, _) in placements.Values)
        {
            if (placement.Overrides?.Pouch is not { } inside) continue;
            var pouch = new Pouch { Id = placement.Id, X = placement.X, Z = placement.Z, Placed = true };
            foreach (var thing in inside.Items) if (items.TryGetValue(thing.ItemId, out var item)) InventoryRules.Put(pouch.Stacks, Make(item, thing.Quantity));
            if (pouch.Stacks.Count > 0) pouches.Add(pouch);
        }
    }
    /// <summary>Puts things on the ground: into the pouch lying near, or into a new one.</summary>
    private void Lay(ItemStack stack, double x, double z)
    {
        (x, z) = KeepIn(x, z, x, z);
        var pouch = pouches.Where(p => !p.Placed && p.BodyId is null && Distance(p.X, p.Z, x, z) < carry.Merge).MinBy(p => Distance(p.X, p.Z, x, z));
        if (pouch is null) pouches.Add(pouch = new() { Id = "pouch-" + ++serial, X = x, Z = z });
        InventoryRules.Put(pouch.Stacks, stack); pouch.Age = pouch.Far = 0;
    }
    /// <summary>What the dead had on them stays on the body, whoever killed them, until somebody takes it.</summary>
    private void LeaveOnBody(Actor dead, CharacterDefinition character)
    {
        var pouch = new Pouch { Id = "pouch-" + ++serial, X = dead.X, Z = dead.Z, BodyId = dead.Id };
        foreach (var loot in character.LootItemIds.Where(items.ContainsKey).GroupBy(id => id)) InventoryRules.Put(pouch.Stacks, Make(items[loot.Key], loot.Count()));
        if (pouch.Stacks.Count > 0) pouches.Add(pouch);
    }
    private void UpdatePouches()
    {
        for (var i = pouches.Count - 1; i >= 0; i--)
        {
            var pouch = pouches[i];
            if (pouch.BodyId is { } bodyId)
            {
                if (Find(bodyId) is { Alive: false, Decay: < Gone } body) { (pouch.X, pouch.Z) = (body.X, body.Z); continue; }
                pouch.BodyId = null; // The body has rotted away or been taken: what was on it lies on the ground.
            }
            // While something important lies in it the time stands still, so what is left after it is taken does not vanish at once.
            if (pouch.Placed || pouch.Stacks.Any(s => carry.Keeps(items[s.ItemId]))) continue;
            pouch.Age++; pouch.Far = Distance(pouch.X, pouch.Z, Player.X, Player.Z) > carry.FarMetres ? pouch.Far + 1 : 0;
            if (pouch.Age * TickSeconds >= carry.LifeSeconds - 1e-6 || pouch.Far * TickSeconds >= carry.FarSeconds - 1e-6) pouches.RemoveAt(i);
        }
    }
    private void OrderPickup(string pouchId, long? index, string? itemId)
    {
        var player = Player;
        if (!player.Alive) return;
        if (PouchOf(pouchId) is not { } pouch) { Event("error", "Здесь уже ничего нет."); return; }
        if (index is { } i && (i >= pouch.Stacks.Count || itemId is not null && pouch.Stacks[(int)i].ItemId != itemId))
        {
            index = itemId is null ? -1 : pouch.Stacks.FindIndex(s => s.ItemId == itemId); // the things have moved since the player looked
            if (index < 0) { Event("error", "Этой вещи здесь уже нет."); return; }
        }
        CancelWindup(player); player.Order = "pickup"; player.OrderTargetId = pouchId; player.OrderStack = index;
    }
    private void Pickup(Actor player, double dt)
    {
        if (PouchOf(player.OrderTargetId) is not { } pouch) { player.Order = "none"; Event("error", "Здесь уже ничего нет."); return; }
        var far = Distance(player.X, player.Z, pouch.X, pouch.Z);
        if (far > PouchReach)
        {
            if (player.Action != "idle" || GoTo(player, pouch.X, pouch.Z, dt)) return;
            if (far > InteractDistance) { player.Order = "none"; Event("error", "Не подойти: путь перекрыт."); return; }
        }
        player.Order = "none"; Empty(pouch, player.OrderStack);
    }
    private void Empty(Pouch pouch, long? index)
    {
        foreach (var stack in index is { } i ? pouch.Stacks.Skip((int)i).Take(1).ToList() : pouch.Stacks.ToList())
        {
            var taken = TakeIn(stack, "Взято");
            if (taken < stack.Quantity) { var rest = stack with { Quantity = stack.Quantity - taken }; Event("error", $"Не унести: {Told(rest)} ({WhyNot(rest)})."); }
            var at = pouch.Stacks.FindIndex(s => InventoryRules.Same(s, stack)); // a quest may have changed the pouch meanwhile
            if (taken > 0 && at >= 0) InventoryRules.Take(pouch.Stacks, at, taken);
        }
        Sweep(pouch);
    }
    private void Sweep(Pouch pouch)
    {
        if (pouch.Stacks.Count > 0) return;
        pouches.Remove(pouch); if (pouch.Placed) emptiedPouches.Add(pouch.Id);
    }

    private List<GroundPouch> PouchStates() => [.. pouches.Select(p => new GroundPouch { Id = p.Id, X = p.X, Z = p.Z, AgeTicks = p.Age, FarTicks = p.Far, Placed = p.Placed ? true : null, BodyId = p.BodyId, Stacks = [.. p.Stacks] })];
    /// <summary>The save says what lies where; pouches the author has added to the map since are added to it.</summary>
    private void RestorePouches(GameWorldState state)
    {
        emptiedPouches.Clear(); emptiedPouches.UnionWith(state.EmptiedPouchIds);
        var known = state.GroundPouches.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        pouches.RemoveAll(p => emptiedPouches.Contains(p.Id) || known.Contains(p.Id));
        pouches.AddRange(state.GroundPouches.Select(p => new Pouch { Id = p.Id, X = p.X, Z = p.Z, Age = p.AgeTicks, Far = p.FarTicks, Placed = p.Placed == true && placements.ContainsKey(p.Id), BodyId = p.BodyId, Stacks = [.. p.Stacks.Select(Known)] }));
    }
}
