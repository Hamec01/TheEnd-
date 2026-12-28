using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// The second floor of the world: the tops of walls, the stairs and towers that lead there, and gates. Everyone has a height above the ground
/// (<see cref="Actor.Up"/>), nought on the ground. A step goes only to a place about as high, so nobody falls off a wall or walks up it.
/// </summary>
public sealed partial class GameWorld
{
    /// <summary>The most one steps up or down at once, and the lowest stair one gets on from the ground, metres.</summary>
    private const double Stride = .5, FirstStair = .4;
    /// <summary>Farther apart in height than this nobody reaches another with a hand or a blade.</summary>
    private const double SameFloorWithin = 1.3;
    /// <summary>An arrow leaves the bow, and meets a body, this high above the feet.</summary>
    private const double ShotHigh = 1.1;
    private readonly WallTops tops;
    private readonly Dictionary<string, (WallGate Gate, Obstacle Shape, GatePlace Place, double Thick)> gates = new(StringComparer.Ordinal);
    /// <summary>The gates that stand otherwise than the author left them.</summary>
    private readonly HashSet<string> turnedGates = new(StringComparer.Ordinal);
    public WallTops Tops => tops;
    public bool GateOpen(string id) => gates.TryGetValue(id, out var gate) && gate.Gate.Open == true != turnedGates.Contains(id);

    private void BuildWalls()
    {
        foreach (var plan in tops.Plans)
        {
            var wall = plan.Wall; var kind = plan.Kind;
            foreach (var part in TheEnd.Runtime.Library.Walls.Spans(wall, 6))
                obstacles.Add(new(wall.Id, "box", part.X, part.Z, 0, part.Half, plan.Thick / 2, part.Cos, part.Sin) { Wall = true, Low = kind.Height <= HopClears, Tall = kind.Height }, part.X, part.Z, part.Half + plan.Thick);
            foreach (var t in plan.Towers)
                if (kind.Stone) obstacles.Add(new(wall.Id, "circle", t.X, t.Z, TheEnd.Runtime.Library.Walls.TowerSolid, 0, 0, 1, 0) { Wall = true, Tall = kind.Height }, t.X, t.Z, 3);
                else obstacles.Add(new(wall.Id, "box", t.X, t.Z, 0, 1.4, .8, 1, 0) { Wall = true, Tall = 5 }, t.X, t.Z, 2);
            foreach (var s in plan.Stairs)
            {
                var (x, z) = s.At((StairsPlace.Run + StairsPlace.Landing) / 2, StairsPlace.Wide / 2);
                obstacles.Add(new(wall.Id, "box", x, z, 0, (StairsPlace.Run + StairsPlace.Landing) / 2, StairsPlace.Wide / 2, s.Ux, s.Uz) { Wall = true, Tall = kind.Height, Stairs = s }, x, z, 5);
            }
            foreach (var g in plan.Gates)
            {
                // The leaves hang at the edge of the wall that is seen; in a side wall, at the outer one.
                double toward = g.Faces ? Math.Sign(g.Cos) : -plan.Outer, off = kind.Stone ? plan.Thick / 2 - .25 : 0, x = g.X - g.Sin * toward * off, z = g.Z + g.Cos * toward * off;
                var shape = new Obstacle(wall.Id, "box", x, z, 0, g.Half, kind.Stone ? .2 : .12, g.Cos, g.Sin) { Wall = true, Tall = kind.Stone ? kind.Height : 2, GateId = g.Gate.Id };
                gates[g.Gate.Id] = (g.Gate, shape, g, plan.Thick); obstacles.Add(shape, x, z, g.Half + .3);
            }
        }
    }

    // ---------- Where one can be ----------

    private bool CanStand(Actor actor, double x, double z) => Stands(actor, x, z, actor.Up, out _);
    /// <summary>Whether somebody at a height can step to a place, and how high they are there.</summary>
    private bool Stands(Actor actor, double x, double z, double up, out double next)
    {
        next = 0; var high = tops.Empty || x < 0 ? null : tops.At(x, z);
        if (up > 0 && high is { } h && Math.Abs(h - up) <= Stride) { next = h; return AllowedOnTop(actor, x, z); }
        if (up > Stride) return false;
        if (StandsOnGround(actor, x, z)) return true;
        if (high is { } stair && stair <= FirstStair) { next = stair; return AllowedOnTop(actor, x, z); }
        return false;
    }
    private bool AllowedOnTop(Actor actor, double x, double z) => x >= 0 && z >= 0 && x <= Width && z <= Depth && ZonesAllow(actor, x, z)
        && !(actor.ArenaRunId is not null && arena is { } run && Distance(x, z, run.CenterX, run.CenterZ) > run.Radius - ActorRadius);
    private static bool SameFloor(Actor a, Actor b) => Math.Abs(a.Up - b.Up) <= SameFloorWithin;
    private bool InStone(double x, double z) { foreach (var o in obstacles.Near(x, z, ActorRadius)) if (o.Wall && !(o.GateId is { } id && GateOpen(id)) && Inside(o, x, z, ActorRadius)) return true; return false; }
    /// <summary>Everyone is as high as what they stand on. Whoever was put somewhere (a door, a waking, a new day) finds their height here too.</summary>
    private void Settle(Actor actor)
    {
        if (tops.Empty) return;
        if (actor.X < 0 || tops.At(actor.X, actor.Z) is not { } high) { actor.Up = 0; return; }
        if (actor.Up > 0 || InStone(actor.X, actor.Z) || actor.HomeUp && Distance(actor.X, actor.Z, actor.HomeX, actor.HomeZ) < .3) actor.Up = high;
    }
    /// <summary>How high the place is that somebody goes to. Over a gate there are two, one above the other: whoever is on top stays there.</summary>
    private double GoalUp(Actor actor, double x, double z)
    {
        if (tops.Empty || x < 0 || tops.At(x, z) is not { } high) return 0;
        return actor.Up > Stride || actor.HomeUp && Distance(x, z, actor.HomeX, actor.HomeZ) < .01 || InStone(x, z) ? high : 0;
    }
    /// <summary>People of the author set on a wall: they were put where the top of the wall is drawn, their place is under it.</summary>
    private (double X, double Z)? OnWall(WorldPlacement placement) => placement.Overrides?.OnWall == true && tops.Nearest(placement.X, placement.Z) is { } at ? (at.X, at.Z) : null;

    // ---------- Gates ----------

    private const double GateReach = 2.4;
    private void OrderGate(Actor player, string? id)
    {
        if (!player.Alive) return; if (id is null || !gates.ContainsKey(id)) { Event("error", "Ворот здесь нет."); return; }
        CancelWindup(player); player.Order = "gate"; player.OrderTargetId = id;
    }
    private void GateOrders(Actor player, double dt)
    {
        if (player.OrderTargetId is not { } id || !gates.TryGetValue(id, out var gate)) { player.Order = "none"; return; }
        if (player.Up > SameFloorWithin) { player.Order = "none"; Event("error", "Отсюда до ворот не дотянуться."); return; }
        var shape = gate.Shape; double dx = player.X - shape.X, dz = player.Z - shape.Z, along = dx * shape.Cos + dz * shape.Sin, off = -dx * shape.Sin + dz * shape.Cos;
        if (Math.Max(Math.Abs(along) - shape.HalfWidth, 0) + Math.Abs(off) > GateReach)
        {
            // To the nearer side of the leaves.
            var side = off >= 0 ? 1 : -1; double x = shape.X - shape.Sin * side * 1.6, z = shape.Z + shape.Cos * side * 1.6;
            if (player.Action != "idle" || GoTo(player, x, z, dt)) return;
            player.Order = "none"; Event("error", "Не подойти к воротам: путь перекрыт."); return;
        }
        player.Order = "none"; player.OrderTargetId = null; Face(player, shape.X, shape.Z);
        if (GateOpen(id) && actors.Any(a => a.Alive && a.Up < SameFloorWithin && Inside(shape, a.X, a.Z, ActorRadius))) { Event("error", "В воротах кто-то стоит."); return; }
        if (!turnedGates.Remove(id)) turnedGates.Add(id); foreach (var actor in actors) actor.Way = null;
        Event("gate", GateOpen(id) ? "Ворота открыты." : "Ворота закрыты.", shape.X, shape.Z);
    }

    // ---------- Towers ----------

    /// <summary>Up the ladder of a tower, or down through its hatch. False when the door is an ordinary one.</summary>
    private bool TowerWay(Actor player, WorldDoor door)
    {
        if (door.PlacementId.StartsWith(WallTops.TowerLadder, StringComparison.Ordinal))
        {
            var id = door.PlacementId[WallTops.TowerLadder.Length..]; if (tops.Plans.SelectMany(p => p.Towers.Select(t => (t, p.Height))).FirstOrDefault(t => t.t.Tower.Id == id) is not { t: { } tower } at) return true;
            enteredDoorId = null; MoveHero(player, tower.X, tower.Z + .5, 0, 1, at.Height); Event("door", "Вы поднялись на стену.", player.X, player.Z); return true;
        }
        if (!door.PlacementId.StartsWith(WallTops.TowerHatch, StringComparison.Ordinal) || project.Rooms.Find(r => r.Id == door.RoomId) is not { } room) return false;
        enteredDoorId = door.PlacementId; MoveHero(player, room.X + room.Width / 2, room.Z + 1.1, 0, 1); Event("door", room.Name, player.X, player.Z); return true;
    }
    /// <summary>Out of the room of a tower one goes by its lower door, however one came in.</summary>
    private WorldDoor? TowerExit(RoomDefinition room) => room.Id.StartsWith(WallTops.TowerRoom, StringComparison.Ordinal) ? DoorsById.GetValueOrDefault(WallTops.TowerDoor + room.Id[WallTops.TowerRoom.Length..]) : null;

    // ---------- Sight and arrows ----------

    /// <summary>Whether a line between two people is free. On one floor of the ground it is as it always was; from a wall it goes over what is lower than the line.</summary>
    private bool ClearLine(Actor a, Actor b) => ClearLine(a.X, a.Z, b.X, b.Z, a.Up, b.Up);
    private static bool Stops(Obstacle o, double x, double z, double high) => high < (o.Stairs is { } s ? s.High * Math.Clamp(s.Local(x, z).Along / StairsPlace.Run, 0, 1) : o.Tall);
    /// <summary>Whom the arrow is meant for, when they stand higher or lower than the archer: it rises or falls to them.</summary>
    private double SlopeOf(Actor archer, double dx, double dz, double range)
    {
        if (tops.Empty) return 0; Actor? best = null; var nearest = .94;
        foreach (var other in actors)
        {
            if (other == archer || !other.Alive || !Harms(archer, other) || Distance(archer, other) is var far && (far > range || far < .5)) continue;
            var (tx, tz) = Direction(archer.X, archer.Z, other.X, other.Z); var straight = tx * dx + tz * dz + (other.Id == (archer.OrderTargetId ?? archer.LastTargetId) ? .05 : 0); if (straight > nearest) (best, nearest) = (other, straight);
        }
        // Nobody there: from a wall the arrow comes down to the ground at the end of its flight.
        return best is null ? -archer.Up / Math.Max(1, range) : (best.Up - archer.Up) / Math.Max(.5, Distance(archer, best));
    }
    /// <summary>A battlement in the way of an arrow. The archer's own does not count: one shoots between them.</summary>
    private bool InMerlon(Effect arrow)
    {
        // Half of the arrows find a crenel by themselves: who shoots at a wall aims between the teeth.
        var (x, z, up) = (arrow.X, arrow.Z, arrow.Up); if (tops.Empty || arrow.Id[^1] % 2 == 0 || up + ShotHigh < 5 || up + ShotHigh > 5 + TheEnd.Runtime.Library.Walls.MerlonHigh) return false;
        foreach (var piece in TheEnd.Runtime.Library.Walls.Pieces(project.Walls, x - 1, z - 1, x + 1, z + 1))
            if (piece.Part is { Kind: WallPartKind.Merlon } m && (x - m.X) * m.Cos + (z - m.Z) * m.Sin is var along && Math.Abs(along) <= m.To && Math.Abs(-(x - m.X) * m.Sin + (z - m.Z) * m.Cos) < .25) return true;
        return false;
    }
}
