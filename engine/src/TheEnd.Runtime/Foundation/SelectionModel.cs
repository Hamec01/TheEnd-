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
        [.. Editable(selected).Where(p => p.Kind != "spawn").Select(p => Rooms.WithoutRoom(p) with { Id = newId(), X = p.X + offsetX, Z = p.Z + offsetZ })];

    /// <summary>The clipboard is plain text in the project's own format: no references into running code, so it can outlive the project it came from.</summary>
    public static string Copy(IEnumerable<WorldPlacement> selected) => ContractJson.Write(Editable(selected).Where(p => p.Kind != "spawn").Select(Rooms.WithoutRoom).ToList());

    /// <summary>
    /// New objects from the clipboard, one offset for all so the geometry inside stays exact. With a target the middle of the set lands on it,
    /// otherwise the set appears a step aside. What this project cannot draw stays out and is counted, instead of breaking the whole paste.
    /// </summary>
    public static (List<WorldPlacement> Placed, int Skipped) Paste(string clipboard, ProjectDocument project, (double X, double Z)? target, Func<string> newId)
    {
        var source = ContractJson.Read<List<WorldPlacement>>(clipboard);
        var assets = project.Assets.Select(a => a.Id).ToHashSet(StringComparer.Ordinal); var prefabs = project.Prefabs.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        var usable = source.Where(p => assets.Contains(p.AssetId) && (p.PrefabId is null || prefabs.Contains(p.PrefabId))).ToList();
        if (usable.Count == 0) return ([], source.Count);
        var space = project.Spaces[0];
        var middle = (X: (usable.Min(p => p.X) + usable.Max(p => p.X)) / 2, Z: (usable.Min(p => p.Z) + usable.Max(p => p.Z)) / 2);
        var (dx, dz) = target is { } at ? (at.X - middle.X, at.Z - middle.Z) : (1.0, 1.0);
        (dx, dz) = ClampMove([.. usable.Select(p => (p.X, p.Z))], space.Width, space.Depth, dx, dz);
        return ([.. usable.Select(p => p with { Id = newId(), SpaceId = space.Id, X = p.X + dx, Z = p.Z + dz })], source.Count - usable.Count);
    }

    /// <summary>The drawn rectangle: objects are anchored at the middle, characters at the feet. Rotation is left out, as a turned object has no clean edge to line up.</summary>
    public static (double Left, double Right, double Top, double Bottom) Bounds(WorldPlacement p) =>
        p.Kind is "npc" or "spawn" ? (p.X - p.Width / 2, p.X + p.Width / 2, p.Z - p.Height, p.Z) : (p.X - p.Width / 2, p.X + p.Width / 2, p.Z - p.Height / 2, p.Z + p.Height / 2);

    /// <summary>Lines the set up inside its own bounds: "left", "centerX", "right", "top", "centerZ" or "bottom".</summary>
    public static List<WorldPlacement> Align(IReadOnlyCollection<WorldPlacement> selected, string edge)
    {
        var items = Editable(selected);
        if (items.Count < 2) return items;
        var boxes = items.Select(Bounds).ToList();
        var line = edge switch
        {
            "left" => boxes.Min(b => b.Left), "right" => boxes.Max(b => b.Right), "centerX" => (boxes.Min(b => b.Left) + boxes.Max(b => b.Right)) / 2,
            "top" => boxes.Min(b => b.Top), "bottom" => boxes.Max(b => b.Bottom), "centerZ" => (boxes.Min(b => b.Top) + boxes.Max(b => b.Bottom)) / 2,
            _ => throw new InvalidDataException("Неизвестное выравнивание.")
        };
        return [.. items.Select(p =>
        {
            var b = Bounds(p);
            return edge switch
            {
                "left" => p with { X = p.X + line - b.Left }, "right" => p with { X = p.X + line - b.Right }, "centerX" => p with { X = p.X + line - (b.Left + b.Right) / 2 },
                "top" => p with { Z = p.Z + line - b.Top }, "bottom" => p with { Z = p.Z + line - b.Bottom }, _ => p with { Z = p.Z + line - (b.Top + b.Bottom) / 2 }
            };
        })];
    }

    /// <summary>Equal distance between the middles along one axis ("x" or "z"); the outermost two stay. Ties are broken by ID, so the result does not depend on the order of selecting.</summary>
    public static List<WorldPlacement> Distribute(IReadOnlyCollection<WorldPlacement> selected, string axis)
    {
        var items = Editable(selected);
        if (items.Count < 3) return items;
        double Middle(WorldPlacement p) { var b = Bounds(p); return axis == "x" ? (b.Left + b.Right) / 2 : (b.Top + b.Bottom) / 2; }
        var ordered = items.OrderBy(Middle).ThenBy(p => p.Id, StringComparer.Ordinal).ToList();
        var first = Middle(ordered[0]); var step = (Middle(ordered[^1]) - first) / (ordered.Count - 1);
        return [.. ordered.Select((p, i) => i == 0 || i == ordered.Count - 1 ? p : axis == "x" ? p with { X = p.X + first + step * i - Middle(p) } : p with { Z = p.Z + first + step * i - Middle(p) })];
    }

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
