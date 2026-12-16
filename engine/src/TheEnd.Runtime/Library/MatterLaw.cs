namespace TheEnd.Runtime.Library;

/// <summary>How heavy a thing is and whether it stands loose. <see cref="Grip"/> is the friction with the ground: wheels have little.</summary>
public readonly record struct Matter(double Mass, bool Loose, double Grip = MatterLaw.Grip);

/// <summary>
/// Laws of weight. Everything loose can be moved by anybody strong enough: whether a thing gives way is decided by its weight and its
/// friction, not by a list. Houses, trees and mountains are rooted. Units are real: kilograms, metres, newtons, kg·m/s.
/// </summary>
public static class MatterLaw
{
    public const double Gravity = 9.8, Grip = .6;
    /// <summary>How hard a grown person pushes while walking, newtons, and what they weigh.</summary>
    public const double ManPush = 900, ManMass = 80;
    /// <summary>Nothing is thrown faster than this, m/s.</summary>
    public const double Fastest = 14;
    /// <summary>Wet ground holds worse: at most by this share.</summary>
    public const double WetLoss = .35;

    private static readonly (string Part, Matter Matter)[] Known =
    [
        ("rain_barrel", new(90, true)), ("market_cart", new(220, true, .12)), ("carved_bench", new(70, true)), ("flower_planter", new(140, true)),
        ("birch_log", new(110, true)), ("hollow_log", new(90, true)), ("moss_log", new(180, true)), ("fallen_log", new(260, true)),
        ("moss_boulders", new(1400, true)), ("granite", new(1600, true)), ("slate", new(700, true)), ("sandstone", new(900, true)),
        ("matter_v1_crate", new(35, true)), ("matter_v1_barrel", new(60, true)), ("matter_v1_pot", new(12, true)), ("matter_v1_sack", new(45, true)), ("matter_v1_basket", new(5, true)), ("matter_v1_plank_pile", new(130, true)), ("matter_v1_brazier", new(85, true))
    ];
    /// <summary>What a library thing weighs. Unknown things are rooted until the author says otherwise.</summary>
    public static Matter Of(string? libraryId)
    {
        if (libraryId is not null && !libraryId.Contains("range", StringComparison.Ordinal)) foreach (var (part, matter) in Known) if (libraryId.EndsWith(part, StringComparison.Ordinal)) return matter;
        return new(1000, false);
    }

    /// <summary>Force that keeps a thing in place, newtons.</summary>
    public static double Hold(double mass, double grip, double wet = 0) => mass * Gravity * grip * (1 - WetLoss * Math.Clamp(wet, 0, 1));
    /// <summary>How fast somebody walks while pushing, as a share of their pace; 0 when the thing does not give way.</summary>
    public static double PushPace(double force, double mass, double grip, double wet = 0)
    {
        var hold = Hold(mass, grip, wet); return hold >= force ? 0 : Math.Clamp(1 - hold / force, .12, .85);
    }
    /// <summary>Speed a blow of so many kg·m/s gives.</summary>
    public static double Speed(double impulse, double mass) => Math.Min(Fastest, impulse / Math.Max(1, mass));
    /// <summary>How hard a blow or a spell pushes when the author did not say: from its damage.</summary>
    public static double BlowOf(double damage) => Math.Min(320, 50 + damage * 8);
    public static double SpellOf(double damage) => Math.Min(600, 80 + damage * 9);
}
