using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>The painted ground: each material's rules reach Play, its texture repeats without seams, pieces of the map join, a stroke has a soft edge.</summary>
static class TerrainChecks
{
    public static void Run(Action<bool, string> check)
    {
        // Every material the brush offers is one the schema accepts, and every paint material has a texture even without the pack.
        var schemaMaterials = new[] { "grass", "dirt", "sand", "water", "road", "erase", "swamp", "blocked", "walkable", "danger", "meadow", "steppe", "gravel", "rock", "desert", "snow", "mud", "shallow", "deepwater" };
        check(TerrainMaterials.All.All(m => schemaMaterials.Contains(m.Id)) && TerrainMaterials.All.Select(m => m.Id).Distinct().Count() == TerrainMaterials.All.Count,
            "terrain: every brush material is a schema material, each once");
        var textures = TerrainMaterials.All.Where(m => m.Kind == "paint").ToDictionary(m => m.Id, m => TerrainRaster.Texture(m, _ => null));
        check(textures.Values.All(t => t is not null && t.Rgba.Length == t.Size * t.Size * 4) && TerrainRaster.Texture(TerrainMaterials.Find("blocked")!, _ => null) is null,
            "terrain: without the terrain pack every ground still gets a painted texture; rule brushes get none");
        var snow = textures["snow"]!; var mud = textures["mud"]!;
        check(Mean(snow) > 200 && Mean(mud) < 90, $"terrain: snow is light ({Mean(snow):0}), mud is dark ({Mean(mud):0})");

        // A pack tile with a hard seam at its border is made seamless: the wrap-around jump is no bigger than an inner step.
        var size = 64; var raw = new byte[size * size * 4];
        for (var y = 0; y < size; y++) for (var x = 0; x < size; x++) { var o = (y * size + x) * 4; raw[o] = (byte)(x * 4); raw[o + 1] = (byte)(y * 4); raw[o + 2] = 90; raw[o + 3] = 255; }
        var seam = TerrainRaster.Seamless(new(size, raw));
        int Jump(TerrainTile t, int x0, int x1, int y) => Math.Abs(t.Rgba[(y * t.Size + x0) * 4] - t.Rgba[(y * t.Size + x1) * 4]);
        var wrapBefore = Jump(new(size, raw), size - 1, 0, 10); var wrapAfter = Jump(seam, seam.Size - 1, 0, 10);
        check(wrapBefore > 200 && wrapAfter <= 12, $"terrain: a tile's seam is hidden (jump at the wrap {wrapBefore} → {wrapAfter})");
        var shrunk = TerrainRaster.Shrink(new(size, raw), 16);
        check(shrunk.Size == 16 && Math.Abs(shrunk.Rgba[0] - 6) <= 1, "terrain: a big tile is averaged down to the size it is drawn at");

        // Sharpness: a one-pixel checker drawn at its own detail comes out as it is, not averaged with its neighbours.
        var checker = new byte[64 * 64 * 4];
        for (var i = 0; i < 64 * 64; i++) { var v = (byte)((i % 64 + i / 64) % 2 * 200 + 20); checker[i * 4] = checker[i * 4 + 1] = checker[i * 4 + 2] = v; checker[i * 4 + 3] = 255; }
        var fine = TerrainRaster.Render([TerrainMaterials.Stroke("sharp", "world-main", "grass", 20, [new WorldPoint { X = 2, Z = 2 }])], 0, 0, 4, 64, _ => new(64, checker));
        check(Math.Abs(fine[0] - fine[4]) > 150, $"terrain: the ground keeps the tile's sharpness (neighbour pixels {fine[0]} and {fine[4]})");
        check(TerrainRaster.DetailFor(5) == 16 && TerrainRaster.DetailFor(40) == 64 && TerrainRaster.DetailFor(60) == 64 && TerrainRaster.DetailFor(500) == 128
            && TerrainRaster.Details.All(d => TerrainRaster.ChunkMeters(d) * d == TerrainRaster.ChunkPixels), "terrain: close up the ground is baked at least as fine as the screen shows it");
        var halfEdge = TerrainRaster.Half([200, 100, 50, 255, 0, 0, 0, 0, 200, 100, 50, 255, 0, 0, 0, 0], 2);
        check(halfEdge[0] == 200 && halfEdge[3] == 127, "terrain: the far view does not darken the edge of the ground");

        // Chunks: the same strokes give the same pixels, and a stroke crossing a chunk border continues on the next one.
        TerrainStroke Stroke(string id, string material, double radius, params (double X, double Z)[] points) =>
            TerrainMaterials.Stroke(id, "world-main", material, radius, points.Select(p => new WorldPoint { X = p.X, Z = p.Z }));
        var river = Stroke("river", "water", 3, (10, 16), (54, 16));
        var strokes = new List<TerrainStroke> { Stroke("meadow", "grass", 10, (16, 16), (48, 16)), river, Stroke("pass", "walkable", 2, (20, 16)) };
        TerrainTile? Of(string id) => textures.GetValueOrDefault(id);
        var left = TerrainRaster.Render(strokes, 0, 0, 32, 128, Of); var again = TerrainRaster.Render(strokes, 0, 0, 32, 128, Of);
        var right = TerrainRaster.Render(strokes, 32, 0, 32, 128, Of);
        check(left.SequenceEqual(again), "terrain: baking is deterministic");
        var row = 64; // z = 16 m, the river's middle
        int Pixel(byte[] p, int x, int y, int c) => p[(y * 128 + x) * 4 + c];
        var borderStep = Math.Abs(Pixel(left, 127, row, 2) - Pixel(right, 0, row, 2));
        check(Pixel(left, 127, row, 3) == 255 && Pixel(right, 0, row, 3) == 255 && borderStep < 40, $"terrain: water crosses the chunk border without a cut (step {borderStep})");
        check(Pixel(left, 64, row, 2) > Pixel(left, 64, 20, 2) + 30, "terrain: the river is bluer than the meadow around it");
        var alphaEdge = Enumerable.Range(0, 128).Select(y => Pixel(TerrainRaster.Render([Stroke("solo", "sand", 4, (16, 16))], 0, 0, 32, 128, Of), 64, y, 3)).ToArray();
        check(alphaEdge.Any(a => a is > 0 and < 255) && alphaEdge[0] == 0 && alphaEdge[64] == 255, "terrain: a stroke has a soft edge, empty ground stays transparent");
        var masked = TerrainRaster.Render([Stroke("only-rule", "blocked", 4, (16, 16))], 0, 0, 32, 64, Of);
        check(masked.All(b => b == 0), "terrain: a rule brush draws nothing into the ground picture");
        var erased = TerrainRaster.Render([Stroke("sand", "sand", 6, (16, 16)), Stroke("cut", "erase", 3, (16, 16))], 0, 0, 32, 128, Of);
        check(Pixel(erased, 64, 64, 3) == 0 && Pixel(erased, 64, 64 - 4 * 5, 3) == 255, "terrain: the eraser cuts the ground under it and leaves the rest");
        // A map painted over many times and then erased: nothing comes back, at any detail, and hidden strokes cost nothing.
        var busy = Enumerable.Range(0, 200).Select(i => Stroke("busy" + i, i % 2 == 0 ? "grass" : "dirt", 12, Enumerable.Range(0, 40).Select(k => (k * .8, 4.0 + i % 24)).ToArray())).ToList();
        busy.Add(Stroke("clean", "erase", 30, (4, 4), (12, 12)));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        check(TerrainRaster.Details.All(d => TerrainRaster.Render(busy, 0, 0, Math.Min(16, TerrainRaster.ChunkMeters(d)), 512, Of).All(v => v == 0)), "terrain: erased ground stays erased from afar and close up");
        check(clock.ElapsedMilliseconds < 2000, $"terrain: 200 hidden strokes do not slow the picture ({clock.ElapsedMilliseconds} ms for {TerrainRaster.Details.Count} squares)");
        check(TerrainRaster.Key(TerrainRaster.Touching(strokes, 0, 0, 32), 1) != TerrainRaster.Key(TerrainRaster.Touching([.. strokes, Stroke("more", "snow", 2, (5, 5))], 0, 0, 32), 1)
            && TerrainRaster.Touching(strokes, 64, 64, 32).Count == 0, "terrain: a chunk is baked again only when a stroke reaching it changes");

        // Rules in Play: the brush writes passability and speed into the stroke, the game reads them.
        var strike = new AttackProfile { Damage = 1, Range = 1, ArcDegrees = 90, WindupMs = 50, ActiveMs = 50, RecoveryMs = 50 };
        var project = new ProjectDocument
        {
            SchemaVersion = 1, Id = "p-terrain-materials", Name = "Terrain", Revision = 1,
            Spaces = [new() { Id = "world-main", Width = 64, Depth = 64, ChunkSize = 32, ReferenceAssetId = null }],
            Chunks = [new() { Id = "chunk-0-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
            Characters = [new() { Id = "hero", Name = "Герой", Role = "player", MaxHp = 40, Armor = 0, MoveSpeed = 4, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = strike }],
            TerrainStrokes = [Stroke("sea", "deepwater", 3, (10, 10)), Stroke("snow", "snow", 3, (30, 10)), Stroke("mud", "mud", 3, (50, 10)), Stroke("shallow", "shallow", 3, (10, 40)), Stroke("road", "road", 3, (30, 40))],
            Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
            Placements = [new() { Id = "spawn", AssetId = "a", SpaceId = "world-main", X = 50, Z = 50, Width = 1, Height = 1, Rotation = 0, Kind = "spawn" }]
        };
        var world = new GameWorld(project);
        check(world.IsBlockedTerrain(10, 10) && !world.IsBlockedTerrain(30, 10) && !world.IsBlockedTerrain(10, 40), "terrain: deep water stops the hero; snow and shallows do not");
        check(Math.Abs(world.ZoneSpeed(30, 10) - .8) < 1e-9 && Math.Abs(world.ZoneSpeed(50, 10) - .7) < 1e-9 && Math.Abs(world.ZoneSpeed(10, 40) - .6) < 1e-9 && Math.Abs(world.ZoneSpeed(30, 40) - 1.25) < 1e-9,
            "terrain: snow, mud and shallows slow the hero down, a road speeds the hero up");
    }

    private static double Mean(TerrainTile tile)
    {
        double sum = 0; for (var i = 0; i < tile.Rgba.Length; i += 4) sum += (tile.Rgba[i] + tile.Rgba[i + 1] + tile.Rgba[i + 2]) / 3.0;
        return sum / (tile.Rgba.Length / 4);
    }
}
