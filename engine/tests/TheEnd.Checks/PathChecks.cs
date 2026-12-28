using System.Diagnostics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;

/// <summary>Walking round houses instead of standing at the wall.</summary>
static class PathChecks
{
    public static void Run(Action<bool, string> check)
    {
        var fists = new AttackProfile { Damage = 3, Range = 1.2, ArcDegrees = 90, WindupMs = 300, ActiveMs = 120, RecoveryMs = 300 };
        CharacterDefinition Person(string id, string role, double aggro) => new() { Id = id, Name = id, Role = role, MaxHp = 1000, Armor = 0, MoveSpeed = 4, AggroRadius = aggro, RewardGold = 0, RewardXp = 0, Attack = fists };
        WorldPlacement Place(string id, string kind, double x, double z, string? who = null) => new() { Id = id, AssetId = "a", SpaceId = "world-main", X = x, Z = z, Width = 2, Height = 2, Rotation = 0, Kind = kind, Overrides = who is null ? null : new() { Links = new() { DefinitionId = who } } };
        WorldPlacement Wall(string id, double x, double z, double width, double depth) => Place(id, "object", x, z) with { Overrides = new() { Physics = new() { Solid = true, Shape = "box", Width = width, Depth = depth, Radius = width / 2 } } };
        GameWorld World(double foeX, double foeZ, params WorldPlacement[] walls) { var made = Map(foeX, foeZ, walls); return new GameWorld(made).Alerted(made); }
        ProjectDocument Map(double foeX, double foeZ, WorldPlacement[] walls) => new()
        {
            SchemaVersion = 1, Id = "project-paths", Name = "Paths", Revision = 1, Spaces = [new() { Id = "world-main", Width = 80, Depth = 60, ChunkSize = 64, ReferenceAssetId = null }], Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
            Characters = [Person("hero", "player", 0), Person("foe", "hostile", 40)], Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = [] },
            Placements = [Place("spawn", "spawn", 30, 30), Place("foe-1", "npc", foeX, foeZ, "foe"), .. walls]
        };
        ActorState Who(GameWorld w, string id) => w.State().Actors.Single(a => a.Id == id);
        double Gap(GameWorld w) { var h = Who(w, "player"); var f = Who(w, "foe-1"); return Math.Sqrt(Math.Pow(h.X - f.X, 2) + Math.Pow(h.Z - f.Z, 2)); }
        int Until(GameWorld w, Func<bool> done, int most) { var i = 0; for (; i < most && !done(); i++) w.Step(); return i; }

        // The house of the author's picture: eleven metres wide, five deep, the enemy straight behind it.
        var house = Wall("house", 36, 30, 5, 11); var chase = World(42, 30, house); var took = Until(chase, () => Gap(chase) < 1.7, 300);
        check(took < 300, $"paths: an enemy straight behind a house comes round it ({took / 30.0:0.0} s)");
        var twin = World(42, 30, house); for (var i = 0; i < took; i++) twin.Step();
        check((Who(twin, "foe-1").X, Who(twin, "foe-1").Z) == (Who(chase, "foe-1").X, Who(chase, "foe-1").Z), "paths: the same world gives the same way");

        // The hero by a click: over the house, and into it.
        var walk = World(79, 59, house); walk.Input(new() { Type = "moveTo", X = 42, Z = 31 }); took = Until(walk, () => Who(walk, "player").Order == "none", 300);
        check(Math.Abs(Who(walk, "player").X - 42) < .2 && Math.Abs(Who(walk, "player").Z - 31) < .2, $"paths: the hero walks round a house to where the player clicked ({took / 30.0:0.0} s)");
        var into = World(79, 59, house); into.Input(new() { Type = "moveTo", X = 36, Z = 30 }); took = Until(into, () => Who(into, "player").Order == "none", 300);
        check(took < 300 && into.CanStand(Who(into, "player").X, Who(into, "player").Z) && Who(into, "player").X < 33.5, "paths: a click into a house ends at its near wall, not in walking back and forth");
        // A round rock right on the line: the way that keeps close to it does not get caught on it.
        foreach (var off in (double[])[0, .1, -.7])
        {
            var rock = World(79, 59, Place("rock", "object", 36, 30 + off) with { Overrides = new() { Physics = new() { Solid = true, Shape = "circle", Width = 3, Depth = 3, Radius = 1.5 } } });
            rock.Input(new() { Type = "moveTo", X = 42, Z = 30 }); Until(rock, () => Who(rock, "player").Order == "none", 200);
            check(Math.Abs(Who(rock, "player").X - 42) < .2, $"paths: round a rock {off:0.0} m off the line (x {Who(rock, "player").X:0.0})");
        }
        // A bay open away from the enemy: sliding along the wall never leaves it.
        var bay = World(44, 30, Wall("back", 38, 30, 1, 12), Wall("north", 41, 24.5, 6, 1), Wall("south", 41, 35.5, 6, 1)); took = Until(bay, () => Gap(bay) < 1.7, 450);
        check(took < 450, $"paths: out of a yard whose open side is the far one ({took / 30.0:0.0} s)");
        // A palisade so long that one look is not enough: the search goes on over several steps, and the mouth of the pocket is behind the back.
        var longWall = World(44, 30, Wall("back", 38, 30, 1, 42), Wall("north", 48, 9.5, 20, 1), Wall("south", 48, 50.5, 20, 1)); took = Until(longWall, () => Gap(longWall) < 1.7, 1500);
        check(took < 1500, $"paths: a long way round a palisade is found ({took / 30.0:0.0} s)");
        // No way at all: it costs little and nobody goes through a wall.
        GameWorld Shut() => World(44, 30, Wall("w", 41, 30, 1, 8), Wall("e", 48, 30, 1, 8), Wall("n", 44.5, 26, 8, 1), Wall("s", 44.5, 34, 8, 1));
        var shut = Shut(); for (var i = 0; i < 30; i++) shut.Step(); var clock = Stopwatch.StartNew(); for (var i = 0; i < 300; i++) shut.Step(); var each = clock.Elapsed.TotalMilliseconds / 300; var foe = Who(shut, "foe-1");
        check(foe.X is > 41 and < 48 && foe.Z is > 26 and < 34, "paths: a shut yard stays shut");
        // The other way round the search runs over the whole of its field.
        var worst = World(79, 59, house, Wall("w", 9, 30, 1, 8), Wall("e", 16, 30, 1, 8), Wall("n", 12.5, 26, 8, 1), Wall("s", 12.5, 34, 8, 1)); worst.Step(); var most = double.MaxValue; // The best of four tries: other programs on the machine are not what is measured.
        for (var n = 0; n < 5; n++) { worst.Input(new() { Type = "moveTo", X = 12, Z = 30 }); var dearest = 0.0; for (var i = 0; i < 90; i++) { clock.Restart(); worst.Step(); dearest = Math.Max(dearest, clock.Elapsed.TotalMilliseconds); } if (n > 0) most = Math.Min(most, dearest); }
        check(each < 2 && most < 33, $"paths: no way there costs {each:0.00} ms a step, the dearest search {most:0.0} ms");
        check(!worst.CanStand(9, 30) && Who(worst, "player").X > 16, "paths: the hero does not get into a shut yard either");
    }
}
