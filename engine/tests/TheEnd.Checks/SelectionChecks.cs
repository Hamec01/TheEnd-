using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Library;

/// <summary>P1-002: one selection for every panel, and group actions that keep distances exact, leave locked objects alone and are one Undo.</summary>
static class SelectionChecks
{
    static EditOperation Op(string type) => new() { Type = type, Name = null, Width = null, Depth = null, AssetId = null };

    public static void Run(Action<bool, string> check)
    {
        Model(check);
        Gestures(check);
        Rectangle(check);
        Layout(check);
        var root = Path.Combine(Path.GetTempPath(), "theend-selection-" + Guid.NewGuid().ToString("N"));
        try { Fifty(root, check); }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    static void Model(Action<bool, string> check)
    {
        var selection = new SelectionModel(); var changes = 0; selection.Changed += () => changes++;
        selection.Replace(["a", "b", "c"]);
        check(selection.Count == 3 && selection.Primary == "c" && selection.Anchor == "c" && changes == 1, "selection: the last chosen is primary");
        selection.Replace(["a", "b", "c"]);
        check(changes == 1, "selection: the same set raises no change, so panels do not rebuild for nothing");
        selection.Toggle("b");
        check(!selection.Contains("b") && selection.Count == 2 && selection.Primary == "c", "selection: Ctrl+click takes an object out, the primary stays");
        selection.Toggle("c");
        check(selection.Ids.SequenceEqual(["a"]) && selection.Primary == "a", "selection: taking out the primary moves it to what is left");
        selection.Toggle("d");
        check(selection.Primary == "d" && selection.Ids.SequenceEqual(["a", "d"]), "selection: an added object becomes primary");
        selection.Replace(["a", "a", "", "d"], "a");
        check(selection.Ids.SequenceEqual(["a", "d"]) && selection.Primary == "a", "selection: duplicates and empty IDs do not enter");
        selection.Retain(["d", "x"]);
        check(selection.Ids.SequenceEqual(["d"]) && selection.Primary == "d", "selection: a deleted object leaves the selection, the primary moves");
        selection.Retain([]);
        check(selection.Count == 0 && selection.Primary is null, "selection: another project empties it");
    }

    static WorldPlacement Placed(string id, double x, double z, bool locked = false) =>
        new() { Id = id, AssetId = "a", SpaceId = "world-main", X = x, Z = z, Width = 15.53026196928636, Height = 2, Rotation = 0, Kind = "object", Locked = locked };

    static void Gestures(Action<bool, string> check)
    {
        var p = Placed("p", 10, 20);
        var moved = GroupEdits.Apply(p, new("move", Dx: 3, Dz: -1));
        check(moved.X == 13 && moved.Z == 19 && moved.Width == p.Width && moved.Height == p.Height && moved.Rotation == 0, "group: moving changes nothing but the position, a size keeps every bit");
        var scaled = GroupEdits.Apply(p, new("scale", Factor: 2, PivotX: 0, PivotZ: 0));
        check(scaled.X == 20 && scaled.Z == 40 && scaled.Width == p.Width * 2 && scaled.Height == 4, "group: scale moves away from the pivot and resizes");
        var turned = GroupEdits.Apply(p, new("rotate", Degrees: 90, PivotX: 10, PivotZ: 10));
        check(Math.Abs(turned.X) < 1e-9 && Math.Abs(turned.Z - 10) < 1e-9 && turned.Rotation == 90, "group: rotate turns around the pivot and turns the object itself");
        var pivot = GroupEdits.Apply(p, new("rotate", Degrees: 33, PivotX: 10, PivotZ: 20));
        check(pivot.X == 10 && pivot.Z == 20, "group: the primary object stays exactly on its place while the set turns around it");
        check(GroupEdits.NormalizeDegrees(190) == -170 && GroupEdits.NormalizeDegrees(-190) == 170 && GroupEdits.NormalizeDegrees(360) == 0, "group: angles stay in the allowed range");
        check(GroupEdits.ClampMove([(5, 5), (95, 50)], 100, 100, 20, 0) == (5, 0), "group: the set stops at the edge as a whole");
        check(GroupEdits.ClampMove([(5, 5), (95, 50)], 100, 100, -20, -20) == (-5, -5), "group: the same at the other edge");
        check(GroupEdits.ClampMove([(120, 5)], 100, 100, 5, 0) == (0, 0) && GroupEdits.ClampMove([(120, 5)], 100, 100, -5, 0) == (-5, 0), "group: an object already outside may only come closer");
        var next = 0;
        var copies = GroupEdits.Duplicates([Placed("a", 1, 1), Placed("b", 2, 2, locked: true), Placed("c", 3, 3) with { Kind = "spawn" }], 1, .5, () => "new" + next++);
        check(copies.Count == 1 && copies[0].Id == "new0" && copies[0].X == 2 && copies[0].Z == 1.5, "group: copies skip the locked object and the hero's starting point");
    }

    static void Layout(Action<bool, string> check)
    {
        var world = new ProjectDocument { SchemaVersion = 1, Id = "project-clip", Name = "Буфер", Revision = 1, Spaces = [new() { Id = "world-main", Width = 100, Depth = 100, ChunkSize = 64, ReferenceAssetId = null }],
            Chunks = [], Assets = [new() { Id = "a", MediaType = "image/png", Uri = "a.png", Sha256 = new string('0', 64) }], Prefabs = [] };
        var set = new[] { Placed("p1", 10, 10), Placed("p2", 13.25, 17.5), Placed("locked", 40, 40, locked: true), Placed("spawn", 20, 20) with { Kind = "spawn" } };
        var clip = GroupEdits.Copy(set);
        var next = 0; string Id() => "new" + next++;
        var (placed, skipped) = GroupEdits.Paste(clip, world, (50, 60), Id);
        check(placed.Count == 2 && skipped == 0 && placed[0].Id == "new0" && placed[1].Id == "new1", "clipboard: new IDs; a locked object and the hero's starting point are not copied");
        check(placed[1].X - placed[0].X == 3.25 && placed[1].Z - placed[0].Z == 7.5 && placed[0].Width == set[0].Width && placed[1].Height == set[1].Height, "clipboard: the geometry inside the set stays exact");
        check((placed[0].X + placed[1].X) / 2 == 50 && (placed[0].Z + placed[1].Z) / 2 == 60, "clipboard: the middle of the set lands on the target");
        var (aside, _) = GroupEdits.Paste(clip, world, null, Id);
        check(aside[0].X == 11 && aside[0].Z == 11, "clipboard: without a target the set appears a step aside");
        var (edge, _) = GroupEdits.Paste(clip, world, (99.5, 99.5), Id);
        check(edge.All(p => p.X <= 100 && p.Z <= 100) && edge[1].X - edge[0].X == 3.25, "clipboard: at the edge of the world the set stops whole");
        var (foreign, lost) = GroupEdits.Paste(GroupEdits.Copy([Placed("x", 1, 1) with { AssetId = "other" }]), world, null, Id);
        check(foreign.Count == 0 && lost == 1, "clipboard: what this project has no art for is counted, not forced in");
        var pasted = ContractJson.Read<List<WorldPlacement>>(clip);
        check(pasted.Count == 2 && pasted[0].Id == "p1", "clipboard: its text is ordinary project data");

        WorldPlacement A(string id, double x, double z) => Placed(id, x, z) with { Width = 2, Height = 4 };
        var row = new[] { A("a", 10, 10), A("b", 20, 30), A("c", 50, 20) };
        check(GroupEdits.Align(row, "left").All(p => p.X == 10), "align: left edges in one line");
        check(GroupEdits.Align(row, "right").All(p => p.X == 50), "align: right edges in one line");
        check(GroupEdits.Align(row, "centerX").All(p => p.X == 30), "align: middle of the set");
        check(GroupEdits.Align(row, "top").All(p => p.Z == 10) && GroupEdits.Align(row, "bottom").All(p => p.Z == 30), "align: top and bottom");
        check(GroupEdits.Align(row, "left").Zip(row).All(pair => pair.First.Z == pair.Second.Z && pair.First.Width == 2), "align: the other axis and the size are not touched");
        var mixed = GroupEdits.Align([A("a", 10, 10), Placed("npc", 20, 30) with { Kind = "npc", Width = 2, Height = 4 }], "bottom");
        check(mixed[0].Z == 28 && mixed[1].Z == 30, "align: a character stands on its feet, an object is anchored in the middle");
        check(GroupEdits.Align([.. row, Placed("l", 99, 99, locked: true)], "right").All(p => p.Id != "l" && p.X == 50), "align: a locked object neither moves nor counts");
        var spread = GroupEdits.Distribute([A("a", 0, 5), A("b", 2, 5), A("c", 3, 5), A("d", 30, 5)], "x");
        check(spread.Select(p => p.X).SequenceEqual([0.0, 10.0, 20.0, 30.0]), "distribute: equal steps, outer objects stay");
        check(GroupEdits.Distribute([A("a", 5, 0), A("b", 5, 1), A("c", 5, 9)], "z").Select(p => p.Z).SequenceEqual([0.0, 4.5, 9.0]), "distribute: along the other axis");
        check(GroupEdits.Distribute([A("x", 5, 5), A("y", 5, 5), A("z", 9, 5)], "x").Select(p => p.Id).SequenceEqual(["x", "y", "z"]), "distribute: objects on one spot keep a fixed order");
    }

    static DrawSprite Sprite(string id, double x, double z, long layer = 0, bool locked = false, string kind = "object", double rotation = 0) =>
        new() { Id = id, TextureId = "t", X = x, Z = z, Width = 2, Height = 2, PivotX = .5, PivotY = 1, Frame = 0, Layer = layer, Rotation = rotation, Fit = "stretch", Kind = kind, Locked = locked };

    static void Rectangle(Action<bool, string> check)
    {
        var sprites = new[] { Sprite("near", 10, 10), Sprite("far", 50, 50), Sprite("locked", 12, 10, locked: true), Sprite("tile", 11, 11, WorldLaw.GroundLayer), Sprite("reference", 10, 10, WorldLaw.ReferenceLayer) };
        check(GroupEdits.InRectangle(sprites, 0, 0, 20, 20).SequenceEqual(["near"]), "rectangle: takes what stands inside, skips the locked object, the tile under it and the reference image");
        check(GroupEdits.InRectangle(sprites, 20, 20, 0, 0).SequenceEqual(["near"]), "rectangle: the direction of the drag does not matter");
        check(GroupEdits.InRectangle([sprites[3]], 0, 0, 20, 20).SequenceEqual(["tile"]), "rectangle: only ground inside means the ground is what the author wants");
        check(GroupEdits.InRectangle(sprites, 9, 9, 9.5, 9.5).SequenceEqual(["near"]), "rectangle: touching an object is enough");
        check(GroupEdits.InRectangle(sprites, 30, 30, 40, 40).Count == 0, "rectangle: an empty place takes nothing");
        check(GroupEdits.InRectangle([Sprite("npc", 10, 10, kind: "npc")], 9, 8.5, 11, 9.5).SequenceEqual(["npc"]) && GroupEdits.InRectangle([Sprite("npc", 10, 10, kind: "npc")], 9, 10.5, 11, 12).Count == 0, "rectangle: a character is anchored at the feet, as on the map");
        check(GroupEdits.InRectangle([Sprite("tall", 10, 10, rotation: 45) with { Width = 10, Height = .1 }], 13, 13, 13.2, 13.2).SequenceEqual(["tall"]), "rectangle: a turned object is measured turned");
    }

    /// <summary>P1-007: a damaged file costs that project, not the others; a copy is offered, never put in place on its own.</summary>
    static void Recovery(string root, ProjectRepository repository, string id, Action<bool, string> check)
    {
        EditResponse Touch(string target, double x) { var doc = repository.Open(target).Project; return repository.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = target, ExpectedRevision = doc.Revision, Type = "editor.batch", Operations = [Op("object.transform") with { Placement = doc.Placements[0] with { X = x } }] }); }
        for (var i = 0; i < 12; i++) Touch(id, 10 + i);
        var points = repository.Recoveries(id);
        check(points.Count >= 2 && points.All(p => p.Revision % ProjectRepository.RecoveryEveryRevisions == 0) && points[0].Revision > points[1].Revision, $"recovery: copies are made every few steps, newest first: {points.Count}");
        var byHand = repository.Save(id, repository.Open(id).Project.Revision);
        check(repository.Recoveries(id)[0].Revision == byHand.Project.Revision, "recovery: a Save leaves a copy too");
        for (var i = 0; i < 80; i++) Touch(id, 30 + i);
        check(repository.Recoveries(id).Count == ProjectRepository.RecoveryKept, "recovery: only the last copies are kept");
        var other = repository.Create(new() { Name = "Соседний", Width = 10, Depth = 10 }).Project.Id;
        var lastGood = repository.Open(id).Project; var lastCopy = repository.Recoveries(id)[0];
        var file = Path.Combine(repository.DirectoryFor(id), "project.json");
        var damage = System.Text.Encoding.UTF8.GetBytes("{ это не проект");
        File.WriteAllBytes(file, damage);
        var fresh = new ProjectRepository(root);
        check(fresh.List().Any(p => p.Id == other) && fresh.List().All(p => p.Id != id), "recovery: a damaged project does not break the list; the others open");
        check(fresh.Damaged().SequenceEqual([id]), "recovery: it is named as damaged");
        check(File.ReadAllBytes(file).SequenceEqual(damage), "recovery: nothing is put in its place on its own");
        var point = fresh.Recoveries(id)[0];
        check(point.Objects == lastCopy.Objects && point.Revision == lastCopy.Revision, "recovery: copies can be read while the project cannot");
        var restored = fresh.RestoreRecovery(id, point.File);
        check(restored.Project.Id != id && restored.Project.Name.Contains("восстановлено") && restored.Project.Placements.Count == lastGood.Placements.Count, "recovery: a new project from the copy");
        check(File.ReadAllBytes(file).SequenceEqual(damage), "recovery: the original stays as it was");
        check(File.Exists(Path.Combine(fresh.DirectoryFor(restored.Project.Id), restored.Project.Assets[0].Uri)), "recovery: its pictures came along");
        check(fresh.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = restored.Project.Id, ExpectedRevision = restored.Project.Revision, Type = "editor.batch", Operations = [Op("object.transform") with { Placement = restored.Project.Placements[0] with { X = 1 } }] }).Result.Accepted
              && fresh.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = restored.Project.Id, ExpectedRevision = fresh.Open(restored.Project.Id).Project.Revision, Type = "editor.undo", Operations = [] }).Result.Accepted, "recovery: commands and Undo work in the new project");
        var outside = Path.Combine(root, "outside.json"); File.WriteAllText(outside, "{}");
        var refused = false;
        try { fresh.RestoreRecovery(id, outside); } catch (InvalidDataException) { refused = true; }
        check(refused, "recovery: only copies from the project's own folder");
        File.WriteAllText(file, ContractJson.Write(new ProjectStoreFile(2, lastGood, [], [], [])));
    }

    /// <summary>The acceptance of the specification, on the data path: 50 objects, 20 chosen, moved, undone, redone.</summary>
    static void Fifty(string root, Action<bool, string> check)
    {
        var repository = new ProjectRepository(root);
        var id = repository.Create(new() { Name = "Выделение", Width = 200, Depth = 200 }).Project.Id;
        var art = repository.ImportMarker(id, "npc");
        ProjectDocument Now() => repository.Open(id).Project;
        EditResponse Command(string type, IEnumerable<EditOperation> operations) => repository.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = id,
            ExpectedRevision = Now().Revision, Type = type, Operations = [.. operations] });
        var space = Now().Spaces[0].Id;
        Command("editor.batch", Enumerable.Range(0, 50).Select(i => Op("object.place") with { Placement = new WorldPlacement { Id = $"object-{i:00}", AssetId = art.Id, SpaceId = space,
            X = 10 + i * 3, Z = 10 + i % 5, Width = 1.1, Height = 1.3, Rotation = 0, Kind = "object", Locked = i is 3 or 7 } }));
        var before = Now();
        var chosen = before.Placements.Take(22).ToList();
        var editable = GroupEdits.Editable(chosen);
        check(editable.Count == 20, "fifty: two locked objects leave the set of 22");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var moved = Command("editor.batch", editable.Select(p => Op("object.transform") with { Placement = GroupEdits.Apply(p, new("move", Dx: 5.25, Dz: -2.5)) }));
        check(moved.Result.Accepted && moved.Snapshot.Project.Revision == before.Revision + 1, $"fifty: 20 objects moved by one command, one revision, {clock.ElapsedMilliseconds} ms");
        var after = Now();
        check(after.Placements.Select(p => p.Id).SequenceEqual(before.Placements.Select(p => p.Id)), "fifty: no ID lost or changed");
        var inSet = editable.Select(p => p.Id).ToHashSet();
        check(after.Placements.Where(p => inSet.Contains(p.Id)).All(p => before.Placements.First(o => o.Id == p.Id) is var o && p.X == o.X + 5.25 && p.Z == o.Z - 2.5 && p.Width == o.Width && p.Height == o.Height), "fifty: all 20 moved by the same distance, sizes intact");
        check(after.Placements.Where(p => !inSet.Contains(p.Id)).All(p => before.Placements.First(o => o.Id == p.Id) == p), "fifty: locked and unselected objects are not touched");
        Command("editor.undo", []);
        check(Now().Placements.SequenceEqual(before.Placements), "fifty: one Undo restores all 20");
        Command("editor.redo", []);
        check(Now().Placements.SequenceEqual(after.Placements), "fifty: one Redo repeats exactly");

        var copies = GroupEdits.Duplicates(chosen, 1, 1, () => "object-" + Guid.NewGuid().ToString("N"));
        var withCopies = Command("editor.batch", copies.Select(p => Op("object.place") with { Placement = p }));
        var ids = Now().Placements.Select(p => p.Id).ToList();
        check(withCopies.Result.Accepted && ids.Count == 70 && ids.Distinct().Count() == 70, "fifty: copying the set is one command with new IDs");
        Command("editor.undo", []);
        check(Now().Placements.Count == 50, "fifty: one Undo removes all copies");
        Command("editor.batch", editable.Select(p => Op("object.remove") with { PlacementId = p.Id }));
        check(Now().Placements.Count == 30 && Now().Placements.Any(p => p.Id == "object-03"), "fifty: deleting the set leaves locked objects");
        Command("editor.undo", []);
        check(Now().Placements.Count == 50, "fifty: one Undo brings all back");
        // P1-013: while the editor runs a game, the project takes nothing from anywhere.
        repository.LockForPlay(id);
        var locked = Now(); var file = File.ReadAllBytes(Path.Combine(repository.DirectoryFor(id), "project.json"));
        var refused = Command("editor.batch", [Op("object.remove") with { PlacementId = editable[0].Id }]);
        check(!refused.Result.Accepted && refused.Result.Diagnostics.Single().Code == "play.active", "play: a command during the game is refused");
        check(!Command("editor.undo", []).Result.Accepted, "play: Undo during the game is refused");
        check(File.ReadAllBytes(Path.Combine(repository.DirectoryFor(id), "project.json")).SequenceEqual(file) && Now().Revision == locked.Revision, "play: the refused command leaves no trace in the file");
        repository.LockForPlay(null);
        check(Command("editor.batch", [Op("object.transform") with { Placement = Now().Placements[0] with { X = 11 } }]).Result.Accepted, "play: after the game the project takes commands again");
        Command("editor.undo", []);

        Recovery(root, repository, id, check);
        var cheap = TheEnd.Runtime.EditorBenchmark.Run([30], quick: true);
        check(cheap.Measures.Count >= 8 && cheap.Measures.All(m => m.P50Ms >= 0), "benchmark: the editor's data path can be measured");
        var selection = new SelectionModel(); selection.Replace(editable.Select(p => p.Id));
        Command("editor.batch", [Op("object.remove") with { PlacementId = editable[0].Id }]);
        selection.Retain(Now().Placements.Select(p => p.Id).ToHashSet());
        check(selection.Count == 19 && !selection.Contains(editable[0].Id), "fifty: an object deleted by anyone leaves the selection");
    }
}
