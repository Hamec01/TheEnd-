using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>The seller waits, the trader has coins, what people own lies under a roof, and an honest hand is paid.</summary>
static class StoreChecks
{
    private const long Hour = GameWorld.TicksPerHour;
    private static readonly AttackProfile Fists = new() { Damage = 1, Range = 1.2, ArcDegrees = 100, WindupMs = 100, ActiveMs = 100, RecoveryMs = 100 };
    private static CharacterDefinition Man(string id, string role, string? social = null, double hp = 100) => new() { Id = id, Name = id, Role = role, MaxHp = hp, Armor = 0, MoveSpeed = 3, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = Fists, SocialRole = social };
    private static AssetRef Picture(string id) => new() { Id = id, MediaType = "image/png", Sha256 = new('a', 64), Uri = "asset://sha256/" + new string('a', 64) };
    private static readonly string[] Yard = ["market_v1_oven", "market_v1_canopy_stall", "market_v1_apple_tree", "market_v1_granary"];
    private static readonly RoomDefinition Inside = new() { Id = "room-barn", Name = "Амбар", Kind = "house", X = -200, Z = 100, Width = 9, Depth = 6.5 };
    /// <summary>A village with a field, a stall, an oven and a barn one can go into.</summary>
    internal static ProjectDocument World(bool guards = false)
    {
        WorldPlacement At(string id, string look, double x, double foot, double w, double h, DoorComponent? door = null) => new() { Id = id, AssetId = "house", PrefabId = "prefab-lib-" + look, SpaceId = "world-main", X = x, Z = foot - h / 2, Width = w, Height = h, Rotation = 0, Kind = "object", Overrides = door is null ? null : new() { Door = door } };
        return new()
        {
            SchemaVersion = 1, Id = "project-stores", Name = "Амбар", Revision = 1, Assets = [Picture("house")], Spaces = [new() { Id = "world-main", Width = 200, Depth = 200, ChunkSize = 64, ReferenceAssetId = null }], Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }],
            Skills = [], Items = [], Rooms = [Inside], Characters = [Man("hero", "player"), Man("man", "neutral", GameWorld.VillagerRole), Man("woman", "neutral", GameWorld.VillageWomanRole), Man("guard", "neutral", "guard", 1000)],
            Prefabs = [.. Yard.Select(y => new PrefabDefinition { Id = "prefab-lib-" + y, Name = y, Kind = "object", Components = new() { Graphics = new() { AssetId = "house", DefaultClip = "", Autoplay = false } } })],
            Placements = [new() { Id = "spawn", AssetId = "house", SpaceId = "world-main", X = 60, Z = 112, Width = 1, Height = 1, Rotation = 0, Kind = "spawn" }, At("oven", Yard[0], 48, 94, 3, 4), At("stall", Yard[1], 60, 100, 6, 4), At("tree", Yard[2], 50, 110, 6, 6), At("barn", Yard[3], 72, 96, 8, 9, new() { Locked = false, RoomId = Inside.Id }),
                .. guards ? new WorldPlacement[] { new() { Id = "post", AssetId = "house", SpaceId = "world-main", X = 60, Z = 118, Width = 1, Height = 1, Rotation = 0, Kind = "npc", Overrides = new() { Links = new() { DefinitionId = "guard" } } } } : []],
            TerrainStrokes = [TerrainMaterials.Stroke("field", "world-main", TerrainMaterials.Field, 8, [new() { X = 78, Z = 106 }, new() { X = 88, Z = 106 }])],
            Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 100, StartingItemIds = [] },
            Habitats = [new() { Id = "village", Name = "Деревня", Range = HabitatArea.Paint([], 60, 100, 18, false, 200, 200), Den = HabitatArea.Paint([], 60, 100, 4, false, 200, 200), Members = [new() { CharacterId = "man", Count = 4 }, new() { CharacterId = "woman", Count = 4 }] }]
        };
    }
    private static List<NpcSocialState> People(GameWorldState s) => [.. s.NpcSocialStates.Where(n => n.CurrentGoal == GameWorld.VillageLife)];
    private static NpcSocialState One(GameWorldState s, string role) => People(s).First(n => n.CurrentRole == role);
    private static ActorState Body(GameWorldState s, string id) => s.Actors.First(a => a.Id == id);
    private static long Has(NpcSocialState n, string item) => n.Stock.FirstOrDefault(i => i.Id == item)?.Quantity ?? 0;
    private static NpcSocialState With(NpcSocialState n, params (string Item, long Many)[] stock) => n with { Stock = [.. n.Stock.Where(x => stock.All(t => t.Item != x.Id)), .. stock.Where(t => t.Many > 0).Select(t => new StockEntry { Id = t.Item, Quantity = t.Many })] };
    private static bool Until(GameWorld w, double seconds, Func<GameWorldState, bool> done) { for (var i = 0; i < seconds * 30; i++) { w.Step(); if (i % 3 == 0 && done(w.State())) return true; } return false; }
    private static void For(GameWorld w, double seconds) { for (var i = 0; i < seconds * 30; i++) w.Step(); }
    internal static GameWorld AtHour(ProjectDocument p, double hour) { var w = new GameWorld(p, 3); w.Step(); w.Step(); while (w.WorldHour != hour) w.Step(); return w; }
    internal static GameWorld Hero(ProjectDocument p, GameWorld w, double x, double z, Func<GameWorldState, GameWorldState>? more = null) { var s = w.State(); s = s with { Actors = [.. s.Actors.Select(a => a.Id == s.PlayerId ? a with { X = x, Z = z } : a)] }; var next = GameWorld.Restore(p, more?.Invoke(s) ?? s, w.Tick, 3); next.Step(); return next; }

    public static void Run(Action<bool, string> check)
    {
        var parts = new Action<Action<bool, string>>[] { Waits, City, Barn, Thief, Dearth, Helps, Looks }; var found = parts.Select(_ => new List<(bool, string)>()).ToArray();
        Parallel.For(0, parts.Length, i => { try { parts[i]((ok, name) => found[i].Add((ok, name))); } catch (Exception e) { found[i].Add((false, $"stores: part {i} broke: {e}")); } }); foreach (var (ok, name) in found.SelectMany(f => f)) check(ok, name);
    }

    static void Waits(Action<bool, string> check)
    {
        // The last minutes of the day: the trader goes home in the evening, unless spoken to.
        var p = World(); var w = AtHour(p, 18); var id = One(w.State(), Trades.Trader).NpcId; var at = Body(w.State(), id); w = Hero(p, w, at.X + 9, at.Z + 4); at = Body(w.State(), id);
        w.Input(new() { Type = "interact", TargetId = id }); var moved = 0.0; var open = false; for (var i = 0; i < 12 * 30 && !open; i++) { w.Step(); var s = w.State(); var b = Body(s, id); moved = Math.Max(moved, Math.Abs(b.X - at.X) + Math.Abs(b.Z - at.Z)); open = s.ShopNpcId == id; }
        check(open && moved < .6, $"stores: one who is called stands and waits ({moved:0.00} m)");
        var from = Body(w.State(), id); var far = 0.0; var shut = false; for (var i = 0; i < 3 * Hour + 300; i++) { w.Step(); if (i % 15 != 0) continue; var s = w.State(); var b = Body(s, id); far = Math.Max(far, Math.Abs(b.X - from.X) + Math.Abs(b.Z - from.Z)); shut |= s.ShopNpcId != id || s.ShopOffers.Count + s.ShopBids.Count == 0; }
        check(!shut && far < .6 && w.WorldHour >= 21, $"stores: while the window is open the seller stays, even at night ({far:0.00} m, {w.WorldHour} h)");
        w.Input(new() { Type = "closeShop" }); check(Until(w, 90, s => Body(s, id) is var b && (b.X < 0 || Math.Abs(b.X - from.X) + Math.Abs(b.Z - from.Z) > 3) || s.WorldHour is > 6 and < 18), "stores: and then goes home");
        // Called and forgotten: not for ever.
        var q = AtHour(p, 10); var farmer = One(q.State(), Trades.Farmer).NpcId; at = Body(q.State(), farmer); q = Hero(p, q, at.X - 8, at.Z); q.Input(new() { Type = "interact", TargetId = farmer }); q.Step(); q.Input(new() { Type = "moveTo", X = at.X - 12, Z = at.Z }); check(Until(q, 60, s => Body(s, farmer).Work is not null), "stores: one who was called and left goes back to work");
    }

    static void City(Action<bool, string> check)
    {
        var p = World(); var w = new GameWorld(p, 3); w.Step(); w.Step(); var s = w.State(); check(One(s, Trades.Trader).Purse >= GameWorld.TraderPurse, $"stores: a trader begins with a full purse ({One(s, Trades.Trader).Purse})");
        // An old save knew nothing of the city.
        var old = GameWorld.Restore(p, s with { CityTrades = [], NpcSocialStates = [.. s.NpcSocialStates.Select(n => n.CurrentRole == Trades.Trader ? n with { Purse = 0 } : n)] }, w.Tick, 3); For(old, 3); check(One(old.State(), Trades.Trader).Purse >= GameWorld.TraderPurse, "stores: in an old save the trader gets coins at once");
        // Sold out of coins and full of goods.
        s = s with { NpcSocialStates = [.. s.NpcSocialStates.Select(n => n.CurrentRole == Trades.Trader ? With(n, (Goods.Straw, 60), (Goods.Bread, 80)) with { Purse = 0 } : n)] }; var rich = GameWorld.Restore(p, s, w.Tick, 3); long most = 0, bread = 0; for (var i = 0; i < 3 * 24 * Hour; i++) { rich.Step(); if (i % 60 == 0) { var t = One(rich.State(), Trades.Trader); if (t.Purse > most) (most, bread) = (t.Purse!.Value, Has(t, Goods.Bread)); } }
        check(most is >= GameWorld.TraderLeast and <= GameWorld.TraderMost + 100 && bread > 0, $"stores: the city buys what is left over and the purse fills, but not without end ({most} coins, {bread} loaves kept)");
    }

    static void Barn(Action<bool, string> check)
    {
        var p = World(); var w = new GameWorld(p, 3); w.Step(); w.Step(); var outside = new HashSet<string>(); var inside = new HashSet<string>(); var apart = true; var lodgers = People(w.State()).Count(n => n.HomePlacementId == "barn"); var raw = 0; var carried = 0;
        for (var i = 0; i < 2 * 24 * Hour; i++)
        {
            w.Step(); if (i % 60 != 0) continue; var s = w.State(); carried += s.Actors.Count(a => a.Work == GameWorld.CarriesSheaves);
            var shops = People(s).Where(n => n.CurrentRole is Trades.Baker or Trades.Trader).Select(n => n.NpcId).ToHashSet(); if (w.WorldHour is < 15 or >= 19) raw += s.YardStacks.Count(y => y.X >= 0 && y.Id == Goods.Flour && !shops.Contains(y.Owner ?? "")); foreach (var y in s.YardStacks) (y.X < 0 ? inside : outside).Add(y.Id); var heaps = s.YardStacks.Where(y => y.X < 0).ToList(); apart &= heaps.Select(y => (y.X, y.Z)).Distinct().Count() == heaps.Count && heaps.All(y => y.X > Inside.X && y.X < Inside.X + Inside.Width && y.Z > Inside.Z && y.Z < Inside.Z + Inside.Depth);
        }
        check(new[] { Goods.Sheaf, Goods.Straw, Goods.Grain }.All(g => inside.Contains(g) && !outside.Contains(g)) && raw == 0 && lodgers == 0 && carried > 0 && apart, $"stores: the harvest lies in the barn and not in the street (in: {string.Join(", ", inside.Order())}; out: {string.Join(", ", outside.Order())}; {raw}, {lodgers}, {carried}, {apart})");
        var night = AtHour(p, 23); var door = Doors.All(p).First(d => d.PlacementId == "barn").Foot; night = Hero(p, night, door.X, door.Z + 1.5); night.Input(new() { Type = "openDoor", TargetId = "barn" }); For(night, 4); var locked = night.State().Actors[0].X > 0;
        var day = AtHour(p, 10); day = Hero(p, day, door.X, door.Z + 1.5); day.Input(new() { Type = "openDoor", TargetId = "barn" }); check(locked && Until(day, 6, s => s.Actors[0].X < 0), "stores: the barn is locked for the night and open by day");
    }

    static void Thief(Action<bool, string> check)
    {
        var p = World(guards: true); GameWorldState Full(GameWorldState s) => s with { NpcSocialStates = [.. s.NpcSocialStates.Select(n => n.CurrentRole == Trades.Farmer && n.NpcId == One(s, Trades.Farmer).NpcId ? With(n, (Goods.Sheaf, 9)) : n)] };
        GameWorld In(double hour) { var w = AtHour(p, hour); w = Hero(p, w, Inside.X + 4.5, Inside.Z + 4, Full); w.Step(); return w; }
        var thief = In(10); var heap = thief.State().YardStacks.FirstOrDefault(y => y.Id == Goods.Sheaf && y.X < 0); thief.Input(new() { Type = "takeStock", TargetId = heap?.Owner, ItemId = Goods.Sheaf, Quantity = 3 }); var took = Until(thief, 8, s => s.BagStacks.Any(b => b.ItemId == Goods.Sheaf && b.StolenFrom == "barn")); var hidden = thief.State().Thefts.LastOrDefault()?.Stage;
        check(heap?.Owner == "barn" && took && hidden == GameWorld.Hidden, $"stores: what is taken in the barn is stolen from the barn, and nobody has seen it ({hidden})");
        var found = Until(thief, 180, s => s.Thefts.LastOrDefault() is { Proven: true }); check(found, "stores: whoever comes in with the harvest finds the thief there");
        // Gone in time: the loss is found, and a guard stands by the barn.
        var sly = In(12); sly.Input(new() { Type = "takeStock", TargetId = "barn", ItemId = Goods.Sheaf, Quantity = 6 }); Until(sly, 8, s => s.BagStacks.Any(b => b.StolenFrom == "barn")); sly = Hero(p, sly, 180, 180); var foot = Doors.All(p).First(d => d.PlacementId == "barn").Foot;
        var missed = false; var near = 0; for (var i = 0; i < 30 * Hour; i++) { sly.Step(); if (i % 90 != 0) continue; var s = sly.State(); missed |= s.Thefts.LastOrDefault()?.Stage == GameWorld.Missed; var g = s.Actors.First(a => a.CharacterId == "guard"); if (missed && Math.Abs(g.X - foot.X) < 4 && Math.Abs(g.Z - foot.Z) < 4) near++; }
        check(missed && near > 20, $"stores: the loss is noticed, and a guard keeps an eye on the barn ({missed}, {near})");
    }

    /// <summary>Neighbours differ, and nobody walks into a stall and stays there.</summary>
    static void Looks(Action<bool, string> check)
    {
        var p = World(guards: true); p = p with { Prefabs = [.. p.Prefabs.Select(f => f with { Components = f.Components with { Physics = WorldLaw.Footprint("building", "settlement", f.Id.Contains("granary") ? 8 : f.Id.Contains("stall") ? 6 : 3) } })], Characters = [.. p.Characters.Select(c => c with { MotionSet = c.Id == "woman" ? "look:scout" : c.Id == "guard" ? "look:paladin" : "look:citizen" })], Placements = [.. p.Placements.Select(o => o.Kind == "spawn" ? o with { X = 190, Z = 190 } : o)] };
        var w = new GameWorld(p, 3); w.Step(); w.Step(); var s = w.State(); var town = s.Actors.Where(a => a.HabitatId == "village").ToList(); var kept = GameWorld.Restore(p, s, w.Tick, 3).State().Actors.Where(a => a.HabitatId == "village").Select(a => a.Look);
        check(town.Count == 8 && town.All(a => a.Look is not null) && town.Select(a => a.Look).Distinct().Count() == 8 && town.Where(a => a.CharacterId == "woman").All(a => a.Look!.Contains("woman") || a.Look == "scout") && kept.SequenceEqual(town.Select(a => a.Look)) && s.Actors.First(a => a.CharacterId == "guard").Look is null, $"looks: no two villagers look the same, a save keeps it, guards wear their uniform ({string.Join(", ", town.Select(a => a.Look))})");
        var many = new Dictionary<string, int>(); for (var i = 0; i < 25; i++) if (VillageLooks.Choose("citizen", false, many, i * 7) is { } look) many[look] = many.GetValueOrDefault(look) + 1; check(many.Count == 11 && many.Values.Max() <= 3, "looks: when there are more people than looks, they repeat as seldom as can be");
        var inside = 0; for (var i = 0; i < 24 * Hour; i++) { w.Step(); if (i % 10 == 0) inside += w.State().Actors.Count(a => a.HabitatId == "village" && a.X > 0 && !w.CanStand(a.Id, a.X, a.Z)); } check(inside == 0, $"looks: far from the hero nobody walks through a stall ({inside})");
        var at = Enumerable.Range(0, 400).Select(i => (X: 66 + i % 20 * .6, Z: 88 + i / 20 * .5)).First(q => !w.CanStand(town[0].Id, q.X, q.Z)); var stuck = GameWorld.Restore(p, s with { Actors = [.. s.Actors.Select(a => a.Id == town[0].Id ? a with { X = at.X, Z = at.Z } : a)] }, w.Tick, 3); var before = stuck.CanStand(town[0].Id, at.X, at.Z); check(!before && Until(stuck, 60, x => Body(x, town[0].Id) is var b && (b.X < 0 || stuck.CanStand(b.Id, b.X, b.Z))), $"looks: who has got into a thing comes out of it ({before})");
    }

    static void Dearth(Action<bool, string> check)
    {
        var p = World(); var w = AtHour(p, 10); var trader = One(w.State(), Trades.Trader).NpcId; var at = Body(w.State(), trader);
        (long Price, long? Dearth) Ask(long flour) { var shop = Hero(p, w, at.X + 1, at.Z + 1, s => s with { NpcSocialStates = [.. s.NpcSocialStates.Select(n => n.CurrentRole == Trades.Trader ? With(n with { Stock = [] }, (Goods.Bread, 5), (Goods.Apple, 5)) : n.CurrentRole == Trades.Farmer ? With(n, (Goods.Flour, flour), (Goods.Grain, 0), (Goods.Sheaf, 0)) : n with { Stock = [] })] });
            for (var i = 0; i < 20 && shop.State().ShopNpcId is null; i++) { shop.Input(new() { Type = "interact", TargetId = trader }); For(shop, 1); } var s = shop.State(); return (s.ShopOffers.FirstOrDefault(o => o.Id == Goods.Bread)?.Price ?? 0, s.ShopDearth); }
        var plenty = Ask(60); var want = Ask(0); check(plenty is { Price: > 0, Dearth: null } && want.Price > plenty.Price && want.Dearth is > 20 and <= GameWorld.DearthMost, $"stores: an empty barn makes bread dearer, a full one never cheaper than its price ({plenty.Price} → {want.Price}, +{want.Dearth}%)");
    }

    static void Helps(Action<bool, string> check)
    {
        var p = World(); var w = AtHour(p, 9); var farmer = One(w.State(), Trades.Farmer).NpcId; var at = Body(w.State(), farmer);
        GameWorldState Ripe(GameWorldState s) => LabourChecks.Packed(s, LabourChecks.Stack(Goods.Scythe, 1)) with { Beds = [.. s.Beds.Select(b => b with { Stage = GameWorld.Sown, Since = -10_000_000 })] };
        var bed = w.State().Beds.OrderBy(b => b.X).ThenBy(b => b.Z).First(); double x = (bed.X + .5) * GameWorld.BedMetres, z = (bed.Z + .5) * GameWorld.BedMetres;
        var thief = Hero(p, w, x - 1.5, z, Ripe); thief.Input(new() { Type = "workBed", X = x, Z = z }); check(Until(thief, 8, s => s.BagStacks.Any(b => b.ItemId == Goods.Sheaf && b.StolenFrom == "barn")) && thief.State().Thefts.Count == 1, "stores: another's wheat mown without asking is stolen");
        w = Hero(p, w, at.X + 1, at.Z + 1, Ripe); for (var i = 0; i < 20 && w.State().ActiveDialogue is null; i++) { w.Input(new() { Type = "interact", TargetId = farmer }); For(w, 1); }
        var asked = w.State().ActiveDialogue?.DialogueId; w.Input(new() { Type = "chooseDialogue", DialogueId = asked, ChoiceId = "help" }); For(w, .5); var may = w.State().HelpDay is not null; long Mown(GameWorldState s) => s.BagStacks.Where(b => b.ItemId == Goods.Sheaf && b.StolenFrom is null).Sum(b => b.Quantity);
        for (var i = 0; i < 12 && Mown(w.State()) < 3; i++) if (w.State().Beds.Where(b => GameWorld.WheatLook(b, w.State().WorldClockTicks ?? 0) == 5).OrderBy(b => b.X).ThenBy(b => b.Z).Skip(i % 3).FirstOrDefault() is { } next) { w.Input(new() { Type = "workBed", X = (next.X + .5) * GameWorld.BedMetres, Z = (next.Z + .5) * GameWorld.BedMetres }); For(w, 7); }
        var mown = Mown(w.State()); var saved = GameWorld.Restore(p, w.State(), w.Tick, 3).State(); var gold = saved.Gold; w.Input(new() { Type = "giveSheaves", TargetId = "barn" }); Until(w, 25, s => Mown(s) == 0); var s = w.State();
        check(asked == GameWorld.HelpTalk && may && mown >= 3 && saved.HelpDay == w.State().HelpDay && Mown(s) == 0 && s.Gold == gold + mown * GameWorld.SheafPay && s.Thefts.Count == 0, $"stores: who asks first may help with the harvest and is paid at the barn ({asked}, {mown} sheaves, {s.Gold - gold} coins)");
    }
}
