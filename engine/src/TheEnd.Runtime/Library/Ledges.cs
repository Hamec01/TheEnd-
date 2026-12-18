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
    public LedgeSprite[]? Of(string biome, string part, string? height = null) => parts.GetValueOrDefault(Key(biome, part, height));
    private static string Key(string biome, string part, string? height) => biome + "/" + part + "/" + height;
}

/// <summary>The ledge kit: which ground has which ledges, and where its pictures are.</summary>
public static class LedgeKit
{
    public const string Pack = "ledge-kit-v1";
    /// <summary>Points of the pictures in one metre of the world.</summary>
    public const double PixelsPerMetre = 48;
    public static readonly string Bundled = Path.Combine(AppContext.BaseDirectory, "asset-packs", Pack);
    /// <summary>The ledge of each ground. Water, roads and the ground under mountains have none: a road makes a way up.</summary>
    public static string? Biome(TerrainMaterial? ground) => ground?.Id switch
    {
        "grass" or "meadow" or "dirt" => "earth",
        "steppe" => "clay",
        "rock" or "gravel" => "stone",
        "sand" or "desert" => "sandstone",
        "snow" => "snow",
        "mud" or "swamp" => "bank",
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
/// The ledges of the land, found where it climbs steeply. A step (the cliff brush, a sudden break in the slope) gets a wall on every
/// contour each <see cref="Step"/> metres up, a high one where it climbs five metres. A long even steep slope gets a band of rock
/// only each <see cref="Band"/> metres up, in pieces and wandering, the slope between climbed slowly. Computed in squares of
/// <see cref="Region"/> metres when somebody looks there or walks there, always the same for the same land, so squares join.
/// </summary>
public sealed class LedgeField
{
    public const double Step = 2.5, Region = 64, Grid = 1;
    /// <summary>Slopes, metres up a metre across: a middle ledge starts and stands whole; a high one starts and stands whole.</summary>
    public const double MidFrom = .45, MidFull = .65, HighFrom = 1.0, HighFull = 1.25;
    /// <summary>Less than this of a wall does not stop anybody: the slope is climbed there.</summary>
    public const double Stops = .35;
    /// <summary>On a long even slope: a band of rock each this many metres up, from this slope, whole from this one.</summary>
    public const double Band = 25, BandFrom = 1.0, BandFull = 1.3;
    /// <summary>How far the bands of rock wander up and down, metres.</summary>
    private const double Wiggle = 1.2;
    /// <summary>How far down the slope water still makes it a shore: a steep bank falling to the sea gets no ledges.</summary>
    private const int ShoreReach = 52;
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
        // A quick look over the square first: most land climbs gently and has no ledges at all.
        const int Coarse = 8; var steep = false;
        var rough = new double[Coarse + 1, Coarse + 1];
        for (var j = 0; j <= Coarse; j++) for (var i = 0; i <= Coarse; i++) rough[i, j] = relief.At(x0 + i * Region / Coarse, z0 + j * Region / Coarse);
        for (var j = 0; j < Coarse && !steep; j++)
            for (var i = 0; i < Coarse && !steep; i++)
            {
                double a = rough[i, j], b = rough[i + 1, j], c = rough[i, j + 1], d = rough[i + 1, j + 1];
                // A sharp step inside a square of 8 m shows as a difference: one ledge height there is reason to look closer.
                if (Math.Max(Math.Max(a, b), Math.Max(c, d)) - Math.Min(Math.Min(a, b), Math.Min(c, d)) > Math.Min(Step * .8, MidFrom * .8 * Region / Coarse)) steep = true;
            }
        if (!steep) return [];
        var n = (int)(Region / Grid);
        var h = new double[n + 1, n + 1];
        for (var j = 0; j <= n; j++) for (var i = 0; i <= n; i++) h[i, j] = relief.At(x0 + i * Grid, z0 + j * Grid);
        var biomes = new Dictionary<(int, int), string?>();
        var found = new List<Ledge>();
        // The same land a little shaken: on a long even slope the bands of rock wander instead of running as ruled lines.
        var w = new double[n + 1, n + 1];
        for (var j = 0; j <= n; j++) for (var i = 0; i <= n; i++) w[i, j] = h[i, j] + Wiggle * (TerrainRaster.WorldNoise((x0 + i * Grid) / 7, (z0 + j * Grid) / 7) * 2 - 1);
        for (var j = 0; j < n; j++)
            for (var i = 0; i < n; i++)
            {
                double h00 = h[i, j], h10 = h[i + 1, j], h01 = h[i, j + 1], h11 = h[i + 1, j + 1];
                double gx = (h10 - h00 + h11 - h01) / (2 * Grid), gz = (h01 - h00 + h11 - h10) / (2 * Grid), slope = Math.Sqrt(gx * gx + gz * gz);
                if (slope < MidFrom) continue;
                double cx = x0 + (i + .5) * Grid, cz = z0 + (j + .5) * Grid, ux = gx / slope, uz = gz / slope;
                // A step or an even slope? The land five to seven metres up and down: a step has gentle land on both sides.
                var rise = relief.At(cx + ux * 3, cz + uz * 3) - relief.At(cx - ux * 3, cz - uz * 3);
                var around = Math.Max(relief.At(cx + ux * 7, cz + uz * 7) - relief.At(cx + ux * 5, cz + uz * 5), relief.At(cx - ux * 5, cz - uz * 5) - relief.At(cx - ux * 7, cz - uz * 7)) / 2;
                // How much of a step it is: the ends of a short break fade into the land instead of standing cut off.
                var stepness = Smooth(.3, .6, slope - 3 * around);
                if (stepness > 0 && rise >= 2)
                {
                    // Every contour of a step has its wall: a middle one, or one high one where it climbs five metres. A taller break
                    // keeps only the walls of its middle five metres: walls stacked one on another look like barrels, not a cliff.
                    var middle = (relief.At(cx + ux * 3, cz + uz * 3) + relief.At(cx - ux * 3, cz - uz * 3)) / 2;
                    double mid = Smooth(MidFrom, MidFull, slope), high = Smooth(HighFrom, HighFull, slope), tall = Smooth(3.5, 4.5, rise), real = Smooth(.8, 2, rise);
                    for (var k = (long)Math.Ceiling(Math.Min(Math.Min(h00, h10), Math.Min(h01, h11)) / Step - .5); (k + .5) * Step <= Math.Max(Math.Max(h00, h10), Math.Max(h01, h11)); k++)
                    {
                        var (drop, strength) = k % 2 == 0 && tall >= .5 ? (5.0, Math.Max(mid, high) * tall) : (2.5, mid * real * (1 - tall));
                        if (rise > 6 && Math.Abs((k + .5) * Step - middle) > Step) continue;
                        Add(h, i, j, (k + .5) * Step, drop, strength * stepness, cx, cz, gx, gz, slope);
                    }
                }
                else if (slope >= BandFrom)
                {
                    // A long very steep slope: a band of rock every twenty-five metres up, in pieces, the slope between them climbed slowly.
                    double w00 = w[i, j], w10 = w[i + 1, j], w01 = w[i, j + 1], w11 = w[i + 1, j + 1];
                    if (Pieces(cx, cz) <= 0 && Pieces(cx - Grid, cz - Grid) <= 0 && Pieces(cx + Grid, cz + Grid) <= 0) continue;
                    var strength = Smooth(BandFrom, BandFull, slope); const double drop = 2.5; // a band is a middle wall: the slope itself is the climb
                    for (var k = (long)Math.Ceiling(Math.Min(Math.Min(w00, w10), Math.Min(w01, w11)) / Band - .5); (k + .5) * Band <= Math.Max(Math.Max(w00, w10), Math.Max(w01, w11)); k++)
                        Add(w, i, j, (k + .5) * Band, drop, strength, cx, cz, gx, gz, slope, true);
                }
            }
        return [.. found];

        void Add(double[,] g, int i, int j, double level, double drop, double strength, double cx, double cz, double gx, double gz, double slope, bool inPieces = false)
        {
            if (strength < .05) return;
            // The ground of this very cell: a road two metres wide still opens the wall.
            if (!biomes.TryGetValue((i, j), out var biome))
            {
                biome = LedgeKit.Biome(groundAt(cx, cz));
                // A wall standing in water, or on the bank falling to it, is the shore: the water's edge draws that, not a ledge.
                for (var d = 4; biome is not null && d <= ShoreReach; d += 12)
                    if (groundAt(cx - gx / slope * d, cz - gz / slope * d) is { Water: true }) biome = null;
                biomes[(i, j)] = biome;
            }
            if (biome is null) return;
            if (biome == "bank" && drop > 2.5) drop = 2.5; // banks are never high
            // Marching squares: where the contour crosses the sides of the cell.
            Span<(double X, double Z)> cross = stackalloc (double, double)[4];
            var count = 0; double ax = x0 + i * Grid, az = z0 + j * Grid;
            Edge(g[i, j], g[i + 1, j], ax, az, ax + Grid, az, level, cross, ref count);
            Edge(g[i + 1, j], g[i + 1, j + 1], ax + Grid, az, ax + Grid, az + Grid, level, cross, ref count);
            Edge(g[i, j + 1], g[i + 1, j + 1], ax, az + Grid, ax + Grid, az + Grid, level, cross, ref count);
            Edge(g[i, j], g[i, j + 1], ax, az, ax, az + Grid, level, cross, ref count);
            for (var p = 0; p + 1 < count; p += 2)
            {
                // In pieces: how much stands is read at each end, so a band grows and sinks smoothly, the same in the next cell.
                double sa = inPieces ? strength * Pieces(cross[p].X, cross[p].Z) : strength, sb = inPieces ? strength * Pieces(cross[p + 1].X, cross[p + 1].Z) : strength;
                if (Math.Max(sa, sb) >= .05) found.Add(new(cross[p].X, cross[p].Z, cross[p + 1].X, cross[p + 1].Z, drop, sa, sb, -gx / slope, -gz / slope, biome));
            }
        }
    }
    /// <summary>Where a band of rock stands and where the slope is open: long pieces and gaps, the same everywhere for the same place.</summary>
    private static double Pieces(double x, double z) => Smooth(.56, .68, TerrainRaster.WorldNoise(x / 23 + 31, z / 23 - 17));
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
