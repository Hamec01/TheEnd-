using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AvalonDock;
using AvalonDock.Layout;
using AvalonDock.Layout.Serialization;
using AvalonDock.Themes;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.EditorHost;

public sealed record StartupReport(bool Ready, string Stage, int Completed, int Total, int PendingSprites, string? Error);

/// <summary>
/// Native editor: Unreal-style docking around the MonoGame map. Every panel is C#/WPF and
/// talks to the same <see cref="EditorSession"/>. The layout is saved; Windows menu restores closed panels.
/// </summary>
public sealed class EditorShell : Window
{
    private readonly TerrainPanel terrainPanel;
    public NativeViewport Viewport { get; }
    public StartupReport StartupStatus => new(true, "Готово", 0, 0, Viewport.PendingTextures, null);
    private readonly EditorSession session;
    private readonly DockingManager dock = new() { Theme = new Vs2013DarkTheme() };
    private readonly Dictionary<string, (string Title, object Content)> panels = [];
    private readonly Dictionary<string, LayoutAnchorable> anchorables = [];
    private readonly TextBlock status = new() { Text = "Готово.", Foreground = Ui.Muted };
    private readonly ToggleButton[] gizmoButtons = new ToggleButton[3];
    private readonly PlayPanel playPanel;
    private readonly DispatcherTimer external = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private readonly string webRoot;
    private WebView2? contentWeb;
    private static readonly string LayoutPath = Path.Combine(Environment.GetEnvironmentVariable("THEEND_SETTINGS_ROOT") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TheEnd"), "editor-layout-v1.xml");

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    /// <summary>Checks run while the author works: their window stands past the right edge of every screen, without a taskbar button, and takes no focus. It keeps drawing, and the real mouse and wheel cannot reach it.</summary>
    private void StayBehindIfAsked()
    {
        if (Environment.GetEnvironmentVariable("THEEND_QUIET_WINDOW") != "1") return;
        // A maximized window cannot be shown without activating it, so this one is simply as large as the screen.
        ShowActivated = false; ShowInTaskbar = false; WindowState = WindowState.Normal; WindowStartupLocation = WindowStartupLocation.Manual;
        Left = SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth + 100; Top = SystemParameters.WorkArea.Top; Width = SystemParameters.WorkArea.Width; Height = SystemParameters.WorkArea.Height;
        void Behind() => SetWindowPos(new System.Windows.Interop.WindowInteropHelper(this).Handle, new IntPtr(1), 0, 0, 0, 0, 0x0002 | 0x0001 | 0x0010); // HWND_BOTTOM, SWP_NOSIZE, SWP_NOMOVE, SWP_NOACTIVATE
        SourceInitialized += (_, _) => Behind();
        Loaded += (_, _) => Behind();
        ContentRendered += (_, _) => Behind();
    }
    /// <summary>Asset Composer docked in the editor (optional module).</summary>
    public ComposerPanel Composer { get; }
    public EditorShell(EditorSession session, SpriteStills stills, string webRoot, string? report)
    {
        Ui.Menus(dock.Resources); // the dock theme would otherwise draw its own panel menus light
        this.session = session; this.webRoot = webRoot;
        Title = "THE END · Редактор мира"; Width = 1600; Height = 960; MinWidth = 1100; MinHeight = 650;
        Background = Ui.Background; Foreground = Ui.Text; WindowState = WindowState.Maximized;
        Viewport = new NativeViewport(webRoot, report, stills);
        Viewport.SetCoverLibrary(session.Library);
        Viewport.SetTerrainLibrary(session.Library.Root); // ground tiles of the terrain pack, decoded off the window thread
        InspectorPanel.LawLookup = LawEntry;

        var scene = new ScenePanel(session); Scene = scene;
        scene.FocusRequested += id => { session.OpenPlaceOf(id); Viewport.FocusObject(id); };
        playPanel = new PlayPanel(session, Viewport);
        Register("library", "Библиотека", new LibraryPanel(session));
        Register("brush", "Кисть", new BrushPanel(session));
        terrainPanel = new TerrainPanel(Viewport, session); Register("terrain", "Ландшафт", terrainPanel);
        Register("scene", "Сцена", scene);
        Register("inspector", "Инспектор", new InspectorPanel(session));
        Register("project", "Проект", new ProjectPanel(session));
        Register("characters", "Персонажи", new CharactersPanel(session));
        Register("dialogues", "Диалоги", new DialoguesPanel(session));
        Register("social", "Поселения и спавн", new SettlementsAndSpawnsPanel(session, Viewport));
        Register("items", "Предметы", new ItemsPanel(session));
        Register("quests", "Квесты", new QuestsPanel(session));
        Register("zones", "Зоны", new ZonesPanel(session, Viewport));
        Register("habitats", "Ареал животного мира", habitatsPanel = new(session, Viewport, SetHabitatMode)); terrainPanel.BrushOn += () => { if (Viewport.HabitatMode) SetHabitatMode(false); if (Viewport.WallMode) SetWallMode(false); };
        Register("walls", "Стены", wallsPanel = new(session, Viewport, SetWallMode));
        Register("composites", "Составные", new CompositePanel(session));
        Register("variations", "Вариации", new VariationPanel(session));
        Register("history", "История", new HistoryPanel(session));
        Register("import", "Импорт", new ImportPanel(session));
        Register("settings", "Настройки", new EditorSettingsPanel(session, [.. LayoutPresets.Keys], UserLayouts, ApplyLayout, SaveUserLayout, RemoveUserLayout));
        session.KeysChanged += () => { foreach (var (item, command) in menuGestures) item.InputGestureText = session.Keys.Keys(command); };
        Register("play", "Игра", playPanel);
        Register("content", "Контент (веб, временно)", new Border { Background = Ui.Background, Child = Ui.Label("Загрузка…", true) });
        Composer = new ComposerPanel(session, WebEnvironment, OpenComposer);
        Register("composer", "Asset Composer", Composer);
        Composer.Exported += id => { session.LibraryUpdated(id); status.Text = "Экспорт Composer в Библиотеке."; };
        session.OpenInComposerRequested += id => { Show("composer"); Composer.OpenAsset(id); };

        var root = new DockPanel();
        var menu = BuildMenu(); DockPanel.SetDock(menu, Dock.Top); root.Children.Add(menu);
        var tools = BuildToolbar(); DockPanel.SetDock(tools, Dock.Top); root.Children.Add(tools);
        var trail = new Border { Child = RegionForms.Trail(session) }; DockPanel.SetDock(trail, Dock.Top); root.Children.Add(trail);
        var bar = new StatusBar(); bar.Items.Add(status); DockPanel.SetDock(bar, Dock.Bottom); root.Children.Add(bar);
        chrome = [menu, tools, trail, bar]; root.ClipToBounds = true;
        root.Children.Add(dock);
        Content = root;
        if (!LoadLayout()) DefaultLayout();

        session.Status += text => status.Text = text;
        session.ProjectChanged += RefreshMap;
        session.ProjectChanged += () => Viewport.SetZones(session.Project?.Zones ?? []);
        session.ProjectChanged += () => Viewport.SetHabitats(session.Project?.Habitats ?? []);
        session.ProjectChanged += () => { Viewport.SetWalls(session.Project?.Walls ?? []); Viewport.SetOnWall(session.Project is { } p ? [.. p.Placements.Where(x => x.Overrides?.OnWall == true).Select(x => x.Id)] : []); };
        session.ZoneSelectionChanged += () => Viewport.SelectZone(session.SelectedZoneId);
        session.ProjectChanged += () => Viewport.SetSpawnSources(session.Project?.SpawnSources ?? []);
        session.SpawnSourceSelectionChanged += () => Viewport.SelectSpawnSource(session.SelectedSpawnSourceId);
        session.FocusRequested += FocusTarget;
        session.PlaceChanged += () => Viewport.SetPlace(session.Project, session.Room);
        void PushRegions() { Viewport.SetRegions(session.Project?.Id, session.Project?.MapRegions ?? [], session.Region, session.RegionsShown, session.BordersEdited); if (regionButton is not null) regionButton.IsChecked = session.RegionsShown; }
        session.RegionsChanged += PushRegions; session.ProjectChanged += PushRegions;
        Viewport.RegionClicked += id => Dispatcher.BeginInvoke(() => session.OpenRegion(id));
        Viewport.RegionsEdited += (next, done) => session.SaveRegions(next, done);
        Viewport.RegionsClosed += () => Dispatcher.BeginInvoke(() => session.ShowRegions(false));
        Viewport.RegionLeft += () => status.Text = $"Это за границей области «{session.Region?.Name}», там всё защищено. Назад — кнопками над картой.";
        session.DoorMarkRequested += id => { session.SetBrush(null); Viewport.MarkDoor(id); };
        Viewport.DoorMarked += (id, from, to) => session.DoorDrawn(id, from.X, from.Y, to.X, to.Y);
        Viewport.DoorOpened += id => session.OpenPlace(id);
        Viewport.Selection = session.Selection;
        Viewport.GroupOf = session.GroupOf;
        Viewport.GroupsOf = session.GroupsOf;
        session.RevealInLibrary += _ => Show("library", activate: false);
        session.BrushChanged += brush => { Viewport.SetBrush(brush, session.BrushSettings); if (brush?.Any(item => item.DefinitionId is null && item.Kind != "spawn") == true) { Show("brush", activate: false); brushRaised = true; } else if (brush is null && brushRaised) { brushRaised = false; Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () => { if (session.Brush is null && Anchorable("inspector").Parent is not null) { Show("inspector"); Viewport.FocusMap(); } }); } }; // The brush put away, the properties come back to the front. Placing a character keeps its form in view.
        WireViewport();
        KeyDown += WindowKeyDown;
        external.Tick += (_, _) => WatchExternalEdits(); external.Start();
        Loaded += async (_, _) =>
        {
            try { session.OpenLastOrFirst(); } catch (Exception e) when (e is IOException or InvalidDataException) { status.Text = "Проект не открыт: " + e.Message; }
            await StartContentWeb();
        };
        // Edits are written behind the author's back: what is wrong there must be seen, and the window does not go before the last one is on disk.
        session.Repository.SaveTrouble += (text, another) => Dispatcher.BeginInvoke(() => { session.TellSaveTrouble(text); if (another) session.Reload(); });
        session.Repository.SaveRecovered += () => Dispatcher.BeginInvoke(() => session.Say("Записано на диск."));
        Closing += (_, e) =>
        {
            while (true)
                try { session.Repository.Flush(); return; }
                catch (IOException error)
                {
                    var answer = MessageBox.Show(this, $"Последние правки ещё не на диске: {error.Message}\n\nДа — попробовать ещё раз. Нет — закрыть и потерять их. Отмена — вернуться в редактор.", "THE END", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);
                    if (answer == MessageBoxResult.No) return;
                    if (answer != MessageBoxResult.Yes) { e.Cancel = true; return; }
                    Thread.Sleep(1200); // the writer tries once a second
                }
        };
        StayBehindIfAsked();
        Closing += (_, e) => { if (!e.Cancel) { LeavePlayView(); SaveLayout(); } }; // Hidden panels must not be remembered as the author's layout.
        PreviewKeyDown += (_, e) =>
        {
            // The same keys while the keyboard is in the game panel; an open list keeps its own Esc.
            if (!Viewport.Playing || e.OriginalSource is ComboBox or ComboBoxItem) return;
            if (e.Key == Key.Escape)
            {
                if (conversation?.IsOpen == true && session.PlaySessionId is { } sid)
                {
                    // Whatever the window shows: a conversation, an event or the trader's goods.
                    foreach (var close in new[] { "closeDialogue", "closeInteraction", "closeShop" })
                        try { session.Sessions.Input(sid, new PlayerInput { Type = close }); } catch (Exception) { }
                    e.Handled = true;
                    return;
                }
                if (Viewport.PlayerWindow is not null) { PlayerWindows().Toggle(""); e.Handled = true; return; }
                playPanel.Stop();
                e.Handled = true;
            }
            else if (e.Key == Key.Tab) { TogglePlayPanel(); e.Handled = true; }
        };
        Closing += (_, e) => { if (!e.Cancel) { fromTitle = false; title?.Close(); } };
        Closed += (_, _) => { external.Stop(); playPanel.Stop(); contentWeb?.Dispose(); Viewport.Dispose(); if (composerProcess is { HasExited: false } started) started.Kill(entireProcessTree: true); };
    }

    private void Register(string id, string title, object content) => panels[id] = (title, content);

    // ---------- Layout ----------
    private LayoutAnchorable Anchorable(string id)
    {
        if (anchorables.TryGetValue(id, out var existing)) return existing;
        var (title, content) = panels[id];
        var anchorable = new LayoutAnchorable { ContentId = id, Title = title, Content = content, CanClose = false, CanHide = true };
        anchorables[id] = anchorable; return anchorable;
    }
    private LayoutAnchorablePane Pane(params string[] ids)
    {
        var pane = new LayoutAnchorablePane();
        foreach (var id in ids) pane.Children.Add(Anchorable(id));
        return pane;
    }
    /// <summary>Library/Terrain + Scene left, map centre, Inspector/Brush + Project/Content right, Play bottom.</summary>
    private void DefaultLayout()
    {
        anchorables.Clear();
        var left = new LayoutAnchorablePaneGroup { Orientation = Orientation.Vertical, DockWidth = new GridLength(360) };
        left.Children.Add(Pane("library", "terrain", "habitats", "walls")); left.Children.Add(Pane("scene"));
        var right = new LayoutAnchorablePaneGroup { Orientation = Orientation.Vertical, DockWidth = new GridLength(380) };
        right.Children.Add(Pane("inspector", "brush", "zones")); right.Children.Add(Pane("characters", "items", "quests", "composites", "variations", "import", "project", "content", "history", "settings"));
        var map = new LayoutDocumentPane(new LayoutDocument { ContentId = "map", Title = "Карта", Content = Viewport, CanClose = false, CanFloat = false });
        var middle = new LayoutPanel { Orientation = Orientation.Horizontal }; middle.Children.Add(left); middle.Children.Add(map); middle.Children.Add(right);
        var bottom = Pane("play"); bottom.DockHeight = new GridLength(230);
        var rootPanel = new LayoutPanel { Orientation = Orientation.Vertical }; rootPanel.Children.Add(middle); rootPanel.Children.Add(bottom);
        dock.Layout = new LayoutRoot { RootPanel = rootPanel };
    }
    private bool LoadLayout() => LoadLayout(LayoutPath);
    private bool LoadLayout(string path)
    {
        if (!File.Exists(path)) return false;
        try
        {
            var serializer = new XmlLayoutSerializer(dock);
            serializer.LayoutSerializationCallback += (_, e) =>
            {
                if (e.Model.ContentId == "map") { e.Content = Viewport; return; }
                if (e.Model.ContentId is { } id && panels.TryGetValue(id, out var panel)) { e.Content = panel.Content; if (e.Model is LayoutAnchorable a) anchorables[id] = a; }
                else e.Cancel = true;
            };
            serializer.Deserialize(path);
            BringFloatingBack();
            // Panels added in newer builds appear docked on the right.
            // Composer is the exception: it is heavy and waits for the Windows menu or the Library.
            foreach (var id in panels.Keys.Where(id => !anchorables.ContainsKey(id) && id != "composer")) Show(id, activate: false);
            return dock.Layout.Descendents().OfType<LayoutDocument>().Any(d => d.ContentId == "map");
        }
        catch (Exception) { anchorables.Clear(); return false; } // a broken or old layout file must never stop the editor: fall back to the default
    }
    private void SaveLayout()
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(LayoutPath)!); new XmlLayoutSerializer(dock).Serialize(LayoutPath); }
        catch (Exception e) when (e is IOException or InvalidOperationException or UnauthorizedAccessException) { }
    }
    private void ResetLayout()
    {
        ReleasePanels();
        DefaultLayout(); status.Text = "Раскладка сброшена.";
    }
    /// <summary>Hides a panel, as its × does; the Windows menu brings it back.</summary>
    public void HidePanel(string id) { if (anchorables.TryGetValue(id, out var anchorable) && !anchorable.IsHidden) anchorable.Hide(); }
    /// <summary>What a panel looks like now, for checks: the window need not be on the screen.</summary>
    public byte[] PanelPicture(string id)
    {
        if (Anchorable(id).Content is not FrameworkElement { ActualWidth: >= 1, ActualHeight: >= 1 } panel) return [];
        var picture = new System.Windows.Media.Imaging.RenderTargetBitmap((int)panel.ActualWidth, (int)panel.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); picture.Render(panel);
        var png = new System.Windows.Media.Imaging.PngBitmapEncoder(); png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(picture)); using var bytes = new MemoryStream(); png.Save(bytes); return bytes.ToArray();
    }
    /// <summary>The brush panel came up by itself with a brush, so it goes back by itself too.</summary>
    private bool brushRaised;
    /// <summary>Shows a panel: restores it if hidden, docks it on the right if it was never placed.</summary>
    public void Show(string id, bool activate = true)
    {
        var anchorable = Anchorable(id);
        if (anchorable.IsHidden) anchorable.Show();
        // A ready-made layout keeps the other panels hidden without a place of their own: there is nowhere to go back to, so one is found below.
        if (anchorable.IsHidden) dock.Layout.Hidden.Remove(anchorable);
        if (anchorable.Parent is null)
        {
            // Forms are long: a new panel goes beside the tall side panels, not into a low strip at the bottom.
            // Composer needs room: its own wide pane right of the map. The map stays on screen (hiding the MonoGame view stalls it).
            // A saved layout may hold the map inside a document group: the row is the first horizontal panel above it.
            if (id == "composer" && dock.Layout.Descendents().OfType<LayoutDocumentPane>().FirstOrDefault(p => p.Children.Any(c => c.ContentId == "map")) is { } documents)
            {
                ILayoutElement child = documents; var parent = documents.Parent;
                while (parent is not null && parent is not LayoutPanel { Orientation: Orientation.Horizontal }) { child = (ILayoutElement)parent; parent = parent.Parent; }
                if (parent is LayoutPanel row && child is ILayoutPanelElement element)
                {
                    var wide = new LayoutAnchorablePane { DockWidth = new GridLength(900) };
                    wide.Children.Add(anchorable);
                    row.Children.Insert(row.Children.IndexOf(element) + 1, wide);
                }
            }
            // The land of animals is painted like the ground: beside its panel.
            if (id is "habitats" or "walls") dock.Layout.Descendents().OfType<LayoutAnchorablePane>().FirstOrDefault(p => p.Children.Any(c => c.ContentId == "terrain"))?.Children.Add(anchorable);
            if (anchorable.Parent is null)
            {
                var panes = dock.Layout.Descendents().OfType<LayoutAnchorablePane>().ToList();
                var target = panes.FirstOrDefault(p => p.Children.Any(c => c.ContentId is "inspector" or "brush")) ?? panes.FirstOrDefault(p => p.Children.Any(c => c.ContentId == "project"));
                if (target is null)
                {
                    // Only the map is left: the panel stands on its right.
                    target = new LayoutAnchorablePane { DockWidth = new GridLength(380) };
                    var row = dock.Layout.Descendents().OfType<LayoutPanel>().LastOrDefault(p => p.Orientation == Orientation.Horizontal && p.Descendents().OfType<LayoutDocument>().Any(d => d.ContentId == "map"));
                    if (row is null && dock.Layout.RootPanel is { } whole) { row = new LayoutPanel { Orientation = Orientation.Horizontal }; dock.Layout.RootPanel = row; row.Children.Add(whole); }
                    row!.Children.Add(target);
                }
                target.Children.Add(anchorable);
            }
        }
        anchorable.IsSelected = true; if (activate) anchorable.IsActive = true;
    }

    // ---------- Menu and toolbar ----------
    private Menu BuildMenu()
    {
        var menu = new Menu { Padding = new Thickness(2) };
        MenuItem Item(string header, Action action, string? gesture = null)
        {
            var item = new MenuItem { Header = header, InputGestureText = gesture ?? "", Foreground = Ui.Text, Background = Ui.Panel };
            if (gesture is not null && KeyMap.Commands.FirstOrDefault(c => c.DefaultKeys == gesture) is { } known) { item.InputGestureText = session.Keys.Keys(known.Id); menuGestures.Add((item, known.Id)); }
            item.Click += (_, _) => action(); return item;
        }
        MenuItem Top(string header, params object[] items)
        {
            var top = new MenuItem { Header = header, Foreground = Ui.Text };
            foreach (var item in items) top.Items.Add(item);
            return top;
        }
        menu.Items.Add(Top("Файл", Item("Проект и новый мир…", () => Show("project")), Item("Сохранить", session.Save, "Ctrl+S"), new Separator(), Item("Выход", Close, "Alt+F4")));
        menu.Items.Add(Top("Правка", Item("Отменить", session.Undo, "Ctrl+Z"), Item("Повторить", session.Redo, "Ctrl+Y"), new Separator(),
            Item("Сгруппировать", session.GroupSelection, "Ctrl+G"), Item("Разгруппировать", session.UngroupSelection, "Ctrl+Shift+G"),
            Item("Копировать", session.CopySelection, "Ctrl+C"), Item("Вырезать", session.CutSelection, "Ctrl+X"), Item("Вставить", () => session.Paste(), "Ctrl+V"),
            Item("Дублировать", session.DuplicateSelected, "Ctrl+D"), Item("Удалить", session.DeleteSelected, "Del"), Item("Снять кисть", () => session.SetBrush(null), "Esc / ПКМ")));
        var windows = Top("Окна");
        foreach (var (id, panel) in panels) windows.Items.Add(Item(panel.Title, () => Show(id)));
        windows.Items.Add(new Separator());
        windows.Items.Add(Item("Asset Composer через node (запасной путь, окно)", OpenComposer));
        foreach (var name in LayoutPresets.Keys) windows.Items.Add(Item("Раскладка «" + name + "»", () => ApplyLayout(name)));
        windows.Items.Add(Item("Сбросить раскладку", ResetLayout));
        menu.Items.Add(windows);
        menu.Items.Add(Top("Игра", Item("Главный экран", OpenTitle), Item("▶ Играть", () => _ = playPanel.Start(), "F5"), Item("■ Стоп", playPanel.Stop, "Shift+F5")));
        menu.Items.Add(Top("Справка", Item("Горячие клавиши", ShowHotkeys, "F1")));
        return menu;
    }
    private ToolBar BuildToolbar()
    {
        var bar = new ToolBar { Padding = new Thickness(4, 2, 4, 2) };
        ToggleButton Gizmo(int index, string text, string mode, string tip)
        {
            var button = new ToggleButton { Content = text, ToolTip = tip, IsChecked = mode == "move", Margin = new Thickness(2), Padding = new Thickness(8, 3, 8, 3), Foreground = Ui.Text };
            button.Click += (_, _) => SetGizmo(mode);
            gizmoButtons[index] = button; return button;
        }
        bar.Items.Add(Gizmo(0, "✥ Двигать (W)", "move", "Перетаскивание объекта"));
        bar.Items.Add(Gizmo(1, "⟳ Вращать (E)", "rotate", "Розовая ручка поворота"));
        bar.Items.Add(Gizmo(2, "⤢ Масштаб (R)", "scale", "Угловая ручка размера"));
        var showColliders = new ToggleButton { Content = "▦ Коллизии", ToolTip = "Показать коллизии всех объектов: красные блокируют, серые проходимы", Margin = new Thickness(2), Padding = new Thickness(8, 3, 8, 3), Foreground = Ui.Text };
        showColliders.Click += (_, _) => Viewport.ShowColliders = showColliders.IsChecked == true;
        colliderButton = new ToggleButton { Content = "✎ Коллизия (C)", ToolTip = "Править коллизию выбранного объекта на карте: тянуть внутри — сдвиг, угол — размер", Margin = new Thickness(2), Padding = new Thickness(8, 3, 8, 3), Foreground = Ui.Text };
        colliderButton.Click += (_, _) => SetColliderMode(colliderButton.IsChecked == true);
        zoneButton = new ToggleButton { Content = "⬡ Зоны (Z)", ToolTip = "Разметка зон: рисовать и править зоны на карте", Margin = new Thickness(2), Padding = new Thickness(8, 3, 8, 3), Foreground = Ui.Text };
        zoneButton.Click += (_, _) => SetZoneMode(zoneButton.IsChecked == true);
        habitatButton = new ToggleButton { Content = "🐾 Животный мир", ToolTip = "Режим «Ареал животного мира»: рисовать кистью, где звери живут и где появляются", Margin = new Thickness(2), Padding = new Thickness(8, 3, 8, 3), Foreground = Ui.Text };
        habitatButton.Click += (_, _) => SetHabitatMode(habitatButton.IsChecked == true);
        wallButton = new ToggleButton { Content = "🧱 Стены", ToolTip = "Кисть стен: вести мышью, и забор встаёт сам", Margin = new Thickness(2), Padding = new Thickness(8, 3, 8, 3), Foreground = Ui.Text };
        wallButton.Click += (_, _) => SetWallMode(wallButton.IsChecked == true);
        regionButton = new ToggleButton { Content = "🗺 Области", ToolTip = "Показать части материка: клик открывает одну, остальное скрыто и защищено", Margin = new Thickness(2), Padding = new Thickness(8, 3, 8, 3), Foreground = Ui.Text };
        regionButton.Click += (_, _) => session.ShowRegions(regionButton.IsChecked == true);
        // Free placement by default; the grid is a switch, its steps are game metres and degrees at any zoom.
        var snapButton = new ToggleButton { Content = "⊞ Привязка", ToolTip = "Привязка к сетке и углу. Шаг в метрах и градусах, не зависит от масштаба карты", IsChecked = session.Snap.On, Margin = new Thickness(2), Padding = new Thickness(8, 3, 8, 3), Foreground = Ui.Text };
        var steps = new[] { .25, .5, 1, 2, 5, 10 }; var angles = new[] { 5.0, 15, 30, 45, 90 };
        var stepBox = new ComboBox { ItemsSource = steps.Select(s => $"{s:0.##} м").ToList(), SelectedIndex = Math.Max(0, Array.IndexOf(steps, session.Snap.Step)), Width = 70, Margin = new Thickness(2) };
        var angleBox = new ComboBox { ItemsSource = angles.Select(a => $"{a:0}°").ToList(), SelectedIndex = Math.Max(0, Array.IndexOf(angles, session.Snap.Angle)), Width = 60, Margin = new Thickness(2) };
        System.Windows.Automation.AutomationProperties.SetName(stepBox, "Шаг сетки"); System.Windows.Automation.AutomationProperties.SetName(angleBox, "Шаг угла");
        void PushSnap() { var s = session.Snap; Viewport.SetSnap(s.On ? s.Step : 0, s.On ? s.Angle : 0); }
        session.SnapChanged += PushSnap; PushSnap();
        snapButton.Checked += (_, _) => session.SetSnap(session.Snap with { On = true });
        snapButton.Unchecked += (_, _) => session.SetSnap(session.Snap with { On = false });
        stepBox.SelectionChanged += (_, _) => session.SetSnap(session.Snap with { Step = steps[Math.Max(0, stepBox.SelectedIndex)] });
        angleBox.SelectionChanged += (_, _) => session.SetSnap(session.Snap with { Angle = angles[Math.Max(0, angleBox.SelectedIndex)] });
        bar.Items.Add(new Separator()); bar.Items.Add(snapButton); bar.Items.Add(stepBox); bar.Items.Add(angleBox);
        var minimap = new ToggleButton { Content = "▣ Миникарта", ToolTip = "Весь мир в углу карты. Клик по ней переносит камеру", IsChecked = session.Minimap, Margin = new Thickness(2), Padding = new Thickness(8, 3, 8, 3), Foreground = Ui.Text };
        Viewport.ShowMinimap = session.Minimap;
        minimap.Checked += (_, _) => { Viewport.ShowMinimap = true; session.SetMinimap(true); };
        minimap.Unchecked += (_, _) => { Viewport.ShowMinimap = false; session.SetMinimap(false); };
        bar.Items.Add(minimap);
        bar.Items.Add(new Separator()); bar.Items.Add(regionButton); bar.Items.Add(new Separator()); bar.Items.Add(showColliders); bar.Items.Add(colliderButton); bar.Items.Add(zoneButton); bar.Items.Add(habitatButton); bar.Items.Add(wallButton);
        bar.Items.Add(new Separator());
        bar.Items.Add(Ui.Button("↶", session.Undo, "Отменить (Ctrl+Z)")); bar.Items.Add(Ui.Button("↷", session.Redo, "Повторить (Ctrl+Y)"));
        bar.Items.Add(Ui.Button("💾 Сохранить", session.Save, "Ctrl+S"));
        bar.Items.Add(new Separator());
        bar.Items.Add(Ui.Button("⌖ К объектам", Viewport.FrameContent, "Показать все объекты мира"));
        bar.Items.Add(Ui.Button("▢ Вся карта", Viewport.ResetCamera, "Показать карту целиком"));
        bar.Items.Add(Ui.Button("Главный экран", OpenTitle, "Меню игры, каким его увидит игрок"));
        bar.Items.Add(Ui.Button("▶ Играть", () => _ = playPanel.Start(), "F5"));
        bar.Items.Add(Ui.Button("■ Стоп", playPanel.Stop, "Shift+F5"));
        return bar;
    }
    private ToggleButton? regionButton, colliderButton, zoneButton, habitatButton, wallButton; private HabitatsPanel habitatsPanel = null!; private WallsPanel wallsPanel = null!;
    private void SetWallMode(bool on)
    {
        if (on) { if (Viewport.HabitatMode) SetHabitatMode(false); if (Viewport.ZoneMode) SetZoneMode(false); if (Viewport.ColliderMode) SetColliderMode(false); session.SetBrush(null); terrainPanel.StopBrush(); }
        Viewport.WallMode = on; if (wallButton is not null) wallButton.IsChecked = on; wallsPanel.Refresh();
        if (on) { Show("walls"); status.Text = "Стены: вести левой кнопкой — стена, правой — стереть, тянуть кружок — подвинуть угол. Esc — выйти."; }
        else status.Text = "Кисть стен выключена.";
    }
    private void SetHabitatMode(bool on)
    {
        if (on) { if (Viewport.WallMode) SetWallMode(false); if (Viewport.ZoneMode) SetZoneMode(false); if (Viewport.ColliderMode) SetColliderMode(false); session.SetBrush(null); terrainPanel.StopBrush(); }
        Viewport.HabitatMode = on; if (habitatButton is not null) habitatButton.IsChecked = on; habitatsPanel.Refresh();
        if (on) { Show("habitats"); status.Text = "Ареал животного мира: левая кнопка рисует, правая стирает. Esc — выйти."; }
        else status.Text = "Режим «Ареал животного мира» выключен.";
    }
    private void SetZoneMode(bool on)
    {
        if (on && Viewport.HabitatMode) SetHabitatMode(false); if (on && Viewport.WallMode) SetWallMode(false);
        Viewport.ZoneMode = on; if (zoneButton is not null) zoneButton.IsChecked = on;
        if (on) { Show("zones"); status.Text = "Зоны: клик — выбрать, тянуть — двигать, жёлтые ручки — размер. Новая зона — кнопками в панели «Зоны». Z — выйти."; }
        else status.Text = "Режим зон выключен.";
    }
    // ---------- The game on the whole window ----------
    private UIElement[] chrome = [];
    private List<LayoutAnchorable>? openBeforePlay, selectedBeforePlay;
    private void EnterPlayView()
    {
        if (openBeforePlay is not null) return;
        Title = "▶ ИГРА · " + Title;
        // In tab order, and hidden from the last: each panel remembers its index, so the tabs come back in the same order.
        openBeforePlay = [.. dock.Layout.Descendents().OfType<LayoutAnchorable>().Where(a => !a.IsHidden)];
        selectedBeforePlay = [.. openBeforePlay.Where(a => a.IsSelected)];
        foreach (var panel in Enumerable.Reverse(openBeforePlay)) panel.Hide();
        foreach (var part in chrome) part.Visibility = Visibility.Collapsed;
        Dispatcher.BeginInvoke(() =>
        {
            if (openBeforePlay is null) return;
            // The map's tab header and the borders of its pane go off the edges.
            var at = Viewport.TranslatePoint(new Point(0, 0), dock);
            dock.Margin = new Thickness(-at.X, -at.Y, at.X + Viewport.ActualWidth - dock.ActualWidth, at.Y + Viewport.ActualHeight - dock.ActualHeight);
            Viewport.FocusMap();
            ShowPlayEvent("hint", "Esc — выйти из игры · Tab — панель игры");
        }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }
    private void LeavePlayView()
    {
        if (openBeforePlay is not { } open) return;
        openBeforePlay = null; banner.IsOpen = false; dock.Margin = new Thickness(0);
        Title = Title.Replace("▶ ИГРА · ", "");
        foreach (var part in chrome) part.Visibility = Visibility.Visible;
        foreach (var panel in anchorables.Values.Except(open)) if (!panel.IsHidden && panel.Parent is not null) panel.Hide(); // Opened with Tab during the game.
        foreach (var panel in open) if (panel.IsHidden) panel.Show();
        foreach (var panel in selectedBeforePlay ?? []) panel.IsSelected = true;
    }
    private void TogglePlayPanel()
    {
        if (!Viewport.Playing) return;
        var panel = Anchorable("play");
        if (panel.IsHidden || panel.Parent is null) Show("play", activate: false); else panel.Hide();
        Viewport.FocusMap();
    }

    // ---------- The main screen ----------
    private TitleScreen? title; private bool fromTitle;
    /// <summary>What the main screen shows and plays, for checks.</summary>
    public object TitleState => new { open = title is not null, picture = title?.PictureId, music = title?.Playing };
    public byte[]? TitlePhoto()
    {
        if (title?.Content is not FrameworkElement whole || whole.ActualWidth < 1) return null;
        var photo = new System.Windows.Media.Imaging.RenderTargetBitmap((int)whole.ActualWidth, (int)whole.ActualHeight, 96, 96, PixelFormats.Pbgra32); photo.Render(whole);
        var png = new System.Windows.Media.Imaging.PngBitmapEncoder(); png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(photo)); using var bytes = new MemoryStream(); png.Save(bytes); return bytes.ToArray();
    }
    /// <summary>A game begun from the main screen returns to it; one begun with F5 returns to the editor.</summary>
    public void OpenTitle()
    {
        if (title is not null) { title.Activate(); return; }
        if (Viewport.Playing) { fromTitle = true; playPanel.Stop(); return; }
        title = new TitleScreen(session, async () =>
        {
            string? said = null; void Hear(string text) => said = text;
            session.Status += Hear; try { await playPanel.Start(); } finally { session.Status -= Hear; }
            if (session.PlaySessionId is null) return said ?? "мир не открыт.";
            fromTitle = true; return null;
        }) { Owner = this, WindowStartupLocation = WindowStartupLocation.Manual, Left = Left, Top = Top, Width = ActualWidth, Height = ActualHeight, ShowActivated = ShowActivated };
        title.Closed += (_, _) => { title = null; if (Viewport.Playing) Viewport.FocusMap(); };
        // On the whole of the monitor the editor stands on; a window of the checks stays where it is.
        if (ShowActivated) title.SourceInitialized += (sender, _) => ((Window)sender!).WindowState = WindowState.Maximized;
        title.Show();
    }

    private ConversationOverlay? conversation;
    private ConversationOverlay Conversation() => conversation ??= new ConversationOverlay(Viewport,
        input => { if (session.PlaySessionId is { } id) { try { session.Sessions.Input(id, input); } catch (Exception e) when (e is InvalidDataException or KeyNotFoundException) { session.Say(e.Message); } } },
        Viewport.FocusMap, Viewport.ItemPictures, Viewport.PortraitOf);
    private PlayerWindows? playerWindows;
    private PlayerWindows PlayerWindows() => playerWindows ??= new PlayerWindows(Viewport, session,
        input => { if (session.PlaySessionId is { } id) { try { session.Sessions.Input(id, input); } catch (Exception e) when (e is InvalidDataException or KeyNotFoundException) { session.Say(e.Message); } } });
    private PouchWindow? pouchWindow;
    private PouchWindow PouchWindow() => pouchWindow ??= new PouchWindow(Viewport,
        input => { if (session.PlaySessionId is { } id) { try { session.Sessions.Input(id, input); } catch (Exception e) when (e is InvalidDataException or KeyNotFoundException) { session.Say(e.Message); } } });
    // A popup, because nothing drawn by WPF can lie over the map's own window.
    private readonly System.Windows.Controls.Primitives.Popup banner = new() { Placement = System.Windows.Controls.Primitives.PlacementMode.Relative, AllowsTransparency = true, IsHitTestVisible = false };
    private readonly TextBlock bannerText = new() { Foreground = Ui.Text, FontSize = 15, TextWrapping = TextWrapping.Wrap, MaxWidth = 560, TextAlignment = TextAlignment.Center };
    private readonly System.Windows.Threading.DispatcherTimer bannerTimer = new();
    /// <summary>What just happened in the game, over the map: a line of dialogue or a quest cannot be missed behind another tab.</summary>
    private void ShowPlayEvent(string kind, string text)
    {
        status.Text = text;
        if (banner.Child is null)
        {
            banner.Child = new Border { Background = Ui.Panel, BorderBrush = Ui.Accent, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(14, 8, 14, 8), Child = bannerText };
            banner.PlacementTarget = Viewport;
            bannerTimer.Tick += (_, _) => { bannerTimer.Stop(); banner.IsOpen = false; };
            Deactivated += (_, _) => banner.IsOpen = false; // A popup would otherwise float over other programs.
        }
        if (!IsActive || !Viewport.Playing) return;
        bannerText.Text = text;
        bannerTimer.Stop(); bannerTimer.Interval = TimeSpan.FromSeconds(kind == "dialogue" ? Math.Clamp(text.Length / 15.0, 3, 9) : 3); bannerTimer.Start();
        banner.IsOpen = false;
        banner.Child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        banner.HorizontalOffset = Math.Max(0, (Viewport.ActualWidth - banner.Child.DesiredSize.Width) / 2);
        banner.VerticalOffset = 14;
        banner.IsOpen = true;
    }
    private void FocusTarget(string type, string id)
    {
        if (session.Project is not { } p) return;
        if (type == "zone" && p.Zones.FirstOrDefault(z => z.Id == id) is { } zone)
        {
            var size = zone.Shape switch { "circle" => (zone.Radius ?? 5) * 2, "rect" => Math.Max(zone.Width ?? 10, zone.Depth ?? 10), _ => zone.Points.Count > 0 ? Math.Max(zone.Points.Max(x => x.X) - zone.Points.Min(x => x.X), zone.Points.Max(x => x.Z) - zone.Points.Min(x => x.Z)) : 10 };
            var (cx, cz) = zone.Shape == "polygon" && zone.Points.Count > 0 ? (zone.Points.Average(x => x.X), zone.Points.Average(x => x.Z)) : (zone.X, zone.Z);
            session.OpenRegionOf(cx, cz); Viewport.SelectZone(zone.Id); Viewport.FocusPoint(cx, cz, size); return;
        }
        if (type == "enterZone") { session.SelectZone(id, focus: true); return; }
        if (type == "spawnSource" && p.SpawnSources.FirstOrDefault(s => s.Id == id) is { } sp)
        {
            session.OpenRegionOf(sp.X, sp.Z); Viewport.SelectSpawnSource(sp.Id);
            Viewport.FocusPoint(sp.X, sp.Z, Math.Max(2, sp.Radius * 2));
            return;
        }
        // Characters and arenas are on the map through the placement that links them.
        var placement = type == "inspect" ? p.Placements.FirstOrDefault(x => x.Id == id)
            : p.Placements.FirstOrDefault(x => (x.Overrides?.Links?.DefinitionId ?? p.Prefabs.FirstOrDefault(f => f.Id == x.PrefabId)?.Components.Links?.DefinitionId) == id);
        if (placement is null) { status.Text = type is "collect" or "deliver" or "useItem" ? "Это предмет — его нет на карте как объекта." : "Цель не поставлена на карту."; return; }
        session.OpenPlaceOf(placement.Id); session.Select(placement.Id); Viewport.FocusObject(placement.Id);
    }
    private void Run(string command)
    {
        switch (command)
        {
            case "gizmo.move": SetGizmo("move"); break;
            case "gizmo.rotate": SetGizmo("rotate"); break;
            case "gizmo.scale": SetGizmo("scale"); break;
            case "tool.select": session.SetBrush(null); Viewport.SetTool("select", "grass", 2, 0, 15); status.Text = "Инструмент выбора."; break;
            case "mode.collider": SetColliderMode(!Viewport.ColliderMode); break;
            case "mode.zones": SetZoneMode(!Viewport.ZoneMode); break;
            case "camera.focus": if (session.SelectedId is { } id) Viewport.FocusObject(id); break;
            case "edit.delete": session.DeleteSelected(); break;
            case "edit.duplicate": session.DuplicateSelected(); break;
            case "edit.copy": session.CopySelection(); break;
            case "edit.cut": session.CutSelection(); break;
            case "edit.paste": session.Paste(Viewport.CursorWorld); break;
            case "edit.group": session.GroupSelection(); break;
            case "edit.ungroup": session.UngroupSelection(); break;
            case "edit.undo": session.Undo(); break;
            case "edit.redo" or "edit.redo2": session.Redo(); break;
            case "project.save": session.Save(); break;
            case "play.start": _ = playPanel.Start(); break;
            case "play.stop": playPanel.Stop(); break;
            case "help.keys": ShowHotkeys(); break;
        }
    }
    /// <summary>The keys that work from a panel too. A text field keeps its own Ctrl+Z, Ctrl+Y and typing: it never reaches the world from there.</summary>
    private void WindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Handled) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var command = session.Keys.Find(KeyInterop.VirtualKeyFromKey(key), (Keyboard.Modifiers & ModifierKeys.Control) != 0, (Keyboard.Modifiers & ModifierKeys.Shift) != 0);
        if (command is null || !KeyMap.Global.Contains(command)) return;
        if (command is "edit.undo" or "edit.redo" && Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase) return;
        Run(command); e.Handled = true;
    }
    /// <summary>Diagnostics: the same handler a key on the map reaches, with modifiers that do not depend on the desktop's keyboard.</summary>
    public void PressKey(int key, bool ctrl, bool shift) => Viewport.PressKey(key, ctrl, shift);
    public ScenePanel? Scene { get; private set; }
    /// <summary>Diagnostics: what is selected, as the model holds it.</summary>
    public bool SelectForChecks(IReadOnlyList<string> ids)
    {
        if (ids.Count == 0 || session.Project is not { } project || ids.Any(id => project.Placements.All(p => p.Id != id))) return false;
        session.Selection.Replace(ids, ids[0]); return true;
    }
    public object SelectionState => new { ids = session.Selection.Ids, primary = session.Selection.Primary, gizmo = Viewport.Gizmo };
    private void SetColliderMode(bool on)
    {
        if (on && Viewport.HabitatMode) SetHabitatMode(false); if (on && Viewport.WallMode) SetWallMode(false);
        Viewport.ColliderMode = on; if (colliderButton is not null) colliderButton.IsChecked = on;
        status.Text = on ? "Режим коллизии: выберите объект, тяните внутри красной рамки — сдвиг, жёлтую ручку — размер. C — выйти." : "Режим коллизии выключен.";
    }
    private void SetGizmo(string mode)
    {
        Viewport.SetGizmo(mode);
        string[] modes = ["move", "rotate", "scale"];
        for (var i = 0; i < 3; i++) gizmoButtons[i].IsChecked = modes[i] == Viewport.Gizmo;
        status.Text = mode switch { "rotate" => "Поворот: тяните розовую ручку.", "scale" => "Масштаб: тяните угловую ручку.", _ => "Перемещение: тяните объект." };
    }
    private readonly List<(MenuItem Item, string Command)> menuGestures = [];
    private void ShowHotkeys() => MessageBox.Show(this, string.Join(Environment.NewLine, new[] { "Назначено сейчас (меняется в панели «Настройки»)" }
        .Concat(KeyMap.Commands.Select(c => $"  {session.Keys.Keys(c.Id)} — {c.Title}")).Concat([
        "", "Карта", "  Клик по ассету в Библиотеке — взять в кисть; Ctrl+клик — смешать несколько", "  ЛКМ — поставить · Alt+ЛКМ и вести — рисовать · ПКМ или Esc — снять кисть",
        "  Клик — выбрать · Ctrl+клик — добавить или убрать · протянуть по пустому месту — рамка", "  Группа: клик берёт её целиком, второй клик — один объект",
        "  Колесо — масштаб · Средняя кнопка или Пробел+ЛКМ — двигать камеру",
        "", "Игра", "  ПКМ — идти / подойти / атаковать, по человеку ещё раз — говорить · ЛКМ — рассмотреть · левый Shift (держать) — бежать · левый Ctrl (держать) — красться · пробел — прыжок · V — отскок к курсору · Q W E R A S D F — умения: зажать прицел, отпустить · K — умения и навыки · T — ждать · Z — оружие · X — стоп · Esc — выйти · Tab — панель игры · колесо — масштаб"])), "Горячие клавиши", MessageBoxButton.OK, MessageBoxImage.Information);

    // ---------- Arrangements of panels ----------
    private static readonly Dictionary<string, (string[] LeftTop, string[] LeftBottom, string[] RightTop, string[] RightBottom, string[] Bottom)> LayoutPresets = new()
    {
        ["Стандартная"] = (["library", "terrain", "habitats", "walls"], ["scene"], ["inspector", "brush", "zones"], ["characters", "dialogues", "social", "items", "quests", "composites", "variations", "import", "project", "content", "history", "settings"], ["play"]),
        ["Мир"] = (["library", "terrain", "habitats", "walls"], ["scene"], ["inspector", "brush", "zones"], ["composites", "variations", "social", "project", "settings"], ["play"]),
        ["Геймплей"] = (["scene"], ["play"], ["inspector", "zones", "habitats", "walls"], ["characters", "dialogues", "social", "items", "quests", "settings"], []),
        ["Контент"] = (["characters", "dialogues"], ["items", "social"], ["quests"], ["content", "project", "settings"], []),
        ["Анимация"] = (["library"], ["characters"], ["inspector"], ["items", "settings"], [])
    };
    private static string UserLayoutFolder => Path.Combine(EditorSession.SettingsFolder, "layouts");
    private static string UserLayoutFile(string name) => Path.Combine(UserLayoutFolder, string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)) + ".xml");
    private IReadOnlyList<string> UserLayouts() => Directory.Exists(UserLayoutFolder) ? [.. Directory.GetFiles(UserLayoutFolder, "*.xml").Select(f => Path.GetFileNameWithoutExtension(f)!).Order()] : [];
    private void ReleasePanels()
    {
        foreach (var a in anchorables.Values) a.Content = null;
        foreach (var document in dock.Layout.Descendents().OfType<LayoutDocument>().ToList()) document.Content = null;
        anchorables.Clear();
    }
    private void ApplyLayout(string name)
    {
        if (Viewport.Playing) { status.Text = "Раскладка меняется после игры."; return; }
        if (LayoutPresets.TryGetValue(name, out var preset))
        {
            ReleasePanels();
            LayoutAnchorablePane Group(string[] ids) => Pane(ids);
            var left = new LayoutAnchorablePaneGroup { Orientation = Orientation.Vertical, DockWidth = new GridLength(360) }; left.Children.Add(Group(preset.LeftTop)); left.Children.Add(Group(preset.LeftBottom));
            var right = new LayoutAnchorablePaneGroup { Orientation = Orientation.Vertical, DockWidth = new GridLength(380) }; right.Children.Add(Group(preset.RightTop)); right.Children.Add(Group(preset.RightBottom));
            var map = new LayoutDocumentPane(new LayoutDocument { ContentId = "map", Title = "Карта", Content = Viewport, CanClose = false, CanFloat = false });
            var middle = new LayoutPanel { Orientation = Orientation.Horizontal }; middle.Children.Add(left); middle.Children.Add(map); middle.Children.Add(right);
            var rootPanel = new LayoutPanel { Orientation = Orientation.Vertical }; rootPanel.Children.Add(middle);
            if (preset.Bottom.Length > 0) { var bottom = Group(preset.Bottom); bottom.DockHeight = new GridLength(230); rootPanel.Children.Add(bottom); }
            var root = new LayoutRoot { RootPanel = rootPanel };
            // The other panels stay known as hidden, so a restart does not bring them back; the Windows menu does.
            foreach (var id in panels.Keys.Where(id => !anchorables.ContainsKey(id) && id != "composer")) root.Hidden.Add(Anchorable(id)); // Composer finds its own place when called
            dock.Layout = root;
            status.Text = $"Раскладка «{name}». Остальные панели — в меню «Окна».";
            return;
        }
        var file = UserLayoutFile(name);
        var before = new XmlLayoutSerializer(dock); var backup = Path.GetTempFileName();
        before.Serialize(backup);
        ReleasePanels();
        // A file that cannot be read must not leave the editor without its panels.
        if (LoadLayout(file)) status.Text = $"Раскладка «{name}»."; else { anchorables.Clear(); if (!LoadLayout(backup)) DefaultLayout(); status.Text = $"Раскладку «{name}» не удалось прочитать, оставлена прежняя."; }
        File.Delete(backup);
    }
    private void SaveUserLayout(string name)
    {
        try { Directory.CreateDirectory(UserLayoutFolder); new XmlLayoutSerializer(dock).Serialize(UserLayoutFile(name)); status.Text = $"Раскладка «{name}» сохранена."; }
        catch (Exception e) when (e is IOException or InvalidOperationException or UnauthorizedAccessException) { status.Text = "Раскладка не сохранена: " + e.Message; }
    }
    private void RemoveUserLayout(string name) { try { File.Delete(UserLayoutFile(name)); } catch (IOException) { } }
    /// <summary>A panel in its own window left on a monitor that is gone comes back to the screen.</summary>
    private void BringFloatingBack()
    {
        foreach (var content in dock.Layout.Descendents().OfType<LayoutContent>())
        {
            if (!content.IsFloating && content.FloatingLeft == 0 && content.FloatingTop == 0) continue;
            (content.FloatingLeft, content.FloatingTop) = KeyMap.OnScreen(content.FloatingLeft, content.FloatingTop, Math.Max(100, content.FloatingWidth), Math.Max(100, content.FloatingHeight),
                SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        }
    }

    // ---------- Viewport ----------
    private void WireViewport()
    {
        Viewport.Picked += p => status.Text = $"X={p.X:0.00}  Z={p.Y:0.00}";
        Viewport.MenuRequested += (world, point) => Dispatcher.BeginInvoke(() =>
        {
            if (session.Project is null || Viewport.Playing) return;
            var here = new MenuItem { Header = "▶ Играть отсюда", ToolTip = "Герой начнёт в этом месте. Точка появления в проекте не изменится." };
            here.Click += (_, _) => _ = playPanel.Start((world.X, world.Y));
            var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(Viewport);
            var menu = new ContextMenu { PlacementTarget = Viewport, Placement = System.Windows.Controls.Primitives.PlacementMode.Relative, HorizontalOffset = point.X / dpi.DpiScaleX, VerticalOffset = point.Y / dpi.DpiScaleY };
            menu.Items.Add(here); menu.IsOpen = true;
        });
        Viewport.PlayMessage += text => Dispatcher.BeginInvoke(() => ShowPlayEvent("message", text)); // The status bar is hidden in the game.
        // Never from inside the map's frame callback: opening a window there stops the frames.
        Viewport.PlayEvent += (kind, text) => Dispatcher.BeginInvoke(() => ShowPlayEvent(kind, text));
        playPanel.Started += EnterPlayView;
        EditorSession.ReadPanels(); Viewport.PanelsToggled += () => Dispatcher.BeginInvoke(() => session.SetPanels(TheEnd.Runtime.Gameplay.PlayerHud.Liked with { Bottom = !TheEnd.Runtime.Gameplay.PlayerHud.Liked.Bottom }));
        void Loudness() => (Viewport.SoundVolume, Viewport.MusicVolume) = (session.SoundVolume, session.MusicVolume);
        Loudness(); session.VolumesChanged += Loudness;
        // Buttons of the game's own windows click; those of the editor stay quiet. The game's windows are popups, not windows.
        EventManager.RegisterClassHandler(typeof(System.Windows.Controls.Primitives.ButtonBase), System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler((sender, _) => { if (Viewport.Playing && PresentationSource.FromVisual((Visual)sender) is { RootVisual: not Window }) Viewport.PlaySound("click"); }));
        Viewport.PlayDetached += () => Dispatcher.BeginInvoke(() => { conversation?.Reset(); playerWindows?.Reset(); pouchWindow?.Reset(); LeavePlayView(); if (fromTitle) { fromTitle = false; OpenTitle(); } });
        // Never from inside the map's frame: the state is only handed over, the window is built by the interface thread.
        Viewport.PlayState += (world, project) => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () => { if (!Viewport.Playing) return; Conversation().Update(world, project); PlayerWindows().Update(world, project); PouchWindow().Update(world, project); });
        Viewport.PlayerWindowRequested += id => Dispatcher.BeginInvoke(() => { if (Viewport.Playing) PlayerWindows().Toggle(id); });
        Activated += (_, _) => { if (Viewport.Playing) { conversation?.Activated(); playerWindows?.Activated(); } };
        Deactivated += (_, _) => { if (!Viewport.Playing) { conversation?.Hide(); playerWindows?.Hide(); pouchWindow?.Hide(); } };
        Viewport.PlayExitRequested += () => Dispatcher.BeginInvoke(playPanel.Stop);
        Viewport.PlayPanelRequested += () => Dispatcher.BeginInvoke(TogglePlayPanel);
        Viewport.BrushStamped += session.PlaceStamps;
        Viewport.BrushStrokeFinished += (seed, result) =>
        {
            var notes = new List<string> { $"Штрих: {result.Stamps.Count}, семя {seed}, генератор {SmartBrush.GeneratorVersion}" };
            if (result.Refused > 0) notes.Add($"мест не подошло по расстоянию: {result.Refused}");
            if (result.Forbidden > 0) notes.Add($"мест запрещено правилами: {result.Forbidden}");
            if (result.Limited) notes.Add($"штрих обрезан на пределе {SmartBrush.MaxStamps}");
            status.Text = string.Join(", ", notes) + ".";
        };
        Viewport.BrushCancelled += () => { session.SetBrush(null); status.Text = "Кисть снята."; };
        Viewport.StrokeCommitted += (points, material, radius) =>
        {
            if (session.Project is not { } p) return;
            // Stairs and ramps are set with a click: they find the wall themselves, a second click takes them away.
            if (ClimbKit.Is(material))
            {
                if (points.Count == 0) return; var (put, remove, say) = Viewport.ClickClimb(p.Spaces[0].Id, "terrain-" + Guid.NewGuid().ToString("N"), material, points[0].X, points[0].Y);
                var changes = new List<EditOperation>(); if (remove is not null) changes.Add(EditorSession.Op("terrain.remove") with { TerrainStrokeId = remove }); if (put is not null) changes.Add(EditorSession.Op("terrain.paint") with { TerrainStroke = put });
                if (changes.Count > 0) session.Apply(changes, say); else status.Text = say; return;
            }
            // The material's rules (passability, speed, danger) are written into the stroke by the runtime: Play reads them without the brush.
            session.Apply([EditorSession.Op("terrain.paint") with { TerrainStroke = TerrainMaterials.Stroke("terrain-" + Guid.NewGuid().ToString("N"), p.Spaces[0].Id, material, radius,
                points.Select(x => new WorldPoint { X = x.X, Z = x.Y }), terrainPanel.MountainFor(material)) }], "Мазок поверхности сохранён.");
        };
        Viewport.SelectionTransformed += (change, primary, width, height) =>
        {
            if (change.Mode == "scale") session.TransformSelection(change, primary, width, height); else session.TransformSelection(change);
        };
        Viewport.ColliderEdited += (id, physics) =>
        {
            if (session.Project is not { } project || project.Placements.FirstOrDefault(p => p.Id == id) is not { } placement) return;
            var prefab = placement.PrefabId is null ? null : project.Prefabs.FirstOrDefault(p => p.Id == placement.PrefabId);
            // Shared prefab collider changes every copy of that object (all such houses); an instance override stays local.
            if (prefab is not null && placement.Overrides?.Physics is null)
                session.Apply([EditorSession.Op("prefab.upsert") with { Prefab = prefab with { Components = prefab.Components with { Physics = physics } } }],
                    $"Коллизия изменена для всех «{prefab.Name}» ({project.Placements.Count(p => p.PrefabId == prefab.Id)} шт.).");
            else session.UpdatePlacement(placement with { Overrides = (placement.Overrides ?? new PlacementOverrides()) with { Physics = physics } }, "Коллизия этого объекта изменена.");
        };
        Viewport.WallLeft += () => SetWallMode(false);
        Viewport.HabitatLeft += () => SetHabitatMode(false);
        Viewport.ZoneSelected += id => { session.SelectZone(id); if (id.Length > 0) Show("zones"); };
        Viewport.ZoneEdited += zone => session.Apply([EditorSession.Op("zone.upsert") with { Zone = zone }], $"Зона «{zone.Name}» изменена.");
        Viewport.ZoneDrawn += (shape, centre, width, depth, radius, points) =>
        {
            if (session.Project is not { } p) return;
            var zone = new ZoneDefinition { Id = "zone_" + Guid.NewGuid().ToString("N")[..10], Name = $"Зона {p.Zones.Count + 1}", Type = "location", Shape = shape,
                X = Math.Round(centre.X, 3), Z = Math.Round(centre.Y, 3), Width = shape == "rect" ? Math.Round(width, 3) : null, Depth = shape == "rect" ? Math.Round(depth, 3) : null,
                Radius = shape == "circle" ? Math.Round(radius, 3) : null, Points = points.Select(x => new WorldPoint { X = Math.Round(x.X, 3), Z = Math.Round(x.Y, 3) }).ToList() };
            if (session.Apply([EditorSession.Op("zone.upsert") with { Zone = zone }], $"Создана «{zone.Name}». Настройте её в панели «Зоны».")) { session.SelectZone(zone.Id); Show("zones"); }
        };
        Viewport.SpawnSourceSelected += id => { session.SelectSpawnSource(id); if (id.Length > 0) Show("social"); };
        Viewport.SpawnSourceEdited += sp => session.Apply([EditorSession.Op("spawnSource.upsert") with { SpawnSource = sp }], $"Источник спавна «{sp.Name}» изменён.");
        Viewport.SpawnSourceCreated += sp =>
        {
            if (session.Apply([EditorSession.Op("spawnSource.upsert") with { SpawnSource = sp }], $"Создан источник спавна «{sp.Name}»."))
            {
                session.SelectSpawnSource(sp.Id);
                Show("social");
            }
        };
        Viewport.KeyPressed += (key, ctrl, shift) =>
        {
            var command = session.Keys.Find(key, ctrl, shift);
            if (Viewport.Playing && command is not ("play.start" or "play.stop" or "help.keys")) return; // Editing keys do nothing in the game.
            if (command is not null) Run(command);
        };
    }
    private void RefreshMap()
    {
        if (session.Project is not { } p) return;
        try { var view = SceneStructure.View(p); Viewport.SetClearings(TheEnd.Runtime.Library.CoverField.Clearings(p)); Viewport.SetDrawList(SceneStructure.Apply(TheEnd.Runtime.Library.WorldLawCommand.LayGround(session.Repository.BuildPresentation(p.Id, 0), p, session.Library), view), session.Repository.DirectoryFor(p.Id), view.Hidden); Title = $"THE END · {p.Name} · r{p.Revision}"; }
        catch (Exception e) when (e is IOException or InvalidDataException) { status.Text = "Карта не построена: " + e.Message; }
        Viewport.SetPlace(p, session.Room);
        if (contentWeb?.CoreWebView2 is { } web) web.PostWebMessageAsJson(ContractJson.Write(new { type = "project.changed", projectId = p.Id, revision = p.Revision }));
    }
    private DateTime projectWrite;
    /// <summary>Edits made by the temporary web content panel arrive through files; pick them up.</summary>
    private void WatchExternalEdits()
    {
        if (session.Project is not { } p) return;
        var file = new FileInfo(Path.Combine(session.Repository.DirectoryFor(p.Id), "project.json"));
        if (!file.Exists || file.LastWriteTimeUtc == projectWrite) return;
        projectWrite = file.LastWriteTimeUtc;
        var disk = session.Repository.Open(p.Id).Project;
        if (disk.Revision != p.Revision) session.Reload();
    }
    private LibraryEntry? LawEntry(ProjectDocument project, WorldPlacement placement, PrefabComponents components)
    {
        var entries = session.Library.Index().Entries;
        var assetId = components.Graphics?.AssetId ?? placement.AssetId;
        var found = project.ComposerImports.FirstOrDefault(i => i.AtlasAssetId == assetId) is { } import ? entries.FirstOrDefault(e => e.Id == import.SourceAssetId)
            : placement.PrefabId is { } prefab && prefab.StartsWith("prefab-lib-", StringComparison.Ordinal) ? entries.FirstOrDefault(e => e.Id == prefab["prefab-lib-".Length..]) : null;
        return found is null ? null : ChibiScale.Sized(found, project); // the lawful size is the one this project's chibi table gives
    }

    // ---------- Temporary web panel and Composer ----------
    private CoreWebView2Environment? webEnvironment;
    /// <summary>One browser profile for the web panels. It holds the author's Composer projects (address 127.0.0.1:5175); checks give their own through THEEND_WEBVIEW_ROOT.</summary>
    private async Task<CoreWebView2Environment> WebEnvironment() => webEnvironment ??= await CoreWebView2Environment.CreateAsync(userDataFolder:
        Environment.GetEnvironmentVariable("THEEND_WEBVIEW_ROOT") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TheEnd", "editor-webview"));
    private async Task StartContentWeb()
    {
        if (!File.Exists(Path.Combine(webRoot, "index.html")))
        {
            ((Border)panels["content"].Content).Child = Ui.Label("Веб-панель не собрана. Остальной редактор работает. Сборка: запуск через OPEN WORLD EDITOR.cmd.", true);
            return;
        }
        if (session.Project is not { } p) return;
        try
        {
            contentWeb = new WebView2();
            ((Border)panels["content"].Content).Child = contentWeb;
            await contentWeb.EnsureCoreWebView2Async(await WebEnvironment());
            contentWeb.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            contentWeb.CoreWebView2.NewWindowRequested += (_, e) => e.Handled = true; // no stray Composer popups from this panel
            contentWeb.Source = new Uri($"http://127.0.0.1:5388/admin/project?nativeHost=1&panel=content&project={Uri.EscapeDataString(p.Id)}");
            session.ProjectChanged += () => { if (session.Project is { } now && contentWeb.Source?.Query.Contains(now.Id) != true) contentWeb.Source = new Uri($"http://127.0.0.1:5388/admin/project?nativeHost=1&panel=content&project={Uri.EscapeDataString(now.Id)}"); };
        }
        catch (Exception e) when (e is WebView2RuntimeNotFoundException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        { ((Border)panels["content"].Content).Child = Ui.Label("Веб-панель недоступна: " + e.Message, true); }
    }
    private System.Diagnostics.Process? composerProcess;
    private static async Task<bool> ComposerAnswers()
    {
        using var client = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(1) };
        try { return (await client.GetAsync("http://127.0.0.1:5175/")).IsSuccessStatusCode; }
        catch (Exception e) when (e is System.Net.Http.HttpRequestException or TaskCanceledException) { return false; }
    }
    /// <summary>Composer is an optional module: used when it is there, started on demand, and nothing else in the editor depends on it.</summary>
    private async Task<bool> EnsureComposer()
    {
        if (await ComposerAnswers()) return true;
        var root = TheEnd.Runtime.Library.ComposerPackLibrary.ComposerRoot();
        var vite = Path.Combine(root, "node_modules", "vite", "bin", "vite.js");
        if (!File.Exists(vite)) { status.Text = $"Asset Composer не найден в {root}. Редактор работает с уже экспортированными паками; путь задаёт THEEND_ASSET_COMPOSER_ROOT."; return false; }
        try
        {
            status.Text = "Запуск Asset Composer…";
            composerProcess = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("node") { WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
                ArgumentList = { vite, "--config", Path.Combine(root, "vite.config.ts"), "--host", "127.0.0.1", "--port", "5175", "--strictPort" } });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { status.Text = "Asset Composer не запустился: " + e.Message; return false; }
        for (var i = 0; i < 40; i++)
        {
            if (await ComposerAnswers()) return true;
            await Task.Delay(500);
        }
        status.Text = "Asset Composer не ответил за 20 секунд."; return false;
    }
    private async void OpenComposer()
    {
        try
        {
            if (!await EnsureComposer()) return;
            var view = new WebView2();
            var window = new Window { Owner = this, Title = "THE END · Asset Composer", Content = view, Width = 1400, Height = 900 };
            window.Show();
            await view.EnsureCoreWebView2Async(await WebEnvironment());
            view.Source = new Uri("http://127.0.0.1:5175/");
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException) { status.Text = "Asset Composer не открылся: " + e.Message; }
    }

    /// <summary>Diagnostics/automation: take a library asset into the brush (same path as a click in Библиотека).</summary>
    public async Task<bool> BrushFromLibrary(string entryId)
    {
        if (session.Library.Index().Entries.FirstOrDefault(e => e.Id == entryId) is not { } entry || await session.LibraryBrushItem(entry) is not { } item) return false;
        session.SetBrush([item]); return true;
    }
    /// <summary>Diagnostics/automation: run Play for an existing session in the map.</summary>
    public bool AttachPlay(string sessionId)
    {
        ProjectRepository.CheckId(sessionId);
        GameSave save;
        try { save = session.Sessions.Snapshot(sessionId); } catch (KeyNotFoundException) { return false; }
        var package = session.Sessions.LoadPackage(save.PackageId);
        if (session.Project?.Id != package.Project.Id) session.Open(package.Project.Id);
        Viewport.AttachPlay(sessionId, session.Sessions, package, session.Library);
        return true;
    }

    private sealed class Command(Action action) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => action();
    }
}
