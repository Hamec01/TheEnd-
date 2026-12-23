using TheEnd.Contracts;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>P0-004 acceptance: units, chunk borders, collisions, events, saves across a border, determinism (ADR-007).</summary>
static class WorldPartitionChecks
{
    const double Chunk = 64;
    static readonly AttackProfile Punch = new() { Damage = 5, Range = 1.2, ArcDegrees = 90, WindupMs = 100, ActiveMs = 100, RecoveryMs = 200 };
    static WorldPlacement Placed(string id, string kind, double x, double z, string? definition = null, PhysicsComponent? physics = null) => new()
    {
        Id = id, AssetId = "a", SpaceId = "world-main", X = x, Z = z, Width = 1, Height = 1, Rotation = 0, Kind = kind,
        Overrides = definition is null && physics is null ? null : new() { Links = definition is null ? null : new() { DefinitionId = definition }, Physics = physics }
    };
    static PhysicsComponent Circle(double radius) => new() { Shape = "circle", Solid = true, Width = radius * 2, Depth = radius * 2, Radius = radius };
    static PhysicsComponent Box(double width, double depth) => new() { Shape = "box", Solid = true, Width = width, Depth = depth, Radius = width / 2 };

    static ProjectDocument Project(double width, double spawnX, params WorldPlacement[] extra) => new()
    {
        SchemaVersion = 1, Id = "project-partition", Name = "Partition", Revision = 1,
        Spaces = [new() { Id = "world-main", Width = width, Depth = 200, ChunkSize = Chunk, ReferenceAssetId = null }],
        Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
        Skills = [new() { Id = "bolt", Name = "Стрела", Shape = "projectile", Damage = 30, Range = 12, Radius = .35, Speed = 18, WindupMs = 100, DelayMs = 0, CooldownMs = 2000 }],
        Characters = [
            new() { Id = "hero", Name = "Герой", Role = "player", MaxHp = 100, Armor = 0, MoveSpeed = 6, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = Punch, SkillIds = ["bolt"] },
            new() { Id = "bandit", Name = "Разбойник", Role = "hostile", MaxHp = 60, Armor = 0, MoveSpeed = 3, AggroRadius = 8, RewardGold = 3, RewardXp = 5, Attack = Punch },
            new() { Id = "dummy", Name = "Чучело", Role = "hostile", MaxHp = 200, Armor = 0, MoveSpeed = .1, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = Punch }],
        Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
        Zones = [new() { Id = "border", Name = "Граница", Type = "location", Shape = "circle", X = Chunk, Z = 30, Radius = 4, RequiresDiscovery = true,
            RandomQuestIds = ["lucky"], RandomChancePercent = 50, RandomCooldownSeconds = 1 }],
        Quests = [new() { Id = "lucky", Name = "Удача", GiverCharacterId = "hero", OfferText = "-", ProgressText = "-", CompleteText = "-", RewardGold = 1, RewardXp = 1,
            Steps = [new() { Id = "s1", Title = "-", Objectives = [new() { Id = "go", Type = "enterZone", TargetId = "border", Count = 1, Text = "-" }] }] }],
        Placements = [Placed("spawn", "spawn", spawnX, 30), .. extra]
    };
    static ActorState Hero(GameWorld world) => world.State().Actors[0];
    static void Run(GameWorld world, int ticks) { for (var i = 0; i < ticks; i++) world.Step(); }
    static string Hash(GameWorld world) => ContractJson.Hash(ContractJson.Write(world.State()));

    static ProjectDocument Scripted() => Project(300, 58, Placed("bandit-1", "npc", 75, 30, "bandit"), Placed("rock", "object", 64, 40, null, Circle(2)));
    /// <summary>Walks over a chunk border into a fight, with a skill and a retarget, so saved state is not trivial.</summary>
    static void Script(GameWorld world, long tick)
    {
        if (tick == 0) world.Input(new() { Type = "moveTo", X = 70, Z = 30 });
        if (tick == 75) world.Input(new() { Type = "cast", SkillId = "bolt", X = 75, Z = 30 });
        if (tick == 120) world.Input(new() { Type = "attack", TargetId = "bandit-1" });
        if (tick == 300) world.Input(new() { Type = "moveTo", X = 50, Z = 45 });
    }
    public static string DeterminismHash()
    {
        var world = new GameWorld(Scripted(), 12345);
        for (var i = 0L; i < 450; i++) { Script(world, i); world.Step(); }
        return Hash(world);
    }

    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        // Units and chunk keys.
        check(WorldLaw.Metres(222) == WorldLaw.ChibiHeight && WorldLaw.Height(1200, "building", "") == 12, "partition: 100 Composer units are one metre");
        check(WorldChunkKey.At(new(63.999, 0), Chunk) == new WorldChunkKey(0, 0) && WorldChunkKey.At(new(64, 0), Chunk) == new WorldChunkKey(1, 0)
            && WorldChunkKey.At(new(-.001, -64), Chunk) == new WorldChunkKey(-1, -1), "partition: chunk key is a floor, the border belongs to the next chunk");

        // Index: a query never misses what is really within reach.
        var grid = new ChunkGrid<(double X, double Z, double R)>(Chunk);
        var random = new Random(7);
        var things = Enumerable.Range(0, 400).Select(_ => (X: random.NextDouble() * 600, Z: random.NextDouble() * 600, R: random.NextDouble() * 30)).ToList();
        foreach (var thing in things) grid.Add(thing, thing.X, thing.Z, thing.R);
        var missed = 0; var considered = 0;
        for (var i = 0; i < 2000; i++)
        {
            double x = random.NextDouble() * 600, z = random.NextDouble() * 600, r = random.NextDouble() * 3;
            var near = grid.Near(x, z, r).ToHashSet();
            considered += near.Count;
            missed += things.Count(t => Math.Sqrt((t.X - x) * (t.X - x) + (t.Z - z) * (t.Z - z)) <= t.R + r && !near.Contains(t));
        }
        check(missed == 0 && considered < things.Count * 2000 / 2, $"partition: chunk index misses nothing on 2000 random queries and looks at {considered / 2000.0:0.0} of {things.Count} items");

        // Character over a border: position is absolute, so the step does not change at the seam.
        foreach (var (width, start) in new[] { (300.0, 58.0), (1000000.0, 999990 - 999990 % Chunk - 6) })
        {
            var walker = new GameWorld(Project(width, start));
            walker.Input(new() { Type = "moveTo", X = start + 12, Z = 30 });
            var previous = Hero(walker).X; var worst = 0.0; var chunks = new HashSet<int>();
            for (var i = 0; i < 50; i++)
            {
                walker.Step();
                var x = Hero(walker).X;
                worst = Math.Max(worst, Math.Abs(x - previous - 6 * HeroRules.Speed(null, null, null) * GameWorld.TickSeconds));
                previous = x; chunks.Add(WorldChunkKey.At(new(x, 30), Chunk).X);
            }
            check(chunks.Count == 2 && worst < 1e-6 && Math.Abs(previous - (start + 10 * HeroRules.Speed(null, null, null))) < 1e-6, $"partition: walking across a chunk border at x≈{start + 6} keeps a constant step (worst error {worst:0.0e0} m)");
        }

        // Collisions at a border, from both sides and for things spanning it.
        // Where the straight walk ends: at the goal, or where something makes the hero stop or turn aside to go round it.
        double Straight(GameWorld world, int ticks) { var x = Hero(world).X; for (var i = 0; i < ticks && Math.Abs(Hero(world).Z - 30) < .001; i++) { x = Hero(world).X; Run(world, 1); } return Math.Abs(Hero(world).Z - 30) < .001 ? Hero(world).X : x; }
        double Stop(double from, double to, params WorldPlacement[] extra)
        {
            var world = new GameWorld(Project(300, from, extra));
            world.Input(new() { Type = "moveTo", X = to, Z = 30 });
            return Straight(world, 120);
        }
        var edge = 1.5 + GameWorld.ActorRadius;
        check(Math.Abs(Stop(58, 70, Placed("rock", "object", 64, 30, null, Circle(1.5))) - (64 - edge)) < .25, "partition: rock on the border blocks from the left");
        check(Math.Abs(Stop(70, 58, Placed("rock", "object", 64, 30, null, Circle(1.5))) - (64 + edge)) < .25, "partition: rock on the border blocks from the right");
        check(Math.Abs(Stop(72, 58, Placed("wall", "object", 60, 30, null, Box(10, 1))) - (65 + GameWorld.ActorRadius)) < .25, "partition: a wall centred in one chunk still blocks in the next");
        check(Stop(58, 70) > 69.8, "partition: without obstacles the same walk is free");
        var shot = new GameWorld(Project(300, 60, Placed("wall", "object", 64, 30, null, Circle(1)), Placed("target", "npc", 67, 30, "dummy")));
        shot.Input(new() { Type = "cast", SkillId = "bolt", X = 67, Z = 30 });
        Run(shot, 45);
        check(shot.State().Actors.Single(a => a.Id == "target").Hp == 200, "partition: a projectile stops at an obstacle on the border");

        // An event at a border fires once, whichever chunk the hero stands in.
        var entering = new GameWorld(Project(300, 55));
        entering.Input(new() { Type = "moveTo", X = 75, Z = 30 });
        Run(entering, 120);
        check(entering.State().Log.Count(e => e.Text.Contains("Открыто место", StringComparison.Ordinal)) == 1 && entering.State().DiscoveredZoneIds.SequenceEqual(["border"]), "partition: a zone over the border is entered once");

        // An object moved to another chunk through an editor command, and back with Undo.
        var root = Path.Combine(Path.GetTempPath(), "theend-partition-" + Guid.NewGuid().ToString("N"));
        try
        {
            var repository = new ProjectRepository(root);
            var created = repository.Create(new() { Name = "Перенос", Width = 200, Depth = 100 }).Project;
            var art = repository.ImportMarker(created.Id, "npc");
            ProjectDocument Command(string type, params EditOperation[] operations)
            {
                var current = repository.Open(created.Id).Project;
                var result = repository.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = current.Id, ExpectedRevision = current.Revision, Type = type, Operations = [.. operations] });
                if (!result.Result.Accepted) throw new InvalidDataException(result.Result.Diagnostics[0].Message);
                return result.Snapshot.Project;
            }
            EditOperation Op(string type, WorldPlacement placement) => new() { Type = type, Name = null, Width = null, Depth = null, AssetId = null, Placement = placement };
            var statue = Placed("statue", "object", 60, 30, null, Circle(1.5)) with { AssetId = art.Id };
            Command("editor.batch", Op("object.place", Placed("spawn", "spawn", 50, 30) with { AssetId = art.Id }), Op("object.place", statue));
            double Reach(ProjectDocument project, double x) { var world = new GameWorld(project); world.Input(new() { Type = "moveTo", X = x, Z = 30 }); return Straight(world, 180); }
            check(Reach(repository.Open(created.Id).Project, 80) < 58.5, "partition: object in chunk 0 blocks there");
            var moved = Command("editor.batch", Op("object.transform", statue with { X = 70 }));
            check(WorldChunkKey.At(new(moved.Placements[1].X, 30), moved.Spaces[0].ChunkSize).X == 1 && Reach(moved, 80) is > 67 and < 68.5, "partition: object moved to chunk 1 blocks in its new place only");
            var undone = Command("editor.undo");
            check(undone.Placements[1].X == 60 && Reach(undone, 80) < 58.5, "partition: Undo returns the object to its chunk and its collision");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }

        // Same inputs, same results; different seed only changes rolls.
        var runA = DeterminismHash(); var runB = DeterminismHash();
        check(runA == runB, "partition: two runs with one seed and one input script are identical");
        foreach (var run in new[] { 1, 2 })
        {
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, "--determinism-hash") { RedirectStandardOutput = true, UseShellExecute = false })!;
            var output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit();
            check(output == runA, $"partition: separate process {run} gets the same result");
        }
        var outcomes = Enumerable.Range(0, 40).Select(s =>
        {
            var world = new GameWorld(Project(300, 55), (ulong)s);
            world.Input(new() { Type = "moveTo", X = 62, Z = 30 });
            Run(world, 60);
            return world.State().Quests.Any(q => q.QuestId == "lucky");
        }).ToList();
        check(outcomes.Count(x => x) is > 5 and < 35, $"partition: zone chance depends on the seed ({outcomes.Count(x => x)} of 40 at 50%)");

        // Save anywhere, including right at the border and mid-fight: the world continues as if never saved.
        var baseline = new GameWorld(Scripted(), 99);
        var hashes = new Dictionary<long, string>();
        var states = new Dictionary<long, string>();
        var crossingTick = -1L;
        for (var i = 0L; i < 450; i++)
        {
            states[i] = ContractJson.Write(baseline.State());
            Script(baseline, i); baseline.Step();
            hashes[i] = Hash(baseline);
            if (crossingTick < 0 && WorldChunkKey.At(new(Hero(baseline).X, 30), Chunk).X == 1) crossingTick = i + 1;
        }
        var points = new List<long> { crossingTick }; for (var i = 7L; i < 440; i += 29) points.Add(i);
        var diverged = new List<long>();
        foreach (var point in points)
        {
            var restored = GameWorld.Restore(Scripted(), ContractJson.Read<GameWorldState>(states[point]), point, 99);
            for (var i = point; i < 450; i++)
            {
                Script(restored, i); restored.Step();
                if (Hash(restored) != hashes[i]) { diverged.Add(point); break; }
            }
        }
        check(crossingTick > 0 && diverged.Count == 0, $"partition: {points.Count} saves (first at the chunk crossing, tick {crossingTick}) continue identically" + (diverged.Count > 0 ? $"; diverged from ticks {string.Join(", ", diverged)}" : ""));

        // Clock: whole steps, catch-up for short stalls, no jump after a long one.
        var clock = new FixedStepClock(GameWorld.TickSeconds, 15);
        var steps = 0; for (var i = 0; i < 1000; i++) steps += clock.Advance(.01);
        check(steps == 300 || steps == 299, $"partition: 10 s at uneven frames gives 30 Hz ({steps} steps)");
        check(clock.Advance(.25) == 7, "partition: a short stall catches up");
        check(clock.Advance(3600) == 15 && clock.DroppedSteps > 0 && clock.Advance(0) == 0, "partition: a long stall is dropped, game time does not jump");
        reject(() => { try { clock.Advance(-1); } catch (ArgumentOutOfRangeException e) { throw new InvalidDataException(e.Message); } }, "partition: time cannot run backwards");
    }
}
