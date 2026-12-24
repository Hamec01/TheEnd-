using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// Weight and motion. Loose things (<see cref="MatterLaw"/>) are pushed by walking into them and fly from blows; people are thrown by blows
/// too. Friction stops them, wet ground later than dry. Only what moves is worked out, so a resting world costs nothing.
/// </summary>
public sealed partial class GameWorld
{
    private sealed class Body
    {
        public required string Id; public required double HomeX, HomeZ, Mass, Grip, Reach; public required Obstacle Shape;
        public double VX, VZ; public bool Awake; public (int X, int Z) Cell;
        public bool Moved => Math.Abs(Shape.X - HomeX) > 1e-9 || Math.Abs(Shape.Z - HomeZ) > 1e-9;
        public double Round => Shape.Shape == "circle" ? Shape.Radius : Math.Min(Shape.HalfWidth, Shape.HalfDepth);
    }
    private const double BodyCell = 8, Still = .05, SubStep = .2;
    private readonly Dictionary<string, Body> bodies = new(StringComparer.Ordinal);
    private readonly Dictionary<(int X, int Z), List<Body>> bodyCells = []; private readonly List<Body> awake = []; private double bodyReach;

    private static (int X, int Z) CellAt(double x, double z) => ((int)Math.Floor(x / BodyCell), (int)Math.Floor(z / BodyCell));
    private void AddBody(Obstacle shape, double mass, double grip)
    {
        var reach = shape.Shape == "circle" ? shape.Radius : Math.Sqrt(shape.HalfWidth * shape.HalfWidth + shape.HalfDepth * shape.HalfDepth);
        var body = new Body { Id = shape.PlacementId, HomeX = shape.X, HomeZ = shape.Z, Mass = mass, Grip = grip, Reach = reach, Shape = shape, Cell = CellAt(shape.X, shape.Z) };
        bodies[body.Id] = body; bodyReach = Math.Max(bodyReach, reach); Put(body);
    }
    private void Put(Body body) { if (!bodyCells.TryGetValue(body.Cell, out var list)) bodyCells[body.Cell] = list = []; list.Add(body); }
    private void Place(Body body, double x, double z)
    {
        body.Shape = body.Shape with { X = x, Z = z }; var cell = CellAt(x, z); if (cell == body.Cell) return;
        bodyCells[body.Cell].Remove(body); body.Cell = cell; Put(body);
    }
    private IEnumerable<Body> BodiesNear(double x, double z, double radius)
    {
        if (bodies.Count == 0) yield break;
        var (x0, z0) = CellAt(x - radius - bodyReach, z - radius - bodyReach); var (x1, z1) = CellAt(x + radius + bodyReach, z + radius + bodyReach);
        for (var cz = z0; cz <= z1; cz++) for (var cx = x0; cx <= x1; cx++)
            if (bodyCells.TryGetValue((cx, cz), out var list)) for (var i = 0; i < list.Count; i++) yield return list[i];
    }
    /// <summary>How far a loose thing is from where the author put it.</summary>
    public (double X, double Z) MovedBy(string placementId) => bodies.TryGetValue(placementId, out var b) ? (b.Shape.X - b.HomeX, b.Shape.Z - b.HomeZ) : (0, 0);

    private double WetAt(double x, double z) => Wetness > 0 && ShelterAt(x, z) == Shelter.Open ? Wetness : 0;
    private double MassOf(Actor actor) => characters[actor.CharacterId].Mass ?? MatterLaw.ManMass;

    /// <summary>What stops a body at a new place: null when nothing does; another loose thing comes back as <paramref name="other"/>. What it already stood in does not count.</summary>
    private bool Fits(Body body, double x, double z, string? pusher, out Body? other)
    {
        other = null; double r = body.Round, ox = body.Shape.X, oz = body.Shape.Z;
        if (!Within(RoomAt(ox, oz) is { } room ? (room.X, room.Z, room.X + room.Width, room.Z + room.Depth) : (0, 0, Width, Depth), x, z, r)) return false;
        if (IsBlockedTerrain(x, z) && !IsBlockedTerrain(ox, oz) || MountainAt(x, z) && !MountainAt(ox, oz) && !OpenedByHand(x, z)) return false;
        foreach (var o in ObstaclesNear(x, z, r))
        {
            if (o.PlacementId == body.Id || !Inside(o, x, z, r)) continue;
            // Already touching: may slide away, not deeper.
            if (Inside(o, ox, oz, r) && Distance(x, z, o.X, o.Z) >= Distance(ox, oz, o.X, o.Z)) continue;
            bodies.TryGetValue(o.PlacementId, out other); return false;
        }
        var moved = body.Shape with { X = x, Z = z };
        foreach (var a in actors)
            if (a.Alive && a.Id != pusher && Math.Abs(a.X - x) < body.Reach + 1 && Math.Abs(a.Z - z) < body.Reach + 1 && Inside(moved, a.X, a.Z, ActorRadius * .8) && !Inside(body.Shape, a.X, a.Z, ActorRadius * .8)) return false;
        return true;
    }

    /// <summary>The hero walks into something loose: it gives way as fast as its weight allows. False when it is too heavy or has nowhere to go.</summary>
    private bool PushAhead(Actor actor, double dx, double dz, double step)
    {
        double nx = actor.X + dx * step, nz = actor.Z + dz * step;
        foreach (var body in BodiesNear(nx, nz, ActorRadius))
        {
            if (!Inside(body.Shape, nx, nz, ActorRadius)) continue;
            // Pushed off its middle a thing goes aside, so one can also get past it.
            var (cx, cz) = Direction(actor.X, actor.Z, body.Shape.X, body.Shape.Z); double px = dx + cx * .6, pz = dz + cz * .6; var length = Math.Sqrt(px * px + pz * pz);
            if (length < .5 || dx * cx + dz * cz < .25) continue;
            var pace = MatterLaw.PushPace(MatterLaw.ManPush * MassOf(actor) / MatterLaw.ManMass, body.Mass, body.Grip, WetAt(body.Shape.X, body.Shape.Z)); if (pace <= 0) return false;
            double go = step * pace, bx = body.Shape.X + px / length * go, bz = body.Shape.Z + pz / length * go;
            if (!Fits(body, bx, bz, actor.Id, out _)) return false;
            Place(body, bx, bz); double ax = actor.X + dx * go * .9, az = actor.Z + dz * go * .9;
            if (CanStand(actor, ax, az)) { actor.X = ax; actor.Z = az; }
            actor.Moving = true; return true;
        }
        return false;
    }

    private static void Kick(ref double vx, ref double vz, double dx, double dz, double speed)
    {
        vx += dx * speed; vz += dz * speed; var v = Math.Sqrt(vx * vx + vz * vz); if (v > MatterLaw.Fastest) { vx *= MatterLaw.Fastest / v; vz *= MatterLaw.Fastest / v; }
    }
    private void Shove(Actor target, double dx, double dz, double impulse) { if (impulse > 0) Kick(ref target.PushX, ref target.PushZ, dx, dz, MatterLaw.Speed(impulse, MassOf(target))); }
    private void Shove(Body body, double dx, double dz, double impulse)
    {
        if (impulse <= 0) return; Kick(ref body.VX, ref body.VZ, dx, dz, MatterLaw.Speed(impulse, body.Mass)); if (!body.Awake) { body.Awake = true; awake.Add(body); }
    }
    /// <summary>A blast: everything loose around flies away from its middle, the nearer the harder.</summary>
    private void Blast(double x, double z, double radius, double impulse)
    {
        foreach (var body in BodiesNear(x, z, radius).ToList())
        {
            var far = Distance(x, z, body.Shape.X, body.Shape.Z); if (far > radius + body.Round) continue;
            var (dx, dz) = Direction(x, z, body.Shape.X, body.Shape.Z); Shove(body, dx, dz, impulse * (1 - .6 * Math.Min(1, far / Math.Max(.1, radius))));
        }
    }

    private void UpdateBodies(double dt)
    {
        foreach (var actor in actors) if (actor.PushX != 0 || actor.PushZ != 0) SlideActor(actor, dt);
        for (var i = awake.Count - 1; i >= 0; i--)
        {
            var body = awake[i]; var v = Math.Sqrt(body.VX * body.VX + body.VZ * body.VZ);
            var parts = Math.Max(1, (int)Math.Ceiling(v * dt / SubStep));
            for (var k = 0; k < parts && v > Still; k++)
            {
                double x = body.Shape.X + body.VX * dt / parts, z = body.Shape.Z + body.VZ * dt / parts;
                if (Fits(body, x, z, null, out var other)) { Place(body, x, z); continue; }
                if (other is not null)
                {
                    // They go on together with what speed the weights leave them.
                    var share = body.Mass / (body.Mass + other.Mass); double vx = body.VX * share, vz = body.VZ * share;
                    Shove(other, vx / v, vz / v, other.Mass * Math.Sqrt(vx * vx + vz * vz)); body.VX = vx * .5; body.VZ = vz * .5;
                }
                else { body.VX = body.VZ = 0; }
                break;
            }
            v = Math.Sqrt(body.VX * body.VX + body.VZ * body.VZ); var left = v - MatterLaw.Hold(1, body.Grip, WetAt(body.Shape.X, body.Shape.Z)) * dt;
            if (left <= Still) { body.VX = body.VZ = 0; body.Awake = false; awake.RemoveAt(i); } else { body.VX *= left / v; body.VZ *= left / v; }
        }
    }
    private void SlideActor(Actor actor, double dt)
    {
        var v = Math.Sqrt(actor.PushX * actor.PushX + actor.PushZ * actor.PushZ); var parts = Math.Max(1, (int)Math.Ceiling(v * dt / SubStep));
        for (var k = 0; k < parts; k++)
        {
            double x = actor.X + actor.PushX * dt / parts, z = actor.Z + actor.PushZ * dt / parts;
            if (!CanStand(actor, x, z)) { actor.PushX = actor.PushZ = 0; return; }
            actor.X = x; actor.Z = z;
        }
        var left = v - MatterLaw.Hold(1, MatterLaw.Grip, WetAt(actor.X, actor.Z)) * dt;
        if (left <= Still) actor.PushX = actor.PushZ = 0; else { actor.PushX *= left / v; actor.PushZ *= left / v; }
    }

    private List<MovedThing> MovedThings() => [.. bodies.Values.Where(b => b.Moved || b.Awake).Select(b => new MovedThing { Id = b.Id, Dx = b.Shape.X - b.HomeX, Dz = b.Shape.Z - b.HomeZ, Vx = b.Awake ? b.VX : null, Vz = b.Awake ? b.VZ : null }).Take(20000)];
    private void RestoreBodies(GameWorldState state)
    {
        foreach (var thing in state.MovedThings)
        {
            if (!bodies.TryGetValue(thing.Id, out var body)) continue; // the author rooted or removed it since
            var (bx, bz) = KeepIn(body.HomeX, body.HomeZ, body.HomeX + thing.Dx, body.HomeZ + thing.Dz); Place(body, bx, bz);
            if (thing.Vx is { } vx && thing.Vz is { } vz) { body.VX = vx; body.VZ = vz; body.Awake = true; awake.Add(body); }
        }
    }
}
