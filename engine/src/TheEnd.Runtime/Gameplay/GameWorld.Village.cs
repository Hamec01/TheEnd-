using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// Villages: people settled on painted land. Each is born with a character of their own, takes a trade by heart and by what the village lacks,
/// lives a day (work, a meal, the evening together, home for the night) and now and then does something nobody expected. Who hates their work leaves it.
/// Character, ties, memory and rumours are those every person of the world has (GameWorld.Social).
/// </summary>
public sealed partial class GameWorld
{
    public const string VillagerRole = "villager", VillageWomanRole = "villageress", VillageLife = "village";
    /// <summary>Farther than this from the painted land a village has no work, metres.</summary>
    public const double VillageReach = 25;
    /// <summary>With less joy than this a person leaves the trade in the morning.</summary>
    public const double LeavesBelow = 35;
    private const double IndoorsX = -100000;

    private sealed class Village
    {
        public required Land Land; public List<WorldDoor> Homes = []; public HashSet<string> Dwellings = []; public List<(long X, long Z)> Beds = []; public (double X, double Z) Square; public string? Barn, Bakery; public List<Bearer> Bearers = []; public List<(double X, double Z)> Ovens = []; public List<Stall> Stalls = []; public List<string> Water = [];
        /// <summary>Where each trade is done here; a trade without a place is not open.</summary>
        public Dictionary<string, List<(double X, double Z)>> Work = new(StringComparer.Ordinal);
    }
    private List<Village>? villages;
    private readonly Dictionary<string, (string Key, double X, double Z)> spots = new(StringComparer.Ordinal);
    private readonly HashSet<string> tradesSeen = [];

    private bool IsVillager(Actor actor) => actor.Id != PlayerId && actor.HabitatId is not null && characters[actor.CharacterId].SocialRole is VillagerRole or VillageWomanRole;
    private bool IsWoman(string characterId) => characters.TryGetValue(characterId, out var who) && who.SocialRole == VillageWomanRole;
    /// <summary>Nobody else in the village, and none of the people the author has put there, looks the same.</summary>
    private string? LookFor(Village village, Actor actor)
    {
        var town = village.Land.Habitat.Id; var (cx, cz) = village.Square; var taken = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var other in actors)
        {
            if (other == actor || !other.Alive || other.Id == PlayerId || IsBeast(other) || IsVillager(other) && (other.HabitatId != town || other.Looks is null) || !IsVillager(other) && (other.HabitatId is not null || Distance(other.X, other.Z, cx, cz) > 90)) continue;
            if ((other.Looks ?? ChibiRig.LookOf(characters[other.CharacterId].MotionSet)) is { } look) taken[look] = taken.GetValueOrDefault(look) + 1;
        }
        return VillageLooks.Choose(ChibiRig.LookOf(characters[actor.CharacterId].MotionSet), IsWoman(actor.CharacterId), taken, npcStates[actor.Id].Seed);
    }
    private static bool Indoors(Actor actor) => actor.X <= IndoorsX / 2;
    private double Whim(NpcSocialState who, int salt) => Chance((long)(who.Seed % 1000003), (int)(who.Seed >> 20), salt) / 99.0;

    private List<Village> Villages => villages ??= [.. lands.Values.Where(l => l.Habitat.Members.Any(m => m.Count > 0 && characters.TryGetValue(m.CharacterId, out var c) && c.SocialRole is VillagerRole or VillageWomanRole)).Select(Found)];
    /// <summary>Looks round the painted land once: homes, the square, and what work there is.</summary>
    private Village Found(Land land)
    {
        var range = land.Range.Empty ? land.Den : land.Range; var village = new Village { Land = land, Square = range.Middle() }; var works = village.Work;
        void Open(string trade, double x, double z) { if (!works.TryGetValue(trade, out var list)) works[trade] = list = []; if (list.Count < 60) list.Add((x, z)); }
        var squares = new List<(double X, double Z)>(); var built = new List<(double X, double Z, double Width)>(); static bool Has(string id, params string[] parts) => parts.Any(p => id.Contains(p, StringComparison.Ordinal));
        foreach (var (placement, components) in placements.Values)
        {
            if (placement.Kind is "npc" or "spawn" || !range.Near(placement.X, placement.Z, VillageReach) || NightLights.LibraryId(project, placement, components) is not { } id) continue;
            var foot = placement.Z + placement.Height / 2;
            if (Stores.IsBarn(id)) village.Barn ??= placement.Id; if (Has(id, "bakery")) village.Bakery ??= placement.Id;
            if (Things.Of(id) is { Water: true }) village.Water.Add(placement.Id);
            if (Has(id, "_oven")) village.Ovens.Add((placement.X, foot)); if (Has(id, "_stall", "market_cart", "produce_shop", "fruit_shed")) built.Add((placement.X, foot, placement.Width));
            if (Has(id, "notice_board", "_well", "campfire", "fountain")) squares.Add((placement.X, foot + 1.5));
            if (Has(id, "steppe", "wheat", "garden", "crop", "field")) Open(Trades.Farmer, placement.X, placement.Z);
            else if (Has(id, "bakery", "windmill", "watermill", "_oven")) Open(Trades.Baker, placement.X, foot + 1);
            else if (Has(id, "smith", "forge")) Open(Trades.Smith, placement.X, foot + 1);
            else if (Has(id, "potion", "apothecary", "herbal")) Open(Trades.Herbalist, placement.X, foot + 1);
            else if (Has(id, "bath_house")) Open(Trades.Bath, placement.X, foot + 1);
            else if (Has(id, "merchant", "market_cart", "produce_shop", "_stall", "fruit_shed", "shop_", "caravanserai")) Open(Trades.Trader, placement.X, foot + 1);
        }
        foreach (var other in lands.Values)
            if (other != land && other.Habitat.Members.Any(m => characters.TryGetValue(m.CharacterId, out var c) && Beasts.BeastOf(c.MotionSet) is { } b && Beasts.LifeOf(Beasts.KindOf(b)).Tame) && other.Range.Middle() is var pen && !other.Range.Empty && range.Near(pen.X, pen.Z, VillageReach)) Open(Trades.Herder, pen.X, pen.Z);
        // Water and trees: a sparse look over the land round about, near the houses first.
        for (var x = range.Left - VillageReach; x <= range.Right + VillageReach; x += 4) for (var z = range.Top - VillageReach; z <= range.Bottom + VillageReach; z += 4)
            if (x > 0 && z > 0 && x < Width && z < Depth && range.Near(x, z, VillageReach) && covers.GroundAt(x, z) is { Water: true } && CanStand(x, z)) Open(Trades.Fisher, x, z);
        if (!covers.Empty)
            foreach (var tree in covers.Items(range.Left - 10, range.Top - 10, range.Right + 10, range.Bottom + 10).Where(i => i.Plant.Group == "trees" && range.Near(i.X, i.Z, 10)).Take(40)) Open(Trades.Woodcutter, tree.X, tree.Z + .9);
        foreach (var door in DoorsById.Values) if (range.Near(door.Foot.X, door.Foot.Z, 8) && door.Foot.X >= 0 && door.PlacementId != village.Barn) { village.Homes.Add(door); Open(Trades.Mender, door.Foot.X, door.Foot.Z + 1.5); }
        FindBeds(village, range); if (village.Beds.Count > 0) for (var i = 0; i < 12; i++) { var bed = MiddleOf(village.Beds[village.Beds.Count * i / 12]); Open(Trades.Farmer, bed.X, bed.Z); }
        // Bare land gives work too: a kitchen garden in the middle, herbs at the edge.
        if (works.Count < 3)
        {
            bool garden = !works.ContainsKey(Trades.Farmer), herbs = !works.ContainsKey(Trades.Herbalist);
            for (var i = 0; i < 6; i++)
            {
                var bed = range.At(range.Cells * (3 + i % 3) / 8 + i); if (garden && CanStand(bed.X, bed.Z)) Open(Trades.Farmer, bed.X, bed.Z);
                var edge = range.At(i % 2 == 0 ? i : range.Cells - 1 - i); if (herbs && CanStand(edge.X, edge.Z)) Open(Trades.Herbalist, edge.X, edge.Z);
            }
        }
        village.Dwellings = [.. village.Homes.Where(d => placements.TryGetValue(d.PlacementId, out var p) && NightLights.LibraryId(project, p.Placement, p.Components) is { } id && Has(id, "cottage", "home", "hut", "house") && !Has(id, "bath", "shop")).Select(d => d.PlacementId)];
        village.Homes = [.. village.Homes.OrderBy(d => village.Dwellings.Contains(d.PlacementId) ? 0 : 1).ThenBy(d => d.PlacementId, StringComparer.Ordinal)];
        if (squares.Count > 0) village.Square = squares.MinBy(s => Distance(s.X, s.Z, village.Square.X, village.Square.Z));
        FindBearers(village, range);
        // Where bread is baked somebody sells it, if only from the ground; and where there is somebody to sell to, one goes for berries.
        if (works.ContainsKey(Trades.Baker) && !works.ContainsKey(Trades.Trader)) Open(Trades.Trader, village.Square.X, village.Square.Z);
        if (works.ContainsKey(Trades.Baker) || works.ContainsKey(Trades.Trader)) { FindStalls(village, built); if (village.Stalls.Count > 0) works[Trades.Trader] = [village.Stalls[0].Seller]; foreach (var plant in village.Bearers.Take(20)) Open(Trades.Gatherer, plant.X, plant.Z + .5); }
        return village;
    }

    // ---------- Who they are ----------
    private void Enroll(Village village, Actor actor)
    {
        if (npcStates.TryGetValue(actor.Id, out var known) && known.CurrentGoal == VillageLife)
        {
            // Out of a save older than purses: a home by the size of the houses, and money to begin with.
            if (known.Purse is null) npcStates[actor.Id] = known with { HomePlacementId = HomeFor(village, IsWoman(actor.CharacterId)), Purse = FirstPurse(known) };
            return;
        }
        var index = npcStates.Values.Count(s => s.SettlementId == village.Land.Habitat.Id);
        var state = CreateNpcSocialState(actor.Id, actor, characters[actor.CharacterId], actor.Id, index + 1); var woman = IsWoman(actor.CharacterId); var pool = woman ? Talks.Women : Talks.Men;
        var taken = npcStates.Values.Select(s => s.Name).ToHashSet(); var at = (int)(state.Seed % pool.Count); var name = Enumerable.Range(0, pool.Count).Select(i => pool[(at + i) % pool.Count]).FirstOrDefault(n => !taken.Contains(n)) ?? pool[at];
        // Two dice for a trait: most people are ordinary, a few are much of something.
        long Trait(int salt) => (long)Math.Round((Whim(state, salt) + Whim(state, salt + 40)) * 90 - 90);
        var soul = new NpcPersonalityProfile
        {
            Courage = Trait(1), Greed = Trait(2), Honesty = Math.Clamp(Trait(3) + 20, -100, 100), Sociability = Math.Clamp(Trait(4) + 15, -100, 100), Industriousness = Math.Clamp(Trait(5) + 10, -100, 100), Curiosity = Trait(6), Loyalty = Trait(7), Suspicion = Trait(8),
            Kindness = Math.Clamp(Trait(9) + 10, -100, 100), Temper = Trait(10), Whim = (long)Math.Round(Whim(state, 11) * Whim(state, 12) * 100)
        };
        var heart = Trades.ByHeart(soul);
        npcStates[actor.Id] = state with
        {
            Name = name, SettlementId = village.Land.Habitat.Id, Personality = soul, CurrentGoal = VillageLife, CurrentRole = "", AssignmentMode = "voluntary", MortalityPolicy = "permanent_death", SpawnSourceId = null,
            HomePlacementId = HomeFor(village, woman), Purse = FirstPurse(state), PreferredJobs = [heart[0].Id, heart[1].Id], DislikedJobs = [heart[^1].Id, heart[^2].Id, heart[^3].Id]
        };
        npcActorCache[actor.Id] = actor; TakeTrade(village, actor.Id); FirstStock(actor.Id);
    }
    private void TakeTrade(Village village, string npcId)
    {
        var who = npcStates[npcId]; var day = (int)WorldDay; var others = npcStates.Values.Where(s => s.Alive && s.SettlementId == who.SettlementId && s.NpcId != npcId).GroupBy(s => s.CurrentRole).ToDictionary(g => g.Key, g => g.Count());
        var left = (memoriesByNpc.GetValueOrDefault(npcId) ?? []).Where(m => m.Kind == "left_trade").Select(m => m.SubjectId).ToHashSet();
        var trade = Trades.Choose(who.Personality, village.Work.Keys, id => others.GetValueOrDefault(id), left.Contains, id => Whim(who, 100 + day * 16 + Trades.All.ToList().FindIndex(t => t.Id == id)) * 2 - 1);
        npcStates[npcId] = who with { CurrentRole = trade?.Id ?? "", CurrentActivity = "idle", Needs = who.Needs with { JobSatisfaction = 65 } }; spots.Remove(npcId); LeaveHarvest(village, npcId);
    }
    /// <summary>Every morning each asks themselves whether this is their life.</summary>
    private void Morning(Village village, NpcSocialState who)
    {
        ForgetNews(who.NpcId);
        foreach (var edge in relationships.Where(r => r.FromNpcId == who.NpcId && (r.Resentment ?? 0) > 0).ToList()) AdjustRelationship(edge.FromNpcId, edge.ToNpcId, resentmentDelta: -12); // Time heals.
        var fancy = who.Personality.Whim > 50 && Whim(who, 7000 + (int)WorldDay) > .93;
        if (who.CurrentRole.Length > 0 && who.Needs.JobSatisfaction >= LeavesBelow && !fancy) return;
        var old = who.CurrentRole; if (old.Length > 0) RecordNpcMemory(who.NpcId, "left_trade", old, old, 70);
        TakeTrade(village, who.NpcId); var now = npcStates[who.NpcId];
        if (now.CurrentRole.Length == 0 || now.CurrentRole == old || old.Length == 0) return;
        RecordNpcMemory(who.NpcId, "new_trade", now.CurrentRole, now.CurrentRole, 60); Learn(who.NpcId, "trade", who.NpcId);
    }

    // ---------- The day ----------
    /// <summary>What one is at in this hour. The hours are each one's own, and some days go another way.</summary>
    private (string Activity, string Place) DayOf(NpcSocialState who)
    {
        var soul = who.Personality; var clock = ((Tick + hourOffsetTicks) % (24 * TicksPerHour) + 24 * TicksPerHour) % (24 * TicksPerHour) / (double)TicksPerHour; var day = (int)WorldDay;
        double early = (Whim(who, 21) - .5) * 1.4 + soul.Industriousness * .004, hour = clock + (clock < 12 ? early : -(Whim(who, 22) - .5) * 1.2);
        var afraid = Knows(who.NpcId, "stock_killed") || Knows(who.NpcId, "man_killed");
        var trade = Trades.Of(who.CurrentRole); double from = trade?.From ?? 7, to = trade?.To ?? 17.5;
        if (hour < Math.Min(6, from - .5) || hour >= (afraid ? 19.7 : 21.5 + soul.Sociability * .008)) return ("sleep", "home");
        if (hour < from) return ("idle", "home");
        if (GoesToMarket(who, clock)) return ("market", "market");
        if (hour is >= 12 and < 13 && to > 14) return ("eat", soul.Sociability > -20 ? "square" : "home");
        if (hour < to)
        {
            // One day in thirty for the steady, one in three for the odd.
            if (Skips(who, day)) return Whim(who, 3000 + day) switch { < .4 => ("rest", "home"), < .7 => ("socialize", "square"), _ => ("wander", "wander") };
            return who.CurrentRole.Length > 0 ? ("work", "work") : ("wander", "wander");
        }
        if (hour < to + .7) return ("eat", "home");
        // Who is done early has the afternoon to themselves.
        if (hour < 17.5) return Whim(who, 6000 + day * 12 + (int)(hour / 2)) switch { < .35 => ("rest", "home"), < .7 => ("socialize", "square"), _ => ("wander", "wander") };
        return soul.Sociability + (Whim(who, 4000 + day) - .5) * 80 > -25 ? ("socialize", "square") : ("rest", "home");
    }
    private bool Skips(NpcSocialState who, int day) => Whim(who, 2000 + day) < .03 + (who.Personality.Whim ?? 0) * .003 + Math.Max(0, -who.Personality.Industriousness) * .001;
    private (double X, double Z) SpotOf(Village village, NpcSocialState who, Actor actor, string activity, string place)
    {
        var slot = (Tick + hourOffsetTicks) / (TicksPerHour / 2); var key = place is "home" ? "home" : $"{place}:{slot / (place == "square" ? 4 : 1)}";
        if (spots.TryGetValue(who.NpcId, out var known) && known.Key == key) return (known.X, known.Z);
        if (place == "work" && who.CurrentRole == Trades.Trader && village.Stalls.Count > 0) { spots[who.NpcId] = (key, village.Stalls[0].Seller.X, village.Stalls[0].Seller.Z); return village.Stalls[0].Seller; }
        var salt = 5000 + (int)(slot % 100000) * 7; (double X, double Z) middle; var wide = 1.2;
        var door = who.HomePlacementId is { } home ? village.Homes.Find(d => d.PlacementId == home) : null;
        if (place == "work" && village.Work.TryGetValue(who.CurrentRole, out var work)) middle = work[Math.Min(work.Count - 1, (int)(Whim(who, salt) * work.Count))];
        else if (place == "square") (middle, wide) = (village.Square, 3.2);
        else if (place == "market") { var stall = village.Stalls[(int)(Whim(who, salt) * 2.99) % village.Stalls.Count]; (middle, wide) = ((stall.Wares.X, stall.Wares.Z + 2.6), 1.8); }
        else if (place == "wander") { var area = village.Land.Range.Empty ? village.Land.Den : village.Land.Range; middle = area.At(Math.Min(area.Cells - 1, (long)(Whim(who, salt) * area.Cells))); }
        else (middle, wide) = door is not null ? (StepOf(door), activity == "sleep" ? .1 : 1.6) : ((actor.HomeX, actor.HomeZ), .1);
        var found = middle;
        for (var i = 0; i < 24; i++)
        {
            double turn = Whim(who, salt + 1 + i) * Math.Tau, far = wide * (.35 + i * .07), x = middle.X + Math.Cos(turn) * far, z = middle.Z + Math.Sin(turn) * far;
            if (x >= 0 && CanStand(x, z)) { found = (x, z); break; }
        }
        spots[who.NpcId] = (key, found.X, found.Z); return found;
    }

    private void UpdateVillages()
    {
        KeepTalks(); if (Tick % 900 == 1) yardStates = null; if (Tick % 30 == 1) { MissThings(); SearchForThief(); } if (Tick % 15 != 1 || Villages.Count == 0) return;
        var morning = (Tick + hourOffsetTicks) / TicksPerHour % 24 == 5 && (Tick + hourOffsetTicks) % TicksPerHour < 15;
        foreach (var village in Villages)
        {
            foreach (var gone in npcStates.Values.Where(s => s.Alive && s.SettlementId == village.Land.Habitat.Id && Find(s.NpcId) is not { Alive: true }).ToList()) npcStates[gone.NpcId] = gone with { Alive = false, CurrentActivity = "dead", CurrentGoal = "dead", SimulationTier = "paused" };
            var tilled = false;
            foreach (var actor in actors)
            {
                if (!actor.Alive || actor.HabitatId != village.Land.Habitat.Id || !IsVillager(actor)) continue;
                Enroll(village, actor); actor.Looks ??= LookFor(village, actor); if (morning) Morning(village, npcStates[actor.Id]); tilled |= npcStates[actor.Id].CurrentRole == Trades.Farmer;
                var who = npcStates[actor.Id]; var (activity, place) = DayOf(who); if (who.CurrentActivity != activity) { npcStates[actor.Id] = who = who with { CurrentActivity = activity }; if (activity == "eat") { Dine(actor.Id); who = npcStates[actor.Id]; } }
                var door = who.HomePlacementId is { } home ? village.Homes.Find(d => d.PlacementId == home) : null;
                if (Indoors(actor))
                {
                    if (activity == "sleep") continue;
                    (actor.X, actor.Z) = door is null ? village.Square : StepOf(door); actor.Way = null;
                }
                if (actor.Action == "idle" && !CanStand(actor, actor.X, actor.Z)) OutOfThings(actor);
                (actor.HomeX, actor.HomeZ) = SpotOf(village, who, actor, activity, place);
                // Home for the night: behind the door nobody sees or reaches them.
                if (activity == "sleep" && door is not null && !actor.Scared && !Attends(actor) && Distance(actor.X, actor.Z, actor.HomeX, actor.HomeZ) < 1.2) { PutDown(actor); actor.X = actor.HomeX = IndoorsX; actor.Z = actor.HomeZ = 100; actor.Way = null; actor.Hp = actor.MaxHp; }
            }
            if (!tilled) FindFarmer(village); if (Tick % 150 == 1) FindHands(village); PayWages(village); SellToCity(village);
            Rounds(village);
        }
        if (Tick % 150 == 1) LookRound();
    }
    /// <summary>Guards posted in a village do not stand like posts: half of the time they walk round it.</summary>
    private void Rounds(Village village)
    {
        var range = village.Land.Range.Empty ? village.Land.Den : village.Land.Range;
        var watch = 0; var many = Math.Max(1, actors.Count(a => a.Alive && a.PlacementId is not null && IsGuard(a) && HomeTown(a) == village.Land.Habitat.Id));
        foreach (var guard in actors)
        {
            if (!guard.Alive || guard.PlacementId is not { } post || !IsGuard(guard) || guard.Team == "hostile" || guard.GoesHome || guard.Quarry is not null || searches.TryGetValue(guard.Id, out var busy) && busy.Stage != LetsBe || lawLevel > 1 || !placements.TryGetValue(post, out var own) || !range.Near(own.Placement.X, own.Placement.Z, 10)) continue;
            if ((ResolveNpcState(guard.Id) ?? ResolveNpcState(guard.CharacterId)) is { } state && GetScheduleFor(state).Count > 0) continue;
            var nth = watch++; var uneasy = KnowsAny(guard, "stock_stolen") || KnowsAny(guard, "hero_stole"); if (uneasy) LookAbout(guard);
            var slot = (Tick + hourOffsetTicks) / (TicksPerHour / 2); var key = "round:" + slot; if (spots.TryGetValue(guard.Id, out var known) && known.Key == key) continue;
            var roll = Chance(slot, StableHash(guard.Id), 61); (double X, double Z) to = (own.Placement.X, own.Placement.Z);
            if (roll >= 45)
            {
                // The pen most of all when wolves have been there.
                var pens = village.Work.GetValueOrDefault(Trades.Herder); var pen = pens is { Count: > 0 } && (roll < 60 || Night && KnowsAny(guard, "stock_killed"));
                var goal = pen ? pens![0] : range.At(Chance(slot, StableHash(guard.Id), 62) * range.Cells / 100);
                for (var i = 0; i < 12; i++) { var turn = i * Math.Tau / 12 + roll; double far = pen ? 6 : 1 + i * .3, x = goal.X + Math.Cos(turn) * far, z = goal.Z + Math.Sin(turn) * far; if (x >= 0 && CanStand(x, z)) { to = (x, z); break; } }
            }
            // Where things go missing one looks who goes out: for an hour at one edge of the village, then on to another place; and not all at the same one.
            if (uneasy && Chance(slot / 2, StableHash(guard.Id), 63) < 70 && EdgeOf(village, (Chance(slot / 2, StableHash(village.Land.Habitat.Id), 64) / 100.0 + (double)nth / many) * Math.Tau) is { } edge) to = edge;
            // One keeps an eye on the barn for two days after something went out of it.
            if (nth == 0 && village.Barn is { } barn && thefts.Any(t => t.Owner == barn && t.Stage is not (Hidden or Settled) && Clock - t.At < 48 * TicksPerHour) && StepTo(barn) is var step && CanStand(step.X + 1.6, step.Z + .6)) to = (step.X + 1.6, step.Z + .6);
            spots[guard.Id] = (key, to.X, to.Z); (guard.HomeX, guard.HomeZ) = to;
        }
    }
}
