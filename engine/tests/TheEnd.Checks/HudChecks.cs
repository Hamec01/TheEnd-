using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;

/// <summary>The hero's corner of the screen.</summary>
static class HudChecks
{
    public static void Run(GameWorldState world, Action<bool, string> check)
    {
        foreach (var (w, h) in new[] { (1024, 600), (1904, 993), (3840, 2160) })
        {
            var at = PlayerHud.For(w, h); var inside = at.Bars.Append(at.Portrait).All(b => b.X >= at.Panel.X && b.Y >= at.Panel.Y && b.X + b.Width <= at.Panel.X + at.Panel.Width && b.Y + b.Height <= at.Panel.Y + at.Panel.Height);
            var apart = at.Bars.Zip(at.Bars.Skip(1)).All(p => p.First.Y + p.First.Height <= p.Second.Y) && at.Buttons.All(b => b.At.Y >= at.Panel.Y + at.Panel.Height) && at.Buttons.Zip(at.Buttons.Skip(1)).All(p => p.First.At.X + p.First.At.Width <= p.Second.At.X);
            check(inside && apart && at.Panel.Width < w * .4, $"hud: at {w}×{h} the corner holds together and leaves the map free");
        }
        var layout = PlayerHud.For(1904, 993); var bag = layout.Buttons.Single(b => b.Id == PlayerHud.Bag).At;
        check(PlayerHud.ButtonAt(layout, bag.X + 5, bag.Y + 5)?.Id == PlayerHud.Bag && PlayerHud.Covers(layout, 100, 60) && !PlayerHud.Covers(layout, 900, 500), "hud: a click meets the button under it, the corner stops it, the map beyond is free");
        world.Actors[0] = world.Actors[0] with { Hp = world.Actors[0].MaxHp / 4 }; var bars = PlayerHud.Bars(world with { Xp = 130 });
        check(bars.Select(b => b.Id).SequenceEqual(["hp", "mana", "stamina", "xp"]) && Math.Abs(bars[0].Share - .25) < 1e-9 && Math.Abs(bars[3].Share - .15) < 1e-9 && bars[1].Text == "90 / 90" && bars[2].Text == "115 / 115" && HeroRules.LevelAt(130) == 2 && HeroRules.LevelAt(99) == 1,
            "hud: every bar shows the hero's own numbers; the second level asks for 200 more");
    }
}
