using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;

namespace TheEnd.EditorHost;

/// <summary>P3-005 Native Dialogue Graph Editor, Inspector & Contextual Preview.</summary>
public sealed class DialogueGraphEditor : ContentControl
{
    private readonly EditorSession session;
    private string? selectedDialogueId;
    private string? selectedNodeId;
    private bool isPreviewMode;
    private string? searchQuery;

    // Node graph coordinates preserved during session
    private readonly Dictionary<string, Dictionary<string, Point>> nodeCoordinates = new(StringComparer.Ordinal);

    // UI Controls
    private readonly NodeGraphControl graph = new();
    private readonly StackPanel inspectorStack = new();
    private readonly ScrollViewer inspectorScroll;
    private readonly ComboBox dialogueSelector = new() { MinWidth = 220, Margin = new Thickness(4, 0, 4, 0) };
    private readonly TextBox searchBox = new() { Width = 150, Margin = new Thickness(4, 0, 4, 0) };
    private readonly Button modeGraphBtn;
    private readonly Button modePreviewBtn;
    private readonly Grid mainViewGrid = new();
    private readonly ContentControl previewHost = new();

    // Condition & Action presets
    private static readonly (string Id, string Name)[] ConditionTypes =
    [
        ("npcRelationshipMin", "Отношение не ниже (trust/affection/resentment)"),
        ("npcRelationshipMax", "Отношение не выше"),
        ("npcRelationshipKind", "Тип отношений (friend, enemy, neutral)"),
        ("hasItem", "Есть предмет"),
        ("hasNotItem", "Нет предмета"),
        ("goldAtLeast", "Золота не меньше чем"),
        ("questCompleted", "Квест выполнен"),
        ("questActive", "Квест активен"),
        ("questNotCompleted", "Квест не выполнен"),
        ("worldHourBetween", "Час суток между"),
        ("weatherIs", "Погода (rain — дождь, clear — ясно)"),
        ("npcKnowsFact", "NPC знает факт"),
        ("heroKnowsFact", "Герой знает факт"),
        ("npcBelievesFact", "NPC верит слуху")
    ];

    private static readonly (string Id, string Name)[] ActionTypes =
    [
        ("none", "— Переход к узлу —"),
        ("close", "✕ Завершить разговор"),
        ("offer_quest", "❗ Предложить квест (Принять/Отклонить)"),
        ("start_quest", "▶ Начать квест сразу"),
        ("trade", "⚖ Открыть торговлю"),
        ("open_mine", "⛏ Открыть шахту"),
        ("change_citizenship", "📜 Сменить гражданство")
    ];

    private static readonly (string Id, string Name)[] EffectTypes =
    [
        ("grant_gold", "Выдать золото"),
        ("take_gold", "Забрать золото"),
        ("grant_item", "Выдать предмет"),
        ("take_item", "Забрать предмет"),
        ("change_relationship", "Изменить отношение"),
        ("grant_knowledge", "Передать слух/факт"),
        ("set_flag", "Установить флаг"),
        ("teach_skill", "Научить умению (цель — id умения)"),
        ("teach_craft", "Начать ремесло (цель — smith; число — опыт)"),
        ("set_weather", "Погода: rain, clear, auto; число — минут")
    ];

    public DialogueGraphEditor(EditorSession session)
    {
        this.session = session;
        inspectorScroll = Ui.Scroll(inspectorStack);

        modeGraphBtn = Ui.Button("📊 Граф", () => SetPreviewMode(false));
        modePreviewBtn = Ui.Button("💬 Предпросмотр", () => SetPreviewMode(true));

        var root = new DockPanel();
        Content = root;

        // Top Toolbar
        var topBar = new Border
        {
            Background = Ui.Panel,
            BorderBrush = Ui.Border,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(8, 4, 8, 4)
        };
        DockPanel.SetDock(topBar, Dock.Top);
        root.Children.Add(topBar);

        var barRow = new DockPanel();
        topBar.Child = barRow;

        // Left controls: Selector, New, Copy, Delete
        var leftBar = new StackPanel { Orientation = Orientation.Horizontal };
        leftBar.Children.Add(new TextBlock { Text = "Диалог:", Foreground = Ui.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) });
        leftBar.Children.Add(dialogueSelector);
        dialogueSelector.SelectionChanged += (_, _) =>
        {
            if (dialogueSelector.SelectedItem is ComboBoxItem { Tag: string id } && id != selectedDialogueId)
            {
                selectedDialogueId = id;
                selectedNodeId = null;
                RebuildDialogue();
            }
        };

        leftBar.Children.Add(Ui.Button("＋ Новый", CreateNewDialogue, "Создать новый диалог"));
        leftBar.Children.Add(Ui.Button("＋ Для торговца", CreateTraderDialogue, "Готовый разговор для торговца, у которого его ещё нет: товары, новости, работа, прощание"));
        leftBar.Children.Add(Ui.Button("📋 Копия", DuplicateDialogue, "Дублировать текущий диалог"));
        leftBar.Children.Add(Ui.Button("🗑 Удалить", DeleteDialogue, "Удалить текущий диалог"));
        DockPanel.SetDock(leftBar, Dock.Left);
        barRow.Children.Add(leftBar);

        // Right controls: Search, Mode Switcher
        var rightBar = new StackPanel { Orientation = Orientation.Horizontal };
        rightBar.Children.Add(new TextBlock { Text = "🔍", Foreground = Ui.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 2, 0) });
        searchBox.ToolTip = "Поиск узла, текста реплики или ответа";
        searchBox.TextChanged += (_, _) =>
        {
            searchQuery = searchBox.Text;
            graph.HighlightQuery(searchQuery);
        };
        rightBar.Children.Add(searchBox);
        rightBar.Children.Add(modeGraphBtn);
        rightBar.Children.Add(modePreviewBtn);
        DockPanel.SetDock(rightBar, Dock.Right);
        barRow.Children.Add(rightBar);

        // Main View Area: Column 0 = Graph Canvas, Column 1 = Splitter, Column 2 = Inspector
        mainViewGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        mainViewGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4, GridUnitType.Pixel) });
        mainViewGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(400, GridUnitType.Pixel), MinWidth = 280, MaxWidth = 650 });

        Grid.SetColumn(graph, 0);
        mainViewGrid.Children.Add(graph);

        var splitter = new GridSplitter
        {
            Width = 4,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Stretch,
            Background = Ui.Border,
            ShowsPreview = false
        };
        Grid.SetColumn(splitter, 1);
        mainViewGrid.Children.Add(splitter);

        Grid.SetColumn(inspectorScroll, 2);
        mainViewGrid.Children.Add(inspectorScroll);

        root.Children.Add(mainViewGrid);

        // Graph events
        graph.NodeSelected += id =>
        {
            selectedNodeId = id;
            RebuildInspector();
        };
        graph.NodeMoved += (id, x, y) =>
        {
            if (selectedDialogueId is { } dlgId)
            {
                if (!nodeCoordinates.TryGetValue(dlgId, out var coords))
                {
                    coords = new(StringComparer.Ordinal);
                    nodeCoordinates[dlgId] = coords;
                }
                coords[id] = new Point(x, y);
            }
        };

        // The graph is dear to draw: while nobody sees it, it waits for being shown.
        var behind = false;
        session.ProjectChanged += () => { if (IsVisible) RebuildAll(); else behind = true; };
        IsVisibleChanged += (_, _) => { if (IsVisible && behind) { behind = false; RebuildAll(); } };
        RebuildAll();
    }

    private void SetPreviewMode(bool preview)
    {
        isPreviewMode = preview;
        modeGraphBtn.FontWeight = isPreviewMode ? FontWeights.Normal : FontWeights.Bold;
        modePreviewBtn.FontWeight = isPreviewMode ? FontWeights.Bold : FontWeights.Normal;

        if (Content is DockPanel root)
        {
            if (root.Children.Contains(mainViewGrid)) root.Children.Remove(mainViewGrid);
            if (root.Children.Contains(previewHost)) root.Children.Remove(previewHost);

            if (isPreviewMode)
            {
                BuildPreview();
                root.Children.Add(previewHost);
            }
            else
            {
                root.Children.Add(mainViewGrid);
            }
        }
    }

    private void CreateNewDialogue()
    {
        if (session.Project is not { } p) return;
        var dlg = ContentAuthoring.NewDialogue(p);
        if (session.Apply([EditorSession.Op("dialogue.upsert") with { Dialogue = dlg }], $"Создан диалог «{dlg.Name}»."))
        {
            selectedDialogueId = dlg.Id;
            selectedNodeId = dlg.StartNodeId;
            RebuildAll();
        }
    }

    private void CreateTraderDialogue()
    {
        if (session.Project is not { } p) return;
        if (p.Characters.FirstOrDefault(c => c.ShopItemIds.Count > 0 && c.DialogueIds.Count == 0 && p.Dialogues.All(d => d.NpcCharacterId != c.Id)) is not { } trader) { session.Say("Нет торговцев без разговора."); return; }
        var dlg = ContentAuthoring.NewTraderDialogue(p, trader);
        if (session.Apply([EditorSession.Op("dialogue.upsert") with { Dialogue = dlg }], $"Создан диалог «{dlg.Name}»."))
        {
            selectedDialogueId = dlg.Id; selectedNodeId = dlg.StartNodeId; RebuildAll();
        }
    }

    private void DuplicateDialogue()
    {
        if (session.Project is not { } p || CurrentDialogue() is not { } cur) return;
        var newId = ContentAuthoring.NewId(p, "dlg");
        var copy = cur with
        {
            Id = newId,
            Name = cur.Name + " (копия)",
            Nodes = [.. cur.Nodes.Select(n => n with { Choices = [.. n.Choices] })]
        };
        if (session.Apply([EditorSession.Op("dialogue.upsert") with { Dialogue = copy }], $"Диалог «{copy.Name}» продублирован."))
        {
            selectedDialogueId = copy.Id;
            selectedNodeId = copy.StartNodeId;
            RebuildAll();
        }
    }

    private void DeleteDialogue()
    {
        if (CurrentDialogue() is not { } cur) return;
        if (session.Apply([EditorSession.Op("dialogue.remove") with { DefinitionId = cur.Id }], $"Диалог «{cur.Name}» удалён."))
        {
            selectedDialogueId = null;
            selectedNodeId = null;
            RebuildAll();
        }
    }

    private DialogueDefinition? CurrentDialogue()
    {
        if (session.Project is not { } p) return null;
        return p.Dialogues.FirstOrDefault(d => d.Id == selectedDialogueId) ?? p.Dialogues.FirstOrDefault();
    }

    private void RebuildAll()
    {
        if (session.Project is not { } p) return;

        // Refresh dialogue selector dropdown
        dialogueSelector.Items.Clear();
        var allDialogues = p.Dialogues.OrderBy(d => d.Name).ToList();
        if (allDialogues.Count == 0)
        {
            selectedDialogueId = null;
            dialogueSelector.Items.Add(new ComboBoxItem { Content = "(Нет диалогов)", IsSelected = true });
            graph.SetNodes([]);
            inspectorStack.Children.Clear();
            inspectorStack.Children.Add(Ui.Label("В проекте пока нет диалогов. Нажмите «＋ Новый диалог», чтобы создать первый диалог."));
            return;
        }

        if (string.IsNullOrEmpty(selectedDialogueId) || !allDialogues.Any(d => d.Id == selectedDialogueId))
            selectedDialogueId = allDialogues[0].Id;

        foreach (var d in allDialogues)
        {
            var charName = d.NpcCharacterId is { } cid ? p.Characters.FirstOrDefault(c => c.Id == cid)?.Name ?? cid : "общий";
            dialogueSelector.Items.Add(new ComboBoxItem
            {
                Content = $"{d.Name} · {charName} ({d.Nodes.Count} узл.)",
                Tag = d.Id,
                IsSelected = d.Id == selectedDialogueId
            });
        }

        RebuildDialogue();
    }

    private void RebuildDialogue()
    {
        if (CurrentDialogue() is not { } cur || session.Project is not { } p)
        {
            graph.SetNodes([]);
            inspectorStack.Children.Clear();
            return;
        }

        selectedDialogueId = cur.Id;

        // Ensure start node
        if (string.IsNullOrEmpty(cur.StartNodeId) || !cur.Nodes.Any(n => n.Id == cur.StartNodeId))
        {
            if (cur.Nodes.Count > 0)
            {
                cur = cur with { StartNodeId = cur.Nodes[0].Id };
            }
        }

        if (string.IsNullOrEmpty(selectedNodeId) || !cur.Nodes.Any(n => n.Id == selectedNodeId))
        {
            selectedNodeId = cur.StartNodeId;
        }

        // Diagnostics for this dialogue
        var problems = ContentAuthoring.Problems(p, "dialogues", cur.Id);
        var problemByNode = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var prob in problems)
        {
            var match = System.Text.RegularExpressions.Regex.Match(prob.Path, @"nodes\[([^\]]+)\]");
            var nId = match.Success ? match.Groups[1].Value : cur.StartNodeId;
            if (!problemByNode.TryGetValue(nId, out var list))
            {
                list = [];
                problemByNode[nId] = list;
            }
            list.Add(prob.Message);
        }

        // Get or initialize coordinates
        if (!nodeCoordinates.TryGetValue(cur.Id, out var coords))
        {
            coords = new(StringComparer.Ordinal);
            nodeCoordinates[cur.Id] = coords;
        }

        // Convert DialogueNodes to GraphNodeItems
        var graphNodes = new List<GraphNodeItem>();
        for (var i = 0; i < cur.Nodes.Count; i++)
        {
            var n = cur.Nodes[i];
            if (!coords.TryGetValue(n.Id, out var pt))
            {
                // Default position in column
                pt = new Point(60.0 + (i * 280.0), 60.0 + (i % 2 * 120.0));
                coords[n.Id] = pt;
            }

            var gNode = new GraphNodeItem
            {
                Id = n.Id,
                Title = n.Id,
                Subtitle = n.Speaker,
                Snippet = n.Text,
                FallbackSnippet = n.FallbackText,
                X = pt.X,
                Y = pt.Y,
                IsStart = n.Id == cur.StartNodeId,
                IsTerminal = n.IsTerminal == true,
                Tag = n
            };

            if (problemByNode.TryGetValue(n.Id, out var nWarns))
                gNode.Warnings.AddRange(nWarns);

            foreach (var ch in n.Choices)
            {
                var targetExists = !string.IsNullOrEmpty(ch.NextNodeId) && cur.Nodes.Any(x => x.Id == ch.NextNodeId);
                var isBroken = !string.IsNullOrEmpty(ch.NextNodeId) && !targetExists;

                var actionDesc = ch.ActionType switch
                {
                    "close" => "✕ закрыть",
                    "offer_quest" => $"❗ квест {ch.ActionTargetId}",
                    "start_quest" => $"▶ квест {ch.ActionTargetId}",
                    "trade" => "⚖ торговля",
                    "open_mine" => "⛏ шахта",
                    "change_citizenship" => "📜 гражданство",
                    _ => null
                };

                gNode.Outputs.Add(new GraphPortItem
                {
                    Id = ch.Id,
                    Label = ch.Text,
                    TargetNodeId = ch.NextNodeId,
                    ActionSummary = actionDesc,
                    HasConditions = ch.Conditions.Count > 0,
                    HasEffects = ch.Effects.Count > 0,
                    IsBroken = isBroken,
                    Tag = ch
                });
            }

            graphNodes.Add(gNode);
        }

        graph.SetNodes(graphNodes, selectedNodeId);
        RebuildInspector();

        if (isPreviewMode) BuildPreview();
    }

    private void RebuildInspector()
    {
        inspectorStack.Children.Clear();
        if (session.Project is not { } p || CurrentDialogue() is not { } cur) return;

        // Dialogue properties section
        var dlgBox = new GroupBox { Header = $"Свойства диалога: {cur.Name}" };
        var ds = new StackPanel(); dlgBox.Content = ds;

        var nameBox = new TextBox { Text = cur.Name, Margin = new Thickness(0, 2, 0, 4) };
        var npcCombo = new RefCombo(p.Characters.Where(c => c.Role != "player").Select(c => (c.Id, c.Name)), cur.NpcCharacterId, "— Общий (для всех) —");
        var priorityBox = new TextBox { Text = (cur.Priority ?? 0).ToString(), Width = 60, Margin = new Thickness(0, 2, 0, 4) };

        var startNodeCombo = new ComboBox { Margin = new Thickness(0, 2, 0, 4) };
        foreach (var n in cur.Nodes) startNodeCombo.Items.Add(new ComboBoxItem { Content = n.Id, Tag = n.Id, IsSelected = n.Id == cur.StartNodeId });

        ds.Children.Add(Ui.Label("Название диалога")); ds.Children.Add(nameBox);
        ds.Children.Add(Ui.Label("Персонаж (NPC)")); ds.Children.Add(npcCombo);
        ds.Children.Add(Ui.Row(Ui.Label("Приоритет: "), priorityBox, Ui.Label("Стартовый узел: "), startNodeCombo));

        nameBox.LostFocus += (_, _) => ApplyDialogueMeta(cur with { Name = nameBox.Text.Trim() });
        npcCombo.SelectionChanged += (_, _) => ApplyDialogueMeta(cur with { NpcCharacterId = npcCombo.Value });
        priorityBox.LostFocus += (_, _) =>
        {
            if (long.TryParse(priorityBox.Text, out var pr)) ApplyDialogueMeta(cur with { Priority = pr });
        };
        startNodeCombo.SelectionChanged += (_, _) =>
        {
            if (startNodeCombo.SelectedItem is ComboBoxItem { Tag: string sid } && sid != cur.StartNodeId)
            {
                ApplyDialogueMeta(cur with { StartNodeId = sid });
            }
        };

        inspectorStack.Children.Add(dlgBox);

        // Diagnostics
        var problems = ContentAuthoring.Problems(p, "dialogues", cur.Id);
        if (problems.Count > 0)
        {
            var warnBox = new GroupBox { Header = $"⚠ Ошибки проверки ({problems.Count})", Foreground = Ui.Bad };
            var ws = new StackPanel(); warnBox.Content = ws;
            foreach (var prob in problems)
            {
                var row = new TextBlock { Text = $"• {prob.Message}", Foreground = Ui.Bad, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1), Cursor = Cursors.Hand };
                row.MouseLeftButtonDown += (_, _) =>
                {
                    var match = System.Text.RegularExpressions.Regex.Match(prob.Path, @"nodes\[([^\]]+)\]");
                    if (match.Success)
                    {
                        selectedNodeId = match.Groups[1].Value;
                        graph.SelectNode(selectedNodeId, center: true);
                        RebuildInspector();
                    }
                };
                ws.Children.Add(row);
            }
            inspectorStack.Children.Add(warnBox);
        }

        // Node editing
        var node = cur.Nodes.FirstOrDefault(n => n.Id == selectedNodeId);
        if (node is null)
        {
            inspectorStack.Children.Add(Ui.Label("Выберите узел на графе для редактирования.", true, 12));
            inspectorStack.Children.Add(Ui.Button("＋ Добавить узел", () => AddNode(cur)));
            return;
        }

        var nodeBox = new GroupBox { Header = $"Узел [{node.Id}]", Foreground = Ui.Accent };
        var ns = new StackPanel(); nodeBox.Content = ns;

        // Speaker & Terminal
        var speakerCombo = new ComboBox { Margin = new Thickness(0, 2, 0, 4) };
        speakerCombo.Items.Add(new ComboBoxItem { Content = "NPC", Tag = "npc", IsSelected = node.Speaker is not ("player" or "narrator") && string.IsNullOrEmpty(node.SpeakerCharacterId) });
        speakerCombo.Items.Add(new ComboBoxItem { Content = "Игрок (Player)", Tag = "player", IsSelected = node.Speaker == "player" });
        speakerCombo.Items.Add(new ComboBoxItem { Content = "Рассказчик (без портрета)", Tag = "narrator", IsSelected = node.Speaker == "narrator" });
        // Anyone else may put in a word: their portrait then joins the talk.
        foreach (var other in p.Characters.Where(c => c.Role != "player" && c.Id != cur.NpcCharacterId))
            speakerCombo.Items.Add(new ComboBoxItem { Content = $"Вмешивается: {other.Name}", Tag = "@" + other.Id, IsSelected = node.Speaker == "npc" && node.SpeakerCharacterId == other.Id });
        speakerCombo.SelectionChanged += (_, _) =>
        {
            if (speakerCombo.SelectedItem is ComboBoxItem { Tag: string spk })
                UpdateCurrentNode(cur, spk[0] == '@' ? node with { Speaker = "npc", SpeakerCharacterId = spk[1..] } : node with { Speaker = spk, SpeakerCharacterId = null });
        };

        var terminalCheck = new CheckBox { Content = "Конечный узел (завершает разговор)", IsChecked = node.IsTerminal == true, Margin = new Thickness(0, 4, 0, 4) };
        terminalCheck.Click += (_, _) => UpdateCurrentNode(cur, node with { IsTerminal = terminalCheck.IsChecked == true });

        ns.Children.Add(Ui.Row(Ui.Label("Говорящий: "), speakerCombo, terminalCheck));

        // Speech Text
        var textBox = new TextBox { Text = node.Text, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, MinHeight = 55, Margin = new Thickness(0, 2, 0, 2) };
        textBox.LostFocus += (_, _) =>
        {
            if (textBox.Text != node.Text) UpdateCurrentNode(cur, node with { Text = textBox.Text });
        };

        ns.Children.Add(Ui.Label("Реплика (поддерживает {шаблоны})"));
        ns.Children.Add(textBox);

        // How it is said, and how long the hero may think.
        var moodCombo = new ComboBox { MinWidth = 130 };
        foreach (var (id, name) in new[] { ("", "— по словам —"), ("neutral", "спокойно"), ("happy", "радостно"), ("angry", "зло"), ("sad", "грустно"), ("surprised", "удивлённо"), ("pain", "с болью"), ("disgust", "с отвращением") })
            moodCombo.Items.Add(new ComboBoxItem { Content = name, Tag = id, IsSelected = (node.Emotion ?? "") == id });
        moodCombo.SelectionChanged += (_, _) => { if (moodCombo.SelectedItem is ComboBoxItem { Tag: string mood }) UpdateCurrentNode(cur, node with { Emotion = mood.Length == 0 ? null : mood }); };
        ns.Children.Add(Ui.Row(Ui.Label("Настроение: "), moodCombo));
        if (node.Choices.Count > 0)
        {
            var timeBox = new TextBox { Text = node.AnswerSeconds?.ToString("0.#") ?? "", Width = 50, ToolTip = "Пусто — думать можно сколько угодно" };
            timeBox.LostFocus += (_, _) =>
            {
                double? time = double.TryParse(timeBox.Text.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s) && s > 0 ? Math.Clamp(s, 1, 120) : null;
                if (time != node.AnswerSeconds) UpdateCurrentNode(cur, node with { AnswerSeconds = time });
            };
            var silentCombo = new ComboBox { MinWidth = 180 }; silentCombo.Items.Add(new ComboBoxItem { Content = "— разговор окончен —", Tag = "", IsSelected = string.IsNullOrEmpty(node.SilentChoiceId) });
            foreach (var choice in node.Choices) silentCombo.Items.Add(new ComboBoxItem { Content = choice.Text, Tag = choice.Id, IsSelected = node.SilentChoiceId == choice.Id });
            silentCombo.SelectionChanged += (_, _) => { if (silentCombo.SelectedItem is ComboBoxItem { Tag: string silent }) UpdateCurrentNode(cur, node with { SilentChoiceId = silent.Length == 0 ? null : silent }); };
            ns.Children.Add(Ui.Row(Ui.Label("Время на ответ, с: "), timeBox, Ui.Label("Если промолчать: "), silentCombo));
        }

        // Template snippet buttons
        var tplRow = new WrapPanel { Margin = new Thickness(0, 2, 0, 4) };
        void InsertTpl(string tag)
        {
            var idx = textBox.SelectionStart;
            textBox.Text = textBox.Text.Insert(idx, tag);
            textBox.SelectionStart = idx + tag.Length;
            textBox.Focus();
            UpdateCurrentNode(cur, node with { Text = textBox.Text });
        }
        tplRow.Children.Add(Ui.Button("{speaker.name}", () => InsertTpl("{speaker.name}"), "Имя собеседника"));
        tplRow.Children.Add(Ui.Button("{relationship.greeting}", () => InsertTpl("{relationship.greeting}"), "Приветствие по уровню дружбы"));
        tplRow.Children.Add(Ui.Button("{rumor.subject}", () => InsertTpl("{rumor.subject}"), "Тема свежего слуха"));
        tplRow.Children.Add(Ui.Button("{shop.next_open_time}", () => InsertTpl("{shop.next_open_time}"), "Время открытия лавки"));
        tplRow.Children.Add(Ui.Button("{settlement.needed_job}", () => InsertTpl("{settlement.needed_job}"), "Дефицитная профессия"));
        ns.Children.Add(tplRow);

        // Fallback text
        var fallbackBox = new TextBox { Text = node.FallbackText ?? "", Margin = new Thickness(0, 2, 0, 4) };
        fallbackBox.LostFocus += (_, _) =>
        {
            var val = string.IsNullOrWhiteSpace(fallbackBox.Text) ? null : fallbackBox.Text.Trim();
            if (val != node.FallbackText) UpdateCurrentNode(cur, node with { FallbackText = val });
        };
        ns.Children.Add(Ui.Label("Запасной текст (если у NPC нет данных или не выполнены условия)"));
        ns.Children.Add(fallbackBox);

        // Node Conditions & Effects
        BuildConditionsEditor(ns, "Условия доступности узла", node.Conditions, cList => UpdateCurrentNode(cur, node with { Conditions = cList }));
        BuildEffectsEditor(ns, "Эффекты при входе в узел", node.OnEnterEffects, eList => UpdateCurrentNode(cur, node with { OnEnterEffects = eList }));

        // Choices section
        var choicesBox = new GroupBox { Header = $"Варианты ответа ({node.Choices.Count})", Margin = new Thickness(0, 6, 0, 4) };
        var cs = new StackPanel(); choicesBox.Content = cs;

        cs.Children.Add(Ui.Button("＋ Добавить ответ", () =>
        {
            var nextChoiceId = $"c_{node.Choices.Count + 1}";
            var newChoice = new DialogueChoice
            {
                Id = nextChoiceId,
                Text = "Новый ответ.",
                ActionType = "close"
            };
            UpdateCurrentNode(cur, node with { Choices = [.. node.Choices, newChoice] });
        }));

        for (var ci = 0; ci < node.Choices.Count; ci++)
        {
            var choiceIdx = ci;
            var ch = node.Choices[choiceIdx];
            var chCard = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)),
                BorderBrush = Ui.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(6),
                Margin = new Thickness(0, 4, 0, 4)
            };
            var chs = new StackPanel(); chCard.Child = chs;

            // Choice Header with Delete
            var chHead = new DockPanel();
            var delBtn = Ui.Button("✕", () =>
            {
                var nextChoices = node.Choices.Where((_, idx) => idx != choiceIdx).ToList();
                UpdateCurrentNode(cur, node with { Choices = nextChoices });
            }, "Удалить этот ответ");
            delBtn.Foreground = Ui.Bad;
            DockPanel.SetDock(delBtn, Dock.Right);
            chHead.Children.Add(delBtn);
            chHead.Children.Add(new TextBlock { Text = $"Ответ #{choiceIdx + 1} [{ch.Id}]", FontWeight = FontWeights.SemiBold, Foreground = Ui.Accent });
            chs.Children.Add(chHead);

            // Choice text
            var chTextBox = new TextBox { Text = ch.Text, Margin = new Thickness(0, 2, 0, 4) };
            chTextBox.LostFocus += (_, _) =>
            {
                if (chTextBox.Text != ch.Text)
                {
                    var updated = node.Choices.ToArray();
                    updated[choiceIdx] = updated[choiceIdx] with { Text = chTextBox.Text };
                    UpdateCurrentNode(cur, node with { Choices = [.. updated] });
                }
            };
            chs.Children.Add(Ui.Label("Текст ответа:"));
            chs.Children.Add(chTextBox);

            // Transition: NextNodeId
            var targetCombo = new ComboBox { Margin = new Thickness(0, 2, 0, 4) };
            targetCombo.Items.Add(new ComboBoxItem { Content = "— Конец разговора / Действие —", Tag = "" });
            foreach (var other in cur.Nodes)
            {
                targetCombo.Items.Add(new ComboBoxItem { Content = $"→ [{other.Id}] {other.Text[..Math.Min(25, other.Text.Length)]}...", Tag = other.Id, IsSelected = other.Id == ch.NextNodeId });
            }
            targetCombo.SelectionChanged += (_, _) =>
            {
                if (targetCombo.SelectedItem is ComboBoxItem { Tag: string tid })
                {
                    var updated = node.Choices.ToArray();
                    updated[choiceIdx] = updated[choiceIdx] with { NextNodeId = string.IsNullOrEmpty(tid) ? null : tid };
                    UpdateCurrentNode(cur, node with { Choices = [.. updated] });
                }
            };
            chs.Children.Add(Ui.Label("Переход к узлу:"));
            chs.Children.Add(targetCombo);

            // Action Type & Action Target
            var actionCombo = new ComboBox { Margin = new Thickness(0, 2, 0, 4) };
            foreach (var (aId, aName) in ActionTypes)
            {
                actionCombo.Items.Add(new ComboBoxItem { Content = aName, Tag = aId, IsSelected = (ch.ActionType ?? "none") == aId });
            }
            var targetBox = new TextBox { Text = ch.ActionTargetId ?? "", Margin = new Thickness(0, 2, 0, 4) };
            targetBox.ToolTip = "ID квеста, предмета или действия";

            actionCombo.SelectionChanged += (_, _) =>
            {
                if (actionCombo.SelectedItem is ComboBoxItem { Tag: string at })
                {
                    var updated = node.Choices.ToArray();
                    var actionVal = at == "none" ? null : at;
                    updated[choiceIdx] = updated[choiceIdx] with { ActionType = actionVal };
                    UpdateCurrentNode(cur, node with { Choices = [.. updated] });
                }
            };
            targetBox.LostFocus += (_, _) =>
            {
                var val = string.IsNullOrWhiteSpace(targetBox.Text) ? null : targetBox.Text.Trim();
                if (val != ch.ActionTargetId)
                {
                    var updated = node.Choices.ToArray();
                    updated[choiceIdx] = updated[choiceIdx] with { ActionTargetId = val };
                    UpdateCurrentNode(cur, node with { Choices = [.. updated] });
                }
            };

            chs.Children.Add(Ui.Row(Ui.Label("Действие: "), actionCombo));
            chs.Children.Add(Ui.Label("Цель действия (QuestId / ItemId):"));
            chs.Children.Add(targetBox);

            // Lock Reason & ShowWhenUnavailable
            var showCheck = new CheckBox { Content = "Показывать заблокированным, если условия не выполнены", IsChecked = ch.ShowWhenUnavailable == true, Margin = new Thickness(0, 2, 0, 2) };
            var lockReasonBox = new TextBox { Text = ch.LockedReason ?? "", Margin = new Thickness(0, 2, 0, 4) };

            showCheck.Click += (_, _) =>
            {
                var updated = node.Choices.ToArray();
                updated[choiceIdx] = updated[choiceIdx] with { ShowWhenUnavailable = showCheck.IsChecked == true };
                UpdateCurrentNode(cur, node with { Choices = [.. updated] });
            };
            lockReasonBox.LostFocus += (_, _) =>
            {
                var val = string.IsNullOrWhiteSpace(lockReasonBox.Text) ? null : lockReasonBox.Text.Trim();
                if (val != ch.LockedReason)
                {
                    var updated = node.Choices.ToArray();
                    updated[choiceIdx] = updated[choiceIdx] with { LockedReason = val };
                    UpdateCurrentNode(cur, node with { Choices = [.. updated] });
                }
            };

            chs.Children.Add(showCheck);
            chs.Children.Add(Ui.Label("Причина блокировки (LockedReason):"));
            chs.Children.Add(lockReasonBox);

            // Choice Conditions, Visibility Conditions & Effects
            BuildConditionsEditor(chs, "Условия доступности ответа", ch.Conditions, conds =>
            {
                var updated = node.Choices.ToArray();
                updated[choiceIdx] = updated[choiceIdx] with { Conditions = conds };
                UpdateCurrentNode(cur, node with { Choices = [.. updated] });
            });

            BuildConditionsEditor(chs, "Условия видимости ответа", ch.VisibilityConditions, vConds =>
            {
                var updated = node.Choices.ToArray();
                updated[choiceIdx] = updated[choiceIdx] with { VisibilityConditions = vConds };
                UpdateCurrentNode(cur, node with { Choices = [.. updated] });
            });

            BuildEffectsEditor(chs, "Эффекты при выборе", ch.Effects, effs =>
            {
                var updated = node.Choices.ToArray();
                updated[choiceIdx] = updated[choiceIdx] with { Effects = effs };
                UpdateCurrentNode(cur, node with { Choices = [.. updated] });
            });

            cs.Children.Add(chCard);
        }
        ns.Children.Add(choicesBox);

        // Node buttons
        ns.Children.Add(Ui.Row(
            Ui.Button("＋ Новый узел", () => AddNode(cur)),
            Ui.Button("🗑 Удалить этот узел", () => DeleteNode(cur, node.Id))
        ));

        inspectorStack.Children.Add(nodeBox);
    }

    private void BuildConditionsEditor(StackPanel parent, string title, List<QuestCondition> conditions, Action<List<QuestCondition>> onSave)
    {
        var box = new GroupBox { Header = $"{title} ({conditions.Count})", Margin = new Thickness(0, 4, 0, 4) };
        var s = new StackPanel(); box.Content = s;

        s.Children.Add(Ui.Button("＋ Условие", () =>
        {
            var next = new List<QuestCondition>(conditions)
            {
                new QuestCondition { Type = "npcRelationshipMin", TargetId = "", Value = 30, ExpectedValue = "trust" }
            };
            onSave(next);
        }));

        for (var i = 0; i < conditions.Count; i++)
        {
            var idx = i;
            var c = conditions[idx];
            var row = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(4),
                Margin = new Thickness(0, 2, 0, 2)
            };
            var rs = new StackPanel(); row.Child = rs;

            var head = new DockPanel();
            var del = Ui.Button("✕", () =>
            {
                var next = conditions.Where((_, ci) => ci != idx).ToList();
                onSave(next);
            });
            del.Foreground = Ui.Bad;
            DockPanel.SetDock(del, Dock.Right);
            head.Children.Add(del);

            var typeCombo = new ComboBox();
            foreach (var (tId, tName) in ConditionTypes)
                typeCombo.Items.Add(new ComboBoxItem { Content = tName, Tag = tId, IsSelected = c.Type == tId });
            head.Children.Add(typeCombo);
            rs.Children.Add(head);

            var targetBox = new TextBox { Text = c.TargetId ?? "", Margin = new Thickness(0, 2, 0, 2) };
            var valBox = new TextBox { Text = (c.Value ?? 0).ToString(), Width = 60, Margin = new Thickness(0, 2, 0, 2) };
            var expBox = new TextBox { Text = c.ExpectedValue ?? "", Width = 90, Margin = new Thickness(0, 2, 0, 2) };

            rs.Children.Add(Ui.Row(Ui.Label("Цель / NPC: "), targetBox));
            rs.Children.Add(Ui.Row(Ui.Label("Значение: "), valBox, Ui.Label("Метрика / Ожидание: "), expBox));

            void Commit()
            {
                var selType = (typeCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? c.Type;
                double.TryParse(valBox.Text.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsedVal);
                var updated = conditions.ToArray();
                updated[idx] = updated[idx] with
                {
                    Type = selType,
                    TargetId = string.IsNullOrWhiteSpace(targetBox.Text) ? null : targetBox.Text.Trim(),
                    Value = parsedVal,
                    ExpectedValue = string.IsNullOrWhiteSpace(expBox.Text) ? null : expBox.Text.Trim()
                };
                onSave([.. updated]);
            }

            typeCombo.SelectionChanged += (_, _) => Commit();
            targetBox.LostFocus += (_, _) => Commit();
            valBox.LostFocus += (_, _) => Commit();
            expBox.LostFocus += (_, _) => Commit();

            s.Children.Add(row);
        }

        parent.Children.Add(box);
    }

    private void BuildEffectsEditor(StackPanel parent, string title, List<QuestEffect> effects, Action<List<QuestEffect>> onSave)
    {
        var box = new GroupBox { Header = $"{title} ({effects.Count})", Margin = new Thickness(0, 4, 0, 4) };
        var s = new StackPanel(); box.Content = s;

        s.Children.Add(Ui.Button("＋ Эффект", () =>
        {
            var next = new List<QuestEffect>(effects)
            {
                new QuestEffect { Type = "grant_gold", TargetId = "player", Amount = 10 }
            };
            onSave(next);
        }));

        for (var i = 0; i < effects.Count; i++)
        {
            var idx = i;
            var eff = effects[idx];
            var row = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(4),
                Margin = new Thickness(0, 2, 0, 2)
            };
            var rs = new StackPanel(); row.Child = rs;

            var head = new DockPanel();
            var del = Ui.Button("✕", () =>
            {
                var next = effects.Where((_, ei) => ei != idx).ToList();
                onSave(next);
            });
            del.Foreground = Ui.Bad;
            DockPanel.SetDock(del, Dock.Right);
            head.Children.Add(del);

            var typeCombo = new ComboBox();
            foreach (var (tId, tName) in EffectTypes)
                typeCombo.Items.Add(new ComboBoxItem { Content = tName, Tag = tId, IsSelected = eff.Type == tId });
            head.Children.Add(typeCombo);
            rs.Children.Add(head);

            var targetBox = new TextBox { Text = eff.TargetId, Margin = new Thickness(0, 2, 0, 2) };
            var amountBox = new TextBox { Text = (eff.Amount ?? 0).ToString(), Width = 60, Margin = new Thickness(0, 2, 0, 2) };
            var valBox = new TextBox { Text = eff.Value ?? "", Width = 90, Margin = new Thickness(0, 2, 0, 2) };

            rs.Children.Add(Ui.Row(Ui.Label("Цель: "), targetBox));
            rs.Children.Add(Ui.Row(Ui.Label("Количество: "), amountBox, Ui.Label("Значение: "), valBox));

            void Commit()
            {
                var selType = (typeCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? eff.Type;
                long.TryParse(amountBox.Text, out var parsedAmt);
                var updated = effects.ToArray();
                updated[idx] = updated[idx] with
                {
                    Type = selType,
                    TargetId = string.IsNullOrWhiteSpace(targetBox.Text) ? "player" : targetBox.Text.Trim(),
                    Amount = parsedAmt,
                    Value = string.IsNullOrWhiteSpace(valBox.Text) ? null : valBox.Text.Trim()
                };
                onSave([.. updated]);
            }

            typeCombo.SelectionChanged += (_, _) => Commit();
            targetBox.LostFocus += (_, _) => Commit();
            amountBox.LostFocus += (_, _) => Commit();
            valBox.LostFocus += (_, _) => Commit();

            s.Children.Add(row);
        }

        parent.Children.Add(box);
    }

    private void ApplyDialogueMeta(DialogueDefinition updated)
    {
        session.Apply([EditorSession.Op("dialogue.upsert") with { Dialogue = updated }], $"Обновлён диалог «{updated.Name}».");
    }

    private void UpdateCurrentNode(DialogueDefinition dlg, DialogueNode updatedNode)
    {
        var nodes = dlg.Nodes.Select(n => n.Id == updatedNode.Id ? updatedNode : n).ToList();
        var updatedDlg = dlg with { Nodes = nodes };
        session.Apply([EditorSession.Op("dialogue.upsert") with { Dialogue = updatedDlg }], $"Узел [{updatedNode.Id}] обновлён.");
    }

    private void AddNode(DialogueDefinition dlg)
    {
        var nextId = $"node_{dlg.Nodes.Count + 1}";
        var newNode = new DialogueNode
        {
            Id = nextId,
            Speaker = "npc",
            Text = "Новая реплика.",
            Choices = [new DialogueChoice { Id = "c1", Text = "Понятно.", ActionType = "close" }]
        };
        var updated = dlg with { Nodes = [.. dlg.Nodes, newNode] };
        if (session.Apply([EditorSession.Op("dialogue.upsert") with { Dialogue = updated }], $"Добавлен узел [{nextId}]."))
        {
            selectedNodeId = nextId;
            RebuildDialogue();
        }
    }

    private void DeleteNode(DialogueDefinition dlg, string nodeId)
    {
        if (dlg.Nodes.Count <= 1)
        {
            session.Say("Нельзя удалить единственный узел в диалоге.");
            return;
        }

        var nextNodes = dlg.Nodes.Where(n => n.Id != nodeId).ToList();
        var nextStart = dlg.StartNodeId == nodeId ? nextNodes[0].Id : dlg.StartNodeId;
        var updated = dlg with { StartNodeId = nextStart, Nodes = nextNodes };
        if (session.Apply([EditorSession.Op("dialogue.upsert") with { Dialogue = updated }], $"Узел [{nodeId}] удалён."))
        {
            selectedNodeId = nextStart;
            RebuildDialogue();
        }
    }

    // ---------- Interactive Debug Preview ----------
    private double testTrust;
    private double testResentment;
    private double testAffection;
    private long testGold = 50;
    private string? previewCurrentNodeId;
    private readonly List<string> previewHistory = [];

    private void BuildPreview()
    {
        if (session.Project is not { } p || CurrentDialogue() is not { } cur)
        {
            previewHost.Content = Ui.Label("Нет активного диалога для предпросмотра.", true, 14);
            return;
        }

        if (string.IsNullOrEmpty(previewCurrentNodeId) || !cur.Nodes.Any(n => n.Id == previewCurrentNodeId))
            previewCurrentNodeId = cur.StartNodeId;

        var panel = new DockPanel();
        previewHost.Content = panel;

        // Settings / Context parameters on the left
        var leftSettings = new Border
        {
            Width = 320,
            Background = Ui.Panel,
            BorderBrush = Ui.Border,
            BorderThickness = new Thickness(0, 0, 1, 0),
            Padding = new Thickness(12)
        };
        DockPanel.SetDock(leftSettings, Dock.Left);
        panel.Children.Add(leftSettings);

        var ls = new StackPanel();
        leftSettings.Child = Ui.Scroll(ls);

        ls.Children.Add(Ui.Title("Параметры симуляции"));
        ls.Children.Add(Ui.Label("Настройте тестовое состояние NPC и игрока для проверки условий и шаблонов реплик:", true, 11));

        var trustSlider = Ui.SliderRow("Доверие (Trust)", -100, 100, testTrust, "{0:0}", val => { testTrust = val; RefreshPreviewFlow(p, cur); });
        var resSlider = Ui.SliderRow("Обида (Resentment)", 0, 100, testResentment, "{0:0}", val => { testResentment = val; RefreshPreviewFlow(p, cur); });
        var affSlider = Ui.SliderRow("Симпатия (Affection)", 0, 100, testAffection, "{0:0}", val => { testAffection = val; RefreshPreviewFlow(p, cur); });
        var (goldElem, goldBox) = Ui.Number("Золото игрока", testGold);
        goldBox.TextChanged += (_, _) => { testGold = (long)Ui.Read(goldBox, 0); RefreshPreviewFlow(p, cur); };

        ls.Children.Add(trustSlider.Element);
        ls.Children.Add(resSlider.Element);
        ls.Children.Add(affSlider.Element);
        ls.Children.Add(goldElem);

        ls.Children.Add(Ui.Row(
            Ui.Button("Друг (trust=40)", () => { testTrust = 40; testResentment = 0; trustSlider.Slider.Value = 40; resSlider.Slider.Value = 0; }),
            Ui.Button("Враг (resent=40)", () => { testTrust = -20; testResentment = 40; trustSlider.Slider.Value = -20; resSlider.Slider.Value = 40; }),
            Ui.Button("Нейтрал", () => { testTrust = 0; testResentment = 0; testAffection = 0; trustSlider.Slider.Value = 0; resSlider.Slider.Value = 0; affSlider.Slider.Value = 0; })
        ));

        ls.Children.Add(Ui.Button("🔄 Начать заново", () =>
        {
            previewCurrentNodeId = cur.StartNodeId;
            previewHistory.Clear();
            RefreshPreviewFlow(p, cur);
        }));

        // Right side: Interactive dialogue screen & history
        var rightArea = new DockPanel { Background = Ui.Background };
        panel.Children.Add(rightArea);

        RefreshPreviewFlow(p, cur);
    }

    private void RefreshPreviewFlow(ProjectDocument p, DialogueDefinition cur)
    {
        if (previewHost.Content is not DockPanel root || root.Children.Count < 2) return;
        var rightArea = root.Children[1] as DockPanel;
        if (rightArea is null) return;

        rightArea.Children.Clear();

        var flowStack = new StackPanel { Margin = new Thickness(24) };
        rightArea.Children.Add(Ui.Scroll(flowStack));

        flowStack.Children.Add(Ui.Title($"Предпросмотр: «{cur.Name}»"));

        var npcDef = cur.NpcCharacterId is { } cid ? p.Characters.FirstOrDefault(c => c.Id == cid) : null;
        var npcName = npcDef?.Name ?? "Собеседник";

        // Speech Box for Current Node
        var node = cur.Nodes.FirstOrDefault(n => n.Id == previewCurrentNodeId);
        if (node is null)
        {
            flowStack.Children.Add(new TextBlock { Text = "Разговор завершён.", Foreground = Ui.Good, FontSize = 14, FontWeight = FontWeights.SemiBold });
            flowStack.Children.Add(Ui.Button("Начать заново", () =>
            {
                previewCurrentNodeId = cur.StartNodeId;
                previewHistory.Clear();
                RefreshPreviewFlow(p, cur);
            }));
            return;
        }

        // Evaluate node conditions
        var (nodeConditionsPass, nodeFailReason) = EvaluateTestConditions(node.Conditions);
        var rawText = !nodeConditionsPass && !string.IsNullOrEmpty(node.FallbackText) ? node.FallbackText : node.Text;
        var renderedSpeech = FormatTemplateText(rawText, npcName);

        var speechCard = new Border
        {
            Background = Ui.Panel,
            BorderBrush = Ui.Accent,
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(14),
            Margin = new Thickness(0, 8, 0, 16)
        };
        var sc = new StackPanel(); speechCard.Child = sc;

        var headRow = new DockPanel();
        headRow.Children.Add(new TextBlock { Text = $"{npcName} [{node.Id}]", FontWeight = FontWeights.Bold, Foreground = Ui.Accent, FontSize = 13 });
        sc.Children.Add(headRow);

        if (!nodeConditionsPass && !string.IsNullOrEmpty(node.FallbackText))
        {
            sc.Children.Add(new TextBlock { Text = $"[Условия узла не выполнены ({nodeFailReason}) — показан FallbackText]", Foreground = Ui.Bad, FontSize = 10, Margin = new Thickness(0, 2, 0, 4) });
        }

        sc.Children.Add(new TextBlock
        {
            Text = renderedSpeech,
            Foreground = Ui.Text,
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0)
        });
        flowStack.Children.Add(speechCard);

        // Choices List
        flowStack.Children.Add(new TextBlock { Text = "Варианты ответов игрока:", Foreground = Ui.Muted, FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });

        var choicesContainer = new StackPanel();
        flowStack.Children.Add(choicesContainer);

        foreach (var ch in node.Choices)
        {
            var (visPass, visReason) = EvaluateTestConditions(ch.VisibilityConditions);
            var (condPass, condReason) = EvaluateTestConditions(ch.Conditions);

            var choiceText = FormatTemplateText(ch.Text, npcName);

            if (!visPass)
            {
                // Hidden by visibility condition
                var hiddenBlock = new TextBlock
                {
                    Text = $"  [Скрыт условиями видимости: {visReason}] «{choiceText}»",
                    Foreground = Ui.Muted,
                    FontStyle = FontStyles.Italic,
                    FontSize = 11,
                    Margin = new Thickness(0, 2, 0, 2)
                };
                choicesContainer.Children.Add(hiddenBlock);
                continue;
            }

            if (condPass)
            {
                // Available Choice
                var btn = new Button
                {
                    Content = $"✓ {choiceText}",
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Padding = new Thickness(10, 6, 10, 6),
                    Margin = new Thickness(0, 3, 0, 3)
                };
                btn.Click += (_, _) =>
                {
                    previewHistory.Add($"Игрок: «{choiceText}»");
                    ApplyTestEffects(ch.Effects);

                    if (ch.ActionType == "close" || string.IsNullOrEmpty(ch.NextNodeId))
                    {
                        previewHistory.Add($"[{npcName}]: (разговор завершён)");
                        previewCurrentNodeId = null;
                    }
                    else
                    {
                        previewCurrentNodeId = ch.NextNodeId;
                    }
                    RefreshPreviewFlow(p, cur);
                };
                choicesContainer.Children.Add(btn);
            }
            else
            {
                // Locked Choice
                var reason = ch.LockedReason ?? condReason ?? "Не выполнены условия";
                var lockedBox = new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(30, 248, 113, 113)),
                    BorderBrush = Ui.Bad,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(8, 5, 8, 5),
                    Margin = new Thickness(0, 3, 0, 3),
                    Opacity = ch.ShowWhenUnavailable == true ? 0.9 : 0.5
                };
                var lkStack = new StackPanel(); lockedBox.Child = lkStack;
                lkStack.Children.Add(new TextBlock { Text = $"🔒 {choiceText}", Foreground = Ui.Bad, FontWeight = FontWeights.SemiBold });
                lkStack.Children.Add(new TextBlock { Text = $"Причина: {reason}", Foreground = Ui.Text, FontSize = 10 });
                choicesContainer.Children.Add(lockedBox);
            }
        }

        // History Log
        if (previewHistory.Count > 0)
        {
            var histBox = new GroupBox { Header = "История беседы", Margin = new Thickness(0, 16, 0, 0) };
            var hs = new StackPanel(); histBox.Content = hs;
            foreach (var h in previewHistory)
                hs.Children.Add(new TextBlock { Text = h, Foreground = Ui.Muted, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1) });
            flowStack.Children.Add(histBox);
        }
    }

    private (bool Pass, string? Reason) EvaluateTestConditions(IReadOnlyList<QuestCondition> conds)
    {
        foreach (var c in conds)
        {
            switch (c.Type)
            {
                case "npcRelationshipMin" or "relationshipAtLeast":
                    var reqMin = c.Value ?? 0;
                    var metricMin = c.ExpectedValue switch { "resentment" => testResentment, "affection" => testAffection, _ => testTrust };
                    if (metricMin < reqMin) return (false, $"Нужно {c.ExpectedValue ?? "trust"} >= {reqMin} (сейчас {metricMin})");
                    break;
                case "npcRelationshipMax":
                    var reqMax = c.Value ?? 0;
                    var metricMax = c.ExpectedValue switch { "resentment" => testResentment, "affection" => testAffection, _ => testTrust };
                    if (metricMax > reqMax) return (false, $"Нужно {c.ExpectedValue ?? "trust"} <= {reqMax} (сейчас {metricMax})");
                    break;
                case "goldAtLeast":
                    var reqGold = c.Value ?? 0;
                    if (testGold < reqGold) return (false, $"Нужно {reqGold} золота (сейчас {testGold})");
                    break;
            }
        }
        return (true, null);
    }

    private void ApplyTestEffects(IReadOnlyList<QuestEffect> effects)
    {
        foreach (var e in effects)
        {
            switch (e.Type)
            {
                case "grant_gold": testGold += e.Amount ?? 10; break;
                case "take_gold": testGold = Math.Max(0, testGold - (e.Amount ?? 10)); break;
                case "change_relationship":
                    var delta = e.Amount ?? 5;
                    if (e.Value == "resentment") testResentment = Math.Clamp(testResentment + delta, 0, 100);
                    else if (e.Value == "affection") testAffection = Math.Clamp(testAffection + delta, 0, 100);
                    else testTrust = Math.Clamp(testTrust + delta, -100, 100);
                    break;
            }
        }
    }

    private string FormatTemplateText(string template, string npcName)
    {
        if (string.IsNullOrEmpty(template) || !template.Contains('{')) return template;

        var greeting = testResentment >= 30 || testTrust <= -20
            ? "Чего тебе нужно"
            : testTrust >= 30 || testAffection >= 30
                ? "Рад видеть тебя, друг"
                : "Приветствую, путник";

        return template
            .Replace("{speaker.name}", npcName)
            .Replace("{relationship.greeting}", greeting)
            .Replace("{rumor.subject}", "таинственные следы в лесу")
            .Replace("{shop.next_open_time}", "08:00")
            .Replace("{settlement.needed_job}", "стражник");
    }
}
