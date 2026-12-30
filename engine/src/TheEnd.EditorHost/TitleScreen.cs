using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using TheEnd.Runtime.Library;

namespace TheEnd.EditorHost;

/// <summary>
/// The main screen of the game on the whole monitor: a picture, the name, the menu, a sad tune. The picture is another one at each visit and does not change while the menu is open.
/// Its own window, because the map's window cannot be covered by anything drawn in the editor's.
/// </summary>
public sealed class TitleScreen : Window
{
    private static readonly string Seen = Path.Combine(Environment.GetEnvironmentVariable("THEEND_SETTINGS_ROOT") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TheEnd"), "title-last.txt");
    private readonly EditorSession session; private readonly Func<Task<string?>> play;
    private readonly MusicBox music = new(); private readonly ContentControl side = new() { Margin = new Thickness(0, 34, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly StackPanel menu = new(); private readonly TextBlock note = Words("", 21, Color.FromRgb(214, 190, 146));
    private readonly Button first; private bool busy, leaving;
    /// <summary>The picture shown, for checks.</summary>
    public string? PictureId { get; }
    public string? Playing => music.Playing;

    /// <param name="play">Starts a new game; says what went wrong, or null.</param>
    public TitleScreen(EditorSession session, Func<Task<string?>> play)
    {
        this.session = session; this.play = play;
        Title = "Последняя Эпоха"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Background = Brushes.Black; UseLayoutRounding = true;
        var root = new Grid(); Content = root;
        string? last = null; try { last = File.Exists(Seen) ? File.ReadAllText(Seen) : null; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (TitleScreens.Next(TitleScreens.Read(TitleScreens.Root), last, Random.Shared) is { } picture)
        {
            try
            {
                var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.UriSource = new Uri(picture.File); image.EndInit(); image.Freeze();
                root.Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill, Viewbox = new Rect(0, picture.CutTop, 1, 1 - picture.CutTop - picture.CutBottom) };
                PictureId = picture.Id; Directory.CreateDirectory(Path.GetDirectoryName(Seen)!); File.WriteAllText(Seen, picture.Id);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException) { }
        }
        // The menu's side is darkened, so that the words are read over any picture.
        root.Children.Add(new Border { Background = new LinearGradientBrush(new GradientStopCollection { new(Color.FromArgb(205, 6, 6, 9), 0), new(Color.FromArgb(120, 6, 6, 9), .24), new(Color.FromArgb(0, 6, 6, 9), .5) }, 0) });

        first = Entry("Новая игра", () => _ = NewGame()); menu.Children.Add(first);
        menu.Children.Add(Entry("Сохранения", () => Page("Сохранения", Words("Сохранений пока нет.", 22, Color.FromRgb(226, 214, 190)))));
        menu.Children.Add(Entry("Настройки", () => Page("Настройки", Larger(EditorSettingsPanel.Volumes(session)))));
        menu.Children.Add(Entry("Выйти в редактор", Leave)); side.Content = menu;
        KeyboardNavigation.SetDirectionalNavigation(menu, KeyboardNavigationMode.Cycle);
        var column = new StackPanel { Margin = new Thickness(96, 128, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var name = Words("ПОСЛЕДНЯЯ\nЭПОХА", 74, Color.FromRgb(232, 196, 128)); name.FontWeight = FontWeights.Bold; name.LineHeight = 80; name.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        name.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Opacity = .8 };
        column.Children.Add(name); column.Children.Add(new Border { Height = 1.5, Width = 380, Background = new SolidColorBrush(Color.FromArgb(150, 214, 170, 96)), Margin = new Thickness(0, 14, 0, 14), HorizontalAlignment = HorizontalAlignment.Left });
        column.Children.Add(Words("Хроники сожжённого Ивандреса", 23, Color.FromRgb(196, 186, 168))); column.Children.Add(side); note.Margin = new Thickness(0, 26, 0, 0); note.MaxWidth = 620; column.Children.Add(note);
        // Laid out for a screen 1080 high and scaled with it.
        root.Children.Add(new Viewbox { Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left, Child = new Grid { Width = 1100, Height = 1080, Children = { column } } });

        void Loud() => music.Volume = session.MusicVolume; Loud(); session.VolumesChanged += Loud; Closed += (_, _) => session.VolumesChanged -= Loud;
        PreviewKeyDown += (_, e) => { if (e.Key != Key.Escape) return; e.Handled = true; if (side.Content != menu) Back(); else Leave(); };
        Opacity = 1; Loaded += (_, _) => { root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(1.2))); music.Go("title"); first.Focus(); };
    }
    private void Page(string heading, FrameworkElement what)
    {
        note.Text = ""; var page = new StackPanel { Width = 520 }; var top = Words(heading, 32, Color.FromRgb(232, 196, 128)); top.Margin = new Thickness(0, 0, 0, 18); page.Children.Add(top); page.Children.Add(what);
        var back = Entry("Назад", Back); back.Margin = new Thickness(0, 24, 0, 0); page.Children.Add(back); side.Content = page; back.Focus();
    }
    private void Back() { side.Content = menu; Dispatcher.BeginInvoke(() => first.Focus()); }
    private async Task NewGame()
    {
        if (busy || leaving) return;
        busy = true; menu.IsEnabled = false; note.Text = "Мир просыпается…";
        var wrong = await play(); busy = false;
        if (wrong is null) Leave(); else { menu.IsEnabled = true; note.Text = "Не получилось начать: " + wrong; first.Focus(); }
    }
    /// <summary>The picture and the tune fade away over what is behind them.</summary>
    private void Leave()
    {
        if (busy || leaving) return;
        leaving = true; music.Go(null); Owner?.Activate();
        // A window without transparency cannot fade itself: the picture goes dark and the window closes.
        var out1 = new DoubleAnimation(0, TimeSpan.FromSeconds(.6)); out1.Completed += (_, _) => Close(); ((UIElement)Content).BeginAnimation(OpacityProperty, out1);
    }
    private static TextBlock Words(string text, double size, Color ink) => new() { Text = text, FontFamily = new FontFamily("Georgia"), FontSize = size, Foreground = new SolidColorBrush(ink), TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left };
    private static FrameworkElement Larger(FrameworkElement what) { what.LayoutTransform = new ScaleTransform(1.6, 1.6); return what; }
    private static Button Entry(string text, Action act)
    {
        var button = new Button { Content = text, Template = Look, FontFamily = new FontFamily("Georgia"), FontSize = 29, Width = 360, Foreground = new SolidColorBrush(Color.FromRgb(226, 214, 190)), HorizontalAlignment = HorizontalAlignment.Left, FocusVisualStyle = null, Cursor = Cursors.Hand };
        button.Click += (_, _) => act(); button.MouseEnter += (_, _) => button.Focus(); return button;
    }
    /// <summary>The chosen line has a gold edge and a warm band, as the artist drew it; the mouse and the arrow keys choose alike.</summary>
    private static readonly ControlTemplate Look = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
          <Border x:Name="b" Padding="20,11,20,12" Margin="-22,0,0,6" BorderThickness="4,0,0,0" BorderBrush="Transparent" Background="Transparent"><ContentPresenter/></Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsFocused" Value="True"><Setter TargetName="b" Property="BorderBrush" Value="#E4B454"/><Setter TargetName="b" Property="Background" Value="#66 5A4020"/><Setter Property="Foreground" Value="#FFE9BE"/></Trigger>
            <Trigger Property="IsEnabled" Value="False"><Setter TargetName="b" Property="Opacity" Value="0.45"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """.Replace("#66 ", "#66"));
}
