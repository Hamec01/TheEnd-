using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

namespace TheEnd.EditorHost;

/// <summary>
/// List with search and filter, plus a form. As in the old admin, a form holds a draft until saved. Unlike a plain rebuild, unsaved typing
/// survives edits elsewhere, and choosing another entry saves the draft, so nothing is lost and one Undo brings it back.
/// </summary>
public abstract class DefinitionPanel<T> : ContentControl where T : class
{
    protected readonly EditorSession Session;
    private readonly TextBox search = new();
    private readonly RefCombo filter;
    private readonly ListBox list = new() { MaxHeight = 170, Margin = new Thickness(0, 4, 0, 4) };
    private readonly TextBlock count = Ui.Label("", true, 11);
    private readonly TextBlock dirtyMark = new() { Text = "● Есть несохранённые изменения", Foreground = Ui.Accent, FontSize = 11, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 2, 0, 2) };
    private readonly StackPanel problems = new();
    private readonly ContentControl form = new();
    private string? selected;
    private string? shownJson;
    private bool dirty, filling;
    protected abstract string Id(T value);
    protected abstract string NameOf(T value);
    protected abstract string Group(T value);
    protected abstract IReadOnlyList<T> Values(ProjectDocument project);
    protected abstract IEnumerable<EditOperation> SaveOperations(T value);
    protected abstract string Section { get; }
    /// <summary>Builds the form for a value and returns how to read the edited value back.</summary>
    protected abstract (UIElement Form, Func<T> Read) BuildForm(ProjectDocument project, T value);
    protected abstract void Actions(WrapPanel row);
    private Func<T>? read;

    protected DefinitionPanel(EditorSession session, string title, IEnumerable<(string Id, string Name)> groups)
    {
        Session = session;
        filter = new RefCombo(groups, null, "Все") { Margin = new Thickness(0, 2, 0, 2) };
        AutomationProperties.SetName(filter, "Фильтр"); AutomationProperties.SetName(search, "Поиск"); AutomationProperties.SetName(list, title + ": список");
        search.ToolTip = "Поиск по названию или ID";
        var stack = new StackPanel();
        stack.Children.Add(Ui.Title(title));
        stack.Children.Add(Ui.Label("Поиск")); stack.Children.Add(search); stack.Children.Add(filter);
        var row = new WrapPanel { Margin = new Thickness(0, 2, 0, 2) };
        stack.Children.Add(row);
        stack.Children.Add(count); stack.Children.Add(list); stack.Children.Add(dirtyMark); stack.Children.Add(problems); stack.Children.Add(form);
        Content = Ui.Scroll(stack);
        Actions(row);
        search.TextChanged += (_, _) => Fill();
        filter.SelectionChanged += (_, _) => Fill();
        list.SelectionChanged += (_, _) =>
        {
            if (filling || list.SelectedItem is not ListBoxItem { Tag: string id } || id == selected) return;
            // What cannot be saved is not thrown away: the entry stays open until it is put right.
            if (dirty && !SaveDraft()) { Dispatcher.BeginInvoke(Fill); return; }
            Select(id);
        };
        session.ProjectChanged += Refresh;
        Refresh();
    }
    /// <summary>Selects an entry, for example one just created.</summary>
    protected void Select(string? id)
    {
        selected = id; shownJson = null; dirty = false; dirtyMark.Visibility = Visibility.Collapsed;
        Refresh();
    }
    protected string? SelectedId => selected;
    protected T? Current => Session.Project is { } p ? Values(p).FirstOrDefault(v => Id(v) == selected) : null;
    /// <summary>Panels with fields outside plain inputs (lists of chips) report changes here.</summary>
    protected void MarkDirty() { dirty = true; dirtyMark.Visibility = Visibility.Visible; }
    protected bool SaveDraft()
    {
        if (read is null) return false;
        if (!dirty) return true; // No change, no Undo step.
        T value;
        try { value = read(); } catch (InvalidDataException e) { Session.Say(e.Message); return false; }
        var name = NameOf(value);
        dirty = false; dirtyMark.Visibility = Visibility.Collapsed;
        if (!Session.Apply([.. SaveOperations(value)], $"Сохранено: {name}.")) { MarkDirty(); return false; }
        return true;
    }
    private void Fill()
    {
        if (Session.Project is not { } project) { list.Items.Clear(); return; }
        filling = true;
        list.Items.Clear();
        var all = Values(project);
        foreach (var value in all.Where(v => ContentAuthoring.Matches(search.Text, Id(v), NameOf(v)) && (filter.Value is null || Group(v) == filter.Value)).OrderBy(NameOf))
            list.Items.Add(new ListBoxItem { Content = NameOf(value), Tag = Id(value), Foreground = Ui.Text, ToolTip = Id(value), IsSelected = Id(value) == selected });
        count.Text = list.Items.Count == all.Count ? $"Всего: {all.Count}" : $"Найдено: {list.Items.Count} из {all.Count}";
        filling = false;
    }
    private void Refresh()
    {
        Fill();
        var project = Session.Project;
        var value = project is null ? null : Values(project).FirstOrDefault(v => Id(v) == selected);
        if (value is null) { selected = null; shownJson = null; dirty = false; read = null; form.Content = null; problems.Children.Clear(); dirtyMark.Visibility = Visibility.Collapsed; return; }
        problems.Children.Clear();
        foreach (var problem in ContentAuthoring.Problems(project!, Section, selected!))
            problems.Children.Add(new TextBlock { Text = "⚠ " + problem.Message, Foreground = Ui.Bad, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1) });
        // The draft stays while this entry is unchanged in the project, whatever else was edited.
        var json = ContractJson.Write(value);
        if (json == shownJson) return;
        shownJson = json; dirty = false; dirtyMark.Visibility = Visibility.Collapsed;
        var (element, reader) = BuildForm(project!, value);
        read = reader;
        element.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => MarkDirty()));
        element.AddHandler(Selector.SelectionChangedEvent, new SelectionChangedEventHandler((_, _) => MarkDirty()));
        element.AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler((_, _) => MarkDirty()));
        element.AddHandler(ToggleButton.UncheckedEvent, new RoutedEventHandler((_, _) => MarkDirty()));
        form.Content = element;
    }

    // ---------- Form pieces ----------
    protected static TextBox Field(StackPanel parent, string label, string? value, bool area = false)
    {
        var box = new TextBox { Text = value ?? "" };
        if (area) { box.TextWrapping = TextWrapping.Wrap; box.AcceptsReturn = true; box.MinHeight = 44; }
        AutomationProperties.SetName(box, label);
        parent.Children.Add(Ui.Label(label)); parent.Children.Add(box);
        return box;
    }
    protected static TextBox Number(StackPanel parent, string label, double value)
    {
        var (element, box) = Ui.Number(label, value);
        AutomationProperties.SetName(box, label);
        parent.Children.Add(element);
        return box;
    }
    protected static RefCombo Choice(StackPanel parent, string label, IEnumerable<(string Id, string Name)> options, string? value, string? empty = "— нет —")
    {
        var combo = new RefCombo(options, value, empty);
        AutomationProperties.SetName(combo, label);
        parent.Children.Add(Ui.Label(label)); parent.Children.Add(combo);
        return combo;
    }
    protected static double Clamped(TextBox box, double fallback, double min, double max) => Math.Clamp(Ui.Read(box, fallback), min, max);
    protected static string? Optional(TextBox box) => box.Text.Trim().Length > 0 ? box.Text.Trim() : null;
    /// <summary>Attack fields shared by characters and weapons, limited to what the contract accepts.</summary>
    protected static Func<AttackProfile> AttackFields(StackPanel parent, string header, AttackProfile value)
    {
        var group = new GroupBox { Header = header }; var s = new StackPanel(); group.Content = s; parent.Children.Add(group);
        var damage = Number(s, "Урон", value.Damage); var range = Number(s, "Дальность, м", value.Range); var arc = Number(s, "Сектор, °", value.ArcDegrees);
        var windup = Number(s, "Замах, мс", value.WindupMs); var active = Number(s, "Удар, мс", value.ActiveMs); var recovery = Number(s, "Восстановление, мс", value.RecoveryMs);
        var push = Number(s, "Отбрасывание, кг·м/с (человека в 80 кг сила 200 сдвигает на полметра)", value.Push ?? TheEnd.Runtime.Library.MatterLaw.BlowOf(value.Damage));
        return () => new() { Damage = Clamped(damage, value.Damage, 0, 100000), Range = Clamped(range, value.Range, .1, 100), ArcDegrees = Clamped(arc, value.ArcDegrees, 1, 360),
            WindupMs = Clamped(windup, value.WindupMs, 0, 10000), ActiveMs = Clamped(active, value.ActiveMs, 1, 5000), RecoveryMs = Clamped(recovery, value.RecoveryMs, 0, 10000),
            Push = Clamped(push, value.Push ?? TheEnd.Runtime.Library.MatterLaw.BlowOf(value.Damage), 0, 100000) is var j && j == TheEnd.Runtime.Library.MatterLaw.BlowOf(value.Damage) ? null : j };
    }
    /// <summary>Several references: chips with a remove button and a combo to add one.</summary>
    protected Func<List<string>> ManyField(StackPanel parent, string label, IReadOnlyList<(string Id, string Name)> options, IEnumerable<string> values, int limit = int.MaxValue)
    {
        var chosen = values.ToList();
        var chips = new WrapPanel();
        parent.Children.Add(Ui.Label(label)); parent.Children.Add(chips);
        void Show()
        {
            chips.Children.Clear();
            foreach (var id in chosen.ToList())
                chips.Children.Add(Ui.Button((options.FirstOrDefault(o => o.Id == id).Name ?? id) + " ×", () => { chosen.Remove(id); MarkDirty(); Show(); }, "Убрать"));
            if (chosen.Count >= limit) return;
            var add = new RefCombo(options.Where(o => !chosen.Contains(o.Id) || label == "Добыча"), null, "＋ добавить…");
            AutomationProperties.SetName(add, label);
            add.SelectionChanged += (_, e) => { e.Handled = true; if (add.Value is { } picked) { chosen.Add(picked); MarkDirty(); add.Dispatcher.BeginInvoke(Show); } };
            chips.Children.Add(add);
        }
        Show();
        return () => [.. chosen];
    }
    /// <summary>Small picture from an atlas. Big sheets are decoded smaller, so previews never hold a huge image in memory.</summary>
    private static readonly Dictionary<string, (BitmapSource Image, double Scale)> previewCache = [];
    protected static Image Preview(string file, int[] rect, double height = 72)
    {
        var image = new Image { Height = height, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 2) };
        try
        {
            if (!previewCache.TryGetValue(file, out var cached))
            {
                var source = new BitmapImage();
                source.BeginInit(); source.CacheOption = BitmapCacheOption.OnLoad; source.UriSource = new Uri(file);
                var full = BitmapDecoder.Create(new Uri(file), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0].PixelWidth;
                var scale = full > 2048 ? .25 : 1;
                if (scale < 1) source.DecodePixelWidth = (int)(full * scale);
                source.EndInit(); source.Freeze();
                cached = (source, scale); previewCache[file] = cached;
            }
            var (bitmap, factor) = cached;
            var crop = new Int32Rect((int)(rect[0] * factor), (int)(rect[1] * factor), Math.Min((int)(rect[2] * factor), bitmap.PixelWidth - (int)(rect[0] * factor)), Math.Min((int)(rect[3] * factor), bitmap.PixelHeight - (int)(rect[1] * factor)));
            image.Source = new CroppedBitmap(bitmap, crop);
        }
        catch (Exception e) when (e is IOException or NotSupportedException or ArgumentException or InvalidOperationException or UriFormatException) { }
        return image;
    }
}

/// <summary>Characters and NPCs: one definition can stand on the map many times, and copies with the same look share one art set.</summary>
public sealed class CharactersPanel(EditorSession session) : DefinitionPanel<CharacterDefinition>(session, "Персонажи", Roles)
{
    private static readonly (string Id, string Name)[] Roles = [("player", "Игрок"), ("neutral", "Нейтральный"), ("ally", "Союзник"), ("hostile", "Враг")];
    protected override string Section => "characters";
    protected override string Id(CharacterDefinition value) => value.Id;
    protected override string NameOf(CharacterDefinition value) => value.Name;
    protected override string Group(CharacterDefinition value) => value.Role;
    protected override IReadOnlyList<CharacterDefinition> Values(ProjectDocument project) => project.Characters;
    protected override IEnumerable<EditOperation> SaveOperations(CharacterDefinition value) => [EditorSession.Op("character.upsert") with { Character = value }];
    protected override void Actions(WrapPanel row)
    {
        row.Children.Add(Ui.Button("＋ Новый персонаж", () => Create("neutral")));
        row.Children.Add(Ui.Button("＋ Воины юга", Session.AddSouthern, "Воин Арталона, страж Южных Ветров и оружейник юга вместе с их вещами"));
        row.Children.Add(Ui.Button("＋ Новый враг", () => Create("hostile")));
        row.Children.Add(Ui.Button("＋ Новый волк", () => CreateBeast("beast:wolf_grey"), "Живёт стаей: в ареале (панель «Ареалы») или у места, где поставлен. Чужих на своей земле то пропустит, то прогонит, то нападёт. Окрас меняется в «Вид»."));
        var animals = new ContextMenu(); foreach (var (look, name) in Beasts.All) { var item = new MenuItem { Header = name }; item.Click += (_, _) => CreateBeast(look); animals.Items.Add(item); }
        var another = Ui.Button("＋ Животное ▾", () => animals.IsOpen = true, "Дикие: заяц, олень, вепрь, лиса, медведь, волк. Домашние: собака, кошка, курица, петух, корова, свинья, овца; они пока только стоят на месте. Характеристики и нрав уже заданы, их можно изменить."); animals.PlacementTarget = another; row.Children.Add(another);
        row.Children.Add(Ui.Button("Дублировать", () =>
        {
            if (Session.Project is not { } p || Current is not { } c) return;
            SaveIfNeeded();
            var copy = ContentAuthoring.Copy(p, Current ?? c);
            if (Session.Apply([.. SaveOperations(copy)], $"Создана копия: {copy.Name}.")) Select(copy.Id);
        }, "Новое определение с теми же значениями. Просто ещё один такой же NPC — это «Поставить на карту» ещё раз."));
        row.Children.Add(Ui.Button("Удалить", () =>
        {
            if (SelectedId is { } id && Session.Apply([EditorSession.Op("character.remove") with { DefinitionId = id }], "Персонаж удалён.")) Select(null);
        }, "Не удалит персонажа, которого используют квест, арена или карта: скажет, кто именно."));
    }
    private void SaveIfNeeded() => SaveDraft();
    private void CreateBeast(string look)
    {
        if (Session.Project is not { } p) return;
        var (operations, value) = NewBeast(p, look); if (Session.Apply(operations, $"Создан: {value.Name}.")) Select(value.Id);
    }
    /// <summary>A new animal, and with it what can be taken from it when the project does not know these things yet.</summary>
    public static (List<EditOperation> Operations, CharacterDefinition Beast) NewBeast(ProjectDocument p, string look)
    {
        var loot = ContentAuthoring.LootOf(look);
        var things = ItemCatalogue.Materials.Where(m => loot.Contains(m.Id) && p.Items.All(i => i.Id != m.Id)).ToList();
        var value = ContentAuthoring.NewBeast(p with { Items = [.. p.Items, .. things] }, look);
        return ([.. things.Select(t => EditorSession.Op("item.upsert") with { Item = t }), EditorSession.Op("character.upsert") with { Character = value }], value);
    }
    private void Create(string role)
    {
        if (Session.Project is not { } p) return;
        // A new character looks like someone right away; the look is changed in the form.
        var value = ContentAuthoring.NewCharacter(p, role, Session.Library.CharacterMotionSets().Select(x => x.MotionSet).FirstOrDefault() ?? ComposerPackLibrary.BareMotionSet);
        if (Session.Apply([.. SaveOperations(value)], $"Создан: {value.Name}.")) Select(value.Id);
    }
    protected override (UIElement Form, Func<CharacterDefinition> Read) BuildForm(ProjectDocument project, CharacterDefinition c)
    {
        var f = new StackPanel();
        // The main actions stay at the top: the form is long.
        var isHeroNow = project.Gameplay?.PlayerCharacterId == c.Id;
        f.Children.Add(Ui.Row(
            Ui.Button("💾 Сохранить персонажа", () => SaveDraft()),
            Ui.Button(isHeroNow ? "Поставить точку появления" : "Поставить на карту", () =>
            {
                SaveDraft();
                Session.StartPlacing(Session.Project?.Characters.First(x => x.Id == c.Id) ?? c, isHeroNow);
            }, isHeroNow ? "Клик по карте ставит точку появления героя. Старая точка заменяется." : "Клик по карте ставит персонажа, ещё клик — ещё одного. ПКМ — закончить.")));
        f.Children.Add(Ui.Label($"ID: {c.Id}", true, 11));
        var name = Field(f, "Имя", c.Name);
        var role = Choice(f, "Роль", Roles, c.Role, null);
        var isHero = project.Gameplay?.PlayerCharacterId == c.Id;
        var placed = ContentAuthoring.PlacedCount(project, c.Id);
        f.Children.Add(Ui.Label(isHero ? "Это герой игры." : $"На карте: {placed}. Все они берут значения отсюда и делят одну внешность.", true, 11));
        if (!isHero) f.Children.Add(Ui.Button("Сделать героем игры…", () =>
        {
            SaveDraft();
            if (Session.Project is not { } current) return;
            var value = current.Characters.First(x => x.Id == c.Id);
            var changes = ContentAuthoring.HeroConsequences(current, value);
            if (changes.Count > 0 && MessageBox.Show($"Сделать «{value.Name}» героем вместо нынешнего?\n\n• " + string.Join("\n• ", changes), "THE END", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            var gameplay = current.Gameplay ?? new GameplaySettings { PlayerCharacterId = c.Id, StartingGold = 0 };
            Session.Apply([EditorSession.Op("character.upsert") with { Character = value with { Role = "player" } }, EditorSession.Op("gameplay.set") with { Gameplay = gameplay with { PlayerCharacterId = c.Id } }], $"{value.Name} теперь герой игры.");
        }, "Управляет этим персонажем игрок. Ctrl+Z отменит."));

        var looks = new GroupBox { Header = "Внешность" }; var l = new StackPanel(); looks.Content = l; f.Children.Add(looks);
        var sets = new List<(string Id, string Name)> { (ComposerPackLibrary.BareMotionSet, "Чиби без внешности") };
        sets.AddRange(Session.Library.CharacterMotionSets().Select(s => (s.MotionSet, s.Name)));
        sets.AddRange(Beasts.All);
        if (c.MotionSet is { } own && sets.All(s => s.Id != own)) sets.Add((own, own + " (нет в библиотеке)"));
        var look = Choice(l, "Вид", sets, c.MotionSet, "Метка без анимации");
        var picture = new ContentControl(); l.Children.Add(picture);
        void ShowLook()
        {
            var beast = Beasts.BeastOf(look.Value); var painted = System.IO.Path.Combine(AppContext.BaseDirectory, "asset-packs", beast is null ? Beasts.Pack : Beasts.PackOf(beast), beast + "_idle-right.png");
            picture.Content = beast is not null ? System.IO.File.Exists(painted) ? Preview(painted, [0, 0, 512, 384]) : null : ChibiRig.LookOf(look.Value) is { } id && Session.Library.Rig is { } rig && rig.Looks.TryGetValue(id, out var known) && known.Heads.TryGetValue("/neutral", out var cell)
                ? Preview(Session.Library.RigFilePath(known.Sheet), cell) : null;
        }
        ShowLook(); look.SelectionChanged += (_, _) => ShowLook();
        var girthWord = Ui.Label("", true, 12); var girth = new Slider { Minimum = -100, Maximum = 100, Value = Math.Round((c.Girth ?? 0) * 100), TickFrequency = 5, IsSnapToTickEnabled = true, Margin = new Thickness(6, 0, 6, 0) };
        void ShowGirth() => girthWord.Text = $"Полнота: {(girth.Value == 0 ? "как нарисовано" : girth.Value < 0 ? $"худоба {-girth.Value:0}" : $"полнота {girth.Value:0}")} — тело вместе с одеждой, только у чиби";
        ShowGirth(); girth.ValueChanged += (_, _) => { ShowGirth(); MarkDirty(); }; l.Children.Add(girthWord); l.Children.Add(girth);
        var tallWord = Ui.Label("", true, 12); var tall = new Slider { Minimum = ChibiRig.Shortest * 100, Maximum = ChibiRig.Tallest * 100, Value = Math.Round((c.Stature ?? 1) * 100), TickFrequency = 1, IsSnapToTickEnabled = true, Margin = new Thickness(6, 0, 6, 0) };
        void ShowTall() => tallWord.Text = $"Рост: {tall.Value:0}% от обычного";
        ShowTall(); tall.ValueChanged += (_, _) => { ShowTall(); MarkDirty(); }; l.Children.Add(tallWord); l.Children.Add(tall);
        var builds = new WrapPanel { Margin = new Thickness(6, 2, 6, 4) }; l.Children.Add(builds);
        foreach (var (title, wide, high) in new[] { ("Обычный", 0, 100), ("Худой", -80, 100), ("Полный", 70, 100), ("Гном", 60, 80), ("Высший эльф", -40, 107) })
        { var button = new Button { Content = title, Margin = new Thickness(0, 0, 4, 4), Padding = new Thickness(6, 1, 6, 1) }; button.Click += (_, _) => { girth.Value = wide; tall.Value = high; }; builds.Children.Add(button); }
        var tint = Field(l, "Оттенок (#rrggbb)", c.Tint);

        var stats = new GroupBox { Header = "Характеристики" }; var s = new StackPanel(); stats.Content = s; f.Children.Add(stats);
        var hp = Number(s, "Здоровье", c.MaxHp); var armor = Number(s, "Броня", c.Armor); var speed = Number(s, "Скорость, м/с", c.MoveSpeed); var aggro = Number(s, "Нападает с, м", c.AggroRadius);
        var mass = Number(s, "Вес, кг", c.Mass ?? TheEnd.Runtime.Library.MatterLaw.ManMass);
        s.Children.Add(Ui.Label("«Нападает с» — с какого расстояния враг замечает героя и бросается всегда. 0 — сам не нападает, но на удар ответит. Животным оставьте 0: они решают сами.", true, 11));
        var gold = Number(s, "Золото за победу", c.RewardGold); var xp = Number(s, "Опыт за всё здоровье врага (0 — по 1 за каждые 10 урона)", c.RewardXp); var level = Number(s, "Уровень", c.Level ?? 0);
        s.Children.Add(Ui.Label(c.Role == "player" ? $"Это сила героя без очков. На 1 уровне к здоровью добавляется {HeroRules.HpPerConstitution * HeroRules.StartStat:0} от Телосложения."
            : $"Опыт идёт сразу за каждый удар, по доле снятого здоровья. Уровень 0 — не задан, враг считается 1 уровня. Чем герой старше врага, тем опыта меньше: на {HeroRules.WeakGap:0} уровней — в {HeroRules.WeakTimes:0} раз. Ориентир для опыта: 10 × уровень.", true, 11));
        // The same stats the hero has. Unset means ordinary: five.
        var ownStats = new List<(string Stat, TextBox Box)>(); TextBox? aggression = null, appetite = null;
        if (c.Role != "player")
        {
            s.Children.Add(Ui.Label("Сила прибавляет урон, Телосложение — здоровье и долгую погоню, Ловкость — скорость, Восприятие — как далеко видит. 5 — обычный, 0 — не задано.", true, 11));
            foreach (var stat in HeroRules.Stats) ownStats.Add((stat, Number(s, HeroRules.Name(stat), HeroRules.Get(c.Stats, stat))));
            if (Beasts.BeastOf(c.MotionSet) is not null)
            {
                aggression = Number(s, "Агрессия, 0–100", Beasts.AggressionOf(c)); appetite = Number(s, "Голод: как быстро растёт, %", c.Nature?.Appetite ?? 100);
                s.Children.Add(Ui.Label("Агрессия — как часто нападает на чужих на своей земле. Голод, детёныши и ночь её поднимают, одиночество опускает.", true, 11));
            }
        }
        var attack = AttackFields(f, "Обычная атака", c.Attack);

        var gear = new GroupBox { Header = "Снаряжение и умения" }; var g = new StackPanel(); gear.Content = g; f.Children.Add(gear);
        var weapon = Choice(g, "Оружие", project.Items.Where(i => i.Kind == "weapon").Select(i => (i.Id, i.Name)), c.WeaponItemId, "Без оружия (обычная атака)");
        var worn = c.Role == "player" ? null : ManyField(g, "Надето (щит, броня, шлем, перчатки)", project.Items.Where(i => EquipmentSlots.Of(i) is not (null or EquipmentSlots.MainHand)).Select(i => (i.Id, i.Name)).ToList(), c.WornItemIds, 8);
        var skills = ManyField(g, c.Role == "player" ? "Умения и навыки (что на какой кнопке, решает игрок)" : "Умения", project.Skills.Select(x => (x.Id, x.Name)).ToList(), c.SkillIds, 64);
        var loot = ManyField(g, "Добыча (лежит на теле)", project.Items.Select(i => (i.Id, i.Name)).ToList(), c.LootItemIds);
        var dialogue = Field(f, "Реплика без квеста", c.Dialogue, true);

        var socialBox = new GroupBox { Header = "Жизнь NPC, расписание, диалоги и смертность (P3)" };
        var sb = new StackPanel(); socialBox.Content = sb; f.Children.Add(socialBox);
        var socialRole = Choice(sb, "Социальная роль / профессия",
            [("citizen", "Житель"), ("merchant", "Торговец"), ("blacksmith", "Кузнец"), ("carpenter", "Плотник (чинит сломанное)"), ("healer", "Лекарь"), ("guard", "Стражник"),
             ("farmer", "Фермер"), ("baker", "Пекарь"), ("herbalist", "Травник"), ("miner", "Шахтёр"), ("innkeeper", "Трактирщик"),
             ("elder", "Староста"), ("bandit", "Бандит"), ("wildlife", "Зверь")],
            c.SocialRole, "— по боевой роли —");
        var autonomy = Choice(sb, "Режим автономности и симуляции",
            [
                ("autonomous", "🟢 Полная симуляция (контакт с жителями полной симуляции)"),
                ("scripted", "🔒 Строгие правила / Сюжетный (по сюжету в области)"),
                ("guided", "🟡 Направляемый (следует расписанию автора)"),
                ("ambient", "⚪ Фоновый (декоративный житель)")
            ],
            c.AutonomyMode, "— по умолчанию —");
        var mortality = Choice(sb, "Политика смертности и возрождения",
            [("permanent_death", "Окончательная смерть (жители)"), ("spawn_replacement", "Смерть + спавн нового сменщика"),
             ("timed_respawn", "Возрождение по таймеру (враги)"), ("conditional_respawn", "Условное возрождение"), ("script_controlled", "Управляется сценарием")],
            c.MortalityPolicy, "— по роли (житель: навсегда, враг: 90 с) —");
        var settlement = Choice(sb, "Поселение", project.Settlements.Select(st => (st.Id, st.Name)), c.SettlementId);
        var placeOptions = project.Placements.Select(pl => (pl.Id, $"{pl.Name ?? pl.Id} ({pl.X:0},{pl.Z:0})")).ToList();
        var workplace = Choice(sb, "Место работы (объект на карте)", placeOptions, c.WorkplacePlacementId);
        var homePlace = Choice(sb, "Дом / ночлег (объект на карте)", placeOptions, c.HomePlacementId);
        var dlgRefs = ManyField(sb, "Деревья диалогов", project.Dialogues.Select(d => (d.Id, d.Name)).ToList(), c.DialogueIds);

        // --- P3 Archetypes, Templates & Overrides ---
        var archGroup = new GroupBox { Header = "Шаблоны и архетипы жителей (P3)", Margin = new Thickness(0, 6, 0, 6) };
        var ap = new StackPanel { Margin = new Thickness(4) }; archGroup.Content = ap;
        sb.Children.Add(archGroup);

        var archOptions = project.NpcArchetypes.Select(a => (a.Id, a.Name)).ToList();
        var archetypeChoice = Choice(ap, "Шаблон персонажа", archOptions, c.ArchetypeId, "— Без шаблона —");

        // --- P3 Personality Profile ---
        Slider MakeSlider(StackPanel parent, string title, long val)
        {
            var pnl = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var lbl = Ui.Label($"{title}: {val}", true, 11); lbl.Width = 160;
            DockPanel.SetDock(lbl, Dock.Left);
            var sl = new Slider { Minimum = 0, Maximum = 100, Value = val, TickFrequency = 1, IsSnapToTickEnabled = true, Margin = new Thickness(6, 0, 6, 0) };
            sl.ValueChanged += (_, _) => { lbl.Text = $"{title}: {(long)sl.Value}"; MarkDirty(); };
            pnl.Children.Add(lbl); pnl.Children.Add(sl);
            parent.Children.Add(pnl);
            return sl;
        }

        var pGroup = new GroupBox { Header = "Характер и личные цели (P3)", Margin = new Thickness(0, 6, 0, 6) };
        var pPanel = new StackPanel { Margin = new Thickness(4) }; pGroup.Content = pPanel;
        sb.Children.Add(pGroup);

        var courageSlider = MakeSlider(pPanel, "Смелость (Courage)", c.Personality?.Courage ?? 50);
        var greedSlider = MakeSlider(pPanel, "Жадность (Greed)", c.Personality?.Greed ?? 30);
        var honestySlider = MakeSlider(pPanel, "Честность (Honesty)", c.Personality?.Honesty ?? 70);
        var sociabilitySlider = MakeSlider(pPanel, "Общительность (Sociability)", c.Personality?.Sociability ?? 60);
        var industriousSlider = MakeSlider(pPanel, "Трудолюбие (Industriousness)", c.Personality?.Industriousness ?? 60);
        var curiositySlider = MakeSlider(pPanel, "Любопытство (Curiosity)", c.Personality?.Curiosity ?? 50);
        var loyaltySlider = MakeSlider(pPanel, "Верность (Loyalty)", c.Personality?.Loyalty ?? 60);
        var suspicionSlider = MakeSlider(pPanel, "Подозрительность (Suspicion)", c.Personality?.Suspicion ?? 30);
        var goalBox = Field(pPanel, "Личная цель персонажа (Personal Goal)", c.Personality?.PersonalGoal);

        // --- P3 Capabilities ---
        var capGroup = new GroupBox { Header = "Возможности симуляции (P3)", Margin = new Thickness(0, 6, 0, 6) };
        var capPanel = new StackPanel { Margin = new Thickness(4) }; capGroup.Content = capPanel;
        sb.Children.Add(capGroup);

        CheckBox MakeCap(string title, bool initial)
        {
            var cb = new CheckBox { Content = title, IsChecked = initial, Foreground = Ui.Text, Margin = new Thickness(0, 2, 0, 2) };
            cb.Click += (_, _) => MarkDirty();
            capPanel.Children.Add(cb);
            return cb;
        }

        var cap = c.Capabilities;
        var canChangeJob = MakeCap("Может менять профессию (CanChangeJob)", cap?.CanChangeJob ?? true);
        var canRelocate = MakeCap("Может переезжать в другое поселение (CanRelocate)", cap?.CanRelocate ?? true);
        var canFormRel = MakeCap("Заводит отношения: дружба, любовь, ссоры (CanFormRelationships)", cap?.CanFormRelationships ?? true);
        var canSpreadRumors = MakeCap("Распространяет слухи среди жителей (CanSpreadRumors)", cap?.CanSpreadRumors ?? true);
        var canLie = MakeCap("Способен сознательно искажать сведения / лгать (CanLie)", cap?.CanLie ?? false);
        var canBreakSched = MakeCap("Может нарушать расписание при сильных потребностях (CanBreakSchedule)", cap?.CanBreakSchedule ?? false);
        var canAbandonRole = MakeCap("Может бросать должность / работу (CanAbandonRole)", cap?.CanAbandonRole ?? false);
        var isCritical = MakeCap("Сюжетно важный (IsScriptCritical — защита сюжета P2)", cap?.IsScriptCritical ?? false);

        // --- P3 Schedule Editor ---
        var scheduleEntries = c.Schedule.Select(s => s with { }).ToList();
        var schedBox = new GroupBox { Header = $"Суточное расписание ({scheduleEntries.Count})", Margin = new Thickness(0, 6, 0, 6) };
        var scb = new StackPanel { Margin = new Thickness(4) }; schedBox.Content = scb;
        sb.Children.Add(schedBox);

        var zoneOptions = project.Zones.Select(z => (z.Id, z.Name)).ToList();
        var actOptions = new[]
        {
            ("work", "Работа (work)"), ("sleep", "Сон (sleep)"), ("shop", "Торговля (shop)"),
            ("rest", "Отдых (rest)"), ("patrol", "Патруль (patrol)"), ("wander", "Прогулка (wander)"),
            ("socialize", "Общение (socialize)"), ("eat", "Приём пищи (eat)")
        };

        void RenderSchedule()
        {
            scb.Children.Clear();
            for (var i = 0; i < scheduleEntries.Count; i++)
            {
                var sIdx = i;
                var entry = scheduleEntries[i];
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

                var r1 = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
                var startBox = new TextBox { Text = entry.StartHour.ToString(), Width = 35, Margin = new Thickness(2, 0, 4, 0) };
                var endBox = new TextBox { Text = entry.EndHour.ToString(), Width = 35, Margin = new Thickness(2, 0, 6, 0) };
                var actCombo = new RefCombo(actOptions, entry.Activity, null);
                var shopCheck = new CheckBox { Content = "Лавка открыта", IsChecked = entry.ShopOpen ?? false, Foreground = Ui.Text, Margin = new Thickness(6, 0, 6, 0) };

                startBox.TextChanged += (_, _) => { if (long.TryParse(startBox.Text, out var sh)) scheduleEntries[sIdx] = scheduleEntries[sIdx] with { StartHour = sh }; MarkDirty(); };
                endBox.TextChanged += (_, _) => { if (long.TryParse(endBox.Text, out var eh)) scheduleEntries[sIdx] = scheduleEntries[sIdx] with { EndHour = eh }; MarkDirty(); };
                actCombo.SelectionChanged += (_, _) => { scheduleEntries[sIdx] = scheduleEntries[sIdx] with { Activity = actCombo.Value ?? "work" }; MarkDirty(); };
                shopCheck.Click += (_, _) => { scheduleEntries[sIdx] = scheduleEntries[sIdx] with { ShopOpen = shopCheck.IsChecked == true }; MarkDirty(); };

                r1.Children.Add(Ui.Label($"Часы {i + 1}: "));
                r1.Children.Add(startBox);
                r1.Children.Add(Ui.Label("➔"));
                r1.Children.Add(endBox);
                r1.Children.Add(actCombo);
                r1.Children.Add(shopCheck);
                r1.Children.Add(Ui.Button("🗑", () => { scheduleEntries.RemoveAt(sIdx); MarkDirty(); RenderSchedule(); }, "Удалить пункт"));
                cs.Children.Add(r1);

                var r2 = new WrapPanel();
                var placeCombo = new RefCombo(placeOptions, entry.TargetPlacementId, "— объект на карте —");
                var zCombo = new RefCombo(zoneOptions, entry.TargetZoneId, "— зона на карте —");
                placeCombo.SelectionChanged += (_, _) => { scheduleEntries[sIdx] = scheduleEntries[sIdx] with { TargetPlacementId = placeCombo.Value }; MarkDirty(); };
                zCombo.SelectionChanged += (_, _) => { scheduleEntries[sIdx] = scheduleEntries[sIdx] with { TargetZoneId = zCombo.Value }; MarkDirty(); };

                r2.Children.Add(Ui.Label("Место: ")); r2.Children.Add(placeCombo);
                r2.Children.Add(Ui.Label(" Зона: ")); r2.Children.Add(zCombo);
                cs.Children.Add(r2);

                scb.Children.Add(card);
            }

            var btnRow = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            btnRow.Children.Add(Ui.Button("＋ Добавить пункт", () =>
            {
                scheduleEntries.Add(new NpcScheduleEntry
                {
                    Id = $"s_{scheduleEntries.Count + 1}",
                    StartHour = 8,
                    EndHour = 18,
                    Activity = "work"
                });
                MarkDirty();
                RenderSchedule();
            }));
            btnRow.Children.Add(Ui.Button("Шаблон: Житель", () =>
            {
                scheduleEntries.Clear();
                scheduleEntries.Add(new NpcScheduleEntry { Id = "s_work", StartHour = 8, EndHour = 18, Activity = "work", TargetPlacementId = workplace.Value });
                scheduleEntries.Add(new NpcScheduleEntry { Id = "s_rest", StartHour = 18, EndHour = 22, Activity = "rest" });
                scheduleEntries.Add(new NpcScheduleEntry { Id = "s_sleep", StartHour = 22, EndHour = 8, Activity = "sleep", TargetPlacementId = homePlace.Value });
                MarkDirty();
                RenderSchedule();
            }));
            btnRow.Children.Add(Ui.Button("Шаблон: Торговец", () =>
            {
                scheduleEntries.Clear();
                scheduleEntries.Add(new NpcScheduleEntry { Id = "s_shop", StartHour = 8, EndHour = 20, Activity = "shop", TargetPlacementId = workplace.Value, ShopOpen = true });
                scheduleEntries.Add(new NpcScheduleEntry { Id = "s_sleep", StartHour = 20, EndHour = 8, Activity = "sleep", TargetPlacementId = homePlace.Value, ShopOpen = false });
                MarkDirty();
                RenderSchedule();
            }));
            scb.Children.Add(btnRow);
        }
        RenderSchedule();

        var archBtns = new WrapPanel { Margin = new Thickness(0, 4, 0, 2) };
        archBtns.Children.Add(Ui.Button("📋 Применить шаблон", () =>
        {
            if (archetypeChoice.Value is { } pickedArchId && project.NpcArchetypes.FirstOrDefault(a => a.Id == pickedArchId) is { } pickedArch)
            {
                if (!string.IsNullOrEmpty(pickedArch.AutonomyMode)) autonomy.Select(pickedArch.AutonomyMode);
                if (!string.IsNullOrEmpty(pickedArch.Role)) socialRole.Select(pickedArch.Role);
                if (!string.IsNullOrEmpty(pickedArch.MortalityPolicy)) mortality.Select(pickedArch.MortalityPolicy);
                if (pickedArch.Personality is { } p)
                {
                    courageSlider.Value = p.Courage; greedSlider.Value = p.Greed; honestySlider.Value = p.Honesty;
                    sociabilitySlider.Value = p.Sociability; industriousSlider.Value = p.Industriousness;
                    curiositySlider.Value = p.Curiosity; loyaltySlider.Value = p.Loyalty; suspicionSlider.Value = p.Suspicion;
                    if (p.PersonalGoal is not null) goalBox.Text = p.PersonalGoal;
                }
                if (pickedArch.Capabilities is { } cp)
                {
                    canChangeJob.IsChecked = cp.CanChangeJob; canRelocate.IsChecked = cp.CanRelocate;
                    canFormRel.IsChecked = cp.CanFormRelationships; canSpreadRumors.IsChecked = cp.CanSpreadRumors;
                    canLie.IsChecked = cp.CanLie; canBreakSched.IsChecked = cp.CanBreakSchedule;
                    canAbandonRole.IsChecked = cp.CanAbandonRole; isCritical.IsChecked = cp.IsScriptCritical;
                }
                if (pickedArch.DefaultSchedule.Count > 0)
                {
                    scheduleEntries.Clear();
                    scheduleEntries.AddRange(pickedArch.DefaultSchedule.Select(s => s with { }));
                    RenderSchedule();
                }
                MarkDirty();
                Session.Say($"Параметры шаблона «{pickedArch.Name}» применены к персонажу.");
            }
        }, "Копирует характер, возможности и расписание из выбранного шаблона."));

        archBtns.Children.Add(Ui.Button("💾 Сохранить как шаблон", () =>
        {
            var newArch = ContentAuthoring.NewArchetype(project, c with
            {
                AutonomyMode = autonomy.Value ?? c.AutonomyMode,
                SocialRole = socialRole.Value ?? c.SocialRole,
                MortalityPolicy = mortality.Value ?? c.MortalityPolicy,
                Personality = new NpcPersonalityProfile
                {
                    Courage = (long)courageSlider.Value, Greed = (long)greedSlider.Value, Honesty = (long)honestySlider.Value,
                    Sociability = (long)sociabilitySlider.Value, Industriousness = (long)industriousSlider.Value,
                    Curiosity = (long)curiositySlider.Value, Loyalty = (long)loyaltySlider.Value, Suspicion = (long)suspicionSlider.Value,
                    PersonalGoal = Optional(goalBox)
                },
                Capabilities = new NpcCapabilities
                {
                    CanChangeJob = canChangeJob.IsChecked == true, CanRelocate = canRelocate.IsChecked == true,
                    CanFormRelationships = canFormRel.IsChecked == true, CanSpreadRumors = canSpreadRumors.IsChecked == true,
                    CanLie = canLie.IsChecked == true, CanBreakSchedule = canBreakSched.IsChecked == true,
                    CanAbandonRole = canAbandonRole.IsChecked == true, IsScriptCritical = isCritical.IsChecked == true
                },
                Schedule = [.. scheduleEntries]
            });
            Session.Apply([EditorSession.Op("npcArchetype.upsert") with { NpcArchetype = newArch }], $"Создан шаблон жителя «{newArch.Name}».");
        }, "Создаёт новый NpcArchetypeDefinition с текущими настройками."));
        ap.Children.Add(archBtns);

        var prefJobsBox = Field(sb, "Предпочтительные профессии (через запятую)", string.Join(", ", c.PreferredJobs));
        var disJobsBox = Field(sb, "Нежелательные профессии (через запятую)", string.Join(", ", c.DislikedJobs));
        var respawnSecBox = Number(sb, "Время возрождения моба, сек", c.RespawnSeconds ?? 90);

        CharacterDefinition Read() => c with
        {
            Name = name.Text.Trim().Length > 0 ? name.Text.Trim()[..Math.Min(120, name.Text.Trim().Length)] : c.Name, Role = role.Value ?? c.Role,
            MotionSet = look.Value, Girth = girth.Value == 0 && c.Girth is null ? null : Math.Round(girth.Value) / 100, Stature = tall.Value == 100 && c.Stature is null ? null : Math.Round(tall.Value) / 100, Tint = Optional(tint) is { } t && System.Text.RegularExpressions.Regex.IsMatch(t, "^#[0-9a-fA-F]{6}$") ? t : null,
            MaxHp = Clamped(hp, c.MaxHp, 1, 1000000), Armor = Clamped(armor, c.Armor, 0, 10000), MoveSpeed = Clamped(speed, c.MoveSpeed, .1, 50), AggroRadius = Clamped(aggro, c.AggroRadius, 0, 1000), Mass = Clamped(mass, c.Mass ?? TheEnd.Runtime.Library.MatterLaw.ManMass, .1, 1000000) is var kg && kg == TheEnd.Runtime.Library.MatterLaw.ManMass ? null : kg,
            RewardGold = (long)Clamped(gold, c.RewardGold, 0, 1000000000), RewardXp = (long)Clamped(xp, c.RewardXp, 0, 1000000000), Level = (long)Clamped(level, c.Level ?? 0, 0, HeroRules.MaxLevel) is > 0 and var lvl ? lvl : null, Attack = attack(), WeaponItemId = weapon.Value, WornItemIds = worn?.Invoke() ?? c.WornItemIds,
            Stats = ownStats.Count == 0 ? c.Stats : ownStats.Aggregate(c.Stats ?? HeroRules.None, (sum, own) => HeroRules.With(sum, own.Stat, (long)Clamped(own.Box, HeroRules.Get(c.Stats, own.Stat), 0, 1000))) is var made && HeroRules.Total(made) > 0 ? made : null,
            Nature = aggression is null || appetite is null ? c.Nature : new() { Aggression = (long)Clamped(aggression, Beasts.AggressionOf(c), 0, 100), Appetite = (long)Clamped(appetite, c.Nature?.Appetite ?? 100, 0, 1000) },
            SkillIds = skills(), LootItemIds = loot(), Dialogue = Optional(dialogue),
            SocialRole = socialRole.Value, AutonomyMode = autonomy.Value, MortalityPolicy = mortality.Value,
            SettlementId = settlement.Value, WorkplacePlacementId = workplace.Value, HomePlacementId = homePlace.Value,
            DialogueIds = dlgRefs(),
            ArchetypeId = archetypeChoice.Value,
            Personality = new NpcPersonalityProfile
            {
                Courage = (long)courageSlider.Value, Greed = (long)greedSlider.Value, Honesty = (long)honestySlider.Value,
                Sociability = (long)sociabilitySlider.Value, Industriousness = (long)industriousSlider.Value,
                Curiosity = (long)curiositySlider.Value, Loyalty = (long)loyaltySlider.Value, Suspicion = (long)suspicionSlider.Value,
                PersonalGoal = Optional(goalBox)
            },
            Capabilities = new NpcCapabilities
            {
                CanChangeJob = canChangeJob.IsChecked == true, CanRelocate = canRelocate.IsChecked == true,
                CanFormRelationships = canFormRel.IsChecked == true, CanSpreadRumors = canSpreadRumors.IsChecked == true,
                CanLie = canLie.IsChecked == true, CanBreakSchedule = canBreakSched.IsChecked == true,
                CanAbandonRole = canAbandonRole.IsChecked == true, IsScriptCritical = isCritical.IsChecked == true
            },
            Schedule = [.. scheduleEntries],
            PreferredJobs = [.. prefJobsBox.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)],
            DislikedJobs = [.. disJobsBox.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)],
            RespawnSeconds = double.TryParse(respawnSecBox.Text, out var rSec) ? rSec : c.RespawnSeconds
        };
        return (f, Read);
    }
}

/// <summary>Items: weapons, armor, consumables, quest items, materials; what a weapon or armor looks like on the character.</summary>
public sealed class ItemsPanel(EditorSession session) : DefinitionPanel<ItemDefinition>(session, "Предметы", Kinds)
{
    private static readonly (string Id, string Name)[] Kinds = [("weapon", "Оружие"), ("armor", "Броня и одежда"), ("consumable", "Расходник"), ("quest", "Квестовый"), ("material", "Материал")];
    protected override string Section => "items";
    protected override string Id(ItemDefinition value) => value.Id;
    protected override string NameOf(ItemDefinition value) => value.Name;
    protected override string Group(ItemDefinition value) => value.Kind;
    protected override IReadOnlyList<ItemDefinition> Values(ProjectDocument project) => project.Items;
    protected override IEnumerable<EditOperation> SaveOperations(ItemDefinition value) => [EditorSession.Op("item.upsert") with { Item = value }];
    protected override void Actions(WrapPanel row)
    {
        foreach (var (kind, label) in new[] { ("weapon", "＋ Оружие"), ("armor", "＋ Броня"), ("consumable", "＋ Зелье"), ("quest", "＋ Квестовый"), ("material", "＋ Материал") })
            row.Children.Add(Ui.Button(label, () =>
            {
                if (Session.Project is not { } p) return;
                var value = ContentAuthoring.NewItem(p, kind);
                if (Session.Apply([.. SaveOperations(value)], kind == "material" ? $"Создан: {value.Name}." : $"Создан: {value.Name}. Укажите рецепт: без него вещь не попадёт в игру.")) Select(value.Id);
            }));
        row.Children.Add(Ui.Button("Материалы и рецепты", Session.AddMaterials, "Добавляет материалы со страницы docs/materials и рецепты вещей, у которых их ещё нет"));
        row.Children.Add(Ui.Button("＋ Тел'фарен и Арталон", Session.AddSouthern, "Оружие, броня, одежда и шапки юга с рецептами, два стражника и оружейник, который всё это продаёт. То, что уже есть, не меняется"));
        row.Children.Add(Ui.Button("Положить мешочком на карту", () => { if (SaveDraft() && Current is { } thing) _ = Session.StartPlacingPouch(thing); }, "Клик по карте кладёт мешочек с этой вещью"));
        row.Children.Add(Ui.Button("Дублировать", () =>
        {
            if (Session.Project is not { } p || Current is null) return;
            SaveDraft();
            var copy = ContentAuthoring.Copy(p, Current);
            if (Session.Apply([.. SaveOperations(copy)], $"Создана копия: {copy.Name}.")) Select(copy.Id);
        }));
        row.Children.Add(Ui.Button("Удалить", () =>
        {
            if (SelectedId is { } id && Session.Apply([EditorSession.Op("item.remove") with { DefinitionId = id }], "Предмет удалён.")) Select(null);
        }, "Не удалит предмет, который используется: скажет, где именно."));
    }
    protected override (UIElement Form, Func<ItemDefinition> Read) BuildForm(ProjectDocument project, ItemDefinition i)
    {
        var f = new StackPanel();
        f.Children.Add(Ui.Button("💾 Сохранить предмет", () => SaveDraft()));
        f.Children.Add(Ui.Label($"ID: {i.Id}", true, 11));
        var name = Field(f, "Название", i.Name);
        var kind = Choice(f, "Тип", Kinds, i.Kind, null);
        var description = Field(f, "Описание", i.Description, true);
        var price = Number(f, "Цена", i.Price);
        var making = new GroupBox { Header = i.Kind == "material" ? "Вес и картинка" : "Рецепт: из чего сделано" }; var mk = new StackPanel(); making.Content = mk; f.Children.Add(making);
        var parts = (i.Composition?.Parts ?? []).ToList(); var rows = new StackPanel(); var total = Ui.Label("", true, 11); var rowsRead = new List<Func<ItemPart>>();
        var materials = project.Items.Where(x => x.Kind == "material" && x.Id != i.Id).OrderBy(x => x.Name).Select(x => (x.Id, x.Name)).ToList(); var known = project.Items.ToDictionary(x => x.Id);
        void Weigh() => total.Text = rowsRead.Count == 0 ? "Без рецепта вещь не попадёт в игру." : $"Вес вещи: {InventoryRules.Kg(InventoryRules.MassOf(i with { Composition = new() { Parts = [.. rowsRead.Select(r => r())] } }, id => known.GetValueOrDefault(id)))} кг";
        void ShowParts()
        {
            rows.Children.Clear(); rowsRead.Clear();
            foreach (var (part, at) in parts.Select((part, at) => (part, at)).ToList())
            {
                var what = new TextBox { Text = part.Part, Width = 96, Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center }; AutomationProperties.SetName(what, "Часть вещи");
                var from = new RefCombo(materials.Any(m => m.Id == part.MaterialId) ? materials : [(part.MaterialId, part.MaterialId + " (нет в проекте)"), .. materials], part.MaterialId, null) { MinWidth = 60 }; AutomationProperties.SetName(from, "Материал части");
                var many = new TextBox { Text = part.Quantity.ToString(), Width = 40, Margin = new Thickness(4, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center }; AutomationProperties.SetName(many, "Сколько штук");
                rowsRead.Add(() => new() { Part = what.Text.Trim() is { Length: > 0 } said ? said[..Math.Min(120, said.Length)] : "часть", MaterialId = from.Value ?? part.MaterialId, Quantity = (long)Math.Clamp(Math.Round(Ui.Read(many, part.Quantity)), 1, 1000000) });
                many.TextChanged += (_, _) => Weigh(); from.SelectionChanged += (_, _) => Weigh();
                var drop = Ui.Button("×", () => { parts = [.. rowsRead.Select(r => r())]; parts.RemoveAt(at); MarkDirty(); ShowParts(); }, "Убрать часть");
                // One line in a narrow panel: the material takes the room that is left.
                var line = new DockPanel(); foreach (var (piece, side) in new (UIElement, Dock)[] { (drop, Dock.Right), (many, Dock.Right), (what, Dock.Left) }) { DockPanel.SetDock(piece, side); line.Children.Add(piece); }
                line.Children.Add(from); rows.Children.Add(line);
            }
            Weigh();
        }
        if (i.Kind != "material")
        {
            mk.Children.Add(rows); mk.Children.Add(total); ShowParts();
            mk.Children.Add(Ui.Button("＋ Часть", () =>
            {
                if (materials.Count == 0) { Session.Say("В проекте нет материалов: нажмите «Материалы и рецепты»."); return; }
                parts = [.. rowsRead.Select(r => r()), new() { Part = "часть", MaterialId = materials[0].Id, Quantity = 1 }]; MarkDirty(); ShowParts();
            }));
        }
        var artifact = new CheckBox { Content = "Артефакт: рецепта нет и не нужен", IsChecked = i.Artifact == true, Visibility = i.Kind == "material" ? Visibility.Collapsed : Visibility.Visible }; mk.Children.Add(artifact);
        var named = new CheckBox { Content = "Именная вещь", IsChecked = i.Named == true, Visibility = artifact.Visibility }; mk.Children.Add(named);
        var grams = Number(mk, i.Kind == "material" ? "Вес одной штуки, кг" : "Свой вес, кг (если нет частей)", (i.MassGrams ?? 0) / 1000.0);
        var rarity = Choice(mk, "Редкость (IV и выше не исчезает с земли)", [("1", "I обычная"), ("2", "II хорошая"), ("3", "III редкая"), ("4", "IV эпическая"), ("5", "V легендарная"), ("6", "VI запретная")], i.Rarity?.ToString(), "Не задана");
        var drawings = Session.Library.Index().Entries.Where(e => e.Group == "items").OrderBy(e => e.Name).Select(e => (e.Id, e.Name)).ToList();
        if (i.PictureId is { } wanted && drawings.All(d => d.Id != wanted)) drawings.Insert(0, (wanted, "ещё не нарисована: " + wanted));
        var drawing = Choice(mk, "Картинка в сумке", drawings, i.PictureId, i.Kind is "weapon" or "armor" ? "Как на персонаже" : "Значок");
        var icon = new ContentControl(); mk.Children.Add(icon);
        void ShowIcon()
        {
            try { icon.Content = drawing.Value is { } id && Session.Library.Find(id) is { } found ? Preview(found.File, [found.X, found.Y, found.Width, found.Height], 48) : null; }
            catch (KeyNotFoundException) { icon.Content = null; }
        }
        ShowIcon(); drawing.SelectionChanged += (_, _) => ShowIcon();
        var attack = i.Kind == "weapon" ? AttackFields(f, "Удар этим оружием", i.Attack ?? ContentAuthoring.NewItem(project, "weapon").Attack!) : null;
        var armor = i.Kind == "armor" ? Number(f, "Броня", i.Armor ?? 0) : null;
        var heal = i.Kind == "consumable" ? Number(f, "Лечит, ед.", i.Heal ?? 0) : null;
        var weight = i.Kind == "armor" ? Choice(f, "Вес (для одежды на тело)", [("light", "Лёгкая: поглощает 8%"), ("medium", "Средняя: 20%, медленнее на 10%"), ("heavy", "Тяжёлая: 35%, медленнее на 25%")], i.Weight, "Не задан: только броня") : null;
        var damageStat = i.Kind == "weapon" ? Choice(f, "Урон растёт от", [(HeroRules.Intelligence, "Интеллекта (посох)"), (HeroRules.Willpower, "Воли (бубен)")], i.DamageStat == HeroRules.Strength ? null : i.DamageStat, "Силы (обычное оружие)") : null;
        var needs = new Dictionary<string, TextBox>();
        if (i.Kind is "weapon" or "armor")
        {
            var box = new GroupBox { Header = "Требования к герою (0 — нет)" }; var n = new StackPanel(); box.Content = n; f.Children.Add(box);
            foreach (var stat in HeroRules.Stats) needs[stat] = Number(n, HeroRules.Name(stat), HeroRules.Get(i.Requirements, stat));
        }
        StatPoints? Asked()
        {
            if (needs.Count == 0) return i.Requirements;
            var asked = needs.Aggregate(HeroRules.None, (sum, n) => HeroRules.With(sum, n.Key, (long)Clamped(n.Value, HeroRules.Get(i.Requirements, n.Key), 0, HeroRules.MaxStat)));
            return HeroRules.Total(asked) == 0 ? null : asked;
        }
        RefCombo? view = null;
        if (i.Kind is "weapon" or "armor" && Session.Library.Rig is { } rig)
        {
            var box = new GroupBox { Header = "Вид на персонаже" }; var v = new StackPanel(); box.Content = v; f.Children.Add(box);
            string[] slots = i.Kind == "weapon" ? ["token_main", "token_off"] : ["token_torso", "token_headgear"];
            var modules = rig.Modules.Values.Where(m => slots.Contains(m.Slot) && m.Local is not null).OrderBy(m => m.Slot).ThenBy(m => m.Name).ToList();
            // A sword put together of parts is in no pack: without its own line here saving the form would take its look away.
            if (i.VisualModuleId is { } own && own.StartsWith(SmithSwords.Prefix, StringComparison.Ordinal) && rig.Modules.TryGetValue(own, out var smithed)) modules.Insert(0, smithed);
            view = Choice(v, "Модель", modules.Select(m => (m.Id, m.Name)), i.VisualModuleId, "Как у внешности персонажа");
            var picture = new ContentControl(); v.Children.Add(picture);
            void Show() => picture.Content = view.Value is { } id && rig.Modules.TryGetValue(id, out var module) ? Preview(SmithPictures.FileOf(rig.AtlasFile(module.Atlas)) ?? Session.Library.RigFilePath(rig.AtlasFile(module.Atlas)), module.Rect) : null;
            Show(); view.SelectionChanged += (_, _) => Show();
        }
        RefCombo? linkedQuest = null;
        CheckBox? canDrop = null, canSell = null, canTrade = null, removeOnComplete = null, showInQuestInv = null;
        TextBox? knowledgeFact = null;
        if (i.Kind == "quest" || i.LinkedQuestId is not null)
        {
            var qBox = new GroupBox { Header = "Квестовые правила предмета" }; var qv = new StackPanel(); qBox.Content = qv; f.Children.Add(qBox);
            linkedQuest = Choice(qv, "Связанный квест", project.Quests.Select(q => (q.Id, q.Name)), i.LinkedQuestId, "— нет —");
            canDrop = new CheckBox { Content = "Разрешить выбросить", IsChecked = i.CanDrop == true };
            canSell = new CheckBox { Content = "Разрешить продать", IsChecked = i.CanSell == true };
            canTrade = new CheckBox { Content = "Разрешить передать", IsChecked = i.CanTrade == true };
            removeOnComplete = new CheckBox { Content = "Удалять по завершении квеста", IsChecked = i.RemoveOnQuestComplete ?? true };
            showInQuestInv = new CheckBox { Content = "Показывать в квестовом кармане", IsChecked = i.ShowInQuestInventory ?? true };
            foreach (var cb in new[] { canDrop, canSell, canTrade, removeOnComplete, showInQuestInv })
            {
                cb.Click += (_, _) => MarkDirty();
                qv.Children.Add(cb);
            }
            knowledgeFact = Field(qv, "Открывает факт знания при чтении/использовании (ID)", i.KnowledgeFactId);
        }
        ItemDefinition Made() => i with
        {
            Composition = rowsRead.Count > 0 ? new() { Parts = [.. rowsRead.Select(r => r())] } : null, Artifact = artifact.IsChecked == true ? true : null, Named = named.IsChecked == true ? true : null,
            MassGrams = Math.Round(Clamped(grams, (i.MassGrams ?? 0) / 1000.0, 0, 1000) * 1000) is >= 1 and var weighs ? (long)weighs : null, Rarity = rarity.Value is { } rare ? long.Parse(rare) : null, PictureId = drawing.Value,
            Name = name.Text.Trim().Length > 0 ? name.Text.Trim()[..Math.Min(120, name.Text.Trim().Length)] : i.Name, Kind = kind.Value ?? i.Kind, Description = Optional(description),
            Price = (long)Clamped(price, i.Price, 0, 1000000000), Attack = attack is not null ? attack() : i.Attack ?? ((kind.Value ?? i.Kind) == "weapon" ? ContentAuthoring.NewItem(project, "weapon").Attack : null),
            Armor = armor is not null ? Clamped(armor, 0, 0, 10000) : i.Armor, Heal = heal is not null ? Clamped(heal, 0, 0, 1000000) : i.Heal, VisualModuleId = view is not null ? view.Value : i.VisualModuleId,
            Weight = weight is not null ? weight.Value : i.Weight, DamageStat = damageStat is not null ? damageStat.Value : i.DamageStat, Requirements = Asked(),
            LinkedQuestId = linkedQuest is not null ? linkedQuest.Value : i.LinkedQuestId,
            CanDrop = canDrop is not null ? canDrop.IsChecked == true : i.CanDrop,
            CanSell = canSell is not null ? canSell.IsChecked == true : i.CanSell,
            CanTrade = canTrade is not null ? canTrade.IsChecked == true : i.CanTrade,
            RemoveOnQuestComplete = removeOnComplete is not null ? removeOnComplete.IsChecked == true : i.RemoveOnQuestComplete,
            ShowInQuestInventory = showInQuestInv is not null ? showInQuestInv.IsChecked == true : i.ShowInQuestInventory,
            KnowledgeFactId = knowledgeFact is not null ? Optional(knowledgeFact) : i.KnowledgeFactId
        };
        ItemDefinition Read()
        {
            var made = Made();
            return InventoryRules.LacksRecipe(made) ? throw new InvalidDataException($"«{made.Name}» не сохранён: без рецепта нельзя. Добавьте часть или отметьте «Артефакт».") : made;
        }
        return (f, Read);
    }
}
