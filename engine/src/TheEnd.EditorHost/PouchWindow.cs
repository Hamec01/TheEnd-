using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;

namespace TheEnd.EditorHost;

/// <summary>
/// What lies in the pouch under the mouse: picture, name, description, how many, what it weighs; take it or leave it.
/// Opens when the mouse comes to a pouch, stays while the mouse is on the pouch or on the window, and closes soon after it has left both.
/// </summary>
public sealed class PouchWindow
{
    private readonly Popup popup = new() { Placement = PlacementMode.Relative, AllowsTransparency = true, StaysOpen = true };
    private readonly StackPanel body = new() { Width = 330 };
    private readonly NativeViewport map;
    private readonly Action<PlayerInput> send;
    private string shown = ""; private string? open, left; private DateTime seen;
    /// <summary>How long the mouse may be on its way from the pouch to the window.</summary>
    private static readonly TimeSpan Grace = TimeSpan.FromMilliseconds(450);

    public PouchWindow(NativeViewport map, Action<PlayerInput> send)
    {
        this.map = map; this.send = send; popup.PlacementTarget = map;
        popup.Child = new Border { Background = Ui.Panel, BorderBrush = Ui.Accent, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 8, 12, 10), Child = body };
        System.Windows.Automation.AutomationProperties.SetName(popup.Child, "Мешочек");
    }
    public void Hide() { popup.IsOpen = false; open = null; shown = ""; }
    public void Reset() { Hide(); left = null; }

    public void Update(GameWorldState world, ProjectDocument project)
    {
        var now = DateTime.UtcNow; var under = map.PouchUnderMouse;
        if (under?.Id != left) left = null; // the mouse has gone from the pouch that was left alone: next time it opens again
        if (popup.IsOpen && ((UIElement)popup.Child).IsMouseOver) seen = now;
        else if (under is { } at && at.Id != left)
        {
            seen = now;
            if (open != at.Id) { open = at.Id; shown = ""; popup.HorizontalOffset = at.At.X + 18; popup.VerticalOffset = at.At.Y - 40; }
        }
        if (open is null) return;
        if (now - seen > Grace || world.GroundPouches.FirstOrDefault(p => p.Id == open) is not { } pouch) { Hide(); return; }
        var text = open + "|" + string.Join(",", pouch.Stacks.Select(s => s.ItemId + "*" + s.Quantity));
        if (text == shown) return;
        shown = text; Build(pouch, project);
        // Whole on the map, wherever the pouch lies.
        popup.Child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); var size = popup.Child.DesiredSize;
        popup.HorizontalOffset = Math.Clamp(popup.HorizontalOffset, 0, Math.Max(0, map.ActualWidth - size.Width)); popup.VerticalOffset = Math.Clamp(popup.VerticalOffset, 0, Math.Max(0, map.ActualHeight - size.Height));
        popup.IsOpen = true;
    }

    private void Build(GroundPouch pouch, ProjectDocument project)
    {
        body.Children.Clear();
        body.Children.Add(new TextBlock { Text = "Мешочек", FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Ui.Accent, Margin = new Thickness(0, 0, 0, 4) });
        var things = new StackPanel();
        for (var i = 0; i < pouch.Stacks.Count; i++)
        {
            var (at, stack) = (i, pouch.Stacks[i]); var item = project.Items.FirstOrDefault(x => x.Id == stack.ItemId); var name = item?.Name ?? stack.ItemId;
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            if (item is not null) { var picture = map.ItemPictures.Of(item, 48); picture.VerticalAlignment = VerticalAlignment.Top; picture.Margin = new Thickness(0, 0, 8, 0); DockPanel.SetDock(picture, Dock.Left); row.Children.Add(picture); }
            var take = Ui.Button("Взять", () => { send(new() { Type = "takeItem", TargetId = pouch.Id, StackIndex = at, ItemId = stack.ItemId }); map.FocusMap(); });
            System.Windows.Automation.AutomationProperties.SetName(take, "Взять: " + name); take.VerticalAlignment = VerticalAlignment.Top; take.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(take, Dock.Right); row.Children.Add(take);
            var words = new StackPanel(); row.Children.Add(words);
            words.Children.Add(new TextBlock { Text = stack.Quantity > 1 ? $"{name} ×{stack.Quantity}" : name, FontWeight = FontWeights.SemiBold, Foreground = Ui.Text, TextWrapping = TextWrapping.Wrap });
            words.Children.Add(Ui.Label(Weighs(stack), true, 11));
            if (item?.Description is { Length: > 0 } about) words.Children.Add(new TextBlock { Text = about, FontSize = 12, Foreground = Ui.Muted, TextWrapping = TextWrapping.Wrap });
            things.Children.Add(row);
        }
        body.Children.Add(new ScrollViewer { Content = things, MaxHeight = Math.Max(140, map.ActualHeight * .45), VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var all = Ui.Button("Взять всё", () => { send(new() { Type = "takeAll", TargetId = pouch.Id }); map.FocusMap(); });
        var leave = Ui.Button("Оставить", () => { left = pouch.Id; Hide(); map.FocusMap(); });
        foreach (var button in new[] { all, leave }) { button.Padding = new Thickness(12, 5, 12, 5); button.Margin = new Thickness(0, 6, 6, 0); }
        var under = new StackPanel { Orientation = Orientation.Horizontal, Children = { all, leave } }; body.Children.Add(under);
    }
    public static string Weighs(ItemStack stack) => stack.MassGrams == 0 ? "вес не указан" : stack.Quantity > 1 ? $"{InventoryRules.Kg(stack.MassGrams)} кг × {stack.Quantity} = {InventoryRules.Kg(stack.MassGrams * stack.Quantity)} кг" : $"{InventoryRules.Kg(stack.MassGrams)} кг";
}
