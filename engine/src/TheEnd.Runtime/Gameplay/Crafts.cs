using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>One skill of a trade. Icon is its place on the trade's sheet, counted from the upper left. Works: whether the game already does what it promises; until then no point may go into it.</summary>
public sealed record CraftSkill(string Id, string Name, string About, long Level, long Cost, int Icon, bool Works = false);
public sealed record CraftBranch(string Name, IReadOnlyList<CraftSkill> Skills);
/// <summary>A trade the hero may learn: it appears on the sheet once its quest is begun (docs/CRAFTING.ru.md, section 6).</summary>
public sealed record Craft(string Id, string Name, string About, IReadOnlyList<CraftBranch> Branches)
{
    /// <summary>The sheet of icons: squares of 128 pixels, ten in a row.</summary>
    public const int IconSize = 128, IconsInRow = 10;
    public string? Icons { get { var file = Path.Combine(AppContext.BaseDirectory, "asset-packs", "crafts-v1", Id + ".png"); return File.Exists(file) ? file : null; } }
}

/// <summary>The trades and their levels. A level needs as much as the hero's own (its number times a hundred) and gives one point; nobody begins with points.</summary>
public static class Crafts
{
    public const string Smith = "smith";
    public static long PointsAt(long xp) => HeroRules.LevelAt(xp) - 1;
    public static Craft? Of(string? id) => All.FirstOrDefault(c => c.Id == id);

    // The tree of the first game, its names, levels and prices.
    public static readonly IReadOnlyList<Craft> All =
    [
        new(Smith, "Кузнец", "Металл, оружие и броня.",
        [
            new("Начало",
            [
                new("basic_forging", "Основы ковки", "Работа с молотом, горном и раскалённой заготовкой.", 1, 1, 0),
                new("metal_knowledge", "Знание металла", "Кузнец лучше понимает, как ведёт себя металл.", 2, 1, 1),
                new("even_blank", "Ровная заготовка", "Заготовка выходит ровнее и реже портится.", 3, 1, 2),
                new("simple_tempering", "Простая закалка", "Закалка металла водой и паром.", 4, 1, 3),
                new("rough_socket", "Грубое гнездо", "Первое грубое место под камень.", 5, 1, 4)
            ]),
            new("Оружие",
            [
                new("weapon_blades", "Ковка клинков", "Мечи, кинжалы и другие клинки.", 6, 1, 5),
                new("weapon_balance", "Баланс оружия", "Оружие легче ведёт руку.", 7, 1, 7),
                new("sharp_edge", "Острая кромка", "Кромка режет сильнее.", 8, 1, 8),
                new("combat_grip", "Боевой хват", "Рукоять крепче сидит в руке.", 9, 1, 9),
                new("weapon_socket", "Гнездо оружия", "Место под камень в оружии.", 10, 1, 10)
            ]),
            new("Броня",
            [
                new("armor_forging", "Ковка доспехов", "Кирасы, шлемы и щиты.", 6, 1, 17),
                new("reinforced_plates", "Усиленные пластины", "Пластины брони и щитов крепче.", 7, 1, 18),
                new("shield_brace", "Щитовой упор", "Щит лучше держит удар.", 8, 1, 19),
                new("armor_fitting", "Подгонка брони", "Броня сидит по фигуре.", 9, 1, 20),
                new("armor_socket", "Гнездо защиты", "Место под камень в броне или щите.", 10, 1, 22)
            ]),
            new("Точная работа",
            [
                new("fine_work", "Тонкая работа", "Мелкие детали портятся реже.", 6, 1, 29),
                new("metal_setting", "Оправа металла", "Простые металлические оправы.", 7, 1, 30),
                new("insert_mounting", "Посадка вставки", "Камень держится надёжнее.", 8, 1, 31),
                new("minor_rune_surface", "Малая рунная поверхность", "Гладкое место под руну.", 9, 1, 32),
                new("clean_setting", "Чистая посадка", "Гнездо реже трескается.", 10, 1, 34)
            ]),
            new("Мастер оружия",
            [
                new("razor_steel", "Бритвенная сталь", "Острая кромка становится ещё опаснее.", 11, 2, 12),
                new("heavy_impact", "Тяжёлый удар", "Оружие бьёт тяжелее.", 11, 2, 13),
                new("personal_weapon_fit", "Личная подгонка оружия", "Оружие подогнано под одного хозяина.", 12, 2, 14),
                new("clean_weapon_profile", "Чистый профиль оружия", "Качество оружия выше.", 12, 2, 15),
                new("second_weapon_socket", "Второе оружейное гнездо", "Ещё одно место под камень в оружии.", 12, 2, 16)
            ]),
            new("Мастер брони",
            [
                new("firm_armor_fit", "Жёсткая подгонка брони", "Подгонка держится крепче.", 11, 2, 23),
                new("dampening_layer", "Гасительный слой", "Подкладка гасит удар.", 11, 2, 24),
                new("iron_stance", "Железная стойка", "Хозяина брони труднее сдвинуть.", 12, 2, 25),
                new("anti_stun_assembly", "Противоударная сборка", "Хозяина брони труднее оглушить.", 12, 2, 26),
                new("second_defense_socket", "Второе защитное гнездо", "Ещё одно место под камень в броне.", 12, 2, 28)
            ]),
            new("Мастер оправ",
            [
                new("gem_settings", "Ювелирные оправы", "Оправы для колец и амулетов.", 11, 2, 40),
                new("rune_marking", "Рунная разметка", "Разметка металла под руны.", 11, 2, 33),
                new("stable_mount", "Стабильная посадка", "Вставка камня удаётся чаще.", 12, 2, 38),
                new("thin_metalwork", "Тонкая металлика", "Работа с тонким металлом.", 12, 2, 37),
                new("base_seal", "Базовая герметизация", "Гнездо закрыто от влаги и грязи.", 12, 2, 44)
            ]),
            new("Последнее испытание",
            [
                new("unlock_jewelcrafting", "Ювелир", "Открывает путь ювелира.", 20, 3, 41),
                new("unlock_runecrafting", "Рунорез", "Открывает путь рунореза.", 20, 3, 42),
                new("unlock_forge_engineering", "Инженер Горна", "Открывает путь инженера горна.", 20, 3, 43)
            ])
        ])
    ];
}
