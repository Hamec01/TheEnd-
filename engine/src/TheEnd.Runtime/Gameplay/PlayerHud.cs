using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// The hero's corner of the screen: the portrait, four bars, and buttons under them. Where everything is and what it says; the window draws it
/// and asks here what a click has met, so a click on the corner never sends the hero walking under it.
/// </summary>
public static class PlayerHud
{
    public readonly record struct Box(double X, double Y, double Width, double Height)
    {
        public bool Has(double x, double y) => x >= X && y >= Y && x < X + Width && y < Y + Height;
    }
    /// <summary>Known: whether the rules have this resource yet. Mana and stamina do not: their bars stand full, without numbers.</summary>
    public readonly record struct Bar(string Id, double Share, string Text, bool Known);
    public sealed record Button(string Id, string Icon, string Key, string Name, Box At);
    public sealed record Layout(double Scale, Box Panel, Box Portrait, IReadOnlyList<Box> Bars, IReadOnlyList<Button> Buttons);

    public const string Bag = "bag", Quests = "quests", Weapon = "weapon";
    public const long XpPerLevel = 100;
    public static long LevelAt(long xp) => 1 + Math.Max(0, xp) / XpPerLevel;

    /// <summary>Everything grows with the height of the window, so it reads alike on a small and a large screen.</summary>
    public static Layout For(double width, double height)
    {
        var s = Math.Clamp(Math.Min(height / 1000, width / 1100), .7, 2);
        Box At(double x, double y, double w, double h) => new(Math.Round(x * s), Math.Round(y * s), Math.Round(w * s), Math.Round(h * s));
        var bars = new List<Box>(); var y = 21.0;
        foreach (var tall in new[] { 25.0, 18, 18, 14 }) { bars.Add(At(122, y, 214, tall)); y += tall + 5; }
        return new(s, At(12, 12, 334, 108), At(20, 20, 92, 92), bars,
            [new(Bag, "🎒", "I", "Сумка", At(12, 126, 46, 46)), new(Quests, "📜", "J", "Задания", At(64, 126, 46, 46)), new(Weapon, "⚔", "Z", "Оружие", At(116, 126, 46, 46))]);
    }
    public static bool Covers(Layout layout, double x, double y) => layout.Panel.Has(x, y) || layout.Buttons.Any(b => b.At.Has(x, y));
    public static Button? ButtonAt(Layout layout, double x, double y) => layout.Buttons.FirstOrDefault(b => b.At.Has(x, y));

    public static IReadOnlyList<Bar> Bars(GameWorldState world)
    {
        var hero = world.Actors[0]; var into = Math.Max(0, world.Xp) % XpPerLevel;
        return [new("hp", Math.Clamp(hero.Hp / Math.Max(1, hero.MaxHp), 0, 1), $"{Math.Ceiling(hero.Hp):0} / {hero.MaxHp:0}", true), new("mana", 1, "Мана", false), new("stamina", 1, "Стамина", false),
            new("xp", into / (double)XpPerLevel, $"Опыт {into} / {XpPerLevel}", true)];
    }
}
