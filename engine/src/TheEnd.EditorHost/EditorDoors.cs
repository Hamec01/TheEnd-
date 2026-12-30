using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.EditorHost;

public sealed partial class EditorSession
{
    private string? roomId;
    /// <summary>The place open on the map: a room, or the world with null.</summary>
    public RoomDefinition? Room => roomId is null ? null : Project?.Rooms.Find(r => r.Id == roomId);
    public event Action? PlaceChanged;
    public void OpenPlace(string? id)
    {
        if (PlaySessionId is not null) { Say("Идёт игра: комнату откроете после остановки (Esc)."); return; }
        var room = id is null ? null : Project?.Rooms.Find(r => r.Id == id); if (room?.Id == roomId) return;
        var from = roomId; roomId = room?.Id; SetBrush(null); Selection.Clear(); PlaceChanged?.Invoke();
        // Out of a room the author sees the house they came from.
        if (room is null && Project?.Placements.Find(p => p.Overrides?.Door?.RoomId == from && from is not null) is { } house) Select(house.Id);
        Say(room is null ? "Вы на большой карте." : $"Комната «{room.Name}». Ставьте вещи из Библиотеки как обычно. Двойной клик по выходу или «Материк» наверху — назад.");
    }
    /// <summary>Opens the place where an object stands, so that it can be shown.</summary>
    public void OpenPlaceOf(string placementId)
    {
        if (Project is { } project && project.Placements.Find(p => p.Id == placementId) is { } p && Rooms.Around(project, p.X, p.Z)?.Id is var home && home != roomId) { OpenPlace(home); Select(placementId); }
    }
    /// <summary>Whether an object belongs to the place that is open.</summary>
    public bool InPlace(WorldPlacement p) => Project is not { } project || Rooms.Around(project, p.X, p.Z)?.Id == Room?.Id;

    private static WorldPlacement WithDoor(WorldPlacement p, DoorComponent? door)
    {
        var next = (p.Overrides ?? new PlacementOverrides()) with { Door = door }; return p with { Overrides = next == new PlacementOverrides() ? null : next };
    }
    public void SetDoor(WorldPlacement p, bool locked, string? room, string done) => Apply([Op("object.transform") with { Placement = WithDoor(p, new() { Locked = locked, RoomId = room }) }], done);
    /// <summary>A room for the door of a house: empty, or furnished as another one. One command; the door becomes open and the room is shown.</summary>
    public void CreateRoom(WorldPlacement house, string name, string kind, double width, double depth, string? likeId)
    {
        if (Project is not { } project) return;
        var like = likeId is null ? null : project.Rooms.Find(r => r.Id == likeId);
        var room = like is null ? Rooms.New(project, name, kind, width, depth) : Rooms.New(project, name, like.Kind, like.Width, like.Depth);
        var things = like is null ? [] : Rooms.CopyInside(project, like, room, () => "object-" + Guid.NewGuid().ToString("N"));
        if (Apply([Op("room.upsert") with { Room = room }, Op("object.transform") with { Placement = WithDoor(house, new() { Locked = false, RoomId = room.Id }) },
            .. things.Select(p => Op("object.place") with { Placement = p })], $"Комната «{name}» создана, дверь открыта.")) OpenPlace(room.Id);
    }
    public void RemoveRoom(RoomDefinition room)
    {
        var inside = Project?.Placements.Count(p => Rooms.Holds(room, p.X, p.Z)) ?? 0;
        if (Apply([Op("room.remove") with { DefinitionId = room.Id }], $"Комната «{room.Name}» удалена{(inside > 0 ? $" вместе с вещами ({inside})" : "")}. Ctrl+Z вернёт.") && roomId == room.Id) OpenPlace(null);
    }
    public event Action<string>? DoorMarkRequested;
    public void MarkDoor(WorldPlacement p) { DoorMarkRequested?.Invoke(p.Id); Say("Обведите дверь на карте: нажмите в одном углу двери и ведите в другой. ПКМ или Esc — отмена."); }
    /// <summary>The rectangle the author drew becomes the door of this picture, for every house with it.</summary>
    public void DoorDrawn(string placementId, double left, double top, double right, double bottom)
    {
        if (Project is not { } project || project.Placements.Find(p => p.Id == placementId) is not { } p) return;
        double x0 = Math.Clamp((left - p.X) / p.Width + .5, 0, 1), x1 = Math.Clamp((right - p.X) / p.Width + .5, 0, 1), y0 = Math.Clamp((top - p.Z) / p.Height + .5, 0, 1), y1 = Math.Clamp((bottom - p.Z) / p.Height + .5, 0, 1);
        if (p.FlipX == true) (x0, x1) = (1 - x1, 1 - x0);
        if (x1 - x0 < .01 || y1 - y0 < .01) { Say("Дверь не отмечена: прямоугольник должен лежать на самом доме."); return; }
        var picture = PictureOf(p); var before = Doors.ShapeOf(project, picture);
        SaveDoorShape(new() { PictureId = picture, X = Math.Round(x0, 4), Y = Math.Round(y0, 4), Width = Math.Round(x1 - x0, 4), Height = Math.Round(y1 - y0, 4), Arch = before?.Arch ?? "round", Hinge = before?.Hinge ?? "left" }, "Дверь отмечена.");
    }
    public void SaveDoorShape(DoorShape shape, string done)
    {
        var houses = Project?.Placements.Count(p => (p.Kind ?? "object") == "object" && PictureOf(p) == shape.PictureId) ?? 1;
        Apply([Op("doorShape.upsert") with { DoorShape = shape }], done + (houses > 1 ? $" Так у всех таких домов ({houses})." : ""));
    }
    public void ForgetDoorShape(string picture) => Apply([Op("doorShape.remove") with { PictureId = picture }], "Ваша отметка двери убрана.");
    public string PictureOf(WorldPlacement p) => Doors.PictureOf(Project!, p, ProjectPresentation.ResolveComponents(p, p.PrefabId is { } id ? Project!.Prefabs.Find(x => x.Id == id) : null));
}

/// <summary>The door of a house in the inspector, and the properties of an open room.</summary>
public static class DoorForms
{
    private static ComboBox Choice(string name, IReadOnlyList<(string Id, string Text)> options, string selected, Action<string>? changed = null)
    {
        var box = new ComboBox { ItemsSource = options.Select(o => o.Text).ToList(), SelectedIndex = Math.Max(0, options.ToList().FindIndex(o => o.Id == selected)), Tag = options };
        AutomationProperties.SetName(box, name);
        if (changed is not null) box.SelectionChanged += (_, _) => { if (box.SelectedIndex >= 0 && options[box.SelectedIndex].Id != selected) box.Dispatcher.BeginInvoke(() => changed(options[box.SelectedIndex].Id)); };
        return box;
    }
    private static readonly (string, string)[] Kinds = [("house", "Дом: доски и штукатурка"), ("forge", "Кузница: каменный пол"), ("cave", "Пещера: скала, темно"), ("ruin", "Развалины: песчаник")];

    public static GroupBox Door(EditorSession session, ProjectDocument project, WorldPlacement p)
    {
        var box = new GroupBox { Header = "Дверь" }; var s = new StackPanel(); box.Content = s;
        var picture = session.PictureOf(p); var shape = Doors.ShapeOf(project, picture); var own = p.Overrides?.Door;
        if (shape is null)
        {
            s.Children.Add(Ui.Label("На этой картинке двери пока нет. Отметьте её один раз — она появится у всех таких объектов.", true, 11));
            s.Children.Add(Ui.Button("Сделать дверь…", () => session.MarkDoor(p), "Обвести дверь прямо на карте")); return box;
        }
        if (Math.Abs(p.Rotation) > .01) { s.Children.Add(Ui.Label("Объект повёрнут, поэтому его дверь в игре не работает. Поставьте поворот 0.", true, 11)); return box; }
        var room = own?.RoomId is { } id ? project.Rooms.Find(r => r.Id == id) : null;
        if (room is not null)
        {
            s.Children.Add(Ui.Label($"За дверью: «{room.Name}»"));
            s.Children.Add(Ui.Row(Ui.Button("Открыть комнату", () => session.OpenPlace(room.Id), "То же — двойной клик по двери на карте"),
                Ui.Button("Отвязать", () => session.SetDoor(p, true, null, "Дверь больше не ведёт в комнату. Сама комната осталась в проекте."))));
            s.Children.Add(Choice("Дверь: открыта или заперта", [("open", "Открыта: герой входит по клику"), ("locked", "Заперта: войти нельзя")], own!.Locked ? "locked" : "open",
                state => session.SetDoor(p, state == "locked", room.Id, state == "locked" ? "Дверь заперта." : "Дверь открыта.")));
        }
        else
        {
            s.Children.Add(Ui.Label("Заперта: за ней нет комнаты.", true, 11));
            var name = new TextBox { Text = p.Name ?? "Комната" }; AutomationProperties.SetName(name, "Название комнаты");
            var kind = Choice("Какая комната", Kinds, "house"); var width = Ui.Number("Ширина, м", 8); var depth = Ui.Number("Глубина, м", 6);
            var likes = new List<(string, string)> { ("", "Пустая") }; likes.AddRange(project.Rooms.Select(r => (r.Id, $"Как «{r.Name}», с мебелью")));
            var like = Choice("Чем заполнить", likes, ""); var plain = new StackPanel(); plain.Children.Add(kind); plain.Children.Add(width.Element); plain.Children.Add(depth.Element);
            like.SelectionChanged += (_, _) => plain.Visibility = like.SelectedIndex > 0 ? Visibility.Collapsed : Visibility.Visible;
            s.Children.Add(Ui.Label("Новая комната")); s.Children.Add(name); if (project.Rooms.Count > 0) s.Children.Add(like); s.Children.Add(plain);
            s.Children.Add(Ui.Button("Создать комнату и открыть дверь", () => session.CreateRoom(p, name.Text.Trim().Length > 0 ? name.Text.Trim() : "Комната", Kinds[Math.Max(0, kind.SelectedIndex)].Item1,
                Ui.Read(width.Box, 8), Ui.Read(depth.Box, 6), like.SelectedIndex > 0 ? likes[like.SelectedIndex].Item1 : null)));
            var free = project.Rooms.Where(r => project.Placements.All(x => x.Overrides?.Door?.RoomId != r.Id)).ToList();
            if (free.Count > 0)
            {
                var link = new List<(string, string)> { ("", "…или комната без двери") }; link.AddRange(free.Select(r => (r.Id, r.Name)));
                s.Children.Add(Choice("Комната без двери", link, "", chosen => session.SetDoor(p, false, chosen, "Дверь открыта и ведёт в комнату.")));
            }
        }
        var look = new Expander { Header = "Как дверь выглядит", Foreground = Ui.Text, Margin = new Thickness(0, 6, 0, 0) }; var l = new StackPanel(); look.Content = l; s.Children.Add(look);
        l.Children.Add(Ui.Label("Одно для всех домов с этой картинкой.", true, 11));
        l.Children.Add(Choice("Верх двери", [("round", "Верх: полукруглый"), ("pointed", "Верх: острый"), ("flat", "Верх: прямой"), ("circle", "Круглая дверь")], shape.Arch, arch => session.SaveDoorShape(shape with { Arch = arch }, "Форма двери изменена.")));
        l.Children.Add(Choice("Петли двери", [("left", "Петли слева"), ("right", "Петли справа"), ("both", "Две створки"), ("none", "Без створки: проём")], shape.Hinge, hinge => session.SaveDoorShape(shape with { Hinge = hinge }, "Петли двери изменены.")));
        l.Children.Add(Ui.Row(Ui.Button("Обвести заново…", () => session.MarkDoor(p)), project.DoorShapes.Any(d => d.PictureId == picture)
            ? Ui.Button(Doors.Known(picture) is null ? "Убрать дверь" : "Вернуть как было", () => session.ForgetDoorShape(picture)) : new StackPanel()));
        return box;
    }

    /// <summary>What the inspector shows in a room while nothing is selected.</summary>
    public static StackPanel Room(EditorSession session, ProjectDocument project, RoomDefinition room)
    {
        var s = new StackPanel(); s.Children.Add(Ui.Title(room.Name)); var inside = project.Placements.Count(p => Rooms.Holds(room, p.X, p.Z)); var doors = project.Placements.Where(p => p.Overrides?.Door?.RoomId == room.Id).ToList();
        s.Children.Add(Ui.Label($"Комната · вещей внутри: {inside}", true, 11));
        s.Children.Add(Ui.Label(doors.Count == 0 ? "Ни одна дверь сюда не ведёт. Выберите дом на большой карте и привяжите комнату в разделе «Дверь»." : "Дверь: " + string.Join(", ", doors.Select(d => d.Name ?? "дом")), true, 11));
        var name = new TextBox { Text = room.Name }; AutomationProperties.SetName(name, "Название комнаты"); s.Children.Add(Ui.Label("Название")); s.Children.Add(name);
        var kind = Choice("Какая комната", Kinds, room.Kind); s.Children.Add(kind); var width = Ui.Number("Ширина, м", room.Width); var depth = Ui.Number("Глубина, м", room.Depth); s.Children.Add(width.Element); s.Children.Add(depth.Element);
        s.Children.Add(Ui.Row(Ui.Button("Применить", () => session.Apply([EditorSession.Op("room.upsert") with { Room = room with { Name = name.Text.Trim().Length > 0 ? name.Text.Trim() : room.Name, Kind = Kinds[Math.Max(0, kind.SelectedIndex)].Item1,
            Width = Math.Clamp(Ui.Read(width.Box, room.Width), 3, 60), Depth = Math.Clamp(Ui.Read(depth.Box, room.Depth), 3, 60) } }], "Комната изменена."))));
        s.Children.Add(Ui.Label("Вещи ставятся из Библиотеки так же, как на большой карте. Выход — внизу посередине.", true, 11));
        s.Children.Add(Ui.Row(Ui.Button("← На большую карту", () => session.OpenPlace(null)), Ui.Button("Удалить комнату", () => session.RemoveRoom(room), "Вместе с вещами; одно «Отменить» вернёт всё")));
        return s;
    }

    /// <summary>The line over the map that says where one is: Материк › Дом.</summary>
    public static Border Trail(EditorSession session)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal }; var bar = new Border { Background = Ui.Selected, BorderBrush = Ui.Accent, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(6, 2, 6, 2), Child = row };
        var shown = "?";
        void Fill()
        {
            var state = session.Room is { } r ? session.Project!.Name + "|" + r.Id + "|" + r.Name : ""; if (state == shown) return; shown = state;
            row.Children.Clear(); bar.Visibility = session.Room is null ? Visibility.Collapsed : Visibility.Visible;
            if (session.Room is not { } room) return;
            row.Children.Add(Ui.Button("🌍 " + session.Project!.Name, () => session.OpenPlace(null), "Вернуться на большую карту"));
            row.Children.Add(new TextBlock { Text = $"  ›  {(room.Kind == "cave" ? "⛰" : "🏠")} {room.Name}", Foreground = Ui.Text, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold });
        }
        session.PlaceChanged += Fill; session.ProjectChanged += Fill; Fill(); return bar;
    }

    /// <summary>The list of places in the Scene panel: the world and its rooms.</summary>
    public static ComboBox Places(EditorSession session)
    {
        var box = new ComboBox { Margin = new Thickness(6, 0, 6, 2) }; AutomationProperties.SetName(box, "Сцена: место"); var ids = new List<string?>(); var filling = false; var shown = "?";
        void Fill()
        {
            var rooms = session.Project?.Rooms ?? []; var state = session.Project?.Name + "|" + session.Room?.Id + "|" + string.Join("|", rooms.Select(r => r.Id + r.Name + r.Kind)); if (state == shown) return; shown = state;
            filling = true; ids = [null, .. rooms.OrderBy(r => r.Name, StringComparer.CurrentCulture).Select(r => r.Id)];
            box.ItemsSource = ids.Select(id => id is null ? "🌍 " + (session.Project?.Name ?? "Мир") : (rooms.First(r => r.Id == id) is var r && r.Kind == "cave" ? "⛰ " : "🏠 ") + r.Name).ToList();
            box.SelectedIndex = Math.Max(0, ids.IndexOf(session.Room?.Id)); box.Visibility = rooms.Count == 0 ? Visibility.Collapsed : Visibility.Visible; filling = false;
        }
        box.SelectionChanged += (_, _) => { if (!filling && box.SelectedIndex >= 0) { var id = ids[box.SelectedIndex]; box.Dispatcher.BeginInvoke(() => session.OpenPlace(id)); } };
        session.PlaceChanged += Fill; session.ProjectChanged += Fill; Fill(); return box;
    }
}
