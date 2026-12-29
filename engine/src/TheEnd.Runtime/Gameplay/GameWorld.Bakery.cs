using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// Gatherers and bakers. A gatherer picks what really grows round the village: berries off the bushes, mushrooms in the wood, apples in the orchard; a plant
/// once picked needs days to bear again. A baker kneads at a table and bakes in the oven whatever sells and there is something to make it of.
/// </summary>
public sealed partial class GameWorld
{
    public const string PicksPlants = "gather", Kneads = "knead", Bakes = "bake", Hauls = "haul";
    /// <summary>How far from its painted land a village gathers, metres; how much is carried at once.</summary>
    public const double GatherReach = 20; public const long GatheredAtOnce = 12;
    /// <summary>How long a picked plant needs to bear again, days of the world.</summary>
    public const double BerryDays = 1.5, AppleDays = 2, MushroomDays = 2;
    private const string PickJob = "pick:", KneadJob = "knead:", BakeJob = "bake:";

    /// <summary>A plant with something on it.</summary>
    public readonly record struct Bearer(string Id, string Item, double X, double Z);
    private readonly Dictionary<string, PickedPlant> picked = new(StringComparer.Ordinal); private List<PickedPlant>? pickedStates;
    private readonly Dictionary<string, long> plantsPutOff = new(StringComparer.Ordinal);

    // ---------- Plants ----------
    /// <summary>What a picture of the library bears; null for nothing.</summary>
    public static string? BearsOf(string? libraryId) => libraryId is null ? null : libraryId.Contains("apple", StringComparison.Ordinal) && !libraryId.Contains("pine", StringComparison.Ordinal) ? Goods.Apple
        : CoverPlant.YieldOf(libraryId) switch { "berries" => Goods.Berries, "mushrooms" => Goods.Mushrooms, _ => null };
    /// <summary>How many a plant bears, and how many go into the hand at one go.</summary>
    public static long FullOf(string item) => item switch { Goods.Apple => 8, Goods.Berries => 4, _ => 2 };
    private const long HandfulOf = 4;
    /// <summary>What is left on a plant now, for the rules and for the eye.</summary>
    public static long LeftOn(string item, PickedPlant? picked, long clock) => picked is null || clock >= picked.Ripe ? FullOf(item) : picked.Left;
    private long LeftOn(Bearer plant) => LeftOn(plant.Item, picked.GetValueOrDefault(plant.Id), Clock);
    private long PickFrom(Bearer plant, long most)
    {
        var some = Math.Min(most, LeftOn(plant)); if (some <= 0) return 0;
        var days = plant.Item switch { Goods.Apple => AppleDays, Goods.Berries => BerryDays, _ => MushroomDays };
        picked[plant.Id] = new() { Id = plant.Id, Left = LeftOn(plant) - some, Ripe = Clock + (long)(days * 24 * TicksPerHour) }; pickedStates = null;
        if (picked.Count > 5000) foreach (var old in picked.Values.Where(p => p.Ripe <= Clock).ToList()) picked.Remove(old.Id);
        return some;
    }
    private List<PickedPlant> PickedStates() => pickedStates ??= [.. picked.Values.OrderBy(p => p.Id, StringComparer.Ordinal)];
    /// <summary>What can be gathered in and about a village: planted by the author, or grown in a painted wood.</summary>
    private void FindBearers(Village village, HabitatArea range)
    {
        var found = new List<Bearer>(); if (range.Empty) return;
        foreach (var (placement, components) in placements.Values)
            if (placement.Kind is not ("npc" or "spawn") && range.Near(placement.X, placement.Z + placement.Height / 2, GatherReach) && BearsOf(NightLights.LibraryId(project, placement, components)) is { } item) found.Add(new(placement.Id, item, placement.X, placement.Z + placement.Height / 2));
        if (!covers.Empty)
            foreach (var plant in covers.Items(range.Left - GatherReach, range.Top - GatherReach, range.Right + GatherReach, range.Bottom + GatherReach))
                if (plant.Plant.Group != "mountains" && BearsOf(plant.Plant.LibraryId) is { } item && range.Near(plant.X, plant.Z, GatherReach)) found.Add(new(plant.Id, item, plant.X, plant.Z));
        // Some of every kind, those near the houses first.
        var middle = village.Square; village.Bearers = [.. found.GroupBy(b => b.Item).SelectMany(g => g.OrderBy(b => Distance(b.X, b.Z, middle.X, middle.Z)).ThenBy(b => b.Id, StringComparer.Ordinal).Take(40))];
    }

    // ---------- The gatherer ----------
    private bool GathererWork(Actor actor, Village village, NpcSocialState who, double dt)
    {
        var works = who is { CurrentRole: Trades.Gatherer, CurrentActivity: "work" };
        var plant = actor.JobId?.StartsWith(PickJob, StringComparison.Ordinal) == true && village.Bearers.FirstOrDefault(b => b.Id == actor.JobId[PickJob.Length..]) is { Id: not null } known && LeftOn(known) > 0 ? known : (Bearer?)null;
        if (plant is null && (actor.Load >= GatheredAtOnce || actor.Load > 0 && (!works || NextPlant(actor, village, who) is null))) return BringHome(actor, village, who, dt);
        if (!works) return false;
        if (plant is null)
        {
            if (Tick % 5 != 0 || NextPlant(actor, village, who) is not { } next) { if (actor.JobId?.StartsWith(PickJob, StringComparison.Ordinal) == true) actor.JobId = null; actor.Work = null; return actor.JobId is not null; }
            DropField(actor); actor.JobId = PickJob + next.Id; plant = next;
        }
        var at = plant.Value;
        if (actor.Work != PicksPlants)
        {
            actor.Work = actor.Load > 0 ? Hauls : null; var side = actor.X < at.X ? -1 : 1; var far = at.Item == Goods.Apple ? 1.1 : .75; if (!CanStand(actor, at.X + side * far, at.Z + .2)) side = -side; var (x, z) = (at.X + side * far, at.Z + .2);
            if (Distance(actor.X, actor.Z, x, z) > .3)
            {
                if (GoTo(actor, x, z, dt)) return true;
                if (Distance(actor.X, actor.Z, at.X, at.Z) > 1.9) { plantsPutOff[at.Id] = Tick + (long)(NoWayWait * 6 / TickSeconds); DropField(actor); actor.JobId = null; return true; }
            }
            actor.Work = PicksPlants; actor.WorkDone = 0; actor.WorkTakes = 6 * (1.1 - who.Personality.Industriousness * .003);
        }
        Face(actor, at.X, at.Z); actor.LoadItem = at.Item; if ((actor.WorkDone += dt) < actor.WorkTakes) return true;
        actor.Load += PickFrom(at, Math.Min(HandfulOf, GatheredAtOnce - actor.Load)); actor.WorkDone = 0; actor.Work = null; if (LeftOn(at) == 0 || actor.Load >= GatheredAtOnce) actor.JobId = null; return true;
    }
    /// <summary>Into one basket goes one kind; the next one is what there is least of at home. The nearest plant nobody is at.</summary>
    private Bearer? NextPlant(Actor actor, Village village, NpcSocialState who)
    {
        var taken = actors.Where(a => a != actor && a.Alive && a.JobId?.StartsWith(PickJob, StringComparison.Ordinal) == true).Select(a => a.JobId![PickJob.Length..]).ToHashSet(StringComparer.Ordinal);
        var ripe = village.Bearers.Where(b => LeftOn(b) > 0 && !taken.Contains(b.Id) && !(plantsPutOff.TryGetValue(b.Id, out var until) && until > Tick)).ToList(); if (ripe.Count == 0) return null;
        var item = actor.Load > 0 ? actor.LoadItem : ripe.Select(b => b.Item).Distinct().OrderBy(i => Stored(who, i)).ThenBy(i => i, StringComparer.Ordinal).First(); if (Stored(who, item!) >= 18) return null;
        return ripe.Where(b => b.Item == item).OrderBy(b => Distance(actor.X, actor.Z, b.X, b.Z)).Select(b => (Bearer?)b).FirstOrDefault();
    }
    private bool BringHome(Actor actor, Village village, NpcSocialState who, double dt)
    {
        actor.JobId = "yard"; actor.Work = Hauls; var (x, z) = DropOf(village, who, baskets: true); if (Distance(actor.X, actor.Z, x, z) > 1.2 && GoTo(actor, x, z, dt)) return true;
        Enters(actor, YardKey(who)); PutDown(actor); return true;
    }

    // ---------- The baker ----------
    private sealed record Bakehouse((double X, double Z) Table, (double X, double Z) Oven, bool Drawn, Dictionary<string, (double X, double Z)> Places);
    private readonly Dictionary<string, Bakehouse> bakehouses = new(StringComparer.Ordinal);
    /// <summary>The oven the author has put near the bakery, the table beside it, and round them everything the baker has.</summary>
    private Bakehouse BakehouseOf(Village village)
    {
        var town = village.Land.Habitat.Id; if (bakehouses.TryGetValue(town, out var known)) return known;
        var door = village.Work.GetValueOrDefault(Trades.Baker) is { Count: > 0 } at ? at[0] : village.Square; var oven = village.Ovens.Count > 0 ? village.Ovens.MinBy(o => Distance(o.X, o.Z, door.X, door.Z)) : ((double X, double Z)?)null;
        var from = oven is { } o && Distance(o.X, o.Z, door.X, door.Z) < 14 ? (o.X, o.Z + .6) : door; var room = new Room(this, from); var table = room.Place(1.0); var places = new Dictionary<string, (double X, double Z)>(StringComparer.Ordinal);
        foreach (var item in new[] { Goods.Flour }.Concat(Goods.Baked).Concat(Goods.Gathered)) places[item] = room.Place(.42);
        return bakehouses[town] = new(table, oven ?? (door.X, door.Z - .4), oven is not null, places);
    }
    /// <summary>Free places round a point, one after another, none on another.</summary>
    private sealed class Room(GameWorld world, (double X, double Z) from)
    {
        private readonly List<(double X, double Z, double Wide)> taken = [];
        public (double X, double Z) Place(double wide)
        {
            foreach (var down in new[] { .7, 1.7, 2.7, 3.7 }) foreach (var far in new[] { 1.6, 2.5, 3.4, 4.3, 5.2, 6.1 }) foreach (var side in new[] { 1, -1 })
            {
                double x = from.X + side * far, z = from.Z + down; if (!world.CanStand(x, z) || !world.CanStand(x - wide, z) || !world.CanStand(x + wide, z) || taken.Any(t => Math.Abs(t.X - x) < t.Wide + wide && Math.Abs(t.Z - z) < .8)) continue;
                taken.Add((x, z, wide)); return (x, z);
            }
            return from;
        }
    }
    private bool BakerWork(Actor actor, Village village, NpcSocialState who, double dt)
    {
        if (who is not { CurrentRole: Trades.Baker, CurrentActivity: "work" }) return false;
        var kneads = actor.JobId?.StartsWith(KneadJob, StringComparison.Ordinal) == true; var bakes = actor.JobId?.StartsWith(BakeJob, StringComparison.Ordinal) == true;
        if (!kneads && !bakes)
        {
            if (Tick % 15 != 0 || NextRecipe(village, who) is not { } next) return false;
            DropField(actor); actor.JobId = KneadJob + next.Makes; kneads = true;
        }
        var house = BakehouseOf(village); var recipe = Goods.Recipes.First(r => r.Makes == actor.JobId![(kneads ? KneadJob : BakeJob).Length..]); var task = kneads ? Kneads : Bakes; var middle = kneads ? house.Table : house.Oven;
        if (actor.Work != task)
        {
            var side = kneads ? actor.X < middle.X ? -1 : 1 : -1; var far = kneads ? 1.05 : 1.35; var down = kneads ? .12 : .35; var (x, z) = Beside(actor, middle.X, middle.Z, side, far, down) ?? Beside(actor, middle.X, middle.Z, -side, far, down) ?? (middle.X + side * far, middle.Z + down);
            if (Distance(actor.X, actor.Z, x, z) > .15)
            {
                actor.Work = null; if (GoTo(actor, x, z, dt)) return true;
                if (Distance(actor.X, actor.Z, x, z) > 1.2) { DropField(actor); actor.JobId = null; return false; }
            }
            if (kneads && !recipe.Of.All(o => Stored(who, o.Item) >= o.Count)) { DropField(actor); actor.JobId = null; return true; } // Sold or stolen meanwhile.
            if (kneads) foreach (var (item, count) in recipe.Of) Store(actor.Id, item, -count);
            actor.Hauling = kneads ? null : recipe.Makes; actor.Work = task; actor.WorkDone = 0; actor.WorkTakes = (kneads ? 8 : 6) * (1.1 - who.Personality.Industriousness * .003);
        }
        Face(actor, middle.X, middle.Z); if ((actor.WorkDone += dt) < actor.WorkTakes) return true;
        actor.Work = null; actor.WorkDone = 0; if (kneads) { actor.JobId = BakeJob + recipe.Makes; return true; }
        Store(actor.Id, recipe.Makes, recipe.Many); actor.Hauling = null; actor.JobId = null; return true;
    }
    /// <summary>Of what there is flour and filling for, that which the village has least of; what lies unsold is not baked again.</summary>
    private Recipe? NextRecipe(Village village, NpcSocialState who)
    {
        var shelf = PeopleOf(village).Where(s => s.CurrentRole is Trades.Baker or Trades.Trader).ToList(); var enough = EnoughOf(village) + 3; Recipe? best = null; var least = double.MaxValue;
        foreach (var recipe in Goods.Recipes)
        {
            if (!recipe.Of.All(o => Stored(who, o.Item) >= o.Count)) continue; var have = shelf.Sum(s => Stored(s, recipe.Makes)); if (have >= enough) continue;
            var cost = have / (recipe.Makes is Goods.Bread or Goods.Flatbread ? 1.5 : 1) + Whim(who, 9000 + (int)WorldDay * 8 + recipe.Makes.Length) * .5; if (cost < least) (best, least) = (recipe, cost);
        }
        return best;
    }

    // ---------- The hero picks and eats ----------
    private Meal? meal;
    private void OrderPick(Actor hero, string? id)
    {
        if (!hero.Alive || id is null) return; if (BearerOf(id) is not { } plant) { Event("error", "Здесь нечего собирать."); return; }
        if (LeftOn(plant) == 0) { Event("info", "Здесь уже всё собрано. Подождите день-другой."); return; }
        CancelWindup(hero); hero.Order = "pick"; hero.OrderTargetId = id;
    }
    private Bearer? BearerOf(string id)
    {
        if (placements.TryGetValue(id, out var own)) return BearsOf(NightLights.LibraryId(project, own.Placement, own.Components)) is { } item ? new(id, item, own.Placement.X, own.Placement.Z + own.Placement.Height / 2) : null;
        if (covers.Empty) return null; const double near = 30;
        foreach (var plant in covers.Items(Player.X - near, Player.Z - near, Player.X + near, Player.Z + near)) if (plant.Id == id) return BearsOf(plant.Plant.LibraryId) is { } item ? new(id, item, plant.X, plant.Z) : null;
        return null;
    }
    private void PickOrders(Actor hero, double dt)
    {
        if (hero.OrderTargetId is not { } id || BearerOf(id) is not { } plant) { hero.Order = "none"; return; }
        if (Distance(hero.X, hero.Z, plant.X, plant.Z) > 1.4)
        {
            if (hero.Action != "idle" || GoTo(hero, plant.X, plant.Z + .3, dt)) return;
            if (Distance(hero.X, hero.Z, plant.X, plant.Z) > InteractDistance) { hero.Order = "none"; Event("error", "Не подойти: путь перекрыт."); return; }
        }
        hero.Order = "none"; Face(hero, plant.X, plant.Z); var stack = Make(items[plant.Item], Math.Min(HandfulOf, LeftOn(plant))); if (LeftOn(plant) == 0) return; var fits = TakeIn(stack, "Собрано"); if (fits == 0) Event("error", $"Не унести: {Told(stack)} ({WhyNot(stack)})."); else PickFrom(plant, fits);
    }
    private void Eat(ItemDefinition food) { meal = new() { ItemId = food.Id, Heal = food.Heal ?? 0, Left = food.EatSeconds!.Value, Seconds = food.EatSeconds.Value }; Event("item", $"{food.Name}: +{food.Heal:0} здоровья за {food.EatSeconds:0} с, если никто не помешает."); }
    private void Chew(double dt)
    {
        if (meal is not { } now) return; if (!Player.Alive) { meal = null; return; }
        var step = Math.Min(dt, now.Left); Player.Hp = Math.Min(Player.MaxHp, Player.Hp + now.Heal * step / now.Seconds); meal = now.Left - step <= 1e-6 ? null : now with { Left = now.Left - step };
    }
    private void SpoilMeal() { if (meal is null) return; meal = null; Event("info", "Удар выбил еду из рук."); }
}
