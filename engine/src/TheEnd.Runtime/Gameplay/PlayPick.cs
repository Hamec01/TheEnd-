using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>Whom a click on the ground means: the living by the size they are drawn, and a body with something on it before the hens that walk over it.</summary>
public static class PlayPick
{
    /// <summary>The figure drawn under a point of the ground: from above the head to just below the feet. An enemy in a fight is caught generously, whatever its size.</summary>
    public static ActorState? Figure(GameWorldState world, Func<string, string?> lookOf, double x, double z, bool hostileOnly) =>
        world.Actors.Skip(1).Where(a => a.Action != "dead" && (!hostileOnly || a.Team == "hostile") && Under(a, hostileOnly ? null : lookOf(a.CharacterId), x, z, 1))
            .MinBy(a => Far(a.X, a.Z, x, z));
    /// <summary>Whether a placed thing answers a click where it was placed. People and beasts do not: they are clicked where they are now, and the place they were set at is only ground.</summary>
    public static bool StaysPut(GameWorldState world, string placementId, string? kind) => kind != "npc" && world.Actors.All(a => a.PlacementId != placementId);
    /// <summary>The body under a point: of those that lie together, the one with something on it.</summary>
    public static ActorState? Body(GameWorldState world, double x, double z) => world.Actors.Skip(1)
        .Where(a => a.Action == "dead" && a.Gesture != GameWorld.Hanged && a.Decay is not >= GameWorld.Gone && Math.Abs(a.X - x) < .85 && z > a.Z - .8 && z < a.Z + .3)
        .OrderBy(a => HasLoot(world, a) ? 0 : 1).ThenBy(a => Far(a.X, a.Z - .25, x, z)).FirstOrDefault();
    /// <summary>The body to be searched by this click though somebody alive is near it; null when the click means the living one, or there is nothing to take.</summary>
    public static ActorState? Loot(GameWorldState world, Func<string, string?> lookOf, double x, double z)
    {
        if (Body(world, x, z) is not { } body || !HasLoot(world, body)) return null;
        foreach (var a in world.Actors.Skip(1))
        {
            if (a.Action == "dead" || lookOf(a.CharacterId) is var look && Beasts.BeastOf(look) is { } beast && Beasts.LifeOf(Beasts.KindOf(beast)).Tame) continue; // Cattle never stands between the hero and the prey.
            if (Under(a, look, x, z, .45)) return null;
        }
        return body;
    }
    private static bool HasLoot(GameWorldState world, ActorState body) => world.GroundPouches.Any(p => p.BodyId == body.Id);
    private static bool Under(ActorState a, string? look, double x, double z, double share)
    {
        double half = 1.2, tall = 2.6;
        if (Beasts.BeastOf(look) is { } beast) { var size = Beasts.SizeOf(a.Growth ?? 1, a.Leader == true); tall = (Beasts.TallOf(beast) + .15) * size; half = Math.Clamp(Beasts.TallOf(beast) * .8 * size, .4, 1.2); }
        return Math.Abs(a.X - x) < half * share && z > a.Z - tall && z < a.Z + (half < 1.2 ? .3 : .5) * (share < 1 ? .4 : 1);
    }
    private static double Far(double ax, double az, double x, double z) => (ax - x) * (ax - x) + (az - z) * (az - z);
}
