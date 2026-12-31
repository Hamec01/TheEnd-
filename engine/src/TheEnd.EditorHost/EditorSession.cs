using System.IO;
using System.Text.Json;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.EditorHost;

/// <summary>
/// Shared editor state for all native panels: open project, selection, brush and commands.
/// Every change goes through <see cref="ProjectRepository"/> commands, so Undo/Redo and saves stay one path.
/// </summary>
/// <summary>Grid and angle steps, in metres and degrees; remembered between sessions as the author's preference, not part of the project.</summary>
public sealed record SnapSettings(bool On, double Step, double Angle);

public sealed partial class EditorSession(ProjectRepository repository, PackageSessions sessions, ComposerPackLibrary library, SpriteStills stills)
{
    public ProjectRepository Repository { get; } = repository;
    public PackageSessions Sessions { get; } = sessions;
    public ComposerPackLibrary Library { get; } = library;
    public SpriteStills Stills { get; } = stills;
    public ProjectSnapshot? Snapshot { get; private set; }
    public ProjectDocument? Project => Snapshot?.Project;
    /// <summary>One selection for the map, the Scene panel and the Inspector.</summary>
    public SelectionModel Selection { get; } = new();
    public string? SelectedId => Selection.Primary;
    public WorldPlacement? Selected => Project?.Placements.FirstOrDefault(p => p.Id == SelectedId);
    /// <summary>The selected objects as actions see them: what a hidden or locked folder holds counts as locked.</summary>
    public List<WorldPlacement> SelectedPlacements
    {
        get
        {
            if (Project is not { } project) return [];
            var view = SceneStructure.View(project);
            return [.. project.Placements.Where(p => Selection.Contains(p.Id)).Select(p => view.Hidden.Contains(p.Id) || view.Locked.Contains(p.Id) ? p with { Locked = true } : p)];
        }
    }
    /// <summary>The objects that go together with this one on the map: its group.</summary>
    public IReadOnlyList<string> GroupOf(string id) => Project is { } project ? SceneStructure.Members(project, id) : [id];
    public IReadOnlyList<string> GroupsOf(IEnumerable<string> ids) => Project is { } project ? SceneStructure.Expand(project, ids) : [.. ids];
    /// <summary>While set, the project is closed for changes from everywhere, not only from the panels of this window.</summary>
    public string? PlaySessionId { get => playSession; set { playSession = value; Repository.LockForPlay(value is null ? null : Project?.Id); } }
    private string? playSession;
    public event Action? ProjectChanged;
    public event Action? SelectionChanged { add => Selection.Changed += value; remove => Selection.Changed -= value; }
    public event Action<string>? Status;
    public event Action<IReadOnlyList<BrushItem>?>? BrushChanged;
    public BrushSettings BrushSettings { get; private set; } = LoadBrushSettings();
    public IReadOnlyList<BrushItem>? Brush { get; private set; }

    private static readonly string SettingsPath = Path.Combine(Environment.GetEnvironmentVariable("THEEND_SETTINGS_ROOT") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TheEnd"), "editor-settings.json");
    private sealed record Settings(string? LastProject, BrushSettings Brush, SnapSettings? Snap = null, List<string>? Favorites = null, List<string>? Recent = null, Dictionary<string, string>? Keys = null, bool? Minimap = null, double? Sounds = null, double? Music = null, TheEnd.Runtime.Gameplay.PlayerHud.Taste? Panels = null);
    private static Settings ReadSettings()
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath)) ?? new(null, new(0, 0, .15, true, 0)); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(null, new(0, 0, .15, true, 0)); }
    }
    private static BrushSettings LoadBrushSettings() => ReadSettings().Brush;
    private void WriteSettings()
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!); File.WriteAllText(SettingsPath, JsonSerializer.Serialize(new Settings(Project?.Id, BrushSettings, Snap, Favorites, Recent, Keys.Overrides.ToDictionary(), Minimap, SoundVolume, MusicVolume, TheEnd.Runtime.Gameplay.PlayerHud.Liked))); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public SnapSettings Snap { get; private set; } = ReadSettings().Snap ?? new(false, 1, 15);
    /// <summary>The author's own lists, kept with the settings of this computer, not in the project.</summary>
    public List<string> Favorites { get; private set; } = ReadSettings().Favorites ?? [];
    public List<string> Recent { get; private set; } = ReadSettings().Recent ?? [];
    /// <summary>The shortcuts in use. Broken saved settings fall back to the defaults instead of leaving the author without keys.</summary>
    public KeyMap Keys { get; private set; } = KeyMap.From(ReadSettings().Keys).Map ?? KeyMap.Default;
    public event Action? KeysChanged;
    /// <summary>New shortcuts, or the defaults with null. On a conflict nothing changes and the conflicts are returned.</summary>
    public List<string> SetKeys(IReadOnlyDictionary<string, string>? keys)
    {
        var (map, problems) = KeyMap.From(keys);
        if (map is null) return problems;
        Keys = map; WriteSettings(); KeysChanged?.Invoke();
        return [];
    }
    public bool Minimap { get; private set; } = ReadSettings().Minimap ?? true;
    public void SetMinimap(bool on) { Minimap = on; WriteSettings(); }
    /// <summary>How loud the game is, from 0 to 1.</summary>
    public double SoundVolume { get; private set; } = Math.Clamp(ReadSettings().Sounds ?? .8, 0, 1);
    public double MusicVolume { get; private set; } = Math.Clamp(ReadSettings().Music ?? .6, 0, 1);
    public event Action? VolumesChanged;
    public void SetVolumes(double sounds, double music) { if ((sounds, music) == (SoundVolume, MusicVolume)) return; (SoundVolume, MusicVolume) = (sounds, music); WriteSettings(); VolumesChanged?.Invoke(); }
    /// <summary>How the player likes the panels of the game; kept with the volumes.</summary>
    public void SetPanels(TheEnd.Runtime.Gameplay.PlayerHud.Taste taste) { if (taste.Sane() == TheEnd.Runtime.Gameplay.PlayerHud.Liked) return; TheEnd.Runtime.Gameplay.PlayerHud.Liked = taste.Sane(); WriteSettings(); }
    public static void ReadPanels() => TheEnd.Runtime.Gameplay.PlayerHud.Liked = (ReadSettings().Panels ?? new()).Sane();
    public static string SettingsFolder => Path.GetDirectoryName(SettingsPath)!;
    public void ToggleFavorite(string id) { Favorites = LibraryBrowser.Toggle(Favorites, id); WriteSettings(); }
    public void TouchRecent(string id) { Recent = LibraryBrowser.Touch(Recent, id); WriteSettings(); }
    /// <summary>Ask the Library to show an entry: from a placed object to its source.</summary>
    public event Action<string>? RevealInLibrary;
    public void Reveal(string entryId) => RevealInLibrary?.Invoke(entryId);
    /// <summary>A pack in the library changed on disk (a Composer export): the Library shows it.</summary>
    public event Action<string>? LibraryChanged;
    public void LibraryUpdated(string entryId) { Library.LookAgain(); LibraryChanged?.Invoke(entryId); }
    /// <summary>Ask the Composer panel to open the asset behind a library entry.</summary>
    public event Action<string>? OpenInComposerRequested;
    public void OpenInComposer(string entryId) => OpenInComposerRequested?.Invoke(entryId);
    public event Action? SnapChanged;
    public void SetSnap(SnapSettings snap) { Snap = snap; WriteSettings(); SnapChanged?.Invoke(); }

    public void Say(string text) => Status?.Invoke(text);

    public void OpenLastOrFirst()
    {
        var list = Repository.List();
        var last = ReadSettings().LastProject;
        var id = list.FirstOrDefault(p => p.Id == last)?.Id ?? list.FirstOrDefault()?.Id;
        if (id is not null) Open(id); else Show(Repository.Create(new() { Name = "Новый мир", Width = 128, Depth = 128 }));
        if (Repository.Damaged() is { Count: > 0 } damaged) Say($"Проект не читается: {string.Join(", ", damaged)}. Он не тронут; снимки для восстановления — в панели «История».");
    }
    public void Open(string id)
    {
        Show(Repository.Open(id)); Selection.Clear();
        if (Repository.LostHistorySnapshots(id) is > 0 and var lost) Say($"Проект открыт. Часть истории Undo не прочитана (снимков: {lost}), отменить можно меньше шагов.");
    }
    public void CreateProject(string name, double width, double depth) { Show(Repository.Create(new() { Name = name, Width = width, Depth = depth })); }
    public void Reload() { if (Project is { } p) Show(Repository.Open(p.Id)); }

    private void Show(ProjectSnapshot snapshot)
    {
        var changedProject = Snapshot?.Project.Id != snapshot.Project.Id;
        Snapshot = snapshot;
        if (changedProject) { WriteSettings(); SetBrush(null); }
        if (changedProject) { regionId = null; RegionsShown = BordersEdited = false; } else if (regionId is not null && Region is null) { regionId = null; RegionsShown = BordersEdited = false; }
        var left = roomId is not null && Room is null; if (left) roomId = null; // the room is gone: undone, removed, or another project
        Selection.Retain(snapshot.Project.Placements.Select(p => p.Id).ToHashSet(StringComparer.Ordinal));
        ProjectChanged?.Invoke(); if (left) PlaceChanged?.Invoke();
    }

    /// <summary>While the game runs the author's project is not to be changed from anywhere in the editor; the game plays its own copy.</summary>
    private bool PlayGuard() { if (PlaySessionId is null) return false; Say("Идёт игра: мир редактируется после остановки (Esc)."); return true; }

    public sealed record HistoryStep(long Revision, string Text, double Milliseconds);
    private readonly List<HistoryStep> history = [];
    private readonly List<string> errors = [];
    public IReadOnlyList<HistoryStep> History => history;
    public IReadOnlyList<string> Errors => errors;
    public event Action? HistoryChanged;
    private void Note(string text, double milliseconds)
    {
        history.Add(new(Project?.Revision ?? 0, text, milliseconds));
        if (history.Count > 200) history.RemoveAt(0);
        HistoryChanged?.Invoke();
    }
    public void TellSaveTrouble(string text) { Say(text); NoteError(text); }
    private void NoteError(string text) { errors.Add($"{DateTime.Now:HH:mm:ss} {text}"); if (errors.Count > 50) errors.RemoveAt(0); HistoryChanged?.Invoke(); }
    /// <summary>A name for the steps that have no message of their own: «Изменено объектов: 6».</summary>
    private static string Describe(IReadOnlyList<EditOperation> operations)
    {
        var kinds = operations.GroupBy(o => o.Type).ToList();
        string Name(string type, int count) => type switch
        {
            "object.transform" => $"Изменено: {Objects(count)}", "object.place" => $"Поставлено: {Objects(count)}", "object.remove" => $"Удалено: {Objects(count)}",
            "terrain.paint" => "Мазок поверхности", "prefab.upsert" => "Изменён шаблон", "zone.upsert" => "Изменена зона", "habitat.upsert" => "Изменён ареал", "habitat.remove" => "Удалён ареал", "wall.upsert" => "Изменена стена", "wall.remove" => "Удалена стена", "composite.upsert" => "Изменена основа", _ => type
        };
        return string.Join(", ", kinds.Take(3).Select(k => Name(k.Key, k.Count())));
    }
    /// <summary>Steps back to the state of that revision, through the ordinary Undo.</summary>
    public void UndoBackTo(long revision)
    {
        for (var guard = 0; guard < 500 && Snapshot?.CanUndo == true && (Project?.Revision ?? 0) > revision; guard++) Undo();
    }
    public void RestoreRecovery(string id, string file)
    {
        try { var restored = Repository.RestoreRecovery(id, file); Open(restored.Project.Id); Say($"Создан новый проект «{restored.Project.Name}». Исходный не тронут."); }
        catch (Exception e) when (e is IOException or InvalidDataException or JsonException or UnauthorizedAccessException) { Say("Не восстановлено: " + e.Message); NoteError(e.Message); }
    }

    /// <summary>One editor command (one Undo step). Returns false and reports the reason when rejected.</summary>
    public bool Apply(IReadOnlyList<EditOperation> operations, string? done = null)
    {
        if (PlayGuard() || Project is not { } p || operations.Count == 0) return false;
        // The panels show the old value again: what was asked for did not happen.
        if (Region is { } region && MapRegions.Refusal(p, region, operations) is { } refusal) { Say(refusal); ProjectChanged?.Invoke(); return false; }
        var clock = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var response = Repository.Apply(new EditorCommand { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = p.Id,
                ExpectedRevision = p.Revision, Type = "editor.batch", Operations = [.. operations] });
            if (!response.Result.Accepted) { var why = string.Join("; ", response.Result.Diagnostics.Select(d => d.Message)); Say("Отклонено: " + why); NoteError(why); Snapshot = response.Snapshot; ProjectChanged?.Invoke(); return false; }
            Show(response.Snapshot); if (done is not null) Say(done);
            Note(done?.TrimEnd('.') ?? Describe(operations), clock.Elapsed.TotalMilliseconds);
            return true;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { Say("Не сохранено: " + e.Message); NoteError(e.Message); return false; }
    }
    public void Undo() => RunHistory("editor.undo", "Отменено.");
    public void Redo() => RunHistory("editor.redo", "Повторено.");
    private void RunHistory(string type, string done)
    {
        if (PlayGuard() || Project is not { } p) return;
        if (type == "editor.undo" ? Snapshot?.CanUndo != true : Snapshot?.CanRedo != true) { Say("История пуста."); return; }
        try
        {
            var response = Repository.Apply(new EditorCommand { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = p.Id,
                ExpectedRevision = p.Revision, Type = type, Operations = [] });
            Show(response.Snapshot); Say(response.Result.Accepted ? done : response.Result.Diagnostics.FirstOrDefault()?.Message ?? "Не выполнено.");
            if (response.Result.Accepted) Note(done.TrimEnd('.'), 0);
            if (response.Result.Accepted && Region is { } region && MapRegions.OutsideDiffers(p, response.Snapshot.Project, region)) Say(done + $" Эта правка была за границей области «{region.Name}», отсюда её не видно.");
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { Say("Не сохранено: " + e.Message); }
    }
    public void Save() { if (PlayGuard()) return; if (Project is { } p) { Show(Repository.Save(p.Id, p.Revision)); Say("Проект сохранён."); } }

    public void Select(string? id) { if (string.IsNullOrEmpty(id)) Selection.Clear(); else Selection.Replace([id], id); }

    public string? SelectedZoneId { get; private set; }
    public string? SelectedSpawnSourceId { get; private set; }
    public event Action? SpawnSourceSelectionChanged;
    public event Action? ZoneSelectionChanged;
    /// <summary>Ask the map to show something: ("zone" | objective type, id).</summary>
    public event Action<string, string>? FocusRequested;
    public void SelectZone(string? id, bool focus = false)
    {
        id = string.IsNullOrEmpty(id) ? null : id;
        if (SelectedZoneId != id) { SelectedZoneId = id; ZoneSelectionChanged?.Invoke(); }
        if (focus && id is not null) FocusRequested?.Invoke("zone", id);
    }
    public void SelectSpawnSource(string? id, bool focus = false)
    {
        id = string.IsNullOrEmpty(id) ? null : id;
        if (SelectedSpawnSourceId != id) { SelectedSpawnSourceId = id; SpawnSourceSelectionChanged?.Invoke(); }
        if (focus && id is not null) FocusRequested?.Invoke("spawnSource", id);
    }
    public void FocusTarget(string type, string id) => FocusRequested?.Invoke(type, id);

    public void SetBrush(IReadOnlyList<BrushItem>? items) { Brush = items is { Count: > 0 } ? items : null; BrushChanged?.Invoke(Brush); }
    public void SetBrushSettings(BrushSettings settings) { BrushSettings = settings; WriteSettings(); BrushChanged?.Invoke(Brush); }

    public static EditOperation Op(string type) => new() { Type = type, Name = null, Width = null, Depth = null, AssetId = null };

    /// <summary>Brush item for a library entry: stages the still and prepares the shared prefab. Choosing an asset changes nothing in the project; the prefab arrives with the first stamp.</summary>
    public async Task<BrushItem?> LibraryBrushItem(LibraryEntry entry)
    {
        if (Project is not { } p) return null;
        entry = ChibiScale.Sized(entry, p); // new objects come at the height the project's chibi table gives
        var source = Library.Find(entry.Id);
        var png = await Stills.StillAsync(source.File, source.X, source.Y, source.Width, source.Height, VolcanoKit.Craters(entry.Id).Length > 0 ? 2560 : 1024); // a whole volcano at the size of a tree would be a blur
        var asset = Repository.ImportLibraryStill(p.Id, png);
        var prefabId = ("prefab-lib-" + entry.Id)[..Math.Min(100, ("prefab-lib-" + entry.Id).Length)];
        var layer = entry.Category == "surface" ? WorldLaw.GroundLayer : 0;
        var existing = Project!.Prefabs.FirstOrDefault(x => x.Id == prefabId);
        var libraryId = entry.Id;
        if (existing?.Components.Graphics?.AssetId != asset.Id)
        {
            var physics = existing?.Components.Physics ?? ComposerPackLibrary.FootprintFor(entry, entry.WorldWidth);
            var prefab = new PrefabDefinition { Id = prefabId, Name = existing?.Name ?? entry.Name, Kind = existing?.Kind ?? "object",
                Components = (existing?.Components ?? new PrefabComponents()) with { Graphics = new() { AssetId = asset.Id, DefaultClip = "", Autoplay = false }, Physics = physics } };
            return new(prefabId, asset.Id, entry.Name, "object", entry.WorldWidth, entry.Height ?? entry.WorldWidth * entry.Aspect, prefab, null, layer, null, libraryId);
        }
        return new(prefabId, asset.Id, entry.Name, "object", entry.WorldWidth, entry.Height ?? entry.WorldWidth * entry.Aspect, existing, null, layer, null, libraryId);
    }

    public sealed record FileLook(byte[] Picture, string Name, string Description, double WidthMetres, double HeightMetres);
    /// <summary>What a file on disk would become, without changing anything. Runs on any thread.</summary>
    public FileLook LookAtFile(string file)
    {
        var bytes = File.ReadAllBytes(file);
        if (file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            var package = ProjectRepository.PeekComposerPackage(bytes);
            return new(package.Image, package.Name, $"пакет Composer, анимаций {package.Clips}, кадр {package.FrameWidth}×{package.FrameHeight}", WorldLaw.Metres(package.FrameWidth), WorldLaw.Metres(package.FrameHeight));
        }
        var (width, height) = PngSize(bytes);
        return new(bytes, Path.GetFileNameWithoutExtension(file), $"рисунок {width}×{height}", WorldLaw.Metres(width), WorldLaw.Metres(height));
    }
    private static (int Width, int Height) PngSize(byte[] png)
    {
        if (png.Length < 24 || !png.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) throw new InvalidDataException("Это не PNG.");
        var (width, height) = (System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4)), System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4)));
        if (width <= 0 || height <= 0 || width > 16384 || height > 16384) throw new InvalidDataException("Недопустимый размер картинки.");
        return (width, height);
    }
    /// <summary>A file into the project and the brush. Importing the same file again changes nothing; a changed one updates its picture and the objects keep their places.</summary>
    public async Task<string> ImportFile(string file, string category, double width)
    {
        if (PlaySessionId is not null) return "Идёт игра: импорт после её остановки.";
        if (Project is not { } p) return "Нет открытого проекта.";
        var bytes = await File.ReadAllBytesAsync(file);
        var name = Path.GetFileNameWithoutExtension(file);
        if (file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            var hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes))[..16];
            var before = p.ComposerImports.Count; var revision = p.Revision;
            Show(Repository.ImportComposerPackage(p.Id, p.Revision, "local-file", "artwork", name, hash, bytes));
            var receipt = Project!.ComposerImports.Single(i => i.SourceProjectId == "local-file" && i.SourceAssetId == name);
            StartPlacingImport(receipt.Id, category, width);
            return Project!.Revision == revision ? $"«{name}» уже импортирован, этот файл не менялся. Он в кисти." : $"«{name}» импортирован, версия {receipt.ImportRevision}. Он в кисти: клик ставит на карту.";
        }
        var (pixelWidth, pixelHeight) = PngSize(bytes);
        var asset = Repository.ImportLibraryStill(p.Id, bytes);
        SetBrush([ImportedItem(asset.Id, name, category, width, pixelWidth, pixelHeight)]);
        return $"«{name}» импортирован. Он в кисти: клик ставит на карту.";
    }
    private BrushItem ImportedItem(string assetId, string name, string category, double width, double pixelWidth, double pixelHeight)
    {
        var worldWidth = width > 0 ? width : WorldLaw.Metres(pixelWidth); var worldHeight = worldWidth * pixelHeight / pixelWidth;
        var prefabId = ("prefab-import-" + assetId)[..Math.Min(100, ("prefab-import-" + assetId).Length)];
        var physics = WorldLaw.Footprint(category == "surface" ? "surface" : category == "building" ? "building" : "environment", category == "trees" ? "trees" : "props", worldWidth);
        var existing = Project?.Prefabs.FirstOrDefault(x => x.Id == prefabId);
        var prefab = existing ?? new PrefabDefinition { Id = prefabId, Name = name, Kind = "object", Components = new PrefabComponents { Graphics = new() { AssetId = assetId, DefaultClip = "", Autoplay = false }, Physics = physics } };
        return new(prefabId, assetId, name, "object", worldWidth, worldHeight, prefab, null, category == "surface" ? WorldLaw.GroundLayer : 0);
    }
    /// <summary>Something imported earlier back into the brush.</summary>
    public void StartPlacingImport(string receiptId, string category, double width)
    {
        if (Project?.ComposerImports.FirstOrDefault(i => i.Id == receiptId) is not { } receipt) return;
        SetBrush([ImportedItem(receipt.AtlasAssetId, receipt.SourceAssetId, category, width, receipt.FirstFrameWidth, receipt.FirstFrameHeight)]);
    }
    public string? ActivePreset { get; private set; }
    /// <summary>Takes a preset into the brush: its pictures are prepared, its rules become the brush settings.</summary>
    public async Task UsePreset(string id)
    {
        if (Project?.BrushPresets.FirstOrDefault(p => p.Id == id) is not { } preset) return;
        var library = Library.Index().Entries.ToDictionary(e => e.Id, StringComparer.Ordinal);
        var items = new List<BrushItem>(); var missing = 0;
        foreach (var entry in preset.Entries.Where(e => e.Enabled && e.Weight > 0))
        {
            if (entry.LibraryId is { } libraryId)
            {
                if (library.TryGetValue(libraryId, out var found) && await LibraryBrushItem(found) is { } item) items.Add(item with { Weight = entry.Weight, MinScale = entry.MinScale ?? 1, MaxScale = entry.MaxScale ?? 1 });
                else missing++;
            }
            else if (Project!.CompositePrefabs.FirstOrDefault(c => c.Id == entry.CompositeId) is { } composite)
            {
                var first = composite.Nodes[0];
                var width = composite.Nodes.Max(n => n.X + n.Width / 2) - composite.Nodes.Min(n => n.X - n.Width / 2); var height = composite.Nodes.Max(n => n.Z + n.Height / 2) - composite.Nodes.Min(n => n.Z - n.Height / 2);
                items.Add(new BrushItem("", first.AssetId, composite.Name, "object", width, height, null, null, 0, composite.Id, null, entry.Weight, entry.MinScale ?? 1, entry.MaxScale ?? 1));
            }
            else if (entry.VariationTemplateId is { } templateId && VariationBrushItem(templateId) is { } variation) items.Add(variation with { Weight = entry.Weight, MinScale = entry.MinScale ?? 1, MaxScale = entry.MaxScale ?? 1 });
            else missing++;
        }
        if (items.Count == 0) { Say($"В наборе «{preset.Name}» нечего ставить."); return; }
        ActivePreset = preset.Id;
        BrushSettings = BrushSettings with { Spacing = preset.Spacing, ScatterRadius = preset.Scatter, Density = preset.Density, MinDistance = preset.MinDistance, PreventOverlap = preset.PreventOverlap, RotationJitter = preset.RotationJitter, ScaleJitter = preset.ScaleJitter, RandomMirror = preset.RandomMirror, Seed = preset.Seed, FixedSeed = preset.FixedSeed,
            Forbidden = SmartBrush.Forbidden(Project!, preset.ExcludedZones, preset.AllowedSurfaces, Repository.GroundMapOf(Project!)) };
        WriteSettings(); SetBrush(items);
        Say($"Кисть-набор «{preset.Name}»: деталей {items.Count}{(missing > 0 ? $", не найдено {missing}" : "")}. Alt+ведение — рисовать.");
    }
    /// <summary>A brush item that places a new variant of an object template with every stamp; its picture in the brush is the template's first part.</summary>
    public BrushItem? VariationBrushItem(string templateId)
    {
        if (Project?.VariationTemplates.FirstOrDefault(t => t.Id == templateId && t.Kind == "object") is not { } template) return null;
        var parts = template.Slots.SelectMany(s => s.Parts).Where(p => p.AssetId is not null && p.Weight > 0).ToList();
        if (parts.Count == 0) return null;
        double Left(VariationPart p) => (p.X ?? 0) - (p.Width ?? 1) / 2; double Right(VariationPart p) => (p.X ?? 0) + (p.Width ?? 1) / 2;
        var width = Math.Max(.5, parts.Max(Right) - parts.Min(Left)); var height = Math.Max(.5, parts.Max(p => p.Height ?? p.Width ?? 1));
        return new BrushItem("", parts[0].AssetId!, template.Name, "object", width, height, VariationTemplateId: template.Id);
    }
    /// <summary>The template in the brush: each click or stroke places other variants.</summary>
    public void BrushVariations(string templateId)
    {
        if (VariationBrushItem(templateId) is not { } item) { Say("В шаблоне нет частей с картинкой и весом."); return; }
        ActivePreset = null; SetBrush([item]);
        Say($"Кисть: «{item.Name}», каждый отпечаток — свой вариант. Alt+ведение — рисовать.");
    }
    /// <summary>The current mix of the brush as a named preset in the project, with its rules.</summary>
    public string? SaveBrushAsPreset(string name)
    {
        if (Brush is not { Count: > 0 } items || name.Length == 0) { Say("Выберите ассеты в библиотеке и введите название набора."); return null; }
        var s = BrushSettings;
        var preset = new BrushPreset { Id = "brush-" + Guid.NewGuid().ToString("N"), Name = name, GeneratorVersion = SmartBrush.GeneratorVersion, FixedSeed = s.FixedSeed, Seed = s.Seed, Spacing = s.Spacing, Scatter = s.ScatterRadius, Density = s.Density, MinDistance = s.MinDistance, PreventOverlap = s.PreventOverlap, RotationJitter = s.RotationJitter, ScaleJitter = s.ScaleJitter, RandomMirror = s.RandomMirror,
            Entries = [.. items.Select(item => new BrushPresetEntry { LibraryId = item.LibraryId, CompositeId = item.CompositeId, VariationTemplateId = item.VariationTemplateId, Weight = item.Weight, Enabled = true })] };
        if (!Apply([Op("brush.upsert") with { Brush = preset }], $"Набор «{name}» сохранён в проекте.")) return null;
        ActivePreset = preset.Id; return preset.Id;
    }
    public void SavePreset(BrushPreset preset) => Apply([Op("brush.upsert") with { Brush = preset with { GeneratorVersion = SmartBrush.GeneratorVersion } }], $"Набор «{preset.Name}» сохранён. Уже поставленные объекты не изменились.");
    public void RemovePreset(string id) { if (Apply([Op("brush.remove") with { DefinitionId = id }], "Набор удалён.") && ActivePreset == id) ActivePreset = null; }
    /// <summary>Stamps from the viewport brush become one command: a whole Alt+drag stroke is one Undo.</summary>
    public void PlaceStamps(IReadOnlyList<BrushStamp> stamps)
    {
        if (Project is not { } p) return;
        // A wide brush reaches over the border: only what falls inside is placed.
        if (Region is not null && Room is null) { var all = stamps.Count; stamps = [.. stamps.Where(s => InRegion(s.X, s.Z))]; if (stamps.Count == 0) { if (all > 0) Say("Это за границей области, там всё защищено."); return; } }
        var prefabs = stamps.Select(stamp => stamp.Item.Prefab).OfType<PrefabDefinition>().DistinctBy(prefab => prefab.Id)
            .Where(prefab => p.Prefabs.FirstOrDefault(x => x.Id == prefab.Id)?.Components.Graphics?.AssetId != prefab.Components.Graphics?.AssetId)
            .Select(prefab => Op("prefab.upsert") with { Prefab = prefab });
        // The hero has one starting point: a new one replaces the old in the same command.
        var composites = stamps.Where(stamp => stamp.Item.CompositeId is not null).Select(stamp => Op("composite.place") with { CompositeInstance = new CompositeInstance { Id = "inst-" + Guid.NewGuid().ToString("N"), CompositeId = stamp.Item.CompositeId!, X = stamp.X, Z = stamp.Z, Rotation = Math.Round(stamp.Rotation, 2), Scale = Math.Max(.05, stamp.Scale) } }).ToList();
        // Each stamp of a template is another variant: its seed comes from the brush seed and its place in the stroke, so a fixed seed repeats the village.
        var variations = stamps.Select((stamp, index) => (stamp, index)).Where(s => s.stamp.Item.VariationTemplateId is not null).Select(s => Op("variation.place") with { VariationInstance = new VariationInstance { Id = "var-" + Guid.NewGuid().ToString("N"), TemplateId = s.stamp.Item.VariationTemplateId!,
            Seed = Variations.SeedFor(BrushSettings.Seed * 7919 + (long)Math.Round(s.stamp.X * 10) * 31 + (long)Math.Round(s.stamp.Z * 10), s.index), GeneratorVersion = Variations.GeneratorVersion, X = s.stamp.X, Z = s.stamp.Z, Rotation = Math.Round(s.stamp.Rotation, 2), Scale = Math.Max(.05, s.stamp.Scale) } }).ToList();
        composites.AddRange(variations);
        stamps = [.. stamps.Where(stamp => stamp.Item.CompositeId is null && stamp.Item.VariationTemplateId is null)];
        var replaced = stamps.Any(stamp => stamp.Item.Kind == "spawn") ? p.Placements.Where(x => x.Kind == "spawn").Select(x => Op("object.remove") with { PlacementId = x.Id }) : [];
        var operations = composites.Concat(prefabs).Concat(replaced).Concat(stamps.Select(stamp => Op("object.place") with { Placement = new WorldPlacement
        {
            Id = "object-" + Guid.NewGuid().ToString("N"), AssetId = stamp.Item.AssetId, PrefabId = stamp.Item.PrefabId.Length > 0 ? stamp.Item.PrefabId : null, SpaceId = p.Spaces[0].Id,
            X = stamp.X, Z = stamp.Z, Width = stamp.Item.Width * stamp.Scale, Height = stamp.Item.Height * stamp.Scale, Rotation = Math.Round(stamp.Rotation, 2),
            Kind = stamp.Item.Kind, Name = stamp.Item.Name, Layer = stamp.Item.Layer, Visible = true, Locked = false, FlipX = stamp.FlipX ? true : null,
            Overrides = stamp.Item.DefinitionId is { } definition ? new PlacementOverrides { Links = new() { DefinitionId = definition } } : stamp.Item.Pouch is { } inside ? new PlacementOverrides { Pouch = inside } : null
        } })).ToList();
        Apply(operations, composites.Count == 1 && stamps.Count == 0 ? "Экземпляр поставлен." : stamps.Count + composites.Count == 1 ? $"Поставлено: {stamps[0].Item.Name}." : $"Нарисовано объектов: {stamps.Count + composites.Count} (одно «Отменить»).");
    }

    /// <summary>Brush that puts pouches with this thing in them on the map; what is inside is changed in the inspector.</summary>
    public async Task StartPlacingPouch(ItemDefinition item)
    {
        if (Project is null) return;
        try
        {
            if (await LibraryBrushItem(Library.Find(ComposerPackLibrary.PouchEntry).Entry) is not { } brush) return;
            SetBrush([brush with { Name = "Мешочек: " + (item.Name.Length > 100 ? item.Name[..100] : item.Name), Pouch = new() { Items = [new() { ItemId = item.Id, Quantity = 1 }] } }]);
            Say($"Клик по карте кладёт мешочек с «{item.Name}». Что внутри — меняется в инспекторе. ПКМ — закончить.");
        }
        catch (Exception e) when (e is IOException or InvalidDataException or KeyNotFoundException) { Say(e.Message); }
    }
    /// <summary>
    /// A world made before recipes gets those of the materials page, with the materials for them, as one command: without a recipe a thing does
    /// not enter the game. The author's own things are left for the author.
    /// </summary>
    public void CompleteRecipes()
    {
        if (Project is not { } p || ItemCatalogue.Complete(p) is not { Count: > 0 } add) return;
        Apply([.. add.Select(item => Op("item.upsert") with { Item = item })], $"Добавлены рецепты вещей ({add.Count(i => i.Kind != "material")}) и материалы ({add.Count(i => i.Kind == "material")}). Ctrl+Z отменит.");
    }
    /// <summary>A sword put together in Asset Composer becomes a thing of the world; sent again it is the same thing with its new look and blow. One Undo.</summary>
    public (bool Ok, string Message) TakeSword(string composerId, string name, string parts, int tier)
    {
        if (Project is not { } p) return (false, "В редакторе не открыт мир."); if (PlayGuard()) return (false, "В редакторе идёт игра. Остановите её и отправьте меч ещё раз.");
        var id = TheEnd.Runtime.Library.SmithGoods.ReadyId(composerId); var before = p.Items.FirstOrDefault(i => i.Id == id); name = name.Trim(); if (name.Length == 0) name = "Меч"; if (name.Length > 120) name = name[..120];
        if (id is null || TheEnd.Runtime.Library.SmithGoods.Ready(id, name, parts, tier, before) is not { } sword) return (false, "Игра ещё не знает одну из деталей этого меча.");
        if (!Apply([Op("item.upsert") with { Item = sword }], $"Меч «{name}» из Asset Composer {(before is null ? "добавлен в предметы" : "обновлён")}. Ctrl+Z отменит.")) return (false, "Редактор не принял меч: " + (Errors.Count > 0 ? Errors[^1] : "мир не сохранился."));
        return (true, before is null ? $"«{name}» теперь в предметах игры. Положите его на карту или в лавку." : $"«{name}» в игре обновлён.");
    }
    /// <summary>Every material of the page the project does not have, and the missing recipes.</summary>
    public void AddMaterials()
    {
        if (Project is not { } p) return;
        var add = ItemCatalogue.MissingMaterials(p).Concat(ItemCatalogue.Complete(p)).DistinctBy(i => i.Id).ToList();
        if (add.Count == 0) { Say("Все материалы и рецепты уже в проекте."); return; }
        Apply([.. add.Select(item => Op("item.upsert") with { Item = item })], $"Добавлено: материалов {add.Count(i => i.Kind == "material")}, рецептов {add.Count(i => i.Kind != "material")}.");
    }
    /// <summary>Weapons, armour, clothes and headgear of Tel'faren and Artalon with their recipes, two guards and an armourer, as one command.</summary>
    public void AddSouthern()
    {
        if (Project is not { } p) return; var (items, people) = TheEnd.Runtime.Library.SouthernKit.Missing(p);
        if (items.Count + people.Count == 0) { Say("Вещи и воины Тел'фарена и Арталона уже в проекте."); return; }
        Apply([.. items.Select(i => Op("item.upsert") with { Item = i }), .. people.Select(c => Op("character.upsert") with { Character = c })], $"Тел'фарен и Арталон: вещей {items.Count(i => i.Kind != "material")}, материалов {items.Count(i => i.Kind == "material")}, персонажей {people.Count}. Ctrl+Z отменит.");
    }
    /// <summary>Brush that stands a character on the map: a click places it, more clicks place copies of the same definition.</summary>
    public void StartPlacing(CharacterDefinition character, bool spawnPoint)
    {
        if (Project is not { } p) return;
        try
        {
            var marker = Repository.ImportMarker(p.Id, spawnPoint ? "spawn" : character.Role == "hostile" ? "enemy" : "npc");
            SetBrush([spawnPoint ? new("", marker.Id, "Точка появления", "spawn", 1.5, 1.5) : new("", marker.Id, character.Name, "npc", 2, 2, null, character.Id)]);
            Say(spawnPoint ? "Клик по карте ставит точку появления героя. ПКМ — отмена." : $"Клик по карте ставит «{character.Name}», ещё клик — ещё одного. ПКМ — закончить.");
        }
        catch (Exception e) when (e is IOException or InvalidDataException) { Say(e.Message); }
    }
    private static string Objects(int count) => count % 10 == 1 && count % 100 != 11 ? $"{count} объект" : count % 10 is >= 2 and <= 4 && count % 100 is < 12 or > 14 ? $"{count} объекта" : $"{count} объектов";
    /// <summary>The set without locked objects; says so when that leaves nothing to do.</summary>
    private List<WorldPlacement> EditableSelection()
    {
        var selected = SelectedPlacements; var editable = GroupEdits.Editable(selected);
        if (selected.Count > 0 && editable.Count == 0) Say("Выделенное заблокировано.");
        return editable;
    }
    public void DeleteSelected()
    {
        var editable = EditableSelection();
        if (editable.Count == 0) return;
        Apply([.. editable.Select(p => Op("object.remove") with { PlacementId = p.Id })], editable.Count == 1 ? $"Удалено: {editable[0].Name ?? editable[0].Id}." : $"Удалено: {Objects(editable.Count)}.");
    }
    public void DuplicateSelected()
    {
        var source = EditableSelection();
        if (source.Count == 0) return;
        var main = source.FirstOrDefault(p => p.Id == SelectedId) ?? source[0];
        var copies = GroupEdits.Duplicates(source, Math.Max(.5, main.Width * .3), .5, () => "object-" + Guid.NewGuid().ToString("N"));
        if (copies.Count == 0) { Say("Точка появления героя одна, её не копируют."); return; }
        if (ApplyCopies(copies, copies.Count == 1 ? "Дубликат создан." : $"Создано копий: {copies.Count}.") is { } made) Selection.Replace(made);
    }
    /// <summary>A gesture on the map becomes one command for the whole set: one Undo.</summary>
    public void TransformSelection(GroupChange change, string? primaryId = null, double? primaryWidth = null, double? primaryHeight = null)
    {
        var editable = EditableSelection();
        if (editable.Count == 0) return;
        // The map computes in single precision; the edge of the world is checked again on the exact coordinates.
        if (change.Mode == "move" && Project is { } world)
        {
            var edge = Rooms.Around(world, editable[0].X, editable[0].Z) is { } room ? Rooms.Box(room) : (Left: 0, Top: 0, Right: world.Spaces[0].Width, Bottom: world.Spaces[0].Depth);
            var (dx, dz) = GroupEdits.ClampMove([.. editable.Select(p => (p.X - edge.Left, p.Z - edge.Top))], edge.Right - edge.Left, edge.Bottom - edge.Top, change.Dx, change.Dz);
            change = change with { Dx = dx, Dz = dz };
        }
        var label = change.Mode switch { "scale" => "Масштаб", "rotate" => "Поворот", _ => "Перемещено" };
        var operations = editable.Select(p =>
        {
            var next = GroupEdits.Apply(p, change);
            // A snapped size of the object under the handle is exact, not a product.
            if (p.Id == primaryId && primaryWidth is { } width && primaryHeight is { } height) next = next with { Width = width, Height = height };
            return Op("object.transform") with { Placement = next };
        }).ToList();
        // All objects of an instance moved together: the instance moves with them, so none of them counts as changed locally.
        var moving = editable.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        var instances = Project is { } project ? project.CompositeInstances.Where(i => project.Placements.Where(p => p.CompositeInstanceId == i.Id).All(p => moving.Contains(p.Id)) && project.Placements.Any(p => p.CompositeInstanceId == i.Id)).Select(i => Op("composite.instance.set") with { CompositeInstance = CompositePrefabs.Apply(i, change) }) : [];
        Apply([.. operations, .. instances], editable.Count > 1 ? $"{label}: {Objects(editable.Count)}." : null);
    }
    public string? CreateFolder(string name, string? parent = null)
    {
        if (Project is not { } project) return null;
        var folder = new SceneFolder { Id = "folder-" + Guid.NewGuid().ToString("N"), Name = name, Order = project.SceneFolders.Count == 0 ? 0 : project.SceneFolders.Max(f => f.Order) + 1, ParentFolderId = parent };
        return Apply([Op("folder.upsert") with { Folder = folder }], $"Папка «{name}» создана.") ? folder.Id : null;
    }
    public void ChangeFolder(SceneFolder folder, string done) => Apply([Op("folder.upsert") with { Folder = folder }], done);
    public void RemoveFolder(string id) => Apply([Op("folder.remove") with { DefinitionId = id }], "Папка удалена, содержимое поднято на уровень выше.");
    /// <summary>All selected objects into a folder (or out to the top with null), one Undo. Their position in the world does not change.</summary>
    public void MoveSelectionToFolder(string? folder)
    {
        if (Project is not { } project) return;
        var moving = project.Placements.Where(p => Selection.Contains(p.Id) && p.FolderId != folder).ToList();
        if (moving.Count > 0) Apply([.. moving.Select(p => Op("object.transform") with { Placement = p with { FolderId = folder } })], $"В папку перенесено: {Objects(moving.Count)}.");
    }
    /// <summary>Ctrl+G: the selected objects become one group. Each stays an ordinary, editable object.</summary>
    public void GroupSelection()
    {
        if (Project is not { } project) return;
        var members = GroupEdits.Editable(SelectedPlacements);
        if (members.Count < 2) { Say("Для группы нужно выделить хотя бы два незаблокированных объекта."); return; }
        var group = new SceneGroup { Id = "group-" + Guid.NewGuid().ToString("N"), Name = $"Группа {project.SceneGroups.Count + 1}" };
        var dropped = members.Select(p => p.GroupId).OfType<string>().Distinct().Where(old => project.Placements.Where(p => p.GroupId == old).All(p => Selection.Contains(p.Id)));
        Apply([Op("group.upsert") with { Group = group }, .. members.Select(p => Op("object.transform") with { Placement = p with { GroupId = group.Id } }), .. dropped.Select(old => Op("group.remove") with { DefinitionId = old })],
            $"Создана {group.Name}: {Objects(members.Count)}.");
    }
    /// <summary>Ctrl+Shift+G: the groups of the selected objects end; the objects stay where they are.</summary>
    public void UngroupSelection()
    {
        if (Project is not { } project) return;
        var groups = project.Placements.Where(p => Selection.Contains(p.Id)).Select(p => p.GroupId).OfType<string>().Distinct().Where(id => project.SceneGroups.Any(g => g.Id == id)).ToList();
        if (groups.Count == 0) { Say("В выделении нет групп."); return; }
        Apply([.. groups.Select(id => Op("group.remove") with { DefinitionId = id })], "Группа расформирована, объекты остались.");
    }
    /// <summary>Copies with their own groups and instances, one command. Returns the new IDs.</summary>
    private List<string>? ApplyCopies(IReadOnlyList<WorldPlacement> copies, string done)
    {
        var (remapped, groups, instances) = SceneStructure.RemapCopies(copies, Project!, () => "group-" + Guid.NewGuid().ToString("N"), () => "inst-" + Guid.NewGuid().ToString("N"));
        return Apply([.. groups.Select(g => Op("group.upsert") with { Group = g }), .. instances.Select(i => Op("composite.instance.set") with { CompositeInstance = i }), .. remapped.Select(p => Op("object.place") with { Placement = p })], done) ? [.. remapped.Select(p => p.Id)] : null;
    }
    public string? CreateComposite(string name)
    {
        var members = GroupEdits.Editable(SelectedPlacements).Where(p => p.Kind != "spawn").ToList();
        if (members.Count < 2 || name.Length == 0) { Say("Для составного prefab выделите хотя бы два незаблокированных объекта и введите название."); return null; }
        var source = CompositePrefabs.FromSelection(members, "composite-" + Guid.NewGuid().ToString("N"), name);
        return Apply([Op("composite.upsert") with { Composite = source }], $"Создан составной prefab «{name}» из {Objects(members.Count)}. Исходные объекты не изменились.") ? source.Id : null;
    }
    public void SaveCompositeSource(CompositePrefab source)
    {
        if (Project is not { } project) return;
        var (_, update) = CompositePrefabs.Upsert(project, source);
        var notes = new List<string> { $"Обновлено экземпляров: {update.Instances}" };
        if (update.FieldsKept > 0) notes.Add($"местных значений сохранено: {update.FieldsKept}");
        if (update.NodesAdded > 0) notes.Add($"деталей добавлено: {update.NodesAdded}");
        if (update.ObjectsRemoved > 0) notes.Add($"деталей убрано: {update.ObjectsRemoved}");
        if (update.ObjectsOrphaned > 0) notes.Add($"изменённых вручную деталей осталось свободными: {update.ObjectsOrphaned}");
        Apply([Op("composite.upsert") with { Composite = source }], string.Join(", ", notes) + ".");
    }
    public void RemoveComposite(string id, bool detachAll)
    {
        if (Project is not { } project) return;
        var detach = detachAll ? project.CompositeInstances.Where(i => i.CompositeId == id).Select(i => Op("composite.detach") with { DefinitionId = i.Id }) : [];
        Apply([.. detach, Op("composite.remove") with { DefinitionId = id }], detachAll ? "Составной prefab удалён, объекты на карте стали свободными." : "Составной prefab удалён.");
    }
    // ---------- Variation templates: houses, doors, trees, NPCs from parts and a seed ----------
    public string? CreateVariationTemplate(string name, string kind)
    {
        if (Project is null || name.Length == 0) { Say("Введите название шаблона."); return null; }
        var id = "variation-" + Guid.NewGuid().ToString("N")[..12];
        var members = kind == "object" ? GroupEdits.Editable(SelectedPlacements).Where(p => p.Kind is null or "object").ToList() : [];
        if (kind == "object" && members.Count == 0) { Say("Выделите на карте объекты, из которых собрать шаблон: каждый станет слотом."); return null; }
        var template = kind == "object" ? Variations.FromSelection(members, id, name)
            : new VariationTemplate { Id = id, Name = name, Kind = "character", Revision = 1, Palettes = [], Slots = [] };
        if (kind == "character") template = Variations.AddSlot(Variations.AddSlot(Variations.AddSlot(template, "Образ", "look"), "Оружие", "token_main"), "Одежда", "token_torso");
        return Apply([Op("variation.upsert") with { VariationTemplate = template }], kind == "object" ? $"Шаблон «{name}»: слотов {template.Slots.Count}. Добавляйте варианты в слоты." : $"Шаблон персонажа «{name}»: заполните образ, оружие и одежду.") ? id : null;
    }
    public bool SaveVariationTemplate(VariationTemplate template, string? done = null) => Apply([Op("variation.upsert") with { VariationTemplate = template }], done ?? $"Шаблон «{template.Name}» сохранён. Экземпляры на карте обновлены, правки вручную сохранены.");
    public void RemoveVariationTemplate(string id) => Apply([Op("variation.remove") with { DefinitionId = id }], "Шаблон удалён.");
    public void AddSelectedAsVariant(VariationTemplate template, string slotId)
    {
        if (Selected is not { } picked || SelectedPlacements.Count != 1) { Say("Выделите на карте один объект: он станет ещё одним вариантом слота."); return; }
        SaveVariationTemplate(Variations.AddPart(template, slotId, picked), $"«{picked.Name ?? picked.AssetId}» — новый вариант слота.");
    }
    public void ReseedVariation(string instanceId)
    {
        if (Project?.VariationInstances.FirstOrDefault(i => i.Id == instanceId) is not { } instance) return;
        Apply([Op("variation.instance.set") with { VariationInstance = instance with { Seed = Variations.NextSeed(instance.Seed) } }], "Другой вариант.");
    }
    public void DetachVariation(string instanceId) => Apply([Op("variation.detach") with { DefinitionId = instanceId }], "Экземпляр отсоединён: объекты и вид остались, шаблон на них больше не влияет.");
    /// <summary>A character gets a look from a template: a new instance, or one another character already has, so the copies look alike (Р19).</summary>
    public void AssignVariation(string characterId, string templateId, string? sharedInstanceId)
    {
        if (Project is not { } p || p.Characters.FirstOrDefault(c => c.Id == characterId) is not { } character) return;
        var operations = new List<EditOperation>();
        var instanceId = sharedInstanceId;
        if (instanceId is null)
        {
            instanceId = "look-" + Guid.NewGuid().ToString("N")[..12];
            operations.Add(Op("variation.place") with { VariationInstance = new VariationInstance { Id = instanceId, TemplateId = templateId, Seed = Random.Shared.NextInt64(0, uint.MaxValue), GeneratorVersion = Variations.GeneratorVersion } });
        }
        operations.Add(Op("character.upsert") with { Character = character with { VariationInstanceId = instanceId } });
        Apply(operations, sharedInstanceId is null ? $"«{character.Name}» получил свой вариант." : $"«{character.Name}» выглядит как копия.");
    }
    public void ClearVariation(string characterId)
    {
        if (Project?.Characters.FirstOrDefault(c => c.Id == characterId) is not { } character) return;
        Apply([Op("character.upsert") with { Character = character with { VariationInstanceId = null } }], $"«{character.Name}» больше не берёт вид из шаблона.");
    }
    public void DetachInstance(string id) => Apply([Op("composite.detach") with { DefinitionId = id }], "Экземпляр отсоединён: объекты на месте, основа на них больше не влияет.");
    public void RevertCompositeChild(WorldPlacement child)
    {
        if (Project is not { } project || project.CompositeInstances.FirstOrDefault(i => i.Id == child.CompositeInstanceId) is not { } instance
            || project.CompositePrefabs.FirstOrDefault(c => c.Id == instance.CompositeId)?.Nodes.FirstOrDefault(n => n.NodeId == child.CompositeNodeId) is not { } node) return;
        var expected = CompositePrefabs.Expected(project, instance, node, child.Id);
        Apply([Op("object.transform") with { Placement = expected with { Visible = child.Visible, Locked = child.Locked, FolderId = child.FolderId } }], "Деталь снова как в основе.");
    }
    public void ApplyChildToSource(WorldPlacement child)
    {
        if (Project is not { } project || project.CompositeInstances.FirstOrDefault(i => i.Id == child.CompositeInstanceId) is not { } instance
            || project.CompositePrefabs.FirstOrDefault(c => c.Id == instance.CompositeId) is not { } source) return;
        SaveCompositeSource(CompositePrefabs.WithNodeFrom(source, instance, child));
    }
    public void StartPlacingComposite(string id)
    {
        if (Project?.CompositePrefabs.FirstOrDefault(c => c.Id == id) is not { } source) return;
        var first = source.Nodes[0];
        var width = source.Nodes.Max(n => n.X + n.Width / 2) - source.Nodes.Min(n => n.X - n.Width / 2); var height = source.Nodes.Max(n => n.Z + n.Height / 2) - source.Nodes.Min(n => n.Z - n.Height / 2);
        SetBrush([new BrushItem("", first.AssetId, source.Name, "object", width, height, null, null, 0, id)]);
        Say($"Клик по карте ставит «{source.Name}», ещё клик — ещё один. ПКМ — закончить.");
    }
    private string? clipboard;
    public bool HasClipboard => clipboard is not null;
    public void CopySelection()
    {
        var count = GroupEdits.Editable(SelectedPlacements).Count(p => p.Kind != "spawn");
        if (count == 0) { Say("Копировать нечего: заблокированные объекты и точка появления не копируются."); return; }
        clipboard = GroupEdits.Copy(SelectedPlacements); Say($"Скопировано: {Objects(count)}.");
    }
    public void CutSelection() { CopySelection(); if (HasClipboard && SelectedPlacements.Count > 0) DeleteSelected(); }
    /// <summary>The set from the clipboard, to the point or a step aside. One command, one Undo.</summary>
    public void Paste((double X, double Z)? at = null)
    {
        if (clipboard is null || Project is not { } project) { Say("Буфер пуст."); return; }
        if (at is null && Room is { } room) at = (room.X + room.Width / 2, room.Z + room.Depth / 2); // copied in the world, pasted by the menu: into the room that is open
        var (placed, skipped) = GroupEdits.Paste(clipboard, project, at, () => "object-" + Guid.NewGuid().ToString("N"));
        var note = skipped > 0 ? $" Пропущено: {skipped}, нет такой картинки в этом проекте." : "";
        if (placed.Count == 0) { Say("Вставить нечего." + note); return; }
        if (ApplyCopies(placed, $"Вставлено: {Objects(placed.Count)}.{note}") is { } made) Selection.Replace(made);
    }
    public void ApplyToSelection(IReadOnlyList<WorldPlacement> next, string done)
    {
        var current = SelectedPlacements.ToDictionary(p => p.Id);
        var changed = next.Where(p => !current.TryGetValue(p.Id, out var old) || old != p).ToList();
        if (changed.Count == 0) { Say("Уже на месте."); return; }
        Apply([.. changed.Select(p => Op("object.transform") with { Placement = p })], done);
    }
    /// <summary>The same flag for the whole set, one Undo.</summary>
    public void SetSelectionLocked(bool locked)
    {
        var changing = SelectedPlacements.Where(p => (p.Locked == true) != locked).ToList();
        if (changing.Count > 0) Apply([.. changing.Select(p => Op("object.transform") with { Placement = p with { Locked = locked } })], $"{(locked ? "Заблокировано" : "Разблокировано")}: {Objects(changing.Count)}.");
    }
    public void UpdatePlacement(WorldPlacement placement, string? done = null) => Apply([Op("object.transform") with { Placement = placement }], done);
}
