using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>How one kind of animal lives: whom it eats, how it breeds, how it bears company. Numbers of a single animal are in its character.</summary>
public sealed record BeastLife(string Kind, IReadOnlyList<string> Prey)
{
    /// <summary>What it takes from people when the wood feeds it no longer: at night, from yards and pens near its land.</summary>
    public IReadOnlyList<string> Steals { get; init; } = [];
    /// <summary>Runs from everybody instead of fighting.</summary>
    public bool Timid { get; init; }
    /// <summary>Feeds on what grows: stands with its head in the grass.</summary>
    public bool Grazes { get; init; }
    /// <summary>Fed by people: goes to the hay when there is some near.</summary>
    public bool Hay { get; init; }
    /// <summary>The grown ones keep apart; only the young stay with their mother.</summary>
    public bool Lone { get; init; }
    /// <summary>Hunts small game but hides from people and from bigger hunters.</summary>
    public bool Shy { get; init; }
    /// <summary>Fights head-on: no circling, no pretended attacks.</summary>
    public bool Charges { get; init; }
    /// <summary>Lives with people: nobody's enemy, and harming it is an offence.</summary>
    public bool Tame { get; init; }
    /// <summary>How high above its feet its name and health are shown, metres.</summary>
    public double Tall { get; init; } = 1.05;
    /// <summary>Has a leader and howls.</summary>
    public bool Pack { get; init; }
    /// <summary>How near it lets somebody come before it runs, metres.</summary>
    public double FleesAt { get; init; } = 6;
    /// <summary>Hunger goes no higher: it finds something else to eat.</summary>
    public double MostHunger { get; init; } = 100;
    /// <summary>How many grown hunters go for it together, and how hungry they must be for such a risk.</summary>
    public int Hunters { get; init; } = 1;
    public double WorthAt { get; init; }
    /// <summary>How many times it is drawn larger than painted, and how many times thicker than a man its body is to blades and arrows.</summary>
    public double Size { get; init; } = 1;
    public double Girth { get; init; } = 1;
    /// <summary>One of them counts as so many hunters.</summary>
    public int Force { get; init; } = 1;
    /// <summary>One round of the walk and of the gallop as painted, metres.</summary>
    public double WalkMetres { get; init; } = 1.1;
    public double RunMetres { get; init; } = 2.75;
    /// <summary>Goes for people who come onto its land by this many percent, before hunger, pups and the night are counted.</summary>
    public int Aggression { get; init; }
    /// <summary>How much hunger, 0..100 of one animal, its body stills.</summary>
    public double Food { get; init; } = 160;
    /// <summary>Hours of the game: from birth to full size, from one litter to the next, until one comes from far away when too few are left.</summary>
    public double GrowHours { get; init; } = 240;
    public double BirthHours { get; init; } = 72;
    public double ComeHours { get; init; } = 120;
    public int Litter { get; init; } = 1;
}

/// <summary>Animals drawn as whole painted sheets instead of the chibi put together of parts. A character is one when its look says so: "beast:wolf_grey".</summary>
public static class Beasts
{
    public const string Prefix = "beast:", Pack = "chibi-wolves-v1", OtherPack = "chibi-beasts-v1", FarmPack = "chibi-farm-v1", DesertPack = "chibi-desert-beasts-v1";
    public static readonly IReadOnlyList<(string MotionSet, string Name)> Wild = [("beast:wolf_grey", "Серый волк"), ("beast:wolf_black", "Чёрный волк"), ("beast:wolf_white", "Белый волк"), ("beast:hare_grey", "Серый заяц"),
        ("beast:deer_stag", "Олень"), ("beast:deer_doe", "Олениха"), ("beast:boar_brown", "Вепрь"), ("beast:fox_red", "Лиса"), ("beast:bear_brown", "Бурый медведь")];
    public static readonly IReadOnlyList<(string MotionSet, string Name)> Farm = [("beast:dog_mutt", "Дворняга"), ("beast:cat_tabby", "Полосатая кошка"), ("beast:hen_brown", "Рыжая курица"), ("beast:rooster_red", "Рыжий петух"),
        ("beast:cow_spotted", "Пятнистая корова"), ("beast:pig_pink", "Розовая свинья"), ("beast:sheep_white", "Белая овца")];
    /// <summary>Those of a paddock, and those of the sands.</summary>
    public static readonly IReadOnlyList<(string MotionSet, string Name)> Stable = [("beast:horse_common_bay_tack", "Гнедая лошадь"), ("beast:horse_common_chestnut_tack", "Рыжая лошадь"), ("beast:horse_common_grey_tack", "Серая лошадь"), ("beast:horse_common_black_tack", "Вороная лошадь"),
        ("beast:donkey_grey", "Ослик"), ("beast:foal_bay", "Гнедой жеребёнок"), ("beast:foal_golden", "Золотистый жеребёнок"), ("beast:foal_white", "Белый жеребёнок")];
    public static readonly IReadOnlyList<(string MotionSet, string Name)> Desert = [("beast:viper_sand", "Песчаная гадюка"), ("beast:cobra_black", "Чёрная кобра"), ("beast:scorpion_amber", "Янтарный скорпион"), ("beast:scorpion_black", "Чёрный скорпион"), ("beast:lizard_sand", "Пустынная ящерица"), ("beast:monitor_grey", "Пустынный варан")];
    public static readonly IReadOnlyList<(string MotionSet, string Name)> All = [.. Wild, .. Farm, .. Stable, .. Desert];
    /// <summary>The thickest body there is.</summary>
    public const double MostGirth = 2.2;
    private static readonly BeastLife Unknown = new("", []) { Aggression = 20 };
    private static readonly Dictionary<string, BeastLife> Lives = new BeastLife[]
    {
        new("wolf", ["hare", "deer", "boar"]) { Steals = ["pig", "sheep", "hen", "rooster", "cow"], Aggression = 35, Litter = 2, Pack = true },
        new("hare", []) { Timid = true, Grazes = true, Food = 90, GrowHours = 60, BirthHours = 9, ComeHours = 72, Litter = 2, WalkMetres = .6, RunMetres = 1.5 },
        new("deer", []) { Timid = true, Grazes = true, FleesAt = 9, Food = 260, BirthHours = 60, ComeHours = 96, Hunters = 2, WalkMetres = 1.3, RunMetres = 3.2 },
        new("boar", []) { Grazes = true, Charges = true, Aggression = 20, Food = 240, BirthHours = 60, ComeHours = 96, Litter = 3, Hunters = 3, WorthAt = 60, WalkMetres = 1, RunMetres = 2.2 },
        new("fox", ["hare"]) { Lone = true, Shy = true, MostHunger = 70, BirthHours = 96, Litter = 2, WalkMetres = .8, RunMetres = 2 },
        new("bear", ["deer"]) { Lone = true, Grazes = true, Force = 3, Size = 2, Girth = MostGirth, Charges = true, Aggression = 40, MostHunger = 65, Food = 300, GrowHours = 360, BirthHours = 168, ComeHours = 168, WalkMetres = 2.6, RunMetres = 5 },
        new("dog", []) { Tame = true, Timid = true, Tall = .95, MostHunger = 30, WalkMetres = .9, RunMetres = 2.1 },
        new("cat", []) { Tame = true, Timid = true, Tall = .65, Girth = .7, MostHunger = 30, WalkMetres = .55, RunMetres = 1.4 },
        new("hen", []) { Food = 60, Tame = true, Timid = true, Grazes = true, Tall = .7, Girth = .7, WalkMetres = .35, RunMetres = .8 },
        new("rooster", []) { Food = 60, Tame = true, Timid = true, Grazes = true, Tall = .9, Girth = .7, WalkMetres = .45, RunMetres = 1 },
        new("cow", []) { Food = 320, Hunters = 3, Tame = true, Timid = true, Grazes = true, Tall = 1.75, Girth = 2, WalkMetres = 1.5, RunMetres = 3 },
        new("pig", []) { Food = 240, Tame = true, Timid = true, Grazes = true, Tall = 1.1, Girth = 1.4, WalkMetres = .8, RunMetres = 1.8 },
        new("sheep", []) { Food = 220, Tame = true, Timid = true, Grazes = true, Tall = 1.2, Girth = 1.4, WalkMetres = .8, RunMetres = 1.9 },
        new("horse", []) { Food = 320, Hunters = 3, Tame = true, Timid = true, Grazes = true, Hay = true, Tall = 2.3, Girth = 2, WalkMetres = 1.9, RunMetres = 5 },
        new("donkey", []) { Food = 260, Hunters = 2, Tame = true, Timid = true, Grazes = true, Hay = true, Tall = 1.8, Girth = 1.6, WalkMetres = 1.4, RunMetres = 3.4 },
        new("foal", []) { Food = 160, Tame = true, Timid = true, Grazes = true, Hay = true, Tall = 1.4, Girth = 1.2, WalkMetres = 1, RunMetres = 2.6 },
        new("viper", []) { Lone = true, Charges = true, Aggression = 25, MostHunger = 60, Food = 40, Tall = .5, Girth = .6, WalkMetres = .5, RunMetres = 1 },
        new("cobra", []) { Lone = true, Charges = true, Aggression = 35, MostHunger = 60, Food = 50, Tall = .9, Girth = .6, WalkMetres = .6, RunMetres = 1.1 },
        new("scorpion", []) { Lone = true, Charges = true, Aggression = 30, MostHunger = 60, Food = 30, Tall = .55, Girth = .7, WalkMetres = .35, RunMetres = .8 },
        new("lizard", []) { Timid = true, Food = 40, FleesAt = 5, Tall = .45, Girth = .6, GrowHours = 60, BirthHours = 24, ComeHours = 72, Litter = 2, WalkMetres = .4, RunMetres = 1.1 },
        new("monitor", ["lizard"]) { Lone = true, Charges = true, Aggression = 30, MostHunger = 65, Food = 160, Tall = .8, Girth = 1.2, WalkMetres = .9, RunMetres = 2 }
    }.ToDictionary(life => life.Kind, StringComparer.Ordinal);
    public static BeastLife LifeOf(string kind) => Lives.GetValueOrDefault(kind) ?? Unknown;
    /// <summary>"wolf_grey" of "beast:wolf_grey"; null for people.</summary>
    public static string? BeastOf(string? motionSet) => motionSet is not null && motionSet.StartsWith(Prefix, StringComparison.Ordinal) ? motionSet[Prefix.Length..] : null;
    /// <summary>A stag runs like the others, but one who has caught up with it meets its horns.</summary>
    public static bool Horned(string? beast) => beast == "deer_stag";
    /// <summary>The folder with the pictures of this animal.</summary>
    public static string PackOf(string beast) => KindOf(beast) is "horse" or "donkey" or "foal" ? Stables.Pack : KindOf(beast) is "viper" or "cobra" or "scorpion" or "lizard" or "monitor" ? DesertPack : KindOf(beast) == "wolf" ? Pack : LifeOf(KindOf(beast)).Tame ? FarmPack : OtherPack;
    /// <summary>The movements were painted at different sizes: how much each is drawn larger so that the head is the same as in the snarl.</summary>
    public static float SizeOf(string beast, string action) => KindOf(beast) != "wolf" ? (float)ScaleOf(beast) : action switch { "run" => 1.15f, "sleep" => .87f, "howl" => .9f, _ => 1 };
    /// <summary>How many times larger than painted an animal is drawn: the doe was painted as small as a fawn beside her stag.</summary>
    public static double ScaleOf(string beast) => beast == "deer_doe" ? 1.3 : LifeOf(KindOf(beast)).Size;
    /// <summary>How high above its feet the name and health of a grown one are shown, metres.</summary>
    public static double TallOf(string beast) => Horned(beast) ? 2.2 : beast == "deer_doe" ? 1.8 : LifeOf(KindOf(beast)) is { Size: > 1 } large ? 1.35 * large.Size : LifeOf(KindOf(beast)).Tall;
    /// <summary>"wolf" of "wolf_grey": those of one kind keep together whatever their colour.</summary>
    public static string KindOf(string beast) => beast.Split('_')[0];
    /// <summary>From this share of growth on one fights and hunts with the others.</summary>
    public const double Grown = .6;
    /// <summary>The young are the grown ones drawn smaller; a leader is a little bigger.</summary>
    public static double SizeOf(double growth, bool leader) => (.45 + .55 * Math.Clamp(growth, 0, 1)) * (leader ? 1.08 : 1);
    /// <summary>Its character: what the author has set, else what its kind is like.</summary>
    public static long AggressionOf(CharacterDefinition character) => character.Nature?.Aggression ?? (BeastOf(character.MotionSet) is { } beast ? LifeOf(KindOf(beast)).Aggression : 0);
}
