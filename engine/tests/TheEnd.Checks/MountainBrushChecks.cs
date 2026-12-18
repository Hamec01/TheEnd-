using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>The mountain brush: a stroke is a ridge, of a chosen height and form, closed to everybody, and trees painted over it do not take it away.</summary>
public static class MountainBrushChecks
{
    public static void Run(Action<bool, string> check)
    {
        const double side = 1024;
        TerrainStroke Stroke(string id, string material, double radius, MountainBrush? brush, params (double X, double Z)[] points) => TerrainMaterials.Stroke(id, "world-main", material, radius, points.Select(p => new WorldPoint { X = p.X, Z = p.Z }), brush);
        MountainBrush Brush(string size = "mount", string form = "peaks", long seed = 1) => new() { Size = size, Form = form, Seed = seed };
        CoverField Field(params TerrainStroke[] strokes) => new(strokes, null, TerrainMaterials.Find("grass"), null, [], side, side);
        List<CoverItem> All(CoverField f) => f.Items(0, 0, side, side); static bool Rock(CoverItem i) => i.Plant.Kit;
        (double, double)[] line = [(200, 500), (512, 480), (820, 520)];

        // Trees over a mountain: the author's own case, an old whole picture and a new ridge.
        foreach (var (name, hill) in new[] { ("an old whole mountain", Stroke("m", "mount_snow", 12, null, line)), ("a ridge", Stroke("m", "mount_rock", 2, Brush(), line)) })
        {
            var alone = All(Field(hill)).Where(i => i.Plant.Mountain).ToList(); var both = All(Field(hill, Stroke("f", "forest_leaf", 30, null, line)));
            var trees = both.Where(i => i.Id.StartsWith("forest_leaf-", StringComparison.Ordinal)).ToList();
            check(alone.Count > 3 && both.Where(i => i.Plant.Mountain).SequenceEqual(alone) && trees.Count > 100 && !trees.Any(t => alone.Any(m => m.Covers(t.X, t.Z))),
                $"mountain brush: a forest painted over {name} leaves it whole and grows around it ({alone.Count} parts, {trees.Count} plants)");
            check(!All(Field(hill, Stroke("f", "forest_leaf", 30, null, line), Stroke("c", "cover_erase", 90, null, line))).Any(), $"mountain brush: the clearing brush takes {name} away together with the trees");
        }

        var root = Path.Combine(Path.GetTempPath(), "theend-ridge-" + Guid.NewGuid().ToString("N"));
        try
        {
            var made = new ProjectRepository(root).Create(new() { Name = "Ridge", Width = side, Depth = side }).Project;
            GameWorld World(params TerrainStroke[] strokes) => new(made with { Spaces = [made.Spaces[0] with { Ground = "grass" }], TerrainStrokes = [.. strokes] });
            // Walk from one side as far as possible. The last metres at the rim of the world and the clearing at the start of the game are left out.
            static bool Crossed(GameWorld w, bool down, out (int A, int B) where)
            {
                where = default;
                bool Can(int a, int b) => down ? w.CanStand(a, b) : w.CanStand(b, a); var open = new HashSet<(int, int)>(); var next = new Queue<(int A, int B)>(); var from = new Dictionary<(int A, int B), (int A, int B)>();
                for (var a = 1; a < 960; a += 2) if (Can(a, 460) && open.Add((a, 460))) next.Enqueue((a, 460));
                while (next.TryDequeue(out var at))
                {
                    if (at.B < 180) { var path = at; while (from.TryGetValue(path, out var back) && path.B < 300) path = back; where = path; return true; }
                    foreach (var (a, b) in new[] { (at.A + 2, at.B), (at.A - 2, at.B), (at.A, at.B + 2), (at.A, at.B - 2) }) if (a > 0 && a < 960 && b < 480 && !open.Contains((a, b)) && Can(a, b)) { open.Add((a, b)); from[(a, b)] = at; next.Enqueue((a, b)); }
                }
                return false;
            }
            var heights = new Dictionary<string, double>(); var leaks = new List<string>(); var looks = new HashSet<string>();
            foreach (var size in new[] { "crag", "mount", "giant" })
                foreach (var form in new[] { "peaks", "ridge", "massif" })
                {
                    var across = Stroke("a", "mount_rock", 2, Brush(size, form), (-90, 300), (400, 320), (side + 90, 290)); var along = Stroke("b", "mount_rock", 2, Brush(size, form), (300, -90), (320, 400), (290, side + 90));
                    var parts = All(Field(across)).Where(i => i.Plant.Mountain).ToList(); heights[size] = Math.Max(heights.GetValueOrDefault(size), parts.Max(p => p.Height)); looks.Add(string.Join(",", parts.Take(40).Select(p => p.Plant.LibraryId[^7..])));
                    if (Crossed(World(across), true, out var hole)) leaks.Add($"{size} {form} across at {hole}"); if (Crossed(World(along), false, out hole)) leaks.Add($"{size} {form} along at {hole}");
                }
            check(heights["crag"] is > 10 and < 15 && heights["mount"] is > 28 and < 37 && heights["giant"] is > 56 and < 73, $"mountain brush: a stroke of 2 m makes crags, mountains and giants ({string.Join(", ", heights.Select(h => $"{h.Key} {h.Value:f0} m"))})");
            check(leaks.Count == 0, "mountain brush: no ridge of any height and form can be crossed" + (leaks.Count == 0 ? "" : ": " + string.Join(", ", leaks)));
            check(looks.Count == 9, "mountain brush: every height and form looks different");
            check(Crossed(World(Stroke("a", "mount_rock", 2, Brush(), (-90, 300), (side + 90, 300)), Stroke("w", "road", 5, null, (300, 180), (300, 460))), true, out _), "mountain brush: a road makes a pass through a ridge");
            var lone = All(Field(Stroke("l", "mount_rock", 2, Brush("giant", "lone"), (500, 500)))); check(lone.Count(i => i.Plant.LibraryId.Contains("_peak_")) == 1 && lone.Count(Rock) is > 4 and < 20, $"mountain brush: one click is one mountain ({lone.Count} parts)");
            var wide = All(Field(Stroke("w", "mount_rock", 150, Brush("giant", "massif"), (500, 500)))).Where(i => i.Plant.Mountain).ToList();
            check(wide.Count > 15 && wide.Max(i => i.Height) > 55 && !World(Stroke("w", "mount_rock", 150, Brush("giant", "massif"), (500, 500))).CanStand(500, 470), $"mountain brush: a wide stroke fills with mountains ({wide.Count} parts)");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }

        var first = All(Field(Stroke("a", "mount_rock", 2, Brush(), line))); var again = All(Field(Stroke("other", "mount_rock", 2, Brush(), line))); var other = All(Field(Stroke("a", "mount_rock", 2, Brush(seed: 2), line)));
        check(first.SequenceEqual(again) && !first.SequenceEqual(other), "mountain brush: the same stroke is always the same ridge, another variant is another one");
        // The stone under a ridge follows its rocks: the stroke is much wider than that.
        var bare = new byte[256 * 256 * 4]; for (var i = 0; i < bare.Length; i += 4) { bare[i + 1] = 200; bare[i + 3] = 255; }
        MountainKit.DrawGround(bare, 384, 352, 256, 256, Field(Stroke("a", "mount_rock", 2, Brush(), line)), _ => null); int stone = 0, apart = 0;
        for (var y = 0; y < 256; y++) for (var x = 0; x < 256; x++) if (bare[(y * 256 + x) * 4] > 60) { stone++; if (!first.Any(p => p.Plant.Mountain && Math.Abs(p.X - 384 - x) < p.Width * .5 + 4 && p.Z - 352 - y is > -8 and < 30)) apart++; }
        check(stone > 2000 && apart == 0, $"mountain brush: bare stone lies only at the feet of the rocks ({stone} m2, {apart} apart)");
        // One hill far away neither changes the ground here nor is asked about it.
        var far = new Relief(null, [Stroke("h", "height_raise", 20, null, (900, 900))], side, side); var tile = new TerrainTile(2, [90, 120, 40, 255, 80, 110, 50, 255, 70, 100, 30, 255, 95, 125, 45, 255]); byte[] Ground(double x, double z, Relief? relief) => TerrainRaster.Render([], x, z, 64, 64, _ => tile, TerrainMaterials.Find("grass"), null, null, relief);
        check(far.FlatIn(0, 0, 800, 800) && !far.FlatIn(850, 850, 900, 900) && Ground(64, 64, far).SequenceEqual(Ground(64, 64, null)) && !Ground(850, 850, far).SequenceEqual(Ground(850, 850, null)), "relief: a hill is lit where it stands, and costs nothing elsewhere");
        foreach (var size in new[] { "mount", "giant" })
        {
            var f = Field(Stroke("a", "mount_rock", 2, Brush(size), line)); var parts = new List<CoverItem>(); for (var z = 0; z < side; z += 90) for (var x = 0; x < side; x += 90) parts.AddRange(f.Items(x, z, x + 90, z + 90)); var whole = All(f);
            check(parts.Count == whole.Count && parts.ToHashSet().SetEquals(whole), $"mountain brush: seen part by part it is the same ridge ({size}, {whole.Count} parts)");
            var dot = new byte[64 * 64 * 4]; Array.Fill(dot, (byte)255); var picture = CoverPicture.Make(dot, 64, 64, 64);
            byte[] Bake(double x, double z, double s, int pixels) { var p = new byte[pixels * pixels * 4]; CoverRaster.Draw(p, x, z, s, pixels, f, _ => picture); return p; }
            foreach (var detail in new[] { .125, .5, 2.0 })
            {
                var n = (int)(512 * detail); var all = Bake(256, 256, 512, n); var part = Bake(512, 256, 256, n / 2); var wrong = 0; for (var y = 0; y < n / 2; y++) for (var x = 0; x < n / 2; x++) if (Math.Abs(all[(y * n + x + n / 2) * 4 + 3] - part[(y * n / 2 + x) * 4 + 3]) > 2) wrong++;
                check(wrong == 0 && all.Any(a => a > 0), $"mountain brush: the far picture of a ridge joins without a seam ({size}, {detail} px/m, {wrong} points differ)");
            }
        }
    }
}
