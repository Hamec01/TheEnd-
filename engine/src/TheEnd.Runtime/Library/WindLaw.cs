namespace TheEnd.Runtime.Library;

/// <summary>
/// Wind in the trees: some of them sway a little around the foot of the trunk, each at its own pace, when a gust passes over.
/// Nothing is kept or stepped: the lean of a tree is worked out from its place and the moment, only for a tree that is being drawn.
/// </summary>
public static class WindLaw
{
    /// <summary>The share of trees that sway; the rest stand still, so a forest does not move as one.</summary>
    public const double Share = .4;
    /// <summary>No tree ever leans further than this, radians (about two degrees).</summary>
    public const double Most = .036;

    private static readonly HashSet<string> Living = [.. TerrainCovers.Rows.Values.SelectMany(rows => rows).SelectMany(r => r.Plants)
        .Where(p => p.Group == "trees" && !p.LibraryId.Contains("dead", StringComparison.Ordinal) && !p.LibraryId.Contains("snag", StringComparison.Ordinal) && !p.LibraryId.Contains("thorntrunk", StringComparison.Ordinal) && !p.LibraryId.Contains("blood_root", StringComparison.Ordinal)).Select(p => p.LibraryId)];
    /// <summary>A living tree: dry ones do not bend.</summary>
    public static bool Bends(string? libraryId) => libraryId is not null && Living.Contains(libraryId);

    /// <summary>How far the tree at this place leans now, radians, to the right when positive; 0 for a tree that does not sway.</summary>
    /// <param name="rain">0..1: in the rain the wind is stronger.</param>
    public static double Lean(double x, double z, double time, double rain = 0)
    {
        double who = Roll(x, z, 1); if (who >= Share) return 0;
        double own = Roll(x, z, 2), pace = 1.1 + .7 * Roll(x, z, 3), amount = .011 + .009 * who / Share;
        // Gusts wander over the land from the west, so neighbours answer one after another.
        var gust = .3 + .7 * Math.Clamp((TerrainRaster.WorldNoise((x - time * 5) / 45, z / 60) - .25) * 2, 0, 1);
        var swing = .72 * Math.Sin(time * pace + own * Math.Tau) + .28 * Math.Sin(time * pace * 2.3 + own * 17);
        return amount * gust * (1 + .8 * Math.Clamp(rain, 0, 1)) * swing;
    }

    private static double Roll(double x, double z, int k)
    {
        unchecked
        {
            var h = (uint)((int)Math.Round(x * 64) * 374761393 + (int)Math.Round(z * 64) * 668265263 + k * 974634777);
            h = (h ^ (h >> 13)) * 1274126177; h = (h ^ (h >> 16)) * 2246822519; h ^= h >> 13; return h / (uint.MaxValue + 1.0);
        }
    }
}
