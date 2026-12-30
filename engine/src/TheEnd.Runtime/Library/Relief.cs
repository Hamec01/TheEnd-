using System.Collections.Concurrent;
using System.IO.Compression;
using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>
/// The height of the land, metres above the sea, one number a point, the same grid idea as <see cref="GroundMap"/>.
/// It is a picture of its own beside the ground and the forests: a world without it is flat, as it always was.
/// Stored in tenths of a metre, from -100 m to +3176 m (a grey PNG of 16 bits: grey / 20 - 100).
/// </summary>
public sealed class HeightMap
{
    public const string MediaType = "application/x-theend-height", Extension = ".height";
    public const double Lowest = -100, Step = .05;
    private static readonly byte[] Magic = "TEHEIGHT1"u8.ToArray();
    private readonly ushort[] points;
    private byte[]? packed;
    public int Width { get; }
    public int Height { get; }

    private HeightMap(int width, int height, ushort[] values, byte[]? file = null)
    {
        if (width is < 4 or > GroundMap.MaxSide || height is < 4 or > GroundMap.MaxSide) throw new InvalidDataException($"Карта высоты: нужна картинка от 4 до {GroundMap.MaxSide} точек в стороне.");
        if (values.Length != width * height) throw new InvalidDataException("Карта высоты: размер не совпадает.");
        (Width, Height, points, packed) = (width, height, values, file);
    }

    /// <summary>A grey picture of 16 bits, row by row: every value is (metres + 100) × 20.</summary>
    public static HeightMap FromGray(int width, int height, ushort[] grey) => new(width, height, (ushort[])grey.Clone());
    /// <summary>Metres, row by row.</summary>
    public static HeightMap FromMetres(int width, int height, IReadOnlyList<double> metres)
    {
        var values = new ushort[metres.Count]; for (var i = 0; i < values.Length; i++) values[i] = Grey(metres[i]);
        return new(width, height, values);
    }
    public static ushort Grey(double metres) => (ushort)Math.Clamp(Math.Round((metres - Lowest) / Step), 0, ushort.MaxValue);
    public ushort[] ToGray() => (ushort[])points.Clone();
    internal double Metres(int x, int y) => points[Math.Clamp(y, 0, Height - 1) * Width + Math.Clamp(x, 0, Width - 1)] * Step + Lowest;

    private (int Cells, HeightBlocks Blocks)? blocks;
    /// <summary>The map in blocks of so many points: made once, kept with the map.</summary>
    internal HeightBlocks Blocks(int cells) { lock (points) { if (blocks is { } b && b.Cells == cells) return b.Blocks; var made = new HeightBlocks(points, Width, Height, cells); blocks = (cells, made); return made; } }

    /// <summary>The file: each row as the change from the row above, so smooth land packs small.</summary>
    public byte[] ToFile()
    {
        if (packed is not null) return packed;
        using var file = new MemoryStream();
        using (var writer = new BinaryWriter(file, System.Text.Encoding.UTF8, true)) { writer.Write(Magic); writer.Write(Width); writer.Write(Height); }
        var change = new byte[points.Length * 2];
        for (var i = 0; i < points.Length; i++) { var d = (ushort)(points[i] - (i >= Width ? points[i - Width] : 0)); change[i * 2] = (byte)d; change[i * 2 + 1] = (byte)(d >> 8); }
        using (var deflate = new DeflateStream(file, CompressionLevel.Optimal, true)) deflate.Write(change);
        return packed = file.ToArray();
    }
    public static HeightMap FromFile(byte[] file)
    {
        try
        {
            using var stream = new MemoryStream(file); using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8);
            if (!reader.ReadBytes(Magic.Length).AsSpan().SequenceEqual(Magic)) throw new InvalidDataException("Карта высоты: неизвестный файл.");
            int width = reader.ReadInt32(), height = reader.ReadInt32();
            if (width is < 4 or > GroundMap.MaxSide || height is < 4 or > GroundMap.MaxSide) throw new InvalidDataException("Карта высоты: файл повреждён.");
            var change = new byte[width * height * 2];
            using (var deflate = new DeflateStream(stream, CompressionMode.Decompress)) deflate.ReadExactly(change);
            var values = new ushort[width * height];
            for (var i = 0; i < values.Length; i++) values[i] = (ushort)((change[i * 2] | change[i * 2 + 1] << 8) + (i >= width ? values[i - width] : 0));
            return new(width, height, values, file);
        }
        catch (EndOfStreamException) { throw new InvalidDataException("Карта высоты: файл повреждён."); }
    }

    private static readonly ConcurrentDictionary<string, WeakReference<HeightMap>> Open = new(StringComparer.Ordinal);
    private static readonly Lock opening = new();
    /// <summary>The map from a content-named file; the same name gives the same copy while anybody uses it.</summary>
    public static HeightMap Load(string path)
    {
        var name = Path.GetFileName(path);
        lock (opening)
        {
            if (Open.TryGetValue(name, out var weak) && weak.TryGetTarget(out var ready)) return ready;
            var map = FromFile(File.ReadAllBytes(path)); Open[name] = new(map); return map;
        }
    }
}

/// <summary>A height map seen roughly: where it is quite level, and how high the country around a point lies.</summary>
internal sealed class HeightBlocks
{
    private readonly int cells, width, height; private readonly ushort[] low, high; private readonly double[] around;
    public HeightBlocks(ushort[] points, int w, int h, int cells)
    {
        this.cells = cells; width = (w + cells - 1) / cells; height = (h + cells - 1) / cells; low = new ushort[width * height]; high = new ushort[width * height]; around = new double[width * height];
        Parallel.For(0, height, by =>
        {
            for (var bx = 0; bx < width; bx++)
            {
                ushort least = ushort.MaxValue, most = 0; double sum = 0; var n = 0;
                for (var y = by * cells; y < Math.Min(h, (by + 1) * cells); y++) foreach (var p in points.AsSpan(y * w + bx * cells, Math.Min(cells, w - bx * cells))) { least = Math.Min(least, p); most = Math.Max(most, p); sum += p; n++; }
                var i = by * width + bx; (low[i], high[i], around[i]) = (least, most, sum / n * HeightMap.Step + HeightMap.Lowest);
            }
        });
        for (var pass = 0; pass < 3; pass++) { Soften(1, width, height, width); Soften(width, height, width, 1); }
    }
    private void Soften(int step, int length, int lines, int next)
    {
        Parallel.For(0, lines, l =>
        {
            var line = new double[length]; for (var i = 0; i < length; i++) line[i] = around[l * next + i * step];
            for (var i = 0; i < length; i++) { double sum = 0; for (var k = -2; k <= 2; k++) sum += line[Math.Clamp(i + k, 0, length - 1)]; around[l * next + i * step] = sum / 5; }
        });
    }
    /// <summary>Whether every point of the map in this box, given in points, has one height.</summary>
    public bool Level(double u0, double v0, double u1, double v1)
    {
        int Block(double p, int count) => Math.Clamp((int)Math.Floor(p / cells), 0, count - 1);
        int x0 = Block(u0, width), x1 = Block(u1, width), y0 = Block(v0, height), y1 = Block(v1, height); var level = low[y0 * width + x0];
        for (var y = y0; y <= y1; y++) if (low.AsSpan(y * width + x0, x1 - x0 + 1).ContainsAnyExcept(level) || high.AsSpan(y * width + x0, x1 - x0 + 1).ContainsAnyExcept(level)) return false;
        return true;
    }
    /// <summary>The mean height of the country around a point, metres.</summary>
    public double Around(double u, double v)
    {
        u = Math.Clamp(u / cells - .5, 0, width - 1); v = Math.Clamp(v / cells - .5, 0, height - 1); int x = Math.Min((int)u, width - 2), y = Math.Min((int)v, height - 2); if (x < 0 || y < 0) return around[0]; u -= x; v -= y; var i = y * width + x;
        return (around[i] * (1 - u) + around[i + 1] * u) * (1 - v) + (around[i + width] * (1 - u) + around[i + width + 1] * u) * v;
    }
}

/// <summary>
/// The height of the world at any point: the height map, smooth between its points, changed by the height brushes in the order
/// they were drawn. The picture (light and shade on slopes) and the game (climbing is slower) ask this one class.
/// </summary>
public sealed class Relief
{
    /// <summary>How far one stroke of the raise or lower brush moves the ground at its middle, as a share of its radius.</summary>
    public const double Push = .12;
    /// <summary>How much the cliff brush lifts the land inside it: one middle ledge, or a high one. Strokes that touch are one cliff, however many there are.</summary>
    public const double Cliff = 2.5, HighCliff = 5;
    /// <summary>Metres over which the cliff brush climbs: steep, so a ledge stands there.</summary>
    public const double CliffEdge = 1;
    /// <summary>What reaches no deeper into a cliff than this lifts nothing: no lone bumps where rims of strokes only touch.</summary>
    private const double CliffWeak = .35;
    /// <summary>Sun from the upper left of the screen, as everything else in the world is lit.</summary>
    private const double LightX = -.7071, LightZ = -.7071;
    /// <summary>How much steeper the hills of the height map are lit than they are: true hills are so gentle that near by nobody would see them.</summary>
    private const double HillLight = 2.5;
    /// <summary>So many metres above or below the country around, grass is as dry or as lush as it gets.</summary>
    private const double DryAt = 4;
    private readonly HeightMap? map; private readonly double cellX, cellZ; private readonly HeightBlocks? blocks;
    // The same land with the hills of the map made steeper, for the light only; itself when there is no map.
    private readonly Relief bright; private readonly double steeper = 1;
    private readonly (TerrainStroke Stroke, string Kind, double MinX, double MinZ, double MaxX, double MaxZ)[] brushes;
    // The strokes that make cliffs, with the eraser between them, in the order they were painted.
    private readonly (TerrainStroke Stroke, double Radius, string Kind, double MinX, double MinZ, double MaxX, double MaxZ)[] cliffs;
    /// <summary>A dab thinner than this would be a needle, not a piece of cliff.</summary>
    private const double Thinnest = 1.5;
    /// <summary>Farther outside a cliff than this nobody asks how far it is.</summary>
    private const double CliffNear = 3;
    /// <summary>A slit narrower than this between two strokes is closed, metres.</summary>
    private const double CliffBridge = 3.4;
    public bool Flat => map is null && brushes.Length == 0 && cliffs.Length == 0;
    /// <summary>Whether nothing lifts or lowers the land near this box: one hill somewhere must not cost the whole continent its light.</summary>
    public bool FlatIn(double x0, double z0, double x1, double z1) => Level(x0, z0, x1, z1) && !Brushed(x0, z0, x1, z1);
    /// <summary>Whether the height map has no slope in this box.</summary>
    private bool Level(double x0, double z0, double x1, double z1) => blocks is null || blocks.Level(x0 / cellX - 4, z0 / cellZ - 4, x1 / cellX + 4, z1 / cellZ + 4);
    private bool Brushed(double x0, double z0, double x1, double z1) => !(!cliffs.Any(b => b.Kind is not ("erase" or PassKit.Brush) && b.MaxX >= x0 && b.MinX <= x1 && b.MaxZ >= z0 && b.MinZ <= z1) && !brushes.Any(b => b.Kind != "erase" && b.MaxX >= x0 && b.MinX <= x1 && b.MaxZ >= z0 && b.MinZ <= z1));
    /// <summary>Whether a stroke of the cliff brush reaches into this box: ledges stand only where the author drew a cliff.</summary>
    public bool CliffIn(double x0, double z0, double x1, double z1)
    {
        foreach (var b in cliffs)
            if (b.Kind is not ("erase" or PassKit.Brush) && b.MaxX >= x0 && b.MinX <= x1 && b.MaxZ >= z0 && b.MinZ <= z1) return true;
        return false;
    }
    /// <summary>
    /// How deep inside the cliffs of one height a point lies, metres (negative: outside, no less than -3). All strokes together are one
    /// shape, so a dab beside a cliff carries its edge on, and a slit between two strokes facing each other closes; the eraser bites pieces
    /// out of what was painted before it.
    /// </summary>
    internal double InCliff(double x, double z, bool high)
    {
        // From the last stroke back: an eraser limits only what lies under it.
        double best = -CliffNear, bestX = 0, bestZ = 0, limit = double.MaxValue, bridge = 0; Span<(double Inside, double X, double Z)> others = stackalloc (double, double, double)[24]; var count = 0;
        for (var i = cliffs.Length - 1; i >= 0; i--)
        {
            var b = cliffs[i]; if (b.Kind != "erase" && b.Kind != (high ? "height_cliff_high" : "height_cliff") || x < b.MinX || x > b.MaxX || z < b.MinZ || z > b.MaxZ) continue;
            var (far, dx, dz) = Nearest(b.Stroke, x, z); var d = b.Radius - far;
            if (b.Kind == "erase") { limit = Math.Min(limit, -d); if (limit <= -CliffNear) break; continue; }
            // A rim that the eraser took away does not reach out to anything.
            var bitten = d > limit; d = Math.Min(d, limit); if (bitten) (dx, dz) = (0, 0); else if (far > 1e-9) { dx /= far; dz /= far; }
            if (!bitten && count < others.Length) others[count++] = (d, dx, dz);
            if (d > best) (best, bestX, bestZ) = (d, dx, dz);
        }
        if (best is >= 1 or <= -CliffNear) return best;
        // Between two rims that look at each other, less than the bridge apart, the land stands as high as on both sides.
        for (var i = 0; i < count; i++)
        {
            var (d, dx, dz) = others[i]; var opposite = -(dx * bestX + dz * bestZ); if (opposite <= .2) continue;
            bridge = Math.Max(bridge, Math.Clamp((opposite - .2) / .4, 0, 1) * Math.Clamp((CliffBridge + Math.Min(0, best) + Math.Min(0, d)) / .8, 0, 1));
        }
        return best + (1 - best) * bridge;
    }
    private double Cliffs(double x, double z)
    {
        if (cliffs.Length == 0) return 0;
        static double Edge(double inside) { var t = Math.Clamp((inside - CliffWeak) / (CliffEdge - CliffWeak), 0, 1); return t * t * (3 - 2 * t); }
        var open = passes ? Opened(x, z, .6) : 0; double low = Whole(false), high = Whole(true);
        // A crumb of high land no wider than a few steps carries no wall (LedgeField rounds it away), so it lifts nothing either.
        double Whole(bool tall)
        {
            var inside = InCliff(x, z, tall); if (inside is <= 0 or >= 1.5) return inside; var land = 0;
            for (var i = 0; i < 8; i++) { var a = i * Math.PI / 4; if (InCliff(x + Math.Cos(a) * 2.2, z + Math.Sin(a) * 2.2, tall) > 0) land++; }
            return inside * Math.Clamp(land - 2, 0, 1);
        }
        // In a passage the wall is a slope: from a little before its foot to well inside its top.
        double Climb(double inside, double length) { var wall = Edge(inside); if (open <= 0) return wall; var t = Math.Clamp((inside + RampFoot) / length, 0, 1); return wall + (t * t * (3 - 2 * t) - wall) * open; }
        return Math.Max(Cliff * Climb(low, RampLow), HighCliff * Climb(high, RampHigh));
    }
    private readonly bool passes;
    /// <summary>Where the slope of a passage begins before a cliff, and how long it is for a low and a high one, metres.</summary>
    private const double RampFoot = 2.5, RampLow = 6, RampHigh = 9;
    /// <summary>1 inside a passage, 0 outside, softly over its rim; a cliff painted later closes it.</summary>
    private double Opened(double x, double z, double rim)
    {
        for (var i = cliffs.Length - 1; i >= 0; i--)
        {
            var b = cliffs[i]; if (b.Kind == "erase" || x < b.MinX || x > b.MaxX || z < b.MinZ || z > b.MaxZ) continue;
            var inside = b.Radius - Nearest(b.Stroke, x, z).Far; if (inside <= -rim) continue;
            if (b.Kind != PassKit.Brush) { if (inside > 0) return 0; continue; }
            return Math.Clamp((inside + rim) / rim, 0, 1);
        }
        return 0;
    }
    /// <summary>Whether a passage opens the cliffs at a point.</summary>
    public bool InPass(double x, double z) => passes && Opened(x, z, .3) > 0;
    /// <summary>Whether there is a cliff at this point or just beside it: the place where a passage needs stones along its edge.</summary>
    internal bool Climbs(double x, double z) => cliffs.Length > 0 && (InCliff(x, z, false) is > -1.5 and < RampLow - RampFoot || InCliff(x, z, true) is > -1.5 and < RampHigh - RampFoot);

    public Relief(HeightMap? map, IEnumerable<TerrainStroke> strokes, double width, double depth)
    {
        bright = this; this.map = map; cellX = map is null ? 1 : width / map.Width; cellZ = map is null ? 1 : depth / map.Height;
        // The eraser levels what was raised before it and takes cliffs away; with nothing raised before it there is nothing to do.
        var all = strokes.Where(s => s.Points.Count > 0 && (s.Material is "erase" or PassKit.Brush || TerrainMaterials.Find(s.Material)?.IsHeight == true)).ToList();
        static bool Stands(TerrainStroke s) => s.Material is "height_cliff" or "height_cliff_high";
        cliffs = [.. all.SkipWhile(s => !Stands(s)).Where(s => Stands(s) || s.Material is "erase" or PassKit.Brush).Select(s => { double r = Stands(s) ? Math.Max(Thinnest, s.Radius) : s.Radius, far = r + CliffNear; return (s, r, s.Material, s.Points.Min(p => p.X) - far, s.Points.Min(p => p.Z) - far, s.Points.Max(p => p.X) + far, s.Points.Max(p => p.Z) + far); })];
        passes = cliffs.Any(c => c.Kind == PassKit.Brush);
        brushes = [.. all.Where(s => !Stands(s) && s.Material != PassKit.Brush).SkipWhile(s => s.Material == "erase").Select(s => (s, s.Material,
            s.Points.Min(p => p.X) - s.Radius, s.Points.Min(p => p.Z) - s.Radius, s.Points.Max(p => p.X) + s.Radius, s.Points.Max(p => p.Z) + s.Radius))];
        if (cliffs.Length > 0) Ways = [.. strokes.Where(s => ClimbKit.Is(s.Material) && s.Points.Count == 2).Select(s => new Climb(s)).Where(Leads)];
        if (map is not null) { blocks = map.Blocks(Math.Max(1, (int)Math.Round(30 / cellX))); bright = new(this); }
    }
    /// <summary>The stairs and ramps that stand on a cliff that is there.</summary>
    public IReadOnlyList<Climb> Ways { get; } = [];
    /// <summary>Whether the edge a way up was made for is still where it was, and no passage has opened it since.</summary>
    private bool Leads(Climb c) => c.Drop <= Highest(c.X, c.Z) && !InPass(c.X, c.Z) && (Math.Abs(InCliff(c.X, c.Z, false) - .5) < .8 || Math.Abs(InCliff(c.X, c.Z, true) - .5) < .8) && InCliff(c.X, c.Z + 1.5, c.Drop > Cliff) < InCliff(c.X, c.Z, c.Drop > Cliff);
    private double Highest(double x, double z) => InCliff(x, z, true) > -.5 ? HighCliff : InCliff(x, z, false) > -.5 ? Cliff : 0;
    private Relief(Relief land) { (map, cellX, cellZ, blocks, brushes, cliffs, passes, steeper) = (land.map, land.cellX, land.cellZ, land.blocks, land.brushes, land.cliffs, land.passes, HillLight); bright = this; }

    /// <summary>Metres above the sea.</summary>
    public double At(double x, double z) => At(x, z, brushes.Length) + Cliffs(x, z);

    private double At(double x, double z, int upTo)
    {
        var h = Map(x, z);
        for (var i = 0; i < upTo; i++)
        {
            var (stroke, kind, minX, minZ, maxX, maxZ) = brushes[i];
            if (x < minX || x > maxX || z < minZ || z > maxZ) continue;
            var reach = Reach(stroke, x, z); if (reach <= 0) continue;
            h = kind switch
            {
                "height_raise" => h + stroke.Radius * Push * reach,
                "height_lower" => h - stroke.Radius * Push * reach,
                // Back to the land of the map, softly at the rim.
                "erase" => h + (Map(x, z) - h) * Math.Min(1, reach * 2),
                // The level where the stroke began, before it: a terrace for a house, a road, a field.
                "height_flat" => h + (At(stroke.Points[0].X, stroke.Points[0].Z, i) - h) * Math.Min(1, reach * 1.6),
                // The mean of the ground around, without the brushes that smooth: soft, never a sudden pit.
                "height_smooth" => h + (Around(x, z, stroke.Radius * .35, i) - h) * reach,
                _ => h
            };
        }
        return h;
    }
    private double Around(double x, double z, double d, int upTo)
    {
        double sum = 0; var n = 0;
        for (var k = 0; k < 6; k++) { var a = k * Math.PI / 3; sum += Plain(x + Math.Cos(a) * d, z + Math.Sin(a) * d, upTo); n++; }
        return sum / n;
    }
    private double Plain(double x, double z, int upTo)
    {
        var h = Map(x, z);
        for (var i = 0; i < upTo; i++)
        {
            var (stroke, kind, minX, minZ, maxX, maxZ) = brushes[i];
            if (kind is not ("height_raise" or "height_lower" or "erase") || x < minX || x > maxX || z < minZ || z > maxZ) continue;
            if (kind == "erase") h += (Map(x, z) - h) * Math.Min(1, Reach(stroke, x, z) * 2); else h += (kind == "height_raise" ? 1 : -1) * stroke.Radius * Push * Reach(stroke, x, z);
        }
        return h;
    }
    /// <summary>1 in the middle of the stroke, softly down to 0 at its edge.</summary>
    private static double Reach(TerrainStroke stroke, double x, double z)
    {
        var d = Distance(stroke, x, z) / stroke.Radius; return d >= 1 ? 0 : .5 + .5 * Math.Cos(d * Math.PI);
    }
    /// <summary>Metres from the path of the stroke, and the way to its nearest point.</summary>
    private static (double Far, double X, double Z) Nearest(TerrainStroke stroke, double x, double z)
    {
        double best = double.MaxValue, bx = 0, bz = 0; var points = stroke.Points;
        for (var p = 0; p < Math.Max(1, points.Count - 1); p++)
        {
            var from = points[p]; var to = p + 1 < points.Count ? points[p + 1] : from; double dx = to.X - from.X, dz = to.Z - from.Z, length = dx * dx + dz * dz, px = x - from.X, pz = z - from.Z;
            var t = length > 0 ? Math.Clamp((px * dx + pz * dz) / length, 0, 1) : 0; px -= dx * t; pz -= dz * t; var d = px * px + pz * pz; if (d < best) (best, bx, bz) = (d, -px, -pz);
        }
        return (Math.Sqrt(best), bx, bz);
    }
    /// <summary>Metres from the path of the stroke.</summary>
    private static double Distance(TerrainStroke stroke, double x, double z)
    {
        var best = double.MaxValue; var points = stroke.Points;
        for (var p = 0; p < Math.Max(1, points.Count - 1); p++)
        {
            var from = points[p]; var to = p + 1 < points.Count ? points[p + 1] : from; double dx = to.X - from.X, dz = to.Z - from.Z, length = dx * dx + dz * dz, px = x - from.X, pz = z - from.Z;
            var t = length > 0 ? Math.Clamp((px * dx + pz * dz) / length, 0, 1) : 0; px -= dx * t; pz -= dz * t; best = Math.Min(best, px * px + pz * pz);
        }
        return Math.Sqrt(best);
    }

    /// <summary>The height map between its points: a smooth curve through sixteen neighbours, so slopes show no squares.</summary>
    private double Map(double x, double z)
    {
        if (map is null) return 0;
        double u = x / cellX - .5, v = z / cellZ - .5; int cx = (int)Math.Floor(u), cy = (int)Math.Floor(v); double fx = u - cx, fy = v - cy;
        Span<double> row = stackalloc double[4];
        for (var j = 0; j < 4; j++) row[j] = Curve(map.Metres(cx - 1, cy + j - 1), map.Metres(cx, cy + j - 1), map.Metres(cx + 1, cy + j - 1), map.Metres(cx + 2, cy + j - 1), fx);
        return Curve(row[0], row[1], row[2], row[3], fy) * steeper;
    }
    private static double Curve(double a, double b, double c, double d, double t) => b + .5 * t * (c - a + t * (2 * a - 5 * b + 4 * c - d + t * (3 * (b - c) + d - a)));

    /// <summary>How much the ground climbs going this way, metres a metre (negative: down).</summary>
    public double Climb(double x, double z, double dx, double dz)
    {
        var length = Math.Sqrt(dx * dx + dz * dz); if (length < 1e-9 || Flat) return 0;
        dx /= length; dz /= length; return (At(x + dx * .75, z + dz * .75) - At(x - dx * .75, z - dz * .75)) / 1.5;
    }
    /// <summary>Walking speed on a slope: a climb of one in five costs a third, steep ways down are taken carefully.</summary>
    public double Pace(double x, double z, double dx, double dz)
    {
        var climb = Climb(x, z, dx, dz);
        return climb >= 0 ? Math.Max(.45, 1 / (1 + 2.5 * climb)) : Math.Max(.7, 1 - Math.Max(0, -climb - .25) * .8);
    }

    /// <summary>
    /// Light on a square of ground, one value a point (1: as on flat land). Slopes to the sun are lighter, slopes away darker. The
    /// brushes' slopes are measured over a metre and a half or over a point and a half of the picture, whichever is larger; those of the
    /// height map over a cell and a half of it (closer, the steps of its grid would show as stripes), and they are lit stronger.
    /// </summary>
    public float[] Light(double x0, double z0, double size, int pixels)
    {
        var light = new float[pixels * pixels]; var metre = size / pixels; double x1 = x0 + size, z1 = z0 + size, rim = 4 + 4 * metre;
        var hills = !Level(x0 - rim, z0 - rim, x1 + rim, z1 + rim); var brushed = Brushed(x0 - rim, z0 - rim, x1 + rim, z1 + rim);
        if (!hills && !brushed) { Array.Fill(light, 1f); return light; }
        float[]? east = null, south = null;
        if (hills)
        {
            double dx = 1.5 * Math.Max(cellX, metre), dz = 1.5 * Math.Max(cellZ, metre);
            east = Spread(x0, z0, size, pixels, (x, z) => (bright.Map(x + dx, z) - bright.Map(x - dx, z)) / (2 * dx)); south = Spread(x0, z0, size, pixels, (x, z) => (bright.Map(x, z + dz) - bright.Map(x, z - dz)) / (2 * dz));
        }
        var k = Math.Max(1, (int)Math.Ceiling(1.5 / metre)); var side = pixels + 2 * k; var heights = brushed ? new double[side * side] : [];
        // Only what the brushes changed: the hills under them are measured above.
        if (brushed) Parallel.For(0, side, j => { for (var i = 0; i < side; i++) { double x = x0 + (i - k + .5) * metre, z = z0 + (j - k + .5) * metre; heights[j * side + i] = bright.At(x, z) - bright.Map(x, z); } });
        // Far away a slope is seen whole: steeper than the eye allows near, so the gain falls as a point grows.
        var gain = 1.6 + 2.4 * Math.Clamp(Math.Log10(Math.Max(1, metre)) / 1.5, 0, 1);
        for (var j = 0; j < pixels; j++)
            for (var i = 0; i < pixels; i++)
            {
                double gx = 0, gz = 0;
                if (brushed) { gx = (heights[(j + k) * side + i + 2 * k] - heights[(j + k) * side + i]) / (2 * k * metre); gz = (heights[(j + 2 * k) * side + i + k] - heights[j * side + i + k]) / (2 * k * metre); }
                if (hills) { gx += east![j * pixels + i]; gz += south![j * pixels + i]; }
                // Facing the light means the ground rises away from it: the gradient points against the light.
                var facing = -(gx * LightX + gz * LightZ) * gain; facing = facing / (1 + Math.Abs(facing)); // a cliff never goes black or white
                light[j * pixels + i] = (float)(1 + (facing >= 0 ? .28 : .38) * facing);
            }
        return light;
    }

    /// <summary>How dry the land is, one value a point: 1 on tops standing over the country around, -1 in hollows, 0 on a plain. Null: a plain everywhere here.</summary>
    public float[]? Dry(double x0, double z0, double size, int pixels) => blocks is null || Level(x0, z0, x0 + size, z0 + size) ? null
        : Spread(x0, z0, size, pixels, (x, z) => Math.Clamp((Map(x, z) - blocks.Around(x / cellX, z / cellZ)) / DryAt, -1, 1));

    /// <summary>A soft value for every point of a square: asked a few times a map cell, straight between. Squares side by side ask at the same places, so no seam shows.</summary>
    private float[] Spread(double x0, double z0, double size, int pixels, Func<double, double, double> value)
    {
        var metre = size / pixels; var step = 1; while (step * 2 * metre <= Math.Min(cellX, cellZ) / 3 && pixels % (step * 2) == 0) step *= 2;
        var side = pixels / step + 2; var nodes = new float[side * side]; var all = new float[pixels * pixels];
        Parallel.For(0, side, j => { for (var i = 0; i < side; i++) nodes[j * side + i] = (float)value(x0 + (i * step + .5) * metre, z0 + (j * step + .5) * metre); });
        for (var j = 0; j < pixels; j++)
        {
            int y = j / step; var v = j % step / (float)step;
            for (var i = 0; i < pixels; i++) { int n = y * side + i / step; var u = i % step / (float)step; all[j * pixels + i] = (nodes[n] * (1 - u) + nodes[n + 1] * u) * (1 - v) + (nodes[n + side] * (1 - u) + nodes[n + side + 1] * u) * v; }
        }
        return all;
    }
}
