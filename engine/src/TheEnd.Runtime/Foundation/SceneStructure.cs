using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Foundation;

/// <summary>What the editor shows and allows because of the scene tree. Worked out from the project, never stored.</summary>
public sealed record SceneView(HashSet<string> Hidden, HashSet<string> Locked);

/// <summary>
/// Folders only arrange the author's list: they move nothing and mean nothing in the game. A group holds objects together for selection and gestures.
/// Each object stays an ordinary placement, so ungrouping or leaving a folder loses nothing.
/// </summary>
public static class SceneStructure
{
    /// <summary>A flag on a folder holds for everything inside it, however deep.</summary>
    public static SceneView View(ProjectDocument project)
    {
        var folders = project.SceneFolders.ToDictionary(f => f.Id, StringComparer.Ordinal);
        bool Inherited(string? id, Func<SceneFolder, bool> flag)
        {
            for (var depth = 0; id is not null && depth <= folders.Count && folders.TryGetValue(id, out var folder); depth++, id = folder.ParentFolderId)
                if (flag(folder)) return true;
            return false;
        }
        var hidden = new HashSet<string>(StringComparer.Ordinal); var locked = new HashSet<string>(StringComparer.Ordinal);
        if (folders.Count == 0) return new(hidden, locked);
        foreach (var p in project.Placements)
        {
            if (p.FolderId is null) continue;
            if (Inherited(p.FolderId, f => f.EditorHidden == true)) hidden.Add(p.Id);
            if (Inherited(p.FolderId, f => f.EditorLocked == true)) locked.Add(p.Id);
        }
        return new(hidden, locked);
    }

    /// <summary>The draw list as the editor uses it: objects of a locked folder behave as locked.</summary>
    public static DrawList Apply(DrawList list, SceneView view) =>
        view.Locked.Count == 0 ? list : list with { Sprites = [.. list.Sprites.Select(s => view.Locked.Contains(s.Id) ? s with { Locked = true } : s)] };

    /// <summary>The objects that go together with this one: its group, or itself.</summary>
    public static List<string> Members(ProjectDocument project, string id)
    {
        var group = project.Placements.FirstOrDefault(p => p.Id == id)?.GroupId;
        return group is null ? [id] : [.. project.Placements.Where(p => p.GroupId == group).Select(p => p.Id)];
    }

    /// <summary>The same for many at once, in one pass: a rectangle over a whole world must not ask about each object separately.</summary>
    public static List<string> Expand(ProjectDocument project, IEnumerable<string> ids)
    {
        var wanted = ids.ToHashSet(StringComparer.Ordinal);
        var groups = project.Placements.Where(p => p.GroupId is not null && wanted.Contains(p.Id)).Select(p => p.GroupId).ToHashSet(StringComparer.Ordinal);
        if (groups.Count > 0) foreach (var p in project.Placements) if (p.GroupId is { } g && groups.Contains(g)) wanted.Add(p.Id);
        return [.. wanted];
    }

    /// <summary>
    /// Copies stay together in groups of their own: a copied group never shares its ID with the original, and a lone copy of one member belongs to none.
    /// A folder the target project does not have is dropped.
    /// </summary>
    public static (List<WorldPlacement> Copies, List<SceneGroup> Groups) RemapCopies(IReadOnlyList<WorldPlacement> copies, ProjectDocument project, Func<string> newId)
    {
        var (placed, groups, _) = RemapCopies(copies, project, newId, () => newId());
        return (placed, groups);
    }
    /// <summary>A copy of a whole composite instance is a new instance that follows the same source, with its local changes; a part of one becomes free objects.</summary>
    public static (List<WorldPlacement> Copies, List<SceneGroup> Groups, List<CompositeInstance> Instances) RemapCopies(IReadOnlyList<WorldPlacement> copies, ProjectDocument project, Func<string> newGroupId, Func<string> newInstanceId)
    {
        var names = project.SceneGroups.ToDictionary(g => g.Id, g => g.Name, StringComparer.Ordinal);
        var folders = project.SceneFolders.Select(f => f.Id).ToHashSet(StringComparer.Ordinal);
        var instances = new List<CompositeInstance>(); var freshInstance = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var group in copies.Where(p => p.CompositeInstanceId is not null).GroupBy(p => p.CompositeInstanceId!))
        {
            var instance = project.CompositeInstances.FirstOrDefault(i => i.Id == group.Key);
            var originals = project.Placements.Where(p => p.CompositeInstanceId == group.Key).ToDictionary(p => p.CompositeNodeId ?? p.Id, StringComparer.Ordinal);
            if (instance is null || originals.Count != group.Count() || !originals.TryGetValue(group.First().CompositeNodeId ?? "", out var origin)) continue;
            var id = newInstanceId(); freshInstance[group.Key] = id;
            instances.Add(instance with { Id = id, X = instance.X + group.First().X - origin.X, Z = instance.Z + group.First().Z - origin.Z });
        }
        var together = copies.Where(p => p.GroupId is not null && p.CompositeInstanceId is null).GroupBy(p => p.GroupId!).Where(g => g.Count() > 1).ToDictionary(g => g.Key, _ => newGroupId(), StringComparer.Ordinal);
        var groups = together.Select(pair => new SceneGroup { Id = pair.Value, Name = (names.GetValueOrDefault(pair.Key) ?? "Группа") + " (копия)" }).ToList();
        var placed = copies.Select(p =>
        {
            var folder = p.FolderId is { } f && folders.Contains(f) ? f : null;
            if (p.CompositeInstanceId is { } old)
                return freshInstance.TryGetValue(old, out var fresh) ? p with { CompositeInstanceId = fresh, GroupId = fresh, FolderId = folder } : p with { CompositeInstanceId = null, CompositeNodeId = null, GroupId = null, FolderId = folder };
            return p with { GroupId = p.GroupId is { } g && together.TryGetValue(g, out var made) ? made : null, FolderId = folder };
        }).ToList();
        return (placed, groups, instances);
    }

    /// <summary>Removing a folder keeps what is in it: objects and subfolders move one level up.</summary>
    public static ProjectDocument RemoveFolder(ProjectDocument p, string id)
    {
        if (p.SceneFolders.FirstOrDefault(f => f.Id == id) is not { } folder) throw new InvalidDataException("Папка не найдена.");
        return p with
        {
            SceneFolders = [.. p.SceneFolders.Where(f => f.Id != id).Select(f => f.ParentFolderId == id ? f with { ParentFolderId = folder.ParentFolderId } : f)],
            Placements = [.. p.Placements.Select(o => o.FolderId == id ? o with { FolderId = folder.ParentFolderId } : o)]
        };
    }
    /// <summary>Ungrouping keeps the objects.</summary>
    public static ProjectDocument RemoveGroup(ProjectDocument p, string id)
    {
        if (p.SceneGroups.All(g => g.Id != id)) throw new InvalidDataException("Группа не найдена.");
        return p with { SceneGroups = [.. p.SceneGroups.Where(g => g.Id != id)], Placements = [.. p.Placements.Select(o => o.GroupId == id ? o with { GroupId = null } : o)] };
    }
    /// <summary>A group left with nothing in it goes away with its last object.</summary>
    public static ProjectDocument DropEmptyGroups(ProjectDocument p)
    {
        if (p.SceneGroups.Count == 0) return p;
        var used = p.Placements.Select(o => o.GroupId).OfType<string>().ToHashSet(StringComparer.Ordinal);
        return p.SceneGroups.All(g => used.Contains(g.Id)) ? p : p with { SceneGroups = [.. p.SceneGroups.Where(g => used.Contains(g.Id))] };
    }
    public static void Validate(ProjectDocument p)
    {
        var folders = p.SceneFolders.ToDictionary(f => f.Id, StringComparer.Ordinal); // Throws on a repeated ID; the caller turns it into a rejection.
        foreach (var folder in p.SceneFolders)
        {
            if (string.IsNullOrWhiteSpace(folder.Name)) throw new InvalidDataException("Введите название папки.");
            var seen = new HashSet<string>(StringComparer.Ordinal) { folder.Id };
            for (var parent = folder.ParentFolderId; parent is not null; parent = folders[parent].ParentFolderId)
            {
                if (!folders.ContainsKey(parent)) throw new InvalidDataException($"Папка «{folder.Name}» лежит в несуществующей папке.");
                if (!seen.Add(parent)) throw new InvalidDataException($"Папка «{folder.Name}» оказалась внутри самой себя.");
            }
        }
        if (p.SceneGroups.Select(g => g.Id).Distinct(StringComparer.Ordinal).Count() != p.SceneGroups.Count) throw new InvalidDataException("Повторяющийся ID группы.");
        foreach (var placement in p.Placements)
            if (placement.FolderId is { } folder && !folders.ContainsKey(folder)) throw new InvalidDataException("Объект лежит в несуществующей папке.");
    }
}
