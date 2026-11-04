using TheEnd.Contracts;

namespace TheEnd.Runtime;

/// <summary>Static things by chunk, so a query costs what is nearby, not what is on the map. An item spanning a border sits in every chunk it touches.</summary>
public sealed class ChunkGrid<T>(double chunkSize)
{
    private readonly Dictionary<WorldChunkKey, List<T>> buckets = [];

    public void Add(T item, double x, double z, double radius)
    {
        foreach (var key in Keys(x, z, radius))
        {
            if (!buckets.TryGetValue(key, out var bucket)) buckets[key] = bucket = [];
            bucket.Add(item);
        }
    }

    /// <summary>Everything that may reach the given circle. An item spanning several chunks can come more than once.</summary>
    public IEnumerable<T> Near(double x, double z, double radius)
    {
        foreach (var key in Keys(x, z, radius))
            if (buckets.TryGetValue(key, out var bucket))
                foreach (var item in bucket) yield return item;
    }

    private IEnumerable<WorldChunkKey> Keys(double x, double z, double radius)
    {
        var min = WorldChunkKey.At(new(x - radius, z - radius), chunkSize);
        var max = WorldChunkKey.At(new(x + radius, z + radius), chunkSize);
        for (var cz = min.Z; cz <= max.Z; cz++)
            for (var cx = min.X; cx <= max.X; cx++) yield return new(cx, cz);
    }
}
