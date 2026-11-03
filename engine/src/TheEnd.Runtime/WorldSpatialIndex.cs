using TheEnd.Contracts;

namespace TheEnd.Runtime;

/// <summary>Domain-thread owned index. Work follows occupied chunks, not total map area.</summary>
public sealed class WorldSpatialIndex
{
    public double ChunkSize { get; }
    private readonly Dictionary<string, WorldPoint> positions = new(StringComparer.Ordinal);
    private readonly Dictionary<WorldChunkKey, HashSet<string>> buckets = new();
    public int Count => positions.Count;
    public int OccupiedChunks => buckets.Count;
    public WorldSpatialIndex(double chunkSize = 32)
    {
        if (!double.IsFinite(chunkSize) || chunkSize <= 0) throw new ArgumentOutOfRangeException(nameof(chunkSize));
        ChunkSize = chunkSize;
    }
    public WorldPoint Position(string id) => positions[id];
    public void Upsert(string id, WorldPoint point)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Нужен ID сущности.", nameof(id));
        var key = WorldChunkKey.At(point, ChunkSize);
        if (positions.TryGetValue(id, out var previous) && WorldChunkKey.At(previous, ChunkSize) != key) RemoveFromBucket(id, previous);
        positions[id] = point;
        if (!buckets.TryGetValue(key, out var bucket)) buckets[key] = bucket = new(StringComparer.Ordinal);
        bucket.Add(id);
    }
    public bool Remove(string id)
    {
        if (!positions.Remove(id, out var previous)) return false;
        RemoveFromBucket(id, previous); return true;
    }
    private void RemoveFromBucket(string id, WorldPoint previous)
    {
        var key = WorldChunkKey.At(previous, ChunkSize);
        var bucket = buckets[key]; bucket.Remove(id); if (bucket.Count == 0) buckets.Remove(key);
    }
    public IReadOnlyList<string> Query(WorldPoint center, double radius)
    {
        if (!double.IsFinite(radius) || radius < 0) throw new ArgumentOutOfRangeException(nameof(radius));
        var min = WorldChunkKey.At(new(center.X - radius, center.Z - radius), ChunkSize);
        var max = WorldChunkKey.At(new(center.X + radius, center.Z + radius), ChunkSize);
        var result = new List<string>();
        void Visit(WorldChunkKey key)
        {
            if (!buckets.TryGetValue(key, out var ids)) return;
            foreach (var id in ids)
            {
                var p = positions[id];
                if (Math.Sqrt(Math.Pow(p.X - center.X, 2) + Math.Pow(p.Z - center.Z, 2)) <= radius) result.Add(id);
            }
        }
        var area = ((double)max.X - min.X + 1) * ((double)max.Z - min.Z + 1);
        if (area > buckets.Count)
        {
            foreach (var key in buckets.Keys)
                if (key.X >= min.X && key.X <= max.X && key.Z >= min.Z && key.Z <= max.Z) Visit(key);
        }
        else
            for (var z = (long)min.Z; z <= max.Z; z++)
                for (var x = (long)min.X; x <= max.X; x++) Visit(new((int)x, (int)z));
        result.Sort(StringComparer.Ordinal); return result;
    }
}
