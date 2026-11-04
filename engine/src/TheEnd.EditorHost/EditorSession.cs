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
public sealed class EditorSession(ProjectRepository repository, PackageSessions sessions, ComposerPackLibrary library, SpriteStills stills)
{
    public ProjectRepository Repository { get; } = repository;
    public PackageSessions Sessions { get; } = sessions;
    public ComposerPackLibrary Library { get; } = library;
    public SpriteStills Stills { get; } = stills;
    public ProjectSnapshot? Snapshot { get; private set; }
    public ProjectDocument? Project => Snapshot?.Project;
    public string? SelectedId { get; private set; }
    public WorldPlacement? Selected => Project?.Placements.FirstOrDefault(p => p.Id == SelectedId);
    public string? PlaySessionId { get; set; }
    public event Action? ProjectChanged;
    public event Action? SelectionChanged;
    public event Action<string>? Status;
    public event Action<IReadOnlyList<BrushItem>?>? BrushChanged;
    public BrushSettings BrushSettings { get; private set; } = LoadBrushSettings();
    public IReadOnlyList<BrushItem>? Brush { get; private set; }

    private static readonly string SettingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TheEnd", "editor-settings.json");
    private sealed record Settings(string? LastProject, BrushSettings Brush);
    private static Settings ReadSettings()
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath)) ?? new(null, new(0, 0, .15, true, 0)); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(null, new(0, 0, .15, true, 0)); }
    }
    private static BrushSettings LoadBrushSettings() => ReadSettings().Brush;
    private void WriteSettings()
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!); File.WriteAllText(SettingsPath, JsonSerializer.Serialize(new Settings(Project?.Id, BrushSettings))); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public void Say(string text) => Status?.Invoke(text);

    public void OpenLastOrFirst()
    {
        var list = Repository.List();
        var last = ReadSettings().LastProject;
        var id = list.FirstOrDefault(p => p.Id == last)?.Id ?? list.FirstOrDefault()?.Id;
        if (id is not null) Open(id); else Show(Repository.Create(new() { Name = "Новый мир", Width = 128, Depth = 128 }));
    }
    public void Open(string id)
    {
        Show(Repository.Open(id)); SelectedId = null; SelectionChanged?.Invoke();
        if (Repository.LostHistorySnapshots(id) is > 0 and var lost) Say($"Проект открыт. Часть истории Undo не прочитана (снимков: {lost}), отменить можно меньше шагов.");
    }
    public void CreateProject(string name, double width, double depth) { Show(Repository.Create(new() { Name = name, Width = width, Depth = depth })); }
    public void Reload() { if (Project is { } p) Show(Repository.Open(p.Id)); }

    private void Show(ProjectSnapshot snapshot)
    {
        var changedProject = Snapshot?.Project.Id != snapshot.Project.Id;
        Snapshot = snapshot;
        if (changedProject) { WriteSettings(); SetBrush(null); }
        if (SelectedId is not null && snapshot.Project.Placements.All(p => p.Id != SelectedId)) { SelectedId = null; SelectionChanged?.Invoke(); }
        ProjectChanged?.Invoke();
    }

    /// <summary>While the game runs the author's project is not to be changed from anywhere in the editor; the game plays its own copy.</summary>
    private bool PlayGuard() { if (PlaySessionId is null) return false; Say("Идёт игра: мир редактируется после остановки (Esc)."); return true; }

    /// <summary>One editor command (one Undo step). Returns false and reports the reason when rejected.</summary>
    public bool Apply(IReadOnlyList<EditOperation> operations, string? done = null)
    {
        if (PlayGuard() || Project is not { } p || operations.Count == 0) return false;
        try
        {
            var response = Repository.Apply(new EditorCommand { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = p.Id,
                ExpectedRevision = p.Revision, Type = "editor.batch", Operations = [.. operations] });
            if (!response.Result.Accepted) { Say("Отклонено: " + string.Join("; ", response.Result.Diagnostics.Select(d => d.Message))); Snapshot = response.Snapshot; ProjectChanged?.Invoke(); return false; }
            Show(response.Snapshot); if (done is not null) Say(done); return true;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { Say("Не сохранено: " + e.Message); return false; }
    }
    public void Undo() => History("editor.undo", "Отменено.");
    public void Redo() => History("editor.redo", "Повторено.");
    private void History(string type, string done)
    {
        if (PlayGuard() || Project is not { } p) return;
        if (type == "editor.undo" ? Snapshot?.CanUndo != true : Snapshot?.CanRedo != true) { Say("История пуста."); return; }
        try
        {
            var response = Repository.Apply(new EditorCommand { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = p.Id,
                ExpectedRevision = p.Revision, Type = type, Operations = [] });
            Show(response.Snapshot); Say(response.Result.Accepted ? done : response.Result.Diagnostics.FirstOrDefault()?.Message ?? "Не выполнено.");
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { Say("Не сохранено: " + e.Message); }
    }
    public void Save() { if (PlayGuard()) return; if (Project is { } p) { Show(Repository.Save(p.Id, p.Revision)); Say("Проект сохранён."); } }

    public void Select(string? id)
    {
        id = string.IsNullOrEmpty(id) ? null : id;
        if (SelectedId == id) return;
        SelectedId = id; SelectionChanged?.Invoke();
    }

    public string? SelectedZoneId { get; private set; }
    public event Action? ZoneSelectionChanged;
    /// <summary>Ask the map to show something: ("zone" | objective type, id).</summary>
    public event Action<string, string>? FocusRequested;
    public void SelectZone(string? id, bool focus = false)
    {
        id = string.IsNullOrEmpty(id) ? null : id;
        if (SelectedZoneId != id) { SelectedZoneId = id; ZoneSelectionChanged?.Invoke(); }
        if (focus && id is not null) FocusRequested?.Invoke("zone", id);
    }
    public void FocusTarget(string type, string id) => FocusRequested?.Invoke(type, id);

    public void SetBrush(IReadOnlyList<BrushItem>? items) { Brush = items is { Count: > 0 } ? items : null; BrushChanged?.Invoke(Brush); }
    public void SetBrushSettings(BrushSettings settings) { BrushSettings = settings; WriteSettings(); BrushChanged?.Invoke(Brush); }

    public static EditOperation Op(string type) => new() { Type = type, Name = null, Width = null, Depth = null, AssetId = null };

    /// <summary>Brush item for a library entry: stages the still and prepares the shared prefab. Choosing an asset changes nothing in the project; the prefab arrives with the first stamp.</summary>
    public async Task<BrushItem?> LibraryBrushItem(LibraryEntry entry)
    {
        if (Project is not { } p) return null;
        var source = Library.Find(entry.Id);
        var png = await Stills.StillAsync(source.File, source.X, source.Y, source.Width, source.Height, 1024);
        var asset = Repository.ImportLibraryStill(p.Id, png);
        var prefabId = ("prefab-lib-" + entry.Id)[..Math.Min(100, ("prefab-lib-" + entry.Id).Length)];
        var layer = entry.Category == "surface" ? WorldLaw.GroundLayer : 0;
        var existing = Project!.Prefabs.FirstOrDefault(x => x.Id == prefabId);
        if (existing?.Components.Graphics?.AssetId != asset.Id)
        {
            var physics = existing?.Components.Physics ?? ComposerPackLibrary.FootprintFor(entry, entry.WorldWidth);
            var prefab = new PrefabDefinition { Id = prefabId, Name = existing?.Name ?? entry.Name, Kind = existing?.Kind ?? "object",
                Components = (existing?.Components ?? new PrefabComponents()) with { Graphics = new() { AssetId = asset.Id, DefaultClip = "", Autoplay = false }, Physics = physics } };
            return new(prefabId, asset.Id, entry.Name, "object", entry.WorldWidth, entry.Height ?? entry.WorldWidth * entry.Aspect, prefab, null, layer);
        }
        return new(prefabId, asset.Id, entry.Name, "object", entry.WorldWidth, entry.Height ?? entry.WorldWidth * entry.Aspect, existing, null, layer);
    }

    /// <summary>Stamps from the viewport brush become one command: a whole Alt+drag stroke is one Undo.</summary>
    public void PlaceStamps(IReadOnlyList<BrushStamp> stamps)
    {
        if (Project is not { } p) return;
        var prefabs = stamps.Select(stamp => stamp.Item.Prefab).OfType<PrefabDefinition>().DistinctBy(prefab => prefab.Id)
            .Where(prefab => p.Prefabs.FirstOrDefault(x => x.Id == prefab.Id)?.Components.Graphics?.AssetId != prefab.Components.Graphics?.AssetId)
            .Select(prefab => Op("prefab.upsert") with { Prefab = prefab });
        // The hero has one starting point: a new one replaces the old in the same command.
        var replaced = stamps.Any(stamp => stamp.Item.Kind == "spawn") ? p.Placements.Where(x => x.Kind == "spawn").Select(x => Op("object.remove") with { PlacementId = x.Id }) : [];
        var operations = prefabs.Concat(replaced).Concat(stamps.Select(stamp => Op("object.place") with { Placement = new WorldPlacement
        {
            Id = "object-" + Guid.NewGuid().ToString("N"), AssetId = stamp.Item.AssetId, PrefabId = stamp.Item.PrefabId.Length > 0 ? stamp.Item.PrefabId : null, SpaceId = p.Spaces[0].Id,
            X = stamp.X, Z = stamp.Z, Width = stamp.Item.Width * stamp.Scale, Height = stamp.Item.Height * stamp.Scale, Rotation = Math.Round(stamp.Rotation, 2),
            Kind = stamp.Item.Kind, Name = stamp.Item.Name, Layer = stamp.Item.Layer, Visible = true, Locked = false, FlipX = stamp.FlipX ? true : null,
            Overrides = stamp.Item.DefinitionId is { } definition ? new PlacementOverrides { Links = new() { DefinitionId = definition } } : null
        } })).ToList();
        Apply(operations, stamps.Count == 1 ? $"Поставлено: {stamps[0].Item.Name}." : $"Нарисовано объектов: {stamps.Count} (одно «Отменить»).");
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
    public void DeleteSelected()
    {
        if (Selected is not { } s) return;
        if (Apply([Op("object.remove") with { PlacementId = s.Id }], $"Удалено: {s.Name ?? s.Id}.")) Select(null);
    }
    public void DuplicateSelected()
    {
        if (Selected is not { } s) return;
        var copy = s with { Id = "object-" + Guid.NewGuid().ToString("N"), X = s.X + Math.Max(.5, s.Width * .3), Z = s.Z + .5, Locked = false };
        if (Apply([Op("object.place") with { Placement = copy }], "Дубликат создан.")) Select(copy.Id);
    }
    public void UpdatePlacement(WorldPlacement placement, string? done = null) => Apply([Op("object.transform") with { Placement = placement }], done);
}
