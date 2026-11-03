using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;
using TheEnd.Contracts;

namespace TheEnd.Runtime;

public sealed class WorldAssetLibrary
{
    public string Root { get; }
    public IReadOnlyDictionary<string, WorldAssetDefinition> Assets { get; }
    public WorldAssetLibrary(string root)
    {
        Root = Path.GetFullPath(root);
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, false) } };
        var catalog = JsonSerializer.Deserialize<WorldAssetCatalog>(File.ReadAllText(Path.Combine(Root, "catalog.json")), options) ?? throw new InvalidDataException("Пустой каталог ассетов.");
        if (catalog.SchemaVersion != 1 || catalog.Assets is null) throw new InvalidDataException("Неподдерживаемый каталог ассетов.");
        var assets = new Dictionary<string, WorldAssetDefinition>(StringComparer.Ordinal);
        Span<byte> header = stackalloc byte[24];
        foreach (var a in catalog.Assets)
        {
            if (a is null || string.IsNullOrWhiteSpace(a.Id) || string.IsNullOrWhiteSpace(a.Name) || !assets.TryAdd(a.Id, a)) throw new InvalidDataException("Нет или повторяется ID ассета.");
            if (!Enum.IsDefined(a.Role) || !Enum.IsDefined(a.PropKind) || a.MaterialTileSpan is < 1 or > 16 || a.SourceRect is not { Length: 4 } || a.Pivot is not { Length: 2 } ||
                a.SourceRect[0] < 0 || a.SourceRect[1] < 0 || a.SourceRect[2] <= 0 || a.SourceRect[3] <= 0 ||
                (long)a.SourceRect[0] + a.SourceRect[2] > a.ImageWidth || (long)a.SourceRect[1] + a.SourceRect[3] > a.ImageHeight ||
                a.Pivot.Any(v => !double.IsFinite(v)) || a.WorldWidth <= 0 || a.WorldWidth > 32 || !double.IsFinite(a.WorldWidth) ||
                !double.IsFinite(a.CollisionRadius) || a.CollisionRadius < 0 || a.CollisionRadius > 16)
                throw new InvalidDataException("Некорректная геометрия ассета " + a.Id);
            using var stream = System.IO.File.OpenRead(ResolveFile(a));
            stream.ReadExactly(header);
            if (!header[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) ||
                BinaryPrimitives.ReadUInt32BigEndian(header[16..20]) != a.ImageWidth || BinaryPrimitives.ReadUInt32BigEndian(header[20..24]) != a.ImageHeight)
                throw new InvalidDataException("Размер или формат PNG не совпадает с каталогом: " + a.Id);
        }
        Assets = assets;
    }
    public string ResolveFile(WorldAssetDefinition asset)
    {
        if (string.IsNullOrWhiteSpace(asset.File) || Path.IsPathRooted(asset.File)) throw new InvalidDataException("Нужен относительный путь ассета.");
        var full = Path.GetFullPath(Path.Combine(Root, asset.File));
        if (!full.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Ассет ссылается за пределы пакета.");
        return full;
    }
    public IReadOnlyList<SceneProblem> ValidateReferences(WorldScene scene)
    {
        var errors = new List<SceneProblem>();
        void Validate(string? id, WorldAssetRole role, string path)
        {
            if (id is not null && (!Assets.TryGetValue(id, out var a) || a.Role != role)) errors.Add(new("visual-asset", path, "Нет ассета нужного типа: " + id));
        }
        for (var i = 0; i < scene.SurfaceAssets.Length; i++) Validate(scene.SurfaceAssets[i], WorldAssetRole.Surface, $"surfaceAssets[{i}]");
        foreach (var prop in scene.Props) Validate(prop.VisualAssetId, WorldAssetRole.Prop, $"props/{prop.Id}/visualAssetId");
        return errors;
    }
}

public static class WorldPainting
{
    /// <summary>Square stroke at source resolution; erase reveals original imported regions.</summary>
    public static void PaintNavigation(WorldScene scene, int x, int y, int size, NavigationCell type)
    {
        if (!Enum.IsDefined(type) || size is < 1 or > 128) throw new ArgumentOutOfRangeException(nameof(type));
        var cells = scene.NavigationOverrides.ToDictionary(c => c.Y * RegionRaster.Resolution + c.X);
        var radius = size / 2;
        for (var oy = -radius; oy <= radius; oy++)
            for (var ox = -radius; ox <= radius; ox++)
            {
                var cx = x + ox; var cy = y + oy;
                if (cx is < 0 or >= RegionRaster.Resolution || cy is < 0 or >= RegionRaster.Resolution) continue;
                var key = cy * RegionRaster.Resolution + cx;
                if (type == NavigationCell.Automatic) cells.Remove(key);
                else cells[key] = new() { X = cx, Y = cy, Type = type };
            }
        scene.NavigationOverrides = cells.OrderBy(c => c.Key).Select(c => c.Value).ToList();
    }
    public static void PaintAsset(WorldScene scene, WorldAssetDefinition asset, int x, int z, bool blocksMovement = true)
    {
        if (x < 0 || z < 0 || x >= scene.Width || z >= scene.Depth) throw new ArgumentOutOfRangeException(nameof(x));
        if (asset.Role == WorldAssetRole.Surface) scene.SurfaceAssets[z * scene.Width + x] = asset.Id;
        else
        {
            var previous = scene.Props.FirstOrDefault(p => (int)p.Position.X == x && (int)p.Position.Z == z);
            scene.Props.RemoveAll(p => (int)p.Position.X == x && (int)p.Position.Z == z);
            scene.Props.Add(new() { Id = previous?.Id ?? Guid.NewGuid().ToString("N"), Position = new(x + .5, z + .5), Kind = asset.PropKind, VisualAssetId = asset.Id, CollisionRadius = blocksMovement ? asset.CollisionRadius : 0 });
        }
    }
}
