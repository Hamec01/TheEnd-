using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// How armed enemies fight. They come in, strike, step back and look for the next moment instead of standing toe to toe: whoever misses is
/// answered, whoever hides behind a guard is walked round or beaten through, and of several only some strike while the rest take the other
/// side. Everything they do is seen coming: a blow still has its windup. Bare hands simply go for their enemy; how a pack of wolves does it is in GameWorld.Pack.
/// </summary>
public sealed partial class GameWorld
{
    /// <summary>After its blow a fighter steps back this often, percent; otherwise it strikes on. How often it steps out of a blow it sees coming.</summary>
    public const int StepBackPercent = 85, StepOutPercent = 35;
    public const double StepBackSeconds = .45, StepOutSeconds = .35;
    /// <summary>The first moments of a step back are a spring, this many times quicker than a walk.</summary>
    public const double Spring = 2.3, AfterSpring = .17;
    /// <summary>How much longer an armed enemy raises its weapon than the hero does: it must be seen coming. How often a second blow follows the first at once, percent, and which share of the recovery it waits.</summary>
    public const double SlowRaise = 1.7, FollowAfter = .6; public const int FollowPercent = 45, OtherBlowPercent = 35;
    /// <summary>How far outside its own reach a waiting fighter keeps; from how much farther still it goes for one who is open. Metres.</summary>
    public const double WaitGap = 1, PunishGap = 1.8;
    /// <summary>A guard held this long is seen as such; how long a fighter tries to walk round it before it strikes at it; how often that blow is heavy, percent.</summary>
    public const double GuardSeen = .4, FlankSeconds = 1.6; public const int GuardBreakPercent = 60;
    private const double Sidling = .75, TurnGivenUp = 3;

    /// <summary>Whether this one fights with sense: it has a weapon, and one for close fighting. Wolves have their own way.</summary>
    private bool Fences(Actor actor) => Bony(actor) is not null || characters[actor.CharacterId].WeaponItemId is not null && !Shoots(actor);
    /// <summary>One who cannot answer now: thrown off balance, or done with a swing that met nobody.</summary>
    private static bool IsOpen(Actor target) => target.Action is "stagger" or "fumble" || target.Action == "recovery" && target.CastSkillId is null && target.HitIds.Count == 0;
    /// <summary>0..99 for a decision, the same in every replay. The bits are mixed through: blows have numbers in a row, their rolls must not.</summary>
    private static uint Roll(long seed, Actor actor, int salt) => Chance(seed, StableHash(actor.Id), salt);
    public static uint Chance(long seed, int who, int salt)
    {
        unchecked
        {
            var h = (uint)seed * 2654435761u ^ (uint)who ^ (uint)salt * 3266489917u;
            h ^= h >> 16; h *= 2246822507u; h ^= h >> 13; h *= 3266489909u; h ^= h >> 16;
            return h % 100;
        }
    }
    private bool GuardCovers(Actor target, Actor from)
    {
        var (dx, dz) = Direction(target.X, target.Z, from.X, from.Z); return GuardFrom(target, dx, dz) is not null;
    }
    /// <summary>How many may strike at one enemy at once: one of up to three, more of a crowd.</summary>
    public static int StrikersAllowed(int fighters) => fighters < 4 ? 1 : fighters < 8 ? 2 : 3;

    /// <summary>What an armed fighter that is free to act does instead of simply striking. True when it has done it for this step.</summary>
    private bool Fence(Actor actor, Actor target, double dt)
    {
        if (actor.Action != "idle") return false;
        var open = IsOpen(target); var distance = Distance(actor, target); var reach = Reach(actor);
        if (actor.DoneId != actor.ActionId)
        {
            // Something it did is over. After a blow it mostly steps back; after a guard it answers at once.
            actor.DoneId = actor.ActionId;
            if (!actor.WasGuarding && !open && Roll(actor.ActionId, actor, 1) < (Bony(actor) is null ? StepBackPercent : BoneBackPercent)) StepAway(actor, StepBackSeconds, .3 + Roll(actor.ActionId, actor, 2) * .008);
            actor.WasGuarding = false;
        }
        // A blow is coming: some step out of its way, and then find the striker open.
        if (actor.BackOff <= 0 && target.Action == "windup" && target.CastSkillId is null && target.Attack is { } blow && !IsShot(blow)
            && distance <= blow.Reach + ActorRadius + .3 && actor.SeenId != target.ActionId)
        {
            actor.SeenId = target.ActionId;
            if (Roll(target.ActionId, actor, 3) < (Bony(actor) is null ? StepOutPercent : BoneLeapPercent) + Over(actor, HeroRules.Dexterity) * .4) { if (StepsOut(actor, target)) return true; StepAway(actor, StepOutSeconds, .1); }
        }
        if (open && distance <= reach + PunishGap) actor.BackOff = actor.Wait = 0;
        if (actor.BackOff > 0)
        {
            actor.BackOff -= dt; var (ax, az) = Direction(target.X, target.Z, actor.X, actor.Z);
            var went = KeepIn(actor.X, actor.Z, actor.X + ax * 2, actor.Z + az * 2) is var (bx, bz) && MoveToward(actor, bx, bz, dt * (actor.BackOff > AfterSpring ? Spring : .8)); Face(actor, target.X, target.Z);
            if (went) return true;
            actor.BackOff = 0; // Its back is against something.
        }
        var (fighters, striking, companion) = Around(actor, target);
        if (actor.Engaged && (actor.EngagedFor += dt) > TurnGivenUp) { actor.Engaged = false; actor.Wait = .5; } // It cannot get there: let another try.
        actor.Wait -= dt;
        if (actor.Wait > 0 || !actor.Engaged && striking >= StrikersAllowed(fighters))
        {
            actor.Engaged = false; Circle(actor, target, reach + WaitGap, companion, dt); return true;
        }
        if (!actor.Engaged) { actor.Engaged = true; actor.EngagedFor = 0; }
        // Behind a guard: round it, and when that takes too long, through it.
        if (target.Action != "guard") actor.Flank = 0;
        else if (target.ActionTime > GuardSeen && distance <= reach + WaitGap && actor.Flank < FlankSeconds && GuardCovers(target, actor))
        {
            actor.Flank += dt; actor.EngagedFor = 0; Circle(actor, target, reach * .95, companion, dt); return true;
        }
        return false;
    }
    /// <summary>A blow of an armed enemy is raised slowly up to its ordinary windup; the gathering of a heavy one runs as the hero's does.</summary>
    private double Raising(Actor actor, AttackDefinition attack) => actor.Id != PlayerId && actor.Action == "windup" && actor.CastSkillId is null && actor.ActionTime < attack.WindupMs / 1000 && Bony(actor) is null && Fences(actor) ? 1 / SlowRaise : 1;
    /// <summary>Whether another blow follows this one without a step back.</summary>
    private bool StrikesOn(Actor actor) => actor.Id != PlayerId && actor.StoppedAt is null && Fences(actor) && Roll(actor.ActionId, actor, 7) < (Bony(actor) is null ? FollowPercent : BoneFollows[Math.Min(actor.Falls, 2)]);
    /// <summary>An armed enemy does not strike one way only: some of its blows are the weapon's other one.</summary>
    private AttackDefinition ChooseBlow(Actor actor, Actor target)
    {
        if (Bony(actor) is not null) return ChooseBoneBlow(actor);
        var attacks = AttacksOf(actor); if (actor.Id == PlayerId || attacks.Count < 2 || !Fences(actor) || Roll(serial, actor, 8) >= OtherBlowPercent) return attacks[0];
        return !IsShot(attacks[1]) && Distance(actor, target) <= attacks[1].Reach + ActorRadius * .5 ? attacks[1] : attacks[0];
    }
    /// <summary>It goes into its blow with a step, straight where the blow points: to stand still before it is to be hit, to step aside is not.</summary>
    private void StepIn(Actor actor, Actor target, double dt)
    {
        if (actor.Action is not ("windup" or "active") || actor.CastSkillId is not null || actor.Attack is not { } blow || Distance(actor, target) < blow.Reach * .85) return;
        double fx = actor.FacingX, fz = actor.FacingZ; MoveToward(actor, actor.X + actor.AttackFacingX, actor.Z + actor.AttackFacingZ, dt * .6, straight: true); (actor.FacingX, actor.FacingZ) = (fx, fz);
    }
    private static void StepAway(Actor actor, double seconds, double wait) { actor.BackOff = seconds; actor.Wait = wait; actor.Engaged = false; actor.Side = -actor.Side; }

    /// <summary>Those who fight the same enemy near it: how many, how many of the others have their turn now, and the nearest of them.</summary>
    private (int Fighters, int Striking, Actor? Nearest) Around(Actor actor, Actor target)
    {
        int fighters = 1, striking = 0; Actor? nearest = null; var far = double.MaxValue;
        ActorsNear(target.X, target.Z, 6, nearBuffer);
        foreach (var other in nearBuffer)
        {
            if (other == actor || !other.Alive || other.Team != actor.Team || other.LastTargetId != target.Id) continue;
            fighters++; if (other.Engaged) striking++;
            var d = Distance(actor, other); if (d < far) (nearest, far) = (other, d);
        }
        return (fighters, striking, nearest);
    }

    /// <summary>Walks round the enemy at a distance, its face to it: away from a companion on this side, so that two come from two sides.</summary>
    private void Circle(Actor actor, Actor target, double radius, Actor? companion, double dt)
    {
        var (ux, uz) = Distance(target, actor) > .01 ? Direction(target.X, target.Z, actor.X, actor.Z) : (1.0, 0.0);
        if (companion is not null && Distance(target, companion) > .01)
        {
            var (cx, cz) = Direction(target.X, target.Z, companion.X, companion.Z);
            if (ux * cx + uz * cz > -.3) actor.Side = ux * cz - uz * cx > 0 ? -1 : 1;
        }
        var (sin, cos) = Math.SinCos(.5 * actor.Side);
        var (tx, tz) = KeepIn(target.X, target.Z, target.X + (ux * cos - uz * sin) * radius, target.Z + (ux * sin + uz * cos) * radius);
        if (!(Distance(actor, target) > radius + 2 ? GoTo(actor, tx, tz, dt) : MoveToward(actor, tx, tz, dt * Sidling))) actor.Side = -actor.Side;
        Face(actor, target.X, target.Z);
    }

    /// <summary>An archer whose enemy hid behind something goes sideways to where it sees it again. False when there is no such place near.</summary>
    private bool FindShot(Actor archer, Actor target, double dt)
    {
        if (archer.Action != "idle" || Distance(archer, target) > Reach(archer) + ActorRadius * .5) return false;
        var (ux, uz) = Direction(target.X, target.Z, archer.X, archer.Z);
        foreach (var aside in (ReadOnlySpan<double>)[1, 2, 3.5, 5])
            foreach (var side in (ReadOnlySpan<int>)[archer.Side, -archer.Side])
            {
                double x = archer.X - uz * aside * side, z = archer.Z + ux * aside * side;
                if (!CanStand(archer, x, z) || !ClearLine(x, z, target.X, target.Z, archer.Up, target.Up)) continue;
                archer.Side = side; return MoveToward(archer, x, z, dt);
            }
        return false;
    }
}
