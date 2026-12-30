using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>A horse for sale: how it looks (a strip of horse-strips-v1), how fast it goes, metres a second, and what it carries without bags of its own.</summary>
public sealed record Breed(string Id, string Name, string Look, long Price, double Trot, double Gallop, int Places, double Kg, string Usual, string About);
/// <summary>What a horse wears: one thing in each place. Guard is the share of harm it takes off its rider, Charge what it adds to a blow at the gallop.</summary>
public sealed record HorseGear(string Id, string Name, string Slot, long Price, string About)
{
    public int Places { get; init; }
    public double Kg { get; init; }
    public double Speed { get; init; } = 1;
    public double Guard { get; init; }
    public double Charge { get; init; }
    /// <summary>The bay horse painted with it on; other coats are not painted so yet.</summary>
    public string? Look { get; init; }
}

/// <summary>
/// Horses and what is put on them. They are things a character sells: whoever has a horse among their goods is a groom. As goods they are known
/// in every world; an author who makes a thing with the same id sets their own price, name and description.
/// </summary>
public static class Stables
{
    public const string Pack = "horse-strips-v1", Bags = "bags", Shoes = "shoes", Saddle = "saddle", Barding = "barding", Bay = "horse_common_bay_tack";
    public static readonly IReadOnlyList<Breed> Breeds =
    [
        new("horse_bay", "Гнедой конь", Bay, 300, 6, 11, 0, 0, "Каштан", "Спокойный и крепкий. Не пугается ни стали, ни волков. Хорош для первого раза."),
        new("horse_chestnut", "Рыжий конь", "horse_common_chestnut_tack", 340, 6.2, 11.5, 0, 0, "Огонёк", "Белые чулки и горячий нрав. Чуть быстрее гнедого и любит простор."),
        new("horse_grey", "Серый в яблоках", "horse_common_grey_tack", 380, 6.4, 11.8, 0, 0, "Туман", "Лёгкий шаг, ровный галоп. Устанет всадник, но не он."),
        new("horse_black", "Вороной конь", "horse_common_black_tack", 450, 6.4, 12.4, 0, 0, "Ворон", "Самый резвый из простых коней. Чужого к себе не подпустит."),
        new("horse_steppe", "Кваррийский степняк", "horse_steppe", 600, 6.8, 13.2, 4, 15, "Ветер", "Вырос в степи и бежит без устали. При седле есть свои небольшие сумки."),
        new("horse_greenmane", "Зеленогрив", "horse_greenmane", 1200, 7, 13, 0, 0, "Листвень", "Лесной конь Илар’аэна. Крупный, тихий, идёт по чаще, как по дороге."),
        new("horse_dune", "Золотая Дюна", "horse_dune", 1400, 7, 14.5, 0, 0, "Мираж", "Скакун песков Тел’фарена. Быстрее его в пустыне только ветер."),
        new("horse_sunrunner", "Солнечный Бегун", "horse_sunrunner", 1300, 7.2, 14, 0, 0, "Луч", "Невысокий конь Мирил’нуара. С места берёт в галоп."),
        new("horse_whitemist", "Странник Белого Тумана", "horse_whitemist", 1500, 7, 13.6, 0, 0, "Призрак", "Белый конь, которого слышно позже, чем видно."),
        new("horse_titan", "Горный Титан", "horse_titan", 1600, 5.6, 10.5, 8, 40, "Гром", "Тяжеловоз Терамора. Не самый быстрый, зато унесёт и всадника, и его добычу."),
        new("horse_donkey", "Серый осёл", "donkey_grey", 120, 4.8, 7.5, 14, 60, "Упрямец", "Медленный, упрямый, зато вьюки уже на нём и стоит недорого.")
    ];
    public static readonly IReadOnlyList<HorseGear> Gear =
    [
        new("horse_bags_small", "Малые седельные сумки", Bags, 60, "Две кожаные сумки по бокам седла: 12 мест, до 40 кг.") { Places = 12, Kg = 40, Look = "horse_packs" },
        new("horse_bags_large", "Большие вьюки", Bags, 160, "Вместительные вьюки: 24 места, до 90 кг. Конь идёт чуть медленнее.") { Places = 24, Kg = 90, Speed = .95, Look = "horse_packs" },
        new("horse_shoes", "Стальные подковы", Shoes, 80, "Новые подковы: конь идёт быстрее на 7%.") { Speed = 1.07 },
        new("horse_war_saddle", "Боевое седло", Saddle, 200, "Высокая лука держит всадника: удар на скаку сильнее, и выбить из седла его нельзя.") { Charge = .2 },
        new("horse_barding_light", "Стёганая попона", Barding, 180, "Плотная попона: верхом вы получаете на 10% меньше урона.") { Guard = .10, Look = "horse_armor_light" },
        new("horse_barding_medium", "Броня из кожи и стали", Barding, 420, "Нагрудник и маска коня: на 18% меньше урона, конь чуть медленнее.") { Guard = .18, Speed = .96, Look = "horse_armor_medium" },
        new("horse_barding_heavy", "Конские латы", Barding, 900, "Полные латы: на 28% меньше урона, конь заметно тяжелее на ходу.") { Guard = .28, Speed = .88, Look = "horse_armor_heavy" }
    ];
    public static Breed? BreedOf(string? id) => Breeds.FirstOrDefault(b => b.Id == id);
    public static HorseGear? GearOf(string? id) => Gear.FirstOrDefault(g => g.Id == id);
    public static string SlotName(string slot) => slot switch { Bags => "сумки", Shoes => "подковы", Saddle => "седло", _ => "броня коня" };
    public static bool IsGroom(CharacterDefinition character) => character.ShopItemIds.Any(id => BreedOf(id) is not null);
    /// <summary>The strips this horse is drawn with: armour is painted on the bay one only. Bags are drawn over any of them.</summary>
    public static string LookOf(string breedId, IEnumerable<string> gear)
    {
        var look = BreedOf(breedId)?.Look ?? Bay; if (look != Bay) return look;
        return gear.Select(GearOf).FirstOrDefault(g => g is { Slot: Barding, Look: not null })?.Look ?? look;
    }
    public static bool HasBags(IEnumerable<string> gear) => gear.Any(id => GearOf(id)?.Slot == Bags);
    public static string BagsFile => Path.Combine(AppContext.BaseDirectory, "asset-packs", Pack, "bags.png");
    /// <summary>What the game knows of them as goods.</summary>
    public static readonly IReadOnlyList<ItemDefinition> Items = [.. Breeds.Select(b => Good(b.Id, b.Name, b.Price, b.About)), .. Gear.Select(g => Good(g.Id, g.Name, g.Price, g.About))];
    private static ItemDefinition Good(string id, string name, long price, string about) => new() { Id = id, Name = name, Kind = "material", Price = price, Description = about, CanDrop = false, CanSell = false, CanTrade = false };
    /// <summary>The strip whose first frame is the picture of the thing.</summary>
    public static string? PictureOf(string id) => BreedOf(id)?.Look ?? GearOf(id)?.Look;
    public static string FileOf(string look, string action = "idle") => Path.Combine(AppContext.BaseDirectory, "asset-packs", Pack, $"{look}_{action}-right.png");
}
