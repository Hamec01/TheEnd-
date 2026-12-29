using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>The hero as a peasant: the whole way from bare earth to a loaf, hired and for themselves; and people get round the bend of a palisade.</summary>
static class LabourChecks
{
    const int Hour = 900;
    public static void Run(Action<bool, string> check)
    {
        var parts = new Action<Action<bool, string>>[] { Own, Hired, Mill, Oven, Corner }; var said = new List<(bool, string)>[parts.Length];
        Parallel.For(0, parts.Length, new ParallelOptions { MaxDegreeOfParallelism = 3 }, i => { var mine = said[i] = []; try { parts[i]((ok, text) => mine.Add((ok, text))); } catch (Exception e) { mine.Add((false, $"labour: part {i} broke: {e}")); } });
        foreach (var (ok, text) in said.SelectMany(s => s)) check(ok, text);
    }
    internal static ItemStack Stack(string id, long many) => new() { ItemId = id, Quantity = many, Parts = [], MassGrams = Goods.All.First(g => g.Id == id).MassGrams ?? 0 };
    static long Has(GameWorldState s, string id, bool? stolen = null) => s.BagStacks.Where(b => b.ItemId == id && (stolen is null || b.StolenFrom is not null == stolen)).Sum(b => b.Quantity);
    static GameWorldState With(GameWorldState s, params (string Id, long Many)[] things) => Packed(s, [.. things.Select(t => Stack(t.Id, t.Many))]);
    /// <summary>A save lists the bag twice: thing by thing and in heaps.</summary>
    internal static GameWorldState Packed(GameWorldState s, params ItemStack[] more) => s with { BagStacks = [.. s.BagStacks, .. more], Bag = [.. s.Bag, .. more.SelectMany(m => Enumerable.Repeat(m.ItemId, (int)m.Quantity))] };
    static bool Until(GameWorld w, double seconds, Func<GameWorldState, bool> done, Action<GameWorldState>? see = null) { for (var i = 0; i < seconds * 30; i++) { w.Step(); if (i % 5 != 0) continue; var s = w.State(); see?.Invoke(s); if (done(s)) return true; } return done(w.State()); }
    static (double X, double Z) Middle(FieldBed b) => ((b.X + .5) * GameWorld.BedMetres, (b.Z + .5) * GameWorld.BedMetres);
    static FieldBed Bed(GameWorldState s, FieldBed b) => s.Beds.First(x => x.X == b.X && x.Z == b.Z);
    static GameWorld Night(ProjectDocument p, Func<GameWorldState, GameWorldState> change, double hour = 22) { var w = StoreChecks.AtHour(p, hour); var b = Middle(w.State().Beds.OrderBy(b => b.X).ThenBy(b => b.Z).First()); return StoreChecks.Hero(p, w, b.X - 1.5, b.Z, change); }

    /// <summary>For oneself: plough, sow, wait, mow. Nobody else takes it, and nobody calls it theft.</summary>
    static void Own(Action<bool, string> check)
    {
        var p = StoreChecks.World(); var w = Night(p, s => s with { Beds = [.. s.Beds.Select(b => b with { Stage = GameWorld.Bare, Since = 0, Mine = null })] }); var first = w.State().Beds.OrderBy(b => b.X).ThenBy(b => b.Z).First(); var (x, z) = Middle(first);
        w.Input(new() { Type = "workBed", X = x, Z = z }); w.Step(); var refused = w.State().Actors[0].Work is null && !Until(w, 3, s => s.Actors[0].Work is not null);
        w = Night(p, s => With(s, (Goods.Hoe, 1), (Goods.Scythe, 1), (Goods.Grain, 3)) with { Beds = [.. s.Beds.Select(b => b with { Stage = GameWorld.Bare, Since = 0, Mine = null })] }); check(refused && LabourWords.Bed(w.State(), x, z) is { Works: true, Good: true }, "labour: without a hoe nothing is ploughed, with one it can be");
        var tools = new HashSet<string>(); w.Input(new() { Type = "workBed", X = x, Z = z }); var row = Until(w, 60, s => s.Beds.Count(b => b.Stage == GameWorld.Plowed) >= 3, s => { if (s.Actors[0].Work is { } work && s.Actors[0].WorkShare is > 0 && s.Actors[0].WorkBed is not null) tools.Add(work); });
        w.Input(new() { Type = "moveTo", X = x - 1.5, Z = z }); w.Step(); w.Step(); var left = w.State().Actors[0]; var many = w.State().Beds.Count(b => b.Stage == GameWorld.Plowed); Until(w, 9, _ => false); check(row && tools.Contains(GameWorld.Ploughs) && left.Work is null && w.State().Beds.Count(b => b.Stage == GameWorld.Plowed) == many, $"labour: one click works a strip bed after bed, a step away ends it ({many} beds)");
        var tilled = w.State().Beds.Where(b => b.Stage == GameWorld.Plowed).ToList(); var (px, pz) = Middle(tilled[0]); w.Input(new() { Type = "workBed", X = px, Z = pz }); var sown = Until(w, 40, s => s.Beds.Count(b => b.Stage == GameWorld.Sown && b.Mine == true) >= 3); Until(w, 8, _ => false);
        var s = w.State(); check(sown && Has(s, Goods.Grain) == 0 && s.Beds.Count(b => b.Stage == GameWorld.Sown) == 3 && LabourWords.Bed(s, Middle(s.Beds.First(b => b.Stage == GameWorld.Sown)).X, Middle(s.Beds.First(b => b.Stage == GameWorld.Sown)).Z)?.Text.StartsWith("Ваша") == true, "labour: a bed for every grain, then there is nothing to sow");
        // Ripe and through a whole working day: the ploughmen leave it alone. The save keeps whose it is.
        var ripe = GameWorld.Restore(p, s with { Beds = [.. s.Beds.Select(b => b.Mine == true ? b with { Since = (s.WorldClockTicks ?? 0) - (long)(GameWorld.WheatDays * 24 * Hour) } : b)] }, w.Tick, 3); for (var i = 0; i < 17 * Hour; i++) ripe.Step(); var kept = ripe.State().Beds.Count(b => b.Mine == true && b.Stage == GameWorld.Sown);
        var mine = ripe.State().Beds.First(b => b.Mine == true); var (mx, mz) = Middle(mine); ripe = StoreChecks.Hero(p, ripe, mx - 1.5, mz); ripe.Input(new() { Type = "workBed", X = mx, Z = mz }); var mown = Until(ripe, 45, t => Has(t, Goods.Sheaf, false) >= 3); s = ripe.State();
        check(kept == 3 && mown && s.Thefts.Count == 0 && s.HelpOwed is null && Has(s, Goods.Grain) == 3, $"labour: what the hero has sown is the hero's to mow ({kept}, {Has(s, Goods.Sheaf)} sheaves, {s.Thefts.Count} thefts)");
        var late = GameWorld.Restore(p, s with { Beds = [.. s.Beds.Select(b => b with { Stage = GameWorld.Sown, Mine = true, Since = -20 * 24 * Hour })] }, ripe.Tick, 3); check(!GameWorld.IsMine(late.State().Beds[0], late.State().WorldClockTicks ?? 0), "labour: a field forgotten for days is anybody's again");
    }

    /// <summary>For the village: its tools and seed, coins for beds and sheaves; what is not brought by night is stolen.</summary>
    static void Hired(Action<bool, string> check)
    {
        var p = StoreChecks.World(); GameWorldState Hire(GameWorldState s, string stage) => s with { HelpDay = s.WorldDay, Beds = [.. s.Beds.Select(b => b with { Stage = stage, Mine = null, Since = -10_000_000 })], NpcSocialStates = [.. s.NpcSocialStates.Select(n => n.CurrentRole == Trades.Farmer ? n with { Purse = 50, Stock = [.. n.Stock.Where(i => i.Id != Goods.Seed), new() { Id = Goods.Seed, Quantity = 10 }] } : n)] };
        var w = Night(p, s => Hire(s, GameWorld.Bare), 14); var bed = w.State().Beds.OrderBy(b => b.X).ThenBy(b => b.Z).First(); var (x, z) = Middle(bed); var gold = w.State().Gold; w.Input(new() { Type = "workBed", X = x, Z = z }); var ploughed = Until(w, 14, s => Bed(s, bed).Stage != GameWorld.Bare); var paid = w.State().Gold - gold;
        w = Night(p, s => Hire(s, GameWorld.Plowed), 14); gold = w.State().Gold; w.Input(new() { Type = "workBed", X = x, Z = z }); var sown = Until(w, 12, s => s.Gold > gold); check(ploughed && paid == GameWorld.BedPay && sown && Has(w.State(), Goods.Grain) == 0 && Bed(w.State(), bed).Mine is null, $"labour: the hired one ploughs and sows with the tools and seed of the village, a coin a bed ({paid})");
        w = Night(p, s => Hire(s, GameWorld.Sown), 14); w.Input(new() { Type = "workBed", X = x, Z = z }); var mown = Until(w, 40, s => s.HelpOwed is >= 3); w.Input(new() { Type = "stop" }); w.Step(); var owed = w.State().HelpOwed; var again = GameWorld.Restore(p, w.State(), w.Tick, 3).State().HelpOwed; w.Input(new() { Type = "workYard", TargetId = "barn", ItemId = GameWorld.Threshes }); w.Step(); var keeps = w.State().Actors[0].Order != GameWorld.Labours;
        check(mown && owed == again && keeps && w.State().Thefts.Count == 0, $"labour: sheaves mown for the village are for its barn, not for the hero's flail ({owed})");
        var farmer = w.State().NpcSocialStates.First(n => n.CurrentRole == Trades.Farmer).NpcId; var at = w.State().Actors.First(a => a.Id == farmer); var hand = StoreChecks.Hero(p, w, at.X + 1, at.Z + .5); for (var i = 0; i < 25 && hand.State().ActiveDialogue?.DialogueId != GameWorld.HelpTalk; i++) { hand.Input(new() { Type = "interact", TargetId = farmer }); Until(hand, 1, _ => false); }
        gold = hand.State().Gold; var offers = hand.State().ActiveDialogue?.Choices.Any(c => c.Id == "bring") == true; hand.Input(new() { Type = "chooseDialogue", DialogueId = GameWorld.HelpTalk, ChoiceId = "bring" }); Until(hand, .3, _ => false); check(offers && hand.State().HelpOwed is null && Has(hand.State(), Goods.Sheaf) == 0 && hand.State().Gold == gold + owed, "labour: the ploughman takes the sheaves from the hero's hands too");
        Until(w, 6 * 30, s => s.WorldHour >= 20 && s.HelpOwed is null, null); var night = w.State(); check(night.WorldHour >= 20 && Has(night, Goods.Sheaf, true) == owed && night.Thefts.Count == 1, $"labour: what is kept overnight is stolen ({night.WorldHour} h, {Has(night, Goods.Sheaf, true)})");
    }

    /// <summary>Sheaves to grain, grain to flour, flour to a loaf; a stolen sheaf makes a stolen loaf.</summary>
    static void Mill(Action<bool, string> check)
    {
        var p = StoreChecks.World(); var w = Night(p, s => With(s, (Goods.Flail, 1), (Goods.Sheaf, 4)), 20); var quern = w.State().YardStacks.First(y => y.Id == Goods.Quern); w = StoreChecks.Hero(p, w, quern.X + 2, quern.Z + 1); var seen = new HashSet<string>(); void See(GameWorldState s) { if (s.Actors[0] is { Work: { } work, WorkShare: > 0, Moving: false }) seen.Add(work); }
        check(LabourWords.At(w.State(), Goods.Quern) is [{ What: GameWorld.Threshes }, { What: null }], "labour: at the quern one is offered what can be done there");
        w.Input(new() { Type = "workYard", TargetId = quern.Owner, ItemId = GameWorld.Threshes }); var threshed = Until(w, 40, s => Has(s, Goods.Sheaf) == 0 && s.Actors[0].Order == "none", See); var grain = Has(w.State(), Goods.Grain); var straw = Has(w.State(), Goods.Straw);
        w.Input(new() { Type = "workYard", TargetId = quern.Owner, ItemId = GameWorld.Grinds }); var ground = Until(w, 40, s => Has(s, Goods.Grain) == 0 && s.Actors[0].Order == "none", See); var flour = Has(w.State(), Goods.Flour); check(threshed && ground && grain == 4 * GameWorld.GrainOfSheaf && straw == 4 && flour == grain && seen.SetEquals([GameWorld.Threshes, GameWorld.Grinds]), $"labour: four sheaves are threshed and ground to the last ({grain} grain, {straw} straw, {flour} flour)");
        // By day, beside the baker.
        var day = StoreChecks.AtHour(p, 9); var table = day.State().YardStacks.First(y => y.Id == Goods.Table); day = StoreChecks.Hero(p, day, table.X + 2, table.Z + 1.5, s => Packed(s, Stack(Goods.Flour, 4) with { StolenFrom = "barn" })); seen.Clear(); check(LabourWords.At(day.State(), Goods.Table).Any(r => r.What == Goods.Bread), "labour: at the baker's table one is offered what there is flour for");
        day.Input(new() { Type = "workYard", TargetId = table.Owner, ItemId = Goods.Bread }); var baked = Until(day, 60, s => Has(s, Goods.Bread) >= 4, See); check(baked && Has(day.State(), Goods.Flour) == 0 && Has(day.State(), Goods.Bread, true) == 4 && seen.SetEquals([GameWorld.Kneads, GameWorld.Bakes]), $"labour: the hero kneads and bakes, and of stolen flour comes a stolen loaf ({Has(day.State(), Goods.Bread)})");
        var trader = day.State().NpcSocialStates.First(n => n.CurrentRole == Trades.Trader); check(Goods.Tools.All(t => trader.Stock.Any(i => i.Id == t && i.Quantity > 0)) && Goods.Tools.All(t => Goods.FileOf(Goods.PictureOf(t)!) is not null), "labour: the trader has a hoe, a scythe and a flail, each with its picture");
    }

    /// <summary>An oven drawn wider than an arm is long: the hero gets to it from every side and does not run to and fro before it.</summary>
    static void Oven(Action<bool, string> check)
    {
        var p = StoreChecks.World(); p = p with { Prefabs = [.. p.Prefabs.Select(q => q.Id.EndsWith("_oven", StringComparison.Ordinal) ? q with { Components = q.Components with { Physics = new() { Shape = "box", Solid = true, Width = 2.45, Depth = 1.1, Radius = 1.22 } } } : q)] }; var day = StoreChecks.AtHour(p, 9); var table = day.State().YardStacks.First(y => y.Id == Goods.Table); var oven = p.Placements.First(q => q.Id == "oven"); var foot = oven.Z + oven.Height / 2;
        var (tries, baked, most) = (0, 0, 0); var blocked = !day.CanStand(oven.X - 1.35, foot + .35) && !day.CanStand(oven.X + 1.35, foot + .35);
        foreach (var (x, z) in new[] { (oven.X - 4, foot + 1), (oven.X + 4, foot + 1), (oven.X, foot + 4), (oven.X - 1, foot - 3.5) })
        {
            if (!day.CanStand(x, z)) continue; tries++; var w = StoreChecks.Hero(p, day, x, z, s => With(s, (Goods.Flour, 2))); w.Input(new() { Type = "workYard", TargetId = table.Owner, ItemId = Goods.Bread }); var turns = 0; double last = 0, was = x;
            if (Until(w, 45, s => Has(s, Goods.Bread) > 0, s => { var step = s.Actors[0].X - was; was = s.Actors[0].X; if (Math.Abs(step) < .02) return; if (last * step < 0) turns++; last = step; })) baked++; most = Math.Max(most, turns);
        }
        var night = StoreChecks.AtHour(p, 22); var late = night.State(); check(late.YardStacks.Count(y => y.Id == Goods.Table) == 1 && !late.YardStacks.Any(y => Goods.Baked.Contains(y.Id)), "labour: at night the baker's table stands where it was, the wares are taken in");
        var baker = StoreChecks.Hero(p, night, oven.X, foot + 4, s => With(s, (Goods.Flour, 2))); baker.Input(new() { Type = "workYard", TargetId = table.Owner, ItemId = Goods.Bread }); check(Until(baker, 45, s => Has(s, Goods.Bread) > 0), "labour: one can bake at night too");
        check(blocked && tries >= 3 && baked == tries && most <= 4, $"labour: at a wide oven the hero bakes from wherever they come ({baked} of {tries}, {most} turns, {(blocked ? "wide" : "narrow")})");
    }

    /// <summary>The outer side of a blunt bend of a palisade: everybody who has to get inside does, and does not tread there.</summary>
    static void Corner(Action<bool, string> check)
    {
        var p = StoreChecks.World(); var town = new GameWorld(p, 3); town.Step(); town.Step(); var s0 = town.State(); var beds = s0.Beds.Select(Middle).ToList(); double left = beds.Min(b => b.X) - 9, right = beds.Max(b => b.X) + 9, top = beds.Min(b => b.Z) - 9, low = beds.Max(b => b.Z) + 14;
        var kind = Walls.Kinds.First(k => k.Id.Contains("palisade")).Id; (double X, double Z)[] at = [(right, top), (right, low - 7), (right - 3, low - .5), (left + 5, low), (left, low - 4), (left, top)];
        var walled = p with { Walls = [new WallLine { Id = "fence", Kind = kind, Points = [.. at.Select(q => new WorldPoint { X = q.X, Z = q.Z })] }] }; var clock = StoreChecks.AtHour(walled, 9); var folk = clock.State().NpcSocialStates.Where(n => n.CurrentRole == Trades.Farmer).Select(n => n.NpcId).ToHashSet(); var stuck = 0; var tries = 0; var where = "";
        foreach (var (x, z) in new[] { (left + 4, low + 1.2), (left + 5.2, low + 1), (left + 2.8, low - .6), (right - 2, low + .4), (right + .9, low - 6) })
        {
            var w = StoreChecks.Hero(walled, clock, left + 12, top + 4, s => s with { Actors = [.. s.Actors.Select(a => folk.Contains(a.Id) ? a with { X = x, Z = z } : a)] }); if (!w.CanStand(folk.First(), x, z)) continue; var near = folk.ToDictionary(f => f, _ => 0);
            for (var i = 0; i < 40 * 30; i++) { w.Step(); if (i % 30 != 0) continue; foreach (var a in w.State().Actors.Where(a => folk.Contains(a.Id))) if (Math.Abs(a.X - x) + Math.Abs(a.Z - z) < 5) near[a.Id]++; }
            tries += near.Count; foreach (var n in near.Values.Where(n => n > 25)) { stuck++; where += $" {x - left:0.0},{z - low:0.0}:{n}"; }
        }
        check(tries >= 4 && stuck == 0, $"labour: nobody treads on the spot at the bend of a palisade ({stuck} of {tries}{where})");
    }
}
