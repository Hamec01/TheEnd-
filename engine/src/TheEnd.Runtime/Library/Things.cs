namespace TheEnd.Runtime.Library;

/// <summary>What can be done with a thing standing on the map: how much it bears before it goes to pieces, whether one sits on it, reads it, lifts it.</summary>
/// <param name="Strength">The strength it takes to lift it over the head; 0 is never.</param>
/// <param name="Health">0 is a thing no blow breaks.</param>
/// <param name="Water">One drinks from it.</param>
/// <param name="Bed">One lies down on it and sleeps.</param>
/// <param name="Told">What the hero says of it on a look, instead of its weight.</param>
/// <param name="Fine">What the guards ask for a broken one, gold.</param>
/// <param name="Pieces">The picture of the broken one in the matter pack, when it is drawn.</param>
public sealed record ThingRule(string Name, double Health, long Fine, bool Wood = true, int Strength = 0, bool Seat = false, bool Board = false, bool Hollow = false, string? Pieces = null, bool Water = false, bool Bed = false, string? Told = null);

/// <summary>Things of wood and clay that can be used and broken, by the names of the library. Houses, trees and stones are not here.</summary>
public static class Things
{
    private static readonly (string Part, ThingRule Rule)[] Known =
    [
        ("rain_barrel", new("Бочка", 26, 15, Strength: 10, Hollow: true, Pieces: "barrel_broken", Water: true)), ("market_v1_water_jar", new("Кувшин с водой", 14, 8, Wood: false, Water: true)), ("well_pavilion", new("Колодец", 0, 0, Water: true)), ("_well_wood", new("Колодец", 0, 0, Water: true)), ("_well_stone", new("Колодец", 0, 0, Water: true)), ("_well_ornate", new("Колодец", 0, 0, Water: true)), ("matter_v1_barrel", new("Бочка", 24, 15, Strength: 10, Hollow: true, Pieces: "barrel_broken")),
        ("matter_v1_crate", new("Ящик", 24, 10, Strength: 7, Hollow: true, Pieces: "crate_broken")), ("matter_v1_pot", new("Горшок", 5, 4, Wood: false, Strength: 3, Hollow: true, Pieces: "pot_broken")),
        ("matter_v1_basket", new("Корзина", 8, 4, Strength: 2, Hollow: true, Pieces: "basket_broken")), ("matter_v1_plank_pile", new("Доски", 45, 15, Pieces: "plank_pile_broken")), ("matter_v1_fence", new("Забор", 40, 12, Pieces: "fence_broken")),
        ("carved_bench", new("Скамья", 42, 25, Seat: true, Pieces: "bench_broken")), ("notice_board", new("Доска объявлений", 60, 40, Board: true, Pieces: "notice_board_broken")), ("market_cart", new("Повозка", 80, 60, Pieces: "market_cart_broken")), ("garden_gate", new("Калитка", 60, 25)),
        ("interiors_v1_chair", new("Стул", 18, 8, Strength: 5, Seat: true, Pieces: "chair_broken")), ("interiors_v1_table", new("Стол", 45, 20, Pieces: "table_broken")), ("interiors_v1_bed", new("Кровать", 50, 25, Bed: true, Pieces: "bed_broken", Told: "Кровать застелена. Можно лечь и выспаться.")), ("interiors_v1_hearth", new("Очаг", 0, 0, Told: "Очаг сложен из камня. Такой не сломать.")),
        ("quest_lorik_mage_body", new("Останки мага", 0, 0, Wood: false, Hollow: true, Told: "Кости в выцветшей мантии. Лежат тут давно.")), ("quest_lorik_cage_old", new("Погнутая клетка", 0, 0, Wood: false, Told: "Прутья выгнуты наружу. Кто-то очень хотел выйти.")),
        ("interiors_v1_tavern_counter", new("Стойка", 120, 60, Told: "Стойка таверны. Дерево истёрто локтями.")), ("matter_v1_sack", new("Мешок", 10, 5, Wood: false, Strength: 4, Hollow: true, Pieces: "sack_broken")), ("interiors_v1_shelf", new("Полка", 40, 20, Hollow: true, Pieces: "shelf_broken")), ("interiors_v1_chest", new("Сундук", 60, 30, Hollow: true)),
    ];
    public static ThingRule? Of(string? libraryId)
    {
        if (libraryId is not null) foreach (var (part, rule) in Known) if (libraryId.EndsWith(part, StringComparison.Ordinal)) return rule;
        return null;
    }
}
