using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// A leap with a blow from above. The hero crouches while the button is held and points where to land; let go after the crouch is complete they
/// fly there and strike everyone around with the melee weapon in hand, the harder the nearer to the middle, and stun them. Let go earlier,
/// nothing happens and nothing is spent. An enemy with such a skill leaps as soon as it is ready.
/// </summary>
public sealed partial class GameWorld
{
    public const string Leap = "leap";
    /// <summary>What a leap does when its skill does not say: the weapon's blow so many times over, the share of it at the rim.</summary>
    public const double LeapWeaponFactor = 3, LeapEdgeShare = .5;
    private const double LeapRecoverySeconds = .35;

    private bool Leaps(Actor actor) => actor.Action is "windup" or "active" or "recovery" && actor.CastSkillId is { } id && skills[id].Shape == Leap;
    private AttackDefinition? BladeOf(Actor actor)
    {
        var armed = actor.Id == PlayerId ? EquippedWeaponId is not null : characters[actor.CharacterId].WeaponItemId is not null;
        return armed || actor.Id != PlayerId ? AttacksOf(actor).FirstOrDefault(a => !IsShot(a)) : null;
    }
    private ItemDefinition? Held(string? id) => id is null ? null : items.GetValueOrDefault(id);
    /// <summary>Why the hero cannot begin this skill now; null when nothing is in the way.</summary>
    private string? CannotCast(SkillDefinition skill)
    {
        if (SkillRules.Lacks(skill, Held(EquippedWeaponId), Held(EquippedOffHandId)) is { } lacks) return $"{skill.Name}: {lacks}.";
        if (skill.Shape == Leap && Overweight) return $"{skill.Name}: с такой ношей не прыгнуть.";
        if (skill.ManaCost is > 0 && Mana < ManaFor(skill)) return $"{skill.Name}: не хватает маны ({Math.Floor(Mana):0} из {Math.Ceiling(ManaFor(skill)):0}).";
        if (skill.Shape == Heal && Player.Hp >= Player.MaxHp - .5) return $"{skill.Name}: вы и так здоровы.";
        return Stamina < (skill.StaminaCost ?? 0) ? $"{skill.Name}: не хватает стамины ({Math.Floor(Stamina):0} из {skill.StaminaCost:0})." : null;
    }
    private void PayStamina(SkillDefinition skill)
    {
        if (skill.StaminaCost is not { } cost) return;
        Stamina = Math.Max(0, Stamina - cost); staminaRest = StaminaRest; if (Stamina <= 0) winded = true;
    }
    /// <summary>The share of any harm turned aside while a skill is being prepared.</summary>
    private double PreparedGuard(Actor actor) => actor.Action == "windup" && actor.CastSkillId is { } id && skills.TryGetValue(id, out var skill) ? skill.PrepareGuard ?? 0 : 0;

    /// <summary>Where a leap towards the pointed place ends: no farther than the skill reaches, at the last spot on the way where one can stand.</summary>
    private (double X, double Z) Landing(Actor actor, SkillDefinition skill)
    {
        var far = Math.Min(skill.Range, Distance(actor.X, actor.Z, actor.CastX, actor.CastZ)); var (dx, dz) = Direction(actor.X, actor.Z, actor.CastX, actor.CastZ);
        for (; far > .1; far -= .1)
        {
            double x = actor.X + dx * far, z = actor.Z + dz * far;
            if (CanStand(actor, x, z) && ClearLeap(actor, x, z)) return (x, z);
        }
        return (actor.X, actor.Z);
    }
    /// <summary>One jumps over a low thing, not through the wall of a house or a room, and not over a mountain.</summary>
    private bool ClearLeap(Actor actor, double x, double z)
    {
        if (actor.Up > 0) return WalkClear(actor, actor.X, actor.Z, x, z); // On a wall one leaps along it.
        var parts = Math.Max(1, (int)Math.Ceiling(Distance(actor.X, actor.Z, x, z) / .2));
        for (var i = 1; i < parts; i++)
        {
            double ax = actor.X + (x - actor.X) * i / parts, az = actor.Z + (z - actor.Z) * i / parts;
            if (MountainAt(ax, az) || ax < 0 && RoomAt(ax, az) is null) return false;
            foreach (var o in ObstaclesNear(ax, az, 0)) if (o.Shape != "circle" && (o.Wall || Math.Max(o.HalfWidth, o.HalfDepth) > 1.2) && Inside(o, ax, az, 0)) return false;
        }
        return true;
    }
    /// <summary>Runs the crouch, the flight and the standing up again.</summary>
    private void AdvanceLeap(Actor actor, SkillDefinition skill, double dt)
    {
        actor.ActionTime += dt;
        switch (actor.Action)
        {
            case "windup":
                Face(actor, actor.CastX, actor.CastZ); actor.Heavy = actor.ActionTime >= skill.WindupMs / 1000 - 1e-9;
                (actor.CastX, actor.CastZ) = Landing(actor, skill);
                if (actor.Id == PlayerId && actor.Held || actor.Id != PlayerId && !actor.Heavy) return;
                if (!actor.Heavy) { CancelWindup(actor); actor.Heavy = false; Event("info", $"{skill.Name}: рано отпущено, прыжка не вышло."); return; }
                if (actor.Id == PlayerId && CannotCast(skill) is { } why) { CancelWindup(actor); actor.Heavy = false; Event("error", why); return; }
                actor.Action = "active"; actor.ActionTime = 0; actor.Held = false;
                actor.Cooldowns[skill.Id] = skill.CooldownMs / 1000; if (actor.Id == PlayerId) PayStamina(skill);
                return;
            case "active":
                // The rest of the way over the rest of the time: a leap goes on from wherever a save has caught it.
                var left = skill.DelayMs / 1000 - actor.ActionTime + dt; var share = left <= dt ? 1 : dt / left;
                double nx = actor.X + (actor.CastX - actor.X) * share, nz = actor.Z + (actor.CastZ - actor.Z) * share;
                (actor.X, actor.Z) = (nx, nz); actor.Moving = true;
                if (share >= 1) { Smash(actor, skill); actor.Action = "recovery"; actor.ActionTime = 0; actor.Heavy = false; }
                return;
            default:
                if (actor.ActionTime >= LeapRecoverySeconds) { actor.Action = "idle"; actor.ActionTime = 0; actor.CastSkillId = null; }
                return;
        }
    }
    private void Smash(Actor actor, SkillDefinition skill)
    {
        var blade = BladeOf(actor); var most = SkillDamage(actor, skill) + (blade is null ? 0 : blade.Damage * BlowPower(actor, blade) * (skill.WeaponFactor ?? LeapWeaponFactor)); var edge = skill.EdgeShare ?? LeapEdgeShare;
        Impact(actor, skill, actor.X, actor.Z);
        foreach (var target in actors.ToList())
        {
            var far = Distance(actor, target);
            if (target == actor || !target.Alive || !Hostile(actor, target) || far > skill.Radius + ActorRadius || !SameFloor(actor, target) || !ClearLine(actor, target)) continue;
            Damage(actor, target, most * (1 - (1 - edge) * Math.Clamp(far / skill.Radius, 0, 1)), skill.Name, heavy: true);
            var (dx, dz) = far > .05 ? Direction(actor.X, actor.Z, target.X, target.Z) : (actor.AttackFacingX, actor.AttackFacingZ); Shove(target, dx, dz, PushOf(skill));
            if (target.Alive && skill.StunMs is > 0 and var stun) { Stagger(target); target.StunFor = stun / 1000; }
        }
        Blast(actor.X, actor.Z, skill.Radius, PushOf(skill), actor, SkillDamage(actor, skill));
    }
}
