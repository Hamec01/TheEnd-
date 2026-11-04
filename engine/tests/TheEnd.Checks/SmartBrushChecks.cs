using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;

/// <summary>P1-012 acceptance of the specification: 10 trees, 5 bushes, 3 rocks; the same seed gives the same forest; a stroke is one Undo; each object stays ordinary.</summary>
static class SmartBrushChecks
{
    static EditOperation Op(string type) => new() { Type = type, Name = null, Width = null, Depth = null, AssetId = null };
    static readonly (double, double)[] Path = [(10, 10), (60, 10), (60, 40), (20, 40)];

    public static void Run(Action<bool, string> check)
    {
        var forest = Enumerable.Range(0, 10).Select(_ => new SmartBrushEntry(3, 3, .8, 1.2)).Concat(Enumerable.Range(0, 5).Select(_ => new SmartBrushEntry(2, 1.5))).Concat(Enumerable.Range(0, 3).Select(_ => new SmartBrushEntry(1, 1))).ToList();
        var rules = new SmartBrushRules(Spacing: 1, Scatter: 4, Density: 1, MinDistance: 0, PreventOverlap: false, RotationJitter: 10, ScaleJitter: .1, RandomMirror: true, Seed: 42);
        var one = SmartBrush.Generate(Path, forest, rules, 100, 100);
        var two = SmartBrush.Generate(Path, forest, rules, 100, 100);
        check(one.Stamps.Count > 50 && one.Stamps.SequenceEqual(two.Stamps), $"brush: the same seed gives the same {one.Stamps.Count} stamps, in the same order");
        check(!one.Stamps.SequenceEqual(SmartBrush.Generate(Path, forest, rules with { Seed = 43 }, 100, 100).Stamps), "brush: another seed gives another forest");
        // Known result of this generator version: any change of the numbers must raise GeneratorVersion.
        var known = SmartBrush.Generate([(0, 0), (10, 0)], [new(1, 1), new(1, 1)], new(2, 0, 1, 0, false, 0, 0, false, 7), 100, 100);
        check(SmartBrush.GeneratorVersion == 1 && string.Join(",", known.Stamps.Select(s => s.Entry)) == KnownSequence, "brush: generator version 1 gives its known sequence: " + string.Join(",", known.Stamps.Select(s => s.Entry)));
        check(known.Stamps.Select(s => s.X).SequenceEqual([0.0, 2.0, 4.0, 6.0, 8.0, 10.0]), "brush: stops along the path by the step");

        var longer = SmartBrush.Generate([.. Path, (20, 90)], forest, rules, 100, 100);
        check(longer.Stamps.Take(one.Stamps.Count - 1).SequenceEqual(one.Stamps.Take(one.Stamps.Count - 1)), "brush: a longer stroke keeps what was shown under the mouse");

        var weighted = SmartBrush.Generate([(0, 50), (2000, 50)], [new(9, 1), new(1, 1), new(0, 1)], new(1, 0, 1, 0, false, 0, 0, false, 5), 3000, 100);
        var first = weighted.Stamps.Count(s => s.Entry == 0); var second = weighted.Stamps.Count(s => s.Entry == 1);
        check(weighted.Stamps.Count == 2000 && first > second * 6 && second > 100, $"brush: weights decide how often: {first} and {second}");
        check(weighted.Stamps.All(s => s.Entry != 2), "brush: an entry with zero weight is never placed");
        check(weighted.Limited, "brush: a huge stroke stops at the limit and says so");
        check(SmartBrush.Generate([(1, 1)], [new(0, 1)], rules, 100, 100).Stamps.Count == 0 && SmartBrush.Generate([], forest, rules, 100, 100).Stamps.Count == 0, "brush: nothing to place or no path gives nothing");
        check(SmartBrush.Generate([(0, 50), (100, 50)], forest, rules with { Density = 0 }, 100, 100).Stamps.Count == 0, "brush: density zero places nothing");
        var half = SmartBrush.Generate([(0, 50), (900, 50)], [new(1, 1)], new(1, 0, .5, 0, false, 0, 0, false, 9), 1000, 100).Stamps.Count;
        check(half is > 380 and < 520, $"brush: density one half places about half: {half} of 901");

        var spaced = SmartBrush.Generate(Path, forest, rules with { MinDistance = 3, Spacing = .5 }, 100, 100);
        var nearest = spaced.Stamps.SelectMany((a, i) => spaced.Stamps.Skip(i + 1).Select(b => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z)))).Min();
        check(nearest >= 3 && spaced.Refused > 0, $"brush: minimum distance holds ({nearest:0.00} m), refused spots are counted ({spaced.Refused})");
        var overlap = SmartBrush.Generate(Path, [new(1, 4)], rules with { PreventOverlap = true, Spacing = .5, ScaleJitter = 0 }, 100, 100);
        check(overlap.Stamps.SelectMany((a, i) => overlap.Stamps.Skip(i + 1).Select(b => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z)))).Min() >= 4, "brush: objects do not overlap where it is asked");
        var beside = SmartBrush.Generate([(10, 10)], [new(1, 2)], new(1, 0, 1, 5, false, 0, 0, false, 1), 100, 100, standing: [(11, 10, 1)]);
        check(beside.Stamps.Count == 0 && beside.Refused == 1, "brush: what already stands counts for the distance");
        check(SmartBrush.Generate([(0, 0), (10, 0)], [new(1, 1)], new(1, 30, 1, 0, false, 0, 0, false, 3), 5, 5).Stamps.All(s => s.X is >= 0 and <= 5 && s.Z is >= 0 and <= 5), "brush: scatter stays inside the world");
        var banned = SmartBrush.Generate([(0, 10), (20, 10)], [new(1, 1)], new(1, 3, 1, 0, false, 0, 0, false, 11), 100, 100, forbidden: (x, _) => x > 10);
        check(banned.Stamps.All(s => s.X <= 10) && banned.Forbidden > 0, "brush: forbidden places stay empty and are counted");
        var tight = SmartBrush.Generate([(0, 0), (500, 0)], [new(1, 100)], new(.1, 0, 1, 1000, false, 0, 0, false, 1), 1000, 1000);
        check(tight.Stamps.Count == 1 && tight.Refused > 0, "brush: impossible rules end, with a count, not an endless loop");

        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "theend-brush-" + Guid.NewGuid().ToString("N"));
        try { Project(root, check, rules); }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
    private const string KnownSequence = "0,1,1,0,0,0";

    static void Project(string root, Action<bool, string> check, SmartBrushRules rules)
    {
        var repository = new ProjectRepository(root);
        var id = repository.Create(new() { Name = "Лес", Width = 100, Depth = 100 }).Project.Id;
        var art = repository.ImportMarker(id, "npc");
        ProjectDocument Now() => repository.Open(id).Project;
        EditResponse Command(string type, params EditOperation[] operations) => repository.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = id,
            ExpectedRevision = Now().Revision, Type = type, Operations = [.. operations] });
        BrushPreset Preset(string name, double weight = 1) => new() { Id = "brush-" + Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(name)), Name = name, GeneratorVersion = SmartBrush.GeneratorVersion, Entries = [new() { LibraryId = "nature_v1_elm", Weight = weight, Enabled = true }], FixedSeed = true, Seed = 42, Spacing = 2, Scatter = 3, Density = 1, MinDistance = 1, PreventOverlap = false, RotationJitter = 5, ScaleJitter = .1, RandomMirror = true };
        check(Command("editor.batch", Op("brush.upsert") with { Brush = Preset("Лес") }, Op("brush.upsert") with { Brush = Preset("Опушка") }, Op("brush.upsert") with { Brush = Preset("Камни") }).Result.Accepted && Now().BrushPresets.Count == 3, "brush: three presets are kept in the project");
        check(!Command("editor.batch", Op("brush.upsert") with { Brush = Preset("Плохой", -1) }).Result.Accepted, "brush: a negative weight is rejected");
        check(!Command("editor.batch", Op("brush.upsert") with { Brush = Preset("Пустой") with { Entries = [] } }).Result.Accepted, "brush: a preset with nothing in it is rejected");
        check(new ProjectRepository(root).Open(id).Project.BrushPresets.Single(p => p.Name == "Опушка").Seed == 42, "brush: a preset survives a reopen");
        Command("editor.batch", Op("brush.remove") with { DefinitionId = Preset("Камни").Id });
        check(Now().BrushPresets.Count == 2, "brush: a preset can be removed");
        Command("editor.undo");

        WorldPlacement Stamp(SmartBrushStamp s, int i) => new() { Id = $"tree-{i}", AssetId = art.Id, SpaceId = "world-main", X = s.X, Z = s.Z, Width = 2 * s.Scale, Height = 3 * s.Scale, Rotation = s.Rotation, Kind = "object", FlipX = s.FlipX ? true : null };
        var stamps = SmartBrush.Generate(Path, [new(1, 2)], rules with { MinDistance = 1 }, 100, 100).Stamps;
        var revision = Now().Revision;
        check(Command("editor.batch", stamps.Select((s, i) => Op("object.place") with { Placement = Stamp(s, i) }).ToArray()).Result.Accepted && Now().Revision == revision + 1, "brush: a stroke is one command");
        var placed = Now().Placements.ToList();
        Command("editor.undo");
        check(Now().Placements.Count == 0, "brush: one Undo removes the whole stroke");
        Command("editor.redo");
        check(Now().Placements.SequenceEqual(placed), "brush: Redo brings the same objects with the same IDs and positions, without a new draw");
        var moved = placed[3] with { X = 1, Width = 9 };
        check(Command("editor.batch", Op("object.transform") with { Placement = moved }).Result.Accepted && new ProjectRepository(root).Open(id).Project.Placements.Single(p => p.Id == moved.Id).Width == 9, "brush: after a reopen each object is edited on its own");
        Command("editor.batch", Op("brush.upsert") with { Brush = Preset("Лес") with { Spacing = 9, Seed = 1 } });
        check(Now().Placements.Single(p => p.Id == placed[0].Id) == placed[0], "brush: changing a preset does not move a forest already planted");

        var zone = new ZoneDefinition { Id = "zone-town", Name = "Город", Type = "location", Shape = "rect", X = 50, Z = 50, Width = 20, Depth = 20, Priority = 0 };
        var withZone = Now() with { Zones = [zone], TerrainStrokes = [new() { Id = "terrain-1", SpaceId = "world-main", Material = "grass", Radius = 5, Points = [new() { X = 10, Z = 10 }, new() { X = 20, Z = 10 }] }, new() { Id = "terrain-2", SpaceId = "world-main", Material = "road", Radius = 2, Points = [new() { X = 15, Z = 10 }] }] };
        var inZone = SmartBrush.Forbidden(withZone, ["zone-town"], null)!;
        check(inZone(50, 50) && !inZone(10, 10), "brush: an excluded zone forbids its area");
        check(SmartBrush.Forbidden(withZone, null, null) is null, "brush: no rules, no check");
        var onGrass = SmartBrush.Forbidden(withZone, null, ["grass"])!;
        check(!onGrass(11, 10) && onGrass(15, 10) && onGrass(90, 90), "brush: allowed ground: grass yes, the road painted over it no, bare ground no");
        check(SmartBrush.SurfaceAt(withZone, 15, 10) == "road" && SmartBrush.SurfaceAt(withZone, 11, 10) == "grass" && SmartBrush.SurfaceAt(withZone, 90, 90) is null, "brush: the last stroke is what lies on top");
    }
}
