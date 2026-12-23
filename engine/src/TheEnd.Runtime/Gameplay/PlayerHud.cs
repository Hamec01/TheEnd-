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
    /// <summary>Known: whether anything spends this resource yet. Nothing spends mana and stamina: their bars stand full and pale, with the hero's own numbers.</summary>
    public readonly record struct Bar(string Id, double Share, string Text, bool Known);
    public sealed record Button(string Id, string Icon, string Key, string Name, Box At);
    public sealed record Layout(double Scale, Box Panel, Box Portrait, IReadOnlyList<Box> Bars, IReadOnlyList<Button> Buttons);

    public const string Bag = "bag", Hero = "hero", Quests = "quests", Weapon = "weapon";

    /// <summary>Everything grows with the height of the window, so it reads alike on a small and a large screen.</summary>
    public static Layout For(double width, double height)
    {
        var s = Math.Clamp(Math.Min(height / 1000, width / 1100), .7, 2);
        Box At(double x, double y, double w, double h) => new(Math.Round(x * s), Math.Round(y * s), Math.Round(w * s), Math.Round(h * s));
        var bars = new List<Box>(); var y = 21.0;
        foreach (var tall in new[] { 25.0, 18, 18, 14 }) { bars.Add(At(122, y, 214, tall)); y += tall + 5; }
        return new(s, At(12, 12, 334, 108), At(20, 20, 92, 92), bars,
            [new(Bag, "🎒", "I", "Сумка и снаряжение", At(12, 126, 46, 46)), new(Hero, "💪", "C", "Характеристики", At(64, 126, 46, 46)), new(Quests, "📜", "J", "Задания", At(116, 126, 46, 46)), new(Weapon, "⚔", "Z", "Оружие", At(168, 126, 46, 46))]);
    }
    public static bool Covers(Layout layout, double x, double y) => layout.Panel.Has(x, y) || layout.Buttons.Any(b => b.At.Has(x, y));
    public static Button? ButtonAt(Layout layout, double x, double y) => layout.Buttons.FirstOrDefault(b => b.At.Has(x, y));

    public static IReadOnlyList<Bar> Bars(GameWorldState world)
    {
        var hero = world.Actors[0]; var (into, needed) = HeroRules.Progress(world.Xp); double mana = HeroRules.MaxMana(world.SpentPoints), stamina = HeroRules.MaxStamina(world.SpentPoints);
        return [new("hp", Math.Clamp(hero.Hp / Math.Max(1, hero.MaxHp), 0, 1), $"{Math.Ceiling(hero.Hp):0} / {hero.MaxHp:0}", true), new("mana", 1, $"{mana:0} / {mana:0}", false), new("stamina", 1, $"{stamina:0} / {stamina:0}", false),
            new("xp", needed == 0 ? 1 : into / (double)needed, needed == 0 ? "Высший уровень" : $"Опыт {into} / {needed}", true)];
    }
}
