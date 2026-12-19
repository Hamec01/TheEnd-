using System.Collections.Concurrent;

namespace TheEnd.Runtime.Library;

/// <summary>
/// Where a river runs over a ledge it falls. Until the ledge kit has pictures of falling water, the engine paints them: strips of
/// the same sizes as the kit's walls, joining at their sides, and a see-through tile of falling streaks that moves in the game.
/// </summary>
public static class Waterfall
{
    public const string Biome = "water";
    private const int Wide = 1024;
    private static readonly ConcurrentDictionary<string, LedgeSprite[]> made = new(StringComparer.Ordinal);
    internal static LedgeSprite[]? Of(string part, string? height) => part switch
    {
        "face" => made.GetOrAdd("face/" + height, _ => [Face(height == "high" ? 248 : height == "low" ? 80 : 128)]),
        "lip" => made.GetOrAdd("lip", _ => [Lip()]),
        "foot" => made.GetOrAdd("foot", _ => [Foot()]),
        _ => null
    };
    /// <summary>Streaks of falling water, 256 points a side, joining on every side, half transparent.</summary>
    public static TerrainTile Streaks { get; } = new(256, Make(256, 256, (x, y) =>
    {
        var s = Noise(x / 8.0, y / 64.0, 32, 4, 3) * .6 + Noise(x / 4.0, y / 32.0, 64, 8, 5) * .4; return (226, 244, 252, Math.Clamp((s - .52) * 3.2, 0, .8));
    }));

    private static LedgeSprite Face(int tall) => new(Wide, tall + 8, Make(Wide, tall + 8, (x, y) =>
    {
        var bend = (Noise(x / 32.0, y / 64.0, 32, 8, 11) - .5) * 5; double u = x + bend;
        var s = Noise(u / 8, y / 85.0, 128, 8, 1) * .45 + Noise(u / 21.3333, y / 128.0, 48, 8, 2) * .35 + Noise(u / 3.2, y / 40.0, 320, 16, 4) * .2; s = Math.Clamp((s - .28) * 2.1, 0, 1);
        double r = 44 + 112 * s, g = 136 + 80 * s, b = 176 + 58 * s;
        // Foam in the fastest streaks, at the bend over the edge, and mist towards the bottom.
        var foam = Math.Clamp((s - .62) * 2.2, 0, .75); foam = Math.Max(foam, .55 * Math.Clamp(1 - (y - 8) / 12.0, 0, 1) * (.4 + s)); var low = Math.Clamp((y - tall * .72) / (tall * .28), 0, 1); foam = Math.Min(1, foam + low * low * .6 * (.35 + s));
        return (r + (244 - r) * foam, g + (250 - g) * foam, b + (253 - b) * foam, Math.Clamp((y + 1) / 8.0, 0, 1));
    }), 8);
    private static LedgeSprite Lip() => new(Wide, 24, Make(Wide, 24, (x, y) =>
    {
        var s = Noise(x / 16.0, y / 12.0, 64, 4, 21); var near = Math.Clamp(1 - Math.Abs(y - 12 - (s - .5) * 5) / 6, 0, 1); return (214, 238, 248, near * .45 * (.4 + s));
    }), 12);
    private static LedgeSprite Foot() => new(Wide, 60, Make(Wide, 60, (x, y) =>
    {
        // Puffs of foam: thick in the middle of the strip, torn at its rims.
        var s = Noise(x / 25.6, y / 18.0, 40, 8, 31) * .55 + Noise(x / 10.24, y / 8.0, 100, 16, 33) * .45; var band = Math.Clamp(1 - Math.Abs(y - 27) / 29.0, 0, 1);
        var a = Math.Clamp((s + band * .95 - .78) * 2.6, 0, .96); var light = .86 + .14 * Noise(x / 8.0, y / 8.0, 128, 16, 35); return (236 * light, 247 * light, 252 * light, a);
    }), 24);

    private static byte[] Make(int width, int height, Func<int, int, (double R, double G, double B, double A)> paint)
    {
        var rgba = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var (r, g, b, a) = paint(x, y); var o = (y * width + x) * 4;
                rgba[o] = (byte)Math.Clamp(r, 0, 255); rgba[o + 1] = (byte)Math.Clamp(g, 0, 255); rgba[o + 2] = (byte)Math.Clamp(b, 0, 255); rgba[o + 3] = (byte)Math.Clamp(a * 255, 0, 255);
            }
        return rgba;
    }
    /// <summary>Smooth noise that repeats after so many cells each way: the sides of a strip meet.</summary>
    private static double Noise(double u, double v, int roundX, int roundY, int seed)
    {
        int x = (int)Math.Floor(u), y = (int)Math.Floor(v); double fx = u - x, fy = v - y; fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        double At(int i, int j)
        {
            i = ((i % roundX) + roundX) % roundX; j = ((j % roundY) + roundY) % roundY;
            var h = (uint)(i * 374761393 + j * 668265263 + seed * 1442695041); h = (h ^ (h >> 13)) * 1274126177; h ^= h >> 16; return (h & 0xFFFFFF) / (double)0xFFFFFF;
        }
        var top = At(x, y) + (At(x + 1, y) - At(x, y)) * fx; var low = At(x, y + 1) + (At(x + 1, y + 1) - At(x, y + 1)) * fx; return top + (low - top) * fy;
    }
}
