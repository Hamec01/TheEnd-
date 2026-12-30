using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// The quick step: back or aside, out of the way of a blow. Nobody rolls on the ground here, least of all in armour. It protects by nothing but
/// distance: who steps too late or too short is hit. Afterwards one stands on both feet and may strike at once. Fighters use it as the hero does.
/// </summary>
public sealed partial class GameWorld
{
    /// <summary>Seconds a quick step takes, and before the hero makes the next one.</summary>
    public const double QuickStepSeconds = .2, QuickStepRest = .45;
    /// <summary>A fighter has no stamina to count: it gets its breath back before the next one, longer in heavy armour, sooner when nimble.</summary>
    public const double FighterStepRest = 3;

    /// <summary>The hero is in the middle of a quick step, for the picture.</summary>
    public bool Stepping => Player.StepFor > 0;
    public bool StepsOutNow(string actorId) => actors.Any(a => a.Id == actorId && a.StepFor > 0);

    /// <summary>Toward a point; with none, straight back from where the hero looks.</summary>
    private void QuickStep(Actor hero, double? toX, double? toZ)
    {
        if (!hero.Alive || hop is not null || hero.StepFor > 0 || hero.StepRest > 0 || hero.Thrown || hero.Action is not ("idle" or "guard" or "windup" or "recovery") || hero.Action == "windup" && hero.CastSkillId is not null) return;
        if (Overweight) { Event("error", "С такой ношей не отскочить."); return; }
        var (metres, cost) = HeroRules.QuickStep(SpentPoints, null, BodyWeight);
        if (Stamina < cost) { Event("error", "Не хватает сил на отскок."); return; }
        var (dx, dz) = toX is { } x && toZ is { } z && Distance(hero.X, hero.Z, x, z) > .1 ? Direction(hero.X, hero.Z, x, z) : (-hero.FacingX, -hero.FacingZ);
        if (hero.Action == "windup") CancelWindup(hero);
        if (hero.Action == "recovery") { hero.Action = "idle"; hero.ActionTime = 0; hero.Attack = null; hero.CastSkillId = null; hero.Heavy = false; } // Struck and gone.
        Stamina -= cost; staminaRest = StaminaRest; if (Stamina <= 0) winded = true;
        if (hero.Order is "move" or "approach") hero.Order = "none";
        (hero.StepX, hero.StepZ, hero.StepFor, hero.StepRest) = (dx * metres, dz * metres, QuickStepSeconds, QuickStepSeconds + QuickStepRest);
    }

    /// <summary>A fighter leaves the line of a blow: mostly to the side it is already nearer, sometimes straight back. False when it has no breath or no room.</summary>
    private bool StepsOut(Actor actor, Actor target)
    {
        if (actor.StepFor > 0 || actor.StepRest > 0 || actor.Up > 0 || actor.Action != "idle") return false;
        var slow = Math.Clamp(characters[actor.CharacterId].Armor / 40.0, 0, .3); var nimble = Math.Clamp(Over(actor, HeroRules.Dexterity) / 95.0, -.05, 1); var metres = (1.5 + .9 * nimble) * (1 - slow);
        var (ax, az) = Direction(target.X, target.Z, actor.X, actor.Z); var side = target.AttackFacingX * az - target.AttackFacingZ * ax >= 0 ? 1 : -1; var back = Bony(actor) is not null || Roll(target.ActionId, actor, 21) < 35;
        foreach (var (dx, dz) in back ? new[] { (ax, az), (-az * side, ax * side), (az * side, -ax * side) } : [(-az * side, ax * side), (az * side, -ax * side), (ax, az)])
        {
            var (tx, tz) = KeepIn(actor.X, actor.Z, actor.X + dx * metres, actor.Z + dz * metres); if (Distance(actor.X, actor.Z, tx, tz) < metres * .8 || !CanStand(actor, tx, tz) || !WalkClear(actor, actor.X, actor.Z, tx, tz)) continue;
            (actor.StepX, actor.StepZ, actor.StepFor) = (tx - actor.X, tz - actor.Z, QuickStepSeconds); actor.StepRest = QuickStepSeconds + FighterStepRest * (1 + slow * 2) * (1 - .4 * Math.Max(0, nimble));
            actor.BackOff = 0; actor.Wait = .05; Face(actor, target.X, target.Z); return true;
        }
        return false;
    }

    /// <summary>The next part of a quick step. False when both feet are on the ground.</summary>
    private bool QuickStepping(Actor actor, double dt)
    {
        if (actor.StepRest > 0) actor.StepRest -= dt;
        if (actor.StepFor <= 0) return false;
        if (actor.Thrown || actor.Action is "stagger" or "dead") { actor.StepFor = 0; return false; }
        var share = Math.Min(1, dt / QuickStepSeconds); double x = actor.X + actor.StepX * share, z = actor.Z + actor.StepZ * share; actor.StepFor -= dt; if (actor.StepFor < 1e-9) actor.StepFor = 0;
        // A wall, a trunk or somebody's body ends it there.
        if (!CanStand(actor, x, z) || !WalkClear(actor, actor.X, actor.Z, x, z)) { actor.StepFor = 0; return true; }
        (actor.X, actor.Z) = (x, z); actor.Moving = true; return true;
    }
}
