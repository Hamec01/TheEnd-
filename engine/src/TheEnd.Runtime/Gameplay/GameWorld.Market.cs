using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// The market. The trader stands at a stall all day; in the afternoon ploughmen and gatherers put out what they have to spare, the baker comes for flour and
/// berries, and everybody comes for food. Things and coins go from hand to hand: nothing is made and nothing vanishes in a deal. The hero buys and sells the same way.
/// </summary>
public sealed partial class GameWorld
{
    public const double MarketFrom = 15, MarketTo = 18;
    /// <summary>What a trader adds to what they paid, percent; how much food one keeps at home; how far beyond the counter one still is at the stall, metres.</summary>
    public const long TradersShare = 25, Larder = 3; public const double AtStall = 1.2;
    private const string StandJob = "stand", BuyJob = "buy:", SellJob = "sell:"; private const double Haggles = 1.6;

    /// <summary>A stall: where the seller stands, where the wares lie and where one comes to buy.</summary>
    private sealed record Stall((double X, double Z) Seller, (double X, double Z) Wares);
    /// <summary>What one has been at on the market today. Forgotten with the day, so it is not saved.</summary>
    private sealed class Errand { public int Day = -1; public bool Fed, Stocked; public int Stall = -1; public double Waited; public HashSet<string> Tried = new(StringComparer.Ordinal); }
    private readonly Dictionary<string, Errand> errands = new(StringComparer.Ordinal); private readonly Dictionary<string, int> paidDays = new(StringComparer.Ordinal);
    private Errand ErrandOf(string npcId)
    {
        if (!errands.TryGetValue(npcId, out var mine)) errands[npcId] = mine = new();
        if (mine.Day != (int)WorldDay) { mine.Day = (int)WorldDay; mine.Fed = mine.Stocked = false; mine.Stall = -1; mine.Waited = 0; mine.Tried.Clear(); }
        return mine;
    }

    // ---------- The place ----------
    private List<NpcSocialState> PeopleOf(Village village) => [.. npcStates.Values.Where(s => s.Alive && s.CurrentGoal == VillageLife && s.SettlementId == village.Land.Habitat.Id)];
    private Village? VillageOf(NpcSocialState who) => Villages.Find(v => v.Land.Habitat.Id == who.SettlementId);
    /// <summary>Stalls the author has put up, and beside them bare places on the ground round the square, so that there is always room for some sellers.</summary>
    private void FindStalls(Village village, List<(double X, double Z, double Width)> built)
    {
        var from = built.Count > 0 ? (X: built.Average(b => b.X), Z: built.Average(b => b.Z)) : village.Square;
        foreach (var (x, z, width) in built.OrderBy(b => Distance(b.X, b.Z, from.X, from.Z)).ThenBy(b => b.X)) foreach (var side in new[] { 1, -1 }) if (CanStand(x + side * (width / 2 + .3), z + .35)) { village.Stalls.Add(new((x + side * (width / 2 + .3), z + .35), (x, z + .55))); break; }
        for (var i = 0; village.Stalls.Count < 6 && i < 40; i++)
        {
            double x = from.X + (i % 8 / 2 + 1) * 3.6 * (i % 2 == 0 ? 1 : -1), z = from.Z + 1 + i / 8 * 2.8; if (!CanStand(x, z) || !CanStand(x + 1.6, z) || !CanStand(x - 1.6, z + .4) || !CanStand(x, z + 1.4) || village.Stalls.Any(s => Math.Abs(s.Wares.X - x) < 3.4 && Math.Abs(s.Wares.Z - z) < 2.4)) continue;
            village.Stalls.Add(new((x + 1.7, z), (x, z + .2)));
        }
    }
    private bool HasTrade(Village village) => PeopleOf(village).Any(s => s.CurrentRole is Trades.Trader or Trades.Baker or Trades.Gatherer);
    /// <summary>The stall one stands at now; null for who is not at one.</summary>
    private Stall? StallOf(NpcSocialState who) => VillageOf(who) is { } village && village.Stalls.Count > 0 ? who.CurrentRole == Trades.Trader ? village.Stalls[0] : errands.TryGetValue(who.NpcId, out var mine) && mine.Stall > 0 && mine.Stall < village.Stalls.Count && mine.Day == (int)WorldDay ? village.Stalls[mine.Stall] : null : null;
    private bool Stands(NpcSocialState who, out Actor actor) { actor = ResolveNpcActor(who)!; return actor is { Alive: true, Scared: false } && !Indoors(actor) && StallOf(who) is { } stall && Distance(actor.X, actor.Z, stall.Seller.X, stall.Seller.Z) < AtStall; }

    /// <summary>In whose yard a thing lies: a baker and a trader keep theirs at the shop, a seller has the wares with them, the rest is at home.</summary>
    private string KeyOf(NpcSocialState who, string item) => who.CurrentRole is Trades.Baker or Trades.Trader || ToSell(who, item) > 0 && StallOf(who) is not null ? who.NpcId : YardKey(who);
    private bool Owns(NpcSocialState who, string yard) => who.NpcId == yard || YardKey(who) == yard || who.HomePlacementId == yard;
    /// <summary>What a shop shows: the wares of a stall in two rows, the store of a bakery round its table. At night all of it is behind the door.</summary>
    private IEnumerable<YardStack> ShopHeaps(Village village, NpcSocialState who)
    {
        // The table stands there day and night, whoever comes may bake at it; the wares are taken in for the night.
        if (who.CurrentRole == Trades.Baker) { var (tx, tz) = BakehouseOf(village).Table; yield return new() { Id = Goods.Table, Owner = who.NpcId, X = tx, Z = tz, Quantity = 1 }; }
        if (WorldHour is < 6 or >= 20) yield break; var things = new[] { Goods.Bread, Goods.Flatbread, Goods.Vatrushka, Goods.BerryPie, Goods.ApplePie, Goods.MushroomPie, Goods.Apple, Goods.Berries, Goods.Mushrooms, Goods.Flour }; YardStack At(string item, double x, double z, long many) => new() { Id = item, Owner = who.NpcId, X = x, Z = z, Quantity = many };
        if (who.CurrentRole == Trades.Baker)
        {
            var house = BakehouseOf(village);
            foreach (var item in things) if (Stored(who, item) is > 0 and var many) if (village.Bakery is not { } bakery) yield return At(item, house.Places[item].X, house.Places[item].Z, many); else if (ShelfOf(bakery, item) is { } shelf) yield return At(item, shelf.X, shelf.Z, many);
        }
        else if (StallOf(who) is { } stall && WorldHour is >= 7 and < 19) // In the evening the wares are taken in.
        {
            var n = 0; foreach (var item in things.Append(Goods.Grain)) if ((who.CurrentRole == Trades.Trader ? Stored(who, item) : ToSell(who, item)) is > 0 and var many) { yield return At(item, stall.Wares.X + (n % 5 - 2) * .72, stall.Wares.Z + n / 5 * .62, many); n++; }
        }
    }

    // ---------- Prices ----------
    /// <summary>What one asks for a thing, in hundredths of a coin: the greedy always more, a trader with their share on top; nobody sells below the worth.</summary>
    private long Asked(NpcSocialState who, string item) => items[item].Price * (100 + (who.CurrentRole == Trades.Trader ? TradersShare : 0) + Math.Max(0, who.Personality.Greed) / 2 + Dearer(who, item));
    private long CostOf(NpcSocialState seller, string item, long count) => Math.Max(1, (Asked(seller, item) * count + 99) / 100);
    /// <summary>What one gives the hero for a thing: never more than its worth, the greedy less.</summary>
    private long GivesFor(NpcSocialState who, string item) => Supplied(who) ? SmithGives(who, item) : Math.Max(1, items[item].Price * (90 - Math.Max(0, who.Personality.Greed) / 4) / 100);

    /// <summary>What one has to spare.</summary>
    private static long ToSell(NpcSocialState who, string item) => who.CurrentRole switch
    {
        Trades.Farmer => item == Goods.Flour ? Stored(who, item) : 0,
        Trades.Gatherer => Goods.Gathered.Contains(item) ? Math.Max(0, Stored(who, item) - (item == Goods.Apple ? 2 : 0)) : 0,
        Trades.Baker => Goods.Baked.Contains(item) ? Math.Max(0, Stored(who, item) - (item == Goods.Bread ? 1 : 0)) : 0,
        Trades.Trader => Math.Max(0, Stored(who, item) - (item == Goods.Bread ? 1 : 0)), Trades.Smith => who.SuppliedDay is null || Goods.Is(item) || item == SmithGoods.Scrap ? 0 : Stored(who, item), _ => 0
    };
    private static bool Spares(NpcSocialState who) => who.Stock.Any(s => ToSell(who, s.Id) > 0);
    /// <summary>How many of a kind of food a village of this size is glad to see on the counter.</summary>
    private long EnoughOf(Village village) => 3 + PeopleOf(village).Count / 3;
    /// <summary>How many of a thing one still wants to buy for the trade.</summary>
    private long WantsOf(Village village, NpcSocialState who, string item)
    {
        long most = who.CurrentRole switch
        {
            Trades.Baker => item == Goods.Flour ? 14 + PeopleOf(village).Count * 3 / 2 : Purse(who) < 25 ? 0 : item switch { Goods.Berries => 8, Goods.Apple or Goods.Mushrooms => 6, _ => 0 },
            Trades.Trader => Goods.Baked.Contains(item) ? EnoughOf(village) : Purse(who) < 25 ? 0 : item switch { Goods.Apple => 6, Goods.Berries => 4, Goods.Mushrooms or Goods.Flour => 2, _ => 0 }, _ => 0
        };
        return Math.Max(0, most - Stored(who, item));
    }
    /// <summary>Things and coins change hands, as many as the buyer can pay.</summary>
    private long Deal(NpcSocialState buyer, NpcSocialState seller, string item, long count)
    {
        count = Math.Min(count, ToSell(seller, item)); long purse = buyer.Purse ?? 0; while (count > 0 && CostOf(seller, item, count) > purse) count--; if (count <= 0) return 0;
        var cost = CostOf(seller, item, count); Store(buyer.NpcId, item, count); Store(seller.NpcId, item, -count);
        npcStates[buyer.NpcId] = npcStates[buyer.NpcId] with { Purse = purse - cost }; npcStates[seller.NpcId] = npcStates[seller.NpcId] with { Purse = (seller.Purse ?? 0) + cost }; yardStates = null;
        if (ResolveNpcActor(buyer) is { } b && ResolveNpcActor(seller) is { } s && Distance(b, Player) < 14) { Face(s, b.X, b.Z); if (Dice(91) < .5) Speak(b, $"{Goods.Heap(item)}, {count}. Держи монеты."); else Speak(s, $"{Goods.Heap(item)}, {count}. С тебя {cost}."); }
        return count;
    }

    // ---------- The day of the market ----------
    /// <summary>Whether the afternoon calls one to the market: sellers for all of it, the baker for the first two hours, everybody else for an hour of their own.</summary>
    private bool GoesToMarket(NpcSocialState who, double clock)
    {
        if (clock is < MarketFrom or >= MarketTo || who.CurrentRole == Trades.Trader || VillageOf(who) is not { } village || village.Stalls.Count == 0 || !HasTrade(village)) return false;
        if (who.CurrentRole is Trades.Farmer or Trades.Gatherer) return clock < MarketTo - .25 && (Spares(who) || errands.TryGetValue(who.NpcId, out var mine) && mine.Day == (int)WorldDay && mine.Stall > 0);
        if (who.CurrentRole == Trades.Baker) return clock < MarketFrom + 2.3;
        var from = MarketFrom + .3 + Math.Floor(Whim(who, 7700 + (int)WorldDay) * 3.99) * .5; return clock >= from && clock < from + 1.1;
    }
    /// <summary>Everything a villager does about trade; true while they are at it.</summary>
    private bool TradeBrain(Actor actor, double dt)
    {
        if (!IsVillager(actor) || actor.ArenaRunId is not null || Indoors(actor) || !npcStates.TryGetValue(actor.Id, out var who) || who.CurrentGoal != VillageLife || VillageOf(who) is not { } village) return false;
        var role = who.CurrentRole; var ours = actor.JobId is { } job && (job == StandJob || job.StartsWith(BuyJob, StringComparison.Ordinal) || job.StartsWith(SellJob, StringComparison.Ordinal) || job.StartsWith(PickJob, StringComparison.Ordinal) || job.StartsWith(KneadJob, StringComparison.Ordinal) || job.StartsWith(BakeJob, StringComparison.Ordinal));
        if (!ours && !(actor.Load > 0 && actor.LoadItem is not null) && role is not (Trades.Trader or Trades.Baker or Trades.Gatherer) && who.CurrentActivity != "market") return false;
        if (actor.Scared || actor.Action != "idle") { actor.Work = null; return false; }
        if (ShopNpcId == actor.Id) { actor.Work = null; Face(actor, Player.X, Player.Z); return true; }
        if (ours && who.CurrentActivity is not ("work" or "market") && actor.Work is null or Hauls && actor.Load == 0) { LeaveTrade(actor); return false; }
        if (actor.Load > 0 && actor.LoadItem is not null || role == Trades.Gatherer && who.CurrentActivity == "work") return GathererWork(actor, village, who, dt);
        if (role == Trades.Baker && who.CurrentActivity == "work")
        {
            if (actor.JobId?.StartsWith(SellJob, StringComparison.Ordinal) == true) return SellTo(actor, village, who, dt);
            if (actor.JobId is null && Tick % 15 == 0 && Goods.Baked.Sum(i => ToSell(who, i)) is > 0 and var ready && (ready >= 5 || WorldHour >= 14) && BuyerFor(village, who) is { } trader) { DropField(actor); actor.JobId = SellJob + trader.NpcId; ErrandOf(actor.Id).Waited = 0; return true; }
            return BakerWork(actor, village, who, dt);
        }
        if (who.CurrentActivity != "market") return false;
        return MarketBrain(actor, village, who, dt);
    }
    private void LeaveTrade(Actor actor) { DropField(actor); if (actor.JobId is not TheftJob) actor.JobId = null; actor.Hauling = null; }
    private bool MarketBrain(Actor actor, Village village, NpcSocialState who, double dt)
    {
        var mine = ErrandOf(actor.Id); if (actor.JobId?.StartsWith(BuyJob, StringComparison.Ordinal) == true) return BuyFrom(actor, village, who, mine, dt); if (actor.JobId?.StartsWith(SellJob, StringComparison.Ordinal) == true) return SellTo(actor, village, who, dt);
        var sells = who.CurrentRole is Trades.Farmer or Trades.Gatherer;
        // The last batches of the day go to the trader's counter while people are still buying.
        if (who.CurrentRole == Trades.Baker && Tick % 15 == 0 && Goods.Baked.Sum(i => ToSell(who, i)) > 0 && BuyerFor(village, who) is { } counter && mine.Tried.Add("sell" + (int)(WorldHour * 2))) { actor.JobId = SellJob + counter.NpcId; mine.Waited = 0; return true; }
        // What is left at the end of the market goes to the trader.
        if (sells && Tick % 15 == 0 && WorldHour >= 17 && Spares(who) && BuyerFor(village, who) is { } trader && mine.Tried.Add("sell")) { actor.JobId = SellJob + trader.NpcId; mine.Waited = 0; return true; }
        if (Tick % 15 == 0 && NextSeller(actor, village, who, mine) is { } seller) { actor.JobId = BuyJob + seller.NpcId; mine.Waited = 0; return true; }
        if (!sells || !Spares(who) && mine.Stall < 0) return false; // Look about, chat: the routine takes them round the stalls.
        if (mine.Stall < 0)
        {
            var taken = PeopleOf(village).Where(s => s.NpcId != who.NpcId && errands.TryGetValue(s.NpcId, out var other) && other.Day == mine.Day).Select(s => errands[s.NpcId].Stall).ToHashSet(); mine.Stall = Enumerable.Range(1, Math.Max(0, village.Stalls.Count - 1)).Where(i => !taken.Contains(i)).DefaultIfEmpty(0).First(); if (mine.Stall == 0) { mine.Stall = -1; return false; }
            yardStates = null;
        }
        var stall = village.Stalls[mine.Stall]; actor.JobId = StandJob;
        if (Distance(actor.X, actor.Z, stall.Seller.X, stall.Seller.Z) > .35) { Hauling(actor, who); if (GoTo(actor, stall.Seller.X, stall.Seller.Z, dt)) return true; }
        actor.Work = null; actor.Hauling = null; if (Tick % 90 == 0) Face(actor, stall.Wares.X, stall.Wares.Z + 1); return true;
    }
    /// <summary>What is brought to be sold is seen in the arms.</summary>
    private static void Hauling(Actor actor, NpcSocialState who) { actor.Hauling = who.Stock.Where(s => ToSell(who, s.Id) > 0).MaxBy(s => s.Quantity)?.Id; actor.Work = actor.Hauling is null ? null : Hauls; }

    // ---------- Buying ----------
    private static long FoodOf(NpcSocialState who) => who.Stock.Where(s => Goods.Eaten(s.Id)).Sum(s => s.Quantity);
    /// <summary>What this one would buy from that one, the dearest wish first.</summary>
    private (string Item, long Count)? Wish(Village village, NpcSocialState who, NpcSocialState seller, Errand mine)
    {
        if (who.CurrentRole == Trades.Baker && !mine.Stocked)
            foreach (var item in new[] { Goods.Flour, Goods.Berries, Goods.Apple, Goods.Mushrooms })
                if (WantsOf(village, who, item) is > 0 and var want && ToSell(seller, item) > 0 && Purse(who) >= CostOf(seller, item, 1)) return (item, want);
        if (mine.Fed || FoodOf(who) >= Larder || who.CurrentRole == Trades.Baker) return null; var purse = Purse(who);
        // The poor look at the price, who has enough coins at the pie; and everyone has a taste of their own.
        var best = Goods.Baked.Append(Goods.Apple).Where(i => ToSell(seller, i) > 0 && CostOf(seller, i, 1) <= purse).OrderByDescending(i => (items[i].Heal ?? 0) * Math.Min(1, purse / 40.0) - CostOf(seller, i, 1) * (purse < 15 ? 6 : 1.5) + Whim(who, 8800 + (int)WorldDay * 16 + i.Length) * 30).FirstOrDefault();
        return best is null ? null : (best, Math.Min(2, Larder - FoodOf(who)));
    }
    private static long Purse(NpcSocialState who) => who.Purse ?? 0;
    private NpcSocialState? NextSeller(Actor actor, Village village, NpcSocialState who, Errand mine) =>
        PeopleOf(village).Where(s => s.NpcId != who.NpcId && !mine.Tried.Contains(s.NpcId) && (s.CurrentRole == Trades.Trader || StallOf(s) is not null) && Wish(village, who, s, mine) is not null).Select(s => (Seller: s, Wish: Wish(village, who, s, mine)!.Value))
            .OrderBy(s => Asked(s.Seller, s.Wish.Item) / (double)Math.Max(1, items[s.Wish.Item].Price)).ThenBy(s => s.Seller.NpcId, StringComparer.Ordinal).Select(s => s.Seller).FirstOrDefault();
    /// <summary>Up to the counter, a word, the coins; then the next thing, or on to the next stall.</summary>
    private bool BuyFrom(Actor actor, Village village, NpcSocialState who, Errand mine, double dt)
    {
        var seller = npcStates.GetValueOrDefault(actor.JobId![BuyJob.Length..]); if (seller is not { Alive: true } || StallOf(seller) is not { } stall || Wish(village, who, seller, mine) is not { } wish) { if (seller is not null) mine.Tried.Add(seller.NpcId); actor.JobId = null; return false; }
        double x = stall.Wares.X + (Whim(who, 31) - .5) * 2.2, z = stall.Wares.Z + 1.5; if (!CanStand(actor, x, z)) (x, z) = (stall.Wares.X, stall.Wares.Z + 1.3);
        actor.Work = null; if (Distance(actor.X, actor.Z, x, z) > .4 && GoTo(actor, x, z, dt)) return true;
        Face(actor, stall.Seller.X, stall.Seller.Z); mine.Waited += dt; if (Distance(actor.X, actor.Z, x, z) > 2.5) { mine.Tried.Add(seller.NpcId); actor.JobId = null; return true; }
        if (!Stands(seller, out _)) { if (mine.Waited > 8) { mine.Tried.Add(seller.NpcId); actor.JobId = null; mine.Waited = 0; } return true; } // Gone from the counter: wait a little, then give it up.
        if (mine.Waited < Haggles) return true; mine.Waited = 0;
        if (Deal(who, seller, wish.Item, wish.Count) == 0) mine.Tried.Add(seller.NpcId);
        who = npcStates[who.NpcId]; if (FoodOf(who) >= Larder) mine.Fed = true; return true;
    }

    // ---------- Selling to the trader ----------
    private NpcSocialState? BuyerFor(Village village, NpcSocialState who) => PeopleOf(village).Where(s => s.NpcId != who.NpcId && s.CurrentRole == Trades.Trader && Stands(s, out _) && who.Stock.Any(i => ToSell(who, i.Id) > 0 && WantsOf(village, s, i.Id) > 0 && Purse(s) >= CostOf(who, i.Id, 1))).OrderByDescending(Purse).FirstOrDefault();
    private bool SellTo(Actor actor, Village village, NpcSocialState who, double dt)
    {
        var mine = ErrandOf(actor.Id); var buyer = npcStates.GetValueOrDefault(actor.JobId![SellJob.Length..]); if (buyer is not { Alive: true } || StallOf(buyer) is not { } stall) { LeaveTrade(actor); return false; }
        double x = stall.Wares.X - 1.4, z = stall.Wares.Z + 1.2; if (!CanStand(actor, x, z)) (x, z) = (stall.Wares.X, stall.Wares.Z + 1.3);
        if (Distance(actor.X, actor.Z, x, z) > .5) { Hauling(actor, who); if (GoTo(actor, x, z, dt)) return true; if (Distance(actor.X, actor.Z, x, z) > 2.5) { LeaveTrade(actor); return true; } }
        actor.Work = actor.Hauling = null; Face(actor, stall.Seller.X, stall.Seller.Z); if ((mine.Waited += dt) < Haggles) return true; mine.Waited = 0;
        if (Stands(buyer, out _))
            foreach (var item in who.Stock.Select(s => s.Id).OrderBy(i => Stored(buyer, i)).ToList())
                if (WantsOf(village, npcStates[buyer.NpcId], item) is > 0 and var want && ToSell(npcStates[who.NpcId], item) > 0 && Deal(npcStates[buyer.NpcId], npcStates[who.NpcId], item, want) > 0) return true;
        LeaveTrade(actor); return true;
    }

    // ---------- Bread and wages ----------
    /// <summary>A meal begins: what is at home is eaten, the simplest first.</summary>
    private void Dine(string npcId)
    {
        var who = npcStates[npcId]; if (who.Stock.Where(s => Goods.Eaten(s.Id) && s.Quantity > 0).OrderBy(s => items[s.Id].Heal ?? 0).ThenBy(s => s.Id, StringComparer.Ordinal).LastOrDefault() is { } dish) Store(npcId, dish.Id, -1);
    }
    /// <summary>Smiths, herdsmen and the like work for their neighbours: in the evening those who have most pay them. So coins come back from the trader and the baker to those who buy from them.</summary>
    private void PayWages(Village village)
    {
        var day = (int)WorldDay; if (WorldHour < 14 || WorldHour >= 15 || paidDays.TryGetValue(village.Land.Habitat.Id, out var paid) && paid == day || !HasTrade(village)) return; paidDays[village.Land.Habitat.Id] = day;
        // The one with the thinnest purse is paid first.
        foreach (var hand in PeopleOf(village).Where(s => s.CurrentRole is not (Trades.Trader or Trades.Baker or Trades.Farmer or Trades.Gatherer or "") && !Skips(s, day)).OrderBy(Purse).ThenBy(s => s.NpcId, StringComparer.Ordinal))
        {
            var rich = PeopleOf(village).Where(s => s.NpcId != hand.NpcId).MaxBy(Purse); var poor = npcStates[hand.NpcId]; if (rich is null || Purse(rich) < 15 || Purse(rich) <= Purse(poor)) continue; var wage = Math.Clamp(Purse(rich) / 6, 3, 12);
            npcStates[rich.NpcId] = rich with { Purse = Purse(rich) - wage }; npcStates[poor.NpcId] = poor with { Purse = Purse(poor) + wage };
        }
    }
    /// <summary>A trade that already goes on does not begin with empty shelves.</summary>
    private void FirstStock(string npcId)
    {
        if (npcStates[npcId].CurrentRole is Trades.Trader or Trades.Baker) npcStates[npcId] = npcStates[npcId] with { Purse = Purse(npcStates[npcId]) + (npcStates[npcId].CurrentRole == Trades.Trader ? 60 : 30) };
        foreach (var (item, count) in npcStates[npcId].CurrentRole switch
        {
            Trades.Baker => new[] { (Goods.Flour, 14L), (Goods.Berries, 6), (Goods.Apple, 6), (Goods.Bread, 2) }, Trades.Trader => [(Goods.Bread, 4), (Goods.Flatbread, 4), (Goods.Vatrushka, 3), (Goods.ApplePie, 2), (Goods.Apple, 4)], Trades.Gatherer => [(Goods.Berries, 4), (Goods.Apple, 4)], _ => []
        }) Store(npcId, item, count);
    }

    // ---------- The hero ----------
    /// <summary>Whether this villager deals with the hero now, and what is for sale: a trader and a baker from the shop, a seller from the stall.</summary>
    private NpcSocialState? Dealer(Actor? npc) => SmithTrader(npc) is { } smith ? smith : npc is { Alive: true, Scared: false } && IsVillager(npc) && npc.Team != "hostile" && !Indoors(npc) && npcStates.TryGetValue(npc.Id, out var who) && (who.CurrentRole is Trades.Trader or Trades.Baker && WorldHour is >= 7 and < 20 || ShopNpcId == npc.Id || StallOf(who) is not null) ? who : null;
    private bool OpenStall(Actor npc)
    {
        if (Dealer(npc) is not { } who || !Offers(who).Any() && !Bids(who).Any()) return false; ShopNpcId = npc.Id; activeDialogue = null; spokeAt[npc.Id] = Tick;
        Event("dialogue", $"{who.Name}: {(who.CurrentRole == Trades.Baker ? "Ещё тёплое! Выбирай." : who.CurrentRole == Trades.Trader ? "Подходи, смотри, что есть." : "Своё, сегодня собрано.")}"); return true;
    }
    private IEnumerable<ShopOffer> Offers(NpcSocialState who) => who.Stock.Where(s => items.ContainsKey(s.Id) && ToSell(who, s.Id) > 0).OrderBy(s => Goods.Eaten(s.Id) ? 0 : 1).ThenByDescending(s => items[s.Id].Heal ?? 0).ThenBy(s => s.Id, StringComparer.Ordinal).Select(s => new ShopOffer { Id = s.Id, Quantity = ToSell(who, s.Id), Price = Marked(CostOf(who, s.Id, 1), ShopMarkup()) });
    /// <summary>What they take from the hero: a trader any food and stuff, a baker what goes into the dough.</summary>
    private long TakesFrom(NpcSocialState who, string item) => Supplied(who) ? SmithTakes(who, item) : VillageOf(who) is not { } village || !items.TryGetValue(item, out var known) ? 0 : who.CurrentRole == Trades.Trader ? Goods.Is(item) || known.Kind == "material" ? Math.Max(0, 20 - Stored(who, item)) : 0 : WantsOf(village, who, item);
    private IEnumerable<ShopOffer> Bids(NpcSocialState who) => bag.Select(s => s.ItemId).Distinct().Where(i => TakesFrom(who, i) > 0).Select(i => new ShopOffer { Id = i, Quantity = Math.Min(TakesFrom(who, i), Purse(who) / GivesFor(who, i)), Price = GivesFor(who, i) });
    private void BuyAt(NpcSocialState who, string id, long quantity)
    {
        var have = ToSell(who, id); if (have <= 0) { Event("error", "Этого уже нет."); return; } var bought = Make(items[id], Math.Clamp(quantity, 1, have)); var price = Marked(CostOf(who, id, 1), ShopMarkup()) * bought.Quantity;
        if (Gold < price) { Event("error", $"Не хватает золота: {Told(bought)} стоит {price}, у вас {Gold}."); return; }
        if (Fits(bought) < bought.Quantity) { Event("error", $"Не купить «{items[id].Name}»: {WhyNot(bought)}."); return; }
        Gold -= price; Store(who.NpcId, id, -bought.Quantity); npcStates[who.NpcId] = npcStates[who.NpcId] with { Purse = Purse(who) + price }; TakeIn(bought, $"Куплено за {price} золота");
    }
    private void SellAt(NpcSocialState who, string id)
    {
        var item = items[id]; var price = GivesFor(who, id);
        if (TakesFrom(who, id) <= 0) { Event("error", $"{who.Name}: такое мне не нужно."); return; } if (Purse(who) < price) { Event("error", $"{who.Name}: денег больше нет."); return; }
        RemoveItem(id); Gold += price; Store(who.NpcId, id, 1); npcStates[who.NpcId] = npcStates[who.NpcId] with { Purse = Purse(who) - price }; Event("item", $"Продано: {item.Name} (+{price} золота)."); RecheckQuests();
    }
}
