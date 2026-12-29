using System.Text.Json;

namespace TheEnd.Runtime.Library;

/// <summary>Where a plant goes into the ground, in shares of its picture: the middle of the trunk, the ground line, half the width of the trunk there.</summary>
public readonly record struct CoverBase(double X, double Ground, double Radius);

/// <summary>
/// The library draws trees with bare roots, as if standing on a table. In the world the roots are under the ground: the picture ends
/// at the trunk with a round edge and a soft shadow. The library pictures themselves stay as they are.
/// </summary>
public static class CoverRoots
{
    private static readonly CoverBase Whole = new(.5, 1, 0);
    /// <summary>What the artist measured for newly drawn trees (trunks.json beside the pictures); it wins over the table for the old drawings.</summary>
    private static readonly Dictionary<string, CoverBase> Drawn = Read();
    private static Dictionary<string, CoverBase> Read()
    {
        using var stream = typeof(CoverRoots).Assembly.GetManifestResourceStream("NatureBrushTrunks.json")!; using var document = JsonDocument.Parse(stream);
        return document.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => new CoverBase(p.Value.GetProperty("x").GetDouble(), p.Value.GetProperty("ground").GetDouble(), p.Value.GetProperty("radius").GetDouble()), StringComparer.Ordinal);
    }
    private static readonly IReadOnlyDictionary<string, CoverBase> Trunks = new Dictionary<string, CoverBase>(StringComparer.Ordinal)
    {
        ["nature_v1_elm"] = new(0.52, 0.83, 0.17), ["nature_v1_maple"] = new(0.49, 0.8, 0.12), ["nature_v1_maple_autumn"] = new(0.5, 0.78, 0.17),
        ["nature_v1_aspen"] = new(0.51, 0.845, 0.08), ["nature_v1_willow"] = new(0.56, 0.76, 0.13), ["nature_v1_poplar"] = new(0.49, 0.9, 0.11),
        ["nature_v1_alder"] = new(0.5, 0.78, 0.2), ["nature_v1_rowan"] = new(0.5, 0.79, 0.12), ["nature_v1_chestnut"] = new(0.49, 0.82, 0.12),
        ["nature_v1_apple"] = new(0.52, 0.76, 0.16), ["nature_v1_cherry"] = new(0.49, 0.76, 0.17), ["nature_v1_spruce"] = new(0.5, 0.82, 0.11),
        ["nature_v1_fir"] = new(0.49, 0.83, 0.08), ["nature_v1_larch"] = new(0.49, 0.81, 0.09), ["nature_v1_cedar"] = new(0.52, 0.78, 0.15),
        ["nature_v1_juniper_tree"] = new(0.49, 0.77, 0.14), ["nature_v1_dead_tree"] = new(0.51, 0.75, 0.15), ["nature_v1_snow_spruce"] = new(0.5, 0.83, 0.1),
        ["nature_v2_oak_ancient"] = new(0.58, 0.78, 0.2), ["nature_v2_oak_young"] = new(0.47, 0.83, 0.14), ["nature_v2_chestnut_shaggy"] = new(0.49, 0.83, 0.13),
        ["nature_v2_birch_forked"] = new(0.5, 0.88, 0.1), ["nature_v2_beech_twins"] = new(0.48, 0.8, 0.2), ["nature_v2_maple_scarlet"] = new(0.7, 0.83, 0.13),
        ["nature_v2_aspen_gold"] = new(0.49, 0.88, 0.11), ["nature_v2_linden_round"] = new(0.5, 0.85, 0.13), ["nature_v2_pine_scots"] = new(0.49, 0.88, 0.08),
        ["nature_v2_pine_leaning"] = new(0.25, 0.85, 0.09), ["nature_v2_spruce_blue"] = new(0.5, 0.9, 0.09), ["nature_v2_fir_silver"] = new(0.5, 0.91, 0.09),
        ["nature_v2_tamarack"] = new(0.49, 0.89, 0.06), ["nature_v2_larch_gold"] = new(0.5, 0.89, 0.06), ["nature_v2_cedar_atlas"] = new(0.5, 0.89, 0.1),
        ["nature_v2_cypress_spire"] = new(0.5, 0.91, 0.11), ["nature_v2_spruce_snow_heavy"] = new(0.5, 0.88, 0.14), ["nature_v2_fir_snow"] = new(0.5, 0.85, 0.1),
        ["nature_v2_birch_tundra"] = new(0.49, 0.82, 0.13), ["nature_v2_pine_snow"] = new(0.52, 0.77, 0.13), ["nature_v2_alder_swamp"] = new(0.74, 0.83, 0.12),
        ["nature_v2_willow_leaning"] = new(0.49, 0.8, 0.13), ["nature_v2_snag_swamp"] = new(0.42, 0.8, 0.17), ["nature_v2_poplar_twins"] = new(0.5, 0.88, 0.15),
        ["nature_v2_cherry_pink"] = new(0.43, 0.84, 0.12), ["nature_v2_hawthorn_white"] = new(0.5, 0.86, 0.1), ["nature_v2_apple_bloom"] = new(0.48, 0.86, 0.12),
        ["nature_v2_rowan_amber"] = new(0.49, 0.87, 0.11), ["nature_v2_olive_gnarled"] = new(0.52, 0.82, 0.14), ["nature_v2_acacia_umbrella"] = new(0.43, 0.86, 0.09),
        ["nature_v2_juniper_crooked"] = new(0.28, 0.85, 0.17), ["nature_v2_tree_dead_dry"] = new(0.47, 0.8, 0.17), ["composer_tree_oak"] = new(0.54, 0.88, 0.13),
        ["composer_tree_pine"] = new(0.49, 0.88, 0.1), ["composer_tree_birch"] = new(0.5, 0.88, 0.09),
        ["nature_v1_stump"] = new(.5, .8, .3), ["nature_v1_old_stump"] = new(.5, .82, .3), ["nature_v2_fern_stump"] = new(.5, .83, .28)
    };
    /// <summary>A new picture without a line here gets an ordinary trunk in the middle.</summary>
    public static CoverBase Of(string id, string group) => id.Contains("_scree_", StringComparison.Ordinal) || group == TerrainCovers.Flat ? new(.5, .15, 0) /* lies flat: one walks over it, never behind it */ : Drawn.TryGetValue(id, out var own) ? own : Trunks.TryGetValue(id, out var known) ? known : group switch
    {
        "trees" when id.StartsWith("pic_", StringComparison.Ordinal) => new(.5, .965, .1), "stones" or "cactus" => new(.5, .94, 0), "trees" => new(.5, .85, .12), "bushes" => new(.5, .94, .22), "props" when CoverPlant.YieldOf(id) is not null || id.Contains("reeds", StringComparison.Ordinal) => new(.5, .95, .25), _ => Whole
    };

    /// <summary>Cuts the roots off a picture (straight alpha, any order of colours) and lays a shadow at the foot.</summary>
    public static void Bury(byte[] pixels, int width, int height, CoverBase at)
    {
        if (at.Radius <= 0) return;
        double cx = at.X * width, ground = at.Ground * height, radius = at.Radius * width, round = radius * .34, soft = height * .012;
        for (var x = 0; x < width; x++)
        {
            var side = Math.Abs(x + .5 - cx) / radius;
            // Round in front of the trunk; far from it hanging branches stay whole.
            var line = side < 1 ? ground + round * Math.Sqrt(1 - side * side) : ground - round * .15 * Math.Min(2, side - 1) + Math.Max(0, side - 3) * round * 1.5;
            for (var y = (int)Math.Max(0, ground - radius); y < height; y++)
            {
                var i = (y * width + x) * 4; var own = pixels[i + 3] / 255.0 * Math.Clamp((line - y - .5) / soft + .5, 0, 1);
                double dx = (x + .5 - cx) / (radius * 2), dy = (y + .5 - ground - round * .25) / (radius * .72);
                var shadow = Math.Clamp(1.15 - Math.Sqrt(dx * dx + dy * dy), 0, 1) * .6 * (1 - own) * Math.Clamp((height - y - .5) / (height * .04), 0, 1); var all = own + shadow;
                if (all > 0) for (var c = 0; c < 3; c++) pixels[i + c] = (byte)Math.Round((pixels[i + c] * own + 22 * shadow) / all);
                pixels[i + 3] = (byte)Math.Round(all * 255);
            }
        }
    }
}
