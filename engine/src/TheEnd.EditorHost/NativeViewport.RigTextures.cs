using System.Buffers;
using System.Collections.Concurrent;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Runtime.Library;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;

namespace TheEnd.EditorHost;

/// <summary>
/// The characters' pictures. A sheet of heads is 6720 × 5760, 155 MB unpacked: read in one go inside a frame it stops the game for a second or
/// two. It is unpacked on a worker in bands, and each frame hands the graphics card a few megabytes, until the picture is whole.
/// </summary>
public sealed partial class NativeViewport
{
    private const int BandBytes = 4 << 20;
    private const double UploadMsPerFrame = 2;
    private sealed record RigBand(string? PackageId, string Path, int Width, int Height, int Top, int Rows, byte[] Pixels, bool Last);
    private readonly ConcurrentQueue<RigBand> rigBands = new();
    /// <summary>How many unpacked bands may wait: the memory of a weak machine, not of the whole sheet.</summary>
    private readonly SemaphoreSlim rigBandRoom = new(6, 6);
    /// <summary>One sheet at a time.</summary>
    private readonly SemaphoreSlim rigDecoding = new(1, 1);
    private readonly Dictionary<string, Texture2D> rigUploading = [];
    private readonly Dictionary<string, (XPoint Grip, float Top, float OtherHand)> grips = [];

    private async Task LoadRigTexture(PlayAttachment attachment, string path, string? packageId)
    {
        // Where a fist closes on each weapon of this picture is found here too: asking the graphics card for the pixels back would stall the first blow.
        var weapons = rig is { } loaded ? loaded.Modules.Values.Where(m => m.Category != "shield" && m.Slot is "token_main" or "token_off" && loaded.AtlasFile(m.Atlas) == path).ToList() : [];
        if (rig?.Modules.GetValueOrDefault(path) is { Slot: "token_main" } forged) weapons.Add(forged);
        await rigDecoding.WaitAsync();
        try
        {
            if (rigPackageId != packageId || (SmithSwords.Forged(path) ? await Task.Run(() => SmithPictures.FileOf(path)) : attachment.Sessions.RigFile(attachment.Package, path)) is not { } file) return;
            await Task.Run(async () =>
            {
                using var stream = File.OpenRead(file);
                BitmapSource frame = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
                if (frame.Format != System.Windows.Media.PixelFormats.Bgra32) frame = new FormatConvertedBitmap(frame, System.Windows.Media.PixelFormats.Bgra32, null, 0);
                frame.Freeze();
                var found = new List<(string Id, (XPoint, float, float) Grip)>(); var strung = new List<(string Id, BowCell Cell)>();
                foreach (var weapon in weapons)
                {
                    int w = weapon.Rect[2], h = weapon.Rect[3]; var pixels = new byte[w * h * 4];
                    frame.CopyPixels(new Int32Rect(weapon.Rect[0], weapon.Rect[1], w, h), pixels, w * 4, 0);
                    var grip = GripIn(pixels, w, h); if (SmithSwords.SecondHand(weapon) is { } second) grip.Item3 = second; found.Add((weapon.Id, grip));
                    if (IsBow(attachment.Project, weapon.Id) && Unstring(pixels, w, h) is { } cell) strung.Add((weapon.Id, cell));
                }
                await Dispatcher.BeginInvoke(() => { if (rigPackageId != packageId) return; foreach (var (id, grip) in found) grips[id] = grip; foreach (var (id, cell) in strung) KeepBow(id, cell); });
                int width = frame.PixelWidth, height = frame.PixelHeight, rows = Math.Max(1, BandBytes / (width * 4));
                for (var top = 0; top < height; top += rows)
                {
                    while (!await rigBandRoom.WaitAsync(500)) if (rigPackageId != packageId || play is null) return; // The game ended: nobody takes the bands.
                    var count = Math.Min(rows, height - top); var band = ArrayPool<byte>.Shared.Rent(width * count * 4);
                    frame.CopyPixels(new Int32Rect(0, top, width, count), band, width * 4, 0);
                    for (var i = 0; i < width * count * 4; i += 4)
                        if (band[i + 3] == 0) band[i] = band[i + 1] = band[i + 2] = 0; else (band[i], band[i + 2]) = (band[i + 2], band[i]);
                    rigBands.Enqueue(new(packageId, path, width, height, top, count, band, top + count >= height));
                }
            });
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or NotSupportedException or ArgumentException or UnauthorizedAccessException) { }
        finally
        {
            rigDecoding.Release();
            if (play is null) rigTexturesLoading.Remove(path); // Given up with the game: asked for again in the next one.
        }
    }

    /// <summary>Hands the graphics card what is unpacked, a little each frame.</summary>
    private void UploadRigBands()
    {
        var began = System.Diagnostics.Stopwatch.GetTimestamp();
        while (System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds < UploadMsPerFrame && rigBands.TryDequeue(out var band))
        {
            try
            {
                if (band.PackageId != rigPackageId || device is null || device.IsDisposed) continue;
                if (!rigUploading.TryGetValue(band.Path, out var texture))
                {
                    if (band.Top > 0) continue;
                    rigUploading[band.Path] = texture = new(device, band.Width, band.Height);
                }
                texture.SetData(0, new XRectangle(0, band.Top, band.Width, band.Rows), band.Pixels, 0, band.Width * band.Rows * 4);
                if (band.Last) { rigUploading.Remove(band.Path); rigTextures[band.Path] = texture; }
            }
            finally { ArrayPool<byte>.Shared.Return(band.Pixels); rigBandRoom.Release(); }
        }
    }

    /// <summary>
    /// Where a weapon's picture is held, in pixels of its cell: the middle of the handle near its lower end (the grip), the top of the drawn
    /// weapon, and where a second hand goes. Found from the picture itself, once per module: the packs' attachment points sit beside the
    /// handle for many axes, so they cannot say where a fist closes.
    /// </summary>
    private static (XPoint Grip, float Top, float OtherHand) GripIn(byte[] pixels, int w, int h)
    {
        bool Solid(int x, int y) => pixels[(y * w + x) * 4 + 3] > 100;
        int top = 0, bottom = h - 1;
        while (top < h - 1 && !Enumerable.Range(0, w).Any(x => Solid(x, top))) top++;
        while (bottom > top && !Enumerable.Range(0, w).Any(x => Solid(x, bottom))) bottom--;
        // The handle is the narrow part at the bottom: the fist closes a little above its end, round the middle of what is drawn there.
        float Middle(int y)
        {
            // The widest piece in this row is the handle: a sabre's guard runs beside it as a thin bow, with air between.
            int from = 0, wide = 0, start = -1;
            for (var x = 0; x <= w; x++)
                if (x < w && Solid(x, y)) { if (start < 0) start = x; }
                else if (start >= 0) { if (x - start > wide) (from, wide) = (start, x - start); start = -1; }
            return wide == 0 ? w / 2f : from + (wide - 1) / 2f;
        }
        var height = bottom - top;
        var gripY = bottom - height * .1f;
        return (new XPoint(Middle((int)gripY), gripY), top, bottom - height * .28f);
    }
    private (XPoint Grip, float Top, float OtherHand) GripOf(RigModule weapon) =>
        grips.TryGetValue(weapon.Id, out var known) ? known : (new XPoint(weapon.Rect[2] / 2f, weapon.Rect[3] * .9f), 0, weapon.Rect[3] * .72f);
}
