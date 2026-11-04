using System.Windows;
using System.Windows.Controls;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;

namespace TheEnd.EditorHost;

/// <summary>
/// Composite prefabs: a building gathered from several objects, placed many times. Changing the source changes every instance; what was changed on one instance stays on it.
/// </summary>
public sealed class CompositePanel : ContentControl
{
    private readonly EditorSession session;
    private string? chosen;
    private string? node;
    private string shown = "";
    public CompositePanel(EditorSession session)
    {
        this.session = session;
        session.ProjectChanged += Build; session.SelectionChanged += Build;
        Build();
    }
    private void Build()
    {
        if (session.Project is not { } project) return;
        var instance = session.Selected?.CompositeInstanceId is { } selectedInstance ? project.CompositeInstances.FirstOrDefault(i => i.Id == selectedInstance) : null;
        // Rebuilding while the author types would take the text away: the panel changes only when what it shows changes.
        var state = string.Join("|", project.CompositePrefabs.Select(c => $"{c.Id}:{c.Name}:{c.Revision}:{project.CompositeInstances.Count(i => i.CompositeId == c.Id)}")) + $"#{chosen}#{node}#{session.SelectedId}#{session.Selection.Count}#{project.Revision}";
        if (state == shown) return;
        shown = state;
        var stack = new StackPanel();
        Content = Ui.Scroll(stack);
        stack.Children.Add(Ui.Title("Составные Prefab"));
        stack.Children.Add(Ui.Label("Здание из нескольких объектов. Правка основы меняет все экземпляры, а то, что изменено в одном экземпляре, остаётся.", true, 11));

        var newName = new TextBox { Text = "Кузница" };
        System.Windows.Automation.AutomationProperties.SetName(newName, "Название нового составного");
        stack.Children.Add(newName);
        stack.Children.Add(Ui.Button("Создать из выделенного", () => { if (session.CreateComposite(newName.Text.Trim()) is { } made) { chosen = made; Build(); } }));

        if (instance is not null && session.Selected is { } child && project.CompositePrefabs.FirstOrDefault(c => c.Id == instance.CompositeId) is { } source)
            BuildInstance(stack, project, source, instance, child);

        var list = new ListBox { MaxHeight = 160, Margin = new Thickness(0, 6, 0, 2) };
        System.Windows.Automation.AutomationProperties.SetName(list, "Составные: список");
        foreach (var composite in project.CompositePrefabs.OrderBy(c => c.Name))
            list.Items.Add(new ListBoxItem { Content = $"{composite.Name} · деталей {composite.Nodes.Count} · на карте {project.CompositeInstances.Count(i => i.CompositeId == composite.Id)}", Tag = composite.Id, IsSelected = composite.Id == chosen, Foreground = Ui.Text });
        list.SelectionChanged += (_, _) => { if (list.SelectedItem is ListBoxItem { Tag: string id } && id != chosen) { chosen = id; node = null; Dispatcher.BeginInvoke(Build); } };
        stack.Children.Add(list);
        if (project.CompositePrefabs.FirstOrDefault(c => c.Id == chosen) is { } current) BuildSource(stack, project, current);
    }
    private void BuildInstance(StackPanel stack, ProjectDocument project, CompositePrefab source, CompositeInstance instance, WorldPlacement child)
    {
        var box = new GroupBox { Header = $"Экземпляр «{source.Name}»" }; var inside = new StackPanel(); box.Content = inside; stack.Children.Add(box);
        var templateNode = source.Nodes.FirstOrDefault(n => n.NodeId == child.CompositeNodeId);
        var changed = templateNode is null ? [] : CompositePrefabs.OverridesOf(child, CompositePrefabs.Expected(project, instance, templateNode, child.Id));
        var alone = session.Selection.Count == 1;
        inside.Children.Add(Ui.Label(!alone ? "Выделен экземпляр целиком. Второй клик по детали — править только её." : changed.Count == 0 ? $"Деталь «{child.Name ?? child.Id}» как в основе." : $"Деталь «{child.Name ?? child.Id}» отличается: {string.Join(", ", changed)}.", true, 11));
        if (alone && changed.Count > 0)
            inside.Children.Add(Ui.Row(Ui.Button("Вернуть как в основе", () => session.RevertCompositeChild(child)), Ui.Button("Применить к основе", () => session.ApplyChildToSource(child))));
        inside.Children.Add(Ui.Button("Отсоединить экземпляр", () => session.DetachInstance(instance.Id), "Объекты останутся на месте и перестанут следовать за основой"));
    }
    private void BuildSource(StackPanel stack, ProjectDocument project, CompositePrefab source)
    {
        var used = project.CompositeInstances.Count(i => i.CompositeId == source.Id);
        var name = new TextBox { Text = source.Name };
        System.Windows.Automation.AutomationProperties.SetName(name, "Название составного");
        stack.Children.Add(name);
        stack.Children.Add(Ui.Row(Ui.Button("Поставить на карту", () => session.StartPlacingComposite(source.Id), "Клик ставит экземпляр. ПКМ — закончить"),
            Ui.Button("Переименовать", () => { if (name.Text.Trim().Length > 0) session.SaveCompositeSource(source with { Name = name.Text.Trim() }); })));
        if (used == 0) stack.Children.Add(Ui.Button("Удалить составной", () => session.RemoveComposite(source.Id, detachAll: false)));
        else stack.Children.Add(Ui.Button($"Отсоединить все ({used}) и удалить", () => session.RemoveComposite(source.Id, detachAll: true), "Объекты на карте останутся свободными"));

        var nodeBox = new GroupBox { Header = $"Основа · версия {source.Revision}" }; var inside = new StackPanel(); nodeBox.Content = inside; stack.Children.Add(nodeBox);
        var details = new ListBox { MaxHeight = 160 };
        System.Windows.Automation.AutomationProperties.SetName(details, "Составные: детали");
        foreach (var n in source.Nodes) details.Items.Add(new ListBoxItem { Content = n.Name ?? n.NodeId, Tag = n.NodeId, IsSelected = n.NodeId == node, Foreground = Ui.Text });
        details.SelectionChanged += (_, _) => { if (details.SelectedItem is ListBoxItem { Tag: string id } && id != node) { node = id; Dispatcher.BeginInvoke(Build); } };
        inside.Children.Add(details);
        if (source.Nodes.FirstOrDefault(n => n.NodeId == node) is not { } current) return;
        var x = Ui.Number("Деталь: X от центра, м", current.X); var z = Ui.Number("Деталь: Z от центра, м", current.Z); var w = Ui.Number("Деталь: ширина, м", current.Width); var h = Ui.Number("Деталь: высота, м", current.Height); var r = Ui.Number("Деталь: поворот, °", current.Rotation);
        foreach (var row in new[] { x, z, w, h, r }) inside.Children.Add(row.Element);
        inside.Children.Add(Ui.Button("Сохранить в основу", () => session.SaveCompositeSource(source with { Nodes = [.. source.Nodes.Select(n => n.NodeId != current.NodeId ? n : n with { X = Ui.Read(x.Box, n.X), Z = Ui.Read(z.Box, n.Z), Width = Math.Max(.01, Ui.Read(w.Box, n.Width)), Height = Math.Max(.01, Ui.Read(h.Box, n.Height)), Rotation = Math.Clamp(Ui.Read(r.Box, n.Rotation), -360, 360) })] }), "Изменится во всех экземплярах, кроме изменённых вручную значений"));
    }
}
