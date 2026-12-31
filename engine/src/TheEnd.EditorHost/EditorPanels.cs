using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

namespace TheEnd.EditorHost;

/// <summary>Library of ready Composer sprites. Click = brush with this asset; Ctrl+click = add to a mixed brush. Previews play here, without starting the game.</summary>
public sealed class LibraryPanel : DockPanel
{
    private readonly EditorSession session;
    private readonly WrapPanel grid = new();
    private readonly TextBox search = new() { Margin = new Thickness(0, 4, 0, 4) };
    private readonly ComboBox packs = new() { Margin = new Thickness(0, 0, 0, 4) };
    private readonly WrapPanel categories = new();
    private readonly StackPanel preview = new() { Margin = new Thickness(8, 4, 8, 6) };
    private readonly DispatcherTimer previewTimer = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private string category = "environment";
    private LibraryEntry? shown;
    private DateTime shownSince;
    private int shownFrame = -1;
    private Image? previewImage;
    private bool previewFlipped;
    private readonly Dictionary<string, ImageSource> thumbnails = [];
    private readonly List<string> mix = [];
    private static readonly Dictionary<string, string> Names = new() { ["environment"] = "Природа", ["building"] = "Здания", ["surface"] = "Поверхности", ["character"] = "Чиби-клипы", ["vfx"] = "Эффекты", ["item"] = "Предметы", [LibraryBrowser.Favorites] = "★ Избранное", [LibraryBrowser.Recent] = "⏱ Недавние" };

    public LibraryPanel(EditorSession session)
    {
        this.session = session; Background = Ui.Background;
        System.Windows.Automation.AutomationProperties.SetName(search, "Библиотека: поиск");
        System.Windows.Automation.AutomationProperties.SetName(packs, "Библиотека: пак");
        var top = new StackPanel { Margin = new Thickness(8, 6, 8, 2) };
        top.Children.Add(categories);
        top.Children.Add(search);
        top.Children.Add(packs);
        top.Children.Add(Ui.Label("Клик — взять в кисть · Ctrl+клик — смешать несколько · ПКМ на карте — снять", true, 11));
        SetDock(top, Dock.Top); Children.Add(top);
        SetDock(preview, Dock.Bottom); Children.Add(preview);
        Children.Add(new ScrollViewer { Content = grid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(6) });
        search.TextChanged += (_, _) => Fill();
        packs.SelectionChanged += (_, _) => Fill();
        session.BrushChanged += brush => { if (brush is null) { mix.Clear(); Fill(); } };
        session.RevealInLibrary += Reveal;
        session.LibraryChanged += id => { thumbnails.Remove(id); packs.Items.Clear(); if (IsLoaded) Reveal(id); };
        previewTimer.Tick += (_, _) => _ = PlayPreview();
        Loaded += (_, _) => { BuildCategories(); Fill(); previewTimer.Start(); };
        Unloaded += (_, _) => previewTimer.Stop();
    }
    private void BuildCategories()
    {
        categories.Children.Clear();
        var index = session.Library.Index();
        void Tab(string key, string text)
        {
            var button = Ui.Button(text, () => { category = key; BuildCategories(); Fill(); });
            button.BorderBrush = key == category ? Ui.Accent : Ui.Border; button.BorderThickness = new Thickness(key == category ? 2 : 1);
            categories.Children.Add(button);
        }
        Tab(LibraryBrowser.Favorites, $"{Names[LibraryBrowser.Favorites]} · {session.Favorites.Count}");
        Tab(LibraryBrowser.Recent, Names[LibraryBrowser.Recent]);
        foreach (var group in index.Entries.GroupBy(e => e.Category).OrderBy(g => g.Key == "environment" ? 0 : g.Key == "building" ? 1 : 2))
            Tab(group.Key, $"{Names.GetValueOrDefault(group.Key, group.Key)} · {group.Count()}");
        // Packs not connected are normal on this machine: one line, the names in its tip. Other problems speak in full.
        var absent = index.Diagnostics.Where(d => d.Code == "library.pack_not_connected").ToList();
        if (absent.Count > 0) { var line = Ui.Label($"Паков не подключено: {absent.Count}", true, 11); line.ToolTip = string.Join(Environment.NewLine, absent.Select(d => d.Message)); categories.Children.Add(line); }
        foreach (var d in index.Diagnostics.Except(absent)) categories.Children.Add(Ui.Label(d.Message, true));
        if (packs.Items.Count == 0)
        {
            packs.Items.Add("Все паки");
            foreach (var pack in index.Entries.Select(e => e.Pack).Distinct().Order()) packs.Items.Add(pack);
            packs.SelectedIndex = 0;
        }
    }
    /// <summary>Size this project gives the asset: metres and chibi heights.</summary>
    private string SizeText(LibraryEntry entry)
    {
        var sized = ChibiScale.Sized(entry, session.Project); var height = sized.Height ?? sized.WorldWidth * sized.Aspect;
        return $"{sized.WorldWidth:0.0} × {height:0.0} м · {height / WorldLaw.ChibiHeight:0.0#} чиби";
    }
    private void Fill()
    {
        grid.Children.Clear();
        var pack = packs.SelectedIndex > 0 ? (string?)packs.SelectedItem : null;
        foreach (var entry in LibraryBrowser.Filter(session.Library.Index().Entries, category, pack, search.Text, session.Favorites, session.Recent))
        {
            var image = new Image { Width = 84, Height = 72, Stretch = Stretch.Uniform };
            var stack = new StackPanel(); stack.Children.Add(image);
            stack.Children.Add(new TextBlock { Text = entry.Name, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Ui.Text, TextAlignment = TextAlignment.Center });
            var problems = LibraryBrowser.Diagnose(entry);
            var tile = new Button { Width = 96, Margin = new Thickness(3, 3, 0, 3), Padding = new Thickness(4), Cursor = Cursors.Hand, Content = stack, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Background = mix.Contains(entry.Id) ? Ui.Selected : Ui.Panel, BorderBrush = problems.Count > 0 ? Brushes.IndianRed : mix.Contains(entry.Id) ? Ui.Accent : Ui.Border, BorderThickness = new Thickness(1),
                ToolTip = $"{entry.Name}\n{entry.Pack} · {entry.Group}\n{SizeText(entry)}{(problems.Count > 0 ? "\n" + string.Join("\n", problems) : "")}" };
            System.Windows.Automation.AutomationProperties.SetName(tile, "Ассет: " + entry.Name);
            tile.Click += async (_, _) => await Choose(entry, (Keyboard.Modifiers & ModifierKeys.Control) != 0);
            var star = new Button { Content = session.Favorites.Contains(entry.Id) ? "★" : "☆", Width = 20, Margin = new Thickness(0, 3, 3, 3), Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Top, Foreground = Ui.Accent, Background = Ui.Panel, BorderThickness = new Thickness(0), ToolTip = "В избранное" };
            System.Windows.Automation.AutomationProperties.SetName(star, "Избранное: " + entry.Name);
            star.Click += (_, _) => { session.ToggleFavorite(entry.Id); BuildCategories(); Fill(); };
            var cell = new StackPanel { Orientation = Orientation.Horizontal }; cell.Children.Add(tile); cell.Children.Add(star);
            grid.Children.Add(cell);
            _ = Thumbnail(entry, image);
        }
    }
    private async Task Thumbnail(LibraryEntry entry, Image image)
    {
        if (thumbnails.TryGetValue(entry.Id, out var cached)) { image.Source = cached; return; }
        try
        {
            var source = session.Library.Find(entry.Id);
            // VFX/clip sheets: show the first frame, not the whole strip.
            var cell = LibraryBrowser.FrameCell(entry, 0, source.X, source.Y, source.Width, source.Height);
            var png = await session.Stills.StillAsync(source.File, cell.X, cell.Y, cell.Width, cell.Height, 160);
            var bitmap = Bitmap(png);
            thumbnails[entry.Id] = bitmap; image.Source = bitmap;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException or KeyNotFoundException or ArgumentException) { }
    }
    private static BitmapImage Bitmap(byte[] png)
    {
        var bitmap = new BitmapImage(); bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad; bitmap.StreamSource = new MemoryStream(png); bitmap.EndInit(); bitmap.Freeze();
        return bitmap;
    }
    private async Task Choose(LibraryEntry entry, bool add)
    {
        ShowPreview(entry);
        if (entry.Category is "vfx" or "character") { session.Say("Эффекты и клипы чиби назначаются в умениях и персонажах, а не ставятся кистью. Здесь их можно посмотреть."); return; }
        try
        {
            if (!add) mix.Clear();
            if (!mix.Contains(entry.Id)) mix.Add(entry.Id);
            var items = new List<BrushItem>();
            foreach (var id in mix)
                if (await session.LibraryBrushItem(session.Library.Index().Entries.First(e => e.Id == id)) is { } item) items.Add(item);
            session.SetBrush(items);
            session.TouchRecent(entry.Id);
            session.Say(items.Count == 1 ? $"Кисть: {items[0].Name}. Клик — поставить, Alt+ведение — рисовать, ПКМ — снять." : $"Кисть-смесь: {string.Join(", ", items.Select(i => i.Name))}.");
            Fill();
        }
        catch (Exception e) when (e is IOException or InvalidDataException or KeyNotFoundException) { session.Say("Ассет не подготовлен: " + e.Message); }
    }
    private void Reveal(string entryId)
    {
        if (session.Library.Index().Entries.FirstOrDefault(e => e.Id == entryId) is not { } entry) { session.Say("Этого ассета нет в подключённых паках: " + entryId); return; }
        category = entry.Category; packs.SelectedIndex = 0; search.Text = entry.Id;
        BuildCategories(); Fill(); ShowPreview(entry);
    }
    private void ShowPreview(LibraryEntry entry)
    {
        shown = entry; shownSince = DateTime.UtcNow; shownFrame = -1; previewFlipped = false;
        preview.Children.Clear();
        previewImage = new Image { Width = 72, Height = 72, Stretch = Stretch.Uniform, RenderTransformOrigin = new Point(.5, .5), Margin = new Thickness(0, 0, 8, 0) };
        var strip = new DockPanel(); DockPanel.SetDock(previewImage, Dock.Left); strip.Children.Add(previewImage);
        var words = new StackPanel(); strip.Children.Add(words);
        preview.Children.Add(strip);
        words.Children.Add(Ui.Label(entry.Name, false));
        words.Children.Add(Ui.Label($"{entry.Pack} · {entry.Group} · {SizeText(entry)}" + (entry.Frames is > 1 ? $" · кадров {entry.Frames}, {entry.Fps ?? 0:0} в секунду" : ""), true, 11));
        if (session.Project is { } project && entry.Category is not ("surface" or "vfx" or "character"))
        {
            // Which height class this asset has here: the brush and «Привести мир к закону» size it by this.
            var classes = ChibiScale.Assignable(project);
            var choice = new ComboBox { Width = 190, HorizontalAlignment = HorizontalAlignment.Left };
            System.Windows.Automation.AutomationProperties.SetName(choice, "Рост: класс ассета");
            choice.Items.Add(ChibiScale.DoorOf(entry, project) is { } door ? $"По двери · {ChibiScale.Door(project) / door:0.0} чиби" : "По закону пака"); foreach (var cls in classes) choice.Items.Add($"{cls.Name} · {cls.Chibi:0.0#} чиби");
            var current = ChibiScale.ClassOf(entry, project);
            choice.SelectedIndex = current is null ? 0 : classes.ToList().FindIndex(c => c.Id == current) + 1;
            choice.SelectionChanged += (_, _) =>
            {
                var picked = choice.SelectedIndex <= 0 ? "" : classes[choice.SelectedIndex - 1].Id;
                if (picked == (current ?? "")) return;
                var classId = picked == (ChibiScale.DefaultClass(entry) ?? "") ? null : picked; // the default needs no record
                session.Apply([EditorSession.Op("scale.set") with { WorldScale = ChibiScale.Assign(project, entry.Id, classId, null, ChibiScale.DoorOf(entry, project)) }],
                    $"«{entry.Name}»: {(picked == "" ? "рост по закону пака" : classes[choice.SelectedIndex - 1].Name.ToLowerInvariant())}. Новые объекты кисти — в этом росте.");
                if (session.Project is { } now) { Fill(); ShowPreview(entry); }
            };
            words.Children.Add(Ui.Row(Ui.Label("Рост:", true, 11), choice));
            // Folded: the door picture is large, the tiles below must stay in view.
            if (entry.Category == "building" || ChibiScale.DoorOf(entry, project) is not null)
                preview.Children.Add(new Expander { Header = "Рост по двери", Foreground = Ui.Text, Content = DoorMark(entry, project), Margin = new Thickness(0, 4, 0, 0) });
        }
        var problems = LibraryBrowser.Diagnose(entry);
        if (problems.Count > 0) words.Children.Add(Ui.Label("⚠ " + string.Join("; ", problems), true, 11));
        words.Children.Add(Ui.Button("Открыть в Composer", () => session.OpenInComposer(entry.Id), "Asset Composer в панели редактора: этот ассет, если он есть в открытом проекте Composer"));
        if (entry.Category == "character") words.Children.Add(Ui.Button("Левый / правый профиль", () => { previewFlipped = !previewFlipped; if (previewImage is { } image) image.RenderTransform = new ScaleTransform(previewFlipped ? -1 : 1, 1); }, "Правый профиль — зеркало левого"));
        _ = PlayPreview();
    }
    /// <summary>
    /// The door mark: the author moves a line to the top of the door on the picture; the house then grows or shrinks
    /// until that door is the table's door height (a little taller than a chibi). One command, one Undo.
    /// </summary>
    private FrameworkElement DoorMark(LibraryEntry entry, ProjectDocument project)
    {
        const double box = 180;
        var marked = ChibiScale.DoorOf(entry, project);
        var picture = new Image { Width = box, Height = box, Stretch = Stretch.Uniform };
        if (previewImage is not null) picture.SetBinding(Image.SourceProperty, new System.Windows.Data.Binding("Source") { Source = previewImage });
        // Where the picture lies inside the square: Uniform keeps its proportion and centres it.
        var drawnHeight = entry.Aspect >= 1 ? box : box * entry.Aspect; var top = (box - drawnHeight) / 2;
        var line = new System.Windows.Shapes.Rectangle { Height = 2, Width = box, Fill = Brushes.OrangeRed, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
        var figure = new Grid { Width = box, Height = box, HorizontalAlignment = HorizontalAlignment.Left, Background = Ui.Field }; figure.Children.Add(picture); figure.Children.Add(line);
        var share = marked ?? .2;
        var note = Ui.Label("", true, 11);
        void Show()
        {
            line.Margin = new Thickness(0, top + drawnHeight * (1 - share) - 1, 0, 0);
            var chibi = ChibiScale.Door(project) / share;
            note.Text = $"Верх двери — {share * 100:0} % высоты картинки. Дом станет {chibi:0.0} чиби ({ChibiScale.Metres(chibi):0.0} м), дверь — {ChibiScale.Door(project):0.0} чиби." + (marked is null ? " Пока не отмечено." : "");
        }
        var slider = new Slider { Minimum = 3, Maximum = 80, Value = share * 100, Width = box, HorizontalAlignment = HorizontalAlignment.Left };
        System.Windows.Automation.AutomationProperties.SetName(slider, "Верх двери, % высоты картинки");
        slider.ValueChanged += (_, _) => { share = Math.Round(slider.Value) / 100; Show(); };
        Show();
        var panel = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        panel.Children.Add(Ui.Label("Рост по двери: подведите красную линию к верху двери (от низа картинки).", true, 11));
        panel.Children.Add(figure); panel.Children.Add(slider); panel.Children.Add(note);
        panel.Children.Add(Ui.Row(
            Ui.Button("Сохранить дверь", () =>
            {
                if (session.Project is not { } now) return;
                var own = now.WorldScale?.Assignments.FirstOrDefault(a => a.LibraryId == entry.Id);
                if (session.Apply([EditorSession.Op("scale.set") with { WorldScale = ChibiScale.Assign(now, entry.Id, own?.ClassId, own?.Chibi, share) }],
                    $"«{entry.Name}»: рост по двери. Новые объекты кисти — в этом росте; уже стоящие — «Привести мир к закону»."))
                { Fill(); ShowPreview(entry); }
            }, "Рост дома из двери; одно «Отменить»"),
            Ui.Button("Снять отметку", () =>
            {
                if (session.Project is not { } now || ChibiScale.DoorOf(entry, now) is null) return;
                var own = now.WorldScale?.Assignments.FirstOrDefault(a => a.LibraryId == entry.Id);
                if (session.Apply([EditorSession.Op("scale.set") with { WorldScale = ChibiScale.Assign(now, entry.Id, own?.ClassId, own?.Chibi, null) }], $"«{entry.Name}»: отметка двери снята."))
                { Fill(); ShowPreview(entry); }
            })));
        return panel;
    }
    private async Task PlayPreview()
    {
        if (shown is not { } entry || previewImage is not { } image || !IsVisible) return;
        var frame = LibraryBrowser.FrameAt(entry, (DateTime.UtcNow - shownSince).TotalSeconds);
        if (frame == shownFrame) return;
        shownFrame = frame;
        try
        {
            var source = session.Library.Find(entry.Id);
            var cell = LibraryBrowser.FrameCell(entry, frame, source.X, source.Y, source.Width, source.Height);
            var png = await session.Stills.StillAsync(source.File, cell.X, cell.Y, cell.Width, cell.Height, 256); // On a worker, through the disk cache: the window never waits for a picture.
            if (ReferenceEquals(entry, shown)) image.Source = Bitmap(png);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException or KeyNotFoundException or ArgumentException) { shown = null; preview.Children.Add(Ui.Label("⚠ Картинка не читается: " + e.Message, true, 11)); }
    }
}

/// <summary>Brush settings for Alt+drag painting, and presets: named mixes with weights, kept in the project.</summary>
public sealed class BrushPanel : ContentControl
{
    private readonly EditorSession session;
    private readonly StackPanel presets = new();
    private string shownPresets = "";
    public BrushPanel(EditorSession session)
    {
        this.session = session;
        var stack = new StackPanel();
        var current = Ui.Label("Кисть не выбрана. Выберите ассет в библиотеке.", true);
        stack.Children.Add(Ui.Title("Кисть объектов"));
        stack.Children.Add(current);
        stack.Children.Add(Ui.Label("Клик по карте — один объект. Alt + ведение — рисовать много. ПКМ или Esc — снять кисть и отменить незаконченный штрих. Весь мазок отменяется одним Ctrl+Z.", true, 11));
        void Change(Func<BrushSettings, BrushSettings> update) => session.SetBrushSettings(update(session.BrushSettings));
        var s = session.BrushSettings;
        stack.Children.Add(Ui.SliderRow("Шаг, м (0 = авто)", 0, 20, s.Spacing, "{0:0.0}", v => Change(x => x with { Spacing = Math.Round(v, 1) })).Element);
        stack.Children.Add(Ui.SliderRow("Разброс, м", 0, 20, s.ScatterRadius, "{0:0.0}", v => Change(x => x with { ScatterRadius = Math.Round(v, 1) })).Element);
        stack.Children.Add(Ui.SliderRow("Плотность, %", 0, 100, s.Density * 100, "{0:0}", v => Change(x => x with { Density = Math.Round(v) / 100 })).Element);
        stack.Children.Add(Ui.SliderRow("Между объектами, м", 0, 20, s.MinDistance, "{0:0.0}", v => Change(x => x with { MinDistance = Math.Round(v, 1) })).Element);
        stack.Children.Add(Ui.SliderRow("Размер ±, %", 0, 50, s.ScaleJitter * 100, "{0:0}", v => Change(x => x with { ScaleJitter = Math.Round(v) / 100 })).Element);
        stack.Children.Add(Ui.SliderRow("Поворот ±, °", 0, 45, s.RotationJitter, "{0:0}", v => Change(x => x with { RotationJitter = Math.Round(v) })).Element);
        var mirror = new CheckBox { Content = "Случайное зеркало", IsChecked = s.RandomMirror };
        mirror.Click += (_, _) => Change(x => x with { RandomMirror = mirror.IsChecked == true });
        stack.Children.Add(mirror);
        var overlap = new CheckBox { Content = "Не допускать пересечений", IsChecked = s.PreventOverlap };
        overlap.Click += (_, _) => Change(x => x with { PreventOverlap = overlap.IsChecked == true });
        stack.Children.Add(overlap);
        var fixedSeed = new CheckBox { Content = "Постоянное семя: тот же штрих даёт тот же результат", IsChecked = s.FixedSeed };
        fixedSeed.Click += (_, _) => Change(x => x with { FixedSeed = fixedSeed.IsChecked == true });
        stack.Children.Add(fixedSeed);
        var seed = Ui.Number("Семя", s.Seed);
        seed.Box.LostFocus += (_, _) => Change(x => x with { Seed = (long)Math.Max(0, Math.Round(Ui.Read(seed.Box, x.Seed))) });
        stack.Children.Add(seed.Element);
        stack.Children.Add(Ui.Button("Снять кисть (Esc)", () => session.SetBrush(null)));
        stack.Children.Add(presets);
        session.BrushChanged += brush => current.Text = brush is null ? "Кисть не выбрана. Выберите ассет в библиотеке." : "В кисти: " + string.Join(", ", brush.Select(b => $"{b.Name} ({b.Width:0.0} м)"));
        session.ProjectChanged += BuildPresets; session.BrushChanged += _ => BuildPresets();
        Content = Ui.Scroll(stack);
        BuildPresets();
    }
    private void BuildPresets()
    {
        var project = session.Project;
        var active = project?.BrushPresets.FirstOrDefault(p => p.Id == session.ActivePreset);
        var state = string.Join("|", project?.BrushPresets.Select(p => ContractJson.Write(p)) ?? []) + "#" + session.ActivePreset + "#" + (session.Brush is null);
        if (state == shownPresets) return;
        shownPresets = state;
        presets.Children.Clear();
        presets.Children.Add(Ui.Title("Наборы кисти"));
        presets.Children.Add(Ui.Label("Смесь ассетов с весами хранится в проекте. Уже поставленные объекты от правки набора не меняются.", true, 11));
        var name = new TextBox { Text = "Лес" };
        System.Windows.Automation.AutomationProperties.SetName(name, "Название набора");
        presets.Children.Add(name);
        presets.Children.Add(Ui.Button("Сохранить кисть как набор", () => session.SaveBrushAsPreset(name.Text.Trim())));
        var list = new ListBox { MaxHeight = 120, Margin = new Thickness(0, 4, 0, 2) };
        System.Windows.Automation.AutomationProperties.SetName(list, "Наборы: список");
        foreach (var preset in project?.BrushPresets.OrderBy(p => p.Name) ?? Enumerable.Empty<BrushPreset>())
            list.Items.Add(new ListBoxItem { Content = $"{preset.Name} · {preset.Entries.Count}", Tag = preset.Id, IsSelected = preset.Id == session.ActivePreset, Foreground = Ui.Text });
        list.SelectionChanged += async (_, _) => { if (list.SelectedItem is ListBoxItem { Tag: string id } && id != session.ActivePreset) await session.UsePreset(id); };
        presets.Children.Add(list);
        if (active is null) return;
        var library = session.Library.Index().Entries.ToDictionary(e => e.Id, e => e.Name, StringComparer.Ordinal);
        var rows = new List<(BrushPresetEntry Entry, TextBox Weight, CheckBox On)>();
        foreach (var entry in active.Entries)
        {
            var label = entry.LibraryId is { } id ? library.GetValueOrDefault(id, id) : entry.VariationTemplateId is { } template ? "🎲 " + (project!.VariationTemplates.FirstOrDefault(t => t.Id == template)?.Name ?? template) : project!.CompositePrefabs.FirstOrDefault(c => c.Id == entry.CompositeId)?.Name ?? entry.CompositeId ?? "";
            var weight = Ui.Number("Вес: " + label, entry.Weight); var on = new CheckBox { Content = "использовать", IsChecked = entry.Enabled };
            presets.Children.Add(weight.Element); presets.Children.Add(on);
            rows.Add((entry, weight.Box, on));
        }
        presets.Children.Add(Ui.Row(
            Ui.Button("Сохранить набор", async () =>
            {
                var s = session.BrushSettings;
                session.SavePreset(active with { Entries = [.. rows.Select(r => r.Entry with { Weight = Math.Max(0, Ui.Read(r.Weight, r.Entry.Weight)), Enabled = r.On.IsChecked == true })], FixedSeed = s.FixedSeed, Seed = s.Seed, Spacing = s.Spacing, Scatter = s.ScatterRadius, Density = s.Density, MinDistance = s.MinDistance, PreventOverlap = s.PreventOverlap, RotationJitter = s.RotationJitter, ScaleJitter = s.ScaleJitter, RandomMirror = s.RandomMirror });
                await session.UsePreset(active.Id);
            }),
            Ui.Button("Удалить набор", () => session.RemovePreset(active.Id))));
        // Rules of place: excluded zones and allowed ground.
        var zones = new WrapPanel();
        foreach (var zone in project!.Zones)
        {
            var banned = new CheckBox { Content = "не в зоне: " + zone.Name, IsChecked = active.ExcludedZones?.Contains(zone.Id) == true, Margin = new Thickness(0, 0, 8, 0) };
            banned.Click += (_, _) => session.SavePreset(active with { ExcludedZones = banned.IsChecked == true ? [.. active.ExcludedZones ?? [], zone.Id] : [.. (active.ExcludedZones ?? []).Where(z => z != zone.Id)] });
            zones.Children.Add(banned);
        }
        foreach (var (material, label) in new[] { ("grass", "трава"), ("dirt", "земля"), ("sand", "песок"), ("road", "дорога") })
        {
            var allowed = new CheckBox { Content = "только на: " + label, IsChecked = active.AllowedSurfaces?.Contains(material) == true, Margin = new Thickness(0, 0, 8, 0) };
            allowed.Click += (_, _) => session.SavePreset(active with { AllowedSurfaces = allowed.IsChecked == true ? [.. active.AllowedSurfaces ?? [], material] : [.. (active.AllowedSurfaces ?? []).Where(z => z != material)] });
            zones.Children.Add(allowed);
        }
        presets.Children.Add(zones);
    }
}

/// <summary>Properties of the selected placement: transform, look, collider, interaction, links.</summary>
public sealed class InspectorPanel : ContentControl
{
    private readonly EditorSession session;
    public InspectorPanel(EditorSession session)
    {
        this.session = session;
        session.SelectionChanged += Build; session.ProjectChanged += Build; session.PlaceChanged += Build;
        Build();
    }
    private void Build()
    {
        var stack = new StackPanel();
        Content = Ui.Scroll(stack);
        if (session.Project is not { } project || session.Selected is not { } p)
        {
            if (session.Project is { } open && session.Room is { } room) { stack.Children.Add(DoorForms.Room(session, open, room)); return; }
            stack.Children.Add(Ui.Title("Инспектор"));
            stack.Children.Add(Ui.Label("Кликните объект на карте или в панели «Сцена».", true));
            return;
        }
        if (session.Selection.Count > 1) { BuildForSet(stack); return; }
        var prefab = p.PrefabId is null ? null : project.Prefabs.FirstOrDefault(x => x.Id == p.PrefabId);
        var resolved = ProjectPresentation.ResolveComponents(p, prefab);
        stack.Children.Add(Ui.Title(p.Name ?? p.Id));
        stack.Children.Add(Ui.Label(prefab is null ? "Отдельный объект" : $"Prefab: {prefab.Name} (общий для всех копий)", true, 11));
        if (LawEntry(project, p, resolved) is { } source)
        {
            stack.Children.Add(Ui.Label($"Источник: {source.Pack} / {source.Id}", true, 11));
            stack.Children.Add(Ui.Button("Показать в библиотеке", () => session.Reveal(source.Id)));
        }
        if ((p.Kind ?? "object") == "object" && (p.Height >= 2 && Things.Of(NightLights.LibraryId(project, p, resolved)) is null || p.Overrides?.Door is not null)) stack.Children.Add(DoorForms.Door(session, project, p)); // first: with a house one mostly comes for its door
        var name = new TextBox { Text = p.Name ?? "" };
        System.Windows.Automation.AutomationProperties.SetName(name, "Подпись объекта");
        if (p.Overrides?.Pouch is null && Things.Of(NightLights.LibraryId(project, p, resolved)) is { } rule)
        {
            if (rule.Hollow) stack.Children.Add(ContentsBox(project, p, resolved.Contents));
            if (rule.Board) stack.Children.Add(BoardBox(project, p, resolved.Board));
        }
        stack.Children.Add(Ui.Label("Имя")); stack.Children.Add(name);
        var kind = new ComboBox { ItemsSource = new[] { "object", "npc", "spawn" }, SelectedItem = p.Kind ?? "object", Margin = new Thickness(0, 2, 0, 2) };
        stack.Children.Add(Ui.Label("Тип (object — объект, npc — персонаж, spawn — точка появления)", true, 11)); stack.Children.Add(kind);
        var transform = new GroupBox { Header = "Положение и размер" }; var t = new StackPanel(); transform.Content = t; stack.Children.Add(transform);
        var x = Ui.Number("X, м", p.X); var z = Ui.Number("Z, м", p.Z); var w = Ui.Number("Ширина, м", p.Width); var h = Ui.Number("Высота, м", p.Height);
        var rot = Ui.Number("Поворот, °", p.Rotation); var layer = Ui.Number("Слой", p.Layer ?? 0);
        foreach (var row in new[] { x, z, w, h, rot, layer }) t.Children.Add(row.Element);
        var keepAspect = new CheckBox { Content = "Сохранять пропорции", IsChecked = true }; t.Children.Add(keepAspect);
        var flip = new CheckBox { Content = "Зеркально", IsChecked = p.FlipX == true };
        var visible = new CheckBox { Content = "Видимый", IsChecked = p.Visible != false };
        var locked = new CheckBox { Content = "Заблокирован (не двигать мышью)", IsChecked = p.Locked == true };
        t.Children.Add(flip); t.Children.Add(visible); t.Children.Add(locked);
        if (LawEntry(project, p, resolved) is { } entry)
            t.Children.Add(Ui.Button($"Размер по закону мира ({entry.WorldWidth:0.0} × {entry.Height ?? 0:0.0} м)", () => session.UpdatePlacement(p with { Width = entry.WorldWidth, Height = entry.Height ?? entry.WorldWidth * entry.Aspect }, "Размер приведён к закону мира.")));

        var physicsBox = new GroupBox { Header = "Коллизия (у основания картинки)" }; var ph = new StackPanel(); physicsBox.Content = ph; stack.Children.Add(physicsBox);
        var physics = resolved.Physics;
        var solid = new CheckBox { Content = "Твёрдый — герой не проходит", IsChecked = physics?.Solid == true };
        var roof = new CheckBox { Content = "Крыша — в этих границах нет дождя", IsChecked = physics?.Roof == true };
        var shape = new ComboBox { ItemsSource = new[] { "circle", "box" }, SelectedItem = physics?.Shape ?? "circle" };
        var pw = Ui.Number("Ширина / ∅, м", physics?.Shape == "box" ? physics.Width : (physics?.Radius ?? .5) * 2); var pd = Ui.Number("Глубина, м", physics?.Depth ?? 1);
        var matter = MatterLaw.Of(NightLights.LibraryId(project, p, resolved));
        var loose = new CheckBox { Content = "Можно сдвинуть: толчком или ударом", IsChecked = physics?.Movable ?? matter.Loose };
        var mass = Ui.Number("Вес, кг", physics?.Mass ?? (matter.Loose ? matter.Mass : 100));
        ph.Children.Add(solid); ph.Children.Add(loose); ph.Children.Add(mass.Element); ph.Children.Add(Ui.Label("Герой сдвигает бочку, но не валун: решают вес и трение.", true, 11)); ph.Children.Add(roof); ph.Children.Add(Ui.Row(Ui.Label("Форма "), shape)); ph.Children.Add(pw.Element); ph.Children.Add(pd.Element);
        var ox = Ui.Number("Сдвиг X, м", physics?.OffsetX ?? 0); var oz = Ui.Number("Сдвиг Z, м", physics?.OffsetZ ?? 0);
        ph.Children.Add(ox.Element); ph.Children.Add(oz.Element);
        var physicsForInstance = new CheckBox { Content = prefab is null ? "" : "Только для этого экземпляра (иначе — для всех копий prefab)", IsChecked = p.Overrides?.Physics is not null, Visibility = prefab is null ? Visibility.Collapsed : Visibility.Visible };
        ph.Children.Add(physicsForInstance);
        // One click presets; fine-tune on the map with C (collider mode).
        ph.Children.Add(Ui.Label("Пресеты:", true, 11));
        var presets = new WrapPanel();
        foreach (var (key, label) in new[] { ("foundation", "Фундамент"), ("deep", "Весь дом"), ("trunk", "Ствол"), ("round", "Круглый"), ("roof", "Навес"), ("none", "Проходимый") })
            presets.Children.Add(Ui.Button(label, () => ApplyPhysics(project, p, prefab, WorldLaw.Preset(key, p.Width, p.Height), physicsForInstance.IsChecked == true,
                key == "none" ? "Объект проходим." : $"Коллизия: {label}.")));
        ph.Children.Add(presets);
        if (LawEntry(project, p, resolved) is { } lawEntry)
            ph.Children.Add(Ui.Button("Коллизия по закону мира", () =>
            {
                var lawful = ComposerPackLibrary.FootprintFor(lawEntry, p.Width);
                ApplyPhysics(project, p, prefab, lawful, physicsForInstance.IsChecked == true, "Коллизия по закону мира.");
            }));

        var lightBox = new GroupBox { Header = "Свет ночью" }; var lt = new StackPanel(); lightBox.Content = lt; stack.Children.Add(lightBox);
        var own = p.Overrides?.Light; var lawful = NightLights.Of(NightLights.LibraryId(project, p, resolved)).Count;
        lt.Children.Add(Ui.Label(own is { On: false } ? "Погашен." : own is not null ? $"Свой свет: {(own.Kind == "fire" ? "огонь" : "лампа")}, {own.Radius ?? 6:0.#} м." : lawful > 0 ? $"Светит сам: мест на картинке — {lawful}." : "Не светит.", true, 11));
        var reach = Ui.Number("Радиус света, м", own?.Radius ?? (own?.Kind == "fire" ? 7.5 : 6)); lt.Children.Add(reach.Element);
        void Shine(LightComponent? light, string done)
        {
            var next = (p.Overrides ?? new PlacementOverrides()) with { Light = light };
            session.UpdatePlacement(p with { Overrides = next == new PlacementOverrides() ? null : next }, done);
        }
        var shines = new WrapPanel(); lt.Children.Add(shines);
        shines.Children.Add(Ui.Button("Лампа", () => Shine(new() { On = true, Kind = "lamp", Radius = Math.Clamp(Ui.Read(reach.Box, 6), .5, 60) }, "Объект светит ночью.")));
        shines.Children.Add(Ui.Button("Огонь", () => Shine(new() { On = true, Kind = "fire", Radius = Math.Clamp(Ui.Read(reach.Box, 7.5), .5, 60) }, "Объект горит ночью.")));
        shines.Children.Add(Ui.Button("Погасить", () => Shine(new() { On = false }, "Объект не светит.")));
        if (own is not null) shines.Children.Add(Ui.Button("Как на картинке", () => Shine(null, "Свет по закону мира.")));

        if ((p.Kind ?? "object") == "object") stack.Children.Add(PouchBox(project, p));

        var interact = new GroupBox { Header = "Взаимодействие и связи" }; var it = new StackPanel(); interact.Content = it; stack.Children.Add(interact);
        var definitions = new List<(string Id, string Name)> { ("", "— нет —") };
        definitions.AddRange(project.Characters.Select(c => (c.Id, "Персонаж: " + c.Name)));
        definitions.AddRange(project.Arenas.Select(a => (a.Id, "Арена: " + a.Name)));
        var link = new ComboBox { ItemsSource = definitions.Select(d => d.Name).ToList(), SelectedIndex = Math.Max(0, definitions.FindIndex(d => d.Id == (resolved.Links?.DefinitionId ?? ""))) };
        it.Children.Add(Ui.Label("Определение (кто это в игре)")); it.Children.Add(link);
        var prompt = new TextBox { Text = resolved.Interaction?.Prompt ?? "" };
        it.Children.Add(Ui.Label("Подсказка при взаимодействии")); it.Children.Add(prompt);
        // Set where the top of the wall is drawn, they stand on it.
        var above = new CheckBox { Content = "Стоит на стене", IsChecked = p.Overrides?.OnWall == true, Foreground = Ui.Text, Margin = new Thickness(0, 4, 0, 2) };
        if (p.Kind == "npc") { it.Children.Add(above); it.Children.Add(Ui.Label("Поставьте человека туда, где нарисован верх стены или башни.", true, 11)); }

        stack.Children.Add(Ui.Row(
            Ui.Button("Применить", () =>
            {
                var width = Math.Max(.01, Ui.Read(w.Box, p.Width)); var height = Math.Max(.01, Ui.Read(h.Box, p.Height));
                if (keepAspect.IsChecked == true && Math.Abs(width - p.Width) > 1e-6 && Math.Abs(height - p.Height) < 1e-6) height = p.Height * width / p.Width;
                else if (keepAspect.IsChecked == true && Math.Abs(height - p.Height) > 1e-6 && Math.Abs(width - p.Width) < 1e-6) width = p.Width * height / p.Height;
                var definitionId = definitions[Math.Max(0, link.SelectedIndex)].Id;
                var overrides = p.Overrides ?? new PlacementOverrides();
                overrides = overrides with { OnWall = above.IsChecked == true ? true : null, Links = definitionId.Length > 0 ? new LinkComponent { DefinitionId = definitionId } : null,
                    Interaction = prompt.Text.Trim().Length > 0 || definitionId.Length > 0 && (string?)kind.SelectedItem == "npc"
                        ? new InteractionComponent { Enabled = true, Action = (string?)kind.SelectedItem == "npc" ? "talk" : "inspect", Prompt = prompt.Text.Trim(), Radius = 2 } : null };
                var next = p with { Name = name.Text.Trim().Length > 0 ? name.Text.Trim() : null, Kind = (string?)kind.SelectedItem ?? "object", X = Ui.Read(x.Box, p.X), Z = Ui.Read(z.Box, p.Z),
                    Width = width, Height = height, Rotation = Math.Clamp(Ui.Read(rot.Box, p.Rotation), -360, 360), Layer = (long)Math.Round(Ui.Read(layer.Box, p.Layer ?? 0)),
                    FlipX = flip.IsChecked == true ? true : null, Visible = visible.IsChecked == true, Locked = locked.IsChecked == true,
                    Overrides = overrides == new PlacementOverrides() ? null : overrides };
                var newPhysics = solid.IsChecked == true || roof.IsChecked == true || physics is not null
                    ? new PhysicsComponent { Shape = (string?)shape.SelectedItem ?? "circle", Solid = solid.IsChecked == true, Roof = roof.IsChecked == true ? true : null,
                        Movable = (loose.IsChecked == true) == matter.Loose ? null : loose.IsChecked == true, Mass = Ui.Read(mass.Box, 100) is var kg && kg == (matter.Loose ? matter.Mass : 100) ? null : Math.Max(.1, kg), Width = Math.Max(.05, Ui.Read(pw.Box, 1)), Depth = Math.Max(.05, Ui.Read(pd.Box, 1)), Radius = Math.Max(.05, Ui.Read(pw.Box, 1) / 2),
                        OffsetX = Ui.Read(ox.Box, 0) is var dx && dx != 0 ? dx : null, OffsetZ = Ui.Read(oz.Box, 0) is var dz && dz != 0 ? dz : null }
                    : null;
                if (ContractJson.Write(next) == ContractJson.Write(p) && ContractJson.Write(newPhysics) == ContractJson.Write(physics)) { session.Say("Изменений нет."); return; }
                var ops = new List<EditOperation> { EditorSession.Op("object.transform") with { Placement = next } };
                if (!Equals(newPhysics, physics)) ops.AddRange(PhysicsOps(project, next, prefab, newPhysics, physicsForInstance.IsChecked == true));
                session.Apply(ops, "Изменения объекта применены.");
            }),
            Ui.Button("Дублировать (Ctrl+D)", session.DuplicateSelected),
            Ui.Button("Удалить (Del)", session.DeleteSelected)));
    }
    /// <summary>What falls out when the hero breaks this thing.</summary>
    private GroupBox ContentsBox(ProjectDocument project, WorldPlacement p, PouchComponent? inside)
    {
        var box = new GroupBox { Header = "Что внутри" }; var s = new StackPanel(); box.Content = s; List<PouchItem> things = inside?.Items ?? [];
        void Set(List<PouchItem> next, string done) => session.UpdatePlacement(p with { Overrides = (p.Overrides ?? new PlacementOverrides()) with { Contents = new() { Items = next } } }, done);
        s.Children.Add(Ui.Label(things.Count == 0 ? "Пусто. Положенное выпадет мешочком, когда вещь разобьют." : "Выпадет мешочком, когда вещь разобьют.", true, 11));
        foreach (var (thing, at) in things.Select((thing, at) => (thing, at)))
        {
            var name = project.Items.FirstOrDefault(i => i.Id == thing.ItemId)?.Name ?? thing.ItemId;
            var many = new TextBox { Text = thing.Quantity.ToString(), Width = 56 }; System.Windows.Automation.AutomationProperties.SetName(many, "Сколько внутри: " + name);
            void Save() { var n = (long)Math.Clamp(Math.Round(Ui.Read(many, thing.Quantity)), 1, 1000000); if (n != thing.Quantity) Set([.. things.Select((x, i) => i == at ? x with { Quantity = n } : x)], $"{name}: {n}."); }
            many.LostKeyboardFocus += (_, _) => Save(); many.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { Save(); e.Handled = true; } };
            s.Children.Add(Ui.Row(many, Ui.Label(" × " + name + " "), Ui.Button("×", () => Set([.. things.Where((_, i) => i != at)], $"Убрано: {name}."), "Вынуть")));
        }
        var add = new RefCombo(project.Items.OrderBy(i => i.Name).Select(i => (i.Id, i.Name)), null, "＋ положить внутрь…"); System.Windows.Automation.AutomationProperties.SetName(add, "Положить внутрь");
        add.SelectionChanged += (_, _) => { if (add.Value is { } id) Dispatcher.BeginInvoke(() => Set([.. things, new() { ItemId = id, Quantity = 1 }], "Положено внутрь.")); };
        s.Children.Add(add); return box;
    }
    /// <summary>What hangs on this board. A note may carry a quest: the hero takes it from the board.</summary>
    private GroupBox BoardBox(ProjectDocument project, WorldPlacement p, BoardComponent? board)
    {
        var box = new GroupBox { Header = "Записки на доске" }; var s = new StackPanel(); box.Content = s; List<BoardNote> notes = board?.Notes ?? [];
        void Set(List<BoardNote> next, string done) => session.UpdatePlacement(p with { Overrides = (p.Overrides ?? new PlacementOverrides()) with { Board = new() { Notes = next } } }, done);
        s.Children.Add(Ui.Label(notes.Count == 0 ? "Пусто. Герой увидит пустую доску." : "Герой читает их, подойдя к доске.", true, 11));
        foreach (var (note, at) in notes.Select((note, at) => (note, at)))
        {
            TextBox Field(string label, string text, bool tall = false)
            {
                var field = new TextBox { Text = text, TextWrapping = tall ? TextWrapping.Wrap : TextWrapping.NoWrap, AcceptsReturn = tall, MinHeight = tall ? 54 : 0 }; System.Windows.Automation.AutomationProperties.SetName(field, label + " " + (at + 1));
                s.Children.Add(Ui.Label(label, true, 11)); s.Children.Add(field); return field;
            }
            var title = Field("Заголовок записки", note.Title); var text = Field("Текст записки", note.Text, true); var author = Field("Кто повесил (можно пусто)", note.Author ?? "");
            var quest = new RefCombo(project.Quests.OrderBy(q => q.Name).Select(q => (q.Id, q.Name)), note.QuestId, "— просто записка —"); System.Windows.Automation.AutomationProperties.SetName(quest, "Задание записки " + (at + 1));
            s.Children.Add(Ui.Label("Задание, которое с неё берут", true, 11)); s.Children.Add(quest);
            s.Children.Add(Ui.Row(Ui.Button("Сохранить записку", () =>
            {
                static string Cut(string from, int most) => from.Length > most ? from[..most] : from;
                var next = note with { Title = title.Text.Trim() is { Length: > 0 } named ? Cut(named, 200) : note.Title, Text = Cut(text.Text.Trim(), 2000), Author = author.Text.Trim() is { Length: > 0 } who ? Cut(who, 200) : null, QuestId = quest.Value is { Length: > 0 } job ? job : null };
                if (next != note) Set([.. notes.Select((n, i) => i == at ? next : n)], "Записка сохранена."); else session.Say("Изменений нет.");
            }), Ui.Button("Снять", () => Set([.. notes.Where((_, i) => i != at)], "Записка снята."), "Снять записку с доски")));
        }
        if (notes.Count < 50) s.Children.Add(Ui.Button("＋ Повесить записку", () => { var n = 1; while (notes.Any(x => x.Id == "note-" + n)) n++; Set([.. notes, new() { Id = "note-" + n, Title = "Новая записка", Text = "" }], "Записка повешена: впишите текст."); }));
        return box;
    }
    /// <summary>What lies in this pouch. Each change is a command of its own, so Undo gives it back.</summary>
    private GroupBox PouchBox(ProjectDocument project, WorldPlacement p)
    {
        var box = new GroupBox { Header = "Мешочек с вещами" }; var s = new StackPanel(); box.Content = s; var inside = p.Overrides?.Pouch;
        void Set(List<PouchItem>? things, string done)
        {
            var next = (p.Overrides ?? new PlacementOverrides()) with { Pouch = things is null ? null : new() { Items = things } };
            session.UpdatePlacement(p with { Overrides = next == new PlacementOverrides() ? null : next }, done);
        }
        if (inside is null)
        {
            s.Children.Add(Ui.Label("Обычный объект. Мешочек герой может подобрать.", true, 11));
            s.Children.Add(Ui.Button("Сделать мешочком", () => Set([], "Теперь это мешочек: добавьте вещи.")));
            return box;
        }
        s.Children.Add(Ui.Label(inside.Items.Count == 0 ? "Пусто: в игре мешочек не появится." : "Лежит, пока герой не заберёт всё; сам не исчезает.", true, 11));
        foreach (var (thing, at) in inside.Items.Select((thing, at) => (thing, at)))
        {
            var name = project.Items.FirstOrDefault(i => i.Id == thing.ItemId)?.Name ?? thing.ItemId;
            var many = new TextBox { Text = thing.Quantity.ToString(), Width = 56 }; System.Windows.Automation.AutomationProperties.SetName(many, "Сколько: " + name);
            void Save() { var n = (long)Math.Clamp(Math.Round(Ui.Read(many, thing.Quantity)), 1, 1000000); if (n != thing.Quantity) Set([.. inside.Items.Select((x, i) => i == at ? x with { Quantity = n } : x)], $"{name}: {n}."); }
            many.LostKeyboardFocus += (_, _) => Save(); many.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { Save(); e.Handled = true; } };
            s.Children.Add(Ui.Row(many, Ui.Label(" × " + name + " "), Ui.Button("×", () => Set([.. inside.Items.Where((_, i) => i != at)], $"Убрано: {name}."), "Убрать из мешочка")));
        }
        var add = new RefCombo(project.Items.OrderBy(i => i.Name).Select(i => (i.Id, i.Name)), null, "＋ положить вещь…"); System.Windows.Automation.AutomationProperties.SetName(add, "Положить вещь в мешочек");
        add.SelectionChanged += (_, _) => { if (add.Value is { } id) Dispatcher.BeginInvoke(() => Set([.. inside.Items, new() { ItemId = id, Quantity = 1 }], "Положено в мешочек.")); };
        s.Children.Add(add); s.Children.Add(Ui.Button("Убрать мешочек, оставить объект", () => Set(null, "Обычный объект.")));
        return box;
    }
    /// <summary>Several objects: what holds for all of them. Fields of one object would be a lie here.</summary>
    private void BuildForSet(StackPanel stack)
    {
        var selected = session.SelectedPlacements; var locked = selected.Count(p => p.Locked == true);
        stack.Children.Add(Ui.Title($"Выделено: {selected.Count}"));
        stack.Children.Add(Ui.Label(locked > 0 ? $"Из них заблокировано: {locked}. Групповые действия их не затрагивают." : "Двигайте на карте за любой объект, ручки у основного.", true, 11));
        foreach (var kinds in selected.GroupBy(p => p.Name ?? p.Kind ?? "объект").OrderByDescending(g => g.Count()).Take(12))
            stack.Children.Add(Ui.Label($"{kinds.Key} · {kinds.Count()}", true, 11));
        stack.Children.Add(Ui.Row(Ui.Button("Заблокировать все", () => session.SetSelectionLocked(true)), Ui.Button("Разблокировать все", () => session.SetSelectionLocked(false))));
        stack.Children.Add(Ui.Row(Ui.Button("Дублировать (Ctrl+D)", session.DuplicateSelected), Ui.Button("Удалить (Del)", session.DeleteSelected)));
        stack.Children.Add(Ui.Label("Выровнять", false));
        void Align(string edge) => session.ApplyToSelection(GroupEdits.Align(session.SelectedPlacements, edge), "Выровнено.");
        stack.Children.Add(Ui.Row(Ui.Button("⇤ Лево", () => Align("left")), Ui.Button("↔ Центр X", () => Align("centerX")), Ui.Button("⇥ Право", () => Align("right"))));
        stack.Children.Add(Ui.Row(Ui.Button("⇡ Верх", () => Align("top")), Ui.Button("↕ Центр Z", () => Align("centerZ")), Ui.Button("⇣ Низ", () => Align("bottom"))));
        void Spread(string axis) => session.ApplyToSelection(GroupEdits.Distribute(session.SelectedPlacements, axis), "Распределено равномерно.");
        stack.Children.Add(Ui.Row(Ui.Button("Распределить по X", () => Spread("x")), Ui.Button("Распределить по Z", () => Spread("z"))));
    }
    private static LibraryEntry? LawEntry(ProjectDocument project, WorldPlacement placement, PrefabComponents components) =>
        LawLookup?.Invoke(project, placement, components);
    /// <summary>Set by the shell: finds the library entry behind a placement (Composer import or library prefab).</summary>
    public static Func<ProjectDocument, WorldPlacement, PrefabComponents, LibraryEntry?>? LawLookup;
    private void ApplyPhysics(ProjectDocument project, WorldPlacement p, PrefabDefinition? prefab, PhysicsComponent? physics, bool instanceOnly, string done) =>
        session.Apply(PhysicsOps(project, p, prefab, physics, instanceOnly), done);
    private static List<EditOperation> PhysicsOps(ProjectDocument project, WorldPlacement p, PrefabDefinition? prefab, PhysicsComponent? physics, bool instanceOnly)
    {
        if (prefab is not null && !instanceOnly)
            return [EditorSession.Op("prefab.upsert") with { Prefab = prefab with { Components = prefab.Components with { Physics = physics } } },
                    EditorSession.Op("object.transform") with { Placement = p with { Overrides = p.Overrides is null ? null : p.Overrides with { Physics = null } } }];
        return [EditorSession.Op("object.transform") with { Placement = p with { Overrides = (p.Overrides ?? new PlacementOverrides()) with { Physics = physics } } }];
    }
}

/// <summary>
/// Outliner: folders, groups and every placement. Folders only arrange this list, so a row costs nothing in the world.
/// One flat list with indents: rows are cheap to rebuild, and nothing is rebuilt while only positions change.
/// </summary>
public sealed class ScenePanel : DockPanel
{
    private readonly EditorSession session;
    /// <summary>Selecting thousands of rows at once is one change for the list, not thousands.</summary>
    private sealed class SceneList : ListBox
    {
        public void Choose(System.Collections.IEnumerable rows) => SetSelectedItems(rows);
    }
    private readonly SceneList list = new() { BorderThickness = new Thickness(0), SelectionMode = SelectionMode.Extended };
    private readonly TextBox search = new() { Margin = new Thickness(6, 6, 6, 2) };
    private readonly ComboBox kindFilter = new() { Margin = new Thickness(6, 0, 6, 2), ItemsSource = new[] { "Все типы", "Объекты", "Персонажи", "Точка появления" }, SelectedIndex = 0 };
    private readonly TextBlock count = Ui.Label("", true, 11);
    private readonly StackPanel folderBar = new();
    private readonly HashSet<string> collapsed = new(StringComparer.Ordinal);
    private string? activeFolder;
    private string shownRows = "";
    private bool updating;
    public event Action<string>? FocusRequested;
    private const string FolderTag = "f:", GroupTag = "g:";
    public ScenePanel(EditorSession session)
    {
        this.session = session; Background = Ui.Background;
        // A subclass of ListBox does not get the implicit dark style: without these the empty list is white.
        list.Background = Ui.Background; list.Foreground = Ui.Text;
        System.Windows.Automation.AutomationProperties.SetName(list, "Сцена: список");
        System.Windows.Automation.AutomationProperties.SetName(search, "Сцена: поиск");
        System.Windows.Automation.AutomationProperties.SetName(kindFilter, "Сцена: тип");
        var top = new StackPanel(); top.Children.Add(DoorForms.Places(session)); top.Children.Add(search); top.Children.Add(kindFilter);
        top.Children.Add(Ui.Row(Ui.Button("＋ Папка", () => { if (session.CreateFolder($"Папка {(session.Project?.SceneFolders.Count ?? 0) + 1}", activeFolder) is { } made) { activeFolder = made; Fill(); } }, "Новая папка. Папка только упорядочивает список"),
            Ui.Button("Группа", session.GroupSelection, "Ctrl+G"), Ui.Button("Разгруппировать", session.UngroupSelection, "Ctrl+Shift+G")));
        top.Children.Add(folderBar);
        count.Margin = new Thickness(8, 0, 8, 4); top.Children.Add(count);
        SetDock(top, Dock.Top); Children.Add(top); Children.Add(list);
        search.TextChanged += (_, _) => Fill();
        kindFilter.SelectionChanged += (_, _) => Fill();
        session.ProjectChanged += Fill; session.PlaceChanged += Fill;
        session.SelectionChanged += ShowSelection;
        IsVisibleChanged += (_, e) => { if ((bool)e.NewValue) { Fill(); ShowSelection(); } };
        // The keys that act on the selection work from this list too, not only from the map.
        list.PreviewKeyDown += (_, e) =>
        {
            var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0; var shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            if (e.Key == Key.Delete) session.DeleteSelected();
            else if (ctrl && e.Key == Key.D) session.DuplicateSelected();
            else if (ctrl && e.Key == Key.C) session.CopySelection();
            else if (ctrl && e.Key == Key.X) session.CutSelection();
            else if (ctrl && e.Key == Key.V) session.Paste();
            else if (ctrl && shift && e.Key == Key.G) session.UngroupSelection();
            else if (ctrl && e.Key == Key.G) session.GroupSelection();
            else return;
            e.Handled = true;
        };
        list.SelectionChanged += (_, e) =>
        {
            if (updating) return;
            var rows = list.SelectedItems.Cast<ListBoxItem>().Select(i => (string)i.Tag).ToList();
            if (e.AddedItems.Cast<ListBoxItem>().Select(i => (string)i.Tag).LastOrDefault(t => t.StartsWith(FolderTag, StringComparison.Ordinal)) is { } folderRow)
            {
                var id = folderRow[FolderTag.Length..];
                if (activeFolder == id && collapsed.Remove(id) is false) collapsed.Add(id);
                activeFolder = id; Dispatcher.BeginInvoke(() => { shownRows = ""; Fill(); }); return;
            }
            var chosen = rows.Where(t => !t.StartsWith(FolderTag, StringComparison.Ordinal)).SelectMany(t => t.StartsWith(GroupTag, StringComparison.Ordinal) ? session.Project?.Placements.Where(p => p.GroupId == t[GroupTag.Length..]).Select(p => p.Id) ?? [] : [t]).Distinct().ToList();
            // Objects hidden by the search stay selected: filtering the list is not deselecting.
            var hidden = session.Selection.Ids.Where(id => list.Items.Cast<ListBoxItem>().All(i => (string)i.Tag != id));
            var added = e.AddedItems.Cast<ListBoxItem>().Select(i => (string)i.Tag).LastOrDefault(t => !t.StartsWith(GroupTag, StringComparison.Ordinal));
            // The list already shows this: changing its items from inside its own change would drop rows.
            updating = true; session.Selection.Replace(hidden.Concat(chosen), added ?? session.Selection.Primary); updating = false;
            if (chosen.Count == 1) FocusRequested?.Invoke(chosen[0]);
        };
        Fill();
    }
    /// <summary>Diagnostics: a row joins the list's own selection, as Ctrl+click does.</summary>
    public void AddRowForChecks(string id) { if (list.Items.Cast<ListBoxItem>().FirstOrDefault(i => (string)i.Tag == id) is { } row) list.SelectedItems.Add(row); }
    private void ShowSelection()
    {
        if (updating || !IsVisible) return;
        updating = true;
        list.Choose(list.Items.Cast<ListBoxItem>().Where(item => session.Selection.Contains((string)item.Tag)).ToList());
        if (session.SelectedId is { } id && list.Items.Cast<ListBoxItem>().FirstOrDefault(i => (string)i.Tag == id) is { } main) list.ScrollIntoView(main);
        updating = false;
    }
    private void BuildFolderBar(ProjectDocument? project)
    {
        folderBar.Children.Clear();
        if (activeFolder is null || project?.SceneFolders.FirstOrDefault(f => f.Id == activeFolder) is not { } folder) { activeFolder = null; return; }
        var name = new TextBox { Text = folder.Name, Margin = new Thickness(6, 2, 6, 2) };
        System.Windows.Automation.AutomationProperties.SetName(name, "Название папки");
        folderBar.Children.Add(name);
        folderBar.Children.Add(Ui.Row(
            Ui.Button("Переименовать", () => { if (name.Text.Trim().Length > 0) session.ChangeFolder(folder with { Name = name.Text.Trim() }, "Папка переименована."); }),
            Ui.Button(folder.EditorHidden == true ? "👁 Показать папку" : "🚫 Скрыть папку", () => session.ChangeFolder(folder with { EditorHidden = folder.EditorHidden == true ? null : true }, "Видимость папки в редакторе изменена. В игре объекты остаются."), "Только для редактора: в игре объекты остаются"),
            Ui.Button(folder.EditorLocked == true ? "🔓 Разблокировать папку" : "🔒 Заблокировать папку", () => session.ChangeFolder(folder with { EditorLocked = folder.EditorLocked == true ? null : true }, "Блокировка папки изменена."))));
        folderBar.Children.Add(Ui.Row(Ui.Button("Положить выделенное сюда", () => session.MoveSelectionToFolder(folder.Id)), Ui.Button("Вынуть из папок", () => session.MoveSelectionToFolder(null)), Ui.Button("Удалить папку", () => session.RemoveFolder(folder.Id), "Содержимое останется")));
    }
    private static ListBoxItem Row(string text, string tag, int depth, bool selected) =>
        new() { Content = text, Tag = tag, Foreground = Ui.Text, IsSelected = selected, Padding = new Thickness(4 + depth * 14, 1, 4, 1) };
    private void Fill()
    {
        if (!IsVisible && list.Items.Count > 0) return; // Nobody is looking: it catches up when shown.
        var project = session.Project;
        var placements = project is null || project.Rooms.Count == 0 && session.Region is null ? project?.Placements ?? [] : project.Placements.Where(session.InPlace).ToList(); // the open place only
        var needle = search.Text.Trim().ToLowerInvariant();
        var kind = kindFilter.SelectedIndex switch { 1 => "object", 2 => "npc", 3 => "spawn", _ => null };
        var filtering = needle.Length > 0 || kind is not null;
        string Label(WorldPlacement p) => $"{(p.Kind == "npc" ? "👤" : p.Kind == "spawn" ? "⚑" : "▫")} {p.Name ?? p.Id}{(p.Visible == false ? " (скрыт)" : "")}{(p.Locked == true ? " 🔒" : "")}";
        bool Shown(WorldPlacement p) => (kind is null || (p.Kind ?? "object") == kind) && (needle.Length == 0 || Label(p).Contains(needle, StringComparison.OrdinalIgnoreCase) || p.Id.Contains(needle, StringComparison.OrdinalIgnoreCase) || (p.Kind ?? "object").Contains(needle, StringComparison.OrdinalIgnoreCase));
        var rows = new List<(string Text, string Tag, int Depth)>();
        var byFolder = placements.Where(Shown).GroupBy(p => p.FolderId ?? "").ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var groupNames = project?.SceneGroups.ToDictionary(g => g.Id, g => g.Name, StringComparer.Ordinal) ?? [];
        foreach (var instance in project?.CompositeInstances ?? []) groupNames[instance.Id] = "🏠 " + (project!.CompositePrefabs.FirstOrDefault(c => c.Id == instance.CompositeId)?.Name ?? "Составной");
        void Objects(string folder, int depth)
        {
            if (!byFolder.TryGetValue(folder, out var inside)) return;
            foreach (var group in inside.Where(p => p.GroupId is not null).GroupBy(p => p.GroupId!).OrderBy(g => groupNames.GetValueOrDefault(g.Key, g.Key), StringComparer.CurrentCulture))
            {
                rows.Add(($"⧉ {groupNames.GetValueOrDefault(group.Key, group.Key)} · {group.Count()}", GroupTag + group.Key, depth));
                foreach (var p in group.OrderBy(p => p.Name ?? p.Id, StringComparer.CurrentCulture)) rows.Add((Label(p), p.Id, depth + 1));
            }
            foreach (var p in inside.Where(p => p.GroupId is null).OrderByDescending(p => p.Layer ?? 0).ThenBy(p => p.Name ?? p.Id)) rows.Add((Label(p), p.Id, depth));
        }
        void Folders(string? parent, int depth)
        {
            foreach (var folder in (project?.SceneFolders ?? []).Where(f => f.ParentFolderId == parent).OrderBy(f => f.Order))
            {
                var open = filtering || !collapsed.Contains(folder.Id);
                rows.Add(($"{(open ? "▾" : "▸")} 📁 {folder.Name}{(folder.EditorHidden == true ? " 🚫" : "")}{(folder.EditorLocked == true ? " 🔒" : "")}{(folder.Id == activeFolder ? " ●" : "")}", FolderTag + folder.Id, depth));
                if (!open) continue;
                Folders(folder.Id, depth + 1);
                Objects(folder.Id, depth + 1);
            }
        }
        Folders(null, 0);
        Objects("", 0);
        count.Text = $"Объектов: {placements.Count} · показано {rows.Count(r => !r.Tag.StartsWith(FolderTag, StringComparison.Ordinal) && !r.Tag.StartsWith(GroupTag, StringComparison.Ordinal))}. Поиск по имени, ID и типу. Ctrl и Shift — несколько.";
        BuildFolderBarIfChanged(project);
        // A drag changes positions, not rows: the list stays as it is and keeps its scroll.
        var signature = string.Join("\n", rows.Select(r => r.Tag + "|" + r.Depth + "|" + r.Text));
        if (signature == shownRows) { ShowSelection(); return; }
        shownRows = signature;
        updating = true;
        list.ItemsSource = null;
        list.Items.Clear();
        foreach (var (text, tag, depth) in rows) list.Items.Add(Row(text, tag, depth, false));
        updating = false;
        ShowSelection();
    }
    private string folderBarState = "";
    private void BuildFolderBarIfChanged(ProjectDocument? project)
    {
        // Rebuilding on every change would take the text out from under the author's fingers.
        var folder = project?.SceneFolders.FirstOrDefault(f => f.Id == activeFolder);
        var state = folder is null ? "" : $"{folder.Id}|{folder.Name}|{folder.EditorHidden}|{folder.EditorLocked}";
        if (state == folderBarState) return;
        folderBarState = state; BuildFolderBar(project);
    }
}

/// <summary>Terrain brush: material and radius; strokes are painted on the map with the left button.</summary>
public sealed class TerrainPanel : ContentControl
{
    private static void SwapRedBlue(byte[] pixels) { for (var i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]); }
    private string mountainSize = "mount", mountainForm = "peaks"; private long mountainSeed = 1;
    /// <summary>What the mountain brush makes of the next stroke; null for a kind whose parts are not drawn yet: it keeps its whole pictures.</summary>
    public MountainBrush? MountainFor(string material) => MountainKit.Kinds.Contains(material) ? new() { Size = mountainSize, Form = mountainForm, Seed = mountainSeed } : null;
    /// <summary>The ground brush is taken up: other modes of the map end.</summary>
    public event Action? BrushOn; private Action stopBrush = () => { };
    public void StopBrush() => stopBrush();
    public TerrainPanel(NativeViewport viewport, EditorSession session)
    {
        var stack = new StackPanel();
        stack.Children.Add(Ui.Title("Ландшафт и проходимость"));
        var material = "grass"; double radius = 2; var active = false; Slider? radiusSlider = null;
        void SetRadius(double metres) { if (radiusSlider is not null) radiusSlider.Value = Math.Log(metres); }
        var state = Ui.Label("Кисть земли выключена.", true);
        string NameOf(string id) => TerrainMaterials.Find(id)?.Name ?? id;
        void Push() { viewport.SetTool(active ? "terrain" : "select", material, radius, 0, 15); state.Text = active ? $"Кисть: {NameOf(material)}, радиус {radius:0.0} м. Ведите левой кнопкой по карте." : "Кисть земли выключена."; }
        var toggle = new ToggleButton { Content = "Кисть земли", Margin = new Thickness(2), Padding = new Thickness(8, 4, 8, 4), Foreground = Ui.Text, Background = Ui.Field };
        // Checked/Unchecked, not Click: switching it from the keyboard or by UI Automation must turn the brush on too.
        stopBrush = () => toggle.IsChecked = false;
        toggle.Checked += (_, _) => { active = true; Push(); BrushOn?.Invoke(); }; toggle.Unchecked += (_, _) => { active = false; Push(); };
        stack.Children.Add(toggle);
        // The ground under the whole map: for a continent the sea. Land is painted over it, the eraser brings it back.
        var grounds = TerrainMaterials.All.Where(m => m.Kind == "paint" && m.Id != TerrainMaterials.Field).ToList(); // a field is painted by a village, never the whole land
        var bottom = new ComboBox { Margin = new Thickness(2), ToolTip = "Лежит под всей картой. Рисуйте поверх; ластик возвращает её. Одна заливка — одно «Отменить»." };
        System.Windows.Automation.AutomationProperties.SetName(bottom, "Основа карты");
        bottom.Items.Add("нет"); foreach (var m in grounds) bottom.Items.Add(m.Name);
        var showing = false;
        void ShowGround() { showing = true; bottom.SelectedIndex = 1 + grounds.FindIndex(m => m.Id == session.Project?.Spaces[0].Ground); showing = false; }
        bottom.SelectionChanged += (_, _) =>
        {
            if (showing || session.Project is null || bottom.SelectedIndex < 0) return;
            var chosen = bottom.SelectedIndex == 0 ? null : grounds[bottom.SelectedIndex - 1];
            session.Apply([EditorSession.Op("world.ground") with { Ground = chosen?.Id }], chosen is null ? "Основа карты убрана." : $"Основа карты: {chosen.Name}.");
        };
        session.ProjectChanged += ShowGround; ShowGround();
        stack.Children.Add(Ui.Label("Основа карты (море материка)")); stack.Children.Add(bottom);
        // A whole continent at once: a picture whose colours are grounds. It can be saved, corrected in any drawing program and loaded again.
        foreach (var covers in new[] { false, true })
        {
            var what = covers ? "Карта лесов и гор" : "Карта земли"; var op = covers ? "world.coverMap" : "world.groundMap";
            string? IdOf(ProjectDocument p) => covers ? p.Spaces[0].CoverMapAssetId : p.Spaces[0].GroundMapAssetId;
            var lies = Ui.Label("", true, 11);
            void ShowMap() => lies.Text = session.Project is { } p && IdOf(p) is not null
                ? $"{what}: есть, на мир {p.Spaces[0].Width / 1000:0.#} × {p.Spaces[0].Depth / 1000:0.#} км. " + (covers ? "Кисть леса и гор рисует поверх, «Убрать лес и горы» стирает." : "Кисть рисует поверх, ластик возвращает её.") : $"{what}: нет.";
            session.ProjectChanged += ShowMap; ShowMap();
            stack.Children.Add(Ui.Label($"{what} (картинка всего материка)")); stack.Children.Add(lies);
            var load = Ui.Button("Загрузить PNG…", () =>
            {
                if (session.Project is not { } p) return;
                var dialog = new Microsoft.Win32.OpenFileDialog { Filter = $"{what} PNG|*.png" }; if (dialog.ShowDialog() != true) return;
                try
                {
                    using var stream = File.OpenRead(dialog.FileName);
                    var frame = new FormatConvertedBitmap(BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0], PixelFormats.Bgra32, null, 0);
                    if (frame.PixelWidth > GroundMap.MaxSide || frame.PixelHeight > GroundMap.MaxSide) { session.Say($"{what}: не больше {GroundMap.MaxSide} точек в стороне."); return; }
                    var pixels = new byte[frame.PixelWidth * frame.PixelHeight * 4]; frame.CopyPixels(pixels, frame.PixelWidth * 4, 0); SwapRedBlue(pixels);
                    var map = GroundMap.FromColors(frame.PixelWidth, frame.PixelHeight, pixels, covers);
                    var asset = covers ? session.Repository.ImportCoverMap(p.Id, map) : session.Repository.ImportGroundMap(p.Id, map);
                    session.Apply([EditorSession.Op(op) with { AssetId = asset.Id }], $"{what} загружена.");
                }
                catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException) { session.Say(e.Message); }
            });
            var save = Ui.Button("Сохранить PNG…", () =>
            {
                try
                {
                    if (session.Project is not { } p || (covers ? session.Repository.CoverMapOf(p) : session.Repository.GroundMapOf(p)) is not { } map) { session.Say($"{what}: у этого мира её нет."); return; }
                    var dialog = new Microsoft.Win32.SaveFileDialog { Filter = $"{what} PNG|*.png", FileName = what + ".png" }; if (dialog.ShowDialog() != true) return;
                    var pixels = map.ToColors(); SwapRedBlue(pixels);
                    var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(map.Width, map.Height, 96, 96, PixelFormats.Bgra32, null, pixels, map.Width * 4)));
                    using var file = File.Create(dialog.FileName); encoder.Save(file); session.Say($"{what} сохранена. Цвета — те же, что у кистей.");
                }
                catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { session.Say(e.Message); }
            });
            var remove = Ui.Button("Убрать", () => { if (session.Project is { } p && IdOf(p) is not null) session.Apply([EditorSession.Op(op)], $"{what} убрана."); });
            System.Windows.Automation.AutomationProperties.SetName(load, what + ": загрузить PNG"); System.Windows.Automation.AutomationProperties.SetName(save, what + ": сохранить PNG"); System.Windows.Automation.AutomationProperties.SetName(remove, what + ": убрать");
            stack.Children.Add(Ui.Row(load, save, remove));
        }
        // The height of the land: a grey picture of 16 bits, grey = (metres + 100) × 20. Without it the land is flat.
        {
            const string what = "Карта высоты";
            var lies = Ui.Label("", true, 11);
            void ShowHeight() => lies.Text = session.Project is { } p && p.Spaces[0].HeightMapAssetId is not null
                ? $"{what}: есть. Кисти «Высота» правят её поверх, каждый мазок отменяется." : $"{what}: нет, земля ровная. Кисти «Высота» поднимают и опускают её и без карты.";
            session.ProjectChanged += ShowHeight; ShowHeight();
            stack.Children.Add(Ui.Label($"{what} (серая картинка 16 бит: метры + 100, умноженные на 20)")); stack.Children.Add(lies);
            var load = Ui.Button("Загрузить PNG…", () =>
            {
                if (session.Project is not { } p) return;
                var dialog = new Microsoft.Win32.OpenFileDialog { Filter = $"{what} PNG|*.png" }; if (dialog.ShowDialog() != true) return;
                try
                {
                    using var stream = File.OpenRead(dialog.FileName);
                    var frame = new FormatConvertedBitmap(BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0], PixelFormats.Gray16, null, 0);
                    if (frame.PixelWidth > GroundMap.MaxSide || frame.PixelHeight > GroundMap.MaxSide) { session.Say($"{what}: не больше {GroundMap.MaxSide} точек в стороне."); return; }
                    var grey = new ushort[frame.PixelWidth * frame.PixelHeight]; frame.CopyPixels(grey, frame.PixelWidth * 2, 0);
                    var asset = session.Repository.ImportHeightMap(p.Id, HeightMap.FromGray(frame.PixelWidth, frame.PixelHeight, grey));
                    session.Apply([EditorSession.Op("world.heightMap") with { AssetId = asset.Id }], $"{what} загружена.");
                }
                catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException) { session.Say(e.Message); }
            });
            var save = Ui.Button("Сохранить PNG…", () =>
            {
                try
                {
                    if (session.Project is not { } p || session.Repository.HeightMapOf(p) is not { } map) { session.Say($"{what}: у этого мира её нет."); return; }
                    var dialog = new Microsoft.Win32.SaveFileDialog { Filter = $"{what} PNG|*.png", FileName = what + ".png" }; if (dialog.ShowDialog() != true) return;
                    var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(map.Width, map.Height, 96, 96, PixelFormats.Gray16, null, map.ToGray(), map.Width * 2)));
                    using var file = File.Create(dialog.FileName); encoder.Save(file); session.Say($"{what} сохранена. Мазки кистей «Высота» в неё не входят, они лежат поверх.");
                }
                catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { session.Say(e.Message); }
            });
            var remove = Ui.Button("Убрать", () => { if (session.Project is { } p && p.Spaces[0].HeightMapAssetId is not null) session.Apply([EditorSession.Op("world.heightMap")], $"{what} убрана, земля снова ровная."); });
            System.Windows.Automation.AutomationProperties.SetName(load, what + ": загрузить PNG"); System.Windows.Automation.AutomationProperties.SetName(save, what + ": сохранить PNG"); System.Windows.Automation.AutomationProperties.SetName(remove, what + ": убрать");
            stack.Children.Add(Ui.Row(load, save, remove));
        }
        RadioButton? rockBrush = null;
        // Choosing what ridge to draw means wanting to draw it: the brush of the mountains is taken up, whatever was in hand.
        void TakeRidge() { if (rockBrush is not null) rockBrush.IsChecked = true; toggle.IsChecked = true; }
        // Grounds drawn with the terrain pack's tiles; below them the rule brushes, which change only how the ground is walked.
        foreach (var (title, kinds) in new[] { ("Земля", new[] { "paint" }), ("Лес", new[] { "forest" }), ("Горы", new[] { "mountain", "cover_erase" }), ("Проход", new[] { "pass" }), ("Подъём на обрыв (щелчок по стене)", new[] { "climb" }), ("Туман", new[] { "mist" }), ("Высота", new[] { "height" }), ("Правила и ластик", new[] { "mask", "erase" }) })
        {
            var group = new GroupBox { Header = title }; var materials = new WrapPanel(); group.Content = materials; stack.Children.Add(group);
            foreach (var m in TerrainMaterials.All.Where(m => kinds.Contains(m.Kind) && !(m.Kind == "mountain" && TerrainCovers.Rows[m.Id].Length == 0)))
            {
                var swatch = new System.Windows.Shapes.Rectangle { Width = 10, Height = 10, Margin = new Thickness(0, 0, 4, 0), Fill = new SolidColorBrush(Color.FromRgb(m.Base.R, m.Base.G, m.Base.B)) };
                var label = new StackPanel { Orientation = Orientation.Horizontal }; label.Children.Add(swatch); label.Children.Add(new TextBlock { Text = m.Name, Foreground = Ui.Text });
                var rules = m.Kind == "climb" ? "щёлкните по стене обрыва, обращённой вниз экрана: встанет у её края и откроет путь наверх; ещё один щелчок по ней убирает, щелчок другим видом заменяет" : m.Kind == "mist" ? "низкий туман, медленно плывёт в игре; в редакторе видна бледная дымка; ходить не мешает; «Ластик» убирает" : m.Kind == "pass" ? "прорезает горы, камни, лес и обрывы; земля остаётся своей; воду, дома и стены не трогает. Гора или обрыв поверх снова закроет" : m.Kind == "height" ? m.Id switch { "height_raise" => $"поднимает землю: на {Relief.Push * 100:0}% радиуса за мазок", "height_lower" => $"опускает землю: на {Relief.Push * 100:0}% радиуса за мазок", "height_flat" => "ровняет до высоты, где начат мазок", "height_cliff" => $"стенка {Relief.Cliff:0.#} м по краю мазка, не пройти; новый мазок рядом продолжает ту же стенку, на воде — водопад", "height_cliff_high" => $"стенка {Relief.HighCliff:0.#} м по краю мазка, не пройти; новый мазок рядом продолжает ту же стенку, на воде — водопад", _ => "сглаживает бугры и ямы" } : m.Kind == "forest" ? "растёт поверх земли, деревья не пускают" : m.Kind == "mountain" ? "стоят поверх земли, не пройти" : m.Kind == "cover_erase" ? "стирает лес и горы, землю не трогает" : m.Kind == "erase" ? "стирает всё, что нарисовано раньше: землю, дороги, лес, горы, подъёмы и обрывы" : (m.Passability switch { "water" => "не пройти", "blocked" => "не пройти", _ => "проходимо" }) + (m.Speed is { } speed ? $", скорость ×{speed:0.##}" : "");
                var button = new RadioButton { Content = label, GroupName = "terrain", IsChecked = m.Id == material, Margin = new Thickness(4), ToolTip = $"{m.Name}: {rules}" };
                System.Windows.Automation.AutomationProperties.SetName(button, m.Name);
                var key = m.Id; button.Checked += (_, _) => { material = key; if (key == PassKit.Brush && radius is < PassKit.Narrowest or > PassKit.Widest) SetRadius(PassKit.Usual); if (ClimbKit.Is(key)) SetRadius(ClimbKit.Radius); Push(); }; if (key == "mount_rock") rockBrush = button;
                materials.Children.Add(button);
            }
            if (title == "Горы") stack.Children.Add(Mountains());
        }
        UIElement Mountains()
        {
            var box = new GroupBox { Header = "Хребет — кисть «Каменные горы»" }; var inside = new StackPanel(); box.Content = inside;
            void Choice(string name, (string Id, string Name, string Tip)[] options, Func<string> now, Action<string> set)
            {
                inside.Children.Add(Ui.Label(name)); var row = new WrapPanel(); inside.Children.Add(row);
                foreach (var (id, title, tip) in options)
                {
                    var button = new RadioButton { Content = new TextBlock { Text = title, Foreground = Ui.Text }, GroupName = "mountain-" + name, IsChecked = id == now(), Margin = new Thickness(4), ToolTip = tip };
                    System.Windows.Automation.AutomationProperties.SetName(button, title); button.Checked += (_, _) => { set(id); TakeRidge(); }; button.Click += (_, _) => TakeRidge(); row.Children.Add(button); // a click on what is chosen already counts too
                }
            }
            Choice("Высота", [("crag", "Скалы", "до 14 м"), ("mount", "Горы", "до 36 м"), ("giant", "Исполины", "до 70 м: вблизи видно подножие и стену, вершину — издалека")], () => mountainSize, v => mountainSize = v);
            Choice("Характер", [("peaks", "Пики", "вершина за вершиной вдоль мазка"), ("ridge", "Гряда", "длинный гребень, вершины редко"), ("massif", "Массив", "широкая гора в две цепи"), ("lone", "Одинокая", "одна вершина посередине мазка")], () => mountainForm, v => mountainForm = v);
            inside.Children.Add(Ui.Button("Другой вариант", () =>
            {
                // The last mountain again at the same place, with the chosen height and form: one step of Undo.
                mountainSeed = mountainSeed % 1000000 + 1;
                if (session.Project?.TerrainStrokes.LastOrDefault(s => s.Mountain is not null) is not { } last) { session.Say("Сначала проведите хребет кистью «Каменные горы»."); return; }
                session.Apply([EditorSession.Op("terrain.remove") with { TerrainStrokeId = last.Id },
                    EditorSession.Op("terrain.paint") with { TerrainStroke = last with { Id = "terrain-" + Guid.NewGuid().ToString("N"), Mountain = MountainFor(last.Material) } }], "Последний хребет собран по-другому.");
            }));
            inside.Children.Add(Ui.Label("Выбор включает кисть «Каменные горы». Ведите линию: вдоль неё встанут горы нужной ширины даже от тонкой кисти. Широкая кисть заполняет горами всю область. Не пройти нигде; дорога поверх открывает перевал. Лес гору не стирает, стирает «Убрать лес и горы».", true, 11));
            return box;
        }
        // Each step of the slider multiplies: fine for a path, and still reaching the size of a continent's coast.
        var size = Ui.Label($"{radius:0.0} м");
        var radiusRow = Ui.SliderRow("Радиус", Math.Log(.2), Math.Log(500), Math.Log(radius), "", v => { var r = Math.Exp(v); radius = r < 10 ? Math.Round(r, 1) : Math.Round(r); size.Text = $"{radius:0.#} м"; Push(); }); radiusSlider = radiusRow.Slider; stack.Children.Add(radiusRow.Element);
        stack.Children.Add(size);
        stack.Children.Add(state);
        stack.Children.Add(Ui.Label("Земля рисуется тайлами пака terrain-pack-v1 с живым краем; поздний мазок ложится поверх. «Вода» и «Глубокая вода» не пускают; «Мелководье», «Болото», «Грязь», «Снег», «Песок» замедляют; «Дорога» ускоряет (×1.25). «Проход» прорезает горы, камни, лес и обрывы полосой 2–12 м. «Проходимо» открывает путь поверх воды и преград, «Преграда» закрывает, «Опасность» предупреждает — их видно только в редакторе. «Ластик» стирает мазки. Один мазок — одно «Отменить». Кисти «Высота» двигают землю вверх и вниз: на склонах ложатся свет и тень, в гору герой идёт медленнее. Лес и горы — области: каждое дерево движок ставит сам, на одном месте всегда одно и то же; в воде, на дороге и у домов ничего не растёт.", true, 11));
        Content = Ui.Scroll(stack);
    }
}

/// <summary>Project file: open/create, size, underlay, world law, publish.</summary>
public sealed class ProjectPanel : ContentControl
{
    private readonly EditorSession session;
    public ProjectPanel(EditorSession session) { this.session = session; session.ProjectChanged += Build; Build(); }
    private void Build()
    {
        var stack = new StackPanel();
        Content = Ui.Scroll(stack);
        stack.Children.Add(Ui.Title("Проект"));
        var projects = session.Repository.List();
        var open = new ComboBox { ItemsSource = projects.Select(p => $"{p.Name} · r{p.Revision}").ToList(), SelectedIndex = projects.FindIndex(p => p.Id == session.Project?.Id) };
        open.SelectionChanged += (_, _) => { if (open.SelectedIndex >= 0 && projects[open.SelectedIndex].Id != session.Project?.Id) session.Open(projects[open.SelectedIndex].Id); };
        stack.Children.Add(Ui.Label("Открыть")); stack.Children.Add(open);
        if (session.Project is { } p)
        {
            var settings = new GroupBox { Header = "Мир" }; var s = new StackPanel(); settings.Content = s; stack.Children.Add(settings);
            var name = new TextBox { Text = p.Name }; s.Children.Add(Ui.Label("Название")); s.Children.Add(name);
            var width = Ui.Number("Ширина, м", p.Spaces[0].Width); var depth = Ui.Number("Глубина, м", p.Spaces[0].Depth);
            s.Children.Add(width.Element); s.Children.Add(depth.Element);
            s.Children.Add(Ui.Button("Применить название и размер", () => session.Apply([
                EditorSession.Op("project.rename") with { Name = name.Text.Trim() },
                EditorSession.Op("world.resize") with { Width = Math.Max(1, Ui.Read(width.Box, p.Spaces[0].Width)), Depth = Math.Max(1, Ui.Read(depth.Box, p.Spaces[0].Depth)) }], "Мир обновлён.")));
            s.Children.Add(Ui.Button("Подложка PNG/JPEG…", () =>
            {
                var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Изображения|*.png;*.jpg;*.jpeg" };
                if (dialog.ShowDialog() != true) return;
                try { var asset = session.Repository.ImportReference(p.Id, File.ReadAllBytes(dialog.FileName)); session.Apply([EditorSession.Op("world.reference") with { AssetId = asset.Id }], "Подложка добавлена."); }
                catch (Exception e) when (e is IOException or InvalidDataException) { session.Say(e.Message); }
            }));
            var law = new GroupBox { Header = "Закон мира: размеры и коллизии" }; var l = new StackPanel(); law.Content = l; stack.Children.Add(law);
            var result = Ui.Label("1 м = 100 ед. Composer, чиби 2.22 м. Коллайдер у основания картинки.", true, 11); l.Children.Add(result);
            l.Children.Add(Ui.Row(
                Ui.Button("Проверить", () => { var plan = WorldLawCommand.Plan(p, session.Library); result.Text = Summary(plan); }),
                Ui.Button("Привести мир к закону", () => { var plan = WorldLawCommand.Plan(p, session.Library); if (plan.Operations.Count == 0) result.Text = "Всё уже по закону."; else session.Apply(plan.Operations, "Мир приведён к закону: " + Summary(plan)); })));
            var carry = new GroupBox { Header = "Сумка, вес и мешочки" }; var cr = new StackPanel(); carry.Content = cr; stack.Children.Add(carry); var own = InventoryRules.Of(p);
            cr.Children.Add(Ui.Label("Предел веса = базовый + Сила + Телосложение героя.", true, 11));
            TextBox Amount(string label, double value) { var row = Ui.Number(label, value); System.Windows.Automation.AutomationProperties.SetName(row.Box, label); cr.Children.Add(row.Element); return row.Box; }
            var baseKg = Amount("Базовый предел, кг", own.BaseKg); var slow = Amount("Медленнее при перегрузе, %", Math.Round(own.Slow * 100, 2)); var hard = Amount("Больше не поднять, % от предела", Math.Round(own.Hard * 100, 2)); var places = Amount("Мест в сумке", own.Places);
            var ofMaterial = Amount("Материалов на место", own.MaterialStack); var ofPotion = Amount("Зелий на место", own.ConsumableStack); var merge = Amount("Один мешочек, если ближе, м", own.Merge);
            var life = Amount("Мешочек исчезает через, с", own.LifeSeconds); var farM = Amount("Герой ушёл дальше, м", own.FarMetres); var farS = Amount("…тогда исчезает через, с", own.FarSeconds); var rare = Amount("Не исчезает с редкости (1–6; 7 — все исчезают)", own.KeepRarity);
            void SaveCarry(InventorySettings? value, string done)
            {
                if (p.Gameplay is not { } gameplay) { session.Say("Сначала назначьте героя: «Персонажи» → «Сделать героем игры»."); return; }
                session.Apply([EditorSession.Op("gameplay.set") with { Gameplay = gameplay with { Inventory = value } }], done);
            }
            cr.Children.Add(Ui.Row(Ui.Button("Сохранить сумку и вес", () => SaveCarry(new()
            {
                BaseCarryKg = Math.Clamp(Ui.Read(baseKg, own.BaseKg), 0, 100000), OverweightSlowPercent = Math.Clamp(Ui.Read(slow, own.Slow * 100), 0, 95), HardLimitPercent = Math.Clamp(Ui.Read(hard, own.Hard * 100), 100, 10000), Places = (long)Math.Clamp(Ui.Read(places, own.Places), 1, 100),
                MaterialStack = (long)Math.Clamp(Ui.Read(ofMaterial, own.MaterialStack), 1, 1000), ConsumableStack = (long)Math.Clamp(Ui.Read(ofPotion, own.ConsumableStack), 1, 1000), MergeMetres = Math.Clamp(Ui.Read(merge, own.Merge), 0, 100),
                LifeSeconds = Math.Clamp(Ui.Read(life, own.LifeSeconds), 1, 1000000), FarMetres = Math.Clamp(Ui.Read(farM, own.FarMetres), 1, 100000), FarSeconds = Math.Clamp(Ui.Read(farS, own.FarSeconds), 1, 1000000), KeepRarity = (long)Math.Clamp(Ui.Read(rare, own.KeepRarity), 1, 7)
            }, "Правила сумки сохранены.")), Ui.Button("Как задумано", () => SaveCarry(null, "Правила сумки — исходные."))));
            // Heights in chibi: what the brush and «Привести мир к закону» give each kind of asset.
            var scale = new GroupBox { Header = "Рост по чиби" }; var sc = new StackPanel(); scale.Content = sc; stack.Children.Add(scale);
            sc.Children.Add(Ui.Label($"Чиби — {WorldLaw.ChibiHeight:0.00} м: чуть ниже двери. Дерево выше одноэтажного дома. Дом с отмеченной дверью (Библиотека → дом → «Рост по двери») растёт так, чтобы дверь была ростом «Дверь». Деревья и кусты — по таблице; прочие дома — как нарисованы в Composer, пока им не выбран класс. Новые объекты кисти берут рост отсюда; уже стоящие — «Привести мир к закону».", true, 11));
            var boxes = new List<(ScaleClass Class, TextBox Box)>();
            foreach (var cls in ChibiScale.Classes(p))
            {
                var row = Ui.Number(cls.Name + $" ({ChibiScale.Metres(cls.Chibi):0.0} м), чиби", cls.Chibi);
                System.Windows.Automation.AutomationProperties.SetName(row.Box, "Рост в чиби: " + cls.Name);
                boxes.Add((cls, row.Box)); sc.Children.Add(row.Element);
            }
            var problems = ChibiScale.Problems(p);
            if (problems.Count > 0) sc.Children.Add(Ui.Label("⚠ " + string.Join(" ", problems), true, 11));
            sc.Children.Add(Ui.Button("Сохранить рост", () =>
            {
                var next = p;
                foreach (var (cls, box) in boxes)
                    if (Math.Abs(Ui.Read(box, cls.Chibi) - cls.Chibi) > 1e-9) next = next with { WorldScale = ChibiScale.WithClass(next, cls.Id, Math.Clamp(Ui.Read(box, cls.Chibi), .05, 30)) };
                if (ReferenceEquals(next, p)) { session.Say("Рост не изменился."); return; }
                session.Apply([EditorSession.Op("scale.set") with { WorldScale = next.WorldScale }], "Таблица роста сохранена. «Привести мир к закону» подгонит уже стоящие объекты.");
            }, "Записывает таблицу в проект; одно «Отменить»"));
        }
        var create = new GroupBox { Header = "Новый проект" }; var c = new StackPanel(); create.Content = c; stack.Children.Add(create);
        var newName = new TextBox { Text = "Новый мир" }; var nw = Ui.Number("Ширина, м", 256); var nd = Ui.Number("Глубина, м", 256);
        c.Children.Add(newName); c.Children.Add(nw.Element); c.Children.Add(nd.Element);
        c.Children.Add(Ui.Button("Создать", () => session.CreateProject(newName.Text.Trim().Length > 0 ? newName.Text.Trim() : "Новый мир", Math.Max(1, Ui.Read(nw.Box, 256)), Math.Max(1, Ui.Read(nd.Box, 256)))));
    }
    private static string Summary(WorldLawPlan plan) => $"Размер по закону: {plan.Resized}, коллайдеров: {plan.Colliders}, поверхностей опущено под персонажей: {plan.Grounded}, не опознано: {plan.Unknown.Count}" + (plan.Unknown.Count > 0 ? " (" + string.Join(", ", plan.Unknown.Take(6)) + ")" : "");
}

/// <summary>Play: publish + run the C# world in the map; HUD with skills, quests, bag and log.</summary>
public sealed class PlayPanel : ContentControl
{
    private readonly EditorSession session;
    private readonly NativeViewport viewport;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly StackPanel hud = new(); private bool skyOpen = Environment.GetEnvironmentVariable("THEEND_DEBUG_CLOCK") == "1";
    private readonly Button start, stop;
    private ProjectDocument? playing;
    private readonly Button save;
    private readonly ComboBox saves = new() { Margin = new Thickness(0, 4, 0, 4) };
    private string? savesOf;
    public PlayPanel(EditorSession session, NativeViewport viewport)
    {
        this.session = session; this.viewport = viewport;
        var stack = new StackPanel();
        start = Ui.Button("▶ Играть (F5)", () => _ = Start()); stop = Ui.Button("■ Стоп (Shift+F5)", Stop); stop.IsEnabled = false;
        stack.Children.Add(Ui.Row(start, stop));
        save = Ui.Button("💾 Сохранить игру", SaveGame); save.IsEnabled = false;
        stack.Children.Add(Ui.Row(save, Ui.Button("📂 Загрузить", () => _ = LoadGame())));
        stack.Children.Add(saves);
        FillSaves();
        session.ProjectChanged += () => { if (session.Project?.Id != savesOf) FillSaves(); };
        stack.Children.Add(Ui.Label("ПКМ — идти / атаковать / говорить · Q W E R A S D F — умения: зажать, отпустить · K — навыки · Z — оружие · X — стоп · колесо — масштаб", true, 11));
        stack.Children.Add(EditorSettingsPanel.Volumes(session));
        stack.Children.Add(hud);
        Content = Ui.Scroll(stack);
        timer.Tick += (_, _) => Refresh();
        IsVisibleChanged += (_, _) => { if (IsVisible) Dispatcher.BeginInvoke(Refresh); };
    }
    /// <param name="from">A place of the map to start at; without it the hero appears at the spawn point.</param>
    public async Task Start((double X, double Z)? from = null)
    {
        if (session.PlaySessionId is null) session.CompleteRecipes();
        if (session.Project is not { } p || session.PlaySessionId is not null) return;
        start.IsEnabled = false; session.Say("Публикация мира… (первый раз большой мир копирует ассеты один раз)");
        try
        {
            var package = await Task.Run(() => session.Sessions.Publish(p.Id, p.Revision));
            Attach(session.Sessions.Play(package.Id, from));
            session.Say("Игра запущена. Esc — выйти, Tab — панель игры.");
        }
        catch (Exception e) when (e is InvalidDataException or IOException or KeyNotFoundException) { session.Say(e.Message); start.IsEnabled = true; }
    }
    /// <summary>The game started: its HUD should come into view.</summary>
    public event Action? Started;
    private void Attach(PlaySnapshot play)
    {
        session.PlaySessionId = play.Session.Id; playing = TheEnd.Runtime.Library.Goods.Known(play.Package.Project);
        viewport.AttachPlay(play.Session.Id, session.Sessions, play.Package, session.Library);
        start.IsEnabled = false; stop.IsEnabled = true; save.IsEnabled = true; timer.Start();
        Started?.Invoke();
    }
    public void Stop()
    {
        if (session.PlaySessionId is { } id) { try { session.Sessions.Stop(id); } catch (KeyNotFoundException) { } }
        session.PlaySessionId = null; playing = null; viewport.DetachPlay(); timer.Stop(); hud.Children.Clear(); start.IsEnabled = true; stop.IsEnabled = false; save.IsEnabled = false; session.Say("Игра остановлена.");
    }
    private void SaveGame()
    {
        if (session.PlaySessionId is not { } id) return;
        try { var saved = session.Sessions.Save(id); FillSaves(); session.Say($"Игра сохранена (такт {saved.WorldTick})."); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or KeyNotFoundException) { session.Say("Не сохранено: " + e.Message); }
    }
    private async Task LoadGame()
    {
        if (saves.SelectedItem is not ComboBoxItem { Tag: string saveId } || session.Project is not { } p) { session.Say("Сохранений этого проекта нет."); return; }
        if (session.PlaySessionId is not null) Stop();
        session.CompleteRecipes(); p = session.Project ?? p;
        start.IsEnabled = false; session.Say("Загрузка сохранения…");
        try
        {
            var package = await Task.Run(() => session.Sessions.Publish(p.Id, p.Revision));
            var (play, notice) = session.Sessions.ContinueOn(saveId, package);
            Attach(play);
            session.Say(notice ?? "Сохранение загружено.");
        }
        catch (Exception e) when (e is InvalidDataException or IOException or KeyNotFoundException or FormatException or System.Text.Json.JsonException) { session.Say("Не загружено: " + e.Message); start.IsEnabled = true; }
    }
    private void FillSaves()
    {
        savesOf = session.Project?.Id;
        saves.Items.Clear();
        if (savesOf is null) return;
        foreach (var entry in session.Sessions.SavesOf(savesOf))
            saves.Items.Add(new ComboBoxItem { Tag = entry.Save.Id, Content = $"{entry.SavedAtUtc.ToLocalTime():dd.MM HH:mm} · такт {entry.Save.WorldTick} · золото {entry.Save.World?.Gold ?? 0}" });
        if (saves.Items.Count > 0) saves.SelectedIndex = 0;
    }
    private void Refresh()
    {
        if (session.PlaySessionId is not { } id) return;
        if (session.Sessions.FrameAt(id) is null) { Stop(); return; }
        // Hidden while the game has the whole window: nobody sees it, and building it would hold up the map's frames.
        if (!IsVisible) return;
        GameSave save;
        try { save = session.Sessions.Snapshot(id); } catch (KeyNotFoundException) { Stop(); return; }
        if (save.World is not { } world) return;
        if (playing is not { } package) return;
        hud.Children.Clear();
        var hero = world.Actors[0];
        hud.Children.Add(new ProgressBar { Minimum = 0, Maximum = hero.MaxHp, Value = hero.Hp, Height = 14, Foreground = Ui.Good, Background = Ui.Field, Margin = new Thickness(0, 6, 0, 2) });
        hud.Children.Add(Ui.Label($"Здоровье {Math.Ceiling(hero.Hp)}/{hero.MaxHp} · Золото {world.Gold} · Опыт {world.Xp} · 🕒 {world.WorldHour ?? 8:00}:00, {DayLight.Name(world.WorldHour ?? 8)}{(world.Rain > .2 ? ", дождь" : "")} (День {world.WorldDay ?? 1}){(world.Arena is { } a ? $" · Арена: волна {a.Wave + 1}" : "")}{(world.CombatMode ? " · ⚔" : "")}"));
        var clockRow = new WrapPanel { Margin = new Thickness(0, 2, 0, 2) };
        clockRow.Children.Add(Ui.Label("Время суток: ", true, 11));
        foreach (var (hr, label) in new[] { (8L, "Утро 08:00"), (14L, "День 14:00"), (20L, "Вечер 20:00"), (23L, "Ночь 23:00") })
        {
            var hVal = hr;
            clockRow.Children.Add(Ui.Button(label, () =>
            {
                if (session.PlaySessionId is { } sid) session.Sessions.Input(sid, new PlayerInput { Type = "setWorldHour", WorldHour = hVal });
            }));
        }
        foreach (var (kind, label) in new[] { ("rain", "Дождь"), ("clear", "Ясно"), ("auto", "Погода сама") })
            clockRow.Children.Add(Ui.Button(label, () => { if (session.PlaySessionId is { } sid) session.Sessions.Input(sid, new PlayerInput { Type = "setWeather", TargetId = kind }); }));
        // Time and weather are the world's own business; the buttons are a tool for the author, folded away.
        var skyTools = new Expander { Header = "Проверить время и погоду", IsExpanded = skyOpen, Content = clockRow, Foreground = Ui.Text };
        skyTools.Expanded += (_, _) => skyOpen = true; skyTools.Collapsed += (_, _) => skyOpen = false; hud.Children.Add(skyTools);

        if (world.ActiveDialogue is { } activeDlg)
        {
            var dlgBox = new GroupBox { Header = $"💬 Диалог: {activeDlg.SpeakerName}", Margin = new Thickness(0, 4, 0, 4) };
            var db = new StackPanel(); dlgBox.Content = db;
            db.Children.Add(new TextBlock { Text = activeDlg.Text, TextWrapping = TextWrapping.Wrap, Foreground = Ui.Text, Margin = new Thickness(0, 0, 0, 6) });
            foreach (var ch in activeDlg.Choices)
            {
                var choiceId = ch.Id;
                var btn = Ui.Button(ch.Available ? $"▶ {ch.Text}" : $"🔒 {ch.Text} ({ch.LockedReason})", () =>
                {
                    if (session.PlaySessionId is not { } sid) return;
                    try { session.Sessions.Input(sid, new PlayerInput { Type = "chooseDialogue", DialogueId = activeDlg.DialogueId, ChoiceId = choiceId }); }
                    catch (InvalidDataException e) { session.Say(e.Message); }
                });
                btn.IsEnabled = ch.Available;
                db.Children.Add(btn);
            }
            db.Children.Add(Ui.Button("Завершить разговор", () =>
            {
                if (session.PlaySessionId is { } sid) session.Sessions.Input(sid, new PlayerInput { Type = "closeDialogue" });
            }));
            hud.Children.Add(dlgBox);
        }
        var heroDef = package.Characters.FirstOrDefault(c => c.Id == hero.CharacterId);
        var skills = new UniformGrid { Columns = 4, Margin = new Thickness(0, 4, 0, 4) };
        for (var i = 0; i < SkillRules.Slots; i++)
        {
            var skill = SkillRules.At(package, world, i);
            var cd = skill is null ? 0 : hero.Cooldowns.FirstOrDefault(c => c.SkillId == skill.Id)?.Remaining ?? 0;
            skills.Children.Add(new Border { Margin = new Thickness(2), Padding = new Thickness(4), BorderBrush = Ui.Border, BorderThickness = new Thickness(1), Background = cd > 0 ? Ui.Field : Ui.Selected,
                Child = new TextBlock { Text = $"{SkillRules.Keys[i]}\n{skill?.Name ?? "—"}\n{(cd > 0 ? $"{cd:0.0} с" : skill is null ? "" : "готово")}", TextAlignment = TextAlignment.Center, Foreground = Ui.Text, FontSize = 11, TextWrapping = TextWrapping.Wrap } });
        }
        hud.Children.Add(skills);
        if (world.ActiveInteraction is { } activeInter)
        {
            var interBox = new GroupBox { Header = $"Событие: {activeInter.Title}", Margin = new Thickness(0, 4, 0, 4) };
            var ib = new StackPanel(); interBox.Content = ib;
            ib.Children.Add(new TextBlock { Text = activeInter.Description, TextWrapping = TextWrapping.Wrap, Foreground = Ui.Text, Margin = new Thickness(0, 0, 0, 4) });
            foreach (var ch in activeInter.Choices)
            {
                var choiceId = ch.Id;
                var btn = Ui.Button(ch.Available ? $"▶ {ch.Text}" : $"🔒 {ch.Text} ({ch.LockedReason})", () =>
                {
                    if (session.PlaySessionId is not { } sid) return;
                    try { session.Sessions.Input(sid, new PlayerInput { Type = "chooseInteraction", InteractionId = activeInter.InteractionId, ChoiceId = choiceId }); }
                    catch (InvalidDataException e) { session.Say(e.Message); }
                });
                btn.IsEnabled = ch.Available;
                ib.Children.Add(btn);
            }
            ib.Children.Add(Ui.Button("Закрыть", () =>
            {
                if (session.PlaySessionId is { } sid) session.Sessions.Input(sid, new PlayerInput { Type = "closeInteraction" });
            }));
            hud.Children.Add(interBox);
        }
        hud.Children.Add(Ui.Title("Задания"));
        var hintRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        hintRow.Children.Add(Ui.Label("Подсказки: ", true, 11));
        foreach (var (prefId, prefLabel) in new[] { ("all", "Все"), ("approximate", "Область"), ("text_only", "Текст"), ("off", "Выкл") })
        {
            var pId = prefId;
            var btn = Ui.Button((world.NavigationHintPreference ?? "all") == pId ? $"[{prefLabel}]" : prefLabel, () =>
            {
                if (session.PlaySessionId is { } sid) session.Sessions.Input(sid, new PlayerInput { Type = "setNavigationHintPreference", HintPreference = pId });
            });
            hintRow.Children.Add(btn);
        }
        hud.Children.Add(hintRow);
        var allQuestDefs = package.Quests.Concat(world.DynamicQuests.Select(d => d.Quest)).ToList();
        var visibleQuests = world.Quests.Where(q => q.IsHidden != true).ToList();
        if (visibleQuests.Count == 0) hud.Children.Add(Ui.Label("Поговорите с персонажами (ПКМ).", true));
        foreach (var q in visibleQuests)
        {
            var def = allQuestDefs.FirstOrDefault(x => x.Id == q.QuestId);
            if (def is null)
            {
                hud.Children.Add(Ui.Label($"⚠ {q.QuestId} (описание отсутствует)", true));
                continue;
            }
            var visStatus = q.KnownStatus ?? q.Status;
            var visStepId = q.KnownStepId ?? q.StepId;
            if (visStatus == "offered")
            {
                hud.Children.Add(Ui.Label($"❗ Предложено: {def.Name}"));
                if (def.OfferText.Length > 0) hud.Children.Add(Ui.Label($"    «{def.OfferText}»", true, 11));
                var qId = q.QuestId;
                hud.Children.Add(Ui.Row(
                    Ui.Button("✓ Принять", () => { if (session.PlaySessionId is { } sid) session.Sessions.Input(sid, new PlayerInput { Type = "acceptQuest", QuestId = qId }); }),
                    Ui.Button("✕ Отклонить", () => { if (session.PlaySessionId is { } sid) session.Sessions.Input(sid, new PlayerInput { Type = "declineQuest", QuestId = qId }); })));
                continue;
            }
            if (visStatus != "active")
            {
                hud.Children.Add(Ui.Label(visStatus == "completed" ? $"✓ {def.Name}" : visStatus == "unavailable" ? $"⊘ {def.Name} (недоступен)" : $"✗ {def.Name} (провален)", true));
                continue;
            }
            // Current stage: explicit steps or the simple objective chain.
            var step = def.Steps.FirstOrDefault(x => x.Id == visStepId);
            var objectives = step?.Objectives ?? (q.ObjectiveIndex < def.Objectives.Count ? [def.Objectives[(int)q.ObjectiveIndex]] : []);
            var dueTick = q.StepDeadlineDueTick ?? q.DeadlineDueTick;
            var dlVisibility = step?.Deadline?.Visibility ?? def.Deadline?.Visibility ?? "timer";
            var timerText = dueTick is { } due && dlVisibility != "hidden"
                ? $" · ⏳ {Math.Max(0, (due - save.WorldTick) / 30.0):0.0} с"
                : "";
            hud.Children.Add(Ui.Label($"• {def.Name}{(step is not null && step.Title.Length > 0 ? " — " + step.Title : "")}{timerText}"));
            foreach (var o in objectives)
            {
                var count = q.Counts.FirstOrDefault(c => c.ObjectiveId == o.Id)?.Count ?? (step is null ? q.Count : 0);
                var done = q.DoneObjectiveIds.Contains(o.Id);
                hud.Children.Add(Ui.Label($"    {(done ? "✓" : "○")} {o.Text}{(o.Count > 1 ? $" ({Math.Min(count, o.Count)}/{o.Count})" : "")}{(o.Optional == true ? " · необязательно" : "")}", done));
            }
        }
        void Send(string type, string? itemId = null, long? quantity = null)
        {
            if (session.PlaySessionId is not { } sid) return;
            try { session.Sessions.Input(sid, new PlayerInput { Type = type, ItemId = itemId, Quantity = quantity }); } catch (InvalidDataException e) { session.Say(e.Message); }
        }
        void WithPicture(Button button, ItemDefinition item, double size)
        {
            var words = (string)button.Content; System.Windows.Automation.AutomationProperties.SetName(button, words);
            var picture = viewport.ItemPictures.Of(item, size); DockPanel.SetDock(picture, Dock.Left);
            button.Content = new DockPanel { Children = { picture, new TextBlock { Text = words, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) } } };
        }
        string Traits(ItemDefinition item) =>
            string.Join(", ", new[] { item.Attacks.Count > 0 ? "урон " + string.Join("/", item.Attacks.Select(a => a.Damage.ToString("0.#"))) : item.Attack is { } attack ? $"урон {attack.Damage:0.#}" : null, item.Armor is > 0 ? $"броня {item.Armor:0.#}" : null, item.TwoHanded == true ? "двуручное" : null }.OfType<string>());
        // Combat mode: the weapon is in the hands and seen. Peace: the hands are empty.
        var mode = new WrapPanel { Margin = new Thickness(0, 6, 0, 2) };
        mode.Children.Add(Ui.Label(world.CombatMode ? "⚔ Боевой режим: оружие в руках " : "☮ Мирный режим: руки свободны ", true));
        mode.Children.Add(Ui.Button(world.CombatMode ? "Убрать оружие (Z)" : "Достать оружие (Z)", () => Send("toggleCombat")));
        hud.Children.Add(mode);
        if (world.CombatMode) hud.Children.Add(Ui.Label("ПКМ по врагу — бить, ПКМ по земле — идти. ЛКМ — щелчок перед ударом врага парирует, удержание — блок. F3 — отладка боя.", false));
        if (viewport.CombatDebug && world.Melee is { } melee)
            hud.Children.Add(Ui.Label($"Отладка боя: бьют {melee.Attackers} · проверок {melee.Queries} · тел проверено {melee.Candidates} · попаданий {melee.Hits} (за такт)", false));
        if (world.ShopNpcId is { } shopId && world.Actors.FirstOrDefault(a => a.Id == shopId) is { } trader && package.Characters.FirstOrDefault(c => c.Id == trader.CharacterId) is { } seller)
        {
            hud.Children.Add(Ui.Title($"Лавка: {seller.Name}"));
            var goods = new StackPanel();
            foreach (var good in (world.ShopPurse is null ? TheEnd.Runtime.Gameplay.GameWorld.SoldBy(seller) : world.ShopOffers.Select(o => o.Id)).Select(id => package.Items.FirstOrDefault(i => i.Id == id)).OfType<ItemDefinition>())
            {
                var slot = TheEnd.Runtime.Gameplay.EquipmentSlots.Of(good); var traits = Traits(good); var many = TheEnd.Runtime.Gameplay.InventoryRules.SoldBy(package, good); var cost = world.ShopOffers.FirstOrDefault(o => o.Id == good.Id)?.Price ?? good.Price * many;
                var buy = Ui.Button($"{good.Name}{(many > 1 ? $" ×{many}" : "")} — {cost} зол.{(slot is null ? "" : " · " + TheEnd.Runtime.Gameplay.EquipmentSlots.Name(slot).ToLowerInvariant())}{(traits.Length > 0 ? " · " + traits : "")}", () => Send("buyItem", good.Id, many));
                WithPicture(buy, good, 34); buy.IsEnabled = world.Gold >= cost; buy.HorizontalContentAlignment = HorizontalAlignment.Left; goods.Children.Add(buy);
            }
            hud.Children.Add(goods);
            hud.Children.Add(Ui.Button("Закрыть лавку", () => Send("closeShop")));
        }
        hud.Children.Add(Ui.Title("Снаряжение и сумка"));
        foreach (var (slot, worn) in new[] { ("mainHand", world.EquippedWeaponId), ("offHand", world.EquippedOffHandId), ("body", world.EquippedArmorId), ("head", world.EquippedHeadId), ("hands", world.EquippedHandsId) })
        {
            var row = new WrapPanel(); var def = worn is null ? null : package.Items.FirstOrDefault(i => i.Id == worn);
            if (def is not null) { var shown = viewport.ItemPictures.Of(def, 34); shown.Margin = new Thickness(0, 1, 6, 1); row.Children.Add(shown); }
            row.Children.Add(Ui.Label($"{TheEnd.Runtime.Gameplay.EquipmentSlots.Name(slot)}: {(worn is null ? "—" : def?.Name ?? worn)}{(def is not null && Traits(def) is { Length: > 0 } t ? $" ({t})" : "")} "));
            if (worn is not null) row.Children.Add(Ui.Button("снять", () => Send("unequip", worn)));
            hud.Children.Add(row);
        }
        var bag = new WrapPanel();
        foreach (var itemId in world.Bag.Distinct())
        {
            var def = package.Items.FirstOrDefault(i => i.Id == itemId); var n = world.Bag.Count(x => x == itemId);
            var action = def?.Kind is "weapon" or "armor" ? "equip" : def?.Kind is "consumable" or "quest" ? "use" : null;
            var button = Ui.Button($"{def?.Name ?? itemId}{(n > 1 ? $" ×{n}" : "")}{(def?.Kind == "quest" ? " 🔑" : "")}{(action == "equip" ? " · надеть" : action == "use" ? " · использовать" : "")}", () =>
            {
                if (action is null || session.PlaySessionId is not { } sid) return;
                try { session.Sessions.Input(sid, new PlayerInput { Type = action, ItemId = itemId }); } catch (InvalidDataException e) { session.Say(e.Message); }
            });
            if (def is not null) WithPicture(button, def, 34);
            button.IsEnabled = action is not null; bag.Children.Add(button);
        }
        hud.Children.Add(bag);
        hud.Children.Add(Ui.Title("Журнал"));
        foreach (var e in world.Log.AsEnumerable().Reverse().Take(14))
            hud.Children.Add(new TextBlock { Text = e.Text, TextWrapping = TextWrapping.Wrap, FontSize = 11, Foreground = e.Kind switch { "hit" => Ui.Bad, "quest" => Ui.Accent, "error" => Ui.Bad, _ => Ui.Text } });
    }
}
