using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

namespace TheEnd.EditorHost;

/// <summary>
/// The player's own windows over the map, opened by the buttons of the hero's corner: the hero (what is worn, the bag, one thing against another;
/// levels, stats and points) and the quests. All numbers come from <see cref="HeroRules"/>, the same the fight uses.
/// A popup, as the conversation is; rebuilt only when what it shows has changed.
/// </summary>
public sealed partial class PlayerWindows
{
    private readonly Popup popup = new() { Placement = PlacementMode.Relative, AllowsTransparency = true, StaysOpen = true };
    private readonly StackPanel body = new(); private readonly EditorSession session;
    private readonly NativeViewport map;
    private readonly Action<PlayerInput> send;
    private GameWorldState? world; private ProjectDocument? project; private string shown = "";
    private readonly Border frame; private readonly ScrollViewer whole; private ScrollViewer? bagScroll;
    /// <summary>The skill carried from the window to its button.</summary>
    private readonly Popup ghost = new() { Placement = PlacementMode.AbsolutePoint, AllowsTransparency = true, StaysOpen = true, IsHitTestVisible = false };
    private Point pressedAt; private bool carries;
    /// <summary>The thing looked at in the bag or on the hero, and the points put aside but not yet confirmed.</summary>
    private string? picked; private bool pickedWorn; private int pickedAt; private StatPoints pending = HeroRules.None;

    public PlayerWindows(NativeViewport map, EditorSession session, Action<PlayerInput> send)
    {
        this.map = map; this.session = session; this.send = send; popup.PlacementTarget = map;
        whole = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        popup.Child = frame = new Border { Background = Ui.Panel, BorderBrush = Ui.Accent, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(14, 10, 14, 10), Child = whole };
        System.Windows.Automation.AutomationProperties.SetName(popup.Child, "Окно игрока");
    }

    /// <summary>Opens the window, or closes it when it is the one open.</summary>
    public void Toggle(string id)
    {
        map.PlayerWindow = id == "" || id == map.PlayerWindow ? null : id; shown = ""; map.PickedSkill = map.PickedThing = null; ghost.IsOpen = false; pending = HeroRules.None;
        if (world is not null && project is not null) Update(world, project); else if (map.PlayerWindow is null) popup.IsOpen = false;
    }
    public void Reset() { popup.IsOpen = false; ghost.IsOpen = false; carries = false; map.PlayerWindow = null; unread = null; shown = ""; world = null; project = null; picked = null; pending = HeroRules.None; }
    public void Hide() { popup.IsOpen = false; ghost.IsOpen = false; }
    public void Activated() { shown = ""; if (world is not null && project is not null) Update(world, project); }

    public void Update(GameWorldState now, ProjectDocument of)
    {
        world = now; project = of; if (map.PlayerWindow != Reading) LaidAside();
        if (map.PlayerWindow is not { } id) { popup.IsOpen = false; shown = ""; return; }
        if (carries && popup.IsOpen) return; // The card in the hand must not be rebuilt under it.
        var text = id is PlayerHud.Bag or PlayerHud.Hero ? $"{id}|{now.Gold}|{now.Xp}|{now.SpentPoints}|{pending}|{picked}|{pickedWorn}|{pickedAt}|{string.Join(",", now.QuickSlots)}|{now.SpareWeaponId}|{now.SpareOffHandId}|{string.Join(",", now.BagStacks.Select(s => s.ItemId + "*" + s.Quantity))}|{string.Join(",", Worn(now).Select(w => w.Id))}"
            : id == Reading ? $"r|{reading}|{page}"
            : id == PlayerHud.Wait ? $"w|{now.WorldHour}|{now.WorldDay}|{now.WaitingUntil is null}"
            : id == PlayerHud.Cheats ? $"c|{now.Cheats}|{CraftsShown(now)}|{now.Forge is not { SmithId: null }}"
            : id == PlayerHud.Trades ? $"t|{now.Gold}|{now.Xp}|{now.SpentPoints}|{craftId}|{craftSkill}|{CraftsShown(now)}"
            : id == PlayerHud.Options ? $"o|{PlayerHud.Liked.Bottom}"
            : id == PlayerHud.Horse ? HorseSignature(now)
            : id == PlayerHud.Skills ? $"s|{map.PickedSkill}|{string.Join(",", now.SkillSlots)}|{now.EquippedWeaponId}|{now.EquippedOffHandId}|{string.Join(",", SkillRules.Of(of, now).Select(s => s.Id))}"
            : "q|" + string.Join(";", now.Quests.Select(q => $"{q.QuestId},{q.IsHidden},{q.KnownStatus ?? q.Status},{q.KnownStepId ?? q.StepId},{q.ObjectiveIndex},{q.Count},{q.QuestId == now.TrackedQuestId}{string.Join("+", q.Counts.Select(c => c.Count))},{string.Join("+", q.DoneObjectiveIds)}"));
        if (text == shown && popup.IsOpen) return;
        shown = text; var seen = bagScroll?.VerticalOffset ?? 0; bagScroll = null; body.Children.Clear();
        // The hero's windows are wide, but never wider than the map.
        frame.Width = Math.Min(id is PlayerHud.Quests or PlayerHud.Wait or PlayerHud.Cheats or PlayerHud.Options ? 380 : id == Reading && TheEnd.Runtime.Library.Books.Of(reading) is { Look: not "book" } ? 480 : 860, Math.Max(320, map.ActualWidth - 24));
        if (id == PlayerHud.Quests) BuildQuests(now, of);
        else if (id == Reading) { if (TheEnd.Runtime.Library.Books.Of(reading) is { } book) BuildBook(book); }
        else if (id == PlayerHud.Wait) BuildWait(now);
        else if (id == PlayerHud.Cheats) BuildCheats(now);
        else if (id == PlayerHud.Options) BuildOptions();
        else if (id == PlayerHud.Horse) BuildHorse(now, of);
        else
        {
            body.Children.Add(Tabs(id, now));
            if (id == PlayerHud.Bag) BuildBag(now, of); else if (id == PlayerHud.Skills) BuildSkills(now, of); else if (id == PlayerHud.Trades) BuildTrades(now); else BuildHero(now, of);
            bagScroll?.ScrollToVerticalOffset(seen);
        }
        var close = Ui.Button("Закрыть (Esc)", () => { Toggle(""); map.FocusMap(); }); close.Margin = new Thickness(0, 10, 0, 0); body.Children.Add(close);
        // Under the hero's corner, which is measured in pixels of the screen.
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(map); var corner = PlayerHud.For(map.ActualWidth * dpi.DpiScaleX, map.ActualHeight * dpi.DpiScaleY); var last = corner.Buttons[0].At;
        popup.HorizontalOffset = last.X / dpi.DpiScaleX; popup.VerticalOffset = (last.Y + last.Height + 8) / dpi.DpiScaleY;
        whole.MaxHeight = Math.Max(200, map.ActualHeight - popup.VerticalOffset - 34 - (id is PlayerHud.Skills or PlayerHud.Bag ? (corner.Bar.Y + corner.Bar.Height - corner.Swap.Y + 62 * corner.Scale) / dpi.DpiScaleY : 0));
        popup.IsOpen = true;
    }

    /// <summary>What a thing does for a mage.</summary>
    internal static string Magic(ItemDefinition item) => string.Join(", ", new[] { item.ManaBonus is > 0 ? $"+{item.ManaBonus:0.#} к запасу маны" : null, item.SpellSaving is > 0 ? $"заклинания дешевле на {item.SpellSaving * 100:0}%" : null }.OfType<string>());
    private static (string Slot, string? Id)[] Worn(GameWorldState now) => [(EquipmentSlots.MainHand, now.EquippedWeaponId), (EquipmentSlots.OffHand, now.EquippedOffHandId), (EquipmentSlots.Head, now.EquippedHeadId), (EquipmentSlots.Body, now.EquippedArmorId), (EquipmentSlots.Hands, now.EquippedHandsId)];
    private const string Reading = "reading"; private string? reading; private int page;
    private string? unread;
    /// <summary>The book is closed: now the game hears that it is read, and whatever comes of it does not break in upon the reading.</summary>
    private void LaidAside() { if (unread is not { } id) return; unread = null; send(new() { Type = "use", ItemId = id }); }
    /// <summary>Opens the book on its first page.</summary>
    private void Read(string itemId) { LaidAside(); (reading, page, unread) = (itemId, 0, itemId); if (map.PlayerWindow != Reading) Toggle(Reading); map.FocusMap(); }
    private bool turning; private static IReadOnlyList<Brush>? turnFrames; private static bool turnAsked;
    private static IReadOnlyList<Brush>? TurnFrames()
    {
        if (turnAsked) return turnFrames; turnAsked = true;
        if (TheEnd.Runtime.Library.Books.TurnStrip is not { } file) return null;
        try
        {
            var strip = new System.Windows.Media.Imaging.BitmapImage(); strip.BeginInit(); strip.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; strip.DecodePixelWidth = 5160; strip.UriSource = new Uri(file); strip.EndInit(); strip.Freeze();
            turnFrames = [.. Enumerable.Range(0, 6).Select(n => { var brush = new ImageBrush(strip) { Stretch = Stretch.Fill, Viewbox = new Rect(n / 6.0, 0, 1 / 6.0, 1) }; brush.Freeze(); return (Brush)brush; })];
        }
        catch (Exception error) when (error is System.IO.IOException or NotSupportedException or UnauthorizedAccessException) { }
        return turnFrames;
    }
    private void BuildBook(TheEnd.Runtime.Library.Book book)
    {
        map.SetBookReading(book, page);
        var two = book.Look == "book"; var shownAtOnce = two ? 2 : 1; var ink = new SolidColorBrush(Color.FromRgb(58, 38, 22));
        TextBlock Words(int n) => new() { Text = book.Pages.ElementAtOrDefault(n) ?? "", FontFamily = new FontFamily("Georgia"), FontSize = 16, LineHeight = 23, Foreground = ink, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Top };
        var sheet = new Grid { Height = two ? 367 : 405 }; if (two) sheet.ColumnDefinitions.Add(new()); sheet.ColumnDefinitions.Add(new());
        for (var n = 0; n < shownAtOnce; n++)
        {
            var side = new Border { Child = Words(page + n), Padding = two ? new Thickness(n == 0 ? 88 : 34, 38, n == 0 ? 30 : 84, 34) : book.Look == "papyrus" ? new Thickness(82, 68, 78, 60) : new Thickness(54, 50, 54, 40), BorderBrush = new SolidColorBrush(Color.FromArgb(70, 60, 35, 15)), BorderThickness = new Thickness(0, 0, two && n == 0 ? 1.5 : 0, 0) };
            Grid.SetColumn(side, n); sheet.Children.Add(side);
        }
        Brush paper = new LinearGradientBrush(Color.FromRgb(232, 213, 172), book.Look == "papyrus" ? Color.FromRgb(190, 152, 92) : Color.FromRgb(212, 187, 138), 90);
        if (TheEnd.Runtime.Library.Books.PageOf(book) is { } file) try { paper = new ImageBrush(new System.Windows.Media.Imaging.BitmapImage(new Uri(file))) { Stretch = Stretch.Fill }; } catch (Exception error) when (error is System.IO.IOException or NotSupportedException or UnauthorizedAccessException) { }
        body.Children.Add(Heading(book.Title, "")); var leaf = new Border { Child = sheet, Background = paper, CornerRadius = new CornerRadius(3) }; body.Children.Add(leaf);
        if (book.Pages.Count <= shownAtOnce) return;
        var row = new DockPanel { Margin = new Thickness(0, 8, 0, 0) }; void Turn(int by)
        {
            if (turning) return;
            var frames = two ? TurnFrames() : null; if (frames is null) { page += by; Again(); return; }
            // The leaf goes over without words; back it goes the other way.
            turning = true; sheet.Visibility = Visibility.Hidden; map.PlaySound("tab"); var k = 0; var time = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(62) };
            void Step() { if (k < frames.Count) { leaf.Background = frames[by > 0 ? k : frames.Count - 1 - k]; k++; return; } time.Stop(); turning = false; if (map.PlayerWindow != Reading || reading != book.Id) return; page += by; Again(); }
            time.Tick += (_, _) => Step(); Step(); time.Start();
        }
        var back = Ui.Button("← Назад", () => Turn(-shownAtOnce)); back.IsEnabled = page > 0; back.Padding = new Thickness(14, 6, 14, 6); var on = Ui.Button("Дальше →", () => Turn(shownAtOnce)); on.IsEnabled = page + shownAtOnce < book.Pages.Count; on.Padding = new Thickness(14, 6, 14, 6);
        DockPanel.SetDock(back, Dock.Left); DockPanel.SetDock(on, Dock.Right); row.Children.Add(back); row.Children.Add(on);
        row.Children.Add(new TextBlock { Text = $"{page / shownAtOnce + 1} из {(book.Pages.Count + shownAtOnce - 1) / shownAtOnce}", Foreground = Ui.Muted, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }); body.Children.Add(row);
    }
    private void Do(string type, string itemId, int? at = null, long? quantity = null)
    {
        if (type == "read") { Read(itemId); return; }
         send(new() { Type = type, ItemId = itemId, StackIndex = at, Quantity = quantity }); map.FocusMap();
    }

    private static CharacterDefinition HeroOf(GameWorldState now, ProjectDocument of) => of.Characters.FirstOrDefault(c => c.Id == now.Actors[0].CharacterId) ?? GameWorld.DefaultHero;
    /// <summary>The hero as the hero runs now: slower with more on the back than these points let carry.</summary>
    private static CharacterDefinition Laden(GameWorldState now, ProjectDocument of, StatPoints? spent)
    {
        var hero = HeroOf(now, of); var rules = InventoryRules.Of(of);
        return InventoryRules.Carried(now) > rules.LimitGrams(spent) ? hero with { MoveSpeed = hero.MoveSpeed * (1 - rules.Slow) } : hero;
    }
    /// <summary>Builds the window again after a choice made in it, and gives the keys back to the game.</summary>
    private void Again() { if (world is not null && project is not null) Update(world, project); map.FocusMap(); }

    private FrameworkElement Tabs(string id, GameWorldState now)
    {
        var level = HeroRules.LevelAt(now.Xp); var free = HeroRules.Free(level, now.SpentPoints);
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var side = new TextBlock { Text = $"Уровень {level} · Золото {now.Gold}", Foreground = Ui.Accent, VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(side, Dock.Right); row.Children.Add(side);
        var tabs = new StackPanel { Orientation = Orientation.Horizontal }; row.Children.Add(tabs);
        foreach (var (tab, name) in new[] { (PlayerHud.Bag, "Снаряжение (I)"), (PlayerHud.Hero, free > 0 ? $"Характеристики (C) · +{free}" : "Характеристики (C)"), (PlayerHud.Skills, "Умения (K)"), (PlayerHud.Trades, "Ремёсла (P)") })
        {
            var button = Ui.Button(name, () => { if (tab != id) Toggle(tab); map.FocusMap(); }); button.Margin = new Thickness(0, 0, 4, 0); button.Padding = new Thickness(12, 5, 12, 5);
            if (tab == id) { button.Background = Ui.Selected; button.BorderBrush = Ui.Accent; button.FontWeight = FontWeights.SemiBold; }
            tabs.Children.Add(button);
        }
        return row;
    }

    // ---------- What is worn, the bag, one thing against another ----------
    private void BuildBag(GameWorldState now, ProjectDocument of)
    {
        ItemDefinition? Item(string? id) => Goods.Item(of, id);
        // What was looked at may have been put on, sold or used since.
        if (picked is not null)
        {
            if (!pickedWorn && (pickedAt >= now.BagStacks.Count || now.BagStacks[pickedAt].ItemId != picked)) pickedAt = Math.Max(0, now.BagStacks.FindIndex(s => s.ItemId == picked));
            var inBag = now.Bag.Contains(picked); var on = Worn(now).Any(w => w.Id == picked);
            if (pickedWorn ? !on : !inBag) { if (on || inBag) { pickedWorn = on; pickedAt = Math.Max(0, now.BagStacks.FindIndex(s => s.ItemId == picked)); } else picked = null; }
        }
        var (left, right) = Columns(5, 4);
        left.Children.Add(Note("Надето"));
        var worn = new UniformGrid { Columns = 5 };
        foreach (var (slot, id) in Worn(now)) worn.Children.Add(Cell(Item(id), id is null ? EquipmentSlots.Name(slot) : Item(id)?.Name ?? id, id, true, 1, false));
        left.Children.Add(worn); left.Children.Add(Load(now, of));
        left.Children.Add(Note(now.Bag.Count == 0 ? "Сумка пуста" : "В сумке: щелчок — посмотреть и сравнить, двойной — надеть или использовать"));
        var things = new UniformGrid { Columns = 6, VerticalAlignment = VerticalAlignment.Top };
        for (var at = 0; at < now.BagStacks.Count; at++)
        {
            var stack = now.BagStacks[at]; var item = Item(stack.ItemId);
            things.Children.Add(Cell(item, item?.Name ?? stack.ItemId, stack.ItemId, false, stack.Quantity, item is not null && EquipmentSlots.Of(item) is not null && HeroRules.CannotWear(item, now.SpentPoints) is not null, at));
        }
        // Free places in rows of their own: a full one is taller, with its name under the picture.
        var empty = new UniformGrid { Columns = 6, VerticalAlignment = VerticalAlignment.Top };
        for (var free = now.BagStacks.Count; free < InventoryRules.Of(of).Places; free++) empty.Children.Add(new Border { Width = 48, Height = 48, CornerRadius = new CornerRadius(4), Background = Ui.Field, Opacity = .5, Margin = new Thickness(0, 2, 4, 2), VerticalAlignment = VerticalAlignment.Top });
        left.Children.Add(bagScroll = new ScrollViewer { Content = new StackPanel { Children = { things, empty } }, MaxHeight = Math.Max(200, map.ActualHeight * .42), VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        BuildDetails(right, now, of, Item(picked)); map.PickedThing = !pickedWorn && Item(picked) is { } looked && GameWorld.Handy(looked) ? looked.Id : null;
    }
    /// <summary>What the hero carries against what the hero can: kilograms and places.</summary>
    private static FrameworkElement Load(GameWorldState now, ProjectDocument of)
    {
        var rules = InventoryRules.Of(of); var carried = InventoryRules.Carried(now); var limit = rules.LimitGrams(now.SpentPoints); var over = carried > limit;
        var box = new StackPanel { Margin = new Thickness(0, 8, 0, 0) }; var row = new DockPanel(); box.Children.Add(row);
        var places = new TextBlock { Text = $"Места: {now.BagStacks.Count} / {rules.Places}", Foreground = now.BagStacks.Count >= rules.Places ? Ui.Bad : Ui.Text }; DockPanel.SetDock(places, Dock.Right); row.Children.Add(places);
        row.Children.Add(new TextBlock { Text = $"Вес: {InventoryRules.Kg(carried)} / {InventoryRules.Kg(limit)} кг", Foreground = over ? Ui.Bad : Ui.Text });
        box.Children.Add(new ProgressBar { Minimum = 0, Maximum = Math.Max(1, limit), Value = Math.Min(carried, limit), Height = 6, Foreground = over ? Ui.Bad : Ui.Accent, Background = Ui.Field, Margin = new Thickness(0, 4, 0, 0) });
        if (over) box.Children.Add(new TextBlock { Text = $"Перегруз: ходьба медленнее на {rules.Slow * 100:0}%. Больше {InventoryRules.Kg(rules.HardGrams(now.SpentPoints))} кг не поднять.", FontSize = 11, Foreground = Ui.Bad, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
        return box;
    }
    private (StackPanel Left, StackPanel Right) Columns(double left, double right)
    {
        var grid = new Grid(); grid.ColumnDefinitions.Add(new() { Width = new GridLength(left, GridUnitType.Star) }); grid.ColumnDefinitions.Add(new() { Width = new GridLength(right, GridUnitType.Star) });
        var a = new StackPanel { Margin = new Thickness(0, 0, 14, 0) }; var b = new StackPanel(); var edge = new Border { Child = b, BorderBrush = Ui.Border, BorderThickness = new Thickness(1, 0, 0, 0), Padding = new Thickness(14, 0, 0, 0) };
        Grid.SetColumn(edge, 1); grid.Children.Add(a); grid.Children.Add(edge); body.Children.Add(grid); return (a, b);
    }
    private static string? Act(ItemDefinition? item) => item is null ? null : EquipmentSlots.Of(item) is not null ? "equip" : TheEnd.Runtime.Library.Books.Is(item.Id) ? "read" : item.Kind is "consumable" or "quest" ? "use" : null;
    private FrameworkElement Cell(ItemDefinition? item, string under, string? id, bool worn, long count, bool barred, int at = 0)
    {
        var side = worn ? 56 : 48; var inside = new StackPanel { Width = worn ? 74 : 66 };
        inside.Children.Add(item is null ? new Border { Width = side, Height = side, CornerRadius = new CornerRadius(4), Background = Ui.Field } : map.ItemPictures.Of(item, side, barred));
        inside.Children.Add(new TextBlock { Text = count > 1 ? $"{under} ×{count}" : under, FontSize = 11, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Foreground = barred ? Ui.Bad : item is null ? Ui.Muted : Ui.Text, Margin = new Thickness(0, 3, 0, 0) });
        var button = Ui.Button("", () => { picked = id; pickedWorn = worn; pickedAt = at; Again(); }, barred ? "Не хватает характеристик" : null);
        button.Content = inside; button.Padding = new Thickness(2, 4, 2, 4); button.Margin = new Thickness(0, 0, 4, 4); button.IsEnabled = id is not null; button.VerticalContentAlignment = VerticalAlignment.Top;
        if (id is not null && id == picked && worn == pickedWorn && (worn || at == pickedAt)) { button.BorderBrush = Ui.Accent; button.Background = Ui.Selected; }
        // The second click of two meets a cell built anew, so the count of clicks is asked and not the button's own event.
        button.PreviewMouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2 && id is not null && (worn ? "unequip" : Act(item)) is { } act) { e.Handled = true; Do(act, id, worn ? null : at); } };
        if (item is not null && !worn && GameWorld.Handy(item)) Carried(button, item);
        System.Windows.Automation.AutomationProperties.SetName(button, item is null ? under + ": пусто" : item.Name); return button;
    }
    /// <summary>The thing is carried by the mouse onto a quick place, as a skill onto its button.</summary>
    private void Carried(Button cell, ItemDefinition item)
    {
        cell.PreviewMouseLeftButtonDown += (_, e) => { pressedAt = e.GetPosition(cell); carries = false; };
        cell.PreviewMouseMove += (_, e) =>
        {
            if (!cell.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed || PresentationSource.FromVisual(cell) is null) return; var here = e.GetPosition(cell);
            if (!carries && Math.Abs(here.X - pressedAt.X) + Math.Abs(here.Y - pressedAt.Y) < 6) return;
            if (!carries) { carries = true; ghost.Child = map.ItemPictures.Of(item, 44); ghost.IsOpen = true; }
            var screen = cell.PointToScreen(here); var dpi = VisualTreeHelper.GetDpi(map); ghost.HorizontalOffset = screen.X / dpi.DpiScaleX - 22; ghost.VerticalOffset = screen.Y / dpi.DpiScaleY - 22; map.Hover(screen);
        };
        cell.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (!carries) return; e.Handled = true; var to = PresentationSource.FromVisual(cell) is null ? null : map.QuickUnder(cell.PointToScreen(e.GetPosition(cell))); cell.ReleaseMouseCapture();
            if (to is { } place) send(new() { Type = "assignQuick", ItemId = item.Id, Slot = place }); Again();
        };
        cell.LostMouseCapture += (_, _) => { ghost.IsOpen = false; carries = false; };
    }
    private void BuildDetails(StackPanel to, GameWorldState now, ProjectDocument of, ItemDefinition? item)
    {
        var hero = Laden(now, of, now.SpentPoints); var level = HeroRules.LevelAt(now.Xp); var on = HeroRules.Worn.Of(now, of.Items); var sheet = HeroRules.Of(hero, level, now.SpentPoints, on);
        if (item is null)
        {
            to.Children.Add(Heading("Герой сейчас", "")); foreach (var row in HeroRules.Compare(sheet, sheet)) to.Children.Add(Line(row.Name, row.Before, "", "", 0));
            to.Children.Add(Note("Выберите вещь, чтобы сравнить её с надетой.")); return;
        }
        var top = new DockPanel(); var picture = map.ItemPictures.Of(item, 64); picture.Margin = new Thickness(0, 0, 10, 0); DockPanel.SetDock(picture, Dock.Left); top.Children.Add(picture);
        var head = new StackPanel(); top.Children.Add(head); to.Children.Add(top); var slot = EquipmentSlots.Of(item);
        head.Children.Add(new TextBlock { Text = item.Name, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Ui.Accent, TextWrapping = TextWrapping.Wrap });
        head.Children.Add(Ui.Label(string.Join(" · ", new[] { slot is null ? item.Kind switch { "consumable" => "Расходник", "quest" => "Предмет задания", _ => TheEnd.Runtime.Library.Books.Of(item.Id) is { } kept ? kept.Look switch { "sheet" => "Листок", "papyrus" => "Папирус", _ => "Книга" } + (now.ReadBookIds.Contains(item.Id) ? " · прочитано" : "") : "Материал" } : EquipmentSlots.Name(slot), item.TwoHanded == true ? "двуручное" : null, slot == EquipmentSlots.Body && item.Weight is not null ? HeroRules.WeightName(item.Weight) : null, $"цена {item.Price}" }.OfType<string>()), true, 11));
        if (item.Description is { Length: > 0 } about) to.Children.Add(Ui.Label(about, true));
        var stack = pickedWorn ? now.WornStacks.FirstOrDefault(s => s.ItemId == item.Id) : now.BagStacks.ElementAtOrDefault(pickedAt);
        if (stack is not null) to.Children.Add(Ui.Label("Вес: " + PouchWindow.Weighs(stack)));
        if (stack is not null && GameWorld.StolenAt(now, of, stack) is { } taken)
        {
            to.Children.Add(new TextBlock { Text = "Украдено: " + taken, Foreground = Ui.Bad, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            to.Children.Add(Ui.Label("Там её могут узнать при обыске или в лавке. Где о краже не слышали, это просто вещь.", true, 11));
        }
        if (item.Heal is > 0 and var heal) to.Children.Add(Ui.Label($"Лечит {heal:0.#} здоровья" + (item.EatSeconds is > 0 and var chews ? $" за {chews:0} с; удар прерывает еду" : "")));
        if (Magic(item) is { Length: > 0 } magic) to.Children.Add(Ui.Label(magic));
        if (item.Attacks.Count > 1) to.Children.Add(Ui.Label("Удары: " + string.Join(", ", item.Attacks.Select(a => $"{a.Name ?? (a.Type switch { "slash" => "рубящий", "thrust" => "колющий", _ => "выстрел" })} {a.Damage:0.#}")) + " (без ваших характеристик)", true, 11));
        foreach (var need in HeroRules.Needs(item, now.SpentPoints)) to.Children.Add(new TextBlock { Text = $"{(need.Met ? "✓" : "✗")} Нужно: {HeroRules.Name(need.Stat)} {need.Needed}, у вас {need.Have}", Foreground = need.Met ? Ui.Good : Ui.Bad, Margin = new Thickness(0, 2, 0, 0) });
        if (slot is not null && !pickedWorn)
        {
            var then = on.Wearing(item); var against = on.In(slot);
            to.Children.Add(Note(against is null ? "Место пусто. Если надеть:" : $"Вместо «{against.Name}»:"));
            var rows = HeroRules.Compare(sheet, HeroRules.Of(hero, level, now.SpentPoints, then)).Where(r => r.Better != 0).ToList();
            foreach (var row in rows) to.Children.Add(Line(row.Name, row.Before, row.After, row.Change, row.Better));
            if (rows.Count == 0) to.Children.Add(Ui.Label("Ничего не изменится."));
            foreach (var other in on.Things.Where(x => x != against && !then.Things.Contains(x))) to.Children.Add(new TextBlock { Text = $"Снимется: {other.Name}", Foreground = Ui.Bad, Margin = new Thickness(0, 4, 0, 0) });
        }
        if ((pickedWorn ? "unequip" : Act(item)) is { } act)
        {
            var barred = act == "equip" && HeroRules.CannotWear(item, now.SpentPoints) is not null;
            var button = Ui.Button(act switch { "unequip" => "Снять", "equip" => barred ? "Не хватает характеристик" : "Надеть", "read" => "Читать", _ => "Использовать" }, () => Do(act, item.Id, pickedWorn ? null : pickedAt));
            button.IsEnabled = !barred; button.Margin = new Thickness(0, 10, 0, 0); button.Padding = new Thickness(10, 6, 10, 6); to.Children.Add(button);
        }
        if (!pickedWorn) AtHand(to, now, item, slot);
        if (pickedWorn || stack is null || !(item.CanDrop ?? (item.Kind != "quest"))) return;
        var drop = Ui.Button("Выбросить", () => Do("dropItem", item.Id, pickedAt, 1), "Упадёт мешочком под ноги; пролежит недолго"); drop.Margin = new Thickness(0, 6, 0, 0); drop.Padding = new Thickness(10, 6, 10, 6); to.Children.Add(drop);
        if (stack.Quantity < 2) return;
        var all = Ui.Button($"Выбросить все ({stack.Quantity})", () => Do("dropItem", item.Id, pickedAt, stack.Quantity)); all.Margin = new Thickness(0, 4, 0, 0); all.Padding = new Thickness(10, 6, 10, 6); to.Children.Add(all);
    }
    /// <summary>Where the thing may be put at hand: a quick place, the second set of weapons.</summary>
    private void AtHand(StackPanel to, GameWorldState now, ItemDefinition item, string? slot)
    {
        if (!GameWorld.Handy(item)) return;
        to.Children.Add(Note("Быстрый слот: выберите номер, нажмите его клавишу или перетащите вещь вниз экрана"));
        var row = new UniformGrid { Columns = GameWorld.QuickPlaces }; to.Children.Add(row); var lies = now.QuickSlots.IndexOf(item.Id);
        for (var i = 0; i < GameWorld.QuickPlaces; i++)
        {
            var place = i; var key = Ui.Button(PlayerHud.QuickKey(i), () => { send(new() { Type = "assignQuick", ItemId = lies == place ? "" : item.Id, Slot = place }); map.FocusMap(); }, lies == i ? "Убрать из слота" : null);
            System.Windows.Automation.AutomationProperties.SetName(key, "Быстрый слот " + PlayerHud.QuickKey(i)); key.Margin = new Thickness(0, 0, 2, 0); key.Padding = new Thickness(0, 4, 0, 4); if (lies == i) { key.Background = Ui.Selected; key.BorderBrush = Ui.Accent; } row.Children.Add(key);
        }
        if (slot is not (EquipmentSlots.MainHand or EquipmentSlots.OffHand)) return;
        var there = now.SpareWeaponId == item.Id || now.SpareOffHandId == item.Id;
        var spare = Ui.Button(there ? "Убрать из второго комплекта" : "Во второй комплект (смена: Ё)", () => Do("setSpare", item.Id), "Второе оружие и щит: берутся в руки одной клавишей");
        spare.IsEnabled = there || HeroRules.CannotWear(item, now.SpentPoints) is null; spare.Margin = new Thickness(0, 6, 0, 0); spare.Padding = new Thickness(10, 6, 10, 6); to.Children.Add(spare);
    }
    private static FrameworkElement Line(string name, string before, string after, string change, int better)
    {
        var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        foreach (var share in new[] { 5.0, 3, 3, 3 }) row.ColumnDefinitions.Add(new() { Width = new GridLength(share, GridUnitType.Star) });
        void Put(int at, string text, Brush colour) { var t = new TextBlock { Text = text, Foreground = colour, TextAlignment = at == 0 ? TextAlignment.Left : TextAlignment.Right }; Grid.SetColumn(t, at); row.Children.Add(t); }
        Put(0, name, Ui.Muted); Put(1, before, better == 0 ? Ui.Text : Ui.Muted);
        if (better != 0) { Put(2, "→ " + after, Ui.Text); Put(3, change, better > 0 ? Ui.Good : Ui.Bad); }
        return row;
    }

    // ---------- Level, stats, points ----------
    private static string Gives(string stat) => stat switch
    {
        HeroRules.Strength => "Урон оружия: +2% за очко, луки +1%", HeroRules.Constitution => "+8 здоровья, +3 стамины; выше 20 замедляет", HeroRules.Dexterity => "+1% к бегу и скорости удара, −0,25% к урону оружия",
        HeroRules.Intelligence => "+6 маны, +2% к умениям и посохам", HeroRules.Willpower => "+2 маны, +2% к бубнам", HeroRules.Perception => "Пока только для требований вещей", HeroRules.Luck => "Пока только для требований вещей",
        HeroRules.Hp => "+5 за очко, без потолка", HeroRules.Mana => "+4 за очко", _ => "+4 за очко; траты стамины ещё нет"
    };
    private void BuildHero(GameWorldState now, ProjectDocument of)
    {
        var level = HeroRules.LevelAt(now.Xp); var spent = now.SpentPoints ?? HeroRules.None; var (into, needed) = HeroRules.Progress(now.Xp);
        if (HeroRules.Total(pending) > 0 && HeroRules.CannotSpend(level, spent, pending) is not null) pending = HeroRules.None;
        var free = HeroRules.Free(level, spent) - HeroRules.Total(pending);
        var (left, right) = Columns(6, 4);
        left.Children.Add(Heading($"Уровень {level}", free > 0 ? $"Свободных очков: {free}" : "Свободных очков нет"));
        left.Children.Add(new ProgressBar { Minimum = 0, Maximum = Math.Max(1, needed), Value = needed == 0 ? 1 : into, Height = 8, Foreground = Ui.Accent, Background = Ui.Field, Margin = new Thickness(0, 6, 0, 2) });
        left.Children.Add(Ui.Label(needed == 0 ? "Высший уровень" : $"Опыт {into} из {needed} до уровня {level + 1}", true, 11));
        foreach (var stat in HeroRules.All)
        {
            if (stat == HeroRules.Hp) left.Children.Add(Note("Очки прямо в запас"));
            var row = new Grid { Margin = new Thickness(0, 2, 0, 2) }; foreach (var width in new[] { 104.0, 28, 44, 28 }) row.ColumnDefinitions.Add(new() { Width = new GridLength(width) }); row.ColumnDefinitions.Add(new());
            void Put(int at, FrameworkElement element) { element.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(element, at); row.Children.Add(element); }
            var more = HeroRules.Get(pending, stat); var isStat = HeroRules.Stats.Contains(stat); var value = (isStat ? HeroRules.StartStat : 0) + HeroRules.Get(spent, stat) + more;
            Button Step(string sign, long by, bool can)
            {
                var button = Ui.Button(sign, () =>
                {
                    // Shift moves five at once, as far as there is room.
                    var many = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 5 : 1; var step = by < 0 ? -Math.Min(many, more) : Math.Min(Math.Min(many, free), isStat ? HeroRules.MaxStat - value : many);
                    pending = HeroRules.With(pending, stat, more + step); Again();
                });
                button.IsEnabled = can; button.Padding = new Thickness(0); button.Width = button.Height = 24; button.Margin = new Thickness(0);
                System.Windows.Automation.AutomationProperties.SetName(button, $"{HeroRules.Name(stat)}: {(by > 0 ? "добавить" : "убрать")} очко"); return button;
            }
            Put(0, new TextBlock { Text = HeroRules.Name(stat), Foreground = Ui.Text }); Put(1, Step("−", -1, more > 0));
            Put(2, new TextBlock { Text = value.ToString(), FontWeight = FontWeights.SemiBold, Foreground = more > 0 ? Ui.Good : Ui.Text, TextAlignment = TextAlignment.Center });
            Put(3, Step("+", 1, free > 0 && (!isStat || value < HeroRules.MaxStat)));
            Put(4, new TextBlock { Text = Gives(stat), FontSize = 11, Foreground = Ui.Muted, Margin = new Thickness(10, 0, 0, 0), TextWrapping = TextWrapping.Wrap });
            left.Children.Add(row);
        }
        var on = HeroRules.Worn.Of(now, of.Items); var chosen = HeroRules.Total(pending); var after = HeroRules.Add(spent, pending);
        right.Children.Add(Heading("Герой", chosen > 0 ? "станет" : ""));
        foreach (var row in HeroRules.Compare(HeroRules.Of(Laden(now, of, spent), level, spent, on), HeroRules.Of(Laden(now, of, after), level, after, on))) right.Children.Add(Line(row.Name, row.Before, row.After, row.Change, row.Better));
        var put = Ui.Button(chosen > 0 ? $"Вложить очки: {chosen}" : "Вложить очки", () => { var points = pending; pending = HeroRules.None; send(new() { Type = "spendPoints", Points = points }); map.FocusMap(); });
        put.IsEnabled = chosen > 0; put.Margin = new Thickness(0, 12, 0, 0); put.Padding = new Thickness(10, 6, 10, 6); right.Children.Add(put);
        var undo = Ui.Button("Отменить выбор", () => { pending = HeroRules.None; Again(); }); undo.IsEnabled = chosen > 0; undo.Margin = new Thickness(0, 4, 0, 0); right.Children.Add(undo);
        right.Children.Add(Note("Вложенные очки пока не вернуть: перераспределение появится позже. Shift — по 5 очков."));
    }

    /// <summary>How long to wait: until a part of the day, or so many hours.</summary>
    private void BuildCheats(GameWorldState now)
    {
        body.Children.Add(Heading("Читы", "Чтобы быстрее проверять игру"));
        void Row(string title, string about, string what, bool on)
        {
            var box = new CheckBox { Content = title, IsChecked = on, Foreground = Ui.Text, FontSize = 15, Margin = new Thickness(0, 6, 0, 0) }; System.Windows.Automation.AutomationProperties.SetName(box, title);
            box.Click += (_, _) => { send(new() { Type = "cheat", TargetId = what }); map.FocusMap(); }; body.Children.Add(box);
            var words = Ui.Label(about, true, 11); words.Margin = new Thickness(22, 0, 0, 6); body.Children.Add(words);
        }
        Row("Бесконечные статы", "Все характеристики на пределе, здоровье не убывает. Выключите, и вернутся ваши.", GameWorld.CheatStats, now.Cheats?.Stats == true);
        Row("Бесконечная стамина", "Бег, прыжки и приёмы ничего не тратят.", GameWorld.CheatStamina, now.Cheats?.Stamina == true);
        Row("Бесконечные деньги", "Покупайте сколько угодно: золото не убывает. Выключите, и вернётся ваш кошелёк.", GameWorld.CheatGold, now.Cheats?.Gold == true);
        Row("Зоны ударов врагов", "Красным на земле видно, куда придётся удар. Выключено: следите за замахом.", GameWorld.CheatZones, now.Cheats?.Zones == true);
        var smithy = Ui.Button(now.Forge is not { SmithId: null } ? "Черновая кузница: поставить рядом" : "Черновая кузница: убрать", () => { send(new() { Type = "cheat", TargetId = GameWorld.CheatForge }); if (now.Forge is not { SmithId: null }) Toggle(""); map.FocusMap(); });
        smithy.Margin = new Thickness(0, 6, 0, 0); body.Children.Add(smithy);
        foreach (var craft in Crafts.All)
        {
            var begun = now.Crafts.Any(c => c.Id == craft.Id); var teach = Ui.Button($"{craft.Name}: {(begun ? "+100 опыта" : "начать учиться")}", () => { send(new() { Type = "cheat", TargetId = GameWorld.CheatCraft + craft.Id }); map.FocusMap(); });
            teach.Margin = new Thickness(0, 6, 0, 0); body.Children.Add(teach);
        }
    }
    /// <summary>The panels as the player likes them, and the sound. Everything changes at once, under the window.</summary>
    private void BuildOptions()
    {
        body.Children.Add(Heading("Настройки", ""));
        var box = new CheckBox { Content = "Умения и быстрые предметы внизу (U)", IsChecked = PlayerHud.Liked.Bottom, Foreground = Ui.Text, FontSize = 15, Margin = new Thickness(0, 6, 0, 0) }; System.Windows.Automation.AutomationProperties.SetName(box, "Умения и быстрые предметы внизу");
        box.Click += (_, _) => { session.SetPanels(PlayerHud.Liked with { Bottom = box.IsChecked == true }); map.FocusMap(); }; body.Children.Add(box);
        var words = Ui.Label("Спрятанные работают как раньше: клавиши те же. В сумке и умениях панель видна.", true, 11); words.Margin = new Thickness(22, 0, 0, 8); body.Children.Add(words);
        body.Children.Add(Ui.SliderRow("Размер", PlayerHud.Smallest * 100, PlayerHud.Largest * 100, PlayerHud.Liked.Size * 100, "{0:0} %", v => session.SetPanels(PlayerHud.Liked with { Size = Math.Round(v) / 100 })).Element);
        body.Children.Add(Ui.SliderRow("Прозрачность", 0, PlayerHud.Clearest * 100, PlayerHud.Liked.Clear * 100, "{0:0} %", v => session.SetPanels(PlayerHud.Liked with { Clear = Math.Round(v) / 100 })).Element);
        var usual = Ui.Button("Как было сначала", () => { session.SetPanels(new()); shown = ""; Again(); }); usual.Margin = new Thickness(0, 6, 0, 12); body.Children.Add(usual);
        body.Children.Add(EditorSettingsPanel.Volumes(session));
    }
    // ---------- The horse and its bags ----------
    private static bool HorseNear(GameWorldState now) => now.Horse is { } horse && (horse.Mounted || Math.Pow(horse.X - now.Actors[0].X, 2) + Math.Pow(horse.Z - now.Actors[0].Z, 2) <= GameWorld.SaddlebagReach * GameWorld.SaddlebagReach);
    private static string HorseSignature(GameWorldState now) => now.Horse is not { } horse ? "h|" : $"h|{horse.BreedId}|{horse.Name}|{horse.Mounted}|{horse.Called}|{HorseNear(now)}|{string.Join(",", horse.Gear)}|{string.Join(",", horse.Stacks.Select(s => s.ItemId + s.Quantity))}|{string.Join(",", now.BagStacks.Select(s => s.ItemId + s.Quantity))}";
    private void BuildHorse(GameWorldState now, ProjectDocument of)
    {
        if (now.Horse is not { } horse || Stables.BreedOf(horse.BreedId) is not { } breed)
        {
            body.Children.Add(Heading("Лошадь", "")); body.Children.Add(new TextBlock { Text = "У вас пока нет лошади. Её продаёт конюх: он стоит у загона.", TextWrapping = TextWrapping.Wrap, Foreground = Ui.Text }); return;
        }
        var near = HorseNear(now); body.Children.Add(Heading(horse.Name, horse.Mounted ? "вы в седле" : near ? "рядом с вами" : horse.Called == true ? "бежит к вам" : "далеко"));
        var top = new DockPanel(); body.Children.Add(top);
        if (of.Items.FirstOrDefault(i => i.Id == (Stables.Gear.FirstOrDefault(g => g.Look is not null && horse.Gear.Contains(g.Id) && g.Look == Stables.LookOf(horse.BreedId, horse.Gear))?.Id ?? breed.Id)) is { } known) { var picture = map.ItemPictures.Of(known, 132); DockPanel.SetDock(picture, Dock.Left); top.Children.Add(picture); }
        var side = new StackPanel { Margin = new Thickness(12, 0, 0, 0) }; top.Children.Add(side);
        var speed = horse.Gear.Select(Stables.GearOf).OfType<HorseGear>().Aggregate(1.0, (all, g) => all * g.Speed); var (places, kg) = GameWorld.SaddlebagOf(horse);
        side.Children.Add(new TextBlock { Text = $"{breed.Name}. Рысь {breed.Trot * speed:0.#} м/с, галоп {breed.Gallop * speed:0.#} м/с.", TextWrapping = TextWrapping.Wrap, Foreground = Ui.Text });
        side.Children.Add(Note(horse.Gear.Count == 0 ? "Снаряжения нет: сумки, подковы и броню продаёт конюх." : "На лошади: " + string.Join(", ", horse.Gear.Select(g => Stables.GearOf(g)?.Name).OfType<string>()) + "."));
        var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) }; side.Children.Add(row);
        void Order(string text, string type) { var button = Ui.Button(text, () => { send(new() { Type = type }); map.FocusMap(); }); button.Margin = new Thickness(0, 0, 6, 4); button.Padding = new Thickness(12, 5, 12, 5); row.Children.Add(button); }
        if (horse.Mounted) Order("Слезть (H)", "dismount"); else { Order("Сесть верхом (H)", "mount"); if (!near) Order("Подозвать (H)", "callHorse"); }
        var naming = new DockPanel { Margin = new Thickness(0, 4, 0, 0), LastChildFill = false }; side.Children.Add(naming); var name = new TextBox { Text = horse.Name, Width = 190, MaxLength = GameWorld.HorseNameMost, FontSize = 14, Padding = new Thickness(4) }; System.Windows.Automation.AutomationProperties.SetName(name, "Имя лошади");
        naming.Children.Add(name); var rename = Ui.Button("Назвать так", () => { send(new() { Type = "nameHorse", Name = name.Text }); map.FocusMap(); }); rename.Margin = new Thickness(6, 0, 0, 0); naming.Children.Add(rename);
        if (places == 0) { body.Children.Add(Note("Седельных сумок нет, складывать вещи некуда.")); return; }
        var (left, right) = Columns(1, 1); ItemDefinition? Item(string id) => Goods.Item(of, id);
        void Shelf(StackPanel into, string title, IReadOnlyList<ItemStack> stacks, string type)
        {
            into.Children.Add(Note(title)); var cells = new WrapPanel();
            for (var at = 0; at < stacks.Count; at++)
            {
                var (stack, index) = (stacks[at], at); if (Item(stack.ItemId) is not { } item) continue;
                var words = new StackPanel { Width = 82 }; words.Children.Add(map.ItemPictures.Of(item, 44, faint: !near)); words.Children.Add(new TextBlock { Text = stack.Quantity > 1 ? $"{item.Name} ×{stack.Quantity}" : item.Name, FontSize = 11, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Foreground = Ui.Text });
                var button = Ui.Button(item.Name, () => { var one = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift); send(new() { Type = type, ItemId = stack.ItemId, StackIndex = index, Quantity = one ? 1 : stack.Quantity }); map.FocusMap(); }); button.Content = words; button.IsEnabled = near; button.Margin = new Thickness(0, 0, 4, 4); button.Padding = new Thickness(3);
                System.Windows.Automation.AutomationProperties.SetName(button, (type == "packHorse" ? "На лошадь: " : "Себе: ") + item.Name); cells.Children.Add(button);
            }
            if (stacks.Count == 0) cells.Children.Add(Ui.Label("пусто", true)); into.Children.Add(new ScrollViewer { Content = cells, MaxHeight = Math.Max(160, map.ActualHeight * .34), VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        }
        Shelf(left, $"Седельные сумки: мест {horse.Stacks.Count} из {places}, {InventoryRules.Grams(horse.Stacks) / 1000.0:0.#} из {kg:0} кг", horse.Stacks, "unpackHorse"); Shelf(right, "Ваша сумка: щелчок — всё, с Shift — по одному", now.BagStacks, "packHorse");
        if (!near) body.Children.Add(Note("Чтобы перекладывать вещи, подойдите к лошади или подзовите её."));
    }
    private void BuildWait(GameWorldState now)
    {
        var hour = now.WorldHour ?? 8; body.Children.Add(Heading("Ждать", $"Сейчас {hour:00}:00, {TheEnd.Runtime.Library.DayLight.Name(hour)}, светит {TheEnd.Runtime.Library.Suns.At(hour).Name}"));
        void Row(string title, IEnumerable<(string Name, PlayerInput Order)> choices)
        {
            body.Children.Add(Ui.Label(title, true)); var row = new WrapPanel { Margin = new Thickness(0, 2, 0, 8) }; body.Children.Add(row);
            foreach (var (name, order) in choices)
            {
                var button = Ui.Button(name, () => { Toggle(""); send(order); map.FocusMap(); }); button.Margin = new Thickness(0, 0, 4, 4); button.Padding = new Thickness(12, 5, 12, 5); row.Children.Add(button);
            }
        }
        Row("До времени суток", new[] { ("До утра (7:00)", 7L), ("До полудня (12:00)", 12L), ("До вечера (18:00)", 18L), ("До ночи (22:00)", 22L) }.Select(c => (c.Item1, new PlayerInput { Type = "wait", WorldHour = c.Item2 })));
        Row("Сколько часов", new[] { 1L, 2, 4, 8, 12, 24 }.Select(h => ($"{h} ч", new PlayerInput { Type = "wait", Hours = h })));
        body.Children.Add(new TextBlock { Text = "Мир живёт всё это время. Если рядом появится опасность, ожидание прервётся.", TextWrapping = TextWrapping.Wrap, Foreground = Ui.Muted });
    }
    private void BuildQuests(GameWorldState now, ProjectDocument of)
    {
        body.Children.Add(Heading("Задания", "")); var list = new StackPanel(); var known = of.Quests.Concat(now.DynamicQuests.Select(d => d.Quest)).ToList();
        foreach (var quest in now.Quests.Where(q => q.IsHidden != true && (q.KnownStatus ?? q.Status) is "active" or "completed").OrderBy(q => (q.KnownStatus ?? q.Status) == "active" ? 0 : 1))
        {
            if (known.FirstOrDefault(q => q.Id == quest.QuestId) is not { } about) continue;
            var active = (quest.KnownStatus ?? quest.Status) == "active"; var step = about.Steps.FirstOrDefault(x => x.Id == (quest.KnownStepId ?? quest.StepId));
            list.Children.Add(new TextBlock { Text = (active ? "• " : "✓ ") + (quest.TitleOverride ?? about.Name) + (active && step is { Title.Length: > 0 } ? " — " + step.Title : ""), TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, Foreground = active ? Ui.Text : Ui.Muted, Margin = new Thickness(0, 6, 0, 0) });
            if (!active) continue;
            var led = quest.QuestId == now.TrackedQuestId; var follow = Ui.Button(led ? "➤ Стрелка ведёт сюда (убрать)" : "Вести стрелкой", () => { send(new() { Type = "trackQuest", QuestId = quest.QuestId }); map.FocusMap(); });
            follow.HorizontalAlignment = HorizontalAlignment.Left; follow.Margin = new Thickness(14, 2, 0, 4); if (led) follow.Foreground = Ui.Accent; list.Children.Add(follow);
            foreach (var goal in step?.Objectives ?? (quest.ObjectiveIndex < about.Objectives.Count ? [about.Objectives[(int)quest.ObjectiveIndex]] : []))
            {
                var count = quest.Counts.FirstOrDefault(c => c.ObjectiveId == goal.Id)?.Count ?? (step is null ? quest.Count : 0); var done = quest.DoneObjectiveIds.Contains(goal.Id);
                list.Children.Add(new TextBlock { Text = $"{(done ? "✓" : "○")} {goal.Text}{(goal.Count > 1 ? $" ({Math.Min(count, goal.Count)}/{goal.Count})" : "")}", TextWrapping = TextWrapping.Wrap, Foreground = done ? Ui.Muted : Ui.Text, Margin = new Thickness(14, 2, 0, 0) });
            }
        }
        if (list.Children.Count == 0) list.Children.Add(new TextBlock { Text = "Пока заданий нет. Поговорите с жителями.", TextWrapping = TextWrapping.Wrap, Foreground = Ui.Muted });
        body.Children.Add(new ScrollViewer { Content = list, MaxHeight = Math.Max(160, map.ActualHeight * .5), VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
    }
    // ---------- Skills ----------
    private void BuildSkills(GameWorldState now, ProjectDocument of)
    {
        var known = SkillRules.Of(of, now).ToList(); ItemDefinition? Item(string? id) => Goods.Item(of, id);
        body.Children.Add(Note("Перетащите умение на слот внизу экрана. Или щёлкните по нему и нажмите Q W E R A S D F. Убрать со слота: правый щелчок по слоту."));
        foreach (var (title, some) in new[] { ("Умения", known.Where(s => !SkillRules.IsPassive(s))), ("Пассивные навыки: действуют сами, слот не нужен", known.Where(SkillRules.IsPassive)) })
        {
            body.Children.Add(Heading(title, "")); var cards = new UniformGrid { Columns = map.ActualWidth < 760 ? 1 : 2 }; body.Children.Add(cards);
            foreach (var skill in some) cards.Children.Add(Card(skill, now, SkillRules.Lacks(skill, Item(now.EquippedWeaponId), Item(now.EquippedOffHandId))));
            if (cards.Children.Count == 0) body.Children.Add(Note("Пока ничего не изучено."));
        }
    }
    private static FrameworkElement Face(SkillDefinition skill, double size)
    {
        var box = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(4), Background = Ui.Field, BorderBrush = Ui.Accent, BorderThickness = new Thickness(1) };
        if (NativeViewport.SkillIconFile(skill) is { } file) box.Child = new Image { Source = new System.Windows.Media.Imaging.BitmapImage(new Uri(file)), Stretch = Stretch.Uniform };
        else box.Child = new TextBlock { Text = NativeViewport.SkillLetters(skill), FontSize = size * .42, FontWeight = FontWeights.SemiBold, Foreground = Ui.Accent, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        return box;
    }
    private FrameworkElement Card(SkillDefinition skill, GameWorldState now, string? lacks)
    {
        var passive = SkillRules.IsPassive(skill); var at = now.SkillSlots.IndexOf(skill.Id); var chosen = map.PickedSkill == skill.Id;
        var row = new DockPanel(); var face = Face(skill, 52); face.Margin = new Thickness(0, 0, 10, 0); face.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(face, Dock.Left); row.Children.Add(face);
        var text = new StackPanel(); row.Children.Add(text);
        text.Children.Add(new TextBlock { Text = skill.Name + (at >= 0 ? $"  [{SkillRules.Keys[at]}]" : ""), FontWeight = FontWeights.SemiBold, Foreground = Ui.Accent, TextWrapping = TextWrapping.Wrap });
        if (skill.Description is { Length: > 0 } about) text.Children.Add(new TextBlock { Text = about, Foreground = Ui.Text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) });
        text.Children.Add(new TextBlock { Text = string.Join(" · ", SkillRules.Facts(skill)), FontSize = 11, Foreground = Ui.Muted, TextWrapping = TextWrapping.Wrap });
        if (lacks is not null) text.Children.Add(new TextBlock { Text = "Сейчас не сработает: " + lacks, FontSize = 11, Foreground = Ui.Bad, TextWrapping = TextWrapping.Wrap });
        var card = new Border { Child = row, Padding = new Thickness(8), Margin = new Thickness(0, 0, 8, 8), CornerRadius = new CornerRadius(4), Background = chosen ? Ui.Selected : Brushes.Transparent, BorderBrush = chosen ? Ui.Accent : Ui.Border, BorderThickness = new Thickness(1), Cursor = passive ? null : Cursors.Hand };
        System.Windows.Automation.AutomationProperties.SetName(card, skill.Name);
        if (passive) return card;
        // Carried by hand and not by the system's drag and drop: the bar is drawn by the game itself and is no window that could take a drop.
        card.MouseLeftButtonDown += (_, e) => { pressedAt = e.GetPosition(card); carries = false; card.CaptureMouse(); e.Handled = true; };
        card.MouseMove += (_, e) =>
        {
            if (!card.IsMouseCaptured || PresentationSource.FromVisual(card) is null) return; var here = e.GetPosition(card);
            if (!carries && Math.Abs(here.X - pressedAt.X) + Math.Abs(here.Y - pressedAt.Y) < 6) return;
            if (!carries) { carries = true; map.PickedSkill = skill.Id; ghost.Child = Face(skill, 46); ghost.IsOpen = true; }
            var screen = card.PointToScreen(here); var dpi = VisualTreeHelper.GetDpi(map); ghost.HorizontalOffset = screen.X / dpi.DpiScaleX - 23; ghost.VerticalOffset = screen.Y / dpi.DpiScaleY - 23; map.Hover(screen);
        };
        card.LostMouseCapture += (_, _) => { ghost.IsOpen = false; if (carries) { carries = false; map.PickedSkill = null; } };
        card.MouseLeftButtonUp += (_, e) =>
        {
            if (!card.IsMouseCaptured) return; var dropped = carries; var slot = dropped && PresentationSource.FromVisual(card) is not null ? map.SlotUnder(card.PointToScreen(e.GetPosition(card))) : null; card.ReleaseMouseCapture();
            if (dropped) { if (slot is { } to) send(new() { Type = "assignSkill", SkillId = skill.Id, Slot = to }); }
            else map.PickedSkill = map.PickedSkill == skill.Id ? null : skill.Id;
            Again(); e.Handled = true;
        };
        return card;
    }

    private static FrameworkElement Heading(string text, string right)
    {
        var row = new DockPanel(); var side = new TextBlock { Text = right, Foreground = Ui.Accent, VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(side, Dock.Right);
        row.Children.Add(side); row.Children.Add(new TextBlock { Text = text, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Ui.Accent }); return row;
    }
    private static TextBlock Note(string text) => new() { Text = text, FontSize = 11, Foreground = Ui.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 4) };
}
