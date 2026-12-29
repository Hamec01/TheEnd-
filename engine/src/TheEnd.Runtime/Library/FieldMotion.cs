namespace TheEnd.Runtime.Library;

/// <summary>
/// How the work in the field looks: where the hands are and how the tool lies at each moment of a stroke. Composer units, feet at the origin,
/// y down, the figure looking right. What flies (clods, seeds, straw) is worked out from the same stroke, so nothing is kept.
/// </summary>
public static class FieldMotion
{
    public const string Hoe = "props_3", SeedBag = "work_tools_5", Scythe = "work_tools_6", Sheaf = "work_tools_7";
    /// <summary>When in a stroke the hoe lands, the seed leaves the hand, the scythe cuts.</summary>
    public const double Lands = .6;

    /// <summary>The flail: how long its handle and its beater are, in units; the picture of the handle is gripped this share from its lower end.</summary>
    public const double FlailHandle = 115, FlailBeater = 72, FlailGrip = .1;
    /// <summary>The upper stone: its middle before the feet, how far out its handle stands, and how flat its round is seen.</summary>
    public const double StoneX = 78, StoneY = -49, StoneRound = 27, StoneFlat = .34;

    /// <summary>The hand at the end of the handle, the turn of the tool from upright (radians, forward), and the other hand when it is not on the handle.</summary>
    public readonly record struct Pose(double X, double Y, double Turn, double OtherX = 0, double OtherY = 0);

    public static string? ToolOf(string? work) => work switch { "plough" => Hoe, "sow" => SeedBag, "reap" => Scythe, _ => null };
    public static string? ClipOf(string? work) => work switch { "plough" => "plough", "sow" => "sow_seeds", "reap" => "scythe_harvest", "carry" => "carry", "thresh" => "plough", "grind" => "quern_grind", "gather" => "gather", "knead" => "knead_dough", "bake" => "deposit", "drink" => "gather", _ => null };
    /// <summary>The baker's and the gatherer's work.</summary>
    public static bool Trades(string? work) => work is "gather" or "knead" or "bake" or "drink";
    /// <summary>Stands and works at one place.</summary>
    public static bool Works(string? work) => work is not null and not "carry" && ClipOf(work) is not null;
    /// <summary>Strokes to a bed; the work ends together with the last of them.</summary>
    public static int Strokes(string? work) => work switch { "plough" => 5, "sow" => 3, "reap" => 4, "thresh" => 6, "grind" => 5, "gather" => 4, "knead" => 6, "bake" => 2, "drink" => 2, _ => 1 };
    /// <summary>Where in the present stroke one is, 0..1, and which stroke it is.</summary>
    public static (double Share, int Stroke) StrokeAt(string? work, double done)
    {
        var all = Math.Clamp(done, 0, 1) * Strokes(work); var stroke = Math.Min((int)all, Strokes(work) - 1); return (Math.Min(all - stroke, 1), stroke);
    }

    public static Pose At(string? work, double t) => work switch
    {
        // Up over the shoulder slowly, down at once, a pull towards oneself.
        "plough" => Between(t, (0, 34, -44, 1.5), (.4, 56, -66, .45), (Lands, 34, -46, 2.0), (.78, 20, -44, 1.92), (1, 34, -44, 1.5)),
        // Across the ground from the far side to the near one, and back above it.
        "reap" => Between(t, (0, 34, -52, 1.5), (.34, 58, -62, 1.12), (.7, 6, -48, 1.85), (1, 34, -52, 1.5)),
        // From the bag and out in a wide throw.
        "sow" => Between(t, (0, 14, -48, 0), (.3, 10, -46, 0), (Lands, 96, -72, 0), (.75, 88, -50, 0), (1, 14, -48, 0)) with { OtherX = -12, OtherY = -40 },
        // Up behind the shoulder and down flat on the sheaves.
        "thresh" => Between(t, (0, 30, -44, 1.72), (.38, 14, -64, -.4), (Lands, 30, -44, 1.72), (1, 30, -44, 1.72)),
        // Round and round, the other hand feeds the grain in.
        "grind" => new(StoneX + StoneRound * Math.Cos(t * Math.Tau), StoneY + StoneRound * StoneFlat * Math.Sin(t * Math.Tau) - 22, 0, StoneX - 20 + 6 * Math.Sin(t * Math.Tau), StoneY - 14),
        // Out to the branch and back to the basket at the feet; apples hang higher than the head.
        "gather" => Between(t, (0, 10, -40, 0), (.42, 62, -52, 0), (.55, 60, -48, 0), (1, 10, -40, 0)) with { OtherX = -22, OtherY = -34 },
        "gather_high" => Between(t, (0, 10, -44, 0), (.42, 66, -138, 0), (.55, 62, -128, 0), (1, 10, -44, 0)) with { OtherX = -22, OtherY = -34 },
        // Both hands press the dough away and pull it back.
        "knead" => new(70 + 13 * Math.Sin(t * Math.Tau), -84 + 7 * Math.Abs(Math.Cos(t * Math.Tau)), 0, 58 + 13 * Math.Sin(t * Math.Tau), -80 + 7 * Math.Abs(Math.Cos(t * Math.Tau))),
        // The peel goes into the oven and comes out again.
        "bake" => Between(t, (0, 16, -64, 1.25), (.45, 62, -78, 1.2), (.55, 62, -78, 1.2), (1, 16, -64, 1.25)),
        // A mug in both hands: down to the water, up to the mouth and tipped, a little while there.
        "drink" => Between(t, (0, 40, -44, 0), (.18, 50, -34, .25), (.48, 31, -62, 0), (.62, 29, -70, -.5), (.84, 28, -72, -.7), (1, 40, -44, 0)) is var mug ? mug with { OtherX = mug.X - 9, OtherY = mug.Y + 10 } : default,
        _ => new(20, -40, 0)
    };
    /// <summary>Which way the beater points from the end of the handle, from upright forward: on the sheaves it lies flat, raised it hangs behind and whirls over.</summary>
    public static double Beater(double t)
    {
        const double lies = 1.9, hangs = 3.35; double Ease(double s) => s * s * (3 - 2 * s); t = Math.Clamp(t, 0, 1);
        return t < .38 ? lies + (hangs - lies) * Ease(t / .38) : t < Lands ? hangs - Math.Tau + (lies - hangs + Math.Tau) * Ease((t - .38) / (Lands - .38)) : lies;
    }
    private static Pose Between(double t, params (double At, double X, double Y, double Turn)[] keys)
    {
        t = Math.Clamp(t, 0, 1); var i = 1; while (i < keys.Length - 1 && t > keys[i].At) i++;
        var (a, b) = (keys[i - 1], keys[i]); var s = (t - a.At) / (b.At - a.At); s = s * s * (3 - 2 * s);
        return new(a.X + (b.X - a.X) * s, a.Y + (b.Y - a.Y) * s, a.Turn + (b.Turn - a.Turn) * s);
    }

    /// <summary>A flying bit: where it is, how it is turned and how much of it is still seen.</summary>
    public readonly record struct Bit(double X, double Y, double Turn, double Size, double Shown);
    /// <summary>What flies in this stroke: clods from under the hoe, seeds from the hand, straw and ears from the scythe.</summary>
    public static IEnumerable<Bit> Flying(string? work, double t, int seed)
    {
        var life = work == "sow" ? .32 : .4; var age = (t - (work == "sow" ? .5 : Lands - .06)) / life; if (work is "bake" || work != "grind" && age is < 0 or > 1 || !Works(work)) yield break;
        if (work == "drink") { for (var i = 0; i < 5; i++) { double a = Roll(seed, i, 1), b = Roll(seed, i, 2); yield return new(26 + a * 16, -64 + age * age * 56 + b * 8, 0, 4 + b * 3, Math.Min(1, (1 - age) * 3)); } yield break; }
        if (Trades(work)) { for (var i = 0; i < (work == "knead" ? 6 : 4); i++) { double a = Roll(seed, i, 1), b = Roll(seed, i, 2); yield return new(64 + (a - .5) * 44, (work == "knead" ? -82 : -54) - Math.Sin(age * Math.PI) * 12 * b + age * 26 * a, a * 6 + age * 4, work == "knead" ? 3 + b * 3 : 5 + b * 3, Math.Min(1, (1 - age) * 3)); } yield break; }
        if (work == "grind") { for (var i = 0; i < 9; i++) { double a = Roll(seed % 97, i, 1), down = (t + Roll(seed % 97, i, 2)) % 1; yield return new(StoneX - 40 + a * 80, -27 + down * 20 + 8 * Math.Sin(a * Math.PI), a * 6, 3.5 + a * 2, Math.Min(1, (1 - down) * 2)); } yield break; }
        var count = work switch { "plough" => 7, "sow" => 20, "thresh" => 14, _ => 12 };
        for (var i = 0; i < count; i++)
        {
            double a = Roll(seed, i, 1), b = Roll(seed, i, 2), c = Roll(seed, i, 3); var fade = Math.Min(1, (1 - age) * 3);
            if (work == "sow")
            {
                // Each from the hand to its own place on the bed.
                double tx = 60 + a * 110, ty = -45 + b * 75; yield return new(86 + (tx - 86) * age, -66 + (ty + 66) * age - Math.Sin(age * Math.PI) * (14 + 16 * c), c * 6 + age * 5, 5 + c * 2, fade);
            }
            else if (work == "plough") yield return new(120 + (a - .5) * 70 * (.3 + age), 2 - Math.Sin(age * Math.PI) * (22 + 42 * b) + (c - .5) * 14, a * 6 + age * 8, 6 + c * 7, fade);
            else if (work == "thresh") yield return new(158 + (a - .5) * 90 * (.4 + age), -8 - Math.Sin(age * Math.PI) * (20 + 60 * c) + b * 16, a * 6 + (b - .5) * age * 14, i % 3 == 0 ? 5 : 10 + c * 8, fade);
            else yield return new(85 + (a - .5) * 60 - age * 45 * b, -28 - Math.Sin(age * Math.PI) * (26 + 58 * c) + b * 34 * age, a * 6 + (b - .5) * age * 14, 12 + c * 10, fade);
        }
    }
    /// <summary>Sheaves of a stack by its door: so many are drawn, the rest is thought of. Metres from its place, back to front and from the ground up.</summary>
    public static IEnumerable<(double X, double Y)> Stack(long sheaves)
    {
        var left = (int)Math.Min(sheaves, 17);
        foreach (var (count, y) in new[] { (5, -.22), (4, 0.0), (4, -.66), (3, -.46), (1, -1.0) })
        {
            var here = Math.Min(left, count); for (var i = 0; i < here; i++) yield return ((i - (here - 1) / 2.0) * .36, y); if ((left -= here) <= 0) yield break;
        }
    }
    /// <summary>Sacks of grain or flour: one for every six measures, five at most, back to front.</summary>
    public static IEnumerable<(double X, double Y)> Sacks(long many)
    {
        var count = (int)Math.Clamp((many + 5) / 6, 1, 5); (double, double)[] places = [(-.24, 0), (.24, .02), (0, .1), (-.42, .14), (.42, .15)];
        return places.Take(count).Select(p => count == 1 ? (0.0, 0.0) : p).OrderBy(p => p.Item2);
    }
    private static double Roll(int seed, int i, int k)
    {
        unchecked { var h = (uint)(seed * 374761393 + i * 668265263 + k * 974634777); h = (h ^ (h >> 13)) * 1274126177; h = (h ^ (h >> 16)) * 2246822519; h ^= h >> 13; return h / (uint.MaxValue + 1.0); }
    }
}
