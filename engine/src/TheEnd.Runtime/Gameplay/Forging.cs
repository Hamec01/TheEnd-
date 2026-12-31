using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// The smith's work at a blade, move by move (docs/SMITHING.ru.md, section 2). A first draft: every number of it is here.
/// Knows nothing of the world: takes the state of the blank and gives the next one, so the checks can play it by themselves.
/// </summary>
public static class Forging
{
    public const string Hearth = "hearth", Anvil = "anvil", Barrel = "barrel", Stone = "stone";
    public const string Empty = "empty", Works = "forge", Grinds = "grind", Fits = "fit", Done = "done", Scrap = "scrap";
    /// <summary>A place of the smithy: how far from its middle one stands at it, half its width for a click, and how far to the side of who stands the thing itself is.</summary>
    public sealed record Station(string Id, string Name, double Dx, double Half, double Aside = 0);
    public static readonly IReadOnlyList<Station> Stations = [new(Hearth, "Горн", -2.3, 1.1, -.95), new(Anvil, "Наковальня", 0, .95), new(Barrel, "Бочка", 1.9, .5), new(Stone, "Точило", 3.6, .95)];

    /// <summary>Heat: below Workable the iron cracks under the hammer, from Hot it gives way easier, from White twice as easy, past Burns it is on fire.</summary>
    public const double Workable = .42, Hot = .68, White = .88, Burns = 1, MostHeat = 1.2;
    public const double Pumps = .3, Coals = .4, AirCools = .06, BurnsOut = 1.6, BurnCost = 10;
    /// <summary>The bright spot: how long it runs, how near in time and in metres a blow must be.</summary>
    public const double SlowSpot = .95, FastSpot = .55, SpotHurry = .045, SpotWaits = .24, PerfectTime = .1, PerfectMetres = .1, GoodMetres = .19, HammerRest = .2;
    public const long MostCracks = 3, MostFolds = 3;
    /// <summary>In the barrel: how fast the heat leaves, and the heat to take the blade out at.</summary>
    public const double WaterCools = .32, TakeFrom = .32, TakeTo = .15, Bursts = .05;
    public const int EdgeParts = 10; public const double Sharp = .4, Blued = 1;

    public static ForgeState Begin(double x, double z, long seed) => Spot(new()
    {
        X = x, Z = z, Seed = seed, Stage = Works, Heat = 0, Burnt = 0, Shape = 0, Quality = 20, Combo = 0, Folds = 0, Cracks = 0, SpotFrom = .5, SpotTo = .5, SpotTime = 0, Blows = 0, Rest = 0,
        Held = false, Aim = .5, Dipped = false, DipHeat = 0, Edge = [.. new double[EdgeParts]], Mark = "", MarkAt = .5, Marks = 0, Seconds = 0
    });
    /// <summary>The smithy with a cold hearth and nothing in it.</summary>
    public static ForgeState Vacant(double x, double z, long seed) => Begin(x, z, seed) with { Stage = Empty };
    /// <summary>No blank is being worked at.</summary>
    public static bool Over(ForgeState f) => f.Stage is Done or Scrap or Empty;
    public static Station? StationAt(ForgeState f, double x, double z) => z - f.Z is < -1.5 or > .75 ? null : Stations.FirstOrDefault(s => Math.Abs(x - f.X - s.Dx - s.Aside) <= s.Half);
    /// <summary>The place whose work is at hand for one standing here; none on the way between them, when the blank is in the tongs.</summary>
    public static string? At(ForgeState f, double x, double z) => Math.Abs(z - f.Z) > .5 ? null : Stations.FirstOrDefault(s => Math.Abs(x - f.X - s.Dx) < .4)?.Id;
    /// <summary>The blade grows under the hammer, metres. Larger than life, so that it can be aimed at.</summary>
    public static double Long(ForgeState f) => .7 + .7 * f.Shape;
    /// <summary>The share of the blade under this place of the world; outside 0 to 1 is past its ends.</summary>
    public static double Along(ForgeState f, string station, double x) => (x - f.X - Stations.First(s => s.Id == station).Dx) / Long(f) + .5;
    public static double SpotSpan(ForgeState f) => Math.Max(FastSpot, SlowSpot - SpotHurry * f.Combo);
    public static double SpotNow(ForgeState f) { var t = Math.Clamp(f.SpotTime / SpotSpan(f), 0, 1); return f.SpotFrom + (f.SpotTo - f.SpotFrom) * t * t * (3 - 2 * t); }
    /// <summary>The most this metal can give before it is folded once more.</summary>
    public static double Best(ForgeState f) => 55 + 12 * f.Folds;
    public static double FoldRisk(ForgeState f) => Math.Min(.9, .1 + .1 * f.Folds + .1 * f.Cracks);
    public static bool MayFold(ForgeState f) => f.Stage == Works && !f.Dipped && f.Shape >= 1 && f.Folds < MostFolds && f.Heat >= Workable;
    public static readonly IReadOnlyList<string> Tiers = ["грубый", "обычный", "добротный", "отличный", "мастерский", "шедевр"];
    public static int TierAt(double quality) => quality < 25 ? 0 : quality < 45 ? 1 : quality < 62 ? 2 : quality < 78 ? 3 : quality < 92 ? 4 : 5;
    public static string Tier(double quality) => Tiers[TierAt(quality)];
    /// <summary>The harm of the iron sword the blade becomes; the bought one has 19 (docs/RECIPES.ru.md).</summary>
    public static double HarmAt(int tier) => tier switch { 0 => 15, 1 => 17, 2 => 19, 3 => 21, 4 => 23, _ => 25 };
    public static double Harm(double quality) => HarmAt(TierAt(quality));
    public static long Teaches(ForgeState f) => f.Stage == Done ? 20 + (long)f.Quality : 5;

    /// <summary>A throw settled beforehand by the blank itself: loading a save does not change it.</summary>
    public static double Dice(long seed, long n) { unchecked { var h = (ulong)seed * 0x9E3779B97F4A7C15UL + (ulong)n * 0xBF58476D1CE4E5B9UL; h = (h ^ (h >> 30)) * 0x94D049BB133111EBUL; h ^= h >> 31; return (h >> 11) / (double)(1UL << 53); } }

    private static ForgeState Say(ForgeState f, string mark, double? at = null) => f with { Mark = mark, MarkAt = Math.Clamp(at ?? f.MarkAt, 0, 1), Marks = f.Marks + 1 };
    private static ForgeState Better(ForgeState f, double by) => f with { Quality = by < 0 ? Math.Max(0, f.Quality + by) : Math.Max(f.Quality, Math.Min(Best(f), f.Quality + by)) };
    private static ForgeState Ruin(ForgeState f, string mark) => Say(f with { Stage = Scrap, Dipped = false, Combo = 0, Held = false }, mark);
    private static ForgeState Spot(ForgeState f)
    {
        // Never close to where it was: the hand has to follow.
        var away = .28 + .5 * Dice(f.Seed, f.Blows); var right = f.SpotTo + away <= .94; var left = f.SpotTo - away >= .06; var to = right && (!left || Dice(f.Seed, f.Blows + 5000) < .5) ? f.SpotTo + away : f.SpotTo - away;
        return f with { SpotFrom = f.SpotTo, SpotTo = Math.Clamp(to, .06, .94), SpotTime = 0, Blows = f.Blows + 1 };
    }

    /// <summary>Time goes on. At: where the smith stands with the blank.</summary>
    public static ForgeState Step(ForgeState f, string? at, double dt)
    {
        if (Over(f) || f.Stage == Fits) return f; // A finished blade is fitted in one's own time.
        f = f with { Seconds = f.Seconds + dt, Rest = Math.Max(0, f.Rest - dt) };
        if (f.Stage == Grinds)
        {
            if (at != Stone || !f.Held) return f;
            var n = Math.Clamp((int)(f.Aim * EdgeParts), 0, EdgeParts - 1); var was = f.Edge[n]; List<double> edge = [.. f.Edge]; edge[n] = was + dt; f = f with { Edge = edge };
            if (was < Blued && edge[n] >= Blued) f = Say(f with { Quality = Math.Max(0, f.Quality - 6) }, "blue", f.Aim);
            else if (was < Sharp && edge[n] >= Sharp) f = Say(f with { Quality = Math.Min(100, f.Quality + .5) }, "edge", f.Aim);
            return edge.TrueForAll(e => e >= Sharp) ? Finish(f) : f;
        }
        if (f.Dipped)
        {
            if (at != Barrel) return Lift(f);
            f = f with { Heat = Math.Max(0, f.Heat - WaterCools * dt) }; return f.Heat <= Bursts ? Ruin(f, "burst") : f;
        }
        if (at != Hearth) f = f with { Heat = Math.Max(0, f.Heat - AirCools * (.6 + f.Heat) * dt) };
        else if (f.Held) f = f with { Heat = Math.Min(MostHeat, f.Heat + Pumps * dt) };
        else f = f with { Heat = f.Heat < Coals ? Math.Min(Coals, f.Heat + .1 * dt) : Math.Max(Coals, f.Heat - .05 * dt) };
        if (f.Heat > Burns)
        {
            f = Better(f with { Burnt = f.Burnt + dt }, -BurnCost * dt); if (f.Burnt >= BurnsOut) return Ruin(f, "burn");
        }
        if (at != Anvil || f.Heat < Workable) return f with { SpotTime = 0, Combo = at == Anvil ? f.Combo : 0 };
        f = f with { SpotTime = f.SpotTime + dt };
        return f.SpotTime > SpotSpan(f) + SpotWaits ? Spot(f with { Combo = 0 }) : f; // Waited too long: it has run on.
    }
    /// <summary>The hammer comes down on this place of the blade.</summary>
    public static ForgeState Strike(ForgeState f, double along)
    {
        if (f.Stage != Works || f.Rest > 0) return f; f = f with { Rest = HammerRest };
        if (f.Heat < Workable) { f = Better(f with { Cracks = f.Cracks + 1, Combo = 0 }, -5); return f.Cracks >= MostCracks ? Ruin(f, "burst") : Say(f, "cold", along); }
        double off = Math.Abs(along - f.SpotTo) * Long(f), late = Math.Abs(f.SpotTime - SpotSpan(f)); var perfect = off <= PerfectMetres && late <= PerfectTime;
        if (!perfect && (off > GoodMetres || late > SpotWaits)) return Spot(Say(Better(f with { Combo = 0 }, -3), "miss", along));
        var power = f.Heat >= White ? 1.8 : f.Heat >= Hot ? 1.3 : 1; var combo = f.Combo + 1;
        f = f with { Shape = Math.Min(1, f.Shape + (perfect ? .055 : .042) * power), Combo = combo };
        return Spot(Say(Better(f, perfect ? 1.8 + Math.Min(1.4, combo * .12) : .7), perfect ? "perfect" : "good", along));
    }
    /// <summary>One more fold: better metal, or two halves of it.</summary>
    public static ForgeState Fold(ForgeState f) => !MayFold(f) ? f : Dice(f.Seed, 9000 + f.Folds) < FoldRisk(f) ? Ruin(f, "burst") : Say(Better(f with { Folds = f.Folds + 1, Shape = .5, Combo = 0 }, 6), "fold", .5);
    public static ForgeState Dip(ForgeState f) => f.Stage != Works || f.Dipped ? f : f.Shape < 1 ? Say(f, "early") : Say(f with { Dipped = true, DipHeat = f.Heat }, "dip");
    public static ForgeState Lift(ForgeState f)
    {
        if (!f.Dipped) return f; var cold = f.DipHeat < .5; var (by, mark) = cold ? (-20, "soft") : f.Heat > .46 ? (-15, "soft") : f.Heat > TakeFrom ? (-4, "softish") : f.Heat >= TakeTo ? (6, "hard") : (-6, "brittle");
        return Say(f with { Dipped = false, Stage = Grinds, Heat = 0, Held = false, Quality = Math.Clamp(f.Quality + by, 0, 100) }, mark);
    }
    /// <summary>The blade is taken as it is; what has not been ground stays blunt.</summary>
    public static ForgeState Finish(ForgeState f) => f.Stage != Grinds ? f : Say(f with { Stage = Done, Held = false, Quality = Math.Max(0, f.Quality - 2 * f.Edge.Count(e => e < Sharp)) }, "done");
}
