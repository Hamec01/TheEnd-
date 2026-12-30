namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// The hero runs while the button is held. Running spends stamina, by time and not by distance; a little after the run it comes back. Who has
/// run dry walks until some of it has returned, so holding the button at the bottom does not make the hero twitch between two paces.
/// </summary>
public sealed partial class GameWorld
{
    /// <summary>How much faster than the ordinary pace; stamina a second spent and returned; the rest before it returns, seconds; the share needed to run again after running dry.</summary>
    public const double SprintFactor = 1.6, SprintCost = 20, StaminaReturn = 15, StaminaRest = 1, SprintAgain = .25;
    private bool sprintAsked, winded; private double staminaRest;
    public double MaxStamina => HeroRules.MaxStamina(SpentPoints);
    public double Stamina { get; private set; }
    /// <summary>The hero covered ground at a run in the last step.</summary>
    public bool Sprinting { get; private set; }

    /// <summary>Nobody runs with a raised weapon or guard, nor under too heavy a load.</summary>
    private bool MayRun(Actor actor) => riding && actor.Id == PlayerId ? sprintAsked && !sneakAsked : actor.Id == PlayerId && sprintAsked && !sneakAsked && carrying is null && !winded && Stamina > 0 && actor.Action == "idle" && !Overweight;
    private void SpendSprint(Actor hero, bool ran, double dt)
    {
        Sprinting = ran && hero.Moving; var most = MaxStamina; NoticeBreath(hero);
        if (Sprinting && !riding) // A horse has breath enough.
        {
            Stamina = Math.Max(0, Stamina - SprintCost * RunNow(hero).Cost * dt); staminaRest = StaminaRest;
            if (Stamina <= 0) { winded = true; Event("info", "Герой выдохся: нужно перевести дух."); }
            return;
        }
        if (staminaRest > 0) staminaRest -= dt; else Stamina += StaminaReturn * dt;
        Stamina = Math.Min(Stamina, most); if (Stamina >= most * SprintAgain) winded = false;
    }
    private void RestoreSprint(double? stamina)
    {
        Stamina = Math.Clamp(stamina ?? MaxStamina, 0, MaxStamina); winded = Stamina < MaxStamina * SprintAgain; staminaRest = 0; sprintAsked = Sprinting = false;
    }
}
