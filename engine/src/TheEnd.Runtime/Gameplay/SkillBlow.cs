using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// Skills that are blows with the weapon in hand: the double blow, there and at once back, the whirl round oneself, and the lunge: the
/// weapon drawn back and thrown forward together with the body. Each is made from the weapon's own slash or thrust, so a heavy axe stays slower than a sabre and a spear reaches farther. Pure functions: the rules, the
/// picture and the debug view all ask the same ones where the blade is.
/// </summary>
public static class SkillBlow
{
    public const string Double = "double", Spin = "spin", Lunge = "lunge";
    /// <summary>What a double blow does when its skill does not say: the share of the weapon's time each blow takes, the share of its harm.</summary>
    public const double Tempo = .65, DoubleFactor = .8;
    /// <summary>What a whirl does when its skill does not say: the share of the weapon's harm for one turn let go at once and for each turn of a held one;
    /// what the tip and the inner half of the blade make of it; how long to hold for the second turn, ms; how much faster one moves.</summary>
    public const double SpinFactor = .65, HeldFactor = 1, TipFactor = 1.5, InnerFactor = .6, HeldMs = 700, SpinPace = .6;
    /// <summary>The blade counts as the inner part up to this share of its length from the hand, as the tip from this one on; between them the harm grows evenly.</summary>
    public const double InnerShare = .5, TipShare = .85;
    /// <summary>What a lunge does when its skill does not say: the share of the weapon's harm let go early and with the weapon drawn fully back; how long that takes, ms.
    /// Let go early it also carries only half as far.</summary>
    public const double LungeFactor = 1, LungeHeldFactor = 1.8, LungeHeldMs = 500, ShortLunge = .5;
    /// <summary>One turn never takes less, milliseconds: faster than that the eye sees no weapon.</summary>
    private const double LeastTurnMs = 260;

    public static bool Is(SkillDefinition skill) => skill.Shape is Double or Spin or Lunge;
    /// <summary>Prepared for as long as the button is held.</summary>
    public static bool Gathers(SkillDefinition skill) => skill.Shape is Spin or Lunge;
    public static double FullSeconds(SkillDefinition skill) => (skill.HeldMs ?? (skill.Shape == Lunge ? LungeHeldMs : HeldMs)) / 1000;
    /// <summary>How far a lunge carries the fighter, metres.</summary>
    public static double Carries(SkillDefinition skill, bool full) => skill.Shape == Lunge ? skill.Range * (full ? 1 : ShortLunge) : 0;
    /// <summary>The blow of the weapon a skill is made from: its slash, for a lunge its thrust; a weapon that has no such blow gives the one it has.</summary>
    public static AttackDefinition Base(SkillDefinition skill, IReadOnlyList<AttackDefinition> attacks) =>
        attacks.FirstOrDefault(a => a.Type == (skill.Shape == Lunge ? "thrust" : "slash")) ?? attacks.FirstOrDefault(a => a.Type != GameWorld.Shot) ?? attacks[0];

    /// <param name="second">The way back of a double blow; a whirl held long enough for two turns; a lunge with the weapon drawn fully back.</param>
    public static AttackDefinition Of(SkillDefinition skill, AttackDefinition weapon, bool second)
    {
        if (skill.Shape == Lunge)
            // The point goes ahead all the way, as fast as the body flies; it stops in nobody.
            return weapon with
            {
                Type = "thrust", ArcFrom = null, ArcTo = null, ReachFrom = weapon.Reach, WindupMs = skill.WindupMs, ActiveMs = Math.Max(60, Carries(skill, second) / Math.Max(1, skill.Speed) * 1000), RecoveryMs = weapon.RecoveryMs,
                Damage = weapon.Damage * (second ? skill.HeldFactor ?? LungeHeldFactor : skill.WeaponFactor ?? LungeFactor), MaxTargets = 100, MoveWindup = .6, MoveActive = 0, MoveRecovery = .5
            };
        double from = weapon.ArcFrom ?? 0, to = weapon.ArcTo ?? 0; if (Math.Abs(to - from) < 60) (from, to) = (-60, 60);
        if (skill.Shape == Double)
        {
            var tempo = skill.Tempo ?? Tempo; if (second) (from, to) = (to, from);
            return weapon with
            {
                Type = "slash", ArcFrom = from, ArcTo = to, WindupMs = weapon.WindupMs * tempo, ActiveMs = Math.Max(1, weapon.ActiveMs * tempo), RecoveryMs = weapon.RecoveryMs * tempo,
                Damage = weapon.Damage * (skill.WeaponFactor ?? DoubleFactor), MaxTargets = 100, MoveWindup = .7, MoveActive = .6, MoveRecovery = .7
            };
        }
        var turns = second ? 2 : 1;
        return weapon with
        {
            Type = "slash", ArcFrom = from, ArcTo = from + Math.Sign(to - from) * 360 * turns, WindupMs = skill.WindupMs,
            ActiveMs = Math.Max(LeastTurnMs, weapon.ActiveMs * 360 / Math.Abs(to - from) * (skill.Tempo ?? 1)) * turns, RecoveryMs = weapon.RecoveryMs,
            Damage = weapon.Damage * (second ? skill.HeldFactor ?? HeldFactor : skill.WeaponFactor ?? SpinFactor), MaxTargets = 100,
            MoveWindup = .7, MoveActive = 1 + (skill.RunSpeed ?? SpinPace), MoveRecovery = .7
        };
    }

    /// <summary>What part of the blade meets a body <paramref name="far"/> metres from the fighter: 0 at the hand, 1 at the tip and beyond.</summary>
    public static double Along(double far, double reach) => reach <= MeleeTrace.Hand ? 1 : Math.Clamp((far - MeleeTrace.Hand) / (reach - MeleeTrace.Hand), 0, 1);
    public static bool ByTip(SkillDefinition skill, double far, double reach) => skill.Shape == Spin && Along(far, reach) >= TipShare;
    /// <summary>How much of the blow's harm that part does.</summary>
    public static double Share(SkillDefinition skill, double far, double reach)
    {
        if (skill.Shape != Spin) return 1;
        double inner = skill.InnerFactor ?? InnerFactor, tip = skill.TipFactor ?? TipFactor;
        return inner + (tip - inner) * Math.Clamp((Along(far, reach) - InnerShare) / (TipShare - InnerShare), 0, 1);
    }
}
