using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>
/// The mountains of one stroke of the brush: the line the author drew is the spine. Summits stand along it, shoulders and spurs fall
/// from it, small rocks and loose stones lie at the foot. The parts are worked out once for a size, always the same for the same stroke.
/// </summary>
internal sealed class MountainRidge
{
    /// <summary>The largest and the smallest a part stands beside its drawn size, so that no two summits are equal.</summary>
    internal const double Most = 1.15, Least = .78;
    private readonly record struct Place(double X, double Z, double Scale, bool Flip, int Turn, string[] Roles);
    private readonly TerrainStroke stroke; private readonly MountainBrush brush; private readonly Dictionary<double, Place[]> ready = [];
    internal MountainRidge(TerrainStroke stroke) { this.stroke = stroke; brush = stroke.Mountain!; }

    /// <summary>Half the width of the mountains a thin stroke makes, metres.</summary>
    internal static double Half(MountainBrush brush) => MountainKit.SizeOf(brush) * (brush.Form == "massif" ? 24 : 17);
    /// <summary>A stroke not wider than its own mountains is a spine; a wider one is an area and fills with many chains (<see cref="MountainKit.Grow"/>).</summary>
    internal static bool Along(TerrainStroke stroke) => stroke.Mountain is { } brush && stroke.Points.Count > 0 && MountainKit.Kinds.Contains(stroke.Material) && (brush.Form == "lone" || stroke.Radius <= Half(brush) * 1.25);

    internal IEnumerable<CoverItem> Parts(CoverField.Region region, double far, double x0, double z0, double x1, double z1)
    {
        var size = far <= 1 ? MountainKit.SizeOf(brush) : Math.Max(MountainKit.SizeOf(brush), far); Place[] places;
        lock (ready) if (!ready.TryGetValue(size, out places!)) ready[size] = places = Lay(size);
        for (var n = First(places, z0); n < places.Length && places[n].Z < z1; n++)
        {
            var p = places[n]; if (p.X < x0 || p.X >= x1) continue;
            // Where a later stroke or the clearing brush lies, this one has no say.
            if (region.MountainAt(p.X, p.Z, out var owner) is null || !ReferenceEquals(owner, stroke)) continue;
            foreach (var role in p.Roles)
            {
                var parts = MountainKit.Parts(stroke.Material, role); var part = parts[p.Turn % parts.Length];
                var item = new CoverItem(part, p.X, p.Z, part.Height * p.Scale, p.Flip); if (!region.Open(item, p.Scale)) continue;
                yield return item; break;
            }
        }
    }
    private Dictionary<(int, int), List<(double X, double Z, double Wide, double Deep)>>? feet;
    /// <summary>Whether a point lies at the foot of one of the rocks.</summary>
    internal bool Stone(double x, double z)
    {
        var cell = 8 * MountainKit.SizeOf(brush); var map = feet;
        if (map is null)
        {
            map = [];
            // Loose stones lie on the grass as they are; a bare patch under them alone would show no rock.
            foreach (var p in Lay(MountainKit.SizeOf(brush)).Where(p => p.Roles[0] != MountainKit.Scree && TerrainRaster.Under(stroke, p.X, p.Z)))
            {
                var parts = MountainKit.Parts(stroke.Material, p.Roles[0]); var part = parts[p.Turn % parts.Length]; var wide = part.Height * part.Aspect * p.Scale * .47 + 1; var deep = wide * .42 + .6; var middle = p.Z - deep * .55;
                for (var j = (int)Math.Floor((middle - deep) / cell); j * cell <= middle + deep; j++)
                    for (var i = (int)Math.Floor((p.X - wide) / cell); i * cell <= p.X + wide; i++) { if (!map.TryGetValue((i, j), out var list)) map[(i, j)] = list = []; list.Add((p.X, middle, wide, deep)); }
            }
            feet = map;
        }
        if (!map.TryGetValue(((int)Math.Floor(x / cell), (int)Math.Floor(z / cell)), out var near)) return false;
        var ragged = 1.15 - TerrainRaster.WorldNoise(x / 4.3 + 17, z / 3.1) * .45;
        foreach (var (px, pz, wide, deep) in near) { double u = (x - px) / wide, v = (z - pz) / deep; if (u * u + v * v < ragged) return true; }
        return false;
    }
    private static int First(Place[] places, double z) { int a = 0, b = places.Length; while (a < b) { var m = (a + b) / 2; if (places[m].Z < z) a = m + 1; else b = m; } return a; }

    private Place[] Lay(double size)
    {
        var found = new List<Place>(); var taken = new HashSet<(int, int)>(); var seed = (int)brush.Seed * 7919 + 41; var turn = (int)(MountainKit.Roll((int)brush.Seed, 5, 77) * 4);
        var path = TerrainMaterials.Thin(stroke.Points, size * 3); double length = 0; for (var i = 1; i < path.Count; i++) length += Far(path[i - 1], path[i]);
        double Roll(int n, int k) => MountainKit.Roll(n, (int)Math.Round(path[0].X) * 31 + (int)Math.Round(path[0].Z), seed + k);
        void Put(double x, double z, double scale, int n, params string[] roles) => found.Add(new(x, z, size * scale, Roll(n, 9) < .5, turn + n, roles));

        if (brush.Form == "lone" || length < size * 12)
        {
            // One mountain: a summit on its own shoulders.
            var at = At(length / 2); double x = at.X, z = at.Z;
            Put(x, z, Most, 0, "peak", "shoulder", "spur", "crag"); Put(x - 11 * size, z + 3 * size, .9, 1, "shoulder", "spur", "crag"); Put(x + 12 * size, z + 2 * size, .85, 2, "shoulder", "spur", "crag");
            Put(x + (Roll(3, 1) - .5) * 8 * size, z + 6 * size, .9, 3, "spur", "crag"); Foot(x, z + 4 * size, 4, 1.5);
            return Sorted();
        }
        var step = 0.0; var n = 10;
        for (var along = size * 5; along < length - size * 3; along += step, n += 10)
        {
            var (x, z, dx, dz) = At(along); step = size * (15 - 5 * Math.Abs(dz)) * (.85 + Roll(n, 0) * .3);
            // A wandering hand crosses its own line: one summit is enough there.
            var cell = ((int)Math.Floor(x / (9 * size)), (int)Math.Floor(z / (7 * size))); if (!taken.Add(cell)) continue;
            x += (Roll(n, 1) - .5) * 4 * size; z += (Roll(n, 2) - .5) * 4 * size;
            var end = Math.Min(along, length - along) / size; var high = TerrainRaster.WorldNoise(along / (52 * size) + seed * .37, seed * .11); var even = n / 10 % 2 == 0;
            var tall = Math.Clamp(.8 + high * .45, Least, Most) * Math.Clamp(.72 + end / 60, .72, 1);
            if (brush.Form == "ridge") Put(x, z, tall, n, high > .68 && even ? ["peak", "ridge", "spur", "crag"] : ["ridge", "shoulder", "spur", "crag"]);
            else if (brush.Form == "massif")
            {
                // A broad block: two chains side by side, the near one lower.
                Put(x - dz * 7 * size, z - 7 * size * Math.Max(.6, Math.Abs(dx)), tall, n, even ? ["peak", "ridge", "spur", "crag"] : ["ridge", "shoulder", "spur", "crag"]);
                Put(x + dz * 8 * size, z + 6 * size * Math.Max(.6, Math.Abs(dx)), tall * .92, n + 1, even ? ["ridge", "shoulder", "spur", "crag"] : ["peak", "shoulder", "spur", "crag"]);
            }
            else Put(x, z, tall, n, even || high > .6 ? ["peak", "shoulder", "spur", "crag"] : ["shoulder", "ridge", "spur", "crag"]);
            var foot = brush.Form == "massif" ? 13 : 6;
            // Down the near side; on a ridge running towards the viewer down both sides.
            if (Math.Abs(dx) > .45) Put(x + (Roll(n, 3) - .5) * 9 * size, z + foot * size, .8 + Roll(n, 4) * .25, n + 2, even ? ["spur", "crag"] : ["shoulder", "spur", "crag"]);
            else { var out1 = foot + 4; Put(x - out1 * size, z + 3 * size, .75 + Roll(n, 4) * .2, n + 2, "shoulder", "spur", "crag"); Put(x + out1 * size, z + 2 * size, .75 + Roll(n, 5) * .2, n + 3, "spur", "crag"); }
            Foot(x, z + (foot - 2) * size, n + 4, brush.Form == "massif" ? 1.5 : 1);
        }
        return Sorted();

        void Foot(double x, double z, int n0, double wide)
        {
            for (var k = 0; k < 2; k++)
            {
                Put(x + (Roll(n0 + k, 6) - .5) * 24 * wide * size, z + (4 + Roll(n0 + k, 7) * 3) * size, .7 + Roll(n0 + k, 8) * .4, n0 + k, "crag");
                Put(x + (Roll(n0 + k + 2, 6) - .5) * 26 * wide * size, z + (6 + Roll(n0 + k + 2, 7) * 4) * size, .8 + Roll(n0 + k + 2, 8) * .4, n0 + k + 2, MountainKit.Scree);
            }
        }
        Place[] Sorted() => [.. found.OrderBy(p => p.Z).ThenBy(p => p.X)];
        (double X, double Z, double Dx, double Dz) At(double along)
        {
            for (var i = 1; i < path.Count; i++)
            {
                var part = Far(path[i - 1], path[i]); if (along > part && i < path.Count - 1) { along -= part; continue; }
                if (part < 1e-9) break; var t = Math.Clamp(along / part, 0, 1); double dx = (path[i].X - path[i - 1].X) / part, dz = (path[i].Z - path[i - 1].Z) / part;
                return (path[i - 1].X + dx * part * t, path[i - 1].Z + dz * part * t, dx, dz);
            }
            return (path[0].X, path[0].Z, 1, 0);
        }
        static double Far(WorldPoint a, WorldPoint b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
    }
}
