using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Foundation;

public sealed record SmartBrushEntry(double Weight, double Width, double MinScale = 1, double MaxScale = 1);
public sealed record SmartBrushRules(double Spacing, double Scatter, double Density, double MinDistance, bool PreventOverlap, double RotationJitter, double ScaleJitter, bool RandomMirror, ulong Seed);
public readonly record struct SmartBrushStamp(int Entry, double X, double Z, double Scale, bool FlipX, double Rotation);
public sealed record SmartBrushResult(List<SmartBrushStamp> Stamps, int Refused, int Forbidden, bool Limited);

/// <summary>
/// The mixed brush. The result depends only on its input: the path, the rules, the seed and what stands around, in a fixed order.
/// It has its own number generator, because the library's may change between versions of .NET and the same seed must give the same forest.
/// The result is only a list of positions; what is placed are ordinary objects that know nothing about the brush.
/// </summary>
public static class SmartBrush
{
    /// <summary>Raised when the rules of generation change: an old seed then gives another result.</summary>
    public const int GeneratorVersion = 1;
    public const int MaxStamps = 2000;
    private const int Attempts = 6;

    private struct SplitMix(ulong state)
    {
        private ulong state = state;
        public ulong Next()
        {
            var z = state += 0x9E3779B97F4A7C15UL;
            z = (z ^ z >> 30) * 0xBF58476D1CE4E5B9UL; z = (z ^ z >> 27) * 0x94D049BB133111EBUL;
            return z ^ z >> 31;
        }
        public double Unit() => (Next() >> 11) * (1.0 / (1UL << 53));
        public double Spread() => Unit() * 2 - 1;
    }

    /// <summary>Picks by weight in a fixed order. An entry with zero weight is never picked; with no weight anywhere there is nothing to pick.</summary>
    private static int Pick(IReadOnlyList<SmartBrushEntry> entries, double total, double roll)
    {
        var at = roll * total;
        for (var i = 0; i < entries.Count; i++)
        {
            if (entries[i].Weight <= 0) continue;
            at -= entries[i].Weight;
            if (at < 0) return i;
        }
        for (var i = entries.Count - 1; i >= 0; i--) if (entries[i].Weight > 0) return i;
        return -1;
    }

    /// <summary>One plain click: a choice by weight, nothing else.</summary>
    public static int PickOne(IReadOnlyList<SmartBrushEntry> entries, ulong seed)
    {
        var random = new SplitMix(seed);
        return Pick(entries, entries.Sum(e => Math.Max(0, e.Weight)), random.Unit());
    }

    /// <summary>A stroke. A longer path gives the same stamps plus more, so the preview under the mouse is what will be placed.</summary>
    public static SmartBrushResult Generate(IReadOnlyList<(double X, double Z)> path, IReadOnlyList<SmartBrushEntry> entries, SmartBrushRules rules, double worldWidth, double worldDepth,
        IEnumerable<(double X, double Z, double Radius)>? standing = null, Func<double, double, bool>? forbidden = null)
    {
        var stamps = new List<SmartBrushStamp>();
        var total = entries.Sum(e => Math.Max(0, e.Weight));
        if (path.Count == 0 || total <= 0) return new(stamps, 0, 0, false);
        var keepsDistance = rules.MinDistance > 0 || rules.PreventOverlap;
        var cell = Math.Max(1, Math.Max(rules.MinDistance, entries.Max(e => e.Width * e.MaxScale)));
        var grid = new Dictionary<(int, int), List<(double X, double Z, double Radius)>>();
        (int, int) Key(double x, double z) => ((int)Math.Floor(x / cell), (int)Math.Floor(z / cell));
        void Note(double x, double z, double radius) { var key = Key(x, z); if (!grid.TryGetValue(key, out var list)) grid[key] = list = []; list.Add((x, z, radius)); }
        if (keepsDistance && standing is not null) foreach (var (x, z, radius) in standing) Note(x, z, radius);
        var maxRadius = Math.Max(cell, standing?.Select(s => s.Radius).DefaultIfEmpty(0).Max() ?? 0);
        var reach = (int)Math.Ceiling(Math.Max(rules.MinDistance, maxRadius * 2) / cell) + 1;
        bool Free(double x, double z, double radius)
        {
            var (cx, cz) = Key(x, z);
            for (var ix = cx - reach; ix <= cx + reach; ix++) for (var iz = cz - reach; iz <= cz + reach; iz++)
            {
                if (!grid.TryGetValue((ix, iz), out var list)) continue;
                foreach (var (ox, oz, oRadius) in list)
                {
                    var need = Math.Max(rules.MinDistance, rules.PreventOverlap ? radius + oRadius : 0);
                    if ((ox - x) * (ox - x) + (oz - z) * (oz - z) < need * need) return false;
                }
            }
            return true;
        }
        var random = new SplitMix(rules.Seed);
        var (refused, banned) = (0, 0); var limited = false;
        var (segment, along, untilNext) = (0, 0.0, 0.0);
        while (true)
        {
            // Every stop uses the numbers in the same order, whether it ends up placing or not: a refused spot does not shift what follows.
            var stopRoll = random.Unit();
            var entry = Pick(entries, total, random.Unit());
            var chosen = entries[entry];
            var step = rules.Spacing > 0 ? rules.Spacing : Math.Max(.3, chosen.Width * .8);
            var (fromX, fromZ) = path[segment];
            var (toX, toZ) = segment + 1 < path.Count ? path[segment + 1] : path[segment];
            var length = Math.Sqrt((toX - fromX) * (toX - fromX) + (toZ - fromZ) * (toZ - fromZ));
            var t = length > 0 ? along / length : 0;
            var (baseX, baseZ) = (fromX + (toX - fromX) * t, fromZ + (toZ - fromZ) * t);
            var scaleRoll = random.Unit(); var flipRoll = random.Unit(); var turnRoll = random.Spread(); var jitterRoll = random.Spread();
            var offsets = new (double X, double Z)[Attempts];
            for (var a = 0; a < Attempts; a++) offsets[a] = (random.Spread() * rules.Scatter, random.Spread() * rules.Scatter);
            if (stopRoll <= rules.Density)
            {
                var scale = Math.Max(.05, (chosen.MinScale + (chosen.MaxScale - chosen.MinScale) * scaleRoll) * (1 + jitterRoll * rules.ScaleJitter));
                var radius = chosen.Width * scale / 2;
                var placed = false; var refusedHere = false; var bannedHere = false;
                foreach (var (ox, oz) in offsets)
                {
                    var (x, z) = (baseX + ox, baseZ + oz);
                    if (x < 0 || z < 0 || x > worldWidth || z > worldDepth) { refusedHere = true; continue; }
                    if (forbidden?.Invoke(x, z) == true) { bannedHere = true; continue; }
                    if (keepsDistance && !Free(x, z, radius)) { refusedHere = true; continue; }
                    if (stamps.Count >= MaxStamps) { limited = true; break; }
                    stamps.Add(new(entry, x, z, scale, rules.RandomMirror && flipRoll < .5, Math.Round(turnRoll * rules.RotationJitter, 2)));
                    if (keepsDistance) Note(x, z, radius);
                    placed = true; break;
                }
                if (limited) break;
                if (!placed) { if (bannedHere) banned++; else if (refusedHere) refused++; }
            }
            untilNext = step;
            // Along the path to the next stop; at the end of the path the stroke is over.
            while (untilNext > 0)
            {
                var left = length - along;
                if (left >= untilNext) { along += untilNext; untilNext = 0; break; }
                untilNext -= left; segment++; along = 0;
                if (segment + 1 >= path.Count) return new(stamps, refused, banned, false);
                (fromX, fromZ) = path[segment]; (toX, toZ) = path[segment + 1];
                length = Math.Sqrt((toX - fromX) * (toX - fromX) + (toZ - fromZ) * (toZ - fromZ));
            }
        }
        return new(stamps, refused, banned, limited);
    }

    /// <summary>The material painted at a point: the last stroke over it, as drawn, or the land map, or the one ground of the whole map.</summary>
    public static string? SurfaceAt(ProjectDocument project, double x, double z, TheEnd.Runtime.Library.GroundLayer? land = null)
    {
        for (var i = project.TerrainStrokes.Count - 1; i >= 0; i--)
        {
            var stroke = project.TerrainStrokes[i]; if (TheEnd.Runtime.Library.TerrainMaterials.Find(stroke.Material) is { IsCover: true } or { IsHeight: true }) continue;
            for (var p = 0; p < stroke.Points.Count; p++)
            {
                var (ax, az) = (stroke.Points[p].X, stroke.Points[p].Z);
                var (bx, bz) = p + 1 < stroke.Points.Count ? (stroke.Points[p + 1].X, stroke.Points[p + 1].Z) : (ax, az);
                var (dx, dz) = (bx - ax, bz - az); var len = dx * dx + dz * dz;
                var t = len > 0 ? Math.Clamp(((x - ax) * dx + (z - az) * dz) / len, 0, 1) : 0;
                var (nx, nz) = (ax + dx * t - x, az + dz * t - z);
                var reach = stroke.Radius + TheEnd.Runtime.Library.TerrainRaster.Coast(stroke.Radius, x, z);
                if (nx * nx + nz * nz <= reach * reach) return stroke.Material == "erase" ? land?.At(x, z).Id ?? project.Spaces[0].Ground : stroke.Material;
            }
        }
        return land?.At(x, z).Id ?? project.Spaces[0].Ground;
    }

    /// <summary>Where the preset's rules forbid an object: its excluded zones, and any ground other than the allowed materials.</summary>
    public static Func<double, double, bool>? Forbidden(ProjectDocument project, IReadOnlyCollection<string>? excludedZones, IReadOnlyCollection<string>? allowedSurfaces, TheEnd.Runtime.Library.GroundMap? groundMap = null)
    {
        var zones = project.Zones.Where(z => excludedZones?.Contains(z.Id) == true).ToList();
        var surfaces = allowedSurfaces is { Count: > 0 } ? allowedSurfaces : null;
        if (zones.Count == 0 && surfaces is null) return null;
        var land = groundMap?.Over(project.Spaces[0].Width, project.Spaces[0].Depth);
        return (x, z) => zones.Any(zone => TheEnd.Runtime.Gameplay.GameWorld.Contains(zone, x, z)) || surfaces is not null && (SurfaceAt(project, x, z, land) is not { } here || !surfaces.Contains(here));
    }
}
