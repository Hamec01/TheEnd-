using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// Nobody knows of the hero by distance alone. They are seen ahead and in the open, heard by the noise they make, smelt by a nose. Each of it
/// adds up to certainty: at once when near, in a moment from afar. A sound or a scent alone makes one turn and look; an enemy goes to see what it was.
/// The player is shown none of this, only what they do.
/// </summary>
public sealed partial class GameWorld
{
    /// <summary>Noise against an ordinary walk. Standing still makes none.</summary>
    public const double SneakNoise = .25, RunNoise = 2, LandingNoise = 1.8, BlowNoise = 1.5;
    /// <summary>From this certainty on one stops and looks to where it came from, and an enemy goes there; a sound far off gives no more than the last.</summary>
    public const double Uneasy = .35, Searches = .6, Unseen = .75;
    /// <summary>How fast certainty fades, a second; below this share one no longer knows of the hero.</summary>
    private const double Forgets = .12, LostBelow = .5, SearchMetres = 12, SensedWithin = 40;
    private double landingFor;

    /// <summary>How loud the hero is now.</summary>
    public double Noise
    {
        get
        {
            var hero = Player; if (!hero.Alive || hop is not null) return 0;
            var loud = !hero.Moving ? 0 : Sprinting ? RunNoise : Sneaking ? SneakNoise : 1;
            if (hero.Action == "active") loud = Math.Max(loud, BlowNoise); if (landingFor > 0) loud = Math.Max(loud, LandingNoise);
            return loud * (1 - .4 * Rain);
        }
    }

    /// <summary>What this one learns of the hero in a moment.</summary>
    private void Sense(Actor one, double dt)
    {
        var hero = Player; var far = Distance(one, hero);
        if (!hero.Alive || one.ArenaRunId != hero.ArenaRunId || far > SensedWithin || (one.X < 0) != (hero.X < 0)) { one.Notice = 0; one.Aware = false; return; }
        if (one.Quarry == hero.Id || one.LastTargetId == hero.Id && (one.Fright > 0 || KindOf(one) is not { } kind || !Beasts.LifeOf(kind).Timid)) { Realize(one); return; }
        if (hero.ArenaRunId is not null) { Realize(one); return; } // They have come there for each other.
        var has = Senses.Of(characters[one.CharacterId]); var beast = IsBeast(one); var sleeps = one.Mood == Sleeps; var keen = beast ? 1 + Over(one, HeroRules.Perception) * .04 : 1; var dull = sleeps ? AsleepSight : 1;
        var gain = 0.0; var most = 0.0;
        // With its head in the grass it sees less; who is bent down is seen from nearer; at night people see badly.
        var sight = sleeps ? 0 : has.Sight * keen * (Sneaking ? .7 : 1) * (one.Mood == Eats ? .6 : 1) * (Night ? beast ? .9 : .6 : 1);
        var (dx, dz) = Direction(one.X, one.Z, hero.X, hero.Z);
        var ahead = one.FacingX * dx + one.FacingZ * dz >= Math.Cos(has.Arc * Math.PI / 360) * Math.Max(1e-9, Math.Sqrt(one.FacingX * one.FacingX + one.FacingZ * one.FacingZ));
        var open = far <= Math.Max(sight, has.Hearing * RunNoise) && ClearLine(one.X, one.Z, hero.X, hero.Z);
        if (open && ahead && far <= sight) { gain = 1 / (.06 + .45 * far / sight); most = 1; }
        // What is close behind a back is felt.
        else if (far < 1 && !sleeps) { gain = 1.5; most = 1; }
        var heard = has.Hearing * keen * dull * Noise * (open ? 1 : .6);
        if (far <= heard) { gain = Math.Max(gain, .7 + 1.3 * (1 - far / heard)); most = Math.Max(most, far < heard * .3 ? 1 : Unseen); }
        var smelt = has.Smell * keen * dull * (1 - .5 * Rain);
        if (far <= smelt) { gain = Math.Max(gain, .45); most = Math.Max(most, far < smelt * .3 ? 1 : Unseen); }
        if (gain > 0) { (one.SenseX, one.SenseZ) = (hero.X, hero.Z); if (one.Notice < most) one.Notice = Math.Min(most, one.Notice + gain * dt); }
        else one.Notice = Math.Max(0, one.Notice - Forgets * dt);
        one.Aware = one.Notice >= 1 - 1e-9 || one.Aware && one.Notice >= LostBelow;
    }
    private void Realize(Actor one) { one.Notice = 1; one.Aware = true; (one.SenseX, one.SenseZ) = (Player.X, Player.Z); }
    /// <summary>Whether this one knows that the person is here. Only the hero can go unnoticed.</summary>
    private static bool Knows(Actor one, Actor person) => person.Id != PlayerId || one.Aware;

    /// <summary>Something was there: stands and looks, an enemy goes to see. True while it does.</summary>
    private bool Wonders(Actor one, double dt, bool goes)
    {
        if (one.Aware || one.Notice < Uneasy || one.Action != "idle") return false;
        if (goes && one.Notice >= Searches && Distance(one.X, one.Z, one.SenseX, one.SenseZ) > 1 && Distance(one.SenseX, one.SenseZ, one.HomeX, one.HomeZ) <= SearchMetres && GoTo(one, one.SenseX, one.SenseZ, dt * .5)) return true;
        Face(one, one.SenseX, one.SenseZ); return true;
    }
}
