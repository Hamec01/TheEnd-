using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>Water: the hero drinks two or three times and has had enough; the people of a village go to it by themselves.</summary>
static class WaterChecks
{
    static ProjectDocument Village(params (string Id, string Look, double X, double Z)[] waters)
    {
        var p = StoreChecks.World(); var solid = new PhysicsComponent { Shape = "circle", Solid = true, Width = 1, Depth = 1, Radius = .5 };
        return p with
        {
            Prefabs = [.. p.Prefabs, .. waters.Select(w => w.Look).Distinct().Select(l => new PrefabDefinition { Id = "prefab-lib-" + l, Name = l, Kind = "object", Components = new() { Graphics = new() { AssetId = "house", DefaultClip = "", Autoplay = false }, Physics = solid } })],
            Placements = [.. p.Placements, .. waters.Select(w => new WorldPlacement { Id = w.Id, AssetId = "house", PrefabId = "prefab-lib-" + w.Look, SpaceId = "world-main", X = w.X, Z = w.Z, Width = 1.5, Height = 2, Rotation = 0, Kind = "object" })]
        };
    }
    static bool Until(GameWorld w, double seconds, Func<GameWorldState, bool> done) { for (var i = 0; i < seconds * 30; i++) { w.Step(); if (i % 3 == 0 && done(w.State())) return true; } return false; }
    static void Sip(GameWorld w, string id) { w.Input(new() { Type = "drinkThing", TargetId = id }); w.Step(); Until(w, 12, s => s.Actors[0].Order == "none"); }

    public static void Run(Action<bool, string> check)
    {
        check(new[] { "market_v1_water_jar", "village_v1_rain_barrel", "village_v1_well_pavilion" }.All(i => Things.Of("lib-" + i) is { Water: true }) && Things.Of("matter_v1_barrel") is { Water: false }, "water: one drinks from the jar, the well and the rain barrel, not from any barrel");
        var p = Village(("jar", "market_v1_water_jar", 60, 116), ("well", "village_v1_well_pavilion", 66, 116)); var night = StoreChecks.AtHour(p, 22);
        GameWorld Hero(Func<GameWorldState, GameWorldState>? more = null) => StoreChecks.Hero(p, night, 57, 118, more);
        var w = Hero(s => s with { Mana = 5, Actors = [.. s.Actors.Select(a => a.Id == s.PlayerId ? a with { Hp = 20 } : a)] }); var before = w.State(); check(before.Mana is >= 5 and < 5.1 && w.MaxMana > 40, "water: mana that is missing is kept in the save");
        w.Input(new() { Type = "drinkThing", TargetId = "jar" }); var pose = Until(w, 12, s => s.Actors[0].Work == GameWorld.Drinks && s.Actors[0].WorkShare > .3); Until(w, 5, s => s.Actors[0].Order == "none"); var once = w.State();
        check(pose && once.Actors[0].Work is null && Math.Abs(once.Actors[0].Hp - 20 - GameWorld.DrinkHp) < 1e-6 && once.Mana!.Value - 5 - GameWorld.DrinkMana is >= 0 and < 2.5, $"water: a drink gives a little health and mana ({once.Actors[0].Hp}, {once.Mana})");
        var limits = new HashSet<int>(); var words = new HashSet<string>();
        for (var from = 0; from < 14; from++)
        {
            var one = Hero(s => s with { Actors = [.. s.Actors.Select(a => a.Id == s.PlayerId ? a with { Hp = 10 } : a)] }); for (var i = 0; i < from * 7; i++) one.Step();
            for (var i = 0; i < 6; i++) Sip(one, i % 2 == 0 ? "jar" : "well"); var end = one.State(); limits.Add((int)Math.Round((end.Actors[0].Hp - 10) / GameWorld.DrinkHp)); var said = end.Log.Where(e => e.Kind == "look").Select(e => e.Text).ToList(); foreach (var word in said) words.Add(word);
            if (said.Zip(said.Skip(1)).Any(t => t.First == t.Second)) check(false, "water: the same refusal twice running");
        }
        check(limits.SetEquals([2, 3]) && words.Count >= 4 && words.All(GameWorld.Enough.Contains), $"water: two or three drinks, then a word of refusal ({string.Join(",", limits)}; {words.Count} different)");
        w = Hero(); for (var i = 0; i < 4; i++) Sip(w, "jar"); w = GameWorld.Restore(p, w.State(), w.Tick, 3); var hurt = w.State(); Sip(w, "well"); check(w.State().Water?.Count == hurt.Water?.Count, "water: a loaded save remembers that the hero is full");
        for (var i = 0; i < GameWorld.FullHours * GameWorld.TicksPerHour; i++) w.Step(); Sip(w, "well"); check(w.State().Water?.Count == 1, "water: after a while one can drink again");
        w = Hero(); w.Input(new() { Type = "drinkThing", TargetId = "jar" }); Until(w, 12, s => s.Actors[0].Work == GameWorld.Drinks); w.Input(new() { Type = "moveTo", X = 55, Z = 122 }); w.Step(); w.Step(); check(w.State().Actors[0].Work is null && w.State().Water is null, "water: walking away leaves the drink");
        w = Hero(); w.Input(new() { Type = "drinkThing", TargetId = "oven" }); w.Step(); check(w.State().Actors[0].Order == "none", "water: there is nothing to drink in an oven");

        // Two days of a village: everybody goes to the water, not by crowds, and the rest of their life goes on.
        var town = Village(("well", "village_v1_well_pavilion", 60, 106), ("barrel", "village_v1_rain_barrel", 74, 104)); var life = new GameWorld(town, 3); life.Step(); life.Step(); var trips = new Dictionary<string, int>(); var drinking = new HashSet<string>(); var crowd = 0; double thirst = 0, far = 0;
        for (var i = 0; i < 48 * GameWorld.TicksPerHour; i++)
        {
            life.Step(); if (i % 15 != 0) continue; var s = life.State(); var now = s.Actors.Where(a => a.Work == GameWorld.Drinks && a.Id != s.PlayerId).ToList(); crowd = Math.Max(crowd, now.Count);
            foreach (var a in now) { if (drinking.Add(a.Id)) trips[a.Id] = trips.GetValueOrDefault(a.Id) + 1; far = Math.Max(far, Math.Min(Math.Sqrt(Math.Pow(a.X - 60, 2) + Math.Pow(a.Z - 106, 2)), Math.Sqrt(Math.Pow(a.X - 74, 2) + Math.Pow(a.Z - 104, 2)))); }
            drinking.RemoveWhere(id => now.All(a => a.Id != id)); if (i > 24 * GameWorld.TicksPerHour) thirst = Math.Max(thirst, s.NpcSocialStates.Where(n => n.CurrentGoal == GameWorld.VillageLife && n.Alive).Max(n => n.Needs.Thirst ?? 0));
        }
        var people = life.State().NpcSocialStates.Where(n => n.CurrentGoal == GameWorld.VillageLife).ToList();
        check(people.Count == 8 && people.All(n => trips.GetValueOrDefault(n.NpcId) is >= 2 and <= 14) && far < 4.5 && crowd < 6, $"water: everybody of the village goes to drink ({string.Join(" ", people.Select(n => $"{n.CurrentRole}:{trips.GetValueOrDefault(n.NpcId)}"))}; {crowd} at once, {far:0.0} m)");
        check(thirst < 100, $"water: nobody is parched ({thirst:0})");
        check(life.State().Beds.Any(b => b.Stage != GameWorld.Bare) && people.Any(n => n.Stock.Any(x => x.Quantity > 0)), "water: the fields and the trade go on");
        var dry = new GameWorld(StoreChecks.World(), 3); for (var i = 0; i < 12 * GameWorld.TicksPerHour; i++) dry.Step(); check(dry.State().Actors.All(a => a.Work != GameWorld.Drinks), "water: without water nobody looks for it");
    }
}
