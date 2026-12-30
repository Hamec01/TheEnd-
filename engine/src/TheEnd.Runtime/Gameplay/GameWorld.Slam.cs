using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// The blow of the men of Artalon. A tall shield is raised over the head for as long as the button is held, then brought down with its lower
/// edge into the ground: everyone near is thrown off their feet. Four quick stabs with the spear follow, the lying first, and the wounds bleed.
/// </summary>
public sealed partial class GameWorld
{
    public const string Slam = "slam";
    /// <summary>The course of the blow, seconds: the edge of the shield meets the ground, the shield stands, each stab takes so long and lands in its middle.</summary>
    public const double SlamLands = .1, SlamSeconds = .3, StabSeconds = .2;
    public const int SlamStabs = 4;
    /// <summary>What it does when its skill does not say: how many times stronger a full blow of the shield is, how long to hold for it, ms, the share of the weapon's harm in a stab.</summary>
    public const double SlamHeldFactor = 1.6, SlamHeldMs = 900, StabFactor = .5;
    /// <summary>The shield comes down this far before the feet, metres.</summary>
    public const double SlamBefore = .8;
    private const double SlamRecoverySeconds = .25;

    private bool Slams(Actor actor) => actor.Action is "windup" or "active" or "recovery" && actor.CastSkillId is { } id && skills[id].Shape == Slam;
    /// <summary>When the shield is raised and its blow has gathered its full strength.</summary>
    public static double SlamFullSeconds(SkillDefinition skill) => (skill.WindupMs + (skill.HeldMs ?? SlamHeldMs)) / 1000;

    private void AdvanceSlam(Actor actor, SkillDefinition skill, double dt)
    {
        var before = actor.ActionTime; actor.ActionTime += dt;
        switch (actor.Action)
        {
            case "windup":
                // Let go early, the shield still goes all the way up first.
                actor.Heavy = actor.ActionTime >= SlamFullSeconds(skill) - 1e-9;
                if (actor.ActionTime < skill.WindupMs / 1000 - 1e-9 || actor.Id == PlayerId && actor.Held) return;
                if (actor.Id == PlayerId && CannotCast(skill) is { } why) { CancelWindup(actor); Event("error", why); return; }
                if (actor.Id == PlayerId && actor.Heavy && Stamina < (skill.HeldCost ?? 0)) actor.Heavy = false;
                actor.Action = "active"; actor.ActionTime = 0; actor.Held = false; actor.HitIds.Clear();
                (actor.CastX, actor.CastZ) = (actor.X + actor.AttackFacingX * skill.Range, actor.Z + actor.AttackFacingZ * skill.Range);
                actor.Cooldowns[skill.Id] = skill.CooldownMs / 1000;
                if (actor.Id == PlayerId) PayStamina(actor.Heavy ? skill with { StaminaCost = skill.HeldCost ?? skill.StaminaCost } : skill);
                return;
            case "active":
                bool Passes(double moment) => before < moment - 1e-9 && actor.ActionTime >= moment - 1e-9;
                if (Passes(SlamLands)) ShieldLands(actor, skill);
                for (var i = 0; i < SlamStabs; i++)
                {
                    // The point is chosen as the stab begins and struck in its middle.
                    var begins = SlamSeconds + i * StabSeconds;
                    if (Passes(begins) && StabTarget(actor, skill, i) is { } next) (actor.CastX, actor.CastZ) = (next.X, next.Z);
                    if (Passes(begins + StabSeconds / 2)) Stab(actor, skill, i);
                }
                if (actor.ActionTime >= SlamSeconds + SlamStabs * StabSeconds - 1e-9) { actor.Action = "recovery"; actor.ActionTime = 0; actor.Heavy = false; }
                return;
            default:
                if (actor.ActionTime >= SlamRecoverySeconds) { actor.Action = "idle"; actor.ActionTime = 0; actor.CastSkillId = null; }
                return;
        }
    }
    private void ShieldLands(Actor actor, SkillDefinition skill)
    {
        var harm = skill.Damage * (actor.Id == PlayerId ? HeroRules.WeaponPower(SpentPoints, null, null, false) : Might(actor)) * (actor.Heavy ? skill.HeldFactor ?? SlamHeldFactor : 1);
        double x = actor.X + actor.AttackFacingX * SlamBefore, z = actor.Z + actor.AttackFacingZ * SlamBefore;
        Impact(actor, skill, x, z);
        foreach (var target in actors.ToList())
        {
            if (target == actor || !target.Alive || !Hostile(actor, target) || Distance(actor, target) > skill.Radius + BodyRadius(target) || !SameFloor(actor, target) || !ClearLine(actor, target)) continue;
            Damage(actor, target, harm, skill.Name, heavy: actor.Heavy, blunt: true);
            var (dx, dz) = Distance(actor, target) > .05 ? Direction(actor.X, actor.Z, target.X, target.Z) : (actor.AttackFacingX, actor.AttackFacingZ); Shove(target, dx, dz, PushOf(skill));
            if (target.Alive && skill.StunMs is > 0 and var lies) KnockDown(target, lies / 1000);
        }
        Blast(x, z, skill.Radius * .6, PushOf(skill), actor, harm);
    }
    /// <summary>Off their feet: they lie, defend nothing and do nothing until they are up again.</summary>
    private static void KnockDown(Actor target, double seconds) { Stagger(target); target.StunFor = seconds; target.Down = true; }

    /// <summary>Whom the next stab goes to: those before the fighter and within the spear's reach, the lying first, each in turn.</summary>
    private Actor? StabTarget(Actor actor, SkillDefinition skill, int stab)
    {
        var near = actors.Where(t => t != actor && t.Alive && Hostile(actor, t) && SameFloor(actor, t) && Distance(actor, t) <= skill.Range + BodyRadius(t) && ClearLine(actor, t)
            && (Distance(actor, t) < .3 || (t.X - actor.X) * actor.AttackFacingX + (t.Z - actor.Z) * actor.AttackFacingZ > 0)).OrderBy(t => Distance(actor, t)).ThenBy(t => t.Id, StringComparer.Ordinal).ToList();
        if (near.Any(Lies)) near.RemoveAll(t => !Lies(t));
        return near.Count == 0 ? null : near[stab % near.Count];
    }
    private static bool Lies(Actor actor) => actor.Down && actor.Action == "stagger";
    private void Stab(Actor actor, SkillDefinition skill, int stab)
    {
        // Whom the point was meant for may have died or got away: then it meets whoever is there, or nothing.
        if (actors.Where(t => t != actor && t.Alive && Hostile(actor, t) && SameFloor(actor, t) && Distance(actor, t) <= skill.Range + BodyRadius(t) && Distance(t.X, t.Z, actor.CastX, actor.CastZ) <= BodyRadius(t) + .25)
            .OrderBy(t => Distance(t.X, t.Z, actor.CastX, actor.CastZ)).FirstOrDefault() is not { } target || BladeOf(actor) is not { } blade) return;
        Damage(actor, target, blade.Damage * BlowPower(actor, blade) * (skill.WeaponFactor ?? StabFactor), skill.Name, actor.CastX, actor.CastZ);
        if (target.Alive && skill.BleedDamage is > 0 and var drop) Bleed(target, actor, drop, (skill.BleedMs ?? 5000) / 1000);
    }

    // ---------- Bleeding ----------
    /// <summary>So many open wounds at once at the most: one more only keeps the others open.</summary>
    private const int MostWounds = 4;
    /// <summary>One more wound: they add up, and the time starts again.</summary>
    private static void Bleed(Actor target, Actor by, double perSecond, double seconds)
    {
        target.BleedRate = Math.Min(Math.Max(target.BleedRate, perSecond * MostWounds), target.BleedRate + perSecond); target.BleedLeft = Math.Max(target.BleedLeft, seconds); target.BleedBy = by.Id;
    }
    private static void Staunch(Actor actor) { actor.BleedLeft = actor.BleedRate = 0; actor.BleedBy = null; }
    /// <summary>Every whole second an open wound takes its share; armour does not help.</summary>
    private void UpdateBleeding(double dt)
    {
        foreach (var actor in actors.ToList())
        {
            if (actor.BleedLeft <= 0) continue;
            if (!actor.Alive) { Staunch(actor); continue; }
            var before = Math.Ceiling(actor.BleedLeft - 1e-6); actor.BleedLeft = Math.Max(0, actor.BleedLeft - dt);
            if (Math.Ceiling(actor.BleedLeft - 1e-6) < before) LoseBlood(actor);
            if (actor.BleedLeft <= 0) Staunch(actor);
        }
    }
    private void LoseBlood(Actor target) => Wane(target, Find(actorsById.ContainsKey(target.BleedBy ?? "") ? target.BleedBy! : target.Id) ?? target, target.BleedRate);
    /// <summary>What a wound or a flame takes each second.</summary>
    private void Wane(Actor target, Actor by, double harm, bool burning = false)
    {
        // A quarrel that ends short of death ends so here too.
        if ((thefts.Count > 0 || brawl is not null) && EndsBrawl(by, target, harm) || AsksInstead(by, target, harm)) { Staunch(target); return; }
        var harmBefore = target.HeroDamage; if (by.Id == PlayerId && by != target) target.HeroDamage = Math.Min(target.MaxHp, target.HeroDamage + Math.Min(harm, target.Hp));
        var spared = target.Hp <= harm && target.Id != PlayerId && IsCharacterProtected(target.CharacterId, out _);
        target.Hp = spared ? Math.Min(target.Hp, 1) : Math.Max(0, target.Hp - harm); if (by != target) target.LastAttackerId = by.Id;
        log.Add(new() { Tick = Tick, Kind = "hit", Text = $"{Name(target)} {(burning ? "горит" : "истекает кровью")}: −{harm:0.#}", X = target.X, Z = target.Z - target.Up, Amount = harm, Bleeding = burning ? null : true, Burning = burning ? true : null, SourceId = by.Id, TargetId = target.Id }); TrimLog();
        if (by.Id == PlayerId && by != target) LearnFrom(target, harmBefore);
        if (spared) { Staunch(target); target.BurnFor = 0; return; }
        if (target.Hp > 0) return;
        if (FallsApart(target)) { target.BurnFor = 0; return; }
        Die(target); if (by.Id == PlayerId && target.Id != PlayerId && target.Team != "hostile" && !IsBeast(target)) Wrong(target, by);
    }
}
