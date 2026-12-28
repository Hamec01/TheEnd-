using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>A hungry pack in somebody's yard: each goes for a pig or a hen of its own and eats what it has torn; when two of them lie dead the rest run home.</summary>
public sealed partial class GameWorld
{
    /// <summary>From this near the yard each picks its own; so long one eats; one less hungry than this tears nothing more.</summary>
    private const double YardMetres = 14, FeastSeconds = 5, FullAt = 20, AnswersNear = 6;

    /// <summary>The pack has lost too many and runs. A mother with pups at her side does not.</summary>
    private bool Broken(Band band, List<Actor> grown, Actor? target)
    {
        if (band.ArenaRunId is not null || band.Lost < LostBreaks || Now - band.LostAt > MournSeconds || band.Members.Count > grown.Count && grown.Any(a => Distance(a.X, a.Z, band.X, band.Z) < 15)) return false;
        Calm(band); band.Stance = "flee"; band.Broken = true; band.Until = Now + RunHomeSeconds; band.NextRaid = Now + BrokenRest; band.TargetId = target?.Id ?? PlayerId;
        if (target is not null) Forgive(band, target);
        if (band.Told) return true; band.Told = true;
        if (Distance(grown[0], Player) < 40) Event("info", Beasts.LifeOf(band.Kind).Pack ? "Стая дрогнула и уходит." : "Звери отступают.", grown[0].X, grown[0].Z);
        return true;
    }
    private void Raiding(Band band, List<Actor> grown, Actor? target)
    {
        var over = Now - band.Since > RaidSeconds;
        if (!over && target is { Alive: true } && !InSafeZone(target)) return;
        var next = over ? null : grown.Select(a => a.Quarry is { } id ? Find(id) : null).FirstOrDefault(a => a is { Alive: true } && IsBeast(a)) ?? (grown.Any(a => a.Hunger >= FullAt) ? StockFor(band, StealAt, grown[0], 25) : null);
        if (next is not null) { band.TargetId = next.Id; return; }
        if (!over && grown.Any(a => a.Feast is not null)) return; // They finish their meal.
        Calm(band); band.Until = Now + 30;
    }
    private void RaidBrain(Actor beast, Band band, Actor? target, double dt)
    {
        if (beast.Quarry is { } struckBy && Find(struckBy) is { } person && !IsBeast(person))
        {
            if (person.Alive && !InSafeZone(person) && Distance(beast, person) < AnswersNear) { beast.LastTargetId = person.Id; Hound(beast, band, person, dt); return; }
            beast.Quarry = null; beast.Engaged = false;
        }
        beast.LastAttackerId = null;
        if (beast.Feast is { } meal)
        {
            beast.Quarry = null;
            if (Find(meal) is not { Alive: false } body || Distance(beast, body) > 20) { beast.Feast = null; return; }
            if (beast.Action != "idle") return;
            var (x, z) = Beside(beast, body, .75); if (Distance(beast.X, beast.Z, x, z) > .3 && Distance(beast, body) > .8 && GoTo(beast, x, z, dt)) { beast.Mood = null; return; }
            Face(beast, body.X, body.Z); beast.Mood = Eats; if ((beast.FeastFor -= dt) > 0) return;
            var kind = KindOf(body)!; Feed([.. band.Members.Where(a => a.Feast == meal)], Beasts.LifeOf(kind).Food); Sated(band.Kind, kind); body.Decay = Math.Max(body.Decay, Bones);
            foreach (var one in band.Members) if (one.Feast == meal) one.Feast = null; return;
        }
        if (!Grown(beast) || target is null) { AtPeace(beast); Rest(beast, band, dt); return; }
        var own = beast.Quarry is { } id && Find(id) is { Alive: true } still && !InSafeZone(still) ? still : null;
        if (own is null || own == target && Tick % 30 == 0) own = Distance(beast, target) > YardMetres && target.Alive ? target : OwnFrom(beast, band, target);
        if (own is not null) { beast.Quarry = beast.LastTargetId = own.Id; Chase(beast, own, dt); return; }
        // Nothing left for it to tear: it shares what another has.
        if (beast.Hunger >= FullAt && band.Members.Where(a => a.Feast is not null && Distance(a, beast) < 20).MinBy(a => Distance(a, beast)) is { } host) { beast.Feast = host.Feast; beast.FeastFor = FeastSeconds; return; }
        AtPeace(beast); Rest(beast, band, dt);
    }
    /// <summary>The nearest of the yard that nobody else of the pack is after; the herd keeps its last ones however many hunt at once. When there is none it helps another.</summary>
    private Actor? OwnFrom(Actor beast, Band band, Actor target)
    {
        if (beast.Hunger < FullAt) return null;
        var taken = band.Members.Where(a => a != beast && a.Quarry is not null).Select(a => a.Quarry!).ToHashSet(); var steals = Beasts.LifeOf(band.Kind).Steals; Actor? best = null; var far = 25.0;
        foreach (var one in actors)
        {
            if (!one.Alive || taken.Contains(one.Id) || one.ArenaRunId is not null || KindOf(one) is not { } kind || !steals.Contains(kind) || Beasts.LifeOf(kind).Hunters > 1 || Distance(one, beast) is var d && d >= far || InSafeZone(one)) continue;
            var herd = actors.Count(a => a.Alive && a.HabitatId == one.HabitatId && a.CharacterId == one.CharacterId && !taken.Contains(a.Id) && (one.HabitatId is not null || Distance(a.HomeX, a.HomeZ, one.HomeX, one.HomeZ) <= PreyReach));
            if (herd > PreyLeft) (best, far) = (one, d);
        }
        return best ?? (target.Alive ? target : band.Members.Select(a => a.Quarry is { } id ? Find(id) : null).FirstOrDefault(a => a is { Alive: true } && IsBeast(a)));
    }
}
