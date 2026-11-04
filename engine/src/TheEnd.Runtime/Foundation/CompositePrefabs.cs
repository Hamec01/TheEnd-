using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Foundation;

/// <summary>What changing a source did to its instances, for the author to read.</summary>
public sealed record CompositeUpdate(int Instances, int FieldsKept, int NodesAdded, int ObjectsRemoved, int ObjectsOrphaned);

/// <summary>
/// A composite prefab is a template of several objects. An instance on the map is ordinary placements linked to the template by node,
/// so the game, physics and drawing need to know nothing about it. A local change is simply a value that differs from what the template
/// gives: when the source changes, values still equal to the old template follow it, the rest stay. Nothing is overwritten silently.
/// Only one level: a node is never itself a composite, so a cycle cannot exist.
/// </summary>
public static class CompositePrefabs
{
    private const double Tolerance = 1e-6;
    private static bool Same(double a, double b) => Math.Abs(a - b) < Tolerance;
    private static bool SameOverrides(PlacementOverrides? a, PlacementOverrides? b) => ReferenceEquals(a, b) || ContractJson.Write(a) == ContractJson.Write(b);

    /// <summary>A template from selected objects, in coordinates around their middle. Links to other instances are not carried over: the result is flat.</summary>
    public static CompositePrefab FromSelection(IReadOnlyList<WorldPlacement> selected, string id, string name)
    {
        if (selected.Count == 0) throw new InvalidDataException("Выделите объекты для составного prefab.");
        var middleX = (selected.Min(p => p.X) + selected.Max(p => p.X)) / 2; var middleZ = (selected.Min(p => p.Z) + selected.Max(p => p.Z)) / 2;
        return new CompositePrefab { Id = id, Name = name, Revision = 1, Nodes = [.. selected.Select((p, i) => new CompositeNode { NodeId = $"node-{i + 1}", AssetId = p.AssetId, PrefabId = p.PrefabId, Kind = p.Kind ?? "object", Name = p.Name,
            X = p.X - middleX, Z = p.Z - middleZ, Width = p.Width, Height = p.Height, Rotation = p.Rotation, Layer = p.Layer, FlipX = p.FlipX, Overrides = p.Overrides })] };
    }

    /// <summary>The object this node gives in this instance when nothing has been changed locally.</summary>
    public static WorldPlacement Expected(ProjectDocument project, CompositeInstance instance, CompositeNode node, string id)
    {
        var radians = instance.Rotation * Math.PI / 180; var cos = Math.Cos(radians); var sin = Math.Sin(radians);
        return new WorldPlacement { Id = id, AssetId = node.AssetId, PrefabId = node.PrefabId, SpaceId = project.Spaces[0].Id, Kind = node.Kind, Name = node.Name, Layer = node.Layer, FlipX = node.FlipX, Overrides = node.Overrides, Visible = true, Locked = false,
            X = instance.X + instance.Scale * (node.X * cos - node.Z * sin), Z = instance.Z + instance.Scale * (node.X * sin + node.Z * cos),
            Width = node.Width * instance.Scale, Height = node.Height * instance.Scale, Rotation = GroupEdits.NormalizeDegrees(node.Rotation + instance.Rotation),
            GroupId = instance.Id, CompositeInstanceId = instance.Id, CompositeNodeId = node.NodeId };
    }

    /// <summary>Which values of this object differ from the template: its local overrides.</summary>
    public static List<string> OverridesOf(WorldPlacement child, WorldPlacement expected)
    {
        var fields = new List<string>();
        if (!Same(child.X, expected.X) || !Same(child.Z, expected.Z)) fields.Add("положение");
        if (!Same(child.Width, expected.Width) || !Same(child.Height, expected.Height)) fields.Add("размер");
        if (!Same(child.Rotation, expected.Rotation)) fields.Add("поворот");
        if (child.AssetId != expected.AssetId || child.PrefabId != expected.PrefabId) fields.Add("картинка");
        if (child.Name != expected.Name) fields.Add("имя");
        if (child.Kind != expected.Kind) fields.Add("тип");
        if ((child.Layer ?? 0) != (expected.Layer ?? 0)) fields.Add("слой");
        if ((child.FlipX == true) != (expected.FlipX == true)) fields.Add("зеркало");
        if (!SameOverrides(child.Overrides, expected.Overrides)) fields.Add("компоненты");
        return fields;
    }

    /// <summary>Each value equal to the old template follows the new one; each that was changed locally stays.</summary>
    private static (WorldPlacement Merged, int Kept) Merge(WorldPlacement child, WorldPlacement was, WorldPlacement now)
    {
        var kept = 0;
        double Number(double current, double before, double after) { if (Same(current, before)) return after; kept++; return current; }
        T Value<T>(T current, T before, T after) { if (EqualityComparer<T>.Default.Equals(current, before)) return after; kept++; return current; }
        var overrides = child.Overrides;
        if (SameOverrides(child.Overrides, was.Overrides)) overrides = now.Overrides; else kept++;
        return (child with
        {
            X = Number(child.X, was.X, now.X), Z = Number(child.Z, was.Z, now.Z), Width = Number(child.Width, was.Width, now.Width), Height = Number(child.Height, was.Height, now.Height),
            Rotation = Number(child.Rotation, was.Rotation, now.Rotation), AssetId = Value(child.AssetId, was.AssetId, now.AssetId), PrefabId = Value(child.PrefabId, was.PrefabId, now.PrefabId),
            Name = Value(child.Name, was.Name, now.Name), Kind = Value(child.Kind, was.Kind, now.Kind), Layer = Value(child.Layer ?? 0, was.Layer ?? 0, now.Layer ?? 0), FlipX = Value(child.FlipX == true, was.FlipX == true, now.FlipX == true) ? true : null, Overrides = overrides
        }, kept);
    }

    /// <summary>New or changed source. Every instance follows at once, in the same command; a node with nobody's changes that left the template goes, one with local changes stays as a free object.</summary>
    public static (ProjectDocument Project, CompositeUpdate Update) Upsert(ProjectDocument p, CompositePrefab source)
    {
        var old = p.CompositePrefabs.FirstOrDefault(c => c.Id == source.Id);
        var next = old is null ? source : source with { Revision = old.Revision + 1 };
        var placements = p.Placements.ToList();
        var (kept, added, removed, orphaned, instances) = (0, 0, 0, 0, 0);
        if (old is not null)
            foreach (var instance in p.CompositeInstances.Where(i => i.CompositeId == source.Id))
            {
                instances++;
                var children = placements.Where(c => c.CompositeInstanceId == instance.Id).ToDictionary(c => c.CompositeNodeId ?? c.Id, StringComparer.Ordinal);
                foreach (var node in next.Nodes)
                {
                    var before = old.Nodes.FirstOrDefault(n => n.NodeId == node.NodeId);
                    children.TryGetValue(node.NodeId, out var child);
                    if (child is null)
                    {
                        // A node the author removed from this instance stays removed; only a really new node appears.
                        if (before is null) { placements.Add(Expected(p, instance, node, ChildId(instance, node))); added++; }
                        continue;
                    }
                    if (before is null) continue;
                    var (merged, fields) = Merge(child, Expected(p, instance, before, child.Id), Expected(p, instance, node, child.Id));
                    kept += fields;
                    placements[placements.IndexOf(child)] = merged;
                }
                foreach (var gone in old.Nodes.Where(n => next.Nodes.All(x => x.NodeId != n.NodeId)))
                {
                    if (!children.TryGetValue(gone.NodeId, out var child)) continue;
                    if (OverridesOf(child, Expected(p, instance, gone, child.Id)).Count == 0) { placements.Remove(child); removed++; }
                    else { placements[placements.IndexOf(child)] = child with { CompositeInstanceId = null, CompositeNodeId = null, GroupId = null }; orphaned++; }
                }
            }
        return (p with { Placements = placements, CompositePrefabs = [.. p.CompositePrefabs.Where(c => c.Id != source.Id), next] }, new(instances, kept, added, removed, orphaned));
    }
    private static string ChildId(CompositeInstance instance, CompositeNode node) => $"{instance.Id}-{node.NodeId}";

    public static ProjectDocument Place(ProjectDocument p, CompositeInstance instance)
    {
        if (p.CompositePrefabs.FirstOrDefault(c => c.Id == instance.CompositeId) is not { } source) throw new InvalidDataException("Составной prefab не найден.");
        if (p.CompositeInstances.Any(i => i.Id == instance.Id)) throw new InvalidDataException("Такой экземпляр уже есть.");
        return p with { CompositeInstances = [.. p.CompositeInstances, instance], Placements = [.. p.Placements, .. source.Nodes.Select(n => Expected(p, instance, n, ChildId(instance, n)))] };
    }
    public static ProjectDocument SetInstance(ProjectDocument p, CompositeInstance instance) =>
        p with { CompositeInstances = [.. p.CompositeInstances.Where(i => i.Id != instance.Id), instance] };

    /// <summary>The objects stay exactly where they are and become free: nothing follows the source any more.</summary>
    public static ProjectDocument Detach(ProjectDocument p, string instanceId)
    {
        if (p.CompositeInstances.All(i => i.Id != instanceId)) throw new InvalidDataException("Экземпляр не найден.");
        return p with { CompositeInstances = [.. p.CompositeInstances.Where(i => i.Id != instanceId)],
            Placements = [.. p.Placements.Select(o => o.CompositeInstanceId == instanceId ? o with { CompositeInstanceId = null, CompositeNodeId = null, GroupId = null } : o)] };
    }
    public static ProjectDocument Remove(ProjectDocument p, string id)
    {
        if (p.CompositePrefabs.All(c => c.Id != id)) throw new InvalidDataException("Составной prefab не найден.");
        var used = p.CompositeInstances.Count(i => i.CompositeId == id);
        if (used > 0) throw new InvalidDataException($"На карте экземпляров: {used}. Сначала отсоедините их.");
        return p with { CompositePrefabs = [.. p.CompositePrefabs.Where(c => c.Id != id)] };
    }
    /// <summary>An instance with no objects left goes away with its last one.</summary>
    public static ProjectDocument DropEmptyInstances(ProjectDocument p)
    {
        if (p.CompositeInstances.Count == 0) return p;
        var used = p.Placements.Select(o => o.CompositeInstanceId).OfType<string>().ToHashSet(StringComparer.Ordinal);
        return p.CompositeInstances.All(i => used.Contains(i.Id)) ? p : p with { CompositeInstances = [.. p.CompositeInstances.Where(i => used.Contains(i.Id))] };
    }

    /// <summary>The instance after a gesture on all its objects at once: the same rule as for the objects, so none of them starts to look changed.</summary>
    public static CompositeInstance Apply(CompositeInstance instance, GroupChange change)
    {
        switch (change.Mode)
        {
            case "move": return instance with { X = instance.X + change.Dx, Z = instance.Z + change.Dz };
            case "scale": return instance with { X = change.PivotX + (instance.X - change.PivotX) * change.Factor, Z = change.PivotZ + (instance.Z - change.PivotZ) * change.Factor, Scale = instance.Scale * change.Factor };
            case "rotate":
                var radians = change.Degrees * Math.PI / 180; var cos = Math.Cos(radians); var sin = Math.Sin(radians);
                var x = instance.X - change.PivotX; var z = instance.Z - change.PivotZ;
                return instance with { X = change.PivotX + x * cos - z * sin, Z = change.PivotZ + x * sin + z * cos, Rotation = GroupEdits.NormalizeDegrees(instance.Rotation + change.Degrees) };
            default: throw new InvalidDataException("Неизвестное групповое действие.");
        }
    }
    /// <summary>The source with this object's current values on its node: "Apply override to source".</summary>
    public static CompositePrefab WithNodeFrom(CompositePrefab source, CompositeInstance instance, WorldPlacement child)
    {
        var radians = -instance.Rotation * Math.PI / 180; var cos = Math.Cos(radians); var sin = Math.Sin(radians);
        var dx = (child.X - instance.X) / instance.Scale; var dz = (child.Z - instance.Z) / instance.Scale;
        return source with { Nodes = [.. source.Nodes.Select(n => n.NodeId != child.CompositeNodeId ? n : n with { X = dx * cos - dz * sin, Z = dx * sin + dz * cos, Width = child.Width / instance.Scale, Height = child.Height / instance.Scale,
            Rotation = GroupEdits.NormalizeDegrees(child.Rotation - instance.Rotation), AssetId = child.AssetId, PrefabId = child.PrefabId, Kind = child.Kind ?? "object", Name = child.Name, Layer = child.Layer, FlipX = child.FlipX, Overrides = child.Overrides })] };
    }
    public static void Validate(ProjectDocument p)
    {
        if (p.CompositePrefabs.Count == 0 && p.CompositeInstances.Count == 0) return;
        var assets = p.Assets.Select(a => a.Id).ToHashSet(StringComparer.Ordinal); var prefabs = p.Prefabs.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        if (p.CompositePrefabs.Select(c => c.Id).Distinct(StringComparer.Ordinal).Count() != p.CompositePrefabs.Count) throw new InvalidDataException("Повторяющийся ID составного prefab.");
        if (p.CompositeInstances.Select(c => c.Id).Distinct(StringComparer.Ordinal).Count() != p.CompositeInstances.Count) throw new InvalidDataException("Повторяющийся ID экземпляра.");
        foreach (var source in p.CompositePrefabs)
        {
            if (string.IsNullOrWhiteSpace(source.Name)) throw new InvalidDataException("Введите название составного prefab.");
            if (source.Nodes.Count == 0) throw new InvalidDataException($"«{source.Name}»: пустой составной prefab.");
            if (source.Nodes.Select(n => n.NodeId).Distinct(StringComparer.Ordinal).Count() != source.Nodes.Count) throw new InvalidDataException($"«{source.Name}»: повторяющийся узел.");
            foreach (var node in source.Nodes)
                if (!assets.Contains(node.AssetId) || node.PrefabId is { } prefab && !prefabs.Contains(prefab)) throw new InvalidDataException($"«{source.Name}»: узел ссылается на отсутствующий ресурс.");
        }
        foreach (var instance in p.CompositeInstances)
        {
            if (p.CompositePrefabs.All(c => c.Id != instance.CompositeId)) throw new InvalidDataException("Экземпляр ссылается на отсутствующий составной prefab.");
            if (instance.Scale <= 0) throw new InvalidDataException("Масштаб экземпляра должен быть больше нуля.");
        }
        var instances = p.CompositeInstances.Select(i => i.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var placement in p.Placements)
            if (placement.CompositeInstanceId is { } id && !instances.Contains(id)) throw new InvalidDataException("Объект ссылается на отсутствующий экземпляр.");
    }
}
