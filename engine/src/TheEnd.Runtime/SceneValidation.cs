using TheEnd.Contracts;

namespace TheEnd.Runtime;

public sealed record SceneProblem(string Code, string Path, string Message);

public static class SceneValidation
{
    public static IReadOnlyList<SceneProblem> Validate(WorldScene scene)
    {
        var errors = new List<SceneProblem>();
        void Error(string code, string path, string message) => errors.Add(new(code, path, message));
        if (scene.SchemaVersion != 2) Error("version", "schemaVersion", "Runtime использует версию 2; v1 загружается через миграцию.");
        if (string.IsNullOrWhiteSpace(scene.Id)) Error("required", "id", "Нужен стабильный ID карты.");
        if (string.IsNullOrWhiteSpace(scene.Name)) Error("required", "name", "Нужно название карты.");
        var dimensionsValid = scene.Width is >= 1 and <= 256 && scene.Depth is >= 1 and <= 256;
        if (!dimensionsValid) Error("dimensions", "width/depth", "Размеры должны быть от 1 до 256.");
        var terrainValid = dimensionsValid && scene.Terrain is not null && scene.Terrain.Length == scene.Width * scene.Depth;
        if (!terrainValid) Error("terrain-size", "terrain", "Нужна одна клетка поверхности на каждую координату карты.");
        var navigationValid = dimensionsValid && scene.Navigation is not null && scene.Navigation.Length == scene.Width * scene.Depth && scene.Navigation.All(Enum.IsDefined);
        if (!navigationValid) Error("navigation", "navigation", "Нужна корректная клетка проходимости на каждую координату.");
        var fineKeys = new HashSet<int>();
        var fineValid = scene.NavigationOverrides is not null;
        if (!fineValid) Error("fine-navigation", "navigationOverrides", "Нужен список точных поправок проходимости.");
        if (scene.NavigationOverrides is not null)
            foreach (var cell in scene.NavigationOverrides)
                if (cell is null || cell.X is < 0 or >= RegionRaster.Resolution || cell.Y is < 0 or >= RegionRaster.Resolution ||
                    !Enum.IsDefined(cell.Type) || cell.Type == NavigationCell.Automatic || !fineKeys.Add(cell.Y * RegionRaster.Resolution + cell.X))
                { Error("fine-navigation", "navigationOverrides", "Повторная или некорректная точная клетка проходимости."); fineValid = false; }
        if (scene.SurfaceAssets is null || !dimensionsValid || scene.SurfaceAssets.Length != scene.Width * scene.Depth)
            Error("surface-assets", "surfaceAssets", "Нужна одна визуальная ссылка на каждую клетку (null разрешён).");
        if (!Enum.IsDefined(scene.TraversalPolicy)) Error("policy", "traversalPolicy", "Неизвестный профиль движения.");
        var regionsValid = scene.Regions is not null;
        if (!regionsValid) Error("regions", "regions", "Нужен список регионов.");
        var regionIds = new HashSet<string>(StringComparer.Ordinal);
        if (scene.Regions is not null)
            for (var i = 0; i < scene.Regions.Count; i++)
            {
                var r = scene.Regions[i];
                if (r is null || string.IsNullOrWhiteSpace(r.Id) || !regionIds.Add(r.Id) || r.Cells is null ||
                    r.Type is NavigationCell.Automatic or NavigationCell.Impassable || !Enum.IsDefined(r.Type) ||
                    r.GridSize is <= 0 or > 16384 || r.Cells.Any(c => c.X < 0 || c.Y < 0 || c.X >= (r.GridSize ?? 256) || c.Y >= (r.GridSize ?? 256)))
                { Error("region", $"regions[{i}]", "Некорректный ID, тип, сетка или клетки импортированного региона."); regionsValid = false; }
            }
        if (scene.Terrain is not null)
            for (var i = 0; i < scene.Terrain.Length; i++)
                if (!Enum.IsDefined(scene.Terrain[i])) { Error("terrain-kind", $"terrain[{i}]", "Неизвестная поверхность."); terrainValid = false; }
        var propsValid = scene.Props is not null;
        if (!propsValid) Error("required", "props", "Нужен список объектов.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        if (scene.Props is not null)
            for (var i = 0; i < scene.Props.Count; i++)
            {
                var prop = scene.Props[i];
                if (prop is null) { Error("required", $"props[{i}]", "Объект не может быть null."); propsValid = false; continue; }
                if (string.IsNullOrWhiteSpace(prop.Id) || !ids.Add(prop.Id)) Error("prop-id", $"props[{i}].id", "Нужен уникальный ID объекта.");
                if (!Enum.IsDefined(prop.Kind)) Error("prop-kind", $"props[{i}].kind", "Неизвестный тип объекта.");
                if (prop.CollisionRadius is { } radius && (!double.IsFinite(radius) || radius < 0 || radius > 16))
                    Error("collision-radius", $"props[{i}].collisionRadius", "Радиус коллизии должен быть от 0 до 16.");
                if (!WorldRules.InBounds(scene, prop.Position)) Error("bounds", $"props[{i}].position", "Объект вне карты или координаты некорректны.");
            }
        if (!WorldRules.InBounds(scene, scene.Spawn)) Error("spawn-bounds", "spawn", "Точка старта вне карты.");
        else if (terrainValid && navigationValid && fineValid && regionsValid && propsValid && !WorldRules.CanStand(scene, scene.Spawn))
            Error("spawn-blocked", "spawn", "Точка старта перекрыта водой или объектом.");
        return errors;
    }

    public static void ThrowIfInvalid(WorldScene scene)
    {
        var problems = Validate(scene);
        if (problems.Count > 0) throw new InvalidDataException(string.Join(Environment.NewLine, problems.Select(p => $"{p.Path}: {p.Message}")));
    }
}
