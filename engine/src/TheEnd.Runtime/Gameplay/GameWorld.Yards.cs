using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// The yard of a ploughman: sheaves are threshed with a flail into grain and straw, the grain is ground on a quern, and everything lies in the open by
/// their door. So it can be stolen too: whoever sees it remembers, and whoever does not finds the heap smaller.
/// </summary>
public sealed partial class GameWorld
{
    public const string Threshes = "thresh", Grinds = "grind", GrainItem = Goods.Grain, FlourItem = Goods.Flour, StrawItem = Goods.Straw;
    /// <summary>Sheaves threshed at one go and what each gives; grain ground at one go; grain a house keeps unground.</summary>
    public const long SheavesThreshed = 3, GrainOfSheaf = 2, GrainGround = 6, GrainKept = 4;
    /// <summary>From this hour the field waits and the yard has its turn.</summary>
    public const double YardFrom = 10;
    /// <summary>How far before them the sheaves lie and the quern stands, metres.</summary>
    public const double FloorReach = 1.55, QuernReach = .78;
    /// <summary>How near the hero takes things from a heap, metres.</summary>
    public const double StockReach = 1.3;
    private const string FloorJob = "floor:", QuernJob = "quern:";

    private sealed record Yard((double X, double Z) Sheaves, (double X, double Z) Straw, (double X, double Z) Grain, (double X, double Z) Flour, (double X, double Z) Quern, (double X, double Z) Floor, (double X, double Z) Baskets);
    private readonly Dictionary<string, Yard> yards = new(StringComparer.Ordinal);
    private (string Item, long? Count)? stealing;

    // ---------- Whose and where ----------
    private IEnumerable<NpcSocialState> Household(string yard) => npcStates.Values.Where(s => s.Alive && s.Stock.Count > 0 && Owns(s, yard));
    private long InYard(string yard, string item) => Household(yard).Where(s => KeyOf(s, item) == yard).Sum(s => Stored(s, item));
    /// <summary>Takes things from a yard, from whoever of the house has the most.</summary>
    private long TakeFrom(string yard, string item, long count, bool stolen = false)
    {
        var left = count;
        foreach (var who in Household(yard).Where(s => Stored(s, item) > 0 && KeyOf(s, item) == yard).OrderByDescending(s => Stored(s, item)).ThenBy(s => s.NpcId, StringComparer.Ordinal).ToList())
        {
            var some = Math.Min(left, Stored(who, item)); if (some <= 0) break; Store(who.NpcId, item, -some); left -= some;
            if (stolen) npcStates[who.NpcId] = npcStates[who.NpcId] with { Missing = (who.Missing ?? 0) + some };
        }
        return count - left;
    }
    private Yard YardFor(Village village, NpcSocialState who)
    {
        var key = YardKey(who); if (yards.TryGetValue(key, out var known)) return known;
        var from = Roofed(key) ? StepTo(key) : village.Beds.Count > 0 ? MiddleOf(village.Beds[0]) : village.Square; var taken = new List<(double X, double Z, double Wide)>();
        // The sheaves next to the door, the rest where there is room beside them; nobody's way in is blocked.
        if (Roofed(key)) return yards[key] = new(from, from, from, from, Place(.6), Place(1.1), from); // Only the work is done outside.
        return yards[key] = new(Place(.55, .5), Place(.65), Place(.5), Place(.5), Place(.6), Place(1.1), Place(.9));
        (double X, double Z) Place(double wide, double only = 0)
        {
            foreach (var down in only > 0 ? [only] : new[] { .5, 1.8, 3.1, 4.4 }) foreach (var far in new[] { 2.2, 3, 1.5, 4, 5.2, 6.4 }) foreach (var side in new[] { 1, -1 })
            {
                double x = from.X + side * far, z = from.Z + down; if (!CanStand(x, z) || wide > .5 && !(CanStand(x - wide, z) && CanStand(x + wide, z)) && only == 0 || taken.Any(t => Math.Abs(t.X - x) < t.Wide + wide && Math.Abs(t.Z - z) < .9)) continue;
                taken.Add((x, z, wide)); return (x, z);
            }
            return from;
        }
    }

    // ---------- Threshing and grinding ----------
    private static bool AtYard(Actor actor) => actor.JobId is { } id && (id.StartsWith(FloorJob, StringComparison.Ordinal) || id.StartsWith(QuernJob, StringComparison.Ordinal));
    /// <summary>What there is to do in the yard: grain that has gathered is ground, sheaves are threshed, then the rest of the grain. One at the flail, one at the quern.</summary>
    private string? YardTask(Actor actor, NpcSocialState who)
    {
        var yard = YardKey(who); long sheaves = InYard(yard, SheafItem), grain = InYard(yard, GrainItem) - GrainKept; bool Open(string job) => !actors.Any(a => a != actor && a.Alive && a.JobId == job + yard);
        if (grain >= GrainGround * 2 && Open(QuernJob)) return QuernJob + yard; if (sheaves >= SheavesThreshed && Open(FloorJob)) return FloorJob + yard; return grain > 0 && Open(QuernJob) ? QuernJob + yard : null;
    }
    private void YardWork(Actor actor, Village village, NpcSocialState who, double dt)
    {
        var place = YardFor(village, who); var thresh = actor.JobId!.StartsWith(FloorJob, StringComparison.Ordinal); var (x, z) = thresh ? place.Floor : place.Quern; var far = thresh ? FloorReach : QuernReach; var task = thresh ? Threshes : Grinds; var key = YardKey(who);
        if (actor.Work != task || actor.WorkDone == 0)
        {
            var side = actor.X < x ? -1 : 1; if (!CanStand(actor, x + side * far, z + .04)) side = -side; var at = (X: x + side * far, Z: z + .04);
            if (Distance(actor.X, actor.Z, at.X, at.Z) > .12)
            {
                actor.Work = null; if (GoTo(actor, at.X, at.Z, dt)) return;
                if (Distance(actor.X, actor.Z, at.X, at.Z) > .5) { DropField(actor); yardRests[actor.Id] = Tick + (long)(NoWayWait / TickSeconds); return; }
            }
            if (thresh ? InYard(key, SheafItem) == 0 : InYard(key, GrainItem) <= GrainKept) { DropField(actor); return; } // Taken from under their hands.
            actor.Work = task; actor.WorkDone = 0; actor.WorkTakes = (thresh ? 9 : 7) * (1.1 - who.Personality.Industriousness * .003);
        }
        Face(actor, x, z); actor.WorkDone += dt; if (actor.WorkDone < actor.WorkTakes) return;
        if (thresh) { var done = TakeFrom(key, SheafItem, SheavesThreshed); Store(actor.Id, GrainItem, done * GrainOfSheaf); Store(actor.Id, StrawItem, done); }
        else Store(actor.Id, FlourItem, TakeFrom(key, GrainItem, Math.Min(GrainGround, InYard(key, GrainItem) - GrainKept)));
        Enters(actor, key); actor.WorkDone = 0; actor.JobId = YardTask(actor, npcStates[actor.Id]); if (actor.JobId is null) DropField(actor);
    }
    private readonly Dictionary<string, long> yardRests = new(StringComparer.Ordinal);

    // ---------- Stealing ----------
    /// <summary>One thing, or without a number as many as can be carried.</summary>
    private void OrderStock(Actor hero, string? yard, string? item, long? count)
    {
        if (!hero.Alive) return;
        if (yard is null || item is null || HeapOf(yard, item) is null) { Event("error", "Здесь уже ничего нет."); return; }
        CancelWindup(hero); hero.Order = "stock"; hero.OrderTargetId = yard; stealing = (item, count);
    }
    private YardStack? HeapOf(string? yard, string item) => item is Goods.Quern or Goods.Table || Villages.Count == 0 ? null : YardStates().Find(s => s.Owner == yard && s.Id == item);
    private void StockOrders(Actor hero, double dt)
    {
        if (stealing is not { } wanted || HeapOf(hero.OrderTargetId, wanted.Item) is not { } heap) { hero.Order = "none"; Event("error", "Здесь уже ничего нет."); return; }
        if (Distance(hero.X, hero.Z, heap.X, heap.Z) > StockReach)
        {
            if (hero.Action != "idle" || GoTo(hero, heap.X, heap.Z, dt)) return;
            if (Distance(hero.X, hero.Z, heap.X, heap.Z) > InteractDistance) { hero.Order = "none"; Event("error", "Не подойти: путь перекрыт."); return; }
        }
        hero.Order = "none"; stealing = null; Face(hero, heap.X, heap.Z); Steal(heap, Math.Min(heap.Quantity, wanted.Count ?? heap.Quantity));
    }
    /// <summary>Who comes to their own yard sees that something is gone, though not who took it.</summary>
    private void MissThings()
    {
        foreach (var who in npcStates.Values.Where(s => s.Missing > 0 && s.Alive).ToList())
        {
            if (ResolveNpcActor(who) is not { Alive: true, Scared: false } actor || Indoors(actor) || Villages.Find(v => v.Land.Habitat.Id == who.SettlementId) is not { } village) continue;
            var place = who.CurrentRole == Trades.Baker ? BakehouseOf(village).Table : StallOf(who)?.Wares ?? DropOf(village, who); if (Distance(actor.X, actor.Z, place.X, place.Z) > 5) continue;
            npcStates[who.NpcId] = who with { Missing = null }; Learn(who.NpcId, "stock_stolen", who.CurrentRole is Trades.Baker or Trades.Trader ? who.NpcId : YardKey(who)); RecordNpcMemory(who.NpcId, "robbed", "unknown", $"Пропало добро: {who.Missing}.", 70);
            if (Distance(actor, Player) < 14) Shout(actor, "А ведь было больше! Кто-то ворует…");
            foreach (var theft in thefts.Where(t => Owns(who, t.Owner) && t.Stage == Hidden).ToList())
            {
                // The victim complains to a guard or to the neighbours; the thief has no name yet.
                Put(theft with { Stage = Missed }); if (CaseOf(actor) is null) Take(actor, theft with { Stage = Missed }, ReactionOf(who.Personality, true, GuardFor(actor) is not null) is Reports or Asks && GuardFor(actor) is not null ? Reports : Tells);
            }
        }
    }

    // ---------- What is seen ----------
    private IEnumerable<YardStack> HeapsOf(Village village, NpcSocialState who, IReadOnlyCollection<NpcSocialState> house)
    {
        var place = YardFor(village, who); var key = YardKey(who); long Of(string item) => house.Where(s => KeyOf(s, item) == key).Sum(s => Stored(s, item));
        if (Roofed(key))
        {
            // Behind the door: seen only by who goes in.
            foreach (var item in ShelfOrder) if ((Goods.Gathered.Contains(item) ? house.Where(s => s.CurrentRole == Trades.Gatherer && KeyOf(s, item) == key).Sum(s => Stored(s, item)) : Goods.Eaten(item) ? 0 : Of(item)) is > 0 and var kept && ShelfOf(key, item) is { } shelf) yield return new() { Id = item, Owner = key, X = shelf.X, Z = shelf.Z, Quantity = kept };
            if (house.Any(s => s.CurrentRole == Trades.Farmer) && village.Beds.Count > 0 || Of(GrainItem) > 0) yield return new() { Id = Goods.Quern, Owner = key, X = place.Quern.X, Z = place.Quern.Z, Quantity = 1 };
            yield break;
        }
        foreach (var (item, at) in new[] { (SheafItem, place.Sheaves), (StrawItem, place.Straw), (GrainItem, place.Grain), (FlourItem, place.Flour) }) if (Of(item) is > 0 and var many) yield return new() { Id = item, Owner = key, X = at.X, Z = at.Z, Quantity = many };
        var n = 0; foreach (var item in Goods.Gathered) if (house.Where(s => s.CurrentRole == Trades.Gatherer && KeyOf(s, item) == key).Sum(s => Stored(s, item)) is > 0 and var full) yield return new() { Id = item, Owner = key, X = place.Baskets.X + (n++ - 1) * .7, Z = place.Baskets.Z, Quantity = full };
        if (village.Beds.Count > 0 && house.Any(s => s.CurrentRole == Trades.Farmer) || Of(GrainItem) > 0) yield return new() { Id = Goods.Quern, Owner = key, X = place.Quern.X, Z = place.Quern.Z, Quantity = 1 };
    }
}
