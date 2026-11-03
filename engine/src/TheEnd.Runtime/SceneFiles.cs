using System.Text.Json;
using System.Text.Json.Serialization;
using TheEnd.Contracts;

namespace TheEnd.Runtime;

public static class SceneFiles
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    public static string Serialize(WorldScene scene) => JsonSerializer.Serialize(scene, Options);
    public static WorldScene Copy(WorldScene scene) => JsonSerializer.Deserialize<WorldScene>(Serialize(scene), Options)!;
    public static WorldScene Deserialize(string json)
    {
        using var source = JsonDocument.Parse(json);
        if (source.RootElement.ValueKind != JsonValueKind.Object || !source.RootElement.TryGetProperty("schemaVersion", out var v) || !v.TryGetInt32(out var version))
            throw new InvalidDataException("Нужна версия формата карты.");
        if (version is not (1 or 2)) throw new InvalidDataException($"Неподдерживаемая версия карты: {version}.");
        var scene = JsonSerializer.Deserialize<WorldScene>(json, Options) ?? throw new InvalidDataException("Пустая сцена.");
        if (version == 1)
        {
            // V1 had no navigation/asset layers. Never overwrite the source file.
            scene.SchemaVersion = 2;
            if (scene.Width is >= 1 and <= 256 && scene.Depth is >= 1 and <= 256)
            {
                scene.Navigation = new NavigationCell[scene.Width * scene.Depth];
                scene.SurfaceAssets = new string?[scene.Width * scene.Depth];
            }
        }
        SceneValidation.ThrowIfInvalid(scene);
        return scene;
    }
    public static WorldScene Load(string path) => Deserialize(File.ReadAllText(path));
    public static void Save(string path, WorldScene scene)
    {
        SceneValidation.ThrowIfInvalid(scene);
        var fullPath = Path.GetFullPath(path);
        var temporary = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, Serialize(scene));
            File.Move(temporary, fullPath, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    public static WorldScene CreateDemo()
    {
        const int width = 32, depth = 24;
        var terrain = new TerrainKind[width * depth];
        for (var z = 0; z < depth; z++)
            for (var x = 0; x < width; x++)
                terrain[z * width + x] = x < 4 ? TerrainKind.Sea : x < 6 ? TerrainKind.Sand :
                    x == 19 && z is not (>= 10 and <= 12) ? TerrainKind.River : TerrainKind.Grass;
        var props = new List<WorldProp>();
        for (var z = 3; z < 20; z += 3)
            for (var x = 9; x < 15; x += 2)
                props.Add(new() { Id = $"tree-{x}-{z}", Kind = PropKind.Tree, Position = new(x + .5, z + .5) });
        for (var x = 24; x < 29; x += 2)
            props.Add(new() { Id = $"mountain-{x}", Kind = PropKind.Mountain, Position = new(x + .5, 5.5) });
        return new() { Id = "first-world", Name = "Первый мир THE END", Width = width, Depth = depth, Terrain = terrain, Props = props, Spawn = new(7.5, 12.5), Navigation = new NavigationCell[width * depth], SurfaceAssets = new string?[width * depth] };
    }

    public static WorldScene CreateEmpty() => new()
    {
        Id = Guid.NewGuid().ToString("N"), Name = "Новый мир", Width = 32, Depth = 24,
        Terrain = new TerrainKind[32 * 24], Props = [], Spawn = new(16.5, 12.5), Navigation = new NavigationCell[32 * 24], SurfaceAssets = new string?[32 * 24]
    };
}
