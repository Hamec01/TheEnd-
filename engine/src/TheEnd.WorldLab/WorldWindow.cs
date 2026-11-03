using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using TheEnd.Contracts;
using TheEnd.Runtime;

namespace TheEnd.WorldLab;

public sealed class WorldWindow : Window
{
    private WorldScene scene = SceneFiles.CreateDemo();
    private WorldRuntime? runtime;
    private readonly MapView view;
    private readonly WorldArt art;
    private readonly TextBlock status = new() { Margin = new Thickness(14, 8, 14, 8), TextWrapping = TextWrapping.Wrap };
    private readonly Button play = new() { Content = "▶ Играть" };
    private readonly Stack<WorldScene> undo = new();
    private string tool = "Asset";
    private string toolLabel = "Ассет";
    private WorldAssetDefinition selectedAsset = null!;
    private NavigationCell selectedNavigation = NavigationCell.Impassable;
    private bool showNavigation;
    private readonly CheckBox navigationToggle = new() { Content = "Показать проходы", Margin = new Thickness(9), VerticalAlignment = VerticalAlignment.Center };
    private bool propBlocks = true;
    private int brushSize = 1;
    private string? file;
    private bool dirty;
    private bool painting;
    private (int X, int Z)? lastCell;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private double lastTick;

    public WorldWindow()
    {
        art = WorldArt.Load(); WorldArt.ApplyInitialVisuals(scene);
        selectedAsset = art.Library.Assets["terrain_v1_meadow_short"];
        Title = "THE END · World Lab · C#";
        Width = 1250; Height = 840; MinWidth = 900; MinHeight = 600;
        Background = Brush("#111B20"); Foreground = Brush("#E0EAE5");
        FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
        var root = new DockPanel(); Content = root;
        var header = new StackPanel { Background = Brush("#19282C") };
        DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);
        header.Children.Add(new TextBlock { Text = "THE END   /   WORLD LAB", FontSize = 22, FontWeight = FontWeights.Bold, Margin = new Thickness(14, 12, 14, 4) });
        header.Children.Add(new TextBlock { Text = "C# runtime · ассеты Composer · независимая проходимость · прототип 0.2", Margin = new Thickness(14, 0, 14, 12), Foreground = Brush("#9DB4AD") });
        var files = new WrapPanel(); header.Children.Add(files);
        AddButton(files, "Новая карта", () => { if (ConfirmDiscard()) { var fresh = SceneFiles.CreateEmpty(); WorldArt.ApplyInitialVisuals(fresh); Replace(fresh, null); } });
        AddButton(files, "Открыть…", Open);
        AddButton(files, "Импорт старой карты…", ImportLegacy);
        AddButton(files, "Сохранить", () => Save(false));
        AddButton(files, "Сохранить как…", () => Save(true));
        AddButton(files, "↶ Отменить", Undo);
        AddButton(files, "Проверить", () => ReportValidation());
        StyleButton(play); play.Click += (_, _) => TogglePlay(); files.Children.Add(play);
        var tools = new WrapPanel(); header.Children.Add(tools);
        foreach (var (id, label) in new[] { ("Grass", "Земля"), ("Sand", "Песок"), ("Sea", "Море"), ("River", "Река"), ("Tree", "Дерево"), ("Mountain", "Гора"), ("Rock", "Камень"), ("Erase", "Убрать объект"), ("Spawn", "Старт игрока") })
        {
            var selected = id;
            AddButton(tools, label, () => { if (runtime is null) { tool = selected; toolLabel = label; UpdateStatus(); } });
        }
        view = new MapView(() => scene, () => runtime?.Player, art, () => showNavigation);
        var palette = new WrapPanel { Margin = new Thickness(5) }; header.Children.Add(palette);
        var assets = new ComboBox { Width = 235, DisplayMemberPath = "Name", ItemsSource = art.Library.Assets.Values.ToArray(), SelectedItem = selectedAsset, Margin = new Thickness(5) };
        assets.SelectionChanged += (_, _) => { if (runtime is null && assets.SelectedItem is WorldAssetDefinition a) { selectedAsset = a; tool = "Asset"; toolLabel = a.Name; UpdateStatus(); } };
        palette.Children.Add(assets);
        AddButton(palette, "Кисть ассета", () => { if (runtime is null) { tool = "Asset"; toolLabel = selectedAsset.Name; UpdateStatus(); } });
        var block = new CheckBox { Content = "Коллизия объекта", IsChecked = true, Margin = new Thickness(9), VerticalAlignment = VerticalAlignment.Center };
        block.Click += (_, _) => propBlocks = block.IsChecked == true; palette.Children.Add(block);
        var sizes = new ComboBox { Width = 60, ItemsSource = new[] { 1, 3, 5 }, SelectedItem = 1, Margin = new Thickness(5) };
        sizes.SelectionChanged += (_, _) => brushSize = (int)sizes.SelectedItem; palette.Children.Add(sizes);
        var nav = new ComboBox { Width = 225, DisplayMemberPath = "Value", SelectedValuePath = "Key", Margin = new Thickness(5), ItemsSource = new Dictionary<NavigationCell, string>
        {
            [NavigationCell.Automatic] = "Снять локальное правило", [NavigationCell.Walkable] = "Проходимо", [NavigationCell.Impassable] = "Проход запрещён",
            [NavigationCell.Blocked] = "Труднопроходимо (blocked)", [NavigationCell.Water] = "Вода", [NavigationCell.Swamp] = "Болото", [NavigationCell.Sand] = "Песок",
            [NavigationCell.Road] = "Дорога", [NavigationCell.Danger] = "Опасная зона", [NavigationCell.Trigger] = "Триггер"
        }, SelectedValue = selectedNavigation };
        nav.SelectionChanged += (_, _) => { if (runtime is null && nav.SelectedValue is NavigationCell n) { selectedNavigation = n; tool = "Navigation"; toolLabel = "Проходимость: " + n; showNavigation = true; navigationToggle.IsChecked = true; view.InvalidateVisual(); UpdateStatus(); } };
        palette.Children.Add(nav);
        AddButton(palette, "Кисть прохода", () => { if (runtime is null) { tool = "Navigation"; toolLabel = "Проходимость: " + selectedNavigation; showNavigation = true; navigationToggle.IsChecked = true; view.InvalidateVisual(); UpdateStatus(); } });
        navigationToggle.Click += (_, _) => { showNavigation = navigationToggle.IsChecked == true; view.InvalidateVisual(); }; palette.Children.Add(navigationToggle);
        var footer = new StackPanel { Background = Brush("#19282C") };
        DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        footer.Children.Add(status);
        footer.Children.Add(new TextBlock { Text = "ЛКМ / протянуть — рисовать · колесо — масштаб · ПКМ / протянуть — камера · Ctrl+Z — отмена · Ctrl+S — сохранить · WASD / стрелки — ходить · Esc — стоп", Margin = new Thickness(14, 0, 14, 10), Foreground = Brush("#9DB4AD"), TextWrapping = TextWrapping.Wrap });
        root.Children.Add(view);
        view.GroundDown += point =>
        {
            if (runtime is not null) return;
            undo.Push(SceneFiles.Copy(scene));
            while (undo.Count > 50) { var retained = undo.Take(50).Reverse().ToArray(); undo.Clear(); foreach (var item in retained) undo.Push(item); }
            painting = true; lastCell = null; PaintPoint(point);
        };
        view.GroundMove += point => { if (painting && runtime is null) PaintPoint(point); };
        view.StrokeEnd += () => { painting = false; lastCell = null; };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control) { Save(false); e.Handled = true; }
            else if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control) { Undo(); e.Handled = true; }
            else if (e.Key == Key.Escape && runtime is not null) { TogglePlay(); e.Handled = true; }
            else if (runtime is not null && e.Key is Key.Up or Key.Down or Key.Left or Key.Right) e.Handled = true;
        };
        Closing += (_, e) => { if (!ConfirmDiscard()) e.Cancel = true; };
        Closed += (_, _) => timer.Stop();
        timer.Tick += (_, _) => Tick(); timer.Start();
        UpdateStatus();
    }

    private static SolidColorBrush Brush(string color) => new((Color)ColorConverter.ConvertFromString(color));
    private static void StyleButton(Button button)
    {
        button.Margin = new Thickness(5); button.Padding = new Thickness(12, 7, 12, 7);
        button.Background = Brush("#D8E6DC"); button.Foreground = Brush("#12241C"); button.BorderThickness = new Thickness(0);
    }
    private static void AddButton(Panel parent, string label, Action action)
    {
        var button = new Button { Content = label }; StyleButton(button);
        button.Click += (_, _) => action(); parent.Children.Add(button);
    }
    private bool ConfirmDiscard() => !dirty || MessageBox.Show(this, "Есть несохранённые изменения. Продолжить без сохранения?", "THE END", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
    private void Replace(WorldScene replacement, string? path)
    {
        runtime = null; play.Content = "▶ Играть"; scene = replacement; file = path;
        undo.Clear(); dirty = false; painting = false; view.ResetCamera(); UpdateStatus();
    }
    private void Open()
    {
        if (!ConfirmDiscard()) return;
        var dialog = new OpenFileDialog { Filter = "THE END world (*.world.json)|*.world.json|JSON (*.json)|*.json" };
        if (dialog.ShowDialog(this) != true) return;
        try { var loaded = SceneFiles.Load(dialog.FileName); CheckAssetReferences(loaded); Replace(loaded, dialog.FileName); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
        { MessageBox.Show(this, ex.Message, "Не удалось открыть карту"); }
    }
    private void CheckAssetReferences(WorldScene candidate)
    {
        var problems = art.Library.ValidateReferences(candidate);
        if (problems.Count > 0) throw new InvalidDataException(string.Join("\n", problems.Select(p => p.Message)));
    }
    private void ImportLegacy()
    {
        if (!ConfirmDiscard()) return;
        var dialog = new OpenFileDialog { Filter = "World map / content (*.json)|*.json" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var imported = LegacyMapImport.Read(File.ReadAllText(dialog.FileName), dialog.FileName);
            WorldArt.ApplyInitialVisuals(imported); Replace(imported, null); dirty = true;
            UpdateStatus($"Импортировано регионов: {scene.Regions.Count}. Точная сетка сохранена. Зоны и маркеры сохранены в архиве; их runtime ещё переносится.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException or KeyNotFoundException or InvalidOperationException or FormatException)
        { MessageBox.Show(this, ex.Message, "Импорт не применён"); }
    }
    private void Save(bool saveAs)
    {
        var path = file;
        if (path is null || saveAs)
        {
            var dialog = new SaveFileDialog { Filter = "THE END world (*.world.json)|*.world.json", FileName = "my-world.world.json" };
            if (dialog.ShowDialog(this) != true) return;
            path = dialog.FileName;
        }
        try { CheckAssetReferences(scene); SceneFiles.Save(path, scene); file = path; dirty = false; UpdateStatus("Карта сохранена."); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or InvalidDataException)
        { MessageBox.Show(this, ex.Message, "Карта не сохранена"); }
    }
    private void Undo()
    {
        if (runtime is not null || undo.Count == 0) return;
        scene = undo.Pop(); dirty = true; view.InvalidateVisual(); UpdateStatus();
    }
    private void PaintPoint(WorldPoint point)
    {
        if (tool == "Navigation") Paint((int)(point.X / scene.Width * RegionRaster.Resolution), (int)(point.Z / scene.Depth * RegionRaster.Resolution));
        else Paint((int)point.X, (int)point.Z);
    }
    private void Paint(int x, int z)
    {
        if (lastCell == (x, z)) return;
        var start = lastCell ?? (x, z);
        lastCell = (x, z);
        var steps = Math.Max(Math.Abs(x - start.Item1), Math.Abs(z - start.Item2));
        for (var i = 0; i <= steps; i++)
        {
            var fraction = steps == 0 ? 1 : (double)i / steps;
            var cx = (int)Math.Round(start.Item1 + (x - start.Item1) * fraction); var cz = (int)Math.Round(start.Item2 + (z - start.Item2) * fraction);
            if (tool == "Navigation") { WorldPainting.PaintNavigation(scene, cx, cz, brushSize * 8, selectedNavigation); continue; }
            var radius = tool == "Asset" ? brushSize / 2 : 0;
            for (var oz = -radius; oz <= radius; oz++)
                for (var ox = -radius; ox <= radius; ox++)
                    if (cx + ox >= 0 && cz + oz >= 0 && cx + ox < scene.Width && cz + oz < scene.Depth) ApplyTool(cx + ox, cz + oz);
        }
        dirty = true; view.InvalidateVisual(); UpdateStatus();
    }
    private void ApplyTool(int x, int z)
    {
        var point = new WorldPoint(x + .5, z + .5);
        if (tool == "Asset") WorldPainting.PaintAsset(scene, selectedAsset, x, z, propBlocks);
        else if (Enum.TryParse<TerrainKind>(tool, out var terrain)) { scene.Terrain[z * scene.Width + x] = terrain; scene.SurfaceAssets[z * scene.Width + x] = null; }
        else if (tool == "Spawn") scene.Spawn = point;
        else
        {
            scene.Props.RemoveAll(p => (int)p.Position.X == x && (int)p.Position.Z == z);
            if (Enum.TryParse<PropKind>(tool, out var prop))
                scene.Props.Add(new() { Id = Guid.NewGuid().ToString("N"), Kind = prop, Position = point });
        }
    }
    private bool ReportValidation(bool showSuccess = true)
    {
        var problems = SceneValidation.Validate(scene).Concat(art.Library.ValidateReferences(scene)).ToArray();
        if (problems.Length > 0) MessageBox.Show(this, string.Join("\n", problems.Select(p => $"{p.Path}: {p.Message}")), "Проблемы карты");
        else if (showSuccess) UpdateStatus("Проверка структуры и точки старта пройдена.");
        return problems.Length == 0;
    }
    private void TogglePlay()
    {
        if (runtime is null)
        {
            if (!ReportValidation(false)) return;
            runtime = new WorldRuntime(SceneFiles.Copy(scene)); play.Content = "■ Стоп";
        }
        else { runtime = null; play.Content = "▶ Играть"; }
        painting = false; lastTick = clock.Elapsed.TotalSeconds; view.Focus(); view.InvalidateVisual(); UpdateStatus();
    }
    private void Tick()
    {
        var now = clock.Elapsed.TotalSeconds; var elapsed = now - lastTick; lastTick = now;
        if (runtime is null || !IsActive) return;
        var h = (Down(Key.D, Key.Right) ? 1 : 0) - (Down(Key.A, Key.Left) ? 1 : 0);
        var v = (Down(Key.S, Key.Down) ? 1 : 0) - (Down(Key.W, Key.Up) ? 1 : 0);
        runtime.Move(h, v, elapsed); view.InvalidateVisual();
        status.Text = $"PLAY · {runtime.CurrentSurface.Type} · скорость ×{runtime.CurrentSurface.SpeedMultiplier:0.##} · расход ×{runtime.CurrentSurface.StaminaCostMultiplier:0.##} · стоимость пути: {runtime.TravelStaminaCost:0.##}";
    }
    private static bool Down(Key first, Key second) => Keyboard.IsKeyDown(first) || Keyboard.IsKeyDown(second);
    private void UpdateStatus(string? message = null)
    {
        Title = $"THE END · {scene.Name}{(dirty ? " *" : "")} · C# World Lab";
        status.Text = message ?? $"{(runtime is null ? $"РЕДАКТОР · {toolLabel}" : "PLAY")} | {scene.Width} × {scene.Depth} рисунок / 1024² проходы | кисть: {brushSize}{(tool == "Navigation" ? " (×8 точных клеток)" : " клеток")} | {scene.Props.Count} объектов | {file ?? "новая карта"}";
    }
}
