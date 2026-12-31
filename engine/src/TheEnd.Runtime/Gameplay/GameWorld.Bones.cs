using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// Bones that somebody's magic holds together. Beaten down they fall apart and gather again: the first time one hand stays in the air and strikes by
/// itself, the second time both do, and what is left of the body runs from the hero. The last time nothing rises: the skeleton crawls to the one it
/// belongs to and lies down beside them. A blow of a flying hand is seen coming; a guard throws it down, and so does a blade.
/// </summary>
public sealed partial class GameWorld
{
    /// <summary>How long the bones lie before they gather, seconds, when the author has not said.</summary>
    public const double RiseSeconds = 2.6;
    /// <summary>How much of its health it has after the first fall and after the second.</summary>
    private static readonly double[] RisesWith = [1, .85, .6];
    /// <summary>A flying hand: how long it leaves the body, hangs, takes aim and comes back, seconds; how fast and far it strikes and how near it must pass.</summary>
    public const double HandLeaves = .7, HandHovers = 1.15, HandAims = .6, HandReturns = .9, HandSpeed = 10, HandReach = 4.6, HandTouches = .3;
    /// <summary>How long a hand lies on the ground: thrown down by a guard, and by a weapon.</summary>
    public const double HandBlocked = 2, HandStruck = 4;
    /// <summary>The pose of one sitting over a body.</summary>
    public const string Mourns = "mourns";
    private const double HandHigh = 1.15, HandCircle = 2.3, CrawlSpeed = .85, CrawlFor = 40, CowersAt = 1.1;
    /// <summary>How often it leaps back from a blow it sees coming, percent; from how far it runs to the hero and how much faster than it walks; how long it rests between the kicks it gives while it flees.</summary>
    private const int BoneLeapPercent = 32, BoneBackPercent = 45; private const double BoneRunsFrom = 3.5, BoneRuns = 1.6, KickRest = 1.9, FleesFor = 2.6, WindedFor = 1.6;
    /// <summary>It is quicker with every fall, and more of its blows follow one another without a pause, percent.</summary>
    private static readonly double[] BonePace = [1.05, 1.22, 1.15]; private static readonly int[] BoneFollows = [28, 50, 0];
    /// <summary>How long a hand hangs before it takes aim, seconds: one alone is quicker than each of two.</summary>
    private double HoversFor(string ownerId) => boneHands.Count(h => h.OwnerId == ownerId) > 1 ? HandHovers * .75 : HandHovers * .65;
    private readonly List<FlyingHand> boneHands = [];
    public IReadOnlyList<FlyingHand> FlyingHands => boneHands;

    private RisingBones? Bony(Actor actor) => characters.TryGetValue(actor.CharacterId, out var who) ? who.Rises : null;
    /// <summary>Nothing can harm what lies in pieces or has nothing left to fight with.</summary>
    private static bool PastHarm(Actor actor) => actor.Scatter > 0 || actor.Crawls;
    /// <summary>All the health one has to be beaten out of it, in shares of the first: the experience is spread over the whole fight.</summary>
    private double LivesOf(Actor actor) => Bony(actor) is { } bones ? RisesWith.Take((int)bones.Times + 1).Sum() : 1;

    /// <summary>The blow that would have killed. True when it only took the bones apart.</summary>
    private bool FallsApart(Actor actor)
    {
        if (Bony(actor) is not { } bones || actor.Crawls) return false;
        actor.Hp = 1; actor.Order = "none"; actor.Attack = null; actor.CastSkillId = null; actor.Held = actor.Heavy = actor.HasBlade = false; actor.PushX = actor.PushZ = 0; actor.Thrown = false; actor.Way = null; actor.Cowers = false; Staunch(actor); actor.Falls++;
        if (actor.Falls > bones.Times)
        {
            actor.Action = "idle"; actor.ActionTime = 0; actor.Crawls = true; actor.CrawlTime = 0; Hands(actor, h => h with { Stage = "lies", Time = 0, Up = 0 });
            Event("info", $"{Name(actor)}: сил больше нет.", actor.X, actor.Z); return true;
        }
        actor.Scatter = bones.RiseSeconds ?? RiseSeconds; actor.Action = "stagger"; actor.ActionTime = 0; actor.StunFor = actor.Scatter; actor.Down = true;
        Event("info", $"{Name(actor)}: кости рассыпались.", actor.X, actor.Z); return true;
    }
    private AttackDefinition ChooseBoneBlow(Actor actor)
    {
        var roll = (int)Roll(serial, actor, 8); var of = BoneBlows.With(actor.Falls); var id = of[^1].Id; foreach (var (one, share) in of) if ((roll -= share) < 0) { id = one; break; }
        return AttacksOf(actor).First(a => a.Id == id);
    }
    private void Hands(Actor owner, Func<FlyingHand, FlyingHand> change) { for (var i = 0; i < boneHands.Count; i++) if (boneHands[i].OwnerId == owner.Id) boneHands[i] = change(boneHands[i]); }

    /// <summary>What a skeleton does that no living fighter does. True when that is all for now.</summary>
    private bool BonesBrain(Actor actor, double dt)
    {
        if (Bony(actor) is not { } bones) return false;
        if (actor.Scatter > 0)
        {
            if ((actor.Scatter -= dt) > 0) { actor.Action = "stagger"; return true; }
            actor.Scatter = 0; actor.Action = "idle"; actor.ActionTime = 0; actor.Down = false; actor.Hp = Math.Max(1, actor.MaxHp * RisesWith[Math.Min(actor.Falls, RisesWith.Length - 1)]);
            // A hand more in the air than before.
            var side = actor.Falls - 1; if (side is 0 or 1 && !boneHands.Any(h => h.OwnerId == actor.Id && h.Side == side)) boneHands.Add(new() { OwnerId = actor.Id, Side = side, X = actor.X, Z = actor.Z, Up = .8, Stage = "leaves", Time = 0 });
            if (side == 1) actor.Cooldowns[BoneBlows.KickNoArms] = KickRest;
            Hands(actor, h => h.Side == side ? h : h with { Stage = "leaves", Time = 0 });
            Event("info", actor.Falls == 1 ? $"{Name(actor)} собирается снова, но рука живёт сама по себе!" : $"{Name(actor)} собирается, а обе руки уже в воздухе!", actor.X, actor.Z); return true;
        }
        if (actor.Crawls) { Crawl(actor, bones, dt); return true; }
        // Until it has seen anybody it sits over the one it guards.
        actor.Pose = actor.Falls == 0 && actor.LastTargetId is null && actor.Hp >= actor.MaxHp ? Mourns : null;
        if (actor.Falls == 0) return false;
        // The hero is dead or gone: it gathers itself and waits as it did before.
        if (!Player.Alive || !SamePlace(actor, Player)) { Gather(actor); return false; }
        if (actor.Falls < 2) return false;
        // Without hands it runs and kicks. In a corner it covers its skull.
        if (actor.Action != "idle") return true; actor.LastTargetId = Player.Id;
        // Whoever comes too near gets a kick.
        if (actor.Cooldowns.GetValueOrDefault(BoneBlows.KickNoArms) <= 0 && Distance(actor, Player) <= Reach(actor) * .9)
        { actor.Cowers = false; actor.Cooldowns[BoneBlows.KickNoArms] = KickRest; StartStrike(actor, ChooseBoneBlow(actor), Player.X - actor.X, Player.Z - actor.Z); return true; }
        // It runs only so long; then it stands and gets its strength back, and that is the time to strike.
        if (actor.Winded > 0) { actor.Winded -= dt; actor.Cowers = false; Face(actor, Player.X, Player.Z); return true; }
        var runs = Distance(actor, Player) < 7 && Flees(actor, dt); actor.Cowers = Distance(actor, Player) < 7 && !runs;
        if (runs && (actor.Fled += dt) >= FleesFor) { actor.Fled = 0; actor.Winded = WindedFor; } if (actor.Cowers || !actor.Moving) Face(actor, Player.X, Player.Z);
        return true;
    }
    /// <summary>Of all the ways to go, the one that leads farthest from the hero and is not a dead end.</summary>
    private bool Flees(Actor actor, double dt)
    {
        var hero = Player; (double X, double Z)? best = null; var most = -1e9; var now = Distance(actor, hero);
        for (var i = 0; i < 16; i++)
        {
            var (dz, dx) = Math.SinCos(i * Math.Tau / 16); var free = 0.0;
            while (free < 3 && CanStand(actor, actor.X + dx * (free + .5), actor.Z + dz * (free + .5))) free += .5;
            if (free < .5) continue; double x = actor.X + dx * free, z = actor.Z + dz * free;
            // Not past the hero's very sword, and rather on than back and forth.
            var passes = Enumerable.Range(1, 6).Min(k => Distance(actor.X + dx * free * k / 6, actor.Z + dz * free * k / 6, hero.X, hero.Z)); if (passes < Math.Min(now, CowersAt) - .05) continue;
            var worth = Distance(x, z, hero.X, hero.Z) + free * .5 + (dx * actor.FacingX + dz * actor.FacingZ) * .6; if (worth > most) (most, best) = (worth, (x, z));
        }
        return best is { } to && most > now - .4 && MoveToward(actor, to.X, to.Z, dt);
    }
    private void Crawl(Actor actor, RisingBones bones, double dt)
    {
        actor.CrawlTime += dt; actor.Action = "idle"; actor.Cowers = false;
        if (bones.DiesBesideId is { Length: > 0 } id && placements.TryGetValue(id, out var beloved) && actor.CrawlTime < CrawlFor)
        {
            double tx = beloved.Placement.X + (actor.X < beloved.Placement.X ? -.75 : .75), tz = beloved.Placement.Z + beloved.Placement.Height / 2 + .2, far = Distance(actor.X, actor.Z, tx, tz);
            if ((actor.X < 0) == (tx < 0) && far > .12)
            {
                // It has no strength to go round: over the rubbish and under the table, straight to them.
                var step = Math.Min(far, CrawlSpeed * dt); var (dx, dz) = Direction(actor.X, actor.Z, tx, tz); actor.X += dx * step; actor.Z += dz * step; actor.FacingX = dx; actor.FacingZ = dz; actor.Moving = true; return;
            }
            Face(actor, beloved.Placement.X, beloved.Placement.Z);
        }
        else if (actor.CrawlTime < 1.2) return;
        actor.Hp = 0; boneHands.RemoveAll(h => h.OwnerId == actor.Id); Die(actor);
    }
    /// <summary>Whole again, as if nothing had been.</summary>
    private void Gather(Actor actor)
    {
        if (actor.Falls == 0 && actor.Scatter <= 0 && !actor.Crawls) return;
        boneHands.RemoveAll(h => h.OwnerId == actor.Id); actor.Falls = 0; actor.Scatter = actor.CrawlTime = actor.Fled = actor.Winded = 0; actor.Crawls = actor.Cowers = actor.Down = false; if (!actor.Alive) return;
        actor.Hp = actor.MaxHp; actor.Action = "idle"; actor.ActionTime = 0; actor.HeroDamage = 0; actor.LastAttackerId = null;
    }

    // ---------- The hands ----------
    private void UpdateBones(double dt)
    {
        for (var i = boneHands.Count - 1; i >= 0; i--)
        {
            var hand = boneHands[i]; if (Find(hand.OwnerId) is not { Alive: true } owner) { boneHands.RemoveAt(i); continue; }
            var hero = Player; var time = hand.Time + dt; hand = hand with { Time = time };
            // While the bones lie apart the hands lie with them.
            if (owner.Scatter > 0) { boneHands[i] = hand with { Stage = "lies", Time = 0, Up = Math.Max(0, hand.Up - 4 * dt) }; continue; }
            if (owner.Crawls) { boneHands[i] = hand with { Stage = "lies", Up = Math.Max(0, hand.Up - 4 * dt) }; continue; }
            if (Swatted(hand, hero)) { boneHands[i] = hand with { Stage = "lies", Time = 0, RestFor = HandStruck, HitBy = hero.ActionId }; Event("info", "Рука отбита!", hand.X, hand.Z); continue; }
            var (cx, cz) = Circling(hand, hero);
            switch (hand.Stage)
            {
                case "lies": hand = time < (hand.RestFor ?? HandBlocked) ? hand with { Up = Math.Max(0, hand.Up - 4 * dt) } : hand with { Stage = "leaves", Time = 0, RestFor = null }; break;
                case "leaves": hand = Drift(hand, cx, cz, 4.5, dt); if (time >= HandLeaves) hand = hand with { Stage = "hovers", Time = 0 }; break;
                case "returns": hand = Drift(hand, cx, cz, 5, dt); if (time >= HandReturns) hand = hand with { Stage = "hovers", Time = 0 }; break;
                case "hovers":
                    hand = Drift(hand, cx, cz, 3.6, dt); var (hx, hz) = Direction(hand.X, hand.Z, hero.X, hero.Z); hand = hand with { DirX = hx, DirZ = hz };
                    // One takes aim at a time, so each blow can be answered; but while one flies the other already points.
                    if (time >= HoversFor(hand.OwnerId) && Distance(hand.X, hand.Z, hero.X, hero.Z) <= HandReach - 1 && !boneHands.Any(o => o.OwnerId == hand.OwnerId && o.Side != hand.Side && o.Stage == "aims")) hand = hand with { Stage = "aims", Time = 0 };
                    break;
                case "aims":
                    // It follows the hero until the last moment, then goes where it points: time to step aside.
                    if (time < HandAims * .7) { var (ax, az) = Direction(hand.X, hand.Z, hero.X, hero.Z); hand = hand with { DirX = ax, DirZ = az }; }
                    var back = dt * .9; hand = hand with { X = hand.X - (hand.DirX ?? 0) * back, Z = hand.Z - (hand.DirZ ?? 0) * back }; if (time >= HandAims) hand = hand with { Stage = "swoops", Time = 0 }; break;
                case "swoops": hand = Swoop(hand, owner, hero, dt); break;
            }
            var (kx, kz) = KeepIn(owner.X, owner.Z, hand.X, hand.Z); if (i < boneHands.Count && boneHands[i].OwnerId == hand.OwnerId) boneHands[i] = hand with { X = kx, Z = kz };
        }
    }
    /// <summary>Where a hand hangs: on a slow circle round the hero, the two across from each other.</summary>
    private (double X, double Z) Circling(FlyingHand hand, Actor hero)
    {
        var turn = Tick * TickSeconds * .55 + hand.Side * Math.PI; return KeepIn(hero.X, hero.Z, hero.X + Math.Cos(turn) * HandCircle, hero.Z + Math.Sin(turn) * HandCircle);
    }
    private static FlyingHand Drift(FlyingHand hand, double x, double z, double speed, double dt)
    {
        var far = Distance(hand.X, hand.Z, x, z); var up = hand.Up + Math.Clamp(HandHigh - hand.Up, -3 * dt, 3 * dt); if (far < 1e-6) return hand with { Up = up };
        var step = Math.Min(far, speed * dt * Math.Min(1, .25 + far)); return hand with { X = hand.X + (x - hand.X) / far * step, Z = hand.Z + (z - hand.Z) / far * step, Up = up };
    }
    /// <summary>The blade of the hero goes through it.</summary>
    private bool Swatted(FlyingHand hand, Actor hero)
    {
        if (hand.Stage is "lies" or "leaves" || !hero.Alive || hero.Action != "active" || hero.Attack is not { } blow || IsShot(blow) || hand.HitBy == hero.ActionId) return false;
        var far = Distance(hero.X, hero.Z, hand.X, hand.Z); if (far > Reach(hero) + .25) return false; if (far < .3) return true;
        return ((hand.X - hero.X) * hero.AttackFacingX + (hand.Z - hero.Z) * hero.AttackFacingZ) / far > .55;
    }
    private FlyingHand Swoop(FlyingHand hand, Actor owner, Actor hero, double dt)
    {
        double dx = hand.DirX ?? 1, dz = hand.DirZ ?? 0, way = HandSpeed * dt; var parts = Math.Max(1, (int)Math.Ceiling(way / .15)); hand = hand with { Up = Math.Max(.7, hand.Up - 3 * dt) };
        for (var i = 0; i < parts; i++)
        {
            hand = hand with { X = hand.X + dx * way / parts, Z = hand.Z + dz * way / parts };
            // A pillar or a wall between them: it hits that and drops.
            if (ObstaclesNear(hand.X, hand.Z, 0).Any(o => Inside(o, hand.X, hand.Z, 0) && Stops(o, hand.X, hand.Z, hand.Up)))
            {
                if (SamePlace(owner, hero)) Event("info", "Рука ударилась о преграду!", hand.X, hand.Z);
                return hand with { X = hand.X - dx * .3, Z = hand.Z - dz * .3, Stage = "lies", Time = 0, RestFor = HandStruck };
            }
            if (!hero.Alive || !SamePlace(owner, hero) || Distance(hand.X, hand.Z, hero.X, hero.Z) > ActorRadius + HandTouches) continue;
            if (GuardFrom(hero, -dx, -dz) is { } guard)
            {
                if (guard == "parry") hero.Parried = true;
                log.Add(new() { Tick = Tick, Kind = guard, Text = guard == "parry" ? "Вы отбиваете костяную руку." : "Костяная рука бьётся о вашу защиту.", X = hero.X, Z = hero.Z - hero.Up, ContactX = hand.X, ContactZ = hand.Z, SourceId = owner.Id, TargetId = hero.Id }); TrimLog();
                return hand with { Stage = "lies", Time = 0, RestFor = guard == "parry" ? HandStruck : HandBlocked };
            }
            Damage(owner, hero, Bony(owner)!.HandDamage ?? characters[owner.CharacterId].Attack.Damage, "Рука", hand.X, hand.Z, blunt: true); return hand with { Stage = "returns", Time = 0 };
        }
        return hand.Time * HandSpeed >= HandReach ? hand with { Stage = "returns", Time = 0 } : hand;
    }
    private void RestoreBones(GameWorldState state)
    {
        boneHands.Clear(); boneHands.AddRange(state.FlyingHands.Where(h => Find(h.OwnerId) is { Alive: true } owner && Bony(owner) is not null));
        foreach (var saved in state.Actors)
        {
            if (Find(saved.Id) is not { } actor || Bony(actor) is not { } bones) continue;
            actor.Falls = (int)(saved.Falls ?? 0); actor.Crawls = saved.Crawls == true; actor.Cowers = saved.Cowers == true; actor.Scatter = saved.Scattered is { } share ? Math.Max(PartSeconds, (1 - share) * (bones.RiseSeconds ?? RiseSeconds)) : 0;
        }
    }
    private double? ScatteredNow(Actor actor) => actor.Scatter > 0 && Bony(actor) is { } bones ? Math.Clamp(1 - actor.Scatter / (bones.RiseSeconds ?? RiseSeconds), 0, 1) : null;
}
