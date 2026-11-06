using System.Diagnostics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;

namespace TheEnd.Runtime;

public sealed record BenchmarkResult(string Scene, string Measure, int Size, int Samples, double P50Ms, double P95Ms, double P99Ms, double MaxMs, double AllocatedKbPerSample);
public sealed record BenchmarkSize(string Scene, string Measure, int Size, double Value, string Unit);
public sealed record BenchmarkReport(string Machine, string Runtime, string Configuration, double TickBudgetMs, List<BenchmarkResult> Timings, List<BenchmarkSize> Sizes);

/// <summary>
/// Repeatable scenes of the real rules (<see cref="GameWorld"/>) and the real project store. No drawing: frame time comes from the live editor.
/// Numbers describe this machine and these synthetic scenes; they are a baseline to compare against, not a promise for a shipped game.
/// </summary>
public static class GameBenchmark
{
    private static readonly AttackProfile Punch = new() { Damage = 1, Range = 1.2, ArcDegrees = 90, WindupMs = 200, ActiveMs = 100, RecoveryMs = 400 };

    private static double Percentile(double[] sorted, double p) => sorted[Math.Max(0, (int)Math.Ceiling(p * sorted.Length) - 1)];
    private static BenchmarkResult Result(string scene, string measure, int size, List<double> times, long allocated)
    {
        var sorted = times.Order().ToArray();
        return new(scene, measure, size, sorted.Length, Percentile(sorted, .5), Percentile(sorted, .95), Percentile(sorted, .99), sorted[^1], allocated / 1024.0 / sorted.Length);
    }
    private static BenchmarkResult Timed(string scene, string measure, int size, int samples, Action<int> work)
    {
        var times = new List<double>(samples);
        GC.Collect();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < samples; i++)
        {
            var started = Stopwatch.GetTimestamp();
            work(i);
            times.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
        return Result(scene, measure, size, times, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    /// <summary>A world of the given crowd. Spread NPCs stand apart and ignore the hero; a fight puts them around the hero with attacks or skills.</summary>
    public static ProjectDocument World(int npcs, int obstacles, bool fight, bool skills)
    {
        const double side = 2048;
        var random = new Random(4242);
        var placements = new List<WorldPlacement> { new() { Id = "spawn", AssetId = "a", SpaceId = "world-main", X = side / 2, Z = side / 2, Width = 1, Height = 1, Rotation = 0, Kind = "spawn" } };
        for (var i = 0; i < npcs; i++)
        {
            var angle = i * 2.399963; var ring = 3 + Math.Sqrt(i) * 1.1;
            var (x, z) = fight ? (side / 2 + Math.Cos(angle) * ring, side / 2 + Math.Sin(angle) * ring) : (random.NextDouble() * side, random.NextDouble() * side);
            placements.Add(new() { Id = "npc-" + i, AssetId = "a", SpaceId = "world-main", X = x, Z = z, Width = 1, Height = 1, Rotation = 0, Kind = "npc", Overrides = new() { Links = new() { DefinitionId = "crowd" } } });
        }
        for (var i = 0; i < obstacles; i++)
            placements.Add(new() { Id = "rock-" + i, AssetId = "a", SpaceId = "world-main", X = random.NextDouble() * side, Z = random.NextDouble() * side, Width = 1, Height = 1, Rotation = 0, Kind = "object",
                Overrides = new() { Physics = new() { Shape = "circle", Solid = true, Width = 2, Depth = 2, Radius = 1 } } });
        return new()
        {
            SchemaVersion = 1, Id = "project-benchmark", Name = "Benchmark", Revision = 1,
            Spaces = [new() { Id = "world-main", Width = side, Depth = side, ChunkSize = 64, ReferenceAssetId = null }],
            Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
            Skills = [new() { Id = "bolt", Name = "Стрела", Shape = "projectile", Damage = 1, Range = 12, Radius = .35, Speed = 18, WindupMs = 200, DelayMs = 0, CooldownMs = 1500 }],
            Characters = [
                new() { Id = "hero", Name = "Герой", Role = "player", MaxHp = 1000000, Armor = 0, MoveSpeed = 6, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = Punch },
                new() { Id = "crowd", Name = "NPC", Role = "hostile", MaxHp = 100000, Armor = 0, MoveSpeed = 3, AggroRadius = fight ? 200 : 0, RewardGold = 0, RewardXp = 0, Attack = Punch, SkillIds = skills ? ["bolt"] : [] }],
            Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
            Placements = placements
        };
    }

    /// <summary>Hero walks back and forth over chunk borders while everyone updates.</summary>
    private static void Walk(GameWorld world, int tick, double centre)
    {
        if (tick % 240 == 0) world.Input(new() { Type = "moveTo", X = centre + (tick / 240 % 2 == 0 ? 80 : -80), Z = centre });
    }

    private static void RunWorld(BenchmarkReport report, string scene, int npcs, int obstacles, bool fight, bool skills, int ticks)
    {
        var project = World(npcs, obstacles, fight, skills);
        var world = new GameWorld(project, 7);
        var movingPeak = 0; var effectsPeak = 0;
        report.Timings.Add(Timed(scene, "тик правил", npcs, ticks, tick => { Walk(world, tick, 1024); world.Step(); }));
        // Proof the scene really did the work: hits on the hero, and activity at the end of the run.
        for (var i = 0; i < 30; i++)
        {
            world.Step();
            var snapshot = world.State();
            movingPeak = Math.Max(movingPeak, snapshot.Actors.Count(a => a.Moving || a.Action != "idle"));
            effectsPeak = Math.Max(effectsPeak, snapshot.Effects.Count);
        }
        report.Sizes.Add(new(scene, "занято действием", npcs, Math.Max(movingPeak, .001), "персонажей"));
        report.Sizes.Add(new(scene, "эффектов в полёте", npcs, Math.Max(effectsPeak, .001), "шт."));
        report.Sizes.Add(new(scene, "потеряно здоровья героем", npcs, Math.Max(world.State().Actors[0].MaxHp - world.State().Actors[0].Hp, .001), "ед."));
        report.Timings.Add(Timed(scene, "снимок мира для кадра", npcs, 60, _ => world.State()));
        string saved = "";
        report.Timings.Add(Timed(scene, "сохранение в активном мире", npcs, 10, _ => saved = ContractJson.Write(world.State())));
        report.Sizes.Add(new(scene, "размер сохранения", npcs, saved.Length / 1024.0, "КБ"));
        var state = ContractJson.Read<GameWorldState>(saved);
        report.Timings.Add(Timed(scene, "загрузка сохранения", npcs, 5, _ => GameWorld.Restore(project, state, world.Tick, 7)));
    }

    private static void RunSocialSimulation(BenchmarkReport report, string scene, int npcs, int ticks)
    {
        var dialogue = new DialogueDefinition
        {
            Id = "dlg_benchmark",
            Name = "Тестовый диалог",
            StartNodeId = "root",
            Nodes = [
                new()
                {
                    Id = "root",
                    Speaker = "npc",
                    Text = "Приветствую тебя, путник!",
                    Choices = [
                        new() { Id = "c_greet", Text = "Здравствуй!", NextNodeId = "node_bye" },
                        new() { Id = "c_leave", Text = "Бывай.", NextNodeId = "node_bye" }
                    ]
                },
                new()
                {
                    Id = "node_bye",
                    Speaker = "npc",
                    Text = "Удачи на дорогах.",
                    Choices = []
                }
            ]
        };
        var project = World(0, 50, false, false) with
        {
            Dialogues = [dialogue]
        };

        var world = new GameWorld(project, 42);
        world.PopulateSimulatedCrowd(npcs, withSettlementsAndSpawn: true);

        // Warmup steps
        for (var i = 0; i < 15; i++) world.Step();

        report.Timings.Add(Timed(scene, "тик правил", npcs, ticks, tick =>
        {
            Walk(world, tick, 1024);
            world.Step();
        }));

        var dialogueTarget = "crowd_npc_1";
        report.Timings.Add(Timed(scene, "задержка диалога", npcs, 30, _ =>
        {
            world.Input(new() { Type = "startDialogue", TargetId = dialogueTarget, DialogueId = "dlg_benchmark" });
            world.Input(new() { Type = "closeDialogue" });
        }));

        report.Timings.Add(Timed(scene, "снимок мира для кадра", npcs, 60, _ => world.State()));

        string saved = "";
        report.Timings.Add(Timed(scene, "сохранение в активном мире", npcs, 10, _ => saved = ContractJson.Write(world.State())));
        report.Sizes.Add(new(scene, "размер сохранения", npcs, Math.Max(saved.Length / 1024.0, 0.001), "КБ"));

        var snap = world.State();
        var activeCount = snap.NpcSocialStates.Count(s => s.SimulationTier == "active");
        var nearbyCount = snap.NpcSocialStates.Count(s => s.SimulationTier == "nearby");
        var distantCount = snap.NpcSocialStates.Count(s => s.SimulationTier == "distant");
        var relCount = snap.Relationships.Count;
        var memCount = snap.NpcMemories.Count;

        report.Sizes.Add(new(scene, "NPC активных рядом", npcs, Math.Max(activeCount + nearbyCount, 0.001), "персонажей"));
        report.Sizes.Add(new(scene, "NPC далёких", npcs, Math.Max(distantCount, 0.001), "персонажей"));
        report.Sizes.Add(new(scene, "отношений в графе", npcs, Math.Max(relCount, 0.001), "связей"));
        report.Sizes.Add(new(scene, "воспоминаний в мире", npcs, Math.Max(memCount, 0.001), "фактов"));

        var state = ContractJson.Read<GameWorldState>(saved);
        report.Timings.Add(Timed(scene, "загрузка сохранения", npcs, 5, _ => GameWorld.Restore(project, state, world.Tick, 42)));
    }

    private static void RunStore(BenchmarkReport report, int placements, int edits)
    {
        var root = Path.Combine(Path.GetTempPath(), "theend-benchmark-" + Guid.NewGuid().ToString("N"));
        try
        {
            var repository = new ProjectRepository(root);
            var id = repository.Create(new() { Name = "Замер", Width = 2048, Depth = 2048 }).Project.Id;
            var art = repository.ImportMarker(id, "npc");
            var random = new Random(11);
            EditOperation Place(int i) => new() { Type = "object.place", Name = null, Width = null, Depth = null, AssetId = null,
                Placement = new() { Id = "object-" + i, AssetId = art.Id, SpaceId = "world-main", X = random.NextDouble() * 2048, Z = random.NextDouble() * 2048, Width = 2, Height = 2, Rotation = 0, Kind = "object", Name = "Объект " + i } };
            EditResponse Command(string type, params EditOperation[] operations) => repository.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = id,
                ExpectedRevision = repository.Open(id).Project.Revision, Type = type, Operations = [.. operations] });
            var added = 0;
            while (added < placements)
            {
                var batch = Math.Min(500, placements - added);
                var result = Command("editor.batch", Enumerable.Range(added, batch).Select(Place).ToArray());
                if (!result.Result.Accepted) throw new InvalidDataException(result.Result.Diagnostics[0].Message);
                added += batch;
            }
            const string scene = "хранилище проекта";
            report.Timings.Add(Timed(scene, "правка: один объект", placements, edits, i => Command("editor.batch", Place(placements + i))));
            report.Timings.Add(Timed(scene, "Undo", placements, Math.Min(edits, 10), _ => Command("editor.undo")));
            report.Timings.Add(Timed(scene, "открытие заново", placements, 5, _ => new ProjectRepository(root).Open(id)));
            var sessions = new PackageSessions(repository);
            var revision = repository.Open(id).Project.Revision;
            report.Timings.Add(Timed(scene, "публикация", placements, 3, _ => sessions.Publish(id, revision)));
            report.Sizes.Add(new(scene, "project.json", placements, new FileInfo(Path.Combine(repository.DirectoryFor(id), "project.json")).Length / 1024.0, "КБ"));
            report.Sizes.Add(new(scene, "снимки Undo всего", placements, Directory.GetFiles(Path.Combine(repository.DirectoryFor(id), "history")).Sum(f => new FileInfo(f).Length) / 1024.0 / 1024.0, "МБ"));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    /// <summary>Times an existing project with the same steps. Point it only at a copy: edits are written.</summary>
    public static BenchmarkReport RunProjectCopy(string root, string projectId, BenchmarkReport? report = null)
    {
        report ??= NewReport();
        var scene = "мир " + projectId[..Math.Min(16, projectId.Length)];
        var repository = new ProjectRepository(root);
        ProjectSnapshot opened = null!;
        report.Timings.Add(Timed(scene, "открытие заново", 0, 3, _ => opened = new ProjectRepository(root).Open(projectId)));
        var project = opened.Project;
        var size = project.Placements.Count;
        var fixedTimings = report.Timings.Count - 1;
        report.Timings[fixedTimings] = report.Timings[fixedTimings] with { Size = size };
        var sessions = new PackageSessions(repository);
        // A draft with unfinished content is rightly refused: the remaining store timings still mean something.
        try { sessions.Publish(projectId, project.Revision); }
        catch (InvalidDataException)
        {
            report.Sizes.Add(new(scene, "публикация отклонена: черновик не завершён", size, 1, "да"));
            report.Timings.Add(Timed(scene, "правка: один объект", size, 5, i => repository.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = projectId,
                ExpectedRevision = repository.Open(projectId).Project.Revision, Type = "editor.batch",
                Operations = [new() { Type = "project.rename", Name = "Замер " + i, Width = null, Depth = null, AssetId = null }] })));
            return report;
        }
        report.Timings.Add(Timed(scene, "первая публикация", size, 1, _ => sessions.Publish(projectId, project.Revision)));
        report.Timings.Add(Timed(scene, "повторная публикация", size, 2, _ => sessions.Publish(projectId, project.Revision)));
        var package = sessions.Publish(projectId, project.Revision);
        var world = new GameWorld(package.Project, 7);
        var (cx, cz) = (package.Project.Spaces[0].Width / 2, package.Project.Spaces[0].Depth / 2);
        report.Timings.Add(Timed(scene, "тик правил", size, 300, tick =>
        {
            if (tick % 120 == 0) world.Input(new() { Type = "moveTo", X = cx + (tick / 120 % 2 == 0 ? 20 : -20), Z = cz });
            world.Step();
        }));
        report.Timings.Add(Timed(scene, "правка: один объект", size, 5, i => repository.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = projectId,
            ExpectedRevision = repository.Open(projectId).Project.Revision, Type = "editor.batch",
            Operations = [new() { Type = "project.rename", Name = "Замер " + i, Width = null, Depth = null, AssetId = null }] })));
        report.Sizes.Add(new(scene, "project.json", size, new FileInfo(Path.Combine(repository.DirectoryFor(projectId), "project.json")).Length / 1024.0, "КБ"));
        return report;
    }

    private static BenchmarkReport NewReport()
    {
#if DEBUG
        const string configuration = "Debug";
#else
        const string configuration = "Release";
#endif
        return new(Environment.ProcessorCount + " логических ядер, " + Environment.OSVersion.VersionString, System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription, configuration, GameWorld.TickSeconds * 1000, [], []);
    }

    /// <summary>Quick is for the checks: it proves the scenes run, its numbers mean nothing.</summary>
    public static BenchmarkReport Run(bool quick)
    {
        var report = NewReport();
        var ticks = quick ? 20 : 900;
        foreach (var npcs in quick ? new[] { 20 } : [50, 250, 1000, 5000])
            RunWorld(report, "NPC стоят по миру, герой идёт через чанки", npcs, quick ? 50 : 5000, false, false, ticks);
        foreach (var npcs in quick ? new[] { 10 } : [50, 250, 1000])
            RunWorld(report, "NPC преследуют и бьют героя", npcs, quick ? 50 : 5000, true, false, ticks);
        foreach (var npcs in quick ? new[] { 10 } : [50, 250])
            RunWorld(report, "NPC стреляют умениями (боевые эффекты)", npcs, quick ? 50 : 5000, true, true, ticks);
        foreach (var npcs in quick ? new[] { 50 } : [1000, 3000])
            RunSocialSimulation(report, "P3 симуляция: NPC с расписаниями, поселениями и спавном", npcs, quick ? 30 : ticks);
        // 10000 is the schema limit of ProjectDocument.placements.
        foreach (var placements in quick ? new[] { 20 } : [1000, 9975])
            RunStore(report, placements, quick ? 2 : 20);
        return report;
    }
}
