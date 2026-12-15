using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;

/// <summary>P0-005 acceptance: one operation is one Undo, damage and interruption, opening writes nothing, Play and saves stay apart (ADR-008).</summary>
static class EditorOperationChecks
{
    static EditOperation Op(string type) => new() { Type = type, Name = null, Width = null, Depth = null, AssetId = null };

    public static void Run(Action<bool, string> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "theend-operations-" + Guid.NewGuid().ToString("N"));
        try { Scenario(root, check); }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    static void Scenario(string root, Action<bool, string> check)
    {
        var repository = new ProjectRepository(root);
        var project = repository.Create(new() { Name = "Операции", Width = 100, Depth = 100 }).Project;
        var id = project.Id;
        ProjectDocument Now(ProjectRepository? from = null) => (from ?? repository).Open(id).Project;
        EditResponse Command(string type, params EditOperation[] operations)
        {
            var current = Now();
            return repository.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = id, ExpectedRevision = current.Revision, Type = type, Operations = [.. operations] });
        }
        var art = repository.ImportMarker(id, "npc");
        WorldPlacement Stamp(string name, string? prefab = null) => new() { Id = name, AssetId = art.Id, PrefabId = prefab, SpaceId = "world-main", X = 10, Z = 10, Width = 2, Height = 2, Rotation = 0, Kind = "object", Name = name };
        var prefab = new PrefabDefinition { Id = "prefab-lib-house", Name = "Дом", Kind = "object", Components = new() { Graphics = new() { AssetId = art.Id, DefaultClip = "", Autoplay = false } } };

        // The brush: first stamp brings its prefab, a whole stroke is one step, and the brush still works after Undo.
        var revision = Now().Revision;
        check(Command("editor.batch", Op("prefab.upsert") with { Prefab = prefab }, Op("object.place") with { Placement = Stamp("a", prefab.Id) }, Op("object.place") with { Placement = Stamp("b", prefab.Id) }).Result.Accepted
            && Now().Revision == revision + 1 && Now().Placements.Count == 2 && Now().Prefabs.Count == 1, "operations: prefab and a stroke of stamps are one revision");
        var undone = Command("editor.undo").Snapshot;
        check(undone.Project.Placements.Count == 0 && undone.Project.Prefabs.Count == 0 && !undone.CanUndo, "operations: one Undo removes the stroke and its prefab, leaving nothing behind");
        check(Command("editor.batch", Op("prefab.upsert") with { Prefab = prefab }, Op("object.place") with { Placement = Stamp("c", prefab.Id) }).Result.Accepted, "operations: the same brush stamps again after Undo");
        var withoutPrefab = Command("editor.batch", Op("object.place") with { Placement = Stamp("orphan", "prefab-missing") });
        check(!withoutPrefab.Result.Accepted && Now().Placements.Count == 1, "operations: a stamp without its prefab is rejected whole");

        // Undo and Redo chains survive a restart and are transactional.
        check(Command("editor.batch", Op("object.transform") with { Placement = Stamp("c", prefab.Id) with { X = 40 } }).Result.Accepted, "operations: object moved");
        check(Command("editor.batch", Op("object.remove") with { PlacementId = "c" }).Result.Accepted, "operations: object removed");
        var reopened = new ProjectRepository(root);
        var before = ContractJson.Write(Now(reopened) with { Revision = 0 });
        var step = reopened.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-u1", ProjectId = id, ExpectedRevision = Now(reopened).Revision, Type = "editor.undo", Operations = [] }).Snapshot;
        check(step.CanRedo && step.Project.Placements.Single().X == 40, "operations: Undo after reopen restores the removed object in its moved place");
        step = reopened.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-r1", ProjectId = id, ExpectedRevision = step.Project.Revision, Type = "editor.redo", Operations = [] }).Snapshot;
        check(ContractJson.Write(step.Project with { Revision = 0 }) == before && !step.CanRedo, "operations: Redo after reopen returns exactly the same project");
        step = reopened.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-u2", ProjectId = id, ExpectedRevision = step.Project.Revision, Type = "editor.undo", Operations = [] }).Snapshot;
        step = reopened.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-new", ProjectId = id, ExpectedRevision = step.Project.Revision, Type = "editor.batch",
            Operations = [Op("project.rename") with { Name = "Новое имя" }] }).Snapshot;
        check(!step.CanRedo, "operations: a new edit clears Redo");
        check(!reopened.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-stale", ProjectId = id, ExpectedRevision = step.Project.Revision - 1, Type = "editor.undo", Operations = [] }).Result.Accepted
            && Now().Revision == step.Project.Revision, "operations: Undo on a stale revision is a conflict and changes nothing");

        // Composer import is one Undo too, and can be repeated after it.
        var revisionBefore = Now().Revision;
        var imported = repository.ImportComposerPackage(id, revisionBefore, "composer", "entity", "hero", "1", ComposerZip()).Project;
        check(imported.Revision == revisionBefore + 1 && imported.ComposerImports.Count == 1, "operations: Composer import is one revision");
        var afterUndo = Command("editor.undo").Snapshot.Project;
        check(afterUndo.ComposerImports.Count == 0 && afterUndo.Assets.All(a => !a.Id.StartsWith("composer-", StringComparison.Ordinal)), "operations: one Undo removes the import");
        check(Command("editor.redo").Snapshot.Project.ComposerImports.Count == 1, "operations: Redo returns the import");
        Command("editor.undo");
        check(repository.ImportComposerPackage(id, Now().Revision, "composer", "entity", "hero", "1", ComposerZip()).Project.ComposerImports.Count == 1, "operations: the same package imports again after Undo");

        // Opening writes nothing, even when history needs trimming.
        var file = Path.Combine(repository.DirectoryFor(id), "project.json");
        var bytes = File.ReadAllBytes(file); var written = File.GetLastWriteTimeUtc(file);
        _ = new ProjectRepository(root).Open(id);
        check(File.ReadAllBytes(file).SequenceEqual(bytes) && File.GetLastWriteTimeUtc(file) == written, "operations: opening a project does not write it");
        var node = JsonNode.Parse(Encoding.UTF8.GetString(bytes))!;
        var history = node["undoSnapshots"]!.AsArray();
        var first = history[0]!.GetValue<string>();
        for (var i = 0; i < 30; i++) history.Insert(0, first);
        var overLimit = node.ToJsonString();
        File.WriteAllText(file, overLimit);
        var trimmed = new ProjectRepository(root);
        check(trimmed.Open(id).CanUndo && File.ReadAllText(file) == overLimit, "operations: over-long history is trimmed in memory, the file stays until the next edit");
        File.WriteAllBytes(file, bytes);

        // A lost history snapshot only shortens Undo.
        var fresh = repository.Create(new() { Name = "История", Width = 50, Depth = 50 }).Project;
        var rev = 0L;
        foreach (var name in new[] { "Один", "Два", "Три", "Четыре" })
            rev = repository.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = fresh.Id, ExpectedRevision = rev, Type = "editor.batch", Operations = [Op("project.rename") with { Name = name }] }).Snapshot.Project.Revision;
        var freshFile = Path.Combine(repository.DirectoryFor(fresh.Id), "project.json");
        var snapshots = ContractJson.Read<ProjectStoreFile>(File.ReadAllText(freshFile)).UndoSnapshots;
        var lostPath = Path.Combine(repository.DirectoryFor(fresh.Id), "history", snapshots[1] + ".json");
        File.Move(lostPath, lostPath + ".away");
        var damaged = new ProjectRepository(root);
        var opened = damaged.Open(fresh.Id);
        check(opened.Project.Name == "Четыре" && opened.CanUndo && damaged.LostHistorySnapshots(fresh.Id) == 2, "operations: a lost snapshot does not block the project and is reported");
        var back = damaged.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-b1", ProjectId = fresh.Id, ExpectedRevision = opened.Project.Revision, Type = "editor.undo", Operations = [] }).Snapshot;
        back = damaged.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-b2", ProjectId = fresh.Id, ExpectedRevision = back.Project.Revision, Type = "editor.undo", Operations = [] }).Snapshot;
        check(back.Project.Name == "Два" && !back.CanUndo, "operations: Undo reaches back to the gap and stops");
        File.Move(lostPath + ".away", lostPath);
        var snapshotBytes = File.ReadAllBytes(lostPath);
        File.WriteAllText(lostPath, "испорчено");
        var corrupt = new ProjectRepository(root); var whole = corrupt.Open(fresh.Id).Project;
        var refused = corrupt.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-b3", ProjectId = fresh.Id, ExpectedRevision = whole.Revision, Type = "editor.undo", Operations = [] });
        check(whole.Name == "Два", "operations: a corrupted snapshot does not block the project");
        check(!refused.Result.Accepted && !refused.Snapshot.CanUndo && refused.Snapshot.Project.Name == "Два" && File.Exists(lostPath), "operations: Undo onto a corrupted snapshot is refused, the project and the file stay");
        File.WriteAllBytes(lostPath, snapshotBytes);

        // An interrupted write leaves a temp file and maybe an unreferenced snapshot: neither matters.
        File.WriteAllText(file + ".0123456789abcdef.tmp", "{ обрыв");
        File.WriteAllText(Path.Combine(repository.DirectoryFor(id), "history", new string('a', 64) + ".json"), "{ обрыв");
        var interrupted = new ProjectRepository(root);
        check(interrupted.Open(id).Project.Revision == Now().Revision && interrupted.List().Count == 2 && interrupted.LostHistorySnapshots(id) == 0, "operations: leftovers of an interrupted write do not affect the project");
        var failing = Encoding.UTF8.GetBytes("новое");
        var target = Path.Combine(root, "atomic.json");
        File.WriteAllText(target, "старое");
        try { AtomicJsonFile.WriteBytes(target, failing, () => throw new IOException("сбой")); } catch (IOException) { }
        check(File.ReadAllText(target) == "старое" && Directory.GetFiles(root, "atomic.json*").Length == 1, "operations: a failed replace keeps the old file and removes its temp");

        // Play: a defined content version, separate from authoring; saves filtered by project, damage isolated.
        var game = repository.Create(new() { Name = "Игра", Width = 50, Depth = 50 }).Project;
        var other = repository.Create(new() { Name = "Другая", Width = 50, Depth = 50 }).Project;
        var sessions = new PackageSessions(repository);
        var package = sessions.Publish(game.Id, 0);
        var otherPackage = sessions.Publish(other.Id, 0);
        var play = sessions.Play(package.Id);
        var authoredBefore = File.ReadAllBytes(Path.Combine(repository.DirectoryFor(game.Id), "project.json"));
        sessions.Input(play.Session.Id, new() { Type = "moveTo", X = 30, Z = 25 });
        for (var i = 0; i < 20; i++) sessions.Tick();
        var saved = sessions.Save(play.Session.Id);
        var otherSave = sessions.Save(sessions.Play(otherPackage.Id).Session.Id);
        check(File.ReadAllBytes(Path.Combine(repository.DirectoryFor(game.Id), "project.json")).SequenceEqual(authoredBefore) && !File.Exists(Path.Combine(repository.DirectoryFor(game.Id), saved.Id + ".json")), "operations: Play and saves leave the authored project alone");
        check(sessions.SavesOf(game.Id).Select(e => e.Save.Id).SequenceEqual([saved.Id]) && sessions.SavesOf(other.Id).Select(e => e.Save.Id).SequenceEqual([otherSave.Id]), "operations: each project lists only its own saves");
        var sameVersion = sessions.ContinueOn(saved.Id, package);
        check(sameVersion.Notice is null && sameVersion.Play.Session.Id == saved.Id && sameVersion.Play.Session.WorldTick == saved.WorldTick, "operations: a save on its own package loads as is");
        check(repository.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-g1", ProjectId = game.Id, ExpectedRevision = 0, Type = "editor.batch", Operations = [Op("project.rename") with { Name = "Игра 2" }] }).Result.Accepted, "operations: content edited");
        var newer = sessions.Publish(game.Id, 1);
        var moved = sessions.ContinueOn(saved.Id, newer);
        check(moved.Notice is not null && moved.Play.Package.Id == newer.Id && moved.Play.Session.Id != saved.Id, "operations: a save moves to newer content and says so");
        var foreign = sessions.ContinueOn(saved.Id, otherPackage);
        check(foreign.Play.Package.Id == package.Id && foreign.Notice!.Contains("другому проекту", StringComparison.Ordinal), "operations: a save that cannot move runs on its own content and says why");
        var saveFile = Path.Combine(root, "saves", otherSave.Id + ".json");
        var goodSave = File.ReadAllBytes(saveFile);
        File.WriteAllText(saveFile, "{ обрыв");
        check(sessions.ListSaves().Any(s => s.Id == saved.Id) && sessions.SavesOf(other.Id).Count == 0 && File.ReadAllText(saveFile) == "{ обрыв", "operations: a damaged save hides only itself and stays on disk");
        File.WriteAllBytes(saveFile, goodSave);
        var packageFile = Path.Combine(root, "packages", otherPackage.Id, "package.json");
        var goodPackage = File.ReadAllBytes(packageFile);
        File.WriteAllText(packageFile, "{ обрыв");
        check(sessions.SavesOf(other.Id).Count == 0 && sessions.SavesOf(game.Id).Count == 1, "operations: a save of a damaged package is not offered, others are");
        File.WriteAllBytes(packageFile, goodPackage);
    }

    static byte[] ComposerZip()
    {
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aL1sAAAAASUVORK5CYII=");
        var manifest = """{"frames":{"hero_idle_000":{"frame":{"x":0,"y":0,"w":1,"h":1},"rotated":false,"trimmed":false,"spriteSourceSize":{"x":0,"y":0,"w":1,"h":1},"sourceSize":{"w":1,"h":1},"pivot":{"x":0.5,"y":0.85}}},"animations":{"idle":["hero_idle_000"]},"clipsMeta":{"idle":{"fps":8,"durationMs":1000,"loops":true,"frameCount":1,"pivot":{"x":0.5,"y":0.85}}},"meta":{"app":"Asset Composer","version":"1","image":"hero.png","format":"RGBA8888","size":{"w":1,"h":1},"scale":"1"}}""";
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string name, byte[] data) { var entry = archive.CreateEntry(name); using var stream = entry.Open(); stream.Write(data); }
            Add("hero/hero.png", png); Add("hero/hero.atlas.json", Encoding.UTF8.GetBytes(manifest)); Add("hero/hero.entity.json", Encoding.UTF8.GetBytes("{}"));
        }
        return output.ToArray();
    }
}
