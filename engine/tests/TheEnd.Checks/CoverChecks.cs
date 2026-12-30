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
        var library = new ComposerPackLibrary(ComposerPackLibrary.DefaultRoot());
        string[] retired = ["sandstone", "mesa", "cuestas", "badlands"]; // the author took the whole pictures of the desert mountains away
        var pack = library.Index().Entries.Where(e => e.Pack == "nature-brush-v2").ToArray();
        var variants = TerrainCovers.Rows.Values.SelectMany(rows => rows).SelectMany(row => row.Plants)
            .Where(p => p.LibraryId.StartsWith("nature_v2_", StringComparison.Ordinal)).ToLookup(p => p.LibraryId);
        check(pack.Length == 72 && pack.Count(e => e.Group == "trees") == 32 && pack.Count(e => e.Group == "bushes") == 8 &&
            pack.Count(e => e.Group == "mountains") == 20 && pack.Count(e => e.Group == "props") == 12 &&
            variants.Count == pack.Count(e => !retired.Any(e.Id.Contains)) && pack.Where(e => !retired.Any(e.Id.Contains)).All(e => variants.Contains(e.Id) && variants[e.Id].All(p => p.Group == e.Group && Math.Abs(p.Aspect * e.Aspect - 1) < .001)),
            "covers: all bundled sprites but the 6 retired desert mountains participate in biome brushes using their actual image proportions");
        const double side = 1024;
        TerrainStroke Stroke(string id, string material, double radius, params (double X, double Z)[] points) => new() { Id = id, SpaceId = "world-main", Material = material, Radius = radius, Points = [.. points.Select(p => new WorldPoint { X = p.X, Z = p.Z })] };
        var strokes = new List<TerrainStroke> { Stroke("f", "forest_pine", 150, (300, 300)), Stroke("m", "mount_rock", 120, (760, 700)), Stroke("r", "water", 15, (200, 300), (400, 300)), Stroke("w", "road", 4, (300, 160), (300, 440)), Stroke("c", "cover_erase", 20, (360, 360)) };
        var house = new CoverClearing(250, 250, 12);
        CoverField Field(IReadOnlyList<TerrainStroke> s, params CoverClearing[] free) => new(s, null, TerrainMaterials.Find("grass"), null, free, side, side);
        var field = Field(strokes, house); var all = field.Items(0, 0, side, side); var trees = all.Where(i => !i.Plant.Mountain).ToList(); var mountains = all.Where(i => i.Plant.Mountain).ToList();
        check(trees.Count > 2000 && mountains.Count > 20 && all.SequenceEqual(Field(strokes, house).Items(0, 0, side, side)), $"covers: an area fills with things, the same every time ({trees.Count} trees, {mountains.Count} mountains)");
        check(trees.Where(i => i.Plant.Group == "trees").Select(i => i.Plant.LibraryId).Distinct().Count() >= 10 &&
            mountains.Select(i => i.Plant.LibraryId).Distinct().Count() >= 5 &&
            trees.Where(i => i.Plant.Group == "props").ToArray() is { Length: > 0 } decor && decor.All(i => i.Footprint is null),
            "covers: painted pine forest and rock massif mix their new variants and sparse decoration stays passable");
        var parts = new List<CoverItem>(); for (var z = 0; z < side; z += 100) for (var x = 0; x < side; x += 100) parts.AddRange(Field(strokes, house).Items(x, z, x + 100, z + 100));
        check(parts.Count == all.Count && parts.ToHashSet().SetEquals(all), "covers: seen part by part it is the same forest, nothing twice, nothing lost");
        check(trees.All(t => Math.Abs(t.Z - 300) >= 15 || t.X is < 200 or > 400) && trees.All(t => Math.Abs(t.X - 300) >= 4 || t.Z is < 160 or > 440), "covers: nothing grows in the river or on the road");
        check(trees.All(t => Math.Sqrt(Math.Pow(t.X - 250, 2) + Math.Pow(t.Z - 250, 2)) >= 12) && trees.All(t => Math.Sqrt(Math.Pow(t.X - 360, 2) + Math.Pow(t.Z - 360, 2)) >= 18), "covers: nothing grows at a house or where the brush cleared");
        check(!new CoverField([], null, null, null, [], side, side).Items(0, 0, side, side).Any() && new CoverField([], null, null, null, [], side, side).Empty, "covers: a world without forests pays nothing");

        // Sand is of the ground it lies on: a dune on red clay is red, on pale sand as it was painted, and a tree keeps its colour anywhere.
        CoverItem[] On(string ground, string cover) { var f = new CoverField([TerrainMaterials.Stroke("s", "world-main", cover, 60, [new WorldPoint { X = 200, Z = 200 }])], null, TerrainMaterials.Find(ground), null, [], 400, 400); return [.. f.Items(100, 100, 300, 300)]; }
        // The picture as the editor loads it, times the tint: the colours it was painted in, times those of the ground.
        var sandDot = new byte[] { 180, 140, 100, 255 }; TerrainCovers.Whiten("telfaren_desert_v1_dune_mound", sandDot); var palmDot = new byte[] { 180, 140, 100, 255 }; TerrainCovers.Whiten("pic_tree_rain_palm", palmDot);
        bool Back(CoverItem i, float r, float g, float b) => Math.Abs(sandDot[0] * i.Tint.R - 180 * r) < 1 && Math.Abs(sandDot[1] * i.Tint.G - 140 * g) < 1 && Math.Abs(sandDot[2] * i.Tint.B - 100 * b) < 1 && palmDot[2] == 100;
        bool Dune(CoverItem i) => i.Plant.LibraryId.Contains("_dune_", StringComparison.Ordinal); CoverItem[] pale = On("bonesand", "forest_dunes"), clay = On("redclay", "forest_dunes");
        check(pale.Any(Dune) && pale.Where(Dune).All(i => Back(i, 1, 1, 1)) && On("saltflat", "forest_dunes").Where(Dune).All(i => i.Tint is { R: > .99f and <= 1, G: > .99f and <= 1, B: > .99f and <= 1 }) && clay.Where(Dune).All(i => Back(i, .7f, .48f, .45f)) && clay.Length == pale.Length && On("redclay", "forest_palm").Where(i => i.Plant.Group == "trees").All(i => i.Tint == (1f, 1f, 1f)),
            "covers: a dune takes the colour of the ground it lies on, a palm does not");
        // Tel'faren: every desert is its own, its pictures are all there, one walks over a dune and not through a rock.
        var deserts = new[] { "forest_palm", "forest_sandlord", "forest_cactus", "forest_dunes", "forest_bones", "forest_ember", "forest_stones" }; var things0 = TerrainCovers.Rows.Where(r => deserts.Contains(r.Key)).SelectMany(r => r.Value).SelectMany(r => r.Plants).DistinctBy(p => p.LibraryId).Where(p => !p.LibraryId.StartsWith("nature_v1_", StringComparison.Ordinal)).ToList();
        var badly = things0.Where(p => { try { var s = library.Find(p.LibraryId); return Math.Abs(p.Aspect * s.Height / s.Width - 1) > .01; } catch (Exception e) when (e is KeyNotFoundException or InvalidDataException) { return true; } }).Select(p => p.LibraryId).ToList();
        check(badly.Count == 0 && things0.Count > 30, $"covers: every picture of the deserts is in the library with its own proportions ({things0.Count}; wrong: {string.Join(", ", badly)})");
        var first = deserts.ToDictionary(d => d, d => Field([Stroke(d, d, 200, (512, 512))]).Items(256, 256, 768, 768)); string Main(string d) => first[d].GroupBy(i => i.Plant.LibraryId).MaxBy(g => g.Count(i => i.Plant.Group is not ("props" or "bushes")))!.Key;
        check(deserts.Select(Main).Distinct().Count() == deserts.Length && first.Values.All(v => v.Count > 100), $"covers: no two deserts look alike ({string.Join(", ", deserts.Select(Main))})");
        check(first["forest_dunes"].All(i => i.Footprint is null) && first["forest_stones"].Where(i => i.Plant.Group == "stones").All(i => i.Footprint is not null) && first["forest_cactus"].Any(i => i.Plant.Group == "cactus" && i.Footprint is not null), "covers: one walks over dunes, not through rocks and cacti");

        var rocks = first["forest_stones"].Where(i => i.Plant.Group == "stones").ToList(); var bareOf = 0; for (var z = 330; z < 700; z += 10) for (var x = 330; x < 700; x += 10) if (!rocks.Any(r => Math.Abs(r.X - x) < 9 && Math.Abs(r.Z - z) < 9)) bareOf++;
        check(rocks.Count > 12 && rocks.Max(r => r.Height) > rocks.Min(r => r.Height) * 2.5 && bareOf > 37 * 37 * .55, $"covers: rocks stand in groups of large and small, most of the ground stays bare ({rocks.Count} rocks, {bareOf * 100 / 1369}% bare)");

        // The wind of the desert: gusts and quiet, nothing in the rain, and a tumbleweed keeps to the sand.
        var blows = Enumerable.Range(0, 900).Select(i => DesertWind.Blow(1000 + i % 30 * 7, 2000, i * .5)).ToList();
        check(blows.Any(b => b > .6) && blows.Count(b => b < .08) > 90 && blows.All(b => b is >= 0 and <= 1) && DesertWind.Blow(1000, 2000, 40, .5) == 0, "wind: the desert has strong gusts and quiet, and wet sand does not fly");
        var rolling = Enumerable.Range(0, 40).SelectMany(i => DesertWind.Tumbleweeds(0, 0, 200, 200, i * 2, (x, _) => x > 100)).ToList();
        check(rolling.Count > 0 && rolling.All(b => b.X > 100) && !DesertWind.Tumbleweeds(0, 0, 200, 200, 4, (_, _) => true, .5).Any(), "wind: a tumbleweed rolls only where all its way is sand, and not in the rain");
        TheEnd.Runtime.Library.Tumbleweed? Nearest(Tumbleweed b, double time) => DesertWind.Tumbleweeds(-50, -50, 300, 300, time, (_, _) => true).Where(o => o.Size == b.Size).Cast<Tumbleweed?>().FirstOrDefault();
        check(DesertWind.Tumbleweeds(0, 0, 200, 200, 50, (_, _) => true).Where(b => b.Alpha == 1).All(b => Nearest(b, 50.02) is { } o && Math.Abs(o.X - b.X) < .3 && Math.Abs(o.Z - b.Z) < .1), "wind: a tumbleweed moves smoothly, without jumps");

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
            var free = Field(strokes, [.. CoverField.Clearings(made)]); var things = free.Items(0, 0, side, side); var solid = things.Where(i => i.Footprint is not null || i.Plant.Mountain).ToList();
            check(solid.Count > 1000 && solid.All(i => i.Plant.Mountain ? !world.CanStand(i.X, i.Top + i.Height * .6) : !world.CanStand(i.X, i.Z - .05)), $"covers: the hero does not walk through a trunk or a mountain ({solid.Count})");
            // "Play from here": exactly there when it is free, beside it when it is not.
            GameWorld Fresh() => new(made with { Spaces = [made.Spaces[0] with { Ground = "grass" }], TerrainStrokes = strokes });
            GameWorld atFree = Fresh(), inRiver = Fresh(), inSea = new(made with { Spaces = [made.Spaces[0] with { Ground = "deepwater" }], TerrainStrokes = [] });
            check(atFree.StartAt(900, 100) && atFree.State().Actors[0] is { X: 900, Z: 100 } && inRiver.StartAt(300, 300) && inRiver.State().Actors[0] is var wetStart && !inRiver.IsWater(wetStart.X, wetStart.Z) && Math.Abs(wetStart.Z - 300) < 25 && inRiver.CanStand(wetStart.X, wetStart.Z),
                "play from here: the hero starts at the chosen place, or on the bank when it is in water");
            check(!inSea.StartAt(300, 300) && inSea.State().Actors[0] is { X: side / 2, Z: side / 2 }, "play from here: in the open sea there is nowhere to stand");
            int open = 0, asked = 0; for (var z = 170.0; z < 430; z += 2.3) for (var x = 170.0; x < 430; x += 2.3) { if (Math.Abs(z - 300) < 18) continue; asked++; if (world.CanStand(x, z)) open++; }
            check(open > asked * .6 && world.CanStand(300, 200) && world.CanStand(900, 100), $"covers: a forest can be walked between the trunks ({open * 100 / asked}% open)");

            // A mountain stops exactly where it is drawn: no unseen wall beside it, no walking inside it.
            var range = things.Where(i => i.Plant.Mountain).ToList(); int unseen = 0, inside = 0, rock = 0, bare = 0;
            for (var z = 540.0; z < 860; z += 1.7) for (var x = 600.0; x < 920; x += 1.7)
            {
                var pictured = range.Any(i => i.Covers(x, z)); var stands = world.CanStand(x, z);
                if (pictured) { rock++; if (stands) inside++; } else { bare++; if (!stands && !world.IsWater(x, z) && !range.Any(i => i.Covers(x - GameWorld.ActorRadius, z) || i.Covers(x + GameWorld.ActorRadius, z))) unseen++; }
            }
            check(rock > 5000 && bare > 5000 && unseen == 0 && inside == 0, $"covers: a mountain stops where it is drawn ({rock} points), nowhere else ({bare} points), {unseen} unseen walls, {inside} ways inside");
            var largeBrushes = TerrainCovers.Rows.Where(r => r.Key.StartsWith("mount_") && r.Value.Length > 0)
                .ToDictionary(r => r.Key, r => r.Value[0].Plants.Select(p => p.LibraryId).ToHashSet());
            var hd = pack.Where(e => e.Group == "mountains" && !retired.Any(e.Id.Contains)).Select(e => e.Id).ToHashSet();
            check(hd.Count == 14 && hd.All(id => library.Find(id).Width >= 1500 && MountainShape.Of(id) is not null) &&
                hd.All(id => largeBrushes.Values.Any(ids => ids.Contains(id))) &&
                largeBrushes["mount_snow"].Count >= 6 && largeBrushes["mount_volcano"].Count >= 6 &&
                !largeBrushes.Values.SelectMany(v => v).Any(id => retired.Any(id.Contains)) && new[] { "mount_sand", "mount_mesa" }.All(kind => TerrainCovers.Rows[kind].Length > 0 || !Field([Stroke(kind, kind, 210, (512, 512))]).Items(256, 256, 768, 768).Any()) &&
                new[] { "mount_snow", "mount_volcano" }.All(kind =>
                    Field([Stroke(kind, kind, 210, (512, 512))]).Items(256, 256, 768, 768)
                        .Where(i => i.Height > 20 && hd.Contains(i.Plant.LibraryId)).Select(i => i.Plant.LibraryId).Distinct().Count() >= 3) &&
                TerrainCovers.Rows.Values.SelectMany(r => r).SelectMany(r => r.Plants).Where(p => p.Mountain).All(p => library.Find(p.LibraryId).Width / (p.Height * p.Aspect) > 18),
                "covers: the 14 HD mountains in use have outlines and enter the large layer with enough pixels for their height");

            // The kit: deep places carry summits, edges small rocks; parts keep their size and the same one is never near itself; nothing on a road.
            TerrainStroke Rock(string id, double radius, params (double X, double Z)[] points) => Stroke(id, "mount_rock", radius, points);
            var pass = Field([Rock("k", 130, (512, 512)), Stroke("pass", "road", 4, (300, 520), (720, 500))]); var kit = pass.Items(0, 0, side, side).Where(i => i.Plant.Kit).ToList();
            string Role(CoverItem i) => i.Plant.LibraryId.Split('_')[^2]; double Inside(CoverItem i) => 130 - Math.Sqrt(Math.Pow(i.X - 512, 2) + Math.Pow(i.Z - 512, 2));
            var near = kit.Where(i => Role(i) is "peak" or "ridge" or "shoulder" or "crag").SelectMany(a => kit.Where(b => b.Plant == a.Plant && b.Id != a.Id).Select(b => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Z - b.Z, 2)))).DefaultIfEmpty(99).Min();
            check(kit.Count > 200 && kit.Select(Role).Distinct().Count() == 8 && kit.Where(i => Role(i) == "peak").All(i => Inside(i) > 12) && kit.Where(i => Role(i) is "crag" or "scree").Any(i => Inside(i) < 8) &&
                kit.All(i => Math.Abs(i.Height - i.Plant.Height) < 1e-9 && Math.Abs(library.Find(i.Plant.LibraryId).Width / i.Width - 48) < .01) && near > 8,
                $"mountain kit: summits inside, small rocks at the edge, every part as large as drawn ({string.Join(", ", kit.GroupBy(Role).Select(g => g.Key + " " + g.Count()))}; summits {kit.Where(i => Role(i) == "peak").Select(Inside).DefaultIfEmpty(0).Min():f0} m inside; the same one no nearer than {near:f0} m)");
            check(Enumerable.Range(0, 200).All(n => { var x = 310 + n * 2.0; var z = 520 - (x - 300) / 420 * 20; return !pass.Mountain(x, z) && !kit.Any(i => i.Covers(x, z)); }), "mountain kit: a road makes a pass, no rock stands on it or hides it");
            int holes = 0, looked = 0; var solidKit = Field([Rock("k", 130, (512, 512))]); for (var z = 430.0; z < 590; z += 3.1) for (var x = 430.0; x < 590; x += 3.1) { looked++; if (!solidKit.Mountain(x, z)) holes++; }
            check(holes < looked * .25, $"mountain kit: inside there is rock, not open floor ({holes * 100 / looked}% of stone between the parts)");
            var floor = new byte[64 * 64 * 4]; for (var i = 0; i < floor.Length; i += 4) { floor[i + 1] = 200; floor[i + 3] = 255; }
            var grassy = (byte[])floor.Clone(); MountainKit.DrawGround(floor, 480, 480, 64, 64, pass, _ => null); MountainKit.DrawGround(grassy, 100, 100, 64, 64, pass, _ => null);
            check(Enumerable.Range(0, 64 * 64).Count(i => floor[i * 4] > 100) is > 3000 and < 4000 && Enumerable.Range(0, 64 * 64).All(i => grassy[i * 4] == 0), "mountain kit: stone lies under the rocks, not on the road and not beyond the mountains");

            // Roots, meadows, paths, mountains, gathering.
            var oak = trees.First(t => t.Plant.Group == "trees"); var card = new byte[100 * 100 * 4]; Array.Fill(card, (byte)255); CoverRoots.Bury(card, 100, 100, new(.5, .8, .1));
            byte Alpha(int x, int y) => card[(y * 100 + x) * 4 + 3];
            check(Alpha(50, 60) == 255 && Alpha(50, 95) == 0 && Alpha(27, 90) == 0 && trees.Where(t => t.Plant.Group == "trees").All(t => t.Bottom > t.Z && Math.Abs(t.Bottom - t.Z - t.Height * (1 - t.Plant.Base.Ground)) < 1e-6) && TerrainCovers.Rows.Values.SelectMany(r => r).SelectMany(r => r.Plants).Where(p => p.Group == "trees").All(p => p.Base.Ground is > .7 and < .98),
                "covers: a tree stands in the ground by its trunk, the bare roots are cut off");
            var kinds = new CoverField([Stroke("leaf", "forest_leaf", 400, (512, 512))], null, null, null, [], side, side).Items(0, 0, side, side);
            check(new[] { "berries", "flowers", "mushrooms" }.All(y => kinds.Count(k => k.Plant.Yield == y) > 200) && kinds.Count(k => k.Plant.LibraryId.Contains("stump")) > 100 && kinds.Select(k => k.Plant.LibraryId).Distinct().Count() > 35 && kinds.Select(k => k.Id).Distinct().Count() == kinds.Count,
                $"covers: a forest has berries, flowers, mushrooms and stumps ({kinds.Select(k => k.Plant.LibraryId).Distinct().Count()} kinds), each with its own number");
            // The plain eraser: trees and mountains painted before it go, a forest painted after it grows.
            CoverField Wiped(params TerrainStroke[] more) => Field([Stroke("f", "forest_pine", 40, (300, 300)), Stroke("m", "mount_rock", 40, (700, 300)), Stroke("e1", "erase", 15, (300, 300)), Stroke("e2", "erase", 60, (700, 300)), .. more]);
            bool Near(CoverItem i) => Math.Pow(i.X - 300, 2) + Math.Pow(i.Z - 300, 2) < 14 * 14; var wiped = Wiped().Items(0, 0, side, side);
            check(wiped.Count > 100 && !wiped.Any(Near) && !wiped.Any(i => i.X > 600) && Wiped(Stroke("again", "forest_leaf", 15, (300, 300))).Items(0, 0, side, side).Any(Near) && Field([Stroke("e", "erase", 60, (700, 300))]).Empty,
                $"covers: the eraser takes trees and mountains away, a forest painted later grows there ({wiped.Count} things left)");
            // From every open place south of the range walk as far as possible: the middle and the far side of a wide range stay closed.
            var belt = new GameWorld(made with { Spaces = [made.Spaces[0] with { Ground = "grass" }], TerrainStrokes = [Stroke("belt", "mount_rock", 60, (0, 500), (side, 500))] });
            bool Reaches(GameWorld w)
            {
                var open = new HashSet<(int, int)>(); var next = new Queue<(int X, int Z)>(); for (var x = 1; x < 1024; x += 2) if (w.CanStand(x, 700) && open.Add((x, 700))) next.Enqueue((x, 700));
                while (next.TryDequeue(out var at))
                {
                    if (at.Z < 420) return true;
                    foreach (var (x, z) in new[] { (at.X + 2, at.Z), (at.X - 2, at.Z), (at.X, at.Z + 2), (at.X, at.Z - 2) }) if (x > 0 && x < 1024 && z < 720 && !open.Contains((x, z)) && w.CanStand(x, z)) { open.Add((x, z)); next.Enqueue((x, z)); }
                }
                return false;
            }
            check(!Reaches(belt), "covers: a range of mountains cannot be crossed anywhere");
            check(Reaches(new GameWorld(made with { Spaces = [made.Spaces[0] with { Ground = "grass" }], TerrainStrokes = [Stroke("belt", "mount_rock", 60, (0, 500), (side, 500)), Stroke("pass", "road", 6, (500, 380), (500, 640))] })), "covers: a road opens a pass through the mountains");
            check(Reaches(new GameWorld(made with { Spaces = [made.Spaces[0] with { Ground = "grass" }], TerrainStrokes = [Stroke("belt", "mount_rock", 60, (0, 500), (side, 500)), Stroke("gap", "cover_erase", 60, (500, 380), (500, 640))] })), "covers: cleared mountains let through");
            var meadow = made with { Spaces = [made.Spaces[0] with { Ground = "grass" }], TerrainStrokes = [Stroke("bloom", "forest_bloom", 300, (512, 512))] };
            var game = new GameWorld(meadow); CoverItem? ripe = null;
            for (var i = 0; i < 400 && (ripe = game.GatherableNear()) is null; i++) { game.Input(new() { Type = "moveTo", X = 560, Z = 540 }); for (var t = 0; t < 10; t++) game.Step(); }
            var took = ripe is { } found && game.Gather(found.Id)?.Yield == found.Plant.Yield && game.Gather(found.Id) is null && game.Gather("forest_bloom-0-1-1") is null && game.GatherableNear()?.Id != found.Id;
            var again = GameWorld.Restore(meadow, game.State(), game.Tick);
            check(took && again.State().GatheredPlants.SequenceEqual([ripe!.Value.Id]) && again.Gather(ripe.Value.Id) is null, "covers: a flower within reach can be taken once, and the save remembers it");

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
