using System.Text.Json;
using System.Text.Json.Serialization;

namespace TheEnd.Contracts;

public enum NavigationCell { Automatic, Walkable, Blocked, Water, Swamp, Sand, Road, Danger, Trigger, Impassable }
public enum TraversalPolicy { PlayerLegacy, WorldSimulationLegacy }
public sealed class NavigationOverride
{
    [JsonRequired] public int X { get; init; }
    [JsonRequired] public int Y { get; init; }
    [JsonRequired] public NavigationCell Type { get; set; }
}
public readonly record struct RegionCell([property: JsonRequired] int X, [property: JsonRequired] int Y);

public sealed class PaintedRegion
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public NavigationCell Type { get; init; }
    public int? GridSize { get; init; }
    public required List<RegionCell> Cells { get; init; }
}

public sealed class LegacyMapArchive
{
    public required string SourceName { get; init; }
    public required JsonElement WorldMap { get; init; }
}
