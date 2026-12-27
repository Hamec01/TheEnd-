using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>How one kind of animal lives: whom it eats, how it breeds, how it bears company. Numbers of a single animal are in its character.</summary>
public sealed record BeastLife(string Kind, IReadOnlyList<string> Prey)
{
    /// <summary>Runs from everybody instead of fighting.</summary>
    public bool Timid { get; init; }
    /// <summary>Feeds on what grows: stands with its head in the grass.</summary>
    public bool Grazes { get; init; }
    /// <summary>The grown ones keep apart; only the young stay with their mother.</summary>
    public bool Lone { get; init; }
    /// <summary>Hunts small game but hides from people and from bigger hunters.</summary>
    public bool Shy { get; init; }
    /// <summary>Fights head-on: no circling, no pretended attacks.</summary>
    public bool Charges { get; init; }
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
    public const string Prefix = "beast:", Pack = "chibi-wolves-v1", OtherPack = "chibi-beasts-v1";
    public static readonly IReadOnlyList<(string MotionSet, string Name)> All = [("beast:wolf_grey", "Серый волк"), ("beast:wolf_black", "Чёрный волк"), ("beast:wolf_white", "Белый волк"), ("beast:hare_grey", "Серый заяц"),
        ("beast:deer_stag", "Олень"), ("beast:deer_doe", "Олениха"), ("beast:boar_brown", "Вепрь"), ("beast:fox_red", "Лиса"), ("beast:bear_brown", "Бурый медведь")];
    /// <summary>The thickest body there is.</summary>
    public const double MostGirth = 2.2;
    private static readonly BeastLife Unknown = new("", []) { Aggression = 20 };
    private static readonly Dictionary<string, BeastLife> Lives = new BeastLife[]
    {
        new("wolf", ["hare", "deer", "boar"]) { Aggression = 35, Litter = 2, Pack = true },
        new("hare", []) { Timid = true, Grazes = true, Food = 90, GrowHours = 60, BirthHours = 9, ComeHours = 72, Litter = 2, WalkMetres = .6, RunMetres = 1.5 },
        new("deer", []) { Timid = true, Grazes = true, FleesAt = 9, Food = 260, BirthHours = 60, ComeHours = 96, Hunters = 2, WalkMetres = 1.3, RunMetres = 3.2 },
        new("boar", []) { Grazes = true, Charges = true, Aggression = 20, Food = 240, BirthHours = 60, ComeHours = 96, Litter = 3, Hunters = 3, WorthAt = 60, WalkMetres = 1, RunMetres = 2.2 },
        new("fox", ["hare"]) { Lone = true, Shy = true, MostHunger = 70, BirthHours = 96, Litter = 2, WalkMetres = .8, RunMetres = 2 },
        new("bear", ["deer"]) { Lone = true, Grazes = true, Force = 3, Size = 2, Girth = MostGirth, Charges = true, Aggression = 40, MostHunger = 65, Food = 300, GrowHours = 360, BirthHours = 168, ComeHours = 168, WalkMetres = 2.6, RunMetres = 5 }
    }.ToDictionary(life => life.Kind, StringComparer.Ordinal);
    public static BeastLife LifeOf(string kind) => Lives.GetValueOrDefault(kind) ?? Unknown;
    /// <summary>"wolf_grey" of "beast:wolf_grey"; null for people.</summary>
    public static string? BeastOf(string? motionSet) => motionSet is not null && motionSet.StartsWith(Prefix, StringComparison.Ordinal) ? motionSet[Prefix.Length..] : null;
    /// <summary>A stag runs like the others, but one who has caught up with it meets its horns.</summary>
    public static bool Horned(string? beast) => beast == "deer_stag";
    /// <summary>The folder with the pictures of this animal.</summary>
    public static string PackOf(string beast) => KindOf(beast) == "wolf" ? Pack : OtherPack;
    /// <summary>The movements were painted at different sizes: how much each is drawn larger so that the head is the same as in the snarl.</summary>
    public static float SizeOf(string beast, string action) => KindOf(beast) != "wolf" ? (float)LifeOf(KindOf(beast)).Size : action switch { "run" => 1.15f, "sleep" => .87f, "howl" => .9f, _ => 1 };
    /// <summary>"wolf" of "wolf_grey": those of one kind keep together whatever their colour.</summary>
    public static string KindOf(string beast) => beast.Split('_')[0];
    /// <summary>From this share of growth on one fights and hunts with the others.</summary>
    public const double Grown = .6;
    /// <summary>The young are the grown ones drawn smaller; a leader is a little bigger.</summary>
    public static double SizeOf(double growth, bool leader) => (.45 + .55 * Math.Clamp(growth, 0, 1)) * (leader ? 1.08 : 1);
    /// <summary>Its character: what the author has set, else what its kind is like.</summary>
    public static long AggressionOf(CharacterDefinition character) => character.Nature?.Aggression ?? (BeastOf(character.MotionSet) is { } beast ? LifeOf(KindOf(beast)).Aggression : 0);
}
