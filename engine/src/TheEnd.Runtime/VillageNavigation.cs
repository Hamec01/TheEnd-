using TheEnd.Contracts;

namespace TheEnd.Runtime;

/// <summary>Bounded local-scene navigation. Grid is internal; destinations and motion stay continuous.</summary>
public static class VillageNavigation
{
    public static bool Clear(WorldPoint from, WorldPoint to, Func<WorldPoint, bool> walkable)
    {
        var steps = Math.Max(1, (int)Math.Ceiling(VillageSession.Distance(from, to) / .08));
        for (var i = 1; i <= steps; i++)
            if (!walkable(new(from.X + (to.X - from.X) * i / steps, from.Z + (to.Z - from.Z) * i / steps))) return false;
        return true;
    }

    public static List<WorldPoint>? Find(VillageProject project, WorldPoint from, WorldPoint to, Func<WorldPoint, bool> walkable)
    {
        if (!VillageProjects.InBounds(project, to) || !walkable(to)) return null;
        if (Clear(from, to, walkable)) return [to];
        const double step = .5;
        var width = project.Width * 2; var depth = project.Depth * 2;
        WorldPoint Point(int id) => new((id % width + .5) * step, (id / width + .5) * step);
        var startX = (int)(from.X / step); var startZ = (int)(from.Z / step);
        var costs = Enumerable.Repeat(double.PositiveInfinity, width * depth).ToArray();
        var previous = Enumerable.Repeat(-1, width * depth).ToArray();
        var closed = new bool[width * depth]; var passable = new sbyte[width * depth];
        bool Open(int id) { if (passable[id] == 0) passable[id] = (sbyte)(walkable(Point(id)) ? 1 : -1); return passable[id] == 1; }
        var queue = new PriorityQueue<int, double>();
        // Connect the exact source to nearby graph nodes without teleporting or cutting obstacles.
        for (var z = Math.Max(0, startZ - 1); z <= Math.Min(depth - 1, startZ + 1); z++)
            for (var x = Math.Max(0, startX - 1); x <= Math.Min(width - 1, startX + 1); x++)
            {
                var id = z * width + x;
                if (!Open(id) || !Clear(from, Point(id), walkable)) continue;
                costs[id] = VillageSession.Distance(from, Point(id)); queue.Enqueue(id, costs[id] + VillageSession.Distance(Point(id), to));
            }
        var visited = 0;
        while (queue.TryDequeue(out var current, out _) && visited < 40000)
        {
            if (closed[current]) continue; closed[current] = true; visited++;
            var p = Point(current);
            if (VillageSession.Distance(p, to) < .8 && Clear(p, to, walkable))
            {
                var path = new List<WorldPoint> { to };
                for (var id = current; id >= 0; id = previous[id]) path.Add(Point(id));
                path.Reverse(); return path;
            }
            for (var dz = -1; dz <= 1; dz++) for (var dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dz == 0) continue;
                var x = current % width + dx; var z = current / width + dz;
                if (x < 0 || z < 0 || x >= width || z >= depth) continue;
                var next = z * width + x;
                if (closed[next] || !Open(next)) continue;
                // No diagonal corner cutting, including gaps between solid cells.
                if (dx != 0 && dz != 0 && (!Open(current / width * width + x) || !Open(z * width + current % width))) continue;
                var cost = costs[current] + VillageSession.Distance(p, Point(next));
                if (cost >= costs[next] || !Clear(p, Point(next), walkable)) continue;
                costs[next] = cost; previous[next] = current; queue.Enqueue(next, cost + VillageSession.Distance(Point(next), to));
            }
        }
        return null;
    }
}
