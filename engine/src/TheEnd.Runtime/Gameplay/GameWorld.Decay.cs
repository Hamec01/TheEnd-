namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// The dead rot: 0 is a fresh body, 1 is bones, 2 is nothing left; what was still on it then lies on the ground in a pouch.
/// By the hero it takes days of the game; where nobody sees it, it goes faster, so that it is mostly found done.
/// </summary>
public sealed partial class GameWorld
{
    public const double Bones = 1, Gone = 2;
    /// <summary>Hours of the game from a body to bones, and as many from bones to nothing, while the hero is near.</summary>
    public const double DecayHours = 48;
    /// <summary>How many times faster it goes with the hero farther than so many metres: more than the screen shows.</summary>
    public const double UnseenDecay = 4, SeenMetres = 30;
    private const double DecayPerTick = 1 / (DecayHours * TicksPerHour);

    private void UpdateDecay()
    {
        var player = Player; List<Actor>? gone = null;
        foreach (var body in actors)
        {
            if (body.Alive || body.Id == PlayerId || body.Decay >= Gone || body.Pose is Hanged or Lying || Indoors(body)) continue;
            body.Decay = Math.Min(Gone, body.Decay + DecayPerTick * (Distance(body, player) > SeenMetres ? UnseenDecay : 1));
            if (body.Decay >= Gone && (IsCorpse(body) || body.HabitatId is not null)) (gone ??= []).Add(body);
        }
        // One who may yet come back stays in the world, only without a body.
        if (gone is not null) foreach (var body in gone) RemoveActor(body);
    }
    private static bool IsCorpse(Actor actor) => actor.Id.Contains("-corpse-", StringComparison.Ordinal);
}
