using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// How a pack fights. The leader stands before the enemy, the others spread round him, and mostly those behind his back bite. They step
/// aside from a raised weapon, not only back; they dash in, turn away and then bite in earnest, or another does while he looks at the first.
/// The badly hurt keep off. A lone one does the same with nobody at the enemy's back.
/// </summary>
public sealed partial class GameWorld
{
    /// <summary>How far a leap carries beyond the reach of the teeth, metres.</summary>
    public const double PounceDistance = 1.3;
    /// <summary>How often a beast steps aside from a blow it sees coming, how often its attack is only a pretence, how often it jumps back after a bite, percent.</summary>
    public const int SidestepPercent = 45, FeintPercent = 30, LeapBackPercent = 75;
    private const double RingGap = 1.5, SidestepSeconds = .32, FeintSeconds = .6, PackPatience = 1.1, HurtShare = .3;
    private const int PreyBite = 3;

    /// <summary>After small game: straight for it, one cutting off its way.</summary>
    private void Chase(Actor beast, Actor prey, double dt)
    {
        if (beast.Action == "windup" && prey.Moving) KeepUp(beast, prey, dt);
        if (beast.Action != "idle") return; beast.Mood = null; var far = Distance(beast, prey);
        if (far <= Reach(beast) + (prey.Moving ? .25 : 1)) { StartStrike(beast, AttacksOf(beast)[0], prey.X + (prey.Moving ? prey.FacingX * .5 : 0) - beast.X, prey.Z + (prey.Moving ? prey.FacingZ * .5 : 0) - beast.Z); return; }
        var ahead = beast.Leader || beast.Band!.Members.Count == 1 ? 0 : Math.Min(4, far * .5);
        if (!GoTo(beast, prey.X + prey.FacingX * ahead, prey.Z + prey.FacingZ * ahead, dt * 1.2)) GoTo(beast, prey.X, prey.Z, dt * 1.2);
    }

    private void Hound(Actor beast, Band band, Actor target, double dt)
    {
        var runs = RunsFrom(target, beast); if (runs && beast.Action == "windup") KeepUp(beast, target, dt);
        if (beast.Action != "idle") { beast.MoodFor = 0; beast.Mood = Snarls; return; }
        // First it howls for the others or shows its teeth; struck, it has no time for that.
        if (beast.MoodFor > 0 && beast.LastAttackerId is null) { beast.MoodFor -= dt; Face(beast, target.X, target.Z); return; }
        beast.MoodFor = 0; beast.Mood = Snarls;
        var reach = Reach(beast); var distance = Distance(beast, target); var charges = Beasts.LifeOf(band.Kind).Charges; var open = IsOpen(target) || runs || charges; var ring = reach + RingGap + Chance(1, StableHash(beast.Id), 5) * .006;
        if (beast.DoneId != beast.ActionId)
        {
            beast.DoneId = beast.ActionId;
            if (!open && Roll(beast.ActionId, beast, 1) < LeapBackPercent) StepAway(beast, StepBackSeconds, .25 + Roll(beast.ActionId, beast, 2) * .008);
        }
        // Out of the line of a blow that is being raised at it, to the side it is already nearer.
        if (!charges && beast.Dodge <= 0 && target.Action == "windup" && target.CastSkillId is null && target.Attack is { } blow && beast.SeenId != target.ActionId && distance <= (IsShot(blow) ? 12 : blow.Reach + ActorRadius + .8))
        {
            beast.SeenId = target.ActionId; var (tx, tz) = Direction(target.X, target.Z, beast.X, beast.Z);
            if (tx * target.AttackFacingX + tz * target.AttackFacingZ > .6 && Roll(target.ActionId, beast, 3) < SidestepPercent + Over(beast, HeroRules.Dexterity)) Sidestep(beast, target, target.AttackFacingX * tz - target.AttackFacingZ * tx >= 0 ? 1 : -1, .1);
        }
        if (beast.Dodge > 0)
        {
            beast.Dodge -= dt; if (MoveToward(beast, beast.X + beast.DodgeX * 2, beast.Z + beast.DodgeZ * 2, dt * 1.25)) { Face(beast, target.X, target.Z); return; }
            beast.Dodge = 0;
        }
        if (open && (runs || distance <= reach + PunishGap)) beast.BackOff = beast.Wait = 0;
        if (beast.BackOff > 0)
        {
            beast.BackOff -= dt; var (ax, az) = Direction(target.X, target.Z, beast.X, beast.Z); if (MoveToward(beast, beast.X + ax * 2, beast.Z + az * 2, dt)) { Face(beast, target.X, target.Z); return; }
            beast.BackOff = 0;
        }
        var (fighters, striking, _) = Around(beast, target); var alone = band.Members.Count == 1;
        if (!open && !alone && beast.Hp < beast.MaxHp * HurtShare && striking > 0) { beast.Engaged = false; Ring(beast, band, target, ring + 2.5, dt); return; }
        if (beast.Engaged && (beast.EngagedFor += dt) > TurnGivenUp) { beast.Engaged = false; beast.Wait = .5; }
        beast.Wait -= dt;
        // A pretended attack: right up to the enemy, then away to the side, and the next one is meant.
        if (beast.Feint > 0)
        {
            beast.Feint -= dt; if (distance > reach + .7 && beast.Feint > 0 && MoveToward(beast, target.X, target.Z, dt * 1.1)) return;
            beast.Feint = 0; beast.Pretended = true; beast.Engaged = false; Sidestep(beast, target, beast.Side, Roll(Tick, beast, 6) * .004); return;
        }
        if (!beast.Engaged)
        {
            var (hx, hz) = Direction(target.X, target.Z, beast.X, beast.Z); var behind = hx * target.FacingX + hz * target.FacingZ < .25;
            beast.Patience = distance < ring + 1.5 ? beast.Patience + dt : 0;
            if (beast.Wait > 0 || striking >= StrikersAllowed(fighters) || !open && !(alone || fighters == 1 ? beast.Patience > .25 : behind ? beast.Patience > .2 : beast.Patience > (beast.Leader ? .6 : PackPatience)))
            { Ring(beast, band, target, ring, dt); return; }
            beast.Engaged = true; beast.EngagedFor = beast.Patience = 0; beast.Flank = 0;
            if (!open && !beast.Pretended && Roll(Tick, beast, 7) < FeintPercent) { beast.Feint = FeintSeconds; return; }
            beast.Pretended = false;
        }
        if (target.Action == "guard" && target.ActionTime > GuardSeen && distance <= reach + WaitGap && beast.Flank < FlankSeconds && GuardCovers(target, beast)) { beast.Flank += dt; beast.EngagedFor = 0; Circle(beast, target, reach * .95, null, dt); return; }
        if (runs ? distance <= reach + .3 : InReach(beast, target) || CanPounce(beast, target)) StartAttack(beast, target); else GoTo(beast, target.X, target.Z, dt);
    }
    /// <summary>He has turned his back and runs: no more circling, after him.</summary>
    private static bool RunsFrom(Actor target, Actor beast) { var (dx, dz) = Direction(target.X, target.Z, beast.X, beast.Z); return target.Moving && target.Action == "idle" && dx * target.FacingX + dz * target.FacingZ < -.3; }
    /// <summary>It gathers for the leap without stopping.</summary>
    private void KeepUp(Actor beast, Actor target, double dt) { if (Distance(beast, target) > 1) MoveToward(beast, target.X, target.Z, dt); }
    private static void Sidestep(Actor beast, Actor target, int side, double wait)
    {
        var (dx, dz) = Direction(target.X, target.Z, beast.X, beast.Z); (beast.DodgeX, beast.DodgeZ) = Direction(0, 0, -dz * side + dx * .35, dx * side + dz * .35);
        beast.Dodge = SidestepSeconds; beast.Wait = wait; beast.Engaged = false; beast.Side = -beast.Side;
    }

    /// <summary>Its place round the enemy: the leader where he stands, the others evenly round from him.</summary>
    private void Ring(Actor beast, Band band, Actor target, double radius, double dt)
    {
        double At(Actor a) => Math.Atan2(a.Z - target.Z, a.X - target.X);
        var here = At(beast); double turn;
        var first = band.Leader is { } chief && chief.LastTargetId == target.Id ? chief : band.Members.FirstOrDefault(a => a.LastTargetId == target.Id) ?? beast;
        if (first == beast) turn = .35 * beast.Side; // The one in front only shifts from foot to foot.
        else
        {
            var front = At(first); static double Round(double a) => (a % Math.Tau + Math.Tau) % Math.Tau;
            var mine = Round(here - front); int before = 0, all = 1;
            foreach (var other in band.Members) if (other != beast && other != first && other.LastTargetId == target.Id && Grown(other)) { all++; var its = Round(At(other) - front); if (its < mine || its == mine && string.CompareOrdinal(other.Id, beast.Id) < 0) before++; }
            turn = Math.Clamp(Math.Tau * (before + 1) / (all + 1) - mine, -.55, .55); if (Math.Abs(turn) < .12) turn = .1 * beast.Side;
        }
        var (sin, cos) = Math.SinCos(here + turn); var (x, z) = KeepIn(target.X, target.Z, target.X + cos * radius, target.Z + sin * radius);
        if (!(Distance(beast, target) > radius + 2 ? GoTo(beast, x, z, dt) : MoveToward(beast, x, z, dt * Sidling))) beast.Side = -beast.Side;
        else if (first == beast && Chance(Tick / 30, StableHash(beast.Id), 9) < 3) beast.Side = -beast.Side;
        Face(beast, target.X, target.Z);
    }

    /// <summary>Near enough to leap at the enemy, with nothing between them.</summary>
    private bool CanPounce(Actor beast, Actor target) => Distance(beast, target) <= Reach(beast) + ActorRadius + PounceDistance * .85 && SameFloor(beast, target) && ClearLine(beast, target);

    /// <summary>In the air: carried where it leapt, until it meets a body or a wall. It does not turn after one who has stepped aside.</summary>
    private void Pounce(Actor beast, double activeSeconds, double dt)
    {
        var step = PounceDistance / Math.Max(.05, activeSeconds) * dt; double x = beast.X + beast.AttackFacingX * step, z = beast.Z + beast.AttackFacingZ * step;
        ActorsNear(x, z, ActorRadius * 2, nearBuffer);
        foreach (var other in nearBuffer) if (other != beast && other.Alive && Hostile(beast, other) && Distance(x, z, other.X, other.Z) < ActorRadius * 2) return;
        if (CanStand(beast, x, z)) { beast.X = x; beast.Z = z; }
    }
    /// <summary>The strength of an animal's bite, or of a person's blow, by its stats and growth.</summary>
    private double Might(Actor actor) => Math.Max(.2, 1 + Over(actor, HeroRules.Strength) * .02) * (IsBeast(actor) ? (.3 + .7 * actor.Growth) * (actor.Leader ? 1.15 : 1) * (actor.Band?.Stance == "hunt" ? PreyBite : 1) : 1);
}
