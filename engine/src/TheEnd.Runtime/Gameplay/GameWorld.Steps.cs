using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// Three ways of moving besides the walk and the run. Sneaking: slow and bent down while the button is held, and hardly heard.
/// A hop: short, the way the hero was going, over low things and narrow water. Coming up to somebody: beside them the hero stops, no more.
/// </summary>
public sealed partial class GameWorld
{
    /// <summary>The pace of one who sneaks against a walk.</summary>
    public const double SneakPace = .5;
    /// <summary>A hop: seconds in the air, metres covered at a walk, stamina. Things no higher than <see cref="HopClears"/> are jumped over by anybody, higher ones with points (<see cref="HeroRules.Hop"/>).</summary>
    public const double HopSeconds = .42, HopMetres = 1.8, HopCost = 8, HopClears = 1.5;
    /// <summary>How near the hero comes to whoever they walk up to, metres.</summary>
    public const double BesideDistance = 1.6;
    private bool sneakAsked; private HopState? hop;

    /// <summary>Bent down and quiet. Drawing a bow or raising a weapon does not give one away, the blow does.</summary>
    public bool Sneaking => sneakAsked && hop is null && Player is { Alive: true, Action: "idle" or "windup", CastSkillId: null };

    private void Hop(Actor hero)
    {
        if (!hero.Alive || hop is not null || hero.StepFor > 0 || hero.Action != "idle" || hero.Thrown) return;
        if (Overweight) { Event("error", "С такой ношей не прыгнуть."); return; }
        if (Stamina < HopCost) { Event("error", "Не хватает сил на прыжок."); return; }
        // On the move it carries the hero on, on the spot it goes up and down.
        var far = !hero.Moving ? 0 : HeroRules.Hop(SpentPoints, null, BodyWeight).Metres * (Sprinting ? 1 : (Sneaking ? SneakPace : 1) / SprintFactor);
        if (hero.Order == "move") far = Math.Min(far, Distance(hero.X, hero.Z, hero.OrderX, hero.OrderZ));
        double x = hero.X, z = hero.Z;
        for (; far > .1; far -= .1)
        {
            double ax = hero.X + hero.FacingX * far, az = hero.Z + hero.FacingZ * far;
            if (!CanStand(hero, ax, az) || !ClearHop(hero, ax, az)) continue;
            (x, z) = (ax, az); break;
        }
        Stamina -= HopCost; staminaRest = StaminaRest; if (Stamina <= 0) winded = true;
        hop = new() { Time = 0, X = x, Z = z };
    }
    /// <summary>Nothing in the way but what is low: no trunk, no wall, no cliff, no forbidden ground.</summary>
    private bool ClearHop(Actor hero, double x, double z)
    {
        if (hero.Up > 0) return WalkClear(hero, hero.X, hero.Z, x, z);
        var parts = Math.Max(1, (int)Math.Ceiling(Distance(hero.X, hero.Z, x, z) / .15)); var onEdge = ledges is { Empty: false } && ledges.Blocks(hero.X, hero.Z, LedgeReach);
        var clears = HeroRules.Hop(SpentPoints, null, BodyWeight).Clears;
        for (var i = 1; i < parts; i++)
        {
            double ax = hero.X + (x - hero.X) * i / parts, az = hero.Z + (z - hero.Z) * i / parts;
            if (MountainAt(ax, az) || ax < 0 && RoomAt(ax, az) is null || !ZonesAllow(hero, ax, az)) return false;
            if (!onEdge && ledges is { Empty: false } && ledges.Blocks(ax, az, LedgeReach)) return false;
            foreach (var o in ObstaclesNear(ax, az, .2)) if (o.Rises > clears && Inside(o, ax, az, .2)) return false;
        }
        return true;
    }
    /// <summary>The next part of the hop. False when the hero stands on the ground.</summary>
    private bool Hopping(Actor hero, double dt)
    {
        if (hop is not { } now) return false;
        // Put somewhere else meanwhile (a door, an arena): it ends there.
        if (Distance(hero.X, hero.Z, now.X, now.Z) > HeroRules.FarthestHop + .5) { hop = null; return false; }
        var left = HopSeconds - now.Time; var share = left <= dt + 1e-9 ? 1 : dt / left; hero.Moving = Distance(hero.X, hero.Z, now.X, now.Z) > .05;
        (hero.X, hero.Z) = (hero.X + (now.X - hero.X) * share, hero.Z + (now.Z - hero.Z) * share);
        if (share >= 1) landingFor = .3;
        hop = share >= 1 ? null : now with { Time = now.Time + dt };
        return true;
    }

    private void Approach(Actor hero, double dt)
    {
        if (Find(hero.OrderTargetId!) is not { Alive: true } other) { hero.Order = "none"; return; }
        if (SameFloor(hero, other) && Distance(hero, other) <= BesideDistance + BodyRadius(other) - ActorRadius) { hero.Order = "none"; Call(other.Id, WaitsAfter); Face(hero, other.X, other.Z); return; }
        if (hero.Action == "idle" && !GoTo(hero, other.X, other.Z, dt)) { hero.Order = "none"; Event("error", "Не подойти: путь перекрыт."); }
    }
}
