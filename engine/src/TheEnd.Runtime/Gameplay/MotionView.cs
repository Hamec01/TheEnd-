using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// What the player is shown between two steps of the rules. The rules go in steps; the screen does not. Places are drawn on the straight way
/// between the two last steps, so nothing jumps. A blow, a guard or a wound is never held back for that: they are shown from the newest step,
/// their clock carried on to this very moment. All times are seconds of one steady clock.
/// </summary>
public sealed class MotionView
{
    /// <summary>Faster than this between two steps is not walking but being put somewhere else: shown at once.</summary>
    private const double JumpSpeed = 40;
    private const int Kept = 8;
    private readonly List<(double Due, GameWorldState World)> steps = [];

    private double shownAt = double.NegativeInfinity;

    public void Clear() { steps.Clear(); shownAt = double.NegativeInfinity; }

    /// <param name="newest">The newest state of the rules.</param>
    /// <param name="due">The moment that state stands for.</param>
    /// <param name="now">The moment being drawn.</param>
    /// <param name="late">How late steps have lately come, seconds: the view waits that much longer, no more.</param>
    public GameWorldState Show(GameWorldState newest, double due, double now, double late = 0)
    {
        if (steps.Count > 0 && due < steps[^1].Due) Clear();
        if (steps.Count > 0 && due == steps[^1].Due) steps[^1] = (due, newest); // The same step after an order: the order shows at once.
        else steps.Add((due, newest));
        if (steps.Count > Kept) steps.RemoveAt(0);
        var ahead = Math.Clamp(now - due, 0, GameWorld.PartSeconds * 1.5);
        // Never back: when steps begin to come later, the picture waits a moment instead of stepping backwards.
        var at = shownAt = Math.Max(shownAt, now - GameWorld.PartSeconds - Math.Clamp(late, 0, GameWorld.TickSeconds));
        var to = steps.Count - 1;
        while (to > 0 && steps[to - 1].Due >= at) to--;
        var (after, before) = (steps[to], steps[Math.Max(0, to - 1)]);
        var span = after.Due - before.Due;
        var part = span > 0 ? Math.Clamp((at - before.Due) / span, 0, 1) : 1;
        return newest with
        {
            Actors = [.. newest.Actors.Select((actor, i) =>
            {
                var (x, z) = Between(Place(before.World.Actors, i, actor.Id), Place(after.World.Actors, i, actor.Id), (actor.X, actor.Z), part, span);
                var up = actor.Up;
                if (up is not null || Find(before.World.Actors, i, actor.Id)?.Up is not null)
                {
                    // Up and down stairs smoothly too; through a door at once, as the place itself.
                    double a = Find(before.World.Actors, i, actor.Id)?.Up ?? 0, b = Find(after.World.Actors, i, actor.Id)?.Up ?? 0; up = Math.Abs(b - a) > 1 ? b : a + (b - a) * part;
                }
                return actor with { X = x, Z = z, Up = up is > 0 ? up : null, ActionTime = actor.Action is "idle" or "dead" || actor.Stuck is not null ? actor.ActionTime : actor.ActionTime + ahead };
            })],
            Effects = newest.Effects.Count == 0 ? newest.Effects : [.. newest.Effects.Select(effect =>
            {
                var (x, z) = Between(Place(before.World.Effects, effect.Id), Place(after.World.Effects, effect.Id), (effect.X, effect.Z), part, span);
                var (from, to2) = (before.World.Effects.Find(e => e.Id == effect.Id)?.Up ?? effect.Up ?? 0, after.World.Effects.Find(e => e.Id == effect.Id)?.Up ?? effect.Up ?? 0);
                return effect with { X = x, Z = z, Up = from == 0 && to2 == 0 ? null : from + (to2 - from) * part };
            })]
        };
    }
    private static ActorState? Find(List<ActorState> actors, int index, string id) => index < actors.Count && actors[index].Id == id ? actors[index] : actors.Find(a => a.Id == id);
    private static (double X, double Z)? Place(List<ActorState> actors, int index, string id)
    {
        var found = Find(actors, index, id);
        return found is null || found.Action == "dead" ? null : (found.X, found.Z);
    }
    private static (double X, double Z)? Place(List<EffectState> effects, string id) => effects.Find(e => e.Id == id) is { } found ? (found.X, found.Z) : null;
    private static (double X, double Z) Between((double X, double Z)? from, (double X, double Z)? to, (double X, double Z) newest, double part, double span)
    {
        if (from is not { } a || to is not { } b) return newest;
        var (dx, dz) = (b.X - a.X, b.Z - a.Z);
        if (dx * dx + dz * dz > Math.Pow(JumpSpeed * Math.Max(span, GameWorld.PartSeconds), 2)) return newest;
        return (a.X + dx * part, a.Z + dz * part);
    }
}
