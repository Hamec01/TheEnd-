using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// What a fight looks like when blows land: who leans, who flushes, whose shield is knocked back, where sparks and drops fly. It only reads
/// what the rules already decided and changes nothing in them: a blow is answered in the very frame its event is first seen, never earlier
/// or later for beauty. Everything is worked out from the moment it began, so it looks the same at any frame rate. Times are seconds of the
/// clock passed in.
/// </summary>
public sealed class CombatFeel
{
    /// <summary>A flash to draw where blades met something. Kind: "parry", "block", "break" (a guard beaten aside), "hit" or "heavy", "punch" of a fist, and "dust" under the feet of who is thrown back; the direction is where the blow was going.</summary>
    public readonly record struct Mark(string Kind, double X, double Z, double DirX, double DirZ, double Age, int Seed);
    /// <summary>A flying drop: its ground place, height above it, and size, metres.</summary>
    public readonly record struct Drop(double X, double Z, double Height, double Size, int Look);
    /// <summary>A drop that has landed: it stays a while and fades. Fade goes from 1 to 0.</summary>
    public readonly record struct Spot(double X, double Z, double Size, double Fade, int Look);
    /// <summary>How a body is shown now: lean about the feet (radians, right is positive), flush of a wound 0–1, and how far the guard is knocked back, metres (negative: thrust out).</summary>
    public readonly record struct Pose(double Lean, double Hurt, double Recoil)
    {
        /// <summary>The body shivers in the first moments after a blow has met it, metres aside.</summary>
        public double Shiver { get; init; }
    }
    /// <summary>What a blow took, written over whom it met. Kind: "hit", "heavy" or "block" (what came through a guard).</summary>
    public readonly record struct Number(string TargetId, double X, double Z, double Age, double Amount, string Kind, bool OnHero, int Seed);
    public const double NumberSeconds = .85, ShiverSeconds = .13;

    /// <summary>A word over a fighter: an arrow in the head. It goes with the fighter; X, Z is where the arrow met it, for one who is gone. OnHero: it is the hero who was hit.</summary>
    public readonly record struct Call(string TargetId, double X, double Z, double Age, bool OnHero);

    public const double CallSeconds = 1.3;
    public const double MarkSeconds = .36, HurtSeconds = .24, LeanSeconds = .28, RecoilSeconds = .2, ShakeSeconds = .18, SpotSeconds = 7;
    /// <summary>The picture never shakes further than this, metres: the player must go on seeing where to click.</summary>
    public const double MaxShake = .11;
    /// <summary>No more drops than this at once, however large the fight.</summary>
    public const int MaxDrops = 160;
    /// <summary>Blows farther than this from the hero are not shown: they are off the screen.</summary>
    public const double SeenWithin = 40;
    private const double Gravity = 9.8, DropFrom = .9;

    /// <summary>What stays on the bodies after the blows.</summary>
    public BodyMarks Body { get; } = new();
    /// <summary>Whether a figure is drawn looking left: a mark keeps to the side of the body it was made on.</summary>
    public Func<ActorState, bool> DrawnLeft { get; init; } = actor => actor.FacingX < 0;

    private sealed class Flinch { public double HurtAt = Never, HurtSize, LeanAt = Never, LeanX, LeanSize, GuardAt = Never, GuardSize; }
    private readonly record struct Flying(double Born, double X, double Z, double Vx, double Vz, double Up, double Size, double Lands, int Look);
    private const double Never = double.NegativeInfinity;
    private readonly Dictionary<string, Flinch> bodies = [];
    private readonly List<(string Kind, double Born, double X, double Z, double DirX, double DirZ, int Seed)> marks = [];
    private readonly List<Flying> drops = [];
    private readonly List<(double Born, string TargetId, double X, double Z, bool OnHero)> calls = [];
    private readonly List<(double Born, string TargetId, double X, double Z, double Amount, string Kind, bool OnHero, int Seed)> numbers = [];
    private GameEvent? last; private bool started; private int seed;
    private double shakeAt = Never, shakeSize, shakeX, shakeZ;

    public void Clear() { bodies.Clear(); marks.Clear(); drops.Clear(); calls.Clear(); numbers.Clear(); last = null; started = false; seed = 0; shakeAt = Never; Body.Clear(); }

    /// <summary>Takes in the events new since the last frame. What was in the log when the game was opened is past and is not shown.</summary>
    public void Read(GameWorldState world, double now)
    {
        var log = world.Log;
        var from = !started ? log.Count : last is null ? 0 : log.FindLastIndex(e => ReferenceEquals(e, last) || e == last) + 1;
        started = true;
        for (var i = from; i < log.Count; i++)
            if (log[i].Kind is "hit" or "block" or "parry" or "break") Take(world, log, i, now);
        last = log.Count > 0 ? log[^1] : null;
        Body.Follow(world, now);
        calls.RemoveAll(c => now - c.Born > CallSeconds);
        numbers.RemoveAll(n => now - n.Born > NumberSeconds);
        marks.RemoveAll(m => now - m.Born > MarkSeconds);
        drops.RemoveAll(d => now - d.Born > d.Lands + SpotSeconds);
    }

    private void Take(GameWorldState world, List<GameEvent> log, int index, double now)
    {
        var e = log[index];
        if (e.TargetId is not { } targetId || world.Actors.Find(a => a.Id == targetId) is not { } target) return;
        var hero = world.Actors[0];
        if (Math.Abs(target.X - hero.X) > SeenWithin || Math.Abs(target.Z - hero.Z) > SeenWithin) return;
        var source = e.SourceId is { } id ? world.Actors.Find(a => a.Id == id) : null;
        double dx = target.X - (source?.X ?? target.X), dz = target.Z - (source?.Z ?? target.Z), length = Math.Sqrt(dx * dx + dz * dz);
        (dx, dz) = length > .01 ? (dx / length, dz / length) : (target.FacingX, target.FacingZ);
        double x = e.ContactX ?? target.X, z = e.ContactZ ?? target.Z;
        var ofHero = targetId == world.PlayerId || e.SourceId == world.PlayerId;
        var body = Of(targetId);
        seed++;
        if (e.Burning == true) { if (ofHero && e.Amount is > 0 and var burnt) numbers.Add((now, targetId, target.X, target.Z, burnt, "hit", targetId == world.PlayerId, seed)); return; }
        if (e.Bleeding == true)
        {
            // Blood runs by itself: a few drops and the number, no blow, no shake.
            if (ofHero && e.Amount is > 0 and var lost) numbers.Add((now, targetId, target.X, target.Z, lost, "hit", targetId == world.PlayerId, seed));
            for (var i = 0; i < 4; i++)
            {
                if (drops.Count >= MaxDrops) drops.RemoveAt(0);
                double turn = Roll(seed, i, 0) * Math.Tau, speed = .2 + Roll(seed, i, 1) * .5, up = .2 + Roll(seed, i, 2) * .5;
                drops.Add(new(now, target.X, target.Z, Math.Cos(turn) * speed, Math.Sin(turn) * speed, up, .03 + Roll(seed, i, 3) * .03, (up + Math.Sqrt(up * up + 2 * Gravity * DropFrom)) / Gravity, (int)(Roll(seed, i, 4) * 1000)));
            }
            return;
        }
        if (e.Kind == "parry")
        {
            marks.Add(("parry", now, x, z, dx, dz, seed));
            if (source is not null && length < 3) marks.Add(("dust", now, source.X, source.Z, -dx, -dz, seed));
            (body.GuardAt, body.GuardSize) = (now, -.16);
            if (ofHero) Shake(now, .045, dx, dz);
            return;
        }
        if (e.Kind == "break")
        {
            marks.Add(("break", now, x, z, dx, dz, seed)); marks.Add(("dust", now, target.X, target.Z, dx, dz, seed));
            (body.GuardAt, body.GuardSize) = (now, .35);
            if (ofHero) Shake(now, .065, dx, dz);
            return;
        }
        if (e.Kind == "block")
        {
            marks.Add(("block", now, x, z, dx, dz, seed)); Body.Struck(e, target, DrawnLeft(target), dx, dz, false, seed, now);
            (body.GuardAt, body.GuardSize) = (now, .2);
            (body.LeanAt, body.LeanX, body.LeanSize) = (now, dx, .07);
            if (ofHero) Shake(now, .03, dx, dz);
            return;
        }
        (body.HurtAt, body.HurtSize) = (now, .35);
        if (e.Headshot == true && ofHero) calls.Add((now, targetId, target.X, target.Z, targetId == world.PlayerId));
        // What still came through a block is a bruise: the block has already answered, no blood.
        var bruise = index > 0 && log[index - 1] is { Kind: "block" or "break" } met && met.TargetId == e.TargetId && met.SourceId == e.SourceId && met.Tick == e.Tick;
        Body.Struck(e, target, DrawnLeft(target), dx, dz, bruise, seed, now);
        if (ofHero && e.Amount is > 0 and var took) numbers.Add((now, targetId, target.X, target.Z, took, bruise ? "block" : e.Heavy == true ? "heavy" : "hit", targetId == world.PlayerId, seed));
        if (bruise) return;
        body.HurtSize = 1;
        var heavy = e.Heavy == true;
        marks.Add((e.Blunt == true ? "punch" : heavy ? "heavy" : "hit", now, x, z, dx, dz, seed)); marks.Add(("dust", now, target.X, target.Z, dx, dz, seed));
        (body.LeanAt, body.LeanX, body.LeanSize) = (now, dx, heavy ? .38 : .24);
        if (ofHero) Shake(now, heavy ? MaxShake : targetId == world.PlayerId ? .085 : .055, dx, dz);
        if (e.Blunt == true) return; // A fist draws no blood.
        var count = (heavy ? 6 : 3) + (int)Math.Min(5, (e.Amount ?? 0) / Math.Max(1, target.MaxHp) * 12);
        for (var i = 0; i < count; i++)
        {
            if (drops.Count >= MaxDrops) drops.RemoveAt(0);
            double spread = (Roll(seed, i, 0) - .5) * 1.5, speed = 1 + Roll(seed, i, 1) * 2.6, up = .6 + Roll(seed, i, 2) * 2.2;
            var (sin, cos) = Math.SinCos(spread);
            var lands = (up + Math.Sqrt(up * up + 2 * Gravity * DropFrom)) / Gravity;
            drops.Add(new(now, x, z, (dx * cos - dz * sin) * speed, (dx * sin + dz * cos) * speed, up, .035 + Roll(seed, i, 3) * .045, lands, (int)(Roll(seed, i, 4) * 1000)));
        }
    }

    public Pose PoseOf(ActorState actor, double now)
    {
        double lean = 0, hurt = 0, recoil = 0, shiver = 0;
        if (bodies.TryGetValue(actor.Id, out var body))
        {
            hurt = body.HurtSize * Fade(now - body.HurtAt, HurtSeconds);
            var bent = Fade(now - body.LeanAt, LeanSeconds); lean = body.LeanX * body.LeanSize * bent * bent;
            shiver = Math.Sin((now - body.HurtAt) * 95) * .05 * body.HurtSize * Fade(now - body.HurtAt, ShiverSeconds); var knocked = Fade(now - body.GuardAt, RecoilSeconds); recoil = body.GuardSize * knocked * knocked;
        }
        if (actor.Action == "dead") return new(0, hurt, 0);
        // Thrown off balance: rocks back from the parried blow and to and fro, less and less, until it can act again. Seen for as long as it lasts.
        if (actor.Action == "stagger" && actor.Down != true)
        {
            var back = (actor.AttackFacingX ?? actor.FacingX) >= 0 ? -1 : 1;
            lean += back * .26 * Math.Cos(actor.ActionTime * 15) * Fade(actor.ActionTime, actor.StunSeconds ?? GameWorld.StaggerSeconds);
        }
        return new(lean, hurt, recoil) { Shiver = shiver };
    }

    /// <summary>How far the picture is moved now, metres. Only drawing: clicks are read from the picture that stands still.</summary>
    public (double X, double Z) ShakeAt(double now)
    {
        var left = Fade(now - shakeAt, ShakeSeconds); if (left <= 0) return (0, 0);
        var move = Math.Cos((now - shakeAt) * 70) * left * left * shakeSize;
        return (shakeX * move, shakeZ * move);
    }

    public IEnumerable<Call> Calls(double now) => calls.Where(c => now - c.Born <= CallSeconds).Select(c => new Call(c.TargetId, c.X, c.Z, Math.Max(0, now - c.Born), c.OnHero));
    public IEnumerable<Number> Numbers(double now) => numbers.Where(n => now - n.Born <= NumberSeconds).Select(n => new Number(n.TargetId, n.X, n.Z, Math.Max(0, now - n.Born), n.Amount, n.Kind, n.OnHero, n.Seed));
    public IEnumerable<Mark> Marks(double now) => marks.Where(m => now - m.Born <= MarkSeconds).Select(m => new Mark(m.Kind, m.X, m.Z, m.DirX, m.DirZ, Math.Max(0, now - m.Born), m.Seed));
    public IEnumerable<Drop> Drops(double now)
    {
        foreach (var d in drops)
        {
            var t = Math.Max(0, now - d.Born); if (t >= d.Lands) continue;
            yield return new(d.X + d.Vx * t, d.Z + d.Vz * t, Math.Max(0, DropFrom + d.Up * t - Gravity * t * t / 2), d.Size, d.Look);
        }
    }
    public IEnumerable<Spot> Spots(double now)
    {
        foreach (var d in drops)
        {
            var lain = now - d.Born - d.Lands; if (lain < 0 || lain > SpotSeconds) continue;
            yield return new(d.X + d.Vx * d.Lands, d.Z + d.Vz * d.Lands, d.Size, Math.Min(1, (SpotSeconds - lain) / 4), d.Look);
        }
    }

    private Flinch Of(string id) { if (!bodies.TryGetValue(id, out var body)) bodies[id] = body = new(); return body; }
    /// <summary>Someone heavy came down beside the hero: the picture jumps.</summary>
    public void Stomp(double now) => Shake(now, MaxShake, 0, 1);
    /// <summary>A shake that no blow on somebody gives: something heavy broke.</summary>
    public void Jolt(double now, double size) => Shake(now, size, .4, 1);
    private void Shake(double now, double size, double dx, double dz)
    {
        // A weaker shake never cuts off a stronger one still going.
        var left = Fade(now - shakeAt, ShakeSeconds); if (size < shakeSize * left * left) return;
        (shakeAt, shakeSize, shakeX, shakeZ) = (now, Math.Min(size, MaxShake), dx, dz);
    }
    private static double Fade(double age, double lasts) => age < 0 ? 1 : age >= lasts ? 0 : 1 - age / lasts;
    /// <summary>An even number from 0 to 1, the same every time for the same drop.</summary>
    public static double Roll(int seed, int index, int salt)
    {
        unchecked
        {
            var h = (uint)seed * 2654435761u ^ (uint)index * 2246822519u ^ (uint)salt * 3266489917u;
            h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; h *= 3266489917u; h ^= h >> 16;
            return h / (double)uint.MaxValue;
        }
    }
}
