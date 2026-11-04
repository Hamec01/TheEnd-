using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;

/// <summary>P1-011 acceptance of the specification: a forge of 7 objects, 20 instances, one door changed by hand, a new roof in the source.</summary>
static class CompositeChecks
{
    static EditOperation Op(string type) => new() { Type = type, Name = null, Width = null, Depth = null, AssetId = null };

    public static void Run(Action<bool, string> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "theend-composite-" + Guid.NewGuid().ToString("N"));
        try { Forge(root, check); }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    static void Forge(string root, Action<bool, string> check)
    {
        var repository = new ProjectRepository(root);
        var id = repository.Create(new() { Name = "Кузница", Width = 500, Depth = 500 }).Project.Id;
        var art = repository.ImportMarker(id, "npc"); var other = repository.ImportMarker(id, "enemy");
        ProjectDocument Now() => repository.Open(id).Project;
        EditResponse Command(string type, params EditOperation[] operations) => repository.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = id,
            ExpectedRevision = Now().Revision, Type = type, Operations = [.. operations] });
        var names = new[] { "Стены", "Крыша", "Дверь", "Труба", "Наковальня", "Бочка", "Вывеска" };
        var parts = names.Select((name, i) => new WorldPlacement { Id = "part-" + i, AssetId = art.Id, SpaceId = "world-main", X = 100 + i * 2.5, Z = 100 + i, Width = 1 + i * .1, Height = 2, Rotation = 0, Kind = "object", Name = name }).ToList();
        Command("editor.batch", parts.Select(p => Op("object.place") with { Placement = p }).ToArray());

        var source = CompositePrefabs.FromSelection(parts, "composite-forge", "Кузница");
        check(source.Nodes.Count == 7 && source.Nodes.Select(n => n.NodeId).Distinct().Count() == 7 && source.Nodes[0].Width == parts[0].Width, "composite: a source from 7 objects with stable node IDs");
        check(Math.Abs(source.Nodes.Min(n => n.X) + source.Nodes.Max(n => n.X)) < 1e-9, "composite: nodes are stored around the middle");
        check(Command("editor.batch", Op("composite.upsert") with { Composite = source }).Result.Accepted && Now().Placements.Count == 7, "composite: saving the source changes nothing on the map");

        var placed = new List<CompositeInstance>();
        for (var i = 0; i < 20; i++) placed.Add(new CompositeInstance { Id = $"inst-{i:00}", CompositeId = source.Id, X = 20 + i * 20, Z = 200, Rotation = 0, Scale = 1 });
        var revision = Now().Revision;
        var response = Command("editor.batch", placed.Select(i => Op("composite.place") with { CompositeInstance = i }).ToArray());
        var ids = Now().Placements.Select(p => p.Id).ToList();
        check(response.Result.Accepted && ids.Count == 7 + 140 && ids.Distinct().Count() == ids.Count && Now().Revision == revision + 1, "composite: 20 instances are 140 ordinary objects, unique IDs, one Undo");
        check(Now().Placements.Where(p => p.CompositeInstanceId == "inst-03").All(p => p.GroupId == "inst-03") && SceneStructure.Members(Now(), "inst-03-node-1").Count == 7, "composite: an instance is selected together");
        var first = Now().Placements.Single(p => p.Id == "inst-00-node-3");
        check(Math.Abs(first.X - (20 + source.Nodes[2].X)) < 1e-9 && first.Width == source.Nodes[2].Width && first.Name == "Дверь", "composite: an object stands where the template says");

        // By hand: the door of one instance moves and gets another picture.
        Command("editor.batch", Op("object.place") with { Placement = parts[0] with { Id = "helper", AssetId = other.Id } });
        Command("editor.batch", Op("object.remove") with { PlacementId = "helper" }); // A picture joins the project when first placed.
        var door = Now().Placements.Single(p => p.Id == "inst-07-node-3");
        var edited = Command("editor.batch", Op("object.transform") with { Placement = door with { X = door.X + 3, AssetId = other.Id } });
        check(edited.Result.Accepted, "composite: the door can be changed by hand: " + string.Join("; ", edited.Result.Diagnostics.Select(d => d.Message)));
        var instance7 = Now().CompositeInstances.Single(i => i.Id == "inst-07");
        var overrides = CompositePrefabs.OverridesOf(Now().Placements.Single(p => p.Id == door.Id), CompositePrefabs.Expected(Now(), instance7, source.Nodes[2], door.Id));
        check(overrides.SequenceEqual(["положение", "картинка"]), "composite: the local change is visible as such: " + string.Join(", ", overrides));

        // In the source: a new roof, and the door moves too.
        var newSource = source with { Nodes = [.. source.Nodes.Select(n => n.Name == "Крыша" ? n with { Width = 9, Height = 3, Rotation = 10 } : n.Name == "Дверь" ? n with { Z = n.Z + 1 } : n)] };
        var (_, preview) = CompositePrefabs.Upsert(Now(), newSource);
        check(preview.Instances == 20 && preview.FieldsKept == 2 && preview.ObjectsOrphaned == 0, $"composite: the update reports what it kept: {preview.FieldsKept} local values in {preview.Instances} instances");
        var beforeUpdate = Now();
        check(Command("editor.batch", Op("composite.upsert") with { Composite = newSource }).Result.Accepted, "composite: the update is one command");
        var roofs = Now().Placements.Where(p => p.Name == "Крыша" && p.CompositeInstanceId is not null).ToList();
        check(roofs.Count == 20 && roofs.All(r => r.Width == 9 && r.Height == 3 && r.Rotation == 10), "composite: all 20 got the new roof");
        var changed = Now().Placements.Single(p => p.Id == door.Id);
        check(changed.X == door.X + 3 && changed.AssetId == other.Id && Math.Abs(changed.Z - (door.Z + 1)) < 1e-9, "composite: the door changed by hand keeps its position across and its picture; the value left alone follows");
        check(Now().Placements.Where(p => p.Name == "Дверь" && p.CompositeInstanceId is not null && p.Id != door.Id).All(p => p.AssetId == art.Id), "composite: other doors are untouched by that one's change");
        check(Now().CompositePrefabs.Single().Revision == 2, "composite: the source counts its revisions");
        check(Now().Placements.Where(p => p.CompositeInstanceId is null).SequenceEqual(parts), "composite: the objects it was made from are not linked and stay as they were");

        Command("editor.undo");
        check(Now().Placements.SequenceEqual(beforeUpdate.Placements) && Now().CompositePrefabs.Single().Revision == 1, "composite: one Undo returns source and all instances");
        Command("editor.redo");
        var updated = Now();
        check(updated.Placements.Single(p => p.Id == door.Id).X == door.X + 3 && updated.Placements.Single(p => p.Id == "inst-00-node-2").Width == 9, "composite: Redo repeats it");
        var reopened = new ProjectRepository(root).Open(id).Project;
        check(ContractJson.Write(reopened) == ContractJson.Write(updated), "composite: Save and Reopen keep everything");

        // A gesture on the whole instance is not a local change.
        var whole = updated.Placements.Where(p => p.CompositeInstanceId == "inst-05").ToList();
        foreach (var change in new GroupChange[] { new("move", Dx: 3.5, Dz: -2), new("rotate", Degrees: 30, PivotX: whole[0].X, PivotZ: whole[0].Z), new("scale", Factor: 1.5, PivotX: whole[0].X, PivotZ: whole[0].Z) })
        {
            var moved = CompositePrefabs.Apply(updated.CompositeInstances.Single(i => i.Id == "inst-05"), change);
            var stillClean = whole.All(p => CompositePrefabs.OverridesOf(GroupEdits.Apply(p, change), CompositePrefabs.Expected(updated, moved, newSource.Nodes.First(n => n.NodeId == p.CompositeNodeId), p.Id)).Count == 0);
            check(stillClean, $"composite: {change.Mode} of the whole instance leaves nothing looking changed");
        }

        // Rotated and scaled: override to source and back.
        var turned = placed[9] with { Rotation = 90, Scale = 2 };
        var movedDoor = CompositePrefabs.Expected(updated, turned, newSource.Nodes[2], "x") with { X = 5, Z = 7, Width = 4, CompositeInstanceId = turned.Id, CompositeNodeId = "node-3" };
        var fromInstance = CompositePrefabs.WithNodeFrom(newSource, turned, movedDoor);
        var roundTrip = CompositePrefabs.Expected(updated, turned, fromInstance.Nodes[2], "x");
        check(Math.Abs(roundTrip.X - 5) < 1e-9 && Math.Abs(roundTrip.Z - 7) < 1e-9 && Math.Abs(roundTrip.Width - 4) < 1e-9, "composite: applying an override to the source works from a turned and scaled instance");

        // A node leaves the template.
        var noBarrel = newSource with { Nodes = [.. newSource.Nodes.Where(n => n.Name != "Бочка")] };
        var barrel = Now().Placements.Single(p => p.Id == "inst-02-node-6");
        Command("editor.batch", Op("object.transform") with { Placement = barrel with { Width = 8 } });
        var (_, removal) = CompositePrefabs.Upsert(Now(), noBarrel);
        check(removal.ObjectsRemoved == 19 && removal.ObjectsOrphaned == 1, "composite: a removed node goes where unchanged and stays free where changed by hand");
        Command("editor.batch", Op("composite.upsert") with { Composite = noBarrel });
        var free = Now().Placements.Single(p => p.Id == barrel.Id);
        check(free.Width == 8 && free.CompositeInstanceId is null && free.GroupId is null, "composite: the barrel changed by hand survives as a free object");
        var withChain = noBarrel with { Nodes = [.. noBarrel.Nodes, noBarrel.Nodes[0] with { NodeId = "node-new", Name = "Цепь" }] };
        Command("editor.batch", Op("composite.upsert") with { Composite = withChain });
        check(Now().Placements.Count(p => p.Name == "Цепь") == 20, "composite: a new node appears in every instance");
        Command("editor.batch", Op("object.remove") with { PlacementId = "inst-11-node-1" });
        Command("editor.batch", Op("composite.upsert") with { Composite = withChain with { Name = "Кузница 2" } });
        check(Now().Placements.All(p => p.Id != "inst-11-node-1"), "composite: an object removed from one instance stays removed after an update");

        // Removing the source.
        check(!Command("editor.batch", Op("composite.remove") with { DefinitionId = source.Id }).Result.Accepted, "composite: a source with instances cannot be removed");
        var geometry = Now().Placements.Where(p => p.CompositeInstanceId == "inst-04").Select(p => (p.Id, p.X, p.Z, p.Width)).ToList();
        Command("editor.batch", Op("composite.detach") with { DefinitionId = "inst-04" });
        check(Now().CompositeInstances.All(i => i.Id != "inst-04") && geometry.All(g => Now().Placements.Single(p => p.Id == g.Id) is var p && (p.Id, p.X, p.Z, p.Width) == g && p.CompositeInstanceId is null && p.GroupId is null), "composite: Detach keeps the world geometry and frees the objects");
        var (_, afterDetach) = CompositePrefabs.Upsert(Now(), withChain with { Nodes = [.. withChain.Nodes.Select(n => n with { Width = 77 })] });
        check(afterDetach.Instances == 19, "composite: a detached instance no longer follows the source");
        var allDetach = Now().CompositeInstances.Select(i => Op("composite.detach") with { DefinitionId = i.Id }).Append(Op("composite.remove") with { DefinitionId = source.Id }).ToArray();
        var count = Now().Placements.Count;
        check(Command("editor.batch", allDetach).Result.Accepted && Now().CompositePrefabs.Count == 0 && Now().Placements.Count == count, "composite: Detach all and remove is one command and loses no object");
        Command("editor.undo");
        check(Now().CompositePrefabs.Count == 1 && Now().CompositeInstances.Count > 0, "composite: one Undo returns it");

        // The rest of the rules.
        check(!Command("editor.batch", Op("composite.place") with { CompositeInstance = new CompositeInstance { Id = "inst-x", CompositeId = "composite-none", X = 0, Z = 0, Rotation = 0, Scale = 1 } }).Result.Accepted, "composite: an instance of a missing source is rejected");
        check(!Command("editor.batch", Op("composite.upsert") with { Composite = withChain with { Nodes = [] } }).Result.Accepted, "composite: an empty source is rejected");
        check(!Command("editor.batch", Op("composite.upsert") with { Composite = withChain with { Id = "composite-bad", Nodes = [withChain.Nodes[0] with { AssetId = "missing" }] } }).Result.Accepted, "composite: a node with a missing picture is rejected");
        check(!Command("editor.batch", Op("composite.instance.set") with { CompositeInstance = Now().CompositeInstances[0] with { Scale = 0 } }).Result.Accepted, "composite: a zero scale is rejected");
        Command("editor.batch", Now().Placements.Where(p => p.CompositeInstanceId == "inst-06").Select(p => Op("object.remove") with { PlacementId = p.Id }).ToArray());
        check(Now().CompositeInstances.All(i => i.Id != "inst-06"), "composite: an instance goes away with its last object");
        check(PackageSessions.PackageHash(new ProjectDocument { SchemaVersion = 1, Id = "project-x", Name = "x", Revision = 1, Spaces = [new() { Id = "world-main", Width = 1, Depth = 1, ChunkSize = 64, ReferenceAssetId = null }], Chunks = [], Assets = [] }) ==
              PackageSessions.PackageHash(new ProjectDocument { SchemaVersion = 1, Id = "project-x", Name = "x", Revision = 1, Spaces = [new() { Id = "world-main", Width = 1, Depth = 1, ChunkSize = 64, ReferenceAssetId = null }], Chunks = [], Assets = [], CompositePrefabs = [], CompositeInstances = [] }), "composite: empty lists change no package made before them");
    }
}
