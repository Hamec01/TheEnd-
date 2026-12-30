using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>The passage brush: a way through mountains, stony places, forests and cliffs, open inside and closed beside, closed again by what is painted later.</summary>
public static class PassChecks
{
    public static void Run(Action<bool, string> check)
    {
        const double side = 400;
        TerrainStroke Stroke(string id, string material, double radius, MountainBrush? brush, params (double X, double Z)[] points) => TerrainMaterials.Stroke(id, "world-main", material, radius, points.Select(p => new WorldPoint { X = p.X, Z = p.Z }), brush);
        MountainBrush Ridge(string size = "mount") => new() { Size = size, Form = "peaks", Seed = 1 };
        var fists = new AttackProfile { Damage = 3, Range = 1.2, ArcDegrees = 90, WindupMs = 300, ActiveMs = 120, RecoveryMs = 300 };
        CharacterDefinition Person(string id, string role) => new() { Id = id, Name = id, Role = role, MaxHp = 1000, Armor = 0, MoveSpeed = 4, AggroRadius = role == "hostile" ? 60 : 0, RewardGold = 0, RewardXp = 0, Attack = fists };
        ProjectDocument Map(string ground, (double X, double Z) start, TerrainStroke[] strokes, (double X, double Z)? foe = null) => new()
        {
            SchemaVersion = 1, Id = "project-pass", Name = "Pass", Revision = 1, Spaces = [new() { Id = "world-main", Width = side, Depth = side, ChunkSize = 64, ReferenceAssetId = null, Ground = ground }], Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
            Characters = [Person("hero", "player"), Person("foe", "hostile")], Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = [] }, TerrainStrokes = [.. strokes],
            Placements = [new() { Id = "spawn", AssetId = "a", SpaceId = "world-main", X = start.X, Z = start.Z, Width = 2, Height = 2, Rotation = 0, Kind = "spawn" },
                .. foe is { } f ? new[] { new WorldPlacement { Id = "foe-1", AssetId = "a", SpaceId = "world-main", X = f.X, Z = f.Z, Width = 2, Height = 2, Rotation = 0, Kind = "npc", Overrides = new() { Links = new() { DefinitionId = "foe" } } } } : []]
        };
        ActorState Who(GameWorld w, string id) => w.State().Actors.Single(a => a.Id == id);
        // By a click, as the player does.
        bool Walks(ProjectDocument map, (double X, double Z) to)
        {
            var w = new GameWorld(map); w.Input(new() { Type = "moveTo", X = to.X, Z = to.Z }); for (var i = 0; i < 1200 && Who(w, "player").Order != "none"; i++) w.Step(); var at = Who(w, "player");
            return Math.Abs(at.X - to.X) < .5 && Math.Abs(at.Z - to.Z) < .5;
        }
        // Whether the far side can be reached at all, keeping out of the passage itself.
        bool Leaks(ProjectDocument map, Func<double, double, bool> closed)
        {
            var w = new GameWorld(map); var start = Who(w, "player"); var seen = new HashSet<(int, int)>(); var next = new Queue<(int X, int Z)>(); var first = ((int)start.X, (int)start.Z); seen.Add(first); next.Enqueue(first);
            while (next.TryDequeue(out var at))
            {
                if (at.Z < 160) return true;
                foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) { var to = (X: at.X + dx, Z: at.Z + dz); if (to.X is > 150 and < 250 && to.Z is > 140 and < 245 && !closed(to.X, to.Z) && !seen.Contains(to) && w.CanStand(to.X, to.Z)) { seen.Add(to); next.Enqueue(to); } }
            }
            return false;
        }
        (double, double)[] across = [(20, 200), (380, 200)], way = [(200, 250), (200, 150)]; (double, double) from = (200, 245), to = (200, 155);

        foreach (var (name, wall) in new[] { ("crags", Stroke("m", "mount_rock", 2, Ridge("crag"), across)), ("a ridge", Stroke("m", "mount_rock", 2, Ridge(), across)), ("giants", Stroke("m", "mount_rock", 2, Ridge("giant"), across)), ("a field of mountains", Stroke("m", "mount_rock", 45, null, across)) })
        {
            // A giant stands on a wide foot: the way through it is longer than the start and the end of this one allow, so only the middle is asked.
            var cut = Stroke("p", "pass", 2, null, way); var open = new GameWorld(Map("grass", from, [wall, cut])); var shut = 0; for (var z = 155.0; z <= 245; z += .5) foreach (var x in new[] { -1.4, 0, 1.4 }) if (!open.CanStand(200 + x, z)) shut++;
            check(shut == 0, $"passage: every step of the way through {name} is open ({shut} closed)");
            check(Walks(Map("grass", from, [wall, cut]), to), $"passage: a click leads the hero through {name}");
            check(Leaks(Map("grass", from, [wall, cut]), (_, _) => false) && !Leaks(Map("grass", from, [wall, cut]), (x, _) => Math.Abs(x - 200) < 2.6), $"passage: beside the way {name} stays closed");
            check(!Walks(Map("grass", from, [cut, wall]), to), $"passage: {name} painted over the way closes it again");
        }
        var slanted = Stroke("p", "pass", 2, null, (170, 250), (195, 205), (232, 150)); var bent = new GameWorld(Map("grass", (170, 248), [Stroke("m", "mount_rock", 2, Ridge(), across), slanted]));
        var line = new PassLineProbe(slanted); check(line.Points().All(p => bent.CanStand(p.X, p.Z)), "passage: a bent and slanting way is open along its whole length");
        // Along the screen, through a wall that runs away from the viewer.
        var level = Stroke("p", "pass", 2, null, (150, 200), (250, 200)); (double, double)[] away = [(200, 20), (200, 380)];
        check(Walks(Map("grass", (155, 200), [Stroke("m", "mount_rock", 2, Ridge(), away), level]), (245, 200)), "passage: a way that runs across the screen is open too");

        // Stony places and forests.
        foreach (var cover in new[] { "forest_stones", "forest_leaf" })
        {
            var field = new CoverField([Stroke("s", cover, 60, null, (200, 200)), Stroke("p", "pass", 2, null, way)], null, TerrainMaterials.Find("redstone"), null, [], side, side); var things = field.Items(120, 120, 280, 280);
            check(things.Count > 40 && !things.Any(i => i.Footprint is { } f && i.Z is > 150 and < 250 && Math.Abs(i.X - 200) < 2 + f.Radius), $"passage: nothing that stops a walker stands in the way through {cover} ({things.Count} things around)");
            check(Walks(Map("redstone", from, [Stroke("s", cover, 60, null, (200, 200)), Stroke("p", "pass", 2, null, way)]), to), $"passage: the hero walks through {cover}");
        }

        // Cliffs: closed beside, a gentle slope inside, closed again by a later one.
        foreach (var (kind, height) in new[] { ("height_cliff", 2.5), ("height_cliff_high", 5.0) })
        {
            TerrainStroke cliff = Stroke("c", kind, 40, null, (20, 160), (380, 160)), cut = Stroke("p", "pass", 2, null, (200, 215), (200, 170)); var land = new Relief(null, [cliff, cut], side, side);
            double steepest = 0, bare = 0; for (var z = 170.0; z < 215; z += .25) { steepest = Math.Max(steepest, Math.Abs(land.At(200, z) - land.At(200, z + .25)) / .25); bare = Math.Max(bare, Math.Abs(land.At(230, z) - land.At(230, z + .25)) / .25); }
            check(land.At(200, 172) == height && land.At(200, 214) == 0 && steepest < 1.05 && bare > 2, $"passage: a cliff of {height} m is a slope inside it ({steepest:0.00} against {bare:0.0})");
            check(Walks(Map("grass", (200, 213), [cliff, cut]), (200, 165)) && !Walks(Map("grass", (200, 213), [cliff]), (200, 165)), $"passage: the hero climbs a cliff of {height} m in it, and not without it");
            check(!Walks(Map("grass", (200, 213), [cut, cliff]), (200, 165)), $"passage: a cliff of {height} m painted later closes it");
            check(new Relief(null, [cliff, cut], side, side).At(230, 199.5) == new Relief(null, [cliff], side, side).At(230, 199.5), "passage: beside it the cliff is as it was");
        }
        // People find it too.
        var ridge = Stroke("m", "mount_rock", 2, Ridge(), across); var low = Stroke("m", "mount_rock", 2, Ridge("crag"), across); var hunted = Map("grass", (207, 212), [low, Stroke("p", "pass", 2, null, way)], (197, 186)); var hunt = new GameWorld(hunted).Alerted(hunted); var steps = 0;
        for (; steps < 1200 && Math.Abs(Who(hunt, "foe-1").Z - Who(hunt, "player").Z) > 3; steps++) hunt.Step();
        check(steps < 1200, $"passage: an enemy behind the ridge comes through it ({steps / 30.0:0.0} s)");

        // The ground stays what it was, and a world without passages stays as it is to the last stone.
        var alone = new CoverField([ridge], null, TerrainMaterials.Find("grass"), null, [], side, side); var with = new CoverField([ridge, Stroke("p", "pass", 2, null, way)], null, TerrainMaterials.Find("grass"), null, [], side, side);
        check(with.GroundAt(200, 200)?.Id == "grass" && SmartBrush.SurfaceAt(Map("grass", from, [ridge, Stroke("p", "pass", 2, null, way)]), 200, 200) == SmartBrush.SurfaceAt(Map("grass", from, [ridge]), 200, 200), "passage: it paints no ground of its own");
        var before = alone.Items(0, 0, side, side); var after = with.Items(0, 0, side, side); check(before.Where(i => i.X is < 120 or > 280).SequenceEqual(after.Where(i => i.X is < 120 or > 280)), "passage: farther away the mountains stand as they stood");
        bool Dressed(CoverItem i) => i.Id.StartsWith("pass-", StringComparison.Ordinal);
        check(after.Any(i => i.Plant.LibraryId.Contains("_mouth_")) && !before.Any(Dressed) && after.Where(Dressed).Select(i => i.Id).Distinct().Count() == after.Count(Dressed), $"passage: rocks stand at its entrances ({after.Count(Dressed)} pieces along the way)");
        var parts = new List<CoverItem>(); for (var z = 0; z < side; z += 50) for (var x = 0; x < side; x += 50) parts.AddRange(with.Items(x, z, x + 50, z + 50)); check(parts.Count == after.Count && parts.ToHashSet().SetEquals(after), "passage: seen part by part it is the same");

        var stone = new LedgeSprite(1024, 96, [.. Enumerable.Range(0, 1024 * 96).SelectMany(_ => new byte[] { 200, 40, 40, 255 })], 0); var art = new PassArt([("grass", "side", stone)]);
        byte[] Picture(CoverField f, double x, double z) { var p = new byte[256 * 256 * 4]; for (var i = 0; i < p.Length; i += 4) (p[i + 1], p[i + 3]) = (150, 255); PassRaster.Draw(p, x, z, 32, 256, f, null, art); return p; }
        var left = Picture(with, 184, 184); int Red(byte[] p, int x, int z) => p[(z * 256 + x) * 4];
        check(Red(left, 128, 128) == 0 && Enumerable.Range(0, 256).Any(z => Red(left, 128 - 17, z) > 100) && Picture(alone, 184, 184).Where((_, i) => i % 4 == 0).All(v => v == 0), "passage: stones lie along its edges in the rock, the middle keeps its ground");
        var next = Picture(with, 200, 184); var differ = 0; for (var z = 0; z < 256; z++) for (var x = 0; x < 128; x++) if (Red(left, 128 + x, z) != Red(next, x, z)) differ++; check(differ == 0, $"passage: its edges join across the squares of the map ({differ} points differ)");

        var root = Path.Combine(Path.GetTempPath(), "theend-pass-" + Guid.NewGuid().ToString("N"));
        try
        {
            var repo = new ProjectRepository(root); var made = repo.Create(new() { Name = "Pass", Width = side, Depth = side }).Project;
            var painted = repo.Apply(new() { ProtocolVersion = 1, CommandId = "c-" + Guid.NewGuid().ToString("N"), ProjectId = made.Id, ExpectedRevision = made.Revision, Type = "editor.batch", Operations = [new() { Type = "terrain.paint", AssetId = null, Name = null, Width = null, Depth = null, TerrainStroke = Stroke("p", "pass", 2, null, way) }] });
            check(new ProjectRepository(root).Open(made.Id).Project.TerrainStrokes.Single() is { Material: "pass", Radius: 2 } && painted.Snapshot.Project.TerrainStrokes.Count == 1, "passage: it is saved and opened again");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
    private sealed class PassLineProbe(TerrainStroke stroke)
    {
        public IEnumerable<(double X, double Z)> Points()
        {
            for (var i = 1; i < stroke.Points.Count; i++) for (var t = 0.0; t <= 1; t += .02) yield return (stroke.Points[i - 1].X + (stroke.Points[i].X - stroke.Points[i - 1].X) * t, stroke.Points[i - 1].Z + (stroke.Points[i].Z - stroke.Points[i - 1].Z) * t);
        }
    }
}
