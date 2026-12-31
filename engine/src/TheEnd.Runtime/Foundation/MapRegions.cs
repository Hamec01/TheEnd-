using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;

namespace TheEnd.Runtime.Foundation;

/// <summary>
/// The author's division of the world for editing: big parts, and smaller ones inside them. One is opened at a time and only what stands in it can
/// change. The game knows nothing of it. Neighbours share their border point by point, so moving a point moves it in all of them and no gap opens.
/// </summary>
public static class MapRegions
{
    public static bool Contains(MapRegion region, double x, double z)
    {
        var inside = false; var p = region.Points;
        for (int i = 0, j = p.Count - 1; i < p.Count; j = i++)
            if ((p[i].Z > z) != (p[j].Z > z) && x < (p[j].X - p[i].X) * (z - p[i].Z) / (p[j].Z - p[i].Z) + p[i].X) inside = !inside;
        return inside;
    }
    /// <summary>The same for a point in a room: a room belongs where its house stands. A room no door leads to belongs everywhere.</summary>
    public static bool Holds(ProjectDocument project, MapRegion region, double x, double z)
    {
        if (Rooms.Around(project, x, z) is not { } room) return Contains(region, x, z);
        var houses = project.Placements.Where(p => p.Overrides?.Door?.RoomId == room.Id && Rooms.Around(project, p.X, p.Z)?.Id != room.Id).ToList();
        return houses.Count == 0 || houses.Any(p => Rooms.Around(project, p.X, p.Z) is not null || Contains(region, p.X, p.Z));
    }
    public static List<MapRegion> Inside(ProjectDocument project, string? parentId) => project.MapRegions.FindAll(r => r.ParentId == parentId);
    public static (double Left, double Top, double Right, double Bottom) Box(MapRegion r) => (r.Points.Min(p => p.X), r.Points.Min(p => p.Z), r.Points.Max(p => p.X), r.Points.Max(p => p.Z));
    /// <summary>From the biggest to this one.</summary>
    public static List<MapRegion> Way(ProjectDocument project, MapRegion? region)
    {
        var way = new List<MapRegion>();
        for (var at = region; at is not null && !way.Contains(at); at = at.ParentId is { } up ? project.MapRegions.Find(r => r.Id == up) : null) way.Insert(0, at);
        return way;
    }

    // ---------- Borders ----------
    private static bool Same(WorldPoint a, WorldPoint b) => a.X == b.X && a.Z == b.Z;
    public static List<MapRegion> MovePoint(IEnumerable<MapRegion> regions, WorldPoint from, WorldPoint to) =>
        [.. regions.Select(r => r.Points.Exists(p => Same(p, from)) ? r with { Points = [.. r.Points.Select(p => Same(p, from) ? to : p)] } : r)];
    /// <summary>A new point on the border between two neighbouring points, for everyone who has this border.</summary>
    public static List<MapRegion> SplitEdge(IEnumerable<MapRegion> regions, WorldPoint a, WorldPoint b, WorldPoint made) => [.. regions.Select(r =>
    {
        for (var i = 0; i < r.Points.Count; i++)
        {
            var p = r.Points[i]; var q = r.Points[(i + 1) % r.Points.Count];
            if (Same(p, a) && Same(q, b) || Same(p, b) && Same(q, a)) { var next = r.Points.ToList(); next.Insert(i + 1, made); return r with { Points = next }; }
        }
        return r;
    })];
    /// <summary>Takes a point away; null where three borders meet, or where a region would be left with two points.</summary>
    public static List<MapRegion>? RemovePoint(IReadOnlyList<MapRegion> regions, WorldPoint point)
    {
        var having = regions.Where(r => r.Points.Exists(p => Same(p, point))).ToList(); if (having.Count == 0 || having.Exists(r => r.Points.Count <= 3)) return null;
        var beside = new HashSet<(double, double)>();
        foreach (var r in having) { var i = r.Points.FindIndex(p => Same(p, point)); foreach (var n in new[] { r.Points[(i + 1) % r.Points.Count], r.Points[(i + r.Points.Count - 1) % r.Points.Count] }) beside.Add((n.X, n.Z)); }
        return beside.Count > 2 ? null : [.. regions.Select(r => having.Contains(r) ? r with { Points = r.Points.FindAll(p => !Same(p, point)) } : r)];
    }

    // ---------- What an open region lets change ----------
    /// <summary>Why these changes do not belong to the open region; null when they do. Definitions (items, people, quests) belong to the whole project.</summary>
    public static string? Refusal(ProjectDocument project, MapRegion region, IEnumerable<EditOperation> operations)
    {
        bool In(double x, double z) => Holds(project, region, x, z);
        bool Object(string id) => project.Placements.Find(p => p.Id == id) is not { } p || In(p.X, p.Z);
        bool All(IEnumerable<WorldPoint> points) => points.All(p => In(p.X, p.Z));
        bool Zone(ZoneDefinition? z) => z is null || In(z.X, z.Z);
        // What did not change outside is not a change there: a range reaches over the border, and its part inside may still be painted.
        bool Painted(HabitatDefinition? before, HabitatDefinition? after)
        {
            static HashSet<(long, long)> Cells(HabitatDefinition? h) => h is null ? [] : [.. new[] { (h.Range, 0L), (h.Den, 1L << 40) }.SelectMany(l => l.Item1.SelectMany(r => Enumerable.Range(0, (int)Math.Max(0, r.To - r.From + 1)).Select(i => (r.Z, r.From + i + l.Item2))))];
            var changed = Cells(before); changed.SymmetricExceptWith(Cells(after)); return changed.All(c => In(((c.Item2 & ((1L << 40) - 1)) + .5) * HabitatArea.Cell, (c.Item1 + .5) * HabitatArea.Cell));
        }
        bool Allowed(EditOperation op) => op.Type switch
        {
            "object.place" => In(op.Placement!.X, op.Placement.Z),
            "object.transform" => Object(op.Placement!.Id) && In(op.Placement.X, op.Placement.Z),
            "object.remove" => Object(op.PlacementId!),
            "terrain.paint" => All(op.TerrainStroke!.Points),
            "terrain.remove" => project.TerrainStrokes.Find(s => s.Id == op.TerrainStrokeId) is not { } s || All(s.Points),
            "zone.upsert" => Zone(op.Zone) && Zone(project.Zones.Find(z => z.Id == op.Zone!.Id)),
            "zone.remove" => Zone(project.Zones.Find(z => z.Id == op.DefinitionId)),
            "wall.upsert" => All(op.Wall!.Points) && All(project.Walls.Find(w => w.Id == op.Wall.Id)?.Points ?? []),
            "wall.remove" => All(project.Walls.Find(w => w.Id == op.DefinitionId)?.Points ?? []),
            "habitat.upsert" => Painted(project.Habitats.Find(h => h.Id == op.Habitat!.Id), op.Habitat),
            "habitat.remove" => Painted(project.Habitats.Find(h => h.Id == op.DefinitionId), null),
            "spawnSource.upsert" => In(op.SpawnSource!.X, op.SpawnSource.Z) && (project.SpawnSources.Find(s => s.Id == op.SpawnSource.Id) is not { } s || In(s.X, s.Z)),
            "spawnSource.remove" => project.SpawnSources.Find(s => s.Id == op.DefinitionId) is not { } s || In(s.X, s.Z),
            "composite.place" => In(op.CompositeInstance!.X, op.CompositeInstance.Z),
            "composite.instance.set" => In(op.CompositeInstance!.X, op.CompositeInstance.Z) && project.Placements.Where(p => p.CompositeInstanceId == op.CompositeInstance.Id).All(p => In(p.X, p.Z)),
            "composite.detach" => project.Placements.Where(p => p.CompositeInstanceId == op.DefinitionId).All(p => In(p.X, p.Z)),
            "variation.place" or "variation.instance.set" => op.VariationInstance is not { X: { } x, Z: { } z } || In(x, z),
            "room.upsert" => project.Rooms.Find(r => r.Id == op.Room!.Id) is not { } r || In(r.X, r.Z),
            "room.remove" => project.Rooms.Find(r => r.Id == op.DefinitionId) is not { } r || In(r.X, r.Z),
            _ => true
        };
        foreach (var op in operations)
        {
            if (op.Type is "world.resize" or "world.reference" or "world.ground" or "world.groundMap" or "world.coverMap" or "world.heightMap" or "scale.set") return "Это меняет весь материк. Сначала вернитесь на большую карту.";
            if (!Allowed(op)) return $"Это за границей области «{region.Name}», там всё защищено.";
        }
        return null;
    }
    /// <summary>Whether something outside the region differs: Undo may give back a change made elsewhere, and the author must hear of it.</summary>
    public static bool OutsideDiffers(ProjectDocument a, ProjectDocument b, MapRegion region)
    {
        static Dictionary<string, (double, double, double, double, double)> Places(ProjectDocument p) => p.Placements.ToDictionary(x => x.Id, x => (x.X, x.Z, x.Width, x.Height, x.Rotation), StringComparer.Ordinal);
        var was = Places(a); var now = Places(b);
        foreach (var id in was.Keys.Union(now.Keys))
            if (was.TryGetValue(id, out var old) is var had && now.TryGetValue(id, out var made) is var has && (had != has || old != made))
                if (had && !Holds(a, region, old.Item1, old.Item2) || has && !Holds(b, region, made.Item1, made.Item2)) return true;
        var strokes = a.TerrainStrokes.Select(s => s.Id).ToHashSet(StringComparer.Ordinal); var later = b.TerrainStrokes.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        return a.TerrainStrokes.Where(s => !later.Contains(s.Id)).Concat(b.TerrainStrokes.Where(s => !strokes.Contains(s.Id))).Any(s => s.Points.Exists(p => !Contains(region, p.X, p.Z)));
    }

    public static void Validate(ProjectDocument p)
    {
        if (p.MapRegions.Count == 0) return;
        var byId = new Dictionary<string, MapRegion>(StringComparer.Ordinal);
        foreach (var r in p.MapRegions) if (!byId.TryAdd(r.Id, r)) throw new InvalidDataException("Повтор ID областей карты.");
        foreach (var r in p.MapRegions)
        {
            if (string.IsNullOrWhiteSpace(r.Name)) throw new InvalidDataException("Введите название области.");
            if (r.Points.Exists(q => !double.IsFinite(q.X) || !double.IsFinite(q.Z))) throw new InvalidDataException($"Область «{r.Name}»: точка не на карте.");
            if (r.ParentId is { } up && !byId.ContainsKey(up)) throw new InvalidDataException($"Область «{r.Name}»: нет большой области, в которой она лежит.");
            var steps = 0; for (var at = r; at.ParentId is { } next; at = byId[next]) if (++steps > byId.Count) throw new InvalidDataException("Области вложены по кругу.");
        }
    }
}
