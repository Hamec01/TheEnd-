namespace TheEnd.Contracts;

// First village slice. Definitions are a replaceable fixture, not the migrated item catalogue.
public sealed record VillageWeapon(string Id, string Name, double Damage, int? BuyPrice, string? LegacySourceId);
public sealed class VillageBagEntry
{
    public string ItemId { get; set; } = "";
    public int Quantity { get; set; }
}
