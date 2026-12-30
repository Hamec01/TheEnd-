using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// Fields: land painted as <see cref="TerrainMaterials.Field"/> near a village is parted into beds. A ploughman breaks the ground, sows, and when
/// the wheat is ripe mows it and carries the sheaves home; the stubble is ploughed again. Growing is worked out from the clock, so a field nobody
/// looks at costs nothing. Everyone of a village has a purse and a store of their own; a house has room for so many families.
/// </summary>
public sealed partial class GameWorld
{
    public const string Bare = "bare", Plowed = "plowed", Sown = "sown", Stubble = "stubble";
    public const string Ploughs = "plough", Sows = "sow", Reaps = "reap", CarriesSheaves = "carry";
    public const string SheafItem = Goods.Sheaf, SeedItem = Goods.Seed;
    /// <summary>The side of a bed, metres; how long wheat grows, days of the world; how many sheaves are carried at once.</summary>
    public const double BedMetres = 2, WheatDays = 2;
    public const long SheavesAtOnce = 3;
    /// <summary>One movement of the hoe, of the sowing hand and of the scythe, seconds.</summary>
    public const double FieldStroke = 1.5;
    /// <summary>A house whose picture covers more than this, square metres, takes two families; any other takes one.</summary>
    public const double BigHouse = 160;
    private const int MostBeds = 600; private const string BedJob = "bed:";

    private readonly Dictionary<(long X, long Z), FieldBed> beds = []; private readonly Dictionary<(long X, long Z), long> bedsPutOff = [];
    private List<FieldBed>? bedStates; private List<YardStack>? yardStates;
    private long Clock => Tick + hourOffsetTicks;

    /// <summary>How far the wheat of a bed has come, 0..1; ripe at one.</summary>
    public static double Grown(FieldBed bed, long clock) => bed.Stage == Sown ? Math.Clamp((clock - bed.Since) / (WheatDays * 24 * TicksPerHour), 0, 1) : 0;
    /// <summary>Which of the six pictures of wheat stands on a bed; 0 is none.</summary>
    public static int WheatLook(FieldBed bed, long clock) => bed.Stage switch
    {
        Stubble => 6, Sown => Grown(bed, clock) switch { >= 1 => 5, >= .65 => 4, >= .35 => 3, >= .12 => 2, _ => 1 }, _ => 0
    };
    private static (double X, double Z) MiddleOf((long X, long Z) bed) => ((bed.X + .5) * BedMetres, (bed.Z + .5) * BedMetres);
    private static string BedKey((long X, long Z) bed) => $"{BedJob}{bed.X}_{bed.Z}";
    private static bool AtBed(Actor actor) => actor.JobId?.StartsWith(BedJob, StringComparison.Ordinal) == true;
    private static (long X, long Z)? BedOf(Actor actor) => AtBed(actor) && actor.JobId![BedJob.Length..].Split('_') is [var x, var z] && long.TryParse(x, out var bx) && long.TryParse(z, out var bz) ? (bx, bz) : null;

    // ---------- The land ----------
    /// <summary>The beds of a village. A field met for the first time has long been worked: its strips are of every age.</summary>
    private void FindBeds(Village village, HabitatArea range)
    {
        if (range.Empty) return; long First(double at) => Math.Max(0, (long)Math.Floor((at - VillageReach) / BedMetres)); long Last(double at, double end) => (long)Math.Floor((Math.Min(at + VillageReach, end) - .01) / BedMetres);
        for (var z = First(range.Top); z <= Last(range.Bottom, Depth); z++)
            for (var x = First(range.Left); x <= Last(range.Right, Width) && village.Beds.Count < MostBeds; x++)
            {
                var (mx, mz) = MiddleOf((x, z)); if (covers.GroundAt(mx, mz)?.Id != TerrainMaterials.Field || !range.Near(mx, mz, VillageReach) || !IsField(mx, mz)) continue;
                village.Beds.Add((x, z)); if (beds.ContainsKey((x, z))) continue;
                long Ago(double share) => Clock - (long)(share * WheatDays * 24 * TicksPerHour);
                beds[(x, z)] = (z % 7) switch
                {
                    0 => Bed(x, z, Sown, Ago(1)), 1 => Bed(x, z, Sown, Ago(.8)), 2 => Bed(x, z, Sown, Ago(.45)), 3 => Bed(x, z, Sown, Ago(.2)), 4 => Bed(x, z, Plowed, Clock), 5 => Bed(x, z, Stubble, Clock), _ => Bed(x, z, Bare, Clock)
                };
                bedStates = null;
            }
    }
    /// <summary>A bed is a field to its edges, not only in the middle.</summary>
    private bool IsField(double x, double z)
    {
        foreach (var (dx, dz) in new[] { (-.7, -.7), (.7, -.7), (-.7, .7), (.7, .7) }) if (covers.GroundAt(x + dx, z + dz)?.Id != TerrainMaterials.Field) return false;
        return true;
    }
    private static FieldBed Bed(long x, long z, string stage, long since) => new() { X = x, Z = z, Stage = stage, Since = since };
    private void Turn((long X, long Z) bed, string stage) { beds[bed] = Bed(bed.X, bed.Z, stage, Clock); bedStates = null; }

    // ---------- Houses, purses and stores ----------
    /// <summary>How many families a house has room for.</summary>
    public static int FamiliesIn(double width, double height) => width * height >= BigHouse ? 2 : 1;
    /// <summary>A home for one who settles: a man and a woman to a family, houses before shops, the emptiest first. When every place is taken they crowd together.</summary>
    private string? HomeFor(Village village, bool woman)
    {
        var living = npcStates.Values.Where(s => s.Alive && s.Purse is not null && s.SettlementId == village.Land.Habitat.Id && s.HomePlacementId is not null).GroupBy(s => s.HomePlacementId!).ToDictionary(g => g.Key, g => (All: g.Count(), Same: g.Count(s => IsWoman(s.CharacterId) == woman)));
        return village.Homes.Select(d => d.PlacementId).Distinct().Select((id, order) =>
        {
            var room = placements.TryGetValue(id, out var p) ? FamiliesIn(p.Placement.Width, p.Placement.Height) : 1; var (all, same) = living.GetValueOrDefault(id);
            return (Id: id, Full: same >= room, House: village.Dwellings.Contains(id), Share: all / (double)room, Same: same / (double)room, Order: order);
        }).OrderBy(h => h.Full).ThenBy(h => !h.House).ThenBy(h => h.Same).ThenByDescending(h => h.Share).ThenBy(h => h.Order).Select(h => h.Id).FirstOrDefault();
    }
    private long FirstPurse(NpcSocialState who) => 10 + (long)(Whim(who, 60) * 20);
    /// <summary>A field must not lie idle because nobody's heart is in it: who minds it least takes it up, rather one whose trade has other hands.</summary>
    private void FindFarmer(Village village)
    {
        if (village.Beds.Count == 0) return; var people = npcStates.Values.Where(s => s.Alive && s.CurrentGoal == VillageLife && s.SettlementId == village.Land.Habitat.Id).ToList(); if (people.Count == 0) return;
        var who = people.OrderBy(s => s.CurrentRole.Length > 0 && people.Count(o => o.CurrentRole == s.CurrentRole) == 1).ThenBy(s => Trades.ByHeart(s.Personality).ToList().FindIndex(t => t.Id == Trades.Farmer)).ThenBy(s => s.NpcId, StringComparer.Ordinal).First();
        npcStates[who.NpcId] = who with { CurrentRole = Trades.Farmer, CurrentActivity = "idle", Needs = who.Needs with { JobSatisfaction = 65 } }; spots.Remove(who.NpcId);
    }
    /// <summary>The chain from the ear to the loaf must not break: where there is an oven somebody bakes, where there is a stall somebody trades, and somebody gathers.</summary>
    private void FindHands(Village village)
    {
        if (!HasMarket(village)) return; var people = PeopleOf(village); if (people.Count < 4) return;
        foreach (var trade in new[] { Trades.Baker, Trades.Trader, Trades.Gatherer })
        {
            if (!village.Work.ContainsKey(trade) || people.Any(s => s.CurrentRole == trade)) continue; bool Needed(string role) => role is Trades.Farmer or Trades.Baker or Trades.Trader or Trades.Gatherer;
            var who = people.Where(s => !Needed(s.CurrentRole) || people.Count(o => o.CurrentRole == s.CurrentRole) > 1).OrderBy(s => s.CurrentRole.Length > 0 && people.Count(o => o.CurrentRole == s.CurrentRole) == 1).ThenBy(s => Trades.ByHeart(s.Personality).ToList().FindIndex(t => t.Id == trade)).ThenBy(s => s.NpcId, StringComparer.Ordinal).FirstOrDefault(); if (who is null) return;
            npcStates[who.NpcId] = who with { CurrentRole = trade, CurrentActivity = "idle", Needs = who.Needs with { JobSatisfaction = 65 } }; spots.Remove(who.NpcId); if (who.CurrentRole == Trades.Farmer) LeaveHarvest(village, who.NpcId); if (who.Stock.Count == 0) FirstStock(who.NpcId); people = PeopleOf(village);
        }
    }
    private static bool HasMarket(Village village) => village.Stalls.Count > 0;
    private static long Stored(NpcSocialState who, string item) => who.Stock.FirstOrDefault(s => s.Id == item)?.Quantity ?? 0;
    private void Store(string npcId, string item, long more)
    {
        if (!npcStates.TryGetValue(npcId, out var who)) return; var now = Math.Max(0, Stored(who, item) + more);
        npcStates[npcId] = who with { Stock = [.. who.Stock.Where(s => s.Id != item), .. now > 0 ? new[] { new StockEntry { Id = item, Quantity = now } } : []] }; if (item != SeedItem) yardStates = null;
    }
    // ---------- The work ----------
    private bool IsFarmer(Actor actor) => IsVillager(actor) && actor.ArenaRunId is null && !Indoors(actor) && npcStates.TryGetValue(actor.Id, out var who) && (actor.Load > 0 && actor.LoadItem is null || who is { CurrentRole: Trades.Farmer, CurrentActivity: "work" });
    private static void DropField(Actor actor) { actor.Work = null; actor.WorkDone = actor.WorkTakes = 0; if (AtBed(actor) || AtYard(actor)) actor.JobId = null; }
    private void FarmerBrain(Actor actor, double dt)
    {
        if (actor.Scared || actor.Action != "idle") { actor.Work = null; return; }
        if (activeDialogue is not null && Distance(actor, Player) < InteractDistance + 1) { actor.Work = null; return; } // Talking: the work waits.
        var who = npcStates[actor.Id]; var village = Villages.Find(v => v.Land.Habitat.Id == who.SettlementId); if (village is null) { DropField(actor); return; }
        var works = who is { CurrentRole: Trades.Farmer, CurrentActivity: "work" }; if (!works) DropField(actor);
        var bed = BedOf(actor); if (bed is { } known && (!beds.TryGetValue(known, out var state) || TaskForPeasant(state) is null)) { DropField(actor); bed = null; }
        if (bed is null && (actor.Load >= SheavesAtOnce || actor.Load > 0 && (!works || !village.Beds.Any(b => TaskForPeasant(beds[b]) == Reaps) || WorldHour >= YardFrom && YardTask(actor, who) is not null))) { CarryHome(actor, village, who, dt); return; }
        if (AtYard(actor)) { YardWork(actor, village, who, dt); return; }
        if (bed is null)
        {
            if (works && Tick % 5 == 0 && !(yardRests.TryGetValue(actor.Id, out var rests) && rests > Tick) && (WorldHour >= YardFrom || NextBed(actor, village) is null) && YardTask(actor, who) is { } yard) { DropField(actor); actor.JobId = yard; return; }
            if (Tick % 5 != 0 || NextBed(actor, village) is not { } next) { actor.Work = null; return; }
            DropField(actor); actor.JobId = BedKey(next); bed = next;
        }
        var (x, z) = MiddleOf(bed.Value); var task = TaskOf(beds[bed.Value])!;
        if (actor.WorkDone == 0 && StandBy(actor, x, z) is var (sx, sz) && Distance(actor.X, actor.Z, sx, sz) > .25)
        {
            actor.Work = null; if (GoTo(actor, sx, sz, dt)) return;
            if (Distance(actor.X, actor.Z, x, z) > 1.8) { bedsPutOff[bed.Value] = Tick + (long)(NoWayWait / TickSeconds); DropField(actor); return; }
        }
        Face(actor, x, z); if (actor.Work != task) { actor.Work = task; actor.WorkDone = 0; actor.WorkTakes = TakesSeconds(task) * (1.1 - who.Personality.Industriousness * .003); }
        actor.WorkDone += dt; if (actor.WorkDone < actor.WorkTakes) return;
        switch (task)
        {
            case Ploughs: Turn(bed.Value, Plowed); break;
            case Sows: Turn(bed.Value, Sown); if (Stored(who, SeedItem) > 0) Store(actor.Id, SeedItem, -1); break;
            // From every bed one sheaf, and the grain to sow it again is laid aside first.
            case Reaps: Turn(bed.Value, Stubble); actor.Load++; Store(actor.Id, SeedItem, 1); break;
        }
        DropField(actor);
    }
    private static double TakesSeconds(string task) => task switch { Ploughs => 7.5, Sows => 4.5, _ => 6 };
    /// <summary>What a bed asks for now; null while the wheat grows.</summary>
    private string? TaskOf(FieldBed bed) => AskedBy(bed, Clock);
    /// <summary>The ripe first, then what is ploughed and waits for seed, then the ground to break; of these the nearest that nobody has taken.</summary>
    private (long X, long Z)? NextBed(Actor actor, Village village)
    {
        var taken = actors.Where(a => a != actor && a.Alive && AtBed(a)).Select(a => a.JobId!).ToHashSet(StringComparer.Ordinal); (long X, long Z)? best = null; var least = double.MaxValue;
        foreach (var bed in village.Beds)
        {
            if (TaskForPeasant(beds[bed]) is not { } task || bedsPutOff.TryGetValue(bed, out var until) && until > Tick) continue; var (x, z) = MiddleOf(bed);
            var cost = Distance(actor.X, actor.Z, x, z) + (task switch { Reaps => 0, Sows => 1000, _ => 2000 }); if (cost < least && !taken.Contains(BedKey(bed))) (best, least) = (bed, cost);
        }
        return best;
    }
    /// <summary>They stand at the side they came from and look across the bed.</summary>
    private (double X, double Z) StandBy(Actor actor, double x, double z)
    {
        var side = actor.X < x ? -1 : 1; foreach (var way in new[] { side, -side }) if (CanStand(actor, x + way * .8, z + .15)) return (x + way * .8, z + .15);
        return (x, z);
    }
    private void CarryHome(Actor actor, Village village, NpcSocialState who, double dt)
    {
        actor.JobId = "yard"; actor.Work = CarriesSheaves; var (x, z) = DropOf(village, who);
        if (Distance(actor.X, actor.Z, x, z) > 1.2 && GoTo(actor, x, z, dt)) return;
        Enters(actor, YardKey(who)); PutDown(actor);
    }
    /// <summary>What was carried goes to the store.</summary>
    private void PutDown(Actor actor) { if (actor.Load > 0) { Store(actor.Id, actor.LoadItem ?? SheafItem, actor.Load); actor.Load = 0; actor.LoadItem = null; actor.JobId = null; } DropField(actor); }

    // ---------- What is seen and saved ----------
    /// <summary>The same list until something changes: a field is not copied thirty times a second.</summary>
    private List<FieldBed> BedStates() => bedStates ??= [.. beds.Values.OrderBy(b => b.Z).ThenBy(b => b.X)];
    private List<YardStack> YardStates()
    {
        if (yardStates is not null || villages is null) return yardStates ?? [];
        var made = new List<YardStack>();
        foreach (var village in villages) foreach (var house in npcStates.Values.Where(s => s.Alive && s.CurrentGoal == VillageLife && s.SettlementId == village.Land.Habitat.Id && (s.Stock.Count > 0 || s.CurrentRole == Trades.Farmer)).GroupBy(YardKey).OrderBy(g => g.Key, StringComparer.Ordinal)) made.AddRange(HeapsOf(village, house.First(), house.ToList()));
        foreach (var village in villages) foreach (var seller in PeopleOf(village).Where(s => s.CurrentRole == Trades.Baker || StallOf(s) is not null)) made.AddRange(ShopHeaps(village, seller));
        return yardStates = made;
    }
    private void RestoreFields(GameWorldState state) { foreach (var bed in state.Beds) beds[(bed.X, bed.Z)] = bed; bedStates = null; yardStates = null; }
}
