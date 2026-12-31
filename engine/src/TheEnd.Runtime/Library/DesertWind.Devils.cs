using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;

namespace TheEnd.Runtime.Library;

/// <summary>A small whirl of dust. Tall: metres of the whole picture; Frame goes on between whole numbers, the next picture shows through by the fraction.</summary>
public readonly record struct DustDevil(double X, double Z, double Tall, int Frame, int Next, double On, double Alpha, bool Flip);
/// <summary>A leaf or a rag in the air.</summary>
public readonly record struct BlownScrap(double X, double Z, double High, double Turn, double Size, double Frame, double Alpha, bool Rag);

/// <summary>What the artist drew for the wind: when and where it comes. As all of it, from the place and the time alone.</summary>
public static partial class DesertWind
{
    public const string Pack = "telfaren-wind-v1"; public const int DevilFrames = 12, DriftFrames = 8, ScrapFrames = 4;
    /// <summary>Dry open land where a whirl or a tumbleweed may come by; sand itself flies only from <see cref="Sandy"/> ground.</summary>
    public static bool Dry(TerrainMaterial? ground) => Sandy(ground) || ground?.Id is "redstone" or "redclay" or "saltflat";

    private const double DevilLane = 48;
    /// <summary>The whirls in a box: a walk through the desert meets one every few minutes, sometimes two together.</summary>
    public static IEnumerable<DustDevil> Devils(double left, double top, double right, double bottom, double time, Func<double, double, bool> dry, double rain = 0)
    {
        if (rain > .1) yield break;
        for (var j = (long)Math.Floor((top - 20) / DevilLane); j * DevilLane < bottom + 20; j++)
            for (var i = (long)Math.Floor((left - 50) / DevilLane); i * DevilLane < right + 10; i++)
            {
                var life = 11 + 8 * Roll(i, j, 61); var turn = time / life + Roll(i, j, 62); var n = (long)Math.Floor(turn); if (Roll(i, j, n * 11 + 63) > .16) continue;
                double t = (turn - n) * life, pace = 1 + 1.4 * Roll(i, j, n * 11 + 64), sway = Roll(i, j, n * 11 + 65) * 6; double x0 = (i + Roll(i, j, n * 11 + 66)) * DevilLane, z0 = (j + Roll(i, j, n * 11 + 67)) * DevilLane;
                // It wanders with the wind, never straight.
                double X(double s) => x0 + pace * s + 1.3 * Math.Sin(s * .7 + sway); double Z(double s) => z0 + 1.6 * Math.Sin(s * .45 + sway * 2);
                double x = X(t), z = Z(t); if (x < left - 3 || x > right + 3 || z < top - 1 || z > bottom + 10) continue;
                var open = true; for (var k = 0; k <= 8 && open; k++) open = dry(X(life * k / 8), Z(life * k / 8)); if (!open) continue;
                // The first pictures are its birth, the last its end; between them it turns on the full ones.
                const double fps = 9, born = 3 / fps; double end = life - born; int frame, next; double at;
                if (t < born) { at = t * fps; frame = (int)at; next = frame + 1; }
                else if (t >= end) { at = 9 + (t - end) * fps; frame = Math.Min(DevilFrames - 1, (int)at); next = Math.Min(DevilFrames - 1, frame + 1); }
                else { at = (t - born) * fps; var whole = (int)at; frame = 3 + whole % 6; next = 3 + (whole + 1) % 6; }
                yield return new(x, z, 6 + 4 * Roll(i, j, n * 11 + 68), frame, next, at - Math.Floor(at), Math.Clamp(Math.Min(t, life - t) / 1.5, 0, 1), Roll(i, j, n * 11 + 69) < .5);
            }
    }

    private const double ScrapLane = 34, ScrapLife = 8;
    /// <summary>Dry leaves, and seldom a red rag of somebody's cloak, carried over the land by a gust.</summary>
    public static IEnumerable<BlownScrap> Scraps(double left, double top, double right, double bottom, double time, Func<double, double, bool> dry, double rain = 0)
    {
        if (rain > .1) yield break;
        for (var j = (long)Math.Floor((top - 4) / ScrapLane); j * ScrapLane < bottom + 4; j++)
            for (var i = (long)Math.Floor((left - 60) / ScrapLane); i * ScrapLane < right; i++)
            {
                var turn = time / ScrapLife + Roll(i, j, 81); var n = (long)Math.Floor(turn); if (Roll(i, j, n * 13 + 82) > .3) continue;
                double t = (turn - n) * ScrapLife, pace = 4 + 2.5 * Roll(i, j, n * 13 + 83), own = Roll(i, j, n * 13 + 84) * Math.Tau; double x0 = (i + Roll(i, j, n * 13 + 85)) * ScrapLane, z0 = (j + Roll(i, j, n * 13 + 86)) * ScrapLane;
                double x = x0 + pace * t + .8 * Math.Sin(t * 1.7 + own), z = z0 + .9 * Math.Sin(t * .8 + own); if (x < left - 1 || x > right + 1 || z < top - 1 || z > bottom + 4) continue;
                var open = true; for (var k = 0; k <= 5 && open; k++) open = dry(x0 + pace * ScrapLife * k / 5, z0); if (!open) continue;
                yield return new(x, z, .25 + 1.1 * (.5 + .5 * Math.Sin(t * 1.3 + own)), Math.Sin(t * 2.1 + own) * .9, .4 + .2 * Roll(i, j, n * 13 + 87), (t * 8 + own) % ScrapFrames, Math.Clamp(Math.Min(t, ScrapLife - t), 0, 1), Roll(i, j, n * 13 + 88) < .15);
            }
    }
}

/// <summary>Where people live the wind of the desert does not play: inside the zones of cities and settlements, and near any house or wall.</summary>
public sealed class LivedIn
{
    /// <summary>Metres around a house or a wall that stay quiet.</summary>
    public const double Around = 35;
    private const double Cell = 35;
    private readonly List<ZoneDefinition> zones; private readonly Dictionary<(int, int), List<(double X, double Z)>> homes = [];
    public LivedIn(ProjectDocument project)
    {
        zones = [.. project.Zones.Where(z => z.Type is "city" or "settlement")];
        foreach (var p in project.Placements) if (p.PrefabId is { } id && Built(id)) Add(p.X, p.Z);
        foreach (var wall in project.Walls)
            for (var i = 0; i + 1 < wall.Points.Count; i++)
            {
                var (a, b) = (wall.Points[i], wall.Points[i + 1]); var steps = Math.Max(1, (int)Math.Ceiling(Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Z - a.Z) * (b.Z - a.Z)) / 20)); for (var k = 0; k <= steps; k++) Add(a.X + (b.X - a.X) * k / steps, a.Z + (b.Z - a.Z) * k / steps);
            }
    }
    private static bool Built(string prefab) => prefab.StartsWith("prefab-lib-village_v1_", StringComparison.Ordinal) || prefab.StartsWith("prefab-lib-village_v2_", StringComparison.Ordinal) || prefab.StartsWith("prefab-lib-smith_v1_", StringComparison.Ordinal) || prefab.StartsWith("prefab-lib-market_v1_", StringComparison.Ordinal) || prefab.StartsWith("prefab-lib-settlement_", StringComparison.Ordinal) || prefab.StartsWith("prefab-lib-telfaren_v1_", StringComparison.Ordinal);
    private void Add(double x, double z) { var key = ((int)Math.Floor(x / Cell), (int)Math.Floor(z / Cell)); if (!homes.TryGetValue(key, out var here)) homes[key] = here = []; here.Add((x, z)); }
    public bool At(double x, double z)
    {
        foreach (var zone in zones) if (GameWorld.Contains(zone, x, z)) return true;
        int cx = (int)Math.Floor(x / Cell), cz = (int)Math.Floor(z / Cell);
        for (var j = cz - 1; j <= cz + 1; j++) for (var i = cx - 1; i <= cx + 1; i++) if (homes.TryGetValue((i, j), out var here)) foreach (var h in here) if ((h.X - x) * (h.X - x) + (h.Z - z) * (h.Z - z) < Around * Around) return true;
        return false;
    }
}
