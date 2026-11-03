using TheEnd.Contracts;

namespace TheEnd.Runtime;

public static class VillageInventoryRules
{
    // Damage and recipe are from the existing village test. 140 is the legacy iron_sword price
    // in packages/rpg-domain/src/items.ts. None of these numbers establish the new game balance.
    public static readonly IReadOnlyList<VillageWeapon> Weapons = Array.AsReadOnly<VillageWeapon>([
        new("training_sword", "Учебный меч", 12, null, null),
        new("iron_sword", "Железный меч", 20, 140, "iron_sword")
    ]);
    public static VillageWeapon? Find(string? id) => Weapons.SingleOrDefault(w => w.Id == id);
    public static double Damage(VillageState state) => Find(state.EquippedWeaponId)?.Damage ?? 0;
    public static void Add(VillageState state, string id)
    {
        var entry = state.Bag.SingleOrDefault(e => e.ItemId == id);
        if (entry is null) state.Bag.Add(new() { ItemId = id, Quantity = 1 });
        else entry.Quantity++;
    }
    public static bool Equip(VillageState state, string? id)
    {
        var entry = state.Bag.SingleOrDefault(e => e.ItemId == id && e.Quantity > 0);
        if (entry is null || Find(id) is null) return false;
        var previous = state.EquippedWeaponId;
        entry.Quantity--; if (entry.Quantity == 0) state.Bag.Remove(entry);
        if (previous is not null) Add(state, previous);
        state.EquippedWeaponId = id; return true;
    }
    public static void Unequip(VillageState state)
    {
        if (state.EquippedWeaponId is { } id) Add(state, id);
        state.EquippedWeaponId = null;
    }
    public static void Validate(VillageState state)
    {
        if (state.Bag is null || state.Bag.Count > Weapons.Count || state.Bag.Any(e => e is null || Find(e.ItemId) is null || e.Quantity is < 1 or > 1000000) || state.Bag.Select(e => e.ItemId).Distinct().Count() != state.Bag.Count || state.EquippedWeaponId is not null && Find(state.EquippedWeaponId) is null)
            throw new InvalidDataException("Некорректные предметы сумки или оружие в слоте.");
    }
}
