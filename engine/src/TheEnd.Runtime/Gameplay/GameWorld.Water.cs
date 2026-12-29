using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// Water to drink: a jar, a well, a barrel of rain. A drink gives the hero back a little health and mana; after two or three the hero has had enough
/// for a while and says so. The hero has no thirst. People of a village do, and go to the nearest water a few times a day.
/// </summary>
public sealed partial class GameWorld
{
    public const string Drinks = "drink";
    /// <summary>What one drink gives back, and how long it takes, seconds.</summary>
    public const double DrinkHp = 6, DrinkMana = 10, DrinkSeconds = 1.6;
    /// <summary>How long the hero is full of water after the last drink, hours of the world.</summary>
    public const double FullHours = 2;
    /// <summary>With this much thirst a villager goes to drink between two works; with the second one even the trader leaves the counter.</summary>
    public const double Thirsty = 60, Parched = 90;
    private const string DrinkJob = "drink:"; private const double VillagerDrinks = 4, DrinkTripSeconds = 60;
    public static readonly IReadOnlyList<string> Enough =
    [
        "Я так лопну!", "Больше не могу.", "Во мне, наверно, уже сто процентов воды.", "Столько пить вредно.", "Нет больше сил пить.", "Сначала надо пописать."
    ];
    private double manaSpent; private WaterState? drunk; private int saidEnough = -1; private readonly Dictionary<string, long> drinkUntil = new(StringComparer.Ordinal);
    public double MaxMana => HeroRules.MaxMana(SpentPoints);
    /// <summary>Nothing takes mana away yet; what is missing is kept and saved all the same.</summary>
    public double Mana => Math.Max(0, MaxMana - manaSpent);
    private long WorldNow => Tick + hourOffsetTicks;

    // ---------- The hero ----------
    private bool HadEnough()
    {
        if (drunk is { } had && (WorldNow - had.Since >= FullHours * TicksPerHour || WorldNow < had.Since)) drunk = null;
        return drunk is { } now && now.Count >= now.Limit;
    }
    private void SayEnough() { var next = (int)(Dice(310) * (Enough.Count - 1)) % (Enough.Count - 1); if (next >= saidEnough && saidEnough >= 0) next++; saidEnough = next; Say(Enough[next]); }
    /// <summary>Beside the water: one drink, then the order is done.</summary>
    private void Drink(Actor hero, Body water, double dt)
    {
        if (hero.Action != "idle") return; if (hero.Work != Drinks) { if (HadEnough()) { hero.Order = "none"; SayEnough(); return; } CombatMode = false; hero.Work = Drinks; hero.WorkDone = 0; hero.WorkTakes = DrinkSeconds; }
        Face(hero, water.Shape.X, water.Shape.Z); hero.WorkDone += dt; if (hero.WorkDone < hero.WorkTakes) return;
        hero.Order = "none"; StopDrinking(hero); hero.Hp = Math.Min(hero.MaxHp, hero.Hp + DrinkHp); manaSpent = Math.Max(0, manaSpent - DrinkMana);
        drunk = new() { Count = (drunk?.Count ?? 0) + 1, Limit = drunk?.Limit ?? (Dice(311) < .5 ? 2 : 3), Since = WorldNow }; Event("item", $"Вода: +{DrinkHp:0} здоровья, +{DrinkMana:0} маны.");
    }
    private static void StopDrinking(Actor actor) { if (actor.Work != Drinks) return; actor.Work = null; actor.WorkDone = actor.WorkTakes = 0; }
    private void RestoreWater(GameWorldState state) { manaSpent = state.Mana is { } mana ? Math.Clamp(MaxMana - mana, 0, MaxMana) : 0; drunk = state.Water; StopDrinking(Player); }

    // ---------- The people ----------
    private double ThirstOf(NpcSocialState who) => who.Needs.Thirst ?? Whim(who, 8100) * Thirsty;
    private void Quench(string npcId, double thirst) { if (npcStates.TryGetValue(npcId, out var who)) npcStates[npcId] = who with { Needs = who.Needs with { Thirst = thirst } }; }
    /// <summary>The trip to the water, from the first step to the last drink. False when one does not want to drink or is busy.</summary>
    private bool DrinkBrain(Actor actor, double dt)
    {
        var goes = actor.JobId?.StartsWith(DrinkJob, StringComparison.Ordinal) == true;
        if (!goes)
        {
            if (Tick % 5 != 0 || !IsVillager(actor) || actor.ArenaRunId is not null || Indoors(actor) || actor.Scared || actor.Action != "idle" || actor.Load > 0 || actor.Hauling is not null || Talking(actor.Id) || ShopNpcId == actor.Id) return false;
            if (!npcStates.TryGetValue(actor.Id, out var who) || who.CurrentGoal != VillageLife || who.CurrentActivity == "sleep" || ThirstOf(who) is var thirst && thirst < Thirsty || VillageOf(who) is not { } village) return false;
            if (actor.JobId is not null || actor.Work is not null) { if (thirst < Parched || actor.JobId != StandJob) return false; LeaveTrade(actor); }
            // The nearest one, unless there is a crowd round it.
            if (village.Water.Select(ThingOf).OfType<Body>().Where(b => b.State == BodyState.Stands).MinBy(b => Gap(b, actor.X, actor.Z) + 8 * actors.Count(a => a.JobId == DrinkJob + b.Id)) is not { } nearest) return false;
            actor.JobId = DrinkJob + nearest.Id; drinkUntil[actor.Id] = Tick + (long)(DrinkTripSeconds / TickSeconds);
        }
        void Leave(double left) { StopDrinking(actor); actor.JobId = null; actor.Way = null; drinkUntil.Remove(actor.Id); Quench(actor.Id, left); }
        if (ThingOf(actor.JobId![DrinkJob.Length..]) is not { State: BodyState.Stands } water || !drinkUntil.TryGetValue(actor.Id, out var until) || Tick > until) { Leave(Thirsty * .7); return true; }
        if (actor.Scared || actor.Action != "idle") { StopDrinking(actor); return true; }
        if (Gap(water, actor.X, actor.Z) > ThingReach) { StopDrinking(actor); if (!GoTo(actor, water.Shape.X, water.Shape.Z, dt) && Gap(water, actor.X, actor.Z) > InteractDistance) Leave(Thirsty * .7); else if (actor.Moving || Gap(water, actor.X, actor.Z) > InteractDistance) return true; }
        if (actor.JobId is null) return true;
        if (actor.Work != Drinks) { actor.Work = Drinks; actor.WorkDone = 0; actor.WorkTakes = VillagerDrinks; }
        Face(actor, water.Shape.X, water.Shape.Z); actor.WorkDone += dt; if (actor.WorkDone >= actor.WorkTakes) Leave(0);
        return true;
    }
}
