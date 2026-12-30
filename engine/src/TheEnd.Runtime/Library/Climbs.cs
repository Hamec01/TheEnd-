using System.Runtime.CompilerServices;
using System.Text.Json;
using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>
/// Stairs and ramps up a cliff, put with one click. The stroke of one keeps two points: the place on the edge of the cliff it leads to, and
/// the foot of the wall under it, so its length tells the height. Everything else follows from the picture: the way that is walked, its
/// sides that nobody steps over, and the gap in the wall. When the cliff is gone, or is no longer there, neither are the stairs.
/// </summary>
public static class ClimbKit
{
    public const double Radius = 1.5, PixelsPerMetre = 48;
    /// <summary>A wall must look at the viewer at least so much: from behind or from the side the pictures could not stand on it.</summary>
    public const double Facing = .75;
    /// <summary>How far from the click a wall is looked for, metres.</summary>
    public const double Look = 7;
    /// <summary>The farthest a picture reaches from the place where it leads, metres.</summary>
    public const double Reach = 20;
    public static bool Is(string material) => material is "stairs" or "ramp" or "ramp_left" or "ramp_right";

    /// <summary>One way up as drawn: the row of the cliff's edge, the middle of the way from its foot to the edge, half its width in metres, and the rock face in front of a ramp along the wall. In points of the picture.</summary>
    internal sealed record Layout(int Width, int Height, double Edge, (double X, double Y)[] Way, double Half, (double X, double Y)[] Front);
    private static readonly Layout StairsMid = new(224, 160, 10, [(112, 158), (112, 10)], 1.25, []), StairsHigh = new(224, 280, 10, [(112, 278), (112, 10)], 1.25, []);
    private static readonly Layout[] RampMid = [new(384, 224, 33, [(172, 212), (218, 33)], 1.7, []), new(384, 224, 33, [(165, 210), (198, 33)], 1.6, [])];
    private static readonly Layout[] RampHigh = [new(576, 384, 26, [(250, 372), (360, 26)], 1.9, []), new(576, 384, 26, [(230, 372), (345, 26)], 1.7, [])];
    private static readonly Layout SideMid = new(576, 224, 14, [(6, 212), (330, 92), (505, 14)], 1, [(30, 216), (560, 192), (552, 10)]);
    private static readonly Layout SideHigh = new(960, 384, 16, [(10, 372), (500, 214), (860, 16)], 1.05, [(40, 378), (950, 336), (910, 10)]);
    internal static Layout Of(string material, bool high, int turn) => material switch
    {
        "stairs" => high ? StairsHigh : StairsMid, "ramp" => (high ? RampHigh : RampMid)[turn], _ => high ? SideHigh : SideMid
    };

    /// <summary>What a click does: puts a way up on the wall nearest to it, changes the one that was clicked, or takes it away when it is of the same kind.</summary>
    public static (TerrainStroke? Put, string? Remove, string Say) Click(LedgeField? field, string spaceId, string id, string material, double x, double z)
    {
        var name = TerrainMaterials.Find(material)?.Name ?? material;
        if (field?.Climbs.LastOrDefault(c => c.Hit(x, z)) is { } there)
            return there.Material == material ? (null, there.Stroke.Id, name + ": убрано.") : (there.Stroke with { Id = id, Material = material }, there.Stroke.Id, name + ": заменено.");
        Ledge? best = null; var near = Look; var turned = false;
        if (field is not null) foreach (var l in field.In(x - Look, z - Look - Relief.HighCliff, x + Look, z + Look))
        {
            if (l.Biome is Waterfall.Biome or LedgeField.Rail) continue;
            double mx = (l.AX + l.BX) / 2, mz = (l.AZ + l.BZ) / 2, below = Math.Clamp(z - mz, 0, l.Drop), far = Math.Sqrt((mx - x) * (mx - x) + (mz + below - z) * (mz + below - z)); if (far >= near) continue;
            if (l.DownZ < Facing) { turned = true; continue; }
            (best, near) = (l, far);
        }
        if (best is not { } wall) return (null, null, turned ? name + ": этот край обрыва смотрит не на нас. Щёлкните по стене, обращённой вниз экрана, или прорежьте край кистью «Проход»." : name + ": рядом нет обрыва. Щёлкните по его стене.");
        double ex = Math.Round((wall.AX + wall.BX) / 2, 2), ez = Math.Round((wall.AZ + wall.BZ) / 2, 2);
        return (TerrainMaterials.Stroke(id, spaceId, material, Radius, [new() { X = ex, Z = ez }, new() { X = ex, Z = ez + wall.Drop }]), null, name + ": поставлено.");
    }

    /// <summary>The pictures of the ways up: those of the red cliffs, and the ramps of the passage kit for other grounds.</summary>
    public static IEnumerable<(string File, string Key)> Entries()
    {
        foreach (var root in new[] { LedgeKit.Bundled, PassKit.Bundled })
        {
            using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "manifest.json")));
            foreach (var a in json.RootElement.GetProperty("assets").EnumerateArray())
                if (a.GetProperty("part").GetString() is "stairs" or "ramp" or "ramp_side" or "ramp_mid" or "ramp_high" && a.GetProperty("file").GetString() is { } file && !file.Contains("tall", StringComparison.Ordinal))
                    yield return (Path.Combine(root, file), Path.GetFileNameWithoutExtension(file));
        }
    }
}

/// <summary>One flight of stairs or one ramp, where it stands in the world.</summary>
public sealed class Climb
{
    public TerrainStroke Stroke { get; } public string Material => Stroke.Material;
    /// <summary>The place on the edge of the cliff it leads to, and the height of the wall.</summary>
    public double X { get; } public double Z { get; } public double Drop { get; }
    internal ClimbKit.Layout Layout { get; } internal int Turn { get; } internal bool Mirrored => Material == "ramp_left";
    /// <summary>The upper left corner of the picture.</summary>
    internal double Left { get; } internal double Top { get; }
    internal double Width => Layout.Width / ClimbKit.PixelsPerMetre; internal double Height => Layout.Height / ClimbKit.PixelsPerMetre;
    /// <summary>The middle of the way from the foot to a step beyond the edge.</summary>
    public IReadOnlyList<(double X, double Z)> Way { get; }
    public double Half => Layout.Half;
    internal IReadOnlyList<(double AX, double AZ, double BX, double BZ)> Rails { get; }

    public Climb(TerrainStroke stroke)
    {
        Stroke = stroke; (X, Z) = (stroke.Points[0].X, stroke.Points[0].Z); Drop = stroke.Points[1].Z - Z > 3.75 ? Relief.HighCliff : Relief.Cliff;
        Turn = PassKit.Roll((long)Math.Floor(X * 3), (long)Math.Floor(Z * 3)) < .5 ? 0 : 1; Layout = ClimbKit.Of(stroke.Material, Drop > Relief.Cliff, Turn);
        double Px(double x) => (Mirrored ? Layout.Width - x : x) / ClimbKit.PixelsPerMetre; var end = Layout.Way[^1];
        Left = X - Px(end.X); Top = Z - Layout.Edge / ClimbKit.PixelsPerMetre;
        (double X, double Z) At((double X, double Y) p) => (Left + Px(p.X), Top + p.Y / ClimbKit.PixelsPerMetre);
        var way = Layout.Way.Select(At).ToList(); way.Add((X, Z - 1.3)); Way = way;
        var rails = new List<(double, double, double, double)>();
        // Both sides, up to the wall: what is beyond the edge is the open top.
        void Rail(IReadOnlyList<(double X, double Z)> line) { for (var i = 1; i < line.Count; i++) { var (a, b) = (line[i - 1], line[i]); var end = Z - .6; if (a.Z < end && b.Z < end) continue; if (b.Z < end) b = (a.X + (b.X - a.X) * (a.Z - end) / (a.Z - b.Z), end); rails.Add((a.X, a.Z, b.X, b.Z)); } }
        foreach (var side in new[] { -1, 1 }) Rail([.. Enumerable.Range(0, way.Count).Select(i => Beside(way, i, side * Half))]);
        if (Layout.Front.Length > 0) Rail([.. Layout.Front.Select(At)]);
        Rails = rails;
    }
    private static (double X, double Z) Beside(List<(double X, double Z)> way, int i, double by)
    {
        static (double X, double Z) Turned((double X, double Z) a, (double X, double Z) b) { double dx = b.X - a.X, dz = b.Z - a.Z, l = Math.Sqrt(dx * dx + dz * dz); return (-dz / l, dx / l); }
        var one = Turned(way[Math.Max(0, i - 1)], way[Math.Max(1, i)]); var two = i + 1 < way.Count ? Turned(way[i], way[i + 1]) : one; double nx = one.X + two.X, nz = one.Z + two.Z, scale = 2 / (nx * nx + nz * nz);
        return (way[i].X + nx * by * scale, way[i].Z + nz * by * scale);
    }
    /// <summary>Whether a click means this one.</summary>
    internal bool Hit(double x, double z) => On(x, z) || Math.Abs(x - X) < ClimbKit.Radius && z > Z - 1 && z < Z + Drop + .5;
    /// <summary>Whether somebody here is on the way up.</summary>
    public bool On(double x, double z)
    {
        for (var i = 1; i < Way.Count; i++)
        {
            double ax = Way[i - 1].X, az = Way[i - 1].Z, dx = Way[i].X - ax, dz = Way[i].Z - az, t = Math.Clamp(((x - ax) * dx + (z - az) * dz) / (dx * dx + dz * dz), 0, 1), px = ax + dx * t - x, pz = az + dz * t - z;
            if (px * px + pz * pz < Half * Half) return true;
        }
        return false;
    }
    /// <summary>Whether the wall is open at this place of its edge.</summary>
    internal bool Opens(double x, double z) => Math.Abs(x - X) < Half && Math.Abs(z - Z) < 2;
    public bool Touches(double x0, double z0, double x1, double z1) => Left - 2 < x1 && Left + Width + 2 > x0 && Top - 2 < z1 && Top + Height + 2 > z0;
    /// <summary>The ground a forest leaves free for it.</summary>
    internal TerrainStroke Room(string material) => Stroke with { Material = material, Radius = Half + .8, Points = [.. Way.Select(p => new WorldPoint { X = p.X, Z = p.Z })] };
}

/// <summary>The pictures of the ways up, by file name.</summary>
public sealed class ClimbArt(IEnumerable<(string Key, LedgeSprite Sprite)> sprites, LedgeArt walls)
{
    private readonly Dictionary<string, LedgeSprite> pictures = sprites.ToDictionary(s => s.Key, s => s.Sprite, StringComparer.Ordinal);
    private static readonly ConditionalWeakTable<LedgeSprite, double[]> means = [];
    private static readonly ConditionalWeakTable<TerrainTile, double[]> tiles = [];
    private static double[] Mean(TerrainTile t) { double r = 0, g = 0, b = 0; for (var i = 0; i < t.Rgba.Length; i += 4) { r += t.Rgba[i]; g += t.Rgba[i + 1]; b += t.Rgba[i + 2]; } var n = Math.Max(1, t.Rgba.Length / 4); return [r / n, g / n, b / n]; }
    public bool Empty => pictures.Count == 0;
    private static double[] Mean(LedgeSprite s) => means.GetValue(s, static p =>
    {
        double r = 0, g = 0, b = 0, n = 1e-6; for (var i = 0; i < p.Rgba.Length; i += 4) if (p.Rgba[i + 3] > 200) { r += p.Rgba[i]; g += p.Rgba[i + 1]; b += p.Rgba[i + 2]; n++; }
        return [Math.Max(1, r / n), Math.Max(1, g / n), Math.Max(1, b / n)];
    });
    /// <summary>The picture of a way up on this ground, and how its colours change to belong there.</summary>
    internal (LedgeSprite Sprite, double R, double G, double B)? Of(Climb climb, TerrainMaterial? ground, TerrainTile? tile)
    {
        var size = climb.Drop > Relief.Cliff ? "high" : "mid"; var biome = LedgeKit.Biome(ground); var red = biome is "redrock" or null;
        var key = climb.Material switch { "stairs" => $"redrock_stairs_{size}_1", "ramp" => red ? $"redrock_ramp_{size}_{climb.Turn + 1}" : $"{PassKit.Biome(ground?.Id)}_ramp_{size}_{climb.Turn + 1}", _ => $"redrock_ramp_side_{size}_1" };
        if (!pictures.TryGetValue(key, out var picture)) return null;
        if (red) return (picture, 1, 1, 1);
        // Cut from the rock of the cliff it stands on; a ramp of trodden earth takes the colour of the ground instead.
        var own = Mean(picture); double[]? wanted = climb.Material == "ramp" ? tile is not null ? tiles.GetValue(tile, Mean) : [ground!.Base.R, ground.Base.G, ground.Base.B] : walls.Of(biome!, "face", size) is { Length: > 0 } face ? Mean(face[0]) : null; if (wanted is null) return (picture, 1, 1, 1);
        var keep = climb.Material == "ramp" ? .12 : .1; double By(int c) => Math.Clamp(keep + (1 - keep) * wanted[c] / own[c], .3, 2.2); return (picture, By(0), By(1), By(2));
    }
}

/// <summary>Draws stairs and ramps into a square of ground, over the wall they lead up.</summary>
public static class ClimbRaster
{
    public static void Draw(byte[] rgba, double x0, double z0, double size, int pixels, LedgeField field, ClimbArt art, Func<string, TerrainTile?>? tileOf = null)
    {
        var metre = size / pixels; if (1 / metre < LedgeRaster.FromDetail || art.Empty) return;
        foreach (var climb in field.Climbs.Where(c => c.Touches(x0, z0, x0 + size, z0 + size)).OrderBy(c => c.Z))
        {
            var ground = field.GroundAt(climb.X, climb.Z); if (art.Of(climb, ground, ground is null ? null : tileOf?.Invoke(ground.Id)) is not { } look) continue; var picture = look.Sprite; var step = metre * ClimbKit.PixelsPerMetre; var taps = Math.Clamp((int)Math.Ceiling(step), 1, 24);
            int c0 = Math.Max(0, (int)Math.Floor((climb.Left - x0) / metre)), c1 = Math.Min(pixels - 1, (int)Math.Ceiling((climb.Left + climb.Width - x0) / metre)), r0 = Math.Max(0, (int)Math.Floor((climb.Top - z0) / metre)), r1 = Math.Min(pixels - 1, (int)Math.Ceiling((climb.Top + climb.Height - z0) / metre));
            for (var row = r0; row <= r1; row++)
                for (var column = c0; column <= c1; column++)
                {
                    // The mean of the points of the picture that one point of the land covers.
                    double u0 = (x0 + column * metre - climb.Left) * ClimbKit.PixelsPerMetre, v0 = (z0 + row * metre - climb.Top) * ClimbKit.PixelsPerMetre, r = 0, g = 0, b = 0, a = 0;
                    for (var j = 0; j < taps; j++)
                        for (var i = 0; i < taps; i++)
                        {
                            int u = (int)Math.Floor(u0 + (i + .5) * step / taps), v = (int)Math.Floor(v0 + (j + .5) * step / taps); if (climb.Mirrored) u = picture.Width - 1 - u; if (u < 0 || v < 0 || u >= picture.Width || v >= picture.Height) continue;
                            var at = (v * picture.Width + u) * 4; var w = picture.Rgba[at + 3]; r += picture.Rgba[at] * w; g += picture.Rgba[at + 1] * w; b += picture.Rgba[at + 2] * w; a += w;
                        }
                    if (a <= 0) continue; r *= look.R / a; g *= look.G / a; b *= look.B / a; a /= 255.0 * taps * taps; var o = (row * pixels + column) * 4;
                    rgba[o] = (byte)Math.Clamp(rgba[o] + (r - rgba[o]) * a, 0, 255); rgba[o + 1] = (byte)Math.Clamp(rgba[o + 1] + (g - rgba[o + 1]) * a, 0, 255); rgba[o + 2] = (byte)Math.Clamp(rgba[o + 2] + (b - rgba[o + 2]) * a, 0, 255); rgba[o + 3] = (byte)Math.Max(rgba[o + 3], (int)(a * 255));
                }
        }
    }
}
