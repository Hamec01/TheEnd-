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
        public required List<(double X, double Z)> Points; public int Next;
        public double GoalX, GoalZ;
        /// <summary>The place itself cannot be stood on (the middle of a house): the end of this way is as near as one gets.</summary>
        public bool Nearest;
    }
    private long pathTick = -1; private int pathsFound;

    /// <summary>Walks to a place, round whatever is in between. False when there is no way on.</summary>
    private bool GoTo(Actor actor, double tx, double tz, double dt)
    {
        if (actor.Way is { } old)
        {
            var moved = Distance(old.GoalX, old.GoalZ, tx, tz);
            if (moved > 3 || (Tick + actor.Id.Length) % 5 == 0 && !old.Nearest && WalkClear(actor, actor.X, actor.Z, tx, tz)) actor.Way = null;
            else if (moved > 1 && Tick >= actor.NextWay && FindWay(actor, tx, tz) is { } newer) actor.Way = newer;
        }
        if (actor.Way is { } way)
        {
            while (way.Next < way.Points.Count && Distance(actor.X, actor.Z, way.Points[way.Next].X, way.Points[way.Next].Z) < .05) way.Next++;
            if (way.Next < way.Points.Count)
            {
                // Sliding too: a way that keeps close to a rock may graze it.
                if (Walk(actor, way.Points[way.Next].X, way.Points[way.Next].Z, dt) || MoveToward(actor, way.Points[way.Next].X, way.Points[way.Next].Z, dt)) return true;
                actor.Way = null; actor.NextWay = Math.Max(actor.NextWay, Tick + PathAgain); // Something new stands there.
            }
            else if (way.Nearest && Distance(way.GoalX, way.GoalZ, tx, tz) <= 1) return false;
            else actor.Way = null;
        }
        if (Walk(actor, tx, tz, dt)) return true;
        if (Refused(actor, tx, tz)) return MoveToward(actor, tx, tz, dt); // Sent back at a gate: the hero stops there and reads why, not looks for a hole in the fence.
        if (Tick >= actor.NextWay && FindWay(actor, tx, tz) is { } found)
        {
            actor.Way = found;
            if (found.Points.Count > 0 && (Walk(actor, found.Points[0].X, found.Points[0].Z, dt) || MoveToward(actor, found.Points[0].X, found.Points[0].Z, dt))) return true;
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

    /// <summary>Whether a person can walk the straight line.</summary>
    private bool WalkClear(Actor actor, double ax, double az, double bx, double bz)
    {
        var steps = Math.Max(1, (int)Math.Ceiling(Distance(ax, az, bx, bz) / .1));
        if (steps > 600) return false;
        for (var i = 1; i <= steps; i++) if (!CanStand(actor, ax + (bx - ax) * i / steps, az + (bz - az) * i / steps)) return false;
        return true;
    }

    private Way? FindWay(Actor actor, double tx, double tz)
    {
        if (pathTick != Tick) { pathTick = Tick; pathsFound = 0; }
        if (pathsFound >= PathsPerTick) return null; // The next tick will do.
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
        static (double X, double Z) Middle((int X, int Z) c) => ((c.X + .5) * PathCell, (c.Z + .5) * PathCell);
        var start = (X: Cell(actor.X), Z: Cell(actor.Z)); var goal = (X: Cell(tx), Z: Cell(tz)); var open = CanStand(actor, tx, tz);
        double Left((int X, int Z) c) { double dx = Math.Abs(c.X - goal.X), dz = Math.Abs(c.Z - goal.Z); return Math.Max(dx, dz) + .41421356 * Math.Min(dx, dz); }
        var free = new Dictionary<(int, int), bool> { [start] = true };
        bool Free((int X, int Z) c)
        {
            if (free.TryGetValue(c, out var known)) return known;
            var (x, z) = Middle(c); return free[c] = CanStand(actor, x, z);
        }
        var from = new Dictionary<(int X, int Z), (int X, int Z)>(); var cost = new Dictionary<(int, int), double> { [start] = 0 }; var done = new HashSet<(int, int)>();
        // Cells of equal worth come in the order they were met, so the same world always gives the same way.
        var queue = new PriorityQueue<(int X, int Z), (double, int)>(); var met = 0; queue.Enqueue(start, (Left(start), 0));
        var best = start; var nearest = Left(start); var reached = false;
        while (queue.TryDequeue(out var at, out _))
        {
            if (!done.Add(at)) continue;
            // Into the middle of a house: to its near wall, not round it to an equally good far one.
            var left = Left(at) + (open ? 0 : cost[at] * .2); if (left < nearest) (best, nearest) = (at, left);
            if (at == goal) { reached = true; break; }
            if (done.Count >= PathCells) break;
            for (var dz = -1; dz <= 1; dz++)
                for (var dx = -1; dx <= 1; dx++)
                {
                    var next = (X: at.X + dx, Z: at.Z + dz);
                    if (dx == 0 && dz == 0 || done.Contains(next) || !Free(next)) continue;
                    if (at == start && Middle(next) is var first && !WalkClear(actor, actor.X, actor.Z, first.X, first.Z)) continue; // Whoever stands at a wall is not in the middle of a cell.
                    if (dx != 0 && dz != 0 && (!Free((at.X + dx, at.Z)) || !Free((at.X, at.Z + dz)))) continue; // No cutting of corners.
                    var spent = cost[at] + (dx != 0 && dz != 0 ? 1.41421356 : 1);
                    if (cost.TryGetValue(next, out var before) && before <= spent) continue;
                    cost[next] = spent; from[next] = at; queue.Enqueue(next, (spent + Left(next), ++met));
                }
        }
        if (best == start) return open ? null : new() { Points = [], GoalX = tx, GoalZ = tz, Nearest = true };
        var cells = new List<(double X, double Z)>(); for (var c = best; c != start; c = from[c]) cells.Add(Middle(c));
        cells.Reverse(); if (reached && open) cells[^1] = (tx, tz);
        // Straight pieces instead of the steps of the grid.
        var points = new List<(double X, double Z)>(); var here = (actor.X, actor.Z);
        for (var i = 0; i < cells.Count;)
        {
            var far = i; for (var step = 16; step > 0; step /= 2) while (far + step < cells.Count && WalkClear(actor, here.X, here.Z, cells[far + step].X, cells[far + step].Z)) far += step;
            points.Add(cells[far]); here = cells[far]; i = far + 1;
        }
        return new() { Points = points, GoalX = tx, GoalZ = tz, Nearest = !open };
    }
}
