using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Foundation;

/// <summary>
/// Rooms behind doors: small maps of their own. They live in the same project and the same metres as the world, far to the west of its edge
/// (negative X), one place each. So distances, ways, collisions and saves work in them as everywhere, and the world may grow without meeting them.
/// What stands in a room is known by where it stands.
/// </summary>
public static class Rooms
{
    /// <summary>The back wall is this high above the floor, metres; what hangs on it belongs to the room too.</summary>
    public const double WallHeight = 3;
    /// <summary>Between two rooms: farther than anything in one can be seen or heard from another.</summary>
    private const double Step = 200, Top = 100, Gap = 20;
    /// <summary>Half the width of the way out, metres.</summary>
    public const double ExitHalf = .8;

    /// <summary>The room whose floor this is; null in the world.</summary>
    public static RoomDefinition? At(ProjectDocument project, double x, double z) => x >= 0 ? null : project.Rooms.Find(r => OnFloor(r, x, z));
    public static bool OnFloor(RoomDefinition r, double x, double z) => x >= r.X && z >= r.Z && x <= r.X + r.Width && z <= r.Z + r.Depth;
    /// <summary>The room a thing belongs to: its floor, its walls and a step around.</summary>
    public static RoomDefinition? Around(ProjectDocument project, double x, double z) => x >= 0 ? null : project.Rooms.Find(r => Holds(r, x, z));
    public static bool Holds(RoomDefinition r, double x, double z)
    {
        var (left, top, right, bottom) = Box(r); return x >= left && z >= top && x <= right && z <= bottom;
    }
    public static (double Left, double Top, double Right, double Bottom) Box(RoomDefinition r) => (r.X - 1, r.Z - WallHeight - .5, r.X + r.Width + 1, r.Z + r.Depth + 1);
    /// <summary>The middle of the way out, in the near wall.</summary>
    public static (double X, double Z) Exit(RoomDefinition r) => (r.X + r.Width / 2, r.Z + r.Depth);

    public static string KindName(string kind) => kind switch { "forge" => "Кузница", "cave" => "Пещера", _ => "Дом" };

    /// <summary>A new empty room at the first free place.</summary>
    public static RoomDefinition New(ProjectDocument project, string name, string kind, double width, double depth)
    {
        for (var slot = 1; ; slot++)
        {
            var room = new RoomDefinition { Id = "room-" + Guid.NewGuid().ToString("N"), Name = name, Kind = kind, X = -Step * slot, Z = Top, Width = Math.Clamp(width, 3, 60), Depth = Math.Clamp(depth, 3, 60) };
            if (project.Rooms.All(r => !Close(r, room))) return room;
        }
    }
    /// <summary>What stands in one room, for another room: the same things at the same distance from the way out.</summary>
    public static List<WorldPlacement> CopyInside(ProjectDocument project, RoomDefinition from, RoomDefinition to, Func<string> newId)
    {
        var (fx, fz) = Exit(from); var (tx, tz) = Exit(to);
        return [.. project.Placements.Where(p => p.Kind != "spawn" && Holds(from, p.X, p.Z) && Holds(to, p.X - fx + tx, p.Z - fz + tz)).Select(p =>
            WithoutRoom(p) with { Id = newId(), X = p.X - fx + tx, Z = p.Z - fz + tz, GroupId = null, CompositeInstanceId = null, CompositeNodeId = null, VariationInstanceId = null })];
    }
    /// <summary>A copy of a house is another house: its door leads nowhere until it is given a room.</summary>
    public static WorldPlacement WithoutRoom(WorldPlacement p)
    {
        if (p.Overrides?.Door is null) return p;
        var rest = p.Overrides with { Door = null }; return p with { Overrides = rest == new PlacementOverrides() ? null : rest };
    }

    public static ProjectDocument Upsert(ProjectDocument p, RoomDefinition room)
    {
        var before = p.Rooms.Find(r => r.Id == room.Id); var next = p with { Rooms = [.. p.Rooms.Where(r => r.Id != room.Id), room] };
        if (before is null || before == room) return next;
        // Walls moved closer: what would be left behind them comes in to the wall. The way out stays under the author's feet.
        var (left, top, right, bottom) = Box(room);
        return next with { Placements = [.. p.Placements.Select(o => !Holds(before, o.X, o.Z) ? o
            : o with { X = Math.Clamp(o.X - before.X + room.X, left + .01, right - .01), Z = Math.Clamp(o.Z - before.Z + room.Z, top + .01, bottom - .01) })] };
    }
    public static ProjectDocument Remove(ProjectDocument p, string id)
    {
        var room = p.Rooms.Find(r => r.Id == id) ?? throw new InvalidDataException("Комната не найдена.");
        return p with { Rooms = [.. p.Rooms.Where(r => r.Id != id)],
            Placements = [.. p.Placements.Where(o => !Holds(room, o.X, o.Z)).Select(o => o.Overrides?.Door?.RoomId == id ? o with { Overrides = o.Overrides with { Door = new() { Locked = true } } } : o)] };
    }
    private static bool Close(RoomDefinition a, RoomDefinition b) =>
        a.X < b.X + b.Width + Gap && b.X < a.X + a.Width + Gap && a.Z < b.Z + b.Depth + Gap && b.Z < a.Z + a.Depth + Gap;
    public static void Validate(ProjectDocument p)
    {
        if (p.DoorShapes.Select(d => d.PictureId).Distinct(StringComparer.Ordinal).Count() != p.DoorShapes.Count) throw new InvalidDataException("Дверь на картинке отмечена дважды.");
        if (p.DoorShapes.Any(d => d.X + d.Width > 1.0001 || d.Y + d.Height > 1.0001)) throw new InvalidDataException("Дверь выходит за край картинки.");
        var ids = p.Rooms.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        if (ids.Count != p.Rooms.Count) throw new InvalidDataException("Повтор ID комнаты.");
        for (var i = 0; i < p.Rooms.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(p.Rooms[i].Name)) throw new InvalidDataException("Введите название комнаты.");
            if (p.Rooms[i].X + p.Rooms[i].Width + Gap > 0) throw new InvalidDataException($"Комната «{p.Rooms[i].Name}» заходит на карту мира.");
            for (var j = 0; j < i; j++) if (Close(p.Rooms[i], p.Rooms[j])) throw new InvalidDataException($"Комнаты «{p.Rooms[i].Name}» и «{p.Rooms[j].Name}» слишком близко.");
        }
        foreach (var placement in p.Placements)
            if (placement.Overrides?.Door?.RoomId is { } room && !ids.Contains(room)) throw new InvalidDataException("Дверь ведёт в комнату, которой нет.");
    }
}
