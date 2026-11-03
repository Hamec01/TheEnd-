using System.Text.Json;
using TheEnd.Contracts;

namespace TheEnd.Runtime;

public static class LegacyMapImport
{
    public static WorldScene Read(string json, string sourceName)
    {
        using var source = JsonDocument.Parse(json);
        var map = source.RootElement;
        // Accept editor export, content export, or the nested backend snapshot.
        while (map.ValueKind == JsonValueKind.Object && map.TryGetProperty("content", out var content)) map = content;
        if (map.ValueKind == JsonValueKind.Object && map.TryGetProperty("worldMap", out var worldMap)) map = worldMap;
        if (map.ValueKind != JsonValueKind.Object || !map.TryGetProperty("regions", out var regions) || regions.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("В файле не найден worldMap с массивом regions.");
        var scene = SceneFiles.CreateEmpty();
        scene.Name = "Импорт · " + Path.GetFileName(sourceName);
        scene.LegacyArchive = new() { SourceName = Path.GetFileName(sourceName), WorldMap = map.Clone() };
        foreach (var r in regions.EnumerateArray())
        {
            var typeName = r.GetProperty("type").GetString();
            if (!Enum.TryParse<NavigationCell>(typeName, true, out var type) || !Enum.IsDefined(type) || type is NavigationCell.Automatic or NavigationCell.Impassable)
                throw new InvalidDataException("Неизвестный старый тип региона: " + typeName);
            var id = r.GetProperty("id").GetString() ?? throw new InvalidDataException("Нет ID региона.");
            scene.Regions.Add(new()
            {
                Id = id, Name = r.TryGetProperty("name", out var name) ? name.GetString() ?? id : id,
                Type = type, GridSize = r.TryGetProperty("gridSize", out var size) && size.ValueKind != JsonValueKind.Null ? size.GetInt32() : null,
                Cells = r.GetProperty("cells").EnumerateArray().Select(c => new RegionCell(c.GetProperty("x").GetInt32(), c.GetProperty("y").GetInt32())).ToList()
            });
        }
        // Check structural errors before compiling an untrusted region grid.
        var errors = SceneValidation.Validate(scene).Where(p => p.Code != "spawn-blocked").ToArray();
        if (errors.Length > 0) throw new InvalidDataException(string.Join("\n", errors.Select(p => p.Message)));
        var navigation = new WorldNavigation(scene);
        if (!WorldRules.CanStand(scene, scene.Spawn, navigation))
        {
            var found = false;
            for (var z = 0; z < scene.Depth && !found; z++)
                for (var x = 0; x < scene.Width && !found; x++)
                    if (WorldRules.CanStand(scene, new(x + .5, z + .5), navigation)) { scene.Spawn = new(x + .5, z + .5); found = true; }
            if (!found) throw new InvalidDataException("Не найдена свободная точка старта; импорт не применён.");
        }
        SceneValidation.ThrowIfInvalid(scene);
        return scene;
    }
}
