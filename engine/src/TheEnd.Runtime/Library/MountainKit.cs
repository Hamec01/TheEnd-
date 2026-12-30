using System.Text.Json;
using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>
/// Mountains put together from drawn parts: summits deep inside the painted area, shoulders and spurs towards its edge, loose stones
/// along it, bare stone under everything. Every part keeps its drawn size, so a crack is as wide on a summit as at the foot.
/// Like the forests nothing is kept: a part is worked out from its place and is always the same. A kind without a kit keeps its whole pictures.
/// </summary>
public static class MountainKit
{
    public const string Pack = "mountain-kit-v1";
    internal const string Prefix = "mount_kit_v1_", Scree = "scree";
    /// <summary>Metres between the parts of the inner layer, of the small rocks, of the loose stones.</summary>
    private const double Core = 16, Rocks = 8, Stones = 7;
    /// <summary>How many metres inside the area a place is, in steps: each one lets larger parts stand there.</summary>
    private static readonly double[] Rings = [2.5, 6, 11, 17, 23];
    internal const double Deepest = 23;
    private static readonly (double X, double Z)[] Sides = [.. Enumerable.Range(0, 8).Select(i => (Math.Cos((i + .5) * Math.PI / 4), Math.Sin((i + .5) * Math.PI / 4)))];

    /// <summary>The highest and the widest (to one side) a part reaches when it stands as drawn, with the variety of <see cref="MountainRidge"/>.</summary>
    internal const double Tallest = 24 * MountainRidge.Most, Widest = 16 * MountainRidge.Most;
    /// <summary>How many times larger than drawn the mountains of a brush are: crags of 12 m, mountains of 31 m, giants of 62 m.</summary>
    public static double SizeOf(MountainBrush? brush) => brush?.Size switch { "crag" => .5, "mount" => 1.3, "giant" => 2.6, _ => 1 };
    /// <summary>The stroke as wide as the mountain it makes: a thin line still carries a whole ridge.</summary>
    internal static TerrainStroke Widened(TerrainStroke stroke) => stroke.Mountain is { } brush && Kits.ContainsKey(stroke.Material) ? stroke with { Radius = Math.Max(stroke.Radius, MountainRidge.Half(brush)) } : stroke;

    private static readonly Dictionary<string, Dictionary<string, CoverPlant[]>> Kits = Read();
    private const string Pack_ = "mount_kit_v1_";
    /// <summary>Single rocks for the edges of a passage: of the mountain itself where its kit is drawn.</summary>
    internal static CoverPlant[] CragsOf(string cover) => Kits.ContainsKey(cover) ? Parts(cover, "crag") : Kits.Values.First()["crag"];
    internal static IEnumerable<CoverPlant> Crags => Kits.Values.SelectMany(k => k["crag"]);
    /// <summary>The parts of one role of a kit.</summary>
    internal static CoverPlant[] Parts(string cover, string role) => Kits[cover][role];
    private static Dictionary<string, Dictionary<string, CoverPlant[]>> Read()
    {
        using var stream = typeof(MountainKit).Assembly.GetManifestResourceStream("MountainKit.json")!; using var document = JsonDocument.Parse(stream);
        var metre = document.RootElement.GetProperty("pixelsPerMetre").GetDouble();
        return document.RootElement.GetProperty("assets").EnumerateArray().Where(a => a.GetProperty("role").GetString() != "ground").GroupBy(a => a.GetProperty("biome").GetString()!)
            .ToDictionary(b => "mount_" + b.Key, b => b.GroupBy(a => a.GetProperty("role").GetString()!).ToDictionary(r => r.Key, r => r.Select(a =>
            {
                var rect = a.GetProperty("sourceRect"); double width = rect[2].GetInt32(), height = rect[3].GetInt32();
                return new CoverPlant(a.GetProperty("id").GetString()!, height / metre, width / height, r.Key == Scree ? "props" : "mountains") { HasLargeMountainArt = true, Kit = true };
            }).ToArray(), StringComparer.Ordinal), StringComparer.Ordinal);
    }

    /// <summary>The mountain brushes that have a kit.</summary>
    public static IReadOnlyCollection<string> Kinds => Kits.Keys;
    /// <summary>The layers of a brush made of a kit; null when its kit is not drawn yet.</summary>
    internal static CoverRow[]? Rows(string cover) => !Kits.TryGetValue(cover, out var kit) ? null :
    [
        new(Core, 1, [.. kit.Where(r => r.Key is not (Scree or "crag")).SelectMany(r => r.Value)]) { Life = Core }, new(Rocks, .7, kit["crag"]) { Life = Rocks }, new(Stones, .55, kit[Scree]) { Life = Stones }
    ];

    internal static double Roll(int x, int y, int k) { unchecked { var h = (uint)(x * 374761393 + y * 668265263 + k * 974634777); h = (h ^ (h >> 13)) * 1274126177; h = (h ^ (h >> 16)) * 2246822519; h ^= h >> 13; return h / (uint.MaxValue + 1.0); } }
    internal static bool Rocky(string? cover) => cover is not null && cover.StartsWith("mount_", StringComparison.Ordinal);

    /// <summary>The parts of one layer whose foot lies in the rectangle. From afar the same mountain stands in fewer, larger parts.</summary>
    internal static IEnumerable<CoverItem> Grow(CoverField.Region region, string cover, MountainBrush? brush, CoverRow row, int layer, double x0, double z0, double x1, double z1, double radius = 0)
    {
        // A brush has its own size; from afar it grows larger only as far as its area is wide enough for that.
        double size = SizeOf(brush), far = row.Spacing / row.Life, scale = brush is null ? far : far <= Math.Max(1, size) ? size : Math.Min(far, Math.Max(size, radius / 26));
        var kit = Kits[cover]; double across = row.Life * scale, down = across * .66; var lot = (int)(brush?.Seed ?? 0) * 7919; var summits = brush?.Form switch { "ridge" => .62, "massif" => .5, "peaks" => .3, _ => .42 };
        for (var j = (int)Math.Floor(z0 / down) - 1; j * down < z1 + down; j++)
            for (var i = (int)Math.Floor(x0 / across) - 1; i * across < x1 + across; i++)
            {
                var seed = 900 + layer * 8 + lot; if (Roll(i, j, seed) >= row.Density) continue;
                double x = (i + .5 + ((j & 1) == 0 ? -.25 : .25) + (Roll(i, j, seed + 1) - .5) * .4) * across, z = (j + .5 + (Roll(i, j, seed + 2) - .5) * .4) * down;
                if (x < x0 || x >= x1 || z < z0 || z >= z1 || region.MountainAt(x, z, out var stroke) != cover || stroke?.Mountain != brush) continue;
                var (deep, side) = Depth(region, x, z, scale); var flip = false; string[] roles;
                if (layer == 2) { if (deep > 1) continue; roles = [Scree]; flip = Roll(i, j, seed + 3) < .5; }
                else if (layer == 1) { if (deep is not (1 or 2 or 3)) continue; roles = ["crag"]; }
                else
                {
                    // Whole chains of summits and calmer ridges between them, not an even row of cones.
                    var high = TerrainRaster.WorldNoise(x / (90 * scale) + 11.7, z / (70 * scale) + 3.1 + lot) > summits; var first = (i + 3 * j & 1) == 0;
                    switch (deep)
                    {
                        case 5: roles = high == first ? ["peak", "shoulder", "spur", "crag"] : high || first ? ["ridge", "spur", "crag"] : ["shoulder", "spur", "crag"]; break;
                        case 4: roles = first ? ["ridge", "spur", "crag"] : ["shoulder", "spur", "crag"]; break;
                        case 3: roles = first ? ["shoulder", "spur", "crag"] : ["spur", "crag"]; break;
                        case 2 when Math.Abs(side.X) > .8: roles = ["end", "crag"]; flip = side.X > 0; break; // it runs out to the left; the light side stays to the upper left everywhere else
                        case 2: roles = side.Z < 0 ? ["back", "crag"] : ["spur", "crag"]; break;
                        default: continue;
                    }
                }
                // Beside a road, a house or a bank a smaller part stands instead.
                foreach (var role in roles)
                {
                    var parts = kit[role]; var turn = ((i + 3 * j) % 8 + 8) % 8; var part = parts[(role is Scree ? turn : layer == 0 && deep > 2 && role == roles[0] ? turn / 2 : ((i + 2 * j) % 4 + 4) % 4) % parts.Length]; // the same one never stands beside itself
                    var item = new CoverItem(part, x, z, part.Height * scale, flip); if (!region.Open(item, scale)) continue;
                    yield return item; break;
                }
            }
    }

    /// <summary>How many of the rings around a point lie wholly in mountains, and where the nearest edge is.</summary>
    private static (int Deep, (double X, double Z) Side) Depth(CoverField.Region region, double x, double z, double scale)
    {
        for (var ring = 0; ring < Rings.Length; ring++)
        {
            double sx = 0, sz = 0; foreach (var (dx, dz) in Sides) if (region.MountainAt(x + dx * Rings[ring] * scale, z + dz * Rings[ring] * scale, out _) is null) { sx += dx; sz += dz; }
            if (sx != 0 || sz != 0) { var length = Math.Max(1e-9, Math.Sqrt(sx * sx + sz * sz)); return (ring, (sx / length, sz / length)); }
        }
        return (Rings.Length, default);
    }

    /// <summary>The stone under the mountains: "base" at the foot, "high" in patches among the rocks. Tiles as large as the parts are drawn.</summary>
    public static IEnumerable<TerrainMaterial> Grounds => Kits.Keys.SelectMany(k => new[] { Ground(k, "base"), Ground(k, "high") });
    public static TerrainMaterial Ground(string cover, string which) => new($"{cover}_{which}", "", "paint", "walkable", null, $"{cover["mount_".Length..]}_ground_{which}", null, (84, 78, 74), (122, 110, 101), (166, 150, 136), 1024 / 48.0);

    /// <summary>Lays the stone on a baked square, under the parts and under the hero's feet.</summary>
    public static void DrawGround(byte[] rgba, double x0, double z0, double size, int pixels, CoverField field, Func<string, TerrainTile?> tileOf)
    {
        if (field.Empty) return;
        const int block = 8; var metre = size / pixels; var region = field.Over(x0, z0, x0 + size, z0 + size, 4); var kinds = region.Present().Where(Kits.ContainsKey).ToList(); if (kinds.Count == 0) return;
        var tiles = kinds.ToDictionary(k => k, k => (Base: tileOf($"{k}_base"), High: tileOf($"{k}_high")), StringComparer.Ordinal); var wet = region.Wet; var tile = Ground(kinds[0], "base").TileMeters;
        for (var by = 0; by < pixels; by += block)
            for (var bx = 0; bx < pixels; bx += block)
            {
                string? At(double x, double y) => region.StoneAt(x0 + x * metre, z0 + y * metre);
                var middle = At(bx + 4, by + 4); var same = middle == At(bx - 1, by - 1) && middle == At(bx + 9, by - 1) && middle == At(bx - 1, by + 9) && middle == At(bx + 9, by + 9);
                if (same && (middle is null || !Kits.ContainsKey(middle))) continue;
                for (var y = by; y < by + block; y++)
                    for (var x = bx; x < bx + block; x++)
                    {
                        double wx = x0 + (x + .5) * metre, wz = z0 + (y + .5) * metre, part = 1; var cover = middle; var i = (y * pixels + x) * 4; if (rgba[i + 3] == 0) continue;
                        if (!same)
                        {
                            // The stones thin out into the grass unevenly.
                            double ragged = Math.Max(metre, .35), shift = (TerrainRaster.WorldNoise(wx / .55, wz / .55) - .5) * 1.6, slide = (TerrainRaster.WorldNoise(wz / .55 + 7, wx / .55) - .5) * 1.6; part = 0; cover = null;
                            for (var k = 0; k < 4; k++) if (region.StoneAt(wx + shift + ((k & 1) - .5) * ragged, wz + slide + ((k >> 1) - .5) * ragged) is { } id && Kits.ContainsKey(id)) { part += .25; cover = id; }
                        }
                        if (cover is null || part <= 0 || wet && region.GroundAt(wx, wz) is var ground && (ground?.Water == true || ground?.Id == "road")) continue;
                        (byte R, byte G, byte B) Take(TerrainTile? from) => from is null ? ((byte)122, (byte)110, (byte)101) : TerrainRaster.Sample(from, wx / tile * from.Size - .5, wz / tile * from.Size - .5, true);
                        var (r, g, b) = Take(tiles[cover].Base); var bare = Math.Clamp((TerrainRaster.WorldNoise(wx / 19, wz / 15) - .55) * 6, 0, 1);
                        if (bare > 0) { var high = Take(tiles[cover].High); r = (byte)(r + (high.R - r) * bare); g = (byte)(g + (high.G - g) * bare); b = (byte)(b + (high.B - b) * bare); }
                        rgba[i] = (byte)(rgba[i] + (r - rgba[i]) * part); rgba[i + 1] = (byte)(rgba[i + 1] + (g - rgba[i + 1]) * part); rgba[i + 2] = (byte)(rgba[i + 2] + (b - rgba[i + 2]) * part);
                    }
            }
    }
}
