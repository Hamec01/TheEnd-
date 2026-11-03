using TheEnd.Contracts;
using TheEnd.Runtime;

static class WorldLoadChecks
{
    public static void Run(Action<bool, string> check)
    {
        var index = new WorldSpatialIndex(32);
        index.Upsert("a", new(-.1, 0)); index.Upsert("b", new(1000000, 1000000));
        check(WorldChunkKey.At(new(-.1, 0), 32) == new WorldChunkKey(-1, 0), "chunk coordinates floor correctly across negative world origin");
        check(index.Query(new(0, 0), 1).SequenceEqual(["a"]), "spatial query excludes distant entities");
        index.Upsert("a", new(64, 0));
        check(index.Query(new(0, 0), 1).Count == 0 && index.Query(new(64, 0), 0).SequenceEqual(["a"]), "entity crossing chunk boundary updates index");
        check(index.Query(new(0, 0), 2000000).Count == 2 && index.OccupiedChunks == 2, "large sparse query follows occupied chunks");
        check(index.Remove("a") && !index.Remove("a") && index.OccupiedChunks == 1, "remove cleans empty spatial bucket");
        var scheduler = new SimulationScheduler(2, 1);
        scheduler.Register("active", SimulationTier.Active, 0);
        scheduler.Register("background", SimulationTier.Distant, 0);
        check(scheduler.TakeDue(0).Count == 2 && scheduler.TakeDue(.01).Count == 0, "scheduler separates due time from render-frame rate");
        scheduler.SetTier("background", SimulationTier.Active, 5);
        var promoted = scheduler.TakeDue(5).Single(t => t.EntityId == "background");
        check(promoted.ElapsedSeconds == 5, "promotion preserves elapsed background world time");
        scheduler.Remove("background"); scheduler.Register("background", SimulationTier.Nearby, 5);
        var readded = scheduler.TakeDue(5);
        check(readded.Count(t => t.EntityId == "background") == 1 && readded.Single(t => t.EntityId == "background").Tier == SimulationTier.Nearby, "removed/reused ID cannot execute stale queue work");
        var samples = new SimulationScheduler(256, 32);
        for (var i = 0; i < 250; i++) samples.Register("npc-" + i, SimulationTier.Active, 0);
        var total = 0;
        for (var frame = 0; frame < 120; frame++) total += samples.TakeDue(frame / 60.0).Count;
        check(total == 250 * 60, "250 active NPCs receive 30Hz updates during 60Hz rendering");
        var report = WorldLoadProbe.Run();
        check(report.Entities == 2000 && report.ActiveEntities == 250 && report.MaxActiveUpdates <= 256 && report.MaxBackgroundUpdates <= 32, "2000-entity workload respects both per-frame budgets");
        check(report.UpdatedEntities == 2000, "distant entities continue changing state without full-rate ticks");
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(report));
        // Check collision against an imported/fine wall thinner than the original .05 step.
        var scene = SceneFiles.CreateEmpty(); scene.Spawn = new(15.9, 12.5);
        for (var y = 0; y < 1024; y++) scene.NavigationOverrides.Add(new() { X = 512, Y = y, Type = NavigationCell.Impassable });
        var runtime = new WorldRuntime(scene); runtime.Move(1, 0, .1);
        check(runtime.Player.X < 16, "movement cannot tunnel through one-cell fine navigation wall");
    }
}
