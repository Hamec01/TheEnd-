using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// The carpenter: a peaceful person whose trade is <see cref="Carpenter"/>. What was broken or cracked near their home they put right: a while later
/// they come, carry the pieces of a thrown thing back to its place, and hammer until it stands again. It comes back empty.
/// </summary>
public sealed partial class GameWorld
{
    public const string Carpenter = "carpenter";
    /// <summary>How long a thing lies as it is before anybody comes, seconds; how far from home a carpenter goes for it, metres.</summary>
    public const double MendAfter = 20, MendReach = 45;
    /// <summary>One stroke of the hammer, seconds.</summary>
    public const double HammerStroke = .8;
    private const double MendFrom = .85, NoWayWait = 120;
    /// <summary>How long the work takes: more for what bears more.</summary>
    public static double MendSeconds(double health, double harm, bool broken) => broken ? 5 + health * .15 : 3 + harm * .15;

    private bool IsCarpenter(Actor actor) => actor.Id != PlayerId && actor.ArenaRunId is null && (characters[actor.CharacterId].SocialRole == Carpenter || IsVillager(actor) && npcStates.TryGetValue(actor.Id, out var who) && who is { CurrentRole: Carpenter, CurrentActivity: "work" });
    private static bool Damaged(Body body) => body.Rule is not null && (body.Broken || body.State == BodyState.Stands && body.Harm > 0);
    private void UpdateMending(double dt) { foreach (var body in bodies.Values) if (Damaged(body)) body.Age += dt; if (Tick % TicksPerHour == 0) MendRooms(); }
    /// <summary>In a house a carpenter works while the hero is not there to see: some hours after, everything stands as it was.</summary>
    private const double RoomMendHours = 5;
    private void MendRooms()
    {
        if (!actors.Any(a => a.Alive && IsCarpenter(a))) return; var here = Player.X < 0 ? RoomAt(Player.X, Player.Z)?.Id : null;
        foreach (var body in bodies.Values.Where(b => b.HomeX < 0 && Damaged(b) && b.Age >= RoomMendHours * TicksPerHour / 30).ToList())
        {
            if (RoomOfThing(body.HomeX, body.HomeZ) is not { } room || room.Id == here) continue;
            if (body.Broken) body.Shape = body.Shape with { X = body.HomeX, Z = body.HomeZ }; if (!body.Broken || !InTheWay(body)) Mend(body);
        }
    }

    /// <summary>What a carpenter is at. False when there is nothing to mend and they are at home.</summary>
    private bool CarpenterBrain(Actor actor, double dt)
    {
        actor.Mends = null; if (actor.Scared || actor.Action != "idle") return false;
        if (activeDialogue is not null && Distance(actor, Player) < InteractDistance + 1) return true; // Talking: the work waits.
        var job = actor.JobId is { } id && bodies.TryGetValue(id, out var known) && Damaged(known) ? known : null;
        if (job is null)
        {
            actor.JobId = null; if (Tick % 10 == 0) job = NextJob(actor);
            if (job is null) return WalksHome(actor, dt);
            actor.JobId = job.Id; actor.GoesHome = true;
        }
        if (Gap(job, actor.X, actor.Z) > MendFrom)
        {
            if (GoTo(actor, job.Shape.X, job.Shape.Z, dt) || Gap(job, actor.X, actor.Z) <= InteractDistance) { if (actor.Moving) return true; }
            else { PutOff(actor, job); return true; }
        }
        // The pieces of what was thrown go back to where the thing belongs.
        if (job is { Broken: true, Moved: true }) { job.Shape = job.Shape with { X = job.HomeX, Z = job.HomeZ }; job.Gathered = true; return true; }
        job.Gathered = false; Face(actor, job.Shape.X, job.Shape.Z); actor.Mends = job.Id;
        if (job.Mended == 0 && Distance(actor, Player) < 14) Shout(actor, job.Broken ? "Эх, опять переломали… Ничего, починим." : "Потрескалось. Сейчас поправлю.");
        job.Mended += dt; if (job.Mended < MendSeconds(job.Rule!.Health, job.Harm, job.Broken)) return true;
        if (job.Broken && InTheWay(job)) { job.Mended -= dt; return true; }
        Mend(job); actor.Mends = actor.JobId = null; if (Distance(actor, Player) < 14) Shout(actor, "Вот и готово. Как новая вещь!");
        return true;
    }
    private Body? NextJob(Actor actor) => bodies.Values.Where(b => Damaged(b) && b.Age >= MendAfter && (b.HomeX < 0) == (actor.HomeX < 0) && Distance(b.HomeX, b.HomeZ, actor.HomeX, actor.HomeZ) <= MendReach
        && Distance(b.Shape.X, b.Shape.Z, actor.HomeX, actor.HomeZ) <= MendReach && !actors.Any(a => a != actor && a.Alive && a.JobId == b.Id)).MinBy(b => Distance(b.Shape.X, b.Shape.Z, actor.X, actor.Z));
    private static void PutOff(Actor actor, Body job) { job.Age = -NoWayWait; job.Gathered = false; actor.JobId = null; }
    private bool WalksHome(Actor actor, double dt)
    {
        if (!actor.GoesHome) return false;
        if (Distance(actor.X, actor.Z, actor.HomeX, actor.HomeZ) > .3 && GoTo(actor, actor.HomeX, actor.HomeZ, dt)) return true;
        actor.GoesHome = false; return true;
    }
    /// <summary>Somebody, or a loose thing pushed there, stands where the mended one is to be. Fences and walls that always touched it do not count.</summary>
    private bool InTheWay(Body body) => actors.Any(a => a.Alive && a.ArenaRunId is null && Inside(body.Shape, a.X, a.Z, ActorRadius * .8))
        || BodiesNear(body.HomeX, body.HomeZ, body.Reach).Any(b => b != body && b.Moved && b.State == BodyState.Stands && Distance(b.Shape.X, b.Shape.Z, body.HomeX, body.HomeZ) < b.Round + body.Round);
    private void Mend(Body body)
    {
        var whole = body.Broken; body.Harm = body.Mended = body.Age = 0; body.Gathered = false; if (!whole) return;
        body.State = BodyState.Stands; body.Lifted = false; body.Cell = CellAt(body.Shape.X, body.Shape.Z); Put(body);
    }
}
