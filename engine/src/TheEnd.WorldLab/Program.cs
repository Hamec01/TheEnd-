using System.Windows;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TheEnd.WorldLab;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        var app = new Application();
        var window = new WorldWindow();
        if (args.Length == 2 && args[0] == "--render-preview")
        {
            var root = (FrameworkElement)window.Content;
            root.Measure(new Size(1250, 800)); root.Arrange(new Rect(0, 0, 1250, 800)); root.UpdateLayout();
            var bitmap = new RenderTargetBitmap(1250, 800, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(root);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = File.Create(args[1])) encoder.Save(stream);
            window.Close();
            return;
        }
        app.Run(window);
    }
}
