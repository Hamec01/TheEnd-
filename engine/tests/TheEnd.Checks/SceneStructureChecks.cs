using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;

/// <summary>P1-004: folders arrange the author's list and change nothing in the world; groups hold objects together and can always be undone.</summary>
static class SceneStructureChecks
{
    static EditOperation Op(string type) => new() { Type = type, Name = null, Width = null, Depth = null, AssetId = null };

    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        var root = Path.Combine(Path.GetTempPath(), "theend-scene-" + Guid.NewGuid().ToString("N"));
        try { Scenario(root, check, reject); }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    static void Scenario(string root, Action<bool, string> check, Action<Action, string> reject)
    {
        var repository = new ProjectRepository(root);
        var empty = repository.Create(new() { Name = "Папки", Width = 100, Depth = 100 }).Project;
        var id = empty.Id; var art = repository.ImportMarker(id, "npc");
        ProjectDocument Now() => repository.Open(id).Project;
        EditResponse Command(string type, params EditOperation[] operations) => repository.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = id,
            ExpectedRevision = Now().Revision, Type = type, Operations = [.. operations] });
        check(PackageSessions.PackageHash(empty) == PackageSessions.PackageHash(empty with { SceneFolders = [], SceneGroups = [] }), "scene tree: empty folders and groups change no package made before they existed");
        WorldPlacement Placed(string name, string? folder = null, string? group = null) => new() { Id = name, AssetId = art.Id, SpaceId = "world-main", X = 10, Z = 10, Width = 1, Height = 1, Rotation = 0, Kind = "object", FolderId = folder, GroupId = group };

        var forest = new SceneFolder { Id = "folder-forest", Name = "Лес", Order = 0 };
        var deep = new SceneFolder { Id = "folder-deep", Name = "Чаща", Order = 1, ParentFolderId = forest.Id };
        check(Command("editor.batch", Op("folder.upsert") with { Folder = forest }, Op("folder.upsert") with { Folder = deep },
            Op("object.place") with { Placement = Placed("oak", deep.Id) }, Op("object.place") with { Placement = Placed("rock") }).Result.Accepted, "scene tree: nested folders and objects in them");
        var inside = SceneStructure.View(Now());
        check(inside.Hidden.Count == 0 && inside.Locked.Count == 0, "scene tree: a folder does nothing until it is told to");
        Command("editor.batch", Op("folder.upsert") with { Folder = forest with { EditorHidden = true, EditorLocked = true } });
        var view = SceneStructure.View(Now());
        check(view.Hidden.SetEquals(["oak"]) && view.Locked.SetEquals(["oak"]), "scene tree: flags of a folder hold for everything inside it, however deep");
        var sprite = new DrawSprite { Id = "oak", TextureId = "t", X = 0, Z = 0, Width = 1, Height = 1, PivotX = 0, PivotY = 0, Frame = 0, Layer = 0, Rotation = 0, Fit = "stretch" };
        var list = new DrawList { ProtocolVersion = 1, ProjectId = id, Revision = 1, Width = 100, Depth = 100, PreviewOnly = true, Textures = [], Sprites = [sprite, sprite with { Id = "rock" }], TerrainStrokes = [], Placements = [], ActorTextures = [] };
        check(SceneStructure.Apply(list, view).Sprites.Select(s => s.Locked == true).SequenceEqual([true, false]), "scene tree: objects of a locked folder are drawn as locked; others are not");
        Command("editor.batch", Op("folder.upsert") with { Folder = forest });
        var positions = Now().Placements.Select(p => (p.Id, p.X, p.Z)).ToList();
        Command("editor.batch", Op("object.transform") with { Placement = Now().Placements.Single(p => p.Id == "rock") with { FolderId = forest.Id } });
        check(Now().Placements.Select(p => (p.Id, p.X, p.Z)).SequenceEqual(positions), "scene tree: moving between folders leaves the world alone");

        check(!Command("editor.batch", Op("folder.upsert") with { Folder = forest with { ParentFolderId = deep.Id } }).Result.Accepted, "scene tree: a folder cannot end up inside itself");
        check(!Command("editor.batch", Op("folder.upsert") with { Folder = deep with { ParentFolderId = "folder-none" } }).Result.Accepted, "scene tree: a folder in a missing folder is rejected");
        check(!Command("editor.batch", Op("object.place") with { Placement = Placed("lost", "folder-none") }).Result.Accepted, "scene tree: an object in a missing folder is rejected");
        check(!Command("editor.batch", Op("folder.upsert") with { Folder = forest with { Name = "  " } }).Result.Accepted, "scene tree: a folder needs a name");

        Command("editor.batch", Op("folder.remove") with { DefinitionId = deep.Id });
        check(Now().Placements.Single(p => p.Id == "oak").FolderId == forest.Id && Now().SceneFolders.All(f => f.Id != deep.Id), "scene tree: removing a folder lifts what it holds one level up");
        Command("editor.undo");
        check(Now().SceneFolders.Any(f => f.Id == deep.Id) && Now().Placements.Single(p => p.Id == "oak").FolderId == deep.Id, "scene tree: one Undo brings the folder and its objects back");
        Command("editor.batch", Op("folder.remove") with { DefinitionId = forest.Id });
        check(Now().SceneFolders.Single().ParentFolderId is null && Now().Placements.Single(p => p.Id == "rock").FolderId is null, "scene tree: a subfolder lifts to the top with its parent gone");
        Command("editor.undo");
        Command("editor.batch", Now().Placements.Select(p => Op("object.transform") with { Placement = p with { FolderId = null } }).ToArray());

        var group = new SceneGroup { Id = "group-a", Name = "Кузница" };
        Command("editor.batch", Op("group.upsert") with { Group = group },
            Op("object.transform") with { Placement = Now().Placements.Single(p => p.Id == "oak") with { GroupId = group.Id } },
            Op("object.transform") with { Placement = Now().Placements.Single(p => p.Id == "rock") with { GroupId = group.Id } },
            Op("object.place") with { Placement = Placed("free") });
        check(SceneStructure.Members(Now(), "oak").OrderBy(x => x).SequenceEqual(["oak", "rock"]) && SceneStructure.Members(Now(), "free").SequenceEqual(["free"]), "group: members go together; an object outside goes alone");
        check(SceneStructure.Expand(Now(), ["oak", "free"]).Order().SequenceEqual(["free", "oak", "rock"]), "group: a rectangle over one member takes the group, in one pass");
        var (copies, groups) = SceneStructure.RemapCopies(Now().Placements.Where(p => p.GroupId == group.Id).Select(p => p with { Id = p.Id + "-copy" }).ToList(), Now(), () => "group-b");
        check(groups.Single().Id == "group-b" && groups[0].Name.Contains("Кузница") && copies.All(p => p.GroupId == "group-b"), "group: a copied group is a new group of its own");
        var (lone, none) = SceneStructure.RemapCopies([Now().Placements.Single(p => p.Id == "oak") with { Id = "oak-copy" }], Now(), () => "group-c");
        check(none.Count == 0 && lone.Single().GroupId is null, "group: a copy of one member belongs to no group");
        var (homeless, _) = SceneStructure.RemapCopies([Placed("x", "folder-elsewhere")], Now(), () => "group-d");
        check(homeless.Single().FolderId is null, "group: a folder this project lacks is dropped from a copy");

        Command("editor.batch", Op("group.remove") with { DefinitionId = group.Id });
        check(Now().SceneGroups.Count == 0 && Now().Placements.Count == 3 && Now().Placements.All(p => p.GroupId is null), "group: ungrouping keeps every object");
        Command("editor.undo");
        check(Now().SceneGroups.Single().Id == group.Id && Now().Placements.Count(p => p.GroupId == group.Id) == 2, "group: one Undo brings it back");
        Command("editor.batch", Op("object.remove") with { PlacementId = "oak" }, Op("object.remove") with { PlacementId = "rock" });
        check(Now().SceneGroups.Count == 0, "group: goes away with its last object");
        check(repository.Open(id).Project.Placements.Single().Id == "free" && new ProjectRepository(root).Open(id).Project.SceneFolders.Count == Now().SceneFolders.Count, "scene tree: survives a reopen through a new repository");
    }
}
