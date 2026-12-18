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

/// <summary>
/// The height of the world at any point: the height map, smooth between its points, changed by the height brushes in the order
/// they were drawn. The picture (light and shade on slopes) and the game (climbing is slower) ask this one class.
/// </summary>
public sealed class Relief
{
    /// <summary>How far one stroke of the raise or lower brush moves the ground at its middle, as a share of its radius.</summary>
    public const double Push = .12;
    /// <summary>How much one stroke of the cliff brush lifts the land inside it: one middle ledge. Two strokes make a high one.</summary>
    public const double Cliff = 2.5;
    /// <summary>Metres over which the cliff brush climbs: steep, so a ledge stands there.</summary>
    public const double CliffEdge = 1;
    /// <summary>Sun from the upper left of the screen, as everything else in the world is lit.</summary>
    private const double LightX = -.7071, LightZ = -.7071;
    private readonly HeightMap? map; private readonly double cellX, cellZ;
    private readonly (TerrainStroke Stroke, string Kind, double MinX, double MinZ, double MaxX, double MaxZ)[] brushes;
    public bool Flat => map is null && brushes.Length == 0;
    /// <summary>Whether nothing lifts or lowers the land near this box: one hill somewhere must not cost the whole continent its light.</summary>
    public bool FlatIn(double x0, double z0, double x1, double z1) => map is null && !brushes.Any(b => b.MaxX >= x0 && b.MinX <= x1 && b.MaxZ >= z0 && b.MinZ <= z1);
    /// <summary>Whether a stroke of the cliff brush reaches into this box: ledges stand only where the author drew a cliff.</summary>
    public bool CliffIn(double x0, double z0, double x1, double z1)
    {
        foreach (var b in brushes)
            if (b.Kind == "height_cliff" && b.MaxX + CliffEdge >= x0 && b.MinX - CliffEdge <= x1 && b.MaxZ + CliffEdge >= z0 && b.MinZ - CliffEdge <= z1) return true;
        return false;
    }

    public Relief(HeightMap? map, IEnumerable<TerrainStroke> strokes, double width, double depth)
    {
        this.map = map; cellX = map is null ? 1 : width / map.Width; cellZ = map is null ? 1 : depth / map.Height;
        brushes = [.. strokes.Where(s => s.Points.Count > 0 && TerrainMaterials.Find(s.Material)?.IsHeight == true).Select(s => (s, s.Material,
            s.Points.Min(p => p.X) - s.Radius, s.Points.Min(p => p.Z) - s.Radius, s.Points.Max(p => p.X) + s.Radius, s.Points.Max(p => p.Z) + s.Radius))];
    }

    /// <summary>Metres above the sea.</summary>
    public double At(double x, double z) => At(x, z, brushes.Length);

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
                // A step: the land inside the stroke stands one ledge higher, with a sharp edge where a ledge will stand.
                "height_cliff" => h + Cliff * Edge(stroke, x, z),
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
            if (kind is not ("height_raise" or "height_lower" or "height_cliff") || x < minX || x > maxX || z < minZ || z > maxZ) continue;
            h += kind == "height_cliff" ? Cliff * Edge(stroke, x, z) : (kind == "height_raise" ? 1 : -1) * stroke.Radius * Push * Reach(stroke, x, z);
        }
        return h;
    }
    /// <summary>1 in the middle of the stroke, softly down to 0 at its edge.</summary>
    private static double Reach(TerrainStroke stroke, double x, double z)
    {
        var d = Distance(stroke, x, z) / stroke.Radius; return d >= 1 ? 0 : .5 + .5 * Math.Cos(d * Math.PI);
    }
    /// <summary>1 inside the stroke, 0 outside, the change taking <see cref="CliffEdge"/> metres: steep enough for a ledge.</summary>
    private static double Edge(TerrainStroke stroke, double x, double z)
    {
        var t = Math.Clamp((stroke.Radius - Distance(stroke, x, z)) / CliffEdge, 0, 1); return t * t * (3 - 2 * t);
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
        return Curve(row[0], row[1], row[2], row[3], fy);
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
    /// Light on a square of ground, one value a point (1: as on flat land). Slopes to the sun are lighter, slopes away darker; the
    /// slope is measured over a metre or over one point of the picture, whichever is larger, so far views show hills, near views
    /// a calm tint. Heights are read on a grid with a margin around, then each point compares the points a map cell and a half away.
    /// </summary>
    public float[] Light(double x0, double z0, double size, int pixels)
    {
        var light = new float[pixels * pixels]; if (Flat) { Array.Fill(light, 1f); return light; }
        // The slope is measured across a cell and a half of the map at least: closer, the steps of its grid would show as stripes.
        var metre = size / pixels; var k = Math.Max(1, (int)Math.Ceiling(1.5 * Math.Max(cellX, cellZ) / metre)); var side = pixels + 2 * k; var heights = new double[side * side];
        Parallel.For(0, side, j => { for (var i = 0; i < side; i++) heights[j * side + i] = At(x0 + (i - k + .5) * metre, z0 + (j - k + .5) * metre); });
        // Far away a slope is seen whole: steeper than the eye allows near, so the gain falls as a point grows.
        var gain = 1.6 + 2.4 * Math.Clamp(Math.Log10(Math.Max(1, metre)) / 1.5, 0, 1);
        for (var j = 0; j < pixels; j++)
            for (var i = 0; i < pixels; i++)
            {
                double gx = (heights[(j + k) * side + i + 2 * k] - heights[(j + k) * side + i]) / (2 * k * metre), gz = (heights[(j + 2 * k) * side + i + k] - heights[j * side + i + k]) / (2 * k * metre);
                // Facing the light means the ground rises away from it: the gradient points against the light.
                var facing = -(gx * LightX + gz * LightZ) * gain; facing = facing / (1 + Math.Abs(facing)); // a cliff never goes black or white
                light[j * pixels + i] = (float)(1 + (facing >= 0 ? .28 : .38) * facing);
            }
        return light;
    }
}
