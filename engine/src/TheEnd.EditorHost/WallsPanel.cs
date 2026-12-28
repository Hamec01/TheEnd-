using System.Windows;
using System.Windows.Controls;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.EditorHost;

/// <summary>The brush of walls and the list of those that stand.</summary>
public sealed class WallsPanel : ContentControl
{
    private readonly EditorSession session; private readonly NativeViewport viewport; private readonly Action<bool> mode;
    private string? selected; private List<WallLine>? shown;
    public WallsPanel(EditorSession session, NativeViewport viewport, Action<bool> mode)
    {
        this.session = session; this.viewport = viewport; this.mode = mode;
        session.ProjectChanged += () => { if (!ReferenceEquals(shown, session.Project?.Walls)) Build(); };
        viewport.WallsEdited += edit => session.Apply([.. edit.Put.Select(w => EditorSession.Op("wall.upsert") with { Wall = w }), .. edit.Gone.Select(id => EditorSession.Op("wall.remove") with { DefinitionId = id })], "Стены изменены.");
        Build();
    }
    public void Refresh() => Build();
    private void Build()
    {
        var stack = new StackPanel(); Content = Ui.Scroll(stack); stack.Children.Add(Ui.Title("Стены")); shown = session.Project?.Walls;
        if (session.Project is not { } project) return;
        if (selected is not null && project.Walls.All(w => w.Id != selected)) { selected = null; viewport.SelectWall(null); }
        var toggle = new System.Windows.Controls.Primitives.ToggleButton { Content = "Кисть стен", IsChecked = viewport.WallMode, Margin = new Thickness(2), Padding = new Thickness(8, 4, 8, 4), Foreground = Ui.Text, Background = Ui.Field };
        toggle.Checked += (_, _) => mode(true); toggle.Unchecked += (_, _) => mode(false); stack.Children.Add(toggle);
        foreach (var kind in Walls.Kinds)
        {
            var pick = new RadioButton { Content = $"{kind.Name}, {kind.Height:0.##} м", IsChecked = viewport.WallKindId == kind.Id, GroupName = "wall-kind", Foreground = Ui.Text, Margin = new Thickness(0, 4, 0, 2) };
            pick.Checked += (_, _) => viewport.WallKindId = kind.Id; stack.Children.Add(pick);
        }
        if (viewport.WallMode)
        {
            stack.Children.Add(Ui.Label("Левая кнопка — вести стену. Правая — стереть, так делают проход. Вернитесь к началу, и стена замкнётся; от конца стены она продолжается.", true, 11));
            stack.Children.Add(Ui.Label("Кружок угла можно тянуть. Крайний кружок тянут с клавишей Alt.", true, 11));
            var even = new CheckBox { Content = "Ровные стены и прямые углы", IsChecked = viewport.WallEven, Foreground = Ui.Text, Margin = new Thickness(0, 4, 0, 2) }; even.Click += (_, _) => viewport.WallEven = even.IsChecked == true; stack.Children.Add(even);
            var erase = new CheckBox { Content = "Ластик", IsChecked = viewport.WallErase, Foreground = Ui.Text }; erase.Click += (_, _) => viewport.WallErase = erase.IsChecked == true; stack.Children.Add(erase);
            stack.Children.Add(Ui.SliderRow("Ластик, м", .6, 10, viewport.WallEraser, "{0:0.0}", v => viewport.WallEraser = v).Element);
        }
        if (project.Walls.Count == 0) { stack.Children.Add(Ui.Label("Стен на карте ещё нет.", true, 11)); return; }
        stack.Children.Add(Ui.Title($"На карте: {project.Walls.Count}, всего {project.Walls.Sum(Walls.Length):N0} м"));
        var list = new ListBox { MaxHeight = 220, Margin = new Thickness(0, 4, 0, 4) }; var number = 0;
        foreach (var wall in project.Walls)
        {
            var text = $"{++number}. {Walls.KindOf(wall.Kind).Name}, {Walls.Length(wall):N0} м{(wall.Closed == true ? ", замкнут" : "")}"; var item = new ListBoxItem { Content = Ui.Label(text), Tag = wall.Id, IsSelected = wall.Id == selected };
            System.Windows.Automation.AutomationProperties.SetName(item, text); list.Items.Add(item);
        }
        var remove = Ui.Button("Удалить стену", () => { if (selected is { } id) session.Apply([EditorSession.Op("wall.remove") with { DefinitionId = id }], "Стена удалена."); }); remove.IsEnabled = selected is not null;
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedItem is not ListBoxItem { Tag: string id } || id == selected || session.Project?.Walls.FirstOrDefault(w => w.Id == id) is not { } wall) return;
            selected = id; remove.IsEnabled = true; viewport.SelectWall(id); double left = wall.Points.Min(p => p.X), right = wall.Points.Max(p => p.X), top = wall.Points.Min(p => p.Z), bottom = wall.Points.Max(p => p.Z);
            viewport.FocusPoint((left + right) / 2, (top + bottom) / 2, Math.Max(12, Math.Max(right - left, bottom - top) * 1.2));
        };
        stack.Children.Add(list); stack.Children.Add(remove);
    }
}
