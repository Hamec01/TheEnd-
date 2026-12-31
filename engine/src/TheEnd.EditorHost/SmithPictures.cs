using System.Collections.Concurrent;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TheEnd.Runtime.Library;

namespace TheEnd.EditorHost;

/// <summary>
/// The picture of a forged thing, a sword or armour: its parts laid one over another in their metals, once for each set of them. It is kept as a file beside the other temporary
/// ones, so the bag and the figure read it as they read any sheet; a part drawn anew gives a new file.
/// </summary>
public static class SmithPictures
{
    private static readonly ConcurrentDictionary<string, string?> ready = new(StringComparer.Ordinal); private static readonly Lock gate = new();
    /// <summary>The file for a module "smith-sword-…" or "smith-armor-…"; null when it is another thing or its parts are not at hand.</summary>
    public static string? FileOf(string path)
    {
        if (path.StartsWith(SmithArmour.Prefix, StringComparison.Ordinal) && SmithArmour.Find(path[SmithArmour.Prefix.Length..]) is { } work) lock (gate) return ready.TryGetValue(path, out var worn) ? worn : ready[path] = Make(work);
        if (!path.StartsWith(SmithSwords.Prefix, StringComparison.Ordinal) || SmithSwords.Find(path[SmithSwords.Prefix.Length..]) is not var (blade, guard, hilt)) return null;
        lock (gate) return ready.TryGetValue(path, out var known) ? known : ready[path] = Make(path[SmithSwords.Prefix.Length..], SmithSwords.FitOf(path[SmithSwords.Prefix.Length..]), SmithSwords.PaintOf(path[SmithSwords.Prefix.Length..]), SmithSwords.MadeOf(path[SmithSwords.Prefix.Length..]), blade.Id, guard.Id, hilt.Id);
    }
    private static string? Make(string name, SmithSwords.Fit fit, SmithSwords.Paint paint, SmithSwords.Made made, string blade, string guard, string hilt)
    {
        const int axis = SmithSwords.Width / 2;
        return Keep(name, SmithSwords.Width, SmithSwords.Height, SmithSwords.Shrunk, ["hilt_" + hilt, "blade_" + blade, "guard_" + guard], (sheet, files) =>
        {
            Lay(sheet, files[0], paint.Hilt, true, axis, SmithSwords.Joint, 120, 0, x => x, y => y); Lay(sheet, files[1], paint.Blade ?? made.OfBlade.Colour, false, axis, SmithSwords.Joint, 160, 1100, x => x / fit.Wider, y => y < 0 ? y / fit.Longer : y); Lay(sheet, files[2], paint.Guard ?? made.OfGuard.Colour, false, axis, SmithSwords.Joint, 240, 160, x => Math.Abs(x) <= SmithSwords.Sleeve ? x : Math.Sign(x) * (SmithSwords.Sleeve + (Math.Abs(x) - SmithSwords.Sleeve) / fit.GuardWider), y => y);
        });
    }
    /// <summary>Armour: the artist drew its parts on one sheet, each in its place. Only the metal takes the colour; leather, cloth and wood stay.</summary>
    private static string? Make(SmithArmour.Work work)
    {
        var size = SmithArmour.SheetOf(work.Thing); var layers = SmithArmour.Layers(work).ToList();
        return Keep(work.Word, size.Width, size.Height, 2, [.. layers.Select(l => l.File)], (sheet, files) =>
        {
            for (var i = 0; i < files.Length; i++) Lay(sheet, size.Width, size.Height, files[i], work.Pieces[layers[i].Piece].Ingots > 0 ? work.MetalOf(layers[i].Piece).Colour : null, false, 0, 0, 0, 0, x => x, y => y);
        });
    }
    /// <summary>The finished sheet shrunk and written as a file; one that is there already is not made again.</summary>
    private static string? Keep(string name, int w, int h, int by, string[] parts, Action<float[], string[]> lay)
    {
        try
        {
            string[] files = [.. parts.Select(id => Path.Combine(AppContext.BaseDirectory, "asset-packs", "smith-v1", id + ".png"))];
            var stamp = files.Aggregate(3L, (sum, f) => sum * 31 + File.GetLastWriteTimeUtc(f).Ticks + new FileInfo(f).Length); var folder = Path.Combine(Path.GetTempPath(), "TheEnd", "smith-things"); var target = Path.Combine(folder, $"{name}-{stamp:x}.png");
            if (File.Exists(target)) return target;
            var sheet = new float[w * h * 4]; lay(sheet, files);
            int sw = w / by, sh = h / by; var small = new byte[sw * sh * 4];
            for (var y = 0; y < sh; y++)
                for (var x = 0; x < sw; x++)
                {
                    float b = 0, g = 0, r = 0, a = 0; for (var j = 0; j < by; j++) for (var i = 0; i < by; i++) { var at = ((y * by + j) * w + x * by + i) * 4; b += sheet[at]; g += sheet[at + 1]; r += sheet[at + 2]; a += sheet[at + 3]; }
                    if (a <= 0) continue; var to = (y * sw + x) * 4; small[to] = (byte)(b / a * 255 + .5f); small[to + 1] = (byte)(g / a * 255 + .5f); small[to + 2] = (byte)(r / a * 255 + .5f); small[to + 3] = (byte)(a / (by * by) * 255 + .5f);
                }
            Directory.CreateDirectory(folder); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(sw, sh, 96, 96, PixelFormats.Bgra32, null, small, sw * 4)));
            var part = target + "." + Guid.NewGuid().ToString("n"); using (var stream = File.Create(part)) encoder.Save(stream); File.Move(part, target, true); return target;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException or ArgumentException) { return null; }
    }
    /// <summary>
    /// A blade and a guard are painted by their grey metal, the gold stays; a hilt by its winding, the metal of the pommel stays. Dark lines stay dark, for the
    /// colour goes by the light of each point. The same sum as paintPart in Asset Composer (src/lib/smithSword.ts).
    /// </summary>
    private static void Colour(byte[] pixels, bool hilt, string colour)
    {
        var tone = Convert.FromHexString(colour); var count = pixels.Length / 4; var share = new float[count]; int coloured = 0, seen = 0;
        for (var i = 0; i < count; i++)
        {
            var at = i * 4; if (pixels[at + 3] < 8) continue; float top = Math.Max(pixels[at], Math.Max(pixels[at + 1], pixels[at + 2])), low = Math.Min(pixels[at], Math.Min(pixels[at + 1], pixels[at + 2]));
            share[i] = Math.Clamp(((top > 0 ? (top - low) / top : 0) - .12f) / .16f, 0, 1); if (top > 50) { seen++; if (share[i] > .5f) coloured++; }
        }
        var byColour = hilt && coloured > seen * .4; double sum = 0, weight = 0; float Light(int at) => pixels[at + 2] * .3f + pixels[at + 1] * .59f + pixels[at] * .11f; // A hilt of grey scales is painted by its grey.
        for (var i = 0; i < count; i++) { if (pixels[i * 4 + 3] == 0) continue; if (!byColour) share[i] = 1 - share[i]; var l = Light(i * 4); if (l > 40) { sum += l * share[i]; weight += share[i]; } }
        var mean = weight > 0 ? (float)(sum / weight) : 128;
        for (var i = 0; i < count; i++)
        {
            var at = i * 4; var w = share[i]; if (w <= 0 || pixels[at + 3] == 0) continue; var l = Light(at) / mean;
            for (var c = 0; c < 3; c++) { float t = tone[2 - c], v = l <= 1 ? t * l : t + (255 - t) * Math.Min(1, (l - 1) * .8f); pixels[at + c] = (byte)Math.Clamp(pixels[at + c] * (1 - w) + v * w + .5f, 0, 255); }
        }
    }
    /// <summary>
    /// One part over what lies there, its joint (jx, jy of its own picture) on the joint of the sheet. AcrossOf and downOf tell, for a distance from the joint on
    /// the sheet, the distance in the part's picture: so it is stretched. Colours are kept multiplied by their cover, 0 to 1.
    /// </summary>
    private static void Lay(float[] sheet, string file, string? colour, bool hilt, int left, int top, int jx, int jy, Func<double, double> acrossOf, Func<double, double> downOf) => Lay(sheet, SmithSwords.Width, SmithSwords.Height, file, colour, hilt, left, top, jx, jy, acrossOf, downOf);
    private static void Lay(float[] sheet, int wide, int tall, string file, string? colour, bool hilt, int left, int top, int jx, int jy, Func<double, double> acrossOf, Func<double, double> downOf)
    {
        using var stream = File.OpenRead(file); BitmapSource picture = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        if (picture.Format != PixelFormats.Bgra32) picture = new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0);
        int w = picture.PixelWidth, h = picture.PixelHeight; var pixels = new byte[w * h * 4]; picture.CopyPixels(new Int32Rect(0, 0, w, h), pixels, w * 4, 0); if (colour is not null) Colour(pixels, hilt, colour);
        var columns = Enumerable.Range(0, wide).Select(x => acrossOf(x - left) + jx).ToArray(); Span<float> sum = stackalloc float[4];
        for (var y = 0; y < tall; y++)
        {
            var v = downOf(y - top) + jy; if (v < 0 || v > h - 1) continue; var v0 = (int)v; var fv = (float)(v - v0); var v1 = Math.Min(v0 + 1, h - 1);
            for (var x = 0; x < wide; x++)
            {
                var u = columns[x]; if (u < 0 || u > w - 1) continue; var u0 = (int)u; var fu = (float)(u - u0); var u1 = Math.Min(u0 + 1, w - 1); sum.Clear();
                Add(sum, (v0 * w + u0) * 4, (1 - fu) * (1 - fv)); Add(sum, (v0 * w + u1) * 4, fu * (1 - fv)); Add(sum, (v1 * w + u0) * 4, (1 - fu) * fv); Add(sum, (v1 * w + u1) * 4, fu * fv);
                if (sum[3] <= 0) continue; var to = (y * wide + x) * 4; for (var c = 0; c < 4; c++) sheet[to + c] = sum[c] + sheet[to + c] * (1 - sum[3]);
            }
        }
        void Add(Span<float> into, int from, float share) { if (share <= 0 || pixels[from + 3] == 0) return; var a = pixels[from + 3] / 255f * share; for (var c = 0; c < 3; c++) into[c] += pixels[from + c] / 255f * a; into[3] += a; }
    }
}
