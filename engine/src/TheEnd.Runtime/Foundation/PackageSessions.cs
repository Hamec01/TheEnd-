using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Foundation;

public sealed record SaveEntry(GameSave Save, DateTime SavedAtUtc);

/// <summary>When each version changes: ADR-006.</summary>
public static class GameVersions
{
    public const string Rules = "foundation-1";
}

public sealed class PackageSessions(ProjectRepository repository, TheEnd.Runtime.Library.ComposerPackLibrary? library = null)
{
    private readonly object gate = new();
    private readonly Dictionary<string, GameSave> sessions = [];
    private readonly Dictionary<string, GameWorld> worlds = [];
    private string PackagesRoot => Path.Combine(repository.Root, "packages");
    private string SavesRoot => Path.Combine(repository.Root, "saves");
    private string PackageDirectory(string id) { ProjectRepository.CheckId(id); return Path.Combine(PackagesRoot, id); }
    private string SavePath(string id) { ProjectRepository.CheckId(id); return Path.Combine(SavesRoot, id + ".json"); }
    // Content-addressed store shared by all packages: a 1 GB project is copied once, not on every Publish.
    private string BlobPath(AssetRef asset) => Path.Combine(PackagesRoot, "blobs", asset.Uri);
    private string AssetPath(string packageId, AssetRef asset)
    {
        var blob = BlobPath(asset);
        if (File.Exists(blob)) return blob;
        // Packages published before the shared store keep their own copy.
        var legacy = Path.Combine(PackageDirectory(packageId), asset.Uri);
        return File.Exists(legacy) ? legacy : throw new FileNotFoundException("Пакет: нет файла ассета " + asset.Id);
    }
    /// <summary>Streams the file into the store and checks its SHA-256 on the way; existing blobs are trusted (written only after verification).</summary>
    private void StoreBlob(string source, AssetRef asset)
    {
        var target = BlobPath(asset);
        if (File.Exists(target)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var input = File.OpenRead(source))
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var hasher = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256))
            {
                var buffer = new byte[1 << 20]; int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0) { hasher.AppendData(buffer, 0, read); output.Write(buffer, 0, read); }
                output.Flush(flushToDisk: true);
                if (Convert.ToHexStringLower(hasher.GetHashAndReset()) != asset.Sha256) throw new InvalidDataException("Хеш ассета не совпадает: " + asset.Id);
            }
            try { File.Move(temp, target); } catch (IOException) when (File.Exists(target)) { } // a parallel publish stored it first
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    /// <summary>File of a visual in the shared store, or null when it is gone: Play then draws a stand-in and the rules do not notice.</summary>
    public string? VisualFile(AssetRef asset)
    {
        var blob = BlobPath(asset);
        return File.Exists(blob) ? blob : null;
    }
    /// <summary>Chibi clips and effects the project shows, read from the library when publishing so the package no longer needs it.</summary>
    private List<(PackageVisual Visual, string Image, string? Clip)> CollectVisuals(ProjectDocument project)
    {
        var result = new List<(PackageVisual, string, string?)>();
        if (library is null) return result;
        static AssetRef Hashed(string file, string mediaType)
        {
            using var stream = File.OpenRead(file);
            var hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(stream));
            return new() { Id = "visual-" + hash[..16], Uri = "assets/" + hash + Path.GetExtension(file).ToLowerInvariant(), Sha256 = hash, MediaType = mediaType };
        }
        foreach (var id in TheEnd.Runtime.Library.ComposerPackLibrary.VisualEntryIds(project))
        {
            TheEnd.Runtime.Library.LibrarySource source;
            try { source = library.Find(id); } catch (KeyNotFoundException) { continue; }
            var clip = source.Entry.Group == "chibi-motion" ? Path.ChangeExtension(source.File, ".json") : null;
            if (clip is not null && !File.Exists(clip)) clip = null;
            result.Add((new PackageVisual { EntryId = id, Entry = source.Entry, X = source.X, Y = source.Y, Width = source.Width, Height = source.Height,
                Image = Hashed(source.File, "image/png"), Clip = clip is null ? null : Hashed(clip, "application/json") }, source.File, clip));
        }
        return result;
    }
    /// <summary>Modular chibi files the project shows. Every look shares them, however many characters use it.</summary>
    private List<(PackageRigFile File, string Source)> CollectRigFiles(ProjectDocument project)
    {
        var result = new List<(PackageRigFile, string)>();
        if (library?.Rig is not { } rig) return result;
        var looks = project.Characters.Select(c => ChibiRig.LookOf(c.MotionSet)).OfType<string>().Concat(VillageLooks.Needed(project)).Distinct(StringComparer.Ordinal).ToList();
        if (looks.Count == 0) return result;
        var worn = project.Items.Select(i => i.VisualModuleId).OfType<string>().Concat(project.VariationTemplates.Where(t => t.Kind == "character").SelectMany(t => t.Slots).SelectMany(s => s.Parts).Select(x => x.Module).OfType<string>());
        foreach (var path in rig.FilesFor(looks, worn))
        {
            var source = library.RigFilePath(path);
            if (!File.Exists(source)) continue;
            string hash;
            using (var stream = File.OpenRead(source)) hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(stream));
            result.Add((new PackageRigFile { Path = path, Asset = new() { Id = "rig-" + hash[..16], Uri = "assets/" + hash + Path.GetExtension(source).ToLowerInvariant(), Sha256 = hash,
                MediaType = source.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "application/json" } }, source));
        }
        return result;
    }
    /// <summary>A file of the modular pack for this package. Packages from before modular chibi read the library instead.</summary>
    public string? RigFile(ContentPackage package, string path)
    {
        if (package.RigFiles.FirstOrDefault(f => f.Path == path) is { } packaged) return VisualFile(packaged.Asset);
        if (package.RigFiles.Count > 0 || library is null) return null;
        var file = library.RigFilePath(path);
        return File.Exists(file) ? file : null;
    }
    public ChibiRig? LoadRig(ContentPackage package)
    {
        if (package.RigFiles.Count == 0 && library?.Rig is null) return null;
        return ChibiRig.Load(path => RigFile(package, path) is { } file ? File.ReadAllText(file) : null);
    }
    public static string PackageHash(ProjectDocument project, IReadOnlyList<PackageVisual>? visuals = null, IReadOnlyList<PackageRigFile>? rigFiles = null)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(ContractJson.Write(project))!.AsObject();
        // Additive optional scene data must not invalidate packages created before placements existed.
        if (project.Placements.Count == 0) node.Remove("placements");
        if (project.ComposerImports.Count == 0) node.Remove("composerImports");
        if (project.TerrainStrokes.Count == 0) node.Remove("terrainStrokes");
        if (project.Prefabs.Count == 0) node.Remove("prefabs");
        if (project.Items.Count == 0) node.Remove("items");
        if (project.Characters.Count == 0) node.Remove("characters");
        if (project.Arenas.Count == 0) node.Remove("arenas");
        if (project.Quests.Count == 0) node.Remove("quests");
        if (project.Skills.Count == 0) node.Remove("skills");
        if (project.Zones.Count == 0) node.Remove("zones");
        if (project.SceneFolders.Count == 0) node.Remove("sceneFolders");
        if (project.SceneGroups.Count == 0) node.Remove("sceneGroups");
        if (project.CompositePrefabs.Count == 0) node.Remove("compositePrefabs");
        if (project.CompositeInstances.Count == 0) node.Remove("compositeInstances");
        if (project.BrushPresets.Count == 0) node.Remove("brushPresets");
        if (project.QuestInteractions.Count == 0) node.Remove("questInteractions");
        if (project.DynamicQuestTemplates.Count == 0) node.Remove("dynamicQuestTemplates");
        if (project.Dialogues.Count == 0) node.Remove("dialogues");
        if (project.Scenes.Count == 0) node.Remove("scenes");
        if (project.NpcArchetypes.Count == 0) node.Remove("npcArchetypes");
        if (project.Settlements.Count == 0) node.Remove("settlements");
        if (project.SpawnSources.Count == 0) node.Remove("spawnSources");
        if (project.VariationTemplates.Count == 0) node.Remove("variationTemplates");
        if (project.VariationInstances.Count == 0) node.Remove("variationInstances");
        if (project.Habitats.Count == 0) node.Remove("habitats");
        if (project.Walls.Count == 0) node.Remove("walls");
        if (node["walls"] is System.Text.Json.Nodes.JsonArray wallList)
            foreach (var wall in wallList.OfType<System.Text.Json.Nodes.JsonObject>())
                foreach (var wallField in new[] { "towers", "gates", "stairs" }) if (wall[wallField] is System.Text.Json.Nodes.JsonArray { Count: 0 }) wall.Remove(wallField);
        if (project.Rooms.Count == 0) node.Remove("rooms");
        if (project.DoorShapes.Count == 0) node.Remove("doorShapes");
        node.Remove("mapRegions"); // the author's borders for editing: the game never reads them
        if (node["characters"] is System.Text.Json.Nodes.JsonArray chars)
            foreach (var ch in chars.OfType<System.Text.Json.Nodes.JsonObject>())
                foreach (var chField in new[] { "dialogueIds", "schedule" })
                    if (ch[chField] is System.Text.Json.Nodes.JsonArray { Count: 0 }) ch.Remove(chField);
        // Quest fields added with steps/zones/P2: absent in older packages, so empty ones must not change their hash.
        if (node["quests"] is System.Text.Json.Nodes.JsonArray quests)
            foreach (var quest in quests.OfType<System.Text.Json.Nodes.JsonObject>())
            {
                if (quest["steps"] is System.Text.Json.Nodes.JsonArray steps)
                    foreach (var step in steps.OfType<System.Text.Json.Nodes.JsonObject>())
                        foreach (var stepField in new[] { "transitions", "onEnterEffects", "onCompleteEffects" })
                            if (step[stepField] is System.Text.Json.Nodes.JsonArray { Count: 0 }) step.Remove(stepField);
                foreach (var field in new[] { "steps", "conditions", "triggers", "rewardFlags", "revealConditions", "dependencies", "outcomes", "completionEffects" })
                    if (quest[field] is System.Text.Json.Nodes.JsonArray { Count: 0 }) quest.Remove(field);
            }
        // The prefix is frozen, not GameVersions.Rules: published packages must keep verifying.
        // Without visuals the hash is what it always was, so older packages keep verifying.
        var visualsPart = visuals is { Count: > 0 } ? "\n" + string.Join("\n", visuals.Select(ContractJson.Write<PackageVisual>)) : "";
        var rigPart = rigFiles is { Count: > 0 } ? "\n" + string.Join("\n", rigFiles.Select(ContractJson.Write<PackageRigFile>)) : "";
        return ContractJson.Hash("foundation-1\n" + node.ToJsonString(ContractJson.Options) + visualsPart + rigPart);
    }
    public ContentPackage Publish(string projectId, long expectedRevision)
    {
        // Validation and asset copying run outside the session lock: Play keeps ticking during a long first publish.
        {
            var p = repository.Open(projectId).Project;
            if (p.Revision != expectedRevision) throw new InvalidDataException("Ревизия изменилась. Публикация отменена.");
            ProjectRepository.Validate(p);
            var gameplay = GameplayRules.Diagnose(p);
            if (gameplay.Errors.Count > 0)
                throw new InvalidDataException("Публикация остановлена, черновик сохранён:" + Environment.NewLine + string.Join(Environment.NewLine, gameplay.Errors.Take(20).Select(e => $"• {e.Message} ({e.Path})")));
            foreach (var placement in p.Placements)
                if ((placement.X < 0 || placement.Z < 0 || placement.X > p.Spaces[0].Width || placement.Z > p.Spaces[0].Depth) && Rooms.Around(p, placement.X, placement.Z) is null)
                    throw new InvalidDataException($"placements[{placement.Id}]: объект за границами карты. Draft сохранён; переместите объект перед публикацией.");
            // The game reads a character's look from its fields: what its shared instance gives is written in once, here.
            p = Variations.Bake(p);
            var visuals = CollectVisuals(p);
            var rigFiles = CollectRigFiles(p);
            var hash = PackageHash(p, visuals.Select(v => v.Visual).ToList(), rigFiles.Select(f => f.File).ToList());
            var package = new ContentPackage { SchemaVersion = 1, Id = "package-" + hash, Hash = hash, RulesVersion = GameVersions.Rules, Project = p, Visuals = visuals.Select(v => v.Visual).ToList(), RigFiles = rigFiles.Select(f => f.File).ToList() };
            var directory = PackageDirectory(package.Id);
            var path = Path.Combine(directory, "package.json");
            // Identical publishes reuse the immutable package: nothing is read or copied again.
            if (File.Exists(path)) return LoadPackage(package.Id);
            foreach (var asset in p.Assets) StoreBlob(Path.Combine(repository.DirectoryFor(projectId), asset.Uri), asset);
            foreach (var (visual, image, clip) in visuals)
            {
                StoreBlob(image, visual.Image);
                if (clip is not null) StoreBlob(clip, visual.Clip!);
            }
            foreach (var (file, source) in rigFiles) StoreBlob(source, file.Asset);
            lock (gate)
            {
                Directory.CreateDirectory(directory);
                if (!File.Exists(path)) AtomicJsonFile.Write(path, ContractJson.Write(package));
            }
            return LoadPackage(package.Id);
        }
    }
    public ContentPackage LoadPackage(string id)
    {
        lock (gate)
        {
            var package = ContractJson.Read<ContentPackage>(File.ReadAllText(Path.Combine(PackageDirectory(id), "package.json")));
            ProjectRepository.Validate(package.Project);
            if (package.Id != id || package.Hash != PackageHash(package.Project, package.Visuals, package.RigFiles) || id != "package-" + package.Hash)
                throw new InvalidDataException("Пакет повреждён или несовместим.");
            // Blobs are verified when written; loading only checks presence instead of re-hashing every asset.
            foreach (var asset in package.Project.Assets) _ = AssetPath(id, asset);
            return package;
        }
    }
    /// <summary>A new game. <paramref name="from"/>: the hero starts there and not at the spawn point, for this game only.</summary>
    public PlaySnapshot Play(string packageId, (double X, double Z)? from = null)
    {
        lock (gate)
        {
            var package = LoadPackage(packageId);
            var state = new GameSave { SchemaVersion = 1, Id = "session-" + Guid.NewGuid().ToString("N"), PackageId = package.Id,
                PackageHash = package.Hash, RulesVersion = GameVersions.Rules, WorldTick = 0,
                RngState = Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(8)), Paused = false, ReceiptIds = [] };
            var world = new GameWorld(package.Project, Seed(state), GroundMapOf(package), CoverMapOf(package), HeightMapOf(package));
            if (from is { } place && !world.StartAt(place.X, place.Z)) throw new InvalidDataException("Здесь герою негде встать: вокруг вода или горы. Выберите другое место.");
            sessions.Add(state.Id, state);
            worlds[state.Id] = world;
            return new() { Session = WithWorld(state), Package = package };
        }
    }
    public void Tick()
    {
        lock (gate)
            foreach (var id in sessions.Keys.ToArray())
                if (!sessions[id].Paused)
                {
                    var world = worlds[id]; world.Step();
                    sessions[id] = sessions[id] with { WorldTick = world.Tick }; frames.Remove(id);
                }
    }
    /// <summary>Is there a game that goes on now.</summary>
    public bool Running { get { lock (gate) return sessions.Values.Any(s => !s.Paused); } }
    /// <summary>One part of a tick (<see cref="GameWorld.StepPart"/>) for every running game. <paramref name="due"/>: the moment it stands for, <paramref name="now"/>: the moment it is done, seconds of the steady clock.</summary>
    public void TickPart(double due, double now)
    {
        lock (gate)
        {
            steppedDue = due; late = Math.Max(now - due, late * .995);
            foreach (var id in sessions.Keys.ToArray())
                if (!sessions[id].Paused)
                {
                    var world = worlds[id];
                    if (world.Waiting) { var until = System.Diagnostics.Stopwatch.GetTimestamp() + System.Diagnostics.Stopwatch.Frequency * WaitSliceMs / 1000; do world.Step(); while (world.Waiting && System.Diagnostics.Stopwatch.GetTimestamp() < until); }
                    else world.StepPart();
                    if (sessions[id].WorldTick != world.Tick) sessions[id] = sessions[id] with { WorldTick = world.Tick };
                    frames.Remove(id);
                }
        }
    }
    private double steppedDue, late;
    /// <summary>While the hero waits, time runs as fast as the machine can; after each such piece the picture gets its turn.</summary>
    private const int WaitSliceMs = 10;
    public bool Waiting { get { lock (gate) return sessions.Any(s => !s.Value.Paused && worlds[s.Key].Waiting); } }
    private readonly Dictionary<string, GameWorldState> frames = [];
    /// <summary>The newest state with the moment it stands for and how late steps have lately been. The same object until the world changes: a frame in between copies nothing.</summary>
    public (GameWorldState World, double Due, double Late)? FrameAt(string id)
    {
        lock (gate)
        {
            if (!worlds.TryGetValue(id, out var world)) return null;
            if (!frames.TryGetValue(id, out var state)) { if (frames.Count > 4) frames.Clear(); frames[id] = state = world.State(); }
            return (state, steppedDue, late);
        }
    }
    /// <summary>An order from the window. Unlike <see cref="Input"/> it does not copy the whole world to answer.</summary>
    public void Order(string id, PlayerInput input) { lock (gate) { _ = State(id); worlds[id].Input(input); frames.Remove(id); } }
    private GameSave State(string id)
    {
        ProjectRepository.CheckId(id);
        return sessions.TryGetValue(id, out var state) ? state : throw new KeyNotFoundException("Сессия не найдена.");
    }
    private GameSave WithWorld(GameSave state) => state with { World = worlds.TryGetValue(state.Id, out var world) ? world.State() : null };
    public GameSave Snapshot(string id) { lock (gate) return WithWorld(State(id)); }
    /// <summary>Live world for the renderer: one cheap copy per frame, taken under the simulation lock.</summary>
    public GameWorldState? Frame(string id) { lock (gate) return worlds.TryGetValue(id, out var world) ? world.State() : null; }
    public GameSave Input(string id, PlayerInput input)
    {
        lock (gate)
        {
            var state = State(id);
            worlds[id].Input(input); frames.Remove(id);
            return WithWorld(state);
        }
    }
    public GameSave Pause(string id, bool paused) { lock (gate) return WithWorld(sessions[id] = State(id) with { Paused = paused }); }
    public GameSave Save(string id)
    {
        lock (gate)
        {
            var state = State(id);
            Directory.CreateDirectory(SavesRoot);
            var full = WithWorld(state);
            AtomicJsonFile.Write(SavePath(id), ContractJson.Write(full));
            return full;
        }
    }
    public List<GameSave> ListSaves() { lock (gate) return ReadableSaves().Select(entry => entry.Save).ToList(); }
    /// <summary>Saves newest first. A damaged file is left out and stays on disk; it does not hide the others.</summary>
    private List<SaveEntry> ReadableSaves()
    {
        var entries = new List<SaveEntry>();
        if (!Directory.Exists(SavesRoot)) return entries;
        foreach (var path in Directory.GetFiles(SavesRoot, "*.json"))
        {
            try { entries.Add(new(ContractJson.Read<GameSave>(File.ReadAllText(path)), File.GetLastWriteTimeUtc(path))); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException) { }
        }
        return entries.OrderByDescending(entry => entry.SavedAtUtc).ToList();
    }
    public List<SaveEntry> SavesOf(string projectId)
    {
        lock (gate)
        {
            var projects = new Dictionary<string, string?>(StringComparer.Ordinal);
            return ReadableSaves().Where(entry =>
            {
                if (!projects.TryGetValue(entry.Save.PackageId, out var owner))
                {
                    try { owner = LoadPackage(entry.Save.PackageId).Project.Id; }
                    catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or KeyNotFoundException) { owner = null; }
                    projects[entry.Save.PackageId] = owner;
                }
                return owner == projectId;
            }).ToList();
        }
    }
    /// <summary>Loads a save on the given package. When the save cannot move there, it runs on its own package and Notice says why.</summary>
    public (PlaySnapshot Play, string? Notice) ContinueOn(string saveId, ContentPackage package)
    {
        lock (gate)
        {
            var state = ContractJson.Read<GameSave>(File.ReadAllText(SavePath(saveId)));
            if (state.PackageId == package.Id) return (Restore(saveId, package.Id), null);
            try { return (RebaseSave(saveId, package.Id), "Сохранение перенесено на текущий контент."); }
            catch (InvalidDataException e) { return (Restore(saveId, state.PackageId), $"Запущено на контенте, с которым сделано сохранение: {e.Message}"); }
        }
    }
    public PlaySnapshot Restore(string saveId, string expectedPackageId)
    {
        lock (gate)
        {
            var state = ContractJson.Read<GameSave>(File.ReadAllText(SavePath(saveId)));
            var package = LoadPackage(expectedPackageId);
            if (state.Id != saveId || state.PackageId != package.Id || state.PackageHash != package.Hash || state.RulesVersion != package.RulesVersion)
                throw new InvalidDataException("Сохранение относится к другому пакету или версии правил.");
            var world = state.World is null ? new GameWorld(package.Project, Seed(state), GroundMapOf(package), CoverMapOf(package), HeightMapOf(package)) : GameWorld.Restore(package.Project, state.World, state.WorldTick, Seed(state), GroundMapOf(package), CoverMapOf(package), HeightMapOf(package));
            sessions[state.Id] = ContractJson.Copy(state) with { World = null };
            worlds[state.Id] = world;
            return new() { Session = WithWorld(sessions[state.Id]), Package = package };
        }
    }
    private TheEnd.Runtime.Library.GroundMap? GroundMapOf(ContentPackage package) => MapOf(package, package.Project.Spaces[0].GroundMapAssetId);
    private TheEnd.Runtime.Library.GroundMap? CoverMapOf(ContentPackage package) => MapOf(package, package.Project.Spaces[0].CoverMapAssetId);
    private TheEnd.Runtime.Library.HeightMap? HeightMapOf(ContentPackage package) => package.Project.Spaces[0].HeightMapAssetId is { } id ? TheEnd.Runtime.Library.HeightMap.Load(AssetPath(package.Id, package.Project.Assets.Single(a => a.Id == id))) : null;
    private TheEnd.Runtime.Library.GroundMap? MapOf(ContentPackage package, string? id) => id is null ? null : TheEnd.Runtime.Library.GroundMap.Load(AssetPath(package.Id, package.Project.Assets.Single(a => a.Id == id)));
    private static ulong Seed(GameSave state) => Convert.ToUInt64(state.RngState, 16);
    /// <summary>Continues a save on another package of the same project in a new session. The save file stays untouched;
    /// a save that refers to removed content is refused with the reason (ADR-006).</summary>
    public PlaySnapshot RebaseSave(string saveId, string targetPackageId)
    {
        lock (gate)
        {
            var state = ContractJson.Read<GameSave>(File.ReadAllText(SavePath(saveId)));
            var source = LoadPackage(state.PackageId);
            var target = LoadPackage(targetPackageId);
            if (source.Project.Id != target.Project.Id) throw new InvalidDataException("Сохранение относится к другому проекту.");
            if (state.RulesVersion != target.RulesVersion || state.SchemaVersion != target.SchemaVersion)
                throw new InvalidDataException($"Нет переноса сохранения с версии правил {state.RulesVersion} на {target.RulesVersion}.");
            var world = state.World is null ? new GameWorld(target.Project, Seed(state), GroundMapOf(target), CoverMapOf(target)) : GameWorld.Restore(target.Project, state.World, state.WorldTick, Seed(state), GroundMapOf(target), CoverMapOf(target));
            var id = "session-" + Guid.NewGuid().ToString("N");
            sessions[id] = ContractJson.Copy(state) with { Id = id, PackageId = target.Id, PackageHash = target.Hash, World = null };
            worlds[id] = world;
            return new() { Session = WithWorld(sessions[id]), Package = target };
        }
    }
    public void Stop(string id) { lock (gate) { _ = State(id); sessions.Remove(id); worlds.Remove(id); } }
}
