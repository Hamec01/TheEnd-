using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// Skills struck with the weapon in hand (<see cref="SkillBlow"/>). They go through the same phases and the same moving blade as an ordinary
/// blow: whoever stepped out of its way is missed, a guard blocks it, a parry stops it. <see cref="Actor.Heavy"/> marks the second blow of
/// a double one, a whirl held long enough for two turns and a lunge with the weapon drawn fully back.
/// </summary>
public sealed partial class GameWorld
{
    private bool StrikesBySkill(Actor actor) => actor.Attack is not null && actor.Action is "windup" or "active" or "recovery" && actor.CastSkillId is { } id && SkillBlow.Is(skills[id]);
    private bool Whirls(Actor actor) => actor.Action is "windup" or "active" && actor.CastSkillId is { } id && skills[id].Shape == SkillBlow.Spin;
    private bool Gathers(Actor actor) => actor.Action == "windup" && actor.CastSkillId is { } id && SkillBlow.Gathers(skills[id]);
    private bool Lunges(Actor actor) => actor.Action is "windup" or "active" && actor.CastSkillId is { } id && skills[id].Shape == SkillBlow.Lunge;
    /// <summary>The body goes after the weapon, straight and through whoever is struck, until something solid stops it.</summary>
    private void CarryForward(Actor actor, double metres)
    {
        for (var left = metres; left > 1e-6; left -= .1)
        {
            var part = Math.Min(.1, left); double x = actor.X + actor.AttackFacingX * part, z = actor.Z + actor.AttackFacingZ * part;
            if (!CanStand(actor, x, z)) return; (actor.X, actor.Z, actor.Moving) = (x, z, true);
        }
    }
    private double BlowPace(Actor actor) => actor.Attack is not { } blow ? 1 : actor.CastSkillId is not { } id ? MeleeTrace.MoveFactor(blow, actor.Action)
        : StrikesBySkill(actor) ? MeleeTrace.MoveFactor(SkillBlow.Of(skills[id], blow, actor.Heavy), actor.Action) : 1;

    private void AdvanceBlow(Actor actor, SkillDefinition skill, double dt)
    {
        actor.Attack ??= SkillBlow.Base(skill, AttacksOf(actor)); var step = dt * Pace(actor); actor.ActionTime += step;
        if (actor.Action == "windup")
        {
            if (SkillBlow.Gathers(skill))
            {
                // Held long enough and with strength for it, the blow is the full one; an enemy always gathers for that, so one sees it coming.
                var hero = actor.Id == PlayerId; var full = SkillBlow.FullSeconds(skill);
                if ((!hero || actor.Held && Stamina >= (skill.HeldCost ?? skill.StaminaCost ?? 0)) && actor.ActionTime >= full - 1e-9) actor.Heavy = true;
                if (hero ? actor.Held : actor.ActionTime < full + HeavyWarnSeconds) return;
            }
            var windup = SkillBlow.Of(skill, actor.Attack, actor.Heavy).WindupMs;
            if (actor.ActionTime < windup / 1000 - 1e-9) return;
            if (actor.Id == PlayerId)
            {
                if (CannotCast(skill) is { } why) { CancelWindup(actor); Event("error", why); return; }
                PayStamina(actor.Heavy && SkillBlow.Gathers(skill) ? skill with { StaminaCost = skill.HeldCost ?? skill.StaminaCost } : skill);
            }
            actor.Cooldowns[skill.Id] = skill.CooldownMs / 1000;
            actor.Action = "active"; actor.ActionTime = SkillBlow.Gathers(skill) ? 0 : Left(actor.ActionTime, windup); actor.Held = actor.HasBlade = false; actor.HitIds.Clear(); step = 0;
            if (skill.Shape == SkillBlow.Lunge && actor.Order == "move") actor.Order = "none"; // It does not run back to where it was walking before.
        }
        var blow = SkillBlow.Of(skill, actor.Attack, actor.Heavy); var seconds = (actor.Action == "active" ? blow.ActiveMs : blow.RecoveryMs) / 1000;
        if (actor.Action == "active")
        {
            // Every turn may hit the same body once more.
            if (skill.Shape == SkillBlow.Spin && actor.Heavy && actor.ActionTime >= seconds / 2 && actor.ActionTime - step < seconds / 2) actor.HitIds.Clear();
            if (skill.Shape == SkillBlow.Lunge) CarryForward(actor, SkillBlow.Carries(skill, actor.Heavy) * (Math.Min(actor.ActionTime, seconds) - Math.Min(actor.ActionTime - step, seconds)) / seconds);
            SweepBlade(actor, blow, actor.ActionTime / seconds, skill);
            if (actor.Action != "active" || actor.ActionTime < seconds) return;
            actor.ActionTime = Left(actor.ActionTime, blow.ActiveMs);
            if (skill.Shape == SkillBlow.Double && !actor.Heavy) { actor.Heavy = true; actor.HitIds.Clear(); } // And at once back.
            else actor.Action = "recovery";
        }
        else if (actor.ActionTime >= seconds) { actor.Action = "idle"; actor.ActionTime = 0; actor.Attack = null; actor.CastSkillId = null; actor.Heavy = false; }
    }
}
