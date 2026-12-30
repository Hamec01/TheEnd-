namespace TheEnd.Runtime.Library;

/// <summary>A ball of dry grass on its way over the sand.</summary>
public readonly record struct Tumbleweed(double X, double Z, double High, double Turn, double Size, double Alpha);

/// <summary>
/// The wind of the desert, worked out from the place and the time alone: nothing is kept, so it costs the same on any map.
/// It comes in gusts from the west, as <see cref="WindLaw"/> bends the trees, and between them the desert is still.
/// </summary>
public static partial class DesertWind
{
    /// <summary>Metres a second the gusts travel.</summary>
    public const double Speed = 6;
    /// <summary>The ground the wind lifts sand from.</summary>
    public static bool Sandy(TerrainMaterial? ground) => ground?.Id is "sand" or "desert" or "bonesand" or "duskdesert" or "rocksand";
    /// <summary>0 still .. 1 a strong gust. Wet sand does not fly.</summary>
    public static double Blow(double x, double z, double time, double rain = 0)
    {
        var spell = Math.Clamp((TerrainRaster.WorldNoise(time / 14, 7.3) - .3) * 2.6, 0, 1); // a quarter of a minute of wind, then quiet
        var gust = Math.Clamp((TerrainRaster.WorldNoise((x - time * Speed) / 26, z / 34) - .33) * 2.6, 0, 1);
        return Math.Clamp(.3 + .7 * spell, 0, 1) * gust * Math.Clamp(1 - rain * 4, 0, 1);
    }

    private const double Lane = 38, Life = 13;
    /// <summary>The tumbleweeds in a box. Only where the whole way is sand.</summary>
    public static IEnumerable<Tumbleweed> Tumbleweeds(double left, double top, double right, double bottom, double time, Func<double, double, bool> sandy, double rain = 0)
    {
        if (rain > .1) yield break;
        for (var j = (long)Math.Floor(top / Lane) - 1; j * Lane < bottom + Lane; j++)
            for (var i = (long)Math.Floor((left - Lane * 2) / Lane); i * Lane < right; i++)
            {
                var turn = time / Life + Roll(i, j, 1); var n = (long)Math.Floor(turn); if (Roll(i, j, n * 7 + 2) > .3) continue;
                double t = (turn - n) * Life, pace = 2.6 + 2.2 * Roll(i, j, n * 7 + 3), size = .55 + .45 * Roll(i, j, n * 7 + 4);
                double x0 = (i + Roll(i, j, n * 7 + 5)) * Lane, z0 = (j + Roll(i, j, n * 7 + 6)) * Lane, drift = (Roll(i, j, n * 7 + 8) - .5) * .5;
                double Way(double s) => pace * (s + .5 * Math.Sin(s * 1.3)); double x = x0 + Way(t), z = z0 + drift * Way(t);
                if (x < left - 2 || x > right + 2 || z < top - 2 || z > bottom + 3) continue;
                var open = true; for (var k = 0; k <= 8 && open; k++) open = sandy(x0 + Way(Life * k / 8), z0 + drift * Way(Life * k / 8)); if (!open) continue;
                // It hops: long low arcs, now higher, now lower.
                var hop = Math.Abs(Math.Sin(t * 2.4)) * (.12 + .4 * Math.Abs(Math.Sin(t * .7 + n)));
                yield return new(x, z, hop, Way(t) / (size / 2), size, Math.Clamp(Math.Min(t, Life - t) / 1.2, 0, 1));
            }
    }

    internal static double Roll(long x, long z, long k)
    {
        unchecked { var h = (uint)(x * 374761393 + z * 668265263 + k * 974634777); h = (h ^ (h >> 13)) * 1274126177; h = (h ^ (h >> 16)) * 2246822519; h ^= h >> 13; return h / (uint.MaxValue + 1.0); }
    }
}
