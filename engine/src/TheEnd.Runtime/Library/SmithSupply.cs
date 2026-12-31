namespace TheEnd.Runtime.Library;

/// <summary>
/// Who brings a village smith what he works with (docs/SMITHING.ru.md, section 8). A row for each supplier: every how many days they come, and for each thing
/// how much they bring at most and how much the smith keeps when he has plenty. A new material needs only a place in one of these rows.
/// </summary>
public static class SmithSupply
{
    public sealed record Ware(string Id, long Brings, long Plenty);
    public sealed record Supplier(string Name, string Whom, int Days, IReadOnlyList<Ware> Wares);
    public static readonly IReadOnlyList<Supplier> Suppliers =
    [
        new("горняк", "горняка", 2, [new(SmithGoods.Ingot, 14, 24), new(SmithGoods.Coal, 14, 24), new("m_ingot_steel", 6, 10), new("m_ingot_bronze", 5, 8), new("m_ingot_copper", 5, 8)]),
        new("плотник", "плотника", 3, [new("m_billet_oak", 8, 14), new("m_billet_ash", 4, 6), new("m_billet_walnut", 3, 5)]),
        new("кожевник", "кожевника", 3, [new("m_leather", 8, 14), new(SmithGoods.Bone, 3, 5), new(SmithGoods.Antler, 2, 4)]),
        new("разносчик", "разносчика", 4, [new("m_cloth", 5, 8), new("m_flax", 4, 6), new("m_wire", 2, 3), new(SmithGoods.Fishskin, 3, 4)])
    ];
    /// <summary>What the smith himself uses up in a day on horseshoes, hoes and nails for the village.</summary>
    public static readonly IReadOnlyList<(string Id, long Quantity)> DayWork = [(SmithGoods.Ingot, 2), (SmithGoods.Coal, 2), ("m_billet_oak", 1)];
    /// <summary>One in so many carts does not come; coins he begins with and the most he keeps at the smithy; how much of the price his work adds, percent; pieces of scrap to an ingot.</summary>
    public const double Fails = .15; public const long Purse = 400, MostPurse = 900, Labour = 220, ScrapToIngot = 3;
    /// <summary>How much dearer a thing gets when there is none left, percent.</summary>
    public const int Dearest = 60;
    /// <summary>What the author gave the smith besides comes with the pedlar, so much of each.</summary>
    public const long Own = 3;
    public static Ware? Of(string id) => Suppliers.SelectMany(s => s.Wares).FirstOrDefault(w => w.Id == id);
}
