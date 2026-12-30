using System.Collections.Concurrent;
using System.Text.Json;

namespace TheEnd.Runtime.Library;

/// <summary>
/// One short piece of a ledge: the line of its upper edge, from A to B, on a contour of the land. Drop is the height of the wall
/// (2.5 or 5 metres), Strength how much of it stands at A and StrengthB at B (0..1: a wall grows out of the slope and sinks back into it, smoothly along its line), Down the
/// way the land falls (the side the wall faces), Biome which ledge art draws it.
/// </summary>
public readonly record struct Ledge(double AX, double AZ, double BX, double BZ, double Drop, double Strength, double StrengthB, double DownX, double DownZ, string Biome)
{
    public double At(double t) => Strength + (StrengthB - Strength) * t;
}

/// <summary>A picture of the ledge kit, as colours of points (RGBA), with the row of its edge line.</summary>
public sealed record LedgeSprite(int Width, int Height, byte[] Rgba, double PivotY);

/// <summary>The pictures of the ledge kit: strips of wall, edge and foot, in variants that join anywhere a quarter of the strip.</summary>
public sealed class LedgeArt(IEnumerable<(string Biome, string Part, string? Height, LedgeSprite Sprite)> sprites)
{
    private readonly Dictionary<string, LedgeSprite[]> parts = sprites.GroupBy(s => Key(s.Biome, s.Part, s.Height)).ToDictionary(g => g.Key, g => g.Select(s => s.Sprite).ToArray());
    public bool Empty => parts.Count == 0;
    /// <summary>The pictures of one part; a waterfall the kit has not drawn yet is painted by the engine.</summary>
    public LedgeSprite[]? Of(string biome, string part, string? height = null) => parts.GetValueOrDefault(Key(biome, part, height)) ?? (biome == Waterfall.Biome ? Waterfall.Of(part, height) : null);
    private static string Key(string biome, string part, string? height) => biome + "/" + part + "/" + height;
}

/// <summary>The ledge kit: which ground has which ledges, and where its pictures are.</summary>
public static class LedgeKit
{
    public const string Pack = "ledge-kit-v1";
    /// <summary>Points of the pictures in one metre of the world.</summary>
    public const double PixelsPerMetre = 48;
    public static readonly string Bundled = Path.Combine(AppContext.BaseDirectory, "asset-packs", Pack);
    /// <summary>The ledge of each ground. Water falls over it; roads and the ground under mountains have none: a road makes a way up.</summary>
    public static string? Biome(TerrainMaterial? ground) => ground?.Id switch
    {
        "grass" or "meadow" or "dirt" or "field" => "earth",
        "steppe" => "clay",
        "rock" or "gravel" or "ashstone" or "saltflat" or "basalt" => "stone",
        "sand" or "desert" or "bonesand" or "duskdesert" => "sandstone",
        "redstone" or "redclay" or "rocksand" => "redrock",
        "snow" => "snow",
        "mud" or "swamp" => "bank",
        "water" or "shallow" or "deepwater" => Waterfall.Biome,
        _ => null
    };
    /// <summary>The pictures the kit holds, with the row of each picture's edge line; the strips only (the rest waits for later).</summary>
    public static IEnumerable<(string File, string Biome, string Part, string? Height, double PivotY)> Entries(string root)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "manifest.json")));
        foreach (var a in json.RootElement.GetProperty("assets").EnumerateArray())
        {
            var part = a.GetProperty("part").GetString()!;
            if (part is not ("face" or "lip" or "foot")) continue;
            var height = part == "face" && a.TryGetProperty("height", out var h) ? h.GetString() : null;
            yield return (Path.Combine(root, a.GetProperty("file").GetString()!), a.GetProperty("biome").GetString()!, part, height, a.GetProperty("pivot")[1].GetDouble());
        }
    }
}

/// <summary>
/// The ledges of the land: one wall along the edge of what the author raised with the cliff brushes, never on their own. The wall
/// follows the shape of all strokes together, so hills, other strokes and water beside it neither tear it nor double it. Computed in
/// squares of <see cref="Region"/> metres when somebody looks there or walks there, always the same for the same land, so squares join.
/// </summary>
public sealed class LedgeField
{
    public const double Region = 64, Grid = 1;
    /// <summary>Less than this of a wall does not stop anybody: the slope is climbed there.</summary>
    public const double Stops = .35;
    private readonly Relief relief; private readonly Func<double, double, TerrainMaterial?> groundAt; private readonly double width, depth;
    private readonly ConcurrentDictionary<(int X, int Z), Ledge[]> regions = new();

    public LedgeField(Relief relief, Func<double, double, TerrainMaterial?> groundAt, double width, double depth)
    {
        this.relief = relief; this.groundAt = groundAt; this.width = width; this.depth = depth;
    }
    public bool Empty => relief.Flat;

    /// <summary>The ledges whose edge line passes through this box.</summary>
    public IEnumerable<Ledge> In(double x0, double z0, double x1, double z1)
    {
        if (Empty) yield break;
        for (var rz = (int)Math.Floor(Math.Max(0, z0) / Region); rz <= (int)Math.Floor(Math.Min(depth, z1) / Region); rz++)
            for (var rx = (int)Math.Floor(Math.Max(0, x0) / Region); rx <= (int)Math.Floor(Math.Min(width, x1) / Region); rx++)
                foreach (var l in regions.GetOrAdd((rx, rz), Find))
                    if (Math.Max(l.AX, l.BX) >= x0 && Math.Min(l.AX, l.BX) <= x1 && Math.Max(l.AZ, l.BZ) >= z0 && Math.Min(l.AZ, l.BZ) <= z1) yield return l;
    }

    /// <summary>Whether a wall stands within <paramref name="reach"/> metres of a point: nobody walks through a ledge.</summary>
    public bool Blocks(double x, double z, double reach)
    {
        foreach (var l in In(x - reach, z - reach, x + reach, z + reach))
        {
            if (Math.Max(l.Strength, l.StrengthB) < Stops) continue;
            double dx = l.BX - l.AX, dz = l.BZ - l.AZ, length = dx * dx + dz * dz;
            var t = length > 0 ? Math.Clamp(((x - l.AX) * dx + (z - l.AZ) * dz) / length, 0, 1) : 0;
            if (l.At(t) < Stops) continue;
            double px = l.AX + dx * t - x, pz = l.AZ + dz * t - z;
            if (px * px + pz * pz < reach * reach) return true;
        }
        return false;
    }

    private Ledge[] Find((int X, int Z) region)
    {
        if (regions.Count > 8192) regions.Clear(); // a long journey: the squares far behind are found again if needed
        double x0 = region.X * Region, z0 = region.Z * Region;
        // Ledges stand only where the author drew them with the cliff brush; the land of the map alone is shown by light.
        if (!relief.CliffIn(x0 - 8, z0 - 8, x0 + Region + 8, z0 + Region + 8)) return [];
        var n = (int)(Region / Grid); var found = new List<Ledge>(); var near = new double[n + 1, n + 1]; var high = new double[n + 1, n + 1];
        for (var j = 0; j <= n; j++) for (var i = 0; i <= n; i++) { near[i, j] = relief.InCliff(x0 + i * Grid, z0 + j * Grid, false); high[i, j] = relief.InCliff(x0 + i * Grid, z0 + j * Grid, true); }
        Span<(double X, double Z)> cross = stackalloc (double, double)[4];
        Along(high, true, cross); Along(near, false, cross);
        return [.. found];

        // The contour of one shape, cell by cell (marching squares), half a metre inside its rim, where the land climbs most.
        void Along(double[,] g, bool tall, Span<(double X, double Z)> cross)
        {
            const double level = .5;
            for (var j = 0; j < n; j++)
                for (var i = 0; i < n; i++)
                {
                    var above = (g[i, j] >= level ? 1 : 0) + (g[i + 1, j] >= level ? 1 : 0) + (g[i, j + 1] >= level ? 1 : 0) + (g[i + 1, j + 1] >= level ? 1 : 0); if (above is 0 or 4) continue;
                    double ax = x0 + i * Grid, az = z0 + j * Grid, cx = ax + Grid / 2, cz = az + Grid / 2;
                    double gx = g[i + 1, j] - g[i, j] + g[i + 1, j + 1] - g[i, j + 1], gz = g[i, j + 1] - g[i, j] + g[i + 1, j + 1] - g[i + 1, j], slope = Math.Sqrt(gx * gx + gz * gz); if (slope < 1e-6) continue;
                    double downX = -gx / slope, downZ = -gz / slope;
                    // Under a high cliff the edge of a low one is buried; a high one standing on a low one falls only onto it.
                    if (!tall && relief.InCliff(cx, cz, true) >= level) continue;
                    var drop = tall && relief.InCliff(cx + downX * 1.5, cz + downZ * 1.5, false) < level ? Relief.HighCliff : Relief.Cliff;
                    // The ground of this very cell: a road two metres wide still opens the wall.
                    if (LedgeKit.Biome(groundAt(cx, cz)) is not { } biome) continue;
                    // A fall needs water below it too: at the very shore the wall is already land.
                    if (biome == Waterfall.Biome && LedgeKit.Biome(groundAt(cx + downX * 1.5, cz + downZ * 1.5)) is { } under && under != biome) biome = under;
                    if (biome == "bank") drop = Relief.Cliff; // banks are never high
                    var count = 0;
                    Edge(g[i, j], g[i + 1, j], ax, az, ax + Grid, az, level, cross, ref count);
                    Edge(g[i + 1, j], g[i + 1, j + 1], ax + Grid, az, ax + Grid, az + Grid, level, cross, ref count);
                    Edge(g[i, j + 1], g[i + 1, j + 1], ax, az + Grid, ax + Grid, az + Grid, level, cross, ref count);
                    Edge(g[i, j], g[i, j + 1], ax, az, ax, az + Grid, level, cross, ref count);
                    for (var p = 0; p + 1 < count; p += 2) found.Add(new(cross[p].X, cross[p].Z, cross[p + 1].X, cross[p + 1].Z, drop, 1, 1, downX, downZ, biome));
                }
        }
    }
    /// <summary>Whether the picture of a wall hangs over this point: the moving water of the game must not run over it.</summary>
    public bool Hangs(double x, double z)
    {
        foreach (var l in In(x - 1, z - LedgeRaster.Below, x + 1, z + .6))
            if (l.DownZ > .12 && x >= Math.Min(l.AX, l.BX) - .4 && x <= Math.Max(l.AX, l.BX) + .4 && z <= Math.Max(l.AZ, l.BZ) + l.Drop + .9) return true;
        return false;
    }
    private static void Edge(double a, double b, double ax, double az, double bx, double bz, double level, Span<(double X, double Z)> cross, ref int count)
    {
        if ((a < level) == (b < level) || count >= cross.Length) return;
        var t = (level - a) / (b - a); cross[count++] = (ax + (bx - ax) * t, az + (bz - az) * t);
    }
    internal static double Smooth(double from, double to, double v)
    {
        var t = Math.Clamp((v - from) / (to - from), 0, 1); return t * t * (3 - 2 * t);
    }
}

/// <summary>
/// Draws the ledges into a square of ground, as the other things that lie on it: the wall hangs below its edge line on the screen
/// as the land falls toward the viewer, its foot of fallen stones under it, the edge of grass or snow over it. Walls that face
/// away show their edge only. Strips are taken by the place in the world, so a wall joins across squares and zoom levels.
/// </summary>
public static class LedgeRaster
{
    /// <summary>Closer than this many points a metre ledges are drawn; farther the light on the slopes shows the land.</summary>
    public const double FromDetail = 2;
    /// <summary>How far below its edge line a wall can reach, metres: the highest wall with its foot.</summary>
    public const double Below = 7.5;
    private const double LightX = -.7071, LightZ = -.7071;

    public static void Draw(byte[] rgba, double x0, double z0, double size, int pixels, LedgeField field, LedgeArt art)
    {
        var metre = size / pixels; if (1 / metre < FromDetail || field.Empty || art.Empty) return;
        var ledges = field.In(x0 - 1, z0 - Below, x0 + size + 1, z0 + size + 2).ToList(); if (ledges.Count == 0) return;
        // Farther walls first: a nearer one, lower on the screen, covers them.
        ledges.Sort((a, b) => Math.Min(a.AZ, a.BZ).CompareTo(Math.Min(b.AZ, b.BZ)));
        foreach (var l in ledges) One(rgba, x0, z0, metre, pixels, l, art);
    }

    private static void One(byte[] rgba, double x0, double z0, double metre, int pixels, Ledge l, LedgeArt art)
    {
        var faces = art.Of(l.Biome, "face", l.Drop >= 5 ? "high" : l.Drop >= 2.5 ? "mid" : "low") ?? art.Of(l.Biome, "face", "mid");
        var lips = art.Of(l.Biome, "lip"); var feet = art.Of(l.Biome, "foot");
        // The wall shows as the land falls toward the viewer; a wall facing away hides behind its edge, one seen from the side is a thin line.
        var facing = LedgeField.Smooth(.12, .42, l.DownZ);
        var shade = Math.Clamp(.9 + .22 * (l.DownX * LightX + l.DownZ * LightZ), .7, 1.08);
        double dx = l.BX - l.AX, dz = l.BZ - l.AZ; var steps = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(dx * dx + dz * dz) / (metre * .7)));
        int lastX = int.MinValue; var lastZ = double.NaN;
        for (var pass = 0; pass < 2; pass++, lastX = int.MinValue)
            for (var s = 0; s <= steps; s++)
            {
                double x = l.AX + dx * s / steps, z = l.AZ + dz * s / steps; var column = (int)Math.Floor((x - x0) / metre);
                var strength = l.At((double)s / steps); var seen = facing * Math.Min(1, strength * 1.4);
                if (column < 0 || column >= pixels) continue;
                if (column == lastX && Math.Abs(z - lastZ) < metre * .5) continue;
                (lastX, lastZ) = (column, z);
                var u = x * LedgeKit.PixelsPerMetre; var quarter = (long)Math.Floor(u / 256);
                if (pass == 0 && seen > .02 && faces is { Length: > 0 })
                {
                    var face = Pick(faces, quarter, l.Drop);
                    var depth = (face.Height - face.PivotY) / LedgeKit.PixelsPerMetre * Math.Min(1, strength * 1.2);
                    Column(rgba, z0, metre, pixels, column, face, Strip(face, u, quarter), z - face.PivotY / LedgeKit.PixelsPerMetre, z, z + depth, seen, shade);
                    if (feet is { Length: > 0 })
                    {
                        var foot = Pick(feet, quarter, 7); var top = z + depth - foot.PivotY / LedgeKit.PixelsPerMetre;
                        Column(rgba, z0, metre, pixels, column, foot, Strip(foot, u, quarter), top, top, top + foot.Height / LedgeKit.PixelsPerMetre, seen, shade); // its stones fall over the bottom of the wall
                    }
                }
                if (pass == 1 && lips is { Length: > 0 })
                {
                    var lip = Pick(lips, quarter, 3); var top = z - lip.PivotY / LedgeKit.PixelsPerMetre;
                    // Facing away, the grass leans over the far side: the strip turns over.
                    var flip = l.DownZ < 0;
                    Column(rgba, z0, metre, pixels, column, lip, Strip(lip, u, quarter), flip ? z - (lip.Height - lip.PivotY) / LedgeKit.PixelsPerMetre : top, flip ? z - (lip.Height - lip.PivotY) / LedgeKit.PixelsPerMetre : top,
                        (flip ? z + lip.PivotY / LedgeKit.PixelsPerMetre : top + lip.Height / LedgeKit.PixelsPerMetre), Math.Min(1, strength * 1.6), 1, flip);
                }
            }
    }
    /// <summary>One variant for each quarter of the strip: their sides join, so a long wall never repeats itself plainly.</summary>
    private static LedgeSprite Pick(LedgeSprite[] variants, long quarter, double salt)
    {
        var hash = (ulong)(quarter * 73856093L) ^ (ulong)(salt * 19349663); hash ^= hash >> 13; hash *= 0x5bd1e995; hash ^= hash >> 15;
        return variants[(int)(hash % (ulong)variants.Length)];
    }
    /// <summary>The column of the strip at this place of the world.</summary>
    private static int Strip(LedgeSprite sprite, double u, long quarter)
    {
        var quarters = Math.Max(1, sprite.Width / 256);
        var inQuarter = Math.Clamp((int)(u - quarter * 256), 0, 255);
        return Math.Min(sprite.Width - 1, (int)(((quarter % quarters) + quarters) % quarters) * 256 + inQuarter);
    }
    /// <summary>Lays one column of a picture whose top row stands at <paramref name="top"/>, drawn from <paramref name="from"/> to <paramref name="to"/>.</summary>
    private static void Column(byte[] rgba, double z0, double metre, int pixels, int column, LedgeSprite sprite, int u, double top, double from, double to, double opacity, double shade, bool flip = false)
    {
        var first = Math.Max(0, (int)Math.Floor((from - z0) / metre)); var last = Math.Min(pixels - 1, (int)Math.Ceiling((to - z0) / metre));
        for (var row = first; row <= last; row++)
        {
            var zz = z0 + (row + .5) * metre; if (zz < from || zz > to) continue;
            var v = (int)((zz - top) * LedgeKit.PixelsPerMetre); if (v < 0 || v >= sprite.Height) continue;
            if (flip) v = sprite.Height - 1 - v;
            var at = (v * sprite.Width + u) * 4; var a = sprite.Rgba[at + 3] / 255.0 * opacity; if (a <= .004) continue;
            var o = (row * pixels + column) * 4;
            rgba[o] = (byte)Math.Clamp(rgba[o] + (sprite.Rgba[at] * shade - rgba[o]) * a, 0, 255);
            rgba[o + 1] = (byte)Math.Clamp(rgba[o + 1] + (sprite.Rgba[at + 1] * shade - rgba[o + 1]) * a, 0, 255);
            rgba[o + 2] = (byte)Math.Clamp(rgba[o + 2] + (sprite.Rgba[at + 2] * shade - rgba[o + 2]) * a, 0, 255);
            rgba[o + 3] = (byte)Math.Max(rgba[o + 3], (int)(a * 255));
        }
    }
}
