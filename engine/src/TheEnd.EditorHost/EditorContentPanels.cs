using System.Windows;
using System.Windows.Controls;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;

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

/// <summary>Zones: list, creation tools and every zone property from the old Zone Editor plus P2 passability layers and priority.</summary>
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
            list.Items.Add(new ListBoxItem { Content = $"{zone.Name} · {Types.FirstOrDefault(t => t.Id == zone.Type).Name}{(zone.Priority is { } pr && pr != 0 ? $" · приоритет {pr}" : "")}", Tag = zone.Id, Foreground = Ui.Text, IsSelected = zone.Id == session.SelectedZoneId });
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
        var priority = Ui.Number("Приоритет (перекрытие)", z.Priority ?? 0);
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

        var rules = new GroupBox { Header = "Правила и проходимость (P2)" }; var r = new StackPanel(); rules.Content = r; form.Children.Add(rules);
        var passability = new RefCombo([
            ("free", "Проходимо (по умолчанию)"),
            ("walkable", "Проходимо (мост поверх препятствий)"),
            ("road", "Дорога (ускорение ×1.25)"),
            ("sand", "Песок (×0.85)"),
            ("swamp", "Болото (×0.55)"),
            ("slow", "Замедляет (×0.5)"),
            ("danger", "Опасная земля (×0.9)"),
            ("water", "Вода (непроходимо)"),
            ("blocked", "Непроходимо")
        ], z.Passability ?? "free", null);
        var speedMult = Ui.Number("Множитель скорости (0 — по типу)", z.SpeedMultiplier ?? 0);
        var safe = new CheckBox { Content = "Безопасная: враги здесь не нападают", IsChecked = z.Safe == true };
        var danger = Ui.Number("Опасность 0–10", z.DangerLevel ?? 0); var recommended = Ui.Number("Рекоменд. уровень", z.RecommendedLevel ?? 0);
        var discovery = new CheckBox { Content = "Открывается при первом входе", IsChecked = z.RequiresDiscovery == true };
        r.Children.Add(Ui.Label("Проходимость")); r.Children.Add(passability); r.Children.Add(speedMult.Element);
        r.Children.Add(safe); r.Children.Add(danger.Element); r.Children.Add(recommended.Element); r.Children.Add(discovery);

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
                Passability = passability.Value is "free" ? null : passability.Value,
                SpeedMultiplier = Ui.Read(speedMult.Box, 0) is var sm && sm >= 0.05 ? Math.Clamp(sm, 0.05, 5.0) : null,
                Safe = safe.IsChecked == true ? true : null,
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

/// <summary>Quest editor supporting P2 branching steps, dependencies, start modes, deadlines, navigation hints, scripted interactions, and dynamic templates.</summary>
public sealed class QuestsPanel : ContentControl
{
    private readonly EditorSession session;
    private string? selected;
    private QuestDefinition? draft;
    private static readonly (string Id, string Name)[] ObjectiveTypes =
        [("talk", "Поговорить"), ("defeat", "Победить"), ("kill", "Убить"), ("winArena", "Победить на арене"), ("collect", "Собрать предмет"), ("deliver", "Принести предмет квестодателю"),
         ("useItem", "Использовать предмет"), ("payGold", "Заплатить золото"), ("enterZone", "Войти в зону"), ("discoverZone", "Открыть зону"), ("reachMarker", "Дойти до точки"), ("inspect", "Осмотреть объект"), ("interact", "Взаимодействовать"), ("choice", "Выбор в событии")];
    private static readonly (string Id, string Name)[] ConditionTypes =
        [("questCompleted", "Квест выполнен"), ("questNotCompleted", "Квест не выполнен"), ("questActive", "Квест активен"), ("questFailed", "Квест провален"), ("questOutcome", "Исход квеста"),
         ("hasItem", "Есть предмет"), ("hasNotItem", "Нет предмета"), ("goldAtLeast", "Золота не меньше"), ("levelAtLeast", "Уровень не меньше"),
         ("flagTrue", "Флаг есть"), ("flagFalse", "Флага нет"), ("zoneDiscovered", "Зона открыта"), ("npcAlive", "Персонаж жив"), ("npcDead", "Персонаж мёртв"), ("heroKnowsFact", "Герой знает факт")];
    private static readonly (string Id, string Name)[] TriggerTypes =
        [("talk", "Разговор с"), ("enterZone", "Вход в зону"), ("useItem", "Использование предмета"), ("defeat", "Победа над"), ("inspect", "Осмотр объекта"), ("itemAcquire", "Получение предмета")];
    private static readonly (string Id, string Name)[] StartModes =
        [("auto_start", "Автостарт (сразу при разговоре / триггере)"), ("offer_and_accept", "Предложение (Принять / Отклонить)"), ("hidden_start", "Скрытый старт (проявится по условию)")];
    private static readonly (string Id, string Name)[] HintModes =
        [("exact_marker", "Точная метка"), ("approximate_area", "Примерная область поиска"), ("text_only", "Только текст в журнале"), ("hidden", "Скрытая цель")];
    private static readonly (string Id, string Name)[] DependencyPolicies =
        [("protected", "Защищён сюжетом (нельзя убить)"), ("alternate_path", "Запасной путь (переход на другой этап)"), ("allow_permanent_loss", "Разрешить потерю (провал / недоступность)")];
    private static readonly (string Id, string Name)[] NotificationPolicies =
        [("immediate", "Сразу"), ("on_witness", "Если герой свидетель"), ("on_discovery", "При обнаружении на месте"), ("on_region_entry", "При входе в регион"), ("on_message", "Через письмо / гонца"), ("on_rumor", "Через слух в диалоге"), ("silent", "Без уведомления")];

    public QuestsPanel(EditorSession session)
    {
        this.session = session;
        session.ProjectChanged += () => { if (session.Project?.Quests.FirstOrDefault(q => q.Id == selected) is { } fresh) draft = fresh; Build(); };
        Build();
    }

    private List<(string Id, string Name)> Targets(ProjectDocument p, string type) => type switch
    {
        "talk" or "payGold" => p.Characters.Where(c => c.Role is not "hostile" and not "player").Select(c => (c.Id, c.Name)).ToList(),
        "defeat" or "kill" => p.Characters.Where(c => c.Role == "hostile").Select(c => (c.Id, c.Name)).ToList(),
        "npcAlive" or "npcDead" => p.Characters.Where(c => c.Role != "player").Select(c => (c.Id, c.Name)).ToList(),
        "winArena" => p.Arenas.Select(a => (a.Id, a.Name)).ToList(),
        "collect" or "deliver" or "useItem" or "itemAcquire" or "hasItem" or "hasNotItem" => p.Items.Select(i => (i.Id, i.Name)).ToList(),
        "enterZone" or "discoverZone" or "reachMarker" or "zoneDiscovered" => p.Zones.Select(z => (z.Id, z.Name)).ToList(),
        "inspect" or "interact" => p.Placements.Where(x => x.Kind == "object").Select(x => (x.Id, x.Name ?? x.Id))
            .Concat(p.Zones.Select(z => (z.Id, "Зона: " + z.Name)))
            .Concat(p.QuestInteractions.Select(i => (i.Id, "Событие: " + i.Name))).ToList(),
        "questCompleted" or "questNotCompleted" or "questActive" or "questFailed" or "questOutcome" => p.Quests.Where(q => q.Id != draft?.Id).Select(q => (q.Id, q.Name)).ToList(),
        _ => []
    };

    private void Build()
    {
        var stack = new StackPanel(); Content = Ui.Scroll(stack);
        stack.Children.Add(Ui.Title("Квесты"));
        if (session.Project is not { } project) return;
        var list = new ListBox { MaxHeight = 160, Margin = new Thickness(0, 4, 0, 4) };
        foreach (var quest in project.Quests.OrderBy(q => q.Name))
            list.Items.Add(new ListBoxItem { Content = $"{quest.Name} · этапов {Math.Max(quest.Steps.Count, quest.Objectives.Count)}{(quest.StartMode is { } sm ? $" · {sm}" : "")}", Tag = quest.Id, Foreground = Ui.Text, IsSelected = quest.Id == selected });
        list.SelectionChanged += (_, _) => { if (list.SelectedItem is ListBoxItem item && (string)item.Tag != selected) { selected = (string)item.Tag; draft = project.Quests.First(q => q.Id == selected); Build(); } };
        stack.Children.Add(list);
        stack.Children.Add(Ui.Row(Ui.Button("＋ Новый квест", () =>
        {
            var id = ContentAuthoring.NewId(project, "quest");
            draft = new QuestDefinition { Id = id, Name = "Новый квест", GiverCharacterId = project.Characters.FirstOrDefault(c => c.Role is "neutral" or "ally")?.Id ?? "", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 0, RewardXp = 0, Steps = [new() { Id = "step_1", Title = "Этап 1", Objectives = [new() { Id = "obj_1", Type = "talk", TargetId = project.Characters.FirstOrDefault()?.Id ?? "x", Count = 1, Text = "Поговорить" }] }] };
            selected = id; Build();
        })));
        if (draft is not null && selected is not null)
        {
            stack.Children.Add(Editor(project, draft));
        }
        stack.Children.Add(InteractionsSection(project));
        stack.Children.Add(DynamicTemplatesSection(project));
    }

    private void Change(Func<QuestDefinition, QuestDefinition> update, bool rebuild = false) { draft = update(draft!); if (rebuild) Build(); }

    private UIElement Editor(ProjectDocument p, QuestDefinition q)
    {
        var form = new StackPanel();
        if (q.Steps.Count == 0 && q.Objectives.Count > 0)
        {
            q = q with { Steps = q.Objectives.Select(o => new QuestStep { Id = "step_" + o.Id, Title = o.Text, Objectives = [o] }).ToList(), Objectives = [] };
            draft = q;
        }

        // Show live diagnostics for this quest
        var problems = ContentAuthoring.Problems(p, "quests", q.Id);
        if (problems.Count > 0)
        {
            var diagBox = new GroupBox { Header = $"Диагностика квеста ({problems.Count})" };
            var dp = new StackPanel(); diagBox.Content = dp; form.Children.Add(diagBox);
            foreach (var diag in problems)
            {
                dp.Children.Add(new TextBlock { Text = $"• [{diag.Code}] {diag.Message} ({diag.Path})", Foreground = Ui.Bad, TextWrapping = TextWrapping.Wrap, FontSize = 11 });
            }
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

        var startMode = new RefCombo(StartModes, q.StartMode, "— по умолчанию (автостарт) —");
        startMode.SelectionChanged += (_, _) => Change(d => d with { StartMode = startMode.Value });
        form.Children.Add(Ui.Label("Режим старта (ADR-P2-03)")); form.Children.Add(startMode);

        var navHint = new RefCombo(HintModes, q.NavigationHint, "— по умолчанию (точная метка) —");
        navHint.SelectionChanged += (_, _) => Change(d => d with { NavigationHint = navHint.Value });
        form.Children.Add(Ui.Label("Навигационная подсказка (ADR-P2-04)")); form.Children.Add(navHint);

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
        var stepsBox = new GroupBox { Header = $"Этапы и переходы · {q.Steps.Count}" }; var steps = new StackPanel(); stepsBox.Content = steps; form.Children.Add(stepsBox);
        var stepRefs = q.Steps.Select(s => (s.Id, s.Title.Length > 0 ? s.Title : s.Id)).ToList();
        var outcomeRefs = q.Outcomes.Select(o => (o.Id, o.Title)).ToList();

        for (var si = 0; si < q.Steps.Count; si++)
        {
            var index = si; var step = q.Steps[si];
            var card = new Border { BorderBrush = Ui.Border, BorderThickness = new Thickness(1), Padding = new Thickness(6), Margin = new Thickness(0, 4, 0, 4) };
            var c = new StackPanel(); card.Child = c; steps.Children.Add(card);
            QuestDefinition SetStep(QuestDefinition d, QuestStep s) => d with { Steps = d.Steps.Select((x, i) => i == index ? s : x).ToList() };
            var title = new TextBox { Text = step.Title }; title.TextChanged += (_, _) => Change(d => SetStep(d, d.Steps[index] with { Title = title.Text }));
            c.Children.Add(Ui.Label($"Этап {index + 1} ({step.Id})")); c.Children.Add(title);
            var journal = new TextBox { Text = step.JournalText ?? "", TextWrapping = TextWrapping.Wrap, ToolTip = "Текст в журнале при начале этапа" };
            journal.TextChanged += (_, _) => Change(d => SetStep(d, d.Steps[index] with { JournalText = journal.Text.Length > 0 ? journal.Text : null }));
            c.Children.Add(Ui.Label("Журнал", true, 11)); c.Children.Add(journal);

            var logicOp = new RefCombo([("and", "Все обязательные цели (И)"), ("or", "Любая из целей (ИЛИ)")], step.LogicalOperator ?? "and", null);
            logicOp.SelectionChanged += (_, _) => Change(d => SetStep(d, d.Steps[index] with { LogicalOperator = logicOp.Value == "and" ? null : logicOp.Value }));
            var revealOnEnter = new CheckBox { Content = "Раскрывать скрытый квест на этом этапе", IsChecked = step.RevealOnEnter == true };
            revealOnEnter.Click += (_, _) => Change(d => SetStep(d, d.Steps[index] with { RevealOnEnter = revealOnEnter.IsChecked == true ? true : null }));
            c.Children.Add(Ui.Row(Ui.Label("Логика целей:"), logicOp, revealOnEnter));

            for (var oi = 0; oi < step.Objectives.Count; oi++)
            {
                var oIndex = oi; var o = step.Objectives[oi];
                QuestDefinition SetObjective(QuestDefinition d, QuestObjective value) => SetStep(d, d.Steps[index] with { Objectives = d.Steps[index].Objectives.Select((x, i) => i == oIndex ? value : x).ToList() });
                var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
                var type = new RefCombo(ObjectiveTypes, o.Type, null);
                var target = new RefCombo(Targets(p, o.Type), o.TargetId, "— цель —");
                var count = new TextBox { Text = o.Count.ToString(), Width = 50, ToolTip = o.Type == "payGold" ? "Сумма" : "Количество" };
                var text = new TextBox { Text = o.Text, MinWidth = 140, ToolTip = "Текст цели в журнале" };
                var objHint = new RefCombo(HintModes, o.NavigationHint, "— подсказка как у квеста —");
                var optional = new CheckBox { Content = "необяз.", IsChecked = o.Optional == true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) };
                type.SelectionChanged += (_, _) => Change(d => SetObjective(d, d.Steps[index].Objectives[oIndex] with { Type = type.Value ?? "talk", TargetId = "x" }), rebuild: true);
                target.SelectionChanged += (_, _) => Change(d => SetObjective(d, d.Steps[index].Objectives[oIndex] with { TargetId = target.Value ?? "x" }));
                count.TextChanged += (_, _) => Change(d => SetObjective(d, d.Steps[index].Objectives[oIndex] with { Count = Math.Max(1, (long)Math.Round(Ui.Read(count, 1))) }));
                text.TextChanged += (_, _) => Change(d => SetObjective(d, d.Steps[index].Objectives[oIndex] with { Text = text.Text }));
                objHint.SelectionChanged += (_, _) => Change(d => SetObjective(d, d.Steps[index].Objectives[oIndex] with { NavigationHint = objHint.Value }));
                optional.Click += (_, _) => Change(d => SetObjective(d, d.Steps[index].Objectives[oIndex] with { Optional = optional.IsChecked == true ? true : null }));
                row.Children.Add(type); row.Children.Add(target); row.Children.Add(count); row.Children.Add(text); row.Children.Add(objHint); row.Children.Add(optional);
                row.Children.Add(Ui.Button("🎯", () => session.FocusTarget(o.Type, o.TargetId), "Показать цель на карте"));
                row.Children.Add(Ui.Button("✕", () => Change(d => SetStep(d, d.Steps[index] with { Objectives = d.Steps[index].Objectives.Where((_, i) => i != oIndex).ToList() }), rebuild: true), "Удалить цель"));
                c.Children.Add(row);
            }

            // Branching Transitions
            for (var tri = 0; tri < step.Transitions.Count; tri++)
            {
                var tIndex = tri; var tr = step.Transitions[tri];
                QuestDefinition SetTransition(QuestDefinition d, QuestTransition value) => SetStep(d, d.Steps[index] with { Transitions = d.Steps[index].Transitions.Select((x, i) => i == tIndex ? value : x).ToList() });
                var trStep = new RefCombo(stepRefs.Where(s => s.Id != step.Id), tr.TargetStepId, "— к этапу —");
                var trOutcome = new RefCombo(outcomeRefs, tr.OutcomeId, "— или к финалу —");
                var trPrio = new TextBox { Text = tr.Priority.ToString(), Width = 45, ToolTip = "Приоритет ветки" };
                var trFallback = new CheckBox { Content = "fallback", IsChecked = tr.IsFallback == true, VerticalAlignment = VerticalAlignment.Center };
                trStep.SelectionChanged += (_, _) => Change(d => SetTransition(d, d.Steps[index].Transitions[tIndex] with { TargetStepId = trStep.Value }));
                trOutcome.SelectionChanged += (_, _) => Change(d => SetTransition(d, d.Steps[index].Transitions[tIndex] with { OutcomeId = trOutcome.Value }));
                trPrio.TextChanged += (_, _) => Change(d => SetTransition(d, d.Steps[index].Transitions[tIndex] with { Priority = (long)Math.Round(Ui.Read(trPrio, 0)) }));
                trFallback.Click += (_, _) => Change(d => SetTransition(d, d.Steps[index].Transitions[tIndex] with { IsFallback = trFallback.IsChecked == true ? true : null }));
                c.Children.Add(Ui.Row(Ui.Label("Ветка:"), trStep, trOutcome, Ui.Label("Приор.:"), trPrio, trFallback,
                    Ui.Button("✕", () => Change(d => SetStep(d, d.Steps[index] with { Transitions = d.Steps[index].Transitions.Where((_, i) => i != tIndex).ToList() }), rebuild: true))));
            }

            var next = new RefCombo(stepRefs.Where(s => s.Id != step.Id), step.NextStepId, "— следующий по порядку / конец —");
            next.SelectionChanged += (_, _) => Change(d => SetStep(d, d.Steps[index] with { NextStepId = next.Value }));
            var fail = new RefCombo(stepRefs.Where(s => s.Id != step.Id), step.FailureStepId, "— при поражении: без провала —");
            fail.SelectionChanged += (_, _) => Change(d => SetStep(d, d.Steps[index] with { FailureStepId = fail.Value }));
            c.Children.Add(Ui.Row(Ui.Label("Дальше:"), next)); c.Children.Add(Ui.Row(Ui.Label("Если герой пал:"), fail));
            c.Children.Add(Ui.Row(
                Ui.Button("＋ Цель", () => Change(d => SetStep(d, d.Steps[index] with { Objectives = [.. d.Steps[index].Objectives, new QuestObjective { Id = "obj_" + Guid.NewGuid().ToString("N")[..6], Type = "talk", TargetId = "x", Count = 1, Text = "Новая цель" }] }), rebuild: true)),
                Ui.Button("＋ Ветка перехода", () => Change(d => SetStep(d, d.Steps[index] with { Transitions = [.. d.Steps[index].Transitions, new QuestTransition { Id = "tr_" + Guid.NewGuid().ToString("N")[..6], Priority = 10 }] }), rebuild: true)),
                Ui.Button("Удалить этап", () => Change(d => d with { Steps = d.Steps.Where((_, i) => i != index).ToList() }, rebuild: true))));
        }
        steps.Children.Add(Ui.Button("＋ Этап", () => Change(d => d with { Steps = [.. d.Steps, new QuestStep { Id = "step_" + Guid.NewGuid().ToString("N")[..6], Title = $"Этап {d.Steps.Count + 1}",
            Objectives = [new QuestObjective { Id = "obj_" + Guid.NewGuid().ToString("N")[..6], Type = "talk", TargetId = "x", Count = 1, Text = "Новая цель" }] }] }, rebuild: true)));

        // Story Dependencies (ADR-P2-01 & ADR-P2-06)
        var depBox = new GroupBox { Header = $"Сюжетные зависимости и защита NPC · {q.Dependencies.Count}" }; var depStack = new StackPanel(); depBox.Content = depStack; form.Children.Add(depBox);
        for (var di = 0; di < q.Dependencies.Count; di++)
        {
            var dIdx = di; var dep = q.Dependencies[di];
            QuestDefinition SetDep(QuestDefinition d, QuestDependencyPolicy val) => d with { Dependencies = d.Dependencies.Select((x, i) => i == dIdx ? val : x).ToList() };
            var targetNpc = new RefCombo(p.Characters.Where(c => c.Role != "player").Select(c => (c.Id, c.Name)), dep.TargetId, "— NPC —");
            var policy = new RefCombo(DependencyPolicies, dep.Policy, null);
            var notif = new RefCombo(NotificationPolicies, dep.NotificationPolicy ?? "immediate", null);
            var altStep = new RefCombo(stepRefs, dep.AlternateStepId, "— запасной этап —");
            targetNpc.SelectionChanged += (_, _) => Change(d => SetDep(d, d.Dependencies[dIdx] with { TargetId = targetNpc.Value ?? "x" }));
            policy.SelectionChanged += (_, _) => Change(d => SetDep(d, d.Dependencies[dIdx] with { Policy = policy.Value ?? "protected" }), rebuild: true);
            notif.SelectionChanged += (_, _) => Change(d => SetDep(d, d.Dependencies[dIdx] with { NotificationPolicy = notif.Value }));
            altStep.SelectionChanged += (_, _) => Change(d => SetDep(d, d.Dependencies[dIdx] with { AlternateStepId = altStep.Value }));
            depStack.Children.Add(Ui.Row(targetNpc, policy, notif, altStep,
                Ui.Button("✕", () => Change(d => d with { Dependencies = d.Dependencies.Where((_, i) => i != dIdx).ToList() }, rebuild: true))));
        }
        depStack.Children.Add(Ui.Button("＋ Зависимость NPC", () => Change(d => d with
        {
            Dependencies = [.. d.Dependencies, new QuestDependencyPolicy
            {
                Id = "dep_" + Guid.NewGuid().ToString("N")[..6],
                TargetKind = "character",
                TargetId = p.Characters.FirstOrDefault(c => c.Role != "player")?.Id ?? "x",
                Policy = "protected",
                Scope = "while_quest_active",
                NotificationPolicy = "immediate"
            }]
        }, rebuild: true)));

        // Outcomes (ADR-P2-02)
        var outBox = new GroupBox { Header = $"Финалы и развилки наград · {q.Outcomes.Count}" }; var outStack = new StackPanel(); outBox.Content = outStack; form.Children.Add(outBox);
        for (var oi = 0; oi < q.Outcomes.Count; oi++)
        {
            var oIdx = oi; var oc = q.Outcomes[oi];
            QuestDefinition SetOut(QuestDefinition d, QuestOutcomeDefinition val) => d with { Outcomes = d.Outcomes.Select((x, i) => i == oIdx ? val : x).ToList() };
            var oTitle = new TextBox { Text = oc.Title, MinWidth = 120 };
            var oStatus = new RefCombo([("completed", "Выполнен"), ("failed", "Провален")], oc.Status, null);
            var oGold = new TextBox { Text = oc.RewardGold.ToString(), Width = 60, ToolTip = "Золото" };
            var oXp = new TextBox { Text = oc.RewardXp.ToString(), Width = 60, ToolTip = "Опыт" };
            oTitle.TextChanged += (_, _) => Change(d => SetOut(d, d.Outcomes[oIdx] with { Title = oTitle.Text }));
            oStatus.SelectionChanged += (_, _) => Change(d => SetOut(d, d.Outcomes[oIdx] with { Status = oStatus.Value ?? "completed" }));
            oGold.TextChanged += (_, _) => Change(d => SetOut(d, d.Outcomes[oIdx] with { RewardGold = Math.Max(0, (long)Ui.Read(oGold, 0)) }));
            oXp.TextChanged += (_, _) => Change(d => SetOut(d, d.Outcomes[oIdx] with { RewardXp = Math.Max(0, (long)Ui.Read(oXp, 0)) }));
            outStack.Children.Add(Ui.Row(Ui.Label(oc.Id), oTitle, oStatus, Ui.Label("Зол:"), oGold, Ui.Label("Оп:"), oXp,
                Ui.Button("✕", () => Change(d => d with { Outcomes = d.Outcomes.Where((_, i) => i != oIdx).ToList() }, rebuild: true))));
        }
        outStack.Children.Add(Ui.Button("＋ Финал (Outcome)", () => Change(d => d with
        {
            Outcomes = [.. d.Outcomes, new QuestOutcomeDefinition
            {
                Id = "outcome_" + (d.Outcomes.Count + 1),
                Title = $"Финал {d.Outcomes.Count + 1}",
                Status = "completed",
                RewardGold = d.RewardGold,
                RewardXp = d.RewardXp
            }]
        }, rebuild: true)));

        // Deadline (ADR-P2-07)
        var dlBox = new GroupBox { Header = "Дедлайн (игровые такты, 30 тактов = 1 сек)" }; var dlStack = new StackPanel(); dlBox.Content = dlStack; form.Children.Add(dlBox);
        var hasDl = new CheckBox { Content = "Ограничить время выполнения", IsChecked = q.Deadline is not null };
        hasDl.Click += (_, _) => Change(d => d with { Deadline = hasDl.IsChecked == true ? new QuestDeadline { StartTrigger = "on_accept", DurationTicks = 30 * 60, Outcome = "fail" } : null }, rebuild: true);
        dlStack.Children.Add(hasDl);
        if (q.Deadline is { } dl)
        {
            var dlTrig = new RefCombo([("on_accept", "При принятии"), ("on_offer", "При предложении"), ("on_world_event", "По событию мира")], dl.StartTrigger, null);
            var dlTicks = Ui.Number("Длительность, тактов", dl.DurationTicks);
            var dlOut = new RefCombo([("fail", "Провал квеста"), ("unavailable", "Сделать недоступным"), ("alternate_path", "Переход на запасной этап"), ("skip_step", "Пропустить этап"), ("change_reward", "Изменить награду")], dl.Outcome, null);
            var dlStep = new RefCombo(stepRefs, dl.TargetStepId, "— целевой этап —");
            dlTrig.SelectionChanged += (_, _) => Change(d => d with { Deadline = d.Deadline! with { StartTrigger = dlTrig.Value ?? "on_accept" } });
            dlTicks.Box.TextChanged += (_, _) => Change(d => d with { Deadline = d.Deadline! with { DurationTicks = Math.Max(1, (long)Ui.Read(dlTicks.Box, 300)) } });
            dlOut.SelectionChanged += (_, _) => Change(d => d with { Deadline = d.Deadline! with { Outcome = dlOut.Value ?? "fail" } });
            dlStep.SelectionChanged += (_, _) => Change(d => d with { Deadline = d.Deadline! with { TargetStepId = dlStep.Value } });
            dlStack.Children.Add(Ui.Row(Ui.Label("Старт:"), dlTrig, Ui.Label("Исход:"), dlOut));
            dlStack.Children.Add(dlTicks.Element);
            dlStack.Children.Add(Ui.Row(Ui.Label("Этап при истечении:"), dlStep));
        }

        // Start rules.
        var start = new GroupBox { Header = "Когда квест можно начать" }; var st = new StackPanel(); start.Content = st; form.Children.Add(start);
        st.Children.Add(Ui.Label("Без запусков квест выдаёт квестодатель при разговоре. Условия проверяются всегда.", true, 11));
        for (var ci = 0; ci < q.Conditions.Count; ci++)
        {
            var i0 = ci; var cnd = q.Conditions[ci];
            var type = new RefCombo(ConditionTypes, cnd.Type, null);
            FrameworkElement target = cnd.Type is "goldAtLeast" or "levelAtLeast" ? new TextBox { Text = (cnd.Value ?? 0).ToString(), Width = 80 } : cnd.Type is "flagTrue" or "flagFalse" or "heroKnowsFact" ? new TextBox { Text = cnd.TargetId ?? "", Width = 120 } : new RefCombo(Targets(p, cnd.Type), cnd.TargetId, "— выбрать —");
            QuestDefinition Set(QuestDefinition d, QuestCondition v) => d with { Conditions = d.Conditions.Select((x, i) => i == i0 ? v : x).ToList() };
            type.SelectionChanged += (_, _) => Change(d => Set(d, new QuestCondition { Type = type.Value ?? "flagTrue" }), rebuild: true);
            if (target is RefCombo combo) combo.SelectionChanged += (_, _) => Change(d => Set(d, d.Conditions[i0] with { TargetId = combo.Value }));
            else if (target is TextBox box) box.TextChanged += (_, _) => Change(d => Set(d, cnd.Type is "goldAtLeast" or "levelAtLeast" ? d.Conditions[i0] with { Value = Math.Max(0, Ui.Read(box, 0)) } : d.Conditions[i0] with { TargetId = box.Text.Trim().Length > 0 ? box.Text.Trim() : null }));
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
        form.Children.Add(Ui.Label("Ошибки ссылок (нет цели, NPC не на карте, конфликты политик) показываются при «▶ Играть» — пакет не публикуется, пока они есть.", true, 11));
        return form;
    }

    private UIElement InteractionsSection(ProjectDocument p)
    {
        var box = new GroupBox { Header = $"Сценарные взаимодействия · {p.QuestInteractions.Count}" };
        var s = new StackPanel(); box.Content = s;
        foreach (var inter in p.QuestInteractions)
        {
            var cur = inter;
            s.Children.Add(Ui.Row(
                Ui.Label($"{cur.Name} ({cur.TriggerType} → {cur.TargetId}) · вариантов: {cur.Choices.Count}"),
                Ui.Button("Удалить", () => session.Apply([EditorSession.Op("interaction.remove") with { DefinitionId = cur.Id }], "Взаимодействие удалено."))));
        }
        s.Children.Add(Ui.Button("＋ Новое взаимодействие", () =>
        {
            var id = ContentAuthoring.NewId(p, "inter");
            var targetId = p.Zones.FirstOrDefault()?.Id ?? p.Characters.FirstOrDefault()?.Id ?? "target_1";
            var inter = new QuestInteractionDefinition
            {
                Id = id,
                Name = "Осмотр места",
                TriggerType = p.Zones.Count > 0 ? "zone_inspect" : "npc_interact",
                TargetId = targetId,
                Prompt = "Осмотреть",
                Description = "Вы замечаете следы у дороги.",
                ConsumeOnUse = true,
                Choices = [new() { Id = "choice_1", Text = "Изучить следы", ResultText = "Найдена улика." }]
            };
            session.Apply([EditorSession.Op("interaction.upsert") with { Interaction = inter }], $"Создано взаимодействие «{inter.Name}».");
        }));
        return box;
    }

    private UIElement DynamicTemplatesSection(ProjectDocument p)
    {
        var box = new GroupBox { Header = $"Шаблоны динамических квестов · {p.DynamicQuestTemplates.Count}" };
        var s = new StackPanel(); box.Content = s;
        foreach (var tpl in p.DynamicQuestTemplates)
        {
            var cur = tpl;
            s.Children.Add(Ui.Row(
                Ui.Label($"{cur.Name} ({cur.WorldEventType}) · макс. {cur.MaxActiveInstances}"),
                Ui.Button("Удалить", () => session.Apply([EditorSession.Op("dynamicTemplate.remove") with { DefinitionId = cur.Id }], "Шаблон удалён."))));
        }
        s.Children.Add(Ui.Button("＋ Новый шаблон", () =>
        {
            var id = ContentAuthoring.NewId(p, "dyntpl");
            var giverId = p.Characters.FirstOrDefault(c => c.Role is "neutral" or "ally")?.Id;
            var itemId = p.Items.FirstOrDefault()?.Id;
            var tpl = new DynamicQuestTemplate
            {
                Id = id,
                Name = "Поставка припасов",
                WorldEventType = "resource_deficit",
                StartMode = "offer_and_accept",
                GiverCharacterId = giverId,
                TargetItemId = itemId,
                ObjectiveType = "deliver",
                TargetCount = 3,
                TitleTemplate = "Поставка: {item}",
                OfferTextTemplate = "Нам срочно требуется {item}.",
                ProgressTextTemplate = "Ждём поставку {item}.",
                CompleteTextTemplate = "Спасибо за выручку!",
                RewardGold = 25,
                RewardXp = 40,
                CooldownTicks = 30 * 60,
                MaxActiveInstances = 1
            };
            session.Apply([EditorSession.Op("dynamicTemplate.upsert") with { DynamicTemplate = tpl }], $"Создан шаблон «{tpl.Name}».");
        }));
        return box;
    }
}

/// <summary>P3-005 Native Dialogue Graph Editor & Contextual Template Preview panel.</summary>
public sealed class DialoguesPanel : ContentControl
{
    private readonly EditorSession session;
    private string? selected;
    public DialoguesPanel(EditorSession session)
    {
        this.session = session;
        session.ProjectChanged += Build;
        Build();
    }

    private void Build()
    {
        var stack = new StackPanel(); Content = Ui.Scroll(stack);
        stack.Children.Add(Ui.Title("Диалоги (P3)"));
        stack.Children.Add(Ui.Label("Деревья диалогов с условиями, эффектами и контекстными шаблонами ({speaker.name}, {relationship.greeting}, {rumor.subject}, {shop.next_open_time}, {settlement.needed_job}).", true, 11));
        if (session.Project is not { } p) return;

        stack.Children.Add(Ui.Button("＋ Новый диалог", () =>
        {
            var dlg = ContentAuthoring.NewDialogue(p);
            if (session.Apply([EditorSession.Op("dialogue.upsert") with { Dialogue = dlg }], $"Создан диалог «{dlg.Name}»."))
            {
                selected = dlg.Id;
                Build();
            }
        }));

        var list = new ListBox { MaxHeight = 150, Margin = new Thickness(0, 4, 0, 4) };
        foreach (var d in p.Dialogues.OrderBy(x => x.Name))
        {
            var npcName = d.NpcCharacterId is { } cid ? p.Characters.FirstOrDefault(c => c.Id == cid)?.Name ?? cid : "общий";
            list.Items.Add(new ListBoxItem { Content = $"{d.Name} · {npcName} ({d.Nodes.Count} узл.)", Tag = d.Id, Foreground = Ui.Text, IsSelected = d.Id == selected });
        }
        list.SelectionChanged += (_, _) => { if (list.SelectedItem is ListBoxItem { Tag: string id } && id != selected) { selected = id; Build(); } };
        stack.Children.Add(list);

        if (p.Dialogues.FirstOrDefault(d => d.Id == selected) is not { } cur) return;

        foreach (var diag in ContentAuthoring.Problems(p, "dialogues", cur.Id))
            stack.Children.Add(new TextBlock { Text = $"⚠ {diag.Message}", Foreground = Ui.Bad, FontSize = 11, TextWrapping = TextWrapping.Wrap });

        var name = new TextBox { Text = cur.Name };
        var npc = new RefCombo(p.Characters.Where(c => c.Role != "player").Select(c => (c.Id, c.Name)), cur.NpcCharacterId);
        var startNode = new TextBox { Text = cur.StartNodeId };
        stack.Children.Add(Ui.Label("Название диалога")); stack.Children.Add(name);
        stack.Children.Add(Ui.Label("Персонаж (NPC)")); stack.Children.Add(npc);
        stack.Children.Add(Ui.Label("Стартовый узел")); stack.Children.Add(startNode);

        var nodesPanel = new StackPanel();
        var editedNodes = cur.Nodes.Select(n => n with { Choices = [.. n.Choices] }).ToList();
        for (var i = 0; i < editedNodes.Count; i++)
        {
            var idx = i;
            var n = editedNodes[idx];
            var nBox = new GroupBox { Header = $"Узел [{n.Id}] ({n.Speaker})", Margin = new Thickness(0, 4, 0, 4) };
            var ns = new StackPanel(); nBox.Content = ns;
            var nText = new TextBox { Text = n.Text, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, MinHeight = 40 };
            var nFallback = new TextBox { Text = n.FallbackText ?? "" };
            ns.Children.Add(Ui.Label("Текст реплики (поддерживает {шаблоны})")); ns.Children.Add(nText);
            ns.Children.Add(Ui.Label("Запасной текст (fallback, если у NPC нет данных для шаблона)")); ns.Children.Add(nFallback);
            foreach (var ch in n.Choices)
            {
                ns.Children.Add(Ui.Label($"  ↳ [{ch.Id}] «{ch.Text}» → {ch.NextNodeId ?? ch.ActionType ?? "конец"}", true, 11));
            }
            nText.TextChanged += (_, _) => editedNodes[idx] = editedNodes[idx] with { Text = nText.Text };
            nFallback.TextChanged += (_, _) => editedNodes[idx] = editedNodes[idx] with { FallbackText = nFallback.Text.Trim().Length > 0 ? nFallback.Text.Trim() : null };
            nodesPanel.Children.Add(nBox);
        }
        stack.Children.Add(nodesPanel);

        stack.Children.Add(Ui.Row(
            Ui.Button("＋ Узел", () =>
            {
                var nextId = $"node_{cur.Nodes.Count + 1}";
                var updated = cur with { Nodes = [.. editedNodes, new DialogueNode { Id = nextId, Speaker = "npc", Text = "Новая реплика.", Choices = [new DialogueChoice { Id = "c1", Text = "Понятно.", ActionType = "close" }] }] };
                session.Apply([EditorSession.Op("dialogue.upsert") with { Dialogue = updated }], "Добавлен узел диалога.");
            }),
            Ui.Button("💾 Сохранить диалог", () =>
            {
                var updated = cur with
                {
                    Name = name.Text.Trim().Length > 0 ? name.Text.Trim() : cur.Name,
                    NpcCharacterId = npc.Value,
                    StartNodeId = startNode.Text.Trim().Length > 0 ? startNode.Text.Trim() : cur.StartNodeId,
                    Nodes = editedNodes
                };
                session.Apply([EditorSession.Op("dialogue.upsert") with { Dialogue = updated }], $"Диалог «{updated.Name}» сохранён.");
            }),
            Ui.Button("Удалить", () =>
            {
                if (session.Apply([EditorSession.Op("dialogue.remove") with { DefinitionId = cur.Id }], "Диалог удалён.")) { selected = null; Build(); }
            })));
    }
}

/// <summary>P3-006 & P3-015 Native Settlements, Vacancies & Spawn Sources Editor panel.</summary>
public sealed class SettlementsAndSpawnsPanel : ContentControl
{
    private readonly EditorSession session;
    public SettlementsAndSpawnsPanel(EditorSession session)
    {
        this.session = session;
        session.ProjectChanged += Build;
        Build();
    }

    private void Build()
    {
        var stack = new StackPanel(); Content = Ui.Scroll(stack);
        stack.Children.Add(Ui.Title("Поселения и точки спавна (P3)"));
        if (session.Project is not { } p) return;

        var stBox = new GroupBox { Header = $"Поселения и вакансии · {p.Settlements.Count}", Margin = new Thickness(0, 4, 0, 6) };
        var sts = new StackPanel(); stBox.Content = sts;
        foreach (var st in p.Settlements)
        {
            var cur = st;
            sts.Children.Add(Ui.Row(
                Ui.Label($"{cur.Name} (зона: {cur.ZoneId ?? "—"}, вакансий: {cur.Vacancies.Count})"),
                Ui.Button("＋ Вакансия", () =>
                {
                    var v = new SettlementVacancyDefinition { Id = $"vac_{cur.Vacancies.Count + 1}", Role = "blacksmith", AllowSpawnReplacement = true };
                    session.Apply([EditorSession.Op("settlement.upsert") with { Settlement = cur with { Vacancies = [.. cur.Vacancies, v] } }], "Вакансия добавлена.");
                }),
                Ui.Button("Удалить", () => session.Apply([EditorSession.Op("settlement.remove") with { DefinitionId = cur.Id }], "Поселение удалено."))));
        }
        sts.Children.Add(Ui.Button("＋ Новое поселение", () =>
        {
            var st = ContentAuthoring.NewSettlement(p);
            session.Apply([EditorSession.Op("settlement.upsert") with { Settlement = st }], $"Создано поселение «{st.Name}».");
        }));
        stack.Children.Add(stBox);

        var spBox = new GroupBox { Header = $"Источники спавна (Spawn Point / Zone / Lair) · {p.SpawnSources.Count}" };
        var sps = new StackPanel(); spBox.Content = sps;
        foreach (var sp in p.SpawnSources)
        {
            var cur = sp;
            sps.Children.Add(Ui.Row(
                Ui.Label($"{cur.Name} [{cur.Kind}] ({cur.X:0},{cur.Z:0} r={cur.Radius:0}) · макс. живых: {cur.MaxAlive} · {cur.RespawnPolicy}"),
                Ui.Button("Удалить", () => session.Apply([EditorSession.Op("spawnSource.remove") with { DefinitionId = cur.Id }], "Источник спавна удалён."))));
        }
        sps.Children.Add(Ui.Button("＋ Новый источник спавна", () =>
        {
            var sp = ContentAuthoring.NewSpawnSource(p);
            session.Apply([EditorSession.Op("spawnSource.upsert") with { SpawnSource = sp }], $"Создан источник спавна «{sp.Name}».");
        }));
        stack.Children.Add(spBox);
    }
}
