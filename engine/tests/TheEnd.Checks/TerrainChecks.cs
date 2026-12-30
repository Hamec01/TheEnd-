using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>The painted ground: each material's rules reach Play, its texture repeats without seams, pieces of the map join, a stroke has a soft edge.</summary>
static class TerrainChecks
{
    public static void Run(Action<bool, string> check)
    {
        // Every material the brush offers is one the schema accepts, and every paint material has a texture even without the pack.
        TerrainStroke Rule(string material, double radius, params double[] xs) => TerrainMaterials.Stroke("s" + material + radius + xs[0], "world-main", material, radius, [.. xs.Select(x => new WorldPoint { X = x, Z = 50 })]);
        double Area(params TerrainStroke[] all) => TerrainMasks.Shown(all).Sum(m => m.Width * m.Depth); var passage = Rule("walkable", 2, 50); var alone = Area(passage);
        check(Math.Abs(alone - Math.PI * 4) < .4 && Area(passage, Rule("erase", 3, 50)) == 0 && Area(passage, Rule("steppe", 3, 50)) == 0 && Area(Rule("grass", 3, 50), passage) == alone
            && Area(passage, Rule("erase", 2, 52)) is var part && part > 1 && part < alone - 1 && Area(passage, Rule("forest_leaf", 3, 50)) == alone, "terrain: an erased or overpainted rule is shown no more, half erased by half");
        var schemaMaterials = new[] { "grass", "dirt", "sand", "water", "road", "erase", "swamp", "field", "blocked", "walkable", "danger", "meadow", "steppe", "gravel", "rock", "desert", "redstone", "ashstone", "rocksand", "redclay", "bonesand", "duskdesert", "saltflat", "basalt", "ash", "lava", "mist", "pass", "stairs", "ramp", "ramp_left", "ramp_right", "snow", "mud", "shallow", "deepwater", "height_raise", "height_lower", "height_flat", "height_smooth", "height_cliff", "height_cliff_high" };
        check(TerrainMaterials.All.Where(m => !m.IsCover).All(m => schemaMaterials.Contains(m.Id)) && TerrainMaterials.All.Select(m => m.Id).Distinct().Count() == TerrainMaterials.All.Count,
            "terrain: every brush material is a schema material, each once");
        check(TerrainMaterials.OwnTiles.Count() == 31 && TerrainMaterials.OwnTiles.All(o => File.Exists(o.File)), "terrain: the grounds of Tel'faren are shipped with the game");
        // Finished squares on disk: the same picture comes back, a damaged file does not, and the name changes with everything painted.
        var shelf = Path.Combine(Path.GetTempPath(), "theend-squares-" + Guid.NewGuid().ToString("N")); var store = new MapSquareStore(shelf, 3000); var picture = Enumerable.Range(0, 1000).Select(i => (byte)(i * 7)).ToArray(); var one1 = MapSquareStore.NameOf("one");
        store.Write(one1, true, [picture, [1, 2]]); var shelved = store.Read(one1); var kept1 = shelved is { Alpha: true } b1 && b1.Pictures.Count == 2 && b1.Pictures[0].SequenceEqual(picture) && b1.Pictures[1].SequenceEqual(new byte[] { 1, 2 }) && store.Read(MapSquareStore.NameOf("two")) is null;
        var onDisk = Directory.GetFiles(shelf, "*.sq", SearchOption.AllDirectories).Single(); var spoilt = File.ReadAllBytes(onDisk); spoilt[500] ^= 1; File.WriteAllBytes(onDisk, spoilt); var refused = store.Read(one1) is null; File.WriteAllBytes(onDisk, spoilt[..40]); refused &= store.Read(one1) is null;
        for (var i = 0; i < 5; i++) { store.Write(MapSquareStore.NameOf("n" + i), false, [picture]); File.SetLastWriteTimeUtc(Path.Combine(shelf, MapSquareStore.NameOf("n" + i)[..2], MapSquareStore.NameOf("n" + i) + ".sq"), DateTime.UtcNow.AddDays(i - 9)); }
        store.Trim(); var left1 = Enumerable.Range(0, 5).Where(i => store.Read(MapSquareStore.NameOf("n" + i)) is not null).ToList(); Directory.Delete(shelf, true);
        check(kept1 && refused && left1.Count is > 0 and < 5 && left1.Contains(4) && !left1.Contains(0), $"squares: kept on disk as painted, a damaged one is painted again, the oldest are thrown away (left {string.Join(",", left1)})");
        TerrainStroke Line(string id, double radius, double x) => Stroke(id, "sand", radius, (x, 5));
        check(TerrainRaster.Key([Line("s", 3, 5)], "a") == TerrainRaster.Key([Line("s", 3, 5)], "a") && new[] { TerrainRaster.Key([Line("s", 3, 5)], "a"), TerrainRaster.Key([Line("s", 3, 6)], "a"), TerrainRaster.Key([Line("s", 4, 5)], "a"), TerrainRaster.Key([Line("s", 3, 5)], "b"), TerrainRaster.Key([Line("s", 3, 5)], "a", "g") }.Distinct().Count() == 5,
            "squares: moving a stroke by a metre gives another name, the same stroke always the same one");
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
        check(TerrainRaster.DetailFor(5) == 8 && TerrainRaster.DetailFor(40) == 64 && TerrainRaster.DetailFor(60) == 64 && TerrainRaster.DetailFor(500) == 128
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
        check(TerrainRaster.Key(TerrainRaster.Touching(strokes, 0, 0, 32), "a") != TerrainRaster.Key(TerrainRaster.Touching([.. strokes, Stroke("more", "snow", 2, (5, 5))], 0, 0, 32), "a")
            && TerrainRaster.Touching(strokes, 64, 64, 32).Count == 0, "terrain: a chunk is baked again only when a stroke reaching it changes");

        // A whole continent under the land: the sea. Land hides it, the eraser brings it back, and the game agrees with the picture.
        var sea = TerrainMaterials.Find("deepwater")!;
        var isle = new List<TerrainStroke> { Stroke("isle", "grass", 5, (16, 16)), Stroke("bay", "erase", 2, (16, 16)) };
        var overSea = TerrainRaster.Render(isle, 0, 0, 32, 128, Of, sea);
        check(Enumerable.Range(0, 128 * 128).All(i => overSea[i * 4 + 3] == 255) && Pixel(overSea, 2, 2, 2) > Pixel(overSea, 2, 2, 0) + 40 && Pixel(overSea, 64, 64, 2) > Pixel(overSea, 64, 64, 0) + 40
            && Pixel(overSea, 64, 64 + 14, 1) > Pixel(overSea, 64, 64 + 14, 2), "terrain: the sea lies under the whole map, land covers it, the eraser brings it back");
        var blank = TerrainRaster.Render([], 64, 64, 32, 64, Of, sea, new byte[64 * 64 * 4]);
        check(blank.SequenceEqual(TerrainRaster.Render([], 64, 64, 32, 64, Of, sea)) && blank[3] == 255, "terrain: open sea needs no stroke at all; a reused buffer gives the same picture");

        // Big brushes: a shore with bays, the same in the picture and in the rules.
        var continent = new ProjectDocument
        {
            SchemaVersion = 1, Id = "p-continent", Name = "Continent", Revision = 1,
            Spaces = [new() { Id = "world-main", Width = 8192, Depth = 8192, ChunkSize = 64, ReferenceAssetId = null, Ground = "deepwater" }],
            Chunks = [new() { Id = "chunk-0-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
            Characters = [new() { Id = "hero", Name = "Герой", Role = "player", MaxHp = 40, Armor = 0, MoveSpeed = 4, AggroRadius = 0, RewardGold = 0, RewardXp = 0,
                Attack = new() { Damage = 1, Range = 1, ArcDegrees = 90, WindupMs = 50, ActiveMs = 50, RecoveryMs = 50 } }],
            TerrainStrokes = [Stroke("land", "grass", 400, (2000, 2000), (3000, 2200)), Stroke("lake", "erase", 20, (2500, 2100))],
            Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
            Placements = [new() { Id = "spawn", AssetId = "a", SpaceId = "world-main", X = 2000, Z = 2000, Width = 1, Height = 1, Rotation = 0, Kind = "spawn" }]
        };
        var land = new GameWorld(continent);
        check(land.IsBlockedTerrain(100, 100) && !land.IsBlockedTerrain(2000, 2000) && land.IsBlockedTerrain(2500, 2100) && TheEnd.Runtime.Foundation.SmartBrush.SurfaceAt(continent, 100, 100) == "deepwater",
            "terrain: the hero walks on the land and not on the sea, nor on a lake cut by the eraser");
        var agree = 0; var shore = 0; var wander = new List<double>();
        for (var step = 0; step < 360; step++)
        {
            var angle = step * Math.PI / 360 + Math.PI / 2; var edge = 400 + TerrainRaster.Coast(400, 2000 + Math.Cos(angle) * 400, 2000 + Math.Sin(angle) * 400); wander.Add(edge);
            foreach (var off in new[] { -12.0, 12.0 })
            {
                // Two points, one each side of the shore: ask the picture and the rules.
                double px = 2000 + Math.Cos(angle) * (400 + off * 8), pz = 2000 + Math.Sin(angle) * (400 + off * 8); shore++;
                var one = TerrainRaster.Render(TerrainRaster.Touching(continent.TerrainStrokes, px, pz, 1), px - .5, pz - .5, 1, 8, Of);
                if (one[(4 * 8 + 4) * 4 + 3] < 128 == land.IsBlockedTerrain(px, pz)) agree++;
            }
        }
        check(wander.Max() - wander.Min() > 40 && agree >= shore - 8, $"terrain: the shore of a big brush has bays ({wander.Max() - wander.Min():0} m) and the hero stops where the water is drawn ({agree} of {shore})");

        // Cost: the map of a continent keeps a bounded number of squares, and packed squares are small and look the same.
        check(TerrainRaster.WholeMapDetail(256, 256) == 16 && Math.Pow(Math.Ceiling(100_000 / TerrainRaster.ChunkMeters(TerrainRaster.WholeMapDetail(100_000, 100_000))), 2) <= 64,
            "terrain: the rough whole map is at most 64 pictures for a village and for 100 × 100 km");
        double Error(byte[] one, byte[] two) { double sum = 0; var n = 0; for (var i = 0; i < one.Length; i += 4) { if (one[i + 3] == 0) continue; for (var c = 0; c < 3; c++) { double d = one[i + c] - two[i + c]; sum += d * d; n++; } } return Math.Sqrt(sum / Math.Max(1, n)); }
        var solid = TextureBlocks.Pack(overSea, 128, false); var ragged = TextureBlocks.Pack(left, 128, true); var back = TextureBlocks.Unpack(ragged, 128, true);
        check(solid.Length * 8 == overSea.Length && ragged.Length * 4 == left.Length && TextureBlocks.Opaque(overSea) && !TextureBlocks.Opaque(left),
            "terrain: a packed square takes an eighth of the memory, a quarter with transparent edges");
        check(Error(overSea, TextureBlocks.Unpack(solid, 128, false)) < 8 && Enumerable.Range(0, 128 * 128).All(i => Math.Abs(left[i * 4 + 3] - back[i * 4 + 3]) <= 20),
            $"terrain: packing is not seen (average difference {Error(overSea, TextureBlocks.Unpack(solid, 128, false)):0.0} of 255)");

        // The path keeps its shape with fewer points.
        var curve = Enumerable.Range(0, 400).Select(i => new WorldPoint { X = i * .25, Z = 20 + Math.Sin(i * .03) * 12 }).ToList();
        var thin = TerrainMaterials.Thin(curve, .06);
        double Off(WorldPoint p) => Enumerable.Range(1, thin.Count - 1).Min(i =>
        {
            double ax = thin[i - 1].X, az = thin[i - 1].Z, dx = thin[i].X - ax, dz = thin[i].Z - az; var t = Math.Clamp(((p.X - ax) * dx + (p.Z - az) * dz) / (dx * dx + dz * dz), 0, 1);
            return Math.Sqrt(Math.Pow(ax + dx * t - p.X, 2) + Math.Pow(az + dz * t - p.Z, 2));
        });
        check(thin.Count < 60 && curve.Max(Off) < .08 && thin[0] == curve[0], $"terrain: a brush path keeps its shape with {thin.Count} points of 400 ({curve.Max(Off) * 100:0} cm off at most)");

        // Fifty steps of Undo keep one copy of the land, in memory, after reopening and on disk.
        var landRoot = Path.Combine(Path.GetTempPath(), "theend-terrain-" + Guid.NewGuid().ToString("N"));
        try
        {
            EditOperation Op(string type) => new() { Type = type, Name = null, Width = null, Depth = null, AssetId = null };
            var repo = new TheEnd.Runtime.Foundation.ProjectRepository(landRoot); var open = repo.Create(new() { Name = "Land", Width = 4096, Depth = 4096 }).Project; var id = open.Id; var revision = open.Revision;
            EditResponse Send(string type, params EditOperation[] operations)
            {
                var reply = repo.Apply(new() { ProtocolVersion = 1, CommandId = "c-" + Guid.NewGuid().ToString("N"), ProjectId = id, ExpectedRevision = revision, Type = type, Operations = [.. operations] });
                if (reply.Result.Accepted) revision = reply.Snapshot.Project.Revision; return reply;
            }
            Send("editor.batch", Op("world.ground") with { Ground = "deepwater" });
            for (var i = 0; i < 70; i++) Send("editor.batch", Op("terrain.paint") with { TerrainStroke = Stroke("s" + i, "grass", 5, (i * 10, 50), (i * 10, 90)) });
            var files = Directory.GetFiles(Path.Combine(repo.DirectoryFor(id), "history")).Length;
            repo = new(landRoot); var reopened = repo.Open(id).Project;
            check(files == 50 && reopened.Spaces[0].Ground == "deepwater" && reopened.TerrainStrokes.Count == 70, $"terrain: the disk keeps only the steps Undo can reach ({files}), and the sea is saved with the map");
            var undone = 0; while (undone < 60 && Send("editor.undo").Result.Accepted) undone++;
            var back20 = repo.Open(id).Project.TerrainStrokes.Count; var redone = 0; while (redone < 60 && Send("editor.redo").Result.Accepted) redone++;
            check(undone == 50 && back20 == 20 && redone == 50 && repo.Open(id).Project.TerrainStrokes.Count == 70 && ReferenceEquals(repo.Open(id).Project.TerrainStrokes[3], repo.Open(id).Project.TerrainStrokes[3]),
                "terrain: all 50 steps go back and forth after reopening, and the land is shared, not copied");
            check(!Send("editor.batch", Op("world.ground") with { Ground = "lava" }).Result.Accepted, "terrain: an unknown ground for the whole map is refused");
        }
        catch (InvalidDataException e) when (e.Message.Contains("ground")) { check(true, "terrain: an unknown ground for the whole map is refused"); }
        finally { if (Directory.Exists(landRoot)) Directory.Delete(landRoot, true); }

        // A drawn map of the land: an island in the sea with a lake and a desert, a point of the map is 8 m wide.
        const int side = 64; const double landSide = 512; var colors = new byte[side * side * 4];
        for (var y = 0; y < side; y++)
            for (var x = 0; x < side; x++)
            {
                double ToCenter(double cx, double cy) => Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                var c = TerrainMaterials.Find(ToCenter(32, 32) > 24 ? "deepwater" : ToCenter(26, 30) < 6 ? "water" : x > 36 ? "desert" : "grass")!.Base;
                var i = (y * side + x) * 4; (colors[i], colors[i + 1], colors[i + 2], colors[i + 3]) = (c.R, c.G, c.B, 255);
            }
        var map = GroundMap.FromColors(side, side, colors); var copy = GroundMap.FromFile(map.ToFile()); var layer = copy.Over(landSide, landSide);
        check(copy.ToColors().SequenceEqual(colors) && copy.ToFile().SequenceEqual(map.ToFile()) && map.ToFile().Length < 1000, $"land map: a picture goes to a file and back unchanged ({map.ToFile().Length} bytes)");
        check(layer.At(5, 5).Id == "deepwater" && layer.At(208, 240).Id == "water" && layer.At(208, 400).Id == "grass" && layer.At(400, 256).Id == "desert", "land map: every place has the ground of its colour");
        var broken = map.ToFile()[..^20]; var refusedMap = false; try { GroundMap.FromFile(broken); } catch (InvalidDataException) { refusedMap = true; }
        check(refusedMap, "land map: a broken file is refused");
        // The whole width in squares of two details: no seams, nothing empty; strokes lie over the map, the eraser brings it back.
        var painted = new List<TerrainStroke> { Stroke("patch", "snow", 12, (208, 400)), Stroke("hole", "erase", 4, (208, 400)) };
        var one512 = TerrainRaster.Render(painted, 0, 0, landSide, 512, Of, null, null, layer); var quarter = TerrainRaster.Render(painted, 128, 256, 256, 256, Of, null, null, layer);
        check(Enumerable.Range(0, 512 * 512).All(i => one512[i * 4 + 3] == 255) && Enumerable.Range(0, 256).All(y => Enumerable.Range(0, 256).All(x => Math.Abs(one512[((y + 256) * 512 + x + 128) * 4 + 1] - quarter[(y * 256 + x) * 4 + 1]) <= 1)),
            "land map: the ground covers the world without gaps and joins between squares");
        int At512(int x, int y, int channel) => one512[(y * 512 + x) * 4 + channel];
        check(At512(208, 408, 2) > 200 && At512(208, 400, 2) < 150 && At512(208, 400, 1) > At512(208, 400, 2), "land map: a stroke lies over the map, the eraser brings the map back");
        var mapped = continent with { Spaces = [continent.Spaces[0] with { Ground = null, Width = landSide, Depth = landSide }], TerrainStrokes = painted, Placements = [continent.Placements[0] with { X = 208, Z = 330 }] };
        var walked = new GameWorld(mapped, 0, copy); int same = 0, asked = 0, shorePoints = 0;
        for (var z = 4.5; z < landSide; z += 3) for (var x = 4.5; x < landSide; x += 3)
        {
            if (Math.Abs(x - 208) < 14 && Math.Abs(z - 400) < 14) continue;
            var i = ((int)z * 512 + (int)x) * 4; asked++; var wet = one512[i + 2] > one512[i] + 25; if (layer.At(x, z).Water != layer.At(x + 6, z).Water) shorePoints++;
            if (wet == walked.IsBlockedTerrain(x, z)) same++;
        }
        check(shorePoints > 150 && same >= asked * .995, $"land map: the hero stops where the water is drawn ({same} of {asked} points, {shorePoints} at a shore)");
        check(walked.ZoneSpeed(400, 256) == .85 && walked.ZoneSpeed(208, 330) == 1 && !new GameWorld(mapped).IsBlockedTerrain(5, 5), "land map: the desert slows as a desert stroke does; without the map the world is bare");
        // The edge is round, not a staircase: along the round coast the distance to the centre stays near the drawn radius.
        var radii = Enumerable.Range(0, 180).Select(a => { var r = 150.0; while (layer.At(256 + Math.Cos(a * Math.PI / 90) * r, 256 + Math.Sin(a * Math.PI / 90) * r).Id != "deepwater") r += .5; return r; }).ToList();
        check(radii.Min() > 24 * 8 - 12 && radii.Max() < 24 * 8 + 14, $"land map: the coast keeps its place to about one point of the map ({radii.Min():0}…{radii.Max():0} m of 192)");
        var mapRoot = Path.Combine(Path.GetTempPath(), "theend-land-" + Guid.NewGuid().ToString("N"));
        try
        {
            var repo = new TheEnd.Runtime.Foundation.ProjectRepository(mapRoot); var made = repo.Create(new() { Name = "Land", Width = landSide, Depth = landSide }).Project; var revision = made.Revision;
            EditResponse Send(string type, params EditOperation[] operations)
            {
                var reply = repo.Apply(new() { ProtocolVersion = 1, CommandId = "c-" + Guid.NewGuid().ToString("N"), ProjectId = made.Id, ExpectedRevision = revision, Type = type, Operations = [.. operations] });
                if (reply.Result.Accepted) revision = reply.Snapshot.Project.Revision; return reply;
            }
            EditOperation Land(string? asset) => new() { Type = "world.groundMap", Name = null, Width = null, Depth = null, AssetId = asset };
            var before = TheEnd.Runtime.Foundation.PackageSessions.PackageHash(made); var asset = repo.ImportGroundMap(made.Id, map);
            var put = Send("editor.batch", Land(asset.Id)).Snapshot.Project; var sessions = new TheEnd.Runtime.Foundation.PackageSessions(repo);
            check(repo.GroundMapOf(put) is { } own && ReferenceEquals(own, repo.GroundMapOf(put)) && own.Width == side && repo.BuildPresentation(made.Id, 0).GroundMapUri == asset.Uri, "land map: kept with the project, one copy in memory");
            var removed = Send("editor.batch", Land(null)).Snapshot.Project; var hashAfter = TheEnd.Runtime.Foundation.PackageSessions.PackageHash(removed with { Revision = made.Revision });
            var undoneMap = Send("editor.undo").Snapshot.Project;
            check(removed.Assets.Count == 0 && hashAfter == before && repo.GroundMapOf(undoneMap) is not null, "land map: taken away it leaves nothing in the world, Undo brings it back");
            var package = sessions.Publish(made.Id, revision); var play = sessions.Play(package.Id);
            check(package.Project.Spaces[0].GroundMapAssetId == asset.Id && play.Package.Id == package.Id, "land map: goes into the package and opens in Play");
            check(!Send("editor.batch", Land("ground-missing")).Result.Accepted, "land map: an unknown file is refused");
        }
        finally { if (Directory.Exists(mapRoot)) Directory.Delete(mapRoot, true); }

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
