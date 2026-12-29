using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

namespace TheEnd.EditorHost;

/// <summary>Lands of animals: the brush, the list of lands, who lives in the chosen one and how many.</summary>
public sealed class HabitatsPanel : ContentControl
{
    private readonly EditorSession session; private readonly NativeViewport viewport; private readonly Action<bool> mode;
    private string? selected;
    public HabitatsPanel(EditorSession session, NativeViewport viewport, Action<bool> mode)
    {
        this.session = session; this.viewport = viewport; this.mode = mode;
        session.ProjectChanged += Build;
        viewport.HabitatPainted += (id, den, painted) =>
        {
            if (session.Project is not { } p) return;
            var habitat = p.Habitats.FirstOrDefault(h => h.Id == id); var made = habitat ?? ContentAuthoring.NewHabitat(p);
            if (painted.Count > 40000) { MessageBox.Show("Слишком большой ареал: разделите его на два."); return; }
            if (painted.SequenceEqual(den ? made.Den : made.Range)) return;
            if (Save(den ? made with { Den = painted } : made with { Range = painted }, habitat is null ? $"Нарисован «{made.Name}». Теперь выберите, кто в нём живёт." : den ? $"«{made.Name}»: место появления изменено." : $"«{made.Name}»: ареал изменён.")) Select(made.Id);
        };
        Build();
    }
    private bool Save(HabitatDefinition habitat, string text) => session.Apply([EditorSession.Op("habitat.upsert") with { Habitat = habitat }], text);
    private void Select(string? id) { selected = id; viewport.SelectHabitat(id); Build(); }

    public void Refresh() => Build();
    private void Build()
    {
        var stack = new StackPanel(); Content = Ui.Scroll(stack);
        stack.Children.Add(Ui.Title("Ареал животного мира"));
        if (session.Project is not { } project) return;
        if (selected is not null && project.Habitats.All(h => h.Id != selected)) { selected = null; viewport.SelectHabitat(null); }
        var toggle = new System.Windows.Controls.Primitives.ToggleButton { Content = "Кисть ареала", IsChecked = viewport.HabitatMode, Margin = new Thickness(2), Padding = new Thickness(8, 4, 8, 4), Foreground = Ui.Text, Background = Ui.Field };
        toggle.Checked += (_, _) => mode(true); toggle.Unchecked += (_, _) => mode(false); stack.Children.Add(toggle);
        if (!viewport.HabitatMode) stack.Children.Add(Ui.Label("Кисть ареала выключена.", true, 11));
        else
        {
            stack.Children.Add(Ui.Label("Левая кнопка мыши рисует, правая стирает.", true, 11));
            RadioButton Mode(string text, bool den, string hint) { var b = new RadioButton { Content = text, ToolTip = hint, IsChecked = viewport.HabitatDen == den, GroupName = "habitat-layer", Foreground = Ui.Text, Margin = new Thickness(0, 2, 12, 2) }; b.Checked += (_, _) => viewport.HabitatDen = den; return b; }
            stack.Children.Add(Ui.Row(Mode("Ареал", false, "Земля, по которой они ходят, где охотятся и которую считают своей"), Mode("Место появления", true, "Где они появляются и где их логово. Не нарисовано — появятся где угодно в ареале")));
            var erase = new CheckBox { Content = "Ластик", IsChecked = viewport.HabitatErase, Foreground = Ui.Text }; erase.Click += (_, _) => viewport.HabitatErase = erase.IsChecked == true; stack.Children.Add(erase);
            stack.Children.Add(Ui.SliderRow("Кисть, м", 2, 200, viewport.HabitatBrush, "{0:0}", v => viewport.HabitatBrush = v).Element);
        }
        stack.Children.Add(Ui.Row(Ui.Button("＋ Новый ареал", () => { if (session.Project is { } p) { var made = ContentAuthoring.NewHabitat(p); if (Save(made, $"Создан «{made.Name}»: нарисуйте его на карте.")) { Select(made.Id); mode(true); } } })));
        var list = new ListBox { MaxHeight = 160, Margin = new Thickness(0, 4, 0, 4) };
        foreach (var habitat in project.Habitats.OrderBy(h => h.Name))
        {
            var c = NativeViewport.HabitatColor(habitat); var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B)), Margin = new Thickness(0, 0, 6, 0) });
            row.Children.Add(Ui.Label($"{habitat.Name} · {(habitat.Members.Count == 0 ? "никого" : "")}{string.Join(", ", habitat.Members.Select(m => $"{project.Characters.FirstOrDefault(x => x.Id == m.CharacterId)?.Name ?? "?"} × {m.Count + (m.Young ?? 0)}"))}"));
            var item = new ListBoxItem { Content = row, Tag = habitat.Id, IsSelected = habitat.Id == selected }; System.Windows.Automation.AutomationProperties.SetName(item, habitat.Name); list.Items.Add(item);
        }
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedItem is not ListBoxItem { Tag: string id } || id == selected || session.Project?.Habitats.FirstOrDefault(h => h.Id == id) is not { } h) return;
            Select(id); var area = new HabitatArea(h.Range.Count > 0 ? h.Range : h.Den); if (!area.Empty) viewport.FocusPoint((area.Left + area.Right) / 2, (area.Top + area.Bottom) / 2, Math.Max(area.Right - area.Left, area.Bottom - area.Top) * 1.2);
        };
        stack.Children.Add(list);
        if (project.Habitats.FirstOrDefault(h => h.Id == selected) is { } chosen) Form(stack, project, chosen);
    }

    private void Form(StackPanel stack, ProjectDocument project, HabitatDefinition habitat)
    {
        stack.Children.Add(Ui.Label("Название")); var name = new TextBox { Text = habitat.Name, MaxLength = 120 }; stack.Children.Add(name);
        void Rename() { var text = name.Text.Trim(); if (text.Length > 0 && text != habitat.Name) Save(habitat with { Name = text }, $"Ареал переименован: «{text}»."); }
        name.LostKeyboardFocus += (_, _) => Rename(); name.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) Rename(); };
        double range = new HabitatArea(habitat.Range).SquareMetres, den = new HabitatArea(habitat.Den).SquareMetres;
        stack.Children.Add(Ui.Label($"Ареал: {(range > 0 ? $"{range:N0} м²" : "не нарисован")}. Место появления: {(den > 0 ? $"{den:N0} м²" : "весь ареал")}.", true, 11));
        stack.Children.Add(Ui.Title("Кто здесь живёт"));
        foreach (var member in habitat.Members)
        {
            // Its name on one line, its numbers under it: the panel is narrow.
            var card = new StackPanel { Margin = new Thickness(0, 2, 0, 6) }; var head = new DockPanel(); var counts = new WrapPanel();
            var remove = Ui.Button("✕", () => Save(habitat with { Members = [.. habitat.Members.Where(m => m != member)] }, "Убраны из ареала."), "Убрать из ареала"); DockPanel.SetDock(remove, Dock.Right); head.Children.Add(remove);
            head.Children.Add(Ui.Label(project.Characters.FirstOrDefault(c => c.Id == member.CharacterId)?.Name ?? "?"));
            void Count(string label, long value, long most, Func<HabitatMember, long, HabitatMember> set)
            {
                var box = new TextBox { Text = value.ToString(), Width = 44, Margin = new Thickness(6, 0, 14, 0) }; System.Windows.Automation.AutomationProperties.SetName(box, label);
                var caption = Ui.Label(label, true, 11); caption.VerticalAlignment = VerticalAlignment.Center; counts.Children.Add(caption); counts.Children.Add(box);
                void Take() { var to = Math.Clamp((long)Math.Round(Ui.Read(box, value)), 0, most); if (to != value) Save(habitat with { Members = [.. habitat.Members.Select(m => m == member ? set(m, to) : m)] }, "Число животных изменено."); else box.Text = value.ToString(); }
                box.LostKeyboardFocus += (_, _) => Take(); box.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) Take(); };
            }
            Count("Взрослых", member.Count, 60, (m, v) => m with { Count = v }); Count("Детёнышей", member.Young ?? 0, 30, (m, v) => m with { Young = v > 0 ? v : null });
            card.Children.Add(head); card.Children.Add(counts); stack.Children.Add(card);
        }
        var free = project.Characters.Where(c => c.Role != "player" && habitat.Members.All(m => m.CharacterId != c.Id)).OrderByDescending(c => Beasts.BeastOf(c.MotionSet) is not null).ThenBy(c => c.Name).Select(c => (c.Id, c.Name)).ToList();
        void Add(string id) => Save(habitat with { Members = [.. habitat.Members, Settler(project.Characters.First(c => c.Id == id))] }, "Поселены в ареале.");
        if (free.Count > 0 && habitat.Members.Count < 20) { var who = new RefCombo(free, null, "Поселить…"); who.SelectionChanged += (_, _) => { if (who.Value is { } id) Add(id); }; stack.Children.Add(who); }
        // People: with a character, a trade and a day of their own.
        void Settle(IEnumerable<(Func<ProjectDocument, CharacterDefinition> Who, long Many)> people)
        {
            var p = project; var operations = new List<EditOperation>(); var members = habitat.Members.ToList();
            foreach (var (person, many) in people)
            {
                var who = person(p);
                if (p.Characters.All(c => c.Id != who.Id)) { operations.Add(EditorSession.Op("character.upsert") with { Character = who }); p = p with { Characters = [.. p.Characters, who] }; }
                if (members.All(m => m.CharacterId != who.Id)) members.Add(new() { CharacterId = who.Id, Count = many });
            }
            session.Apply([.. operations, EditorSession.Op("habitat.upsert") with { Habitat = habitat with { Members = members } }], "Поселены жители: у каждого своё имя и характер, дело выберут сами.");
        }
        stack.Children.Add(Ui.Button("＋ Жители деревни", () => Settle(ContentAuthoring.VillagePeople.Zip([2, 2, 3], (person, many) => ((Func<ProjectDocument, CharacterDefinition>)(p => ContentAuthoring.Villager(p, person)), (long)many))), "Семеро жителей. Нарисуйте землю так, чтобы дома были внутри неё, а поле, загон, вода или лес рядом: от этого зависит, какие дела им доступны"));
        stack.Children.Add(Ui.Button("＋ Жители Тел'фарена", () => Settle(SouthernKit.Villagers.Select(v => ((Func<ProjectDocument, CharacterDefinition>)(p => SouthernKit.Villager(p, v)), v.Many))), "Десять южан, все разные: кочевник, караванщик, купец, следопыт, ремесленник и пять женщин"));
        // Animals this world does not have yet.
        var unknown = Beasts.All.Where(b => project.Characters.All(c => c.MotionSet != b.MotionSet)).ToList();
        if (unknown.Count > 0) stack.Children.Add(Ui.Row([.. unknown.Select(b => Ui.Button("＋ " + b.Name, () =>
        {
            var (operations, beast) = CharactersPanel.NewBeast(project, b.MotionSet);
            session.Apply([.. operations, EditorSession.Op("habitat.upsert") with { Habitat = habitat with { Members = [.. habitat.Members, Settler(beast)] } }], $"Создан {beast.Name} и поселён в ареале.");
        }, "Такого животного в мире ещё нет: создать и поселить"))]));
        var breeds = new CheckBox { Content = "Плодятся: убитых со временем заменяют новые", IsChecked = habitat.Breeds != false, Foreground = Ui.Text, Margin = new Thickness(0, 6, 0, 6) };
        breeds.Click += (_, _) => Save(habitat with { Breeds = breeds.IsChecked == true }, "Ареал изменён."); stack.Children.Add(breeds);
        stack.Children.Add(Ui.Label("Хищники охотятся на зайцев в своём ареале и рядом. Если зайцев не останется, стая голодает и уходит к людям или на соседнюю стаю.", true, 11));
        stack.Children.Add(Ui.Button("Удалить ареал", () => session.Apply([EditorSession.Op("habitat.remove") with { DefinitionId = habitat.Id }], $"Ареал «{habitat.Name}» удалён.")));
    }
    private static HabitatMember Settler(CharacterDefinition who) => new() { CharacterId = who.Id, Count = Beasts.BeastOf(who.MotionSet) is { } b && Beasts.LifeOf(Beasts.KindOf(b)) is { Timid: true, Tame: false } ? 8 : 3 };
}
