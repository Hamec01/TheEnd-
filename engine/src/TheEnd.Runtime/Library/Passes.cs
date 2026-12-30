using System.Text.Json;
using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>
/// The passage brush: a narrow way the author cuts through mountains, stony places, forests and cliffs. It paints no ground of its own;
/// the forests (<see cref="CoverField"/>) and the cliffs (<see cref="Relief"/>) open under it, and a mountain or a cliff painted later closes it again.
/// Here is what it is dressed with: which stones belong to which ground, and the pictures.
/// </summary>
public static class PassKit
{
    public const string Pack = "pass-kit-v1", Brush = "pass";
    /// <summary>Half the width the brush allows and begins with, metres.</summary>
    public const double Narrowest = 1, Widest = 6, Usual = 2;
    public static readonly string Bundled = Path.Combine(AppContext.BaseDirectory, "asset-packs", Pack);
    private static readonly string[] Kinds = ["sand", "rock", "grass"];
    /// <summary>The stones that go with a ground.</summary>
    public static string Biome(string? ground) => ground switch
    {
        "sand" or "desert" or "bonesand" or "duskdesert" or "redstone" or "redclay" or "rocksand" => "sand",
        "grass" or "meadow" or "steppe" or "field" or "mud" or "swamp" => "grass",
        _ => "rock"
    };
    private static readonly Dictionary<(string Biome, string Part, int Number), CoverPlant> Standing = Kinds.SelectMany(b => new[]
    {
        (b, "mouth_left", 1), (b, "mouth_left", 2), (b, "mouth_right", 1), (b, "mouth_right", 2), (b, "fallen", 1), (b, "fallen", 2), (b, "fallen", 3), (b, "marker", 1), (b, "marker", 2)
    }).ToDictionary(k => (k.b, k.Item2, k.Item3), k => new CoverPlant($"pass_kit_v1_{k.b}_{k.Item2}_{k.Item3}",
        k.Item2 switch { "fallen" => 1.7, "marker" => 1.8, _ => 6 }, k.Item2 switch { "fallen" => 1.5, "marker" => 96 / 144.0, _ => 288 / 336.0 }, "stones"));
    /// <summary>Everything of the kit that stands up; the strips and the trodden ground are baked into the land.</summary>
    public static IEnumerable<CoverPlant> Plants => Standing.Values;
    internal static CoverPlant Plant(string biome, string part, int turn) => Standing[(biome, part, turn % (part == "fallen" ? 3 : 2) + 1)];
    /// <summary>The pictures that lie on the ground.</summary>
    public static IEnumerable<(string File, string Biome, string Part)> Entries(string root)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "manifest.json")));
        foreach (var a in json.RootElement.GetProperty("assets").EnumerateArray())
            if (a.GetProperty("part").GetString() is "side" or "tread" && a.GetProperty("part").GetString() is { } part) yield return (Path.Combine(root, a.GetProperty("file").GetString()!), a.GetProperty("biome").GetString()!, part);
    }
    internal static double Roll(long a, long b) { unchecked { var h = (ulong)(a * 73856093L) ^ (ulong)(b * 19349663L); h ^= h >> 13; h *= 0x5bd1e9955bd1e995; h ^= h >> 15; h *= 0x5bd1e995; h ^= h >> 13; return (h & 0xffffff) / 16777216.0; } }
}

/// <summary>The line of one passage measured along its length.</summary>
internal sealed class PassLine
{
    internal readonly record struct Spot(double X, double Z, double AlongX, double AlongZ);
    private readonly (double X, double Z, double DX, double DZ, double From, double Length)[] parts;
    public double Length { get; } public double Radius { get; } public TerrainStroke Stroke { get; } public long Salt { get; }
    public PassLine(TerrainStroke stroke)
    {
        Stroke = stroke; Radius = stroke.Radius; var found = new List<(double, double, double, double, double, double)>(); var at = 0.0; var p = stroke.Points;
        for (var i = 1; i < p.Count; i++)
        {
            double dx = p[i].X - p[i - 1].X, dz = p[i].Z - p[i - 1].Z, length = Math.Sqrt(dx * dx + dz * dz); if (length < 1e-6) continue;
            found.Add((p[i - 1].X, p[i - 1].Z, dx / length, dz / length, at, length)); at += length;
        }
        parts = [.. found]; Length = at; Salt = p.Count == 0 ? 0 : (long)(p[0].X * 7) * 31 + (long)(p[0].Z * 7);
    }
    public bool Dot => parts.Length == 0;
    public Spot At(double along)
    {
        var i = 0; while (i < parts.Length - 1 && parts[i].From + parts[i].Length < along) i++;
        var s = parts[i]; var t = along - s.From; return new(s.X + s.DX * t, s.Z + s.DZ * t, s.DX, s.DZ);
    }
    /// <summary>The nearest place of the line: how far, how far along, and on which side (1: to the right hand of who walks it).</summary>
    public void Each(double x0, double z0, double x1, double z1, double reach, Action<double, double, double, double, double, double> part)
    {
        foreach (var s in parts)
        {
            double ex = s.X + s.DX * s.Length, ez = s.Z + s.DZ * s.Length;
            if (Math.Max(s.X, ex) + reach < x0 || Math.Min(s.X, ex) - reach > x1 || Math.Max(s.Z, ez) + reach < z0 || Math.Min(s.Z, ez) - reach > z1) continue;
            part(s.X, s.Z, s.DX, s.DZ, s.From, s.Length);
        }
    }
}

/// <summary>The pictures that lie along a passage, by ground and part.</summary>
public sealed class PassArt(IEnumerable<(string Biome, string Part, LedgeSprite Sprite)> sprites)
{
    private readonly Dictionary<(string, string), (LedgeSprite Sprite, double R, double G, double B)[]> parts = sprites.GroupBy(s => (s.Biome, s.Part)).ToDictionary(g => g.Key, g => g.Select(s => Mean(s.Sprite)).ToArray());
    public bool Empty => parts.Count == 0;
    internal (LedgeSprite Sprite, double R, double G, double B)[]? Of(string biome, string part) => parts.GetValueOrDefault((biome, part));
    private static (LedgeSprite, double, double, double) Mean(LedgeSprite s)
    {
        double r = 0, g = 0, b = 0, n = 1e-6; for (var i = 0; i < s.Rgba.Length; i += 4) if (s.Rgba[i + 3] > 200) { r += s.Rgba[i]; g += s.Rgba[i + 1]; b += s.Rgba[i + 2]; n++; }
        return (s, Math.Max(1, r / n), Math.Max(1, g / n), Math.Max(1, b / n));
    }
}

/// <summary>
/// Dresses the passages in a baked square: broken stone along both edges where rock or a cliff was cut, and faint trodden patches in the
/// middle. The patches only darken and lighten the ground that is there, so the way keeps the colour of the land around it.
/// </summary>
public static class PassRaster
{
    /// <summary>Closer than this many points a metre the edges are drawn.</summary>
    public const double FromDetail = 2;
    /// <summary>How far the stones of the edge lie outside the brush, metres.</summary>
    public const double Beside = 1;
    private const double Strip = 48;

    public static void Draw(byte[] rgba, double x0, double z0, double size, int pixels, CoverField field, Relief? relief, PassArt art)
    {
        var metre = size / pixels; if (1 / metre < FromDetail || art.Empty || field.Passes.Count == 0) return;
        var region = field.Over(x0 - 8, z0 - 8, x0 + size + 8, z0 + size + 8, 4); double[]? far = null; float[] along = [], hand = [];
        foreach (var line in field.Passes)
        {
            if (line.Dot || !TerrainRaster.Reaches(line.Stroke, x0 - Beside, z0 - Beside, x0 + size + Beside, z0 + size + Beside)) continue;
            double r = line.Radius, reach = r + Beside; var touched = false;
            if (far is null) { far = new double[pixels * pixels]; along = new float[pixels * pixels]; hand = new float[pixels * pixels]; }
            Array.Fill(far, double.MaxValue);
            line.Each(x0, z0, x0 + size, z0 + size, reach, (sx, sz, dx, dz, from, length) =>
            {
                double ex = sx + dx * length, ez = sz + dz * length;
                int c0 = Math.Max(0, (int)((Math.Min(sx, ex) - reach - x0) / metre)), c1 = Math.Min(pixels - 1, (int)((Math.Max(sx, ex) + reach - x0) / metre)), r0 = Math.Max(0, (int)((Math.Min(sz, ez) - reach - z0) / metre)), r1 = Math.Min(pixels - 1, (int)((Math.Max(sz, ez) + reach - z0) / metre));
                for (var row = r0; row <= r1; row++)
                    for (var c = c0; c <= c1; c++)
                    {
                        double px = x0 + (c + .5) * metre - sx, pz = z0 + (row + .5) * metre - sz, t = Math.Clamp(px * dx + pz * dz, 0, length), qx = px - dx * t, qz = pz - dz * t, d = Math.Sqrt(qx * qx + qz * qz); var i = row * pixels + c;
                        if (d > reach || d >= far[i]) continue; far[i] = d; along[i] = (float)(from + t); hand[i] = px * -dz + pz * dx >= 0 ? 1 : -1; touched = true;
                    }
            });
            if (!touched) continue;
            var cut = new Dictionary<int, (double Strength, string Biome)>(); var grounds = new Dictionary<int, string>(); var wide = Math.Min(Beside, r * .5);
            for (var i = 0; i < far.Length; i++)
            {
                if (far[i] > reach || rgba[i * 4 + 3] == 0) continue; double a = along[i]; var side = hand[i] > 0 ? 1 : 0;
                double x = x0 + (i % pixels + .5) * metre, z = z0 + (i / pixels + .5) * metre;
                if (far[i] < r * .9 && a > r && a < line.Length - r) Tread(i, a, hand[i] * far[i], x, z);
                var o = (far[i] - r) / wide; if (o is <= -1 or >= 1) continue;
                double f = a / .5; var k = (int)Math.Floor(f); f -= k; var one = Cut(k, side); var two = Cut(k + 1, side); var strength = one.Strength + (two.Strength - one.Strength) * f; if (strength < .02) continue;
                if (art.Of(one.Biome, "side") is not { Length: > 0 } sides) continue;
                var u = a * Strip; var quarter = (long)Math.Floor(u / 256); var sprite = sides[(int)(PassKit.Roll(quarter + side * 977, line.Salt) * sides.Length)].Sprite;
                var quarters = Math.Max(1, sprite.Width / 256); var column = Math.Min(sprite.Width - 1, (int)((quarter % quarters + quarters) % quarters) * 256 + Math.Clamp((int)(u - quarter * 256), 0, 255));
                var shades = sides[0]; var at = (Math.Clamp((int)((.5 - o / 2) * sprite.Height), 0, sprite.Height - 1) * sprite.Width + column) * 4; Lay(i * 4, sprite.Rgba, at, strength, shades, region.GroundAt(x, z));
            }
            // How much rock was cut at a place of one edge, softly along the way.
            (double Strength, string Biome) Cut(int k, int side)
            {
                var key = k * 2 + side; if (cut.TryGetValue(key, out var known)) return known; var sum = 0.0; var id = "";
                for (var n = -2; n <= 2; n++)
                {
                    var s = (k + n) * .5; if (s < 0 || s > line.Length) continue; var p = line.At(s); var sign = side == 1 ? 1 : -1; double nx = -p.AlongZ * sign, nz = p.AlongX * sign;
                    if (n == 0) id = PassKit.Biome(region.GroundAt(p.X, p.Z)?.Id);
                    if (!Opened(p.X + nx * r * .8, p.Z + nz * r * .8) || Opened(p.X + nx * (r + 1.4), p.Z + nz * (r + 1.4)) && region.PassAt(p.X + nx * (r + 1.4), p.Z + nz * (r + 1.4))) continue;
                    if (region.StoneAt(p.X + nx * (r + 1.2), p.Z + nz * (r + 1.2)) is not null || relief?.Climbs(p.X + nx * (r + .6), p.Z + nz * (r + .6)) == true) sum += .2;
                }
                return cut[key] = (sum, id == "" ? "rock" : id);
            }
            bool Opened(double x, double z) => region.PassAt(x, z) || relief?.InPass(x, z) == true;
            void Tread(int i, double a, double across, double x, double z)
            {
                const double every = 13; var n = (long)Math.Floor(a / every); if (PassKit.Roll(n, line.Salt + 5) > .7) return;
                var middle = (n + .5 + (PassKit.Roll(n, line.Salt + 6) - .5) * .3) * every; double u = (a - middle) / 8 + .5, v = across / (r * 2) + .5; if (u is <= 0 or >= 1 || v is <= 0 or >= 1) return;
                if (!grounds.TryGetValue((int)n, out var biome)) { var p = line.At(Math.Clamp(middle, 0, line.Length)); grounds[(int)n] = biome = region.GroundAt(p.X, p.Z) is { Water: false } g && !TerrainMaterials.Kept(g.Id) && Opened(p.X, p.Z) ? PassKit.Biome(g.Id) : ""; }
                if (biome == "" || art.Of(biome, "tread") is not { Length: > 0 } treads) return;
                var (sprite, mr, mg, mb) = treads[(int)(PassKit.Roll(n, line.Salt + 7) * treads.Length)]; var at = ((int)(v * sprite.Height) * sprite.Width + (int)(u * sprite.Width)) * 4; var o = i * 4;
                var light = (sprite.Rgba[at] / mr + sprite.Rgba[at + 1] / mg + sprite.Rgba[at + 2] / mb) / 3; var rim = Math.Min(1, Math.Min(Math.Min(u, 1 - u) * 5, Math.Min(v, 1 - v) * 4)); var by = 1 + (light - 1) * sprite.Rgba[at + 3] / 255.0 * rim * .55;
                for (var c = 0; c < 3; c++) rgba[o + c] = (byte)Math.Clamp(rgba[o + c] * by, 0, 255);
            }
        }
        // The stones take most of their colour from the ground they lie on: the same kit fits yellow sand and red rock.
        void Lay(int o, byte[] from, int at, double strength, (LedgeSprite Sprite, double R, double G, double B) mean, TerrainMaterial? ground)
        {
            var a = from[at + 3] / 255.0 * strength; var keep = PassKit.Biome(ground?.Id) == "sand" ? .35 : .9; var light = (from[at] / mean.R + from[at + 1] / mean.G + from[at + 2] / mean.B) / 3;
            for (var c = 0; c < 3; c++)
            {
                double own = from[at + c], fit = ground is null ? own : (c == 0 ? ground.Base.R : c == 1 ? ground.Base.G : ground.Base.B) * light * .85;
                rgba[o + c] = (byte)Math.Clamp(rgba[o + c] + (fit + (own - fit) * keep - rgba[o + c]) * a, 0, 255);
            }
        }
    }
}
