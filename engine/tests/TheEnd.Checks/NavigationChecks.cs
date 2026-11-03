using System.Text.Json;
using System.Text.Json.Nodes;
using TheEnd.Contracts;
using TheEnd.Runtime;

static class NavigationChecks
{
    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures/navigation.json")));
        var data = fixture.RootElement;
        foreach (var row in data.GetProperty("policies").EnumerateArray())
        {
            var kind = Enum.Parse<NavigationCell>(row.GetProperty("type").GetString()!, true);
            var player = TraversalRules.Resolve(kind); var npc = TraversalRules.Resolve(kind, TraversalPolicy.WorldSimulationLegacy);
            check(player.Passable == row.GetProperty("playerPassable").GetBoolean() &&
                  player.SpeedMultiplier == row.GetProperty("speed").GetDouble() && player.StaminaCostMultiplier == row.GetProperty("stamina").GetDouble() &&
                  npc.Passable == row.GetProperty("npcPassable").GetBoolean() && npc.PathCost == row.GetProperty("pathCost").GetDouble(), "TS/C# movement policies: " + kind);
        }
        var imported = LegacyMapImport.Read(data.GetRawText(), "fixture.json");
        var raster = new RegionRaster(imported.Regions);
        foreach (var sample in data.GetProperty("samples").EnumerateArray())
            if (raster.AtNormalized(sample.GetProperty("x").GetDouble(), sample.GetProperty("z").GetDouble()) != Enum.Parse<NavigationCell>(sample.GetProperty("type").GetString()!, true))
                throw new Exception("TS/C# region raster mismatch: " + sample.GetRawText());
        check(true, "TS/C# 116 spatial samples: resolution, overlap, edges");
        var demo = SceneFiles.CreateEmpty();
        demo.Navigation[12 * demo.Width + 16] = NavigationCell.Swamp;
        var runtime = new WorldRuntime(demo); var before = runtime.Player;
        runtime.Move(1, 0, .1);
        check(Math.Abs(runtime.Player.X - before.X - .22) < 1e-8, "swamp speed applied in actual runtime");
        check(Math.Abs(runtime.TravelStaminaCost - .22 * 1.55) < 1e-8, "travel cost accumulated only on successful movement");
        demo.Navigation[12 * demo.Width + 16] = NavigationCell.Impassable;
        check(SceneValidation.Validate(demo).Any(p => p.Code == "spawn-blocked"), "explicit hard block rejects spawn for player");
        demo.Navigation[12 * demo.Width + 16] = NavigationCell.Walkable;
        demo.Terrain[12 * demo.Width + 16] = TerrainKind.Sea;
        check(WorldRules.CanStand(demo, demo.Spawn), "walkable override permits crossing visual water");
        var fine = SceneFiles.CreateEmpty();
        fine.Regions.Add(new() { Id = "water", Name = "water", Type = NavigationCell.Water, GridSize = 1024, Cells = [new(100, 100)] });
        var precise = new WorldPoint(100.5 / 1024 * fine.Width, 100.5 / 1024 * fine.Depth);
        check(!WorldRules.CanStand(fine, precise), "imported fine water cell blocks at exact source location");
        WorldPainting.PaintNavigation(fine, 100, 100, 1, NavigationCell.Walkable);
        check(WorldRules.CanStand(fine, precise) && fine.NavigationOverrides.Count == 1, "fine brush overrides one source cell without coarse resampling");
        var copy = SceneFiles.Deserialize(SceneFiles.Serialize(fine));
        check(WorldRules.CanStand(copy, precise), "fine navigation survives save/load");
        WorldPainting.PaintNavigation(fine, 100, 100, 1, NavigationCell.Automatic);
        check(!WorldRules.CanStand(fine, precise) && fine.NavigationOverrides.Count == 0 && fine.Regions[0].Cells.Count == 1, "fine eraser reveals preserved imported passability");
        var legacy = JsonNode.Parse(SceneFiles.Serialize(SceneFiles.CreateDemo()))!.AsObject();
        legacy["schemaVersion"] = 1;
        foreach (var field in new[] { "navigation", "surfaceAssets", "regions", "traversalPolicy", "legacyArchive" }) legacy.Remove(field);
        var migrated = SceneFiles.Deserialize(legacy.ToJsonString());
        check(migrated.SchemaVersion == 2 && migrated.Navigation.Length == migrated.Terrain.Length, "v1 scene migrates to separate v2 layers");
        check(JsonNode.DeepEquals(JsonNode.Parse(SceneFiles.Deserialize(SceneFiles.Serialize(imported)).LegacyArchive!.WorldMap.GetRawText()), JsonNode.Parse(imported.LegacyArchive!.WorldMap.GetRawText())), "legacy archive round trip preserves unported fields");
        reject(() => LegacyMapImport.Read("{\"regions\":[{\"id\":\"x\",\"type\":\"lava\",\"cells\":[]}]}", "bad.json"), "unknown legacy region rejected");
        Console.WriteLine("Navigation migration/parity checks passed.");
    }
}
