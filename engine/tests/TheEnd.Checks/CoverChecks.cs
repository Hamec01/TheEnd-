using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>Forests and mountains painted as areas: same trees every time, nothing in water, on roads or at houses, the game stops where they stand.</summary>
public static class CoverChecks
{
    public static void Run(Action<bool, string> check)
    {
        check(TerrainMaterials.All.Where(m => m.IsCover && m.Id != TerrainCovers.None).All(m => TerrainCovers.Rows.ContainsKey(m.Id)) && TerrainCovers.Rows.Keys.All(k => TerrainMaterials.Find(k)?.IsCover == true), "covers: every forest and mountain brush knows what grows there");
        const double side = 1024;
        TerrainStroke Stroke(string id, string material, double radius, params (double X, double Z)[] points) => new() { Id = id, SpaceId = "world-main", Material = material, Radius = radius, Points = [.. points.Select(p => new WorldPoint { X = p.X, Z = p.Z })] };
        var strokes = new List<TerrainStroke> { Stroke("f", "forest_pine", 150, (300, 300)), Stroke("m", "mount_rock", 120, (760, 700)), Stroke("r", "water", 15, (200, 300), (400, 300)), Stroke("w", "road", 4, (300, 160), (300, 440)), Stroke("c", "cover_erase", 20, (360, 360)) };
        var house = new CoverClearing(250, 250, 12);
        CoverField Field(IReadOnlyList<TerrainStroke> s, params CoverClearing[] free) => new(s, null, TerrainMaterials.Find("grass"), null, free, side, side);
        var field = Field(strokes, house); var all = field.Items(0, 0, side, side); var trees = all.Where(i => !i.Plant.Mountain).ToList(); var mountains = all.Where(i => i.Plant.Mountain).ToList();
        check(trees.Count > 2000 && mountains.Count > 20 && all.SequenceEqual(Field(strokes, house).Items(0, 0, side, side)), $"covers: an area fills with things, the same every time ({trees.Count} trees, {mountains.Count} mountains)");
        var parts = new List<CoverItem>(); for (var z = 0; z < side; z += 100) for (var x = 0; x < side; x += 100) parts.AddRange(Field(strokes, house).Items(x, z, x + 100, z + 100));
        check(parts.Count == all.Count && parts.ToHashSet().SetEquals(all), "covers: seen part by part it is the same forest, nothing twice, nothing lost");
        check(trees.All(t => Math.Abs(t.Z - 300) >= 15 || t.X is < 200 or > 400) && trees.All(t => Math.Abs(t.X - 300) >= 4 || t.Z is < 160 or > 440), "covers: nothing grows in the river or on the road");
        check(trees.All(t => Math.Sqrt(Math.Pow(t.X - 250, 2) + Math.Pow(t.Z - 250, 2)) >= 12) && trees.All(t => Math.Sqrt(Math.Pow(t.X - 360, 2) + Math.Pow(t.Z - 360, 2)) >= 18), "covers: nothing grows at a house or where the brush cleared");
        check(!new CoverField([], null, null, null, [], side, side).Items(0, 0, side, side).Any() && new CoverField([], null, null, null, [], side, side).Empty, "covers: a world without forests pays nothing");

        // Baked from afar: neighbouring squares join, and the picture is asked only for what is there.
        var dot = new byte[64 * 64 * 4]; for (var i = 0; i < dot.Length; i += 4) { dot[i] = 10; dot[i + 1] = 200; dot[i + 2] = 30; dot[i + 3] = 255; }
        var picture = CoverPicture.Make(dot, 64, 64, 64);
        byte[] Bake(double x, double z, double size, int pixels) { var p = new byte[pixels * pixels * 4]; CoverRaster.Draw(p, x, z, size, pixels, field, _ => picture); return p; }
        foreach (var detail in new[] { .25, .5, 1.0, 2.0 })
        {
            var n = (int)(512 * detail); var whole = Bake(0, 0, 512, n); var part = Bake(256, 256, 256, n / 2); var wrong = 0;
            for (var y = 0; y < n / 2; y++) for (var x = 0; x < n / 2; x++) if (Math.Abs(whole[((y + n / 2) * n + x + n / 2) * 4 + 3] - part[(y * n / 2 + x) * 4 + 3]) > 2) wrong++;
            check(wrong == 0 && whole.Where((_, i) => i % 4 == 3).Count(a => a > 0) > n * n / 20, $"covers: baked squares join without a seam at {detail} px/m ({wrong} points differ)");
        }

        var root = Path.Combine(Path.GetTempPath(), "theend-cover-" + Guid.NewGuid().ToString("N"));
        try
        {
            var repo = new ProjectRepository(root); var made = repo.Create(new() { Name = "Cover", Width = side, Depth = side }).Project; var revision = made.Revision;
            var world = new GameWorld(made with { Spaces = [made.Spaces[0] with { Ground = "grass" }], TerrainStrokes = strokes });
            var free = Field(strokes, [.. CoverField.Clearings(made)]); var things = free.Items(0, 0, side, side); var solid = things.Where(i => i.Footprint is not null).ToList();
            check(solid.Count > 1000 && solid.All(i => !world.CanStand(i.X, i.Z - .05)), $"covers: the hero does not walk through a trunk or a mountain ({solid.Count})");
            int open = 0, asked = 0; for (var z = 170.0; z < 430; z += 2.3) for (var x = 170.0; x < 430; x += 2.3) { if (Math.Abs(z - 300) < 18) continue; asked++; if (world.CanStand(x, z)) open++; }
            check(open > asked * .6 && world.CanStand(300, 200) && world.CanStand(900, 100), $"covers: a forest can be walked between the trunks ({open * 100 / asked}% open)");

            EditResponse Send(string type, params EditOperation[] operations)
            {
                var reply = repo.Apply(new() { ProtocolVersion = 1, CommandId = "c-" + Guid.NewGuid().ToString("N"), ProjectId = made.Id, ExpectedRevision = revision, Type = type, Operations = [.. operations] });
                if (reply.Result.Accepted) revision = reply.Snapshot.Project.Revision; return reply;
            }
            EditOperation Map(string type, string? asset) => new() { Type = type, Name = null, Width = null, Depth = null, AssetId = asset };
            var colors = new byte[64 * 64 * 4];
            for (var i = 0; i < 64 * 64; i++) { var c = TerrainMaterials.Find(i % 64 < 20 ? "forest_leaf" : i % 64 > 50 ? "mount_snow" : TerrainCovers.None)!.Base; (colors[i * 4], colors[i * 4 + 1], colors[i * 4 + 2], colors[i * 4 + 3]) = (c.R, c.G, c.B, 255); }
            var drawn = GroundMap.FromColors(64, 64, colors, true); var asset = repo.ImportCoverMap(made.Id, drawn); var land = repo.ImportGroundMap(made.Id, GroundMap.FromColors(4, 4, [.. Enumerable.Repeat(new byte[] { 150, 160, 78, 255 }, 16).SelectMany(c => c)]));
            check(GroundMap.FromFile(drawn.ToFile()).ToColors().SequenceEqual(colors), "covers: the drawn map goes to a file and back unchanged");
            var before = PackageSessions.PackageHash(made); var put = Send("editor.batch", Map("world.coverMap", asset.Id)).Snapshot.Project;
            var fromMap = new CoverField([], null, null, repo.CoverMapOf(put)!.Over(side, side), [], side, side); var grown = fromMap.Items(0, 0, side, side);
            check(grown.Count > 5000 && grown.All(i => i.Plant.Mountain ? i.X > 780 : i.X < 350) && repo.BuildPresentation(made.Id, 0).CoverMapUri == asset.Uri, $"covers: the drawn map grows where it is coloured ({grown.Count})");
            var refused = false; try { repo.ImportGroundMap(made.Id, drawn); } catch (InvalidDataException) { refused = true; }
            check(refused || !Send("editor.batch", Map("world.groundMap", asset.Id)).Result.Accepted, "covers: a map of forests does not become the ground");
            check(!Send("editor.batch", Map("world.coverMap", land.Id)).Result.Accepted, "covers: a map of the ground does not become forests");
            var package = new PackageSessions(repo).Publish(made.Id, revision); check(package.Project.Spaces[0].CoverMapAssetId == asset.Id, "covers: the map goes into the package");
            var removed = Send("editor.batch", Map("world.coverMap", null)).Snapshot.Project; var back = Send("editor.undo").Snapshot.Project;
            check(PackageSessions.PackageHash(removed with { Revision = made.Revision }) == before && repo.CoverMapOf(back) is not null, "covers: taken away it leaves nothing in the world, Undo brings it back");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
