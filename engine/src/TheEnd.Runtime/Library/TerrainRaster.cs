using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>A square RGBA picture (straight alpha), row by row.</summary>
public sealed record TerrainTile(int Size, byte[] Rgba)
{
    /// <summary>Other drawings of the same ground with the same edges, laid in turn with this one; null: this one alone.</summary>
    public TerrainTile[]? Others { get; init; }
}

/// <summary>
/// Paints terrain strokes into pictures of the map, a square piece (chunk) at a time, the way the game shows the ground:
/// each ground with its tile from the terrain pack, an uneven living edge instead of a drawn circle, a soft shade where a
/// ground ends and light foam along water. The same strokes in the same order give the same pixels.
/// Pure: no window, no disk. The host decodes the pack's picture and uploads the result.
/// </summary>
public static class TerrainRaster
{
    /// <summary>Size of a fallback texture painted without the pack; pack tiles keep their own size, so no detail is lost.</summary>
    public const int TileSize = 256;
    /// <summary>Every baked square is this many pixels wide, whatever its detail.</summary>
    public const int ChunkPixels = 512;
    /// <summary>Detail of the ground, pixels per metre, each twice the one before: from a continent on one screen (a square is 16 km) to a blade of grass.</summary>
    public static readonly IReadOnlyList<double> Details = [.03125, .0625, .125, .25, .5, 1, 2, 4, 8, 16, 32, 64, 128];
    /// <summary>The finest detail at which the whole map is at most <paramref name="squares"/> pictures: this one is always kept, however big the world is.</summary>
    public static double WholeMapDetail(double width, double depth, int squares = 64)
    {
        var best = Details[0];
        foreach (var detail in Details) { var m = ChunkMeters(detail); if (Math.Ceiling(width / m) * Math.Ceiling(depth / m) <= squares) best = detail; }
        return best;
    }
    /// <summary>Side of a square at this detail, metres.</summary>
    public static double ChunkMeters(double detail) => ChunkPixels / detail;
    /// <summary>The detail that is not stretched when a metre takes this many screen pixels (the finest when none is enough).</summary>
    public static double DetailFor(double screenPixelsPerMeter)
    {
        foreach (var detail in Details) if (detail >= screenPixelsPerMeter * .95) return detail;
        return Details[^1];
    }

    // ---------- Material textures ----------

    /// <summary>
    /// The texture of a material: its pack tile made seamless and changed by its recipe, or a painted fallback from its colours
    /// when the pack is missing. Mask and eraser materials have none.
    /// </summary>
    public static TerrainTile? Texture(TerrainMaterial material, Func<string, TerrainTile?> packTile, double detail = 16) =>
        FullTexture(material, packTile) is { } made ? AtDetail(material, made, detail) : null;

    /// <summary>The texture at its full size shrunk to what one detail shows. Details that need it whole share the same picture.</summary>
    public static TerrainTile AtDetail(TerrainMaterial material, TerrainTile full, double detail) =>
        // Shrunk once, averaging, to the size it is drawn at: sampling a big tile pixel by pixel would sparkle.
        Shrink(full, Math.Max(1, (int)Math.Round(material.TileMeters * detail))) is var one && full.Others is { } others ? one with { Others = [.. others.Select(o => Shrink(o, one.Size))] } : one;

    /// <summary>The material's texture as large as the pack has it.</summary>
    public static TerrainTile? FullTexture(TerrainMaterial material, Func<string, TerrainTile?> packTile)
    {
        if (material.Kind != "paint") return null;
        var source = material.Tile is { } id ? packTile(id) : null;
        var tile = source is null ? Painted(material) : material.Tile!.Contains('/') ? source : Seamless(source); // the grounds of a pack of their own are drawn without a seam
        // A recipe that evens the light would bend the edges of every variant differently: they all take the change of the first.
        if (source is not null && TerrainMaterials.Variants(material.Tile!).Select(packTile).OfType<TerrainTile>().Where(v => v.Size == source.Size).ToArray() is { Length: > 0 } others)
        {
            var first = material.Recipe == "even" ? Even(source) : source;
            return first with { Others = [.. others.Select(v => { if (ReferenceEquals(first, source)) return v; var made = (byte[])v.Rgba.Clone(); for (var i = 0; i < made.Length; i++) if ((i & 3) != 3) made[i] = Byte(made[i] + first.Rgba[i] - source.Rgba[i]); return new TerrainTile(v.Size, made); })] };
        }
        return material.Recipe switch
        {
            "snow" => Snow(tile), "even" => Even(tile),
            "mud" => Tone(tile, .55, .5, .45, 1.25),
            "field" => Tone(tile, .86, .8, .74, 1.1),
            "road" => Road(tile, packTile("terrain_v1_gravel") is { } gravel ? Resample(Seamless(gravel), tile.Size) : null),
            "swamp" => Swamp(tile, packTile("terrain_v1_water_shallow") is { } water ? Resample(Seamless(water), tile.Size) : null),
            _ => material.Water ? Even(tile) : tile
        };
    }

    /// <summary>The tile without broad light and dark bands: repeated over a lake they would rule it with stripes. The small pattern stays.</summary>
    private static TerrainTile Even(TerrainTile tile)
    {
        var n = tile.Size; var output = (byte[])tile.Rgba.Clone(); var reach = Math.Max(1, n / 12);
        for (var c = 0; c < 3; c++)
            foreach (var down in new[] { true, false })
            {
                var mean = new double[n]; double all = 0; for (var a = 0; a < n; a++) { for (var b = 0; b < n; b++) mean[a] += output[(down ? a * n + b : b * n + a) * 4 + c]; mean[a] /= n; all += mean[a] / n; }
                for (var a = 0; a < n; a++)
                {
                    double near = 0; for (var k = -reach; k <= reach; k++) near += mean[((a + k) % n + n) % n]; near /= 2 * reach + 1;
                    for (var b = 0; b < n; b++) { var i = (down ? a * n + b : b * n + a) * 4 + c; output[i] = Byte(output[i] + all - near); }
                }
            }
        return tile with { Rgba = output };
    }

    /// <summary>Area-averaged smaller copy of a square picture (a box filter); a picture already that small is returned as it is.</summary>
    public static TerrainTile Shrink(TerrainTile tile, int size)
    {
        if (size <= 0 || size >= tile.Size) return tile;
        // Each new pixel takes exactly the area it covers, border pixels by their share: even at 1.2 : 1 nothing doubles or jumps.
        var output = new byte[size * size * 4]; var step = (double)tile.Size / size;
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                double left = x * step, right = Math.Min(tile.Size, left + step), top = y * step, bottom = Math.Min(tile.Size, top + step), r = 0, g = 0, b = 0, area = 0;
                for (var sy = (int)top; sy < bottom; sy++)
                    for (var sx = (int)left; sx < right; sx++)
                    {
                        var part = (Math.Min(sx + 1, right) - Math.Max(sx, left)) * (Math.Min(sy + 1, bottom) - Math.Max(sy, top));
                        var i = (sy * tile.Size + sx) * 4; r += tile.Rgba[i] * part; g += tile.Rgba[i + 1] * part; b += tile.Rgba[i + 2] * part; area += part;
                    }
                var o = (y * size + x) * 4; output[o] = Byte(r / area); output[o + 1] = Byte(g / area); output[o + 2] = Byte(b / area); output[o + 3] = 255;
            }
        return new(size, output);
    }

    /// <summary>The same picture at half the size (for drawing the map from far away); colour is weighed by opacity, so edges do not darken.</summary>
    public static byte[] Half(byte[] rgba, int size)
    {
        var half = size / 2; var output = new byte[half * half * 4];
        for (var y = 0; y < half; y++)
            for (var x = 0; x < half; x++)
            {
                int r = 0, g = 0, b = 0, a = 0;
                for (var k = 0; k < 4; k++)
                {
                    var i = ((y * 2 + k / 2) * size + x * 2 + k % 2) * 4; var w = rgba[i + 3];
                    r += rgba[i] * w; g += rgba[i + 1] * w; b += rgba[i + 2] * w; a += w;
                }
                if (a == 0) continue;
                var o = (y * half + x) * 4; output[o] = (byte)(r / a); output[o + 1] = (byte)(g / a); output[o + 2] = (byte)(b / a); output[o + 3] = (byte)(a / 4);
            }
        return output;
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
    /// A tile whose edges meet: a strip at the far edge is cut off and faded into the near edge, first across, then down.
    /// Only that strip (an eighth) is mixed, the rest keeps its sharpness. The result is smaller by the strip.
    /// </summary>
    public static TerrainTile Seamless(TerrainTile tile)
    {
        int n = tile.Size, strip = n / 8, m = n - strip;
        var across = new double[n * m * 3];
        for (var y = 0; y < n; y++)
            for (var x = 0; x < m; x++)
            {
                var w = x < strip ? Smooth((x + .5) / strip) : 1;
                for (var c = 0; c < 3; c++) across[(y * m + x) * 3 + c] = tile.Rgba[(y * n + x) * 4 + c] * w + (w < 1 ? tile.Rgba[(y * n + m + x) * 4 + c] * (1 - w) : 0);
            }
        var output = new byte[m * m * 4];
        for (var y = 0; y < m; y++)
        {
            var w = y < strip ? Smooth((y + .5) / strip) : 1;
            for (var x = 0; x < m; x++)
            {
                for (var c = 0; c < 3; c++) output[(y * m + x) * 4 + c] = Byte(across[(y * m + x) * 3 + c] * w + (w < 1 ? across[((m + y) * m + x) * 3 + c] * (1 - w) : 0));
                output[(y * m + x) * 4 + 3] = 255;
            }
        }
        return new(m, output);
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
            var p = i / 4; var mix = gravel is null ? 0 : .35 + .3 * Periodic(p % n * 10.0 / n, p / n * 10.0 / n, 10, 5);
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
            var wave = .7 * Periodic(x * 3.0 / n, y * 3.0 / n, 3, 31) + .3 * Periodic(x * 8.0 / n, y * 8.0 / n, 8, 37);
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
    public static List<TerrainStroke> Touching(IReadOnlyList<TerrainStroke> strokes, double x0, double z0, double size, int pixels = ChunkPixels)
    {
        var found = new List<TerrainStroke>();
        foreach (var stroke in strokes)
        {
            // From this far the stroke is a fraction of a pixel: a path does not make the whole continent bake again.
            if (stroke.Points.Count == 0 || stroke.Radius < size / pixels * .3) continue;
            var box = Bounds.GetValue(stroke, Measure); var reach = stroke.Radius + CoastReach(stroke.Radius) + Jitter(stroke.Radius) + SoftAt(size / pixels);
            if (box.MaxX + reach < x0 || box.MinX - reach > x0 + size || box.MaxZ + reach < z0 || box.MinZ - reach > z0 + size) continue;
            found.Add(stroke);
        }
        return found;
    }

    // A stroke never changes, so its box is measured once: a continent has thousands of strokes, asked about for every square.
    private sealed record Box(double MinX, double MinZ, double MaxX, double MaxZ);
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TerrainStroke, Box> Bounds = [];
    private static Box Measure(TerrainStroke stroke) => new(stroke.Points.Min(p => p.X), stroke.Points.Min(p => p.Z), stroke.Points.Max(p => p.X), stroke.Points.Max(p => p.Z));
    /// <summary>Half the width of a stroke's soft edge: about a pixel, so the edge is neither jagged from afar nor foggy close up.</summary>
    private static double SoftAt(double metre) => Math.Max(.05, metre * .7);

    /// <summary>
    /// How far the edge of a big brush wanders at a point, metres: bays and capes, so land painted with large strokes does not
    /// show circles. Brushes up to 30 m keep their plain edge. The game asks the same, so water is where it is drawn.
    /// </summary>
    public static double Coast(double radius, double x, double z)
    {
        var reach = CoastReach(radius); if (reach <= 0) return 0;
        double wide = radius * .5, narrow = radius * .14;
        return reach * (1.4 * (WorldNoise(x / wide + 17, z / wide) - .5) + .6 * (WorldNoise(x / narrow, z / narrow + 31) - .5));
    }
    /// <summary>Whether a stroke may touch a rectangle.</summary>
    internal static bool Reaches(TerrainStroke stroke, double x0, double z0, double x1, double z1)
    {
        if (stroke.Points.Count == 0) return false;
        var box = Bounds.GetValue(stroke, Measure); var reach = stroke.Radius + CoastReach(stroke.Radius);
        return box.MaxX + reach >= x0 && box.MinX - reach <= x1 && box.MaxZ + reach >= z0 && box.MinZ - reach <= z1;
    }
    /// <summary>Whether a stroke covers a point: the rule the game uses, with the wandering edge of a big brush.</summary>
    internal static bool Under(TerrainStroke stroke, double x, double z)
    {
        if (!Reaches(stroke, x, z, x, z)) return false;
        var reach = stroke.Radius + Coast(stroke.Radius, x, z); reach *= reach; var points = stroke.Points;
        for (var p = 0; p < Math.Max(1, points.Count - 1); p++)
        {
            var from = points[p]; var to = p + 1 < points.Count ? points[p + 1] : from; double dx = to.X - from.X, dz = to.Z - from.Z, length = dx * dx + dz * dz, px = x - from.X, pz = z - from.Z;
            var t = length > 0 ? Math.Clamp((px * dx + pz * dz) / length, 0, 1) : 0; px -= dx * t; pz -= dz * t; if (px * px + pz * pz <= reach) return true;
        }
        return false;
    }
    /// <summary>The most <see cref="Coast"/> can move the edge of this brush.</summary>
    public static double CoastReach(double radius) => Math.Max(0, (radius - 30) * .25);
    private static double Jitter(double radius) => Math.Min(.55, radius * .3);

    /// <summary>
    /// The picture of one chunk: <paramref name="pixels"/> square, straight alpha, transparent where nothing is painted.
    /// Masks are not drawn (they are rules, the editor shows them on top); the eraser cuts down to the land map <paramref name="map"/>, or to <paramref name="ground"/>, the one ground of the whole map.
    /// </summary>
    public static byte[] Render(IReadOnlyList<TerrainStroke> strokes, double x0, double z0, double size, int pixels, Func<string, TerrainTile?> textureOf, TerrainMaterial? ground = null, byte[]? buffer = null, GroundLayer? map = null, Relief? relief = null)
    {
        var metre = size / pixels;
        var soft = SoftAt(metre);
        var bottom = ground is null ? null : textureOf(ground.Id); var drawn = map?.Paint(textureOf, soft);
        var layers = new List<Layer>();
        foreach (var stroke in Touching(strokes, x0, z0, size, pixels))
        {
            var material = TerrainMaterials.Find(stroke.Material);
            if (material is null || material.Kind == "mask" || material.Overlays) continue;
            var texture = material.Kind == "paint" ? textureOf(material.Id) : null;
            if (material.Kind == "paint" && texture is null) continue;
            var jitter = Jitter(stroke.Radius); var coast = CoastReach(stroke.Radius); var reach = stroke.Radius + coast + jitter + soft;
            var near = Segments(stroke).Where(s => s.Distance(x0 + size / 2, z0 + size / 2) <= reach + size * .7072).ToArray();
            if (near.Length > 0) layers.Add(new(material, texture, stroke.Radius, jitter, reach, stroke.Radius - coast - jitter * .95 - soft, near, new double[near.Length], Bounds.GetValue(stroke, Measure)));
        }
        // Light and shade of the slopes, when the land has height: the same sun as the trees and mountains.
        var light = relief is not null && !relief.FlatIn(x0 - 4 * metre - 4, z0 - 4 * metre - 4, x0 + size + 4 * metre + 4, z0 + size + 4 * metre + 4) ? relief.Light(x0, z0, size, pixels) : null;
        var dry = light is null ? null : relief!.Dry(x0, z0, size, pixels);
        var output = buffer is not null && buffer.Length == pixels * pixels * 4 ? buffer : new byte[pixels * pixels * 4];
        if (output == buffer) Array.Clear(output); // the caller reuses one picture for many squares
        // Small blocks: whole strokes are skipped where they do not reach or where a later one hides them, and only the parts of
        // a stroke near the block are measured. A map painted over many times costs about as much as one painted once.
        const int block = 8; var half = block * metre * .7072;
        var nearest = new double[layers.Count]; var close = new List<Segment>();
        var r = new double[block * block]; var g = new double[block * block]; var b = new double[block * block]; var a = new double[block * block]; var wet = new double[block * block]; // premultiplied while composing; wet: how much water lies there already
        for (var by = 0; by < pixels; by += block)
            for (var bx = 0; bx < pixels; bx += block)
            {
                double mx = x0 + (bx + block / 2.0) * metre, mz = z0 + (by + block / 2.0) * metre;
                var first = layers.Count;
                while (first > 0)
                {
                    var layer = layers[--first]; var least = double.MaxValue; var box = layer.Box;
                    if (mx + half + layer.Reach < box.MinX || mx - half - layer.Reach > box.MaxX || mz + half + layer.Reach < box.MinZ || mz - half - layer.Reach > box.MaxZ) { nearest[first] = least; continue; }
                    for (var i = 0; i < layer.Path.Length; i++) { var d = layer.Path[i].Distance(mx, mz); layer.FromBlock[i] = d; if (d < least) least = d; }
                    nearest[first] = least;
                    if (least + half <= layer.Inner) break; // hides everything painted before it
                }
                Array.Clear(r); Array.Clear(g); Array.Clear(b); Array.Clear(a); Array.Clear(wet);
                for (var l = first; l < layers.Count; l++)
                {
                    var layer = layers[l]; if (nearest[l] - half >= layer.Reach) continue;
                    var material = layer.Material; var erase = material.Kind == "erase";
                    // Deep inside nothing depends on the distance to the edge.
                    var deep = nearest[l] + half <= layer.Inner - (erase ? 0 : material.Water ? 3 : .35);
                    if (deep && erase) { Array.Clear(wet); Array.Clear(r); Array.Clear(g); Array.Clear(b); Array.Clear(a); continue; }
                    close.Clear();
                    if (!deep) for (var i = 0; i < layer.Path.Length; i++) if (layer.FromBlock[i] <= nearest[l] + half * 2) close.Add(layer.Path[i]);
                    for (var y = 0; y < block && by + y < pixels; y++)
                    {
                        var wz = z0 + (by + y + .5) * metre;
                        for (var x = 0; x < block && bx + x < pixels; x++)
                        {
                            var wx = x0 + (bx + x + .5) * metre; var i = y * block + x; double cover = 1, inside = 1000; // metres from the edge, inwards
                            if (!deep)
                            {
                                var d = double.MaxValue; foreach (var segment in close) d = Math.Min(d, segment.Distance(wx, wz));
                                if (d >= layer.Reach) continue;
                                // The edge wanders: two sizes of world noise, the same for every chunk, so pieces join.
                                inside = layer.Radius + Coast(layer.Radius, wx, wz) + layer.Jitter * (WorldNoise(wx / 1.6, wz / 1.6) * 1.4 - .7 + (WorldNoise(wx / .45 + 50, wz / .45) - .5) * .5) - d;
                                cover = Smooth((inside + soft) / (2 * soft)); if (cover <= 0) continue;
                            }
                            var rest = 1 - cover;
                            if (erase) { wet[i] *= rest; r[i] *= rest; g[i] *= rest; b[i] *= rest; a[i] *= rest; continue; }
                            var texture = layer.Texture!;
                            var (cr, cg, cb) = Sample(texture, wx / material.TileMeters * texture.Size - .5, wz / material.TileMeters * texture.Size - .5, true);
                            double fr = cr, fg = cg, fb = cb;
                            if (material.Water)
                            {
                                // Foam along the bank, then the water darkens as it deepens.
                                var foam = inside >= .45 ? 0 : Math.Clamp(1 - inside / .45, 0, 1) * (.55 + .45 * WorldNoise(wx / .6 + 9, wz / .6)) * .55 * (1 - wet[i]);
                                var depth = Math.Max(Math.Clamp(inside / 3, 0, 1), wet[i]) * .18; // water painted over water has no bank inside it
                                fr = (fr * (1 - depth)) * (1 - foam) + 240 * foam; fg = (fg * (1 - depth)) * (1 - foam) + 248 * foam; fb = (fb * (1 - depth * .5)) * (1 - foam) + 250 * foam;
                            }
                            else
                            {
                                var shade = 1 - Math.Clamp(1 - inside / .35, 0, 1) * .16; // a soft shadow under the rim of the ground
                                var tint = dry is null ? (1, 1, 1) : Grass(material, dry[(by + y) * pixels + bx + x]); fr *= shade * tint.R; fg *= shade * tint.G; fb *= shade * tint.B;
                            }
                            r[i] = fr * cover + r[i] * rest; g[i] = fg * cover + g[i] * rest; b[i] = fb * cover + b[i] * rest; a[i] = cover + a[i] * rest; wet[i] = (material.Water ? cover : 0) + wet[i] * rest;
                        }
                    }
                }
                for (var y = 0; y < block && by + y < pixels; y++)
                    for (var x = 0; x < block && bx + x < pixels; x++)
                    {
                        var i = y * block + x;
                        if (drawn is not null && a[i] < 1 && drawn.Color(x0 + (bx + x + .5) * metre, z0 + (by + y + .5) * metre, dry?[(by + y) * pixels + bx + x] ?? 0) is { } land)
                        {
                            var rest = 1 - a[i]; r[i] += land.R * rest; g[i] += land.G * rest; b[i] += land.B * rest; a[i] = 1;
                        }
                        if (bottom is not null && a[i] < 1)
                        {
                            var (gr, gg, gb) = Sample(bottom, (x0 + (bx + x + .5) * metre) / ground!.TileMeters * bottom.Size - .5, (z0 + (by + y + .5) * metre) / ground.TileMeters * bottom.Size - .5, true);
                            var rest = 1 - a[i]; double far = ground.Water ? .82 : 1; // open water, as deep as a wide river
                            var tint = Grass(ground, dry?[(by + y) * pixels + bx + x] ?? 0);
                            r[i] += gr * far * tint.R * rest; g[i] += gg * far * tint.G * rest; b[i] += gb * (ground.Water ? .91 : 1) * tint.B * rest; a[i] = 1;
                        }
                        if (a[i] <= 0) continue;
                        var o = ((by + y) * pixels + bx + x) * 4;
                        var lit = light is null ? 1 : light[(by + y) * pixels + bx + x];
                        output[o] = Byte(r[i] / a[i] * lit); output[o + 1] = Byte(g[i] / a[i] * lit); output[o + 2] = Byte(b[i] / a[i] * lit); output[o + 3] = Byte(a[i] * 255);
                    }
            }
        return output;
    }

    /// <summary>A stroke ready to paint. Inner: closer to the path than this it covers fully, whatever the noise of the edge.</summary>
    private sealed record Layer(TerrainMaterial Material, TerrainTile? Texture, double Radius, double Jitter, double Reach, double Inner, Segment[] Path, double[] FromBlock, Box Box);

    private readonly record struct Segment(double X, double Z, double Dx, double Dz, double Length)
    {
        public double Distance(double x, double z)
        {
            double px = x - X, pz = z - Z;
            var t = Length > 0 ? Math.Clamp((px * Dx + pz * Dz) / Length, 0, 1) : 0;
            px -= Dx * t; pz -= Dz * t; return Math.Sqrt(px * px + pz * pz);
        }
    }

    private static IEnumerable<Segment> Segments(TerrainStroke stroke)
    {
        for (var p = 0; p < Math.Max(1, stroke.Points.Count - 1); p++)
        {
            var from = stroke.Points[p]; var to = p + 1 < stroke.Points.Count ? stroke.Points[p + 1] : from;
            double dx = to.X - from.X, dz = to.Z - from.Z; yield return new(from.X, from.Z, dx, dz, dx * dx + dz * dz);
        }
    }

    /// <summary>A key that changes when anything drawn in the chunk changes: the strokes reaching it and the look of the materials. The same in every run of the program.</summary>
    public static string Key(IReadOnlyList<TerrainStroke> touching, string? look, string? ground = null) =>
        $"{touching.Count}:{MapSquareStore.NameOf(string.Join('|', touching.Select(MapSquareStore.NameOf).Prepend(ground).Prepend(look)))}";

    // ---------- Helpers ----------

    /// <summary>Grass on tops is drier and yellower, in hollows darker and greener; roads, sand, stone and fields keep their colour. Dry: -1 to 1.</summary>
    internal static (double R, double G, double B) Grass(TerrainMaterial material, double dry) => dry == 0 || material.Id is not ("grass" or "meadow" or "steppe") ? (1, 1, 1)
        : dry > 0 && material.Id == "steppe" ? (1 + .03 * dry, 1 + .03 * dry, 1 + .12 * dry) // yellow as it is: redder it would glow orange
        : dry > 0 ? (1 + .22 * dry, 1 + .08 * dry, 1 + .1 * dry) : (1 + .28 * dry, 1 + .08 * dry, 1 - .1 * dry);

    public static (byte, byte, byte) Sample(TerrainTile tile, double u, double v, bool wrap)
    {
        var n = tile.Size;
        int x0 = (int)Math.Floor(u), y0 = (int)Math.Floor(v);
        if (wrap && tile.Others is { } others)
        {
            // Which drawing lies on this square of the land: always the same one.
            int cx = (int)Math.Floor((double)x0 / n), cy = (int)Math.Floor((double)y0 / n); uint h; unchecked { h = (uint)(cx * 374761393 + cy * 668265263); h = (h ^ (h >> 13)) * 1274126177; h ^= h >> 16; }
            if (h % (uint)(others.Length + 1) is > 0 and var pick) tile = others[pick - 1];
        }
        double fx = u - x0, fy = v - y0;
        int Wrap(int i) => wrap ? ((i % n) + n) % n : Math.Clamp(i, 0, n - 1);
        int a = (Wrap(y0) * n + Wrap(x0)) * 4, b = (Wrap(y0) * n + Wrap(x0 + 1)) * 4, c = (Wrap(y0 + 1) * n + Wrap(x0)) * 4, d = (Wrap(y0 + 1) * n + Wrap(x0 + 1)) * 4;
        byte Channel(int k) => Byte((tile.Rgba[a + k] * (1 - fx) + tile.Rgba[b + k] * fx) * (1 - fy) + (tile.Rgba[c + k] * (1 - fx) + tile.Rgba[d + k] * fx) * fy);
        return (Channel(0), Channel(1), Channel(2));
    }
    internal static double Smooth(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }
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
    internal static double WorldNoise(double x, double y)
    {
        int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y); double fx = Smooth(x - ix), fy = Smooth(y - iy);
        return (Hash(ix, iy, 7) * (1 - fx) + Hash(ix + 1, iy, 7) * fx) * (1 - fy) + (Hash(ix, iy + 1, 7) * (1 - fx) + Hash(ix + 1, iy + 1, 7) * fx) * fy;
    }
}
