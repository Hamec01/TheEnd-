using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// What animals have in mind. Those of one kind that live together are a band with one mind: at peace they sleep, stroll and feed; whoever comes
/// onto their land is let pass, warned or attacked, by their temper, hunger, pups and the hour; a hungry band hunts, a starving one
/// leaves its land. Timid ones (hares) have no such thoughts: they graze and run. How a pack bites is in GameWorld.Pack.
/// </summary>
public sealed partial class GameWorld
{
    public const string Sleeps = "sleep", Howls = "howl", Snarls = "snarl", Eats = "eat", Alert = "alert";
    /// <summary>How far a pack placed one by one keeps together, how far it follows one who has hurt it, how far each walks about, metres.</summary>
    public const double HowlRadius = 14, BeastLeash = 20, RoamRadius = 5;
    /// <summary>The land of a pack for which none was painted; how far beyond its land a pack follows; from where it sees people. Metres.</summary>
    public const double OwnRadius = 12, ChaseMetres = 8, SeesAt = 14;
    /// <summary>One asleep notices an enemy only this near, as a share of its usual distance.</summary>
    public const double AsleepSight = .4;
    public const double HowlSeconds = 1.3, SnarlSeconds = .6;
    /// <summary>A pack may well leave its land with the hero this near to see it; people farther than RaidReach from its lair are safe. Metres.</summary>
    public const double RaidReach = 120;
    /// <summary>So many dead make the rest of a pack run home, for so long they are remembered; then the pack does not come for the stock for so long. Seconds.</summary>
    public const int LostBreaks = 2; private const double MournSeconds = 120, BrokenRest = 240, RunHomeSeconds = 60;
    /// <summary>A guard goes for a beast of prey that has left its land this near, but not farther than this from its post; and runs so much faster than it walks.</summary>
    public const double GuardSpies = 32, GuardGoes = 50, GuardHurry = 1.4;
    private const double RestSeconds = 12, Strolling = .28, ForgetSeconds = 30, HuntSeconds = 18, RaidSeconds = 90, EatSeconds = 7, FleeSeconds = 9;

    private sealed class Regard { public string Mind = "ignore"; public double Seen, Since, Probe; }
    private sealed class Band
    {
        public required string Key, Kind; public string? HabitatId, ArenaRunId;
        public readonly List<Actor> Members = []; public Actor? Leader; public double X, Z;
        /// <summary>calm, warn, attack, hunt, raid, flee or eat; about whom.</summary>
        public string Stance = "calm"; public string? TargetId; public double Since, Touch, Until, Struck = -99, NextRaid, LostAt = -999, RaidedAt = -999; public int Strength, Lost; public bool Broken, Told;
        public readonly Dictionary<string, Regard> Known = []; public bool? HasPrey; public long NextRoam;
        public bool Fights => Stance is "attack" or "hunt" or "raid";
    }
    private readonly Dictionary<string, Band> bands = new(StringComparer.Ordinal);
    private readonly List<Actor> raiders = [];
    /// <summary>Beasts of prey off their own land: whether they hunt, run or are lost there, guards drive them out.</summary>
    private readonly List<Actor> strays = [];
    private double Now => Tick * TickSeconds;

    /// <summary>Who belongs with whom, once a tick. Animals placed by hand near each other are one band, those of a painted land another.</summary>
    private void GatherBands()
    {
        foreach (var band in bands.Values) band.Members.Clear();
        raiders.Clear(); strays.Clear();
        foreach (var beast in actors)
        {
            if (KindOf(beast) is not { } kind || IsCorpse(beast) || beast.Id == PlayerId) continue;
            if (beast.Band is null)
            {
                beast.Band = Beasts.LifeOf(kind).Lone && Grown(beast) ? null : bands.Values.FirstOrDefault(b => b.Kind == kind && b.HabitatId == beast.HabitatId && b.ArenaRunId == beast.ArenaRunId && (b.HabitatId is not null || b.ArenaRunId is not null || Distance(b.X, b.Z, beast.HomeX, beast.HomeZ) <= HowlRadius));
                if (beast.Band is null)
                {
                    var land = beast.HabitatId is { } id && lands.TryGetValue(id, out var painted) ? painted : null; var (x, z) = land is null ? (beast.HomeX, beast.HomeZ) : land.Den.Empty ? land.Range.Middle() : land.Den.Middle();
                    bands[beast.Id] = beast.Band = new() { Key = beast.Id, Kind = kind, HabitatId = beast.HabitatId, ArenaRunId = beast.ArenaRunId, X = x, Z = z };
                }
            }
            if (!beast.Alive) { beast.Quarry = null; beast.Leader = false; continue; }
            beast.Band.Members.Add(beast); if (beast.Quarry is not null && beast.ArenaRunId is null) raiders.Add(beast);
        }
        foreach (var band in bands.Values) if (band.ArenaRunId is null && band.Members.Count > 0 && Beasts.LifeOf(band.Kind) is { Timid: false, Shy: false, Prey.Count: > 0 }) foreach (var one in band.Members) if (!OnLand(band, one.X, one.Z, ChaseMetres) || Now - band.RaidedAt < RaidSeconds + RunHomeSeconds && Distance(one.X, one.Z, one.HomeX, one.HomeZ) > 15) strays.Add(one);
        foreach (var gone in bands.Where(b => b.Value.ArenaRunId is not null && b.Value.Members.Count == 0).Select(b => b.Key).ToList()) bands.Remove(gone);
        foreach (var band in bands.Values)
        {
            if (band.Leader is { Alive: true } old && band.Members.Contains(old) && band.Members.Count > 1) continue;
            foreach (var one in band.Members) one.Leader &= band.Members.Count > 1;
            band.Leader = band.Members.Count < 2 || !Beasts.LifeOf(band.Kind).Pack ? null : band.Members.FirstOrDefault(a => a.Leader) ?? band.Members.Where(Grown).OrderByDescending(a => a.MaxHp).ThenBy(a => a.Id, StringComparer.Ordinal).FirstOrDefault();
            if (band.Leader is not null) band.Leader.Leader = true;
        }
    }
    private void UpdateBands()
    {
        GatherBands();
        foreach (var band in bands.Values)
            if ((Tick + StableHash(band.Key)) % 6 == 0 && band.Members.Count > 0 && !Beasts.LifeOf(band.Kind).Timid) Think(band);
    }

    private bool OnLand(Band band, double x, double z, double margin = 0) => band.ArenaRunId is not null
        || (band.HabitatId is { } id && lands.TryGetValue(id, out var land) && !land.Range.Empty ? land.Range.Near(x, z, margin) : Distance(x, z, band.X, band.Z) <= OwnRadius + margin);
    private static double Nearest(IEnumerable<Actor> band, Actor to) => band.Min(a => Distance(a, to));
    private bool Night => WorldHour is >= 20 or < 6;

    private void Think(Band band)
    {
        var grown = band.Members.Where(Grown).ToList(); var now = Now;
        if (grown.Count == 0) { Calm(band); return; }
        var target = band.TargetId is { } id ? Find(id) : null; var life = Beasts.LifeOf(band.Kind);
        if (life.Shy && band.ArenaRunId is null && Feared(band, grown[0], life.FleesAt) is { } feared) { Calm(band); band.Stance = "flee"; band.TargetId = feared.Id; band.Until = now + 3; return; }
        if ((band.Fights || band.Stance == "eat") && Broken(band, grown, target)) return;
        if (band.Stance == "raid" && (target is null || IsBeast(target) && Beasts.LifeOf(KindOf(target)!).Tame)) { Raiding(band, grown, target); return; }
        if (band.Fights)
        {
            if (target is not { Alive: true } || target.ArenaRunId != band.ArenaRunId || InSafeZone(target)) { if (band.Stance == "attack" && target is not null && Standing(band, grown[0], target, 8) is { } next) { Set(band, next, "attack"); return; } Calm(band); return; }
            var pupsNear = band.Members.Count > grown.Count && Distance(target.X, target.Z, band.X, band.Z) < 15; var fallen = band.Strength - grown.Count;
            if (band.ArenaRunId is null && !pupsNear && (fallen > 0 && fallen * 2 >= band.Strength || band.Strength == 1 && grown[0].Hp < grown[0].MaxHp * .4 && band.Stance != "hunt"))
            {
                band.Stance = "flee"; band.Until = now + FleeSeconds; Forgive(band, target); if (target.Id == PlayerId) Event("info", band.Strength > 1 ? life.Pack ? "Стая дрогнула и уходит." : "Звери отступают." : "Зверь отступает.", grown[0].X, grown[0].Z); return;
            }
            var near = Nearest(grown, target); if (near < 3) band.Touch = now;
            var breath = 8 + grown.Max(a => 5 + Over(a, HeroRules.Constitution)) * .8; var angry = now - band.Struck < 10;
            var over = band.Stance switch
            {
                "hunt" => now - band.Since > HuntSeconds,
                "raid" => now - band.Since > RaidSeconds,
                _ => band.ArenaRunId is null && !OnSight(band, target) && (near > BeastLeash || now - band.Touch > breath || !angry && near > 4 && !OnLand(band, target.X, target.Z, ChaseMetres))
            };
            if (over) { if (band.Stance == "attack" && target.Id == PlayerId) Event("info", "Преследование окончено: вас отпустили.", target.X, target.Z); band.Until = now + 15; Forgive(band, target); Calm(band); }
            return;
        }
        if (band.Stance is "flee" or "eat") { if (now < band.Until && !(band.Broken && grown.All(a => Distance(a.X, a.Z, a.HomeX, a.HomeZ) <= RoamRadius) && now - band.LostAt > FleeSeconds)) return; if (band.Stance == "eat") Eaten(band, target); Calm(band);
            // Already in the yard and not yet full: another one, before they go home.
            if (target is not null && IsBeast(target) && Beasts.LifeOf(KindOf(target)!).Tame && grown.Average(a => a.Hunger) is >= HuntAt and var still && StockFor(band, still, grown[0], 25) is { } more) { Set(band, more, "raid"); return; }
        }

        if (band.ArenaRunId is not null) { if (Player.Alive && Player.ArenaRunId == band.ArenaRunId) Set(band, Player, "attack"); return; }
        var close = Distance(band.X, band.Z, Player.X, Player.Z) <= WildAwake + 40 || Nearest(grown, Player) <= WildAwake;
        if (!close) return;
        if (life.Shy) { Hungry(band, grown); return; }
        // People on the land.
        Actor? warned = null;
        foreach (var person in actors)
        {
            if (!person.Alive || Outlaw(person) || person.ArenaRunId is not null || IsBeast(person) || Distance(person.X, person.Z, band.X, band.Z) > 400) continue;
            var near = double.MaxValue; var seen = false;
            foreach (var one in grown) { var d = Distance(one, person); near = Math.Min(near, d); seen |= d <= SeesAt * (1 + Over(one, HeroRules.Perception) * .04) * (one.Mood == Sleeps ? AsleepSight : 1) && Knows(one, person); }
            if (InSafeZone(person) || !MayBeHarmed(person)) continue;
            if (person.Team is "player" or "ally" && OnSight(band, person)) { Set(band, person, "attack"); return; }
            if (!seen || !OnLand(band, person.X, person.Z)) continue;
            var defends = band.Members.Count > grown.Count || grown.Average(a => a.Hunger) >= HuntAt; var anger = Anger(band, grown);
            if (!band.Known.TryGetValue(person.Id, out var regard) || now - regard.Seen > ForgetSeconds)
            {
                var roll = Chance(Tick, StableHash(band.Key), 41);
                band.Known[person.Id] = regard = new() { Since = now, Probe = now + 3, Mind = roll < anger * .6 ? "attack" : defends || anger > 0 && roll < anger + 25 ? "warn" : "ignore" };
                if (regard.Mind == "warn" && person.Id == PlayerId) Event("info", life.Pack && band.Members.Count > 1 ? "Стая рычит: вы на её земле." : $"{Name(grown[0])} грозит: вы на чужой земле.", grown[0].X, grown[0].Z);
            }
            regard.Seen = now;
            if (regard.Mind != "attack" && now >= regard.Probe && anger > 0)
            {
                // Coming near, or staying where one was told to leave, tries their patience.
                var pressed = near < (regard.Mind == "warn" ? 4 : 1.8); if (pressed || regard.Mind == "warn" && defends && now - regard.Since > 10)
                {
                    regard.Probe = now + 4; var roll = Chance(Tick, StableHash(band.Key), 43); if (roll < anger * .6 + (pressed ? 20 : 10)) regard.Mind = "attack"; else if (regard.Mind == "ignore") regard.Mind = "warn";
                }
            }
            if (regard.Mind == "attack") { Set(band, person, "attack"); return; }
            if (regard.Mind == "warn" && near < SeesAt) warned ??= person;
        }
        if (warned is not null) { band.Stance = "warn"; band.TargetId = warned.Id; return; }
        Calm(band); Hungry(band, grown);
    }
    /// <summary>Whom a shy hunter hides from: people and bigger hunters that have come near.</summary>
    private Actor? Feared(Band band, Actor shy, double near) => actors.Where(a => a.Alive && a.ArenaRunId is null && (KindOf(a) is { } kind ? kind != band.Kind && Prey(kind).Count > 0 && !Beasts.LifeOf(kind).Shy : true) && Distance(a, shy) < near && Knows(shy, a)).OrderBy(a => Distance(a, shy)).FirstOrDefault();
    private void Hungry(Band band, List<Actor> grown)
    {
        var now = Now; if (band.Stance != "calm") Calm(band);
        var hunger = grown.Average(a => a.Hunger); if (hunger < HuntAt || now < band.Until) return;
        if (MadeToHunger(band.Kind) && now >= band.NextRaid && StockFor(band, hunger) is { } wanted) { band.NextRaid = now + 20; Set(band, wanted, "raid"); return; }
        if (PreyFor(band, 45) is { } prey) { Set(band, prey, "hunt"); return; }
        if (now >= band.NextRaid && StockFor(band, hunger) is { } stock) { band.NextRaid = now + 20; Set(band, stock, "raid"); return; }
        if (hunger >= RaidAt && now >= band.NextRaid && grown.Average(a => a.Hp / a.MaxHp) > .5) { band.NextRaid = now + 20; if (Chance(Tick, StableHash(band.Key), 45) < 45) Raid(band, grown, hunger); }
    }
    /// <summary>Their mood towards strangers, percent.</summary>
    private double Anger(Band band, List<Actor> grown)
    {
        var temper = grown.Average(a => (double)Beasts.AggressionOf(characters[a.CharacterId])); var hunger = grown.Average(a => a.Hunger);
        if (hunger >= HuntAt) temper += 10 + (hunger - HuntAt) * .8;
        if (band.Members.Count > grown.Count) temper += 30;
        if (temper > 0 && Night) temper += 8;
        return Math.Max(0, temper - (band.Members.Count == 1 ? 25 : 0));
    }
    /// <summary>One the author has made attack on sight (its aggro radius) sees this enemy.</summary>
    private bool OnSight(Band band, Actor person) => band.Members.Any(a => characters[a.CharacterId].AggroRadius is > 0 and var sight && Distance(a, person) <= sight * (a.Mood == Sleeps ? AsleepSight : 1) && Knows(a, person));
    /// <summary>An enemy of people is no prey of the pack; a guard after the hero is a man like any other to it.</summary>
    private bool Outlaw(Actor person) => person.Team == "hostile" && !IsGuard(person);
    /// <summary>Somebody with a weapon, other than the one the pack is after, who stands this near to a beast; whom it holds already it leaves less gladly, and they do not all fall on one.</summary>
    private Actor? Standing(Band band, Actor beast, Actor? except, double near)
    {
        Actor? best = null; var least = double.MaxValue;
        foreach (var one in actors)
        {
            if (one == except || !one.Alive || one.ArenaRunId is not null || IsBeast(one) || Outlaw(one) || one.Id != PlayerId && !IsGuard(one) && characters[one.CharacterId].WeaponItemId is null) continue;
            var far = Distance(beast, one); if (far > near || InSafeZone(one) || !MayBeHarmed(one)) continue;
            far = Weight(band, beast, one, far); if (far < least) (best, least) = (one, far);
        }
        return best;
    }
    private static double Weight(Band band, Actor beast, Actor one, double far) => far - (beast.Quarry == one.Id ? 2 : 0) + 1.5 * band.Members.Count(m => m != beast && m.Alive && m.Quarry == one.Id);
    /// <summary>Whom this one of the pack goes for: the one the pack is after, or an armed one who stands nearer to its teeth.</summary>
    private Actor Victim(Band band, Actor beast, Actor target)
    {
        if (band.ArenaRunId is not null || band.Stance is not ("attack" or "raid") || IsBeast(target) || Standing(band, beast, target, 7) is not { } other) return target;
        return Weight(band, beast, other, Distance(beast, other)) < Weight(band, beast, target, Distance(beast, target)) ? other : target;
    }
    private bool MayBeHarmed(Actor person) => person.Id == PlayerId || !IsCharacterProtected(person.CharacterId, out _);
    private void Forgive(Band band, Actor who) => band.Known[who.Id] = new() { Seen = Now, Since = Now, Probe = Now + 12 };
    private void Calm(Band band)
    {
        if (band.Stance != "calm") { band.Stance = "calm"; band.TargetId = null; }
        band.Broken = false;
        foreach (var one in band.Members) { one.Feast = null; one.Quarry = null; one.Engaged = false; one.LastAttackerId = null; }
    }
    private void Set(Band band, Actor target, string stance, Actor? struck = null)
    {
        var fresh = !band.Fights; band.Stance = stance; band.TargetId = target.Id; band.Since = band.Touch = Now; if (stance == "raid") band.RaidedAt = Now;
        var grown = band.Members.Where(Grown).ToList(); band.Strength = Math.Max(grown.Count, struck is { Alive: false } ? grown.Count + 1 : 0);
        if (!fresh || stance == "hunt") return;
        if (stance == "raid" && Waiting && Distance(band.Leader ?? grown[0], Player) < WakesAt) WakeUp(IsBeast(target) ? "Вас разбудил волчий вой: стая идёт за скотиной!" : "Вас разбудил волчий вой: стая вышла на охоту!");
        // The first word is the leader's; when somebody is struck the nearest to him calls.
        var caller = grown.Count + (struck is { Alive: false } ? 1 : 0) < 2 ? null : struck is null ? band.Leader ?? grown[0] : grown.Where(a => a != struck).OrderBy(a => Distance(a, struck)).FirstOrDefault();
        foreach (var one in grown) { one.Patience = 0; one.Mood = one == caller ? Howls : Snarls; one.MoodFor = one == struck ? 0 : one == caller ? HowlSeconds : SnarlSeconds; }
        if (caller is not null && Distance(caller, Player) < 40) Event("info", stance == "raid" ? "Голодная стая вышла на охоту." : Beasts.LifeOf(band.Kind).Pack ? $"{Name(caller)} воет: стая рядом!" : $"{Name(caller)} зовёт своих!", caller.X, caller.Z);
    }
    /// <summary>One is struck: all of its band rise, even if that blow has killed it. Timid ones run.</summary>
    private void Struck(Actor beast, Actor attacker)
    {
        if (KindOf(beast) is not { } kind || attacker == beast) return;
        // The whole herd takes fright with it.
        if (Beasts.LifeOf(kind).Timid) { Scare(beast, attacker, 5); if (kind == "deer") foreach (var other in beast.Band?.Members ?? []) if (Distance(other, beast) < 14) Scare(other, attacker, 4); return; }
        if (beast.Band is not { } band) return;
        if (Beasts.LifeOf(kind).Shy && band.ArenaRunId is null) { Calm(band); band.Stance = "flee"; band.TargetId = attacker.Id; band.Until = Now + FleeSeconds; return; }
        band.Struck = Now; beast.MoodFor = 0;
        if (band.Stance == "flee" && (band.Broken || band.TargetId == attacker.Id)) return;
        if (band.Stance == "raid" && Find(band.TargetId ?? "") is { } prize && IsBeast(prize) && Beasts.LifeOf(KindOf(prize)!).Tame && !IsBeast(attacker))
        {
            // In the yard the struck one turns on whoever struck it; the others are too hungry to let go.
            if (beast.Alive) { beast.Feast = null; beast.Quarry = beast.LastTargetId = attacker.Id; } return;
        }
        if (!band.Fights || band.TargetId != attacker.Id && (band.Stance == "hunt" || Find(band.TargetId ?? "") is not { Alive: true } now || Distance(beast, now) > 4)) Set(band, attacker, "attack", beast);
    }
    private void Raid(Band band, List<Actor> grown, double hunger)
    {
        var rival = bands.Values.Where(b => b != band && b.ArenaRunId is null && b.Members.Count > 0 && b.Kind == band.Kind && Distance(b.X, b.Z, band.X, band.Z) <= RaidReach + 30).OrderBy(b => Distance(b.X, b.Z, band.X, band.Z)).FirstOrDefault();
        var person = Night || hunger >= 95 ? actors.Where(a => a.Alive && !Outlaw(a) && a.ArenaRunId is null && !IsBeast(a) && !InSafeZone(a) && MayBeHarmed(a) && RoomAt(a.X, a.Z) is null && Distance(a.X, a.Z, band.X, band.Z) <= RaidReach && Distance(a, Player) <= WildAwake).OrderBy(a => Distance(a, grown[0])).FirstOrDefault() : null;
        if (rival is not null && (person is null || Chance(Tick, StableHash(band.Key), 47) < 50)) Set(band, rival.Members.OrderBy(a => Distance(a, grown[0])).First(), "raid");
        else if (person is not null) Set(band, person, "raid");
    }
    /// <summary>Killed by teeth: whoever killed it feeds on it, and leaves nothing of a small one to take.</summary>
    private bool Fallen(Actor body)
    {
        if (body.LastAttackerId is not { } by || Find(by) is not { Alive: true, Band: { } band } || Prey(band.Kind).Count == 0 || body.Id == PlayerId || band.ArenaRunId is not null || band.Members.Average(a => a.Hunger) < 20) return false;
        if (band.Stance == "raid" && KindOf(body) is { } stock && Beasts.LifeOf(stock).Tame)
        {
            // In the yard each eats what it has torn; the others do not wait for it.
            var eater = Find(by)!; eater.Feast = body.Id; eater.FeastFor = FeastSeconds; eater.Quarry = null; band.Since = Now; return true;
        }
        band.Stance = "eat"; band.TargetId = body.Id; band.Until = Now + EatSeconds; foreach (var one in band.Members) { one.Quarry = null; one.Engaged = false; one.LastAttackerId = null; }
        return KindOf(body) is { } kind && Meals(band.Kind).Contains(kind);
    }
    private void Eaten(Band band, Actor? body)
    {
        if (body is null || body.Alive) return;
        var there = band.Members.Where(a => Distance(a, body) <= 8).ToList(); if (there.Count == 0) return;
        if (KindOf(body) is { } eaten) Sated(band.Kind, eaten);
        Feed(there, KindOf(body) is { } kind ? Beasts.LifeOf(kind).Food : 160); band.Until = Now + 30;
        if (KindOf(body) is { } prey && Meals(band.Kind).Contains(prey)) body.Decay = Math.Max(body.Decay, Bones);
    }

    // ---------- One animal ----------
    private void BeastBrain(Actor beast, double dt)
    {
        if (beast.Band is not { } band) { GatherBands(); if (beast.Band is not { } found) return; band = found; if (!Beasts.LifeOf(band.Kind).Timid) Think(band); }
        if (Beasts.LifeOf(band.Kind).Timid) { Timid(beast, dt); return; }
        var target = band.TargetId is { } id ? Find(id) : null;
        if (band.Stance == "raid" && (target is null || IsBeast(target) && Beasts.LifeOf(KindOf(target)!).Tame)) { RaidBrain(beast, band, target, dt); return; }
        if (target is null || band.Stance == "calm" || band.Fights && !target.Alive) { AtPeace(beast); Rest(beast, band, dt); return; }
        switch (band.Stance)
        {
            case "eat":
                AtPeace(beast); if (beast.Action != "idle") return;
                if (Distance(beast, target) > 12) { Rest(beast, band, dt); return; }
                var (ex, ez) = Beside(beast, target, .75); if (Distance(beast.X, beast.Z, ex, ez) > .3 && Distance(beast, target) > .6 && GoTo(beast, ex, ez, dt * .6)) { beast.Mood = null; return; }
                Face(beast, target.X, target.Z); beast.Mood = Eats; return;
            case "flee" when band.ArenaRunId is null && (!OnLand(band, beast.X, beast.Z) || band.Broken && Distance(beast.X, beast.Z, beast.HomeX, beast.HomeZ) > RoamRadius):
                // Home, by whatever way there is: running blindly from the enemy it would end in a corner of a fence.
                AtPeace(beast); if (beast.Action != "idle") return; beast.Mood = null; if (!GoTo(beast, beast.HomeX, beast.HomeZ, dt * 1.15)) Away(beast, target.X, target.Z, dt); return;
            case "flee" when Distance(beast, target) > 25: AtPeace(beast); Rest(beast, band, dt); return;
            case "flee": AtPeace(beast); Away(beast, target.X, target.Z, dt); return;
            case "warn":
                AtPeace(beast); if (beast.Action != "idle") return;
                if (Distance(beast, target) > SeesAt) { Rest(beast, band, dt); return; }
                beast.Mood = Snarls; if (Distance(beast, target) < (band.Members.Count == 1 || !Grown(beast) ? 6 : 2.2)) Away(beast, target.X, target.Z, dt * .5);
                Face(beast, target.X, target.Z); return;
        }
        // The young keep behind the others.
        if (!Grown(beast)) { AtPeace(beast); if (beast.Action == "idle" && Distance(beast, target) < 9) Away(beast, target.X, target.Z, dt); else { Face(beast, target.X, target.Z); beast.Mood = null; } return; }
        if (band.Stance == "hunt" && band.Members.Count(a => Grown(a) && a != beast && Distance(a, target) < Distance(beast, target)) >= 3) { AtPeace(beast); Rest(beast, band, dt); return; }
        target = Victim(band, beast, target); beast.Quarry = target.Id; beast.LastTargetId = target.Id;
        if (band.Stance == "hunt" || band.Stance == "raid" && IsBeast(target) && KindOf(target) != band.Kind) Chase(beast, target, dt); else Hound(beast, band, target, dt);
    }
    private static void AtPeace(Actor beast) { beast.Quarry = null; beast.LastTargetId = null; beast.Engaged = false; beast.BackOff = beast.Wait = beast.Feint = beast.Dodge = beast.MoodFor = 0; }
    private static (double X, double Z) Beside(Actor beast, Actor body, double far) { var at = (uint)StableHash(beast.Id) % 628 / 100.0; return (body.X + Math.Cos(at) * far, body.Z + Math.Sin(at) * far * .6); }

    /// <summary>No enemy: sleeping, standing, feeding or strolling, a while of each. The same in every replay.</summary>
    private void Rest(Actor beast, Band band, double dt)
    {
        if (beast.Action != "idle") { beast.Mood = null; return; }
        if (Distance(beast, Player) > WildAwake) return;
        if (Wonders(beast, dt, goes: false)) { beast.Mood = Alert; return; }
        Roam(band);
        if (Distance(beast.X, beast.Z, beast.HomeX, beast.HomeZ) > RoamRadius + 1) { beast.Mood = null; GoTo(beast, beast.HomeX, beast.HomeZ, dt * (Distance(beast.X, beast.Z, beast.HomeX, beast.HomeZ) > RoamRadius + 12 ? .75 : Strolling)); return; }
        var who = StableHash(beast.Id); var at = Tick * TickSeconds + (uint)who % 1000 * .001 * RestSeconds; var turn = (long)(at / RestSeconds);
        uint Dice(int salt) => Chance(turn, who, salt);
        var night = Night; var roll = Dice(21); var life = Beasts.LifeOf(band.Kind); var grazes = life.Grazes;
        if (roll < (grazes ? night ? 40 : 12 : beast.Hunger >= HuntAt ? 0 : night ? 15 : 35)) { beast.Mood = Sleeps; return; }
        beast.Mood = null;
        if (roll < (night ? 75 : 80))
        {
            var (sin, cos) = Math.SinCos(Dice(22) * Math.Tau / 100); var far = RoamRadius * (.3 + Dice(23) * .007);
            var (x, z) = KeepIn(beast.HomeX, beast.HomeZ, beast.HomeX + cos * far, beast.HomeZ + sin * far);
            if (life.Hay && roll < 62 && HayNear(beast) is { } hay) { var side = (uint)who % 2 == 0 ? 1 : -1; (x, z) = (hay.X + side * HayReach, hay.Z + (Dice(24) - 50) * .008); if (Distance(beast.X, beast.Z, x, z) <= .5) { Face(beast, hay.X, beast.Z); beast.Mood = Eats; return; } }
            if (Distance(beast.X, beast.Z, x, z) > .3 && GoTo(beast, x, z, dt * Strolling)) return;
            if (grazes) beast.Mood = Eats;
        }
        else if (grazes) beast.Mood = roll >= 92 && life.Timid ? Alert : Eats;
        else if (night && life.Pack && roll >= 90 && Grown(beast) && at % RestSeconds < HowlSeconds) beast.Mood = Howls;
    }
    /// <summary>What horses are fed with, and how far from the middle of the stack they stand, metres.</summary>
    public const string HayPicture = "field_v1_straw"; private const double HayReach = 1.75;
    private List<(double X, double Z)>? hayStacks;
    private (double X, double Z)? HayNear(Actor beast)
    {
        hayStacks ??= [.. project.Placements.Where(p => p.PrefabId?.EndsWith(HayPicture, StringComparison.Ordinal) == true).Select(p => (p.X, p.Z + p.Height / 2))];
        (double X, double Z)? best = null; var least = RoamRadius + 3;
        foreach (var hay in hayStacks) if (Distance(beast.HomeX, beast.HomeZ, hay.X, hay.Z) is var far && far < least) (best, least) = (hay, far);
        return best;
    }
    /// <summary>On painted land they do not keep to one place: the band wanders through it and comes back to its den, where it stays while there are pups.</summary>
    private void Roam(Band band)
    {
        if (Tick < band.NextRoam || band.HabitatId is not { } id || !lands.TryGetValue(id, out var land) || band.Stance != "calm") return;
        var first = band.NextRoam == 0; var seed = StableHash(band.Key); band.NextRoam = Tick + 1800 + Chance(Tick, seed, 31) * 18; if (first) return;
        var timid = Beasts.LifeOf(band.Kind).Timid; var home = !timid && (Chance(Tick, seed, 32) < 35 || band.Members.Any(a => !Grown(a)));
        double cx = band.Members.Average(a => a.HomeX), cz = band.Members.Average(a => a.HomeZ);
        foreach (var one in timid ? band.Members : [band.Members[0]])
            for (var attempt = 0; attempt < 8; attempt++)
            {
                var (sin, cos) = Math.SinCos(Chance(Tick, StableHash(one.Id) + attempt, 33) * Math.Tau / 100); var far = (timid ? 4 : 10) + Chance(Tick, StableHash(one.Id) + attempt, 34) * (timid ? .1 : .25);
                var (bx, bz) = timid ? (one.HomeX, one.HomeZ) : home ? (band.X, band.Z) : (cx, cz); if (home) far = attempt; var (x, z) = (bx + cos * far, bz + sin * far);
                if (!home && !land.Range.Contains(x, z) || !CanStand(one, x, z)) continue;
                if (timid) { (one.HomeX, one.HomeZ) = (x, z); break; }
                foreach (var each in band.Members)
                {
                    var (s, c) = Math.SinCos(Chance(Tick, StableHash(each.Id), 35) * Math.Tau / 100); var by = each == one ? 0 : 1.5 + Chance(Tick, StableHash(each.Id), 36) * .03; var (hx, hz) = (x + c * by, z + s * by);
                    (each.HomeX, each.HomeZ) = CanStand(each, hx, hz) ? (hx, hz) : (x, z);
                }
                break;
            }
    }

    // ---------- Running away ----------
    private bool Away(Actor actor, double fromX, double fromZ, double dt, double swerve = 0)
    {
        if (actor.Action != "idle") return false; actor.Mood = null;
        var (dx, dz) = Direction(fromX, fromZ, actor.X, actor.Z); (dx, dz) = Turned(dx, dz, swerve);
        // Its own land pulls it back.
        if (actor.Band is { HabitatId: not null } band && !OnLand(band, actor.X, actor.Z)) { var (hx, hz) = Direction(actor.X, actor.Z, actor.HomeX, actor.HomeZ); if (hx * dx + hz * dz > -.6) (dx, dz) = Direction(0, 0, dx + hx * .9, dz + hz * .9); }
        foreach (var turn in (ReadOnlySpan<double>)[0, .6, -.6, 1.2, -1.2, 1.9, -1.9])
        {
            var (x, z) = Turned(dx, dz, turn); if (!CanStand(actor, actor.X + x * 1.2, actor.Z + z * 1.2)) continue;
            if (MoveToward(actor, actor.X + x * 3, actor.Z + z * 3, dt)) return true;
        }
        return false;
    }
    private static (double X, double Z) Turned(double x, double z, double angle) { var (s, c) = Math.SinCos(angle); return (x * c - z * s, x * s + z * c); }
    private static void Scare(Actor beast, Actor by, double seconds) { beast.Fright = Math.Max(beast.Fright, seconds); beast.FrightX = by.X; beast.FrightZ = by.Z; beast.LastTargetId = by.Id; }
    /// <summary>How near a hare lets the hero or a hunter come, and from where it pricks up its ears. Metres.</summary>
    public const double HareFlees = 6, HareHears = 10;
    private const double HareBreath = 5;
    private void Timid(Actor beast, double dt)
    {
        var life = Beasts.LifeOf(KindOf(beast)!);
        if (Distance(beast, Player) > WildAwake && beast.Fright <= 0) return;
        beast.Quarry = null;
        // Caught up with, a stag turns and meets them with its horns.
        if (Beasts.Horned(Beasts.BeastOf(characters[beast.CharacterId].MotionSet)) && Grown(beast) && beast.LastAttackerId is { } by && Find(by) is { Alive: true } foe)
        {
            if (Distance(beast, foe) <= 2.6)
            {
                beast.Quarry = foe.Id; beast.Mood = Snarls; if (beast.Action != "idle") return;
                Face(beast, foe.X, foe.Z); if (InReach(beast, foe)) StartAttack(beast, foe); else GoTo(beast, foe.X, foe.Z, dt); return;
            }
            beast.LastAttackerId = null;
        }
        // Those of a farm are used to people: they run only from one who has struck them.
        var nearest = Player.Alive && beast.Aware && !life.Tame ? Distance(beast, Player) : double.MaxValue; var threat = Player;
        foreach (var band in bands.Values) if (Meals(band.Kind).Contains(KindOf(beast)!) && (!life.Tame || band.Stance == "raid")) foreach (var hunter in band.Members) if (Distance(beast, hunter) is var d && d < nearest && (hunter.Quarry is not null || d < 3)) (nearest, threat) = (d, hunter);
        if (nearest < life.FleesAt)
        {
            // One that starts running takes the rest of its herd with it, those too that have seen nothing.
            if (beast.Fright <= 0 && KindOf(beast) == "deer") foreach (var other in beast.Band?.Members ?? []) if (other != beast && other.Fright <= 0 && Distance(other, beast) < 14) Scare(other, threat, 1.6);
            Scare(beast, threat, 1.6);
        }
        if (beast.Fright > 0)
        {
            beast.Fright -= dt; var spent = beast.Breath >= HareBreath; beast.Breath = Math.Min(HareBreath + 2.5, beast.Breath + dt);
            Away(beast, beast.FrightX, beast.FrightZ, dt * (spent ? .35 : 1), Math.Sin(Tick * .16 + StableHash(beast.Id) % 7) * .7); return;
        }
        beast.Breath = Math.Max(0, beast.Breath - dt * .4);
        if (nearest < life.FleesAt + HareHears - HareFlees) { beast.Mood = beast.Action == "idle" ? Alert : null; Face(beast, threat.X, threat.Z); return; }
        if (Wonders(beast, dt, goes: false)) { beast.Mood = Alert; return; }
        Rest(beast, beast.Band!, dt);
    }

    // ---------- People against beasts ----------
    /// <summary>A peaceful person whom beasts hunt, or near whom they do it: with a weapon goes for them, without one runs. True when it has something to do.</summary>
    private Actor? Defends(Actor person, double dt)
    {
        person.Scared = false; person.Quarry = null;
        if (raiders.Count == 0 && strays.Count == 0 || person.ArenaRunId is not null) return null;
        var armed = characters[person.CharacterId].WeaponItemId is not null; Actor? foe = null; var far = armed ? 14.0 : 11.0;
        foreach (var beast in raiders)
        {
            if (!beast.Alive || beast.Quarry is not { } id || Find(id) is not { } victim || IsBeast(victim) && !(Beasts.LifeOf(KindOf(victim)!).Tame && (IsGuard(person) || !armed)) || !armed && victim != person && Distance(beast, person) > 6) continue;
            var d = Distance(beast, person); if (d < far) (foe, far) = (beast, d);
        }
        if (foe is null && armed && IsGuard(person))
        {
            var nearest = GuardSpies;
            foreach (var beast in strays) if (beast.Alive && Distance(beast, person) is var d && d < nearest && Distance(beast.X, beast.Z, person.HomeX, person.HomeZ) <= GuardGoes) (foe, nearest) = (beast, d);
        }
        if (foe is null) return null;
        if (armed) { person.Quarry = foe.Id; return foe; }
        person.Scared = true;
        // Behind the back of somebody with a weapon when there is one near, else simply away.
        if (person.Action != "idle") return null;
        var guard = actors.Where(a => a.Alive && a != person && !IsBeast(a) && !Outlaw(a) && (a.Id == PlayerId || characters[a.CharacterId].WeaponItemId is not null) && Distance(a, person) < 25).OrderBy(a => Distance(a, person)).FirstOrDefault();
        if (guard is not null && Direction(person.X, person.Z, guard.X, guard.Z) is var (gx, gz) && Direction(person.X, person.Z, foe.X, foe.Z) is var (fx, fz) && (gx * fx + gz * fz < .5 || Distance(guard, person) < 4) && Direction(foe.X, foe.Z, guard.X, guard.Z) is var (bx, bz)) GoTo(person, guard.X + bx * 2, guard.Z + bz * 2, dt * 1.3);
        else Away(person, foe.X, foe.Z, dt * 1.3);
        return null;
    }
}
