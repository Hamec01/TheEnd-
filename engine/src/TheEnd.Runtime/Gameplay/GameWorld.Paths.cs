namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// Ways round what stands in the way: houses, water, fences. Whoever walks somewhere goes straight until something stops them, and only then
/// is a way looked for, so open ground costs nothing. A way is not in the save: after loading it is found again at the first obstacle.
/// </summary>
public sealed partial class GameWorld
{
    /// <summary>The grid of the search and how many of its cells it may look at: enough for a manor with its yard.</summary>
    private const double PathCell = .5; private const int PathCells = 2600;
    /// <summary>How soon the same person may look again, ticks: for an enemy that moves, and after there was no way.</summary>
    private const long PathAgain = 10, PathGivenUp = 60;
    private const int PathsPerTick = 2;
    private sealed class Way
    {
        /// <summary>Places to walk to one after another. Climb: the way there leads through a tower, from its door to its top or back.</summary>
        public required List<(double X, double Z, bool Climb)> Points; public int Next;
        public double GoalX, GoalZ;
        /// <summary>The place itself cannot be stood on (the middle of a house): the end of this way is as near as one gets.</summary>
        public bool Nearest;
        /// <summary>Found by a long look round a wall: kept though the goal has moved a little.</summary>
        public bool Long;
    }
    /// <summary>A search under way. One that has not come to its end soon goes on in the next ticks, a part in each, so a long way round a palisade is found and no step of the game is slow.</summary>
    private sealed class Look
    {
        public required double GoalX, GoalZ; public required (int X, int Z, int Top) Start, Goal; public required bool Open; public bool Towers; public double FromX, FromZ;
        public readonly Dictionary<(int, int, int), double> Free = []; public readonly Dictionary<(int X, int Z, int Top), (int X, int Z, int Top)> From = []; public readonly Dictionary<(int, int, int), double> Cost = []; public readonly HashSet<(int, int, int)> Done = [];
        public readonly PriorityQueue<(int X, int Z, int Top), (double, int)> Queue = new(); public int Met; public (int X, int Z, int Top) Best; public double Nearest; public bool Reached;
    }
    private const int LongCells = 18000, LongPart = 450, FirstPart = 700; private const long LongAgain = 240;
    private long lookTick = -1; private int looked;
    private long pathTick = -1; private int pathsFound;

    /// <summary>Walks to a place, round whatever is in between. False when there is no way on.</summary>
    /// <summary>To the nearest free place, for one who stands inside something.</summary>
    private bool OutOfThings(Actor actor)
    {
        for (var far = .4; far <= 6; far += .4) for (var i = 0; i < 16; i++) if ((actor.X + Math.Cos(i * Math.Tau / 16) * far, actor.Z + Math.Sin(i * Math.Tau / 16) * far) is var (x, z) && CanStand(actor, x, z)) { (actor.X, actor.Z) = (x, z); actor.Way = null; return true; }
        return false;
    }
    private bool GoTo(Actor actor, double tx, double tz, double dt)
    {
        if (actor.Way is { } old)
        {
            var moved = Distance(old.GoalX, old.GoalZ, tx, tz);
            if (moved > (old.Long ? 12 : 3) || (Tick + actor.Id.Length) % 5 == 0 && !old.Nearest && WalkClear(actor, actor.X, actor.Z, actor.Up, tx, tz, out var there) && Math.Abs(there - GoalUp(actor, tx, tz)) < Stride) actor.Way = null;
            else if (moved > 1 && !old.Long && Tick >= actor.NextWay && FindWay(actor, tx, tz) is { } newer) actor.Way = newer;
        }
        if (actor.Look is { } look)
        {
            if (Distance(look.GoalX, look.GoalZ, tx, tz) > 12 || Distance(look.FromX, look.FromZ, actor.X, actor.Z) > .6) actor.Look = null; // Another goal, or thrown off the place.
            else
            {
                if (lookTick != Tick) { lookTick = Tick; looked = 0; }
                if (looked >= 1 || pathTick == Tick && pathsFound > 0) return true; looked++;
                Search(actor, look, LongPart);
                if (!look.Reached && look.Queue.Count > 0 && look.Done.Count < LongCells) return true;
                actor.Look = null; if (!look.Reached) actor.NextLong = Tick + LongAgain;
                if (Traced(actor, look) is { } round) { round.Long = look.Reached; actor.Way = round; actor.NextWay = Tick + PathAgain; }
            }
        }
        if (actor.Way is { } way)
        {
            // To the very corner: the next piece was found clear from there, and from five centimetres aside it may graze the wall.
            while (way.Next < way.Points.Count && Distance(actor.X, actor.Z, way.Points[way.Next].X, way.Points[way.Next].Z) < .001) way.Next++;
            if (way.Next < way.Points.Count && way.Points[way.Next] is { Climb: true } inside)
            {
                // In at one door of the tower and out at the other.
                (actor.X, actor.Z, actor.Up) = (inside.X, inside.Z, actor.Up > Stride ? 0 : tops.At(inside.X, inside.Z) ?? 0); way.Next++; actor.Moving = true; return true;
            }
            if (way.Next < way.Points.Count)
            {
                // Sliding too: a way that keeps close to a rock may graze it.
                if (Walk(actor, way.Points[way.Next].X, way.Points[way.Next].Z, dt) || Skim(actor, way.Points[way.Next].X, way.Points[way.Next].Z, dt) || MoveToward(actor, way.Points[way.Next].X, way.Points[way.Next].Z, dt)) return true;
                actor.Way = null; actor.NextWay = Math.Max(actor.NextWay, Tick + PathAgain); // Something new stands there.
            }
            else if (way.Nearest && Distance(way.GoalX, way.GoalZ, tx, tz) <= 1) return false;
            else actor.Way = null;
        }
        // Under a wall one is not on it: straight to the place only when it is on the same floor.
        if (Math.Abs(GoalUp(actor, tx, tz) - actor.Up) < Stride && (Walk(actor, tx, tz, dt) || Distance(actor.X, actor.Z, tx, tz) < 40 && WalkClear(actor, actor.X, actor.Z, actor.Up, tx, tz, out _) && Skim(actor, tx, tz, dt))) return true;
        if (Refused(actor, tx, tz)) return MoveToward(actor, tx, tz, dt); // Sent back at a gate: the hero stops there and reads why, not looks for a hole in the fence.
        if (Tick >= actor.NextWay && FindWay(actor, tx, tz) is { } found)
        {
            actor.Way = found;
            if (found.Points.Count > 0 && (Walk(actor, found.Points[0].X, found.Points[0].Z, dt) || Skim(actor, found.Points[0].X, found.Points[0].Z, dt) || MoveToward(actor, found.Points[0].X, found.Points[0].Z, dt))) return true;
        }
        return MoveToward(actor, tx, tz, dt);
    }
    private bool Refused(Actor actor, double tx, double tz)
    {
        if (actor.Id != PlayerId) return false;
        var (dx, dz) = Direction(actor.X, actor.Z, tx, tz);
        return ActiveZonesAt(actor.X + dx * .3, actor.Z + dz * .3).Any(zone => !Contains(zone, actor.X, actor.Z) && EntryRefusal(zone) is not null);
    }
    private bool Walk(Actor actor, double tx, double tz, double dt) => MoveToward(actor, tx, tz, dt, straight: true);

    /// <summary>
    /// The line was found free, yet the foot falls a hair's breadth into a corner the line only grazes: one steps a little aside, always nearer to the
    /// place, and keeps the way. Without this people beside a bend of a palisade gave up a good way over and over and trod there for hours.
    /// </summary>
    private bool Skim(Actor actor, double tx, double tz, double dt)
    {
        var far = Distance(actor.X, actor.Z, tx, tz); if (far < .05) return false; var (fx, fz) = ((tx - actor.X) / far, (tz - actor.Z) / far);
        foreach (var degrees in (ReadOnlySpan<double>)[15, -15, 35, -35, 55, -55, 75, -75])
        {
            var (sin, cos) = Math.SinCos(degrees * Math.PI / 180); double ax = actor.X + (fx * cos - fz * sin) * far, az = actor.Z + (fx * sin + fz * cos) * far;
            var (wasX, wasZ) = (actor.X, actor.Z); if (!Walk(actor, ax, az, dt)) continue;
            if (Distance(actor.X, actor.Z, tx, tz) < far) { actor.FacingX = fx; actor.FacingZ = fz; return true; }
            (actor.X, actor.Z) = (wasX, wasZ);
        }
        return false;
    }

    /// <summary>Whether a person can walk the straight line, and how high they are at its end.</summary>
    private bool WalkClear(Actor actor, double ax, double az, double up, double bx, double bz, out double end)
    {
        end = up; var steps = Math.Max(1, (int)Math.Ceiling(Distance(ax, az, bx, bz) / .1));
        if (steps > 600) return false;
        for (var i = 1; i <= steps; i++) if (!Stands(actor, ax + (bx - ax) * i / steps, az + (bz - az) * i / steps, end, out end)) return false;
        return true;
    }
    private bool WalkClear(Actor actor, double ax, double az, double bx, double bz) => WalkClear(actor, ax, az, actor.Up, bx, bz, out _);

    private Way? FindWay(Actor actor, double tx, double tz)
    {
        if (pathTick != Tick) { pathTick = Tick; pathsFound = 0; }
        if (pathsFound >= PathsPerTick || lookTick == Tick && looked > 0) return null; // The next tick will do.
        pathsFound++;
        var hush = blockedMessageCooldown; blockedMessageCooldown = 1; // Looking at a closed zone is not walking into it.
        try
        {
            var (gx, gz) = KeepIn(actor.X, actor.Z, tx, tz); var way = Search(actor, gx, gz);
            actor.NextWay = Tick + (way is null ? PathGivenUp : PathAgain); return way;
        }
        finally { blockedMessageCooldown = hush; }
    }
    private Way? Search(Actor actor, double tx, double tz)
    {
        static int Cell(double at) => (int)Math.Floor(at / PathCell);
        var goalUp = GoalUp(actor, tx, tz); var open = goalUp > 0 ? AllowedOnTop(actor, tx, tz) : StandsOnGround(actor, tx, tz);
        var look = new Look { GoalX = tx, GoalZ = tz, FromX = actor.X, FromZ = actor.Z, Start = (Cell(actor.X), Cell(actor.Z), actor.Up > 0 || !tops.Empty && tops.At(actor.X, actor.Z) is <= FirstStair && !StandsOnGround(actor, actor.X, actor.Z) ? 1 : 0),
            Goal = (Cell(tx), Cell(tz), goalUp > 0 ? 1 : 0), Open = open, Towers = actor.Id != PlayerId && TeamOf(characters[actor.CharacterId]) != "hostile" };
        look.Best = look.Start; look.Nearest = Left(look, look.Start); look.Free[look.Start] = actor.Up; look.Cost[look.Start] = 0; look.Queue.Enqueue(look.Start, (look.Nearest, 0));
        // The hero sets off at once; anybody else may think for a few steps, so no step of the game is dear.
        var parts = look.Open && actor.Id != PlayerId && actor.ArenaRunId is null && Tick >= actor.NextLong; Search(actor, look, parts ? FirstPart : PathCells);
        if (parts && !look.Reached && look.Queue.Count > 0) { actor.Look = look; return null; }
        return Traced(actor, look);
    }
    private static (double X, double Z) Middle((int X, int Z, int Top) c) => ((c.X + .5) * PathCell, (c.Z + .5) * PathCell);
    private static double Between(double ax, double az, double bx, double bz) { double dx = Math.Abs(ax - bx), dz = Math.Abs(az - bz); return Math.Max(dx, dz) + .41421356 * Math.Min(dx, dz); }
    /// <summary>At least so far is left to go, in cells. To another floor the way leads by some stairs, so the search heads for those and not for the foot of the wall.</summary>
    private double Left(Look look, (int X, int Z, int Top) c)
    {
        if (c.Top == look.Goal.Top || tops.Ways.Count == 0) return Between(c.X, c.Z, look.Goal.X, look.Goal.Z);
        var least = double.MaxValue;
        foreach (var way in tops.Ways)
        {
            if (way.Tower && !look.Towers) continue; double fx = way.X / PathCell - .5, fz = way.Z / PathCell - .5, tx = way.TopX / PathCell - .5, tz = way.TopZ / PathCell - .5; if (c.Top == 1) (fx, fz, tx, tz) = (tx, tz, fx, fz);
            least = Math.Min(least, Between(c.X, c.Z, fx, fz) + Between(tx, tz, look.Goal.X, look.Goal.Z));
        }
        return least == double.MaxValue ? Between(c.X, c.Z, look.Goal.X, look.Goal.Z) : least;
    }
    private void Search(Actor actor, Look look, int cells)
    {
        var (start, goal, open) = (look.Start, look.Goal, look.Open); var most = look.Done.Count + cells; var heights = look.Free;
        // How high one stands in a cell on this floor; less than nothing where one cannot.
        double High((int X, int Z, int Top) c)
        {
            if (heights.TryGetValue(c, out var known)) return known;
            var (x, z) = Middle(c); return heights[c] = c.Top == 0 ? StandsOnGround(actor, x, z) ? 0 : -1 : !tops.Empty && x >= 0 && tops.At(x, z) is { } h && AllowedOnTop(actor, x, z) ? h : -1;
        }
        var (from, cost, done, queue) = (look.From, look.Cost, look.Done, look.Queue);
        void Reach((int X, int Z, int Top) at, (int X, int Z, int Top) next, double spent)
        {
            if (cost.TryGetValue(next, out var before) && before <= spent) return;
            cost[next] = spent; from[next] = at; queue.Enqueue(next, (spent + Left(look, next), ++look.Met));
        }
        // Cells of equal worth come in the order they were met, so the same world always gives the same way.
        while (queue.TryDequeue(out var at, out _))
        {
            if (!done.Add(at)) continue;
            // Into the middle of a house: to its near wall, not round it to an equally good far one.
            var left = Left(look, at) + (open ? 0 : cost[at] * .2); if (left < look.Nearest) (look.Best, look.Nearest) = (at, left);
            if (at == goal) { look.Reached = true; break; }
            for (var dz = -1; dz <= 1; dz++)
                for (var dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dz == 0) continue;
                    for (var top = 0; top < (tops.Empty ? 1 : 2); top++)
                    {
                        var next = (X: at.X + dx, Z: at.Z + dz, Top: top); var slant = dx != 0 && dz != 0;
                        if (done.Contains(next) || High(next) is var high && high < 0) continue;
                        if (top != at.Top && (slant || Math.Abs(high - High(at)) > FirstStair)) continue;
                        if (at == start) { var first = Middle(next); if (!WalkClear(actor, actor.X, actor.Z, actor.Up, first.X, first.Z, out var end) || Math.Abs(end - high) > .1) continue; } // Whoever stands at a wall is not in the middle of a cell.
                        else if (top == 1 || at.Top == 1) { var (a, b) = (Middle(at), Middle(next)); if (!WalkClear(actor, a.X, a.Z, High(at), b.X, b.Z, out var end) || Math.Abs(end - high) > .1) continue; }
                        if (slant && top == 0 && (High((at.X + dx, at.Z, 0)) < 0 || High((at.X, at.Z + dz, 0)) < 0)) continue; // No cutting of corners.
                        Reach(at, next, cost[at] + (slant ? 1.41421356 : 1));
                    }
                }
            if (look.Towers) foreach (var way in tops.Ways)
            {
                if (!way.Tower) continue; (int X, int Z, int Top) foot = ((int)Math.Floor(way.X / PathCell), (int)Math.Floor(way.Z / PathCell), 0), head = ((int)Math.Floor(way.TopX / PathCell), (int)Math.Floor(way.TopZ / PathCell), 1);
                if (at == foot && High(head) >= 0) Reach(at, head, cost[at] + way.Cost / PathCell); else if (at == head && High(foot) >= 0) Reach(at, foot, cost[at] + way.Cost / PathCell);
            }
            if (done.Count >= most) break;
        }
    }
    private Way? Traced(Actor actor, Look look)
    {
        var (start, best, open, reached, from, tx, tz) = (look.Start, look.Best, look.Open, look.Reached, look.From, look.GoalX, look.GoalZ);
        if (best == start) return open ? null : new() { Points = [], GoalX = tx, GoalZ = tz, Nearest = true };
        var cells = new List<(double X, double Z, bool Climb)>(); for (var c = best; c != start; c = from[c]) { var (x, z) = Middle(c); var b = from[c]; cells.Add((x, z, Math.Abs(b.X - c.X) > 1 || Math.Abs(b.Z - c.Z) > 1)); }
        cells.Reverse(); if (reached && open) cells[^1] = (tx, tz, cells[^1].Climb);
        // Straight pieces instead of the steps of the grid.
        var points = new List<(double X, double Z, bool Climb)>(); var here = (actor.X, actor.Z); var up = actor.Up;
        for (var i = 0; i < cells.Count;)
        {
            if (cells[i].Climb) { points.Add(cells[i]); here = (cells[i].X, cells[i].Z); up = up > Stride ? 0 : tops.At(here.Item1, here.Item2) ?? 0; i++; continue; }
            var far = i; var last = i; while (last + 1 < cells.Count && !cells[last + 1].Climb) last++;
            for (var step = 16; step > 0; step /= 2) while (far + step <= last && WalkClear(actor, here.Item1, here.Item2, up, cells[far + step].X, cells[far + step].Z, out _)) far += step;
            if (WalkClear(actor, here.Item1, here.Item2, up, cells[far].X, cells[far].Z, out var end)) up = end;
            points.Add(cells[far]); here = (cells[far].X, cells[far].Z); i = far + 1;
        }
        return new() { Points = points, GoalX = tx, GoalZ = tz, Nearest = !open };
    }
}
