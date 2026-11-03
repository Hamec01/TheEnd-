using TheEnd.Contracts;

namespace TheEnd.Runtime;

public readonly record struct TravelSurface(NavigationCell Type, bool Passable, double SpeedMultiplier, double StaminaCostMultiplier, double PathCost);

public static class TraversalRules
{
    public static TravelSurface Resolve(NavigationCell type, TraversalPolicy policy = TraversalPolicy.PlayerLegacy)
    {
        var blocked = type is NavigationCell.Water or NavigationCell.Impassable || policy == TraversalPolicy.WorldSimulationLegacy && type == NavigationCell.Blocked;
        var speed = type switch { NavigationCell.Blocked => .4, NavigationCell.Swamp => .55, NavigationCell.Sand => .72, _ => 1 };
        var stamina = type switch { NavigationCell.Blocked => 2.6, NavigationCell.Swamp => 1.55, NavigationCell.Sand => 1.25, NavigationCell.Danger => 1.15, _ => 1 };
        var cost = type switch { NavigationCell.Road => .85, NavigationCell.Danger => 1.15, NavigationCell.Sand => 1.25, NavigationCell.Swamp => 1.55, _ => 1 };
        return new(type, !blocked, speed, stamina, cost);
    }
}

/// <summary>Port of the frontend's 256/1024 painted-cell expansion; later regions win.</summary>
public sealed class RegionRaster
{
    public const int Resolution = 1024;
    private readonly NavigationCell[] cells = new NavigationCell[Resolution * Resolution];
    private static int Clamp(int n) => Math.Clamp(n, 0, Resolution - 1);
    public RegionRaster(IEnumerable<PaintedRegion> regions)
    {
        foreach (var region in regions)
        {
            var gridSize = region.GridSize ?? 256;
            var scale = (double)Resolution / gridSize;
            foreach (var cell in region.Cells)
            {
                var x = (int)Math.Floor(cell.X * scale); var z = (int)Math.Floor(cell.Y * scale);
                var span = scale > 1 ? Math.Max(1, (int)Math.Ceiling(scale)) : 1;
                for (var oz = 0; oz < span; oz++)
                    for (var ox = 0; ox < span; ox++) cells[Clamp(z + oz) * Resolution + Clamp(x + ox)] = region.Type;
            }
        }
    }
    public NavigationCell AtNormalized(double x, double z) => cells[Clamp((int)Math.Floor(z * Resolution)) * Resolution + Clamp((int)Math.Floor(x * Resolution))];
}

public sealed class WorldNavigation
{
    private readonly WorldScene scene;
    private readonly RegionRaster? regions;
    private readonly Dictionary<int, NavigationCell> overrides;
    public WorldNavigation(WorldScene scene)
    {
        this.scene = scene;
        overrides = scene.NavigationOverrides.ToDictionary(c => c.Y * RegionRaster.Resolution + c.X, c => c.Type);
        if (scene.Regions.Count > 0) regions = new(scene.Regions);
    }
    public TravelSurface At(WorldPoint point)
    {
        if (!WorldRules.InBounds(scene, point)) return TraversalRules.Resolve(NavigationCell.Impassable, scene.TraversalPolicy);
        var index = (int)point.Z * scene.Width + (int)point.X;
        var fineX = Math.Clamp((int)Math.Floor(point.X / scene.Width * RegionRaster.Resolution), 0, RegionRaster.Resolution - 1);
        var fineZ = Math.Clamp((int)Math.Floor(point.Z / scene.Depth * RegionRaster.Resolution), 0, RegionRaster.Resolution - 1);
        var type = overrides.GetValueOrDefault(fineZ * RegionRaster.Resolution + fineX, NavigationCell.Automatic);
        if (type == NavigationCell.Automatic) type = scene.Navigation[index];
        if (type == NavigationCell.Automatic) type = regions?.AtNormalized(point.X / scene.Width, point.Z / scene.Depth) ?? NavigationCell.Automatic;
        if (type == NavigationCell.Automatic) type = scene.Terrain[index] switch
        {
            TerrainKind.Sea or TerrainKind.River => NavigationCell.Water,
            TerrainKind.Sand => NavigationCell.Sand,
            _ => NavigationCell.Walkable
        };
        return TraversalRules.Resolve(type, scene.TraversalPolicy);
    }
}
