using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// Wolves. Left alone they sleep, stand and walk about their lair, by night more than by day, and harm nobody (aggro 0; with more of it they
/// attack on sight). Whoever strikes one has the whole pack to answer to: one howls, and all of them come. Then they go round the enemy and leap one after another, like armed fighters do (GameWorld.Tactics).
/// </summary>
public sealed partial class GameWorld
{
    public const string Sleeps = "sleep", Howls = "howl", Snarls = "snarl";
    /// <summary>How far a howl calls, how far an angry beast follows, how far from its lair it walks about, metres.</summary>
    public const double HowlRadius = 14, BeastLeash = 20, RoamRadius = 5;
    /// <summary>One asleep notices an enemy only this near, as a share of its usual distance.</summary>
    public const double AsleepSight = .4;
    /// <summary>How far a leap carries beyond the reach of the teeth, metres.</summary>
    public const double PounceDistance = 1.3;
    public const double HowlSeconds = 1.3, SnarlSeconds = .6;
    private const double RestSeconds = 12, Strolling = .28;

    private string? BeastOf(Actor actor) => Beasts.BeastOf(characters[actor.CharacterId].MotionSet);
    private bool IsBeast(Actor actor) => BeastOf(actor) is not null;
    private double Sight(Actor actor) => characters[actor.CharacterId].AggroRadius * (actor.Mood == Sleeps ? AsleepSight : 1);

    /// <summary>No enemy: sleeping, standing or strolling, a while of each. The same in every replay.</summary>
    private void Rest(Actor beast, double dt)
    {
        beast.Met = beast.Roused = beast.Calls = false; beast.MoodFor = 0;
        if (beast.Action != "idle") { beast.Mood = null; return; }
        if (Distance(beast.X, beast.Z, beast.HomeX, beast.HomeZ) > RoamRadius + 1) { beast.Mood = null; GoTo(beast, beast.HomeX, beast.HomeZ, dt); return; }
        var who = StableHash(beast.Id); var at = Tick * TickSeconds + (uint)who % 1000 * .001 * RestSeconds; var turn = (long)(at / RestSeconds);
        uint Dice(int salt) => Chance(turn, who, salt);
        var night = WorldHour is >= 20 or < 6; var roll = Dice(21);
        if (roll < (night ? 15 : 35)) { beast.Mood = Sleeps; return; }
        beast.Mood = null;
        if (roll < (night ? 75 : 80))
        {
            var (sin, cos) = Math.SinCos(Dice(22) * Math.Tau / 100); var far = RoamRadius * (.3 + Dice(23) * .007);
            var (x, z) = KeepIn(beast.HomeX, beast.HomeZ, beast.HomeX + cos * far, beast.HomeZ + sin * far);
            if (Distance(beast.X, beast.Z, x, z) > .3) GoTo(beast, x, z, dt * Strolling);
        }
        else if (night && roll >= 90 && at % RestSeconds < HowlSeconds) beast.Mood = Howls;
    }

    /// <summary>The others of its kind near it, the nearest first.</summary>
    private List<Actor> Pack(Actor beast)
    {
        var kind = Beasts.KindOf(BeastOf(beast)!);
        return [.. actors.Where(a => a != beast && a.Alive && a.Team == beast.Team && a.ArenaRunId == beast.ArenaRunId && BeastOf(a) is { } other && Beasts.KindOf(other) == kind && Distance(a, beast) <= HowlRadius).OrderBy(a => Distance(a, beast))];
    }
    /// <summary>One is struck: all who are near rise, even if that blow has killed it, and the nearest calls.</summary>
    private void RousePack(Actor struck)
    {
        if (struck.Roused || struck.Met) return; struck.Roused = true;
        var pack = Pack(struck); if (pack.FirstOrDefault(one => !one.Met && !one.Roused) is { } nearest) nearest.Calls = true;
        foreach (var one in pack) one.Roused = true;
    }

    /// <summary>It sees its enemy. First it howls for the others or shows its teeth; true while it does only that.</summary>
    private bool Meets(Actor beast, Actor target, double dt)
    {
        if (!beast.Met)
        {
            beast.Met = true; beast.Mood = Snarls; beast.MoodFor = SnarlSeconds;
            // The first to see an enemy calls the rest; of those called by a blow, the one chosen for it.
            if (beast.Calls || !beast.Roused && Pack(beast).Any(one => !one.Met && !one.Roused))
            {
                foreach (var one in Pack(beast)) one.Roused = true;
                beast.Calls = false; beast.Mood = Howls; beast.MoodFor = HowlSeconds; Event("info", $"{Name(beast)} воет: стая рядом!", beast.X, beast.Z);
            }
        }
        if (beast.Action != "idle") { beast.MoodFor = 0; beast.Mood = Snarls; return false; }
        // Struck, it has no time for singing.
        if (beast.MoodFor > 0 && beast.LastAttackerId is null) { beast.MoodFor -= dt; Face(beast, target.X, target.Z); return true; }
        beast.MoodFor = 0; beast.Mood = Snarls; return false;
    }

    /// <summary>Near enough to leap at the enemy, with nothing between them.</summary>
    private bool CanPounce(Actor beast, Actor target) => Distance(beast, target) <= Reach(beast) + ActorRadius + PounceDistance * .85 && ClearLine(beast.X, beast.Z, target.X, target.Z);

    /// <summary>In the air: carried where it leapt, until it meets a body or a wall. It does not turn after one who has stepped aside.</summary>
    private void Pounce(Actor beast, double activeSeconds, double dt)
    {
        var step = PounceDistance / Math.Max(.05, activeSeconds) * dt; double x = beast.X + beast.AttackFacingX * step, z = beast.Z + beast.AttackFacingZ * step;
        ActorsNear(x, z, ActorRadius * 2, nearBuffer);
        foreach (var other in nearBuffer) if (other != beast && other.Alive && Hostile(beast, other) && Distance(x, z, other.X, other.Z) < ActorRadius * 2) return;
        if (CanStand(beast, x, z)) { beast.X = x; beast.Z = z; }
    }
}
