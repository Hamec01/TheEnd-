using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>What the hero carries and wears; <see cref="InventoryRules"/> has the numbers. Every thing keeps what it is made of, the game does not tell it.</summary>
public sealed partial class GameWorld
{
    private readonly InventoryRules carry;
    private readonly List<ItemStack> bag = [];
    private readonly Dictionary<string, ItemStack> worn = new(StringComparer.Ordinal);
    private ItemDefinition? ItemOf(string id) => items.GetValueOrDefault(id);
    private ItemStack Make(ItemDefinition item, long quantity = 1) => InventoryRules.Make(item, quantity, ItemOf);
    /// <summary>The things in the bag one by one.</summary>
    public List<string> Bag => [.. bag.SelectMany(s => Enumerable.Repeat(s.ItemId, (int)s.Quantity))];
    public IReadOnlyList<ItemStack> BagStacks => bag;
    /// <summary>The right hand.</summary>
    public string? EquippedWeaponId => Worn(EquipmentSlots.MainHand);
    /// <summary>The body.</summary>
    public string? EquippedArmorId => Worn(EquipmentSlots.Body);
    /// <summary>The left hand: empty while the right one holds a two-handed weapon.</summary>
    public string? EquippedOffHandId => Worn(EquipmentSlots.OffHand);
    public string? EquippedHeadId => Worn(EquipmentSlots.Head);
    /// <summary>The gloves.</summary>
    public string? EquippedHandsId => Worn(EquipmentSlots.Hands);
    private string? Worn(string slot) => worn.GetValueOrDefault(slot)?.ItemId;
    /// <summary>Everything the hero wears, slot by slot.</summary>
    public IEnumerable<string> WornItems => EquipmentSlots.All.Select(Worn).OfType<string>();
    private bool TwoHanded(string? id) => id is not null && items.TryGetValue(id, out var item) && item.TwoHanded == true;

    // ---------- Weight ----------
    public long CarriedGrams => InventoryRules.Grams(bag) + InventoryRules.Grams(worn.Values);
    public long CarryLimitGrams => carry.LimitGrams(SpentPoints);
    public bool Overweight => CarriedGrams > CarryLimitGrams;
    /// <summary>For the fast travel to come: with too much on the back there is none.</summary>
    public bool CanFastTravel => !Overweight;
    /// <summary>How many of these the hero can still take.</summary>
    private long Fits(ItemStack stack)
    {
        var limit = carry.StackOf(ItemOf(stack.ItemId));
        var room = bag.Where(s => InventoryRules.Same(s, stack)).Sum(s => Math.Max(0, limit - s.Quantity)) + Math.Max(0, carry.Places - bag.Count) * limit;
        return Math.Min(stack.Quantity, Math.Min(room, Liftable(stack)));
    }
    private long Liftable(ItemStack stack) => stack.MassGrams == 0 ? stack.Quantity : Math.Max(0, (carry.HardGrams(SpentPoints) - CarriedGrams) / stack.MassGrams);
    private string WhyNot(ItemStack stack) => Liftable(stack) == 0 ? "слишком тяжело" : "нет места в сумке";
    private string Told(ItemStack stack) => (ItemOf(stack.ItemId)?.Name ?? stack.ItemId) + (stack.StolenFrom is not null ? " (краденое)" : "") + (stack.Quantity > 1 ? $" ×{stack.Quantity}" : "");

    // ---------- Getting and losing ----------
    /// <summary>Takes as many as the hero can carry; returns how many. The caller says what becomes of the rest.</summary>
    private long TakeIn(ItemStack stack, string how)
    {
        var fits = Fits(stack);
        if (fits == 0) return 0;
        var taken = stack with { Quantity = fits };
        InventoryRules.Put(bag, taken, carry.StackOf(ItemOf(stack.ItemId)));
        Event("item", $"{how}: {Told(taken)}.");
        NoteHandy(stack.ItemId); Triggers("itemAcquire", stack.ItemId); RecheckQuests();
        return fits;
    }
    /// <summary>A thing given to the hero. What cannot be carried lies in a pouch at the hero's feet: a reward is never lost.</summary>
    private void AddItem(string id, long quantity = 1)
    {
        if (!items.TryGetValue(id, out var item) || quantity < 1) return;
        var stack = Make(item, quantity); var taken = TakeIn(stack, "Получено");
        if (taken == quantity) return;
        var rest = stack with { Quantity = quantity - taken };
        Event("error", $"Не унести: {Told(rest)} ({WhyNot(rest)}). Лежит в мешочке у ваших ног."); Lay(rest, Player.X, Player.Z);
    }
    private bool RemoveItem(string id)
    {
        var at = bag.FindLastIndex(s => s.ItemId == id);
        if (at < 0) return false;
        InventoryRules.Take(bag, at, 1); return true;
    }
    /// <summary>The stack the player points at, or any of that thing. -1 when there is none.</summary>
    private int StackAt(string id, long? index) => index is { } i && i < bag.Count && bag[(int)i].ItemId == id ? (int)i : bag.FindLastIndex(s => s.ItemId == id);

    // ---------- Wearing ----------
    private void EquipBest()
    {
        foreach (var stack in bag.ToList())
            if (EquipmentSlots.Of(items[stack.ItemId]) is { } slot && Worn(slot) is null && !(slot == EquipmentSlots.OffHand && TwoHanded(EquippedWeaponId)) && HeroRules.CannotWear(items[stack.ItemId], SpentPoints) is null)
                worn[slot] = InventoryRules.Take(bag, bag.FindIndex(s => ReferenceEquals(s, stack)), 1);
    }
    private void Equip(string id, long? index = null)
    {
        var at = StackAt(id, index);
        if (at < 0 || !items.TryGetValue(id, out var item) || EquipmentSlots.Of(item) is not { } slot) { Event("error", "Этот предмет нельзя надеть."); return; }
        if (HeroRules.CannotWear(item, SpentPoints) is { } missing) { Event("error", missing); return; }
        var after = bag.ToList(); var thing = InventoryRules.Take(after, at, 1);
        // Two hands for a two-handed weapon; something in the left hand takes it out of the right.
        var other = slot == EquipmentSlots.MainHand && item.TwoHanded == true && worn.ContainsKey(EquipmentSlots.OffHand) ? EquipmentSlots.OffHand
            : slot == EquipmentSlots.OffHand && TwoHanded(EquippedWeaponId) ? EquipmentSlots.MainHand : null;
        if (worn.TryGetValue(slot, out var old)) InventoryRules.Put(after, old, 1);
        if (other is not null) InventoryRules.Put(after, worn[other], 1);
        if (after.Count > Math.Max(carry.Places, bag.Count)) { Event("error", "Нет места в сумке для снятых вещей."); return; }
        bag.Clear(); bag.AddRange(after); worn[slot] = thing; KeepSpare(slot, id, old?.ItemId);
        if (other is not null) { Event("item", $"Снято: {items[worn[other].ItemId].Name}: {(other == EquipmentSlots.OffHand ? "оружие двуручное" : "левая рука занята")}."); worn.Remove(other); }
        Event("item", $"Надето: {item.Name}.");
    }
    private void Unequip(string id)
    {
        if (EquipmentSlots.All.FirstOrDefault(slot => Worn(slot) == id) is not { } slot) { Event("error", "Этот предмет не надет."); return; }
        if (bag.Count >= carry.Places) { Event("error", "Нет места в сумке."); return; }
        bag.Add(worn[slot]); worn.Remove(slot); Event("item", $"Снято: {items[id].Name}.");
    }

    // ---------- Using, dropping, handing over ----------
    private readonly List<string> readBooks = [];
    /// <summary>The words are shown by the window; here the first reading teaches.</summary>
    private void Read(TheEnd.Runtime.Library.Book book)
    {
        QuestEvent("useItem", book.Id); if (readBooks.Contains(book.Id)) return;
        readBooks.Add(book.Id); Event("item", $"Прочитано: «{book.Title}»." + (book.Xp > 0 ? $" +{book.Xp} опыта." : "")); if (book.Xp > 0) GainXp(book.Xp);
    }
    private void Use(string id, long? index = null, double? x = null, double? z = null)
    {
        var at = StackAt(id, index);
        if (at >= 0 && TheEnd.Runtime.Library.Books.Of(id) is { } book) { Read(book); return; }
        if (at < 0 || !items.TryGetValue(id, out var item) || item.Kind is not ("consumable" or "quest")) { Event("error", "Этот предмет нельзя использовать."); return; }
        var player = Player;
        if (!player.Alive) return;
        if (TheEnd.Runtime.Library.Potions.Is(id)) { if (UsePotion(item, x, z)) { InventoryRules.Take(bag, at, 1); QuestEvent("useItem", id); } return; }
        if (!string.IsNullOrEmpty(item.KnowledgeFactId)) GrantKnowledge(item.KnowledgeFactId, "message");
        QuestEvent("useItem", id);
        TryTriggerQuestInteraction("item_use", id);
        if (item.Kind == "quest") { Event("item", $"Использовано: {item.Name}."); return; }
        if (item.EatSeconds > 0 && meal is not null) { Event("info", "Вы ещё жуёте."); return; }
        if ((at = StackAt(id, index)) >= 0) InventoryRules.Take(bag, at, 1); // a quest may have taken it meanwhile
        if (item.EatSeconds > 0) { Eat(item); return; }
        var healed = Math.Min(player.MaxHp - player.Hp, item.Heal ?? 0); player.Hp += healed;
        Event("item", $"{item.Name}: +{healed:0} здоровья.");
    }
    private void DropItem(string id, long? index, long quantity)
    {
        var at = StackAt(id, index);
        if (at < 0 || !items.TryGetValue(id, out var item)) return;
        if (!(item.CanDrop ?? (item.Kind != "quest"))) { Event("error", $"Квестовый предмет «{item.Name}» нельзя выбросить."); return; }
        var dropped = InventoryRules.Take(bag, at, quantity); Lay(dropped, Player.X, Player.Z);
        Event("item", $"Выброшено: {Told(dropped)}.");
        RecheckQuests();
    }
    private void SellItem(string id)
    {
        if (StackAt(id, null) < 0 || !items.TryGetValue(id, out var item)) return;
        if (!(item.CanSell ?? (item.Kind != "quest"))) { Event("error", $"Квестовый предмет «{item.Name}» нельзя продать."); return; }
        if (ShopNpcId is { } shop && Find(shop) is { } trader && bag[StackAt(id, null)] is { StolenFrom: not null } hot && Wonders(trader, hot, out var theft)) { CatchSeller(trader, theft!); return; }
        if (ShopNpcId is { } stall && Dealer(Find(stall)) is { } dealer) { SellAt(dealer, id); return; }
        RemoveItem(id);
        Gold += item.Price;
        Event("item", $"Продано: {item.Name} (+{item.Price} золота).");
        RecheckQuests();
    }
    private void TradeItem(string id)
    {
        if (StackAt(id, null) < 0 || !items.TryGetValue(id, out var item)) return;
        if (!(item.CanTrade ?? (item.Kind != "quest"))) { Event("error", $"Квестовый предмет «{item.Name}» нельзя передать."); return; }
        RemoveItem(id);
        Event("item", $"Передано: {item.Name}.");
        RecheckQuests();
    }

    // ---------- Saves ----------
    private void RestoreBag(GameWorldState state)
    {
        foreach (var id in state.Bag.Concat(new[] { state.EquippedWeaponId, state.EquippedArmorId, state.EquippedOffHandId, state.EquippedHeadId, state.EquippedHandsId }.OfType<string>()).Concat(state.GroundPouches.SelectMany(p => p.Stacks).Select(s => s.ItemId)))
            if (!items.ContainsKey(id)) throw new InvalidDataException($"Сохранение: неизвестный предмет {id}.");
        bag.Clear(); worn.Clear();
        // A save from before things had parts names them only: they are made anew. Nothing is lost, even when it is more than the bag holds now.
        if (Count(state.BagStacks.Select(s => (s.ItemId, s.Quantity))).SequenceEqual(Count(state.Bag.Select(id => (id, 1L))))) bag.AddRange(state.BagStacks.Select(Known));
        else foreach (var kind in state.Bag.GroupBy(id => id)) InventoryRules.Put(bag, Make(items[kind.Key], kind.Count()), carry.StackOf(items[kind.Key]));
        foreach (var (slot, id) in new[] { (EquipmentSlots.MainHand, state.EquippedWeaponId), (EquipmentSlots.OffHand, state.EquippedOffHandId), (EquipmentSlots.Body, state.EquippedArmorId), (EquipmentSlots.Head, state.EquippedHeadId), (EquipmentSlots.Hands, state.EquippedHandsId) })
            if (id is not null) worn[slot] = state.WornStacks.FirstOrDefault(s => s.ItemId == id) is { } kept ? Known(kept) with { Quantity = 1 } : Make(items[id]);
        static IEnumerable<(string, long)> Count(IEnumerable<(string Id, long N)> things) => things.GroupBy(t => t.Id).Select(g => (g.Key, g.Sum(t => t.N))).OrderBy(t => t.Key, StringComparer.Ordinal);
    }
    /// <summary>A thing saved before it had a recipe or a weight gets those it has now; one that has them keeps its own.</summary>
    private ItemStack Known(ItemStack stack) => stack is { MassGrams: 0, Parts.Count: 0 } ? Make(items[stack.ItemId], stack.Quantity) with { Quality = stack.Quality } : stack;
}
