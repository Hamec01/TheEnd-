using System.Windows;
using System.Windows.Controls;
using TheEnd.Runtime.Foundation;

namespace TheEnd.EditorHost;

/// <summary>Arrangements of panels and the keys of the editor. These belong to the author on this computer, not to the project.</summary>
public sealed class EditorSettingsPanel : ContentControl
{
    private readonly StackPanel layouts = new();
    private readonly EditorSession session;
    private readonly IReadOnlyList<string> builtIn;
    private readonly Func<IReadOnlyList<string>> saved;
    private readonly Action<string> apply;
    private readonly Action<string> save;
    private readonly Action<string> remove;
    public EditorSettingsPanel(EditorSession session, IReadOnlyList<string> builtIn, Func<IReadOnlyList<string>> saved, Action<string> apply, Action<string> save, Action<string> remove)
    {
        (this.session, this.builtIn, this.saved, this.apply, this.save, this.remove) = (session, builtIn, saved, apply, save, remove);
        var stack = new StackPanel();
        stack.Children.Add(Ui.Title("Раскладки"));
        stack.Children.Add(layouts);
        stack.Children.Add(Ui.Title("Звук"));
        stack.Children.Add(Volumes(session));
        stack.Children.Add(Ui.Title("Клавиши"));
        stack.Children.Add(Ui.Label("Хранятся на этом компьютере. Клавиши игры (Q W E R A S D F Z X, Esc, Tab) отдельные и с этими не спорят.", true, 11));
        var boxes = new Dictionary<string, TextBox>();
        foreach (var command in KeyMap.Commands)
        {
            var box = new TextBox { Text = session.Keys.Keys(command.Id), Width = 110 };
            System.Windows.Automation.AutomationProperties.SetName(box, "Клавиша: " + command.Title);
            var row = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
            var caption = Ui.Label(command.Title); caption.Width = 170; DockPanel.SetDock(caption, Dock.Left); row.Children.Add(caption); row.Children.Add(box);
            stack.Children.Add(row); boxes[command.Id] = box;
        }
        var result = Ui.Label("", true, 11);
        stack.Children.Add(result);
        stack.Children.Add(Ui.Row(
            Ui.Button("Применить клавиши", () =>
            {
                var problems = session.SetKeys(boxes.ToDictionary(b => b.Key, b => b.Value.Text.Trim()));
                result.Text = problems.Count == 0 ? "Клавиши применены." : string.Join(Environment.NewLine, problems);
            }),
            Ui.Button("Клавиши по умолчанию", () =>
            {
                session.SetKeys(null);
                foreach (var (id, box) in boxes) box.Text = session.Keys.Keys(id);
                result.Text = "Клавиши по умолчанию.";
            })));
        Content = Ui.Scroll(stack);
        BuildLayouts();
    }
    /// <summary>The two volumes. Shown here and in the game panel; both follow each other.</summary>
    public static FrameworkElement Volumes(EditorSession session)
    {
        var (sounds, soundSlider) = Ui.SliderRow("Звуки игры", 0, 100, session.SoundVolume * 100, "{0:0} %", v => session.SetVolumes(v / 100, session.MusicVolume));
        var (music, musicSlider) = Ui.SliderRow("Музыка", 0, 100, session.MusicVolume * 100, "{0:0} %", v => session.SetVolumes(session.SoundVolume, v / 100));
        session.VolumesChanged += () => { soundSlider.Value = session.SoundVolume * 100; musicSlider.Value = session.MusicVolume * 100; };
        return new StackPanel { Children = { sounds, music } };
    }
    private void BuildLayouts()
    {
        layouts.Children.Clear();
        var row = new WrapPanel();
        foreach (var name in builtIn) row.Children.Add(Ui.Button("Раскладка: " + name, () => apply(name)));
        layouts.Children.Add(row);
        var mine = saved();
        foreach (var name in mine)
            layouts.Children.Add(Ui.Row(Ui.Button("Раскладка: " + name, () => apply(name)), Ui.Button("Удалить: " + name, () => { remove(name); BuildLayouts(); })));
        var box = new TextBox { Text = "Моя раскладка" };
        System.Windows.Automation.AutomationProperties.SetName(box, "Название раскладки");
        layouts.Children.Add(box);
        layouts.Children.Add(Ui.Button("Сохранить раскладку", () => { if (box.Text.Trim().Length > 0) { save(box.Text.Trim()); BuildLayouts(); } }));
    }
}
