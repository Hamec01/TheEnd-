using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;

namespace TheEnd.EditorHost;

/// <summary>Which part of the continent is open. Only what stands in it is seen and can be changed.</summary>
public sealed partial class EditorSession
{
    private string? regionId;
    public MapRegion? Region => regionId is null ? null : Project?.MapRegions.Find(r => r.Id == regionId);
    /// <summary>The parts lie over the map and wait for a click.</summary>
    public bool RegionsShown { get; private set; }
    public bool BordersEdited { get; private set; }
    public event Action? RegionsChanged;

    public void OpenRegion(string? id)
    {
        if (PlaySessionId is not null) { Say("Идёт игра: область откроете после остановки (Esc)."); return; }
        if (Project is not { } project) return;
        var region = id is null ? null : project.MapRegions.Find(r => r.Id == id);
        if (Room is not null) OpenPlace(null);
        var parts = region is not null && MapRegions.Inside(project, region.Id).Count > 0;
        if (region?.Id != regionId) { regionId = region?.Id; SetBrush(null); Selection.Clear(); }
        // A big part shows its own parts, so that the next click goes on; the smallest is ready for work.
        RegionsShown = parts; BordersEdited = false; RegionsChanged?.Invoke(); PlaceChanged?.Invoke();
        Say(region is null ? "Вы на большой карте." : parts ? $"«{region.Name}»: выберите часть. Править всю область сразу — выключите «Области»." : $"Открыта область «{region.Name}». Остальное скрыто и защищено; назад — кнопками над картой.");
    }
    public void ShowRegions(bool on)
    {
        if (PlaySessionId is not null) { Say("Идёт игра: области откроете после остановки (Esc)."); RegionsChanged?.Invoke(); return; }
        if (Project is not { } project) { RegionsChanged?.Invoke(); return; }
        if (on && project.MapRegions.Count == 0) { Say("В этом проекте области ещё не нарисованы."); RegionsChanged?.Invoke(); return; }
        // The smallest part has nothing to choose from: its neighbours are shown.
        if (on && Region is { } open && MapRegions.Inside(project, open.Id).Count == 0) { if (open.ParentId is { } up) { OpenRegion(up); return; } OpenRegion(null); }
        if (on && Room is not null) OpenPlace(null);
        if (on) SetBrush(null);
        RegionsShown = on; BordersEdited = false; RegionsChanged?.Invoke();
        Say(on ? "Области: нажмите на ту, которую хотите открыть." : Region is { } now ? $"Открыта вся область «{now.Name}»." : "Открыт весь материк.");
    }
    public void EditBorders(bool on)
    {
        BordersEdited = on && RegionsShown; RegionsChanged?.Invoke();
        Say(BordersEdited ? "Границы: тяните точку; нажмите на линию — новая точка; ПКМ по точке — убрать. Ctrl+Z отменит." : "Границы сохранены.");
    }
    public void SaveRegions(List<MapRegion> next, string done)
    {
        if (next.Count == 0) { Say("Эту точку убрать нельзя: здесь сходятся три границы. Её можно сдвинуть."); return; }
        Apply([Op("mapRegions.set") with { MapRegions = new() { Regions = next } }], done);
    }
    public void RenameRegion(MapRegion region, string name)
    {
        name = name.Trim(); if (name.Length is 0 or > 200 || name == region.Name || Project is not { } project) return;
        SaveRegions([.. project.MapRegions.Select(r => r.Id == region.Id ? r with { Name = name } : r)], $"Область названа «{name}».");
    }
    public bool InRegion(double x, double z) => Project is not { } project || Region is not { } region || MapRegions.Holds(project, region, x, z);
    /// <summary>What is about to be shown may lie elsewhere: then the whole map opens first.</summary>
    public void OpenRegionOf(double x, double z) { if (!InRegion(x, z)) OpenRegion(null); else if (RegionsShown) ShowRegions(false); }
}

public static class RegionForms
{
    /// <summary>The line over the map that says where one is: Материк › Восток › Оазис › Дом.</summary>
    public static Border Trail(EditorSession session)
    {
        var row = new WrapPanel(); var bar = new Border { Background = Ui.Selected, BorderBrush = Ui.Accent, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(6, 2, 6, 2), Child = row };
        var shown = "?"; var naming = false;
        TextBlock Text(string text, bool strong = false) => new() { Text = text, Foreground = Ui.Text, VerticalAlignment = VerticalAlignment.Center, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal, Margin = new Thickness(4, 0, 4, 0) };
        void Fill()
        {
            var project = session.Project; var region = session.Region; var room = session.Room; var way = project is null ? [] : MapRegions.Way(project, region);
            var state = project is null || room is null && region is null && !session.RegionsShown ? "" : string.Join("|", [project.Name, .. way.Select(r => r.Id + r.Name), room?.Id ?? "", room?.Name ?? "", session.RegionsShown, session.BordersEdited, naming]);
            if (state == shown) return; shown = state; row.Children.Clear(); bar.Visibility = state.Length == 0 ? Visibility.Collapsed : Visibility.Visible; if (state.Length == 0) return;
            if (region is not null || room is not null)
            {
                var up = room is not null ? "" : region!.ParentId;
                row.Children.Add(Ui.Button("← Назад", () => { if (room is not null) session.OpenPlace(null); else session.OpenRegion(up); if (room is null && up is null) session.ShowRegions(true); }, room is not null ? "Выйти из комнаты" : "К выбору области"));
            }
            row.Children.Add(Ui.Button("🌍 " + project!.Name, () => { if (session.Region is null) { session.OpenPlace(null); session.ShowRegions(false); } else session.OpenRegion(null); }, "Вернуться на большую карту"));
            foreach (var step in way)
            {
                row.Children.Add(Text("›"));
                if (step == way[^1] && room is null && naming)
                {
                    var box = new TextBox { Text = step.Name, Width = 220, VerticalAlignment = VerticalAlignment.Center }; AutomationProperties.SetName(box, "Название области"); var done = false;
                    void Finish(bool keep) { if (done) return; done = true; naming = false; var name = box.Text; box.Dispatcher.BeginInvoke(() => { if (keep) session.RenameRegion(step, name); Fill(); }); }
                    box.KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Escape) { e.Handled = true; Finish(e.Key == Key.Enter); } }; box.LostKeyboardFocus += (_, _) => Finish(true); box.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
                    row.Children.Add(box);
                }
                else if (step == way[^1] && room is null) { row.Children.Add(Text(step.Name, true)); row.Children.Add(Ui.Button("✎", () => { naming = true; Fill(); }, "Переименовать область")); }
                else row.Children.Add(Ui.Button(step.Name, () => session.OpenRegion(step.Id), "Открыть эту область"));
            }
            if (room is not null) { row.Children.Add(Text("›")); row.Children.Add(Text($"{(room.Kind == "cave" ? "⛰" : "🏠")} {room.Name}", true)); }
            if (session.RegionsShown)
            {
                row.Children.Add(Text(session.BordersEdited ? "Тяните точки; клик по линии — новая точка; ПКМ — убрать." : "Нажмите на область, чтобы открыть её."));
                var borders = new CheckBox { Content = "Править границы", IsChecked = session.BordersEdited, Foreground = Ui.Text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
                borders.Click += (_, _) => session.EditBorders(borders.IsChecked == true); row.Children.Add(borders);
            }
        }
        session.PlaceChanged += Fill; session.ProjectChanged += Fill; session.RegionsChanged += Fill; Fill(); return bar;
    }
}
