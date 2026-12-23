using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;

namespace TheEnd.EditorHost;

/// <summary>
/// The player's own windows over the map, opened by the buttons of the hero's corner: the bag with what is worn, and the quests.
/// A popup, as the conversation is; rebuilt only when what it shows has changed.
/// </summary>
public sealed class PlayerWindows
{
    private readonly Popup popup = new() { Placement = PlacementMode.Relative, AllowsTransparency = true, StaysOpen = true };
    private readonly StackPanel body = new();
    private readonly NativeViewport map;
    private readonly Action<PlayerInput> send;
    private GameWorldState? world; private ProjectDocument? project; private string shown = "";

    public PlayerWindows(NativeViewport map, Action<PlayerInput> send)
    {
        this.map = map; this.send = send; popup.PlacementTarget = map;
        popup.Child = new Border { Background = Ui.Panel, BorderBrush = Ui.Accent, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(14, 10, 14, 10), Width = 380, Child = body };
        System.Windows.Automation.AutomationProperties.SetName(popup.Child, "Окно игрока");
    }

    /// <summary>Opens the window, or closes it when it is the one open.</summary>
    public void Toggle(string id)
    {
        map.PlayerWindow = id == "" || id == map.PlayerWindow ? null : id; shown = "";
        if (world is not null && project is not null) Update(world, project); else if (map.PlayerWindow is null) popup.IsOpen = false;
    }
    public void Reset() { popup.IsOpen = false; map.PlayerWindow = null; shown = ""; world = null; project = null; }
    public void Hide() => popup.IsOpen = false;
    public void Activated() { shown = ""; if (world is not null && project is not null) Update(world, project); }

    public void Update(GameWorldState now, ProjectDocument of)
    {
        world = now; project = of;
        if (map.PlayerWindow is not { } id) { popup.IsOpen = false; shown = ""; return; }
        var text = id == PlayerHud.Bag ? $"b|{now.Gold}|{string.Join(",", now.Bag)}|{string.Join(",", Worn(now).Select(w => w.Id))}"
            : "q|" + string.Join(";", now.Quests.Select(q => $"{q.QuestId},{q.IsHidden},{q.KnownStatus ?? q.Status},{q.KnownStepId ?? q.StepId},{q.ObjectiveIndex},{q.Count},{string.Join("+", q.Counts.Select(c => c.Count))},{string.Join("+", q.DoneObjectiveIds)}"));
        if (text == shown && popup.IsOpen) return;
        shown = text; body.Children.Clear();
        if (id == PlayerHud.Bag) BuildBag(now, of); else BuildQuests(now, of);
        var close = Ui.Button("Закрыть (Esc)", () => { Toggle(""); map.FocusMap(); }); close.Margin = new Thickness(0, 10, 0, 0); body.Children.Add(close);
        // Under the hero's corner, which is measured in pixels of the screen.
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(map); var corner = PlayerHud.For(map.ActualWidth * dpi.DpiScaleX, map.ActualHeight * dpi.DpiScaleY); var last = corner.Buttons[0].At;
        popup.HorizontalOffset = last.X / dpi.DpiScaleX; popup.VerticalOffset = (last.Y + last.Height + 8) / dpi.DpiScaleY;
        popup.IsOpen = true;
    }

    private static (string Slot, string? Id)[] Worn(GameWorldState now) => [(EquipmentSlots.MainHand, now.EquippedWeaponId), (EquipmentSlots.OffHand, now.EquippedOffHandId), (EquipmentSlots.Head, now.EquippedHeadId), (EquipmentSlots.Body, now.EquippedArmorId)];
    private void Do(string type, string itemId) { send(new() { Type = type, ItemId = itemId }); map.FocusMap(); }

    private void BuildBag(GameWorldState now, ProjectDocument of)
    {
        ItemDefinition? Item(string? id) => id is null ? null : of.Items.FirstOrDefault(i => i.Id == id);
        body.Children.Add(Heading("Сумка", $"Золото: {now.Gold}"));
        body.Children.Add(Note("Надето — нажмите, чтобы снять"));
        var worn = new UniformGrid { Columns = 4 };
        foreach (var (slot, id) in Worn(now)) worn.Children.Add(Cell(Item(id), EquipmentSlots.Name(slot), id is null ? null : () => Do("unequip", id), 1));
        body.Children.Add(worn);
        body.Children.Add(Note("В сумке — нажмите, чтобы надеть или использовать"));
        var things = new UniformGrid { Columns = 4, VerticalAlignment = VerticalAlignment.Top };
        foreach (var kind in now.Bag.GroupBy(id => id))
        {
            var item = Item(kind.Key); var act = item?.Kind is "weapon" or "armor" ? "equip" : item?.Kind is "consumable" or "quest" ? "use" : null;
            things.Children.Add(Cell(item, item?.Name ?? kind.Key, act is null ? null : () => Do(act, kind.Key), kind.Count()));
        }
        if (now.Bag.Count == 0) body.Children.Add(new TextBlock { Text = "Пусто", Foreground = Ui.Muted });
        body.Children.Add(new ScrollViewer { Content = things, MaxHeight = Math.Max(160, map.ActualHeight * .4), VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
    }
    private FrameworkElement Cell(ItemDefinition? item, string under, Action? act, int count)
    {
        var inside = new StackPanel { Width = 74 };
        inside.Children.Add(item is null ? new Border { Width = 56, Height = 56, CornerRadius = new CornerRadius(4), Background = Ui.Field } : map.ItemPictures.Of(item, 56));
        inside.Children.Add(new TextBlock { Text = count > 1 ? $"{under} ×{count}" : under, FontSize = 11, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Foreground = item is null ? Ui.Muted : Ui.Text, Margin = new Thickness(0, 3, 0, 0) });
        var button = Ui.Button("", () => act?.Invoke(), item is null ? null : Traits(item)); button.Content = inside; button.Padding = new Thickness(2, 4, 2, 4); button.Margin = new Thickness(0, 0, 4, 4); button.IsEnabled = act is not null; button.VerticalContentAlignment = VerticalAlignment.Top;
        System.Windows.Automation.AutomationProperties.SetName(button, item is null ? under + ": пусто" : item.Name); return button;
    }
    private static string Traits(ItemDefinition item) => item.Name + (item.Attacks.Count > 0 ? " · урон " + string.Join("/", item.Attacks.Select(a => a.Damage.ToString("0.#"))) : item.Attack is { } attack ? $" · урон {attack.Damage:0.#}" : item.Armor is > 0 ? $" · броня {item.Armor:0.#}" : "") + (item.TwoHanded == true ? " · двуручное" : "");

    private void BuildQuests(GameWorldState now, ProjectDocument of)
    {
        body.Children.Add(Heading("Задания", "")); var list = new StackPanel(); var known = of.Quests.Concat(now.DynamicQuests.Select(d => d.Quest)).ToList();
        foreach (var quest in now.Quests.Where(q => q.IsHidden != true && (q.KnownStatus ?? q.Status) is "active" or "completed").OrderBy(q => (q.KnownStatus ?? q.Status) == "active" ? 0 : 1))
        {
            if (known.FirstOrDefault(q => q.Id == quest.QuestId) is not { } about) continue;
            var active = (quest.KnownStatus ?? quest.Status) == "active"; var step = about.Steps.FirstOrDefault(x => x.Id == (quest.KnownStepId ?? quest.StepId));
            list.Children.Add(new TextBlock { Text = (active ? "• " : "✓ ") + (quest.TitleOverride ?? about.Name) + (active && step is { Title.Length: > 0 } ? " — " + step.Title : ""), TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, Foreground = active ? Ui.Text : Ui.Muted, Margin = new Thickness(0, 6, 0, 0) });
            if (!active) continue;
            foreach (var goal in step?.Objectives ?? (quest.ObjectiveIndex < about.Objectives.Count ? [about.Objectives[(int)quest.ObjectiveIndex]] : []))
            {
                var count = quest.Counts.FirstOrDefault(c => c.ObjectiveId == goal.Id)?.Count ?? (step is null ? quest.Count : 0); var done = quest.DoneObjectiveIds.Contains(goal.Id);
                list.Children.Add(new TextBlock { Text = $"{(done ? "✓" : "○")} {goal.Text}{(goal.Count > 1 ? $" ({Math.Min(count, goal.Count)}/{goal.Count})" : "")}", TextWrapping = TextWrapping.Wrap, Foreground = done ? Ui.Muted : Ui.Text, Margin = new Thickness(14, 2, 0, 0) });
            }
        }
        if (list.Children.Count == 0) list.Children.Add(new TextBlock { Text = "Пока заданий нет. Поговорите с жителями.", TextWrapping = TextWrapping.Wrap, Foreground = Ui.Muted });
        body.Children.Add(new ScrollViewer { Content = list, MaxHeight = Math.Max(160, map.ActualHeight * .5), VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
    }
    private static FrameworkElement Heading(string text, string right)
    {
        var row = new DockPanel(); var side = new TextBlock { Text = right, Foreground = Ui.Accent, VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(side, Dock.Right);
        row.Children.Add(side); row.Children.Add(new TextBlock { Text = text, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Ui.Accent }); return row;
    }
    private static TextBlock Note(string text) => new() { Text = text, FontSize = 11, Foreground = Ui.Muted, Margin = new Thickness(0, 8, 0, 4) };
}
