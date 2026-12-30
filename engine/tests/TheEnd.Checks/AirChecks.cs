using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>What Tel'faren got of its own: grounds in several drawings, ash and lava, the mist brush and the volcanoes.</summary>
public static class AirChecks
{
    public static void Run(Action<bool, string> check)
    {
        const double side = 400;
        TerrainStroke Stroke(string id, string material, double radius, params (double X, double Z)[] points) => TerrainMaterials.Stroke(id, "world-main", material, radius, points.Select(p => new WorldPoint { X = p.X, Z = p.Z }));

        // Several drawings of one ground: taken in turn, always the same one at the same place, the seams between them unseen.
        const int n = 64; TerrainTile Flat(byte v) { var b = new byte[n * n * 4]; for (var y = 0; y < n; y++) for (var x = 0; x < n; x++) { var rim = x < 4 || y < 4 || x >= n - 4 || y >= n - 4; var o = (y * n + x) * 4; b[o] = b[o + 1] = b[o + 2] = rim ? (byte)100 : v; b[o + 3] = 255; } return new(n, b); }
        var many = Flat(110) with { Others = [Flat(120), Flat(130)] }; var used = new Dictionary<int, int>(); var steady = true; var jump = 0;
        for (var cy = -10; cy < 10; cy++) for (var cx = -10; cx < 10; cx++) { var v = TerrainRaster.Sample(many, cx * n + 30, cy * n + 30, true).Item1; used[v] = used.GetValueOrDefault(v) + 1; steady &= v == TerrainRaster.Sample(many, cx * n + 34, cy * n + 28, true).Item1; }
        for (var i = -400.0; i < 400; i += .5) for (var k = -2; k < 2; k++) jump = Math.Max(jump, Math.Abs(TerrainRaster.Sample(many, k * n - .75, i, true).Item1 - TerrainRaster.Sample(many, k * n - .25, i, true).Item1));
        check(used.Count == 3 && used.Values.All(c => c > 90), $"variants: the three drawings of a ground are laid about equally often ({string.Join("/", used.Values)})");
        check(steady && jump == 0, "variants: one square of the land is one drawing, and nothing jumps at the seam");
        check(TerrainRaster.Sample(Flat(110), 30, 30, true) == (110, 110, 110), "variants: a ground with a single drawing is laid as before");
        foreach (var material in TerrainMaterials.All.Where(m => m.Tile is not null && TerrainMaterials.Variants(m.Tile).Any()))
        {
            var made = TerrainRaster.FullTexture(material, id => Flat(id.EndsWith("_v2") ? (byte)120 : id.EndsWith("_v3") ? (byte)130 : (byte)110)); if (made?.Others is not { Length: 2 } others) { check(false, $"variants: {material.Id} has its drawings"); continue; }
            var rim = Enumerable.Range(0, n).All(i => others.All(o => o.Rgba[i * 4] == made.Rgba[i * 4] && o.Rgba[i * n * 4] == made.Rgba[i * n * 4])); check(rim && TerrainRaster.AtDetail(material, made, 1).Others is { Length: 2 } small && small.All(o => o.Size == TerrainRaster.AtDetail(material, made, 1).Size), $"variants: {material.Id} keeps the same edges in all its drawings, near and far");
        }

        // Ash and lava.
        var asset = new[] { "ash", "lava" }.Select(TerrainMaterials.Find).ToArray(); check(asset.All(m => m is { Kind: "paint", TileMeters: > 20 }), "ash and lava are grounds of the brush");
        ProjectDocument Map(params TerrainStroke[] strokes) => new()
        {
            SchemaVersion = 1, Id = "project-air", Name = "Air", Revision = 1, Spaces = [new() { Id = "world-main", Width = side, Depth = side, ChunkSize = 64, ReferenceAssetId = null, Ground = "desert" }], Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
            Characters = [new() { Id = "hero", Name = "hero", Role = "player", MaxHp = 100, Armor = 0, MoveSpeed = 4, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = new() { Damage = 3, Range = 1.2, ArcDegrees = 90, WindupMs = 300, ActiveMs = 120, RecoveryMs = 300 } }], Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = [] }, TerrainStrokes = [.. strokes],
            Placements = [new() { Id = "spawn", AssetId = "a", SpaceId = "world-main", X = 200, Z = 200, Width = 2, Height = 2, Rotation = 0, Kind = "spawn" }]
        };
        var fire = new GameWorld(Map(Stroke("l", "lava", 20, (200, 200)), Stroke("a", "ash", 20, (300, 200)), Stroke("m", "mist", 30, (200, 200))));
        check(fire.TerrainDangerAt(200, 200) == 5 && fire.TerrainDangerAt(300, 200) == 0 && fire.CanStand(200, 200) && fire.CanStand(300, 200), "lava is dangerous, ash is not, both can be walked, and mist over lava changes nothing in it");

        // The wind of the desert: whirls, leaves, and where people live nothing of it.
        {
            double seen = 0, most = 0, met = 0; var before = 0; var same = true;
            for (var t = 0.0; t < 3600; t += .25)
            {
                var now = DesertWind.Devils(5000, 5000, 5044, 5024, t, (_, _) => true).ToList(); if (now.Count > 0) seen += .25; if (now.Count > before) met += now.Count - before; before = now.Count; most = Math.Max(most, now.Count);
                same &= now.SequenceEqual(DesertWind.Devils(5000, 5000, 5044, 5024, t, (_, _) => true)) && now.All(d => d.Frame is >= 0 and < DesertWind.DevilFrames && d.Next is >= 0 and < DesertWind.DevilFrames && d.Alpha is >= 0 and <= 1 && d.Tall is >= 6 and <= 10);
            }
            check(same && met is > 12 and < 60 && seen < 3600 * .25 && most <= 3, $"wind: in an hour in one place {met:0} whirls come by, {seen / 36:0}% of the time, {most:0} at once at the most");
            check(!DesertWind.Devils(0, 0, 4000, 4000, 100, (_, _) => false).Any() && !DesertWind.Devils(0, 0, 4000, 4000, 100, (_, _) => true, .5).Any() && !DesertWind.Scraps(0, 0, 4000, 4000, 100, (_, _) => true, .5).Any() && DesertWind.Scraps(0, 0, 400, 400, 100, (_, _) => true).Any(), "wind: none off dry land and none in the rain");
            check(DesertWind.Devils(0, 0, 4000, 4000, 100, (x, _) => x < 2000).All(d => d.X < 2000), "wind: a whirl never leaves the dry land");
            var map = Map(); map = map with { Zones = [new() { Id = "c", Name = "c", Type = "city", Shape = "circle", X = 100, Z = 100, Radius = 40 }, new() { Id = "l", Name = "l", Type = "location", Shape = "circle", X = 300, Z = 300, Radius = 40 }], Placements = [.. map.Placements, new() { Id = "h", AssetId = "a", PrefabId = "prefab-lib-village_v1_thatch_cottage", SpaceId = "world-main", X = 300, Z = 100, Width = 6, Height = 6, Rotation = 0, Kind = "object" }] };
            var lived = new LivedIn(map); check(lived.At(100, 135) && !lived.At(100, 145) && lived.At(325, 100) && !lived.At(340, 100) && !lived.At(300, 300) && !lived.At(200, 200), "wind: quiet in a city, in a village and near a house, not in the open desert");
        }

        // The mist.
        var mist = new MistField([Stroke("m", "mist", 60, (150, 200), (250, 200)), Stroke("e", "erase", 15, (200, 200)), Stroke("g", "desert", 60, (150, 200))]);
        check(mist.At(150, 200) > .95 && mist.At(200, 200) == 0 && mist.At(150, 300) == 0 && mist.At(230, 200) > .95, "mist lies where it was painted, not where it was rubbed out, and a ground painted later leaves it");
        var edge = true; for (var z = 200.0; z < 262; z += .5) edge &= Math.Abs(mist.At(150, z) - mist.At(150, z + .5)) < .12; check(edge, "the mist thins out toward its edge without a line");
        var banks = mist.Banks(130, 180, 190, 215, 100); var again = mist.Banks(130, 180, 190, 215, 100); var soon = mist.Banks(130, 180, 190, 215, 100.05);
        check(banks.Count is > 10 and < 160 && banks.SequenceEqual(again) && banks.Zip(banks.Skip(1)).All(p => p.First.Z <= p.Second.Z), $"mist: a screen has a modest number of banks, the same for the same moment, far ones first ({banks.Count})");
        check(Math.Abs(banks.Sum(b => b.Alpha) - soon.Sum(b => b.Alpha)) < banks.Count * .02 && banks.All(b => b.Alpha is > 0 and < .8), "mist: nothing flashes up or vanishes, and nothing is hidden wholly");
        check(mist.Banks(10, 10, 60, 60, 100).Count == 0 && new MistField([Stroke("g", "desert", 60, (150, 200))]).Empty, "mist: nothing is drawn where there is none");
        var clear = TerrainRaster.Render([], 100, 150, 100, 256, _ => Flat(110), TerrainMaterials.Find("desert")!, null, null, null); var fogged = (byte[])clear.Clone(); mist.Draw(fogged, 100, 150, 100, 256); var untouched = (byte[])clear.Clone(); mist.Draw(untouched, 0, 0, 100, 256);
        check(!fogged.SequenceEqual(clear) && untouched.SequenceEqual(clear), "mist: a pale haze shows on the map only where it lies");
        var plain = Stroke("d", "desert", 60, (200, 200)); byte[] Ground(params TerrainStroke[] s) => TerrainRaster.Render(s, 150, 150, 64, 128, _ => null, TerrainMaterials.Find("grass")!, null, null, null);
        check(Ground(plain).SequenceEqual(Ground(plain, Stroke("m", "mist", 40, (200, 200)))), "mist leaves the ground under it as it was");

        // The volcanoes. The library gives them as wide as they stand, not as wide as an ordinary mountain.
        var library = new ComposerPackLibrary(ComposerPackLibrary.DefaultRoot()); check(library.Find("telfaren_volcano_v1_old").Entry is { WorldWidth: > 300 and < 330, Height: > 150 and < 230 } && library.Find("telfaren_volcano_v1_low").Entry.WorldWidth is > 170 and < 200, "volcanoes: hundreds of metres wide in the library");
        foreach (var name in new[] { "old", "twin", "low" })
        {
            var id = "telfaren_volcano_v1_" + name; var craters = VolcanoKit.Craters(id);
            check(craters.Length == (name == "twin" ? 2 : 1) && craters.All(c => c.X is > .2 and < .9 && c.Y is > .05 and < .5 && c.Width is > .1 and < .5) && MountainShape.Of(id) is not null, $"volcano {name}: its craters smoke and its outline stops a walker");
        }
        check(VolcanoKit.Craters("mount_kit_v1_rock_crag_1").Length == 0 && VolcanoKit.Craters(null).Length == 0, "nothing but a volcano smokes");
        check(new[] { "silence_mist.png", "volcano_smoke.png" }.All(f => File.Exists(Path.Combine(VolcanoKit.Bundled, f))), "the pictures of mist and smoke are shipped with the game");
    }
}
