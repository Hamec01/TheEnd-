using System.Windows;
using System.Windows.Controls;
using TheEnd.Contracts.Foundation;

namespace TheEnd.EditorHost;

/// <summary>Combo of (id, name) pairs with an optional empty choice; Value is the selected id.</summary>
public sealed class RefCombo : ComboBox
{
    private readonly List<(string Id, string Name)> options;
    public RefCombo(IEnumerable<(string Id, string Name)> choices, string? value, string? empty = "— нет —")
    {
        options = empty is null ? [.. choices] : [("", empty), .. choices];
        ItemsSource = options.Select(o => o.Name).ToList();
        SelectedIndex = Math.Max(0, options.FindIndex(o => o.Id == (value ?? "")));
        MinWidth = 150; Margin = new Thickness(0, 2, 0, 2);
    }
    public string? Value => SelectedIndex >= 0 && options[SelectedIndex].Id.Length > 0 ? options[SelectedIndex].Id : null;
}

/// <summary>Zones: list, creation tools and every zone property from the old Zone Editor.</summary>
public sealed class ZonesPanel : ContentControl
{
    private readonly EditorSession session;
    private readonly NativeViewport viewport;
    private static readonly (string Id, string Name)[] Types =
    [
        ("location", "Локация"), ("city", "Город"), ("settlement", "Поселение"), ("quest_area", "Квестовая область"), ("random_event_area", "Случайные события"),
        ("danger_area", "Опасная область"), ("safe", "Безопасная"), ("faction_area", "Область фракции"), ("kingdom_area", "Королевство"), ("resource_area", "Ресурсы"),
        ("hidden_area", "Скрытая"), ("landmark", "Ориентир"), ("dungeon", "Подземелье"), ("transition", "Переход"), ("event", "Событие"),
        ("locked", "Закрыто"), ("fast_travel", "Быстрое перемещение"), ("rest", "Отдых"), ("profession", "Профессия")
    ];
    public ZonesPanel(EditorSession session, NativeViewport viewport)
    {
        this.session = session; this.viewport = viewport;
        session.ProjectChanged += Build; session.ZoneSelectionChanged += Build;
        Build();
    }
    private void Build()
    {
        var stack = new StackPanel(); Content = Ui.Scroll(stack);
        stack.Children.Add(Ui.Title("Зоны"));
        stack.Children.Add(Ui.Label("Нарисуйте зону на карте: прямоугольник/круг — протяжкой, многоугольник — кликами (Enter или клик в первую точку замыкает). ПКМ — отмена.", true, 11));
        stack.Children.Add(Ui.Row(
            Ui.Button("▭ Прямоугольник", () => viewport.SetZoneTool("rect")),
            Ui.Button("◯ Круг", () => viewport.SetZoneTool("circle")),
            Ui.Button("⬠ Многоугольник", () => viewport.SetZoneTool("polygon"))));
        if (session.Project is not { } project) return;
        var list = new ListBox { MaxHeight = 180, Margin = new Thickness(0, 4, 0, 4) };
        foreach (var zone in project.Zones.OrderBy(z => z.Name))
            list.Items.Add(new ListBoxItem { Content = $"{zone.Name} · {Types.FirstOrDefault(t => t.Id == zone.Type).Name}", Tag = zone.Id, Foreground = Ui.Text, IsSelected = zone.Id == session.SelectedZoneId });
        list.SelectionChanged += (_, _) => { if (list.SelectedItem is ListBoxItem item && (string)item.Tag != session.SelectedZoneId) session.SelectZone((string)item.Tag, focus: true); };
        stack.Children.Add(Ui.Label($"Зон: {project.Zones.Count}", true, 11)); stack.Children.Add(list);
        if (project.Zones.FirstOrDefault(z => z.Id == session.SelectedZoneId) is { } z) stack.Children.Add(Form(project, z));
    }
    private UIElement Form(ProjectDocument project, ZoneDefinition z)
    {
        var form = new StackPanel();
        var quests = project.Quests.Select(q => (q.Id, q.Name)).ToList();
        var itemRefs = project.Items.Select(i => (i.Id, i.Name)).ToList();
        var name = new TextBox { Text = z.Name };
        var type = new RefCombo(Types, z.Type, null);
        var color = new TextBox { Text = z.Color ?? "", ToolTip = "#rrggbb, пусто — цвет по типу" };
        var priority = Ui.Number("Приоритет", z.Priority ?? 0);
        var description = new TextBox { Text = z.Description ?? "", TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, MinHeight = 44 };
        var tooltip = new TextBox { Text = z.Tooltip ?? "" };
        form.Children.Add(Ui.Title(z.Name));
        form.Children.Add(Ui.Label("Название")); form.Children.Add(name);
        form.Children.Add(Ui.Label("Тип")); form.Children.Add(type);
        form.Children.Add(Ui.Label("Цвет")); form.Children.Add(color); form.Children.Add(priority.Element);
        form.Children.Add(Ui.Label("Описание")); form.Children.Add(description);
        form.Children.Add(Ui.Label("Подсказка при входе")); form.Children.Add(tooltip);

        var shapeBox = new GroupBox { Header = z.Shape switch { "circle" => "Круг", "rect" => "Прямоугольник", _ => $"Многоугольник · {z.Points.Count} точек" } };
        var sh = new StackPanel(); shapeBox.Content = sh; form.Children.Add(shapeBox);
        var x = Ui.Number("Центр X, м", z.X); var zz = Ui.Number("Центр Z, м", z.Z);
        var radius = Ui.Number("Радиус, м", z.Radius ?? 5); var width = Ui.Number("Ширина, м", z.Width ?? 10); var depth = Ui.Number("Глубина, м", z.Depth ?? 10);
        if (z.Shape != "polygon") { sh.Children.Add(x.Element); sh.Children.Add(zz.Element); }
        if (z.Shape == "circle") sh.Children.Add(radius.Element);
        if (z.Shape == "rect") { sh.Children.Add(width.Element); sh.Children.Add(depth.Element); }
        sh.Children.Add(Ui.Label("На карте в режиме «Зоны»: тянуть внутри — сдвиг, жёлтые ручки — размер и вершины.", true, 11));

        var rules = new GroupBox { Header = "Правила" }; var r = new StackPanel(); rules.Content = r; form.Children.Add(rules);
        var passability = new RefCombo([("free", "Проходимо"), ("slow", "Замедляет (×0.5)"), ("blocked", "Непроходимо")], z.Passability ?? "free", null);
        var safe = new CheckBox { Content = "Безопасная: враги здесь не нападают", IsChecked = z.Safe == true };
        var danger = Ui.Number("Опасность 0–10", z.DangerLevel ?? 0); var recommended = Ui.Number("Рекоменд. уровень", z.RecommendedLevel ?? 0);
        var discovery = new CheckBox { Content = "Открывается при первом входе", IsChecked = z.RequiresDiscovery == true };
        r.Children.Add(Ui.Label("Проходимость")); r.Children.Add(passability); r.Children.Add(safe); r.Children.Add(danger.Element); r.Children.Add(recommended.Element); r.Children.Add(discovery);

        var entry = new GroupBox { Header = "Условия входа" }; var e = new StackPanel(); entry.Content = e; form.Children.Add(entry);
        var level = Ui.Number("Нужен уровень", z.RequiredLevel ?? 0);
        var requiredQuest = new RefCombo(quests, z.RequiredQuestId);
        var requiredStatus = new RefCombo([("active", "взят"), ("completed", "выполнен")], z.RequiredQuestStatus ?? "completed", null);
        var requiredItem = new RefCombo(itemRefs, z.RequiredItemId);
        var requiredFlag = new TextBox { Text = z.RequiredFlag ?? "" };
        var blocked = new TextBox { Text = z.BlockedMessage ?? "" };
        e.Children.Add(level.Element);
        e.Children.Add(Ui.Label("Квест")); e.Children.Add(requiredQuest); e.Children.Add(requiredStatus);
        e.Children.Add(Ui.Label("Предмет")); e.Children.Add(requiredItem);
        e.Children.Add(Ui.Label("Флаг (из наград квестов)")); e.Children.Add(requiredFlag);
        e.Children.Add(Ui.Label("Сообщение при отказе")); e.Children.Add(blocked);

        var questBox = new GroupBox { Header = "Квесты" }; var q = new StackPanel(); questBox.Content = q; form.Children.Add(questBox);
        var visibleQuest = new RefCombo(quests, z.VisibleWhenQuestId, "— видна всегда —");
        var visibleStatus = new RefCombo([("active", "пока квест активен"), ("completed", "после выполнения"), ("not_completed", "пока не выполнен")], z.VisibleWhenQuestStatus ?? "active", null);
        var launch = new RefCombo(quests, z.LaunchQuestId);
        var random = new TextBox { Text = string.Join(", ", z.RandomQuestIds), ToolTip = "ID квестов через запятую: " + string.Join(", ", quests.Select(x => x.Id)) };
        var chance = Ui.Number("Шанс, %", z.RandomChancePercent ?? 0); var cooldown = Ui.Number("Перезарядка, с", z.RandomCooldownSeconds ?? 60);
        q.Children.Add(Ui.Label("Зона действует")); q.Children.Add(visibleQuest); q.Children.Add(visibleStatus);
        q.Children.Add(Ui.Label("При входе начать квест")); q.Children.Add(launch);
        q.Children.Add(Ui.Label("Случайные квесты зоны")); q.Children.Add(random); q.Children.Add(chance.Element); q.Children.Add(cooldown.Element);

        var world = new GroupBox { Header = "Принадлежность и звук" }; var wb = new StackPanel(); world.Content = wb; form.Children.Add(world);
        var kingdom = new TextBox { Text = z.Kingdom ?? "" }; var city = new TextBox { Text = z.City ?? "" }; var faction = new TextBox { Text = z.Faction ?? "" };
        var parent = new RefCombo(project.Zones.Where(o => o.Id != z.Id).Select(o => (o.Id, o.Name)), z.ParentZoneId);
        var music = new TextBox { Text = z.MusicId ?? "" }; var ambient = new TextBox { Text = z.AmbientId ?? "" };
        wb.Children.Add(Ui.Label("Королевство")); wb.Children.Add(kingdom); wb.Children.Add(Ui.Label("Город")); wb.Children.Add(city); wb.Children.Add(Ui.Label("Фракция")); wb.Children.Add(faction);
        wb.Children.Add(Ui.Label("Входит в зону")); wb.Children.Add(parent);
        wb.Children.Add(Ui.Label("Музыка (ID)")); wb.Children.Add(music); wb.Children.Add(Ui.Label("Фоновый звук (ID)")); wb.Children.Add(ambient);
        wb.Children.Add(Ui.Label("Звук будет проигрываться, когда в движке появится звуковая система; ID сохраняются уже сейчас.", true, 11));

        string? Text(TextBox box) => box.Text.Trim().Length > 0 ? box.Text.Trim() : null;
        long? Whole(TextBox box) => (long)Math.Round(Ui.Read(box, 0)) is var v && v > 0 ? v : null;
        form.Children.Add(Ui.Row(
            Ui.Button("Применить", () => session.Apply([EditorSession.Op("zone.upsert") with { Zone = z with
            {
                Name = Text(name) ?? z.Name, Type = type.Value ?? z.Type, Color = Text(color) is { } c && System.Text.RegularExpressions.Regex.IsMatch(c, "^#[0-9a-fA-F]{6}$") ? c : null,
                Priority = (long)Math.Round(Ui.Read(priority.Box, 0)) is var p && p != 0 ? p : null, Description = Text(description), Tooltip = Text(tooltip),
                X = z.Shape == "polygon" ? z.X : Ui.Read(x.Box, z.X), Z = z.Shape == "polygon" ? z.Z : Ui.Read(zz.Box, z.Z),
                Radius = z.Shape == "circle" ? Math.Max(.2, Ui.Read(radius.Box, 5)) : z.Radius,
                Width = z.Shape == "rect" ? Math.Max(.2, Ui.Read(width.Box, 10)) : z.Width, Depth = z.Shape == "rect" ? Math.Max(.2, Ui.Read(depth.Box, 10)) : z.Depth,
                Passability = passability.Value is "free" ? null : passability.Value, Safe = safe.IsChecked == true ? true : null,
                DangerLevel = Math.Clamp((long)Math.Round(Ui.Read(danger.Box, 0)), 0, 10) is var dl && dl > 0 ? dl : null, RecommendedLevel = Whole(recommended.Box),
                RequiresDiscovery = discovery.IsChecked == true ? true : null, RequiredLevel = Whole(level.Box),
                RequiredQuestId = requiredQuest.Value, RequiredQuestStatus = requiredQuest.Value is null ? null : requiredStatus.Value,
                RequiredItemId = requiredItem.Value, RequiredFlag = Text(requiredFlag) is { } flag && System.Text.RegularExpressions.Regex.IsMatch(flag, "^[a-zA-Z0-9_-]+$") ? flag : null,
                BlockedMessage = Text(blocked), VisibleWhenQuestId = visibleQuest.Value, VisibleWhenQuestStatus = visibleQuest.Value is null ? null : visibleStatus.Value,
                LaunchQuestId = launch.Value, RandomQuestIds = random.Text.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries).Where(id => quests.Any(qq => qq.Id == id)).ToList(),
                RandomChancePercent = Math.Clamp(Ui.Read(chance.Box, 0), 0, 100) is var ch && ch > 0 ? ch : null, RandomCooldownSeconds = Ui.Read(cooldown.Box, 60) is var cd && cd > 0 ? cd : null,
                Kingdom = Text(kingdom), City = Text(city), Faction = Text(faction), ParentZoneId = parent.Value, MusicId = Text(music), AmbientId = Text(ambient)
            } }], $"Зона «{Text(name) ?? z.Name}» сохранена.")),
            Ui.Button("Показать на карте", () => session.SelectZone(z.Id, focus: true)),
            Ui.Button("Удалить", () => { if (session.Apply([EditorSession.Op("zone.remove") with { DefinitionId = z.Id }], "Зона удалена.")) session.SelectZone(null); })));
        return form;
    }
}

/// <summary>Quest editor rebuilt from the old admin: steps with objectives, start conditions and triggers, rewards and flags.</summary>
public sealed class QuestsPanel : ContentControl
{
    private readonly EditorSession session;
    private string? selected;
    private QuestDefinition? draft;
    private static readonly (string Id, string Name)[] ObjectiveTypes =
        [("talk", "Поговорить"), ("defeat", "Победить"), ("winArena", "Победить на арене"), ("collect", "Собрать предмет"), ("deliver", "Принести предмет квестодателю"),
         ("useItem", "Использовать предмет"), ("payGold", "Заплатить золото"), ("enterZone", "Войти в зону"), ("inspect", "Осмотреть объект")];
    private static readonly (string Id, string Name)[] ConditionTypes =
        [("questCompleted", "Квест выполнен"), ("questNotCompleted", "Квест не выполнен"), ("questActive", "Квест активен"), ("hasItem", "Есть предмет"),
         ("hasNotItem", "Нет предмета"), ("goldAtLeast", "Золота не меньше"), ("flagTrue", "Флаг есть"), ("flagFalse", "Флага нет")];
    private static readonly (string Id, string Name)[] TriggerTypes =
        [("talk", "Разговор с"), ("enterZone", "Вход в зону"), ("useItem", "Использование предмета"), ("defeat", "Победа над"), ("inspect", "Осмотр объекта")];
    public QuestsPanel(EditorSession session)
    {
        this.session = session;
        session.ProjectChanged += () => { if (session.Project?.Quests.FirstOrDefault(q => q.Id == selected) is { } fresh) draft = fresh; Build(); };
        Build();
    }
    private List<(string Id, string Name)> Targets(ProjectDocument p, string type) => type switch
    {
        "talk" or "payGold" => p.Characters.Where(c => c.Role is not "hostile" and not "player").Select(c => (c.Id, c.Name)).ToList(),
        "defeat" => p.Characters.Where(c => c.Role == "hostile").Select(c => (c.Id, c.Name)).ToList(),
        "winArena" => p.Arenas.Select(a => (a.Id, a.Name)).ToList(),
        "collect" or "deliver" or "useItem" or "hasItem" or "hasNotItem" => p.Items.Select(i => (i.Id, i.Name)).ToList(),
        "enterZone" => p.Zones.Select(z => (z.Id, z.Name)).ToList(),
        "inspect" => p.Placements.Where(x => x.Kind == "object").Select(x => (x.Id, x.Name ?? x.Id)).ToList(),
        "questCompleted" or "questNotCompleted" or "questActive" => p.Quests.Where(q => q.Id != draft?.Id).Select(q => (q.Id, q.Name)).ToList(),
        _ => []
    };
    private void Build()
    {
        var stack = new StackPanel(); Content = Ui.Scroll(stack);
        stack.Children.Add(Ui.Title("Квесты"));
        if (session.Project is not { } project) return;
        var list = new ListBox { MaxHeight = 160, Margin = new Thickness(0, 4, 0, 4) };
        foreach (var quest in project.Quests.OrderBy(q => q.Name))
            list.Items.Add(new ListBoxItem { Content = $"{quest.Name} · этапов {Math.Max(quest.Steps.Count, quest.Objectives.Count)}", Tag = quest.Id, Foreground = Ui.Text, IsSelected = quest.Id == selected });
        list.SelectionChanged += (_, _) => { if (list.SelectedItem is ListBoxItem item && (string)item.Tag != selected) { selected = (string)item.Tag; draft = project.Quests.First(q => q.Id == selected); Build(); } };
        stack.Children.Add(list);
        stack.Children.Add(Ui.Row(Ui.Button("＋ Новый квест", () =>
        {
            var id = "quest_" + Guid.NewGuid().ToString("N")[..8];
            draft = new QuestDefinition { Id = id, Name = "Новый квест", GiverCharacterId = project.Characters.FirstOrDefault(c => c.Role is "neutral" or "ally")?.Id ?? "", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 0, RewardXp = 0, Steps = [new() { Id = "step_1", Title = "Этап 1", Objectives = [new() { Id = "obj_1", Type = "talk", TargetId = project.Characters.FirstOrDefault()?.Id ?? "x", Count = 1, Text = "Поговорить" }] }] };
            selected = id; Build();
        })));
        if (draft is null || selected is null) return;
        stack.Children.Add(Editor(project, draft));
    }
    private void Change(Func<QuestDefinition, QuestDefinition> update, bool rebuild = false) { draft = update(draft!); if (rebuild) Build(); }
    private UIElement Editor(ProjectDocument p, QuestDefinition q)
    {
        var form = new StackPanel();
        // Simple quests (one objective per stage) are shown as stages so everything is edited the same way.
        if (q.Steps.Count == 0 && q.Objectives.Count > 0)
        {
            q = q with { Steps = q.Objectives.Select((o, i) => new QuestStep { Id = "step_" + o.Id, Title = o.Text, Objectives = [o] }).ToList(), Objectives = [] };
            draft = q;
        }
        TextBox Field(string label, string value, Func<QuestDefinition, string, QuestDefinition> set, bool multi = false)
        {
            var box = new TextBox { Text = value, TextWrapping = TextWrapping.Wrap, AcceptsReturn = multi, MinHeight = multi ? 40 : 0 };
            box.TextChanged += (_, _) => Change(d => set(d, box.Text));
            form.Children.Add(Ui.Label(label)); form.Children.Add(box); return box;
        }
        Field("Название", q.Name, (d, v) => d with { Name = v.Trim().Length > 0 ? v.Trim() : d.Name });
        var category = new RefCombo([("main", "Сюжетный"), ("side", "Побочный"), ("city", "Городской"), ("faction", "Фракции"), ("profession", "Профессия"), ("lore", "Лор"), ("random", "Случайный"), ("hidden", "Скрытый"), ("repeatable", "Повторяемый")], q.Category, "— без категории —");
        category.SelectionChanged += (_, _) => Change(d => d with { Category = category.Value });
        form.Children.Add(Ui.Label("Категория")); form.Children.Add(category);
        var giver = new RefCombo(p.Characters.Where(c => c.Role != "hostile" && c.Role != "player").Select(c => (c.Id, c.Name)), q.GiverCharacterId, null);
        giver.SelectionChanged += (_, _) => Change(d => d with { GiverCharacterId = giver.Value ?? d.GiverCharacterId });
        form.Children.Add(Ui.Label("Квестодатель")); form.Children.Add(giver);
        Field("Описание для журнала", q.Summary ?? "", (d, v) => d with { Summary = v.Length > 0 ? v : null }, true);
        Field("Предложение (реплика при выдаче)", q.OfferText, (d, v) => d with { OfferText = v }, true);
        Field("Пока не выполнено", q.ProgressText, (d, v) => d with { ProgressText = v }, true);
        Field("Завершение", q.CompleteText, (d, v) => d with { CompleteText = v }, true);
        var repeat = new CheckBox { Content = "Повторяемый", IsChecked = q.Repeatable == true }; repeat.Click += (_, _) => Change(d => d with { Repeatable = repeat.IsChecked == true ? true : null });
        form.Children.Add(repeat);

        // Stages and objectives.
        var stepsBox = new GroupBox { Header = $"Этапы · {q.Steps.Count}" }; var steps = new StackPanel(); stepsBox.Content = steps; form.Children.Add(stepsBox);
        var stepRefs = q.Steps.Select(s => (s.Id, s.Title.Length > 0 ? s.Title : s.Id)).ToList();
        for (var si = 0; si < q.Steps.Count; si++)
        {
            var index = si; var step = q.Steps[si];
            var card = new Border { BorderBrush = Ui.Border, BorderThickness = new Thickness(1), Padding = new Thickness(6), Margin = new Thickness(0, 4, 0, 4) };
            var c = new StackPanel(); card.Child = c; steps.Children.Add(card);
            QuestDefinition SetStep(QuestDefinition d, QuestStep s) => d with { Steps = d.Steps.Select((x, i) => i == index ? s : x).ToList() };
            var title = new TextBox { Text = step.Title }; title.TextChanged += (_, _) => Change(d => SetStep(d, d.Steps[index] with { Title = title.Text }));
            c.Children.Add(Ui.Label($"Этап {index + 1}")); c.Children.Add(title);
            var journal = new TextBox { Text = step.JournalText ?? "", TextWrapping = TextWrapping.Wrap, ToolTip = "Текст в журнале при начале этапа" };
            journal.TextChanged += (_, _) => Change(d => SetStep(d, d.Steps[index] with { JournalText = journal.Text.Length > 0 ? journal.Text : null }));
            c.Children.Add(Ui.Label("Журнал", true, 11)); c.Children.Add(journal);
            for (var oi = 0; oi < step.Objectives.Count; oi++)
            {
                var oIndex = oi; var o = step.Objectives[oi];
                QuestDefinition SetObjective(QuestDefinition d, QuestObjective value) => SetStep(d, d.Steps[index] with { Objectives = d.Steps[index].Objectives.Select((x, i) => i == oIndex ? value : x).ToList() });
                var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
                var type = new RefCombo(ObjectiveTypes, o.Type, null);
                var target = new RefCombo(Targets(p, o.Type), o.TargetId, "— цель —");
                var count = new TextBox { Text = o.Count.ToString(), Width = 50, ToolTip = o.Type == "payGold" ? "Сумма" : "Количество" };
                var text = new TextBox { Text = o.Text, MinWidth = 160, ToolTip = "Текст цели в журнале" };
                var optional = new CheckBox { Content = "необяз.", IsChecked = o.Optional == true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) };
                type.SelectionChanged += (_, _) => Change(d => SetObjective(d, d.Steps[index].Objectives[oIndex] with { Type = type.Value ?? "talk", TargetId = "x" }), rebuild: true);
                target.SelectionChanged += (_, _) => Change(d => SetObjective(d, d.Steps[index].Objectives[oIndex] with { TargetId = target.Value ?? "x" }));
                count.TextChanged += (_, _) => Change(d => SetObjective(d, d.Steps[index].Objectives[oIndex] with { Count = Math.Max(1, (long)Math.Round(Ui.Read(count, 1))) }));
                text.TextChanged += (_, _) => Change(d => SetObjective(d, d.Steps[index].Objectives[oIndex] with { Text = text.Text }));
                optional.Click += (_, _) => Change(d => SetObjective(d, d.Steps[index].Objectives[oIndex] with { Optional = optional.IsChecked == true ? true : null }));
                row.Children.Add(type); row.Children.Add(target); row.Children.Add(count); row.Children.Add(text); row.Children.Add(optional);
                row.Children.Add(Ui.Button("🎯", () => session.FocusTarget(o.Type, o.TargetId), "Показать цель на карте"));
                row.Children.Add(Ui.Button("✕", () => Change(d => SetStep(d, d.Steps[index] with { Objectives = d.Steps[index].Objectives.Where((_, i) => i != oIndex).ToList() }), rebuild: true), "Удалить цель"));
                c.Children.Add(row);
            }
            var next = new RefCombo(stepRefs.Where(s => s.Id != step.Id), step.NextStepId, "— следующий по порядку / конец —");
            next.SelectionChanged += (_, _) => Change(d => SetStep(d, d.Steps[index] with { NextStepId = next.Value }));
            var fail = new RefCombo(stepRefs.Where(s => s.Id != step.Id), step.FailureStepId, "— при поражении: без провала —");
            fail.SelectionChanged += (_, _) => Change(d => SetStep(d, d.Steps[index] with { FailureStepId = fail.Value }));
            c.Children.Add(Ui.Row(Ui.Label("Дальше:"), next)); c.Children.Add(Ui.Row(Ui.Label("Если герой пал:"), fail));
            c.Children.Add(Ui.Row(
                Ui.Button("＋ Цель", () => Change(d => SetStep(d, d.Steps[index] with { Objectives = [.. d.Steps[index].Objectives, new QuestObjective { Id = "obj_" + Guid.NewGuid().ToString("N")[..6], Type = "talk", TargetId = "x", Count = 1, Text = "Новая цель" }] }), rebuild: true)),
                Ui.Button("Удалить этап", () => Change(d => d with { Steps = d.Steps.Where((_, i) => i != index).ToList() }, rebuild: true))));
        }
        steps.Children.Add(Ui.Button("＋ Этап", () => Change(d => d with { Steps = [.. d.Steps, new QuestStep { Id = "step_" + Guid.NewGuid().ToString("N")[..6], Title = $"Этап {d.Steps.Count + 1}",
            Objectives = [new QuestObjective { Id = "obj_" + Guid.NewGuid().ToString("N")[..6], Type = "talk", TargetId = "x", Count = 1, Text = "Новая цель" }] }] }, rebuild: true)));

        // Start rules.
        var start = new GroupBox { Header = "Когда квест можно начать" }; var st = new StackPanel(); start.Content = st; form.Children.Add(start);
        st.Children.Add(Ui.Label("Без запусков квест выдаёт квестодатель при разговоре. Условия проверяются всегда.", true, 11));
        for (var ci = 0; ci < q.Conditions.Count; ci++)
        {
            var i0 = ci; var cnd = q.Conditions[ci];
            var type = new RefCombo(ConditionTypes, cnd.Type, null);
            FrameworkElement target = cnd.Type is "goldAtLeast" ? new TextBox { Text = (cnd.Value ?? 0).ToString(), Width = 80 } : cnd.Type is "flagTrue" or "flagFalse" ? new TextBox { Text = cnd.TargetId ?? "", Width = 120 } : new RefCombo(Targets(p, cnd.Type), cnd.TargetId, "— выбрать —");
            QuestDefinition Set(QuestDefinition d, QuestCondition v) => d with { Conditions = d.Conditions.Select((x, i) => i == i0 ? v : x).ToList() };
            type.SelectionChanged += (_, _) => Change(d => Set(d, new QuestCondition { Type = type.Value ?? "flagTrue" }), rebuild: true);
            if (target is RefCombo combo) combo.SelectionChanged += (_, _) => Change(d => Set(d, d.Conditions[i0] with { TargetId = combo.Value }));
            else if (target is TextBox box) box.TextChanged += (_, _) => Change(d => Set(d, cnd.Type == "goldAtLeast" ? d.Conditions[i0] with { Value = Math.Max(0, Ui.Read(box, 0)) } : d.Conditions[i0] with { TargetId = box.Text.Trim().Length > 0 ? box.Text.Trim() : null }));
            st.Children.Add(Ui.Row(type, target, Ui.Button("✕", () => Change(d => d with { Conditions = d.Conditions.Where((_, i) => i != i0).ToList() }, rebuild: true))));
        }
        for (var ti = 0; ti < q.Triggers.Count; ti++)
        {
            var i0 = ti; var trg = q.Triggers[ti];
            var type = new RefCombo(TriggerTypes, trg.Type, null);
            var target = new RefCombo(Targets(p, trg.Type), trg.TargetId, "— выбрать —");
            QuestDefinition Set(QuestDefinition d, QuestTrigger v) => d with { Triggers = d.Triggers.Select((x, i) => i == i0 ? v : x).ToList() };
            type.SelectionChanged += (_, _) => Change(d => Set(d, new QuestTrigger { Type = type.Value ?? "enterZone", TargetId = "x" }), rebuild: true);
            target.SelectionChanged += (_, _) => Change(d => Set(d, d.Triggers[i0] with { TargetId = target.Value ?? "x" }));
            st.Children.Add(Ui.Row(Ui.Label("Запуск:"), type, target, Ui.Button("✕", () => Change(d => d with { Triggers = d.Triggers.Where((_, i) => i != i0).ToList() }, rebuild: true))));
        }
        st.Children.Add(Ui.Row(
            Ui.Button("＋ Условие", () => Change(d => d with { Conditions = [.. d.Conditions, new QuestCondition { Type = "questCompleted" }] }, rebuild: true)),
            Ui.Button("＋ Запуск", () => Change(d => d with { Triggers = [.. d.Triggers, new QuestTrigger { Type = "enterZone", TargetId = "x" }] }, rebuild: true))));

        // Rewards.
        var rewards = new GroupBox { Header = "Награда" }; var rw = new StackPanel(); rewards.Content = rw; form.Children.Add(rewards);
        var gold = Ui.Number("Золото", q.RewardGold); var xp = Ui.Number("Опыт", q.RewardXp);
        gold.Box.TextChanged += (_, _) => Change(d => d with { RewardGold = Math.Max(0, (long)Ui.Read(gold.Box, 0)) });
        xp.Box.TextChanged += (_, _) => Change(d => d with { RewardXp = Math.Max(0, (long)Ui.Read(xp.Box, 0)) });
        rw.Children.Add(gold.Element); rw.Children.Add(xp.Element);
        var rewardItems = new TextBox { Text = string.Join(", ", q.RewardItemIds), ToolTip = "ID предметов через запятую: " + string.Join(", ", p.Items.Select(i => i.Id)) };
        rewardItems.TextChanged += (_, _) => Change(d => d with { RewardItemIds = rewardItems.Text.Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries).Where(id => p.Items.Any(i => i.Id == id)).ToList() });
        var rewardFlags = new TextBox { Text = string.Join(", ", q.RewardFlags), ToolTip = "Флаги открывают зоны и другие квесты" };
        rewardFlags.TextChanged += (_, _) => Change(d => d with { RewardFlags = rewardFlags.Text.Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries).Where(f => System.Text.RegularExpressions.Regex.IsMatch(f, "^[a-zA-Z0-9_-]+$")).ToList() });
        rw.Children.Add(Ui.Label("Предметы (ID)")); rw.Children.Add(rewardItems); rw.Children.Add(Ui.Label("Флаги")); rw.Children.Add(rewardFlags);

        form.Children.Add(Ui.Row(
            Ui.Button("💾 Сохранить квест", () => session.Apply([EditorSession.Op("quest.upsert") with { Quest = draft! }], $"Квест «{draft!.Name}» сохранён.")),
            Ui.Button("Удалить квест", () => { if (session.Apply([EditorSession.Op("quest.remove") with { DefinitionId = q.Id }], "Квест удалён.")) { selected = null; draft = null; Build(); } })));
        form.Children.Add(Ui.Label("Ошибки ссылок (нет цели, NPC не на карте) показываются при «▶ Играть» — пакет не публикуется, пока они есть.", true, 11));
        return form;
    }
}
