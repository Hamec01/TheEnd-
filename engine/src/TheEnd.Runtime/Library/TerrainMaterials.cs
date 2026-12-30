using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>
/// A ground the terrain brush paints. <see cref="Kind"/>: "paint" is drawn with its texture, "mask" (walkable, blocked,
/// danger) only changes the rules and shows as a tint in the editor, "erase" cuts strokes below,
/// "forest" and "mountain" grow things over the ground (<see cref="TerrainCovers"/>), "cover_erase" clears those, "height" moves the land up or down (<see cref="Relief"/>),
/// "pass" cuts a way through mountains, forests and cliffs (<see cref="PassKit"/>), "mist" lays fog over the land (<see cref="MistField"/>), "climb" sets stairs or a ramp on a cliff with a click (<see cref="ClimbKit"/>).
/// <see cref="Tile"/> is the terrain pack tile the texture comes from; <see cref="Recipe"/> changes it so a ground the pack
/// does not have (snow, mud, swamp, road) keeps the pack's painted style. The colours are the fallback without the pack.
/// </summary>
public sealed record TerrainMaterial(string Id, string Name, string Kind, string Passability, double? Speed, string? Tile, string? Recipe,
    (byte R, byte G, byte B) Dark, (byte R, byte G, byte B) Base, (byte R, byte G, byte B) Light, double TileMeters = 4, bool Water = false, int? Danger = null)
{
    /// <summary>A forest or mountain brush (or the one that clears them): it lies over the ground and does not change it.</summary>
    public bool IsCover => Kind is "forest" or "mountain" or "cover_erase";
    /// <summary>A height brush (raise, lower, flatten, smooth): it moves the land up or down and changes neither the ground nor the forests.</summary>
    public bool IsHeight => Kind == "height";
    /// <summary>Whatever lies over the ground and leaves the ground itself as it is.</summary>
    public bool Overlays => IsCover || IsHeight || Kind is "pass" or "mist" or "climb";
}

/// <summary>Every ground of the terrain brush, its rules (passability, speed) and where its look comes from. One source for the panel, the map and Play.</summary>
public static class TerrainMaterials
{
    public const string TerrainPack = "terrain-pack-v1";
    /// <summary>Metres across one of the grounds of Tel'faren: 1024 pixels drawn at 48 a metre, without a seam.</summary>
    private const double OwnTile = 1024 / 48.0;
    /// <summary>The grounds shipped with the engine, one picture each: a tile named "pack/picture".</summary>
    public static IEnumerable<(string Tile, string File)> OwnTiles => All.Where(m => m.Tile?.Contains('/') == true).SelectMany(m => Variants(m.Tile!).Prepend(m.Tile!)).Concat(MountainKit.Grounds.SelectMany(m => Variants(m.Tile!))).Distinct().Select(tile => (tile, Path.Combine([AppContext.BaseDirectory, "asset-packs", .. (tile + ".png").Split('/')])));
    private const string VariantPack = "telfaren-variants-v1";
    private static readonly HashSet<string> Varied = ["ground_basalt", "ground_bone_sand", "ground_desert_dusk", "ground_red_clay", "ground_salt", "ground_rock_ash", "ground_rock_red", "ground_rock_sand", "sand_ground_base", "sand_ground_high"];
    /// <summary>Other drawings of the same ground: the same colours and the same edges, other details inside. The map takes them in turn, so a desert does not repeat itself.</summary>
    public static IEnumerable<string> Variants(string tile) => tile[(tile.LastIndexOf('/') + 1)..] is var picture && Varied.Contains(picture) ? [$"{VariantPack}/{picture}_v2", $"{VariantPack}/{picture}_v3"] : [];

    /// <summary>Land for crops: a village near it ploughs and sows it (GameWorld.Fields).</summary>
    public const string Field = "field";
    /// <summary>Nothing wild grows here: roads and fields.</summary>
    public static bool Kept(string? id) => id is "road" or Field;

    public static readonly IReadOnlyList<TerrainMaterial> All =
    [
        new("grass", "Трава", "paint", "walkable", null, "terrain_v1_meadow_short", null, (52, 84, 38), (98, 132, 58), (150, 170, 74)),
        new("meadow", "Луг", "paint", "walkable", null, "terrain_v1_meadow_lush", null, (48, 92, 40), (90, 140, 62), (190, 180, 90)),
        new("steppe", "Степь", "paint", "walkable", null, "terrain_v1_steppe", null, (120, 100, 52), (170, 150, 84), (210, 190, 120)),
        new("dirt", "Земля", "paint", "walkable", null, "terrain_v1_earth", null, (84, 58, 38), (124, 88, 58), (160, 124, 86)),
        new("road", "Дорога", "paint", "road", 1.25, "terrain_v1_earth", "road", (110, 92, 70), (150, 130, 100), (186, 170, 140), 3),
        new("gravel", "Гравий", "paint", "walkable", null, "terrain_v1_gravel", null, (92, 82, 72), (132, 120, 104), (176, 166, 150), 3),
        new("rock", "Камень", "paint", "walkable", null, "terrain_v1_rock_surface", null, (84, 84, 88), (122, 120, 118), (166, 162, 156), 5),
        new("sand", "Песок", "paint", "sand", .85, "telfaren-ground-v1/ground_bone_sand", null, (176, 150, 96), (214, 190, 130), (238, 222, 170), OwnTile),
        new("desert", "Пустыня", "paint", "sand", .85, "mountain-kit-v1/sand_ground_base", null, (180, 130, 70), (214, 168, 100), (236, 204, 140), OwnTile),
        new("redstone", "Красный камень", "paint", "walkable", null, "rock-field-v1/ground_rock_red", null, (96, 51, 41), (105, 56, 45), (114, 62, 48), OwnTile),
        new("ashstone", "Пепельный камень", "paint", "walkable", null, "rock-field-v1/ground_rock_ash", null, (90, 80, 74), (96, 86, 79), (103, 92, 83), OwnTile),
        new("rocksand", "Камень под песком", "paint", "walkable", .95, "rock-field-v1/ground_rock_sand", null, (116, 68, 48), (127, 76, 53), (139, 85, 57), OwnTile),
        new("redclay", "Красная глина", "paint", "walkable", null, "telfaren-ground-v1/ground_red_clay", null, (122, 64, 45), (130, 69, 48), (137, 74, 51), OwnTile),
        new("bonesand", "Костяной песок", "paint", "sand", .85, "telfaren-ground-v1/ground_bone_sand", null, (182, 142, 105), (190, 149, 111), (197, 157, 118), OwnTile),
        new("duskdesert", "Сумрачная пустыня", "paint", "sand", .85, "telfaren-ground-v1/ground_desert_dusk", "even", (95, 53, 44), (106, 61, 48), (117, 68, 52), OwnTile),
        new("saltflat", "Соляная корка", "paint", "walkable", null, "telfaren-ground-v1/ground_salt", null, (173, 152, 135), (186, 166, 150), (200, 181, 165), OwnTile),
        new("basalt", "Базальт", "paint", "walkable", null, "telfaren-ground-v1/ground_basalt", null, (48, 38, 42), (59, 45, 48), (70, 51, 54), OwnTile),
        new("ash", "Пепел", "paint", "sand", .9, "telfaren-volcano-v1/ground_ash", null, (48, 38, 39), (57, 45, 45), (68, 55, 54), OwnTile),
        new("lava", "Застывшая лава", "paint", "danger", .8, "telfaren-volcano-v1/ground_lava", null, (28, 20, 21), (45, 29, 28), (96, 38, 26), OwnTile, Danger: 5),
        new("snow", "Снег", "paint", "walkable", .8, "terrain_v1_desert_sand", "snow", (176, 192, 214), (222, 230, 240), (252, 252, 255), 5),
        new("mud", "Грязь", "paint", "swamp", .7, "terrain_v1_earth", "mud", (50, 36, 24), (80, 60, 40), (110, 88, 62)),
        new("field", "Пашня", "paint", "walkable", .9, "terrain_v1_earth", "field", (66, 44, 28), (112, 76, 48), (146, 106, 70)),
        new("swamp", "Болото", "paint", "swamp", .55, "terrain_v1_meadow_short", "swamp", (34, 52, 36), (58, 82, 52), (96, 112, 70), 8),
        new("shallow", "Мелководье", "paint", "swamp", .6, "terrain_v1_water_shallow", null, (60, 140, 160), (96, 176, 186), (170, 220, 220), 5, Water: true),
        new("water", "Вода", "paint", "water", .45, "terrain_v1_water_river", null, (30, 90, 140), (53, 117, 170), (140, 200, 230), 5, Water: true),
        new("deepwater", "Глубокая вода", "paint", "water", .45, "terrain_v1_water_sea", null, (14, 52, 110), (28, 80, 150), (110, 170, 220), 6, Water: true),
        new("walkable", "Проходимо", "mask", "walkable", null, null, null, (0, 0, 0), (120, 190, 100), (0, 0, 0)),
        new("blocked", "Преграда", "mask", "blocked", null, null, null, (0, 0, 0), (140, 40, 40), (0, 0, 0)),
        new("danger", "Опасность", "mask", "danger", .9, null, null, (0, 0, 0), (210, 80, 30), (0, 0, 0), Danger: 5),
        new("erase", "Ластик", "erase", "automatic", null, null, null, (0, 0, 0), (47, 66, 59), (0, 0, 0)),
        new("forest_leaf", "Лиственный лес", "forest", "automatic", null, null, null, (0, 0, 0), (46, 104, 40), (0, 0, 0)),
        new("forest_pine", "Хвойный лес", "forest", "automatic", null, null, null, (0, 0, 0), (24, 72, 56), (0, 0, 0)),
        new("forest_mixed", "Смешанный лес", "forest", "automatic", null, null, null, (0, 0, 0), (112, 112, 36), (0, 0, 0)),
        new("forest_snow", "Заснеженный лес", "forest", "automatic", null, null, null, (0, 0, 0), (150, 184, 196), (0, 0, 0)),
        new("forest_tundra", "Редкий мёртвый лес", "forest", "automatic", null, null, null, (0, 0, 0), (140, 132, 124), (0, 0, 0)),
        new("forest_swamp", "Болотный лес", "forest", "automatic", null, null, null, (0, 0, 0), (52, 58, 30), (0, 0, 0)),
        new("forest_oasis", "Лес оазиса", "forest", "automatic", null, null, null, (0, 0, 0), (70, 140, 96), (0, 0, 0)),
        new("forest_bloom", "Цветущий сад", "forest", "automatic", null, null, null, (0, 0, 0), (224, 132, 168), (0, 0, 0)),
        new("forest_dry", "Сухое редколесье", "forest", "automatic", null, null, null, (0, 0, 0), (176, 136, 60), (0, 0, 0)),
        new("forest_palm", "Пальмы у воды", "forest", "automatic", null, null, null, (0, 0, 0), (38, 160, 84), (0, 0, 0)),
        new("forest_sandlord", "Роща Песчаных Властелинов", "forest", "automatic", null, null, null, (0, 0, 0), (132, 150, 52), (0, 0, 0)),
        new("forest_cactus", "Кактусовая пустошь", "forest", "automatic", null, null, null, (0, 0, 0), (60, 190, 130), (0, 0, 0)),
        new("forest_dunes", "Дюны", "forest", "automatic", null, null, null, (0, 0, 0), (250, 200, 96), (0, 0, 0)),
        new("forest_bones", "Костяные пески", "forest", "automatic", null, null, null, (0, 0, 0), (236, 222, 190), (0, 0, 0)),
        new("forest_ember", "Огненные деревья", "forest", "automatic", null, null, null, (0, 0, 0), (232, 72, 24), (0, 0, 0)),
        new("forest_stones", "Каменные останцы", "forest", "automatic", null, null, null, (0, 0, 0), (168, 100, 60), (0, 0, 0)),
        new("forest_ash", "Пепельные останцы", "forest", "automatic", null, null, null, (0, 0, 0), (120, 110, 104), (0, 0, 0)),
        new("mount_snow", "Снежные горы", "mountain", "automatic", null, null, null, (0, 0, 0), (196, 212, 232), (0, 0, 0)),
        new("mount_rock", "Каменные горы", "mountain", "automatic", null, null, null, (0, 0, 0), (112, 110, 108), (0, 0, 0)),
        new("mount_green", "Зелёные горы", "mountain", "automatic", null, null, null, (0, 0, 0), (112, 148, 88), (0, 0, 0)),
        new("mount_sand", "Песчаные горы", "mountain", "automatic", null, null, null, (0, 0, 0), (206, 140, 72), (0, 0, 0)),
        new("mount_mesa", "Столовые горы", "mountain", "automatic", null, null, null, (0, 0, 0), (214, 104, 44), (0, 0, 0)),
        new("mount_volcano", "Вулканические горы", "mountain", "automatic", null, null, null, (0, 0, 0), (96, 36, 30), (0, 0, 0)),
        new("cover_erase", "Убрать лес и горы", "cover_erase", "automatic", null, null, null, (0, 0, 0), (255, 255, 255), (0, 0, 0)),
        new("pass", "Проход", "pass", "automatic", null, null, null, (0, 0, 0), (232, 206, 120), (0, 0, 0)),
        new("stairs", "Лестница", "climb", "automatic", null, null, null, (0, 0, 0), (168, 90, 58), (0, 0, 0)),
        new("ramp", "Подъём", "climb", "automatic", null, null, null, (0, 0, 0), (208, 138, 90), (0, 0, 0)),
        new("ramp_right", "Подъём вдоль стены →", "climb", "automatic", null, null, null, (0, 0, 0), (189, 111, 69), (0, 0, 0)),
        new("ramp_left", "Подъём вдоль стены ←", "climb", "automatic", null, null, null, (0, 0, 0), (189, 111, 69), (0, 0, 0)),
        new("mist", "Туман", "mist", "automatic", null, null, null, (0, 0, 0), (176, 172, 188), (0, 0, 0)),
        new("height_raise", "Поднять", "height", "automatic", null, null, null, (0, 0, 0), (214, 176, 110), (0, 0, 0)),
        new("height_lower", "Опустить", "height", "automatic", null, null, null, (0, 0, 0), (84, 110, 150), (0, 0, 0)),
        new("height_flat", "Выровнять", "height", "automatic", null, null, null, (0, 0, 0), (150, 150, 120), (0, 0, 0)),
        new("height_smooth", "Сгладить", "height", "automatic", null, null, null, (0, 0, 0), (130, 160, 120), (0, 0, 0)),
        new("height_cliff", "Обрыв", "height", "automatic", null, null, null, (0, 0, 0), (150, 110, 80), (0, 0, 0)),
        new("height_cliff_high", "Высокий обрыв", "height", "automatic", null, null, null, (0, 0, 0), (112, 74, 50), (0, 0, 0)),
    ];
    private static readonly Dictionary<string, TerrainMaterial> byId = All.ToDictionary(m => m.Id, StringComparer.Ordinal);

    /// <summary>The material, or null for an id this engine does not know (an old world keeps drawing what it can).</summary>
    public static TerrainMaterial? Find(string id) => byId.GetValueOrDefault(id);

    /// <summary>
    /// Where the terrain pack's ground tiles lie: tile id → picture file and rectangle, read from its manifest.
    /// Empty when the pack is missing: the materials then use their painted fallback.
    /// </summary>
    public static Dictionary<string, (string File, int X, int Y, int Width, int Height)> PackTiles(string libraryRoot)
    {
        var found = new Dictionary<string, (string, int, int, int, int)>(StringComparer.Ordinal);
        var manifest = Path.Combine(libraryRoot, TerrainPack, "manifest.json");
        if (!File.Exists(manifest)) return found;
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(manifest));
            var atlases = document.RootElement.GetProperty("atlases");
            foreach (var asset in document.RootElement.GetProperty("assets").EnumerateArray())
            {
                if (asset.GetProperty("group").GetString() != "ground") continue;
                var file = atlases.GetProperty(asset.GetProperty("atlas").GetString()!).GetProperty("file").GetString()!;
                if (Path.GetFileName(file) != file) continue; // a picture outside the pack folder is never read
                var rect = asset.GetProperty("sourceRect");
                found[asset.GetProperty("id").GetString()!] = (Path.Combine(libraryRoot, TerrainPack, file), rect[0].GetInt32(), rect[1].GetInt32(), rect[2].GetInt32(), rect[3].GetInt32());
            }
        }
        catch (Exception error) when (error is System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException or IOException) { found.Clear(); }
        return found;
    }

    /// <summary>A stroke of this material: rules written into it, so Play reads them without knowing the brush.</summary>
    public static TerrainStroke Stroke(string id, string spaceId, string material, double radius, IEnumerable<WorldPoint> points, MountainBrush? mountain = null)
    {
        var m = Find(material) ?? throw new InvalidDataException("Неизвестный материал земли: " + material);
        return new TerrainStroke { Id = id, SpaceId = spaceId, Material = m.Id, Radius = radius, Points = Thin(points, Math.Clamp(radius * .02, .01, 2)),
            Passability = m.Passability, SpeedMultiplier = m.Speed, DangerLevel = m.Danger, Mountain = m.Kind == "mountain" ? mountain : null };
    }

    /// <summary>
    /// The path of the brush without the points that do not bend it: the mouse leaves one every few pixels, and each costs time
    /// in drawing, in the game and in every save. The path moves by at most <paramref name="tolerance"/>, and points are whole centimetres.
    /// </summary>
    public static List<WorldPoint> Thin(IEnumerable<WorldPoint> path, double tolerance)
    {
        var points = path.Select(p => new WorldPoint { X = Math.Round(p.X, 2), Z = Math.Round(p.Z, 2) }).ToList();
        if (points.Count < 3) return points;
        var keep = new bool[points.Count]; keep[0] = keep[^1] = true;
        var parts = new Stack<(int From, int To)>(); parts.Push((0, points.Count - 1));
        while (parts.TryPop(out var part))
        {
            var (from, to) = part; double worst = tolerance * tolerance; var at = -1;
            double ax = points[from].X, az = points[from].Z, dx = points[to].X - ax, dz = points[to].Z - az, length2 = dx * dx + dz * dz;
            for (var i = from + 1; i < to; i++)
            {
                double px = points[i].X - ax, pz = points[i].Z - az; var t = length2 > 0 ? Math.Clamp((px * dx + pz * dz) / length2, 0, 1) : 0;
                var off = (px - dx * t) * (px - dx * t) + (pz - dz * t) * (pz - dz * t);
                if (off > worst) { worst = off; at = i; }
            }
            if (at < 0) continue;
            keep[at] = true; parts.Push((from, at)); parts.Push((at, to));
        }
        return points.Where((_, i) => keep[i]).ToList();
    }
}
