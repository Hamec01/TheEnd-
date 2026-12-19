using System.Runtime.CompilerServices;
using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>
/// Where the rivers of a drawn map run. Narrow water flows towards the sea (or the widest water it reaches), found once for a map
/// by spreading upstream from there. Wide water has no current of its own, only waves. Only the narrow parts are remembered.
/// </summary>
public sealed class RiverMap
{
    /// <summary>Water with its middle further than this from the bank, metres, is a lake or the sea.</summary>
    public const double Wide = 75;
    private const int MostSide = 2200;
    private readonly Dictionary<int, (sbyte X, sbyte Z, byte Force)> current = [];
    private readonly int width, height, every; private readonly double cell, cellX, cellZ;
    /// <summary>How many places of the map have a current.</summary>
    public int Count => current.Count;

    private static readonly ConditionalWeakTable<GroundMap, Lazy<RiverMap>> Known = [];
    /// <summary>The rivers of a map lying on a world of this size, worked out the first time and shared afterwards.</summary>
    public static RiverMap Of(GroundMap map, double worldWidth, double worldDepth) => Known.GetValue(map, m => new(() => new(m, worldWidth, worldDepth))).Value;

    public RiverMap(GroundMap map, double worldWidth, double worldDepth)
    {
        every = Math.Max(1, (Math.Max(map.Width, map.Height) + MostSide - 1) / MostSide); width = (map.Width + every - 1) / every; height = (map.Height + every - 1) / every;
        (cellX, cellZ) = (worldWidth / map.Width * every, worldDepth / map.Height * every); cell = Math.Min(cellX, cellZ);
        bool[] wet = [.. map.Materials.Select(m => m.Water)], sea = [.. map.Materials.Select(m => m.Id == "deepwater")];
        if (!wet.Contains(true)) return;
        // Distance from the bank and then from the middle of wide water, in thirds of a point.
        const byte far = 255; var bank = new byte[width * height]; var deep = new bool[width * height];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                for (var k = 0; k < every * every; k++)
                {
                    var number = GroundMap.NumberOf(map.At(x * every + k % every, y * every + k / every)); if (!wet[number]) continue;
                    bank[y * width + x] = far; if (sea[number]) deep[y * width + x] = true;
                }
        Spread(bank);
        var wide = (int)Math.Clamp(Math.Round(Wide / cell * 3), 6, 200);
        var open = new byte[width * height]; for (var i = 0; i < open.Length; i++) open[i] = bank[i] > wide ? (byte)0 : far;
        Spread(open);
        bool Open(int i) => bank[i] > 0 && open[i] <= wide + 3;

        // Upstream from the sea; water that never reaches it runs to its widest place.
        var way = new int[width * height]; Array.Fill(way, int.MaxValue); var next = new PriorityQueue<int, int>();
        for (var i = 0; i < way.Length; i++) if (deep[i] && Open(i)) way[i] = 0;
        for (var i = 0; i < way.Length; i++) if (way[i] == 0 && Shore(i)) next.Enqueue(i, 0);
        bool Shore(int i)
        {
            int x = i % width, y = i / width;
            for (var dy = Math.Max(0, y - 1); dy <= Math.Min(height - 1, y + 1); dy++) for (var dx = Math.Max(0, x - 1); dx <= Math.Min(width - 1, x + 1); dx++) if (bank[dy * width + dx] > 0 && way[dy * width + dx] != 0) return true;
            return false;
        }
        Fill();
        var left = new List<int>(); for (var i = 0; i < way.Length; i++) if (bank[i] > 0 && way[i] == int.MaxValue) left.Add(i);
        foreach (var i in left.OrderByDescending(i => bank[i])) if (way[i] == int.MaxValue) { way[i] = 0; next.Enqueue(i, 0); Fill(); }
        void Fill()
        {
            while (next.TryDequeue(out var i, out var at))
            {
                if (way[i] < at) continue; int x = i % width, y = i / width;
                for (var dy = -1; dy <= 1; dy++)
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        if (x + dx < 0 || x + dx >= width || y + dy < 0 || y + dy >= height) continue; var j = (y + dy) * width + x + dx; if (bank[j] == 0) continue;
                        var step = at + (dx != 0 && dy != 0 ? 14 : 10); if (step < way[j]) { way[j] = step; next.Enqueue(j, step); }
                    }
            }
        }
        for (var i = 0; i < way.Length; i++)
        {
            if (bank[i] == 0 || open[i] <= wide) continue;
            int x = i % width, y = i / width; double sx = 0, sz = 0;
            for (var dy = -3; dy <= 3; dy++)
                for (var dx = -3; dx <= 3; dx++)
                {
                    if (dx == 0 && dy == 0 || x + dx < 0 || x + dx >= width || y + dy < 0 || y + dy >= height) continue;
                    var j = (y + dy) * width + x + dx; if (bank[j] == 0) continue;
                    double length = Math.Sqrt(dx * dx + dy * dy), drop = (way[i] - way[j]) / 10.0; if (Math.Abs(drop) > length * 1.6) continue; // another river beyond a strip of land
                    sx += dx / length * drop / length; sz += dy / length * drop / length;
                }
            var total = Math.Sqrt(sx * sx + sz * sz); if (total < 1e-6) continue;
            var force = Math.Clamp((open[i] - wide) / (double)Math.Max(3, far < wide * 2 ? far - wide : wide), 0, 1);
            current[i] = ((sbyte)Math.Round(sx / total * 127), (sbyte)Math.Round(sz / total * 127), (byte)Math.Round(force * 255));
        }
        // Two sweeps give every point its distance to the nearest zero, closely enough.
        void Spread(byte[] field)
        {
            void Take(int i, int j, int add) { var v = field[j] + add; if (v < field[i]) field[i] = (byte)v; }
            for (var y = 0; y < height; y++) for (var x = 0; x < width; x++)
                {
                    var i = y * width + x; if (field[i] == 0) continue;
                    if (x > 0) Take(i, i - 1, 3); if (y > 0) { Take(i, i - width, 3); if (x > 0) Take(i, i - width - 1, 4); if (x < width - 1) Take(i, i - width + 1, 4); }
                }
            for (var y = height - 1; y >= 0; y--) for (var x = width - 1; x >= 0; x--)
                {
                    var i = y * width + x; if (field[i] == 0) continue;
                    if (x < width - 1) Take(i, i + 1, 3); if (y < height - 1) { Take(i, i + width, 3); if (x > 0) Take(i, i + width - 1, 4); if (x < width - 1) Take(i, i + width + 1, 4); }
                }
        }
    }

    /// <summary>The current at a place: its direction, as long as it is strong (0: still, 1: a river).</summary>
    public (double X, double Z) At(double x, double z)
    {
        double u = x / cellX - .5, v = z / cellZ - .5, sx = 0, sz = 0, weight = 0; int cx = (int)Math.Floor(u), cy = (int)Math.Floor(v); double fx = u - cx, fy = v - cy;
        for (var k = 0; k < 4; k++)
        {
            int px = cx + (k & 1), py = cy + (k >> 1); var part = ((k & 1) == 0 ? 1 - fx : fx) * ((k >> 1) == 0 ? 1 - fy : fy);
            if (px < 0 || py < 0 || px >= width || py >= height || !current.TryGetValue(py * width + px, out var c)) continue;
            sx += c.X / 127.0 * c.Force / 255 * part; sz += c.Z / 127.0 * c.Force / 255 * part; weight += part;
        }
        return weight <= 0 ? (0, 0) : (sx / weight, sz / weight);
    }
}

/// <summary>One point of moving water: which water it is (an index into <see cref="WaterMotion.Kinds"/>, -1: land), how much of it moves here and its current.</summary>
public readonly record struct WaterPoint(sbyte Kind, float Strength, float FlowX, float FlowZ);

/// <summary>
/// The moving water of a world, asked a small square at a time and only for squares somebody looks at. Strength is nothing at the
/// bank and grows away from it, so the moving picture never runs over land. A river drawn as a stroke flows the way it was drawn.
/// </summary>
public sealed class WaterMotion
{
    /// <summary>Cells along a square; it has one point more each way, shared with its neighbours.</summary>
    public const int Cells = 16;
    private const int Rim = 3;
    /// <summary>With cells this big the camera is so far that mountains are part of the ground picture: water must not move over a peak that hides it. Close up they are drawn after the water.</summary>
    private const double FarStep = 2;
    /// <summary>The waters that move, by material.</summary>
    public static readonly IReadOnlyList<string> Kinds = [.. TerrainMaterials.All.Where(m => m.Water).Select(m => m.Id)];
    private readonly CoverField field; private readonly GroundLayer? land; private readonly RiverMap? rivers; private readonly TerrainMaterial? bottom; private readonly double width, depth;
    private readonly (TerrainStroke Stroke, bool River)[] strokes; private readonly LedgeField? walls;

    public WaterMotion(CoverField field, IReadOnlyList<TerrainStroke> strokes, GroundLayer? land, RiverMap? rivers, TerrainMaterial? bottom, double width, double depth, LedgeField? walls = null)
    {
        this.walls = walls is { Empty: false } ? walls : null; (this.field, this.land, this.rivers, this.bottom, this.width, this.depth) = (field, land, rivers, bottom, width, depth);
        this.strokes = [.. strokes.Where(s => TerrainMaterials.Find(s.Material)?.Water == true).Select(s => (s, IsRiver(s)))];
        Empty = this.strokes.Length == 0 && bottom?.Water != true && land?.Map.Materials.Any(m => m.Water) != true;
    }
    /// <summary>No water anywhere: nothing to ask.</summary>
    public bool Empty { get; }

    /// <summary>A stroke that leads somewhere; one scribbled on the spot is a pond.</summary>
    public static bool IsRiver(TerrainStroke stroke)
    {
        if (stroke.Points.Count < 2 || stroke.Radius > RiverMap.Wide) return false; double length = 0; var p = stroke.Points;
        for (var i = 1; i < p.Count; i++) length += Math.Sqrt((p[i].X - p[i - 1].X) * (p[i].X - p[i - 1].X) + (p[i].Z - p[i - 1].Z) * (p[i].Z - p[i - 1].Z));
        var straight = Math.Sqrt((p[^1].X - p[0].X) * (p[^1].X - p[0].X) + (p[^1].Z - p[0].Z) * (p[^1].Z - p[0].Z));
        return length >= stroke.Radius * 3 && straight >= length * .3;
    }

    /// <summary>The points of one square with cells of <paramref name="step"/> metres, row by row; null where there is no water to move.</summary>
    public WaterPoint[]? Square(int sx, int sz, double step)
    {
        if (Empty) return null;
        const int side = Cells + 1 + Rim * 2; double x0 = (sx * Cells - Rim) * step, z0 = (sz * Cells - Rim) * step, x1 = x0 + (side - 1) * step, z1 = z0 + (side - 1) * step;
        if (x1 < 0 || z1 < 0 || x0 > width || z0 > depth) return null;
        var near = strokes.Where(s => TerrainRaster.Reaches(s.Stroke, x0, z0, x1, z1)).ToArray();
        if (near.Length == 0)
        {
            // Dry country is turned away by a glance at the map.
            if (land is null ? bottom?.Water != true : !Wet()) return null;
            bool Wet() { var found = new HashSet<string>(StringComparer.Ordinal); land.Collect(Math.Max(0, x0), Math.Max(0, z0), Math.Min(width, x1), Math.Min(depth, z1), found); return found.Any(id => TerrainMaterials.Find(id)?.Water == true); }
        }
        var region = field.Over(x0, z0, x1, z1); Span<sbyte> kind = stackalloc sbyte[side * side]; var any = false;
        for (var i = 0; i < kind.Length; i++)
        {
            double x = x0 + i % side * step, z = z0 + i / side * step;
            kind[i] = x >= 0 && z >= 0 && x <= width && z <= depth && region.GroundAt(x, z) is { Water: true } water && !(step >= FarStep && field.Mountain(x, z)) && !(step <= FarStep && walls?.Hangs(x, z) == true) ? (sbyte)IndexOf(water.Id) : (sbyte)-1; any |= kind[i] >= 0;
        }
        if (!any) return null;
        var points = new WaterPoint[(Cells + 1) * (Cells + 1)]; any = false;
        for (var i = 0; i < points.Length; i++)
        {
            int cx = i % (Cells + 1) + Rim, cz = i / (Cells + 1) + Rim; var own = kind[cz * side + cx]; if (own < 0) { points[i] = new(-1, 0, 0, 0); continue; }
            var bank = (double)Rim + 1;
            for (var dz = -Rim; dz <= Rim; dz++) for (var dx = -Rim; dx <= Rim; dx++) if (kind[(cz + dz) * side + cx + dx] < 0) bank = Math.Min(bank, Math.Sqrt(dx * dx + dz * dz));
            var strength = (float)TerrainRaster.Smooth((bank - 1) / 2); any |= strength > 0;
            var (fx, fz) = Current(near, x0 + cx * step, z0 + cz * step); var slow = .55 + .45 * strength; // at the bank a river runs slower
            points[i] = new(own, strength, (float)(fx * slow), (float)(fz * slow));
        }
        return any ? points : null;
    }
    private static int IndexOf(string id) { for (var i = 0; i < Kinds.Count; i++) if (Kinds[i] == id) return i; return -1; }

    private (double X, double Z) Current((TerrainStroke Stroke, bool River)[] near, double x, double z)
    {
        for (var s = near.Length - 1; s >= 0; s--)
        {
            var (stroke, river) = near[s]; if (!TerrainRaster.Under(stroke, x, z)) continue; if (!river) return (0, 0);
            // Every part of the stroke that covers the point has its say, the nearest the most: bends turn smoothly.
            double sx = 0, sz = 0; var p = stroke.Points;
            for (var i = 0; i + 1 < p.Count; i++)
            {
                double dx = p[i + 1].X - p[i].X, dz = p[i + 1].Z - p[i].Z, length = Math.Sqrt(dx * dx + dz * dz); if (length < 1e-6) continue;
                var t = Math.Clamp(((x - p[i].X) * dx + (z - p[i].Z) * dz) / (length * length), 0, 1); double px = x - p[i].X - dx * t, pz = z - p[i].Z - dz * t, off = px * px + pz * pz, reach = stroke.Radius * stroke.Radius * 1.6;
                if (off >= reach) continue; var say = (1 - off / reach) * (1 - off / reach) * Math.Min(length, stroke.Radius) / length; sx += dx * say; sz += dz * say;
            }
            var total = Math.Sqrt(sx * sx + sz * sz); return total < 1e-6 ? (0, 0) : (sx / total, sz / total);
        }
        return rivers?.At(x, z) ?? (0, 0);
    }
}
