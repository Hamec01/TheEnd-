using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// Where a blade is on the ground during a blow, and whether it touched a body. The fighters are drawn from the side but stand on the
/// ground seen from above, so the blade is a segment on the ground: from the hand along the direction of the blow, as long as the attack
/// reaches. A slash turns it from one angle to another, a thrust pushes it forward. Between two steps of the world the blade sweeps a
/// sector, so a fast swing cannot jump over anybody. Pure functions: the game, the checks and the debug picture use the same ones.
/// </summary>
public static class MeleeTrace
{
    /// <summary>Where the blade starts: the hand, an arm's length in front of the fighter's middle (just past the body), metres.</summary>
    public const double Hand = .45;
    /// <summary>The law of the held weapon: the fist goes no further than <see cref="Hand"/> from the body's middle in a blow and a block, than this in a lunge, a leap and a stab. Only the blade reaches further. Asset Composer keeps the same numbers (src/data/weaponReach.ts).</summary>
    public const double LungeHand = .6;
    public const double DefaultTraceRadius = .08;
    /// <summary>A fist's place from the body's middle, brought back to the limit when it is beyond it.</summary>
    public static (double X, double Y) Held(double x, double y, double limit) { var far = Math.Sqrt(x * x + y * y); return far <= limit ? (x, y) : (x * limit / far, y * limit / far); }

    /// <summary>The blade at one moment: from A (the hand) to B (the tip); O is the fighter's middle, the angle and length are measured from it.</summary>
    public readonly record struct Blade(double Ox, double Oz, double Ax, double Az, double Bx, double Bz, double Angle, double Length);

    /// <summary>The attacks a fighter has: those of the weapon, or one plain slash made from the old single attack.</summary>
    public static IReadOnlyList<AttackDefinition> Attacks(ItemDefinition? weapon, AttackProfile fallback) =>
        weapon is { Attacks.Count: > 0 } ? weapon.Attacks : [Plain(weapon?.Attack ?? fallback)];

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<AttackProfile, AttackDefinition> plain = new();
    /// <summary>The old attack, a cone, as a slash that sweeps the same cone during its active time and hits everybody in it.</summary>
    public static AttackDefinition Plain(AttackProfile p) => plain.GetOrAdd(p, a => new()
    {
        Id = "basic", Name = "Удар", Type = "slash", Damage = a.Damage, WindupMs = a.WindupMs, ActiveMs = Math.Max(1, a.ActiveMs), RecoveryMs = a.RecoveryMs,
        Reach = a.Range, ReachFrom = a.Range, TraceRadius = DefaultTraceRadius, ArcFrom = -Math.Min(360, a.ArcDegrees) / 2, ArcTo = Math.Min(360, a.ArcDegrees) / 2, MaxTargets = 100, Push = a.Push
    });

    /// <summary>The blade at progress <paramref name="t"/> (0 to 1) of the active time, for a fighter at x, z striking towards fx, fz.</summary>
    public static Blade At(double x, double z, double fx, double fz, AttackDefinition attack, double t)
    {
        t = Math.Clamp(t, 0, 1);
        double from = attack.ArcFrom ?? 0, to = attack.ArcTo ?? 0, start = attack.ReachFrom ?? attack.Reach;
        var angle = Math.Atan2(fz, fx) + (from + (to - from) * t) * Math.PI / 180;
        var length = start + (attack.Reach - start) * t; var hand = Math.Min(Hand, length);
        var (sin, cos) = Math.SinCos(angle);
        return new(x, z, x + cos * hand, z + sin * hand, x + cos * length, z + sin * length, angle, length);
    }

    /// <summary>
    /// Where the blade moving from <paramref name="before"/> to <paramref name="now"/> touched a body round <paramref name="cx"/>, <paramref name="cz"/>
    /// (its radius plus the blade's thickness), or null when it passed by.
    /// </summary>
    public static (double X, double Z)? Sweep(Blade before, Blade now, double cx, double cz, double radius)
    {
        if (Touch(now, cx, cz, radius) is { } hit) return hit;
        if (Touch(before, cx, cz, radius) is { } early) return early;
        // Between the two: the sector the blade turned through, around the fighter's middle now.
        var turned = Wrap(now.Angle - before.Angle);
        if (Math.Abs(turned) < 1e-9) return null;
        double dx = cx - now.Ox, dz = cz - now.Oz, far = Math.Sqrt(dx * dx + dz * dz), where = Wrap(Math.Atan2(dz, dx) - before.Angle);
        if (turned > 0 ? where < 0 || where > turned : where > 0 || where < turned) return null;
        if (far < Hand - radius || far > Math.Max(before.Length, now.Length) + radius) return null;
        var (sin, cos) = Math.SinCos(before.Angle + where); var reach = Math.Clamp(far, 0, Math.Max(before.Length, now.Length));
        return (now.Ox + cos * reach, now.Oz + sin * reach);
    }

    /// <summary>The nearest point of the blade when the body is within <paramref name="radius"/> of it.</summary>
    public static (double X, double Z)? Touch(Blade blade, double cx, double cz, double radius)
    {
        double vx = blade.Bx - blade.Ax, vz = blade.Bz - blade.Az, length = vx * vx + vz * vz;
        var t = length > 0 ? Math.Clamp(((cx - blade.Ax) * vx + (cz - blade.Az) * vz) / length, 0, 1) : 0;
        double px = blade.Ax + vx * t, pz = blade.Az + vz * t;
        return (cx - px) * (cx - px) + (cz - pz) * (cz - pz) <= radius * radius ? (px, pz) : null;
    }

    private static double Wrap(double angle) { angle %= 2 * Math.PI; return angle > Math.PI ? angle - 2 * Math.PI : angle <= -Math.PI ? angle + 2 * Math.PI : angle; }

    /// <summary>How fast the fighter may walk in each part of the blow: slowed, never stopped, unless the attack says so.</summary>
    public static double MoveFactor(AttackDefinition attack, string action) => action switch
    {
        "windup" => attack.MoveWindup ?? .5, "active" => attack.MoveActive ?? .25, "recovery" => attack.MoveRecovery ?? .5, _ => 1
    };
}

/// <summary>What the picture needs to know about a blow under way, read from the state the game sends.</summary>
public static class MeleeView
{
    /// <summary>The attack the fighter is making now, or null when it is not striking with a blade.</summary>
    public static AttackDefinition? Current(ProjectDocument project, GameWorldState world, ActorState actor)
    {
        if (actor.Action is not ("windup" or "active" or "recovery")) return null;
        SkillDefinition? skill = null; if (actor.CastSkillId is { } cast && ((skill = project.Skills.FirstOrDefault(s => s.Id == cast)) is null || !SkillBlow.Is(skill))) return null;
        var character = project.Characters.FirstOrDefault(c => c.Id == actor.CharacterId); if (character is null) return null;
        var weaponId = actor.Id == world.PlayerId ? world.EquippedWeaponId : actor.BareHands == true ? null : character.WeaponItemId;
        var attacks = character.Rises is not null ? BoneBlows.Of(character.Attack) : MeleeTrace.Attacks(TheEnd.Runtime.Library.Goods.Item(project, weaponId), character.Attack);
        var own = attacks.FirstOrDefault(a => a.Id == actor.AttackId);
        return skill is null ? own ?? attacks[0] : SkillBlow.Of(skill, own ?? SkillBlow.Base(skill, attacks), actor.Heavy == true);
    }

    /// <summary>
    /// How the weapon and the body go in a blow, over what the rules know of it: drawn back while it is raised, thrown through, carried on a little past the end.
    /// Turn: degrees the blade is turned from the game's own place, against the blow when negative; Pull: metres along the blow; Lean: of the body, towards the blow when positive;
    /// Step: metres the body goes with it. While the blade can hurt it comes to the game's own place at once: what is seen is what hits.
    /// </summary>
    public readonly record struct Swing(double Turn, double Pull, double Lean, double Step);
    public static Swing SwingOf(AttackDefinition attack, string action, double time, bool thrownBack = false)
    {
        if (attack.Type == GameWorld.Shot) return default;
        var thrust = attack.Type == "thrust"; double windup = Math.Max(.001, attack.WindupMs / 1000), full = Math.Clamp((time - windup) / GameWorld.ChargeSeconds, 0, 1);
        double turned = thrust ? 0 : -44 - 22 * full, pulled = thrust ? -.42 - .16 * full : -.1, leant = -.15 - .06 * full, stepped = -.1 - .04 * full;
        if (action == "windup") { var part = Math.Clamp(time / windup, 0, 1); part = 1 - Math.Pow(1 - part, 3); return new(turned * part, pulled * part, leant * part, stepped * part); }
        if (action == "active")
        {
            var t = Math.Clamp(time / Math.Max(.001, attack.ActiveMs / 1000), 0, 1); var back = 1 - Math.Min(1, t / .25); back *= back; var on = Math.Min(1, t / .4);
            return new((thrust ? 0 : -44) * back, (thrust ? -.42 : -.1) * back, -.15 * back + .2 * on, -.1 * back + .17 * on);
        }
        if (action == "recovery")
        {
            var t = Math.Clamp(time / Math.Max(.001, attack.RecoveryMs / 1000), 0, 1); var rest = (1 - t) * (1 - t); var past = Math.Sin(Math.PI * Math.Min(1, t * 1.3));
            // Off a guard the weapon springs back the way it came, and the body with it; then both come to rest.
            if (thrownBack) { var kick = Math.Sin(Math.PI * Math.Sqrt(t)); return new(thrust ? 0 : -58 * kick, (thrust ? -.5 : -.22) * kick, -.26 * kick, -.16 * kick); }
            return new(thrust ? 0 : 24 * past, thrust ? -.2 * past : 0, .2 * rest, .17 * rest);
        }
        return default;
    }

    /// <summary>
    /// How far through its attack clip a fighter is, 0 to 1. The phases come from the attack's data; the clip only follows them:
    /// the clip's moment of impact (<paramref name="impact"/>, a share of the clip) falls on the start of the active part.
    /// </summary>
    public static double ClipProgress(AttackDefinition attack, string action, double actionTime, double impact = .45)
    {
        const double strike = .2;   // the share of the clip the active part takes, from the moment of impact on
        double Part(double ms) => ms <= 0 ? 1 : Math.Clamp(actionTime / (ms / 1000), 0, 1);
        return action switch
        {
            "windup" => impact * Part(attack.WindupMs),
            "active" => impact + strike * Part(attack.ActiveMs),
            "recovery" => Math.Min(1, impact + strike + (1 - impact - strike) * Part(attack.RecoveryMs)),
            _ => 0
        };
    }
}
