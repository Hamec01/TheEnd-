namespace TheEnd.Contracts;

public enum WorldAssetRole { Surface, Prop }
public sealed class WorldAssetDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public WorldAssetRole Role { get; init; }
    public required string File { get; init; }
    public int ImageWidth { get; init; }
    public int ImageHeight { get; init; }
    public required int[] SourceRect { get; init; }
    public required double[] Pivot { get; init; }
    public double WorldWidth { get; init; } = 3;
    public int MaterialTileSpan { get; init; } = 1;
    public PropKind PropKind { get; init; } = PropKind.Mountain;
    public double CollisionRadius { get; init; } = .65;
}
public sealed class WorldAssetCatalog
{
    public int SchemaVersion { get; init; }
    public required List<WorldAssetDefinition> Assets { get; init; }
}
