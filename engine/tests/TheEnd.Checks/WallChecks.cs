using System.Diagnostics;
using System.Text.Json;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>Walls led by the mouse: the line, its stakes, and that nobody gets through.</summary>
static class WallChecks
{
    private static int serial; private static string Id() => "wall-" + ++serial;
    private static WorldPoint At(double x, double z) => new() { X = x, Z = z };
    /// <summary>A hand that shakes, along the given corners.</summary>
    private static List<WorldPoint> Hand(double shake, params (double X, double Z)[] corners)
    {
        var random = new Random(5); var made = new List<WorldPoint>();
        for (var i = 1; i < corners.Length; i++)
        {
            var (a, b) = (corners[i - 1], corners[i]); var parts = (int)Math.Ceiling(Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Z - b.Z, 2)) / .25);
            for (var k = i == 1 ? 0 : 1; k <= parts; k++) made.Add(At(a.X + (b.X - a.X) * k / parts + (random.NextDouble() - .5) * shake, a.Z + (b.Z - a.Z) * k / parts + (random.NextDouble() - .5) * shake));
        }
        return made;
    }
    private static WallLine Led(IReadOnlyList<WallLine> walls, List<WorldPoint> stroke, bool even = true) => Walls.Draw(walls, stroke, "palisade", even, Id)!.Put[0];
    private static bool Square(WallLine wall) => Walls.Sides(wall).All(s => s.A.X == s.B.X || s.A.Z == s.B.Z);

    public static void Run(Action<bool, string> check, string? drawTo = null)
    {
        // ---------- The hand ----------
        var straight = Led([], Hand(.5, (10, 20), (30, 21))); check(straight.Points.Count == 2 && Square(straight) && straight.Closed is null, "walls: a shaky line comes out as one straight wall");
        var yard = Led([], Hand(.4, (10, 10), (30, 10.6), (30.5, 24), (10.4, 24.4), (10.2, 10.9)));
        check(yard is { Closed: true, Points.Count: 4 } && Square(yard) && Math.Abs(Walls.Length(yard) - 68) < 3, $"walls: a yard drawn round by hand is a closed square one ({Walls.Length(yard):0} m, {yard.Points.Count} corners)");
        var rounded = Led([], Hand(.1, (10, 10), (19, 10), (19.8, 10.8), (20, 20))); check(rounded.Points.Count == 3 && Square(rounded), "walls: a corner taken round is a square corner");
        var slanted = Led([], Hand(.2, (10, 10), (20, 20))); check(slanted.Points.Count == 2 && !Square(slanted), "walls: a slanted wall stays slanted");
        var free = Led([], Hand(0, (10, 20), (30, 22)), false); check(Math.Abs(free.Points[1].Z - 22) < .01, "walls: with the straightening off the line is where the mouse went");
        check(Walls.Draw([], Hand(0, (10, 10), (10.3, 10)), "palisade", true, Id) is null, "walls: a click makes no wall");

        // ---------- Joining, wiping, dragging ----------
        var longer = Walls.Draw([straight], Hand(.1, (30.3, 20.4), (30.2, 30)), "palisade", true, Id)!;
        check(longer.Put is [{ Points.Count: 3 } grown] && grown.Id == straight.Id && longer.Gone.Count == 0 && Square(grown), "walls: drawn on from its end the wall grows, it is not a second one");
        var fence = Led([], Hand(0, (10, 10), (30, 10))); var branch = Led([fence], Hand(.1, (20.2, 10.4), (20, 18))); check(branch.Id != fence.Id && branch.Points[0].Z == 10, "walls: begun at the middle of a wall it stands right against it");
        var twin = Led([], Hand(0, (40, 10), (60, 10))); var bridge = Walls.Draw([fence, twin], Hand(.1, (30, 10), (40, 10)), "palisade", true, Id)!; check(bridge.Put is [{ Points.Count: 2 } whole] && Walls.Length(whole) == 50 && bridge.Gone.Count == 1, "walls: a gap drawn over makes one wall of two");
        var gap = Walls.Erase([yard], 20, yard.Points[2].Z, 1.2, Id); var gapped = gap.Put[0];
        check(gap.Put.Count == 1 && gap.Gone.Count == 0 && gapped.Id == yard.Id && gapped.Closed is null && Math.Abs(Walls.Length(yard) - Walls.Length(gapped) - 2.4) < .05, "walls: wiped once a closed yard has one way in, 2.4 m wide");
        var halves = Walls.Erase([fence], 20, 10, 1, Id); check(halves.Put.Count == 2 && halves.Put[0].Id == fence.Id && halves.Put[1].Id != fence.Id && Walls.Erase([fence], 20, 14, 1, Id).Empty && Walls.Erase([fence], 20, 10, 30, Id).Gone.Count == 1, "walls: wiped in the middle it is two, wiped beside it stays, wiped whole it is gone");
        var moved = Walls.Move([fence, twin, branch], branch.Points[0], At(20, 12)); check(moved.Put.Count == 1 && moved.Put[0].Points[0].Z == 12, "walls: a dragged corner takes along only the walls that have it");

        // ---------- The stakes ----------
        var stakes = Walls.Pieces([yard], 0, 0, 100, 100); var again = Walls.Pieces([yard with { Points = [.. yard.Points] }], 0, 0, 100, 100);
        check(Math.Abs(stakes.Count - Walls.Length(yard) / .2) < 5 && stakes.SequenceEqual(again) && stakes.Select(s => s.Look).Distinct().Count() == 8 && Walls.Pieces([yard], 0, 0, 20, 12).Count is > 40 and < 70, $"walls: {stakes.Count} stakes of 8 kinds, always the same, only those in view");
        var pack = Path.Combine(AppContext.BaseDirectory, "asset-packs", "walls-v1"); check(File.Exists(Path.Combine(pack, "palisade_stakes.png")) && File.Exists(Path.Combine(pack, "manifest.json")), "walls: the stakes are packed with the game");
        var many = Enumerable.Range(0, 200).Select(i => new WallLine { Id = "m" + i, Kind = "palisade", Points = [At(0, i * 10), At(500, i * 10)] }).ToList(); Walls.Pieces(many, 0, 0, 40, 30);
        var clock = Stopwatch.StartNew(); for (var i = 0; i < 100; i++) Walls.Pieces(many, 200, 900, 240, 930); var each = clock.Elapsed.TotalMilliseconds / 100; check(each < 2, $"walls: a frame among 100 km of walls takes {each:0.00} ms");

        // ---------- In the world ----------
        var field = StepsChecks.World(); var ring = new WallLine { Id = "ring", Kind = "palisade", Closed = true, Points = [At(14, 44), At(26, 44), At(26, 56), At(14, 56)] }; ActorState Hero(GameWorld w) => w.State().Actors[0];
        GameWorld Goes(ProjectDocument p, double seconds) { var w = new GameWorld(p); w.Input(new() { Type = "moveTo", X = 40, Z = 50 }); StepsChecks.For(w, seconds); return w; }
        var shut = field with { Walls = [ring] }; var inside = Hero(Goes(shut, 12)); check(inside.X < 26 && inside.Z is > 44 and < 56, "walls: nobody walks out of a closed yard");
        var opened = field with { Walls = Walls.Erase([ring], 20, 44, 1.2, Id).Put }; var walker = Goes(opened, 14); check(Math.Abs(Hero(walker).X - 40) < .3, "walls: with a way through on the far side the hero finds it");
        var jumper = new GameWorld(shut); jumper.Input(new() { Type = "moveTo", X = 40, Z = 50 }); while (Hero(jumper).X < 25) jumper.StepPart(); jumper.Input(new() { Type = "jump" }); StepsChecks.For(jumper, 1); check(Hero(jumper).X < 26, "walls: a palisade is not hopped over");
        var tilted = field with { Walls = [new() { Id = "t", Kind = "palisade", Points = [At(20, 40), At(40, 60)] }] }; var side = new GameWorld(tilted); check(!side.CanStand(30, 50) && !side.CanStand(39.8, 59.8) && side.CanStand(30, 52) && side.CanStand(32, 50), "walls: a slanted wall stops along its line, not in a box round it");
        var bow = new AttackDefinition { Id = "shot", Type = "shot", Damage = 10, WindupMs = 300, ActiveMs = 1, RecoveryMs = 300, Reach = 10, Speed = 20 };
        var range = field with { Items = [new() { Id = "bow", Name = "Лук", Kind = "weapon", Price = 1, Slot = "mainHand", TwoHanded = true, Attacks = [bow] }], Characters = [.. field.Characters.Select(c => c.Id == "bandit" ? c with { WeaponItemId = "bow", AggroRadius = 14 } : c)], Placements = [.. field.Placements, StepsChecks.Npc("bandit", 28, 50)] };
        double Left(ProjectDocument p) { var w = new GameWorld(p).Alerted(p); StepsChecks.For(w, 5); return Hero(w).Hp; }
        var bare = Left(range); var behind = Left(range with { Walls = [ring] }); check(bare < behind && behind == Hero(new GameWorld(range)).MaxHp, $"walls: an archer outside hits nobody inside (health {behind:0} against {bare:0} in the open)");
        check(CoverField.Clearings(shut).Count(c => Math.Abs(c.X - 26) < .01 && c.Z is > 44 and < 56) >= 6, "walls: no tree grows in a wall");

        // ---------- Kept ----------
        var root = Path.Combine(Path.GetTempPath(), "theend-walls-" + Guid.NewGuid().ToString("N"));
        try
        {
            var repository = new ProjectRepository(root); var made = repository.Create(new() { Name = "Стены", Width = 100, Depth = 100 }).Project; var before = ContractJson.Write(made); EditOperation Op(string type) => new() { Type = type, Name = null, Width = null, Depth = null, AssetId = null };
            ProjectDocument Do(params EditOperation[] ops) { repository.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = made.Id, ExpectedRevision = repository.Open(made.Id).Project.Revision, Type = "editor.batch", Operations = [.. ops] }); return repository.Open(made.Id).Project; }
            var put = Do(Op("wall.upsert") with { Wall = yard }, Op("wall.upsert") with { Wall = fence with { Id = "second" } }); var kept = new ProjectRepository(root).Open(made.Id).Project;
            var fewer = Do(Op("wall.remove") with { DefinitionId = "second" }); var refused = false; try { refused = Do(Op("wall.upsert")).Revision == fewer.Revision; } catch (InvalidDataException) { refused = true; }
            check(put.Walls.Count == 2 && kept.Walls[0].Points.SequenceEqual(yard.Points) && kept.Walls[0].Closed == true && fewer.Walls is [{ } one] && one.Id == yard.Id && refused, "walls: kept in the project, removed one by one, an empty order refused");
            check(GameplayRules.Diagnose(shut).Warnings.All(w => !w.Message.Contains("Частокол")) && GameplayRules.Diagnose(field with { Walls = [ring with { Points = [At(90, 50), At(120, 50)] }] }).Warnings.Any(w => w.Message.Contains("за краем")), "walls: one that stands off the map is told of");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }

        if (drawTo is null) return;
        // For the eye: a village fence led by a shaky hand, a way in wiped out, a slanted piece and a round pen without straightening.
        var circle = Enumerable.Range(0, 60).Select(i => (24 + 3.2 * Math.Cos(i * Math.Tau / 59), 12.5 + 2.6 * Math.Sin(i * Math.Tau / 59))).ToArray();
        List<WallLine> show = [Led([], Hand(.4, (3, 4), (17, 4.5), (17.3, 13), (3.3, 13.4), (3, 4.6)))]; show = Walls.Erase(show, 9, show[0].Points[2].Z, 1.3, Id).Over(show); show.Add(Led([], Hand(.1, circle), false)); show.Add(Led([], Hand(.1, (20.5, 3), (24, 5), (29, 5))));
        File.WriteAllText(drawTo, JsonSerializer.Serialize(Walls.Pieces(show, 0, 0, 40, 40).Select(p => new[] { p.X, p.Z, p.Look })));
    }
}
