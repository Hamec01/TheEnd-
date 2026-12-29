using System.Diagnostics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>A painted field: parted into beds, ploughed, sown, grown and mown by the people of the village, the sheaves at their doors; families by houses.</summary>
static class FieldChecks
{
    private const long Hour = GameWorld.TicksPerHour;
    private static readonly AttackProfile Fists = new() { Damage = 1, Range = 1.2, ArcDegrees = 100, WindupMs = 100, ActiveMs = 100, RecoveryMs = 100 };
    private static CharacterDefinition Man(string id, string role, string? social = null) => new() { Id = id, Name = id, Role = role, MaxHp = 100, Armor = 0, MoveSpeed = 3, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = Fists, SocialRole = social };
    private static AssetRef Picture(string id) => new() { Id = id, MediaType = "image/png", Sha256 = new('a', 64), Uri = "asset://sha256/" + new string('a', 64) };
    /// <summary>People at (60,100), a field to the right of them; houses, when asked: two small and a big one.</summary>
    private static ProjectDocument World(int men, int women, bool field = true, bool houses = false)
    {
        WorldPlacement House(string id, double x, double width, double height) => new() { Id = id, AssetId = "house", SpaceId = "world-main", X = x, Z = 85, Width = width, Height = height, Rotation = 0, Kind = "object" };
        return new()
        {
            SchemaVersion = 1, Id = "project-field", Name = "Поле", Revision = 1, Assets = [Picture("house")], Spaces = [new() { Id = "world-main", Width = 200, Depth = 200, ChunkSize = 64, ReferenceAssetId = null }], Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }],
            Skills = [], Items = [], Characters = [Man("hero", "player"), Man("man", "neutral", GameWorld.VillagerRole), Man("woman", "neutral", GameWorld.VillageWomanRole)],
            Placements = [new() { Id = "spawn", AssetId = "house", SpaceId = "world-main", X = 150, Z = 150, Width = 1, Height = 1, Rotation = 0, Kind = "spawn" }, .. houses ? new[] { House("small-a", 45, 9, 9), House("small-b", 60, 9, 9), House("big", 76, 14, 14) } : []],
            DoorShapes = [new() { PictureId = "asset:house", X = .4, Y = .7, Width = .15, Height = .3, Arch = "flat", Hinge = "left" }],
            TerrainStrokes = field ? [TerrainMaterials.Stroke("field", "world-main", TerrainMaterials.Field, 8, [new() { X = 72, Z = 104 }, new() { X = 82, Z = 104 }])] : [],
            Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = [] },
            Habitats = [new() { Id = "village", Name = "Деревня", Range = HabitatArea.Paint([], 60, 100, 14, false, 200, 200), Den = HabitatArea.Paint([], 60, 100, 4, false, 200, 200), Members = [new() { CharacterId = "man", Count = men }, new() { CharacterId = "woman", Count = women }] }]
        };
    }
    private static List<NpcSocialState> People(GameWorldState s) => [.. s.NpcSocialStates.Where(n => n.CurrentGoal == GameWorld.VillageLife)];
    private static long Sheaves(GameWorldState s) => People(s).Sum(n => n.Stock.Where(i => i.Id is GameWorld.SheafItem or GameWorld.StrawItem).Sum(i => i.Quantity)) + s.Actors.Sum(a => a.Load ?? 0);

    public static void Run(Action<bool, string> check)
    {
        var parts = new Action<Action<bool, string>>[] { Works, Homes, Yard, Kept, Rules, RoundTheWall }; var found = parts.Select(_ => new List<(bool, string)>()).ToArray();
        Parallel.For(0, parts.Length, i => parts[i]((ok, name) => found[i].Add((ok, name)))); foreach (var (ok, name) in found.SelectMany(f => f)) check(ok, name);
    }

    static void Works(Action<bool, string> check)
    {
        var w = new GameWorld(World(4, 4), 3); w.Step(); w.Step(); var first = w.State(); var stages = first.Beds.Select(b => b.Stage).Distinct().Count();
        check(first.Beds.Count is > 40 and < 140 && stages == 4 && first.Beds.Any(b => GameWorld.WheatLook(b, first.WorldClockTicks!.Value) == 5) && first.Beds.All(b => b.X * 2 >= 64 && b.X * 2 < 90), $"field: the painted land is parted into beds of every age ({first.Beds.Count} beds: {string.Join(", ", first.Beds.GroupBy(b => b.Stage).Select(g => g.Key + " " + g.Count()))}; rows {first.Beds.Min(b => b.Z)}-{first.Beds.Max(b => b.Z)})");
        check(People(first).Count(n => n.CurrentRole == Trades.Farmer) >= 1 && People(first).All(n => n.Purse is >= 10 and <= 30), "field: somebody of the village becomes a ploughman, and everyone has a purse");
        var seen = new Dictionary<string, HashSet<string>>(); var before = first.Beds.ToDictionary(b => (b.X, b.Z)); long reaped = 0, night = 0, late = 0, two = 0; double farthest = 0; var last = -1L; var most = 0L;
        for (var i = 0; i < 4 * 24 * Hour; i++)
        {
            w.Step(); if (i % 5 != 0) continue; var s = w.State(); var hour = w.WorldHour;
            foreach (var a in s.Actors.Where(a => a.Work is not null))
            {
                (seen.TryGetValue(a.Work!, out var who) ? who : seen[a.Work!] = []).Add(a.Id); most = Math.Max(most, a.Load ?? 0); if (hour is >= 22 or < 3) night++; if (hour is >= 15 and < 22 && a.Work != GameWorld.CarriesSheaves) late++;
                if (a.WorkBed?.Split('_') is [var x, var z]) farthest = Math.Max(farthest, Math.Max(Math.Abs(a.X - (long.Parse(x) * 2 + 1)), Math.Abs(a.Z - (long.Parse(z) * 2 + 1))));
            }
            two += s.Actors.Where(a => a.WorkBed is not null).GroupBy(a => a.WorkBed).Count(g => g.Count() > 1);
            if (ReferenceEquals(null, s.Beds) || s.WorldClockTicks == last) continue; last = s.WorldClockTicks!.Value;
            foreach (var b in s.Beds) { if (b.Stage == GameWorld.Stubble && before[(b.X, b.Z)].Stage == GameWorld.Sown) reaped++; before[(b.X, b.Z)] = b; }
        }
        var end = w.State(); check(new[] { GameWorld.Ploughs, GameWorld.Sows, GameWorld.Reaps, GameWorld.CarriesSheaves }.All(seen.ContainsKey) && farthest < 1.9, $"field: they plough, sow, mow and carry, each beside their bed ({string.Join(", ", seen.Select(s => s.Key + " " + s.Value.Count))}; {farthest:0.0} m)");
        check(reaped > 20 && Sheaves(end) == reaped && most <= GameWorld.SheavesAtOnce && end.YardStacks.Where(y => y.Id is GameWorld.SheafItem or GameWorld.StrawItem).Sum(y => y.Quantity) == Sheaves(end) - end.Actors.Sum(a => a.Load ?? 0), $"field: from every mown bed one sheaf, none lost on the way ({reaped} mown, {Sheaves(end)} kept)");
        check(night == 0 && late == 0 && two == 0, $"field: they work from early morning till noon, one to a bed ({night}, {late}, {two})");
        check(end.Beds.Count(b => b.Stage == GameWorld.Sown) >= end.Beds.Count / 3, $"field: after four days it is still tilled ({string.Join(", ", end.Beds.GroupBy(b => b.Stage).Select(g => g.Key + " " + g.Count()))})");
    }

    static void Homes(Action<bool, string> check)
    {
        var w = new GameWorld(World(4, 4, houses: true), 5); w.Step(); w.Step(); var people = People(w.State()); var by = people.GroupBy(n => n.HomePlacementId ?? "").ToDictionary(g => g.Key, g => (Men: g.Count(n => n.CharacterId == "man"), Women: g.Count(n => n.CharacterId == "woman")));
        check(by.Count == 3 && by["small-a"] == (1, 1) && by["small-b"] == (1, 1) && by["big"] == (2, 2), $"homes: a family to a small house, two to a big one ({string.Join(", ", by.Select(b => $"{b.Key} {b.Value.Men}+{b.Value.Women}"))})");
        for (var i = 0; i < 30 * Hour && !People(w.State()).Any(n => n.Stock.Any(x => x.Id == GameWorld.SheafItem)); i++) w.Step(); var s = w.State(); var doors = Doors.All(World(4, 4, houses: true)).Select(d => d.Foot).ToList(); var bearer = s.Actors.FirstOrDefault(a => a.Id == People(s).FirstOrDefault(n => n.Stock.Any(x => x.Id == GameWorld.SheafItem))?.NpcId);
        check(bearer is not null && doors.Any(d => Math.Abs(d.X - bearer.X) < 3 && Math.Abs(d.Z - bearer.Z) < 3) && s.YardStacks.All(y => y.Id != GameWorld.SheafItem), "homes: the sheaves are brought in at the ploughman's own door, none lies outside");
        for (var i = 0; i < 40 * Hour && w.WorldHour != 1; i++) w.Step(); check(w.State().Actors.Count(a => a.HabitatId == "village" && a.X < -1000) == 8 && w.State().Actors.All(a => a.X > -1000 || a.Load is null), "homes: at night all are at home, with empty hands");
    }

    /// <summary>Sheaves become grain and straw, grain becomes flour, and the counts agree.</summary>
    static void Yard(Action<bool, string> check)
    {
        var p = World(4, 4, houses: true); var w = new GameWorld(p, 5); int threshed = 0, ground = 0, wrong = 0, shared = 0; var saved = false; var same = false;
        long Of(GameWorldState s, string item) => People(s).Sum(n => n.Stock.Where(i => i.Id == item).Sum(i => i.Quantity));
        for (var i = 0; i < 3 * 24 * Hour; i++)
        {
            w.Step(); if (i % 5 != 0) continue; var s = w.State(); var at = s.Actors.Where(a => a.Work is GameWorld.Threshes or GameWorld.Grinds).ToList(); if (at.Count == 0) continue;
            threshed += at.Count(a => a.Work == GameWorld.Threshes); ground += at.Count(a => a.Work == GameWorld.Grinds); wrong += w.WorldHour is < 4 or >= 14 ? 1 : 0; shared += at.GroupBy(a => (a.Work, Math.Round(a.X))).Count(g => g.Count() > 1);
            var quern = s.YardStacks.Where(y => y.Id == Goods.Quern).ToList(); if (at.Any(a => a.Work == GameWorld.Grinds && !quern.Any(q => Math.Abs(Math.Abs(q.X - a.X) - GameWorld.QuernReach) < .15 && Math.Abs(q.Z - a.Z) < .2))) wrong++;
            if (!saved && at.Any(a => a.WorkShare > .4)) { saved = true; var back = GameWorld.Restore(p, s, w.Tick, 5); back.Step(); back.Step(); same = back.State().YardStacks.Select(y => (y.Id, y.X, y.Z, y.Quantity)).SequenceEqual(s.YardStacks.Select(y => (y.Id, y.X, y.Z, y.Quantity))); }
        }
        var end = w.State(); var balance = Of(end, GameWorld.StrawItem) * GameWorld.GrainOfSheaf - Of(end, GameWorld.GrainItem) - Of(end, GameWorld.FlourItem);
        // Everyone begins and ends a little by their own clock.
        check(threshed > 50 && ground > 30 && wrong == 0 && shared == 0, $"yard: sheaves are threshed and grain is ground at the quern, in working hours, one to a tool ({threshed}, {ground}, {wrong}, {shared})");
        check(Of(end, GameWorld.FlourItem) > 0 && balance == 0 && saved && same, $"yard: every sheaf gives its grain and straw, every grain its flour, and a save keeps them (straw {Of(end, GameWorld.StrawItem)}, grain {Of(end, GameWorld.GrainItem)}, flour {Of(end, GameWorld.FlourItem)}, {balance})");
        foreach (var yard in end.YardStacks.GroupBy(y => y.Owner)) { var heaps = yard.ToList(); check(heaps.SelectMany((a, i) => heaps.Skip(i + 1).Select(b => (a, b))).All(q => Math.Abs(q.a.X - q.b.X) > .9 || Math.Abs(q.a.Z - q.b.Z) > .85), "yard: the heaps lie apart from one another"); }
        check(new[] { "straw", "quern", "quern_handle", "sack_grain", "sack_flour", "flail_handle", "flail_beater" }.All(n => File.Exists(Path.Combine(AppContext.BaseDirectory, "asset-packs", "field-v1", n + ".png"))), "yard: its pictures come with the game");
    }

    static void Kept(Action<bool, string> check)
    {
        var p = World(4, 4); var w = new GameWorld(p, 3); for (var i = 0; i < 24 * Hour; i++) { w.Step(); if (i > 21 * Hour && w.State().Actors.Any(a => a.Load > 0)) break; }
        var s = w.State(); var kept = GameWorld.Restore(p, s, w.Tick, 3); var again = kept.State(); kept.Step(); kept.Step(); var on = kept.State();
        var old = s with { NpcSocialStates = [.. s.NpcSocialStates.Select(n => n with { Purse = null, HomePlacementId = null, CurrentRole = n.CurrentRole == Trades.Farmer ? Trades.Herbalist : n.CurrentRole })], Beds = [], YardStacks = [] };
        var grown = GameWorld.Restore(World(4, 4, houses: true), old, w.Tick, 3); for (var i = 0; i < 40; i++) grown.Step(); var folk = People(grown.State());
        check(folk.All(n => n.Purse >= 10 && n.HomePlacementId is not null) && folk.Count(n => n.HomePlacementId == "big") == 4 && folk.Any(n => n.CurrentRole == Trades.Farmer), "field: people of an old save get a home by its size and a purse, and the field gets a ploughman");
        check(s.Actors.Any(a => a.Load > 0) && again.Beds.SequenceEqual(s.Beds) && Sheaves(again) == Sheaves(s) && on.Beds.Count == s.Beds.Count && on.YardStacks.Sum(y => y.Quantity) == s.YardStacks.Sum(y => y.Quantity) && People(on).Select(n => n.Purse).SequenceEqual(People(s).Select(n => n.Purse)), "field: beds, sheaves in the arms, stores and purses are kept in a save");
        var bare = GameWorld.Restore(p with { TerrainStrokes = [] }, s, w.Tick, 3); bare.Step(); bare.Step(); for (var i = 0; i < 300; i++) bare.Step(); check(bare.State().Actors.All(a => a.Work is null or GameWorld.CarriesSheaves or GameWorld.Threshes or GameWorld.Grinds), "field: painted over by the author, it is worked no more");
    }

    static void Rules(Action<bool, string> check)
    {
        FieldBed At(string stage) => new() { X = 0, Z = 0, Stage = stage, Since = 0 }; const long day = 24 * Hour; var looks = new[] { 0L, day / 3, day, day * 3 / 2, 2 * day, 9 * day }.Select(t => GameWorld.WheatLook(At(GameWorld.Sown), t)).ToList();
        check(looks.SequenceEqual([1, 2, 3, 4, 5, 5]) && GameWorld.WheatLook(At(GameWorld.Stubble), 0) == 6 && GameWorld.WheatLook(At(GameWorld.Plowed), 0) == 0, $"field: wheat passes all its ages in two days ({string.Join(" ", looks)})");
        var p = World(4, 4, field: false); var all = new GameWorld(p with { Spaces = [p.Spaces[0] with { Ground = TerrainMaterials.Field }] }, 3); all.Step(); all.Step();
        var old = GroundMap.FromColors(4, 4, [.. Enumerable.Range(0, 16).SelectMany(_ => new byte[] { 110, 77, 50, 255 })]);
        check(all.State().Beds.Count == 0 && old.Materials.All(m => m.Id != TerrainMaterials.Field), "field: neither the ground of the whole map nor brown land of an old picture becomes one");
        var none = new GameWorld(World(4, 4, field: false), 3); none.Step(); none.Step(); check(none.State().Beds.Count == 0 && none.State().YardStacks.Count == 0, "field: without painted land there are no beds");
        var folder = Path.Combine(AppContext.BaseDirectory, "asset-packs", "field-v1"); check(Enumerable.Range(1, 6).Select(i => $"wheat_{i}").Append("sheaf").Append("bed_plowed").All(n => File.Exists(Path.Combine(folder, n + ".png"))), "field: its pictures come with the game");
        var w = new GameWorld(World(4, 4), 3); for (var i = 0; i < 600; i++) w.Step(); var clock = Stopwatch.StartNew(); for (var i = 0; i < 3000; i++) w.Step(); check(clock.Elapsed.TotalMilliseconds / 3000 < 4, $"field: a tick of a village at work is short ({clock.Elapsed.TotalMilliseconds / 3000:0.00} ms)");
    }

    /// <summary>A real town behind its palisade, the field outside: whoever carries sheaves home must not circle at a corner of the wall.</summary>
    static void RoundTheWall(Action<bool, string> check)
    {
        (double X, double Z)[] fence = [(52.69, 78.81), (23.87, 78.81), (19.03, 76.05), (17.01, 73.29), (19.27, 70.47), (17.16, 60.05), (17.16, 48.59), (17.6, 45.91), (23.99, 39.45), (23.99, 18.12), (25.6, 14.74), (32.77, 12.08), (43.75, 12.08), (53.31, 14.44), (59.38, 17.44), (62.63, 23.14), (70.42, 30.93), (68.61, 30.93), (68.61, 32.95), (71.77, 40.07), (76.12, 55.95), (76.12, 58.4), (78.7, 65.33), (77.1, 70.91), (70.18, 78.02), (66.01, 79.33), (62.45, 78.26), (58.53, 79.33)];
        var shifts = new double[] { -12, -6, -3, 0, 3, 6, 9, 12, 20, 30 }; var walks = new (int Home, int Longest)[shifts.Length];
        Parallel.For(0, shifts.Length, k =>
        {
            var shift = shifts[k];
            var p = World(3, 3); p = p with
            {
                Walls = [new() { Id = "fence", Kind = "palisade", Points = [.. fence.Select(f => new WorldPoint { X = f.X, Z = f.Z })] }],
                Placements = [p.Placements[0], new() { Id = "home", AssetId = "house", SpaceId = "world-main", X = 66.7, Z = 59.75, Width = 15.5, Height = 14, Rotation = 0, Kind = "object" }],
                TerrainStrokes = [TerrainMaterials.Stroke("field", "world-main", TerrainMaterials.Field, 7, [new() { X = 0, Z = 40 + shift }, new() { X = 14, Z = 40 + shift }])],
                Habitats = [p.Habitats[0] with { Range = HabitatArea.Paint([], 54, 50, 20, false, 200, 200), Den = HabitatArea.Paint([], 48, 52, 4, false, 200, 200) }]
            };
            var w = new GameWorld(p, 3); var since = new Dictionary<string, int>(); int longest = 0, home = 0;
            for (var i = 0; i < 48 * Hour; i++)
            {
                w.Step(); if (i % 5 != 0) continue;
                foreach (var a in w.State().Actors) if (a.Work == GameWorld.CarriesSheaves) longest = Math.Max(longest, i - since.GetValueOrDefault(a.Id, since[a.Id] = since.GetValueOrDefault(a.Id, i))); else if (since.Remove(a.Id) && a.Load is null) home++;
            }
            walks[k] = (home, longest);
        });
        check(walks.All(r => r.Home >= 1 && r.Longest < 60 * 30), $"field: the way home round a palisade is walked without circling (trips and the longest, s: {string.Join(", ", walks.Select(r => $"{r.Home}/{r.Longest / 30}"))})");
    }
}
