using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>What the hero has at hand: ten quick places for things from the bag (keys 1 to 0) and a second set of weapons changed for the first with one key.</summary>
public sealed partial class GameWorld
{
    public const int QuickPlaces = 10;
    private readonly string[] quick = [.. Enumerable.Repeat("", QuickPlaces)];
    /// <summary>The second set by the names of its things: they lie in the bag like all others, so they weigh, are searched and are sold as all others.</summary>
    private string? spareWeapon, spareOffHand;
    public IReadOnlyList<string> QuickSlots => quick;

    /// <summary>Whether a thing may lie in a quick place: it is eaten, drunk, used or worn.</summary>
    public static bool Handy(ItemDefinition item) => item.Kind is "consumable" or "quest" || EquipmentSlots.Of(item) is not null;
    /// <summary>What heals or feeds goes to the first free place by itself.</summary>
    private void NoteHandy(string id)
    {
        if (!items.TryGetValue(id, out var item) || item.Kind != "consumable" || Array.IndexOf(quick, id) >= 0) return;
        var free = Array.IndexOf(quick, ""); if (free >= 0) quick[free] = id;
    }
    private void AssignQuick(string id, int place)
    {
        if (place < 0 || place >= quick.Length) throw new InvalidDataException("Нет такого слота.");
        if (id.Length == 0) { quick[place] = ""; return; }
        if (!items.TryGetValue(id, out var item) || !Handy(item)) { Event("error", "Эту вещь в быстрый слот не положить."); return; }
        var from = Array.IndexOf(quick, id); if (from >= 0) quick[from] = quick[place];
        quick[place] = id;
    }
    private void UseQuick(int place, double? x = null, double? z = null)
    {
        if (place < 0 || place >= quick.Length) throw new InvalidDataException("Нет такого слота.");
        if (quick[place] is not { Length: > 0 } id || !items.TryGetValue(id, out var item)) { Event("info", "Быстрый слот пуст: положите в него вещь из сумки (I)."); return; }
        if (!Player.Alive) return;
        if (WornItems.Contains(id)) { Event("info", $"{item.Name}: уже надето."); return; }
        if (StackAt(id, null) < 0) { Event("error", $"{item.Name}: закончилось."); return; }
        if (EquipmentSlots.Of(item) is null) Use(id, null, x, z); else if (HandsFree()) Equip(id);
    }

    /// <summary>A weapon is not changed in the middle of a swing. A blow only being raised is called off for it.</summary>
    private bool HandsFree()
    {
        if (Player.Action is "active" or "recovery" or "stagger" or "fumble" || Player.CastSkillId is not null) { Event("info", "Сначала завершите удар."); return false; }
        CancelWindup(Player); return true;
    }
    /// <summary>Puts a weapon or a shield from the bag into the second set; the same thing again takes it out.</summary>
    private void SetSpare(string id)
    {
        if (!items.TryGetValue(id, out var item) || EquipmentSlots.Of(item) is not (EquipmentSlots.MainHand or EquipmentSlots.OffHand) || StackAt(id, null) < 0) { Event("error", "Во второй комплект идут оружие и щит из сумки."); return; }
        if (HeroRules.CannotWear(item, SpentPoints) is { } missing) { Event("error", missing); return; }
        if (EquipmentSlots.Of(item) == EquipmentSlots.MainHand)
        {
            spareWeapon = spareWeapon == id ? null : id; if (spareWeapon is not null && item.TwoHanded == true) spareOffHand = null;
        }
        else
        {
            spareOffHand = spareOffHand == id ? null : id; if (spareOffHand is not null && TwoHanded(spareWeapon)) spareWeapon = null;
        }
    }
    /// <summary>The set in the hands goes to the bag and the second one comes out of it.</summary>
    private void SwapSets()
    {
        if (!Player.Alive || !HandsFree()) return;
        if (spareWeapon is null && spareOffHand is null)
        {
            // Nothing chosen yet: the first other weapon of the bag, and a shield to it when a hand is free.
            string? First(string slot) => bag.Select(s => s.ItemId).FirstOrDefault(id => id != EquippedWeaponId && EquipmentSlots.Of(items[id]) == slot && HeroRules.CannotWear(items[id], SpentPoints) is null);
            spareWeapon = First(EquipmentSlots.MainHand); if (spareWeapon is not null && !TwoHanded(spareWeapon)) spareOffHand = First(EquipmentSlots.OffHand);
        }
        if (spareWeapon is null && spareOffHand is null) { Event("info", "Второй комплект пуст: выберите для него оружие в сумке (I)."); return; }
        foreach (var id in new[] { spareWeapon, spareOffHand }.OfType<string>())
        {
            if (StackAt(id, null) < 0) { Event("error", $"Второй комплект: {items[id].Name}: в сумке этого нет."); return; }
            if (HeroRules.CannotWear(items[id], SpentPoints) is { } missing) { Event("error", missing); return; }
        }
        var after = bag.ToList(); var taken = new Dictionary<string, ItemStack>();
        foreach (var (slot, id) in new[] { (EquipmentSlots.MainHand, spareWeapon), (EquipmentSlots.OffHand, spareOffHand) })
            if (id is not null) taken[slot] = InventoryRules.Take(after, after.FindLastIndex(s => s.ItemId == id), 1);
        var before = (EquippedWeaponId, EquippedOffHandId);
        foreach (var slot in new[] { EquipmentSlots.MainHand, EquipmentSlots.OffHand }) if (worn.TryGetValue(slot, out var old)) InventoryRules.Put(after, old, 1);
        if (after.Count > Math.Max(carry.Places, bag.Count)) { Event("error", "Нет места в сумке для снятых вещей."); return; }
        bag.Clear(); bag.AddRange(after); worn.Remove(EquipmentSlots.MainHand); worn.Remove(EquipmentSlots.OffHand);
        foreach (var (slot, stack) in taken) worn[slot] = stack;
        (spareWeapon, spareOffHand) = before;
        Event("item", "В руках: " + string.Join(" и ", taken.Values.Select(s => items[s.ItemId].Name)) + ".");
    }
    /// <summary>A thing of the second set put on from the bag: the one it replaced takes its place there.</summary>
    private void KeepSpare(string slot, string id, string? old)
    {
        if (slot == EquipmentSlots.MainHand && spareWeapon == id) spareWeapon = old == id ? null : old;
        else if (slot == EquipmentSlots.OffHand && spareOffHand == id) spareOffHand = old == id ? null : old;
        if (TwoHanded(spareWeapon)) spareOffHand = null;
    }

    private void FillQuick() { Array.Fill(quick, ""); foreach (var stack in bag) NoteHandy(stack.ItemId); }
    private void RestoreQuick(GameWorldState state)
    {
        if (state.QuickSlots.Count == 0) FillQuick(); // A save from before the quick places: as in a new game.
        else for (var i = 0; i < quick.Length; i++) quick[i] = i < state.QuickSlots.Count && items.TryGetValue(state.QuickSlots[i], out var item) && Handy(item) && Array.IndexOf(quick, item.Id, 0, i) < 0 ? item.Id : "";
        spareWeapon = Known(state.SpareWeaponId, EquipmentSlots.MainHand); spareOffHand = TwoHanded(spareWeapon) ? null : Known(state.SpareOffHandId, EquipmentSlots.OffHand);
        string? Known(string? id, string slot) => id is not null && items.TryGetValue(id, out var item) && EquipmentSlots.Of(item) == slot ? id : null;
    }
}
