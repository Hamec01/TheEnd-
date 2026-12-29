using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.EditorHost;

/// <summary>
/// Pictures of items for the shop and the bag. A sheet holds many of them and is large: it is read on a worker, once, and only the cells asked
/// for are kept. Until a picture is ready its square is empty; the buttons do not wait for it.
/// </summary>
public sealed class ItemPictures(Func<ItemDefinition, (string File, ItemPicture Picture)?> find)
{
    private readonly Dictionary<string, BitmapSource?> ready = [];
    private readonly Dictionary<string, List<Image>> waiting = [];

    /// <summary>A square with the item in it.</summary>
    public FrameworkElement Of(ItemDefinition item, double size, bool faint = false)
    {
        var frame = new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.FromArgb(70, 0, 0, 0)), Opacity = faint ? .45 : 1,
            VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false
        };
        AutomationProperties.SetName(frame, "Рисунок: " + item.Name);
        if (find(item) is not { } found)
        {
            frame.Child = new TextBlock { Text = item.Kind switch { "consumable" => "🧪", "quest" => "🔑", "weapon" => "⚔", "armor" => "🛡", _ => "📦" }, FontSize = size * .5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            return frame;
        }
        var image = new Image { Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        var room = size * .92;
        if (found.Picture.Slanted)
        {
            var cell = found.Picture.Cell!; var share = (double)cell[2] / cell[3];
            image.Height = room * Math.Sqrt(2) / (1 + share); image.Width = image.Height * share; image.LayoutTransform = new RotateTransform(45);
        }
        else image.MaxWidth = image.MaxHeight = room;
        frame.Child = image;
        var key = found.File + "|" + string.Join(",", found.Picture.Cell ?? []);
        if (ready.TryGetValue(key, out var known)) { image.Source = known; return frame; }
        if (waiting.TryGetValue(key, out var others)) { others.Add(image); return frame; }
        waiting[key] = [image]; Load(key, found.File, found.Picture.Cell);
        return frame;
    }

    /// <summary>The bare picture for the map, which draws by itself; null while it is being read or when there is none (then Missing).</summary>
    public (BitmapSource? Picture, bool Slanted, bool Missing) Bare(ItemDefinition item)
    {
        if (find(item) is not { } found) return (null, false, true);
        var key = found.File + "|" + string.Join(",", found.Picture.Cell ?? []);
        if (ready.TryGetValue(key, out var known)) return (known, found.Picture.Slanted, known is null);
        if (!waiting.ContainsKey(key)) { waiting[key] = []; Load(key, found.File, found.Picture.Cell); }
        return (null, false, false);
    }

    private readonly SemaphoreSlim one = new(1, 1);
    private (string File, BitmapSource Sheet)? open;
    private async void Load(string key, string file, int[]? cell)
    {
        BitmapSource? picture = null;
        await one.WaitAsync();
        try
        {
            // Goods of one sheet come one after another: it is unpacked once for all of them.
            if (open?.File != file) open = (file, await Task.Run(() => Read(file)));
            var sheet = open.Value.Sheet; picture = await Task.Run(() => Cut(sheet, cell));
        }
        catch (Exception e) when (e is IOException or NotSupportedException or ArgumentException or UnauthorizedAccessException or InvalidOperationException) { } // An empty square, the shop still works.
        finally { one.Release(); }
        ready[key] = picture;
        if (waiting.Remove(key, out var images)) foreach (var image in images) image.Source = picture;
        if (waiting.Count == 0) open = null; // Nobody waits: the sheet is not kept.
    }
    private static BitmapSource Read(string file)
    {
        using var stream = File.OpenRead(file);
        BitmapSource sheet = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        if (sheet.Format != PixelFormats.Bgra32) sheet = new FormatConvertedBitmap(sheet, PixelFormats.Bgra32, null, 0);
        sheet.Freeze(); return sheet;
    }
    /// <summary>The cell copied out of its sheet, so the sheet itself can go.</summary>
    private static BitmapSource Cut(BitmapSource sheet, int[]? cell)
    {
        var area = cell is null ? new Int32Rect(0, 0, sheet.PixelWidth, sheet.PixelHeight) : new Int32Rect(cell[0], cell[1], cell[2], cell[3]);
        var pixels = new byte[area.Width * area.Height * 4]; sheet.CopyPixels(area, pixels, area.Width * 4, 0);
        var cut = BitmapSource.Create(area.Width, area.Height, 96, 96, PixelFormats.Bgra32, null, pixels, area.Width * 4); cut.Freeze(); return cut;
    }
}
