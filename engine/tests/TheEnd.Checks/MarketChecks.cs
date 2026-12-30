using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>From the bush and the field to the counter: gatherers, the baker, the market, coins from hand to hand, and the hero who buys, sells, picks and eats.</summary>
static class MarketChecks
{
    private const long Hour = GameWorld.TicksPerHour;
    private static readonly AttackProfile Fists = new() { Damage = 1, Range = 1.2, ArcDegrees = 100, WindupMs = 100, ActiveMs = 100, RecoveryMs = 100 };
    private static CharacterDefinition Man(string id, string role, string? social = null) => new() { Id = id, Name = id, Role = role, MaxHp = 100, Armor = 0, MoveSpeed = 3, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = Fists, SocialRole = social };
    private static AssetRef Picture(string id) => new() { Id = id, MediaType = "image/png", Sha256 = new('a', 64), Uri = "asset://sha256/" + new string('a', 64) };
    private static readonly string[] Yard = ["market_v1_oven", "market_v1_canopy_stall", "market_v1_bread_stall", "market_v1_apple_tree"];
    /// <summary>A village with a field, an oven, two stalls and an orchard; without the shops it is the village of before.</summary>
    private static ProjectDocument World(bool shops = true)
    {
        WorldPlacement At(string id, string look, double x, double foot, double w, double h) => new() { Id = id, AssetId = "house", PrefabId = "prefab-lib-" + look, SpaceId = "world-main", X = x, Z = foot - h / 2, Width = w, Height = h, Rotation = 0, Kind = "object" };
        return new()
        {
            SchemaVersion = 1, Id = "project-market", Name = "Рынок", Revision = 1, Assets = [Picture("house")], Spaces = [new() { Id = "world-main", Width = 200, Depth = 200, ChunkSize = 64, ReferenceAssetId = null }], Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }],
            Skills = [], Items = [], Characters = [Man("hero", "player"), Man("man", "neutral", GameWorld.VillagerRole), Man("woman", "neutral", GameWorld.VillageWomanRole)],
            Prefabs = [.. Yard.Select(y => new PrefabDefinition { Id = "prefab-lib-" + y, Name = y, Kind = "object", Components = new() { Graphics = new() { AssetId = "house", DefaultClip = "", Autoplay = false } } })],
            Placements = [new() { Id = "spawn", AssetId = "house", SpaceId = "world-main", X = 60, Z = 112, Width = 1, Height = 1, Rotation = 0, Kind = "spawn" },
                .. shops ? new[] { At("oven", Yard[0], 48, 94, 3, 4), At("stall-a", Yard[1], 60, 100, 6, 4), At("stall-b", Yard[2], 68, 100, 4.5, 4.4), At("tree-a", Yard[3], 50, 108, 6, 6), At("tree-b", Yard[3], 57, 116, 6, 6), At("tree-c", Yard[3], 64, 117, 6, 6) } : []],
            TerrainStrokes = [TerrainMaterials.Stroke("field", "world-main", TerrainMaterials.Field, 8, [new() { X = 82, Z = 104 }, new() { X = 90, Z = 104 }])],
            Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 100, StartingItemIds = [] },
            Habitats = [new() { Id = "village", Name = "Деревня", Range = HabitatArea.Paint([], 60, 100, 16, false, 200, 200), Den = HabitatArea.Paint([], 60, 100, 4, false, 200, 200), Members = [new() { CharacterId = "man", Count = 4 }, new() { CharacterId = "woman", Count = 4 }] }]
        };
    }
    private static List<NpcSocialState> People(GameWorldState s) => [.. s.NpcSocialStates.Where(n => n.CurrentGoal == GameWorld.VillageLife)];
    private static long Coins(GameWorldState s) => People(s).Sum(n => n.Purse ?? 0) + s.Gold;
    private static long Has(NpcSocialState n, string item) => n.Stock.FirstOrDefault(i => i.Id == item)?.Quantity ?? 0;

    public static void Run(Action<bool, string> check)
    {
        var parts = new Action<Action<bool, string>>[] { Chain, Talk, Hero, Rules }; var found = parts.Select(_ => new List<(bool, string)>()).ToArray();
        Parallel.For(0, parts.Length, i => parts[i]((ok, name) => found[i].Add((ok, name)))); foreach (var (ok, name) in found.SelectMany(f => f)) check(ok, name);
    }

    static void Chain(Action<bool, string> check)
    {
        var w = new GameWorld(World(), 3); w.Step(); w.Step(); var s = w.State(); var roles = People(s).Select(n => n.CurrentRole).ToList(); var coins = Coins(s);
        check(new[] { Trades.Farmer, Trades.Baker, Trades.Trader, Trades.Gatherer }.All(roles.Contains), $"market: a field, an oven, a stall and an orchard give a farmer, a baker, a trader and a gatherer ({string.Join(", ", roles)})");
        var works = new HashSet<string>(); var baked = new HashSet<string>(); var crowd = 0; var wrong = 0; var paid = 0; var dined = 0; var shown = false; var tray = 0; var saved = false; var same = false; var before = People(s).ToDictionary(n => n.NpcId, n => n.Purse ?? 0);
        for (var i = 0; i < 3 * 24 * Hour; i++)
        {
            w.Step(); if (i % 10 != 0) continue; s = w.State(); if (w.WorldHour == 6) coins = Coins(s); if (Coins(s) != coins || People(s).Any(n => n.Purse < 0 || n.Stock.Any(x => x.Quantity < 0))) wrong++;
            foreach (var a in s.Actors) { if (a.Work is not null) works.Add(a.Work); if (a.Work == GameWorld.Hauls && a.LoadItem is not null) tray++; }
            foreach (var n in People(s)) { foreach (var x in n.Stock) if (Goods.Baked.Contains(x.Id) && n.CurrentRole == Trades.Baker) baked.Add(x.Id); if (n.Purse != before[n.NpcId]) { paid++; before[n.NpcId] = n.Purse ?? 0; } if (n.CurrentRole is not (Trades.Baker or Trades.Trader) && Goods.Baked.Sum(b => Has(n, b)) > 0) dined++; }
            crowd = Math.Max(crowd, People(s).Count(n => n.CurrentActivity == "market")); shown |= s.YardStacks.Any(y => Goods.Baked.Contains(y.Id) && People(s).Any(n => n.CurrentRole == Trades.Trader && n.NpcId == y.Owner));
            if (!saved && i > Hour * 30 && s.PickedPlants.Count > 0 && s.Actors.Any(a => a.Work == GameWorld.Bakes)) { saved = true; var back = GameWorld.Restore(World(), s, w.Tick, 3); var again = back.State(); back.Step(); back.Step(); for (var k = 0; k < 600; k++) back.Step(); same = again.PickedPlants.SequenceEqual(s.PickedPlants) && (Coins(back.State()) == coins || back.WorldHour == 6) && People(again).Select(n => n.Purse).SequenceEqual(People(s).Select(n => n.Purse)); }
        }
        check(new[] { GameWorld.PicksPlants, GameWorld.Kneads, GameWorld.Bakes, GameWorld.Hauls }.All(works.Contains) && tray > 0, $"market: they pick, knead, bake and carry it in their arms ({string.Join(", ", works.Order())})");
        check(baked.Count >= 3, $"market: the baker makes different things ({string.Join(", ", baked.Order())})");
        check(crowd >= 4 && paid > 20 && dined > 0 && shown, $"market: in the afternoon the village comes to buy, and the wares lie on the stall ({crowd} there, {paid} payments)");
        check(wrong == 0, $"market: not a coin appears or is lost in three days, but for what the city pays in the morning ({coins} coins, {wrong} wrong)"); check(saved && same, "market: a save made while the oven is hot goes on from the same place");
    }

    static void Talk(Action<bool, string> check)
    {
        // Who talks stands and looks at the other: walked by their affairs and turned back by the talk at once, people trembled on the spot.
        var quiet = new GameWorld(World(), 3); GameEvent? before = null; (double X, double Z)? stood = null; var answers = 0; var walked = 0.0; var most = 0; var turns = 0; double side = 0;
        for (var i = 0; i < 14 * Hour * 2; i++)
        {
            quiet.StepPart(); var now = quiet.State(); var word = now.Log.LastOrDefault(e => e.Kind == "say");
            if (before is not null && now.Actors.FirstOrDefault(a => a.Id == before.SourceId) is { } first)
            {
                if (side * first.FacingX < 0) turns++; side = first.FacingX;
                // Answered: the talk still went on, and the first speaker should not have left the place.
                if (word is not null && word != before && word.SourceId != before.SourceId && word.Tick - before.Tick < 240 && Math.Abs(word.X!.Value - first.X) + Math.Abs(word.Z!.Value - first.Z) < 12)
                { answers++; most = Math.Max(most, turns); walked = Math.Max(walked, Math.Sqrt(Math.Pow(first.X - stood!.Value.X, 2) + Math.Pow(first.Z - stood.Value.Z, 2))); }
            }
            if (word is not null && word != before) { before = word; turns = 0; side = 0; stood = now.Actors.FirstOrDefault(a => a.Id == word.SourceId) is { } speaker ? (speaker.X, speaker.Z) : (0, 0); }
        }
        check(answers > 10 && walked < .6 && most <= 2, $"village: who talks stands and does not turn to and fro ({answers} answers, at most {walked:0.00} m and {most} turns between two words)");
    }
    static void Hero(Action<bool, string> check)
    {
        var w = new GameWorld(World(), 3); while (w.WorldHour is < 9 or > 10) w.Step(); var hero = GameWorld.PlayerId;
        void Do(PlayerInput input, int ticks) { w.Input(input); for (var i = 0; i < ticks; i++) w.Step(); }
        // Picking by hand, until nothing is left; in some days the tree bears again.
        string tree = "tree-b"; int turns = 0; while (turns < 12 && GameWorld.LeftOn(Goods.Apple, w.State().PickedPlants.FirstOrDefault(p => p.Id == tree), w.State().WorldClockTicks!.Value) > 0) { Do(new() { Type = "pickPlant", TargetId = tree }, 240); turns++; }
        var s = w.State(); var apples = s.BagStacks.Where(b => b.ItemId == Goods.Apple).Sum(b => b.Quantity); var now = s.WorldClockTicks!.Value; var picked = s.PickedPlants.FirstOrDefault(p => p.Id == tree);
        check(apples > 0 && picked is not null && GameWorld.LeftOn(Goods.Apple, picked, now) == 0 && GameWorld.LeftOn(Goods.Apple, picked, now + 6 * 24 * Hour) == GameWorld.LeftOn(Goods.Apple, null, now), $"market: the hero picks a tree bare and in some days it bears again ({apples} apples)");
        // At the counter.
        var trader = People(s).First(n => n.CurrentRole == Trades.Trader); for (var i = 0; i < 40 && w.State().ShopNpcId is null; i++) Do(new() { Type = "interact", TargetId = trader.NpcId }, 60); s = w.State(); trader = People(s).First(n => n.NpcId == trader.NpcId);
        var offer = s.ShopOffers.FirstOrDefault(o => Goods.Baked.Contains(o.Id)); var gold = s.Gold; check(s.ShopNpcId == trader.NpcId && offer is { Price: > 0 } && s.ShopPurse == trader.Purse && s.ShopOffers.All(o => o.Quantity <= Has(trader, o.Id)), "market: the trader shows the hero what is really there");
        if (offer is null) return; Do(new() { Type = "buyItem", ItemId = offer.Id, Quantity = 1 }, 2); var after = w.State(); var seller = People(after).First(n => n.NpcId == trader.NpcId);
        check(after.Gold == gold - offer.Price && after.BagStacks.Any(b => b.ItemId == offer.Id) && Coins(after) == Coins(s) && Has(seller, offer.Id) <= Has(trader, offer.Id) - 1, $"market: what the hero buys leaves the stall and the coins go to the seller ({offer.Id} for {offer.Price})");
        var bid = after.ShopBids.FirstOrDefault(b => b.Id == Goods.Apple); if (bid is not null) { Do(new() { Type = "sellItem", ItemId = Goods.Apple }, 2); var sold = w.State(); check(sold.Gold == after.Gold + bid.Price && bid.Price <= 2 && Coins(sold) == Coins(after), $"market: the trader takes the hero's apples for coins of his own ({bid.Price})"); } else check(false, "market: the trader takes the hero's apples");
        // Eating takes time, a blow ends it.
        var hurt = w.State(); hurt = hurt with { Actors = [.. hurt.Actors.Select(a => a.Id == hero ? a with { Hp = 20 } : a)] }; var eater = GameWorld.Restore(World(), hurt, w.Tick, 3); double Hp() => eater.State().Actors[0].Hp; eater.Step(); var from = Hp();
        eater.Input(new() { Type = "use", ItemId = offer.Id }); for (var i = 0; i < 30; i++) eater.Step(); var middle = Hp(); var eating = eater.State().Meal is not null; for (var i = 0; i < 400; i++) eater.Step(); var full = Hp();
        check(eating && middle > from + .5 && middle < full && full > from + 3, $"market: food heals little by little ({from:0} → {middle:0.0} → {full:0})");
    }

    static void Rules(Action<bool, string> check)
    {
        var fight = World(false) with { Habitats = [], TerrainStrokes = [] }; fight = fight with { Characters = [fight.Characters[0], Man("thug", "hostile") with { AggroRadius = 12 }], Gameplay = fight.Gameplay! with { StartingItemIds = [Goods.BerryPie, Goods.BerryPie, Goods.BerryPie, Goods.BerryPie, Goods.BerryPie] }, Placements = [.. fight.Placements, new() { Id = "thug-1", AssetId = "house", SpaceId = "world-main", X = 57, Z = 112, Width = 1, Height = 1, Rotation = 0, Kind = "npc", Overrides = new() { Links = new() { DefinitionId = "thug" } } }] };
        var beaten = new GameWorld(fight, 3); beaten.Step(); beaten.Input(new() { Type = "use", ItemId = Goods.BerryPie }); var ate = false; var struck = false; for (var i = 0; i < 1400 && !struck; i++) { if (i % 60 == 59 && beaten.State().Meal is null) beaten.Input(new() { Type = "use", ItemId = Goods.BerryPie }); beaten.Step(); var at = beaten.State(); ate |= at.Meal is not null; struck = ate && at.Meal is null && at.Log.Any(e => e.Text.Contains("выбил еду", StringComparison.Ordinal)); }
        check(ate && struck, "market: a blow knocks the food out of the hands");
        foreach (var pictures in new[] { new[] { "dough_table", "basket_empty", "peel", "apple" }, [.. Goods.Baked.Concat(Goods.Gathered).SelectMany(g => new[] { Goods.PictureOf(g)!, Goods.Bulk(g)! })] }) check(pictures.All(p => Goods.FileOf(p) is not null), $"market: the pictures come with the game ({string.Join(", ", pictures.Where(p => Goods.FileOf(p) is null))})");
        var library = new ComposerPackLibrary(ComposerPackLibrary.DefaultRoot()).Index().Entries.Where(e => e.Pack == ComposerPackLibrary.MarketPack).ToList(); check(library.Count == 19 && library.First(e => e.Id == "market_v1_apple_tree").Height is > 4 and < 9, $"market: the oven, the stalls and the orchard are in the library ({library.Count})");
        var plain = new GameWorld(World(false), 3); for (var i = 0; i < 30 * Hour; i++) plain.Step(); var s = plain.State(); check(People(s).All(n => n.CurrentRole != Trades.Baker) && s.Actors.All(a => a.Work is not (GameWorld.Kneads or GameWorld.Bakes)), "market: no oven, no baker");
        check(Goods.Recipes.All(r => r.Of.Count > 0 && r.Many > 0) && FieldMotion.Works("knead") && FieldMotion.Works("bake") && FieldMotion.Works("gather") && !FieldMotion.Works("haul"), "market: every baked thing is made of something, and every work has its motion");
    }
}
