using System.Runtime.CompilerServices;
using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

public enum WallPartKind { Body, Merlon, TowerLow, TowerFloor, TowerTop, Watchtower, GateShade, GateLeaves, GateFront, SideLeaves, SideRoof, Post, Step }
/// <summary>
/// A part of a wall as it is drawn. X and Z are its place on the ground, Cos and Sin the way the wall goes there, From and To its length along that way
/// (metres from the place), High how far up it reaches.
/// </summary>
public sealed record WallPart(WallPartKind Kind, WallPlan Plan, double X, double Z, double Cos, double Sin, double From, double To, double High, object? Of = null);
/// <summary>A gate in its place: the way the wall goes there and half the width of the way through.</summary>
public sealed record GatePlace(WallGate Gate, double X, double Z, double Cos, double Sin, double Half)
{
    /// <summary>The wall runs from left to right here, so the gate looks at the viewer; otherwise one passes under it sideways.</summary>
    public bool Faces => Math.Abs(Cos) >= .7;
}
/// <summary>
/// A tower in its place. Dx and Dz: which way its door looks, towards the viewer where no wall is in the way, otherwise into the yard.
/// Exits: the ways the walls go off from it.
/// </summary>
public sealed record TowerPlace(WallTower Tower, double X, double Z, double Dx, double Dz, List<(double Cos, double Sin)> Exits)
{
    /// <summary>The threshold on the rim of the foot, and where one stands before it.</summary>
    public (double X, double Z) Sill => (X + Dx * Walls.TowerHalf * .96, Z + Dz * Walls.TowerFront);
    public (double X, double Z) Step => (X + Dx * 3.1, Z + Dz * 3.1);
    /// <summary>How wide the door is seen on the round wall: whole from the front, not at all from behind.</summary>
    public double Seen => Dz < .3 ? 0 : Dz;
}
/// <summary>Stairs: X and Z are the middle of the landing at the edge of the wall, Ux and Uz the way up, Ox and Oz the way off the wall.</summary>
public sealed record StairsPlace(WallStairs Stairs, double X, double Z, double Ux, double Uz, double Ox, double Oz, double High)
{
    public const double Wide = 2, Landing = 2, Run = 5; public const int Steps = 13;
    /// <summary>Along the way up from the foot, and off the wall.</summary>
    public (double Along, double Off) Local(double x, double z) => ((x - X) * Ux + (z - Z) * Uz + Run + Landing / 2, (x - X) * Ox + (z - Z) * Oz);
    public (double X, double Z) At(double along, double off) => (X + Ux * (along - Run - Landing / 2) + Ox * off, Z + Uz * (along - Run - Landing / 2) + Oz * off);
    public (double X, double Z) Foot => At(-.6, Wide / 2);
    public (double X, double Z) Top => At(Run + Landing / 2, -.4);
}
/// <summary>Everything that comes out of one line: sizes, sides, towers, gates, stairs.</summary>
public sealed class WallPlan
{
    public required WallLine Wall; public required WallKind Kind; public required double Thick; public required bool Walk; public required int Outer;
    public required List<TowerPlace> Towers; public required List<GatePlace> Gates; public required List<StairsPlace> Stairs;
    public double Height => Kind.Height;
}

/// <summary>What stands on the line of a wall besides the wall: towers, gates, stairs, and the way along its top.</summary>
public static partial class Walls
{
    /// <summary>The round stone tower, metres: half its width, how far its foot comes towards the viewer, and the floor inside.</summary>
    public const double TowerHalf = 2.73, TowerFront = 2.1, FloorHalf = 2.2, FloorDeep = 1.5, TowerSolid = 2.35;
    /// <summary>Half the opening of the gates and half the width of the gatehouse.</summary>
    public const double CastleGate = 1.12, GateHouse = 4, PalisadeGate = 1.05, PalisadeFrame = 1.8, GateHigh = 2.9;
    /// <summary>From the outer edge of the top to the way: the battlement; from the inner edge.</summary>
    public const double Parapet = .8, InnerEdge = .3, MerlonHigh = 1.3;
    private const double MerlonStep = 2.1, MerlonHalf = .65;

    private static readonly ConditionalWeakTable<WallLine, WallPlan> plans = [];
    public static WallPlan PlanOf(WallLine wall) => plans.GetValue(wall, Plan);
    public static double ThickOf(WallLine wall) => wall.Thick ?? KindOf(wall.Kind).Thick;
    /// <summary>Whether one walks on top: of stone, by the author's word, and wide enough for a person between the battlement and the edge.</summary>
    public static bool Walked(WallLine wall) => KindOf(wall.Kind).Stone && wall.Walk != false && ThickOf(wall) >= 1.8;

    private static WallPlan Plan(WallLine wall)
    {
        var kind = KindOf(wall.Kind); var thick = ThickOf(wall); var walk = Walked(wall); var gates = new List<GatePlace>(); var stairs = new List<StairsPlace>();
        // Going to the right of the screen, the left hand is up. A closed wall knows its outer side by the way it goes round.
        var outer = 1; if (wall.Closed == true) { double area = 0; foreach (var (a, b) in Sides(wall)) area += a.X * b.Z - b.X * a.Z; if (area < 0) outer = -1; }
        if (wall.Flip == true) outer = -outer;
        foreach (var gate in wall.Gates) if (Place(wall, gate.X, gate.Z) is { } at) gates.Add(new(gate, at.X, at.Z, at.Cos, at.Sin, kind.Stone ? CastleGate : PalisadeGate));
        if (walk) foreach (var own in wall.Stairs) if (Place(wall, own.X, own.Z) is { } at)
        {
            // By themselves they climb to the right, and along a wall that goes away from the viewer upwards.
            var up = Math.Abs(at.Cos) >= .7 ? Math.Sign(at.Cos) : -Math.Sign(at.Sin); if (own.Flip == true) up = -up;
            double ox = -at.Sin * outer, oz = at.Cos * outer; stairs.Add(new(own, at.X + ox * thick / 2, at.Z + oz * thick / 2, at.Cos * up, at.Sin * up, ox, oz, kind.Height));
        }
        return new() { Wall = wall, Kind = kind, Thick = thick, Walk = walk, Outer = outer, Gates = gates, Stairs = stairs, Towers = [.. wall.Towers.Select(t => Place(wall, t.X, t.Z) is { } at ? Tower(wall, t, at.X, at.Z, thick) : Tower(wall, t, t.X, t.Z, thick))] };
    }
    private static TowerPlace Tower(WallLine wall, WallTower tower, double x, double z, double thick)
    {
        var exits = new List<(double Cos, double Sin)>(); var here = Point(x, z); var sides = Sides(wall).ToList(); const double d = .70710678;
        foreach (var (a, b) in sides)
        {
            var far = Far(a, b); if (far < 1e-6 || Far(Foot(a, b, here), here) > .1) continue; double cos = (b.X - a.X) / far, sin = (b.Z - a.Z) / far;
            if (Far(b, here) > .5) exits.Add((cos, sin)); if (Far(a, here) > .5) exits.Add((-cos, -sin));
        }
        bool Free((double X, double Z) way) { var step = Point(x + way.X * 3.1, z + way.Z * 3.1); return sides.All(s => Far(Foot(s.A, s.B, step), step) >= thick / 2 + .4); }
        bool Inside((double X, double Z) way)
        {
            if (wall.Closed != true) return false; double px = x + way.X * 3.1, pz = z + way.Z * 3.1; var inside = false;
            foreach (var (a, b) in sides) if (a.Z > pz != b.Z > pz && px < (b.X - a.X) * (pz - a.Z) / (b.Z - a.Z) + a.X) inside = !inside; return inside;
        }
        (double X, double Z)[] ways = [(0, 1), (d, d), (-d, d), (1, 0), (-1, 0), (d, -d), (-d, -d), (0, -1)];
        var door = Free(ways[0]) ? ways[0] : ways.Where(Free).OrderByDescending(Inside).FirstOrDefault(ways[0]); return new(tower, x, z, door.X, door.Z, exits);
    }
    /// <summary>The nearest place on the line, and the way the wall goes there.</summary>
    public static (double X, double Z, double Cos, double Sin, double Along, double Length)? Place(WallLine wall, double x, double z)
    {
        (double, double, double, double, double, double)? best = null; var nearest = double.MaxValue; var at = Point(x, z);
        foreach (var (a, b) in Sides(wall)) { var far = Far(a, b); if (far < 1e-6) continue; var foot = Foot(a, b, at); if (Far(foot, at) is var off && off < nearest - 1e-6) { nearest = off; best = (foot.X, foot.Z, (b.X - a.X) / far, (b.Z - a.Z) / far, Far(a, foot), far); } }
        return best;
    }

    // ---------- What stops people ----------

    /// <summary>What stops people: straight lengths no longer than <paramref name="most"/> metres, open where a gate is. Each reaches a little into the next: end to end an arrow would find the crack.</summary>
    public static IEnumerable<WallSpan> Spans(WallLine wall, double most)
    {
        var plan = PlanOf(wall); var into = plan.Kind.Stone ? .1 : plan.Thick / 2; var sides = Sides(wall).ToList();
        for (var k = 0; k < sides.Count; k++)
        {
            var (a, b) = sides[k]; var far = Far(a, b); if (far < 1e-6) continue; double cos = (b.X - a.X) / far, sin = (b.Z - a.Z) / far;
            // At a corner the wall goes on by half its thickness, so the corner is whole.
            var joined = wall.Closed == true; double start = joined || k > 0 ? -plan.Thick / 2 : -into, end = far + (joined || k < sides.Count - 1 ? plan.Thick / 2 : into);
            foreach (var (from, to) in Around(plan, a.X, a.Z, cos, sin, start, end, g => g.Half))
            {
                var count = Math.Max(1, (int)Math.Ceiling((to - from) / most));
                for (var i = 0; i < count; i++)
                {
                    double left = from + (to - from) * i / count - (i > 0 ? into : 0), right = from + (to - from) * (i + 1) / count + (i < count - 1 ? into : 0), middle = (left + right) / 2;
                    yield return new(a.X + cos * middle, a.Z + sin * middle, (right - left) / 2, cos, sin);
                }
            }
        }
    }
    /// <summary>A length without the gates that stand on it.</summary>
    private static List<(double From, double To)> Around(WallPlan plan, double x, double z, double cos, double sin, double start, double end, Func<GatePlace, double> half)
    {
        var left = new List<(double From, double To)> { (start, end) };
        foreach (var gate in plan.Gates)
        {
            double along = (gate.X - x) * cos + (gate.Z - z) * sin, aside = -(gate.X - x) * sin + (gate.Z - z) * cos; if (Math.Abs(aside) > .05 || Math.Abs(gate.Cos * cos + gate.Sin * sin) < .99) continue;
            left = [.. left.SelectMany(p => new[] { (p.From, To: Math.Min(p.To, along - half(gate))), (From: Math.Max(p.From, along + half(gate)), p.To) }).Where(p => p.To - p.From > .02)];
        }
        return left;
    }

    // ---------- What is drawn ----------

    private static bool InTower(WallPlan plan, double x, double z, double more = 0) => plan.Towers.Any(t => Math.Pow((x - t.X) / (TowerHalf + more), 2) + Math.Pow((z - t.Z) / (TowerFront + more), 2) < 1);
    private static IEnumerable<WallPiece> PartsOf(WallPlan plan)
    {
        var wall = plan.Wall; double high = plan.Height, half = plan.Thick / 2; var sides = Sides(wall).ToList();
        if (plan.Kind.Stone)
        {
            for (var k = 0; k < sides.Count; k++)
            {
                var (a, b) = sides[k]; var far = Far(a, b); if (far < 1e-6) continue; double cos = (b.X - a.X) / far, sin = (b.Z - a.Z) / far; var joined = wall.Closed == true;
                double start = joined || k > 0 ? -half : 0, end = far + (joined || k < sides.Count - 1 ? half : 0); var count = Math.Max(1, (int)Math.Round(end - start));
                for (var i = 0; i < count; i++)
                {
                    double from = start + (end - start) * i / count, to = start + (end - start) * (i + 1) / count, middle = (from + to) / 2, x = a.X + cos * middle, z = a.Z + sin * middle;
                    if (InTower(plan, x, z, -.45)) continue;
                    var back = Math.Abs(cos) >= .3 ? z - half / Math.Abs(cos) : z - .5; // Behind this line one is behind the wall.
                    yield return new(x, back, 0, new(WallPartKind.Body, plan, a.X, a.Z, cos, sin, from, to, high));
                }
                // Battlements on the outer edge; the gatehouse has its own.
                var merlons = Math.Max(1, (int)Math.Round((end - start) / MerlonStep));
                for (var i = 0; i < merlons; i++)
                {
                    var at = start + (end - start) * (i + .5) / merlons; double off = half - .25, x = a.X + cos * at + sin * plan.Outer * off, z = a.Z + sin * at - cos * plan.Outer * off;
                    if (InTower(plan, x, z, .35) || plan.Gates.Any(g => g.Faces && z > g.Z && Math.Abs((x - g.X) * g.Cos + (z - g.Z) * g.Sin) < GateHouse + MerlonHalf * .6 && Math.Abs(-(x - g.X) * g.Sin + (z - g.Z) * g.Cos) < half + .1)) continue;
                    yield return new(x, z + OnTop, 0, new(WallPartKind.Merlon, plan, x, z, cos, sin, -MerlonHalf, MerlonHalf, high));
                }
            }
            foreach (var t in plan.Towers)
            {
                yield return new(t.X, t.Z, 0, new(WallPartKind.TowerLow, plan, t.X, t.Z, 1, 0, -TowerHalf, TowerHalf, high, t));
                yield return new(t.X, t.Z + .01, 0, new(WallPartKind.TowerFloor, plan, t.X, t.Z, 1, 0, -TowerHalf, TowerHalf, high, t));
                yield return new(t.X, t.Z + FloorDeep + OnTop + .1, 0, new(WallPartKind.TowerTop, plan, t.X, t.Z, 1, 0, -TowerHalf, TowerHalf, high, t));
            }
            foreach (var s in plan.Stairs)
                for (var i = 0; i <= StairsPlace.Steps; i++)
                {
                    double each = StairsPlace.Run / StairsPlace.Steps, from = i * each, to = i == StairsPlace.Steps ? StairsPlace.Run + StairsPlace.Landing : from + each; var (x, z) = s.At((from + to) / 2, StairsPlace.Wide / 2);
                    // Going off along the wall every step is as deep as the stairs are wide; going away from the viewer, as itself.
                    var back = z - (Math.Abs(s.Ux) >= .7 ? StairsPlace.Wide / 2 : (to - from) / 2);
                    yield return new(x, back, 0, new(WallPartKind.Step, plan, s.X, s.Z, s.Ux, s.Uz, from, to, high * Math.Min(1, (i + 1.0) / StairsPlace.Steps), s));
                }
        }
        else foreach (var t in plan.Towers) yield return new(t.X, t.Z + .5, 0, new(WallPartKind.Watchtower, plan, t.X, t.Z, 1, 0, -1.6, 1.6, 6, t));
        foreach (var g in plan.Gates)
        {
            if (g.Faces)
            {
                var front = plan.Kind.Stone ? half / Math.Abs(g.Cos) : 0;
                if (plan.Kind.Stone) yield return new(g.X, g.Z - front - .02, 0, new(WallPartKind.GateShade, plan, g.X, g.Z, g.Cos, g.Sin, -g.Half, g.Half, GateHigh, g));
                yield return new(g.X, g.Z + front - .04, 0, new(WallPartKind.GateLeaves, plan, g.X, g.Z + front, g.Cos, g.Sin, -g.Half, g.Half, GateHigh, g));
                yield return new(g.X, g.Z + front - .02, 0, new(WallPartKind.GateFront, plan, g.X, g.Z + front, g.Cos, g.Sin, -g.Half, g.Half, high, g));
            }
            else
            {
                if (plan.Kind.Stone) yield return new(g.X, g.Z + g.Half + .3, 0, new(WallPartKind.SideRoof, plan, g.X, g.Z, g.Cos, g.Sin, -g.Half - .8, g.Half + .8, high, g));
                else foreach (var side in (double[])[-1, 1]) yield return new(g.X, g.Z + side * g.Half, 0, new(WallPartKind.Post, plan, g.X, g.Z + side * g.Half, g.Cos, g.Sin, 0, 0, 1.4, g));
                foreach (var side in (double[])[-1, 1]) yield return new(g.X, g.Z + side * g.Half - .01, 0, new(WallPartKind.SideLeaves, plan, g.X, g.Z, g.Cos, g.Sin, side, side, GateHigh, g));
            }
        }
    }
    /// <summary>Whoever walks on top is drawn after the stone under them: this much deeper than their place.</summary>
    public const double OnTop = .6;

    // ---------- Putting things on the line ----------

    /// <summary>Towers of a new castle stand by themselves at its corners; the author takes away those not wanted.</summary>
    private static WallLine Cornered(WallLine wall)
    {
        if (!KindOf(wall.Kind).Stone) return wall;
        var towers = wall.Towers.ToList(); int n = wall.Points.Count; var closed = wall.Closed == true;
        for (var i = closed ? 0 : 1; i < (closed ? n : n - 1); i++)
        {
            WorldPoint p = wall.Points[(i + n - 1) % n], at = wall.Points[i], q = wall.Points[(i + 1) % n]; double la = Far(p, at), lb = Far(at, q); if (la < .1 || lb < .1) continue;
            var straight = ((at.X - p.X) * (q.X - at.X) + (at.Z - p.Z) * (q.Z - at.Z)) / la / lb; if (straight > .82 || towers.Any(t => Math.Sqrt(Math.Pow(t.X - at.X, 2) + Math.Pow(t.Z - at.Z, 2)) < 6)) continue;
            towers.Add(new() { Id = NewId("tower"), X = at.X, Z = at.Z });
        }
        return wall with { Towers = towers };
    }
    private static string NewId(string what) => what + "-" + Guid.NewGuid().ToString("N")[..10];
    /// <summary>After the line has changed: what stood on it moves to its new place, what has nothing under it any more goes.</summary>
    private static WallLine Settled(WallLine wall, double reach = .3)
    {
        (double X, double Z)? On(double x, double z) => Place(wall, x, z) is { } at && Math.Sqrt(Math.Pow(at.X - x, 2) + Math.Pow(at.Z - z, 2)) <= reach ? (Math.Round(at.X, 2), Math.Round(at.Z, 2)) : null;
        return wall with
        {
            Towers = [.. wall.Towers.SelectMany(t => On(t.X, t.Z) is { } at ? new[] { t with { X = at.X, Z = at.Z } } : [])],
            Gates = [.. wall.Gates.SelectMany(g => On(g.X, g.Z) is { } at && Room(wall, at.X, at.Z, GateRoom(wall)) is not null ? new[] { g with { X = at.X, Z = at.Z } } : [])],
            Stairs = [.. wall.Stairs.SelectMany(s => On(s.X, s.Z) is { } at && Room(wall, at.X, at.Z, 1.5) is not null ? new[] { s with { X = at.X, Z = at.Z } } : [])]
        };
    }
    /// <summary>No nearer to a tower than this: the gatehouse is wide where it faces the viewer.</summary>
    private static double TowerToGate(WallLine wall, double cos) => !KindOf(wall.Kind).Stone ? 3.2 : Math.Abs(cos) >= .7 ? GateHouse + TowerHalf - .4 : 4.5;
    private static double GateRoom(WallLine wall) => KindOf(wall.Kind).Stone ? CastleGate + .4 : PalisadeGate + .3;
    /// <summary>A place on one side of the wall with so much of the side left before and after it; null when the side is too short.</summary>
    private static (double X, double Z)? Room(WallLine wall, double x, double z, double before, double after = -1)
    {
        if (after < 0) after = before; if (Place(wall, x, z) is not { } at || at.Length < before + after) return null; var along = Math.Clamp(at.Along, before, at.Length - after) - at.Along;
        return (at.X + at.Cos * along, at.Z + at.Sin * along);
    }
    /// <summary>What is put by a click: a tower, a gate or stairs on the nearest wall within reach. A second click on it takes it away; on stairs, it turns them first.</summary>
    public static WallEdit? Click(IReadOnlyList<WallLine> walls, WorldPoint at, string what, double reach, Func<string, string>? newId = null)
    {
        newId ??= NewId; WallLine? wall = null; var nearest = reach;
        foreach (var w in walls)
        {
            if (what == "stairs" && !Walked(w) || Place(w, at.X, at.Z) is not { } on) continue; var far = Math.Sqrt(Math.Pow(on.X - at.X, 2) + Math.Pow(on.Z - at.Z, 2)) - (KindOf(w.Kind).Stone ? ThickOf(w) / 2 : 0); if (far <= nearest) (wall, nearest) = (w, far);
        }
        if (wall is null) return null;
        var place = Place(wall, at.X, at.Z)!.Value; double Off(double x, double z) => Math.Sqrt(Math.Pow(x - place.X, 2) + Math.Pow(z - place.Z, 2)); WallEdit Put(WallLine w) => new([w], []);
        switch (what)
        {
            case "tower":
                if (wall.Towers.Find(t => Off(t.X, t.Z) < 2.5) is { } tower) return Put(wall with { Towers = [.. wall.Towers.Where(t => t != tower)] });
                // Near a corner or an end it stands on it.
                var corner = Corner([wall], Point(place.X, place.Z), 2.5) ?? Round(Point(place.X, place.Z));
                if (wall.Gates.Any(g => Math.Sqrt(Math.Pow(g.X - corner.X, 2) + Math.Pow(g.Z - corner.Z, 2)) < TowerToGate(wall, place.Cos))) return null;
                return Put(wall with { Towers = [.. wall.Towers, new() { Id = newId("tower"), X = corner.X, Z = corner.Z }] });
            case "gate":
                if (wall.Gates.Find(g => Off(g.X, g.Z) < 2.5) is { } gate) return Put(wall with { Gates = [.. wall.Gates.Where(g => g != gate)] });
                if (Room(wall, place.X, place.Z, GateRoom(wall)) is not { } free || wall.Towers.Any(t => Math.Sqrt(Math.Pow(t.X - free.X, 2) + Math.Pow(t.Z - free.Z, 2)) < TowerToGate(wall, place.Cos)) || PlanOf(wall).Stairs.Any(s => s.Local(free.X, free.Z).Along is > -2 and < StairsPlace.Run + StairsPlace.Landing + 2 && Math.Abs(s.Local(free.X, free.Z).Off) < 4)) return null;
                return Put(wall with { Gates = [.. wall.Gates, new() { Id = newId("gate"), X = Math.Round(free.X, 2), Z = Math.Round(free.Z, 2), Open = true }] });
            case "stairs":
                if (wall.Stairs.Find(s => Off(s.X, s.Z) < 2) is { } old) return Put(old.Flip == true ? wall with { Stairs = [.. wall.Stairs.Where(s => s != old)] } : wall with { Stairs = [.. wall.Stairs.Select(s => s == old ? s with { Flip = true } : s)] });
                foreach (var flip in (bool[])[false, true])
                {
                    var stairs = new WallStairs { Id = newId("stairs"), X = Math.Round(place.X, 2), Z = Math.Round(place.Z, 2), Flip = flip ? true : null }; var next = wall with { Stairs = [.. wall.Stairs, stairs] };
                    var made = PlanOf(next).Stairs[^1]; double length = StairsPlace.Run + StairsPlace.Landing / 2; bool up = made.Ux * place.Cos + made.Uz * place.Sin > 0, open = wall.Closed != true;
                    if ((up ? place.Along - length : place.Length - place.Along - length) < (open ? 0 : ThickOf(wall) / 2 + StairsPlace.Wide) || (up ? place.Length - place.Along : place.Along) < 1.2) continue;
                    if (wall.Gates.Any(g => made.Local(g.X, g.Z).Along is > -2 and < StairsPlace.Run + StairsPlace.Landing + 1.5 && Math.Abs(made.Local(g.X, g.Z).Off) < 4)) continue;
                    return Put(next);
                }
                return null;
            default: return null;
        }
    }
    /// <summary>What is wrong with a wall that came from a file or a command; null when nothing is.</summary>
    public static string? Fault(WallLine wall)
    {
        var ids = wall.Towers.Select(t => t.Id).Concat(wall.Gates.Select(g => g.Id)).Concat(wall.Stairs.Select(s => s.Id)).ToList();
        return ids.Distinct(StringComparer.Ordinal).Count() != ids.Count ? "Повтор ID на стене." : null;
    }
}

/// <summary>The second floor of the world: where one can stand on top of the walls, on their stairs and in their towers.</summary>
public sealed class WallTops
{
    private enum Lies { Strip, Round, Stairs }
    private sealed record Area(Lies Kind, double X, double Z, double Cos, double Sin, double Half, double Low, double Up, double High, StairsPlace? Stairs = null);
    private readonly ChunkGrid<Area> areas = new(16); private readonly List<Area> all = [];
    public List<WallPlan> Plans { get; }
    /// <summary>Every way between the ground and the top: where it begins and where it ends, metres of walking, and whether it is a door of a tower.</summary>
    public List<(double X, double Z, double TopX, double TopZ, double Cost, bool Tower)> Ways { get; } = [];
    public bool Empty => all.Count == 0;
    public WallTops(IEnumerable<WallLine> walls)
    {
        Plans = [.. walls.Select(Walls.PlanOf)];
        foreach (var plan in Plans.Where(p => p.Walk))
        {
            var wall = plan.Wall; double half = plan.Thick / 2, outer = half - Walls.Parapet, inner = half - Walls.InnerEdge; var sides = Walls.Sides(wall).ToList(); bool Towered(WorldPoint p) => plan.Towers.Any(t => Math.Abs(t.X - p.X) < .1 && Math.Abs(t.Z - p.Z) < .1);
            for (var k = 0; k < sides.Count; k++)
            {
                var (a, b) = sides[k]; var far = Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Z - a.Z, 2)); if (far < 1e-6) continue; double cos = (b.X - a.X) / far, sin = (b.Z - a.Z) / far;
                double start = wall.Closed == true || k > 0 ? -outer : Towered(a) ? 0 : .4, end = far + (wall.Closed == true || k < sides.Count - 1 ? outer : Towered(b) ? 0 : -.4); if (end - start < .1) continue; var middle = (start + end) / 2;
                // Aside to the right is plus: the outer side is the left one when Outer is 1.
                var (low, up) = plan.Outer > 0 ? (-outer, inner) : (-inner, outer); Put(new(Lies.Strip, a.X + cos * middle, a.Z + sin * middle, cos, sin, (end - start) / 2, low, up, plan.Height), (end - start) / 2 + half);
            }
            foreach (var t in plan.Towers)
            {
                Put(new(Lies.Round, t.X, t.Z, 1, 0, Walls.FloorHalf, 0, Walls.FloorDeep, plan.Height), 3); Ways.Add((t.Step.X, t.Step.Z, t.X, t.Z, 8, true));
            }
            foreach (var s in plan.Stairs)
            {
                Put(new(Lies.Stairs, s.X, s.Z, s.Ux, s.Uz, 0, 0, 0, plan.Height, s), StairsPlace.Run + StairsPlace.Landing + 1); Ways.Add((s.Foot.X, s.Foot.Z, s.Top.X, s.Top.Z, StairsPlace.Run + 2, false));
            }
        }
        void Put(Area area, double reach) { all.Add(area); areas.Add(area, area.X, area.Z, reach); }
    }
    /// <summary>How high one stands above this place of the ground; null where there is nothing to stand on.</summary>
    public double? At(double x, double z)
    {
        double? best = null; if (all.Count == 0) return null;
        foreach (var a in areas.Near(x, z, 0)) if (HighAt(a, x, z) is { } h && (best is null || h > best)) best = h;
        return best;
    }
    private static double? HighAt(Area a, double x, double z)
    {
        double dx = x - a.X, dz = z - a.Z;
        switch (a.Kind)
        {
            case Lies.Strip: double along = dx * a.Cos + dz * a.Sin, aside = -dx * a.Sin + dz * a.Cos; return Math.Abs(along) <= a.Half && aside >= a.Low && aside <= a.Up ? a.High : null;
            case Lies.Round: return dx * dx / (a.Half * a.Half) + dz * dz / (a.Up * a.Up) <= 1 ? a.High : null;
            default:
                var (up, off) = a.Stairs!.Local(x, z); if (up < -.8 || off > StairsPlace.Wide - .3) return null;
                if (up <= StairsPlace.Run) return off < .3 ? null : a.High * Math.Max(0, up / StairsPlace.Run);
                return up <= StairsPlace.Run + StairsPlace.Landing - .3 && off >= -.6 ? a.High : null;
        }
    }
    /// <summary>The place on a wall drawn at a point of the picture: what is high is drawn as much above its place.</summary>
    public (double X, double Z, double Up)? Drawn(double x, double z)
    {
        if (all.Count == 0) return null;
        for (var h = 5.0; h > .2; h -= .05) if (At(x, z + h) is { } high && Math.Abs(high - h) <= .06) return (x, z + high, high);
        return null;
    }
    /// <summary>The same for somebody set on a wall by hand: the nearest place where they can stand.</summary>
    public (double X, double Z, double Up)? Nearest(double x, double z, double reach = 5)
    {
        for (var r = 0.0; r <= reach; r += .25)
            for (int i = 0, n = Math.Max(1, (int)(r * 12)); i < n; i++) if (Drawn(x + Math.Cos(i * Math.Tau / n) * r, z + Math.Sin(i * Math.Tau / n) * r) is { Up: > 4 } found) return found;
        return null;
    }

    // ---------- The rooms at the foot of the towers ----------
    public const string TowerDoor = "door-", TowerLadder = "ladder-", TowerHatch = "hatch-", TowerRoom = "room-";
    private static readonly ConditionalWeakTable<ProjectDocument, ProjectDocument> housed = [];
    /// <summary>The project with a room for every stone tower. The rooms are not saved: they come with the towers.</summary>
    public static ProjectDocument Housed(ProjectDocument project) => housed.GetValue(project, p =>
    {
        var towers = p.Walls.Select(Walls.PlanOf).Where(w => w.Walk).SelectMany(w => w.Towers).ToList(); if (towers.Count == 0 || p.Rooms.Any(r => r.Id == TowerRoom + towers[0].Tower.Id)) return p;
        return p with { Rooms = [.. p.Rooms, .. towers.Select((t, i) => new RoomDefinition { Id = TowerRoom + t.Tower.Id, Name = "Башня", Kind = "forge", X = -200.0 * (i + 1), Z = 500, Width = 6, Depth = 4.5 })] };
    });
    private static readonly DoorShape Whole = new() { PictureId = "-", X = 0, Y = 0, Width = 1, Height = 1, Arch = "round", Hinge = "none" };
    /// <summary>The doors of the towers: from the ground into the room, by the ladder up, and by the hatch down again.</summary>
    public static IEnumerable<WorldDoor> DoorsOf(ProjectDocument project)
    {
        foreach (var plan in project.Walls.Select(Walls.PlanOf).Where(w => w.Walk)) foreach (var t in plan.Towers)
        {
            var id = t.Tower.Id; var room = project.Rooms.Find(r => r.Id == TowerRoom + id); yield return new(TowerDoor + id, "Башня", Whole, t.Sill.X - .65, t.Sill.Z - 2.44, 1.3, 2.44, false, TowerRoom + id) { Step = t.Step };
            if (room is null) continue;
            yield return new(TowerLadder + id, "Лестница наверх", Whole with { Arch = "flat" }, room.X + room.Width / 2 - .55, room.Z + .25 - 3.03, 1.1, 3.03, false, null);
            yield return new(TowerHatch + id, "Люк вниз", Whole with { Arch = "flat" }, t.X - .55, t.Z - .75 - plan.Height - .35, 1.1, .7, false, TowerRoom + id) { Up = plan.Height };
        }
    }
}
