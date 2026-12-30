using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>Stairs and ramps: set by a click on a cliff, walked by a click, closed at the sides, gone with the cliff.</summary>
public static class ClimbChecks
{
    public static void Run(Action<bool, string> check)
    {
        const double side = 400; var fists = new AttackProfile { Damage = 3, Range = 1.2, ArcDegrees = 90, WindupMs = 300, ActiveMs = 120, RecoveryMs = 300 };
        TerrainStroke Stroke(string id, string material, double radius, params (double X, double Z)[] points) => TerrainMaterials.Stroke(id, "world-main", material, radius, points.Select(p => new WorldPoint { X = p.X, Z = p.Z }));
        CharacterDefinition Person(string id, string role) => new() { Id = id, Name = id, Role = role, MaxHp = 1000, Armor = 0, MoveSpeed = 4, AggroRadius = role == "hostile" ? 60 : 0, RewardGold = 0, RewardXp = 0, Attack = fists };
        ProjectDocument Map(string ground, (double X, double Z) start, TerrainStroke[] strokes, (double X, double Z)? foe = null) => new()
        {
            SchemaVersion = 1, Id = "project-climb", Name = "Climb", Revision = 1, Spaces = [new() { Id = "world-main", Width = side, Depth = side, ChunkSize = 64, ReferenceAssetId = null, Ground = ground }], Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
            Characters = [Person("hero", "player"), Person("foe", "hostile")], Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = [] }, TerrainStrokes = [.. strokes],
            Placements = [new() { Id = "spawn", AssetId = "a", SpaceId = "world-main", X = start.X, Z = start.Z, Width = 2, Height = 2, Rotation = 0, Kind = "spawn" },
                .. foe is { } f ? new[] { new WorldPlacement { Id = "foe-1", AssetId = "a", SpaceId = "world-main", X = f.X, Z = f.Z, Width = 2, Height = 2, Rotation = 0, Kind = "npc", Overrides = new() { Links = new() { DefinitionId = "foe" } } } } : []]
        };
        ActorState Hero(GameWorld w) => w.State().Actors.Single(a => a.Id == "player");
        bool Walks(ProjectDocument map, (double X, double Z) to)
        {
            var w = new GameWorld(map); w.Input(new() { Type = "moveTo", X = to.X, Z = to.Z }); for (var i = 0; i < 1500 && Hero(w).Order != "none"; i++) w.Step(); var at = Hero(w); return Math.Abs(at.X - to.X) < .5 && Math.Abs(at.Z - to.Z) < .5;
        }
        LedgeField Field(string ground, params TerrainStroke[] strokes) => new(new Relief(null, strokes, side, side), (_, _) => TerrainMaterials.Find(ground), side, side);
        // A plateau whose front edge lies at z = 200: closed all along, so the only way up is the one that was set.
        TerrainStroke Cliff(string kind) => Stroke("c", kind, 40, (-60, 160), (460, 160));
        foreach (var (kind, height) in new[] { ("height_cliff", 2.5), ("height_cliff_high", 5.0) }) foreach (var material in new[] { "stairs", "ramp", "ramp_right", "ramp_left" })
        {
            var name = $"{material} of {height} m"; var cliff = Cliff(kind); var (put, remove, _) = ClimbKit.Click(Field("redstone", cliff), "world-main", "s", material, 200, 202);
            if (put is null) { check(false, $"climb: a click sets {name}"); continue; }
            var field = Field("redstone", cliff, put); var climb = field.Climbs.Count == 1 ? field.Climbs[0] : null; check(remove is null && climb is not null && climb.Drop == height && Math.Abs(climb.X - 200) < 1.5, $"climb: a click sets {name} on the wall nearest to it"); if (climb is null) continue;
            var foot = climb.Way[0]; (double, double) from = (foot.X, foot.Z + 5), to = (climb.X, climb.Z - 6);
            check(!Walks(Map("redstone", from, [cliff]), to) && Walks(Map("redstone", from, [cliff, put]), to), $"climb: only {name} leads the hero up");
            check(Walks(Map("redstone", to, [cliff, put]), from), $"climb: {name} leads down again");
            // Everybody else's way to the top: from the foot of the wall, without entering the foot of the way.
            var step = .2; var seen = new HashSet<(int, int)>(); var next = new Queue<(int X, int Z)>(); var world = new GameWorld(Map("redstone", (climb.X, climb.Z + 25), [cliff, put])); var mouth = climb.Way[0]; var through = false; var over = false;
            bool Free((int X, int Z) a, (int X, int Z) b) => !field.Blocks(a.X * step, a.Z * step, .3) && !field.Blocks(b.X * step, b.Z * step, .3);
            void Flood(bool shut)
            {
                seen.Clear(); next.Clear(); var first = ((int)Math.Round((climb.X + (climb.Mirrored() ? -1 : 1) * 26) / step), (int)Math.Round((climb.Z + 12) / step)); seen.Add(first); next.Enqueue(first); var top = false;
                while (next.TryDequeue(out var at)) { if (at.Z * step < climb.Z - 3) { top = true; break; } foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) { var n = (at.X + dx, at.Z + dz); double x = n.Item1 * step, z = n.Item2 * step; if (Math.Abs(x - climb.X) > 32 || z > climb.Z + 14 || shut && Math.Abs(x - mouth.X) < climb.Half + .5 && Math.Abs(z - mouth.Z) < 1 || seen.Contains(n) || !Free(at, n)) continue; seen.Add(n); next.Enqueue(n); } }
                if (shut) over = top; else through = top;
            }
            Flood(false); Flood(true); check(through && !over, $"climb: nobody gets onto {name} over its side or past it");
            check(field.In(climb.X - 1, climb.Z - 3, climb.X + 1, climb.Z + 3).Any(l => l.Open), $"climb: the wall is still drawn behind {name}");
        }
        // Clicks.
        {
            var cliff = Cliff("height_cliff"); var put = ClimbKit.Click(Field("grass", cliff), "world-main", "s", "stairs", 200, 201).Put!; var with = Field("grass", cliff, put);
            check(ClimbKit.Click(with, "world-main", "n", "stairs", put.Points[0].X, put.Points[0].Z + 1) is { Put: null, Remove: "s" }, "climb: a second click takes the stairs away");
            check(ClimbKit.Click(with, "world-main", "n", "ramp", put.Points[0].X, put.Points[0].Z + 1) is { Put: { Material: "ramp", Id: "n" }, Remove: "s" }, "climb: a click with another kind changes them");
            check(ClimbKit.Click(Field("grass", cliff), "world-main", "n", "stairs", 200, 260) is { Put: null, Remove: null } far && far.Say.Contains("рядом нет обрыва"), "climb: far from any cliff nothing is set, and the author is told why");
            check(ClimbKit.Click(Field("grass", cliff), "world-main", "n", "stairs", 200, 120) is { Put: null } back && back.Say.Contains("не на нас"), "climb: on the edge that looks away nothing is set, and the author is told why");
            check(Field("grass", cliff, put, Stroke("e", "erase", 12, (200, 200))).Climbs.Count == 0 && Field("grass", cliff, put, Stroke("w", "height_cliff", 20, (150, 205), (250, 205))).Climbs.Count == 0 && Field("grass", put).Climbs.Count == 0, "climb: without the edge they were made for the stairs are gone");
            check(Field("grass", cliff, put, Stroke("p", "pass", 2, (200, 210), (200, 190))).Climbs.Count == 0, "climb: a passage cut through the stairs takes their place");
            var wood = new CoverField([Stroke("f", "forest_leaf", 40, (200, 200)), cliff, put], null, TerrainMaterials.Find("grass"), null, [], side, side); check(!wood.Items(190, 190, 210, 215).Any(i => i.Footprint is { } f && Math.Abs(i.X - put.Points[0].X) < 1.2 + f.Radius && i.Z > 199 && i.Z < 203), "climb: a forest leaves the stairs free");
            var hunted = Map("grass", (200, 190), [cliff, put], (200, 212)); var chase = new GameWorld(hunted).Alerted(hunted); var reached = false; for (var i = 0; i < 900 && !reached; i++) { chase.Step(); reached = chase.State().Actors.Single(a => a.Id == "foe-1").Z < 197; } check(reached, "climb: an enemy finds the stairs too");
        }
        // How a cliff looks: no knife cut at a road, a wall seen from the side has a width, crumbs of high land have no walls.
        {
            var crossed = new LedgeField(new Relief(null, [Cliff("height_cliff_high")], side, side), (x, _) => TerrainMaterials.Find(Math.Abs(x - 200) < 3 ? "road" : "redstone"), side, side); var walls = crossed.In(150, 190, 250, 215).Where(l => l.DownZ > .5).ToList();
            double Of(double from, double to) => walls.Where(l => (l.AX + l.BX) / 2 is var x && x >= from && x < to).Select(l => l.At(.5)).DefaultIfEmpty(0).Average();
            double beside = Of(203.5, 205), middle = Of(206, 207), away = Of(214, 230); check(beside < .5 && beside < middle && middle < away && away > .95, $"cliff: toward a road the wall sinks into the ground ({beside:0.00}, {middle:0.00}, {away:0.00})");
            var plateau = Field("redstone", Stroke("p", "height_cliff_high", 40, (200, 100), (200, 300))); LedgeSprite Plain(byte red, int height) => new(256, height, [.. Enumerable.Range(0, 256 * height).SelectMany(_ => new byte[] { red, 40, 40, 255 })], 0);
            var art = new LedgeArt([("redrock", "face", "high", Plain(250, 240)), ("redrock", "face", "mid", Plain(250, 120))]); const int n = 512; const double size = 16; var picture = new byte[n * n * 4]; Array.Fill(picture, (byte)90); LedgeRaster.Draw(picture, 232, 192, size, n, plateau, art);
            var wide = Enumerable.Range(0, n).Count(x => picture[(n / 2 * n + x) * 4] > 150) * size / n; check(wide is > .8 and < 2.6, $"cliff: a wall seen from the side is {wide:0.0} m wide, not a line");
            check(!Field("redstone", Stroke("t", "height_cliff", 1, (200, 200), (201, 200))).In(180, 180, 220, 220).Any(), "cliff: a crumb of high land has no walls");
        }
        // The arch: its legs stop, the way between them is free; turned over, so are the legs.
        foreach (var mirrored in new[] { false, true })
        {
            var entry = new ComposerPackLibrary(ComposerPackLibrary.DefaultRoot()).Find("telfaren_arch_v1_redrock").Entry; var w = entry.WorldWidth; var h = entry.Height ?? w * entry.Aspect; check(Math.Abs(w - 15.8) < .2 && Math.Abs(h - 10.8) < .3, $"arch: it is {w:0.0} by {h:0.0} m, as it was drawn");
            var legs = ArchKit.Legs(200, 200, w, h, mirrored).OrderBy(l => l.X).ToArray(); double free = (legs[0].X + legs[0].HalfWidth + legs[1].X - legs[1].HalfWidth) / 2, gap = legs[1].X - legs[1].HalfWidth - legs[0].X - legs[0].HalfWidth;
            ProjectDocument Arch((double, double) from) { var map = Map("redstone", from, []); return map with { Prefabs = [new() { Id = "prefab-lib-telfaren_arch_v1_redrock", Name = "Арка", Kind = "decoration", Components = new() { Physics = new() { Shape = "circle", Solid = true, Width = 2, Depth = 2, Radius = 1 } } }], Placements = [.. map.Placements, new() { Id = "arch", PrefabId = "prefab-lib-telfaren_arch_v1_redrock", AssetId = "a", SpaceId = "world-main", X = 200, Z = 200, Width = w, Height = h, Rotation = 0, Kind = "object", FlipX = mirrored }] }; }
            double Longest(double x) { var world = new GameWorld(Arch((x, 212))); world.Input(new() { Type = "moveTo", X = x, Z = 194 }); double aside = 0; for (var i = 0; i < 900 && Hero(world).Order != "none"; i++) { world.Step(); aside = Math.Max(aside, Math.Abs(Hero(world).X - x)); } return Hero(world).Z < 195 ? aside : double.NaN; }
            check(gap > 4 && Longest(free) < .3 && legs.All(l => Longest(l.X) > .5), $"arch: the hero walks straight between its legs ({gap:0.0} m) and round each of them");
        }
        // The picture: the same whatever square it is painted in.
        {
            var cliff = Cliff("height_cliff"); var put = ClimbKit.Click(Field("redstone", cliff), "world-main", "s", "stairs", 200, 201).Put!; var field = Field("redstone", cliff, put); var stairs = new byte[224 * 160 * 4]; for (var i = 0; i < stairs.Length; i++) stairs[i] = i % 4 == 3 ? (byte)255 : (byte)(i / 4 % 224); var art = new ClimbArt([("redrock_stairs_mid_1", new(224, 160, stairs, 0))], new([]));
            byte[] Square(double x, double z, double size, int px) { var b = new byte[px * px * 4]; for (var i = 3; i < b.Length; i += 4) b[i] = 255; ClimbRaster.Draw(b, x, z, size, px, field, art); return b; }
            var whole = Square(192, 192, 16, 256); var right = Square(200, 192, 8, 128); var same = true; for (var y = 0; y < 128; y++) for (var x = 0; x < 128; x++) for (var c = 0; c < 3; c++) same &= whole[(y * 256 + 128 + x) * 4 + c] == right[(y * 128 + x) * 4 + c];
            check(same && whole.Where((_, i) => i % 4 < 3).Any(v => v > 0), "climb: the picture joins across the squares of the land"); check(Square(0, 0, 64, 128).Where((_, i) => i % 4 < 3).All(v => v == 0), "climb: nothing is drawn elsewhere");
            check(ClimbKit.Entries().Count() == 20 && ClimbKit.Entries().All(e => File.Exists(e.File)), "climb: the pictures are shipped with the game");
        }
    }
    private static bool Mirrored(this Climb c) => c.Material == "ramp_left";
}
