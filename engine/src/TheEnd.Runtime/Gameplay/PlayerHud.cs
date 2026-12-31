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
    /// <summary>Known: whether anything spends this resource yet. Nothing spends mana: its bar stands full and pale, with the hero's own number.</summary>
    public readonly record struct Bar(string Id, double Share, string Text, bool Known);
    public sealed record Button(string Id, string Icon, string Key, string Name, Box At);
    public sealed record Layout(double Scale, Box Panel, Box Portrait, IReadOnlyList<Box> Bars, IReadOnlyList<Button> Buttons)
    {
        /// <summary>The bar of skills at the bottom, in the middle, and its places.</summary>
        public required Box Bar { get; init; }
        public required IReadOnlyList<Box> Slots { get; init; }
        /// <summary>The row over it: things at hand (keys 1 to 0), and apart from them the second set of weapons.</summary>
        public required IReadOnlyList<Box> Quick { get; init; }
        public required Box Swap { get; init; }
        /// <summary>The purse, beside the portrait's panel.</summary>
        public required Box Gold { get; init; }
        /// <summary>The small map, in the upper right corner.</summary>
        public required Box Map { get; init; }
    }

    public const string Bag = "bag", Hero = "hero", Quests = "quests", Skills = "skills", Trades = "trades", Weapon = "weapon", Wait = "wait", Cheats = "cheats", Horse = "horse", Options = "options";

    /// <summary>How the player likes the panels: whether the skills and the things at hand are shown, how large all of it is (1 is usual) and how much of the world is seen through (0 to <see cref="Clearest"/>).</summary>
    public sealed record Taste(bool Bottom = true, double Size = 1, double Clear = 0)
    {
        public Taste Sane() => this with { Size = double.IsFinite(Size) ? Math.Clamp(Size, Smallest, Largest) : 1, Clear = double.IsFinite(Clear) ? Math.Clamp(Clear, 0, Clearest) : 0 };
    }
    public const double Smallest = .6, Largest = 1.4, Clearest = .85;
    public static Taste Liked { get; set; } = new();
    /// <summary>While the bag or the skills are open the places at the bottom are needed, hidden or not.</summary>
    public static bool BottomNeeded { get; set; }

    /// <summary>Everything grows with the height of the window, so it reads alike on a small and a large screen.</summary>
    public static Layout For(double width, double height)
    {
        var s = Math.Clamp(Math.Min(height / 1000, width / 1100), .7, 2) * Liked.Size;
        Box At(double x, double y, double w, double h) => new(Math.Round(x * s), Math.Round(y * s), Math.Round(w * s), Math.Round(h * s));
        var bars = new List<Box>(); var y = 21.0;
        foreach (var tall in new[] { 25.0, 18, 18, 14 }) { bars.Add(At(122, y, 214, tall)); y += tall + 5; }
        // The bar never grows wider than the window.
        double cell = Math.Round(Math.Min(54 * s, (width - 24) / (SkillRules.Slots * 1.1 + .3))), gap = Math.Round(cell * .1), wide = SkillRules.Slots * (cell + gap) + gap, left = Math.Round((width - wide) / 2), top = Math.Round(height - cell - 2 * gap - 10 * s);
        if (!Liked.Bottom && !BottomNeeded) top += height * 2; // out of the window, where neither the eye nor a click finds it
        double small = Math.Round((wide - 13 * gap) / (GameWorld.QuickPlaces + 1)), row = top - small - Math.Round(6 * s);
        return new(s, At(12, 12, 334, 108), At(20, 20, 92, 92), bars,
            [new(Bag, "🎒", "I", "Сумка и снаряжение", At(12, 126, 46, 46)), new(Hero, "💪", "C", "Характеристики", At(64, 126, 46, 46)), new(Quests, "📜", "J", "Задания", At(116, 126, 46, 46)), new(Skills, "✨", "K", "Умения и навыки", At(168, 126, 46, 46)), new(Weapon, "⚔", "Z", "Оружие", At(220, 126, 46, 46)), new(Wait, "⏳", "T", "Ждать", At(272, 126, 46, 46)), new(Cheats, "🧪", "Y", "Читы для проверки", At(324, 126, 46, 46)), new(Horse, "🐎", "H", "Лошадь и седельные сумки", At(376, 126, 46, 46)), new(Options, "⚙", "O", "Настройки", At(428, 126, 46, 46))])
        { Bar = new(left, top, wide, cell + 2 * gap), Slots = [.. Enumerable.Range(0, SkillRules.Slots).Select(i => new Box(left + gap + i * (cell + gap), top + gap, cell, cell))],
            Quick = [.. Enumerable.Range(0, GameWorld.QuickPlaces).Select(i => new Box(left + i * (small + gap), row, small, small))], Swap = new(left + wide - small, row, small, small), Gold = At(354, 12, 124, 36), Map = new(width - Math.Round(210 * s) - 12, 12, Math.Round(210 * s), Math.Round(210 * s)) };
    }
    public static bool Covers(Layout layout, double x, double y) => layout.Panel.Has(x, y) || layout.Bar.Has(x, y) || layout.Gold.Has(x, y) || layout.Map.Has(x, y) || layout.Swap.Has(x, y) || QuickAt(layout, x, y) is not null || layout.Buttons.Any(b => b.At.Has(x, y));
    /// <summary>How many pixels at the bottom of the window the panels take from the world.</summary>
    public static double BottomTakes(double width, double height) => Liked.Bottom ? Math.Max(0, height - For(width, height).Quick[0].Y + 6) : 0;
    public static int? SlotAt(Layout layout, double x, double y) { for (var i = 0; i < layout.Slots.Count; i++) if (layout.Slots[i].Has(x, y)) return i; return null; }
    public static int? QuickAt(Layout layout, double x, double y) { for (var i = 0; i < layout.Quick.Count; i++) if (layout.Quick[i].Has(x, y)) return i; return null; }
    /// <summary>The key of a quick place: 1 to 9 and 0.</summary>
    public static string QuickKey(int place) => ((place + 1) % 10).ToString();
    public static Button? ButtonAt(Layout layout, double x, double y) => layout.Buttons.FirstOrDefault(b => b.At.Has(x, y));

    public static IReadOnlyList<Bar> Bars(GameWorldState world)
    {
        var hero = world.Actors[0]; var (into, needed) = HeroRules.Progress(world.Xp); double mana = world.MaxMana ?? HeroRules.MaxMana(world.SpentPoints), stamina = HeroRules.MaxStamina(world.SpentPoints);
        return [new("hp", Math.Clamp(hero.Hp / Math.Max(1, hero.MaxHp), 0, 1), $"{Math.Ceiling(hero.Hp):0} / {hero.MaxHp:0}", true), new("mana", Math.Clamp((world.Mana ?? mana) / mana, 0, 1), $"{Math.Floor(world.Mana ?? mana):0} / {mana:0}", false), new("stamina", Math.Clamp((world.Stamina ?? stamina) / stamina, 0, 1), $"{Math.Floor(world.Stamina ?? stamina):0} / {stamina:0}", true),
            new("xp", needed == 0 ? 1 : into / (double)needed, needed == 0 ? "Высший уровень" : $"Опыт {into} / {needed}", true)];
    }
}
