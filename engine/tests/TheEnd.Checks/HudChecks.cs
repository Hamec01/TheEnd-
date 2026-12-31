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
        foreach (var (w, h) in new[] { (1024, 600), (1904, 993), (3840, 2160) })
        {
            var at = PlayerHud.For(w, h); var map = at.Map;
            check(map.X + map.Width <= w && map.X > at.Gold.X + at.Gold.Width && map.Y + map.Height < at.Bar.Y && PlayerHud.Covers(at, map.X + 5, map.Y + 5), $"small map: at {w}×{h} it stands whole in its corner, and a click on it does not send the hero walking");
        }
        // As the player likes it: larger, smaller, without the lower panels.
        try
        {
            foreach (var size in new[] { PlayerHud.Smallest, PlayerHud.Largest }) foreach (var (w, h) in new[] { (1024, 600), (1904, 993), (3840, 2160) })
            {
                PlayerHud.Liked = new(Size: size); var at = PlayerHud.For(w, h); var last = at.Buttons[^1].At;
                check(at.Bar.X >= 0 && at.Bar.X + at.Bar.Width <= w && at.Bar.Y + at.Bar.Height <= h && last.X + last.Width < at.Map.X && at.Map.Y + at.Map.Height < at.Quick[0].Y && last.Y + last.Height < at.Quick[0].Y, $"hud: at {w}×{h} and {size:0%} nothing lies over anything else");
            }
            PlayerHud.Liked = new(Bottom: false); var bare = PlayerHud.For(1904, 993); var shown = layout.Slots[3];
            check(PlayerHud.SlotAt(bare, shown.X + 5, shown.Y + 5) is null && !PlayerHud.Covers(bare, shown.X + 5, shown.Y + 5) && PlayerHud.Covers(bare, 100, 60) && PlayerHud.BottomTakes(1904, 993) == 0, "hud: hidden panels do not stop a click, the corner stays");
            PlayerHud.BottomNeeded = true; check(PlayerHud.SlotAt(PlayerHud.For(1904, 993), shown.X + 5, shown.Y + 5) == 3, "hud: with the skills open the hidden places are there again");
            PlayerHud.BottomNeeded = false; PlayerHud.Liked = new(); check(PlayerHud.BottomTakes(1904, 993) is > 80 and < 200 && new PlayerHud.Taste(true, 90, double.NaN).Sane() == new PlayerHud.Taste(true, PlayerHud.Largest, 0), "hud: the panels say how much of the picture they take; spoilt settings are mended");
        }
        finally { PlayerHud.Liked = new(); PlayerHud.BottomNeeded = false; }
        var box = new PlayerHud.Box(1000, 10, 200, 200); var centre = MiniMap.Place(box, 160, (500, 500), 500, 500, 9); var near = MiniMap.Place(box, 160, (500, 500), 540, 480, 9); var far = MiniMap.Place(box, 160, (500, 500), 5500, 500, 9);
        check(centre is { X: 1100, Y: 110, Inside: true } && Math.Abs(near.X - 1150) < 1e-6 && Math.Abs(near.Y - 85) < 1e-6 && near.Inside && far is { X: 1191, Y: 110, Inside: false }, "small map: the hero is in the middle, a place lies in its own direction, and what is beyond the edge waits at it");
        check(MiniMap.Zoomed(160, 1) < 160 && MiniMap.Zoomed(160, 100) == MiniMap.Nearest && MiniMap.Zoomed(160, -100) == MiniMap.Farthest && MiniMap.SignOf("main") == "!" && MiniMap.SignOf("side") == "?" && MiniMap.SignOf(null) == "?", "small map: the wheel has limits; the main story wears «!», a side task «?»");
        world.Actors[0] = world.Actors[0] with { Hp = world.Actors[0].MaxHp / 4 }; var bars = PlayerHud.Bars(world with { Xp = 130 });
        check(bars.Select(b => b.Id).SequenceEqual(["hp", "mana", "stamina", "xp"]) && Math.Abs(bars[0].Share - .25) < 1e-9 && Math.Abs(bars[3].Share - .15) < 1e-9 && bars[1].Text == "90 / 90" && bars[2].Text == "115 / 115" && HeroRules.LevelAt(130) == 2 && HeroRules.LevelAt(99) == 1,
            "hud: every bar shows the hero's own numbers; the second level asks for 200 more");
    }
}
