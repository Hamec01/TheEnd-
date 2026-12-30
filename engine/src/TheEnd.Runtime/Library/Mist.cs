using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>A bank of mist at a moment: the middle of its foot, how wide, how thick (0..1), which picture and how far on to the next one.</summary>
public readonly record struct MistBank(double X, double Z, double Width, double Alpha, double Frame, bool Flip);

/// <summary>
/// The mist brush: low fog that lies over an area and drifts. Nothing is kept for it, neither in the world but the stroke nor in memory:
/// every bank is worked out from its place and the time, and only those in view are asked for.
/// </summary>
public sealed class MistField
{
    public const string Brush = "mist"; public const int Frames = 8; public const double Fps = 6;
    private const double AcrossCell = 9, DownCell = 5, Life = 22;
    private readonly TerrainStroke[] strokes;
    public MistField(IEnumerable<TerrainStroke> all) => strokes = [.. all.Where(s => s.Points.Count > 0 && s.Material is Brush or "erase").SkipWhile(s => s.Material == "erase")];
    public bool Empty => strokes.Length == 0;
    /// <summary>How thick the mist lies at a point: 1 inside, thinning out toward the edge of the stroke.</summary>
    public double At(double x, double z)
    {
        var most = 0.0;
        for (var i = strokes.Length - 1; i >= 0 && most < 1; i--)
        {
            var s = strokes[i]; if (!TerrainRaster.Reaches(s, x, z, x, z)) continue;
            if (s.Material == "erase") { if (TerrainRaster.Under(s, x, z)) break; continue; }
            var near = double.MaxValue; var p = s.Points;
            for (var k = 0; k < Math.Max(1, p.Count - 1); k++)
            {
                var from = p[k]; var to = k + 1 < p.Count ? p[k + 1] : from; double dx = to.X - from.X, dz = to.Z - from.Z, length = dx * dx + dz * dz, px = x - from.X, pz = z - from.Z;
                var t = length > 0 ? Math.Clamp((px * dx + pz * dz) / length, 0, 1) : 0; px -= dx * t; pz -= dz * t; near = Math.Min(near, px * px + pz * pz);
            }
            // The rim is ragged: tongues of mist and gaps between them.
            var soft = Math.Min(s.Radius * .5, 40); most = Math.Max(most, TerrainRaster.Smooth((s.Radius - Math.Sqrt(near) - (TerrainRaster.WorldNoise(x / 37 + 3.1, z / 29) - .3) * soft * .6) / soft));
        }
        return most;
    }
    /// <summary>The banks over a rectangle, from the far ones to the near.</summary>
    public List<MistBank> Banks(double left, double top, double right, double bottom, double time)
    {
        var found = new List<MistBank>(); if (Empty || !strokes.Any(s => s.Material == Brush && TerrainRaster.Reaches(s, left, top, right, bottom))) return found;
        for (var j = (long)Math.Floor(top / DownCell) - 1; j * DownCell < bottom + DownCell * 2; j++)
            for (var i = (long)Math.Floor(left / AcrossCell) - 2; i * AcrossCell < right + AcrossCell * 2; i++)
            {
                var turn = time / Life + DesertWind.Roll(i, j, 61); var n = (long)Math.Floor(turn); var t = turn - n; if (DesertWind.Roll(i, j, n * 5 + 62) > .8) continue;
                double x = (i + DesertWind.Roll(i, j, n * 5 + 63)) * AcrossCell + (t - .5) * 7, z = (j + DesertWind.Roll(i, j, n * 5 + 64)) * DownCell, wide = 13 + 7 * DesertWind.Roll(i, j, n * 5 + 65);
                if (x + wide / 2 < left || x - wide / 2 > right || z < top || z - wide / 2 > bottom) continue;
                var thick = At(x, z) * Math.Sin(t * Math.PI); if (thick < .03) continue;
                found.Add(new(x, z, wide, thick * (.45 + .3 * DesertWind.Roll(i, j, n * 5 + 66)), (time * Fps + DesertWind.Roll(i, j, 67) * Frames) % Frames, DesertWind.Roll(i, j, n * 5 + 68) < .5));
            }
        found.Sort((a, b) => a.Z.CompareTo(b.Z)); return found;
    }
    // Three sizes of cloud, each turned another way, so the squares of the noise do not show.
    private static double Wisps(double x, double z) => .5 * TerrainRaster.WorldNoise((x + z * .6) / 61, (z - x * .3) / 34) + .3 * TerrainRaster.WorldNoise((x - z * .8) / 29 + 5, (z + x * .5) / 19 + 9) + .2 * TerrainRaster.WorldNoise((x * .8 + z) / 13 + 2, (z * .9 - x * .7) / 10 + 4);
    /// <summary>A pale haze on the baked ground, seen from any height: it shows in the editor where mist was painted.</summary>
    public void Draw(byte[] rgba, double x0, double z0, double size, int pixels)
    {
        if (Empty || !strokes.Any(s => s.Material == Brush && TerrainRaster.Reaches(s, x0, z0, x0 + size, z0 + size))) return;
        const int step = 8; var metre = size / pixels; var n = pixels / step + 1; var grid = new double[n + 1, n + 1];
        for (var j = 0; j <= n; j++) for (var i = 0; i <= n; i++) { double x = x0 + i * step * metre, z = z0 + j * step * metre; var at = At(x, z); grid[i, j] = at <= 0 ? 0 : at * (.14 + .34 * Wisps(x, z)); }
        for (var y = 0; y < pixels; y++)
            for (var x = 0; x < pixels; x++)
            {
                double u = (double)x / step, v = (double)y / step; int i = (int)u, j = (int)v; u -= i; v -= j;
                var a = (grid[i, j] * (1 - u) + grid[i + 1, j] * u) * (1 - v) + (grid[i, j + 1] * (1 - u) + grid[i + 1, j + 1] * u) * v; if (a < .004) continue;
                var o = (y * pixels + x) * 4; if (rgba[o + 3] == 0) continue; rgba[o] = (byte)(rgba[o] + (176 - rgba[o]) * a); rgba[o + 1] = (byte)(rgba[o + 1] + (172 - rgba[o + 1]) * a); rgba[o + 2] = (byte)(rgba[o + 2] + (188 - rgba[o + 2]) * a);
            }
    }
}

/// <summary>The volcanoes of Tel'faren: where the smoke rises from each picture.</summary>
public static class VolcanoKit
{
    public const string Pack = "telfaren-volcano-v1"; public const int Frames = 12; public const double Fps = 8;
    public static readonly string Bundled = Path.Combine(AppContext.BaseDirectory, "asset-packs", Pack);
    private static readonly Lazy<Dictionary<string, (double X, double Y, double Width)[]>> craters = new(() =>
    {
        var file = Path.Combine(Bundled, "manifest.json"); if (!File.Exists(file)) return [];
        using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file));
        return json.RootElement.GetProperty("assets").EnumerateArray().ToDictionary(a => a.GetProperty("id").GetString()!, a =>
        {
            var wide = a.GetProperty("worldWidth").GetDouble(); return a.GetProperty("craters").EnumerateArray().Select(c => (c[0].GetDouble(), c[1].GetDouble(), c[2].GetDouble() / wide)).ToArray();
        }, StringComparer.Ordinal);
    });
    /// <summary>The craters of a picture: where, in shares of it, and how wide the smoke is, in shares of its width. Empty for anything else.</summary>
    public static (double X, double Y, double Width)[] Craters(string? id) => id is not null && id.StartsWith("telfaren_volcano_", StringComparison.Ordinal) ? craters.Value.GetValueOrDefault(id) ?? [] : [];
}
