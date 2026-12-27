using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;

/// <summary>Sight ahead, hearing all round, smell: who learns of the hero, from where and how soon.</summary>
static class SensesChecks
{
    /// <summary>Someone at 40,50 looking to the right (or to the left), the hero put somewhere and sent somewhere by day.</summary>
    private static GameWorld Scene(string who, double x, double z, bool left = false, string? key = null, (double X, double Z)? to = null, long? hour = 12, string? mood = null, params WorldPlacement[] more)
    {
        var p = StepsChecks.World([StepsChecks.Npc(who, 40, 50), .. more]); var state = new GameWorld(p).State();
        var w = GameWorld.Restore(p, state with { Actors = [.. state.Actors.Select((a, i) => i == 0 ? a with { X = x, Z = z } : a with { FacingX = left ? -1 : 1, FacingZ = 0, Mood = mood })] }, 0);
        if (hour is { } at) w.Input(new() { Type = "setWorldHour", WorldHour = at }); if (key is not null) w.Input(new() { Type = key }); if (to is { } goal) w.Input(new() { Type = "moveTo", X = goal.X, Z = goal.Z });
        return w;
    }
    private static ActorState One(GameWorld w) => w.State().Actors[1];
    private static double Far(GameWorld w) { var s = w.State(); return Math.Sqrt(Math.Pow(s.Actors[0].X - s.Actors[1].X, 2) + Math.Pow(s.Actors[0].Z - s.Actors[1].Z, 2)); }
    /// <summary>How far the hero was when it knew of them; 0 when they came close unnoticed.</summary>
    private static double Known(GameWorld w) { for (var n = 0; n < 15 / GameWorld.PartSeconds && Far(w) > 1.7; n++) { w.StepPart(); if (One(w).Aware == true) return Far(w); } return 0; }

    public static void Run(Action<bool, string> check)
    {
        var front = Known(Scene("bandit", 52, 50, to: (41, 50))); var back = Known(Scene("bandit", 28, 50, to: (39, 50))); var crept = Known(Scene("bandit", 28, 50, key: "sneak", to: (39, 50))); var ran = Scene("bandit", 28, 50, key: "sprint", to: (39, 50));
        StepsChecks.For(ran, .3); var turned = One(ran).Notice;
        check(front is > 5 and < 8.1 && back < front && crept == 0, $"senses: an enemy sees the hero ahead from {front:0.0} m; from behind a walk is known at {back:0.0}, and one who sneaks comes right up to the back");
        check(turned > .2, $"senses: a run is heard behind the back from twelve metres (sure by {turned:0.00})");

        var still = Scene("bandit", 36, 50); StepsChecks.For(still, 4); check(One(still) is { Aware: null, Notice: null }, "senses: who stands still behind a person's back makes no sound and is not noticed");
        var wall = new WorldPlacement { Id = "wall", AssetId = "a", SpaceId = "world-main", X = 43, Z = 50, Width = 1, Height = 3, Rotation = 0, Kind = "prop", Overrides = new() { Physics = new() { Solid = true, Shape = "box", Width = .6, Depth = 8, Radius = 0, Movable = false } } };
        var hidden = Scene("bandit", 46, 50, more: wall); var open = Scene("bandit", 46, 50); StepsChecks.For(hidden, 3); StepsChecks.For(open, 3);
        check(One(hidden).Aware is null && One(open).Aware == true, "senses: a wall between them hides the hero, in the open they are seen");

        // A sound far behind: turns to it and goes to see, and does not know yet who that was.
        var step = Scene("bandit", 34.5, 50); step.Input(new() { Type = "jump" }); StepsChecks.For(step, .5); step.Input(new() { Type = "sneak" }); step.Input(new() { Type = "moveTo", X = 34.5, Z = 53 }); var looks = false; for (var n = 0; n < 60 && !looks; n++) { step.StepPart(); looks = One(step).FacingX < -.5; }
        check(looks, "senses: a landing behind makes an enemy turn to the sound");

        var smelt = Scene("wolf", 37.6, 50); StepsChecks.For(smelt, 3);
        check(One(smelt).Notice > .5, $"senses: a wolf smells one who stands still behind it (sure by {One(smelt).Notice:0.00})");
        double hareLoud = Known(Scene("hare", 26, 50, to: (39, 50))), hareQuiet = Known(Scene("hare", 26, 50, key: "sneak", to: (39, 50)));
        check(hareLoud > 5 && hareQuiet < hareLoud * .6, $"senses: a hare knows of a walk behind it at {hareLoud:0.0} m, of one who sneaks at {hareQuiet:0.0}");
        var day = Known(Scene("bandit", 52, 50, key: "sneak", to: (41, 50))); var night = Known(Scene("bandit", 52, 50, key: "sneak", to: (41, 50), hour: 1)); check(night < day * .8, $"senses: one who sneaks up from ahead is seen at {day:0.0} m by day and {night:0.0} at night");

        var strikes = Scene("bandit", 38.9, 50); strikes.Input(new() { Type = "attack", TargetId = "npc-bandit" }); StepsChecks.For(strikes, 1); check(One(strikes).Aware == true, "senses: who is struck knows at once");
        var middle = Scene("bandit", 31, 50, to: (39, 50)); StepsChecks.For(middle, .8); var p = StepsChecks.World(StepsChecks.Npc("bandit", 40, 50)); var saved = GameWorld.Restore(p, middle.State(), 0);
        check(saved.State().Actors[1] is var kept && kept.Notice == One(middle).Notice && kept.SenseX == One(middle).SenseX && kept.Notice > 0, "senses: a save keeps how sure they were");
    }
}
