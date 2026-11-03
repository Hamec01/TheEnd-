using System.Text.Json.Serialization;

namespace TheEnd.Contracts;

public enum TerrainKind { Grass, Sand, Sea, River }
public enum PropKind { Tree, Mountain, Rock }
public readonly record struct WorldPoint([property: JsonRequired] double X, [property: JsonRequired] double Z);

public sealed class WorldProp
{
    public required string Id { get; init; }
    [JsonRequired] public PropKind Kind { get; init; }
    [JsonRequired] public WorldPoint Position { get; init; }
    public string? VisualAssetId { get; set; }
    public double? CollisionRadius { get; set; }
}

/// <summary>X/Z ground plane, one world unit per tile, row-major layers.</summary>
public sealed class WorldScene
{
    [JsonRequired] public int SchemaVersion { get; set; } = 2;
    public required string Id { get; init; }
    public required string Name { get; set; }
    [JsonRequired] public int Width { get; init; }
    [JsonRequired] public int Depth { get; init; }
    public required TerrainKind[] Terrain { get; init; }
    public required List<WorldProp> Props { get; init; }
    [JsonRequired] public WorldPoint Spawn { get; set; }
    public NavigationCell[] Navigation { get; set; } = [];
    public string?[] SurfaceAssets { get; set; } = [];
    public List<PaintedRegion> Regions { get; set; } = [];
    public List<NavigationOverride> NavigationOverrides { get; set; } = [];
    public TraversalPolicy TraversalPolicy { get; set; } = TraversalPolicy.PlayerLegacy;
    public LegacyMapArchive? LegacyArchive { get; set; }
}
