using System.Runtime.CompilerServices;
using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>What goes into the oven and what comes out of it, at one go.</summary>
public sealed record Recipe(string Makes, long Many, IReadOnlyList<(string Item, long Count)> Of);

/// <summary>
/// What people make for themselves: sheaves, grain, flour, straw, what is gathered in the wood and the orchard, and what is baked. These things belong to
/// the rules, every world has them; an author who makes a thing with the same id has their own instead.
/// </summary>
public static class Goods
{
    public const string Sheaf = "sheaf_wheat", Seed = "seed_wheat", Grain = "grain_wheat", Flour = "flour_wheat", Straw = "straw", Quern = "quern", Table = "dough_table";
    /// <summary>What a ploughman works with: the trader has them from the city.</summary>
    public const string Hoe = "tool_hoe", Scythe = "tool_scythe", Flail = "tool_flail"; public static readonly IReadOnlyList<string> Tools = [Hoe, Scythe, Flail];
    public const string Berries = "food_berries", Apple = "food_apple", Mushrooms = "food_mushrooms";
    public const string Flatbread = "food_flatbread", Bread = "food_bread", Vatrushka = "food_vatrushka", BerryPie = "food_pie_berry", ApplePie = "food_pie_apple", MushroomPie = "food_pie_mushroom";
    /// <summary>What a gatherer brings, and what a baker bakes.</summary>
    public static readonly IReadOnlyList<string> Gathered = [Berries, Apple, Mushrooms], Baked = [Bread, Flatbread, Vatrushka, BerryPie, ApplePie, MushroomPie];
    /// <summary>What can be eaten as it is: mushrooms go into a pie first.</summary>
    public static bool Eaten(string id) => id is Berries or Apple || Baked.Contains(id);
    public static readonly IReadOnlyList<Recipe> Recipes =
    [
        new(Bread, 2, [(Flour, 2)]), new(Flatbread, 3, [(Flour, 1)]), new(Vatrushka, 3, [(Flour, 1), (Berries, 2)]),
        new(BerryPie, 2, [(Flour, 2), (Berries, 3)]), new(ApplePie, 2, [(Flour, 2), (Apple, 3)]), new(MushroomPie, 2, [(Flour, 2), (Mushrooms, 3)])
    ];
    public static readonly IReadOnlyList<ItemDefinition> All =
    [
        Make(Hoe, "Мотыга", 10, 1800, "Ею рыхлят землю: щёлкните по голой грядке или по стерне."),
        Make(Scythe, "Коса", 16, 2500, "Ею жнут спелую пшеницу. Чужую без спроса жать нельзя."),
        Make(Flail, "Цеп", 8, 1500, "Две палки на ремне. Им выбивают зерно из снопов рядом с жерновом."),
        Make(Sheaf, "Сноп пшеницы", 2, 3000, "Колосья, перевязанные верёвкой. Если обмолотить, выйдет зерно и солома."),
        Make(Grain, "Зерно пшеницы", 2, 1000, "Мешочек обмолоченного зерна. Его мелют в муку или сеют."),
        Make(Flour, "Мука", 3, 1000, "Мешочек муки с ручного жернова. Из неё пекут хлеб."),
        Make(Straw, "Солома", 1, 800, "Охапка сухих стеблей после молотьбы."),
        Make(Mushrooms, "Грибы", 2, 200, "Лесные грибы. Сырыми их не едят, а в пирог годятся."),
        Food(Berries, "Ягоды", 1, 150, 4, 4, "Горсть спелых ягод с куста."),
        Food(Apple, "Яблоко", 1, 180, 6, 4, "Спелое яблоко с деревенской яблони."),
        Food(Flatbread, "Лепёшка", 2, 200, 15, 6, "Простая лепёшка из муки и воды. Дёшево и сытно."),
        Food(Bread, "Хлеб", 5, 700, 30, 10, "Свежий каравай с хрустящей коркой."),
        Food(Vatrushka, "Ватрушка", 3, 200, 20, 6, "Мягкая ватрушка с ягодой."),
        Food(BerryPie, "Ягодный пирог", 8, 800, 45, 10, "Сладкий пирог с решёткой из теста."),
        Food(ApplePie, "Яблочный пирог", 8, 800, 50, 10, "Пирог с яблоками, ещё тёплый."),
        Food(MushroomPie, "Грибной пирог", 9, 800, 60, 10, "Самый сытный пирог: тесто и лесные грибы.")
    ];
    private static readonly HashSet<string> ids = [.. All.Select(g => g.Id)];
    /// <summary>One of these things: such are bought and sold in villages.</summary>
    public static bool Is(string id) => ids.Contains(id);
    private static ItemDefinition Make(string id, string name, long price, long grams, string about) => new() { Id = id, Name = name, Kind = "material", Price = price, MassGrams = grams, Description = about };
    private static ItemDefinition Food(string id, string name, long price, long grams, double heal, double seconds, string about) => Make(id, name, price, grams, about) with { Kind = "consumable", Heal = heal, EatSeconds = seconds };
    /// <summary>What every world has without its author making it: goods, horses and their gear, potions, books.</summary>
    public static readonly IReadOnlyList<ItemDefinition> Given = [.. All, .. Stables.Items, .. Potions.All, .. Books.Items, .. SmithGoods.All];
    private static readonly ConditionalWeakTable<ProjectDocument, ProjectDocument> known = [];
    /// <summary>The project with these things among its own. They are not saved with it.</summary>
    /// <summary>A thing of the world by its number, a forged sword too.</summary>
    public static ItemDefinition? Item(ProjectDocument project, string? id) => id is null ? null : project.Items.FirstOrDefault(i => i.Id == id) ?? SmithGoods.Find(id);
    public static ProjectDocument Known(ProjectDocument project) => known.GetValue(project, p => Given.All(g => p.Items.Any(i => i.Id == g.Id)) && p.Items.All(i => ReferenceEquals(SmithGoods.Priced(i), i)) ? p : p with { Items = [.. p.Items.Select(SmithGoods.Priced), .. Given.Where(g => p.Items.All(i => i.Id != g.Id))] });
    /// <summary>Its picture in field-v1 or market-v1, for the bag.</summary>
    public static string? PictureOf(string id) => id switch
    {
        Hoe => "hoe", Scythe => "scythe", Flail => "flail", Sheaf => "sheaf", Grain => "sack_grain", Flour => "sack_flour", Straw => "straw", Quern => "quern", Table => "dough_table", Berries => "basket_berries", Apple => "apple", Mushrooms => "basket_mushrooms",
        Flatbread => "flatbread", Bread => "loaf", Vatrushka => "vatrushka", BerryPie => "pie_berry", ApplePie => "pie_apple", MushroomPie => "pie_mushroom", _ => null
    };
    /// <summary>The file of such a picture among what is packed with the program; null while there is none.</summary>
    public static string? FileOf(string picture) => new[] { "field-v1", "market-v1" }.Select(pack => Path.Combine(AppContext.BaseDirectory, "asset-packs", pack, picture + ".png")).FirstOrDefault(File.Exists);
    /// <summary>Its picture when there are several: on a stall, by a house, in somebody's arms.</summary>
    public static string? Bulk(string id) => id switch { Apple => "basket_apples", Flatbread => "stack_flatbread", Bread => "basket_loaves", _ => PictureOf(id) };
    /// <summary>What it is called when it stands by a house or on a stall.</summary>
    public static string? Heap(string id) => id switch { Sheaf => "Снопы", Grain => "Зерно", Flour => "Мука", Straw => "Солома", Table => "Стол пекаря", Apple => "Яблоки", Flatbread => "Лепёшки", Vatrushka => "Ватрушки", BerryPie => "Ягодные пироги", ApplePie => "Яблочные пироги", MushroomPie => "Грибные пироги", _ => All.FirstOrDefault(g => g.Id == id)?.Name };
}
