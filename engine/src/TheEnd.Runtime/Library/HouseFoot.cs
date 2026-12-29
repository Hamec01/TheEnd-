namespace TheEnd.Runtime.Library;

/// <summary>
/// Where a drawn house meets the ground. Houses are painted with a corner towards the viewer, so their walls run aslant: one who stands before the left
/// wall is higher on the picture than its lowest stone and is still in front of the house. The line is read from the lower edge of the picture.
/// </summary>
public sealed class HouseFoot
{
    public const int Columns = 48;
    /// <summary>A wall does not run away steeper than this; what hangs higher is an eave, a sign or a balcony.</summary>
    public const double Steepest = .75;
    /// <summary>A step up in the lower edge by more than this share of the height is no wall any more.</summary>
    private const double Hangs = .05;
    private readonly double[] line; // shares of the height from the top, column by column
    private HouseFoot(double[] line) => this.line = line;

    /// <summary>From the lowest painted spot of every column, as a share of the height from the top; null where the column is empty. The proportion is width to height.</summary>
    public static HouseFoot? Of(IReadOnlyList<double?> lowest, double proportion)
    {
        var count = lowest.Count; if (count < 2 || lowest.All(v => v is null)) return null;
        var bottom = lowest.Max(v => v ?? 0); var at = Enumerable.Range(0, count).First(i => lowest[i] == bottom); var last = Enumerable.Range(0, count).Last(i => lowest[i] == bottom);
        var step = proportion / count * Steepest; var made = new double[count];
        for (var i = at; i <= last; i++) made[i] = Math.Max(lowest[i] ?? 0, bottom - Hangs);
        // Outwards from the lowest stone both ways. Where the picture suddenly ends higher the wall is over: the ground goes on as it went.
        foreach (var (from, way) in new[] { (at, -1), (last, 1) })
            for (var i = from + way; i >= 0 && i < count; i += way)
            {
                var slope = Math.Min(step, (bottom - made[i - way]) / Math.Max(1, Math.Abs(i - way - from))); var on = lowest[i] ?? 0;
                made[i] = on < made[i - way] - Math.Max(Hangs, step) ? made[i - way] - slope : Math.Max(on, made[i - way] - step);
            }
        // Between posts and under a porch the ground goes straight on: the line never bends upwards between two places it touches.
        var hull = new List<int>();
        for (var i = 0; i < count; i++)
        {
            while (hull.Count > 1 && Cross(hull[^2], hull[^1], i) >= 0) hull.RemoveAt(hull.Count - 1);
            hull.Add(i);
        }
        for (var h = 1; h < hull.Count; h++) for (int from = hull[h - 1], to = hull[h], i = from + 1; i < to; i++) made[i] = made[from] + (made[to] - made[from]) * (i - from) / (to - from);
        return new(made);
        double Cross(int a, int b, int c) => (b - a) * (made[c] - made[a]) - (made[b] - made[a]) * (c - a);
    }
    /// <summary>The ground line at a share of the width, from the left; a share of the height from the top.</summary>
    public double At(double share)
    {
        var at = Math.Clamp(share * line.Length - .5, 0, line.Length - 1); var i = (int)at; var next = Math.Min(i + 1, line.Length - 1);
        return line[i] + (line[next] - line[i]) * (at - i);
    }
}

/// <summary>A house of the picture as those around it see it: who is before its walls is drawn after it.</summary>
public readonly record struct HouseFront(string Id, double X, double Z, double Width, double Height, bool Flip, HouseFoot Foot, double Depth = 0)
{
    /// <summary>So far over the edge of the picture a shoulder still reaches, metres.</summary>
    public const double Shoulder = .5;
    public double Bottom => Z + Height / 2;
    public double FootAt(double x) { var share = (x - X) / Width + .5; return Z - Height / 2 + Foot.At(Flip ? 1 - share : share) * Height; }
    /// <summary>On the ground before the wall, though higher on the picture than the lowest corner.</summary>
    public bool Before(double x, double z) => z < Bottom && Math.Abs(x - X) <= Width / 2 + Shoulder && z >= FootAt(x);

    /// <summary>The depths of the houses among themselves: the one lower on the picture first, those that stand before it after it.</summary>
    public static List<HouseFront> Sorted(IEnumerable<HouseFront> houses)
    {
        var made = new List<HouseFront>();
        foreach (var house in houses.OrderByDescending(h => h.Bottom)) made.Add(house with { Depth = Raise(made, house.X, house.Bottom, house.Bottom) });
        return made;
    }
    /// <summary>The depth of what stands at a point: after every house it is before. Those before one house keep their own order.</summary>
    public static double Raise(List<HouseFront> houses, double x, double z, double depth)
    {
        foreach (var house in houses) if (house.Before(x, z)) depth = Math.Max(depth, house.Depth + .02 + (z - house.Bottom + house.Height) * 1e-4);
        return depth;
    }
    /// <summary>What hangs on a house goes where the house went.</summary>
    public static double With(List<HouseFront> houses, double depth)
    {
        foreach (var house in houses) if (house.Depth > house.Bottom && depth > house.Bottom && depth < house.Bottom + .02) return depth + house.Depth - house.Bottom;
        return depth;
    }
}
