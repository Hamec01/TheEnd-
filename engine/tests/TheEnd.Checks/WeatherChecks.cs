using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>The hour of the day, the rain that comes seldom and not for long, and the places it does not reach.</summary>
public static class WeatherChecks
{
    public static void Run(Action<bool, string> check)
    {
        double Bright(double hour) { var (r, g, b) = DayLight.At(hour); return r + g + b; }
        check(Bright(12) == 3 && Bright(0) < 1.7 && Bright(20) is > 1.7 and < 2.9 && DayLight.At(0) == DayLight.At(24) && DayLight.At(19.5) is var dusk && dusk.R > dusk.B && DayLight.At(1) is var night && night.B > night.R, "weather: noon is clear, evening is warm, night is blue and dark");
        var jump = 0.0; for (var h = 0.0; h < 24; h += .01) jump = Math.Max(jump, Math.Abs(Bright(h + .01) - Bright(h)));
        check(jump < .03 && Bright(0) > 1.3, "weather: the light changes without jumps and a night can be seen through");
        check(new long[] { 4, 5, 9, 10, 17, 18, 21, 22 }.Select(DayLight.Name).SequenceEqual(["ночь", "утро", "утро", "день", "день", "вечер", "вечер", "ночь"]), "weather: parts of the day have names");

        // The suns and the moon: there and back in a day, no jump while anything can be seen of it.
        var leap = 0.0; for (var h = 0.0; h < 24; h += .01) { SkyLight a = Suns.At(h), b = Suns.At(h + .01); leap = Math.Max(leap, Math.Max(Math.Abs(a.Strength - b.Strength), Math.Min(a.Strength, b.Strength) < .002 ? 0 : Math.Abs(a.Along - b.Along) * .3)); }
        check(leap < .01 && Suns.At(7).Along < -.7 && Math.Abs(Suns.At(9.75).Along) < .01 && Suns.At(13).Along > .9 && Suns.At(14).Along > .9 && Math.Abs(Suns.At(17.25).Along) < .01 && Suns.At(20).Along < -.7, $"suns: the shadow swings to the right and back without a jump ({leap:0.0000})");
        check((Suns.At(8).Name, Suns.At(16).Name, Suns.At(23).Name, Suns.At(3).Name) == ("Солариус", "Люминор", "Аргентия", "Аргентия") && Suns.At(12).Strength > Suns.At(1).Strength * 1.8 && Suns.At(1).Strength > .1 && Suns.At(12, 1).Strength < .1 && Suns.At(0) == Suns.At(24), "suns: Solarius, then Luminor, at night Argentia with a weaker shadow; rain takes them away");

        long longest = 0, raining = 0, showers = 0, periods = 400, gap = long.MaxValue;
        for (ulong seed = 1; seed <= 5; seed++)
        {
            long run = 0, dry = long.MaxValue / 2;
            for (long t = 0; t < RainSchedule.Period * periods; t += 10)
                if (RainSchedule.Falls(seed, t)) { if (run == 0) { showers++; gap = Math.Min(gap, dry); } run += 10; raining += 10; longest = Math.Max(longest, run); dry = 0; } else { run = 0; dry += 10; }
        }
        var share = raining / (double)(RainSchedule.Period * periods * 5);
        check(longest + RainSchedule.FadeOut <= 5 * 60 * 30 && share is > .04 and < .12 && showers < periods * 5, $"weather: no rain lasts over five minutes, it rains {share * 100:0.0}% of the time (longest {longest / 1800.0:0.0} min)");
        check(Enumerable.Range(0, 200000).All(t => RainSchedule.Falls(7, t * 13L) == RainSchedule.Falls(7, t * 13L)) && Enumerable.Range(0, 40).Any(p => RainSchedule.Falls(7, p * RainSchedule.Period + 20000) != RainSchedule.Falls(8, p * RainSchedule.Period + 20000)), "weather: the same game has the same rains, another game has others");

        var root = Path.Combine(Path.GetTempPath(), "theend-weather-" + Guid.NewGuid().ToString("N"));
        try
        {
            var made = new ProjectRepository(root).Create(new() { Name = "Weather", Width = 100, Depth = 100 }).Project;
            WorldPlacement Thing(string id, double x, double z, PhysicsComponent physics, double rotation = 0) => new() { Id = id, AssetId = "none", SpaceId = made.Spaces[0].Id, Kind = "object", X = x, Z = z, Width = 6, Height = 5, Rotation = rotation, Visible = true, Locked = false, Overrides = new() { Physics = physics } };
            var awning = WorldLaw.Preset("roof", 6, 5)!;
            var project = made with
            {
                Placements = [Thing("awning", 30, 30, awning), Thing("turned", 60, 30, awning with { OffsetX = 0 }, 90), Thing("house", 30, 60, WorldLaw.Preset("foundation", 6, 5)!)],
                Zones = [new() { Id = "cave", Name = "Пещера", Type = "dungeon", Shape = "polygon", X = 80, Z = 80, Indoor = true, Points = [new() { X = 70, Z = 70 }, new() { X = 90, Z = 70 }, new() { X = 80, Z = 90 }] }],
                TerrainStrokes = [new() { Id = "s", SpaceId = made.Spaces[0].Id, Material = "snow", Radius = 6, Points = [new() { X = 10, Z = 90 }] }]
            };
            var world = new GameWorld(project); var (fx, fz) = WorldLaw.FootprintCenter("object", 30, 30, 5, awning);
            check(world.ShelterAt(fx, fz) == Shelter.Roof && world.ShelterAt(fx + 2.5, fz) == Shelter.Roof && world.ShelterAt(fx + 3, fz) == Shelter.Open && world.CanStand(fx, fz), "weather: one can stand under an awning, and only its own floor is covered");
            var (tx, tz) = WorldLaw.FootprintCenter("object", 60, 30, 5, awning, 90);
            check(world.ShelterAt(tx, tz + 2.5) == Shelter.Roof && world.ShelterAt(tx + 2.5, tz) == Shelter.Open, "weather: a turned awning covers a turned floor");
            check(world.ShelterAt(80, 75) == Shelter.Inside && world.ShelterAt(71, 88) == Shelter.Open && world.ShelterAt(30, 62) == Shelter.Open, "weather: a cave is inside by its drawn shape, a house without the mark is no roof");
            void Steps(GameWorld w, int n) { for (var i = 0; i < n; i++) w.Step(); }
            world.Input(new() { Type = "setWeather", TargetId = "rain" }); Steps(world, 400);
            check(world.Rain == 1 && world.Wetness > .1 && world.RainsOn(50, 50) && !world.RainsOn(fx, fz) && !world.RainsOn(80, 75) && !world.RainsOn(10, 90), "weather: drops reach the open ground, not a roof, not a cave, not the snow");
            var saved = world.State(); var again = GameWorld.Restore(project, ContractJson.Read<GameWorldState>(ContractJson.Write(saved)), world.Tick);
            check(again.Rain == world.Rain && again.Wetness == world.Wetness && again.State().WeatherOrder == "rain", "weather: a save in the rain opens in the rain");
            Steps(again, 12000); check(again.Rain == 1, "weather: a rain ordered by a quest may last longer than five minutes");
            again.Input(new() { Type = "setWeather", TargetId = "clear" }); Steps(again, 3000);
            check(again.Rain == 0 && again.Wetness == 0 && again.State() is { Rain: null, Wetness: null }, "weather: after the rain the ground dries");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
