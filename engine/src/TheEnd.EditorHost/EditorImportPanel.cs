using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace TheEnd.EditorHost;

/// <summary>A drawing or a Composer package from disk, without the browser: look at it first, then import and place. A bad file is a message, never a crash.</summary>
public sealed class ImportPanel : ContentControl
{
    private readonly EditorSession session;
    private readonly TextBox path = new();
    private readonly Image picture = new() { Height = 140, Stretch = Stretch.Uniform, Margin = new Thickness(0, 4, 0, 4) };
    private readonly TextBlock info = Ui.Label("Выберите PNG или ZIP-пакет Composer.", true, 11);
    private readonly ComboBox kind = new() { ItemsSource = new[] { "Объект", "Здание", "Дерево", "Проходимое" }, SelectedIndex = 0 };
    private readonly (FrameworkElement Element, TextBox Box) width = Ui.Number("Ширина, м (0 — по масштабу)", 0);
    private readonly StackPanel imported = new();
    private bool busy;
    public ImportPanel(EditorSession session)
    {
        this.session = session;
        System.Windows.Automation.AutomationProperties.SetName(path, "Файл для импорта");
        System.Windows.Automation.AutomationProperties.SetName(kind, "Вид импорта");
        var stack = new StackPanel();
        stack.Children.Add(Ui.Title("Импорт"));
        stack.Children.Add(path);
        stack.Children.Add(Ui.Row(Ui.Button("Выбрать файл…", Browse), Ui.Button("Посмотреть файл", () => _ = Look())));
        stack.Children.Add(picture);
        stack.Children.Add(info);
        stack.Children.Add(Ui.Row(Ui.Label("Вид "), kind));
        stack.Children.Add(width.Element);
        stack.Children.Add(Ui.Button("Импортировать и взять в кисть", () => _ = Import()));
        stack.Children.Add(Ui.Title("Импортировано в проект"));
        stack.Children.Add(imported);
        Content = Ui.Scroll(stack);
        session.ProjectChanged += Fill;
        Fill();
    }
    private void Fill()
    {
        imported.Children.Clear();
        foreach (var receipt in session.Project?.ComposerImports ?? [])
            imported.Children.Add(Ui.Button($"В кисть: {receipt.SourceAssetId} · версия {receipt.ImportRevision}", () => session.StartPlacingImport(receipt.Id, Category(), Ui.Read(width.Box, 0)), $"{receipt.SourceProjectId} · {receipt.SourceKind} · {receipt.SourceRevision} · {receipt.PackageSha256[..12]}"));
    }
    private string Category() => kind.SelectedIndex switch { 1 => "building", 2 => "trees", 3 => "surface", _ => "object" };
    private void Browse()
    {
        var dialog = new OpenFileDialog { Filter = "Рисунок или пакет Composer|*.png;*.zip|Все файлы|*.*" };
        if (dialog.ShowDialog() == true) { path.Text = dialog.FileName; _ = Look(); }
    }
    private async Task Look()
    {
        var file = path.Text.Trim();
        picture.Source = null; info.Text = "Читаю файл…";
        try
        {
            var look = await Task.Run(() => session.LookAtFile(file)); // Off the window's thread: a big package must not freeze the editor.
            using var stream = new MemoryStream(look.Picture);
            var bitmap = new BitmapImage(); bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad; bitmap.StreamSource = stream; bitmap.EndInit(); bitmap.Freeze();
            picture.Source = bitmap;
            info.Text = $"{look.Name} · {look.Description} · на карте {look.WidthMetres:0.##} × {look.HeightMetres:0.##} м";
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException or ArgumentException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException) { info.Text = "⚠ Файл не подходит: " + e.Message; }
    }
    private async Task Import()
    {
        if (busy) return;
        busy = true; info.Text = "Импорт…";
        try { info.Text = await session.ImportFile(path.Text.Trim(), Category(), Ui.Read(width.Box, 0)); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException or ArgumentException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException) { info.Text = "⚠ Не импортировано: " + e.Message; }
        finally { busy = false; }
    }
}
