using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>Land painted with a brush: squares of <see cref="Cell"/> metres, kept as rows of runs so that a whole forest is a short list.</summary>
public sealed class HabitatArea
{
    public const double Cell = 2;
    private readonly Dictionary<long, List<CellRun>> rows = []; private readonly List<CellRun> runs; private readonly List<long> ends = [];
    public HabitatArea(IEnumerable<CellRun> painted)
    {
        runs = [.. painted.Where(r => r.To >= r.From)];
        foreach (var run in runs)
        {
            Cells += run.To - run.From + 1; ends.Add(Cells);
            if (!rows.TryGetValue(run.Z, out var row)) rows[run.Z] = row = []; row.Add(run);
        }
        if (runs.Count == 0) return;
        (Left, Top, Right, Bottom) = (runs.Min(r => r.From) * Cell, runs.Min(r => r.Z) * Cell, (runs.Max(r => r.To) + 1) * Cell, (runs.Max(r => r.Z) + 1) * Cell);
    }
    public long Cells { get; }
    public bool Empty => Cells == 0;
    public double Left { get; } public double Top { get; } public double Right { get; } public double Bottom { get; }
    public double SquareMetres => Cells * Cell * Cell;
    public static long CellOf(double at) => (long)Math.Floor(at / Cell);
    public bool Contains(double x, double z)
    {
        if (!rows.TryGetValue(CellOf(z), out var row)) return false; var cx = CellOf(x);
        foreach (var run in row) if (cx >= run.From && cx <= run.To) return true;
        return false;
    }
    /// <summary>Inside, or no farther from it than so many metres.</summary>
    public bool Near(double x, double z, double margin)
    {
        if (Contains(x, z)) return true;
        if (Empty || x < Left - margin || x > Right + margin || z < Top - margin || z > Bottom + margin) return false;
        for (var cz = CellOf(z - margin); cz <= CellOf(z + margin); cz++)
        {
            if (!rows.TryGetValue(cz, out var row)) continue;
            var dz = Math.Max(0, Math.Max(cz * Cell - z, z - (cz + 1) * Cell));
            foreach (var run in row) { var dx = Math.Max(0, Math.Max(run.From * Cell - x, x - (run.To + 1) * Cell)); if (dx * dx + dz * dz <= margin * margin) return true; }
        }
        return false;
    }
    /// <summary>The middle of one of its squares by number.</summary>
    public (double X, double Z) At(long index)
    {
        var at = ends.BinarySearch(index + 1); if (at < 0) at = ~at; var run = runs[at];
        return ((run.To - (ends[at] - 1 - index) + .5) * Cell, (run.Z + .5) * Cell);
    }
    public (double X, double Z) Middle()
    {
        if (Empty) return (0, 0); double x = 0, z = 0;
        foreach (var run in runs) { var many = run.To - run.From + 1; x += (run.From + run.To + 1) * .5 * Cell * many; z += (run.Z + .5) * Cell * many; }
        return (x / Cells, z / Cells);
    }

    /// <summary>One touch of the brush: a circle painted or wiped out.</summary>
    public static List<CellRun> Paint(IReadOnlyList<CellRun> painted, double x, double z, double radius, bool erase, double width, double depth)
    {
        var rows = painted.GroupBy(r => r.Z).ToDictionary(g => g.Key, g => g.Select(r => (r.From, r.To)).ToList());
        long lastX = CellOf(width - 1e-6), lastZ = CellOf(depth - 1e-6);
        for (var cz = Math.Max(0, CellOf(z - radius)); cz <= Math.Min(lastZ, CellOf(z + radius)); cz++)
        {
            var dz = (cz + .5) * Cell - z; var half = radius * radius - dz * dz; if (half < 0) continue; half = Math.Sqrt(half);
            long from = Math.Max(0, (long)Math.Ceiling((x - half) / Cell - .5)), to = Math.Min(lastX, (long)Math.Floor((x + half) / Cell - .5)); if (to < from) continue;
            var row = rows.GetValueOrDefault(cz) ?? [];
            if (erase) row = [.. row.SelectMany(r => new[] { (r.From, To: Math.Min(r.To, from - 1)), (From: Math.Max(r.From, to + 1), r.To) }).Where(r => r.Item2 >= r.Item1)];
            else
            {
                foreach (var old in row.Where(r => r.To >= from - 1 && r.From <= to + 1).ToList()) { row.Remove(old); from = Math.Min(from, old.From); to = Math.Max(to, old.To); }
                row.Add((from, to));
            }
            rows[cz] = row;
        }
        return [.. rows.OrderBy(r => r.Key).SelectMany(r => r.Value.OrderBy(v => v.From).Select(v => new CellRun { Z = r.Key, From = v.From, To = v.To }))];
    }
}
