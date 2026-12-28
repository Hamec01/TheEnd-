using System.Runtime.CompilerServices;
using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>What a wall is made of. Step is the distance between its stakes, metres.</summary>
public sealed record WallKind(string Id, string Name, double Height, double Thick, double Step, int Looks)
{
    /// <summary>Stone, with a way along its top; otherwise a row of stakes.</summary>
    public bool Stone => Step == 0;
}
/// <summary>One stake: where it stands and which drawing it is. Or a part of a stone wall; then Z is only its depth among everything else that stands.</summary>
public readonly record struct WallPiece(double X, double Z, int Look, WallPart? Part = null);
/// <summary>A straight length of wall: its middle, its half length and the direction it goes.</summary>
public readonly record struct WallSpan(double X, double Z, double Half, double Cos, double Sin);
/// <summary>What a stroke does to the walls: those made or changed, and those that are gone.</summary>
public sealed record WallEdit(List<WallLine> Put, List<string> Gone)
{
    public bool Empty => Put.Count == 0 && Gone.Count == 0;
    public List<WallLine> Over(IReadOnlyList<WallLine> walls) { var put = Put.Select(w => w.Id).Concat(Gone).ToHashSet(); return [.. walls.Where(w => !put.Contains(w.Id)), .. Put]; }
}

/// <summary>
/// Walls are lines on the ground. Everything else comes from the line: the stakes drawn, what stops people and arrows, where no tree grows.
/// The camera never turns, so a side wall needs no pictures of its own: the stakes simply stand one before another.
/// </summary>
public static partial class Walls
{
    public static readonly WallKind[] Kinds = [new("palisade", "Частокол", 1.75, .3, .2, 8), new("castle", "Крепость", 5, 3, 0, 0)];
    public static WallKind KindOf(string id) => Array.Find(Kinds, k => k.Id == id) ?? Kinds[0];
    /// <summary>How near an end or a corner of a standing wall a new one joins it, metres.</summary>
    public const double Joins = 1;
    public const int MostPoints = 400;
    private const double Wobble = .6, Shortest = .6, RoundCorner = 1.8;

    // ---------- What comes out of a line ----------

    private sealed class Shape { public required WallPiece[] Pieces; public double Left, Top, Right, Bottom; }
    private static readonly ConditionalWeakTable<WallLine, Shape> shapes = [];
    public static IEnumerable<(WorldPoint A, WorldPoint B)> Sides(WallLine wall)
    {
        for (var i = 1; i < wall.Points.Count; i++) yield return (wall.Points[i - 1], wall.Points[i]);
        if (wall.Closed == true && wall.Points.Count > 2) yield return (wall.Points[^1], wall.Points[0]);
    }
    public static double Length(WallLine wall) => Sides(wall).Sum(s => Far(s.A, s.B));
    /// <summary>The stakes in a rectangle, from far to near. They are worked out once for a line.</summary>
    public static List<WallPiece> Pieces(IEnumerable<WallLine> walls, double left, double top, double right, double bottom)
    {
        var found = new List<WallPiece>();
        foreach (var wall in walls)
        {
            var shape = shapes.GetValue(wall, Build); if (shape.Right < left - 5 || shape.Left > right + 5 || shape.Bottom < top - 5 || shape.Top > bottom + 9) continue;
            foreach (var piece in shape.Pieces) if (piece.Part is null ? piece.X >= left && piece.X <= right && piece.Z >= top && piece.Z <= bottom : piece.X >= left - 5 && piece.X <= right + 5 && piece.Z >= top - 5 && piece.Z <= bottom + 9) found.Add(piece);
        }
        found.Sort((a, b) => a.Z != b.Z ? a.Z.CompareTo(b.Z) : a.X.CompareTo(b.X)); return found;
    }
    private static Shape Build(WallLine wall)
    {
        var kind = KindOf(wall.Kind); var made = new List<WallPiece>(); var plan = PlanOf(wall);
        if (!kind.Stone)
        {
            foreach (var (a, b) in Sides(wall))
            {
                var count = Math.Max(1, (int)Math.Round(Far(a, b) / kind.Step));
                for (var i = 0; i < count; i++) Stand(a.X + (b.X - a.X) * i / count, a.Z + (b.Z - a.Z) * i / count);
            }
            if (wall.Closed != true) Stand(wall.Points[^1].X, wall.Points[^1].Z);
        }
        made.AddRange(PartsOf(plan));
        return new() { Pieces = [.. made], Left = wall.Points.Min(p => p.X) - 1, Right = wall.Points.Max(p => p.X) + 1, Top = wall.Points.Min(p => p.Z) - 1, Bottom = wall.Points.Max(p => p.Z) + 1 };
        // The look goes by the place, so mending one end does not reshuffle the rest; a hair of depth keeps a row from being a ruler and its order steady.
        void Stand(double x, double z)
        {
            foreach (var gate in plan.Gates) if (Math.Abs((x - gate.X) * gate.Cos + (z - gate.Z) * gate.Sin) < gate.Half + .12 && Math.Abs(-(x - gate.X) * gate.Sin + (z - gate.Z) * gate.Cos) < .3) return;
            var hash = (uint)HashOf((long)Math.Round(x * 100), (long)Math.Round(z * 100)); made.Add(new(x, z + (hash / 97 % 1000 / 1000.0 - .5) * .04, (int)(hash % (uint)kind.Looks)));
        }
    }
    private static int HashOf(long x, long z) { unchecked { var h = (ulong)x * 0x9E3779B97F4A7C15UL ^ (ulong)z * 0xC2B2AE3D27D4EB4FUL; h ^= h >> 29; h *= 0xBF58476D1CE4E5B9UL; return (int)(h >> 33); } }
    // ---------- The brush ----------

    /// <summary>
    /// A wall by a stroke of the mouse: the shaking of the hand is taken out, with <paramref name="even"/> what is nearly straight becomes straight and
    /// a corner square. A stroke that comes back to its start closes; one that begins or ends at a standing wall joins it. Null: too short to be a wall.
    /// </summary>
    public static WallEdit? Draw(IReadOnlyList<WallLine> walls, IReadOnlyList<WorldPoint> stroke, string kind, bool even, Func<string> newId)
    {
        if (stroke.Count < 2) return null;
        WorldPoint? from = Near(walls, stroke[0], Joins), to = Near(walls, stroke[^1], Joins); double drawn = 0; for (var i = 1; i < stroke.Count; i++) drawn += Far(stroke[i - 1], stroke[i]);
        var points = stroke.ToList(); if (from is not null) points[0] = from; if (to is not null) points[^1] = to;
        var closed = drawn > 5 && Far(points[0], points[^1]) <= 1.5 && (from is null || to is null || Same(from, to));
        if (closed) points[^1] = points[0]; else if (Far(points[0], points[^1]) < Shortest && drawn < 5) return null;
        points = Simple(points, Wobble); if (closed) points.RemoveAt(points.Count - 1);
        if (even) points = Even(points, closed, from, closed ? null : to);
        points = Clean(points, closed); if (closed && points.Count < 3) closed = false;
        if (points.Count < 2 || points.Count > MostPoints) return null;
        var line = new WallLine { Id = newId(), Kind = kind, Closed = closed ? true : null, Points = points };
        if (Length(line) < Shortest) return null;
        if (closed) return new([Cornered(line)], []);
        // Going on from the end of a wall of the same kind makes it longer instead of starting another.
        var gone = new List<string>();
        foreach (var last in (bool[])[false, true])
        {
            var end = last ? line.Points[^1] : line.Points[0];
            var next = walls.FirstOrDefault(w => w.Closed != true && w.Kind == kind && !gone.Contains(w.Id) && w.Id != line.Id && (Same(w.Points[0], end) || Same(w.Points[^1], end)));
            if (next is null || next.Points.Count + line.Points.Count > MostPoints) continue;
            var other = next.Points.ToList(); if (Same(other[^1], end) == last) other.Reverse();
            var together = last ? [.. line.Points, .. other.Skip(1)] : other.Concat(line.Points.Skip(1)).ToList();
            gone.Add(next.Id); line = next with { Points = together, Towers = [.. line.Towers, .. next.Towers], Gates = [.. line.Gates, .. next.Gates], Stairs = [.. line.Stairs, .. next.Stairs] };
        }
        if (line.Points.Count > 3 && Same(line.Points[0], line.Points[^1])) line = line with { Points = [.. line.Points.SkipLast(1)], Closed = true };
        line = Cornered(line with { Points = Clean(line.Points, line.Closed == true) });
        return new([line], [.. gone.Where(id => id != line.Id)]);
    }
    /// <summary>The corner, or the place on a wall, within reach; corners first.</summary>
    public static WorldPoint? Near(IReadOnlyList<WallLine> walls, WorldPoint at, double reach)
    {
        if (Corner(walls, at, reach) is { } corner) return corner;
        WorldPoint? best = null; var nearest = reach;
        foreach (var wall in walls)
            foreach (var (a, b) in Sides(wall))
            {
                if (Math.Min(a.X, b.X) - reach > at.X || Math.Max(a.X, b.X) + reach < at.X || Math.Min(a.Z, b.Z) - reach > at.Z || Math.Max(a.Z, b.Z) + reach < at.Z) continue;
                var foot = Foot(a, b, at); if (Far(foot, at) is var far && far <= nearest) (best, nearest) = (foot, far);
            }
        return best;
    }
    public static WorldPoint? Corner(IReadOnlyList<WallLine> walls, WorldPoint at, double reach)
    {
        WorldPoint? best = null; var nearest = reach;
        foreach (var wall in walls) foreach (var p in wall.Points) if (Math.Abs(p.X - at.X) <= nearest && Far(p, at) is var far && far <= nearest) (best, nearest) = (p, far);
        return best;
    }
    /// <summary>Wipes a round place out of the walls: a way through, or a wall cut in two.</summary>
    public static WallEdit Erase(IReadOnlyList<WallLine> walls, double x, double z, double radius, Func<string> newId)
    {
        var edit = new WallEdit([], []); var middle = Point(x, z);
        foreach (var wall in walls)
        {
            var parts = new List<List<WorldPoint>>(); List<WorldPoint>? now = null; var cut = false;
            foreach (var (a, b) in Sides(wall))
            {
                var far = Far(a, b); if (far < 1e-6) continue; var foot = ((x - a.X) * (b.X - a.X) + (z - a.Z) * (b.Z - a.Z)) / far; var aside = Far(Point(a.X + (b.X - a.X) * foot / far, a.Z + (b.Z - a.Z) * foot / far), middle);
                var half = aside < radius ? Math.Sqrt(radius * radius - aside * aside) : -1; double enter = Math.Max(0, foot - half), leave = Math.Min(far, foot + half);
                if (half < 0 || leave - enter < 1e-4) { (now ??= Begin(a)).Add(b); continue; }
                cut = true; if (enter > 1e-4) (now ??= Begin(a)).Add(On(a, b, enter / far)); now = null;
                if (leave < far - 1e-4) { now = Begin(On(a, b, leave / far)); now.Add(b); }
            }
            if (!cut) continue;
            if (wall.Closed == true && parts.Count > 1 && now is not null && Same(parts[0][0], wall.Points[0]) && Same(now[^1], wall.Points[0])) { now.AddRange(parts[0].Skip(1)); parts.RemoveAt(0); }
            var left = parts.Select(p => Clean(p, false)).Where(p => p.Count > 1).Select(p => Settled(wall with { Closed = null, Points = p })).Where(w => Length(w) >= Shortest).ToList();
            if (left.Count == 0) edit.Gone.Add(wall.Id); else for (var i = 0; i < left.Count; i++) edit.Put.Add(i == 0 ? left[i] : left[i] with { Id = newId() });
            List<WorldPoint> Begin(WorldPoint p) { List<WorldPoint> made = [p]; parts.Add(made); return made; }
        }
        return edit;
    }
    /// <summary>Drags a corner: every wall that has it there goes along.</summary>
    public static WallEdit Move(IReadOnlyList<WallLine> walls, WorldPoint from, WorldPoint to)
    {
        var edit = new WallEdit([], []);
        foreach (var wall in walls.Where(w => w.Points.Any(p => Same(p, from))))
        {
            var points = Clean([.. wall.Points.Select(p => Same(p, from) ? Round(to) : p)], wall.Closed == true, false);
            if (points.Count < 2) edit.Gone.Add(wall.Id); else edit.Put.Add(Settled(wall with { Points = points, Closed = wall.Closed == true && points.Count > 2 ? true : null, Towers = [.. wall.Towers.Select(t => Math.Abs(t.X - from.X) < .02 && Math.Abs(t.Z - from.Z) < .02 ? t with { X = Round(to).X, Z = Round(to).Z } : t)] }, 1.5));
        }
        return edit;
    }

    // ---------- Straightening ----------

    private static List<WorldPoint> Simple(List<WorldPoint> points, double most)
    {
        var keep = new bool[points.Count]; keep[0] = keep[^1] = true; var open = new Stack<(int, int)>(); open.Push((0, points.Count - 1));
        while (open.TryPop(out var part))
        {
            var (from, to) = part; var worst = most; var at = -1;
            for (var i = from + 1; i < to; i++) if (Far(Foot(points[from], points[to], points[i]), points[i]) is var off && off > worst) (worst, at) = (off, i);
            if (at < 0) continue; keep[at] = true; open.Push((from, at)); open.Push((at, to));
        }
        return [.. points.Where((_, i) => keep[i])];
    }
    private static List<WorldPoint> Even(List<WorldPoint> points, bool closed, WorldPoint? from, WorldPoint? to)
    {
        static bool Flat(WorldPoint a, WorldPoint b) => Math.Abs(b.Z - a.Z) <= .27 * Math.Abs(b.X - a.X);
        static bool Upright(WorldPoint a, WorldPoint b) => Math.Abs(b.X - a.X) <= .27 * Math.Abs(b.Z - a.Z);
        // A corner taken round leaves a short slanted side between a flat and an upright one: they meet instead.
        for (var i = 0; i < points.Count && points.Count > 3; i++)
        {
            if (!closed && (i == 0 || i + 2 >= points.Count)) continue; int n = points.Count; WorldPoint p = points[(i + n - 1) % n], a = points[i], b = points[(i + 1) % n], q = points[(i + 2) % n];
            if (Far(a, b) > RoundCorner || Flat(a, b) || Upright(a, b)) continue;
            if (Flat(p, a) && Upright(b, q)) points[i] = Point(b.X, a.Z); else if (Upright(p, a) && Flat(b, q)) points[i] = Point(a.X, b.Z); else continue;
            points.RemoveAt((i + 1) % n); i--;
            if (i < -1) i = -1;
        }
        // Points along one flat side share their z, along an upright one their x; a joined end keeps its own.
        var count = points.Count; int[] sameX = [.. Enumerable.Range(0, count)], sameZ = [.. sameX];
        static int Root(int[] of, int i) { while (of[i] != i) i = of[i]; return i; }
        for (var i = closed ? 0 : 1; i < count; i++)
        {
            var before = (i + count - 1) % count;
            if (Flat(points[before], points[i])) sameZ[Root(sameZ, i)] = Root(sameZ, before); else if (Upright(points[before], points[i])) sameX[Root(sameX, i)] = Root(sameX, before);
        }
        double Shared(int[] of, int i, Func<WorldPoint, double> axis)
        {
            var root = Root(of, i); if (from is not null && Root(of, 0) == root) return axis(from); if (to is not null && Root(of, count - 1) == root) return axis(to);
            return Enumerable.Range(0, count).Where(k => Root(of, k) == root).Average(k => axis(points[k]));
        }
        List<WorldPoint> made = [.. points.Select((_, i) => Point(Shared(sameX, i, p => p.X), Shared(sameZ, i, p => p.Z)))];
        if (from is not null) made[0] = from; if (to is not null) made[^1] = to; return made;
    }
    private static List<WorldPoint> Clean(IEnumerable<WorldPoint> source, bool closed, bool straight = true)
    {
        var points = new List<WorldPoint>(); foreach (var p in source.Select(Round)) if (points.Count == 0 || Far(points[^1], p) > .05) points.Add(p);
        if (closed && points.Count > 1 && Far(points[0], points[^1]) <= .05) points.RemoveAt(points.Count - 1);
        if (straight)
            for (var i = closed ? 0 : 1; i < points.Count - (closed ? 0 : 1) && points.Count > 2; i++)
                if (Far(Foot(points[(i + points.Count - 1) % points.Count], points[(i + 1) % points.Count], points[i]), points[i]) < .03) points.RemoveAt(i--);
        return points;
    }
    private static WorldPoint Foot(WorldPoint a, WorldPoint b, WorldPoint p)
    {
        double dx = b.X - a.X, dz = b.Z - a.Z, all = dx * dx + dz * dz; return On(a, b, all <= 0 ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Z - a.Z) * dz) / all, 0, 1));
    }
    private static WorldPoint On(WorldPoint a, WorldPoint b, double share) => Point(a.X + (b.X - a.X) * share, a.Z + (b.Z - a.Z) * share);
    private static WorldPoint Point(double x, double z) => new() { X = x, Z = z };
    private static WorldPoint Round(WorldPoint p) => Point(Math.Round(p.X, 2), Math.Round(p.Z, 2));
    private static double Far(WorldPoint a, WorldPoint b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
    private static bool Same(WorldPoint a, WorldPoint b) => Math.Abs(a.X - b.X) < .02 && Math.Abs(a.Z - b.Z) < .02;
}
