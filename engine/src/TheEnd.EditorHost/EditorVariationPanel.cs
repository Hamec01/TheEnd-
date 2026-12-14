using System.Windows;
using System.Windows.Controls;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;

namespace TheEnd.EditorHost;

/// <summary>
/// Variation templates: a house, door, tree or NPC assembled from slots, each slot with weighted variants, plus palettes.
/// Everything is set with buttons and fields; the map shows a different variant for each seed. Logic lives in Variations, here it is only wired.
/// </summary>
public sealed class VariationPanel : ContentControl
{
    private readonly EditorSession session;
    private string? chosen;
    private string? slot;
    private long previewSeed = 1;
    private string shown = "";
    public VariationPanel(EditorSession session)
    {
        this.session = session;
        session.ProjectChanged += Build; session.SelectionChanged += Build;
        Build();
    }

    private static ComboBox Combo(string name, IEnumerable<(string? Id, string Label)> items, string? selected)
    {
        var box = new ComboBox { Margin = new Thickness(0, 2, 0, 2) };
        System.Windows.Automation.AutomationProperties.SetName(box, name);
        foreach (var (id, label) in items) box.Items.Add(new ComboBoxItem { Content = label, Tag = id, IsSelected = id == selected });
        return box;
    }
    private static string? Picked(ComboBox box) => (box.SelectedItem as ComboBoxItem)?.Tag as string;
    private static TextBox Field(StackPanel into, string label, string value)
    {
        var box = new TextBox { Text = value };
        System.Windows.Automation.AutomationProperties.SetName(box, label);
        into.Children.Add(Ui.Label(label, true, 11)); into.Children.Add(box);
        return box;
    }

    private void Build()
    {
        if (session.Project is not { } project) return;
        var state = string.Join("|", project.VariationTemplates.Select(t => $"{t.Id}:{t.Revision}")) + $"#{project.VariationInstances.Count}#{chosen}#{slot}#{previewSeed}#{session.SelectedId}#{session.Selection.Count}#{project.Revision}";
        if (state == shown) return;
        shown = state;
        var stack = new StackPanel();
        Content = Ui.Scroll(stack);
        stack.Children.Add(Ui.Title("Вариации"));
        stack.Children.Add(Ui.Label("Шаблон из слотов: у каждого слота свои варианты с весом. Каждый экземпляр на карте — шаблон и семя, поэтому дома, деревья и жители выходят разными, а после перезапуска — теми же.", true, 11));

        if (session.Selected is { VariationInstanceId: { } instanceId } && project.VariationInstances.FirstOrDefault(i => i.Id == instanceId) is { } instance)
        {
            var name = project.VariationTemplates.FirstOrDefault(t => t.Id == instance.TemplateId)?.Name ?? instance.TemplateId;
            var box = new GroupBox { Header = $"Экземпляр «{name}» · семя {instance.Seed}" }; var inside = new StackPanel(); box.Content = inside; stack.Children.Add(box);
            inside.Children.Add(Ui.Row(Ui.Button("Другой вариант", () => session.ReseedVariation(instance.Id), "Новое семя: объекты экземпляра собираются заново"),
                Ui.Button("Отсоединить", () => session.DetachVariation(instance.Id), "Объекты останутся и перестанут следовать за шаблоном")));
        }

        var newName = new TextBox { Text = "Дом" };
        System.Windows.Automation.AutomationProperties.SetName(newName, "Название нового шаблона");
        stack.Children.Add(newName);
        stack.Children.Add(Ui.Row(
            Ui.Button("Шаблон из выделенного", () => { if (session.CreateVariationTemplate(newName.Text.Trim(), "object") is { } made) { chosen = made; slot = null; Build(); } }, "Каждый выделенный объект станет слотом: стена, дверь, крыша…"),
            Ui.Button("Новый шаблон персонажа", () => { if (session.CreateVariationTemplate(newName.Text.Trim(), "character") is { } made) { chosen = made; slot = null; Build(); } }, "Образ, оружие и одежда — слоты")));

        var list = new ListBox { MaxHeight = 150, Margin = new Thickness(0, 6, 0, 2) };
        System.Windows.Automation.AutomationProperties.SetName(list, "Вариации: шаблоны");
        foreach (var t in project.VariationTemplates.OrderBy(t => t.Name))
            list.Items.Add(new ListBoxItem { Content = $"{(t.Kind == "character" ? "🧍" : "🏠")} {t.Name} · слотов {t.Slots.Count} · на карте {project.VariationInstances.Count(i => i.TemplateId == t.Id)}", Tag = t.Id, IsSelected = t.Id == chosen, Foreground = Ui.Text });
        list.SelectionChanged += (_, _) => { if (list.SelectedItem is ListBoxItem { Tag: string id } && id != chosen) { chosen = id; slot = null; Dispatcher.BeginInvoke(Build); } };
        stack.Children.Add(list);
        if (project.VariationTemplates.FirstOrDefault(t => t.Id == chosen) is { } template) BuildTemplate(stack, project, template);
    }

    private void BuildTemplate(StackPanel stack, ProjectDocument project, VariationTemplate template)
    {
        var used = project.VariationInstances.Count(i => i.TemplateId == template.Id);
        var name = new TextBox { Text = template.Name };
        System.Windows.Automation.AutomationProperties.SetName(name, "Название шаблона");
        stack.Children.Add(name);
        var actions = new List<UIElement> { Ui.Button("Переименовать", () => { if (name.Text.Trim().Length > 0) session.SaveVariationTemplate(template with { Name = name.Text.Trim() }); }) };
        if (template.Kind == "object") actions.Insert(0, Ui.Button("Рисовать кистью", () => session.BrushVariations(template.Id), "Клик или Alt+ведение: каждый отпечаток — свой вариант"));
        if (used == 0) actions.Add(Ui.Button("Удалить", () => { session.RemoveVariationTemplate(template.Id); chosen = null; }));
        stack.Children.Add(Ui.Row([.. actions]));

        // What this template gives: a quick look at a few seeds without touching the map.
        var preview = new GroupBox { Header = $"Пример · семя {previewSeed}" }; var shownParts = new StackPanel(); preview.Content = shownParts; stack.Children.Add(preview);
        var variant = Variations.Generate(template, previewSeed);
        shownParts.Children.Add(Ui.Label(variant.Parts.Count == 0 ? "Пока ничего: добавьте варианты в слоты." : string.Join(" · ", variant.Parts.Select(p => $"{template.Slots.First(s => s.Id == p.SlotId).Name}: {p.Part.Name}")) + (variant.Palette is { } pal ? $" · палитра {pal.Name}" : ""), false, 11));
        foreach (var problem in variant.Problems) shownParts.Children.Add(new TextBlock { Text = "⚠ " + problem, Foreground = Ui.Bad, TextWrapping = TextWrapping.Wrap });
        shownParts.Children.Add(Ui.Button("Следующий пример", () => { previewSeed = Variations.NextSeed(previewSeed); Build(); }));

        if (template.Kind == "character") BuildCharacters(stack, project, template);

        var slots = new GroupBox { Header = $"Слоты · версия {template.Revision}" }; var inside = new StackPanel(); slots.Content = inside; stack.Children.Add(slots);
        var slotList = new ListBox { MaxHeight = 140 };
        System.Windows.Automation.AutomationProperties.SetName(slotList, "Вариации: слоты");
        foreach (var s in template.Slots) slotList.Items.Add(new ListBoxItem { Content = $"{s.Name} · вариантов {s.Parts.Count}{(s.Optional ? " · может не быть" : "")}", Tag = s.Id, IsSelected = s.Id == slot, Foreground = Ui.Text });
        slotList.SelectionChanged += (_, _) => { if (slotList.SelectedItem is ListBoxItem { Tag: string id } && id != slot) { slot = id; Dispatcher.BeginInvoke(Build); } };
        inside.Children.Add(slotList);
        var slotName = new TextBox { Text = "Вывеска" };
        System.Windows.Automation.AutomationProperties.SetName(slotName, "Название нового слота");
        inside.Children.Add(Ui.Row(slotName, Ui.Button("Добавить слот", () => { if (slotName.Text.Trim().Length > 0) session.SaveVariationTemplate(Variations.AddSlot(template, slotName.Text.Trim()), "Слот добавлен."); })));
        if (template.Slots.FirstOrDefault(s => s.Id == slot) is { } current) BuildSlot(inside, project, template, current);

        BuildPalettes(stack, template);
    }

    private void BuildSlot(StackPanel inside, ProjectDocument project, VariationTemplate template, VariationSlot current)
    {
        VariationTemplate With(VariationSlot changed) => template with { Slots = [.. template.Slots.Select(s => s.Id == changed.Id ? changed : s)] };
        var optional = new CheckBox { Content = "Может не быть (например, вывеска)", IsChecked = current.Optional, Foreground = Ui.Text };
        optional.Click += (_, _) => session.SaveVariationTemplate(With(current with { Optional = optional.IsChecked == true }));
        inside.Children.Add(optional);
        if (template.Kind == "object")
            inside.Children.Add(Ui.Button("Добавить выделенный объект как вариант", () => session.AddSelectedAsVariant(template, current.Id), "Выделите на карте объект с другой картинкой: он встанет на место слота"));
        else BuildCharacterPart(inside, project, template, current, With);
        foreach (var part in current.Parts)
        {
            var box = new GroupBox { Header = part.Name }; var p = new StackPanel(); box.Content = p; inside.Children.Add(box);
            var weight = Ui.Number("Вес", part.Weight); p.Children.Add(weight.Element);
            var tags = Field(p, "Метки (через запятую), например: камень", string.Join(", ", part.Tags));
            var requires = Field(p, "Только вместе с метками, например: камень", string.Join(", ", part.Requires));
            p.Children.Add(Ui.Row(
                Ui.Button("Сохранить", () => session.SaveVariationTemplate(With(current with { Parts = [.. current.Parts.Select(x => x.Id != part.Id ? x : x with { Weight = Math.Max(0, Ui.Read(weight.Box, x.Weight)), Tags = Variations.Tags(tags.Text), Requires = Variations.Tags(requires.Text) })] }))),
                Ui.Button("Убрать", () => session.SaveVariationTemplate(With(current with { Parts = [.. current.Parts.Where(x => x.Id != part.Id)] }), "Вариант убран."))));
        }
        inside.Children.Add(Ui.Button("Удалить слот", () => { session.SaveVariationTemplate(template with { Slots = [.. template.Slots.Where(s => s.Id != current.Id)] }, "Слот удалён."); slot = null; }));
    }

    /// <summary>A character slot is filled from lists: looks from the library, modules of the chibi pack, weapons from the items.</summary>
    private void BuildCharacterPart(StackPanel inside, ProjectDocument project, VariationTemplate template, VariationSlot current, Func<VariationSlot, VariationTemplate> with)
    {
        var looks = session.Library.CharacterMotionSets().Where(s => s.MotionSet.StartsWith("look:", StringComparison.Ordinal)).Select(s => ((string?)s.MotionSet, $"{s.Name} · {s.MotionSet["look:".Length..]}")).ToList();
        var rig = session.Library.Rig;
        var modules = rig?.Modules.Values.Where(m => m.Slot == current.Id).OrderBy(m => m.Name).Select(m => ((string?)m.Id, m.Name)).ToList() ?? [];
        var weapons = project.Items.Where(i => i.Kind == "weapon").Select(i => ((string?)i.Id, i.Name)).ToList();
        var (label, choices, kind) = current.Id == "look" ? ("Образ", looks, "look") : current.Id == "token_main" && weapons.Count > 0 ? ("Оружие (предмет)", weapons, "item") : ("Модуль одежды", modules, "module");
        if (choices.Count == 0) { inside.Children.Add(Ui.Label(kind == "module" ? "В паке чиби нет модулей для этого слота." : $"Нет вариантов: {label}.", true, 11)); return; }
        var box = Combo("Вариации: вариант слота", choices, null);
        inside.Children.Add(Ui.Label(label, true, 11)); inside.Children.Add(box);
        inside.Children.Add(Ui.Button("Добавить вариант", () =>
        {
            if (Picked(box) is not { } id) return;
            var partId = Enumerable.Range(1, 1000).Select(n => "part-" + n).First(n => current.Parts.All(p => p.Id != n));
            var title = choices.First(c => c.Item1 == id).Item2;
            var part = new VariationPart { Id = partId, Name = title, Weight = 1, Look = kind == "look" ? id : null, Module = kind == "module" ? id : null, ItemId = kind == "item" ? id : null };
            session.SaveVariationTemplate(with(current with { Parts = [.. current.Parts, part] }), $"«{title}» — новый вариант.");
        }));
    }

    /// <summary>Which characters take their look from this template, and copies that share one.</summary>
    private void BuildCharacters(StackPanel stack, ProjectDocument project, VariationTemplate template)
    {
        var box = new GroupBox { Header = "Персонажи" }; var inside = new StackPanel(); box.Content = inside; stack.Children.Add(box);
        var instances = project.VariationInstances.Where(i => i.TemplateId == template.Id).Select(i => i.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var c in project.Characters.Where(c => c.VariationInstanceId is { } id && instances.Contains(id)))
        {
            var look = Variations.LookOf(project, c);
            var copies = project.Characters.Count(o => o.VariationInstanceId == c.VariationInstanceId) - 1;
            inside.Children.Add(Ui.Row(Ui.Label($"{c.Name}: {look?.MotionSet ?? "—"}{(copies > 0 ? $" · копий {copies}" : "")}", false, 11), Ui.Button("Убрать", () => session.ClearVariation(c.Id))));
        }
        var characters = Combo("Вариации: персонаж", project.Characters.Select(c => ((string?)c.Id, c.Name)), null);
        inside.Children.Add(characters);
        var shareWith = Combo("Вариации: как копия", [(null, "— свой вариант —"), .. project.Characters.Where(c => c.VariationInstanceId is { } id && instances.Contains(id)).Select(c => ((string?)c.VariationInstanceId, "как " + c.Name))], null);
        inside.Children.Add(shareWith);
        inside.Children.Add(Ui.Button("Назначить вид", () => { if (Picked(characters) is { } id) session.AssignVariation(id, template.Id, Picked(shareWith)); }, "Копии берут один и тот же вид; оружие, выбранное вручную, остаётся"));
    }

    private void BuildPalettes(StackPanel stack, VariationTemplate template)
    {
        var box = new GroupBox { Header = "Палитры (оттенок всего экземпляра)" }; var inside = new StackPanel(); box.Content = inside; stack.Children.Add(box);
        foreach (var palette in template.Palettes)
        {
            var weight = Ui.Number($"{palette.Name} {palette.Tint}: вес", palette.Weight); inside.Children.Add(weight.Element);
            inside.Children.Add(Ui.Row(
                Ui.Button("Сохранить", () => session.SaveVariationTemplate(template with { Palettes = [.. template.Palettes.Select(p => p.Id != palette.Id ? p : p with { Weight = Math.Max(0, Ui.Read(weight.Box, p.Weight)) })] })),
                Ui.Button("Убрать", () => session.SaveVariationTemplate(template with { Palettes = [.. template.Palettes.Where(p => p.Id != palette.Id)] }, "Палитра убрана."))));
        }
        var name = new TextBox { Text = "Тёплая" }; var tint = new TextBox { Text = "#ffe0c0", Width = 80 };
        System.Windows.Automation.AutomationProperties.SetName(name, "Название палитры"); System.Windows.Automation.AutomationProperties.SetName(tint, "Оттенок палитры (#rrggbb)");
        inside.Children.Add(Ui.Row(name, tint, Ui.Button("Добавить палитру", () =>
        {
            var hex = tint.Text.Trim();
            if (!System.Text.RegularExpressions.Regex.IsMatch(hex, "^#[0-9a-fA-F]{6}$")) { session.Say("Оттенок в виде #rrggbb, например #ffe0c0."); return; }
            var id = Enumerable.Range(1, 1000).Select(n => "palette-" + n).First(n => template.Palettes.All(p => p.Id != n));
            session.SaveVariationTemplate(template with { Palettes = [.. template.Palettes, new() { Id = id, Name = name.Text.Trim().Length > 0 ? name.Text.Trim() : id, Weight = 1, Tint = hex.ToLowerInvariant() }] }, "Палитра добавлена.");
        })));
    }
}
