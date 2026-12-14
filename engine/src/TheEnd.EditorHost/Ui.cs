using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace TheEnd.EditorHost;

/// <summary>Dark editor theme and small builders so panels stay readable without XAML.</summary>
public static class Ui
{
    public static readonly Brush Background = Freeze(new SolidColorBrush(Color.FromRgb(30, 30, 33)));
    public static readonly Brush Panel = Freeze(new SolidColorBrush(Color.FromRgb(37, 37, 41)));
    public static readonly Brush Field = Freeze(new SolidColorBrush(Color.FromRgb(24, 24, 27)));
    public static readonly Brush Border = Freeze(new SolidColorBrush(Color.FromRgb(62, 62, 68)));
    public static readonly Brush Text = Freeze(new SolidColorBrush(Color.FromRgb(225, 225, 228)));
    public static readonly Brush Muted = Freeze(new SolidColorBrush(Color.FromRgb(150, 150, 158)));
    public static readonly Brush Accent = Freeze(new SolidColorBrush(Color.FromRgb(228, 180, 84)));
    public static readonly Brush Selected = Freeze(new SolidColorBrush(Color.FromRgb(70, 56, 30)));
    public static readonly Brush Good = Freeze(new SolidColorBrush(Color.FromRgb(74, 222, 128)));
    public static readonly Brush Bad = Freeze(new SolidColorBrush(Color.FromRgb(248, 113, 113)));
    private static Brush Freeze(SolidColorBrush brush) { brush.Freeze(); return brush; }

    /// <summary>Application-wide dark styles for standard controls.</summary>
    public static void Apply(Application app)
    {
        var r = app.Resources;
        r[SystemColors.WindowBrushKey] = Field; r[SystemColors.ControlBrushKey] = Panel; r[SystemColors.WindowTextBrushKey] = Text; r[SystemColors.ControlTextBrushKey] = Text;
        r[SystemColors.HighlightBrushKey] = Selected; r[SystemColors.HighlightTextBrushKey] = Text; r[SystemColors.InactiveSelectionHighlightBrushKey] = Selected;
        r[SystemColors.MenuBrushKey] = Panel; r[SystemColors.MenuBarBrushKey] = Panel; r[SystemColors.MenuTextBrushKey] = Text;
        Style Style<T>(params (DependencyProperty Property, object Value)[] setters)
        {
            var style = new Style(typeof(T));
            foreach (var (property, value) in setters) style.Setters.Add(new Setter(property, value));
            return style;
        }
        r[typeof(TextBlock)] = Style<TextBlock>((TextBlock.ForegroundProperty, Text));
        r[typeof(Label)] = Style<Label>((Control.ForegroundProperty, Text));
        r[typeof(CheckBox)] = Style<CheckBox>((Control.ForegroundProperty, Text), (FrameworkElement.MarginProperty, new Thickness(0, 3, 0, 3)));
        r[typeof(RadioButton)] = Style<RadioButton>((Control.ForegroundProperty, Text));
        r[typeof(TextBox)] = Style<TextBox>((Control.BackgroundProperty, Field), (Control.ForegroundProperty, Text), (Control.BorderBrushProperty, Border),
            (Control.PaddingProperty, new Thickness(4, 2, 4, 2)), (TextBox.CaretBrushProperty, Text));
        var button = Style<Button>((Control.BackgroundProperty, Field), (Control.ForegroundProperty, Text), (Control.BorderBrushProperty, Border),
            (Control.PaddingProperty, new Thickness(8, 3, 8, 3)), (FrameworkElement.MarginProperty, new Thickness(2)), (Control.TemplateProperty, FlatTemplate(typeof(Button))));
        r[typeof(Button)] = button;
        r[typeof(ToggleButton)] = Style<ToggleButton>((Control.BackgroundProperty, Field), (Control.ForegroundProperty, Text), (Control.BorderBrushProperty, Border),
            (Control.PaddingProperty, new Thickness(8, 3, 8, 3)), (FrameworkElement.MarginProperty, new Thickness(2)), (Control.TemplateProperty, FlatTemplate(typeof(ToggleButton))));
        // The system theme draws the closed combo box light whatever the colours say, so it gets its own dark template.
        r[typeof(ComboBox)] = Style<ComboBox>((Control.ForegroundProperty, Text), (Control.BackgroundProperty, Field), (Control.BorderBrushProperty, Border), (FrameworkElement.MarginProperty, new Thickness(0, 2, 0, 2)),
            (Control.TemplateProperty, System.Windows.Markup.XamlReader.Parse(ComboTemplate)));
        // An implicit style does not reach subclasses.
        r[typeof(RefCombo)] = new Style(typeof(RefCombo), (Style)r[typeof(ComboBox)]);
        r[typeof(ComboBoxItem)] = Style<ComboBoxItem>((Control.ForegroundProperty, Text), (Control.BackgroundProperty, Field));
        r[typeof(ListBox)] = Style<ListBox>((Control.BackgroundProperty, Background), (Control.ForegroundProperty, Text), (Control.BorderBrushProperty, Border));
        r[typeof(Menu)] = Style<Menu>((Control.BackgroundProperty, Panel), (Control.ForegroundProperty, Text));
        r[typeof(ToolBar)] = Style<ToolBar>((Control.BackgroundProperty, Panel), (Control.ForegroundProperty, Text));
        r[typeof(StatusBar)] = Style<StatusBar>((Control.BackgroundProperty, Panel), (Control.ForegroundProperty, Muted));
        r[typeof(GroupBox)] = Style<GroupBox>((Control.ForegroundProperty, Accent), (Control.BorderBrushProperty, Border), (FrameworkElement.MarginProperty, new Thickness(0, 6, 0, 0)), (Control.PaddingProperty, new Thickness(6)));
        r[typeof(Slider)] = Style<Slider>((FrameworkElement.MarginProperty, new Thickness(0, 2, 0, 2)));
        Menus(r);
    }

    /// <summary>
    /// Menus and context menus, the docking panels' own included. The system template paints a light highlight and light popups under our light text,
    /// so a hovered or opened item could not be read. Also put into the docking manager's resources: its theme would win there otherwise.
    /// </summary>
    public static void Menus(ResourceDictionary r)
    {
        var item = (Style)System.Windows.Markup.XamlReader.Parse(MenuItemStyle);
        r[typeof(MenuItem)] = item;
        var popup = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(ContextMenuTemplate);
        Style Context(Type type)
        {
            var style = new Style(type);
            style.Setters.Add(new Setter(Control.BackgroundProperty, Panel)); style.Setters.Add(new Setter(Control.ForegroundProperty, Text));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, Border)); style.Setters.Add(new Setter(Control.TemplateProperty, popup));
            style.Setters.Add(new Setter(ContextMenu.HasDropShadowProperty, false));
            // Items of a context menu are made by the menu: they take the item style from here, not from the window.
            style.Resources[typeof(MenuItem)] = item;
            return style;
        }
        r[typeof(ContextMenu)] = Context(typeof(ContextMenu));
        r[typeof(AvalonDock.Controls.ContextMenuEx)] = Context(typeof(AvalonDock.Controls.ContextMenuEx));
        var separator = new Style(typeof(Separator));
        var line = new FrameworkElementFactory(typeof(System.Windows.Controls.Border));
        line.SetValue(FrameworkElement.HeightProperty, 1.0); line.SetValue(FrameworkElement.MarginProperty, new Thickness(6, 3, 6, 3));
        line.SetValue(System.Windows.Controls.Border.BackgroundProperty, Border);
        separator.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate(typeof(Separator)) { VisualTree = line }));
        r[MenuItem.SeparatorStyleKey] = separator;
    }

    private const string ContextMenuTemplate = """
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="ContextMenu">
          <Border Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="1" Padding="2">
            <ItemsPresenter Grid.IsSharedSizeScope="True" KeyboardNavigation.DirectionalNavigation="Cycle"/>
          </Border>
        </ControlTemplate>
        """;

    private const string MenuItemStyle = """
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="MenuItem">
          <Setter Property="Foreground" Value="#E1E1E4"/>
          <Setter Property="Background" Value="Transparent"/>
          <Setter Property="Padding" Value="10,4,10,4"/>
          <Setter Property="Template">
            <Setter.Value>
              <ControlTemplate TargetType="MenuItem">
                <Border x:Name="Bd" Background="{TemplateBinding Background}" Padding="{TemplateBinding Padding}" SnapsToDevicePixels="True">
                  <Grid>
                    <Grid.ColumnDefinitions>
                      <ColumnDefinition Width="Auto" SharedSizeGroup="MenuCheck"/>
                      <ColumnDefinition Width="*"/>
                      <ColumnDefinition Width="Auto" SharedSizeGroup="MenuGesture"/>
                      <ColumnDefinition Width="Auto"/>
                    </Grid.ColumnDefinitions>
                    <TextBlock x:Name="Check" Text="&#x2713;" Foreground="#E4B454" Margin="0,0,6,0" Visibility="Collapsed" VerticalAlignment="Center"/>
                    <ContentPresenter Grid.Column="1" ContentSource="Header" RecognizesAccessKey="True" VerticalAlignment="Center"/>
                    <TextBlock x:Name="Gesture" Grid.Column="2" Text="{TemplateBinding InputGestureText}" Foreground="#96969E" Margin="24,0,0,0" VerticalAlignment="Center"/>
                    <TextBlock x:Name="Arrow" Grid.Column="3" Text="&#x25B8;" Margin="10,0,0,0" Visibility="Collapsed" VerticalAlignment="Center"/>
                    <Popup x:Name="PART_Popup" Placement="Bottom" IsOpen="{Binding IsSubmenuOpen, RelativeSource={RelativeSource TemplatedParent}}" AllowsTransparency="True" Focusable="False" PopupAnimation="None">
                      <Border Background="#252529" BorderBrush="#3E3E44" BorderThickness="1" Padding="2">
                        <ScrollViewer VerticalScrollBarVisibility="Auto" CanContentScroll="True">
                          <ItemsPresenter Grid.IsSharedSizeScope="True" KeyboardNavigation.DirectionalNavigation="Cycle" KeyboardNavigation.TabNavigation="Cycle"/>
                        </ScrollViewer>
                      </Border>
                    </Popup>
                  </Grid>
                </Border>
                <ControlTemplate.Triggers>
                  <Trigger Property="Role" Value="TopLevelHeader"><Setter Property="Padding" Value="8,3,8,3"/><Setter TargetName="Gesture" Property="Visibility" Value="Collapsed"/></Trigger>
                  <Trigger Property="Role" Value="TopLevelItem"><Setter Property="Padding" Value="8,3,8,3"/><Setter TargetName="Gesture" Property="Visibility" Value="Collapsed"/></Trigger>
                  <Trigger Property="Role" Value="SubmenuHeader"><Setter TargetName="Arrow" Property="Visibility" Value="Visible"/><Setter TargetName="PART_Popup" Property="Placement" Value="Right"/></Trigger>
                  <Trigger Property="IsChecked" Value="True"><Setter TargetName="Check" Property="Visibility" Value="Visible"/></Trigger>
                  <Trigger Property="IsHighlighted" Value="True"><Setter TargetName="Bd" Property="Background" Value="#46381E"/></Trigger>
                  <Trigger Property="IsSubmenuOpen" Value="True"><Setter TargetName="Bd" Property="Background" Value="#46381E"/></Trigger>
                  <Trigger Property="IsEnabled" Value="False"><Setter Property="Foreground" Value="#6E6E76"/></Trigger>
                </ControlTemplate.Triggers>
              </ControlTemplate>
            </Setter.Value>
          </Setter>
        </Style>
        """;

    private const string ComboTemplate = """
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ComboBox">
          <Grid>
            <ToggleButton x:Name="Toggle" Focusable="False" ClickMode="Press" IsChecked="{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}">
              <ToggleButton.Template>
                <ControlTemplate TargetType="ToggleButton">
                  <Border x:Name="Chrome" Background="{Binding Background, RelativeSource={RelativeSource AncestorType=ComboBox}}" BorderBrush="{Binding BorderBrush, RelativeSource={RelativeSource AncestorType=ComboBox}}" BorderThickness="1" CornerRadius="3">
                    <TextBlock Text="&#x25BE;" Foreground="{Binding Foreground, RelativeSource={RelativeSource AncestorType=ComboBox}}" HorizontalAlignment="Right" VerticalAlignment="Center" Margin="0,0,6,0"/>
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Chrome" Property="BorderBrush" Value="#E4B454"/></Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </ToggleButton.Template>
            </ToggleButton>
            <ContentPresenter IsHitTestVisible="False" Content="{TemplateBinding SelectionBoxItem}" ContentTemplate="{TemplateBinding SelectionBoxItemTemplate}" Margin="6,3,22,3" VerticalAlignment="Center" HorizontalAlignment="Left"/>
            <Popup IsOpen="{TemplateBinding IsDropDownOpen}" Placement="Bottom" AllowsTransparency="True" Focusable="False" PopupAnimation="None">
              <Border MinWidth="{TemplateBinding ActualWidth}" MaxHeight="{TemplateBinding MaxDropDownHeight}" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="1">
                <ScrollViewer SnapsToDevicePixels="True"><ItemsPresenter KeyboardNavigation.DirectionalNavigation="Contained"/></ScrollViewer>
              </Border>
            </Popup>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value=".45"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """;

    /// <summary>Flat dark button: hover, pressed, checked and disabled states without the light system chrome.</summary>
    private static ControlTemplate FlatTemplate(Type type)
    {
        var template = new ControlTemplate(type);
        var border = new FrameworkElementFactory(typeof(System.Windows.Controls.Border), "Chrome");
        border.SetValue(System.Windows.Controls.Border.CornerRadiusProperty, new CornerRadius(3));
        border.SetValue(System.Windows.Controls.Border.BorderThicknessProperty, new Thickness(1));
        border.SetBinding(System.Windows.Controls.Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        border.SetBinding(System.Windows.Controls.Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        border.SetBinding(System.Windows.Controls.Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(presenter);
        template.VisualTree = border;
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(System.Windows.Controls.Border.BorderBrushProperty, Accent, "Chrome"));
        var pressed = new Trigger { Property = type == typeof(Button) ? System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty : ToggleButton.IsCheckedProperty, Value = true };
        pressed.Setters.Add(new Setter(System.Windows.Controls.Border.BackgroundProperty, Selected, "Chrome"));
        pressed.Setters.Add(new Setter(System.Windows.Controls.Border.BorderBrushProperty, Accent, "Chrome"));
        var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty, .45));
        template.Triggers.Add(hover); template.Triggers.Add(pressed); template.Triggers.Add(disabled);
        return template;
    }
    public static TextBlock Label(string text, bool muted = false, double size = 12) =>
        new() { Text = text, Foreground = muted ? Muted : Text, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) };
    public static TextBlock Title(string text) => new() { Text = text, Foreground = Accent, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 2, 0, 6), TextWrapping = TextWrapping.Wrap };
    public static Button Button(string text, Action onClick, string? tooltip = null)
    {
        var button = new Button { Content = text, ToolTip = tooltip };
        button.Click += (_, _) => onClick(); return button;
    }
    public static WrapPanel Row(params UIElement[] children)
    {
        var row = new WrapPanel { Margin = new Thickness(0, 2, 0, 2) };
        foreach (var child in children) row.Children.Add(child);
        return row;
    }
    /// <summary>Label + numeric box in one line; reports finite values only.</summary>
    public static (FrameworkElement Element, TextBox Box) Number(string label, double value, double width = 70)
    {
        var box = new TextBox { Text = value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture), Width = width };
        System.Windows.Automation.AutomationProperties.SetName(box, label);
        var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
        var caption = Label(label); caption.Width = 120; caption.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(caption, Dock.Left); row.Children.Add(caption); row.Children.Add(box);
        return (row, box);
    }
    /// <summary>The number in a field. A field left as shown keeps the exact value: what is shown is rounded, and pressing "Apply" must not move anything.</summary>
    public static double Read(TextBox box, double fallback) => box.Text == fallback.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) ? fallback :
        double.TryParse(box.Text.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : fallback;
    public static (FrameworkElement Element, Slider Slider) SliderRow(string label, double min, double max, double value, string format, Action<double> changed)
    {
        var text = Label(""); text.Width = 54; text.TextAlignment = TextAlignment.Right;
        var slider = new Slider { Minimum = min, Maximum = max, Value = value, MinWidth = 120 };
        void Show() => text.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture, format, slider.Value);
        Show(); slider.ValueChanged += (_, _) => { Show(); changed(slider.Value); };
        var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
        var caption = Label(label); caption.Width = 120; DockPanel.SetDock(caption, Dock.Left); DockPanel.SetDock(text, Dock.Right);
        row.Children.Add(caption); row.Children.Add(text); row.Children.Add(slider);
        return (row, slider);
    }
    public static ScrollViewer Scroll(UIElement content) =>
        new() { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Background = Background, Padding = new Thickness(8) };
}
