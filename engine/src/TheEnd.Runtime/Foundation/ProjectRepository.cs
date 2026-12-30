using System.Text.RegularExpressions;
using System.Runtime.CompilerServices;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Foundation;

// Persistence metadata is internal; transport DTOs come exclusively from schema.
public sealed record EditorReceipt(EditorCommand Command, CommandResult Result);
public sealed record ProjectStore(ProjectDocument Project, List<ProjectDocument> Undo, List<ProjectDocument> Redo, List<EditorReceipt> Receipts);
public sealed record ProjectStoreFile(int FormatVersion, ProjectDocument Project, List<string> UndoSnapshots, List<string> RedoSnapshots, List<EditorReceipt> Receipts);

public sealed class ProjectRepository(string root)
{
    private const int MaxUndoSnapshots = 50;
    private const int MaxCommandReceipts = 256;
    private const int StepsInMemory = 4;
    /// <summary>
    /// One step of Undo or Redo. On disk it is a whole project; in memory only its name, and the project is read when the author
    /// steps onto it. The few nearest steps stay in memory, so ordinary Undo does not wait for the disk.
    /// </summary>
    private sealed class HistoryStep(ProjectDocument? project, string? hash) { public ProjectDocument? Project = project; public string? Hash = hash; }
    private sealed record WorkingStore(ProjectDocument Project, List<HistoryStep> Undo, List<HistoryStep> Redo, List<EditorReceipt> Receipts);
    private readonly HashSet<string> legacyProjects = [];
    private readonly Dictionary<string, HashSet<string>> keptHistory = []; // the snapshots each project file names now
    private readonly Dictionary<string, int> lostHistory = [];
    /// <summary>History snapshots that could not be read on the last load. The project opened without them.</summary>
    public int LostHistorySnapshots(string id) { lock (gate) { _ = Load(id); return lostHistory.GetValueOrDefault(id); } }
    private readonly object gate = new();
    private readonly Dictionary<string, (long Ticks, long Length, WorkingStore Store)> stores = [];
    public string Root { get; } = Path.GetFullPath(root);
    private static string NewId(string prefix) => prefix + "-" + Guid.NewGuid().ToString("N");
    public static void CheckId(string id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > 100 || !Regex.IsMatch(id, "^[a-zA-Z0-9_-]+$")) throw new InvalidDataException("Некорректный ID.");
    }
    public string DirectoryFor(string id) { CheckId(id); return Path.Combine(Root, id); }
    private string StorePath(string id) => Path.Combine(DirectoryFor(id), "project.json");
    private WorkingStore Load(string id)
    {
        var file = new FileInfo(StorePath(id));
        if (stores.TryGetValue(id, out var cached) && file.Exists && file.LastWriteTimeUtc.Ticks == cached.Ticks && file.Length == cached.Length) return cached.Store;
        var json = File.ReadAllText(file.FullName);
        using var envelope = JsonDocument.Parse(json);
        var legacy = !envelope.RootElement.TryGetProperty("formatVersion", out _);
        WorkingStore store = null!;
        if (legacy)
        {
            legacyProjects.Add(id); var old = ContractJson.Read<ProjectStore>(json);
            if (old.Undo.Concat(old.Redo).Any(p => p.Id != id)) throw new InvalidDataException("Некорректная история.");
            store = new(old.Project, old.Undo.Select(p => new HistoryStep(p, null)).ToList(), old.Redo.Select(p => new HistoryStep(p, null)).ToList(), old.Receipts);
        }
        else legacyProjects.Remove(id);
        if (!legacy)
        {
            var disk = ContractJson.Read<ProjectStoreFile>(json);
            if (disk.FormatVersion != 2) throw new InvalidDataException("Неизвестный формат истории проекта.");
            // The project itself is intact, so a lost snapshot only shortens Undo: steps are kept back to the first gap.
            // Their contents are checked when they are used: reading fifty projects made a continent slow to open.
            List<HistoryStep> Usable(List<string> hashes)
            {
                var usable = new List<HistoryStep>();
                for (var i = hashes.Count - 1; i >= 0 && Regex.IsMatch(hashes[i], "^[a-f0-9]{64}$") && File.Exists(Path.Combine(DirectoryFor(id), "history", hashes[i] + ".json")); i--) usable.Insert(0, new(null, hashes[i]));
                return usable;
            }
            var undo = Usable(disk.UndoSnapshots); var redo = Usable(disk.RedoSnapshots);
            lostHistory[id] = disk.UndoSnapshots.Count + disk.RedoSnapshots.Count - undo.Count - redo.Count;
            store = new(disk.Project, undo, redo, disk.Receipts);
            // Only what opened: a damaged history stays on disk as it is.
            keptHistory[id] = undo.Concat(redo).Select(step => step.Hash!).ToHashSet(StringComparer.Ordinal);
        }
        if (store.Project.Id != id) throw new InvalidDataException("ID проекта не совпадает.");
        TrimOldest(store.Undo, MaxUndoSnapshots); TrimOldest(store.Redo, MaxUndoSnapshots); TrimOldest(store.Receipts, MaxCommandReceipts);
        Validate(store.Project);
        // Historical snapshots are validated when they become current during Undo/Redo, not on every load.
        // Opening never rewrites a current-format project: trimmed history reaches disk with the next edit.
        // Only the old format is converted here, and Persist keeps an exact backup of it first.
        if (legacy) Persist(store);
        else stores[id] = (file.LastWriteTimeUtc.Ticks, file.Length, store);
        return store;
    }
    /// <summary>The project of a step; null when its file is gone, damaged or belongs to another project.</summary>
    private ProjectDocument? ReadStep(ProjectDocument current, HistoryStep step)
    {
        if (step.Project is not null) return step.Project;
        try
        {
            var bytes = File.ReadAllBytes(Path.Combine(DirectoryFor(current.Id), "history", step.Hash + ".json"));
            if (Convert.ToHexStringLower(SHA256.HashData(bytes)) != step.Hash) return null;
            var project = JsonSerializer.Deserialize<ProjectDocument>(bytes, ContractJson.Options);
            if (project is null || project.Id != current.Id) return null;
            // It was read with its own copy of the land: strokes that are still on the map become the same ones again.
            var strokes = current.TerrainStrokes.ToDictionary(stroke => stroke.Id, StringComparer.Ordinal);
            for (var i = 0; i < project.TerrainStrokes.Count; i++)
            {
                var stroke = project.TerrainStrokes[i];
                if (strokes.TryGetValue(stroke.Id, out var known) && known with { Points = stroke.Points } == stroke && known.Points.SequenceEqual(stroke.Points)) project.TerrainStrokes[i] = known;
            }
            return project;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }
    private static bool TrimOldest<T>(List<T> items, int limit)
    {
        if (items.Count <= limit) return false;
        items.RemoveRange(0, items.Count - limit); return true;
    }
    private void Persist(WorkingStore store)
    {
        TrimOldest(store.Undo, MaxUndoSnapshots); TrimOldest(store.Redo, MaxUndoSnapshots); TrimOldest(store.Receipts, MaxCommandReceipts);
        var directory = DirectoryFor(store.Project.Id);
        var historyDirectory = Path.Combine(directory, "history"); Directory.CreateDirectory(historyDirectory);
        string History(HistoryStep step)
        {
            if (step.Hash is not null) return step.Hash;
            var bytes = Encoding.UTF8.GetBytes(ContractJson.Write(step.Project!));
            var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
            var path = Path.Combine(historyDirectory, hash + ".json");
            if (!File.Exists(path)) AtomicJsonFile.WriteBytes(path, bytes);
            return step.Hash = hash;
        }
        var disk = new ProjectStoreFile(2, store.Project, store.Undo.Select(History).ToList(), store.Redo.Select(History).ToList(), store.Receipts);
        var storePath = StorePath(store.Project.Id);
        if (legacyProjects.Contains(store.Project.Id) && File.Exists(storePath) && !File.Exists(storePath + ".legacy-backup")) File.Copy(storePath, storePath + ".legacy-backup");
        AtomicJsonFile.Write(storePath, ContractJson.Write(disk));
        legacyProjects.Remove(store.Project.Id);
        foreach (var far in store.Undo.SkipLast(StepsInMemory).Concat(store.Redo.SkipLast(StepsInMemory))) far.Project = null; // safely on disk by now
        // A step that left Undo can never be reached again: its file goes, after the project that no longer names it is safely written.
        var kept = disk.UndoSnapshots.Concat(disk.RedoSnapshots).ToHashSet(StringComparer.Ordinal);
        if (keptHistory.TryGetValue(store.Project.Id, out var before))
            foreach (var gone in before.Where(hash => !kept.Contains(hash)))
                try { File.Delete(Path.Combine(historyDirectory, gone + ".json")); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        keptHistory[store.Project.Id] = kept;
        var file = new FileInfo(storePath);
        stores[store.Project.Id] = (file.LastWriteTimeUtc.Ticks, file.Length, store);
    }
    /// <summary>
    /// A defensive copy that shares the painted strokes: a stroke is never changed after it is made, and a continent has
    /// thousands, so fifty steps of Undo keep one copy of the land instead of fifty.
    /// </summary>
    private static ProjectDocument Clone(ProjectDocument p) => ContractJson.CloneTrusted(p with { TerrainStrokes = [] }) with { TerrainStrokes = [.. p.TerrainStrokes] };
    private static ProjectSnapshot Snapshot(WorkingStore s) => new() { Project = Clone(s.Project), CanUndo = s.Undo.Count > 0, CanRedo = s.Redo.Count > 0 };
    public ProjectSnapshot Create(NewProjectRequest request)
    {
        lock (gate)
        {
            ContractJson.Read<NewProjectRequest>(ContractJson.Write(request));
            var p = new ProjectDocument { SchemaVersion = 1, Id = NewId("project"), Name = request.Name.Trim(), Revision = 0,
                Spaces = [new() { Id = "world-main", Width = request.Width, Depth = request.Depth, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [] };
            Validate(p);
            Directory.CreateDirectory(DirectoryFor(p.Id));
            var s = new WorkingStore(p, [], [], []); Persist(s); return Snapshot(s);
        }
    }
    public List<ProjectListEntry> List()
    {
        lock (gate)
        {
            if (!Directory.Exists(Root)) return [];
            // One damaged project must not take the others with it: it leaves the list and shows up in Damaged().
            var list = new List<ProjectListEntry>();
            foreach (var directory in Directory.GetDirectories(Root).Where(d => File.Exists(Path.Combine(d, "project.json"))))
            {
                try { var p = Load(Path.GetFileName(directory)).Project; list.Add(new ProjectListEntry { Id = p.Id, Name = p.Name, Revision = p.Revision }); }
                catch (Exception e) when (e is IOException or InvalidDataException or JsonException or UnauthorizedAccessException) { }
            }
            return list;
        }
    }
    public ProjectSnapshot Open(string id) { lock (gate) return Snapshot(Load(id)); }
    public DrawList BuildPresentation(string id, int actors) { lock (gate) return ProjectPresentation.BuildValidated(Load(id).Project, actors); }
    public const int RecoveryEveryRevisions = 5, RecoveryKept = 10;
    /// <summary>Projects whose file cannot be read. Nothing is done to them on its own: the author decides.</summary>
    public List<string> Damaged()
    {
        lock (gate)
        {
            if (!Directory.Exists(Root)) return [];
            var damaged = new List<string>();
            foreach (var directory in Directory.GetDirectories(Root).Where(d => File.Exists(Path.Combine(d, "project.json"))))
            {
                try { _ = Load(Path.GetFileName(directory)); }
                catch (Exception e) when (e is IOException or InvalidDataException or JsonException or UnauthorizedAccessException) { damaged.Add(Path.GetFileName(directory)); }
            }
            return damaged;
        }
    }
    /// <summary>A copy of the project beside it, every few steps and on each Save. It never replaces the project.</summary>
    private void WriteRecovery(ProjectDocument project, bool always)
    {
        if (!always && (project.Revision == 0 || project.Revision % RecoveryEveryRevisions != 0)) return;
        try
        {
            var directory = Path.Combine(DirectoryFor(project.Id), "recovery"); Directory.CreateDirectory(directory);
            AtomicJsonFile.Write(Path.Combine(directory, $"r{project.Revision:D10}.json"), ContractJson.Write(project));
            foreach (var old in Directory.GetFiles(directory, "r*.json").Order(StringComparer.Ordinal).SkipLast(RecoveryKept)) File.Delete(old);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // A copy that failed must not fail the author's command.
    }
    public sealed record RecoveryPoint(string File, string Name, long Revision, int Objects, DateTime Time);
    /// <summary>The copies of a project that can be read, newest first. It works when the project itself cannot be opened.</summary>
    public List<RecoveryPoint> Recoveries(string id)
    {
        CheckId(id);
        var directory = Path.Combine(DirectoryFor(id), "recovery");
        if (!Directory.Exists(directory)) return [];
        var points = new List<RecoveryPoint>();
        foreach (var file in Directory.GetFiles(directory, "r*.json").OrderDescending(StringComparer.Ordinal))
        {
            try { var p = ContractJson.Read<ProjectDocument>(File.ReadAllText(file)); points.Add(new(file, p.Name, p.Revision, p.Placements.Count, File.GetLastWriteTimeUtc(file))); }
            catch (Exception e) when (e is IOException or InvalidDataException or JsonException or UnauthorizedAccessException) { }
        }
        return points;
    }
    /// <summary>A new project from a copy, with its pictures. The original stays as it is, damaged or not.</summary>
    public ProjectSnapshot RestoreRecovery(string id, string file)
    {
        lock (gate)
        {
            CheckId(id);
            var folder = Path.GetFullPath(Path.Combine(DirectoryFor(id), "recovery")) + Path.DirectorySeparatorChar;
            if (!Path.GetFullPath(file).StartsWith(folder, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Снимок не из папки этого проекта.");
            var copy = ContractJson.Read<ProjectDocument>(File.ReadAllText(file));
            var restored = copy with { Id = NewId("project"), Name = copy.Name.Length > 100 ? copy.Name[..100] : copy.Name + " (восстановлено)", Revision = copy.Revision };
            var from = Path.Combine(DirectoryFor(id), "assets"); var to = Path.Combine(DirectoryFor(restored.Id), "assets");
            Directory.CreateDirectory(to);
            if (Directory.Exists(from)) foreach (var asset in Directory.GetFiles(from)) File.Copy(asset, Path.Combine(to, Path.GetFileName(asset)));
            Validate(restored);
            var store = new WorkingStore(restored, [], [], []);
            Persist(store);
            return Snapshot(store);
        }
    }
    private string? playLocked;
    /// <summary>While the editor runs a game of this project, commands from any source are refused; null opens it again.</summary>
    public void LockForPlay(string? projectId) { lock (gate) playLocked = projectId; }
    public ProjectSnapshot Save(string id, long expectedRevision)
    {
        lock (gate)
        {
            var s = Load(id);
            if (s.Project.Revision != expectedRevision) throw new InvalidDataException("Ревизия изменилась. Откройте проект заново.");
            Persist(s); WriteRecovery(s.Project, always: true); return Snapshot(s);
        }
    }
    public EditResponse Apply(EditorCommand command)
    {
        lock (gate)
        {
            command = ContractJson.Read<EditorCommand>(ContractJson.Write(command));
            var s = Load(command.ProjectId);
            EditResponse Reply(CommandResult result) => new() { Result = result, Snapshot = Snapshot(s) };
            CommandResult Result(bool accepted, string? code = null, string? message = null) => new() { CommandId = command.CommandId, Accepted = accepted,
                ResultingRevision = s.Project.Revision, ChangedRefs = accepted ? [s.Project.Id] : [],
                Diagnostics = code is null ? [] : [new() { Code = code, Path = "project", Message = message! }] };
            EditResponse Remember(CommandResult result)
            {
                s.Receipts.Add(new(command, result));
                Persist(s); WriteRecovery(s.Project, always: false); return Reply(result);
            }
            // No trace in the project at all: the game plays its own copy, and nothing may reach the original while it runs.
            if (playLocked == command.ProjectId) return Reply(Result(false, "play.active", "Идёт игра: проект меняется после её остановки."));
            var previous = s.Receipts.SingleOrDefault(r => r.Command.CommandId == command.CommandId);
            if (previous is not null)
                return Reply(ContractJson.Write(previous.Command) == ContractJson.Write(command) ? previous.Result : Result(false, "command.id_reused", "Этот ID уже использован другой командой."));
            if (s.Project.Revision != command.ExpectedRevision) return Remember(Result(false, "revision.conflict", "Проект изменён. Откройте актуальную ревизию."));
            var undo = new List<HistoryStep>(s.Undo); var redo = new List<HistoryStep>(s.Redo);
            var next = Clone(s.Project);
            try
            {
                if (command.Type == "editor.batch")
                {
                    if (command.Operations.Count == 0) throw new InvalidDataException("Пустой пакет изменений.");
                    var operations = command.Operations;
                    for (var at = 0; at < operations.Count; at++)
                    {
                        var op = operations[at];
                        CheckOperationFields(op);
                        // A run of the same object operation is done in one pass: a stroke or a group of thousands stays linear in the size of the world.
                        if (op.Type is "object.place" or "object.transform" or "object.remove")
                        {
                            var end = at;
                            while (end + 1 < operations.Count && operations[end + 1].Type == op.Type) CheckOperationFields(operations[++end]);
                            var run = operations.Skip(at).Take(end - at + 1).ToList();
                            next = op.Type switch { "object.place" => PlaceMany(next, run), "object.transform" => TransformMany(next, run), _ => RemoveMany(next, run) };
                            at = end;
                            continue;
                        }
                        next = op.Type switch
                        {
                            "terrain.paint" => PaintTerrain(next, op),
                            "world.ground" => next with { Spaces = [next.Spaces[0] with { Ground = op.Ground }] },
                            "world.groundMap" => AttachMap(next, op.AssetId, false), "world.coverMap" => AttachMap(next, op.AssetId, true), "world.heightMap" => AttachHeight(next, op.AssetId),
                            "terrain.remove" => RemoveTerrain(next, op),
                            "prefab.upsert" => UpsertPrefab(next, op),
                            "prefab.remove" => RemovePrefab(next, op),
                            "item.upsert" => UpsertDefinition(next, op.Item!.Id, n => n with { Items = [.. n.Items.Where(x => x.Id != op.Item.Id), op.Item] }),
                            "character.upsert" => UpsertDefinition(next, op.Character!.Id, n => n with { Characters = [.. n.Characters.Where(x => x.Id != op.Character.Id), op.Character] }),
                            "arena.upsert" => UpsertDefinition(next, op.Arena!.Id, n => n with { Arenas = [.. n.Arenas.Where(x => x.Id != op.Arena.Id), op.Arena] }),
                            "quest.upsert" => UpsertDefinition(next, op.Quest!.Id, n => n with { Quests = [.. n.Quests.Where(x => x.Id != op.Quest.Id), op.Quest] }),
                            "skill.upsert" => UpsertDefinition(next, op.Skill!.Id, n => n with { Skills = [.. n.Skills.Where(x => x.Id != op.Skill.Id), op.Skill] }),
                            "zone.upsert" => UpsertDefinition(next, op.Zone!.Id, n => n with { Zones = [.. n.Zones.Where(x => x.Id != op.Zone.Id), op.Zone] }),
                            "habitat.upsert" => UpsertDefinition(next, op.Habitat!.Id, n => n with { Habitats = [.. n.Habitats.Where(x => x.Id != op.Habitat.Id), op.Habitat] }),
                            "wall.upsert" => UpsertDefinition(next, op.Wall!.Id, n => n with { Walls = [.. n.Walls.Where(x => x.Id != op.Wall.Id), op.Wall] }),
                            "interaction.upsert" => UpsertDefinition(next, op.Interaction!.Id, n => n with { QuestInteractions = [.. n.QuestInteractions.Where(x => x.Id != op.Interaction.Id), op.Interaction] }),
                            "dynamicTemplate.upsert" => UpsertDefinition(next, op.DynamicTemplate!.Id, n => n with { DynamicQuestTemplates = [.. n.DynamicQuestTemplates.Where(x => x.Id != op.DynamicTemplate.Id), op.DynamicTemplate] }),
                            "dialogue.upsert" => UpsertDefinition(next, op.Dialogue!.Id, n => n with { Dialogues = [.. n.Dialogues.Where(x => x.Id != op.Dialogue.Id), op.Dialogue] }),
                            "scene.upsert" => UpsertDefinition(next, op.Scene!.Id, n => n with { Scenes = [.. n.Scenes.Where(x => x.Id != op.Scene.Id), op.Scene] }),
                            "npcArchetype.upsert" => UpsertDefinition(next, op.NpcArchetype!.Id, n => n with { NpcArchetypes = [.. n.NpcArchetypes.Where(x => x.Id != op.NpcArchetype.Id), op.NpcArchetype] }),
                            "settlement.upsert" => UpsertDefinition(next, op.Settlement!.Id, n => n with { Settlements = [.. n.Settlements.Where(x => x.Id != op.Settlement.Id), op.Settlement] }),
                            "spawnSource.upsert" => UpsertDefinition(next, op.SpawnSource!.Id, n => n with { SpawnSources = [.. n.SpawnSources.Where(x => x.Id != op.SpawnSource.Id), op.SpawnSource] }),
                            "item.remove" or "character.remove" or "arena.remove" or "quest.remove" or "skill.remove" or "zone.remove" or "habitat.remove" or "wall.remove" or "interaction.remove" or "dynamicTemplate.remove" or "dialogue.remove" or "scene.remove" or "npcArchetype.remove" or "settlement.remove" or "spawnSource.remove" => RemoveDefinition(next, op.Type, op.DefinitionId!),
                            "gameplay.set" => next with { Gameplay = op.Gameplay },
                            "folder.upsert" => next with { SceneFolders = [.. next.SceneFolders.Where(x => x.Id != op.Folder!.Id), op.Folder!] },
                            "folder.remove" => SceneStructure.RemoveFolder(next, op.DefinitionId!),
                            "group.upsert" => next with { SceneGroups = [.. next.SceneGroups.Where(x => x.Id != op.Group!.Id), op.Group!] },
                            "group.remove" => SceneStructure.RemoveGroup(next, op.DefinitionId!),
                            "room.upsert" => Rooms.Upsert(next, op.Room!), "room.remove" => Rooms.Remove(next, op.DefinitionId!),
                            "doorShape.upsert" => next with { DoorShapes = [.. next.DoorShapes.Where(x => x.PictureId != op.DoorShape!.PictureId), op.DoorShape!] },
                            "doorShape.remove" => next with { DoorShapes = [.. next.DoorShapes.Where(x => x.PictureId != op.PictureId)] },
                            "brush.upsert" => next with { BrushPresets = [.. next.BrushPresets.Where(x => x.Id != op.Brush!.Id), op.Brush!] },
                            "brush.remove" => next.BrushPresets.Any(x => x.Id == op.DefinitionId) ? next with { BrushPresets = [.. next.BrushPresets.Where(x => x.Id != op.DefinitionId)] } : throw new InvalidDataException("Набор кисти не найден."),
                            "composite.upsert" => CompositePrefabs.Upsert(next, op.Composite!).Project,
                            "composite.remove" => CompositePrefabs.Remove(next, op.DefinitionId!),
                            "composite.place" => CompositePrefabs.Place(next, op.CompositeInstance!),
                            "composite.instance.set" => CompositePrefabs.SetInstance(next, op.CompositeInstance!),
                            "composite.detach" => CompositePrefabs.Detach(next, op.DefinitionId!),
                            "variation.upsert" => Variations.Upsert(next, op.VariationTemplate!),
                            "variation.remove" => Variations.Remove(next, op.DefinitionId!),
                            "variation.place" => Variations.Place(next, op.VariationInstance!),
                            "variation.instance.set" => Variations.SetInstance(next, op.VariationInstance!),
                            "variation.detach" => Variations.Detach(next, op.DefinitionId!),
                            "scale.set" => TheEnd.Runtime.Library.ChibiScale.Set(next, op.WorldScale!),
                            "project.rename" when op.Name is not null && op.Width is null && op.Depth is null && op.AssetId is null => next with { Name = op.Name.Trim() },
                            "world.resize" when op.Name is null && op.AssetId is null && op.Width is not null && op.Depth is not null => next with { Spaces = [next.Spaces[0] with { Width = op.Width.Value, Depth = op.Depth.Value }] },
                            "world.reference" when op.Name is null && op.Width is null && op.Depth is null => Attach(next, op.AssetId),
                            _ => throw new InvalidDataException("Неподдерживаемая операция или поля.")
                        };
                    }
                    undo.Add(new(s.Project, null)); redo.Clear();
                }
                else
                {
                    if (command.Operations.Count != 0) throw new InvalidDataException("Undo/Redo не принимает операции.");
                    var from = command.Type == "editor.undo" ? undo : redo;
                    var to = command.Type == "editor.undo" ? redo : undo;
                    if (from.Count == 0) throw new InvalidDataException("История пуста.");
                    if (ReadStep(s.Project, from[^1]) is not { } step)
                    {
                        // Nothing behind a damaged step can be reached. Its files stay as they are.
                        (command.Type == "editor.undo" ? s.Undo : s.Redo).Clear(); keptHistory.Remove(s.Project.Id);
                        throw new InvalidDataException("Шаг истории повреждён: дальше отменить или повторить нельзя. Сам проект цел.");
                    }
                    to.Add(new(s.Project, null)); next = step; from.RemoveAt(from.Count - 1);
                }
                next = next with { Revision = checked(s.Project.Revision + 1) }; ValidateTrusted(next);
                s = s with { Project = next, Undo = undo, Redo = redo };
                var result = Result(true);
                s.Receipts.Add(new(command, result));
                Persist(s); WriteRecovery(s.Project, always: false); return Reply(result);
            }
            catch (InvalidDataException e) { return Remember(Result(false, "edit.invalid", e.Message)); }
        }
    }
    private static readonly Dictionary<string, string[]> OperationFields = new(StringComparer.Ordinal)
    {
        ["object.place"] = ["placement"], ["object.transform"] = ["placement"], ["object.remove"] = ["placementId"],
        ["terrain.paint"] = ["terrainStroke"], ["terrain.remove"] = ["terrainStrokeId"],
        ["prefab.upsert"] = ["prefab"], ["prefab.remove"] = ["prefabId"],
        ["project.rename"] = ["name"], ["world.resize"] = ["width", "depth"], ["world.reference"] = ["assetId"], ["world.ground"] = ["ground"], ["world.groundMap"] = ["assetId"], ["world.coverMap"] = ["assetId"], ["world.heightMap"] = ["assetId"],
        ["item.upsert"] = ["item"], ["character.upsert"] = ["character"], ["arena.upsert"] = ["arena"], ["quest.upsert"] = ["quest"],
        ["item.remove"] = ["definitionId"], ["character.remove"] = ["definitionId"], ["arena.remove"] = ["definitionId"], ["quest.remove"] = ["definitionId"],
        ["gameplay.set"] = ["gameplay"], ["skill.upsert"] = ["skill"], ["skill.remove"] = ["definitionId"], ["zone.upsert"] = ["zone"], ["zone.remove"] = ["definitionId"], ["habitat.upsert"] = ["habitat"], ["habitat.remove"] = ["definitionId"], ["wall.upsert"] = ["wall"], ["wall.remove"] = ["definitionId"],
        ["folder.upsert"] = ["folder"], ["folder.remove"] = ["definitionId"], ["group.upsert"] = ["group"], ["group.remove"] = ["definitionId"],
        ["brush.upsert"] = ["brush"], ["brush.remove"] = ["definitionId"],
        ["interaction.upsert"] = ["interaction"], ["interaction.remove"] = ["definitionId"],
        ["dynamicTemplate.upsert"] = ["dynamicTemplate"], ["dynamicTemplate.remove"] = ["definitionId"],
        ["dialogue.upsert"] = ["dialogue"], ["dialogue.remove"] = ["definitionId"], ["scene.upsert"] = ["scene"], ["scene.remove"] = ["definitionId"],
        ["npcArchetype.upsert"] = ["npcArchetype"], ["npcArchetype.remove"] = ["definitionId"],
        ["settlement.upsert"] = ["settlement"], ["settlement.remove"] = ["definitionId"],
        ["spawnSource.upsert"] = ["spawnSource"], ["spawnSource.remove"] = ["definitionId"],
        ["composite.upsert"] = ["composite"], ["composite.remove"] = ["definitionId"], ["composite.place"] = ["compositeInstance"], ["composite.instance.set"] = ["compositeInstance"], ["composite.detach"] = ["definitionId"],
        ["variation.upsert"] = ["variationTemplate"], ["variation.remove"] = ["definitionId"], ["variation.place"] = ["variationInstance"], ["variation.instance.set"] = ["variationInstance"], ["variation.detach"] = ["definitionId"],
        ["scale.set"] = ["worldScale"],
        ["room.upsert"] = ["room"], ["room.remove"] = ["definitionId"], ["doorShape.upsert"] = ["doorShape"], ["doorShape.remove"] = ["pictureId"],
    };
    /// <summary>Each operation carries exactly its own payload; anything else is a client error, never silently ignored.</summary>
    private static void CheckOperationFields(EditOperation op)
    {
        if (!OperationFields.TryGetValue(op.Type, out var allowed)) throw new InvalidDataException("Неподдерживаемая операция.");
        var present = new (string Name, bool Set)[] { ("scene", op.Scene is not null), ("room", op.Room is not null), ("doorShape", op.DoorShape is not null), ("pictureId", op.PictureId is not null), ("name", op.Name is not null), ("width", op.Width is not null), ("depth", op.Depth is not null), ("assetId", op.AssetId is not null),
            ("placement", op.Placement is not null), ("placementId", op.PlacementId is not null), ("terrainStroke", op.TerrainStroke is not null), ("terrainStrokeId", op.TerrainStrokeId is not null),
            ("prefab", op.Prefab is not null), ("prefabId", op.PrefabId is not null), ("item", op.Item is not null), ("character", op.Character is not null), ("arena", op.Arena is not null),
            ("quest", op.Quest is not null), ("skill", op.Skill is not null), ("zone", op.Zone is not null), ("habitat", op.Habitat is not null), ("wall", op.Wall is not null), ("gameplay", op.Gameplay is not null), ("definitionId", op.DefinitionId is not null), ("folder", op.Folder is not null), ("group", op.Group is not null), ("composite", op.Composite is not null), ("compositeInstance", op.CompositeInstance is not null), ("brush", op.Brush is not null), ("interaction", op.Interaction is not null), ("dynamicTemplate", op.DynamicTemplate is not null), ("dialogue", op.Dialogue is not null), ("npcArchetype", op.NpcArchetype is not null), ("settlement", op.Settlement is not null), ("spawnSource", op.SpawnSource is not null), ("variationTemplate", op.VariationTemplate is not null), ("variationInstance", op.VariationInstance is not null), ("worldScale", op.WorldScale is not null), ("ground", op.Ground is not null) };
        foreach (var (name, set) in present)
            if (set && !allowed.Contains(name)) throw new InvalidDataException($"Лишнее поле «{name}» в операции {op.Type}.");
        // gameplay.set with null clears the settings; world.reference, world.groundMap, world.coverMap and world.heightMap with null detach the picture; world.ground with null leaves the map bare.
        foreach (var name in allowed)
            if (name is not ("gameplay" or "assetId" or "ground") && !present.Single(x => x.Name == name).Set) throw new InvalidDataException($"Операция {op.Type} требует поле «{name}».");
    }
    private static IEnumerable<string> DefinitionIds(ProjectDocument p) =>
        p.Items.Select(x => x.Id).Concat(p.Characters.Select(x => x.Id)).Concat(p.Arenas.Select(x => x.Id)).Concat(p.Quests.Select(x => x.Id)).Concat(p.Skills.Select(x => x.Id)).Concat(p.Zones.Select(x => x.Id)).Concat(p.QuestInteractions.Select(x => x.Id)).Concat(p.DynamicQuestTemplates.Select(x => x.Id)).Concat(p.Dialogues.Select(x => x.Id)).Concat(p.Scenes.Select(x => x.Id)).Concat(p.NpcArchetypes.Select(x => x.Id)).Concat(p.Settlements.Select(x => x.Id)).Concat(p.SpawnSources.Select(x => x.Id)).Concat(p.Habitats.Select(x => x.Id)).Concat(p.Walls.Select(x => x.Id));
    private static ProjectDocument UpsertDefinition(ProjectDocument p, string id, Func<ProjectDocument, ProjectDocument> upsert)
    {
        var next = upsert(p);
        // One ID namespace for all definitions: a placement link or quest target is never ambiguous.
        if (DefinitionIds(next).Count(x => x == id) != 1) throw new InvalidDataException($"ID «{id}» уже занят другим определением.");
        return next;
    }
    private static ProjectDocument RemoveDefinition(ProjectDocument p, string type, string id)
    {
        var exists = type switch { "item.remove" => p.Items.Any(x => x.Id == id), "character.remove" => p.Characters.Any(x => x.Id == id),
            "arena.remove" => p.Arenas.Any(x => x.Id == id), "skill.remove" => p.Skills.Any(x => x.Id == id), "zone.remove" => p.Zones.Any(x => x.Id == id), "habitat.remove" => p.Habitats.Any(x => x.Id == id), "wall.remove" => p.Walls.Any(x => x.Id == id),
            "interaction.remove" => p.QuestInteractions.Any(x => x.Id == id), "dynamicTemplate.remove" => p.DynamicQuestTemplates.Any(x => x.Id == id),
            "dialogue.remove" => p.Dialogues.Any(x => x.Id == id), "scene.remove" => p.Scenes.Any(x => x.Id == id), "npcArchetype.remove" => p.NpcArchetypes.Any(x => x.Id == id),
            "settlement.remove" => p.Settlements.Any(x => x.Id == id), "spawnSource.remove" => p.SpawnSources.Any(x => x.Id == id), _ => p.Quests.Any(x => x.Id == id) };
        if (!exists) throw new InvalidDataException("Определение не найдено.");
        var usages = TheEnd.Runtime.Gameplay.GameplayRules.Usages(p, id);
        if (type is not ("habitat.remove" or "wall.remove" or "quest.remove" or "interaction.remove" or "dynamicTemplate.remove" or "dialogue.remove" or "scene.remove" or "spawnSource.remove") && usages.Count > 0) throw new InvalidDataException("Определение используется: " + string.Join(", ", usages.Take(5)) + ". Сначала уберите ссылки.");
        return type switch
        {
            "item.remove" => p with { Items = p.Items.Where(x => x.Id != id).ToList() },
            "character.remove" => p with { Characters = p.Characters.Where(x => x.Id != id).ToList() },
            "arena.remove" => p with { Arenas = p.Arenas.Where(x => x.Id != id).ToList() },
            "skill.remove" => p with { Skills = p.Skills.Where(x => x.Id != id).ToList() },
            "habitat.remove" => p with { Habitats = p.Habitats.Where(x => x.Id != id).ToList() },
            "wall.remove" => p with { Walls = p.Walls.Where(x => x.Id != id).ToList() },
            "zone.remove" => p with { Zones = p.Zones.Where(x => x.Id != id).ToList() },
            "interaction.remove" => p with { QuestInteractions = p.QuestInteractions.Where(x => x.Id != id).ToList() },
            "dynamicTemplate.remove" => p with { DynamicQuestTemplates = p.DynamicQuestTemplates.Where(x => x.Id != id).ToList() },
            "dialogue.remove" => p with { Dialogues = p.Dialogues.Where(x => x.Id != id).ToList() },
            "scene.remove" => p with { Scenes = p.Scenes.Where(x => x.Id != id).ToList() },
            "npcArchetype.remove" => p with { NpcArchetypes = p.NpcArchetypes.Where(x => x.Id != id).ToList() },
            "settlement.remove" => p with { Settlements = p.Settlements.Where(x => x.Id != id).ToList() },
            "spawnSource.remove" => p with { SpawnSources = p.SpawnSources.Where(x => x.Id != id).ToList() },
            _ => p with { Quests = p.Quests.Where(x => x.Id != id).ToList() }
        };
    }
    private AssetRef ImportedAsset(ProjectDocument p, string id)
    {
        CheckId(id);
        var existing = p.Assets.SingleOrDefault(a => a.Id == id);
        if (existing is not null) return existing;
        var path = Path.Combine(DirectoryFor(p.Id), "assets", id + ".json");
        if (!File.Exists(path)) throw new InvalidDataException("Ассет не импортирован.");
        var asset = ContractJson.Read<AssetRef>(File.ReadAllText(path));
        if (asset.Id != id) throw new InvalidDataException("ID ассета не совпадает.");
        return asset;
    }
    private ProjectDocument PlaceMany(ProjectDocument p, IReadOnlyList<EditOperation> operations)
    {
        var ids = p.Placements.Select(o => o.Id).ToHashSet(StringComparer.Ordinal);
        var placements = new List<WorldPlacement>(p.Placements.Count + operations.Count); placements.AddRange(p.Placements);
        var assets = p.Assets; var known = p.Assets.Select(a => a.Id).ToHashSet(StringComparer.Ordinal);
        var asked = new HashSet<string>(StringComparer.Ordinal);
        foreach (var op in operations)
        {
            var placement = op.Placement ?? throw new InvalidDataException("Не задан объект.");
            if (!ids.Add(placement.Id)) throw new InvalidDataException("Такой объект уже существует.");
            if (asked.Add(placement.AssetId))
            {
                var asset = ImportedAsset(p with { Assets = assets }, placement.AssetId);
                if (known.Add(asset.Id)) assets = [.. assets, asset];
            }
            placements.Add(placement);
        }
        return p with { Assets = assets, Placements = placements };
    }
    private static ProjectDocument TransformMany(ProjectDocument p, IReadOnlyList<EditOperation> operations)
    {
        var index = new Dictionary<string, int>(p.Placements.Count, StringComparer.Ordinal);
        for (var i = 0; i < p.Placements.Count; i++) index[p.Placements[i].Id] = i;
        var placements = new List<WorldPlacement>(p.Placements);
        foreach (var op in operations)
        {
            var placement = op.Placement ?? throw new InvalidDataException("Не задан объект.");
            if (!index.TryGetValue(placement.Id, out var at)) throw new InvalidDataException("Объект не найден.");
            placements[at] = placement;
        }
        return p with { Placements = placements };
    }
    private static ProjectDocument RemoveMany(ProjectDocument p, IReadOnlyList<EditOperation> operations)
    {
        var ids = p.Placements.Select(o => o.Id).ToHashSet(StringComparer.Ordinal);
        var gone = new HashSet<string>(StringComparer.Ordinal);
        foreach (var op in operations)
        {
            if (op.PlacementId is null || !ids.Remove(op.PlacementId)) throw new InvalidDataException("Объект не найден.");
            gone.Add(op.PlacementId);
        }
        return CompositePrefabs.DropEmptyInstances(SceneStructure.DropEmptyGroups(p with { Placements = [.. p.Placements.Where(o => !gone.Contains(o.Id))] }));
    }
    private static ProjectDocument PaintTerrain(ProjectDocument p, EditOperation op)
    {
        var stroke = op.TerrainStroke ?? throw new InvalidDataException("Не задан мазок поверхности.");
        if (stroke.SpaceId != p.Spaces[0].Id || p.TerrainStrokes.Any(x => x.Id == stroke.Id)) throw new InvalidDataException("Некорректный или повторный мазок поверхности.");
        return p with { TerrainStrokes = [.. p.TerrainStrokes, stroke] };
    }
    private static ProjectDocument RemoveTerrain(ProjectDocument p, EditOperation op)
    {
        if (op.TerrainStrokeId is null || !p.TerrainStrokes.Any(x => x.Id == op.TerrainStrokeId)) throw new InvalidDataException("Мазок поверхности не найден.");
        return p with { TerrainStrokes = p.TerrainStrokes.Where(x => x.Id != op.TerrainStrokeId).ToList() };
    }
    private ProjectDocument UpsertPrefab(ProjectDocument p, EditOperation op)
    {
        var prefab = op.Prefab ?? throw new InvalidDataException("Не задан prefab.");
        CheckId(prefab.Id);
        var assets = p.Assets;
        if (prefab.Components.Graphics is { } graphics && !assets.Any(a => a.Id == graphics.AssetId))
        {
            var imported = ImportedAsset(p, graphics.AssetId);
            assets = [.. assets, imported];
        }
        return p with { Assets = assets, Prefabs = [.. p.Prefabs.Where(item => item.Id != prefab.Id), prefab] };
    }
    private static ProjectDocument RemovePrefab(ProjectDocument p, EditOperation op)
    {
        if (op.PrefabId is null || !p.Prefabs.Any(item => item.Id == op.PrefabId)) throw new InvalidDataException("Prefab не найден.");
        if (p.Placements.Any(item => item.PrefabId == op.PrefabId)) throw new InvalidDataException("Prefab используется placement; сначала отвяжите instances.");
        return p with { Prefabs = p.Prefabs.Where(item => item.Id != op.PrefabId).ToList() };
    }
    private ProjectDocument Attach(ProjectDocument p, string? id)
    {
        if (id is null) return p with { Spaces = [p.Spaces[0] with { ReferenceAssetId = null }] };
        var asset = Staged(p, id);
        return p with { Assets = p.Assets.Any(a => a.Id == asset.Id) ? p.Assets : [.. p.Assets, asset], Spaces = [p.Spaces[0] with { ReferenceAssetId = id }] };
    }
    /// <summary>Puts the drawn map of the ground, or of the forests and mountains, under the world.</summary>
    private ProjectDocument AttachMap(ProjectDocument p, string? id, bool covers)
    {
        // The file of a map that is taken away stays on disk: Undo brings the map back.
        var space = p.Spaces[0]; var old = covers ? space.CoverMapAssetId : space.GroundMapAssetId; space = covers ? space with { CoverMapAssetId = id } : space with { GroundMapAssetId = id }; var assets = p.Assets.Where(a => a.Id != old || a.Id == id).ToList();
        if (id is null) return p with { Assets = assets, Spaces = [space] };
        var asset = Staged(p, id);
        if (asset.MediaType != TheEnd.Runtime.Library.GroundMap.MediaType || !asset.Id.StartsWith(covers ? "cover-" : "ground-", StringComparison.Ordinal)) throw new InvalidDataException(covers ? "Это не карта лесов и гор." : "Это не карта земли.");
        if (!assets.Any(a => a.Id == id)) assets.Add(asset);
        return p with { Assets = assets, Spaces = [space] };
    }
    /// <summary>Puts the height map under the world; null makes the land flat again (the file stays for Undo).</summary>
    private ProjectDocument AttachHeight(ProjectDocument p, string? id)
    {
        var space = p.Spaces[0]; var old = space.HeightMapAssetId; var assets = p.Assets.Where(a => a.Id != old || a.Id == id).ToList();
        if (id is null) return p with { Assets = assets, Spaces = [space with { HeightMapAssetId = null }] };
        var asset = Staged(p, id);
        if (asset.MediaType != TheEnd.Runtime.Library.HeightMap.MediaType || !asset.Id.StartsWith("height-", StringComparison.Ordinal)) throw new InvalidDataException("Это не карта высоты.");
        if (!assets.Any(a => a.Id == id)) assets.Add(asset);
        return p with { Assets = assets, Spaces = [space with { HeightMapAssetId = id }] };
    }
    private AssetRef Staged(ProjectDocument p, string id)
    {
        CheckId(id);
        var path = Path.Combine(DirectoryFor(p.Id), "assets", id + ".json");
        if (!File.Exists(path)) throw new InvalidDataException("Ассет не импортирован.");
        var asset = ContractJson.Read<AssetRef>(File.ReadAllText(path));
        if (asset.Id != id) throw new InvalidDataException("ID ассета не совпадает.");
        return asset;
    }
    /// <summary>Stages a drawn map of the land; world.groundMap puts it under the world.</summary>
    public AssetRef ImportGroundMap(string projectId, TheEnd.Runtime.Library.GroundMap map)
    {
        lock (gate) { _ = Load(projectId); return Stage(projectId, map.ToFile(), "ground", TheEnd.Runtime.Library.GroundMap.Extension, TheEnd.Runtime.Library.GroundMap.MediaType); }
    }
    /// <summary>Stages a drawn map of forests and mountains; world.coverMap puts it over the ground.</summary>
    public AssetRef ImportCoverMap(string projectId, TheEnd.Runtime.Library.GroundMap map)
    {
        if (map.Materials.Any(m => !m.IsCover)) throw new InvalidDataException("Это не карта лесов и гор.");
        lock (gate) { _ = Load(projectId); return Stage(projectId, map.ToFile(), "cover", TheEnd.Runtime.Library.GroundMap.Extension, TheEnd.Runtime.Library.GroundMap.MediaType); }
    }
    /// <summary>Stages a height map; world.heightMap puts it under the world.</summary>
    public AssetRef ImportHeightMap(string projectId, TheEnd.Runtime.Library.HeightMap map)
    {
        lock (gate) { _ = Load(projectId); return Stage(projectId, map.ToFile(), "height", TheEnd.Runtime.Library.HeightMap.Extension, TheEnd.Runtime.Library.HeightMap.MediaType); }
    }
    /// <summary>The height map under this project, or null: flat land.</summary>
    public TheEnd.Runtime.Library.HeightMap? HeightMapOf(ProjectDocument project) => project.Spaces[0].HeightMapAssetId is { } id
        ? TheEnd.Runtime.Library.HeightMap.Load(Path.Combine(DirectoryFor(project.Id), project.Assets.Single(a => a.Id == id).Uri)) : null;
    public TheEnd.Runtime.Library.GroundMap? CoverMapOf(ProjectDocument project) => project.Spaces[0].CoverMapAssetId is { } id
        ? TheEnd.Runtime.Library.GroundMap.Load(Path.Combine(DirectoryFor(project.Id), project.Assets.Single(a => a.Id == id).Uri)) : null;
    /// <summary>The drawn map of the land under this project, or null.</summary>
    public TheEnd.Runtime.Library.GroundMap? GroundMapOf(ProjectDocument project) => project.Spaces[0].GroundMapAssetId is { } id
        ? TheEnd.Runtime.Library.GroundMap.Load(Path.Combine(DirectoryFor(project.Id), project.Assets.Single(a => a.Id == id).Uri)) : null;
    public AssetRef ImportReference(string projectId, byte[] bytes) => ImportImage(projectId, bytes, "reference");
    /// <summary>Stages a library still. Content-addressed: re-adding the same art reuses the asset.</summary>
    public AssetRef ImportLibraryStill(string projectId, byte[] bytes) => ImportImage(projectId, bytes, "library");
    public AssetRef ImportMarker(string projectId, string kind)
    {
        if (!TheEnd.Runtime.Gameplay.MarkerArt.Kinds.Contains(kind)) throw new InvalidDataException("Неизвестный маркер.");
        return ImportImage(projectId, TheEnd.Runtime.Gameplay.MarkerArt.Png(kind), "marker");
    }
    private AssetRef ImportImage(string projectId, byte[] bytes, string prefix)
    {
        lock (gate)
        {
            _ = Load(projectId);
            if (bytes.Length is < 8 or > 67108864) throw new InvalidDataException("Нужна PNG/JPEG до 64 МБ.");
            var png = bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            var jpg = bytes[0] == 255 && bytes[1] == 216 && bytes[2] == 255;
            if (!png && !jpg) throw new InvalidDataException("Нужна PNG/JPEG.");
            return Stage(projectId, bytes, prefix, png ? ".png" : ".jpg", png ? "image/png" : "image/jpeg");
        }
    }
    private AssetRef Stage(string projectId, byte[] bytes, string prefix, string extension, string mediaType)
    {
        var hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
        var asset = new AssetRef { Id = prefix + "-" + hash[..16], Uri = "assets/" + hash + extension, Sha256 = hash, MediaType = mediaType };
        var path = Path.Combine(DirectoryFor(projectId), asset.Uri);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        AtomicJsonFile.WriteBytes(path, bytes);
        // Staging has no authoring revision. Attach happens only through editor.batch.
        AtomicJsonFile.Write(Path.Combine(DirectoryFor(projectId), "assets", asset.Id + ".json"), ContractJson.Write(asset));
        return asset;
    }
    public ProjectSnapshot ImportComposerPackage(string projectId, long expectedRevision, string sourceProjectId, string sourceKind, string sourceAssetId, string sourceRevision, byte[] bytes)
    {
        lock (gate)
        {
            if (playLocked == projectId) throw new InvalidDataException("Идёт игра: проект меняется после её остановки.");
            var store = Load(projectId);
            if (store.Project.Revision != expectedRevision) throw new InvalidDataException("Проект изменён. Откройте актуальную ревизию и повторите импорт.");
            if (string.IsNullOrWhiteSpace(sourceProjectId) || sourceProjectId.Length > 200 || string.IsNullOrWhiteSpace(sourceAssetId) || sourceAssetId.Length > 200 || string.IsNullOrWhiteSpace(sourceRevision) || sourceRevision.Length > 100)
                throw new InvalidDataException("Composer: некорректная ссылка на исходник.");
            if (sourceKind is not ("entity" or "item" or "artwork")) throw new InvalidDataException("Composer: неизвестный тип исходника.");
            if (bytes.Length is < 32 or > 134217728) throw new InvalidDataException("Composer: пакет должен быть ZIP до 128 МБ.");
            var packageHash = Convert.ToHexStringLower(SHA256.HashData(bytes));
            var sourceKey = sourceProjectId + "\n" + sourceKind + "\n" + sourceAssetId;
            var stable = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sourceKey)))[..20];
            var receiptId = "composer-" + stable;
            var previous = store.Project.ComposerImports.SingleOrDefault(x => x.Id == receiptId);
            if (previous is not null && previous.PackageSha256 == packageHash && previous.SourceRevision == sourceRevision) return Snapshot(store);

            byte[] atlasBytes; byte[] imageBytes; string imageName;
            using (var stream = new MemoryStream(bytes, writable: false))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false))
            {
                if (archive.Entries.Count is < 2 or > 4096) throw new InvalidDataException("Composer: некорректное число файлов в пакете.");
                long total = 0;
                foreach (var entry in archive.Entries)
                {
                    total = checked(total + entry.Length);
                    if (entry.Length > 134217728 || total > 268435456 || entry.FullName.Contains("..", StringComparison.Ordinal) || Path.IsPathRooted(entry.FullName))
                        throw new InvalidDataException("Composer: небезопасный или слишком большой пакет.");
                }
                var manifests = archive.Entries.Where(e => e.FullName.EndsWith(".atlas.json", StringComparison.OrdinalIgnoreCase)).ToList();
                if (manifests.Count != 1) throw new InvalidDataException("Composer: пакет должен содержать один atlas manifest.");
                atlasBytes = ReadZipEntry(manifests[0]);
                using var document = JsonDocument.Parse(atlasBytes, new JsonDocumentOptions { MaxDepth = 64 });
                var root = document.RootElement;
                imageName = root.GetProperty("meta").GetProperty("image").GetString() ?? throw new InvalidDataException("Composer: в atlas нет изображения.");
                if (Path.GetFileName(imageName) != imageName || !imageName.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Composer: atlas ссылается на некорректное изображение.");
                var image = archive.Entries.SingleOrDefault(e => Path.GetFileName(e.FullName).Equals(imageName, StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidDataException("Composer: изображение atlas отсутствует.");
                imageBytes = ReadZipEntry(image);
                ValidateComposerAtlas(root, imageBytes);
            }

            var atlasHash = Convert.ToHexStringLower(SHA256.HashData(imageBytes));
            var manifestHash = Convert.ToHexStringLower(SHA256.HashData(atlasBytes));
            var atlasAsset = new AssetRef { Id = receiptId + "-atlas", Uri = "assets/" + atlasHash + ".png", Sha256 = atlasHash, MediaType = "image/png" };
            var manifestAsset = new AssetRef { Id = receiptId + "-manifest", Uri = "assets/" + manifestHash + ".json", Sha256 = manifestHash, MediaType = "application/json" };
            var packageAsset = new AssetRef { Id = receiptId + "-package", Uri = "assets/" + packageHash + ".zip", Sha256 = packageHash, MediaType = "application/zip" };
            var clips = ReadComposerClips(atlasBytes);
            var first = ReadComposerFirstFrame(atlasBytes);
            var receipt = new ComposerImportReceipt { Id = receiptId, SourceProjectId = sourceProjectId, SourceKind = sourceKind, SourceAssetId = sourceAssetId,
                SourceRevision = sourceRevision, ImportRevision = (previous?.ImportRevision ?? 0) + 1, PackageSha256 = packageHash,
                AtlasAssetId = atlasAsset.Id, ManifestAssetId = manifestAsset.Id, PackageAssetId = packageAsset.Id,
                FirstFrameX = first.X, FirstFrameY = first.Y, FirstFrameWidth = first.Width, FirstFrameHeight = first.Height, PivotX = first.PivotX, PivotY = first.PivotY, Clips = clips };
            var nextAssets = store.Project.Assets.Where(a => a.Id != atlasAsset.Id && a.Id != manifestAsset.Id && a.Id != packageAsset.Id).ToList();
            nextAssets.AddRange([atlasAsset, manifestAsset, packageAsset]);
            var next = store.Project with { Revision = checked(store.Project.Revision + 1), Assets = nextAssets,
                ComposerImports = [.. store.Project.ComposerImports.Where(x => x.Id != receipt.Id), receipt] };
            Validate(next);
            foreach (var pair in new[] { (atlasAsset, imageBytes), (manifestAsset, atlasBytes), (packageAsset, bytes) })
            {
                var path = Path.Combine(DirectoryFor(projectId), pair.Item1.Uri);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                if (!File.Exists(path)) AtomicJsonFile.WriteBytes(path, pair.Item2);
                AtomicJsonFile.Write(Path.Combine(DirectoryFor(projectId), "assets", pair.Item1.Id + ".json"), ContractJson.Write(pair.Item1));
            }
            var undo = new List<HistoryStep>(store.Undo) { new(store.Project, null) };
            store = store with { Project = next, Undo = undo, Redo = [] };
            Persist(store);
            return Snapshot(store);
        }
    }
    /// <summary>What a Composer package holds, checked by the same rules as the import, without touching any project.</summary>
    public static (byte[] Image, string Name, int FrameWidth, int FrameHeight, int Clips) PeekComposerPackage(byte[] bytes)
    {
        if (bytes.Length is < 32 or > 134217728) throw new InvalidDataException("Composer: пакет должен быть ZIP до 128 МБ.");
        using var stream = new MemoryStream(bytes, writable: false);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);
        var manifests = archive.Entries.Where(e => e.FullName.EndsWith(".atlas.json", StringComparison.OrdinalIgnoreCase)).ToList();
        if (manifests.Count != 1) throw new InvalidDataException("Composer: пакет должен содержать один atlas manifest.");
        var atlas = ReadZipEntry(manifests[0]);
        using var document = JsonDocument.Parse(atlas, new JsonDocumentOptions { MaxDepth = 64 });
        var imageName = document.RootElement.GetProperty("meta").GetProperty("image").GetString() ?? throw new InvalidDataException("Composer: в atlas нет изображения.");
        var image = archive.Entries.SingleOrDefault(e => Path.GetFileName(e.FullName).Equals(imageName, StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidDataException("Composer: изображение atlas отсутствует.");
        var png = ReadZipEntry(image);
        ValidateComposerAtlas(document.RootElement, png);
        var first = ReadComposerFirstFrame(atlas);
        return (png, Path.GetFileNameWithoutExtension(imageName), checked((int)first.Width), checked((int)first.Height), ReadComposerClips(atlas).Count);
    }
    private static byte[] ReadZipEntry(ZipArchiveEntry entry)
    {
        using var input = entry.Open(); using var output = new MemoryStream(); input.CopyTo(output); return output.ToArray();
    }
    private static void ValidateComposerAtlas(JsonElement root, byte[] png)
    {
        if (png.Length < 24 || !png.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) throw new InvalidDataException("Composer: atlas должен быть PNG.");
        var width = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4));
        var height = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4));
        var size = root.GetProperty("meta").GetProperty("size");
        if (width <= 0 || height <= 0 || size.GetProperty("w").GetInt32() != width || size.GetProperty("h").GetInt32() != height) throw new InvalidDataException("Composer: размер PNG не совпадает с manifest.");
        var frames = root.GetProperty("frames");
        if (frames.ValueKind != JsonValueKind.Object || frames.GetRawText().Length > 8_000_000) throw new InvalidDataException("Composer: некорректные кадры.");
        foreach (var property in frames.EnumerateObject())
        {
            var frame = property.Value.GetProperty("frame");
            var x = frame.GetProperty("x").GetInt32(); var y = frame.GetProperty("y").GetInt32();
            var w = frame.GetProperty("w").GetInt32(); var h = frame.GetProperty("h").GetInt32();
            if (x < 0 || y < 0 || w <= 0 || h <= 0 || x + w > width || y + h > height) throw new InvalidDataException("Composer: кадр выходит за atlas.");
        }
    }
    private static List<ComposerClip> ReadComposerClips(byte[] atlasBytes)
    {
        using var document = JsonDocument.Parse(atlasBytes);
        var result = new List<ComposerClip>();
        foreach (var property in document.RootElement.GetProperty("clipsMeta").EnumerateObject())
        {
            var clip = property.Value;
            result.Add(new ComposerClip { Name = property.Name, Fps = clip.GetProperty("fps").GetDouble(), DurationMs = clip.GetProperty("durationMs").GetDouble(),
                Loops = clip.GetProperty("loops").GetBoolean(), FrameCount = clip.GetProperty("frameCount").GetInt64() });
        }
        return result;
    }
    private static (long X, long Y, long Width, long Height, double PivotX, double PivotY) ReadComposerFirstFrame(byte[] atlasBytes)
    {
        using var document = JsonDocument.Parse(atlasBytes);
        var first = document.RootElement.GetProperty("frames").EnumerateObject().First().Value;
        var frame = first.GetProperty("frame"); var pivot = first.GetProperty("pivot");
        return (frame.GetProperty("x").GetInt64(), frame.GetProperty("y").GetInt64(), frame.GetProperty("w").GetInt64(), frame.GetProperty("h").GetInt64(),
            pivot.GetProperty("x").GetDouble(), pivot.GetProperty("y").GetDouble());
    }
    public static void Validate(ProjectDocument p)
    {
        ContractJson.Read<ProjectDocument>(ContractJson.Write(p));
        ValidateTrusted(p);
    }
    // Commands are schema-validated at the boundary; the existing state was
    // validated on load. Recheck references and semantic rules without parsing
    // the entire unchanged sprite library on every placement.
    private static void ValidateTrusted(ProjectDocument p)
    {
        if (p.Revision is < 0 or > 9007199254740991) throw new InvalidDataException("Недопустимая ревизия.");
        if (string.IsNullOrWhiteSpace(p.Name)) throw new InvalidDataException("Введите название проекта.");
        if (p.Chunks[0].SpaceId != p.Spaces[0].Id) throw new InvalidDataException("chunk.spaceId: отсутствует пространство.");
        if (p.Spaces[0].ReferenceAssetId is { } id && !p.Assets.Any(a => a.Id == id)) throw new InvalidDataException("spaces[0].referenceAssetId: отсутствует ассет.");
        if (p.Spaces[0].GroundMapAssetId is { } land && !p.Assets.Any(a => a.Id == land && a.MediaType == TheEnd.Runtime.Library.GroundMap.MediaType)) throw new InvalidDataException("spaces[0].groundMapAssetId: отсутствует карта земли.");
        if (p.Spaces[0].CoverMapAssetId is { } cover && !p.Assets.Any(a => a.Id == cover && a.MediaType == TheEnd.Runtime.Library.GroundMap.MediaType)) throw new InvalidDataException("spaces[0].coverMapAssetId: отсутствует карта лесов и гор.");
        if (p.Spaces[0].HeightMapAssetId is { } height && !p.Assets.Any(a => a.Id == height && a.MediaType == TheEnd.Runtime.Library.HeightMap.MediaType)) throw new InvalidDataException("spaces[0].heightMapAssetId: отсутствует карта высоты.");
        foreach (var a in p.Assets)
            if (a.Uri != "assets/" + a.Sha256 + AssetExtension(a.MediaType)) throw new InvalidDataException("Недопустимый путь ассета.");
        if (p.Assets.Select(a => a.Id).Distinct().Count() != p.Assets.Count || p.Placements.Select(o => o.Id).Distinct().Count() != p.Placements.Count || p.TerrainStrokes.Select(o => o.Id).Distinct().Count() != p.TerrainStrokes.Count || p.Prefabs.Select(o => o.Id).Distinct().Count() != p.Prefabs.Count) throw new InvalidDataException("Повтор ID.");
        foreach (var prefab in p.Prefabs)
        {
            ValidateGraphics(prefab.Components.Graphics, p, "Prefab");
            ValidateLinks(prefab.Components.Links, p);
        }
        var knownAssets = p.Assets.Select(a => a.Id).ToHashSet(StringComparer.Ordinal); var knownPrefabs = p.Prefabs.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var placement in p.Placements)
        {
            if (placement.SpaceId != p.Spaces[0].Id || !knownAssets.Contains(placement.AssetId)) throw new InvalidDataException("Объект ссылается на отсутствующий ассет или пространство.");
            if (placement.PrefabId is { } prefabId && !knownPrefabs.Contains(prefabId)) throw new InvalidDataException("Placement ссылается на отсутствующий prefab.");
            ValidateGraphics(placement.Overrides?.Graphics, p, "Instance override");
            ValidateLinks(placement.Overrides?.Links, p);
        }
        Rooms.Validate(p);
        foreach (var wall in p.Walls) if (TheEnd.Runtime.Library.Walls.Fault(wall) is { } fault) throw new InvalidDataException(fault);
        SceneStructure.Validate(p);
        CompositePrefabs.Validate(p);
        Variations.Validate(p);
        foreach (var preset in p.BrushPresets)
        {
            if (string.IsNullOrWhiteSpace(preset.Name)) throw new InvalidDataException("Введите название набора кисти.");
            if (preset.Entries.Count == 0) throw new InvalidDataException($"Набор «{preset.Name}» пуст.");
            if (preset.Entries.Any(e => e.Weight < 0 || !double.IsFinite(e.Weight))) throw new InvalidDataException($"Набор «{preset.Name}»: вес не может быть отрицательным.");
            if (preset.Entries.Any(e => new[] { e.LibraryId, e.CompositeId, e.VariationTemplateId }.Count(x => x is not null) != 1)) throw new InvalidDataException($"Набор «{preset.Name}»: у каждой строки один источник.");
        }
        foreach (var import in p.ComposerImports)
            if (!p.Assets.Any(a => a.Id == import.AtlasAssetId && a.MediaType == "image/png") || !p.Assets.Any(a => a.Id == import.ManifestAssetId && a.MediaType == "application/json") || !p.Assets.Any(a => a.Id == import.PackageAssetId && a.MediaType == "application/zip"))
                throw new InvalidDataException("Composer import ссылается на отсутствующие ресурсы.");
        foreach (var stroke in p.TerrainStrokes)
            if (stroke.SpaceId != p.Spaces[0].Id) throw new InvalidDataException("Мазок поверхности ссылается на отсутствующее пространство.");
        if (DefinitionIds(p).Distinct(StringComparer.Ordinal).Count() != DefinitionIds(p).Count()) throw new InvalidDataException("Повтор ID определений.");
    }
    private static void ValidateLinks(LinkComponent? links, ProjectDocument project)
    {
        if (!string.IsNullOrEmpty(links?.TargetPlacementId) && !project.Placements.Any(item => item.Id == links.TargetPlacementId))
            throw new InvalidDataException("Компонент links ссылается на отсутствующий placement.");
    }
    private static void ValidateGraphics(GraphicsComponent? graphics, ProjectDocument project, string owner)
    {
        if (graphics is null) return;
        if (!project.Assets.Any(a => a.Id == graphics.AssetId)) throw new InvalidDataException($"{owner} ссылается на отсутствующий graphics asset.");
        if (string.IsNullOrEmpty(graphics.DefaultClip)) return;
        var import = project.ComposerImports.SingleOrDefault(item => item.AtlasAssetId == graphics.AssetId);
        if (import is null || !import.Clips.Any(clip => clip.Name == graphics.DefaultClip))
            throw new InvalidDataException($"{owner}: клип '{graphics.DefaultClip}' отсутствует в выбранном ассете Asset Composer.");
    }
    private static string AssetExtension(string mediaType) => mediaType switch { "image/png" => ".png", "image/jpeg" => ".jpg", "application/json" => ".json", "application/zip" => ".zip", TheEnd.Runtime.Library.GroundMap.MediaType => TheEnd.Runtime.Library.GroundMap.Extension, TheEnd.Runtime.Library.HeightMap.MediaType => TheEnd.Runtime.Library.HeightMap.Extension, _ => throw new InvalidDataException("Неподдерживаемый тип ассета.") };
}
