using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;

/// <summary>Trees sway a little, not all of them; rivers run down to the sea and water never moves over land.</summary>
public static class MotionChecks
{
    public static void Run(Action<bool, string> check)
    {
        int sway = 0, total = 0; double most = 0, jump = 0, dry = 0, wet = 0;
        for (var z = 0; z < 40; z++) for (var x = 0; x < 40; x++)
            {
                double px = x * 7.3, pz = z * 6.1, last = WindLaw.Lean(px, pz, 100), moved = 0; total++;
                for (var t = 1; t < 120; t++)
                {
                    var now = WindLaw.Lean(px, pz, 100 + t / 30.0); var storm = WindLaw.Lean(px, pz, 100 + t / 30.0, 1); moved = Math.Max(moved, Math.Abs(now)); most = Math.Max(most, Math.Max(Math.Abs(now), Math.Abs(storm))); jump = Math.Max(jump, Math.Abs(now - last)); last = now; dry += Math.Abs(now); wet += Math.Abs(storm);
                }
                if (moved > 0) sway++;
            }
        check(sway > total * .3 && sway < total * .5, $"wind: some trees sway, most stand ({sway} of {total})");
        check(most is > .01 and <= WindLaw.Most && jump < .003 && wet > dry * 1.5, $"wind: a tree leans a little and smoothly, more in the rain (at most {most * 180 / Math.PI:f1} degrees)");
        check(WindLaw.Bends("composer_tree_oak") && !WindLaw.Bends("nature_v2_tree_dead_dry") && !WindLaw.Bends("nature_v1_daisies") && !WindLaw.Bends(null), "wind: living trees bend, dry ones and stones do not");

        // The author's law: a tree is at least two players tall, above the ground.
        TerrainStroke Wood(string id) => new() { Id = id, SpaceId = "world-main", Material = id, Radius = 200, Points = [new WorldPoint { X = 256, Z = 256 }] };
        var forests = TerrainCovers.Rows.Keys.Where(k => k.StartsWith("forest_", StringComparison.Ordinal)).SelectMany(k => new CoverField([Wood(k)], null, TerrainMaterials.Find("grass"), null, [], 512, 512).Items(0, 0, 512, 512)).Where(i => i.Plant.Group == "trees").ToList();
        double Players(CoverItem i) => (i.Z - i.Top) / WorldLaw.ChibiHeight;
        check(forests.Count > 2000 && forests.All(i => Players(i) >= WorldLaw.TreePlayers - 1e-9) && forests.Max(Players) < 4.5, $"trees: every tree of every forest is at least two players tall ({forests.Min(Players):f2} to {forests.Max(Players):f2})");

        // A drawn map: sea on the left, a river from the right that bends, a lake of its own in the corner.
        const int w = 400, h = 200; const double cell = 8; byte[] rgba = new byte[w * h * 4];
        TerrainMaterial grass = TerrainMaterials.Find("grass")!, sea = TerrainMaterials.Find("deepwater")!, fresh = TerrainMaterials.Find("water")!;
        double Course(double x) => 100 + 30 * Math.Sin(x / 40.0);
        for (var y = 0; y < h; y++) for (var x = 0; x < w; x++)
            {
                var m = x < 60 ? sea : Math.Abs(y - Course(x)) < 4 && x < 380 || Math.Pow(x - 330, 2) + Math.Pow(y - 30, 2) < 400 ? fresh : grass; var i = (y * w + x) * 4;
                (rgba[i], rgba[i + 1], rgba[i + 2]) = m.Base; rgba[i + 3] = 255;
            }
        var map = GroundMap.FromColors(w, h, rgba); double width = w * cell, depth = h * cell; var rivers = RiverMap.Of(map, width, depth); int down = 0, asked = 0;
        for (var x = 90; x < 370; x += 5)
        {
            var (fx, fz) = rivers.At((x + .5) * cell, (Course(x) + .5) * cell); double tx = -1, tz = -(Course(x + 1) - Course(x)), n = Math.Sqrt(tx * tx + tz * tz); asked++; if ((fx * tx + fz * tz) / n > .75) down++;
        }
        check(down == asked && rivers.Count > 0 && ReferenceEquals(rivers, RiverMap.Of(map, width, depth)), $"water: a river runs along its bed to the sea ({down} of {asked} places)");
        check(rivers.At(20 * cell, 100 * cell) == (0, 0) && Math.Abs(rivers.At(330 * cell, 30 * cell).X) < .05, "water: the sea and a lake have no current");

        var land = map.Over(width, depth); var none = Array.Empty<TerrainStroke>(); var field = new CoverField(none, land, null, null, [], width, depth); var motion = new WaterMotion(field, none, land, rivers, null, width, depth);
        int wrong = 0, moving = 0, squares = 0, seams = 0;
        foreach (var step in new[] { .5, 2.0 })
            for (var sz = (int)(60 * cell / step / 16); sz * 16 * step < 140 * cell; sz += step < 1 ? 5 : 1) for (var sx = (int)(50 * cell / step / 16); sx * 16 * step < 130 * cell; sx += step < 1 ? 5 : 1)
                {
                    if (motion.Square(sx, sz, step) is not { } points) continue; squares++;
                    for (var i = 0; i < points.Length; i++) { if (points[i].Strength <= 0) continue; moving++; if (!land.At((sx * 16 + i % 17) * step, (sz * 16 + i / 17) * step).Water) wrong++; }
                    if (motion.Square(sx + 1, sz, step) is { } right) for (var j = 0; j < 17; j++) if (points[j * 17 + 16] != right[j * 17]) seams++;
                }
        check(wrong == 0 && moving > 1000 && seams == 0, $"water: it moves only where water is, squares join ({moving} points in {squares} squares, {wrong} on land, {seams} seams)");
        check(motion.Square((int)(200 * cell / 8), (int)(180 * cell / 8), .5) is null && new WaterMotion(new CoverField([], null, grass, null, [], 64, 64), [], null, null, grass, 64, 64).Empty, "water: dry land asks nothing");

        TerrainStroke Stroke(double radius, params (double X, double Z)[] p) => new() { Id = "s" + radius, SpaceId = "world-main", Material = "water", Radius = radius, Points = [.. p.Select(q => new WorldPoint { X = q.X, Z = q.Z })] };
        var brook = Stroke(5, (10, 100), (100, 100), (100, 190)); var pond = Stroke(6, (30, 30), (34, 30), (30, 34), (34, 34), (30, 30)); TerrainStroke[] drawn = [brook, pond];
        var painted = new WaterMotion(new CoverField(drawn, null, grass, null, [], 256, 256), drawn, null, null, grass, 256, 256);
        WaterPoint At(double x, double z) => painted.Square((int)(x / 8), (int)(z / 8), .5)![(int)(z % 8 / .5) * 17 + (int)(x % 8 / .5)];
        check(WaterMotion.IsRiver(brook) && !WaterMotion.IsRiver(pond) && At(50, 100) is { Strength: 1, FlowX: > .9f } && At(100, 150) is { FlowZ: > .9f } && At(32, 32) is { Kind: >= 0, FlowX: 0, FlowZ: 0 }, "water: a painted river runs the way it was drawn, a pond stays");
    }
}
