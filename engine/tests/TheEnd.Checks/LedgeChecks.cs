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
        var twice = Field([Stroke("cliff", "height_cliff", 30, (500, 500)), Stroke("cliff2", "height_cliff", 30, (500, 500))]).In(400, 400, 600, 600).Where(l => l.Strength > .5).ToList();
        check(twice.Count > 100 && twice.All(l => l.Drop == 5), "ledges: two strokes of the cliff brush make one high wall, not two middle ones");

        // A long even slope is no staircase: a band of rock every ten metres up, in pieces, the slope between free.
        var ramp = new LedgeField(new Relief(HeightMap.FromMetres(64, 64, [.. Enumerable.Range(0, 64 * 64).Select(i => i % 64 * 16 * 1.4)]), [], side, side), (_, _) => TerrainMaterials.Find("grass"), side, side);
        var bands = ramp.In(300, 300, 420, 420).Where(l => (l.Strength + l.StrengthB) / 2 >= LedgeField.Stops).ToList();
        var rows = bands.Select(l => (l.AX + l.BX) / 2).OrderBy(x => x).Aggregate(new List<double>(), (list, x) => { if (list.Count == 0 || x - list[^1] > 4) list.Add(x); else list[^1] = x; return list; });
        var cover = bands.Sum(l => Math.Abs(l.BZ - l.AZ)) / (rows.Count * 120.0);
        var gentler = new LedgeField(new Relief(HeightMap.FromMetres(64, 64, [.. Enumerable.Range(0, 64 * 64).Select(i => i % 64 * 16 * .85)]), [], side, side), (_, _) => TerrainMaterials.Find("grass"), side, side).In(300, 300, 420, 420).Any();
        check(!gentler && rows.Count is >= 4 and <= 9 && cover is > .1 and < .7 && bands.All(l => l.Drop == 2.5), $"ledges: a slope of one in 1.2 has none; a very steep one a middle band of rock every 25 m up, in pieces ({rows.Count} bands over 120 m, {cover:P0} of their length stands)");

        // Which ledge: by the ground under it. A road through the edge leaves a way up.
        check(Field([Stroke("cliff", "height_cliff", 30, (500, 500))], "snow").In(400, 400, 600, 600).All(l => l.Biome == "snow")
            && Field([Stroke("cliff", "height_cliff", 30, (500, 500))], "desert").In(400, 400, 600, 600).All(l => l.Biome == "sandstone")
            && Field([Stroke("cliff", "height_cliff", 30, (500, 500))], "swamp").In(400, 400, 600, 600).All(l => l.Biome == "bank" && l.Drop <= 2.5),
            "ledges: snow, desert and swamp get their own ledges; banks are never high");
        var shoreStrokes = new[] { Stroke("cliff", "height_cliff", 30, (500, 500)), Stroke("lake", "water", 40, (500, 560)) };
        var shore = new CoverField(shoreStrokes, null, TerrainMaterials.Find("grass"), null, [], side, side);
        var byLake = new LedgeField(new Relief(null, shoreStrokes, side, side), shore.GroundAt, side, side).In(400, 400, 600, 600).ToList();
        check(byLake.Count > 50 && byLake.All(l => shore.GroundAt((l.AX + l.BX) / 2 + l.DownX * 3, (l.AZ + l.BZ) / 2 + l.DownZ * 3) is not { Water: true }),
            $"ledges: no wall stands with its foot in water, the water's edge draws that shore ({byLake.Count} pieces stand away from the lake)");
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
