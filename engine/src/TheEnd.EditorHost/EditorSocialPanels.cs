using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;

namespace TheEnd.EditorHost;

/// <summary>
/// P3 Settlements, Vacancies, Spawn Sources, Spawn Ledger Debugger, Relationship Graph & Matrix,
/// and Isolated 1-Day Simulation Preview.
/// </summary>
public sealed class SocialEditorPanel : ContentControl
{
    private readonly EditorSession session;
    private readonly NativeViewport viewport;
    private string currentTab = "settlements"; // settlements, archetypes, spawners, debug, relationships, preview
    private string? selectedSettlementId;
    private string? selectedArchetypeId;
    private string? selectedSpawnerId;
    private DaySimulationReport? lastSimulationReport;
    private int simulationDaysCount = 1;

    public SocialEditorPanel(EditorSession session, NativeViewport viewport)
    {
        this.session = session;
        this.viewport = viewport;
        session.ProjectChanged += Build;
        session.SpawnSourceSelectionChanged += () =>
        {
            if (session.SelectedSpawnSourceId is { } id && id != selectedSpawnerId)
            {
                selectedSpawnerId = id;
                currentTab = "spawners";
                Build();
            }
        };
        Build();
    }

    private void Build()
    {
        var root = new StackPanel { Margin = new Thickness(6) };
        Content = Ui.Scroll(root);
        root.Children.Add(Ui.Title("Поселения, социальная жизнь и спавн (P3)"));

        if (session.Project is not { } p)
        {
            root.Children.Add(Ui.Label("Проект не открыт.", true));
            return;
        }

        // Tab switcher
        var tabsRow = new WrapPanel { Margin = new Thickness(0, 4, 0, 8) };
        Button TabBtn(string tabId, string title)
        {
            var active = currentTab == tabId;
            var b = new Button
            {
                Content = title,
                Margin = new Thickness(2),
                Padding = new Thickness(10, 4, 10, 4),
                Background = active ? Ui.Accent : Ui.Panel,
                Foreground = active ? Brushes.Black : Ui.Text,
                FontWeight = active ? FontWeights.Bold : FontWeights.Normal
            };
            b.Click += (_, _) => { currentTab = tabId; Build(); };
            return b;
        }
        tabsRow.Children.Add(TabBtn("settlements", $"🏘 Поселения ({p.Settlements.Count})"));
        tabsRow.Children.Add(TabBtn("archetypes", $"📋 Шаблоны NPC ({p.NpcArchetypes.Count})"));
        tabsRow.Children.Add(TabBtn("spawners", $"🎯 Источники спавна ({p.SpawnSources.Count})"));
        tabsRow.Children.Add(TabBtn("debug", "🐞 Отладка спавна"));
        tabsRow.Children.Add(TabBtn("relationships", "🕸 Граф отношений"));
        tabsRow.Children.Add(TabBtn("preview", "🌅 Предпросмотр «Один день»"));
        root.Children.Add(tabsRow);

        switch (currentTab)
        {
            case "settlements": BuildSettlementsTab(root, p); break;
            case "archetypes": BuildArchetypesTab(root, p); break;
            case "spawners": BuildSpawnersTab(root, p); break;
            case "debug": BuildSpawnDebugTab(root, p); break;
            case "relationships": BuildRelationshipsTab(root, p); break;
            case "preview": BuildPreviewTab(root, p); break;
        }
    }

    // =========================================================================
    // 1. SETTLEMENTS & VACANCIES TAB
    // =========================================================================
    private void BuildSettlementsTab(StackPanel root, ProjectDocument p)
    {
        var topBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        topBar.Children.Add(Ui.Button("＋ Новое поселение", () =>
        {
            var st = ContentAuthoring.NewSettlement(p);
            if (session.Apply([EditorSession.Op("settlement.upsert") with { Settlement = st }], $"Создано поселение «{st.Name}»."))
            {
                selectedSettlementId = st.Id;
                Build();
            }
        }));
        root.Children.Add(topBar);

        if (p.Settlements.Count == 0)
        {
            root.Children.Add(Ui.Label("В проекте нет поселений. Нажмите «＋ Новое поселение».", true, 12));
            return;
        }

        if (string.IsNullOrEmpty(selectedSettlementId) || p.Settlements.All(s => s.Id != selectedSettlementId))
            selectedSettlementId = p.Settlements[0].Id;

        // Settlement selector combo
        var selector = new RefCombo(p.Settlements.Select(s => (s.Id, $"{s.Name} ({s.Vacancies.Count} вакансий)")), selectedSettlementId, null);
        selector.SelectionChanged += (_, _) => { selectedSettlementId = selector.Value; Build(); };
        root.Children.Add(Ui.Row(Ui.Label("Выберите поселение:"), selector));

        var current = p.Settlements.First(s => s.Id == selectedSettlementId);

        // Edit form
        var box = new GroupBox { Header = $"Настройки поселения: {current.Name}", Margin = new Thickness(0, 6, 0, 6) };
        var f = new StackPanel { Margin = new Thickness(4) };
        box.Content = f;
        root.Children.Add(box);

        f.Children.Add(Ui.Label($"ID: {current.Id}", true, 11));
        var nameBox = new TextBox { Text = current.Name, Margin = new Thickness(0, 2, 0, 4) };
        f.Children.Add(Ui.Label("Название поселения:")); f.Children.Add(nameBox);

        var zoneCombo = new RefCombo(p.Zones.Select(z => (z.Id, z.Name)), current.ZoneId, "— Без привязки к зоне —");
        f.Children.Add(Ui.Label("Зона поселения на карте:")); f.Children.Add(zoneCombo);

        var leaderCombo = new RefCombo(p.Characters.Select(c => (c.Id, $"{c.Name} ({c.Role})")), current.LeaderCharacterId, "— Без главы —");
        f.Children.Add(Ui.Label("Глава / староста поселения:")); f.Children.Add(leaderCombo);

        var autoReplaceCheck = new CheckBox
        {
            Content = "Разрешить автоматический спавн замены при гибели жителя",
            IsChecked = current.AllowAutomaticReplacement ?? true,
            Foreground = Ui.Text,
            Margin = new Thickness(0, 4, 0, 6)
        };
        f.Children.Add(autoReplaceCheck);

        // Vacancies list
        var vacBox = new GroupBox { Header = $"Вакансии поселения ({current.Vacancies.Count})", Margin = new Thickness(0, 6, 0, 6) };
        var vb = new StackPanel { Margin = new Thickness(4) };
        vacBox.Content = vb;
        f.Children.Add(vacBox);

        var vacancies = current.Vacancies.Select(v => v with { }).ToList();
        var roles = new[]
        {
            ("citizen", "Житель"), ("blacksmith", "Кузнец"), ("baker", "Пекарь"), ("farmer", "Фермер"),
            ("guard", "Стражник"), ("healer", "Лекарь"), ("innkeeper", "Трактирщик"), ("merchant", "Торговец"),
            ("miner", "Шахтёр"), ("elder", "Староста")
        };
        var placementOptions = p.Placements.Select(pl => (pl.Id, $"{pl.Name ?? pl.Id} ({pl.X:0},{pl.Z:0})")).ToList();
        var charOptions = p.Characters.Select(c => (c.Id, c.Name)).ToList();
        var archOptions = p.NpcArchetypes.Select(a => (a.Id, a.Name)).ToList();

        void RenderVacancies()
        {
            vb.Children.Clear();
            for (var idx = 0; idx < vacancies.Count; idx++)
            {
                var v = vacancies[idx];
                var vIndex = idx;
                var card = new Border
                {
                    Background = Ui.Panel,
                    BorderBrush = Ui.Border,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(6),
                    Margin = new Thickness(0, 2, 0, 4)
                };
                var cs = new StackPanel(); card.Child = cs;

                var roleCombo = new RefCombo(roles, v.Role, null);
                var holderCombo = new RefCombo(charOptions, v.HolderCharacterId, "— свободна —");
                var workCombo = new RefCombo(placementOptions, v.WorkplacePlacementId, "— без рабочего места —");
                var wageBox = new TextBox { Text = (v.Wage ?? 10).ToString(), Width = 60, Margin = new Thickness(4, 0, 4, 0) };
                var priorityBox = new TextBox { Text = (v.Priority ?? 1).ToString(), Width = 40, Margin = new Thickness(4, 0, 4, 0) };
                var archCombo = new RefCombo(archOptions, v.ReplacementArchetypeId, "— любой житель —");
                var allowSpawnCheck = new CheckBox { Content = "Спавн сменщика", IsChecked = v.AllowSpawnReplacement ?? true, Foreground = Ui.Text, Margin = new Thickness(4, 0, 4, 0) };

                roleCombo.SelectionChanged += (_, _) => { vacancies[vIndex] = vacancies[vIndex] with { Role = roleCombo.Value ?? "citizen" }; };
                holderCombo.SelectionChanged += (_, _) => { vacancies[vIndex] = vacancies[vIndex] with { HolderCharacterId = holderCombo.Value }; };
                workCombo.SelectionChanged += (_, _) => { vacancies[vIndex] = vacancies[vIndex] with { WorkplacePlacementId = workCombo.Value }; };
                archCombo.SelectionChanged += (_, _) => { vacancies[vIndex] = vacancies[vIndex] with { ReplacementArchetypeId = archCombo.Value }; };
                allowSpawnCheck.Click += (_, _) => { vacancies[vIndex] = vacancies[vIndex] with { AllowSpawnReplacement = allowSpawnCheck.IsChecked == true }; };
                wageBox.TextChanged += (_, _) => { if (long.TryParse(wageBox.Text, out var w)) vacancies[vIndex] = vacancies[vIndex] with { Wage = w }; };
                priorityBox.TextChanged += (_, _) => { if (long.TryParse(priorityBox.Text, out var pr)) vacancies[vIndex] = vacancies[vIndex] with { Priority = pr }; };

                var row1 = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
                row1.Children.Add(Ui.Label($"Вакансия #{vIndex + 1}: "));
                row1.Children.Add(roleCombo);
                row1.Children.Add(Ui.Label(" Исполнитель: "));
                row1.Children.Add(holderCombo);
                row1.Children.Add(Ui.Button("🗑", () => { vacancies.RemoveAt(vIndex); RenderVacancies(); }, "Удалить вакансию"));
                cs.Children.Add(row1);

                var row2 = new WrapPanel();
                row2.Children.Add(Ui.Label("Рабочее место: "));
                row2.Children.Add(workCombo);
                row2.Children.Add(Ui.Label(" Оплата: "));
                row2.Children.Add(wageBox);
                row2.Children.Add(Ui.Label(" Приоритет: "));
                row2.Children.Add(priorityBox);
                row2.Children.Add(allowSpawnCheck);
                cs.Children.Add(row2);

                vb.Children.Add(card);
            }

            vb.Children.Add(Ui.Button("＋ Добавить вакансию", () =>
            {
                var newV = new SettlementVacancyDefinition
                {
                    Id = $"vac_{vacancies.Count + 1}",
                    Role = "citizen",
                    Wage = 10,
                    Priority = 1,
                    AllowSpawnReplacement = true
                };
                vacancies.Add(newV);
                RenderVacancies();
            }));
        }
        RenderVacancies();

        // Save & Delete
        var actionsRow = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        actionsRow.Children.Add(Ui.Button("💾 Сохранить поселение", () =>
        {
            var updated = current with
            {
                Name = string.IsNullOrWhiteSpace(nameBox.Text) ? current.Name : nameBox.Text.Trim(),
                ZoneId = zoneCombo.Value,
                LeaderCharacterId = leaderCombo.Value,
                AllowAutomaticReplacement = autoReplaceCheck.IsChecked == true,
                Vacancies = [.. vacancies]
            };
            session.Apply([EditorSession.Op("settlement.upsert") with { Settlement = updated }], $"Поселение «{updated.Name}» сохранено.");
        }));
        actionsRow.Children.Add(Ui.Button("🗑 Удалить поселение", () =>
        {
            if (MessageBox.Show($"Удалить поселение «{current.Name}»?", "THE END", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
            {
                if (session.Apply([EditorSession.Op("settlement.remove") with { DefinitionId = current.Id }], "Поселение удалено."))
                {
                    selectedSettlementId = null;
                    Build();
                }
            }
        }));
        f.Children.Add(actionsRow);
    }

    // =========================================================================
    // 2. NPC ARCHETYPES & SIMULATION TEMPLATES TAB
    // =========================================================================
    private void BuildArchetypesTab(StackPanel root, ProjectDocument p)
    {
        var topBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        topBar.Children.Add(Ui.Button("＋ Новый шаблон NPC", () =>
        {
            var arch = ContentAuthoring.NewArchetype(p);
            if (session.Apply([EditorSession.Op("npcArchetype.upsert") with { NpcArchetype = arch }], $"Создан шаблон «{arch.Name}»."))
            {
                selectedArchetypeId = arch.Id;
                Build();
            }
        }, "Создаёт новый чистый шаблон NPC"));

        topBar.Children.Add(Ui.Button("🏰 Замковый стражник (строгие правила)", () =>
        {
            var arch = ContentAuthoring.NewCastleGuardArchetype(p);
            if (session.Apply([EditorSession.Op("npcArchetype.upsert") with { NpcArchetype = arch }], $"Создан шаблон замка «{arch.Name}»."))
            {
                selectedArchetypeId = arch.Id;
                Build();
            }
        }, "Шаблон со строгими правилами: следует караулу в замке, не участвует в свободной симуляции"));

        topBar.Children.Add(Ui.Button("🌾 Житель деревни (полная симуляция)", () =>
        {
            var arch = ContentAuthoring.NewVillageResidentArchetype(p);
            if (session.Apply([EditorSession.Op("npcArchetype.upsert") with { NpcArchetype = arch }], $"Создан шаблон деревни «{arch.Name}»."))
            {
                selectedArchetypeId = arch.Id;
                Build();
            }
        }, "Шаблон полной симуляции: живёт жизнью деревни, общается только с жителями полной симуляции"));

        root.Children.Add(topBar);

        if (p.NpcArchetypes.Count == 0)
        {
            root.Children.Add(Ui.Label("В проекте пока нет шаблонов NPC. Создайте новый шаблон кнопками выше.", true));
            return;
        }

        selectedArchetypeId ??= p.NpcArchetypes.First().Id;
        var currentArch = p.NpcArchetypes.FirstOrDefault(a => a.Id == selectedArchetypeId) ?? p.NpcArchetypes.First();
        selectedArchetypeId = currentArch.Id;

        // Archetype selector
        var archCombo = new RefCombo(p.NpcArchetypes.Select(a =>
        {
            var icon = a.AutonomyMode == "scripted" ? "🔒" : a.AutonomyMode == "guided" ? "🟡" : a.AutonomyMode == "ambient" ? "⚪" : "🟢";
            return (a.Id, $"{icon} {a.Name} ({a.Role})");
        }), selectedArchetypeId, null);
        archCombo.SelectionChanged += (_, _) =>
        {
            if (archCombo.Value is { } id && id != selectedArchetypeId)
            {
                selectedArchetypeId = id;
                Build();
            }
        };
        root.Children.Add(Ui.Row(Ui.Label("Выберите шаблон NPC:"), archCombo));

        // Edit current archetype
        var editBox = new GroupBox { Header = $"Настройки шаблона: {currentArch.Name}", Margin = new Thickness(0, 6, 0, 6) };
        var form = new StackPanel { Margin = new Thickness(4) };
        editBox.Content = form;
        root.Children.Add(editBox);

        form.Children.Add(Ui.Label($"ID: {currentArch.Id}", true, 11));
        var nameBox = new TextBox { Text = currentArch.Name, Margin = new Thickness(0, 2, 0, 4) };
        form.Children.Add(Ui.Label("Название шаблона:")); form.Children.Add(nameBox);

        var roleChoices = new[]
        {
            ("citizen", "Житель"), ("merchant", "Торговец"), ("guard", "Стражник"), ("blacksmith", "Кузнец"), ("healer", "Лекарь"),
            ("farmer", "Фермер"), ("baker", "Пекарь"), ("herbalist", "Травник"), ("miner", "Шахтёр"), ("innkeeper", "Трактирщик"),
            ("elder", "Староста"), ("bandit", "Бандит"), ("wildlife", "Зверь"), ("neutral", "Нейтральный")
        };
        var roleCombo = new RefCombo(roleChoices, currentArch.Role, null);
        form.Children.Add(Ui.Label("Социальная / боевая роль:")); form.Children.Add(roleCombo);

        var autonomyChoices = new[]
        {
            ("autonomous", "🟢 Полная симуляция (контактирует только с жителями полной симуляции)"),
            ("scripted", "🔒 Строгие правила / Сюжетный (по сюжету автора в заданной области)"),
            ("guided", "🟡 Направляемый (следует расписанию автора)"),
            ("ambient", "⚪ Фоновый (декоративный житель)")
        };
        var autonomyCombo = new RefCombo(autonomyChoices, currentArch.AutonomyMode ?? "autonomous", null);
        form.Children.Add(Ui.Label("Режим автономности и симуляции:")); form.Children.Add(autonomyCombo);

        var mortalityChoices = new[]
        {
            ("permanent_death", "Окончательная смерть (жители)"),
            ("spawn_replacement", "Смерть + спавн нового сменщика"),
            ("timed_respawn", "Возрождение по таймеру"),
            ("script_controlled", "Управляется сценарием")
        };
        var mortalityCombo = new RefCombo(mortalityChoices, currentArch.MortalityPolicy ?? "permanent_death", null);
        form.Children.Add(Ui.Label("Политика смертности:")); form.Children.Add(mortalityCombo);

        var (respawnEl, respawnBox) = Ui.Number("Время возрождения (сек)", currentArch.RespawnSeconds ?? 60);
        form.Children.Add(respawnEl);

        // Personality sliders
        var persBox = new GroupBox { Header = "Характер и личность (Personality Profile)", Margin = new Thickness(0, 6, 0, 6) };
        var pp = new StackPanel { Margin = new Thickness(4) };
        persBox.Content = pp;
        form.Children.Add(persBox);

        var curPers = currentArch.Personality ?? new NpcPersonalityProfile
        {
            Courage = 50, Greed = 30, Honesty = 70, Sociability = 60,
            Industriousness = 65, Curiosity = 45, Loyalty = 60, Suspicion = 30
        };
        Slider MakeSlider(string title, long val)
        {
            var pnl = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var lbl = Ui.Label($"{title}: {val}", true, 11); lbl.Width = 160;
            DockPanel.SetDock(lbl, Dock.Left);
            var sl = new Slider { Minimum = -100, Maximum = 100, Value = val, TickFrequency = 5, IsSnapToTickEnabled = true, Margin = new Thickness(6, 0, 6, 0) };
            sl.ValueChanged += (_, e) => lbl.Text = $"{title}: {(long)e.NewValue}";
            pnl.Children.Add(lbl);
            pnl.Children.Add(sl);
            pp.Children.Add(pnl);
            return sl;
        }

        var courageSlider = MakeSlider("Храбрость", curPers.Courage);
        var greedSlider = MakeSlider("Алчность", curPers.Greed);
        var honestySlider = MakeSlider("Честность", curPers.Honesty);
        var sociabilitySlider = MakeSlider("Общительность", curPers.Sociability);
        var industriousSlider = MakeSlider("Трудолюбие", curPers.Industriousness);
        var curiositySlider = MakeSlider("Любопытство", curPers.Curiosity);
        var loyaltySlider = MakeSlider("Преданность", curPers.Loyalty);
        var suspicionSlider = MakeSlider("Подозрительность", curPers.Suspicion);
        var goalBox = new TextBox { Text = curPers.PersonalGoal ?? "", Margin = new Thickness(0, 2, 0, 4) };
        pp.Children.Add(Ui.Label("Личная цель:")); pp.Children.Add(goalBox);

        // Capabilities checkboxes
        var capsBox = new GroupBox { Header = "Возможности и строгие ограничения (Capabilities)", Margin = new Thickness(0, 6, 0, 6) };
        var cp = new StackPanel { Margin = new Thickness(4) };
        capsBox.Content = cp;
        form.Children.Add(capsBox);

        var curCaps = currentArch.Capabilities ?? new NpcCapabilities
        {
            CanChangeJob = true, CanRelocate = false, CanFormRelationships = true,
            CanSpreadRumors = true, CanLie = false, CanBreakSchedule = false,
            CanAbandonRole = false, IsScriptCritical = false
        };
        CheckBox MakeCheck(string text, bool initial)
        {
            var cb = new CheckBox { Content = text, IsChecked = initial, Margin = new Thickness(0, 2, 0, 2), Foreground = Ui.Text };
            cp.Children.Add(cb);
            return cb;
        }
        var canChangeJob = MakeCheck("Может менять профессию при вакансиях (CanChangeJob)", curCaps.CanChangeJob);
        var canRelocate = MakeCheck("Может переезжать в другое поселение (CanRelocate)", curCaps.CanRelocate);
        var canFormRel = MakeCheck("Может заводить дружеские/враждебные отношения (CanFormRelationships)", curCaps.CanFormRelationships);
        var canSpreadRumors = MakeCheck("Может передавать слухи и сплетни (CanSpreadRumors)", curCaps.CanSpreadRumors);
        var canLie = MakeCheck("Может искажать факты / врать (CanLie)", curCaps.CanLie);
        var canBreakSched = MakeCheck("Может нарушать расписание при голоде/усталости (CanBreakSchedule)", curCaps.CanBreakSchedule);
        var canAbandonRole = MakeCheck("Может бросить роль и стать бродягой (CanAbandonRole)", curCaps.CanAbandonRole);
        var isCritical = MakeCheck("🔒 Сюжетный персонаж — строгие правила без отклонений (IsScriptCritical)", curCaps.IsScriptCritical);

        // Schedule
        var schedBox = new GroupBox { Header = $"Расписание по умолчанию ({currentArch.DefaultSchedule.Count} интервалов)", Margin = new Thickness(0, 6, 0, 6) };
        var sp = new StackPanel { Margin = new Thickness(4) };
        schedBox.Content = sp;
        form.Children.Add(schedBox);

        var schedList = currentArch.DefaultSchedule.Select(s => s with { }).ToList();
        var schedContainer = new StackPanel();
        sp.Children.Add(schedContainer);

        void RenderScheduleItems()
        {
            schedContainer.Children.Clear();
            for (var i = 0; i < schedList.Count; i++)
            {
                var idx = i;
                var item = schedList[i];
                var row = new WrapPanel { Margin = new Thickness(0, 2, 0, 2) };
                row.Children.Add(Ui.Label($"{item.StartHour:00}:00 - {item.EndHour:00}:00 | {item.Activity}"));
                if (!string.IsNullOrEmpty(item.TargetPlacementId)) row.Children.Add(Ui.Label($" | об.: {item.TargetPlacementId}", true, 10));
                if (!string.IsNullOrEmpty(item.TargetZoneId)) row.Children.Add(Ui.Label($" | зона: {item.TargetZoneId}", true, 10));
                row.Children.Add(Ui.Button("✕", () => { schedList.RemoveAt(idx); RenderScheduleItems(); }));
                schedContainer.Children.Add(row);
            }
        }
        RenderScheduleItems();

        var addSchedRow = new WrapPanel { Margin = new Thickness(0, 4, 0, 4) };
        var startHourBox = new TextBox { Text = "08", Width = 30, Margin = new Thickness(2) };
        var endHourBox = new TextBox { Text = "18", Width = 30, Margin = new Thickness(2) };
        var actCombo = new ComboBox { MinWidth = 100, Margin = new Thickness(2) };
        foreach (var a in new[] { "work", "rest", "sleep", "socialize", "patrol", "shop" })
            actCombo.Items.Add(new ComboBoxItem { Content = a, IsSelected = a == "work" });
        addSchedRow.Children.Add(Ui.Label("С "));
        addSchedRow.Children.Add(startHourBox);
        addSchedRow.Children.Add(Ui.Label(" до "));
        addSchedRow.Children.Add(endHourBox);
        addSchedRow.Children.Add(actCombo);
        addSchedRow.Children.Add(Ui.Button("＋ Добавить интервал", () =>
        {
            if (long.TryParse(startHourBox.Text, out var sh) && long.TryParse(endHourBox.Text, out var eh))
            {
                var act = (actCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "work";
                schedList.Add(new NpcScheduleEntry { Id = "sched_" + Guid.NewGuid().ToString("N")[..6], StartHour = Math.Clamp(sh, 0, 23), EndHour = Math.Clamp(eh, 0, 24), Activity = act });
                RenderScheduleItems();
            }
        }));
        sp.Children.Add(addSchedRow);

        // Buttons row
        var actionBtns = new WrapPanel { Margin = new Thickness(0, 8, 0, 4) };
        actionBtns.Children.Add(Ui.Button("💾 Сохранить шаблон", () =>
        {
            var updated = currentArch with
            {
                Name = nameBox.Text.Trim().Length > 0 ? nameBox.Text.Trim() : currentArch.Name,
                Role = roleCombo.Value ?? currentArch.Role,
                AutonomyMode = autonomyCombo.Value ?? currentArch.AutonomyMode,
                MortalityPolicy = mortalityCombo.Value ?? currentArch.MortalityPolicy,
                RespawnSeconds = double.TryParse(respawnBox.Text, out var rs) ? rs : currentArch.RespawnSeconds,
                Personality = new NpcPersonalityProfile
                {
                    Courage = (long)courageSlider.Value, Greed = (long)greedSlider.Value, Honesty = (long)honestySlider.Value,
                    Sociability = (long)sociabilitySlider.Value, Industriousness = (long)industriousSlider.Value,
                    Curiosity = (long)curiositySlider.Value, Loyalty = (long)loyaltySlider.Value, Suspicion = (long)suspicionSlider.Value,
                    PersonalGoal = string.IsNullOrWhiteSpace(goalBox.Text) ? null : goalBox.Text.Trim()
                },
                Capabilities = new NpcCapabilities
                {
                    CanChangeJob = canChangeJob.IsChecked == true, CanRelocate = canRelocate.IsChecked == true,
                    CanFormRelationships = canFormRel.IsChecked == true, CanSpreadRumors = canSpreadRumors.IsChecked == true,
                    CanLie = canLie.IsChecked == true, CanBreakSchedule = canBreakSched.IsChecked == true,
                    CanAbandonRole = canAbandonRole.IsChecked == true, IsScriptCritical = isCritical.IsChecked == true
                },
                DefaultSchedule = [.. schedList]
            };
            if (session.Apply([EditorSession.Op("npcArchetype.upsert") with { NpcArchetype = updated }], $"Сохранён шаблон «{updated.Name}»."))
            {
                Build();
            }
        }, "Сохраняет изменения шаблона"));

        actionBtns.Children.Add(Ui.Button("🗑 Удалить шаблон", () =>
        {
            if (session.Apply([EditorSession.Op("npcArchetype.remove") with { DefinitionId = currentArch.Id }], $"Удалён шаблон «{currentArch.Name}»."))
            {
                selectedArchetypeId = null;
                Build();
            }
        }, "Удаляет выбранный шаблон из проекта (если на него нет ссылок)"));

        form.Children.Add(actionBtns);
    }

    // =========================================================================
    // 3. SPAWN SOURCES TAB
    // =========================================================================
    private void BuildSpawnersTab(StackPanel root, ProjectDocument p)
    {
        var topBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        topBar.Children.Add(Ui.Button("📍 Spawn Point на карте", () =>
        {
            viewport.SetSpawnTool("point");
            session.Say("Кликните по карте, чтобы поставить точку спавна (Spawn Point).");
        }, "Клик по карте ставит одиночную точку спавна."));
        topBar.Children.Add(Ui.Button("⭕ Spawn Zone на карте", () =>
        {
            viewport.SetSpawnTool("zone");
            session.Say("Зажмите ЛКМ и потяните на карте, чтобы задать круглую область спавна (Spawn Zone).");
        }, "Протяжка по карте задаёт центр и радиус области спавна."));
        topBar.Children.Add(Ui.Button("＋ Новый источник", () =>
        {
            var sp = ContentAuthoring.NewSpawnSource(p);
            if (session.Apply([EditorSession.Op("spawnSource.upsert") with { SpawnSource = sp }], $"Создан источник спавна «{sp.Name}»."))
            {
                selectedSpawnerId = sp.Id;
                Build();
            }
        }));
        root.Children.Add(topBar);

        if (p.SpawnSources.Count == 0)
        {
            root.Children.Add(Ui.Label("В проекте нет источников спавна. Используйте кнопки выше для размещения на карте.", true, 12));
            return;
        }

        if (string.IsNullOrEmpty(selectedSpawnerId) || p.SpawnSources.All(s => s.Id != selectedSpawnerId))
            selectedSpawnerId = p.SpawnSources[0].Id;

        // Spawner selector
        var selector = new RefCombo(p.SpawnSources.Select(s => (s.Id, $"[{s.Kind}] {s.Name} ({s.X:0},{s.Z:0} r={s.Radius:0})")), selectedSpawnerId, null);
        selector.SelectionChanged += (_, _) => { selectedSpawnerId = selector.Value; session.SelectSpawnSource(selector.Value, focus: true); Build(); };
        root.Children.Add(Ui.Row(Ui.Label("Выберите источник спавна:"), selector));

        var cur = p.SpawnSources.First(s => s.Id == selectedSpawnerId);

        var box = new GroupBox { Header = $"Свойства спавнера: {cur.Name} [{cur.Kind}]", Margin = new Thickness(0, 6, 0, 6) };
        var f = new StackPanel { Margin = new Thickness(4) };
        box.Content = f;
        root.Children.Add(box);

        f.Children.Add(Ui.Label($"ID: {cur.Id}", true, 11));
        var nameBox = new TextBox { Text = cur.Name, Margin = new Thickness(0, 2, 0, 4) };
        f.Children.Add(Ui.Label("Название источника спавна:")); f.Children.Add(nameBox);

        var kindCombo = new RefCombo([("point", "Точка (Spawn Point)"), ("zone", "Зона (Spawn Zone)"), ("lair", "Логово / Гнездо (Lair)")], cur.Kind, null);
        f.Children.Add(Ui.Label("Тип источника:")); f.Children.Add(kindCombo);

        var enabledCheck = new CheckBox { Content = "Активен (Enabled)", IsChecked = cur.Enabled ?? true, Foreground = Ui.Text, Margin = new Thickness(0, 4, 0, 6) };
        f.Children.Add(enabledCheck);

        var zoneCombo = new RefCombo(p.Zones.Select(z => (z.Id, z.Name)), cur.ZoneId, "— Без привязки к зоне —");
        f.Children.Add(Ui.Label("Привязка к зоне мира:")); f.Children.Add(zoneCombo);

        var posRow = new WrapPanel { Margin = new Thickness(0, 2, 0, 4) };
        var xBox = new TextBox { Text = cur.X.ToString("0.##"), Width = 60, Margin = new Thickness(4, 0, 8, 0) };
        var zBox = new TextBox { Text = cur.Z.ToString("0.##"), Width = 60, Margin = new Thickness(4, 0, 8, 0) };
        var radBox = new TextBox { Text = cur.Radius.ToString("0.##"), Width = 60, Margin = new Thickness(4, 0, 8, 0) };
        posRow.Children.Add(Ui.Label("X:")); posRow.Children.Add(xBox);
        posRow.Children.Add(Ui.Label("Z:")); posRow.Children.Add(zBox);
        posRow.Children.Add(Ui.Label("Радиус (м):")); posRow.Children.Add(radBox);
        posRow.Children.Add(Ui.Button("⌖ К объекту", () => viewport.FocusPoint(cur.X, cur.Z, Math.Max(2, cur.Radius * 2))));
        f.Children.Add(posRow);

        var limitsRow = new WrapPanel { Margin = new Thickness(0, 2, 0, 4) };
        var minAliveBox = new TextBox { Text = (cur.MinAlive ?? 0).ToString(), Width = 50, Margin = new Thickness(4, 0, 8, 0) };
        var maxAliveBox = new TextBox { Text = cur.MaxAlive.ToString(), Width = 50, Margin = new Thickness(4, 0, 8, 0) };
        var cooldownBox = new TextBox { Text = cur.CooldownSeconds.ToString("0.##"), Width = 50, Margin = new Thickness(4, 0, 8, 0) };
        var safeRadBox = new TextBox { Text = (cur.SafeRadiusFromPlayer ?? 4).ToString("0.##"), Width = 50, Margin = new Thickness(4, 0, 8, 0) };
        limitsRow.Children.Add(Ui.Label("Мин. живых:")); limitsRow.Children.Add(minAliveBox);
        limitsRow.Children.Add(Ui.Label("Макс. живых:")); limitsRow.Children.Add(maxAliveBox);
        limitsRow.Children.Add(Ui.Label("Кулдаун (с):")); limitsRow.Children.Add(cooldownBox);
        limitsRow.Children.Add(Ui.Label("Безопасный радиус от героя (м):")); limitsRow.Children.Add(safeRadBox);
        f.Children.Add(limitsRow);

        var policyCombo = new RefCombo(
            [("timed_respawn", "По таймеру (timed_respawn)"), ("never", "Никогда не возрождать (never)"),
             ("wave", "Волнами (wave)"), ("conditional_respawn", "По условию (conditional_respawn)"), ("lair", "Логово монстров (lair)")],
            cur.RespawnPolicy ?? "timed_respawn", null);
        f.Children.Add(Ui.Label("Политика возрождения:")); f.Children.Add(policyCombo);

        var hoursRow = new WrapPanel { Margin = new Thickness(0, 2, 0, 4) };
        var startHBox = new TextBox { Text = cur.StartHour?.ToString() ?? "", Width = 50, Margin = new Thickness(4, 0, 8, 0) };
        var endHBox = new TextBox { Text = cur.EndHour?.ToString() ?? "", Width = 50, Margin = new Thickness(4, 0, 8, 0) };
        hoursRow.Children.Add(Ui.Label("Час начала (0..23, пусто = круглосуточно):")); hoursRow.Children.Add(startHBox);
        hoursRow.Children.Add(Ui.Label("Час конца:")); hoursRow.Children.Add(endHBox);
        f.Children.Add(hoursRow);

        // Entries list (mobs in spawner)
        var entriesBox = new GroupBox { Header = $"Список существ для спавна ({cur.Entries.Count})", Margin = new Thickness(0, 6, 0, 6) };
        var eb = new StackPanel { Margin = new Thickness(4) };
        entriesBox.Content = eb;
        f.Children.Add(entriesBox);

        var entries = cur.Entries.Select(e => e with { }).ToList();
        var hostileChars = p.Characters.Select(c => (c.Id, $"{c.Name} ({c.Role})")).ToList();

        void RenderEntries()
        {
            eb.Children.Clear();
            for (var idx = 0; idx < entries.Count; idx++)
            {
                var entry = entries[idx];
                var eIndex = idx;
                var card = new WrapPanel { Margin = new Thickness(0, 2, 0, 2) };
                var charCombo = new RefCombo(hostileChars, entry.CharacterId, "— персонаж —");
                var weightBox = new TextBox { Text = entry.Weight.ToString("0.##"), Width = 50, Margin = new Thickness(4, 0, 6, 0) };

                charCombo.SelectionChanged += (_, _) => { entries[eIndex] = entries[eIndex] with { CharacterId = charCombo.Value }; };
                weightBox.TextChanged += (_, _) => { if (double.TryParse(weightBox.Text, out var w)) entries[eIndex] = entries[eIndex] with { Weight = w }; };

                card.Children.Add(Ui.Label($"Существо #{eIndex + 1}: "));
                card.Children.Add(charCombo);
                card.Children.Add(Ui.Label(" Вес вероятности: "));
                card.Children.Add(weightBox);
                card.Children.Add(Ui.Button("🗑", () => { entries.RemoveAt(eIndex); RenderEntries(); }, "Убрать существо"));
                eb.Children.Add(card);
            }

            eb.Children.Add(Ui.Button("＋ Добавить существо", () =>
            {
                var defChar = p.Characters.FirstOrDefault(c => c.Role == "hostile") ?? p.Characters.FirstOrDefault();
                entries.Add(new SpawnSourceEntry { Id = $"entry_{entries.Count + 1}", CharacterId = defChar?.Id, Weight = 1.0 });
                RenderEntries();
            }));
        }
        RenderEntries();

        // Save & Delete
        var actionsRow = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        actionsRow.Children.Add(Ui.Button("💾 Сохранить источник", () =>
        {
            double.TryParse(xBox.Text, out var xVal);
            double.TryParse(zBox.Text, out var zVal);
            double.TryParse(radBox.Text, out var radVal);
            long.TryParse(minAliveBox.Text, out var minAlive);
            long.TryParse(maxAliveBox.Text, out var maxAlive);
            double.TryParse(cooldownBox.Text, out var cooldown);
            double.TryParse(safeRadBox.Text, out var safeRad);
            long? startH = long.TryParse(startHBox.Text, out var sh) ? sh : null;
            long? endH = long.TryParse(endHBox.Text, out var eh) ? eh : null;

            var updated = cur with
            {
                Name = string.IsNullOrWhiteSpace(nameBox.Text) ? cur.Name : nameBox.Text.Trim(),
                Kind = kindCombo.Value ?? "zone",
                Enabled = enabledCheck.IsChecked == true,
                ZoneId = zoneCombo.Value,
                X = xVal,
                Z = zVal,
                Radius = Math.Max(0.5, radVal),
                MinAlive = minAlive,
                MaxAlive = Math.Max(1, maxAlive),
                CooldownSeconds = Math.Max(0.1, cooldown),
                SafeRadiusFromPlayer = safeRad,
                RespawnPolicy = policyCombo.Value,
                StartHour = startH,
                EndHour = endH,
                Entries = [.. entries]
            };
            session.Apply([EditorSession.Op("spawnSource.upsert") with { SpawnSource = updated }], $"Источник спавна «{updated.Name}» сохранён.");
        }));
        actionsRow.Children.Add(Ui.Button("🗑 Удалить источник", () =>
        {
            if (MessageBox.Show($"Удалить спавнер «{cur.Name}»?", "THE END", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
            {
                if (session.Apply([EditorSession.Op("spawnSource.remove") with { DefinitionId = cur.Id }], "Источник спавна удалён."))
                {
                    selectedSpawnerId = null;
                    Build();
                }
            }
        }));
        f.Children.Add(actionsRow);
    }

    // =========================================================================
    // 3. SPAWN LEDGER DEBUG TAB
    // =========================================================================
    private void BuildSpawnDebugTab(StackPanel root, ProjectDocument p)
    {
        root.Children.Add(Ui.Label("Панель отладки спавна (Spawn Ledger Debug): отображает статус каждого источника спавна и причины, почему новый моб не появляется.", true, 11));

        var refreshBtn = Ui.Button("🔄 Обновить состояние спавнеров", () => Build());
        root.Children.Add(refreshBtn);

        if (p.SpawnSources.Count == 0)
        {
            root.Children.Add(Ui.Label("В проекте нет источников спавна.", true, 12));
            return;
        }

        // Run isolated quick query on GameWorld to fetch live ledger reasons
        var world = new GameWorld(p, seed: 42);
        var state = world.State();
        var ledgers = state.SpawnLedgers.ToDictionary(l => l.SourceId, StringComparer.Ordinal);

        foreach (var sp in p.SpawnSources)
        {
            ledgers.TryGetValue(sp.Id, out var ledger);
            var isEnabled = ledger?.Enabled ?? (sp.Enabled ?? true);
            var reason = ledger?.LastStatusReason ?? (isEnabled ? "ready" : "disabled");
            var activeCount = ledger?.ActiveActorIds.Count ?? 0;

            var card = new Border
            {
                Background = Ui.Panel,
                BorderBrush = isEnabled ? Ui.Border : Brushes.DarkRed,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(8),
                Margin = new Thickness(0, 4, 0, 4)
            };
            var cs = new StackPanel(); card.Child = cs;

            var headerRow = new WrapPanel();
            headerRow.Children.Add(Ui.Label($"[{sp.Kind.ToUpper()}] {sp.Name} (ID: {sp.Id})", false, 12));
            headerRow.Children.Add(new Border
            {
                Background = isEnabled ? Brushes.DarkGreen : Brushes.DarkRed,
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(6, 1, 6, 1),
                Margin = new Thickness(8, 0, 0, 0),
                Child = new TextBlock { Text = isEnabled ? "Активен" : "Отключен", Foreground = Brushes.White, FontSize = 10 }
            });
            cs.Children.Add(headerRow);

            var infoRow = new WrapPanel { Margin = new Thickness(0, 4, 0, 4) };
            infoRow.Children.Add(Ui.Label($"Позиция: ({sp.X:0.#}, {sp.Z:0.#}) · Радиус: {sp.Radius:0.#} м · Живых: {activeCount} / {sp.MaxAlive} · Всего заспавнено: {ledger?.TotalSpawned ?? 0} · Смертей: {ledger?.TotalDeaths ?? 0}"));
            cs.Children.Add(infoRow);

            // Detailed Reason Banner
            var (badgeText, badgeBg, explanation) = TranslateStatusReason(reason, sp, activeCount);
            var reasonBorder = new Border
            {
                Background = badgeBg,
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(8, 4, 8, 4),
                Margin = new Thickness(0, 2, 0, 2)
            };
            var rs = new StackPanel(); reasonBorder.Child = rs;
            rs.Children.Add(new TextBlock { Text = $"Статус: {badgeText}", FontWeight = FontWeights.Bold, Foreground = Brushes.White, FontSize = 11 });
            rs.Children.Add(new TextBlock { Text = explanation, Foreground = Brushes.WhiteSmoke, FontSize = 10, TextWrapping = TextWrapping.Wrap });
            cs.Children.Add(reasonBorder);

            card.MouseLeftButtonUp += (_, _) =>
            {
                viewport.FocusPoint(sp.X, sp.Z, Math.Max(2, sp.Radius * 2));
                selectedSpawnerId = sp.Id;
            };

            root.Children.Add(card);
        }
    }

    private static (string Title, Brush Bg, string Description) TranslateStatusReason(string reason, SpawnSourceDefinition sp, int activeCount) => reason switch
    {
        "ready" => ("Готов к спавну", new SolidColorBrush(Color.FromRgb(34, 139, 34)), "Условия проверены, лимиты не превышены: новый противник появится при следующем тике спавна."),
        "spawned" => ("Моб успешно заспавнен", new SolidColorBrush(Color.FromRgb(46, 139, 87)), "Существо материализовано на карте согласно весам вероятности."),
        "disabled" => ("Отключен автором (Enabled = false)", new SolidColorBrush(Color.FromRgb(178, 34, 34)), "Спавнер выключен в свойствах или скриптовым событием."),
        "max_alive_reached" => ($"Достигнут лимит живых ({activeCount} / {sp.MaxAlive})", new SolidColorBrush(Color.FromRgb(204, 102, 0)), $"Спавн заблокирован: в области уже находится максимальное число живых существ ({sp.MaxAlive})."),
        "cooldown_active" => ("Перезарядка спавна (Cooldown)", new SolidColorBrush(Color.FromRgb(180, 140, 20)), $"Идёт таймер перезарядки (период: {sp.CooldownSeconds:0} с). Следующий моб появится после завершения отсчёта."),
        "safe_radius_player_too_close" => ("Герой слишком близко", new SolidColorBrush(Color.FromRgb(180, 140, 20)), $"Игрок находится ближе безопасного расстояния ({sp.SafeRadiusFromPlayer ?? 4:0} м). Мобы не спавнятся на глазах у игрока."),
        "out_of_schedule" => ("Вне временного окна активности", new SolidColorBrush(Color.FromRgb(70, 130, 180)), $"Спавнер активен только в часы {sp.StartHour ?? 0}:00..{sp.EndHour ?? 24}:00."),
        "condition_blocked" => ("Условия квеста/мира не выполнены", new SolidColorBrush(Color.FromRgb(160, 82, 45)), "Одно или несколько условий из списка Conditions ложны."),
        "respawn_disabled" => ("Возрождение отключено политикой 'never'", new SolidColorBrush(Color.FromRgb(128, 0, 128)), "Существо погибло, а политика respawnPolicy = 'never' запрещает повторное появление."),
        "max_respawns_reached" => ("Исчерпан лимит возрождений", new SolidColorBrush(Color.FromRgb(128, 0, 128)), $"Превышен лимит допустимых смертей и возрождений ({sp.MaxRespawns})."),
        "max_total_spawns_reached" => ("Исчерпан общий бюджет спавна", new SolidColorBrush(Color.FromRgb(128, 0, 128)), $"Превышен лимит общего количества созданных существ ({sp.MaxTotalSpawns})."),
        "no_valid_entries" => ("Список существ пуст", new SolidColorBrush(Color.FromRgb(178, 34, 34)), "В свойствах спавнера нет ни одного назначенного персонажа."),
        _ => ($"Код статуса: {reason}", new SolidColorBrush(Color.FromRgb(100, 100, 100)), "Статус внутренней системы спавна.")
    };

    // =========================================================================
    // 4. RELATIONSHIP GRAPH & MATRIX TAB
    // =========================================================================
    private void BuildRelationshipsTab(StackPanel root, ProjectDocument p)
    {
        root.Children.Add(Ui.Label("Визуальный граф и матрица социальных отношений между NPC (P3-011).", true, 11));

        if (p.Characters.Count < 2)
        {
            root.Children.Add(Ui.Label("Для графа отношений требуется как минимум 2 персонажа в проекте.", true, 12));
            return;
        }

        // Run isolated quick world simulation to evaluate mutual relations
        var world = new GameWorld(p, seed: 42);
        var state = world.State();
        var allRelations = state.Relationships;

        var charOptions = p.Characters.Select(c => (c.Id, $"{c.Name} ({c.Role})")).ToList();
        var fromCombo = new RefCombo(charOptions, p.Characters[0].Id, null);
        var toCombo = new RefCombo(charOptions, p.Characters[1].Id, null);

        var inspectorBox = new GroupBox { Header = "Инспектор направленных отношений (A ➔ B)", Margin = new Thickness(0, 6, 0, 6) };
        var ins = new StackPanel { Margin = new Thickness(4) }; inspectorBox.Content = ins;

        var pickRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        pickRow.Children.Add(Ui.Label("От кого (A): ")); pickRow.Children.Add(fromCombo);
        pickRow.Children.Add(Ui.Label("  Кому (B): ")); pickRow.Children.Add(toCombo);
        ins.Children.Add(pickRow);

        var metricsPanel = new StackPanel(); ins.Children.Add(metricsPanel);

        void UpdateMetrics()
        {
            metricsPanel.Children.Clear();
            var fromId = fromCombo.Value ?? p.Characters[0].Id;
            var toId = toCombo.Value ?? p.Characters[1].Id;
            var rel = world.GetRelationship(fromId, toId);

            var mRow = new WrapPanel { Margin = new Thickness(0, 4, 0, 6) };
            mRow.Children.Add(Ui.Label($"Тип связи: [ {rel.Kind.ToUpper()} ]  ·  "));
            mRow.Children.Add(Ui.Label($"Доверие: {rel.Trust ?? 0}  ·  "));
            mRow.Children.Add(Ui.Label($"Симпатия: {rel.Affection ?? 0}  ·  "));
            mRow.Children.Add(Ui.Label($"Уважение: {rel.Respect ?? 0}  ·  "));
            mRow.Children.Add(Ui.Label($"Обида: {rel.Resentment ?? 0}  ·  "));
            mRow.Children.Add(Ui.Label($"Страх: {rel.Fear ?? 0}  ·  "));
            mRow.Children.Add(Ui.Label($"Знакомство: {rel.Familiarity ?? 0}"));
            metricsPanel.Children.Add(mRow);

            var actRow = new WrapPanel();
            actRow.Children.Add(Ui.Button("💬 Поговорить", () => { world.SocialInteract(fromId, toId, "chat"); UpdateMetrics(); }, "Разговор повышает знакомство и доверие."));
            actRow.Children.Add(Ui.Button("🤝 Подружиться", () => { world.SocialInteract(fromId, toId, "befriend"); UpdateMetrics(); }, "Укрепляет дружеские связи."));
            actRow.Children.Add(Ui.Button("❤️ Пофлиртовать", () => { world.SocialInteract(fromId, toId, "romance"); UpdateMetrics(); }, "Повышает взаимную симпатию."));
            actRow.Children.Add(Ui.Button("⚡ Поссориться", () => { world.SocialInteract(fromId, toId, "quarrel"); UpdateMetrics(); }, "Провоцирует обиду и соперничество."));
            metricsPanel.Children.Add(actRow);
        }

        fromCombo.SelectionChanged += (_, _) => UpdateMetrics();
        toCombo.SelectionChanged += (_, _) => UpdateMetrics();
        UpdateMetrics();
        root.Children.Add(inspectorBox);

        // Visual Graph rendering via reusable NodeGraph
        var graphBox = new GroupBox { Header = "Визуальный граф связей жителей", Height = 420, Margin = new Thickness(0, 6, 0, 6) };
        var nodeGraph = new NodeGraphControl();
        graphBox.Content = nodeGraph;
        root.Children.Add(graphBox);

        var graphNodes = new List<GraphNodeItem>();
        var angleStep = 2 * Math.PI / Math.Max(1, p.Characters.Count);

        for (var i = 0; i < p.Characters.Count; i++)
        {
            var c = p.Characters[i];
            var angle = i * angleStep;
            var x = 350 + Math.Cos(angle) * 220;
            var y = 180 + Math.Sin(angle) * 140;

            var gNode = new GraphNodeItem
            {
                Id = c.Id,
                Title = c.Name,
                Subtitle = $"{c.Role} · {c.SocialRole ?? "житель"}",
                Snippet = c.Personality?.PersonalGoal,
                X = x,
                Y = y
            };

            foreach (var r in allRelations.Where(rel => rel.FromNpcId == c.Id))
            {
                var targetName = p.Characters.FirstOrDefault(ch => ch.Id == r.ToNpcId)?.Name ?? r.ToNpcId;
                gNode.Outputs.Add(new GraphPortItem
                {
                    Id = $"{r.FromNpcId}_{r.ToNpcId}",
                    Label = $"➔ {targetName} [{r.Kind}]",
                    TargetNodeId = r.ToNpcId,
                    ActionSummary = $"дов: {r.Trust ?? 0}, симп: {r.Affection ?? 0}"
                });
            }

            graphNodes.Add(gNode);
        }

        nodeGraph.SetNodes(graphNodes);
        nodeGraph.NodeSelected += id =>
        {
            fromCombo.Select(id);
            UpdateMetrics();
        };
    }

    // =========================================================================
    // 5. ISOLATED 1-DAY SIMULATION PREVIEW TAB
    // =========================================================================
    private void BuildPreviewTab(StackPanel root, ProjectDocument p)
    {
        root.Children.Add(Ui.Label("Изолированный предпросмотр симуляции мира (P3-015, сценарии A–D). Копия GameWorld исполняется в оперативной памяти без изменения файлов проекта автора.", true, 11));

        var bar = new WrapPanel { Margin = new Thickness(0, 6, 0, 8) };
        bar.Children.Add(Ui.Button("🌅 Симулировать 1 игровой день (24 ч)", () =>
        {
            simulationDaysCount = 1;
            lastSimulationReport = ContentAuthoring.SimulateOneDay(p, days: 1);
            Build();
        }));
        bar.Children.Add(Ui.Button("⏩ +3 дня", () =>
        {
            simulationDaysCount += 3;
            lastSimulationReport = ContentAuthoring.SimulateOneDay(p, days: simulationDaysCount);
            Build();
        }));
        bar.Children.Add(Ui.Button("🔄 Сбросить симуляцию", () =>
        {
            lastSimulationReport = null;
            simulationDaysCount = 1;
            Build();
        }));
        root.Children.Add(bar);

        if (lastSimulationReport is null)
        {
            root.Children.Add(Ui.Label("Нажмите «Симулировать 1 игровой день», чтобы увидеть демографический отчёт, перемещения жителей, выполнение расписаний, изменения потребностей и распространение слухов.", true, 12));
            return;
        }

        var rep = lastSimulationReport;
        var banner = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
            BorderBrush = Ui.Accent,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(10),
            Margin = new Thickness(0, 0, 0, 8)
        };
        var bs = new StackPanel(); banner.Child = bs;
        bs.Children.Add(new TextBlock { Text = $"Результаты симуляции: День {rep.StartDay} ➔ День {rep.EndDay} (пройдено {rep.TotalTicks} тиков)", FontWeight = FontWeights.Bold, Foreground = Ui.Accent, FontSize = 13 });
        bs.Children.Add(new TextBlock { Text = $"Зафиксировано событий: {rep.Events.Count} · Поселений: {rep.Settlements.Count} · NPC: {rep.Npcs.Count} · Связей: {rep.Relationships.Count}", Foreground = Ui.Text, FontSize = 11 });
        root.Children.Add(banner);

        // Settlements summary
        var stBox = new GroupBox { Header = $"Поселения и вакансии · {rep.Settlements.Count}", Margin = new Thickness(0, 4, 0, 6) };
        var sb = new StackPanel(); stBox.Content = sb;
        foreach (var s in rep.Settlements)
        {
            sb.Children.Add(Ui.Label($"• {s.Name}: заполнено вакансий {s.FilledVacancies} / {s.TotalVacancies} (открыто: {s.OpenVacancies}) · Процветание: {s.Prosperity:0.#} · Еда: {s.FoodSupply:0.#} · Защита: {s.DefenseLevel:0.#} · Мораль: {s.Morale:0.#}{(s.NeededRole != null ? $" [Нужен: {s.NeededRole}]" : "")}"));
        }
        root.Children.Add(stBox);

        // NPCs summary
        var npcBox = new GroupBox { Header = $"Жители и потребности · {rep.Npcs.Count}", Margin = new Thickness(0, 4, 0, 6) };
        var nb = new StackPanel(); npcBox.Content = nb;
        foreach (var n in rep.Npcs)
        {
            nb.Children.Add(Ui.Label($"• {n.Name} [{n.CurrentRole}]: цель «{n.CurrentGoal}», занятие: {n.Activity} · Сытость: {100 - n.Hunger:0}% · Бодрость: {100 - n.Fatigue:0}% · Общение: {n.Social:0}% · Удовл. работой: {n.JobSatisfaction:0}% · Благополучие: {n.Wellbeing:0}%"));
        }
        root.Children.Add(npcBox);

        // Spawners summary
        var spBox = new GroupBox { Header = $"Активность спавна · {rep.Spawners.Count}", Margin = new Thickness(0, 4, 0, 6) };
        var spb = new StackPanel(); spBox.Content = spb;
        foreach (var sp in rep.Spawners)
        {
            spb.Children.Add(Ui.Label($"• [{sp.Kind}] {sp.Name}: живых {sp.ActiveCount}/{sp.MaxAlive}, появилось: {sp.TotalSpawned}, смертей: {sp.TotalDeaths} · Статус: {sp.LastStatusReason}"));
        }
        root.Children.Add(spBox);

        // Event log
        var logBox = new GroupBox { Header = $"Хроника ключевых событий ({Math.Min(30, rep.Events.Count)})", Margin = new Thickness(0, 4, 0, 6) };
        var lb = new StackPanel(); logBox.Content = lb;
        foreach (var ev in rep.Events.TakeLast(30))
        {
            lb.Children.Add(Ui.Label(ev, true, 10));
        }
        root.Children.Add(logBox);
    }
}
