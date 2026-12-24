using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;

namespace TheEnd.Runtime.Library;

/// <summary>The light of the day: what every colour of the world is multiplied by at an hour, and what that part of the day is called.</summary>
public static class DayLight
{
    private static readonly (double Hour, double R, double G, double B)[] Keys =
    [
        (0, .38, .44, .70), (4, .38, .44, .70), (5.5, .62, .56, .72), (6.5, 1, .82, .70), (8, 1, .96, .90), (10, 1, 1, 1),
        (16, 1, 1, 1), (18, 1, .90, .76), (19.5, .98, .70, .55), (21, .56, .52, .72), (22.5, .38, .44, .70), (24, .38, .44, .70)
    ];
    /// <summary>Light at an hour of the day with its fraction, 0..24. A rain makes it duller.</summary>
    public static (double R, double G, double B) At(double hour, double rain = 0)
    {
        hour = (hour % 24 + 24) % 24; var i = 1; while (Keys[i].Hour < hour) i++;
        var (a, b) = (Keys[i - 1], Keys[i]); var t = (hour - a.Hour) / (b.Hour - a.Hour); rain = Math.Clamp(rain, 0, 1);
        double Mix(double x, double y, double dull) => (x + (y - x) * t) * (1 - rain * (1 - dull));
        return (Mix(a.R, b.R, .76), Mix(a.G, b.G, .82), Mix(a.B, b.B, .90));
    }
    public static string Name(long hour) => hour is >= 5 and < 10 ? "утро" : hour is >= 10 and < 18 ? "день" : hour is >= 18 and < 22 ? "вечер" : "ночь";
}

/// <summary>
/// When it rains by itself: at most once in half an hour of play, not every time, and never longer than five minutes of real time.
/// Worked out from the number of the game, so it needs no place in the save and is the same after loading.
/// </summary>
public static class RainSchedule
{
    /// <summary>Thirty ticks a second.</summary>
    public const long Period = 54000, Shortest = 2700, Longest = 8700, FadeIn = 180, FadeOut = 240;
    private const double Chance = .7;

    public static bool Falls(ulong seed, long tick)
    {
        if (tick < 0) return false;
        var (start, length) = In(seed, tick / Period); return length > 0 && tick % Period >= start && tick % Period < start + length;
    }
    internal static (long Start, long Length) In(ulong seed, long period)
    {
        if (Roll(seed, period, 1) >= Chance) return (0, 0);
        var length = Shortest + (long)(Roll(seed, period, 2) * (Longest - Shortest));
        return ((long)(Roll(seed, period, 3) * (Period - length - FadeOut)), length);
    }
    private static double Roll(ulong seed, long period, ulong k)
    {
        unchecked { var h = seed * 0x9E3779B97F4A7C15 + (ulong)period * 0xBF58476D1CE4E5B9 + k * 0x94D049BB133111EB; h = (h ^ (h >> 30)) * 0xBF58476D1CE4E5B9; h = (h ^ (h >> 27)) * 0x94D049BB133111EB; h ^= h >> 31; return (h >> 11) / (double)(1UL << 53); }
    }
}

/// <summary>What is over a point.</summary>
public enum Shelter { Open, Roof, Inside }

/// <summary>
/// Where rain does not reach: under an object marked as a roof (its collision shape is the covered floor) and inside an area marked as
/// indoor, such as a cave. The game and the picture ask this one class.
/// </summary>
public sealed class ShelterMap
{
    private sealed record Roof(bool Round, double X, double Z, double Radius, double HalfWidth, double HalfDepth, double Cos, double Sin);
    private readonly ProjectDocument project;
    private readonly ChunkGrid<Roof> roofs = new(32); private readonly ChunkGrid<ZoneDefinition> inside = new(64); private readonly bool any;

    public ShelterMap(ProjectDocument project)
    {
        this.project = project;
        var prefabs = project.Prefabs.ToDictionary(p => p.Id, StringComparer.Ordinal);
        foreach (var p in project.Placements)
        {
            if (p.Kind == "npc") continue;
            if (ProjectPresentation.ResolveComponents(p, p.PrefabId is { } id ? prefabs.GetValueOrDefault(id) : null).Physics is not { Roof: true } shape) continue;
            var (x, z) = WorldLaw.FootprintCenter(p.Kind, p.X, p.Z, p.Height, shape, p.Rotation, p.FlipX == true); var turn = p.Rotation * Math.PI / 180;
            roofs.Add(new(shape.Shape == "circle", x, z, shape.Radius, shape.Width / 2, shape.Depth / 2, Math.Cos(turn), Math.Sin(turn)), x, z,
                shape.Shape == "circle" ? shape.Radius : Math.Sqrt(shape.Width * shape.Width + shape.Depth * shape.Depth) / 2); any = true;
        }
        foreach (var zone in project.Zones.Where(z => z.Indoor == true))
        {
            double x0 = zone.X, x1 = zone.X, z0 = zone.Z, z1 = zone.Z;
            if (zone.Shape == "polygon" && zone.Points is { Count: > 0 } points) (x0, x1, z0, z1) = (points.Min(p => p.X), points.Max(p => p.X), points.Min(p => p.Z), points.Max(p => p.Z));
            else { var w = zone.Shape == "circle" ? zone.Radius ?? 0 : (zone.Width ?? 0) / 2; var d = zone.Shape == "circle" ? w : (zone.Depth ?? 0) / 2; (x0, x1, z0, z1) = (x0 - w, x1 + w, z0 - d, z1 + d); }
            inside.Add(zone, (x0 + x1) / 2, (z0 + z1) / 2, Math.Max(x1 - x0, z1 - z0) / 2); any = true;
        }
    }
    public Shelter At(double x, double z)
    {
        if (x < 0 && Rooms.Around(project, x, z) is not null) return Shelter.Inside;
        if (!any) return Shelter.Open;
        foreach (var zone in inside.Near(x, z, 0)) if (GameWorld.Contains(zone, x, z)) return Shelter.Inside;
        foreach (var r in roofs.Near(x, z, 0))
        {
            double dx = x - r.X, dz = z - r.Z;
            if (r.Round ? dx * dx + dz * dz <= r.Radius * r.Radius : Math.Abs(dx * r.Cos + dz * r.Sin) <= r.HalfWidth && Math.Abs(dz * r.Cos - dx * r.Sin) <= r.HalfDepth) return Shelter.Roof;
        }
        return Shelter.Open;
    }
}
