namespace TheEnd.Runtime.Library;

/// <summary>
/// Trodden paths through every forest. Like the trees they are not kept anywhere: a path is worked out from its place, winds and
/// crosses others, and is the same in the picture and in the game. Trees stay off it and do not hide it.
/// </summary>
public static class CoverTrails
{
    /// <summary>Half the width of the trodden strip, metres.</summary>
    public const double Half = 1.15;

    /// <summary>About how far the nearest path is, metres. Exact near a path, only "far" elsewhere.</summary>
    public static double Distance(double x, double z)
    {
        double wx = x + (TerrainRaster.WorldNoise(x / 26 + 5.3, z / 26) - .5) * 12, wz = z + (TerrainRaster.WorldNoise(x / 26, z / 26 + 41.7) - .5) * 12;
        return Math.Min(Line(wx, wz, 230, 3.1), Line(wx, wz, 150, 57.9));
    }
    /// <summary>A sunny opening in the forest: no trees, many flowers.</summary>
    internal static bool Glade(double x, double z) => TerrainRaster.WorldNoise(x / 28 + 91.3, z / 28 + 17.9) > .86;
    // A level line of smooth noise: it never ends inside the forest and never has a sharp corner.
    private static double Line(double x, double z, double size, double shift)
    {
        const double step = .01; double u = x / size + shift, v = z / size - shift; var here = TerrainRaster.WorldNoise(u, v);
        if (Math.Abs(here - .5) > .12) return size * .03 + Math.Abs(here - .5) * size * .2;
        double gx = (TerrainRaster.WorldNoise(u + step, v) - here) / step, gz = (TerrainRaster.WorldNoise(u, v + step) - here) / step;
        return Math.Abs(here - .5) / Math.Max(.35, Math.Sqrt(gx * gx + gz * gz)) * size;
    }
    /// <summary>Whether a plant must not stand there. A tree south of a path would hide it with its crown, so it stays further off.</summary>
    internal static bool Blocks(in CoverItem item)
    {
        if (item.Plant.Group != "trees") return Distance(item.X, item.Z) < Half + Math.Min(.8, item.Width * .4);
        return Glade(item.X, item.Z) || Distance(item.X, item.Z) < Half + 1.3 || Distance(item.X, item.Z - 2.6) < Half + .9 || Distance(item.X, item.Z - 4.4) < Half + .2;
    }

    /// <summary>Paints the paths over the ground of a square, under the trees. From afar they are too thin to see.</summary>
    public static void Draw(byte[] rgba, double x0, double z0, double size, int pixels, CoverField field, TerrainTile? earth)
    {
        var metre = size / pixels; if (field.Empty || metre > 1) return;
        const int block = 8; var region = field.Over(x0, z0, x0 + size, z0 + size); var kinds = region.Present(); if (!kinds.Any(Forest)) return;
        var tile = TerrainMaterials.Find("dirt")!.TileMeters; var reach = block * metre * .75 + Half + .6;
        for (var by = 0; by < pixels; by += block)
            for (var bx = 0; bx < pixels; bx += block)
            {
                if (Distance(x0 + (bx + block / 2) * metre, z0 + (by + block / 2) * metre) > reach * 1.6) continue;
                for (var y = by; y < by + block; y++)
                    for (var x = bx; x < bx + block; x++)
                    {
                        double wx = x0 + (x + .5) * metre, wz = z0 + (y + .5) * metre; var far = Distance(wx, wz) + (TerrainRaster.WorldNoise(wx / .9, wz / .9) - .5) * .9;
                        var part = Math.Clamp((Half + .25 - far) / .5, 0, 1); if (part <= 0) continue;
                        if (region.CoverAt(wx, wz) is not { } cover || !Forest(cover) || region.GroundAt(wx, wz) is var ground && (ground?.Water == true || ground?.Id == "road")) continue;
                        var i = (y * pixels + x) * 4; if (rgba[i + 3] == 0) continue;
                        var (r, g, b) = earth is null ? ((byte)124, (byte)88, (byte)58) : TerrainRaster.Sample(earth, wx / tile * earth.Size - .5, wz / tile * earth.Size - .5, true);
                        if (ground?.Id == "dirt") (r, g, b) = ((byte)Math.Min(255, r * 1.25 + 14), (byte)Math.Min(255, g * 1.28 + 14), (byte)Math.Min(255, b * 1.28 + 12)); // bare earth trodden dry and pale
                        // Trodden snow stays snow, only greyer; sand only darkens.
                        double bright = (rgba[i] + rgba[i + 1] + rgba[i + 2]) / 765.0, strength = part * (bright > .7 ? .3 : .78);
                        rgba[i] = (byte)(rgba[i] + (r - rgba[i]) * strength); rgba[i + 1] = (byte)(rgba[i + 1] + (g - rgba[i + 1]) * strength); rgba[i + 2] = (byte)(rgba[i + 2] + (b - rgba[i + 2]) * strength);
                    }
            }
        static bool Forest(string id) => !TerrainCovers.Rows[id][0].Plants[0].Mountain;
    }
}
