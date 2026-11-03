using TheEnd.Contracts;

namespace TheEnd.Runtime;

public static class WorldRules
{
    public static bool InBounds(WorldScene scene, WorldPoint p) =>
        double.IsFinite(p.X) && double.IsFinite(p.Z) &&
        p.X >= 0 && p.Z >= 0 && p.X < scene.Width && p.Z < scene.Depth;

    public static bool CanStand(WorldScene scene, WorldPoint p, WorldNavigation? navigation = null)
    {
        if (!InBounds(scene, p)) return false;
        if (!(navigation ?? new WorldNavigation(scene)).At(p).Passable) return false;
        return !scene.Props.Any(prop =>
        {
            var radius = prop.CollisionRadius ?? (prop.Kind switch { PropKind.Mountain => .65, PropKind.Tree => .28, _ => .3 });
            return Math.Pow(p.X - prop.Position.X, 2) + Math.Pow(p.Z - prop.Position.Z, 2) < radius * radius;
        });
    }
}

public sealed class WorldRuntime
{
    public WorldScene Scene { get; }
    public WorldPoint Player { get; private set; }
    private readonly WorldNavigation navigation;
    public TravelSurface CurrentSurface => navigation.At(Player);
    public double TravelStaminaCost { get; private set; }

    public WorldRuntime(WorldScene scene)
    {
        SceneValidation.ThrowIfInvalid(scene);
        Scene = scene;
        navigation = new(scene);
        Player = scene.Spawn;
    }

    public void Move(double x, double z, double seconds)
    {
        if (!double.IsFinite(x) || !double.IsFinite(z) || !double.IsFinite(seconds) || seconds <= 0) return;
        var length = Math.Sqrt(x * x + z * z);
        if (length == 0 || !double.IsFinite(length)) return;
        var distance = Math.Min(seconds, .1) * 4 * CurrentSurface.SpeedMultiplier;
        // Small steps prevent crossing thin blocked regions between frames.
        var maxStep = Scene.Regions.Count > 0 || Scene.NavigationOverrides.Count > 0 ? Math.Min(.05, Math.Min(Scene.Width, Scene.Depth) / 1024.0 * .45) : .05;
        var steps = (int)Math.Ceiling(distance / maxStep);
        for (var i = 0; i < steps; i++)
        {
            var previous = Player;
            var multiplier = CurrentSurface.StaminaCostMultiplier;
            var nextX = Player with { X = Player.X + x / length * distance / steps };
            if (WorldRules.CanStand(Scene, nextX, navigation)) Player = nextX;
            var nextZ = Player with { Z = Player.Z + z / length * distance / steps };
            if (WorldRules.CanStand(Scene, nextZ, navigation)) Player = nextZ;
            TravelStaminaCost += Math.Sqrt(Math.Pow(Player.X - previous.X, 2) + Math.Pow(Player.Z - previous.Z, 2)) * multiplier;
        }
    }
}
