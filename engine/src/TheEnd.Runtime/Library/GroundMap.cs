using System.Collections.Concurrent;
using System.IO.Compression;

namespace TheEnd.Runtime.Library;

/// <summary>
/// A drawn map of the land: a picture where every point names a ground material. It lies under all strokes, so a whole
/// continent — its exact coast, rivers and lands — costs one small file instead of thousands of strokes.
/// One byte a point: the material's number, and a flag when everything near the point is the same ground.
/// </summary>
public sealed class GroundMap
{
    public const string MediaType = "application/x-theend-ground", Extension = ".ground";
    public const int MaxSide = 8192;
    private const byte Plain = 0x80, Number = 0x7F;
    private static readonly byte[] Magic = "TEGROUND1"u8.ToArray();
    private readonly byte[] points;
    private readonly byte[] packed;
    public int Width { get; }
    public int Height { get; }
    public IReadOnlyList<TerrainMaterial> Materials { get; }

    private GroundMap(int width, int height, IReadOnlyList<TerrainMaterial> materials, byte[] numbers, byte[]? file = null)
    {
        (Width, Height, Materials, points) = (width, height, materials, numbers);
        packed = file ?? Pack(); MarkPlain();
    }

    /// <summary>Reads a picture (RGBA, row by row) where each colour stands for the ground (or the forest and mountains, when <paramref name="covers"/>) with the nearest map colour (<see cref="TerrainMaterial.Base"/>).</summary>
    public static GroundMap FromColors(int width, int height, byte[] rgba, bool covers = false)
    {
        CheckSize(width, height);
        if (rgba.Length != width * height * 4) throw new InvalidDataException("Карта земли: размер картинки не совпадает.");
        var all = TerrainMaterials.All.Where(m => covers ? m.IsCover : m.Kind == "paint" && m.Id != TerrainMaterials.Field).ToList(); var used = new Dictionary<TerrainMaterial, byte>(); var known = new Dictionary<int, byte>();
        var numbers = new byte[width * height];
        for (var i = 0; i < numbers.Length; i++)
        {
            int r = rgba[i * 4], g = rgba[i * 4 + 1], b = rgba[i * 4 + 2]; var color = r << 16 | g << 8 | b;
            if (!known.TryGetValue(color, out var number))
            {
                // A field only by its exact colour: brown land of an old picture must not turn into ploughed land.
                var nearest = !covers && TerrainMaterials.Find(TerrainMaterials.Field) is { } field && field.Base == ((byte)r, (byte)g, (byte)b) ? field : all.MinBy(m => (m.Base.R - r) * (m.Base.R - r) + (m.Base.G - g) * (m.Base.G - g) + (m.Base.B - b) * (m.Base.B - b))!;
                if (!used.TryGetValue(nearest, out number)) used[nearest] = number = (byte)used.Count;
                known[color] = number;
            }
            numbers[i] = number;
        }
        return new(width, height, [.. used.OrderBy(u => u.Value).Select(u => u.Key)], numbers);
    }
    /// <summary>The picture back, in the map colours: to correct in any drawing program and load again.</summary>
    public byte[] ToColors()
    {
        var rgba = new byte[points.Length * 4];
        for (var i = 0; i < points.Length; i++) { var c = Materials[points[i] & Number].Base; rgba[i * 4] = c.R; rgba[i * 4 + 1] = c.G; rgba[i * 4 + 2] = c.B; rgba[i * 4 + 3] = 255; }
        return rgba;
    }

    public byte[] ToFile() => packed;
    private byte[] Pack()
    {
        using var file = new MemoryStream();
        using (var writer = new BinaryWriter(file, System.Text.Encoding.UTF8, true))
        {
            writer.Write(Magic); writer.Write(Width); writer.Write(Height); writer.Write((byte)Materials.Count);
            foreach (var material in Materials) writer.Write(material.Id);
        }
        using (var deflate = new DeflateStream(file, CompressionLevel.Optimal, true)) deflate.Write(points);
        return file.ToArray();
    }
    public static GroundMap FromFile(byte[] file)
    {
        try
        {
            using var stream = new MemoryStream(file); using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8);
            if (!reader.ReadBytes(Magic.Length).AsSpan().SequenceEqual(Magic)) throw new InvalidDataException("Карта земли: неизвестный файл.");
            int width = reader.ReadInt32(), height = reader.ReadInt32(); CheckSize(width, height);
            var materials = new List<TerrainMaterial>();
            for (int i = 0, count = reader.ReadByte(); i < count; i++)
            {
                var id = reader.ReadString();
                materials.Add(TerrainMaterials.Find(id) is { } found && (found.Kind == "paint" || found.IsCover) ? found : throw new InvalidDataException("Карта земли: неизвестная земля " + id));
            }
            var numbers = new byte[width * height];
            using var deflate = new DeflateStream(stream, CompressionMode.Decompress); deflate.ReadExactly(numbers);
            if (numbers.AsSpan().IndexOfAnyExceptInRange((byte)0, (byte)(materials.Count - 1)) >= 0) throw new InvalidDataException("Карта земли: файл повреждён.");
            return new(width, height, materials, numbers, file);
        }
        catch (EndOfStreamException) { throw new InvalidDataException("Карта земли: файл повреждён."); }
    }
    private static void CheckSize(int width, int height)
    {
        if (width is < 4 or > MaxSide || height is < 4 or > MaxSide) throw new InvalidDataException($"Карта земли: нужна картинка от 4 до {MaxSide} точек в стороне.");
    }

    // Files are named by their content, so one copy in memory serves the editor, the game and every Undo step.
    private static readonly ConcurrentDictionary<string, WeakReference<GroundMap>> Open = new(StringComparer.Ordinal);
    private static readonly Lock opening = new();
    /// <summary>The map from a content-named file; the same name gives the same copy while anybody uses it.</summary>
    public static GroundMap Load(string path)
    {
        var name = Path.GetFileName(path);
        lock (opening)
        {
            if (Open.TryGetValue(name, out var weak) && weak.TryGetTarget(out var ready)) return ready;
            var map = FromFile(File.ReadAllBytes(path)); Open[name] = new(map); return map;
        }
    }

    /// <summary>Marks points with the same ground two points around: there neither the picture nor the rules look for an edge.</summary>
    private void MarkPlain()
    {
        // First along the rows, by whole runs of one ground, then down the columns.
        int w = Width, h = Height; var across = new byte[points.Length]; var plain = new byte[points.Length];
        Parallel.For(0, h, y =>
        {
            var row = points.AsSpan(y * w, w); var mark = across.AsSpan(y * w, w);
            for (var x = 0; x < w;)
            {
                var end = row[x..].IndexOfAnyExcept(row[x]); end = end < 0 ? w : x + end; // a run of one ground
                int from = x == 0 ? 0 : x + 2, to = end == w ? w : end - 2; if (to > from) mark[from..to].Fill(1);
                x = end;
            }
        });
        Parallel.For(0, h, y =>
        {
            int top = Math.Max(0, y - 2), bottom = Math.Min(h - 1, y + 2);
            for (var x = 0; x < w; x++)
            {
                var i = y * w + x; if (across[i] == 0) continue;
                var same = true; for (var k = top; same && k <= bottom; k++) same = across[k * w + x] == 1 && points[k * w + x] == points[i];
                if (same) plain[i] = Plain;
            }
        });
        for (var i = 0; i < points.Length; i++) points[i] |= plain[i];
    }

    /// <summary>The map stretched over a world of this size.</summary>
    public GroundLayer Over(double width, double depth) => new(this, width, depth);

    internal byte At(int x, int y) => points[Math.Clamp(y, 0, Height - 1) * Width + Math.Clamp(x, 0, Width - 1)];
    internal static bool IsPlain(byte point) => (point & Plain) != 0;
    internal static int NumberOf(byte point) => point & Number;
}

/// <summary>
/// A ground map lying on the world. Between its points the edges are rounded and wander a little, so a point several metres wide
/// shows no squares. The picture and the rules ask the same question, so the hero stops exactly where the water is drawn.
/// </summary>
public sealed class GroundLayer(GroundMap map, double width, double depth)
{
    private readonly double cellX = width / map.Width, cellZ = depth / map.Height, cell = Math.Min(width / map.Width, depth / map.Height);
    public GroundMap Map => map;

    /// <summary>The ground at a point, the one beyond the nearest edge (-1: none near), and how far that edge is, metres.</summary>
    internal readonly record struct Spot(int Ground, int Other, double Inside);

    /// <summary>The ground under a point of the world.</summary>
    public TerrainMaterial At(double x, double z) => map.Materials[Look(x, z).Ground];
    /// <summary>Adds every material that may lie in a rectangle of the world.</summary>
    internal void Collect(double x0, double z0, double x1, double z1, HashSet<string> found)
    {
        Span<bool> seen = stackalloc bool[map.Materials.Count]; seen.Clear();
        for (int y = (int)(z0 / cellZ) - 2, bottom = (int)(z1 / cellZ) + 2; y <= bottom; y++) for (int x = (int)(x0 / cellX) - 2, right = (int)(x1 / cellX) + 2; x <= right; x++) seen[GroundMap.NumberOf(map.At(x, y))] = true;
        for (var i = 0; i < seen.Length; i++) if (seen[i]) found.Add(map.Materials[i].Id);
    }

    internal Spot Look(double x, double z)
    {
        double u = x / cellX, v = z / cellZ; int cx = (int)Math.Floor(u), cy = (int)Math.Floor(v);
        var here = map.At(cx, cy); if (GroundMap.IsPlain(here)) return new(GroundMap.NumberOf(here), -1, double.MaxValue);
        // The edge wanders by less than one point of the map: bays the size of two points and small teeth a metre or two long.
        double teeth = Math.Min(.5, cell * .12) / cell, u0 = u, v0 = v;
        u += .7 * (TerrainRaster.WorldNoise(u0 / 2.3 + 11, v0 / 2.3) - .5) + teeth * (TerrainRaster.WorldNoise(x / 1.6, z / 1.6 + 5) * 2 - 1);
        v += .7 * (TerrainRaster.WorldNoise(u0 / 2.3, v0 / 2.3 + 23) - .5) + teeth * (TerrainRaster.WorldNoise(x / 1.6 + 7, z / 1.6) * 2 - 1);
        cx = (int)Math.Floor(u); cy = (int)Math.Floor(v); double fx = u - cx - .5, fy = v - cy - .5;
        Span<double> wx = [.5 * (.5 - fx) * (.5 - fx), .75 - fx * fx, .5 * (.5 + fx) * (.5 + fx)], wy = [.5 * (.5 - fy) * (.5 - fy), .75 - fy * fy, .5 * (.5 + fy) * (.5 + fy)];
        Span<double> share = stackalloc double[map.Materials.Count]; share.Clear();
        for (var j = 0; j < 3; j++) for (var i = 0; i < 3; i++) share[GroundMap.NumberOf(map.At(cx + i - 1, cy + j - 1))] += wx[i] * wy[j];
        int first = 0, second = -1;
        for (var i = 1; i < share.Length; i++) if (share[i] > share[first]) { second = first; first = i; } else if (second < 0 || share[i] > share[second]) second = i;
        return second < 0 || share[second] <= 0 ? new(first, -1, double.MaxValue) : new(first, second, (share[first] - share[second]) * cell / 1.5);
    }

    internal Painter Paint(Func<string, TerrainTile?> textureOf, double soft) => new(this, textureOf, soft);

    /// <summary>Paints points of the world: the materials' textures, blended over an edge, with foam where water meets land.</summary>
    internal sealed class Painter(GroundLayer layer, Func<string, TerrainTile?> textureOf, double soft)
    {
        private readonly IReadOnlyList<TerrainMaterial> materials = layer.Map.Materials;
        private readonly TerrainTile?[] textures = [.. layer.Map.Materials.Select(m => textureOf(m.Id))];
        private readonly double land = Math.Max(soft, Math.Min(1.5, layer.cell * .3)), water = Math.Max(soft, layer.cell * .6);

        public (double R, double G, double B)? Color(double x, double z, double dry = 0)
        {
            var spot = layer.Look(x, z);
            if (Shade(spot.Ground, spot.Inside, spot.Other, x, z, dry) is not { } own) return null;
            if (spot.Other < 0) return own;
            bool wet = materials[spot.Ground].Water, otherWet = materials[spot.Other].Water;
            var width = wet && otherWet ? water : wet || otherWet ? soft : land;
            if (spot.Inside >= width || Shade(spot.Other, 0, spot.Ground, x, z, dry) is not { } other) return own;
            var part = TerrainRaster.Smooth(.5 + spot.Inside / (2 * width));
            return (own.R * part + other.R * (1 - part), own.G * part + other.G * (1 - part), own.B * part + other.B * (1 - part));
        }
        private (double R, double G, double B)? Shade(int number, double inside, int beside, double x, double z, double dry)
        {
            if (textures[number] is not { } texture) return null;
            var material = materials[number];
            var (r, g, b) = TerrainRaster.Sample(texture, x / material.TileMeters * texture.Size - .5, z / material.TileMeters * texture.Size - .5, true);
            var shore = beside >= 0 && materials[beside].Water != material.Water;
            if (material.Water)
            {
                // The same shore as a water stroke has: foam at the bank, darker as it deepens.
                var foam = !shore || inside >= .45 ? 0 : (1 - inside / .45) * (.55 + .45 * TerrainRaster.WorldNoise(x / .6 + 9, z / .6)) * .55;
                var deep = (shore ? Math.Clamp(inside / 3, 0, 1) : 1) * .18;
                return (r * (1 - deep) * (1 - foam) + 240 * foam, g * (1 - deep) * (1 - foam) + 248 * foam, b * (1 - deep * .5) * (1 - foam) + 250 * foam);
            }
            var shade = shore ? 1 - Math.Clamp(1 - inside / .35, 0, 1) * .16 : 1;
            var tint = TerrainRaster.Grass(material, dry); return (r * shade * tint.R, g * shade * tint.G, b * shade * tint.B);
        }
    }
}
