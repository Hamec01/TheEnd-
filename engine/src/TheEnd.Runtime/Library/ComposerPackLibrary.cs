using System.Text.Json;
using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>Library entry plus the on-disk source the editor needs to cut a still frame.</summary>
public sealed record LibrarySource(LibraryEntry Entry, string File, int X, int Y, int Width, int Height);

public interface ISpriteStills
{
    /// <summary>PNG of the cropped rectangle, longest side at most <paramref name="maxSize"/>. Cached on disk.</summary>
    Task<byte[]> StillAsync(string file, int x, int y, int width, int height, int maxSize, CancellationToken cancellation = default);
}

/// <summary>
/// Indexes pre-rendered Asset Composer packs straight from disk. Reading manifests takes
/// milliseconds; no hidden Composer window, no per-asset ZIP export, no project revision.
/// Unknown packs are reported, never guessed.
/// </summary>
public sealed class ComposerPackLibrary(string root)
{
    private readonly object gate = new();
    private ((DateTime Packs, DateTime Exports, DateTime Bundled) Stamp, LibraryIndex Index, Dictionary<string, LibrarySource> Sources)? cached;
    public string Root { get; } = Path.GetFullPath(root);
    internal const string NatureBrushPack = "nature-brush-v2";
    internal const string MatterPack = "matter-fire-v1";
    private static readonly string BundledNatureBrush = Path.Combine(AppContext.BaseDirectory, "asset-packs", NatureBrushPack), BundledMatter = Path.Combine(AppContext.BaseDirectory, "asset-packs", MatterPack);
    /// <summary>Pouches for what lies on the ground, and the pictures ticked on the materials page.</summary>
    internal const string InventoryPack = "inventory-v1", PagePack = "materials-page";
    private static readonly string BundledInventory = Path.Combine(AppContext.BaseDirectory, "asset-packs", InventoryPack), BundledPage = Path.Combine(AppContext.BaseDirectory, "asset-packs", PagePack);
    /// <summary>Furniture, floors and walls of rooms, and what is in caves.</summary>
    internal const string InteriorsPack = "interiors-v1";
    private static readonly string BundledInteriors = Path.Combine(AppContext.BaseDirectory, "asset-packs", InteriorsPack);
    /// <summary>The oven, the stalls and the orchard of a village; it always ships with the program.</summary>
    public const string MarketPack = "market-v1";
    /// <summary>The house under the sand and what lies in it.</summary>
    public const string QuestPack = "quest-lorik-v1";
    private static readonly string BundledMarket = Path.Combine(AppContext.BaseDirectory, "asset-packs", MarketPack);
    /// <summary>Cacti, dunes and what lies on the sand of Tel'faren; the desert brushes are made of it, so it always ships with the program.</summary>
    internal const string DesertPack = "telfaren-desert-v1";
    /// <summary>The second village: shacks, houses, taverns, guilds, a barn, wells; and the smithies of the smith's pack. They ship with the program.</summary>
    public const string VillagePack = "fantasy-village-v2", SmithPack = "smith-v1";
    internal const string LandmarksPack = "telfaren-landmarks-v1";
    internal const string RiverPack = "telfaren-river-v1", CliffPack = "telfaren-cliffs-v1";
    private static readonly string BundledDesert = Path.Combine(AppContext.BaseDirectory, "asset-packs", DesertPack);
    /// <summary>Drawn in real metres as the matter pack is; a bed must hold a chibi, but a table no taller than a chest.</summary>
    private const double InteriorScale = 1.35;
    /// <summary>The picture of a pouch on the ground.</summary>
    public const string PouchEntry = "inventory_v1_pouch";
    /// <summary>The kit the mountains are put together from; it always ships with the program.</summary>
    public static readonly string BundledMountains = Path.Combine(AppContext.BaseDirectory, "asset-packs", MountainKit.Pack);
    /// <summary>The matter pack is drawn in real metres; beside chibi people and village barrels its things are this much larger.</summary>
    private const double MatterScale = 1.7;
    /// <summary>Exports from the Composer panel: in the packs folder unless THEEND_COMPOSER_EXPORTS puts them elsewhere (checks keep the author's packs untouched).</summary>
    public string ExportsFolder { get; } = Path.GetFullPath(Environment.GetEnvironmentVariable("THEEND_COMPOSER_EXPORTS") ?? Path.Combine(root, ComposerExports.PackFolder));

    public static string DefaultRoot() => Environment.GetEnvironmentVariable("THEEND_COMPOSER_PACKS")
        ?? Path.Combine(ComposerRoot(), "public", "asset-packs");
    /// <summary>Where Asset Composer is: THEEND_ASSET_COMPOSER_ROOT, then the folder beside the game's, then the old place (the same order in engine/composer-root.ps1).</summary>
    public static string ComposerRoot()
    {
        const string old = @"E:\vectoreditor\artifacts\asset-composer";
        if (Environment.GetEnvironmentVariable("THEEND_ASSET_COMPOSER_ROOT") is { Length: > 0 } told) return told;
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
            if (File.Exists(Path.Combine(folder.FullName, "engine", "TheEnd.Engine.slnx")) && folder.Parent is { } parent)
            {
                var beside = Path.Combine(parent.FullName, "asset-composer", "artifacts", "asset-composer");
                return !Directory.Exists(beside) && Directory.Exists(old) ? old : beside;
            }
        return old;
    }

    public LibraryIndex Index() { lock (gate) return Load().Index; }
    public const string BareMotionSet = "chibi-adult";
    private const string CharactersPack = "chibi-characters-v1";
    /// <summary>Library entry of a clip in a motion set: the bare chibi, or "chibi:knight" for a character exported from Composer.</summary>
    public static string MotionEntryId(string motionSet, string clip) =>
        motionSet.StartsWith("chibi:", StringComparison.Ordinal) ? "chibi_" + motionSet["chibi:".Length..] + "_" + clip : "chibi_" + clip;
    /// <summary>Characters exported from Composer, as (motion set, name).</summary>
    public IReadOnlyList<(string MotionSet, string Name)> CharacterMotionSets()
    {
        lock (gate) { _ = Load(); return characters; }
    }
    private IReadOnlyList<(string MotionSet, string Name)> characters = [];
    private ChibiRig? rig;
    /// <summary>The modular chibi pack, when Composer has exported one.</summary>
    public ChibiRig? Rig { get { lock (gate) { _ = Load(); return rig; } } }
    /// <summary>File of the modular pack, by its path relative to the pack root.</summary>
    public string RigFilePath(string path) => Path.Combine(Root, path.Replace('/', Path.DirectorySeparatorChar));
    /// <summary>What a published project needs on screen: its motion sets and skill effects. Rules never read these.</summary>
    public static IEnumerable<string> VisualEntryIds(ProjectDocument project) =>
        project.Characters.Where(c => c.MotionSet is not null && Beasts.BeastOf(c.MotionSet) is null).SelectMany(c => ChibiMotions.Select(clip => MotionEntryId(c.MotionSet!, clip)))
            .Concat(project.Items.Select(i => i.PictureId).OfType<string>()).Append(PouchEntry)
            .Concat(project.Skills.SelectMany(s => new[] { s.VfxEntryId, s.ImpactVfxEntryId }).OfType<string>().Where(id => id.Length > 0))
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
    public LibrarySource Find(string id)
    {
        lock (gate) return Load().Sources.TryGetValue(id, out var source) ? source : throw new KeyNotFoundException("Ассет библиотеки не найден: " + id);
    }

    /// <summary>How long an answer holds before the folders are walked again: zero asks the disk each time. The editor asks several times per edit.</summary>
    public TimeSpan LookAgainAfter { get; init; } = TimeSpan.Zero;
    private long looked;
    /// <summary>A pack has just been written: the next question looks at the disk.</summary>
    public void LookAgain() { lock (gate) looked = 0; }
    private ((DateTime Packs, DateTime Exports, DateTime Bundled) Stamp, LibraryIndex Index, Dictionary<string, LibrarySource> Sources) Load()
    {
        if (cached is { } warm && looked != 0 && System.Diagnostics.Stopwatch.GetElapsedTime(looked) < LookAgainAfter) return warm;
        looked = System.Diagnostics.Stopwatch.GetTimestamp();
        var packsStamp = Directory.Exists(Root) ? Directory.GetFiles(Root, "manifest.json", SearchOption.AllDirectories)
            .Select(File.GetLastWriteTimeUtc).DefaultIfEmpty(DateTime.MinValue).Max() : DateTime.MinValue;
        var exportsManifest = Path.Combine(ExportsFolder, "manifest.json");
        var bundledManifest = Path.Combine(BundledNatureBrush, "manifest.json");
        var matterManifest = Path.Combine(BundledMatter, "manifest.json"); DateTime brushTime = File.GetLastWriteTimeUtc(bundledManifest), matterTime = File.GetLastWriteTimeUtc(matterManifest);
        var stamp = (packsStamp, File.GetLastWriteTimeUtc(exportsManifest), brushTime > matterTime ? brushTime : matterTime);
        if (cached is { } value && value.Stamp == stamp) return value;
        var sources = new List<LibrarySource>(); var diagnostics = new List<Diagnostic>();
        if (!Directory.Exists(Root))
            diagnostics.Add(new() { Code = "library.root_missing", Path = Root, Message = "Папка паков Asset Composer не найдена. Укажите THEEND_COMPOSER_PACKS." });
        foreach (var (pack, reader) in Readers)
        {
            var dir = pack == ComposerExports.PackFolder ? ExportsFolder : Path.Combine(Root, pack);
            if (pack == NatureBrushPack && File.Exists(bundledManifest)) dir = BundledNatureBrush;
            if (pack == InventoryPack && File.Exists(Path.Combine(BundledInventory, "manifest.json"))) dir = BundledInventory;
            if (pack == MarketPack && File.Exists(Path.Combine(BundledMarket, "manifest.json"))) dir = BundledMarket;
            if (pack == InteriorsPack && File.Exists(Path.Combine(BundledInteriors, "manifest.json"))) dir = BundledInteriors;
            if (pack is "field-v1" or VillagePack or SmithPack or LandmarksPack or TerrainCovers.RockPack or RiverPack or CliffPack or PassKit.Pack or ArchKit.Pack or QuestPack or VolcanoKit.Pack && File.Exists(Path.Combine(AppContext.BaseDirectory, "asset-packs", pack, "manifest.json"))) dir = Path.Combine(AppContext.BaseDirectory, "asset-packs", pack);
            if (pack == DesertPack && File.Exists(Path.Combine(BundledDesert, "manifest.json"))) dir = BundledDesert;
            if (pack == MatterPack && File.Exists(matterManifest)) dir = BundledMatter;
            if (pack == MountainKit.Pack && File.Exists(Path.Combine(BundledMountains, "manifest.json"))) dir = BundledMountains;
            var manifest = Path.Combine(dir, "manifest.json");
            if (!File.Exists(manifest)) continue;
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(manifest));
                sources.AddRange(reader(dir, document.RootElement).Where(item => File.Exists(item.File)));
            }
            catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or IOException)
            { diagnostics.Add(new() { Code = "library.pack_invalid", Path = pack, Message = "Манифест пака не прочитан: " + error.Message }); }
        }
        try { sources.AddRange(PagePictures(sources)); }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or InvalidDataException or IOException)
        { diagnostics.Add(new() { Code = "library.pack_invalid", Path = PagePack, Message = "Страница материалов не прочитана: " + error.Message }); }
        void Motions(string motions, string pack, string set, string? prefix)
        {
            if (!Directory.Exists(motions)) return;
            foreach (var name in ChibiMotions)
            {
                var json = Path.Combine(motions, name + ".json");
                if (!File.Exists(json) || !File.Exists(Path.Combine(motions, name + ".png"))) continue;
                try
                {
                    using var document = JsonDocument.Parse(File.ReadAllText(json));
                    var root = document.RootElement; var frames = root.GetProperty("frames");
                    int w = root.GetProperty("frameWidth").GetInt32(), h = root.GetProperty("frameHeight").GetInt32(), cols = root.GetProperty("cols").GetInt32(), rows = root.GetProperty("rows").GetInt32();
                    var pivot = frames[0].GetProperty("rootPivot");
                    var label = root.GetProperty("label").GetString() ?? name;
                    var source = Make(motions, pack, MotionEntryId(set, name), prefix is null ? label : prefix + " · " + label, "character", "chibi-motion", name + ".png",
                        0, 0, w * cols, h * rows, pivot.GetProperty("x").GetDouble() / w, pivot.GetProperty("y").GetDouble() / h, 2, 0);
                    sources.Add(source with { Entry = source.Entry with { Aspect = (double)h / w, Frames = frames.GetArrayLength(), Columns = cols,
                        Fps = root.GetProperty("fps").GetDouble(), Loop = root.GetProperty("loops").GetBoolean() } });
                }
                catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or IOException)
                { diagnostics.Add(new() { Code = "library.pack_invalid", Path = pack + "/" + name, Message = "Клип не прочитан: " + error.Message }); }
            }
        }
        Motions(Path.Combine(Root, "chibi-tokens-v1", "sprites"), "chibi-tokens-v1", BareMotionSet, null);
        var exported = new List<(string, string)>();
        var charactersManifest = Path.Combine(Root, CharactersPack, "manifest.json");
        if (File.Exists(charactersManifest))
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(charactersManifest));
                foreach (var character in document.RootElement.GetProperty("characters").EnumerateArray())
                {
                    var id = character.GetProperty("id").GetString()!; var name = character.GetProperty("name").GetString()!;
                    if (!id.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '_' or '-')) throw new FormatException("Небезопасный ID персонажа " + id);
                    Motions(Path.Combine(Root, CharactersPack, id), CharactersPack, "chibi:" + id, name);
                    exported.Add(("chibi:" + id, name));
                }
            }
            catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or IOException)
            { diagnostics.Add(new() { Code = "library.pack_invalid", Path = CharactersPack, Message = "Манифест пака не прочитан: " + error.Message }); }
        rig = null;
        var rigManifest = Path.Combine(Root, ChibiRig.PackFolder, "manifest.json");
        if (File.Exists(rigManifest))
            try
            {
                rig = ChibiRig.Load(path => { var file = RigFilePath(path); return File.Exists(file) ? File.ReadAllText(file) : null; });
                exported.AddRange(rig.Looks.Values.Select(look => (ChibiRig.LookPrefix + look.Id, look.Name)));
            }
            catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or InvalidDataException or IOException)
            { diagnostics.Add(new() { Code = "library.pack_invalid", Path = ChibiRig.PackFolder, Message = "Пак чиби не прочитан: " + error.Message }); }
        characters = exported;
        // «theend-game-v1» is the copy of this program's own sprites that Composer edits (tools/sync-composer-sprites.py).
        if (Directory.Exists(Root))
            foreach (var folder in Directory.GetDirectories(Root).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal))
                if (folder is not ("chibi-tokens-v1" or "theend-game-v1" or CharactersPack or ChibiRig.PackFolder) && Readers.All(reader => reader.Pack != folder))
                    diagnostics.Add(new() { Code = "library.pack_not_connected", Path = folder, Message = $"Пак «{folder}» не подключён к библиотеке." });
        var unique = new Dictionary<string, LibrarySource>(StringComparer.Ordinal);
        foreach (var source in sources) unique.TryAdd(source.Entry.Id, Lawful(source));
        var index = new LibraryIndex { Root = Root, Entries = unique.Values.Select(item => item.Entry).ToList(), Diagnostics = diagnostics };
        cached = (stamp, index, unique);
        return cached.Value;
    }

    private static readonly (string Pack, Func<string, JsonElement, IEnumerable<LibrarySource>> Read)[] Readers =
    [
        ("fantasy-village-v1", (dir, root) => root.GetProperty("assets").EnumerateArray().Where(a => a.GetProperty("group").GetString() != "smoke").Select(a =>
            Rect(dir, "fantasy-village-v1", a.GetProperty("id").GetString()!, a.GetProperty("name").GetString()!,
                a.GetProperty("group").GetString() switch { "roads" => "surface", "buildings" or "shops" or "civic" => "building", _ => "environment" },
                a.GetProperty("group").GetString()!, a.GetProperty("file").GetString()!, a.GetProperty("sourceRect"), a.GetProperty("pivot"),
                a.GetProperty("worldWidth").GetDouble(), Number(a, "collisionRadius"), Number(a, "composerHeight")))),
        // Its pivots are points of the whole picture; the wells are brought to the height of the first village's well, the school to a door one can walk through.
        (VillagePack, (dir, root) => root.GetProperty("assets").EnumerateArray().Select(a =>
        {
            var id = a.GetProperty("id").GetString()!; var rect = a.GetProperty("sourceRect"); int Get(int i) => rect[i].GetInt32(); var building = a.GetProperty("group").GetString() == "buildings";
            var drawn = Number(a, "composerHeight"); lock (composerHeights!) composerHeights![id] = id.Contains("_well_", StringComparison.Ordinal) ? drawn * .62 : id.EndsWith("magic_school", StringComparison.Ordinal) ? drawn * 1.2 : drawn;
            return Make(dir, VillagePack, id, a.GetProperty("name").GetString()!, building ? "building" : "environment", building ? "buildings" : id.EndsWith("animal_pen", StringComparison.Ordinal) ? "buildings" : "props", a.GetProperty("file").GetString()!,
                Get(0), Get(1), Get(2), Get(3), .5, 1, a.GetProperty("worldWidth").GetDouble(), 0);
        })),
        // Of the smith's pack only the two houses stand on the map; the rest are parts and tools.
        (SmithPack, (dir, root) => root.GetProperty("assets").EnumerateArray().Where(a => a.TryGetProperty("sourceRect", out _)).Select(a =>
        {
            var key = a.GetProperty("id").GetString()!; var rect = a.GetProperty("sourceRect"); int Get(int i) => rect[i].GetInt32();
            lock (composerHeights!) composerHeights!["smith_v1_" + key] = a.GetProperty("composerHeight").GetDouble();
            return Make(dir, SmithPack, "smith_v1_" + key, a.GetProperty("name").GetString()!, "building", "civic", a.GetProperty("file").GetString()!, Get(0), Get(1), Get(2), Get(3), .5, 1, 8, 0);
        })),
        (SouthernKit.Pack, (dir, root) => root.GetProperty("assets").EnumerateArray().Select(a => Rect(dir, SouthernKit.Pack, a.GetProperty("id").GetString()!, a.GetProperty("name").GetString()!, "building", a.GetProperty("group").GetString()!,
            a.GetProperty("file").GetString()!, a.GetProperty("sourceRect"), a.GetProperty("pivot"), a.GetProperty("worldWidth").GetDouble(), Number(a, "collisionRadius"), Number(a, "composerHeight")))),
        (MarketPack, (dir, root) => root.GetProperty("assets").EnumerateArray().Where(a => a.TryGetProperty("library", out _)).Select(a => Rect(dir, MarketPack, a.GetProperty("id").GetString()!, a.GetProperty("name").GetString()!, a.GetProperty("category").GetString()!, a.GetProperty("group").GetString()!,
            a.GetProperty("file").GetString()!, a.GetProperty("sourceRect"), a.GetProperty("pivot"), a.GetProperty("worldWidth").GetDouble(), Number(a, "collisionRadius"), Number(a, "composerHeight")))),
        // Hay for the horses. The great buildings of the south: the towers shine at night and grow by storeys later; now each part is a building of its own.
        ("field-v1", (dir, root) => root.GetProperty("assets").EnumerateArray().Where(a => a.GetProperty("id").GetString() == "straw").Select(a =>
        {
            int w = a.GetProperty("width").GetInt32(), h = a.GetProperty("height").GetInt32(); const double wide = 2.3;
            lock (composerHeights!) composerHeights!["field_v1_straw"] = wide * h / w * WorldLaw.ComposerUnitsPerMetre;
            return Make(dir, "field-v1", "field_v1_straw", a.GetProperty("name").GetString()!, "environment", "props", a.GetProperty("file").GetString()!, 0, 0, w, h, a.GetProperty("pivot")[0].GetDouble() / w, a.GetProperty("pivot")[1].GetDouble() / h, wide, 0);
        })),
        (LandmarksPack, (dir, root) => root.GetProperty("assets").EnumerateArray().Select(a =>
        {
            int w = a.GetProperty("imageWidth").GetInt32(), h = a.GetProperty("imageHeight").GetInt32(); var id = a.GetProperty("id").GetString()!; var wide = a.GetProperty("worldWidth").GetDouble();
            lock (composerHeights!) composerHeights![id] = wide * h / w * WorldLaw.ComposerUnitsPerMetre;
            return Make(dir, LandmarksPack, id, a.GetProperty("name").GetString()!, "building", "landmarks", a.GetProperty("file").GetString()!, 0, 0, w, h, a.GetProperty("pivot")[0].GetDouble() / w, a.GetProperty("pivot")[1].GetDouble() / h, wide, 0);
        })),
        (DesertPack, (dir, root) => root.GetProperty("assets").EnumerateArray().Select(a =>
        {
            // Dunes and what lies on the sand are walked over; cacti stand in the way.
            var key = a.GetProperty("key").GetString()!; var lies = key.StartsWith("dune_", StringComparison.Ordinal) || key.StartsWith("sand_", StringComparison.Ordinal);
            return Rect(dir, DesertPack, a.GetProperty("id").GetString()!, a.GetProperty("name").GetString()!, lies ? "surface" : "environment", lies ? TerrainCovers.Flat : key.StartsWith("cactus_", StringComparison.Ordinal) ? "cactus" : "bushes",
                a.GetProperty("file").GetString()!, a.GetProperty("sourceRect"), a.GetProperty("pivot"), a.GetProperty("worldWidth").GetDouble(), lies ? 0 : Number(a, "collisionRadius"), Number(a, "composerHeight"));
        })),
        (TerrainCovers.RockPack, (dir, root) => ReadTelfaren(dir, root, TerrainCovers.RockPack)), (RiverPack, (dir, root) => ReadTelfaren(dir, root, RiverPack)), (CliffPack, (dir, root) => ReadTelfaren(dir, root, CliffPack)),
        (ArchKit.Pack, (dir, root) => root.GetProperty("assets").EnumerateArray().Select(a => Rect(dir, ArchKit.Pack, a.GetProperty("id").GetString()!, a.GetProperty("name").GetString()!, "environment", a.GetProperty("group").GetString()!,
            a.GetProperty("file").GetString()!, a.GetProperty("sourceRect"), a.GetProperty("pivot"), a.GetProperty("worldWidth").GetDouble(), 0,
            WorldLaw.ComposerUnitsPerMetre * a.GetProperty("worldWidth").GetDouble() * a.GetProperty("sourceRect")[3].GetDouble() / a.GetProperty("sourceRect")[2].GetDouble()))),
        (VolcanoKit.Pack, (dir, root) => root.GetProperty("assets").EnumerateArray().Select(a => Rect(dir, VolcanoKit.Pack, a.GetProperty("id").GetString()!, a.GetProperty("name").GetString()!, "environment", a.GetProperty("group").GetString()!,
            a.GetProperty("file").GetString()!, a.GetProperty("sourceRect"), a.GetProperty("pivot"), a.GetProperty("worldWidth").GetDouble(), 0,
            WorldLaw.ComposerUnitsPerMetre * a.GetProperty("worldWidth").GetDouble() * a.GetProperty("sourceRect")[3].GetDouble() / a.GetProperty("sourceRect")[2].GetDouble()))),
        (PassKit.Pack, (dir, root) => root.GetProperty("assets").EnumerateArray().Where(a => a.GetProperty("part").GetString() is not ("side" or "tread")).Select(a => Rect(dir, PassKit.Pack, a.GetProperty("id").GetString()!, a.GetProperty("name").GetString()!,
            a.GetProperty("part").GetString()!.StartsWith("ramp", StringComparison.Ordinal) ? "surface" : "environment", a.GetProperty("part").GetString()!.StartsWith("ramp", StringComparison.Ordinal) ? TerrainCovers.Flat : "stones", a.GetProperty("file").GetString()!, a.GetProperty("sourceRect"), a.GetProperty("pivot"), a.GetProperty("worldWidth").GetDouble(), 0))),
        ("nature-expansion-v1", (dir, root) => ReadNature(dir, root, "nature-expansion-v1")),
        (NatureBrushPack, (dir, root) => ReadNature(dir, root, NatureBrushPack)),
        (MountainKit.Pack, (dir, root) => ReadNature(dir, root, MountainKit.Pack).Where(a => !a.Entry.Id.Contains("_ground_", StringComparison.Ordinal))),
        (InventoryPack, (dir, root) => root.GetProperty("assets").EnumerateArray().Select(a => Rect(dir, InventoryPack, "inventory_v1_" + a.GetProperty("id").GetString(), a.GetProperty("name").GetString()!, "environment", "items",
            a.GetProperty("file").GetString()!, a.GetProperty("sourceRect"), a.GetProperty("pivot"), a.GetProperty("worldWidth").GetDouble() * MatterScale, 0, a.GetProperty("composerHeight").GetDouble() * MatterScale))),
        (QuestPack, (dir, root) => root.GetProperty("assets").EnumerateArray().Select(a =>
        {
            var name = a.GetProperty("id").GetString()!; var group = a.GetProperty("group").GetString()!; var flat = group == "flat";
            return Rect(dir, QuestPack, "quest_lorik_" + name, a.GetProperty("name").GetString()!, flat ? "surface" : group == "buildings" ? "building" : "environment", flat ? TerrainCovers.Flat : group is "remains" or "cage" ? "furniture" : group, a.GetProperty("file").GetString()!,
                a.GetProperty("sourceRect"), a.GetProperty("pivot"), a.GetProperty("worldWidth").GetDouble(), 0, a.GetProperty("composerHeight").GetDouble());
        })),
        (InteriorsPack, (dir, root) => root.GetProperty("assets").EnumerateArray().Select(a =>
        {
            var name = a.GetProperty("id").GetString()!; var tile = a.GetProperty("group").GetString() == "tiles"; var scale = tile ? 1 : InteriorScale;
            var group = tile ? "tiles" : name is "cave_entrance" ? "mountains" : name is "bed" ? "beds" : a.GetProperty("group").GetString() == "tableware" ? "tableware" : a.GetProperty("group").GetString() == "cave" ? "rocks" : "furniture";
            return Rect(dir, InteriorsPack, "interiors_v1_" + name, a.GetProperty("name").GetString()!, tile || name == "rug" ? "surface" : "environment", group, a.GetProperty("file").GetString()!,
                a.GetProperty("sourceRect"), a.GetProperty("pivot"), a.GetProperty("worldWidth").GetDouble() * scale, 0, a.GetProperty("composerHeight").GetDouble() * scale);
        })),
        (MatterPack, (dir, root) => root.GetProperty("assets").EnumerateArray().Select(a =>
        {
            var id = "matter_v1_" + a.GetProperty("id").GetString(); var name = a.GetProperty("name").GetString()!; var group = a.GetProperty("group").GetString()!; var file = a.GetProperty("file").GetString()!;
            if (group == "flames")
            {
                int w = a.GetProperty("frameWidth").GetInt32(), h = a.GetProperty("frameHeight").GetInt32(), frames = a.GetProperty("frames").GetInt32(); var tall = WorldLaw.Metres(a.GetProperty("composerHeight").GetDouble()) * MatterScale;
                var strip = Make(dir, MatterPack, id, name, "vfx", "vfx", file, 0, 0, w * frames, h, .5, 1, tall * w / h, 0);
                return strip with { Entry = strip.Entry with { Aspect = (double)h / w, Frames = frames, Fps = a.GetProperty("fps").GetDouble(), Loop = a.GetProperty("loop").GetBoolean() } };
            }
            var scale = id.Contains("campfire", StringComparison.Ordinal) || id.Contains("plank_pile", StringComparison.Ordinal) ? MatterScale * 1.5 : MatterScale; // one sits around a fire, not over it
            return Rect(dir, MatterPack, id, name, "environment", group is "ores" or "ingots" or "icons" ? "items" : group, file, a.GetProperty("sourceRect"), a.GetProperty("pivot"),
                a.GetProperty("worldWidth").GetDouble() * scale, Number(a, "collisionRadius"), a.GetProperty("composerHeight").GetDouble() * scale);
        })),
        ("terrain-pack-v1", (dir, root) => root.GetProperty("assets").EnumerateArray().Select(a =>
        {
            var atlas = root.GetProperty("atlases").GetProperty(a.GetProperty("atlas").GetString()!);
            var relief = a.GetProperty("group").GetString() == "relief";
            return Rect(dir, "terrain-pack-v1", a.GetProperty("id").GetString()!, a.GetProperty("name").GetString()!, relief ? "environment" : "surface",
                a.GetProperty("group").GetString()!, atlas.GetProperty("file").GetString()!, a.GetProperty("sourceRect"), a.GetProperty("pivot"), 3, relief ? .65 : 0);
        })),
        ("composer-trees-v1", (dir, root) => root.EnumerateObject().Select(tree =>
        {
            var frame = tree.Value.GetProperty("frames").GetProperty("standing");
            var name = tree.Name switch { "oak" => "Дуб", "pine" => "Сосна", "birch" => "Берёза", _ => tree.Name };
            int Get(int i) => frame[i].GetInt32();
            return Make(dir, "composer-trees-v1", "composer_tree_" + tree.Name, name, "environment", "trees", tree.Value.GetProperty("file").GetString()!,
                Get(0), Get(1), Get(2), Get(3), .5, 1, 2.6, .28);
        })),
        ("settlement-buildings-v1", (dir, root) =>
        {
            var complete = root.GetProperty("states").EnumerateArray().Select(s => s.GetString()).ToList().IndexOf("complete");
            return root.GetProperty("buildings").EnumerateArray().Select(b =>
            {
                var frame = b.GetProperty("frames")[Math.Max(0, complete)];
                int Get(int i) => frame[i].GetInt32();
                var scale = b.TryGetProperty("scale", out var s) ? s.GetDouble() : 3;
                return Make(dir, "settlement-buildings-v1", "settlement_" + b.GetProperty("id").GetString(), b.GetProperty("name").GetString()!, "building", "settlement",
                    b.GetProperty("file").GetString()!, Get(0), Get(1), Get(2), Get(3), .5, 1, scale * 2, scale * .55);
            });
        }),
        ("combat-vfx-v1", (dir, root) => root.GetProperty("assets").EnumerateArray().Select(a =>
        {
            int w = a.GetProperty("frameWidth").GetInt32(), h = a.GetProperty("frameHeight").GetInt32();
            // Source rectangle covers the whole strip; frames, fps and loop describe the animation.
            var source = Make(dir, "combat-vfx-v1", a.GetProperty("id").GetString()!, a.GetProperty("name").GetString()!, "vfx", "vfx", a.GetProperty("file").GetString()!,
                0, 0, w * a.GetProperty("frames").GetInt32(), h, .5, .5, a.GetProperty("worldWidth").GetDouble(), 0);
            return source with { Entry = source.Entry with { Aspect = (double)h / w, Frames = a.GetProperty("frames").GetInt32(),
                Fps = a.GetProperty("fps").GetDouble(), Loop = a.GetProperty("loop").GetBoolean() } };
        })),
        (ComposerExports.PackFolder, (dir, root) => root.GetProperty("assets").EnumerateArray().Select(a =>
        {
            var rect = a.GetProperty("sourceRect"); var npc = a.GetProperty("placementKind").GetString() == "npc";
            return Rect(dir, ComposerExports.PackFolder, a.GetProperty("id").GetString()!, a.GetProperty("name").GetString()!, npc ? "character" : "environment", "composer",
                a.GetProperty("file").GetString()!, rect, a.GetProperty("pivot"), WorldLaw.Metres(rect[2].GetInt32()), 0);
        })),
        ("metallurgy-v1", (dir, root) => root.GetProperty("buildings").EnumerateObject().Select(b =>
        {
            var size = b.Value.GetProperty("size"); var pivot = b.Value.GetProperty("pivot");
            var w = size[0].GetInt32(); var h = size[1].GetInt32();
            // Pixel-art pack: 16 px per metre keeps the 96 px forge at 6 m next to a 2 m hero.
            return Make(dir, "metallurgy-v1", "metallurgy_" + b.Name, b.Name.Replace('_', ' '), "building", "metallurgy",
                b.Value.GetProperty("file").GetString()!, 0, 0, w, h, pivot[0].GetDouble() / w, pivot[1].GetDouble() / h, w / 16.0, w / 48.0);
        })),
    ];

    /// <summary>
    /// Every picture ticked on the materials page, by its name there. Icons for the bag are always listed; what stands on the map only when no
    /// other pack has the same drawing already.
    /// </summary>
    private static IEnumerable<LibrarySource> PagePictures(IReadOnlyList<LibrarySource> known)
    {
        var drawn = known.Select(s => (s.Entry.Pack, Path.GetFileName(s.File))).ToHashSet();
        foreach (var picture in ItemCatalogue.Pictures)
        {
            if (picture.World && drawn.Contains((picture.Folder, picture.File))) continue;
            var file = new[] { BundledPage, BundledMatter, BundledNatureBrush, BundledInventory }.Select(folder => Path.Combine(folder, picture.File)).FirstOrDefault(File.Exists);
            if (file is null || PngSize(file) is not { } size) continue;
            // An icon lies on the map as a thing one can hold; a tree of the list is a tree.
            var tree = picture.Name.StartsWith("tree_", StringComparison.Ordinal); var metres = tree ? 5.6 : picture.World ? 1.2 : .45;
            var source = Make(Path.GetDirectoryName(file)!, PagePack, ItemCatalogue.PicturePrefix + picture.Name, picture.Title, "environment", tree ? "trees" : "items", picture.File, 0, 0, size.Width, size.Height, .5, 1, metres * size.Width / size.Height, 0);
            lock (composerHeights) composerHeights[source.Entry.Id] = metres * WorldLaw.ComposerUnitsPerMetre;
            yield return source;
        }
    }
    private static (int Width, int Height)? PngSize(string file)
    {
        Span<byte> head = stackalloc byte[24]; using var stream = File.OpenRead(file);
        if (stream.ReadAtLeast(head, 24, false) < 24 || head[1] != 'P' || head[2] != 'N' || head[3] != 'G') return null;
        return (System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(head[16..]), System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(head[20..]));
    }
    private static IEnumerable<LibrarySource> ReadNature(string dir, JsonElement root, string pack) =>
        root.GetProperty("assets").EnumerateArray().Select(a =>
            Rect(dir, pack, a.GetProperty("id").GetString()!, a.GetProperty("name").GetString()!, "environment",
                a.GetProperty("group").GetString()!, a.GetProperty("file").GetString()!, a.GetProperty("sourceRect"), a.GetProperty("pivot"),
                a.GetProperty("worldWidth").GetDouble(), Number(a, "collisionRadius"), Number(a, "composerHeight")));

    /// <summary>Clips Play uses for the "chibi-adult" motion set (runtime state → clip).</summary>
    public static readonly string[] ChibiMotions = ["idle", "walk", "run", "sword_attack", "slash_combo", "hit", "death", "rally_shout"];
    private static readonly Dictionary<string, double> composerHeights = new(StringComparer.Ordinal);
    /// <summary>Size from <see cref="WorldLaw"/>: Composer height when known, group default otherwise. Effects, surfaces and chibi clips keep their own sizing.</summary>
    private static LibrarySource Lawful(LibrarySource source)
    {
        var entry = source.Entry;
        if (entry.Category is "vfx" or "character" or "surface") return source with { Entry = entry with { Height = entry.WorldWidth * entry.Aspect } };
        var height = WorldLaw.Height(composerHeights.TryGetValue(entry.Id, out var h) ? h : null, entry.Category, entry.Group);
        var width = height / entry.Aspect;
        var footprint = WorldLaw.Walkable(entry.Id) ? null : WorldLaw.Footprint(entry.Category, entry.Group, width);
        return source with { Entry = entry with { WorldWidth = width, Height = height, CollisionRadius = footprint?.Radius ?? 0 } };
    }
    /// <summary>Lawful collider for an entry at the given drawn width (null: walkable).</summary>
    public static PhysicsComponent? FootprintFor(LibraryEntry entry, double width) =>
        WorldLaw.Walkable(entry.Id) ? null : WorldLaw.Footprint(entry.Category, entry.Group, width);
    private static double Number(JsonElement element, string name) => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? Math.Max(0, value.GetDouble()) : 0;
    /// <summary>The rocks, the river things and the pillars of Tel'faren; its grounds are brushes, its walls wait for a builder that knows them.</summary>
    private static IEnumerable<LibrarySource> ReadTelfaren(string dir, JsonElement root, string pack) => root.GetProperty("assets").EnumerateArray().Where(a => a.GetProperty("part").GetString() is not ("ground" or "wall")).Select(a =>
    {
        var key = a.GetProperty("key").GetString()!; var part = a.GetProperty("part").GetString()!; var number = key[(key.LastIndexOf('_') + 1)..];
        var name = part switch { "big" => "Скала", "fang" => "Каменный клык", "slab" => "Плиты", "mid" => "Камень", "small" => "Камешек", "pile" => "Осыпь", "scree" => "Щебень", "edge" => "Россыпь", "crack" => "Трещина", "dry_bush" => "Мёртвый куст", "ribs" => "Рёбра зверя", "relic" => "Старая находка", "sandbar" => "Отмель", "river_edge" => "Край реки", "river_deadwood" => "Коряга", "river_reed_dry" => "Сухой камыш", "river_bones" => "Кости у реки", "pillar" => "Каменный столб", _ => "Камень" };
        var colour = key.StartsWith("red_", StringComparison.Ordinal) ? " красный" : key.StartsWith("ash_", StringComparison.Ordinal) ? " пепельный" : "";
        var group = pack == TerrainCovers.RockPack ? TerrainCovers.RockGroup(part) : part is "sandbar" or "river_edge" ? TerrainCovers.Flat : part == "pillar" ? "stones" : "props"; var lies = group == TerrainCovers.Flat;
        return Rect(dir, pack, a.GetProperty("id").GetString()!, name + (colour == "" ? "" : "," + colour) + " " + number, lies ? "surface" : "environment", group,
            a.GetProperty("file").GetString()!, a.GetProperty("sourceRect"), a.GetProperty("pivot"), a.GetProperty("sourceRect")[2].GetDouble() / a.GetProperty("pixelsPerMetre").GetDouble(), 0);
    });
    private static LibrarySource Rect(string dir, string pack, string id, string name, string category, string group, string file, JsonElement rect, JsonElement pivot, double worldWidth, double collision, double? composerHeight = null)
    {
        int x = rect[0].GetInt32(), y = rect[1].GetInt32(), w = rect[2].GetInt32(), h = rect[3].GetInt32();
        if (composerHeight is > 0) lock (composerHeights) composerHeights[id] = composerHeight.Value;
        // Pack pivots are in source-rect pixels.
        return Make(dir, pack, id, name, category, group, file, x, y, w, h, pivot[0].GetDouble() / w, pivot[1].GetDouble() / h, worldWidth, collision);
    }
    private static LibrarySource Make(string dir, string pack, string id, string name, string category, string group, string file, int x, int y, int w, int h,
        double pivotX, double pivotY, double worldWidth, double collision)
    {
        if (Path.GetFileName(file) != file && !file.Replace('\\', '/').Split('/').All(part => part is not (".." or ""))) throw new FormatException("Небезопасный путь " + file);
        var safeId = new string(id.Select(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' ? c : '_').ToArray());
        if (safeId.Length > 100) safeId = safeId[..100];
        return new(new LibraryEntry { Id = safeId, Name = name.Length > 120 ? name[..120] : name, Pack = pack, Category = category, Group = group,
            WorldWidth = Math.Max(.01, worldWidth), Aspect = Math.Clamp((double)h / Math.Max(1, w), .001, 1000), CollisionRadius = Math.Max(0, collision),
            PivotX = Math.Clamp(pivotX, -10, 10), PivotY = Math.Clamp(pivotY, -10, 10) }, Path.Combine(dir, file), x, y, w, h);
    }
}
