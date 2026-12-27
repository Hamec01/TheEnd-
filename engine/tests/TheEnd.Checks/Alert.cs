using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;

/// <summary>For checks of the fight itself: the enemies already know of the hero, however they stand. How they learn it is in <see cref="SensesChecks"/>.</summary>
static class Alert
{
    public static GameWorldState Alerted(this GameWorldState state) => state with { Actors = [.. state.Actors.Select(a => a.Team == "hostile" && a.Action != "dead" ? a with { Notice = 1, Aware = true, SenseX = state.Actors[0].X, SenseZ = state.Actors[0].Z } : a)] };
    public static GameWorld Alerted(this GameWorld world, ProjectDocument project) => GameWorld.Restore(project, world.State().Alerted(), world.Tick);
}
