using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Foundation;

/// <summary>
/// What the author has selected: one model for the map, the Scene panel and the Inspector.
/// The primary object carries the gizmo and fills the Inspector; the anchor is where a list range starts.
/// It lives in the editor session, never in the project: a selection is not part of the world.
/// </summary>
public sealed class SelectionModel
{
    private readonly List<string> ids = [];
    private readonly HashSet<string> set = new(StringComparer.Ordinal);
    public IReadOnlyList<string> Ids => ids;
    public string? Primary { get; private set; }
    public string? Anchor { get; private set; }
    public int Count => ids.Count;
    public bool Contains(string id) => set.Contains(id);
    public event Action? Changed;

    public void Clear() => Replace([]);
    public void Replace(IEnumerable<string> next, string? primary = null)
    {
        var chosen = next.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToList();
        primary = primary is not null && chosen.Contains(primary, StringComparer.Ordinal) ? primary : chosen.LastOrDefault();
        if (chosen.SequenceEqual(ids, StringComparer.Ordinal) && primary == Primary) return;
        ids.Clear(); ids.AddRange(chosen);
        set.Clear(); set.UnionWith(chosen);
        Primary = primary;
        if (Anchor is null || !set.Contains(Anchor)) Anchor = primary;
        Changed?.Invoke();
    }
    /// <summary>Ctrl+click: in or out of the set; an added object becomes primary.</summary>
    public void Toggle(string id)
    {
        if (set.Contains(id)) Replace(ids.Where(other => other != id), Primary == id ? null : Primary);
        else Replace(ids.Append(id), id);
    }
    public void Add(IEnumerable<string> more) => Replace(ids.Concat(more), Primary);
    /// <summary>After any change of the world: what no longer exists leaves the selection, as after a deletion, an Undo or another project.</summary>
    public void Retain(IEnumerable<string> existing)
    {
        var alive = existing as ISet<string> ?? existing.ToHashSet(StringComparer.Ordinal);
        if (ids.All(alive.Contains)) return;
        Replace(ids.Where(alive.Contains), Primary is not null && alive.Contains(Primary) ? Primary : null);
    }
}

/// <summary>One gesture on a set: "move" uses Dx and Dz; "scale" and "rotate" turn around the pivot, which is the primary object.</summary>
public sealed record GroupChange(string Mode, double Dx = 0, double Dz = 0, double Factor = 1, double Degrees = 0, double PivotX = 0, double PivotZ = 0);

/// <summary>What a gesture does to the placements of a set. No randomness and no drawing: the same input gives the same result.</summary>
public static class GroupEdits
{
    /// <summary>Locked objects stay out of every group action.</summary>
    public static List<WorldPlacement> Editable(IEnumerable<WorldPlacement> selected) => [.. selected.Where(p => p.Locked != true)];

    /// <summary>Only what the gesture changes is written: moving never touches a size, so nothing drifts.</summary>
    public static WorldPlacement Apply(WorldPlacement p, GroupChange change)
    {
        switch (change.Mode)
        {
            case "move": return p with { X = p.X + change.Dx, Z = p.Z + change.Dz };
            case "scale":
                return p with { X = change.PivotX + (p.X - change.PivotX) * change.Factor, Z = change.PivotZ + (p.Z - change.PivotZ) * change.Factor,
                    Width = p.Width * change.Factor, Height = p.Height * change.Factor };
            case "rotate":
                var radians = change.Degrees * Math.PI / 180; var cos = Math.Cos(radians); var sin = Math.Sin(radians);
                var x = p.X - change.PivotX; var z = p.Z - change.PivotZ;
                return p with { X = change.PivotX + x * cos - z * sin, Z = change.PivotZ + x * sin + z * cos, Rotation = NormalizeDegrees(p.Rotation + change.Degrees) };
            default: throw new InvalidDataException("Неизвестное групповое действие.");
        }
    }
    public static double NormalizeDegrees(double value)
    {
        value %= 360; if (value > 180) value -= 360; if (value < -180) value += 360; return value;
    }
    /// <summary>The set stops at the edge of the world as a whole, so the distances inside it stay exact. An object already outside may only come closer.</summary>
    public static (double Dx, double Dz) ClampMove(IReadOnlyCollection<(double X, double Z)> points, double worldWidth, double worldDepth, double dx, double dz)
    {
        if (points.Count == 0) return (dx, dz);
        var minX = points.Min(p => p.X); var maxX = points.Max(p => p.X); var minZ = points.Min(p => p.Z); var maxZ = points.Max(p => p.Z);
        return (Math.Clamp(dx, Math.Min(0, -minX), Math.Max(0, worldWidth - maxX)), Math.Clamp(dz, Math.Min(0, -minZ), Math.Max(0, worldDepth - maxZ)));
    }
    /// <summary>Copies with new IDs, one offset for all. The hero has one starting point, so it is not copied; a copy of a locked object would start unlocked, so those stay out too.</summary>
    public static List<WorldPlacement> Duplicates(IEnumerable<WorldPlacement> selected, double offsetX, double offsetZ, Func<string> newId) =>
        [.. Editable(selected).Where(p => p.Kind != "spawn").Select(p => p with { Id = newId(), X = p.X + offsetX, Z = p.Z + offsetZ })];

    public static bool IsGround(DrawSprite sprite) => sprite.Layer == WorldLaw.GroundLayer;

    /// <summary>
    /// What a selection rectangle takes: everything it touches except locked objects. Ground tiles join only when the rectangle
    /// holds nothing else: on a paved square the author wants the things standing on it, not hundreds of tiles.
    /// </summary>
    public static List<string> InRectangle(IEnumerable<DrawSprite> sprites, double x0, double z0, double x1, double z1)
    {
        var (left, right) = (Math.Min(x0, x1), Math.Max(x0, x1)); var (top, bottom) = (Math.Min(z0, z1), Math.Max(z0, z1));
        var touched = sprites.Where(s => s.Id != "reference" && s.Locked != true && Touches(s, left, right, top, bottom)).ToList();
        var standing = touched.Where(s => !IsGround(s)).Select(s => s.Id).ToList();
        return standing.Count > 0 ? standing : [.. touched.Select(s => s.Id)];
    }
    private static bool Touches(DrawSprite s, double left, double right, double top, double bottom)
    {
        var pivotX = s.Kind == "object" ? .5 : s.PivotX; var pivotY = s.Kind == "object" ? .5 : s.PivotY;
        var radians = s.Rotation * Math.PI / 180; var cos = Math.Cos(radians); var sin = Math.Sin(radians);
        var (minX, maxX, minZ, maxZ) = (double.MaxValue, double.MinValue, double.MaxValue, double.MinValue);
        foreach (var (u, v) in new[] { (-pivotX, -pivotY), (1 - pivotX, -pivotY), (1 - pivotX, 1 - pivotY), (-pivotX, 1 - pivotY) })
        {
            var x = s.X + u * s.Width * cos - v * s.Height * sin; var z = s.Z + u * s.Width * sin + v * s.Height * cos;
            minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minZ = Math.Min(minZ, z); maxZ = Math.Max(maxZ, z);
        }
        return maxX >= left && minX <= right && maxZ >= top && minZ <= bottom;
    }
}
