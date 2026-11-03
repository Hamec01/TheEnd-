using System.Text.Json;
using System.Text.Json.Serialization;
using TheEnd.Contracts;

namespace TheEnd.Runtime;

public static class VillageProjects
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    { WriteIndented = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    public static readonly string[] Kinds = ["arena", "forge", "house", "well", "mine", "blacksmith", "elder", "guard", "enemy", "tree", "npc"];
    public static VillageProject Blank(string name, int width, int depth, string ground)
    {
        if (width is < 24 or > 96 || depth is < 24 or > 96 || ground is not ("grass" or "sand" or "path"))
            throw new InvalidDataException("Размер локальной сцены: 24–96 × 24–96. Поверхность: трава, песок или земля.");
        var p = new VillageProject { Name = name, Width = width, Depth = depth, Spawn = new(width / 2.0, depth / 2.0), Terrain = Enumerable.Repeat(ground, width * depth).ToArray() };
        Validate(p); return p;
    }
    public static VillageProject Create()
    {
        var p = new VillageProject { Terrain = Enumerable.Repeat("grass", 40 * 28).ToArray() };
        void Add(string id, string kind, string name, double x, double z) => p.Objects.Add(new() { Id = id, Kind = kind, Name = name, Position = new(x, z), RenderLayer = kind == "arena" ? -1 : 0, CollisionRadius = kind is "house" or "forge" ? 2.1 : kind == "tree" ? 1 : null });
        Add("arena", "arena", "Арена", 31, 11);
        Add("forge", "forge", "Кузня", 8, 17);
        Add("smith", "blacksmith", "Кузнец", 10, 19);
        Add("elder-house", "house", "Дом старика", 8, 7);
        Add("elder", "elder", "Старик", 10, 9);
        Add("well", "well", "Старый колодец", 17, 10);
        Add("mine", "mine", "Шахта", 34, 24);
        Add("guard", "guard", "Страж арены", 23, 18);
        Add("enemy-1", "enemy", "Разбойник", 24, 24);
        Add("enemy-2", "enemy", "Разбойник", 27, 25);
        p.Objects.Single(o => o.Id == "elder").QuestTargetId = "well";
        p.Objects.Single(o => o.Id == "guard").ArenaId = "arena";
        foreach (var (x, z) in new[] { (3, 3), (4, 11), (2, 22), (14, 4), (19, 3), (37, 3), (37, 20) }) Add($"tree-{x}-{z}", "tree", "Дерево", x, z);
        p.TerrainStrokes.Add(new() { Material = "path", Radius = 1.3, Points = [new(17, 5), new(16.3, 13), new(17.5, 21), new(20, 25)] });
        p.TerrainStrokes.Add(new() { Material = "path", Radius = 1, Points = [new(10, 18.5), new(17, 18), new(23, 18)] });
        return p;
    }
    public static T Copy<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, Json), Json)!;
    public static VillageProject Upgrade(VillageProject source)
    {
        Validate(source);
        var copy = Copy(source);
        if (copy.Version == 1) foreach (var floor in copy.Objects.Where(o => o.Kind == "arena")) floor.RenderLayer = -1;
        if (copy.Version < 3)
        {
            foreach (var elder in copy.Objects.Where(o => o.Kind == "elder")) elder.QuestTargetId ??= copy.Objects.Where(o => o.Kind == "well").Take(2).ToArray() is [var well] ? well.Id : null;
            foreach (var guard in copy.Objects.Where(o => o.Kind == "guard")) guard.ArenaId ??= copy.Objects.Where(o => o.Kind == "arena").Take(2).ToArray() is [var arena] ? arena.Id : null;
        }
        copy.Version = 3;
        return copy;
    }
    public static double Radius(VillagePlacement o) => o.CollisionRadius ?? (o.Kind is "house" or "forge" ? 1.3 : o.Kind is "tree" or "well" or "mine" ? .7 : 0);
    private static double SegmentDistance(WorldPoint point, WorldPoint a, WorldPoint b)
    {
        var dx = b.X - a.X; var dz = b.Z - a.Z;
        var lengthSquared = dx * dx + dz * dz;
        var t = lengthSquared == 0 ? 0 : Math.Clamp(((point.X - a.X) * dx + (point.Z - a.Z) * dz) / lengthSquared, 0, 1);
        return VillageSession.Distance(point, new(a.X + dx * t, a.Z + dz * t));
    }
    public static string MaterialAt(VillageProject p, WorldPoint point)
    {
        for (var i = p.TerrainStrokes.Count - 1; i >= 0; i--)
        {
            var stroke = p.TerrainStrokes[i];
            if (stroke.Points.Count == 1 && VillageSession.Distance(point, stroke.Points[0]) <= stroke.Radius) return stroke.Material;
            for (var j = 1; j < stroke.Points.Count; j++)
                if (SegmentDistance(point, stroke.Points[j - 1], stroke.Points[j]) <= stroke.Radius) return stroke.Material;
        }
        return p.Terrain[(int)point.Z * p.Width + (int)point.X];
    }
    public static bool InBounds(VillageProject p, WorldPoint point) => double.IsFinite(point.X) && double.IsFinite(point.Z) && point.X >= .4 && point.Z >= .4 && point.X < p.Width - .4 && point.Z < p.Depth - .4;
    public static bool Walkable(VillageProject p, WorldPoint point) => InBounds(p, point)
        && MaterialAt(p, point) != "water"
        && !p.Objects.Any(o => VillageSession.Distance(o.Position, point) < Radius(o));
    public static void Validate(VillageProject p)
    {
        bool SpritePath(string path) => path.Length is > 0 and <= 300 && path.StartsWith("/assets/", StringComparison.Ordinal) && !path.Contains("..") && (path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".webp", StringComparison.OrdinalIgnoreCase));
        if (p.NpcDefinitions is null || p.NpcDefinitions.Count > 200 || p.NpcDefinitions.Any(n => n is null || string.IsNullOrWhiteSpace(n.Id) || n.Id.Length > 120 || string.IsNullOrWhiteSpace(n.Name) || n.Name.Length > 80 || n.Description is null || n.Description.Length > 8000 || n.SpriteRightUrl is null || !SpritePath(n.SpriteRightUrl) || n.SpriteLeftUrl is null || !SpritePath(n.SpriteLeftUrl) || n.UpdatedAt is null || n.UpdatedAt.Length > 80) || p.NpcDefinitions.Select(n => n.Id).Distinct().Count() != p.NpcDefinitions.Count)
            throw new InvalidDataException("Проверьте снимок NPC из админки: ID, имя и локальные спрайты RIGHT/LEFT.");
        if (p.Version is not (1 or 2 or 3) || p.Width is < 24 or > 96 || p.Depth is < 24 or > 96 || string.IsNullOrWhiteSpace(p.Name) || p.Name.Length > 100)
            throw new InvalidDataException("Нужны версия 1/2/3, имя и карта 24–96 × 24–96.");
        if (p.Terrain is null || p.Terrain.Length != p.Width * p.Depth || p.Terrain.Any(t => t is not ("grass" or "path" or "sand" or "water")))
            throw new InvalidDataException("Неверный слой поверхности.");
        if (p.TerrainStrokes is null || p.TerrainStrokes.Count > 300 || p.TerrainStrokes.Any(s => s is null || s.Material is not ("grass" or "path" or "sand" or "water") || !double.IsFinite(s.Radius) || s.Radius is < .15 or > 4 || s.Points is null || s.Points.Count is < 1 or > 2000 || s.Points.Any(point => !InBounds(p, point))) || p.TerrainStrokes.Sum(s => s.Points.Count) > 12000)
            throw new InvalidDataException("Проверьте свободные штрихи поверхности: до 300 штрихов/12000 точек, радиус .15–4.");
        if (p.Objects is null || p.Objects.Count > 200 || p.Objects.Any(o => o is null || string.IsNullOrWhiteSpace(o.Id) || o.Id.Length > 80 || string.IsNullOrWhiteSpace(o.Name) || o.Name.Length > 80 || !Kinds.Contains(o.Kind) || !InBounds(p, o.Position)) || p.Objects.Select(o => o.Id).Distinct().Count() != p.Objects.Count)
            throw new InvalidDataException("Проверьте ID, типы и координаты объектов (до 200).");
        foreach (var o in p.Objects)
            if (!double.IsFinite(o.Scale) || o.Scale is < .25 or > 4 || !double.IsFinite(o.Rotation) || o.Rotation is < -360 or > 360 || o.RenderLayer is < -10 or > 10 || (o.CollisionRadius is { } radius && (!double.IsFinite(radius) || radius is < 0 or > 6)))
                throw new InvalidDataException($"{o.Name}: масштаб .25–4, поворот ±360°, слой ±10, радиус коллизии 0–6.");
            else if (o.Kind is "npc" or "elder" or "blacksmith" or "guard" or "enemy" or "arena" && o.CollisionRadius is > 0)
                throw new InvalidDataException($"{o.Name}: статический радиус предназначен для окружения; персонажи и арена используют игровые формы.");
        foreach (var o in p.Objects)
            if (o.Dialogue?.Length > 2000 || o.QuestTargetId?.Length > 80 || o.ArenaId?.Length > 80 || o.NpcId?.Length > 120 || o.Appearance is not (null or "hero" or "elder" or "guard" or "enemy"))
                throw new InvalidDataException($"{o.Name}: неверные параметры NPC.");
    }
    public static string[] PlayIssues(VillageProject project)
    {
        try { ValidatePlayable(project); return []; }
        catch (InvalidDataException e) { return [e.Message]; }
    }
    public static void ValidatePlayable(VillageProject p)
    {
        Validate(p);
        VillageContentRules.Validate(p);
        // The first quest is still the well-sword scenario; do not silently share one quest among several givers.
        if (p.Objects.Count(o => o.Kind == "elder") > 1) throw new InvalidDataException("В этом прототипе доступен один квест «Меч из колодца». Оставьте одного квестодателя; остальные NPC могут быть собеседниками.");
        foreach (var o in p.Objects)
        {
            if (!string.IsNullOrEmpty(o.NpcId) && (!p.NpcDefinitions.Any(n => n.Id == o.NpcId && n.Name == o.Name) || o.Kind is not ("npc" or "elder" or "guard" or "blacksmith" or "enemy")))
                throw new InvalidDataException($"{o.Name}: обновите привязку NPC из админки перед запуском.");
            if (o.Kind == "elder" && !p.Objects.Any(target => target.Id == o.QuestTargetId && target.Kind == "well"))
                throw new InvalidDataException($"{o.Name}: назначьте колодец в разделе NPC → Цель квеста.");
            if (o.Kind == "guard" && !p.Objects.Any(target => target.Id == o.ArenaId && target.Kind == "arena"))
                throw new InvalidDataException($"{o.Name}: назначьте площадку в разделе NPC → Арена.");
        }
        if (!Walkable(p, p.Spawn)) throw new InvalidDataException("Точка старта непроходима. Переместите её инструментом «Старт игрока».");
        foreach (var o in p.Objects.Where(o => o.Kind is "npc" or "elder" or "guard" or "blacksmith" or "enemy"))
            if (MaterialAt(p, o.Position) == "water" || p.Objects.Any(other => other.Id != o.Id && VillageSession.Distance(other.Position, o.Position) < Radius(other))) throw new InvalidDataException($"{o.Name}: персонаж стоит на препятствии.");
        foreach (var arenaObject in p.Objects.Where(o => o.Kind == "arena"))
        {
        var arena = arenaObject.Position;
        var extent = 8.5 * arenaObject.Scale;
        if (arena.X < extent || arena.Z < extent || arena.X > p.Width - extent || arena.Z > p.Depth - extent)
            throw new InvalidDataException("Арена с её текущим масштабом/поворотом должна помещаться в границах карты.");
        // Keep a usable fighting floor even when an author moves or paints the arena.
        var angle = arenaObject.Rotation * Math.PI / 180;
        for (double z = -5.5; z <= 5.5; z += .5)
            for (double x = -5.5; x <= 5.5; x += .5)
                if (!Walkable(p, new(arena.X + (x * Math.Cos(angle) - z * Math.Sin(angle)) * arenaObject.Scale, arena.Z + (x * Math.Sin(angle) + z * Math.Cos(angle)) * arenaObject.Scale))) throw new InvalidDataException("Площадка арены должна быть свободна от воды и препятствий.");
        }
    }
}
