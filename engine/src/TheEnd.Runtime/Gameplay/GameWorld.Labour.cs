using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// The hero does whatever a peasant does, with the same tools, in the same time and the same way: ploughs, sows, mows, threshes, grinds, bakes. One needs
/// a hoe, a scythe, a flail and grain to sow; who is hired for the day works with the tools of the village and is paid. What the hero has sown with
/// their own grain is theirs to mow. One click is enough for a whole strip: the next bed is taken up until something runs out or the hero walks away.
/// </summary>
public sealed partial class GameWorld
{
    public const string Labours = "labor";
    /// <summary>What a ploughed or a sown bed is worth to those who hired the hero, coins; what they give for a sheaf that is the hero's own.</summary>
    public const long BedPay = 1, OwnSheafPay = 2;
    /// <summary>So long nobody else touches what the hero ploughed, and what they sowed after it is ripe; days of the world.</summary>
    public const double KeptPloughed = 1, KeptRipe = 4;
    private const double NextBedWithin = 4.6;
    /// <summary>What the hero is at. A thing worked at in a yard has the owner of the yard, a bed has its place.</summary>
    private sealed class Toil { public required string Task; public (long X, long Z)? Bed; public string? Yard; public Recipe? Makes; public bool Told; public (double X, double Z)? Spot; }
    private Toil? toil; private long owed;

    /// <summary>What a bed asks for now, for the rules and for the eye; null while the wheat grows.</summary>
    public static string? AskedBy(FieldBed bed, long clock) => bed.Stage switch { Bare or Stubble => Ploughs, Plowed => Sows, Sown when Grown(bed, clock) >= 1 => Reaps, _ => null };
    /// <summary>Whether a bed is the hero's: what they worked on for themselves, till it has been left too long.</summary>
    public static bool IsMine(FieldBed bed, long clock) => bed.Mine == true && clock - bed.Since < (bed.Stage == Plowed ? KeptPloughed : bed.Stage == Sown ? WheatDays + KeptRipe : 0) * 24 * TicksPerHour;
    /// <summary>The tool a work needs; null for a work that needs none.</summary>
    public static string? ToolFor(string task) => task switch { Ploughs => Goods.Hoe, Reaps => Goods.Scythe, Threshes => Goods.Flail, _ => null };
    /// <summary>Whether the hero works for the village today.</summary>
    private bool Hired => helpDay == (long)WorldDay && WorldHour < BarnTo;
    private string? TaskForPeasant(FieldBed bed) => IsMine(bed, Clock) ? null : TaskOf(bed);
    private bool HasItem(string id) => bag.Any(s => s.ItemId == id);
    private long Own(string id) => bag.Where(s => s.ItemId == id).Sum(s => s.Quantity) - (id == SheafItem ? Math.Min(owed, bag.Where(s => s.ItemId == id && s.StolenFrom is null).Sum(s => s.Quantity)) : 0);

    // ---------- Orders ----------
    private void OrderBed(Actor hero, double x, double z)
    {
        if (!hero.Alive) return; var bed = ((long)Math.Floor(x / BedMetres), (long)Math.Floor(z / BedMetres));
        if (!beds.TryGetValue(bed, out var state)) { Event("error", "Здесь не пашня."); return; }
        if (TaskOf(state) is not { } task) { Event("info", $"Пшеница ещё растёт: {Grown(state, Clock) * 100:0}%."); return; }
        if (actors.Any(a => a != hero && a.Alive && a.JobId == BedKey(bed))) { Event("info", "Здесь уже работают. Возьмите соседнюю грядку."); return; }
        if (Lacks(task, bed) is { } why) { Event("error", why); return; }
        Begin(hero, new() { Task = task, Bed = bed });
    }
    /// <summary>At the quern: threshes or grinds; at the baker's table: bakes the thing named.</summary>
    private void OrderYard(Actor hero, string? yard, string? what)
    {
        if (!hero.Alive || yard is null) return; var recipe = Goods.Recipes.FirstOrDefault(r => r.Makes == what); var task = recipe is not null ? Kneads : what;
        if (task is not (Threshes or Grinds or Kneads) || KeeperOf(yard, task) is null) { Event("error", "Здесь это не сделать."); return; }
        if (Lacks(task, null, recipe) is { } why) { Event("error", why); return; }
        Begin(hero, new() { Task = task, Yard = yard, Makes = recipe });
    }
    private void Begin(Actor hero, Toil work)
    {
        if (CombatMode) { Event("error", "Сначала уберите оружие."); return; } if (carrying is not null) { Event("error", "Руки заняты."); return; }
        CancelWindup(hero); Rest(hero); toil = work; hero.Order = Labours; hero.OrderTargetId = null;
    }
    /// <summary>The hero leaves the work: walked off, was struck, or there is nothing more to do.</summary>
    private void Rest(Actor hero) { toil = null; if (hero.Order == Labours) hero.Order = "none"; hero.Work = hero.JobId = hero.Hauling = null; hero.WorkDone = hero.WorkTakes = 0; }
    private NpcSocialState? KeeperOf(string yard, string task) => npcStates.Values.Where(s => s.Alive && s.CurrentGoal == VillageLife && (task == Kneads ? s.NpcId == yard && s.CurrentRole == Trades.Baker : YardKey(s) == yard)).OrderBy(s => s.CurrentRole != Trades.Farmer).ThenBy(s => s.NpcId, StringComparer.Ordinal).FirstOrDefault();
    /// <summary>Why the hero cannot do it; null when they can.</summary>
    private string? Lacks(string task, (long X, long Z)? bed, Recipe? recipe = null)
    {
        if (ToolFor(task) is { } tool && !HasItem(tool) && !(Hired && (bed is null || Villages.Any(v => v.Beds.Contains(bed.Value))))) return tool switch { Goods.Hoe => "Нужна мотыга", Goods.Scythe => "Нужна коса", _ => "Нужен цеп" } + ". Её можно купить у торговца, а кто нанялся к пахарям, тому дадут.".Replace("Её", tool == Goods.Flail ? "Его" : "Её");
        if (task == Sows && !HasItem(GrainItem) && !(Hired && SeedGiver(bed) is not null)) return "Нечего сеять: нужно зерно пшеницы.";
        if (task == Threshes && Own(SheafItem) <= 0) return owed > 0 && HasItem(SheafItem) ? "Эти снопы сжаты для деревни: их ждут в амбаре." : "Нет снопов: сначала сожните пшеницу.";
        if (task == Grinds && !HasItem(GrainItem)) return "Нет зерна: сначала обмолотите снопы.";
        if (recipe is not null && recipe.Of.Any(o => Own(o.Item) < o.Count)) return $"{items[recipe.Makes].Name}: нужно " + string.Join(", ", recipe.Of.Select(o => $"{items[o.Item].Name.ToLowerInvariant()} ×{o.Count}")) + ".";
        return null;
    }
    private NpcSocialState? SeedGiver((long X, long Z)? bed) => bed is { } at && Villages.Find(v => v.Beds.Contains(at)) is { } village ? PeopleOf(village).FirstOrDefault(s => s.CurrentRole == Trades.Farmer && Stored(s, SeedItem) > 0) : null;

    // ---------- The work ----------
    private void LabourOrders(Actor hero, double dt)
    {
        if (toil is not { } work || CombatMode) { Rest(hero); return; } if (hero.Action != "idle") { hero.Work = null; hero.WorkDone = 0; return; }
        double x, z, sx, sz; string job;
        if (work.Bed is { } bed)
        {
            job = BedKey(bed); (x, z) = MiddleOf(bed); if (!beds.TryGetValue(bed, out var state) || TaskOf(state) != work.Task) { Rest(hero); return; }
            (sx, sz) = hero.WorkDone > 0 ? (hero.X, hero.Z) : StandBy(hero, x, z);
        }
        else
        {
            if (KeeperOf(work.Yard!, work.Task == Bakes ? Kneads : work.Task) is not { } keeper || VillageOf(keeper) is not { } village) { Rest(hero); return; }
            var taken = actors.Where(a => a != hero && a.Alive && a.Work == work.Task && Distance(a, hero) < 14).ToList(); double far, down;
            if (work.Task is Kneads or Bakes) { var house = BakehouseOf(village); (x, z) = work.Task == Kneads ? house.Table : house.Oven; (far, down) = work.Task == Kneads ? (1.05, .12) : (1.35, .35); job = (work.Task == Kneads ? KneadJob : BakeJob) + work.Makes!.Makes; }
            else
            {
                var place = YardFor(village, keeper); (x, z) = work.Task == Threshes ? place.Floor : place.Quern; (far, down) = (work.Task == Threshes ? FloorReach : QuernReach, .04); job = (work.Task == Threshes ? FloorJob : QuernJob) + work.Yard;
                if (hero.WorkDone == 0 && actors.Any(a => a != hero && a.Alive && a.JobId == job && a.Work == work.Task))
                {
                    // One at the flail, one at the quern: the hero waits beside them for their turn.
                    if (!work.Told) { work.Told = true; Event("info", "Здесь работают. Подождём, пока освободится."); }
                    hero.Work = null; hero.JobId = null; if (Distance(hero.X, hero.Z, x, z) > 2.6) GoTo(hero, x, z + 2, dt); return;
                }
            }
            // The place is chosen once: chosen anew at every step, it jumped from side to side as the hero passed the middle, and they ran to and fro.
            bool Taken((double X, double Z) at) => taken.Any(a => Math.Abs(a.X - at.X) < .6 && Math.Abs(a.Z - at.Z) < 1);
            if (hero.WorkDone == 0 && (work.Spot is null || Taken(work.Spot.Value)))
            {
                var side = hero.X < x ? -1 : 1; var (near, other) = (Beside(hero, x, z, side, far, down), Beside(hero, x, z, -side, far, down));
                work.Spot = near is { } a && !Taken(a) ? a : other is { } b && !Taken(b) ? b : work.Spot ?? near ?? other;
            }
            if (hero.WorkDone == 0 && work.Spot is null) { Rest(hero); Event("error", "Не подойти: путь перекрыт."); return; }
            (sx, sz) = hero.WorkDone > 0 ? (hero.X, hero.Z) : work.Spot!.Value;
        }
        if (hero.WorkDone == 0 && Distance(hero.X, hero.Z, sx, sz) > .12)
        {
            hero.Work = null; if (GoTo(hero, sx, sz, dt)) return;
            if (Distance(hero.X, hero.Z, sx, sz) > .5) { Rest(hero); Event("error", "Не подойти: путь перекрыт."); return; }
        }
        Face(hero, x, z);
        if (hero.Work != work.Task)
        {
            hero.JobId = job; hero.Work = work.Task; hero.WorkDone = 0; hero.Hauling = work.Task == Bakes ? work.Makes!.Makes : null;
            hero.WorkTakes = work.Task switch { Threshes => 9, Grinds => 7, Kneads => 8, Bakes => 6, var task => TakesSeconds(task) };
        }
        if ((hero.WorkDone += dt) < hero.WorkTakes) return;
        hero.WorkDone = 0; hero.Work = null; hero.JobId = null; hero.Hauling = null; Done(hero, work);
    }
    /// <summary>Where one stands at a thing on the given side of it: as near as its width lets, for an oven may be drawn wider than an arm is long.</summary>
    private (double X, double Z)? Beside(Actor actor, double x, double z, int side, double far, double down)
    {
        for (var more = 0.0; more <= 1.2; more += .1) if (CanStand(actor, x + side * (far + more), z + down)) return (x + side * (far + more), z + down);
        return null;
    }
    private void Done(Actor hero, Toil work)
    {
        work.Spot = null;
        if (work.Bed is { } bed) { if (TillBed(hero, work.Task, bed) && NextFor(hero, work.Task, bed) is { } next) toil = new() { Task = work.Task, Bed = next }; else Rest(hero); return; }
        if (work.Task == Kneads) { work.Task = Bakes; return; }
        if (work.Task == Bakes)
        {
            var from = (string?)null; foreach (var (item, count) in work.Makes!.Of) from = Use(item, count).From ?? from; Gain(work.Makes.Makes, work.Makes.Many, from, "Испечено"); work.Task = Kneads;
        }
        else if (work.Task == Threshes) { var (count, from) = Use(SheafItem, SheavesThreshed); Gain(GrainItem, count * GrainOfSheaf, from, "Намолочено"); Gain(StrawItem, count, from, "Осталось"); }
        else { var (count, from) = Use(GrainItem, GrainGround); Gain(FlourItem, count, from, "Смолото"); }
        if (Lacks(work.Task, null, work.Makes) is not null) Rest(hero);
    }
    /// <summary>A bed is done; false when the hero should not go on to the next one.</summary>
    private bool TillBed(Actor hero, string task, (long X, long Z) bed)
    {
        var village = Villages.Find(v => v.Beds.Contains(bed)); var farmers = village is null ? [] : PeopleOf(village).Where(s => s.CurrentRole == Trades.Farmer).ToList(); var hired = Hired && farmers.Count > 0; var mine = IsMine(beds[bed], Clock) || farmers.Count == 0;
        if (Lacks(task, bed) is { } why) { Event("error", why); return false; }
        switch (task)
        {
            case Ploughs: Turn(bed, Plowed); if (hired) PayBed(farmers); else Keep(bed); return true;
            case Sows:
                if (hired && !mine && SeedGiver(bed) is { } giver) { Store(giver.NpcId, SeedItem, -1); Turn(bed, Sown); PayBed(farmers); return true; }
                Use(GrainItem, 1); Turn(bed, Sown); Keep(bed); return true;
            default:
                var stolen = !mine && !hired; var stack = Make(items[SheafItem], 1) with { StolenFrom = stolen ? YardKey(farmers[0]) : null };
                if (TakeIn(stack, stolen ? "Украдено с поля" : "Сжато") == 0) { Event("error", $"Не унести: {Told(stack)} ({WhyNot(stack)})."); return false; }
                Turn(bed, Stubble); if (mine) Gain(GrainItem, 1, null, "На посев"); else if (hired) { if (owed++ == 0) Event("info", $"Снопы несите к двери амбара: он {WayTo(village!)}. Туда показывает стрелка."); }
                else { Accuse(YardKey(farmers[0]), SheafItem, 1); return false; }
                return true;
        }
    }
    private void Keep((long X, long Z) bed) { beds[bed] = beds[bed] with { Mine = true }; bedStates = null; }
    private void PayBed(List<NpcSocialState> farmers)
    {
        if (farmers.Select(f => npcStates[f.NpcId]).MaxBy(Purse) is not { } host || Purse(host) < BedPay) return;
        Pay(host.NpcId, -BedPay); Gold += BedPay; AdjustRelationship(host.NpcId, PlayerId, trustDelta: 1);
    }
    /// <summary>The nearest bed beside this one that asks for the same.</summary>
    private (long X, long Z)? NextFor(Actor hero, string task, (long X, long Z) from)
    {
        if (Lacks(task, from) is not null) return null; var (fx, fz) = MiddleOf(from); var taken = actors.Where(a => a != hero && a.Alive && AtBed(a)).Select(a => a.JobId!).ToHashSet(StringComparer.Ordinal); var mine = task == Reaps && !Hired; (long X, long Z)? best = null; var least = NextBedWithin;
        for (var dz = -2; dz <= 2; dz++) for (var dx = -2; dx <= 2; dx++)
        {
            var bed = (X: from.X + dx, Z: from.Z + dz); if (!beds.TryGetValue(bed, out var state) || TaskOf(state) != task || taken.Contains(BedKey(bed)) || mine && !IsMine(state, Clock)) continue;
            // Along the row first, as one works a strip.
            var (x, z) = MiddleOf(bed); var cost = Distance(fx, fz, x, z) + (dz == 0 ? 0 : .5) + Distance(hero.X, hero.Z, x, z) * .1; if (cost < least) (best, least) = (bed, cost);
        }
        return best;
    }

    // ---------- What goes and what comes ----------
    /// <summary>Takes so many out of the bag, honest ones first; whose they were if any was stolen. What was mown for the village is not touched.</summary>
    private (long Count, string? From) Use(string item, long most)
    {
        var left = Math.Min(most, Own(item)); var count = left; string? from = null;
        foreach (var stolen in new[] { false, true })
            for (var i = bag.Count - 1; i >= 0 && left > 0; i--)
            {
                if (bag[i].ItemId != item || bag[i].StolenFrom is not null != stolen) continue; var free = bag[i].Quantity;
                if (item == SheafItem && !stolen) free = Math.Min(free, Math.Max(0, bag.Where(s => s.ItemId == item && s.StolenFrom is null).Sum(s => s.Quantity) - owed)); if (free <= 0) continue;
                from ??= bag[i].StolenFrom; var some = Math.Min(left, free); InventoryRules.Take(bag, i, some); left -= some;
            }
        return (count - left, from);
    }
    /// <summary>Made by the hero; what is made of stolen things is stolen too.</summary>
    private void Gain(string item, long count, string? from, string how)
    {
        if (count <= 0) return; var stack = Make(items[item], count) with { StolenFrom = from }; var taken = TakeIn(stack, how); if (taken == count) return;
        var rest = stack with { Quantity = count - taken }; Event("error", $"Не унести: {Told(rest)} ({WhyNot(rest)}). Лежит в мешочке у ваших ног."); Lay(rest, Player.X, Player.Z);
    }

    // ---------- Working for the village ----------
    /// <summary>Which way the barn is from the field, in words.</summary>
    private string WayTo(Village village)
    {
        if (village.Barn is not { } barn || village.Beds.Count == 0) return "рядом"; var (bx, bz) = StepTo(barn); double x = bx - village.Beds.Average(b => MiddleOf(b).X), z = bz - village.Beds.Average(b => MiddleOf(b).Z);
        var side = Math.Atan2(z, x) / Math.PI * 4; return (((int)Math.Round(side) + 8) % 8) switch { 0 => "к востоку", 1 => "к юго-востоку", 2 => "к югу", 3 => "к юго-западу", 4 => "к западу", 5 => "к северо-западу", 6 => "к северу", _ => "к северо-востоку" } + " от поля";
    }
    /// <summary>What was mown for the village and not brought by the time the barn is locked has been stolen.</summary>
    private void CallInSheaves()
    {
        if (owed == 0 || Tick % 30 != 0) return; var held = bag.Where(s => s.ItemId == SheafItem && s.StolenFrom is null).Sum(s => s.Quantity); if (Hired && held > 0) { owed = Math.Min(owed, held); return; }
        if (Hired) { owed = 0; return; }
        var count = Math.Min(owed, held); owed = 0; if (count == 0 || Villages.Find(v => v.Barn is not null && v.Beds.Count > 0) is not { } village) return;
        var left = count; for (var i = bag.Count - 1; i >= 0 && left > 0; i--) if (bag[i].ItemId == SheafItem && bag[i].StolenFrom is null) { var some = Math.Min(left, bag[i].Quantity); InventoryRules.Take(bag, i, some); left -= some; }
        InventoryRules.Put(bag, Make(items[SheafItem], count) with { StolenFrom = village.Barn }, carry.StackOf(items[SheafItem])); Accuse(village.Barn!, SheafItem, count); Event("info", "Амбар заперт, а снопы деревни остались у вас. Теперь это кража.");
    }
}

/// <summary>What the hero is told about a bed, a quern and a baker's table under the mouse, and what may be chosen there.</summary>
public static class LabourWords
{
    private static long InBag(GameWorldState world, string id) => world.BagStacks.Where(s => s.ItemId == id).Sum(s => s.Quantity);
    public static bool Hired(GameWorldState world) => world.HelpDay == world.WorldDay && world.WorldHour < GameWorld.BarnTo;
    /// <summary>Good: the hero can do it and it wrongs nobody. Works: a click does something.</summary>
    public static (string Text, bool Good, bool Works)? Bed(GameWorldState world, double x, double z)
    {
        long bx = (long)Math.Floor(x / GameWorld.BedMetres), bz = (long)Math.Floor(z / GameWorld.BedMetres), clock = world.WorldClockTicks ?? 0; if (world.Beds.Find(b => b.X == bx && b.Z == bz) is not { } bed) return null;
        var hired = Hired(world); var mine = GameWorld.IsMine(bed, clock); if (GameWorld.AskedBy(bed, clock) is not { } task) return ($"{(mine ? "Ваша пшеница" : "Пшеница")} растёт: {GameWorld.Grown(bed, clock) * 100:0}%", true, false);
        var tool = GameWorld.ToolFor(task); if (tool is not null && !hired && InBag(world, tool) == 0) return (task == GameWorld.Ploughs ? "Грядка · вспахать: нужна мотыга" : (mine ? "Ваша пшеница поспела" : "Спелая пшеница") + ": нужна коса", false, true);
        return task switch
        {
            GameWorld.Ploughs => ("Вспахать грядку", true, true), GameWorld.Sows => hired || InBag(world, Goods.Grain) > 0 ? (hired ? "Засеять грядку" : $"Засеять своим зерном ({InBag(world, Goods.Grain)}): урожай будет ваш", true, true) : ("Вспаханная грядка · засеять: нужно зерно", false, true),
            _ => mine ? ("Ваша пшеница · сжать", true, true) : hired ? ("Спелая пшеница · сжать", true, true) : ("Чужая пшеница · украсть сноп", false, true)
        };
    }
    /// <summary>What can be done at a quern or a table with what is in the bag; a line without an order only tells what is missing.</summary>
    public static List<(string? What, string Text)> At(GameWorldState world, string thing)
    {
        var rows = new List<(string?, string)>();
        if (thing == Goods.Quern)
        {
            var sheaves = InBag(world, Goods.Sheaf) - (world.HelpOwed ?? 0); var grain = InBag(world, Goods.Grain);
            rows.Add(sheaves <= 0 ? (null, "Обмолотить: нет своих снопов") : Hired(world) || InBag(world, Goods.Flail) > 0 ? (GameWorld.Threshes, $"Обмолотить снопы ({sheaves})") : (null, "Обмолотить: нужен цеп"));
            rows.Add(grain > 0 ? (GameWorld.Grinds, $"Смолоть зерно в муку ({grain})") : (null, "Смолоть: нет зерна"));
        }
        else if (thing == Goods.Table)
        {
            foreach (var recipe in Goods.Recipes) if (recipe.Of.All(o => InBag(world, o.Item) >= o.Count)) rows.Add((recipe.Makes, $"Испечь: {Goods.All.First(g => g.Id == recipe.Makes).Name.ToLowerInvariant()} ×{recipe.Many}"));
            if (rows.Count == 0) rows.Add((null, "Испечь: нужна мука"));
        }
        return rows;
    }
}
