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
    /// <summary>Stairs or a ramp lead up here: the wall is drawn behind them and stops nobody.</summary>
    public bool Open { get; init; }
    /// <summary>The way the land falls at each end, the same for the pieces that meet there: a wall bends without a tear.</summary>
    public (double X, double Z) FacesA { get; init; }
    public (double X, double Z) FacesB { get; init; }
    /// <summary>It carries high land, even when it falls only onto a low cliff.</summary>
    public bool Tall { get; init; }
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
        "rock" or "gravel" or "ashstone" or "saltflat" or "basalt" or "ash" or "lava" => "stone",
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
            if (part is not ("face" or "lip" or "foot" or "boulder")) continue;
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
    private readonly ConcurrentDictionary<(int X, int Z), Part> regions = new();
    /// <summary>The walls of one square and the shapes of the low and the high land they stand round.</summary>
    private sealed record Part(Ledge[] Walls, double[,]? Low, double[,]? High);
    private static readonly Part Nothing = new([], null, null);
    /// <summary>So far from a road (or any ground without walls) a wall sinks into the land, metres: it never ends with a cut.</summary>
    public const double Sinks = 6;

    public LedgeField(Relief relief, Func<double, double, TerrainMaterial?> groundAt, double width, double depth)
    {
        this.relief = relief; this.groundAt = groundAt; this.width = width; this.depth = depth;
    }
    public bool Empty => relief.Flat;
    /// <summary>The side of a way up: it stops a walker as a wall does and has no picture of its own.</summary>
    internal const string Rail = "rail";
    public IReadOnlyList<Climb> Climbs => relief.Ways;
    internal TerrainMaterial? GroundAt(double x, double z) => groundAt(x, z);

    /// <summary>The ledges whose edge line passes through this box.</summary>
    public IEnumerable<Ledge> In(double x0, double z0, double x1, double z1)
    {
        if (Empty) yield break;
        for (var rz = (int)Math.Floor(Math.Max(0, z0) / Region); rz <= (int)Math.Floor(Math.Min(depth, z1) / Region); rz++)
            for (var rx = (int)Math.Floor(Math.Max(0, x0) / Region); rx <= (int)Math.Floor(Math.Min(width, x1) / Region); rx++)
                foreach (var l in regions.GetOrAdd((rx, rz), Find).Walls)
                    if (Math.Max(l.AX, l.BX) >= x0 && Math.Min(l.AX, l.BX) <= x1 && Math.Max(l.AZ, l.BZ) >= z0 && Math.Min(l.AZ, l.BZ) <= z1) yield return l;
    }

    /// <summary>Whether a wall stands within <paramref name="reach"/> metres of a point: nobody walks through a ledge.</summary>
    public bool Blocks(double x, double z, double reach)
    {
        foreach (var l in In(x - reach, z - reach, x + reach, z + reach))
        {
            if (l.Open || Math.Max(l.Strength, l.StrengthB) < Stops) continue;
            double dx = l.BX - l.AX, dz = l.BZ - l.AZ, length = dx * dx + dz * dz;
            var t = length > 0 ? Math.Clamp(((x - l.AX) * dx + (z - l.AZ) * dz) / length, 0, 1) : 0;
            if (l.At(t) < Stops) continue;
            double px = l.AX + dx * t - x, pz = l.AZ + dz * t - z;
            if (px * px + pz * pz < reach * reach) return true;
        }
        return false;
    }

    /// <summary>Whether the land here stands as high as the top of such a wall: it hides whatever wall hangs behind it.</summary>
    internal bool Raised(double x, double z, bool tall)
    {
        var part = regions.GetOrAdd(((int)Math.Floor(x / Region), (int)Math.Floor(z / Region)), Find); return part.High is not null && (In(part.High) || !tall && In(part.Low!));
        bool In(double[,] g)
        {
            var n = (int)(Region / Grid); double u = (x / Region - Math.Floor(x / Region)) * n, v = (z / Region - Math.Floor(z / Region)) * n; int i = Math.Min(n - 1, (int)u), j = Math.Min(n - 1, (int)v); u -= i; v -= j;
            return (g[i, j] * (1 - u) + g[i + 1, j] * u) * (1 - v) + (g[i, j + 1] * (1 - u) + g[i + 1, j + 1] * u) * v >= .56;
        }
    }

    private Part Find((int X, int Z) region)
    {
        if (regions.Count > 8192) regions.Clear(); // a long journey: the squares far behind are found again if needed
        double x0 = region.X * Region, z0 = region.Z * Region;
        // Ledges stand only where the author drew them with the cliff brush; the land of the map alone is shown by light.
        if (!relief.CliffIn(x0 - 20, z0 - 8, x0 + Region + 20, z0 + Region + 8)) return Nothing;
        var ways = relief.Ways.Where(w => w.Touches(x0, z0, x0 + Region, z0 + Region)).ToArray(); var n = (int)(Region / Grid); var found = new List<Ledge>(); var near = new double[n + 1, n + 1]; var high = new double[n + 1, n + 1];
        var nearDown = Shape(false, near); var highDown = Shape(true, high);
        // The ground without walls near this square, asked once for every other metre: 1 has walls, 2 has none.
        const int about = (int)Sinks + 2; var bare = new byte[n + 1 + about * 2, n + 1 + about * 2];
        Span<(double X, double Z)> cross = stackalloc (double, double)[4];
        Along(high, highDown, true, cross); Along(near, nearDown, false, cross);
        // The sides of the stairs and ramps, in short pieces, each kept by every square it touches.
        foreach (var way in ways) foreach (var (ax, az, bx, bz) in way.Rails)
        {
            var parts = Math.Max(1, (int)Math.Ceiling(Math.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az)))); double sx = (bx - ax) / parts, sz = (bz - az) / parts;
            for (var i = 0; i < parts; i++) { double cx = ax + sx * i, cz = az + sz * i, dx = cx + sx, dz = cz + sz; if (Math.Max(cx, dx) >= x0 && Math.Min(cx, dx) <= x0 + Region && Math.Max(cz, dz) >= z0 && Math.Min(cz, dz) <= z0 + Region) found.Add(new(cx, cz, dx, dz, 0, 1, 1, 0, 0, Rail)); }
        }
        return new([.. found], near, high);

        // The shape with its sharpest corners rounded, and the way it falls at every point of the grid. Taken a little wider than the square, so neighbours agree.
        (double X, double Z)[,] Shape(bool tall, double[,] into)
        {
            const int more = 3; var m = n + 1 + more * 2; var g = new double[m, m]; var any = false;
            for (var j = 0; j < m; j++) for (var i = 0; i < m; i++) { g[i, j] = Math.Min(3, relief.InCliff(x0 + (i - more) * Grid, z0 + (j - more) * Grid, tall)); any |= g[i, j] > 0; }
            var down = new (double, double)[n + 1, n + 1];
            if (any) for (var pass = 0; pass < 2; pass++)
            {
                var h = new double[m, m];
                for (var j = 0; j < m; j++) for (var i = 0; i < m; i++) { int l = Math.Max(0, i - 1), r = Math.Min(m - 1, i + 1), u = Math.Max(0, j - 1), d = Math.Min(m - 1, j + 1); h[i, j] = (g[i, j] * 4 + (g[l, j] + g[r, j] + g[i, u] + g[i, d]) * 2 + g[l, u] + g[r, u] + g[l, d] + g[r, d]) / 16; }
                g = h;
            }
            for (var j = 0; j <= n; j++) for (var i = 0; i <= n; i++) { int a = i + more, b = j + more; into[i, j] = g[a, b]; if (any) down[i, j] = (g[a - 1, b] - g[a + 1, b], g[a, b - 1] - g[a, b + 1]); }
            return down;
        }
        // How much of the wall stands at a point: less and less toward a road.
        double Stands(double x, double z)
        {
            var best = Sinks * Sinks; int cx = (int)Math.Round(x / 2) * 2, cz = (int)Math.Round(z / 2) * 2, reach = (int)Sinks;
            for (var j = -reach; j <= reach; j += 2) for (var i = -reach; i <= reach; i += 2)
            {
                double dx = cx + i - x, dz = cz + j - z, far = dx * dx + dz * dz; if (far >= best) continue;
                ref var known = ref bare[cx + i - (int)x0 + about, cz + j - (int)z0 + about]; if (known == 0) known = (byte)(groundAt(cx + i, cz + j) is { } g && LedgeKit.Biome(g) is null ? 2 : 1);
                if (known == 2) best = far;
            }
            return Smooth(.5, Sinks, Math.Sqrt(best));
        }
        // The contour of one shape, cell by cell (marching squares), half a metre inside its rim, where the land climbs most.
        void Along(double[,] g, (double X, double Z)[,] falls, bool tall, Span<(double X, double Z)> cross)
        {
            const double level = .5;
            (double, double) Faces(double x, double z)
            {
                double u = Math.Clamp((x - x0) / Grid, 0, n), v = Math.Clamp((z - z0) / Grid, 0, n); int i = Math.Min(n - 1, (int)u), j = Math.Min(n - 1, (int)v); u -= i; v -= j;
                double fx = (falls[i, j].X * (1 - u) + falls[i + 1, j].X * u) * (1 - v) + (falls[i, j + 1].X * (1 - u) + falls[i + 1, j + 1].X * u) * v, fz = (falls[i, j].Z * (1 - u) + falls[i + 1, j].Z * u) * (1 - v) + (falls[i, j + 1].Z * (1 - u) + falls[i + 1, j + 1].Z * u) * v;
                var l = Math.Sqrt(fx * fx + fz * fz); return l < 1e-9 ? (0, 1) : (fx / l, fz / l);
            }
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
                    if (relief.InPass(cx, cz)) continue; // a passage climbs here instead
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
                    for (var p = 0; p + 1 < count; p += 2)
                    {
                        // Near a way up the wall is cut into short pieces, so its gap is as wide as the way and no wider.
                        var pieces = Array.Exists(ways, w => Math.Abs(w.X - cx) < w.Half + 1 && Math.Abs(w.Z - cz) < 3) ? 5 : 1; double sx = (cross[p + 1].X - cross[p].X) / pieces, sz = (cross[p + 1].Z - cross[p].Z) / pieces;
                        for (var k = 0; k < pieces; k++)
                        {
                            double px = cross[p].X + sx * k, pz = cross[p].Z + sz * k;
                            found.Add(new(px, pz, px + sx, pz + sz, drop, Stands(px, pz), Stands(px + sx, pz + sz), downX, downZ, biome) { FacesA = Faces(px, pz), FacesB = Faces(px + sx, pz + sz), Tall = tall, Open = pieces > 1 && Array.Exists(ways, w => w.Opens(px + sx / 2, pz + sz / 2)) });
                        }
                    }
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
/// Draws the ledges into a square of ground, as the other things that lie on it. The view never turns, so a wall that faces the viewer
/// hangs below its edge in full height; one that faces aside is a band of rock along the edge, narrower but never a mere line; one that faces
/// away is hidden behind the land it carries: a thin line of stone, a light rim and the shade on the ground beyond tell of the height. The bands bend
/// from one into another without a tear, and everything is taken by the place in the world, so walls join across squares and zoom levels.
/// </summary>
public static class LedgeRaster
{
    /// <summary>Closer than this many points a metre ledges are drawn; farther the light on the slopes shows the land.</summary>
    public const double FromDetail = 2;
    /// <summary>How far below its edge line a wall can reach, metres: the highest wall with its foot.</summary>
    public const double Below = 7.5;
    /// <summary>How far to the side, metres.</summary>
    public const double Beside = 4;
    private const double LightX = -.7071, LightZ = -.7071;
    private static readonly (double Cos, double Sin)[] Eighths = [.. Enumerable.Range(0, 8).Select(k => (Math.Cos(k * Math.PI / 4), Math.Sin(k * Math.PI / 4)))];

    public static void Draw(byte[] rgba, double x0, double z0, double size, int pixels, LedgeField field, LedgeArt art)
    {
        var metre = size / pixels; if (1 / metre < FromDetail || field.Empty || art.Empty) return;
        var ledges = field.In(x0 - Beside, z0 - Below, x0 + size + Beside, z0 + size + Beside).Where(l => l.Biome != LedgeField.Rail).ToList(); if (ledges.Count == 0) return;
        Away(rgba, x0, z0, metre, pixels, ledges, field);
        // Farther walls first: a nearer one, lower on the screen, covers them.
        ledges.Sort((a, b) => Math.Min(a.AZ, a.BZ).CompareTo(Math.Min(b.AZ, b.BZ)));
        foreach (var l in ledges) One(rgba, x0, z0, metre, pixels, l, art, field);
        Rocks(rgba, x0, z0, metre, pixels, ledges, art, field);
    }

    /// <summary>How much of the wall is turned to the viewer (1) or stands sideways (0).</summary>
    private static double Front(double faces) => LedgeField.Smooth(-.05, .5, faces);
    /// <summary>How much a wall is turned away.</summary>
    private static double Back(double faces) => LedgeField.Smooth(-.12, -.5, faces);
    /// <summary>From the edge to the foot of the wall as seen on the screen, metres.</summary>
    private static (double X, double Z) Fall((double X, double Z) faces, double drop, double stands)
    {
        double front = Front(faces.Z), wide = Math.Min(1.9, .55 + drop * .27) * LedgeField.Smooth(-.75, -.05, faces.Z);
        return (faces.X * wide * (1 - .75 * front) * stands, (drop * front + faces.Z * wide * (1 - front) * .3) * stands);
    }

    /// <summary>The edges that face away: a shade on the lower ground behind them and a light rim on the land they carry.</summary>
    private static void Away(byte[] rgba, double x0, double z0, double metre, int pixels, List<Ledge> ledges, LedgeField field)
    {
        const double rim = .9; float[]? near = null; float[] shade = [];
        foreach (var l in ledges)
        {
            double backA = Back(l.FacesA.Z) * l.Strength, backB = Back(l.FacesB.Z) * l.StrengthB; if (backA <= 0 && backB <= 0) { Under(l); continue; }
            var reach = .9 + l.Drop * .34; double dx = l.BX - l.AX, dz = l.BZ - l.AZ, length = dx * dx + dz * dz;
            int c0 = Math.Max(0, (int)((Math.Min(l.AX, l.BX) - reach - x0) / metre)), c1 = Math.Min(pixels - 1, (int)((Math.Max(l.AX, l.BX) + reach - x0) / metre)), r0 = Math.Max(0, (int)((Math.Min(l.AZ, l.BZ) - reach - z0) / metre)), r1 = Math.Min(pixels - 1, (int)((Math.Max(l.AZ, l.BZ) + reach - z0) / metre));
            if (c0 > c1 || r0 > r1) continue; if (near is null) { near = new float[pixels * pixels]; Array.Fill(near, float.MaxValue); shade = new float[pixels * pixels]; }
            for (var row = r0; row <= r1; row++) for (var column = c0; column <= c1; column++)
            {
                double x = x0 + (column + .5) * metre, z = z0 + (row + .5) * metre, t = length > 0 ? Math.Clamp(((x - l.AX) * dx + (z - l.AZ) * dz) / length, 0, 1) : 0, px = x - l.AX - dx * t, pz = z - l.AZ - dz * t, far = px * px + pz * pz;
                var at = row * pixels + column; if (far >= near[at]) continue; near[at] = (float)far; far = Math.Sqrt(far);
                var outside = px * l.DownX + pz * l.DownZ > 0; var back = backA + (backB - backA) * t;
                shade[at] = (float)(outside ? -.46 * back * Math.Pow(Math.Max(0, 1 - far / reach), 1.6) : .2 * back * Math.Pow(Math.Max(0, 1 - far / rim), 2));
            }
        }
        // The soft dark line where a wall that is seen meets the ground.
        void Under(Ledge l)
        {
            if (l.Biome == Waterfall.Biome || l.Strength + l.StrengthB < .1) return; const double reach = 1.1; var fallA = Fall(l.FacesA, l.Drop, l.Strength); var fallB = Fall(l.FacesB, l.Drop, l.StrengthB); double ax = l.AX + fallA.X, az = l.AZ + fallA.Z, dx = l.BX + fallB.X - ax, dz = l.BZ + fallB.Z - az, length = dx * dx + dz * dz;
            int c0 = Math.Max(0, (int)((Math.Min(ax, ax + dx) - reach - x0) / metre)), c1 = Math.Min(pixels - 1, (int)((Math.Max(ax, ax + dx) + reach - x0) / metre)), r0 = Math.Max(0, (int)((Math.Min(az, az + dz) - reach - z0) / metre)), r1 = Math.Min(pixels - 1, (int)((Math.Max(az, az + dz) + reach - z0) / metre)); if (c0 > c1 || r0 > r1) return;
            if (near is null) { near = new float[pixels * pixels]; Array.Fill(near, float.MaxValue); shade = new float[pixels * pixels]; }
            for (var row = r0; row <= r1; row++) for (var column = c0; column <= c1; column++)
            {
                double x = x0 + (column + .5) * metre, z = z0 + (row + .5) * metre, t = length > 0 ? Math.Clamp(((x - ax) * dx + (z - az) * dz) / length, 0, 1) : 0, px = x - ax - dx * t, pz = z - az - dz * t, far = px * px + pz * pz; var at = row * pixels + column;
                if (far >= reach * reach || far >= near[at]) continue; near[at] = (float)far; var part = 1 - Math.Sqrt(far) / reach; shade[at] = (float)(-.42 * part * part * Math.Min(1, l.At(t) * 1.3) * (field.Raised(x, z, l.Tall) ? 0 : 1));
            }
        }
        if (near is null) return;
        for (var i = 0; i < shade.Length; i++)
        {
            var s = shade[i]; if (s == 0) continue; var o = i * 4;
            // The shade is a little cooler than the ground, the rim a little warmer.
            rgba[o] = (byte)Math.Clamp(rgba[o] * (1 + s), 0, 255); rgba[o + 1] = (byte)Math.Clamp(rgba[o + 1] * (1 + s * .97), 0, 255); rgba[o + 2] = (byte)Math.Clamp(rgba[o + 2] * (1 + s * .88), 0, 255);
        }
    }

    /// <summary>How far a wall may be from straight on and still have the flat stones at its foot.</summary>
    private static double Straight(double faces) => LedgeField.Smooth(.86, .97, faces);

    /// <summary>Fallen rocks along the foot of the walls that run aslant: whole pictures, upright, always the same ones in the same place.</summary>
    private static void Rocks(byte[] rgba, double x0, double z0, double metre, int pixels, List<Ledge> ledges, LedgeArt art, LedgeField field)
    {
        List<(double X, double Z, double Size, LedgeSprite Sprite, bool Mirrored, double Shade)>? rocks = null;
        foreach (var l in ledges)
        {
            var stands = Math.Min(l.Strength, l.StrengthB); if (stands < .6 || l.Open || l.DownZ < -.2 || Straight(l.DownZ) > .5 || art.Of(l.Biome, "boulder") is not { Length: > 0 } kinds) continue;
            long cx = (long)Math.Floor((l.AX + l.BX) / 2), cz = (long)Math.Floor((l.AZ + l.BZ) / 2); if (PassKit.Roll(cx * 5 + 1, cz * 3 + 2) > .34) continue;
            var fallA = Fall(l.FacesA, l.Drop, l.Strength); var fallB = Fall(l.FacesB, l.Drop, l.StrengthB); var out_ = .1 + .5 * PassKit.Roll(cz, cx + 9);
            double x = (l.AX + l.BX + fallA.X + fallB.X) / 2 + l.DownX * out_, z = (l.AZ + l.BZ + fallA.Z + fallB.Z) / 2 + l.DownZ * out_ + .15; if (field.Raised(x, z, l.Tall) || field.Raised(x, z - .4, l.Tall)) continue;
            var sprite = kinds[(int)(PassKit.Roll(cx + 4, cz * 7) * kinds.Length) % kinds.Length]; (rocks ??= []).Add((x, z, (.45 + .75 * Math.Pow(PassKit.Roll(cx * 3, cz + 1), 2)) * (l.Drop > Relief.Cliff ? 1.25 : 1) * 1.6, sprite, PassKit.Roll(cx, cz * 11) < .5, Math.Clamp(.98 + .1 * (l.DownX * LightX + l.DownZ * LightZ), .85, 1.05)));
        }
        if (rocks is null) return;
        foreach (var (x, z, wide, sprite, mirrored, shade) in rocks.OrderBy(r => r.Z))
        {
            double scale = sprite.Width / wide, left = x - wide / 2, top = z - sprite.PivotY / scale; var taps = Math.Clamp((int)Math.Round(metre * scale), 1, 8);
            int c0 = Math.Max(0, (int)((left - x0) / metre) - 1), c1 = Math.Min(pixels - 1, (int)((left + wide - x0) / metre) + 1), r0 = Math.Max(0, (int)((top - z0) / metre) - 1), r1 = Math.Min(pixels - 1, (int)((top + sprite.Height / scale + wide * .12 - z0) / metre) + 1);
            for (var row = r0; row <= r1; row++) for (var column = c0; column <= c1; column++)
            {
                double px = x0 + (column + .5) * metre, pz = z0 + (row + .5) * metre, red = 0, green = 0, blue = 0, alpha = 0; var o = (row * pixels + column) * 4;
                double sx = (px - x) / (wide * .52), sz = (pz - z + wide * .03) / (wide * .16), dark = .38 * LedgeField.Smooth(1, .3, Math.Sqrt(sx * sx + sz * sz));
                if (dark > 0) for (var c = 0; c < 3; c++) rgba[o + c] = (byte)(rgba[o + c] * (1 - dark));
                for (var j = 0; j < taps; j++) for (var i = 0; i < taps; i++)
                {
                    int u = (int)Math.Floor((px - left + ((i + .5) / taps - .5) * metre) * scale), v = (int)Math.Floor((pz - top + ((j + .5) / taps - .5) * metre) * scale); if (mirrored) u = sprite.Width - 1 - u; if (u < 0 || v < 0 || u >= sprite.Width || v >= sprite.Height) continue;
                    var at = (v * sprite.Width + u) * 4; var w = sprite.Rgba[at + 3] / 255.0; red += sprite.Rgba[at] * w; green += sprite.Rgba[at + 1] * w; blue += sprite.Rgba[at + 2] * w; alpha += w;
                }
                if (alpha <= .01) continue; red *= shade / alpha; green *= shade / alpha; blue *= shade / alpha; alpha /= taps * taps;
                rgba[o] = (byte)Math.Clamp(rgba[o] + (red - rgba[o]) * alpha, 0, 255); rgba[o + 1] = (byte)Math.Clamp(rgba[o + 1] + (green - rgba[o + 1]) * alpha, 0, 255); rgba[o + 2] = (byte)Math.Clamp(rgba[o + 2] + (blue - rgba[o + 2]) * alpha, 0, 255); rgba[o + 3] = (byte)Math.Max(rgba[o + 3], (int)(alpha * 255));
            }
        }
    }

    private static void One(byte[] rgba, double x0, double z0, double metre, int pixels, Ledge l, LedgeArt art, LedgeField field)
    {
        if (l.Strength <= 0 && l.StrengthB <= 0) return;
        double turnA = Math.Atan2(l.FacesA.X, l.FacesA.Z), turnB = Math.Atan2(l.FacesB.X, l.FacesB.Z); if (turnB - turnA > Math.PI) turnB -= Math.Tau; else if (turnA - turnB > Math.PI) turnB += Math.Tau;
        (double X, double Z) a = (l.AX, l.AZ), b = (l.BX, l.BZ); var fallA = Fall(l.FacesA, l.Drop, l.Strength); var fallB = Fall(l.FacesB, l.Drop, l.StrengthB);
        var shown = LedgeField.Smooth(-.75, -.3, Math.Max(l.FacesA.Z, l.FacesB.Z)); double lit = l.DownX * LightX + l.DownZ * LightZ, front = Front(l.DownZ), shade = Math.Clamp(.9 + .22 * lit - .1 * (1 - front), .66, 1.08);
        if (shown > 0)
        {
            var faces = art.Of(l.Biome, "face", l.Drop >= 5 ? "high" : l.Drop >= 2.5 ? "mid" : "low") ?? art.Of(l.Biome, "face", "mid"); var feet = art.Of(l.Biome, "foot");
            // A narrow band shows the upper part of the picture in its own proportions, never the whole of it pressed flat.
            var full = l.Strength + l.StrengthB > .02 ? Math.Min(1, 1.35 * (Math.Sqrt(fallA.X * fallA.X + fallA.Z * fallA.Z) + Math.Sqrt(fallB.X * fallB.X + fallB.Z * fallB.Z)) / (l.Strength + l.StrengthB) / l.Drop) : 1;
            if (faces is { Length: > 0 }) Band(a, b, (a.X + fallA.X, a.Z + fallA.Z), (b.X + fallB.X, b.Z + fallB.Z), faces, l.Drop, s => s.PivotY, (s, stands) => s.PivotY + (s.Height - s.PivotY) * Math.Min(1, stands * full), shown, shade);
            if (feet is { Length: > 0 }) Foot(feet);
        }
        if (art.Of(l.Biome, "lip") is { Length: > 0 } lips)
        {
            // Whole over a wall that is seen, a thin even line of stone where the wall faces away.
            double thinA = 1 - .32 * Back(l.FacesA.Z), thinB = 1 - .32 * Back(l.FacesB.Z);
            double up = lips[0].PivotY / LedgeKit.PixelsPerMetre, down = lips[0].Height / LedgeKit.PixelsPerMetre - up, partA = thinA * (.5 + .5 * Front(l.FacesA.Z)) * Math.Min(1, .3 + l.Strength), partB = thinB * (.5 + .5 * Front(l.FacesB.Z)) * Math.Min(1, .3 + l.StrengthB);
            Band((a.X - l.FacesA.X * up * partA * (1 - .7 * Front(l.FacesA.Z)), a.Z - Down(l.FacesA) * up * partA), (b.X - l.FacesB.X * up * partB * (1 - .7 * Front(l.FacesB.Z)), b.Z - Down(l.FacesB) * up * partB),
                (a.X + l.FacesA.X * down * partA * (1 - .7 * Front(l.FacesA.Z)), a.Z + Down(l.FacesA) * down * partA), (b.X + l.FacesB.X * down * partB * (1 - .7 * Front(l.FacesB.Z)), b.Z + Down(l.FacesB) * down * partB), lips, 3, _ => 0, (s, _) => s.Height, 1, 1, Math.Min(1, l.Strength * 1.6), Math.Min(1, l.StrengthB * 1.6), true);
            static double Down((double X, double Z) faces) => faces.Z + (1 - faces.Z) * Front(faces.Z);
        }

        // The flat stones at the foot lie as they were drawn, so only under a wall that looks straight at the viewer; along one that runs aslant boulders stand instead.
        void Foot(LedgeSprite[] feet)
        {
            double tall = feet[0].Height / LedgeKit.PixelsPerMetre, up = feet[0].PivotY / LedgeKit.PixelsPerMetre, straightA = Straight(l.FacesA.Z) * Math.Min(1, l.Strength * 1.3), straightB = Straight(l.FacesB.Z) * Math.Min(1, l.StrengthB * 1.3); if (straightA <= 0 && straightB <= 0) return;
            Band((a.X + fallA.X, a.Z + fallA.Z - up), (b.X + fallB.X, b.Z + fallB.Z - up), (a.X + fallA.X, a.Z + fallA.Z - up + tall), (b.X + fallB.X, b.Z + fallB.Z - up + tall), feet, 7, _ => 0, (s, _) => s.Height, shown, shade, straightA, straightB);
        }
        // A four-cornered piece of a strip: along its top from A to B, down to the same ends of its bottom.
        void Band((double X, double Z) a, (double X, double Z) b, (double X, double Z) a1, (double X, double Z) b1, LedgeSprite[] variants, double salt, Func<LedgeSprite, double> from, Func<LedgeSprite, double, double> to, double opacity, double shade, double seenA = 1, double seenB = 1, bool lip = false)
        {
            Half(a, b, b1, (0, 0), (1, 0), (1, 1)); Half(a, b1, a1, (0, 0), (1, 1), (0, 1));
            void Half((double X, double Z) p, (double X, double Z) q, (double X, double Z) r, (double T, double V) tp, (double T, double V) tq, (double T, double V) tr)
            {
                double area = (q.X - p.X) * (r.Z - p.Z) - (q.Z - p.Z) * (r.X - p.X); if (Math.Abs(area) < 1e-7) return;
                int c0 = Math.Max(0, (int)Math.Floor((Math.Min(p.X, Math.Min(q.X, r.X)) - x0) / metre - .5)), c1 = Math.Min(pixels - 1, (int)Math.Ceiling((Math.Max(p.X, Math.Max(q.X, r.X)) - x0) / metre - .5)), r0 = Math.Max(0, (int)Math.Floor((Math.Min(p.Z, Math.Min(q.Z, r.Z)) - z0) / metre - .5)), r1 = Math.Min(pixels - 1, (int)Math.Ceiling((Math.Max(p.Z, Math.Max(q.Z, r.Z)) - z0) / metre - .5));
                if (c0 > c1 || r0 > r1) return;
                double vx = (tq.V - tp.V) * (r.Z - p.Z) / area - (tr.V - tp.V) * (q.Z - p.Z) / area, vz = (tr.V - tp.V) * (q.X - p.X) / area - (tq.V - tp.V) * (r.X - p.X) / area, across = Math.Sqrt(vx * vx + vz * vz) * metre;
                for (var row = r0; row <= r1; row++) for (var column = c0; column <= c1; column++)
                {
                    double x = x0 + (column + .5) * metre, z = z0 + (row + .5) * metre, w1 = ((x - p.X) * (r.Z - p.Z) - (z - p.Z) * (r.X - p.X)) / area, w2 = ((q.X - p.X) * (z - p.Z) - (q.Z - p.Z) * (x - p.X)) / area, w0 = 1 - w1 - w2; if (w0 < 0 || w1 < 0 || w2 < 0) continue;
                    if (!lip && field.Raised(x, z, l.Tall)) continue; // higher land before it hides the wall
                    double t = tp.T * w0 + tq.T * w1 + tr.T * w2, v = tp.V * w0 + tq.V * w1 + tr.V * w2, stands = l.At(t);
                    // The strip runs along the wall whichever way it goes: measured along the nearest of eight directions, one passing into the next between them, so it is never drawn out.
                    var turn = (turnA + (turnB - turnA) * t) * 4 / Math.PI; var eighth = Math.Floor(turn); var next = LedgeField.Smooth(.38, .62, turn - eighth); double red = 0, green = 0, blue = 0, alpha = 0;
                    if (next < 1) Take(Along((int)eighth), salt, 1 - next); if (next > 0) Take(Along((int)eighth + 1), salt, next);
                    double Along(int k) { k = (k % 8 + 8) % 8; return x * Eighths[k].Cos - z * Eighths[k].Sin; }
                    if (alpha <= .004) continue; red /= alpha; green /= alpha; blue /= alpha; alpha *= opacity * (seenA + (seenB - seenA) * t); var o = (row * pixels + column) * 4;
                    rgba[o] = (byte)Math.Clamp(rgba[o] + (red * shade - rgba[o]) * alpha, 0, 255); rgba[o + 1] = (byte)Math.Clamp(rgba[o + 1] + (green * shade - rgba[o + 1]) * alpha, 0, 255); rgba[o + 2] = (byte)Math.Clamp(rgba[o + 2] + (blue * shade - rgba[o + 2]) * alpha, 0, 255); rgba[o + 3] = (byte)Math.Max(rgba[o + 3], (int)(alpha * 255));

                    void Take(double along, double kind, double weight)
                    {
                        var u = along * LedgeKit.PixelsPerMetre; var quarter = (long)Math.Floor(u / 256); var sprite = Pick(variants, quarter, kind); var strip = Strip(sprite, u, quarter); double top = from(sprite), bottom = to(sprite, stands), rows = Math.Abs(bottom - top) * across; var taps = Math.Clamp((int)Math.Round(rows), 1, 8);
                        for (var k = 0; k < taps; k++)
                        {
                            var line = (int)Math.Floor(top + (bottom - top) * v + ((k + .5) / taps - .5) * rows); if (line < 0 || line >= sprite.Height) continue; var at = (line * sprite.Width + strip) * 4; var w = sprite.Rgba[at + 3] / 255.0 * weight / taps;
                            red += sprite.Rgba[at] * w; green += sprite.Rgba[at + 1] * w; blue += sprite.Rgba[at + 2] * w; alpha += w;
                        }
                    }
                }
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
}
