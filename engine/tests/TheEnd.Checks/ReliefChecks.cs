using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>The height of the land: its file, the four height brushes, light on slopes, slower climbing, and that it changes nothing else.</summary>
public static class ReliefChecks
{
    public static void Run(Action<bool, string> check)
    {
        const double side = 1024;
        TerrainStroke Stroke(string id, string material, double radius, params (double X, double Z)[] points) => TerrainMaterials.Stroke(id, "world-main", material, radius, points.Select(p => new WorldPoint { X = p.X, Z = p.Z }));

        // A hill in the middle of a 64-point map: 200 m at the top, 10 m at the edge.
        var metres = new double[64 * 64];
        for (var y = 0; y < 64; y++) for (var x = 0; x < 64; x++) metres[y * 64 + x] = 10 + 190 * Math.Exp(-(Math.Pow(x - 31.5, 2) + Math.Pow(y - 31.5, 2)) / 120);
        var hill = HeightMap.FromMetres(64, 64, metres);
        var again = HeightMap.FromFile(hill.ToFile());
        check(again.ToGray().SequenceEqual(hill.ToGray()) && hill.ToFile().Length < 64 * 64 * 2 && HeightMap.Grey(-100) == 0 && HeightMap.Grey(3176.75) == ushort.MaxValue,
            "relief: the height map goes to a file and back unchanged, smaller than its points");
        var land = new Relief(hill, [], side, side);
        double top = land.At(side / 2, side / 2), foot = land.At(20, 20);
        check(top is > 185 and < 205 && foot is > 5 and < 20 && Math.Abs(land.At(300.3, 400.7) - land.At(300.31, 400.7)) < .05, $"relief: heights follow the map, smooth between its points (top {top:0} m, foot {foot:0} m)");
        check(new Relief(null, [], side, side).Flat && new Relief(null, [], side, side).At(100, 100) == 0, "relief: a world without a height map is flat, as before");

        // Brushes, in the order they were drawn.
        var flat = new Relief(null, [Stroke("up", "height_raise", 20, (200, 200))], side, side);
        check(Math.Abs(flat.At(200, 200) - 20 * Relief.Push) < .01 && flat.At(215, 200) is > 0 and < 2.4 && flat.At(221, 200) == 0, "relief: the raise brush lifts the middle of the stroke most, nothing beyond its edge");
        var twice = new Relief(null, [Stroke("up", "height_raise", 20, (200, 200)), Stroke("up2", "height_raise", 20, (200, 200)), Stroke("down", "height_lower", 20, (200, 200))], side, side);
        check(Math.Abs(twice.At(200, 200) - 20 * Relief.Push) < .01, "relief: strokes add up, lowering takes back what raising gave");
        var terrace = new Relief(hill, [Stroke("flat", "height_flat", 40, (512, 512), (600, 512))], side, side);
        check(Math.Abs(terrace.At(560, 512) - land.At(512, 512)) < 1 && Math.Abs(terrace.At(600, 512) - land.At(512, 512)) < 2, "relief: the flatten brush makes a terrace at the height where it began");
        var bumpy = new Relief(null, [Stroke("pit", "height_lower", 6, (300, 300)), Stroke("soft", "height_smooth", 30, (300, 300))], side, side);
        check(bumpy.At(300, 300) > new Relief(null, [Stroke("pit", "height_lower", 6, (300, 300))], side, side).At(300, 300) + .2, "relief: the smooth brush fills a sharp pit");

        // Light: the side towards the sun (upper left) brighter, the far side darker, flat land as it was.
        var light = land.Light(0, 0, side, 64);
        float At(int x, int y) => light[y * 64 + x];
        check(At(24, 24) > 1.05f && At(39, 39) < .95f && Math.Abs(At(2, 2) - 1) < .03f && light.All(v => v is > .55f and < 1.35f), $"relief: the slope towards the sun is lit ({At(24, 24):0.00}), the far one in shade ({At(39, 39):0.00}), never black or white");
        var tile = new TerrainTile(4, [.. Enumerable.Repeat(new byte[] { 120, 140, 80, 255 }, 16).SelectMany(c => c)]);
        byte[] Picture(Relief? r) => TerrainRaster.Render([], 0, 0, side, 64, _ => tile, TerrainMaterials.Find("grass"), null, null, r);
        var plain = Picture(null); var lit = Picture(land);
        check(plain.SequenceEqual(Picture(new Relief(null, [], side, side))) && lit[(24 * 64 + 24) * 4 + 1] > plain[(24 * 64 + 24) * 4 + 1] && lit[(39 * 64 + 39) * 4 + 1] < plain[(39 * 64 + 39) * 4 + 1],
            "relief: the ground picture shows the slopes, and is the same as before where the land is flat");

        // A hill in one corner of a big map: far from it nothing is lit or tinted, on it only grass changes its colour, and squares side by side join.
        var corner = new double[256 * 256]; for (var y = 0; y < 256; y++) for (var x = 0; x < 256; x++) corner[y * 256 + x] = 12 * Math.Exp(-(Math.Pow(x - 40, 2) + Math.Pow(y - 40, 2)) / 60);
        var wide = new Relief(HeightMap.FromMetres(256, 256, corner), [], 2048, 2048); byte[] Of(string id, double x, double z, double size) => TerrainRaster.Render([], x, z, size, 64, _ => tile, TerrainMaterials.Find(id), null, null, wide);
        check(wide.FlatIn(1200, 1200, 1500, 1500) && !wide.FlatIn(300, 300, 340, 340) && wide.Dry(1200, 1200, 64, 64) is null && Of("grass", 1200, 1200, 64).SequenceEqual(TerrainRaster.Render([], 1200, 1200, 64, 64, _ => tile, TerrainMaterials.Find("grass"))), "relief: level land far from the hills of the map costs nothing and looks as before");
        var topDry = wide.Dry(292, 292, 64, 64)!; byte[] grass = Of("grass", 292, 292, 64), road = Of("road", 292, 292, 64); var mid = (32 * 64 + 32) * 4;
        check(topDry[32 * 64 + 32] > .5f && grass[mid] * 1.0 / grass[mid + 1] > road[mid] * 1.0 / road[mid + 1] * 1.03 && topDry.All(v => v is >= -1 and <= 1), $"relief: grass dries on a top ({topDry[32 * 64 + 32]:0.00}), a road keeps its colour");
        float[] left = wide.Light(256, 256, 64, 64), right = wide.Light(320, 256, 64, 64), both = wide.Light(288, 256, 64, 64);
        check(Enumerable.Range(0, 64).All(y => Math.Abs(both[y * 64 + 31] - left[y * 64 + 63]) < .004f && Math.Abs(both[y * 64 + 32] - right[y * 64]) < .004f), "relief: the light joins between squares side by side");
        var cliffOn = new Relief(HeightMap.FromMetres(256, 256, corner), [Stroke("c", "height_cliff", 8, (1300, 1300))], 2048, 2048); var cliffAlone = new Relief(null, [Stroke("c", "height_cliff", 8, (1300, 1300))], 2048, 2048);
        check(cliffOn.Light(1284, 1284, 32, 64).Zip(cliffAlone.Light(1284, 1284, 32, 64)).All(p => Math.Abs(p.First - p.Second) < .001f), "relief: a cliff of the brush is lit as sharply with a height map as without one");

        // Walking: up is slower, down a gentle slope is not; the brushes change neither the ground nor where one may walk.
        check(land.Pace(300, 512, 1, 0) < .9 && land.Pace(900, 512, 1, 0) > .95 && land.Pace(724, 512, 1, 0) is > .65 and < .95 && land.Pace(20, 20, 1, 0) > .98, "relief: climbing is slower, a gentle way down is not, a steep one is taken with care");
        var root = Path.Combine(Path.GetTempPath(), "theend-relief-" + Guid.NewGuid().ToString("N"));
        try
        {
            var repo = new ProjectRepository(root); var made = repo.Create(new() { Name = "Relief", Width = side, Depth = side }).Project; var revision = made.Revision;
            var grassy = made with { Spaces = [made.Spaces[0] with { Ground = "grass" }] };
            double Walk(HeightMap? map, double fromX, double toX)
            {
                var game = new GameWorld(grassy, 0, null, null, map);
                game.Input(new() { Type = "moveTo", X = toX, Z = 512 }); for (var t = 0; t < 40; t++) game.Step();
                return Math.Abs(game.State().Actors[0].X - fromX);
            }
            var start = new GameWorld(grassy).State().Actors[0].X;
            var ramp = HeightMap.FromMetres(64, 64, [.. Enumerable.Range(0, 64 * 64).Select(i => i % 64 * 3.0)]); // one in five, rising to the east
            check(Walk(ramp, start, 700) < Walk(null, start, 700) * .85 && Walk(ramp, start, 300) > Walk(null, start, 300) * .95, "relief: the hero goes up a slope slower than over flat land, down it as fast");
            var marked = grassy with { TerrainStrokes = [Stroke("up", "height_raise", 80, (300, 300)), Stroke("down", "height_lower", 80, (700, 700))] };
            var plainWorld = new GameWorld(grassy); var markedWorld = new GameWorld(marked);
            check(Enumerable.Range(0, 50).All(i => markedWorld.IsBlockedTerrain(250 + i * 10, 300 + i * 8) == plainWorld.IsBlockedTerrain(250 + i * 10, 300 + i * 8) && markedWorld.ZoneSpeed(250 + i * 10, 300 + i * 8) == plainWorld.ZoneSpeed(250 + i * 10, 300 + i * 8))
                && SmartBrush.SurfaceAt(marked, 300, 300) == SmartBrush.SurfaceAt(grassy, 300, 300) && new CoverField(marked.TerrainStrokes, null, TerrainMaterials.Find("grass"), null, [], side, side).Empty,
                "relief: height strokes change neither the ground, nor walking rules, nor forests");

            EditResponse Send(string type, params EditOperation[] operations)
            {
                var reply = repo.Apply(new() { ProtocolVersion = 1, CommandId = "c-" + Guid.NewGuid().ToString("N"), ProjectId = made.Id, ExpectedRevision = revision, Type = type, Operations = [.. operations] });
                if (reply.Result.Accepted) revision = reply.Snapshot.Project.Revision; return reply;
            }
            EditOperation Map(string type, string? asset) => new() { Type = type, Name = null, Width = null, Depth = null, AssetId = asset };
            var asset = repo.ImportHeightMap(made.Id, hill); var cover = repo.ImportCoverMap(made.Id, GroundMap.FromColors(4, 4, [.. Enumerable.Repeat(new byte[] { 46, 104, 40, 255 }, 16).SelectMany(c => c)], true));
            var before = PackageSessions.PackageHash(made);
            var put = Send("editor.batch", Map("world.heightMap", asset.Id)).Snapshot.Project;
            check(repo.HeightMapOf(put)!.ToGray().SequenceEqual(hill.ToGray()) && repo.BuildPresentation(made.Id, 0).HeightMapUri == asset.Uri, "relief: the height map goes under the world and to the picture");
            check(!Send("editor.batch", Map("world.heightMap", cover.Id)).Result.Accepted && !Send("editor.batch", Map("world.coverMap", asset.Id)).Result.Accepted, "relief: a map of forests is not a height map, and the other way round");
            var package = new PackageSessions(repo).Publish(made.Id, revision); check(package.Project.Spaces[0].HeightMapAssetId == asset.Id, "relief: the height map goes into the package");
            var removed = Send("editor.batch", Map("world.heightMap", null)).Snapshot.Project; var back = Send("editor.undo").Snapshot.Project;
            check(PackageSessions.PackageHash(removed with { Revision = made.Revision }) == before && repo.HeightMapOf(back) is not null, "relief: taken away it leaves the world as it was, Undo brings it back");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
