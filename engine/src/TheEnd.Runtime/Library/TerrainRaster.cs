using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>A square RGBA picture (straight alpha), row by row.</summary>
public sealed record TerrainTile(int Size, byte[] Rgba);

/// <summary>
/// Paints terrain strokes into pictures of the map, a square piece (chunk) at a time, the way the game shows the ground:
/// each ground with its tile from the terrain pack, an uneven living edge instead of a drawn circle, a soft shade where a
/// ground ends and light foam along water. The same strokes in the same order give the same pixels.
/// Pure: no window, no disk. The host decodes the pack's picture and uploads the result.
/// </summary>
public static class TerrainRaster
{
    public const int TileSize = 256;
    public const double ChunkMeters = 32;
    public const int PixelsPerMeter = 16;

    // ---------- Material textures ----------

    /// <summary>
    /// The texture of a material: its pack tile made seamless and changed by its recipe, or a painted fallback from its colours
    /// when the pack is missing. Mask and eraser materials have none.
    /// </summary>
    public static TerrainTile? Texture(TerrainMaterial material, Func<string, TerrainTile?> packTile)
    {
        if (material.Kind != "paint") return null;
        var source = material.Tile is { } id ? packTile(id) : null;
        var tile = source is null ? Painted(material) : Seamless(Resample(source, TileSize));
        var made = material.Recipe switch
        {
            "snow" => Snow(tile),
            "mud" => Tone(tile, .55, .5, .45, 1.25),
            "road" => Road(tile, packTile("terrain_v1_gravel") is { } gravel ? Seamless(Resample(gravel, TileSize)) : null),
            "swamp" => Swamp(tile, packTile("terrain_v1_water_shallow") is { } water ? Seamless(Resample(water, TileSize)) : null),
            _ => tile
        };
        // Shrunk once, averaging, to the size it is drawn at: sampling a big tile pixel by pixel would sparkle.
        return Shrink(made, (int)Math.Round(material.TileMeters * PixelsPerMeter));
    }

    /// <summary>Area-averaged smaller copy of a square picture (a box filter); a picture already that small is returned as it is.</summary>
    public static TerrainTile Shrink(TerrainTile tile, int size)
    {
        if (size <= 0 || size >= tile.Size) return tile;
        var output = new byte[size * size * 4]; var step = (double)tile.Size / size;
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                int x0 = (int)(x * step), x1 = Math.Max(x0 + 1, (int)((x + 1) * step)), y0 = (int)(y * step), y1 = Math.Max(y0 + 1, (int)((y + 1) * step));
                double r = 0, g = 0, b = 0; var n = 0;
                for (var sy = y0; sy < y1; sy++) for (var sx = x0; sx < x1; sx++) { var i = (sy * tile.Size + sx) * 4; r += tile.Rgba[i]; g += tile.Rgba[i + 1]; b += tile.Rgba[i + 2]; n++; }
                var o = (y * size + x) * 4; output[o] = Byte(r / n); output[o + 1] = Byte(g / n); output[o + 2] = Byte(b / n); output[o + 3] = 255;
            }
        return new(size, output);
    }

    /// <summary>Square picture of any size scaled to <paramref name="size"/>, bilinear.</summary>
    public static TerrainTile Resample(TerrainTile tile, int size)
    {
        if (tile.Size == size) return tile;
        var output = new byte[size * size * 4];
        var scale = (double)tile.Size / size;
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var (r, g, b) = Sample(tile, (x + .5) * scale - .5, (y + .5) * scale - .5, false);
                var o = (y * size + x) * 4; output[o] = r; output[o + 1] = g; output[o + 2] = b; output[o + 3] = 255;
            }
        return new(size, output);
    }

    /// <summary>
    /// A tile whose edges meet: blended with itself moved by half, the seam of one copy hidden under the middle of the other.
    /// Repeating it shows no grid.
    /// </summary>
    public static TerrainTile Seamless(TerrainTile tile)
    {
        int n = tile.Size, half = n / 2;
        var output = new byte[n * n * 4];
        for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
            {
                // Weight of the shifted copy: 1 at the edges of the original, 0 in its middle.
                double ex = Math.Abs(x - (n - 1) / 2.0) / ((n - 1) / 2.0), ey = Math.Abs(y - (n - 1) / 2.0) / ((n - 1) / 2.0);
                var w = Math.Clamp((Math.Max(ex, ey) - .55) / .45, 0, 1); w = w * w * (3 - 2 * w);
                int a = (y * n + x) * 4, b = (((y + half) % n) * n + (x + half) % n) * 4;
                for (var c = 0; c < 3; c++) output[a + c] = (byte)Math.Round(tile.Rgba[a + c] * (1 - w) + tile.Rgba[b + c] * w);
                output[a + 3] = 255;
            }
        return new(n, output);
    }

    private static TerrainTile Painted(TerrainMaterial m)
    {
        var n = TileSize; var output = new byte[n * n * 4];
        for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
            {
                // Large soft patches and small grain, both repeating with the tile.
                var v = .65 * Periodic(x / 32.0, y / 32.0, n / 32, 11) + .35 * Periodic(x / 8.0, y / 8.0, n / 8, 23);
                var (r, g, b) = v < .5 ? Lerp(m.Dark, m.Base, v * 2) : Lerp(m.Base, m.Light, (v - .5) * 2);
                var o = (y * n + x) * 4; output[o] = r; output[o + 1] = g; output[o + 2] = b; output[o + 3] = 255;
            }
        return new(n, output);
    }
    private static TerrainTile Snow(TerrainTile tile)
    {
        // Sand's light and shade kept, its colour turned to snow: bluish in the hollows, white on the crests.
        var output = (byte[])tile.Rgba.Clone();
        for (var i = 0; i < output.Length; i += 4)
        {
            var l = (output[i] * .3 + output[i + 1] * .59 + output[i + 2] * .11) / 255; var t = Math.Clamp((l - .45) / .45, 0, 1);
            (output[i], output[i + 1], output[i + 2]) = Lerp((178, 196, 222), (252, 253, 255), t);
        }
        return tile with { Rgba = output };
    }
    private static TerrainTile Tone(TerrainTile tile, double r, double g, double b, double contrast)
    {
        var output = (byte[])tile.Rgba.Clone();
        for (var i = 0; i < output.Length; i += 4)
        {
            output[i] = Byte(((output[i] / 255.0 - .5) * contrast + .5) * 255 * r);
            output[i + 1] = Byte(((output[i + 1] / 255.0 - .5) * contrast + .5) * 255 * g);
            output[i + 2] = Byte(((output[i + 2] / 255.0 - .5) * contrast + .5) * 255 * b);
        }
        return tile with { Rgba = output };
    }
    private static TerrainTile Road(TerrainTile earth, TerrainTile? gravel)
    {
        // Packed earth: lighter, flatter, with gravel trodden into it.
        var output = (byte[])earth.Rgba.Clone(); var n = earth.Size;
        for (var i = 0; i < output.Length; i += 4)
        {
            var p = i / 4; var mix = gravel is null ? 0 : .35 + .3 * Periodic(p % n / 24.0, p / n / 24.0, n / 24 == 0 ? 1 : n / 24, 5);
            for (var c = 0; c < 3; c++) output[i + c] = Byte((output[i + c] * 1.18 + 14) * (1 - mix) + (gravel?.Rgba[i + c] ?? 0) * mix);
        }
        return earth with { Rgba = output };
    }
    private static TerrainTile Swamp(TerrainTile grass, TerrainTile? water)
    {
        // Dark grass with standing water in the hollows.
        var output = (byte[])grass.Rgba.Clone(); var n = grass.Size;
        for (var i = 0; i < output.Length; i += 4)
        {
            var p = i / 4; var x = p % n; var y = p / n;
            // Pools of uneven shape: a large and a small wave of noise, so no grid of puddles shows.
            var wave = .7 * Periodic(x / 85.33, y / 85.33, 3, 31) + .3 * Periodic(x / 32.0, y / 32.0, 8, 37);
            var pool = Math.Clamp((wave - .55) / .1, 0, 1);
            byte Murky(int c, double k) => Byte(output[i + c] * k);
            var (r, g, b) = (Murky(0, .62), Murky(1, .72), Murky(2, .55));
            if (water is not null) { r = Byte(r * (1 - pool) + water.Rgba[i] * .55 * pool); g = Byte(g * (1 - pool) + water.Rgba[i + 1] * .62 * pool); b = Byte(b * (1 - pool) + water.Rgba[i + 2] * .55 * pool); }
            (output[i], output[i + 1], output[i + 2]) = (r, g, b);
        }
        return grass with { Rgba = output };
    }

    // ---------- Chunks ----------

    /// <summary>Strokes that reach into the square [x0, x0+size) × [z0, z0+size), in drawing order.</summary>
    public static List<TerrainStroke> Touching(IReadOnlyList<TerrainStroke> strokes, double x0, double z0, double size)
    {
        var found = new List<TerrainStroke>();
        foreach (var stroke in strokes)
        {
            if (stroke.Points.Count == 0) continue;
            var reach = stroke.Radius + Jitter(stroke.Radius) + Soft;
            if (stroke.Points.Max(p => p.X) + reach < x0 || stroke.Points.Min(p => p.X) - reach > x0 + size ||
                stroke.Points.Max(p => p.Z) + reach < z0 || stroke.Points.Min(p => p.Z) - reach > z0 + size) continue;
            found.Add(stroke);
        }
        return found;
    }

    private const double Soft = .16;
    private static double Jitter(double radius) => Math.Min(.55, radius * .3);

    /// <summary>
    /// The picture of one chunk: <paramref name="pixels"/> square, straight alpha, transparent where nothing is painted.
    /// Masks are not drawn (they are rules, the editor shows them on top); the eraser cuts what lies under it.
    /// </summary>
    public static byte[] Render(IReadOnlyList<TerrainStroke> strokes, double x0, double z0, double size, int pixels, Func<string, TerrainTile?> textureOf)
    {
        var count = pixels * pixels;
        var r = new float[count]; var g = new float[count]; var b = new float[count]; var a = new float[count]; // premultiplied while composing
        var distance = new float[count];
        var metre = size / pixels;
        foreach (var stroke in Touching(strokes, x0, z0, size))
        {
            var material = TerrainMaterials.Find(stroke.Material);
            if (material is null || material.Kind == "mask") continue;
            var texture = material.Kind == "paint" ? textureOf(material.Id) : null;
            if (material.Kind == "paint" && texture is null) continue;
            var jitter = Jitter(stroke.Radius); var reach = stroke.Radius + jitter + Soft;
            // Distance to the stroke's path, only over the pixels its capsules can touch.
            var minX = Math.Max(0, (int)Math.Floor((stroke.Points.Min(q => q.X) - reach - x0) / metre)); var maxX = Math.Min(pixels - 1, (int)Math.Ceiling((stroke.Points.Max(q => q.X) + reach - x0) / metre));
            var minY = Math.Max(0, (int)Math.Floor((stroke.Points.Min(q => q.Z) - reach - z0) / metre)); var maxY = Math.Min(pixels - 1, (int)Math.Ceiling((stroke.Points.Max(q => q.Z) + reach - z0) / metre));
            if (minX > maxX || minY > maxY) continue;
            for (var y = minY; y <= maxY; y++) Array.Fill(distance, float.MaxValue, y * pixels + minX, maxX - minX + 1);
            for (var p = 0; p < stroke.Points.Count; p++)
            {
                var from = stroke.Points[p]; var to = p + 1 < stroke.Points.Count ? stroke.Points[p + 1] : from;
                int sx = Math.Max(0, (int)Math.Floor((Math.Min(from.X, to.X) - reach - x0) / metre)), ex = Math.Min(pixels - 1, (int)Math.Ceiling((Math.Max(from.X, to.X) + reach - x0) / metre));
                int sy = Math.Max(0, (int)Math.Floor((Math.Min(from.Z, to.Z) - reach - z0) / metre)), ey = Math.Min(pixels - 1, (int)Math.Ceiling((Math.Max(from.Z, to.Z) + reach - z0) / metre));
                if (sx > ex || sy > ey) continue;
                double dx = to.X - from.X, dz = to.Z - from.Z, length = dx * dx + dz * dz;
                for (var y = sy; y <= ey; y++)
                {
                    var wz = z0 + (y + .5) * metre;
                    for (var x = sx; x <= ex; x++)
                    {
                        var wx = x0 + (x + .5) * metre;
                        var t = length > 0 ? Math.Clamp(((wx - from.X) * dx + (wz - from.Z) * dz) / length, 0, 1) : 0;
                        double nx = from.X + dx * t - wx, nz = from.Z + dz * t - wz;
                        var d = (float)Math.Sqrt(nx * nx + nz * nz);
                        var i = y * pixels + x; if (d < distance[i]) distance[i] = d;
                    }
                }
            }
            for (var y = minY; y <= maxY; y++)
            {
                var wz = z0 + (y + .5) * metre;
                for (var x = minX; x <= maxX; x++)
                {
                    var i = y * pixels + x; var d = distance[i]; if (d >= reach) continue;
                    var wx = x0 + (x + .5) * metre;
                    // The edge wanders: two sizes of world noise, the same for every chunk, so pieces join.
                    var edge = stroke.Radius + jitter * (WorldNoise(wx / 1.6, wz / 1.6) * 1.4 - .7 + (WorldNoise(wx / .45 + 50, wz / .45) - .5) * .5);
                    var cover = Smooth((edge + Soft - d) / (2 * Soft)); if (cover <= 0) continue;
                    if (material.Kind == "erase") { var keep = 1 - (float)cover; r[i] *= keep; g[i] *= keep; b[i] *= keep; a[i] *= keep; continue; }
                    var (cr, cg, cb) = Sample(texture!, wx / material.TileMeters * texture!.Size, wz / material.TileMeters * texture.Size, true);
                    double fr = cr, fg = cg, fb = cb;
                    var inside = edge - d; // metres from the edge, inwards
                    if (material.Water)
                    {
                        // Foam along the bank, then the water darkens as it deepens.
                        var foam = Math.Clamp(1 - inside / .45, 0, 1) * (.55 + .45 * WorldNoise(wx / .6 + 9, wz / .6)) * .55;
                        var depth = Math.Clamp(inside / 3, 0, 1) * .18;
                        fr = (fr * (1 - depth)) * (1 - foam) + 240 * foam; fg = (fg * (1 - depth)) * (1 - foam) + 248 * foam; fb = (fb * (1 - depth * .5)) * (1 - foam) + 250 * foam;
                    }
                    else
                    {
                        var shade = 1 - Math.Clamp(1 - inside / .35, 0, 1) * .16; // a soft shadow under the rim of the ground
                        fr *= shade; fg *= shade; fb *= shade;
                    }
                    var c = (float)cover; var rest = 1 - c;
                    r[i] = (float)(fr * c) + r[i] * rest; g[i] = (float)(fg * c) + g[i] * rest; b[i] = (float)(fb * c) + b[i] * rest; a[i] = c + a[i] * rest;
                }
            }
        }
        var output = new byte[count * 4];
        for (var i = 0; i < count; i++)
        {
            if (a[i] <= 0) continue;
            output[i * 4] = Byte(r[i] / a[i]); output[i * 4 + 1] = Byte(g[i] / a[i]); output[i * 4 + 2] = Byte(b[i] / a[i]); output[i * 4 + 3] = Byte(a[i] * 255);
        }
        return output;
    }

    /// <summary>A key that changes when anything drawn in the chunk changes: the strokes reaching it and the look version.</summary>
    public static string Key(IReadOnlyList<TerrainStroke> touching, int lookVersion)
    {
        var hash = new HashCode(); hash.Add(lookVersion);
        foreach (var stroke in touching) { hash.Add(stroke.Id, StringComparer.Ordinal); hash.Add(stroke.Material, StringComparer.Ordinal); hash.Add(stroke.Radius); hash.Add(stroke.Points.Count); }
        return $"{touching.Count}:{hash.ToHashCode():x8}";
    }

    // ---------- Helpers ----------

    private static (byte, byte, byte) Sample(TerrainTile tile, double u, double v, bool wrap)
    {
        var n = tile.Size;
        int x0 = (int)Math.Floor(u), y0 = (int)Math.Floor(v); double fx = u - x0, fy = v - y0;
        int Wrap(int i) => wrap ? ((i % n) + n) % n : Math.Clamp(i, 0, n - 1);
        int a = (Wrap(y0) * n + Wrap(x0)) * 4, b = (Wrap(y0) * n + Wrap(x0 + 1)) * 4, c = (Wrap(y0 + 1) * n + Wrap(x0)) * 4, d = (Wrap(y0 + 1) * n + Wrap(x0 + 1)) * 4;
        byte Channel(int k) => Byte((tile.Rgba[a + k] * (1 - fx) + tile.Rgba[b + k] * fx) * (1 - fy) + (tile.Rgba[c + k] * (1 - fx) + tile.Rgba[d + k] * fx) * fy);
        return (Channel(0), Channel(1), Channel(2));
    }
    private static double Smooth(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }
    private static byte Byte(double v) => (byte)Math.Clamp(Math.Round(v), 0, 255);
    private static (byte, byte, byte) Lerp((byte R, byte G, byte B) a, (byte R, byte G, byte B) b, double t) =>
        (Byte(a.R + (b.R - a.R) * t), Byte(a.G + (b.G - a.G) * t), Byte(a.B + (b.B - a.B) * t));
    private static double Hash(int x, int y, int seed)
    {
        unchecked
        {
            var h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
            h = (h ^ (h >> 13)) * 1274126177; h ^= h >> 16;
            return h / (double)uint.MaxValue;
        }
    }
    /// <summary>Smooth value noise 0..1 that repeats every <paramref name="period"/> cells.</summary>
    private static double Periodic(double x, double y, int period, int seed)
    {
        period = Math.Max(1, period);
        int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y); double fx = Smooth(x - ix), fy = Smooth(y - iy);
        int Wrap(int i) => ((i % period) + period) % period;
        double h00 = Hash(Wrap(ix), Wrap(iy), seed), h10 = Hash(Wrap(ix + 1), Wrap(iy), seed), h01 = Hash(Wrap(ix), Wrap(iy + 1), seed), h11 = Hash(Wrap(ix + 1), Wrap(iy + 1), seed);
        return (h00 * (1 - fx) + h10 * fx) * (1 - fy) + (h01 * (1 - fx) + h11 * fx) * fy;
    }
    /// <summary>Smooth value noise 0..1 over the whole world.</summary>
    private static double WorldNoise(double x, double y)
    {
        int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y); double fx = Smooth(x - ix), fy = Smooth(y - iy);
        return (Hash(ix, iy, 7) * (1 - fx) + Hash(ix + 1, iy, 7) * fx) * (1 - fy) + (Hash(ix, iy + 1, 7) * (1 - fx) + Hash(ix + 1, iy + 1, 7) * fx) * fy;
    }
}
