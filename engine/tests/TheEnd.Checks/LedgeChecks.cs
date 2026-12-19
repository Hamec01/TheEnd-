using System.Diagnostics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>Ledges: walls where the land climbs steeply, the cliff brush that makes them, how they are drawn and that nobody walks through.</summary>
public static class LedgeChecks
{
    public static void Run(Action<bool, string> check)
    {
        const double side = 1024;
        TerrainStroke Stroke(string id, string material, double radius, params (double X, double Z)[] points) => TerrainMaterials.Stroke(id, "world-main", material, radius, points.Select(p => new WorldPoint { X = p.X, Z = p.Z }));
        LedgeField Field(IReadOnlyList<TerrainStroke> strokes, string ground = "grass")
        {
            var cover = new CoverField(strokes, null, TerrainMaterials.Find(ground), null, [], side, side);
            return new(new Relief(null, strokes, side, side), cover.GroundAt, side, side);
        }
        static double Far(Ledge l, double x, double z) => Math.Sqrt(Math.Pow((l.AX + l.BX) / 2 - x, 2) + Math.Pow((l.AZ + l.BZ) / 2 - z, 2));

        // Gentle land has none: a raised hill climbs one in eight.
        var hill = Field([Stroke("hill", "height_raise", 60, (500, 500))]);
        check(!hill.In(0, 0, side, side).Any() && !Field([]).In(0, 0, side, side).Any(), "ledges: flat land and a gentle hill have no ledges");

        // The cliff brush: a plateau 2.5 m up with a ring of one middle wall round it, facing out.
        var plateau = Field([Stroke("cliff", "height_cliff", 30, (500, 500))]);
        var ring = plateau.In(400, 400, 600, 600).ToList();
        check(ring.Count > 100 && ring.All(l => Far(l, 500, 500) is > 28.5 and < 30.2 && l.Drop == 2.5 && l.Biome == "earth"), $"ledges: the cliff brush rings a plateau with one middle wall at its edge ({ring.Count} pieces, {ring.Min(l => Far(l, 500, 500)):0.00}..{ring.Max(l => Far(l, 500, 500)):0.00} m, drops {string.Join(",", ring.Select(l => l.Drop).Distinct())}, {string.Join(",", ring.Select(l => l.Biome).Distinct())})");
        check(ring.All(l => ((l.AX + l.BX) / 2 - 500) * l.DownX + ((l.AZ + l.BZ) / 2 - 500) * l.DownZ > 0) && ring.Count(l => l.Strength > .9) > ring.Count * .9, "ledges: every wall faces down, away from the plateau, and stands whole");
        var twice = Field([Stroke("cliff", "height_cliff", 30, (500, 500)), Stroke("cliff2", "height_cliff", 30, (500, 500))]).In(400, 400, 600, 600).ToList();
        check(twice.SequenceEqual(ring), "ledges: painting the same cliff again changes nothing");
        var tower = Field([Stroke("cliff", "height_cliff", 30, (500, 500)), Stroke("top", "height_cliff_high", 12, (500, 500)), Stroke("alone", "height_cliff_high", 12, (600, 500))]);
        check(tower.In(480, 480, 520, 520).All(l => l.Drop == 2.5) && tower.In(580, 480, 620, 520).ToList() is { Count: > 40 } lone && lone.All(l => l.Drop == 5), "ledges: the high cliff brush makes a wall of 5 m, or one step more on top of a low cliff");
        // The author's case: a long cliff painted in strokes and dabs, over hills and along a lake, is one unbroken wall.
        TerrainStroke[] patchwork = [Stroke("h", "height_raise", 40, (520, 520)), Stroke("a", "height_cliff", 11, (440, 500), (480, 505)), Stroke("b", "height_cliff", 11, (495, 506), (540, 500)), Stroke("c", "height_cliff", .5, (487, 516)), Stroke("d", "height_cliff", .5, (470, 514)), Stroke("lake", "shallow", 30, (500, 560)), Stroke("stream", "shallow", 4, (515, 480), (515, 560))];
        var one = Field(patchwork).In(400, 440, 600, 600).ToList(); var ends = new Dictionary<(long, long), int>(); foreach (var l in one) foreach (var (x, z) in new[] { (l.AX, l.AZ), (l.BX, l.BZ) }) { var key = ((long)Math.Round(x * 1000), (long)Math.Round(z * 1000)); ends[key] = ends.GetValueOrDefault(key) + 1; }
        check(one.Count > 150 && ends.Values.All(v => v % 2 == 0) && one.All(l => l.Drop == 2.5), $"ledges: a cliff painted in pieces over a hill beside a lake is one closed wall ({one.Count} pieces, {ends.Values.Count(v => v % 2 != 0)} loose ends)");
        check(one.Any(l => l.Biome == "water" && l.DownZ > .8) && one.Where(l => l.Biome == "water").All(l => Math.Abs((l.AX + l.BX) / 2 - 515) < 6) && one.Any(l => l.Biome == "earth"), "ledges: a stream over the cliff is a waterfall, as wide as the stream");
        // Two dabs a step apart facing each other: the slit between them closes; far apart they stay two.
        check(new Relief(null, [Stroke("p", "height_cliff", 10, (480, 500)), Stroke("q", "height_cliff", 10, (502, 500))], side, side).At(491, 500) == 2.5 && new Relief(null, [Stroke("p", "height_cliff", 10, (480, 500)), Stroke("q", "height_cliff", 10, (506, 500))], side, side).At(493, 500) == 0, "ledges: a narrow slit between two strokes closes, a real gap stays");
        var bitten = new Relief(null, [.. patchwork, Stroke("e", "erase", 15, (460, 500))], side, side); var rest = new LedgeField(bitten, (_, _) => TerrainMaterials.Find("grass"), side, side).In(400, 440, 600, 600).ToList();
        check(rest.Count > 60 && rest.All(l => Far(l, 460, 500) > 14) && bitten.At(460, 500) == 0 && Math.Abs(bitten.At(520, 500) - 4.9) < .05, "ledges: the eraser bites a piece out of the cliff and levels the land there");

        // The land of the map alone, however steep, has no walls: only the author's cliff brush makes them.
        var steepMap = new Relief(HeightMap.FromMetres(64, 64, [.. Enumerable.Range(0, 64 * 64).Select(i => i % 64 * 16 * 1.4 + (i / 64 % 8 < 4 ? 0 : 6))]), [], side, side);
        check(!new LedgeField(steepMap, (_, _) => TerrainMaterials.Find("grass"), side, side).In(0, 0, side, side).Any(), "ledges: a steep map with sudden steps has no walls of its own, only the cliff brush makes them");

        // Which ledge: by the ground under it. A road through the edge leaves a way up.
        check(Field([Stroke("cliff", "height_cliff", 30, (500, 500))], "snow").In(400, 400, 600, 600).All(l => l.Biome == "snow")
            && Field([Stroke("cliff", "height_cliff", 30, (500, 500))], "desert").In(400, 400, 600, 600).All(l => l.Biome == "sandstone")
            && Field([Stroke("cliff", "height_cliff", 30, (500, 500))], "swamp").In(400, 400, 600, 600).All(l => l.Biome == "bank" && l.Drop <= 2.5),
            "ledges: snow, desert and swamp get their own ledges; banks are never high");
        var shoreStrokes = new[] { Stroke("cliff", "height_cliff", 30, (500, 500)), Stroke("lake", "water", 40, (500, 560)) };
        var shore = new CoverField(shoreStrokes, null, TerrainMaterials.Find("grass"), null, [], side, side);
        var byLake = new LedgeField(new Relief(null, shoreStrokes, side, side), shore.GroundAt, side, side).In(400, 400, 600, 600).ToList();
        check(byLake.Count == ring.Count && byLake.Any(l => l.Biome == "water") && byLake.Any(l => l.Biome == "earth"), $"ledges: a lake beside a cliff tears no holes in it ({byLake.Count} pieces)");
        var roadStrokes = new[] { Stroke("cliff", "height_cliff", 30, (500, 500)), Stroke("road", "road", 3, (500, 440), (500, 500)) };
        var withRoad = Field(roadStrokes);
        check(!withRoad.In(498, 465, 502, 475).Any() && withRoad.In(400, 400, 600, 600).Count() > 100, "ledges: a road through the edge leaves a gap, the rest of the wall stands (ground on the road " + new CoverField(roadStrokes, null, TerrainMaterials.Find("grass"), null, [], side, side).GroundAt(500, 470.5)?.Id + ", in the gap " + string.Join(" ", withRoad.In(497, 465, 503, 475).Select(l => $"{l.AX:0.0},{l.AZ:0.0}")) + ")");

        // The same land gives the same ledges, whichever square is asked first: squares join.
        var a = Field([Stroke("cliff", "height_cliff", 50, (512, 512))]); var b = Field([Stroke("cliff", "height_cliff", 50, (512, 512))]);
        _ = b.In(560, 560, 600, 600).ToList();
        check(a.In(440, 440, 590, 590).SequenceEqual(b.In(440, 440, 590, 590)), "ledges: found the same whatever square is looked at first");

        // Walls stop: from outside up onto the plateau only by the road.
        check(plateau.Blocks(470.3, 500, .3) && !plateau.Blocks(500, 500, .3) && !plateau.Blocks(460, 500, .3), "ledges: a wall blocks its edge line, not the land above or below");
        var made = new ProjectRepository(Path.Combine(Path.GetTempPath(), "theend-ledges-" + Guid.NewGuid().ToString("N"))).Create(new() { Name = "Ledges", Width = side, Depth = side }).Project;
        var grassy = made with { Spaces = [made.Spaces[0] with { Ground = "grass" }] };
        // The hero starts in the middle of the map: the plateau for walking stands aside of it.
        bool Climbs(IReadOnlyList<TerrainStroke> strokes)
        {
            var game = new GameWorld(grassy with { TerrainStrokes = [.. strokes] });
            game.Input(new() { Type = "moveTo", X = 300, Z = 240 }); for (var t = 0; t < 3000; t++) game.Step();
            var below = game.State().Actors[0]; if (Math.Abs(below.X - 300) + Math.Abs(below.Z - 240) > 1) return false;
            game.Input(new() { Type = "moveTo", X = 300, Z = 300 }); for (var t = 0; t < 1200; t++) game.Step();
            var at = game.State().Actors[0]; return Math.Abs(at.X - 300) + Math.Abs(at.Z - 300) < 1;
        }
        var cliff = Stroke("cliff", "height_cliff", 30, (300, 300));
        check(!Climbs([cliff]) && Climbs([cliff, Stroke("road", "road", 3, (300, 230), (300, 300))]), "ledges: the hero cannot walk up a wall, but walks up by the road");

        // Drawing: the wall hangs below the edge facing the viewer; the far side shows only its edge; flat land stays as it was.
        LedgeSprite Solid(int w, int h, byte r, byte g, byte bl, double pivot) => new(w, h, [.. Enumerable.Range(0, w * h).SelectMany(_ => new byte[] { r, g, bl, 255 })], pivot);
        var art = new LedgeArt([("earth", "face", "mid", Solid(1024, 136, 200, 40, 40, 8)), ("earth", "face", "high", Solid(1024, 256, 200, 40, 40, 8)), ("earth", "lip", null, Solid(1024, 24, 40, 200, 40, 12)), ("earth", "foot", null, Solid(1024, 40, 40, 40, 200, 10))]);
        byte[] Picture(LedgeField field, double size, int pixels)
        {
            var p = Enumerable.Repeat(new byte[] { 120, 120, 120, 255 }, pixels * pixels).SelectMany(c => c).ToArray();
            LedgeRaster.Draw(p, 440, 440, size, pixels, field, art); return p;
        }
        var picture = Picture(plateau, 128, 512); // 4 points a metre
        (byte R, byte G, byte B) At(double x, double z) { var o = ((int)((z - 440) * 4) * 512 + (int)((x - 440) * 4)) * 4; return (picture[o], picture[o + 1], picture[o + 2]); }
        check(At(500, 531.2) is { R: > 130, G: < 60, B: < 60 }, $"ledges: the near wall hangs below its edge ({At(500, 531.2)})");
        check(At(500, 470.6).R < 150 && At(500, 500) == (120, 120, 120) && At(445, 445) == (120, 120, 120), $"ledges: the far wall shows no face, the plateau and the land around stay as they were ({At(500, 470.6)})");
        check(At(500, 529.5).G > 150, "ledges: the edge of grass lies along the top of the wall");
        check(Picture(plateau, 1024, 512).SequenceEqual(Enumerable.Repeat(new byte[] { 120, 120, 120, 255 }, 512 * 512).SelectMany(c => c)), "ledges: from far away (half a point a metre) the walls are not drawn, the light on slopes shows the land");

        // Cost: a big stretch of gentle land is looked over quickly.
        var watch = Stopwatch.StartNew(); var count = hill.In(0, 0, side, side).Count() + Field([Stroke("hill2", "height_raise", 200, (300, 300))]).In(0, 0, side, side).Count(); watch.Stop();
        check(count == 0 && watch.ElapsedMilliseconds < 1500, $"ledges: a square kilometre of gentle hills is looked over in {watch.ElapsedMilliseconds} ms");
    }
}
