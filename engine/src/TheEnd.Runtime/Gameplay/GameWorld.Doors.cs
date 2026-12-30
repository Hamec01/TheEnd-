using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// Doors: the hero walks up to one, and an open one lets them into its room. The world outside goes on meanwhile; the way out leads back
/// to the same door.
/// </summary>
public sealed partial class GameWorld
{
    /// <summary>How near the hero comes to the threshold, metres; and from how far a door with something before it may still be reached.</summary>
    private const double AtDoor = .3, ReachDoor = 2.2;
    /// <summary>A body keeps this far from the walls of a room.</summary>
    private const double FromWall = .35;
    private Dictionary<string, WorldDoor>? doorsById;
    private Dictionary<string, WorldDoor> DoorsById => doorsById ??= Doors.All(project).ToDictionary(d => d.PlacementId, StringComparer.Ordinal);
    private readonly Dictionary<string, (double X, double Z)> doorSteps = new(StringComparer.Ordinal);
    /// <summary>The door the hero came in through; they go out there.</summary>
    private string? enteredDoorId;

    private RoomDefinition? RoomAt(double x, double z) => Rooms.At(project, x, z);
    /// <summary>The edges of the place somebody is in: of the room, or of the whole world.</summary>
    private (double Left, double Top, double Right, double Bottom) Edges(double x, double z) => RoomAt(x, z) is { } r
        ? (r.X + FromWall, r.Z + FromWall, r.X + r.Width - FromWall, r.Z + r.Depth - FromWall / 2) : (0, 0, Width, Depth);
    private static bool Within((double Left, double Top, double Right, double Bottom) e, double x, double z, double from = 0) => x >= e.Left + from && z >= e.Top + from && x <= e.Right - from && z <= e.Bottom - from;
    private (double X, double Z) KeepIn(double fromX, double fromZ, double x, double z)
    {
        var e = Edges(fromX, fromZ); return (Math.Clamp(x, e.Left, e.Right), Math.Clamp(z, e.Top, e.Bottom));
    }
    private bool MountainAt(double x, double z) => x >= 0 && covers.Mountain(x, z);

    /// <summary>Where one stands before a door: the nearest free place below the threshold (a house reaches down past its door, over the steps).</summary>
    private (double X, double Z) StepOf(WorldDoor door)
    {
        if (door.Up > 0) return door.Foot; if (door.Step is { } step && CanStand(step.X, step.Z)) return step;
        if (doorSteps.TryGetValue(door.PlacementId, out var known)) return known;
        var (x, z) = door.Step ?? door.Foot; var found = (x, z);
        for (var down = .1; down <= 8; down += .25)
            foreach (var aside in (ReadOnlySpan<double>)[0, .5, -.5, 1, -1, 1.5, -1.5])
                if (CanStand(x + aside, z + down)) { found = (x + aside, z + down); goto done; }
        done:
        return doorSteps[door.PlacementId] = found;
    }
    private void OrderDoor(Actor player, string? id, string order)
    {
        if (!player.Alive) return;
        if (order != "leave" && (id is null || !DoorsById.ContainsKey(id))) { Event("error", "Двери здесь нет."); return; }
        if (order == "leave" && RoomAt(player.X, player.Z) is null) return;
        CancelWindup(player); player.Order = order; player.OrderTargetId = id;
    }
    private void DoorOrders(Actor player, double dt)
    {
        var room = RoomAt(player.X, player.Z); WorldDoor? door = null; double x, z;
        if (player.Order == "leave")
        {
            if (room is null) { player.Order = "none"; return; }
            (x, z) = Rooms.Exit(room); z -= FromWall;
        }
        else if (player.OrderTargetId is { } id && DoorsById.TryGetValue(id, out door)) (x, z) = StepOf(door);
        else { player.Order = "none"; return; }
        var far = Distance(player.X, player.Z, x, z); if (door is not null && Math.Abs(player.Up - door.Up) > SameFloorWithin) far = double.MaxValue;
        if (far > AtDoor)
        {
            if (player.Action != "idle") return;
            if (GoTo(player, x, z, dt)) return;
            if (Distance(player.X, player.Z, x, z) > ReachDoor) { player.Order = "none"; Event("error", "Не подойти к двери: путь перекрыт."); return; }
        }
        var order = player.Order; player.Order = "none"; player.OrderTargetId = null;
        if (order == "leave") Leave(player, room!); else if (order == "knock") Knock(door!); else if (order == "deliver") { if (BarnShut(door!.PlacementId)) Event("locked", "Амбар на ночь заперт.", door.Foot.X, door.Foot.Z); else Deliver(door.PlacementId); } else Open(player, door!);
    }
    private void Knock(WorldDoor door)
    {
        Event("knock", door.Open ? "Дверь не заперта." : "Вы постучали. Никто не открывает.", door.Foot.X, door.Foot.Z);
    }
    private void Open(Actor player, WorldDoor door)
    {
        if (player.ArenaRunId is null && TowerWay(player, door)) return;
        if (BarnShut(door.PlacementId)) { Event("locked", "Амбар на ночь заперт.", door.Foot.X, door.Foot.Z); return; }
        if (!door.Open || project.Rooms.Find(r => r.Id == door.RoomId) is not { } room) { Event("locked", "Заперто.", door.Foot.X, door.Foot.Z); return; }
        if (player.ArenaRunId is not null) { Event("error", "Сначала закончите бой на арене."); return; }
        var (x, z) = Rooms.Exit(room); var (wasX, wasZ) = (player.X, player.Z); enteredDoorId = door.PlacementId; MoveHero(player, x, z - .9, 0, -1); BringCompanion(wasX, wasZ);
        Event("door", room.Name, player.X, player.Z);
    }
    private void Leave(Actor player, RoomDefinition room)
    {
        var door = TowerExit(room) ?? (enteredDoorId is { } id && DoorsById.TryGetValue(id, out var through) && through.RoomId == room.Id ? through : DoorsById.Values.FirstOrDefault(d => d.RoomId == room.Id));
        var (wasX, wasZ) = (player.X, player.Z); if (door is null) MoveHero(player, spawnX, spawnZ, 0, 1);
        else { var (x, z) = StepOf(door); MoveHero(player, x, z, 0, 1); }
        // Out of an inner room into an outer one: that one has a door of its own to leave by.
        enteredDoorId = RoomAt(player.X, player.Z) is { } outer ? DoorsById.Values.FirstOrDefault(d => d.RoomId == outer.Id)?.PlacementId : null;
        BringCompanion(wasX, wasZ); Event("door", "", player.X, player.Z);
    }
    /// <summary>Puts the hero into another place, free of what is standing there.</summary>
    private void MoveHero(Actor player, double x, double z, double facingX, double facingZ, double up = 0)
    {
        player.Up = up;
        player.X = x; player.Z = z; // the edges of the new place are asked from inside it
        for (var radius = 0.0; radius <= 6; radius += .25)
        {
            var count = Math.Max(1, (int)(radius * 8)); var free = false;
            for (var i = 0; i < count && !free; i++)
            {
                double ax = x + Math.Cos(i * Math.Tau / count) * radius, az = z + Math.Sin(i * Math.Tau / count) * radius;
                if (CanStand(player, ax, az)) { (player.X, player.Z) = (ax, az); free = true; }
            }
            if (free) break;
        }
        player.FacingX = facingX; player.FacingZ = facingZ; player.Way = null; player.PushX = player.PushZ = 0; player.Order = "none"; player.OrderTargetId = null;
        ShopNpcId = null; activeDialogue = null;
        foreach (var foe in actors) if (foe.LastAttackerId == PlayerId && foe.Alive && RoomAt(foe.X, foe.Z) != RoomAt(player.X, player.Z)) foe.LastAttackerId = null;
    }
    private void RestoreDoors(GameWorldState state)
    {
        enteredDoorId = state.EnteredDoorId;
        // The author took the room away since: the hero is not left in the void.
        if (Player.X < 0 && RoomAt(Player.X, Player.Z) is null) { enteredDoorId = null; MoveHero(Player, spawnX, spawnZ, 0, 1); }
    }
}
