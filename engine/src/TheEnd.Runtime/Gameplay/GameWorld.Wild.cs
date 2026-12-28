using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// The wild: who lives on the land the author has painted for them, how they are born, grow, starve and feed. Wolves take from the hares as
/// much as they need and never the last of them; a wood without hares makes them hungry, and a hungry pack leaves its land for people or for another pack.
/// </summary>
public sealed partial class GameWorld
{
    /// <summary>Hunger of one with an ordinary appetite grows by this much an hour of the game; from HuntAt it hunts, from RaidAt it leaves its land for food; without any prey by the author's will it stops at NoPreyHunger.</summary>
    public const double HungerPerHour = 2.5, HuntAt = 45, RaidAt = 85, NoPreyHunger = 40;
    /// <summary>With such hunger and no game at hand they come at night for what people keep; from DareAt on by day too.</summary>
    public const double StealAt = 60, DareAt = 95;
    /// <summary>So many of a herd are left alive by hunters.</summary>
    public const int PreyLeft = 2;
    /// <summary>Farther from the hero than this animals do not walk, they are only counted. Metres.</summary>
    public const double WildAwake = 80;
    /// <summary>A quest goal that counts any animal of a kind: "kind-hare". A flag by which a quest has made a kind hungry until it takes something of people's.</summary>
    public const string KindTarget = "kind-", HungryFlag = "hungry-";
    /// <summary>Hungry by the will of a quest: enough to come at night, not yet for attacking people by day.</summary>
    public const double MadeHungry = 84;
    private bool MadeToHunger(string kind) => flags.Count > 0 && flags.Contains(HungryFlag + kind);
    private void Sated(string kind, string eaten) { if (Beasts.LifeOf(eaten).Tame) flags.Remove(HungryFlag + kind); }
    private const double PreyReach = 60, HealPerHour = .1;

    private sealed record Land(HabitatDefinition Habitat, HabitatArea Range, HabitatArea Den);
    private readonly Dictionary<string, Land> lands = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Habitat, string Character), long> nextBirths = [];
    private readonly Dictionary<string, string?> kinds = new(StringComparer.Ordinal);

    private string? KindOf(Actor actor)
    {
        if (!kinds.TryGetValue(actor.CharacterId, out var kind)) kinds[actor.CharacterId] = kind = Beasts.BeastOf(characters[actor.CharacterId].MotionSet) is { } beast ? Beasts.KindOf(beast) : null;
        return kind;
    }
    /// <summary>How far from its middle a body can be struck, metres.</summary>
    private double BodyRadius(Actor actor) => KindOf(actor) is { } kind ? ActorRadius * (1 + (Beasts.LifeOf(kind).Girth - 1) * actor.Growth) : ActorRadius;
    private bool IsBeast(Actor actor) => KindOf(actor) is not null;
    private static bool Grown(Actor beast) => beast.Growth >= Beasts.Grown;

    // ---------- Stats of everybody but the hero ----------
    /// <summary>A stat of an NPC or an animal against the ordinary five; none set means ordinary.</summary>
    private double Over(Actor actor, string stat) => actor.Id == PlayerId || characters[actor.CharacterId].Stats is not { } stats ? 0 : HeroRules.Get(stats, stat) is var value and > 0 ? value - HeroRules.StartStat : 0;
    public static double MaxHpOf(CharacterDefinition character) => character.Role == "player" || character.Stats is not { } stats ? character.MaxHp
        : Math.Max(1, character.MaxHp + (HeroRules.Get(stats, HeroRules.Constitution) is var body and > 0 ? (body - HeroRules.StartStat) * HeroRules.HpPerConstitution : 0) + HeroRules.Get(stats, HeroRules.Hp) * HeroRules.HpPerPoint);
    private double HpNow(Actor beast) => Math.Max(1, MaxHpOf(characters[beast.CharacterId]) * (.35 + .65 * beast.Growth));

    // ---------- Who lives where ----------
    private void SettleLands()
    {
        lands.Clear(); nextBirths.Clear(); villages = null;
        foreach (var habitat in project.Habitats) lands[habitat.Id] = new(habitat, new(habitat.Range), new(habitat.Den));
    }
    private void Populate(Land land)
    {
        foreach (var member in land.Habitat.Members)
            for (var i = 0; i < member.Count + (member.Young ?? 0); i++) Born(land, member.CharacterId, i < member.Count ? 1 : .15);
    }
    private Actor? Born(Land land, string characterId, double growth, double fromHero = 0)
    {
        if (!characters.TryGetValue(characterId, out var character) || PlaceIn(land, ++serial, fromHero) is not { } at) return null;
        var actor = new Actor { Id = "wild-" + serial, CharacterId = characterId, Team = TeamOf(character), HabitatId = land.Habitat.Id, X = at.X, Z = at.Z, HomeX = at.X, HomeZ = at.Z, Growth = growth, Hp = 1, MaxHp = 1, Hunger = 10 + Chance(serial, 7, 3) * .2 };
        actor.Hp = actor.MaxHp = HpNow(actor); AddActor(actor); return actor;
    }
    /// <summary>A free place in the painted spawn land, or in the whole range when none is painted.</summary>
    private (double X, double Z)? PlaceIn(Land land, long seed, double fromHero)
    {
        foreach (var area in new[] { land.Den, land.Range })
        {
            if (area.Empty) continue;
            for (var attempt = 0; attempt < 40; attempt++)
            {
                var pick = (long)((Chance(seed, attempt, 51) * 10000L + Chance(seed, attempt, 52) * 100L + Chance(seed, attempt, 53)) / 1e6 * area.Cells);
                var (x, z) = area.At(Math.Clamp(pick, 0, area.Cells - 1));
                if (x > 0 && z > 0 && x < Width && z < Depth && CanStand(x, z) && Distance(x, z, Player.X, Player.Z) >= fromHero) return (x, z);
            }
        }
        return null;
    }

    /// <summary>Once a second: they grow, hunger, heal and are born.</summary>
    private void UpdateWild()
    {
        if (Tick % 30 != 0) return;
        const double Hours = 30.0 / TicksPerHour; var hourly = Tick % TicksPerHour == 0;
        foreach (var beast in actors)
        {
            if (!beast.Alive || KindOf(beast) is not { } kind || beast.ArenaRunId is not null) continue;
            var life = Beasts.LifeOf(kind);
            if (beast.Growth < 1) { var share = beast.Hp / beast.MaxHp; beast.Growth = Math.Min(1, beast.Growth + Hours / life.GrowHours); beast.MaxHp = HpNow(beast); beast.Hp = Math.Clamp(beast.MaxHp * share, .1, beast.MaxHp); }
            if (life.Prey.Count > 0) beast.Hunger = Math.Max(beast.Hunger, Math.Min(beast.Band is { } band && HasPrey(band) ? life.MostHunger : NoPreyHunger, beast.Hunger + HungerPerHour * Hours * (characters[beast.CharacterId].Nature?.Appetite ?? 100) / 100));
            if (beast.Hunger < MadeHungry && MadeToHunger(kind)) beast.Hunger = MadeHungry;
            if (beast.Hp < beast.MaxHp && beast.Quarry is null) beast.Hp = Math.Min(beast.MaxHp, beast.Hp + beast.MaxHp * HealPerHour * Hours);
        }
        foreach (var land in lands.Values) if (land.Habitat.Breeds != false) foreach (var member in land.Habitat.Members) Breed(land, member);
        if (hourly) foreach (var band in bands.Values.ToList()) HuntUnseen(band);
    }
    private void Breed(Land land, HabitatMember member)
    {
        if (!characters.TryGetValue(member.CharacterId, out var character) || Beasts.BeastOf(character.MotionSet) is not { } beast) return;
        var alive = actors.Where(a => a.Alive && a.HabitatId == land.Habitat.Id && a.CharacterId == member.CharacterId).ToList(); var missing = member.Count + (member.Young ?? 0) - alive.Count; var key = (land.Habitat.Id, member.CharacterId);
        if (missing <= 0) { nextBirths.Remove(key); return; }
        var life = Beasts.LifeOf(Beasts.KindOf(beast)); var parents = alive.Count(Grown) >= 2;
        if (!nextBirths.TryGetValue(key, out var due)) { nextBirths[key] = Tick + (long)((parents ? life.BirthHours : life.ComeHours) * TicksPerHour); return; }
        if (Tick < due) return;
        nextBirths.Remove(key);
        if (parents)
        {
            // The hungry do not breed; try again later.
            if (alive.Average(a => a.Hunger) > HuntAt + 15) return;
            for (var i = 0; i < Math.Min(missing, life.Litter); i++) Born(land, member.CharacterId, 0, 8);
        }
        else if (Born(land, member.CharacterId, 1, 35) is null) nextBirths[key] = Tick + TicksPerHour; // Not before the hero's eyes.
    }

    // ---------- Food ----------
    /// <summary>Whether the author has given them anything to hunt at all: without it hunger does not drive them mad.</summary>
    private bool HasPrey(Band band) => band.HasPrey ??= Meals(band.Kind) is { Count: > 0 } prey && (project.Habitats.Any(h => h.Members.Any(m => m.Count > 0 && characters.TryGetValue(m.CharacterId, out var c) && Beasts.BeastOf(c.MotionSet) is { } b && prey.Contains(Beasts.KindOf(b)))
            && lands.TryGetValue(h.Id, out var land) && (land.Range.Near(band.X, band.Z, PreyReach) || band.HabitatId is { } own && lands.TryGetValue(own, out var mine) && Touch(land.Range, mine.Range)))
        || actors.Any(a => a.PlacementId is not null && KindOf(a) is { } k && prey.Contains(k) && Distance(a.HomeX, a.HomeZ, band.X, band.Z) <= PreyReach));
    private static IReadOnlyList<string> Prey(string kind) => Beasts.LifeOf(kind).Prey;
    /// <summary>Its game and what it steals from people.</summary>
    private static IReadOnlyList<string> Meals(string kind) => eats.GetOrAdd(kind, k => [.. Beasts.LifeOf(k).Prey, .. Beasts.LifeOf(k).Steals]);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, IReadOnlyList<string>> eats = new(StringComparer.Ordinal);
    /// <summary>The herd can spare one: hunters leave it <see cref="PreyLeft"/>.</summary>
    private bool Spares(Actor one) => actors.Count(a => a.Alive && a.HabitatId == one.HabitatId && a.CharacterId == one.CharacterId && (one.HabitatId is not null || Distance(a.HomeX, a.HomeZ, one.HomeX, one.HomeZ) <= PreyReach)) > PreyLeft;
    private bool Dares(double hunger) => hunger >= StealAt && Night || hunger >= DareAt;
    /// <summary>What people keep within a night's walk of the lair, the nearest to the pack; one is always left of each kind to breed from.</summary>
    private Actor? StockFor(Band band, double hunger, Actor? from = null, double reach = RaidReach)
    {
        var steals = Beasts.LifeOf(band.Kind).Steals; if (steals.Count == 0 || !Dares(from is null ? hunger : Math.Max(hunger, StealAt))) return null;
        var grown = band.Members.Count(Grown); from ??= band.Leader ?? band.Members[0];
        return actors.Where(a => a.Alive && a.ArenaRunId is null && KindOf(a) is { } kind && steals.Contains(kind) && Beasts.LifeOf(kind).Hunters <= grown && Distance(a.X, a.Z, band.X, band.Z) <= RaidReach
            && Distance(a, from) <= reach && !InSafeZone(a) && RoomAt(a.X, a.Z) is null && Spares(a)).MinBy(a => (Distance(a, from), a.Id));
    }
    private static bool Touch(HabitatArea a, HabitatArea b) => !a.Empty && !b.Empty && a.Left <= b.Right + 20 && b.Left <= a.Right + 20 && a.Top <= b.Bottom + 20 && b.Top <= a.Bottom + 20;
    /// <summary>The nearest one to hunt whose herd can spare it.</summary>
    private Actor? PreyFor(Band band, double reach)
    {
        var prey = Prey(band.Kind); if (prey.Count == 0) return null; var from = band.Leader ?? band.Members[0]; Actor? best = null; var far = double.MaxValue;
        var hunters = band.Members.Count(Grown) * Beasts.LifeOf(band.Kind).Force; var hunger = band.Members.Average(a => a.Hunger);
        foreach (var one in actors)
        {
            if (!one.Alive || one.ArenaRunId is not null || KindOf(one) is not { } kind || !prey.Contains(kind) || Beasts.LifeOf(kind) is var game && (hunters < game.Hunters || hunger < game.WorthAt)) continue;
            // A big one feeds them all: it is worth a longer way.
            var way = Distance(from, one); var d = way * (hunters > 2 && game.Food > 200 ? .5 : 1); if (way >= reach || d >= far || !OnLand(band, one.X, one.Z, 15) || InSafeZone(one)) continue;
            if (!Spares(one)) continue;
            (best, far) = (one, d);
        }
        return best;
    }
    private void HuntUnseen(Band band)
    {
        if (band.Members.Count == 0 || band.ArenaRunId is not null || Distance(band.X, band.Z, Player.X, Player.Z) <= WildAwake || band.Members.Average(a => a.Hunger) < HuntAt) return;
        var asked = MadeToHunger(band.Kind) ? StockFor(band, band.Members.Average(a => a.Hunger)) : null;
        if ((asked ?? PreyFor(band, 400) ?? StockFor(band, band.Members.Average(a => a.Hunger))) is not { } caught || Distance(caught, Player) <= WildAwake) return;
        Sated(band.Kind, KindOf(caught)!); Feed(band.Members, Beasts.LifeOf(KindOf(caught)!).Food); if (Beasts.LifeOf(KindOf(caught)!).Tame) News("stock_killed", caught.X, caught.Z, "stock");
        if (caught.HabitatId is not null) RemoveActor(caught); else { caught.Action = "dead"; caught.ActionTime = CorpseLying; caught.Hp = 0; caught.Decay = Bones; caught.Respawn = 90; }
    }
    /// <summary>They share it: every next bite is the hungriest one's, and nobody eats more than it needs.</summary>
    private static void Feed(IReadOnlyList<Actor> eaters, double food)
    {
        while (food > 0 && eaters.MaxBy(a => a.Hunger) is { Hunger: > 0 } one) { var eaten = Math.Min(Math.Min(food, 10), one.Hunger); one.Hunger -= eaten; food -= eaten; }
    }

    private List<HabitatState> HabitatStates() => [.. lands.Values.Select(land => new HabitatState { HabitatId = land.Habitat.Id, Lives = [.. nextBirths.Where(b => b.Key.Habitat == land.Habitat.Id).Select(b => new HabitatLife { CharacterId = b.Key.Character, NextBirthTick = b.Value })] })];
    /// <summary>A land painted after the game was saved is settled now; one the save knows goes on as it was.</summary>
    private void RestoreWild(GameWorldState state)
    {
        SettleLands(); bands.Clear();
        foreach (var known in state.Habitats) if (lands.ContainsKey(known.HabitatId)) foreach (var life in known.Lives) if (life.NextBirthTick is { } due) nextBirths[(known.HabitatId, life.CharacterId)] = due;
        foreach (var land in lands.Values) if (state.Habitats.All(h => h.HabitatId != land.Habitat.Id)) Populate(land);
        GatherBands();
        foreach (var band in bands.Values) if (band.Members.FirstOrDefault(a => a.Quarry is not null && Find(a.Quarry) is not null) is { } hunter) { band.Stance = KindOf(Find(hunter.Quarry!)!) is not { } game ? "attack" : Prey(band.Kind).Contains(game) ? "hunt" : Meals(band.Kind).Contains(game) ? "raid" : "attack"; band.TargetId = hunter.Quarry; band.Since = band.Touch = Now; band.Strength = band.Members.Count(Grown); }
    }
}
