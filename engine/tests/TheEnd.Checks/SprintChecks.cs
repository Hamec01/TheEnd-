using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;

/// <summary>Running: faster while the button is held, paid for with stamina, which comes back with rest.</summary>
static class SprintChecks
{
    public static void Run(ProjectDocument project, Action<bool, string> check)
    {
        // The hero stands at 10,30 of an empty field a hundred metres wide.
        static void For(GameWorld w, double seconds) { for (var n = 0; n < seconds / GameWorld.PartSeconds; n++) w.StepPart(); }
        GameWorld Going(bool runs) { var w = new GameWorld(project); if (runs) w.Input(new() { Type = "sprint" }); w.Input(new() { Type = "moveTo", X = 10, Z = 50 }); return w; }
        static double Z(GameWorld w) => w.State().Actors[0].Z;

        var walks = Going(false); var runs = Going(true); For(walks, 1); For(runs, 1); double walked = Z(walks) - 30, ran = Z(runs) - 30; var most = runs.MaxStamina;
        check(Math.Abs(ran / walked - GameWorld.SprintFactor) < .02 && walks.Stamina == most && !walks.Sprinting && runs.Sprinting && Math.Abs(most - runs.Stamina - GameWorld.SprintCost) < .5,
            $"run: with the button held the hero covers {ran:0.0} m a second instead of {walked:0.0} and spends {most - runs.Stamina:0} stamina; walking spends nothing");
        var bar = PlayerHud.Bars(runs.State())[2]; check(bar.Known && Math.Abs(bar.Share - runs.Stamina / most) < 1e-9, $"run: the bar shows what is left, {bar.Text}");
        var saved = GameWorld.Restore(project, runs.State(), 0); check(Math.Abs(saved.Stamina - runs.Stamina) < 1e-9 && !saved.Sprinting && walks.State().Stamina is null, "run: a save keeps the stamina and forgets the held button");

        runs.Input(new() { Type = "unsprint" }); runs.Input(new() { Type = "stop" }); var left = runs.Stamina; For(runs, GameWorld.StaminaRest * .9); var still = runs.Stamina; For(runs, 1.1); var back = runs.Stamina; For(runs, 5);
        check(!runs.Sprinting && still == left && back > left && runs.Stamina == most, "run: after a short rest the stamina comes back to the full, not beyond");
        var stands = new GameWorld(project); stands.Input(new() { Type = "sprint" }); For(stands, 2); check(stands.Stamina == most && !stands.Sprinting, "run: the button alone, without a step, spends nothing");

        // Back and forth till the breath is gone: then at a walk, and at a run again only after a real rest.
        var tired = new GameWorld(project); tired.Input(new() { Type = "sprint" }); var dry = -1.0; int turns = 0, changes = 0; var was = false;
        for (var n = 0; n < 14 / GameWorld.PartSeconds; n++)
        {
            if (tired.State().Actors[0].Order == "none") tired.Input(new() { Type = "moveTo", X = 10, Z = turns++ % 2 == 0 ? 50 : 30 });
            tired.StepPart(); if (dry < 0 && tired.Stamina <= 0) dry = n * GameWorld.PartSeconds; if (dry >= 0 && tired.Sprinting != was) changes++; was = tired.Sprinting;
        }
        check(Math.Abs(dry - most / GameWorld.SprintCost) < .3 && changes is >= 1 and <= 6, $"run: the breath lasts {dry:0.0} s; run dry, the hero walks and does not twitch between two paces ({changes} changes)");

        var guards = Going(true); guards.Input(new() { Type = "toggleCombat" }); guards.Input(new() { Type = "guard", X = 10, Z = 50 }); For(guards, .5); check(!guards.Sprinting && guards.Stamina == most, "run: nobody runs behind a raised guard");
    }
}
