using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.EditorHost;

/// <summary>
/// Cuts and downsizes still frames off the UI thread and keeps them on disk. A 9 MB painted
/// PNG is decoded once; every later editor start reads a small cached file.
/// </summary>
public sealed class SpriteStills : ISpriteStills
{
    private readonly string cacheRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TheEnd", "cache", "stills-v1");
    private readonly SemaphoreSlim decoders = new(2, 2);
    private readonly Dictionary<string, Task<byte[]>> running = [];
    private readonly object gate = new();

    public Task<byte[]> StillAsync(string file, int x, int y, int width, int height, int maxSize, CancellationToken cancellation = default)
    {
        var info = new FileInfo(file);
        if (!info.Exists) throw new FileNotFoundException("Исходный PNG не найден.", file);
        if (width < 1 || height < 1 || maxSize is < 16 or > 8192) throw new InvalidDataException("Некорректный кадр.");
        var key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{info.FullName.ToLowerInvariant()}|{info.Length}|{info.LastWriteTimeUtc.Ticks}|{x},{y},{width},{height}|{maxSize}")));
        var cached = Path.Combine(cacheRoot, key[..2], key + ".png");
        lock (gate)
        {
            if (running.TryGetValue(key, out var pending)) return pending;
            var task = Task.Run(async () =>
            {
                if (File.Exists(cached)) return await File.ReadAllBytesAsync(cached, cancellation);
                await decoders.WaitAsync(cancellation);
                try
                {
                    var png = Render(info.FullName, x, y, width, height, maxSize);
                    Directory.CreateDirectory(Path.GetDirectoryName(cached)!);
                    AtomicJsonFile.WriteBytes(cached, png);
                    return png;
                }
                finally { decoders.Release(); }
            }, cancellation);
            running[key] = task;
            task.ContinueWith(_ => { lock (gate) running.Remove(key); }, TaskScheduler.Default);
            return task;
        }
    }

    private static byte[] Render(string file, int x, int y, int width, int height, int maxSize)
    {
        using var stream = File.OpenRead(file);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
        BitmapSource frame = decoder.Frames[0];
        var rect = new Int32Rect(Math.Clamp(x, 0, frame.PixelWidth - 1), Math.Clamp(y, 0, frame.PixelHeight - 1), 0, 0);
        rect.Width = Math.Clamp(width, 1, frame.PixelWidth - rect.X); rect.Height = Math.Clamp(height, 1, frame.PixelHeight - rect.Y);
        BitmapSource result = rect.X == 0 && rect.Y == 0 && rect.Width == frame.PixelWidth && rect.Height == frame.PixelHeight ? frame : new CroppedBitmap(frame, rect);
        var scale = Math.Min(1.0, (double)maxSize / Math.Max(rect.Width, rect.Height));
        if (scale < 1)
        {
            var scaled = new TransformedBitmap(result, new ScaleTransform(scale, scale));
            RenderOptions.SetBitmapScalingMode(scaled, BitmapScalingMode.HighQuality);
            result = scaled;
        }
        if (result.Format != PixelFormats.Bgra32) result = new FormatConvertedBitmap(result, PixelFormats.Bgra32, null, 0);
        result.Freeze();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(result));
        using var output = new MemoryStream(); encoder.Save(output); return output.ToArray();
    }
}
