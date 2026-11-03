namespace TheEnd.Contracts;

public readonly record struct WorldChunkKey(int X, int Z)
{
    public static WorldChunkKey At(WorldPoint point, double chunkSize)
    {
        if (!double.IsFinite(chunkSize) || chunkSize <= 0 || !double.IsFinite(point.X) || !double.IsFinite(point.Z)) throw new ArgumentOutOfRangeException(nameof(point));
        var x = Math.Floor(point.X / chunkSize); var z = Math.Floor(point.Z / chunkSize);
        if (x < int.MinValue || x > int.MaxValue || z < int.MinValue || z > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(point));
        return new((int)x, (int)z);
    }
}

public enum SimulationTier { Active, Nearby, Distant, Paused }
public sealed record SimulationTicket(string EntityId, SimulationTier Tier, double ElapsedSeconds);
