using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;

namespace TheEnd.EditorHost;

/// <summary>
/// The talk along the bottom of the screen, as the author drew it: the hero in a circle on the left, the one who speaks in a circle on the right
/// with the others of the talk behind, and between them the words and the numbered answers.
/// </summary>
public static class TalkView
{
    private static readonly Brush Plate = Frozen(Color.FromArgb(242, 24, 21, 19)), Edge = Frozen(Color.FromRgb(120, 92, 48)), Shade = Frozen(Color.FromArgb(80, 12, 10, 9)), Lit = Frozen(Color.FromArgb(70, 228, 180, 84));
    private static Brush Frozen(Color colour) { var brush = new SolidColorBrush(colour); brush.Freeze(); return brush; }
    /// <summary>How many of the others are seen behind the speaker.</summary>
    private const int Behind = 3;

    public static FrameworkElement Build(ActiveDialogueState talk, ProjectDocument project, double width, double height, Func<string, ImageSource> face, Action<string> choose, Action leave)
    {
        var circle = Math.Clamp(Math.Min(height * .24, width * .17), 96, 230);
        var root = new Grid { Width = width, Height = Math.Max(200, height * .75) };
        var words = Words(talk, choose, leave);
        root.Children.Add(new Border
        {
            Background = Plate, BorderBrush = Edge, BorderThickness = new Thickness(0, 2, 0, 0), VerticalAlignment = VerticalAlignment.Bottom, MinHeight = circle * .84, MaxHeight = height * .55,
            Padding = new Thickness(circle + 28, 12, circle + 28, 12), Child = new ScrollViewer { Content = words, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }
        });
        var speaking = talk.SpeakerId; var others = talk.Participants.Count > 0 ? talk.Participants : [talk.NpcId];
        // The one who speaks comes to the front; while the hero or the author speaks, the one the hero came to stands there.
        var front = speaking is not null && others.Contains(speaking) ? speaking : others[0];
        var back = others.Where(o => o != front).Take(Behind).ToList();
        for (var i = back.Count - 1; i >= 0; i--) root.Children.Add(Circle(back[i], NameOf(back[i], project), face, circle, left: false, lit: false, 8 + (i + 1) * circle * .1, 8 + (i + 1) * circle * .34));
        if (project.Characters.Any(c => c.Id == front)) root.Children.Add(Circle(front, NameOf(front, project), face, circle, left: false, lit: speaking == front, 8, 8)); // the author alone has no face
        root.Children.Add(Circle(GameWorld.PlayerId, project.Characters.FirstOrDefault(c => c.Role == "player")?.Name ?? "Герой", face, circle, left: true, lit: speaking == GameWorld.PlayerId, 8, 8));
        AutomationProperties.SetName(root, "Разговор");
        return root;
    }
    private static string NameOf(string id, ProjectDocument project) => project.Characters.FirstOrDefault(c => c.Id == id)?.Name ?? id;

    private static Grid Circle(string id, string name, Func<string, ImageSource> face, double size, bool left, bool lit, double side, double up)
    {
        var picture = new ImageBrush(face(id)) { Stretch = Stretch.UniformToFill };
        // Those on the right look back at the hero.
        if (!left) picture.RelativeTransform = new ScaleTransform(-1, 1, .5, .5);
        var grid = new Grid
        {
            Width = size, Height = size, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Right,
            Margin = left ? new Thickness(side, 0, 0, up) : new Thickness(0, 0, side, up), ToolTip = name
        };
        grid.Children.Add(new Ellipse { Fill = picture });
        if (!lit) grid.Children.Add(new Ellipse { Fill = Shade });
        grid.Children.Add(new Ellipse { Stroke = lit ? Ui.Accent : Edge, StrokeThickness = lit ? 4 : 3 });
        AutomationProperties.SetName(grid, "Портрет: " + name);
        return grid;
    }

    private static StackPanel Words(ActiveDialogueState talk, Action<string> choose, Action leave)
    {
        var stack = new StackPanel { MaxWidth = 1000, HorizontalAlignment = HorizontalAlignment.Left }; var answers = new StackPanel();
        if (talk.SpeakerName.Length > 0) stack.Children.Add(new TextBlock { Text = talk.SpeakerName, FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = Ui.Accent, Margin = new Thickness(8, 0, 0, 4) });
        stack.Children.Add(new TextBlock { Text = talk.Text, FontSize = 18, TextWrapping = TextWrapping.Wrap, Foreground = Ui.Text, FontStyle = talk.SpeakerId is null ? FontStyles.Italic : FontStyles.Normal, Margin = new Thickness(8, 0, 0, 10) });
        stack.Children.Add(Gauge(talk, answers)); stack.Children.Add(answers);
        for (var i = 0; i < talk.Choices.Count; i++)
        {
            var choice = talk.Choices[i];
            answers.Children.Add(Answer(choice.Available ? $"{i + 1}. {choice.Text}" : $"{i + 1}. 🔒 {choice.Text} — {choice.LockedReason ?? "сейчас недоступно"}", choice.Available, () => { if (TalkPace.Ready(talk)) choose(choice.Id); }));
        }
        if (talk.Choices.Count == 0) answers.Children.Add(Answer("1. Закончить разговор", true, () => { if (TalkPace.Ready(talk)) leave(); }));
        return stack;
    }
    /// <summary>The bar over the answers: it fills while the line may not be passed yet; where the answer is awaited, it runs out after that.</summary>
    private static FrameworkElement Gauge(ActiveDialogueState talk, StackPanel answers)
    {
        const double wide = 260; var hurried = talk.AnswerSeconds is not null; var gold = Ui.Accent; var red = Frozen(Color.FromRgb(214, 78, 52));
        var fill = new Rectangle { Fill = gold, Width = 0, HorizontalAlignment = HorizontalAlignment.Left, RadiusX = 2, RadiusY = 2 };
        var bar = new Border { Width = hurried ? wide * 2 : wide, Height = hurried ? 8 : 5, Background = Shade, BorderBrush = Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(8, 0, 0, 6), Child = fill };
        AutomationProperties.SetName(bar, hurried ? "Время на ответ" : "Можно отвечать");
        var ended = System.Diagnostics.Stopwatch.StartNew(); var had = talk.AnswerLeft ?? talk.AnswerSeconds ?? 0; var full = bar.Width - 2;
        void Show()
        {
            var share = TalkPace.Share(talk); answers.Opacity = .4 + .6 * share;
            if (hurried) { var left = Math.Clamp((had - ended.Elapsed.TotalSeconds) / talk.AnswerSeconds!.Value, 0, 1); fill.Width = full * left; fill.Fill = left < .35 ? red : gold; }
            else { fill.Width = full * share; bar.Opacity = share >= 1 ? .25 : 1; if (share >= 1) CompositionTarget.Rendering -= Frame; }
        }
        void Frame(object? sender, EventArgs e) => Show();
        bar.Loaded += (_, _) => CompositionTarget.Rendering += Frame; bar.Unloaded += (_, _) => CompositionTarget.Rendering -= Frame; Show();
        return bar;
    }
    /// <summary>An answer is a line of text that lights up under the mouse.</summary>
    private static Button Answer(string text, bool available, Action act)
    {
        var button = new Button
        {
            Content = new TextBlock { Text = text, FontSize = 16, TextWrapping = TextWrapping.Wrap, Foreground = available ? Ui.Text : Ui.Muted }, IsEnabled = available, Focusable = false,
            HorizontalContentAlignment = HorizontalAlignment.Left, Cursor = System.Windows.Input.Cursors.Hand, Template = Line
        };
        button.Click += (_, _) => act(); AutomationProperties.SetName(button, text); return button;
    }
    private static readonly ControlTemplate Line = MakeLine();
    private static ControlTemplate MakeLine()
    {
        var border = new FrameworkElementFactory(typeof(Border), "line"); border.SetValue(Border.BackgroundProperty, Brushes.Transparent); border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4)); border.SetValue(Border.PaddingProperty, new Thickness(8, 4, 8, 4));
        border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        var template = new ControlTemplate(typeof(Button)) { VisualTree = border };
        var over = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true }; over.Setters.Add(new Setter(Border.BackgroundProperty, Lit, "line")); template.Triggers.Add(over);
        template.Seal(); return template;
    }
}
