using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;

namespace TheEnd.EditorHost;

/// <summary>The sheet of trades: those the hero has begun on the left, the levels and the skills of the one looked at on the right.</summary>
public sealed partial class PlayerWindows
{
    private string? craftId, craftSkill; private static readonly Dictionary<string, BitmapSource?> craftSheets = [];
    private static string CraftsShown(GameWorldState now) => string.Join(",", now.Crafts.Select(c => c.Id + c.Xp));

    private void BuildTrades(GameWorldState now)
    {
        // Only the tree scrolls: what the chosen skill does stays in sight.
        bagScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = Math.Max(180, map.ActualHeight - 500), Margin = new Thickness(0, 6, 0, 0) };
        body.Children.Add(TradesSheet(now, craftId, craftSkill, (craft, skill) => { (craftId, craftSkill) = (craft, skill); Again(); }, bagScroll));
    }

    /// <summary>Apart from the window, so that a check can draw it without a game running.</summary>
    internal static FrameworkElement TradesSheet(GameWorldState now, string? craftId, string? skillId, Action<string, string?> look, ScrollViewer tree)
    {
        var begun = now.Crafts.Where(c => Crafts.Of(c.Id) is not null).ToList();
        if (begun.Count == 0) return Note("Вы пока не учитесь ни одному ремеслу. Найдите мастера и возьмите его задание.");
        var state = begun.FirstOrDefault(c => c.Id == craftId) ?? begun[0]; var craft = Crafts.Of(state.Id)!; var level = HeroRules.LevelAt(state.Xp);
        var whole = new DockPanel(); var list = new StackPanel { Width = 140, Margin = new Thickness(0, 0, 14, 0) }; DockPanel.SetDock(list, Dock.Left); whole.Children.Add(list);
        foreach (var one in begun)
        {
            var button = Ui.Button($"{Crafts.Of(one.Id)!.Name} · {HeroRules.LevelAt(one.Xp)}", () => look(one.Id, null)); button.Padding = new Thickness(10, 8, 10, 8); button.Margin = new Thickness(0, 0, 0, 4); button.HorizontalContentAlignment = HorizontalAlignment.Left;
            if (one.Id == state.Id) { button.Background = Ui.Selected; button.BorderBrush = Ui.Accent; } list.Children.Add(button);
        }
        var side = new StackPanel(); whole.Children.Add(side); var (into, needed) = HeroRules.Progress(state.Xp);
        side.Children.Add(Heading($"{craft.Name}, уровень {level}", $"Очки ремесла: {Crafts.PointsAt(state.Xp)}"));
        side.Children.Add(new ProgressBar { Height = 8, Minimum = 0, Maximum = Math.Max(1, needed), Value = needed == 0 ? 1 : into, Foreground = Ui.Accent, Background = Ui.Field, BorderThickness = new Thickness(0), Margin = new Thickness(0, 6, 0, 2) });
        side.Children.Add(new TextBlock { Text = needed == 0 ? "Последний уровень" : $"Опыт {into} из {needed}", FontSize = 11, Foreground = Ui.Muted });
        var chosen = craft.Branches.SelectMany(b => b.Skills).FirstOrDefault(s => s.Id == skillId) ?? craft.Branches[0].Skills[0]; side.Children.Add(About(craft, chosen, level));
        var rows = new StackPanel(); tree.Content = rows; side.Children.Add(tree);
        foreach (var branch in craft.Branches)
        {
            var name = Heading(branch.Name, ""); name.Margin = new Thickness(0, 10, 0, 4); rows.Children.Add(name); var row = new WrapPanel(); rows.Children.Add(row);
            foreach (var skill in branch.Skills) row.Children.Add(Tile(craft, skill, level, skill == chosen, () => look(craft.Id, skill.Id)));
        }
        return whole;
    }
    private static FrameworkElement About(Craft craft, CraftSkill skill, long level)
    {
        var row = new DockPanel(); var face = CraftFace(craft, skill, 64); face.Margin = new Thickness(0, 0, 10, 0); DockPanel.SetDock(face, Dock.Left); row.Children.Add(face); var words = new StackPanel(); row.Children.Add(words);
        words.Children.Add(new TextBlock { Text = skill.Name, FontWeight = FontWeights.SemiBold, Foreground = Ui.Accent }); words.Children.Add(new TextBlock { Text = skill.About, Foreground = Ui.Text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) });
        words.Children.Add(new TextBlock { Text = $"Уровень ремесла {skill.Level} · очков: {skill.Cost}", FontSize = 11, Foreground = level >= skill.Level ? Ui.Muted : Ui.Bad });
        if (!skill.Works) words.Children.Add(new TextBlock { Text = "Ещё не действует: изучить нельзя, очки не пропадут.", FontSize = 11, Foreground = Ui.Muted, TextWrapping = TextWrapping.Wrap });
        return new Border { Child = row, Padding = new Thickness(8), Margin = new Thickness(0, 8, 0, 0), MinHeight = 84, CornerRadius = new CornerRadius(4), BorderBrush = Ui.Border, BorderThickness = new Thickness(1) };
    }
    private static FrameworkElement Tile(Craft craft, CraftSkill skill, long level, bool chosen, Action look)
    {
        var column = new StackPanel(); var face = CraftFace(craft, skill, 56); face.HorizontalAlignment = HorizontalAlignment.Center; face.Opacity = skill.Works ? 1 : .55; column.Children.Add(face);
        column.Children.Add(new TextBlock { Text = skill.Name, FontSize = 11, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Height = 30, Foreground = skill.Works ? Ui.Text : Ui.Muted, Margin = new Thickness(0, 4, 0, 0) });
        column.Children.Add(new TextBlock { Text = $"с {skill.Level} уровня", FontSize = 10, TextAlignment = TextAlignment.Center, Foreground = level >= skill.Level ? Ui.Muted : Ui.Bad });
        var tile = Ui.Button("", look); tile.Content = column; tile.Width = 118; tile.Padding = new Thickness(4, 6, 4, 6); tile.Margin = new Thickness(0, 0, 6, 6); tile.Background = chosen ? Ui.Selected : Brushes.Transparent; tile.BorderBrush = chosen ? Ui.Accent : Ui.Border;
        System.Windows.Automation.AutomationProperties.SetName(tile, skill.Name); return tile;
    }
    private static FrameworkElement CraftFace(Craft craft, CraftSkill skill, double size)
    {
        var box = new Border { Width = size, Height = size, Background = Ui.Field, CornerRadius = new CornerRadius(4) }; if (CraftSheet(craft) is not { } sheet) return box;
        var part = new CroppedBitmap(sheet, new Int32Rect(skill.Icon % Craft.IconsInRow * Craft.IconSize, skill.Icon / Craft.IconsInRow * Craft.IconSize, Craft.IconSize, Craft.IconSize));
        box.Child = new Image { Source = skill.Works ? part : new FormatConvertedBitmap(part, PixelFormats.Gray8, null, 0), Stretch = Stretch.Uniform }; return box;
    }
    private static BitmapSource? CraftSheet(Craft craft)
    {
        if (craftSheets.TryGetValue(craft.Id, out var ready)) return ready; BitmapImage? sheet = null;
        if (craft.Icons is { } file)
            try { sheet = new BitmapImage(); sheet.BeginInit(); sheet.CacheOption = BitmapCacheOption.OnLoad; sheet.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; sheet.UriSource = new Uri(file); sheet.EndInit(); sheet.Freeze(); }
            catch (Exception error) when (error is System.IO.IOException or NotSupportedException or UnauthorizedAccessException) { sheet = null; }
        return craftSheets[craft.Id] = sheet;
    }
}
