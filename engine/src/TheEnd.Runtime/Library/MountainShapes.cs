using System.Text.Json;

namespace TheEnd.Runtime.Library;

/// <summary>What a mountain picture covers: for each column the top and the bottom of the drawing, in shares of the picture from its top.</summary>
public sealed class MountainShape
{
    private readonly float[] top, bottom;
    internal MountainShape(byte[] columns, int rows)
    {
        top = new float[columns.Length / 2]; bottom = new float[top.Length];
        for (var i = 0; i < top.Length; i++) { top[i] = columns[i * 2] / (float)rows; bottom[i] = columns[i * 2 + 1] / (float)rows; }
    }
    /// <summary>The edges at a share of the width; false beside the drawing.</summary>
    public bool At(double u, out double from, out double to)
    {
        from = to = 0; if (u < 0 || u >= 1) return false;
        var at = u * top.Length - .5; int a = Math.Clamp((int)Math.Floor(at), 0, top.Length - 1), b = Math.Min(top.Length - 1, a + 1); var t = Math.Clamp(at - a, 0, 1);
        if (top[a] >= bottom[a]) a = b; if (top[b] >= bottom[b]) b = a; if (top[a] >= bottom[a]) return false;
        from = top[a] + (top[b] - top[a]) * t; to = bottom[a] + (bottom[b] - bottom[a]) * t; return true;
    }
    public bool Covers(double u, double v) => At(u, out var from, out var to) && v >= from && v <= to;

    private static readonly Dictionary<string, MountainShape> All = Read();
    /// <summary>The outline of a library mountain; null for anything else.</summary>
    public static MountainShape? Of(string? libraryId) => libraryId is null ? null : All.GetValueOrDefault(libraryId);
    private static Dictionary<string, MountainShape> Read()
    {
        using var stream = typeof(MountainShape).Assembly.GetManifestResourceStream("MountainShapes.json")!; using var document = JsonDocument.Parse(stream);
        var rows = document.RootElement.GetProperty("rows").GetInt32();
        return document.RootElement.GetProperty("shapes").EnumerateObject().ToDictionary(p => p.Name, p => new MountainShape(p.Value.GetBytesFromBase64(), rows), StringComparer.Ordinal);
    }
}
