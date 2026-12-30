using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>Draughts, and the pot of fire: it flies in an arc, bursts, burns on the ground for a while, and whoever stands in it burns.</summary>
public sealed partial class GameWorld
{
    /// <summary>How far a pot is thrown and how fast it flies; how wide it burns and how long; what the burst does; how long a body burns and what each second costs.</summary>
    public const double FireThrow = 9, FireFlies = 11, FireRadius = 1.5, FireBurns = 6, FireBurst = 14, BodyBurns = 4, BurnHarm = 5;
    /// <summary>Between two draughts and between two throws, seconds.</summary>
    public const double DraughtRest = 6, ThrowRest = 1.2;
    private const string ThrowKey = "potion_throw", DraughtKey = "potion_drink";
    /// <summary>What rests as a skill does but is none.</summary>
    private static readonly string[] OwnRests = [ThrowKey, DraughtKey, BoneBlows.KickNoArms];
    private readonly List<GroundFire> fires = [];
    public IReadOnlyList<GroundFire> Fires => fires;

    /// <summary>Drinks or throws it. False when it cannot now: then it stays in the bag.</summary>
    private bool UsePotion(ItemDefinition item, double? x, double? z)
    {
        var hero = Player; var throws = item.Id == Potions.FireMix; var rest = hero.Cooldowns.GetValueOrDefault(throws ? ThrowKey : DraughtKey);
        if (rest > 0) { Event("info", throws ? "Рука ещё не готова к броску." : $"Следующее зелье можно выпить через {Math.Ceiling(rest):0} с."); return false; }
        if (throws)
        {
            if (hero.Action is "stagger" or "dead") return false;
            double tx = x ?? hero.X + hero.FacingX * 5, tz = z ?? hero.Z + hero.FacingZ * 5, far = Distance(hero.X, hero.Z, tx, tz); if (far > FireThrow) (tx, tz) = (hero.X + (tx - hero.X) / far * FireThrow, hero.Z + (tz - hero.Z) / far * FireThrow);
            (tx, tz) = KeepIn(hero.X, hero.Z, tx, tz); if (far > .05) Face(hero, tx, tz);
            fires.Add(new() { OwnerId = hero.Id, FromX = hero.X, FromZ = hero.Z, X = tx, Z = tz, Stage = "flies", Time = 0 }); hero.Cooldowns[ThrowKey] = ThrowRest; return true;
        }
        if (item.Id == Potions.Stamina)
        {
            if (Stamina >= MaxStamina - .5) { Event("info", "Сил и так хватает."); return false; }
            Stamina = Math.Min(MaxStamina, Stamina + Potions.StaminaGives); winded = false; staminaRest = 0;
        }
        else if (item.Id == Potions.Mana)
        {
            if (Mana >= MaxMana - .5) { Event("info", "Мана и так полна."); return false; }
            manaSpent = Math.Max(0, manaSpent - Potions.ManaGives);
        }
        else if (hero.Hp >= hero.MaxHp - .5) { Event("info", "Раны не беспокоят."); return false; }
        else hero.Hp = Math.Min(hero.MaxHp, hero.Hp + (item.Heal ?? 0));
        hero.Cooldowns[DraughtKey] = DraughtRest; Event("item", $"Выпито: {item.Name}."); return true;
    }
    /// <summary>How much of its way a pot has flown, 0 to 1.</summary>
    public static double Flown(GroundFire fire) => Math.Clamp(fire.Time * FireFlies / Math.Max(.5, Distance(fire.FromX, fire.FromZ, fire.X, fire.Z)), 0, 1);

    private void UpdateFires(double dt)
    {
        for (var i = fires.Count - 1; i >= 0; i--)
        {
            var fire = fires[i] with { Time = fires[i].Time + dt };
            if (fire.Stage == "flies")
            {
                var part = Flown(fire); double x = fire.FromX + (fire.X - fire.FromX) * part, z = fire.FromZ + (fire.Z - fire.FromZ) * part, up = .9 + 4.4 * part * (1 - part);
                // Against a wall it breaks where it hits.
                var wall = part is > .04 and < 1 && (MountainAt(x, z) || ObstaclesNear(x, z, 0).Any(o => Inside(o, x, z, 0) && Stops(o, x, z, up)));
                if (part < 1 && !wall) { fires[i] = fire; continue; }
                fire = fire with { X = x, Z = z, Stage = "burns", Time = 0 }; Burst(fire); if (IsWater(x, z)) { fires.RemoveAt(i); continue; }
            }
            else if (fire.Time >= FireBurns) { fires.RemoveAt(i); continue; }
            fires[i] = fire;
            foreach (var actor in actors) if (actor.Alive && Distance(actor.X, actor.Z, fire.X, fire.Z) <= FireRadius + ActorRadius * .5 && Burnable(fire, actor)) (actor.BurnFor, actor.BurnBy) = (Math.Max(actor.BurnFor, BodyBurns), fire.OwnerId);
        }
        foreach (var actor in actors.ToList())
        {
            if (actor.BurnFor <= 0) { actor.BurnBeat = 0; continue; }
            if (!actor.Alive || PastHarm(actor)) { actor.BurnFor = actor.BurnBeat = 0; continue; }
            // In the fire the flames on the body never wane, so the seconds are counted apart.
            actor.BurnFor = Math.Max(0, actor.BurnFor - dt); if ((actor.BurnBeat += dt) >= 1 - 1e-6) { actor.BurnBeat = 0; Wane(actor, Find(actor.BurnBy ?? "") ?? actor, BurnHarm, burning: true); }
        }
    }
    private bool Burnable(GroundFire fire, Actor actor) => actor.Up <= .3 && !PastHarm(actor) && (actor.Id == fire.OwnerId || Find(fire.OwnerId) is { } owner && Harms(owner, actor));
    private void Burst(GroundFire fire)
    {
        Event("info", "Горшок разбился: огонь!", fire.X, fire.Z); if (Find(fire.OwnerId) is not { } owner) return;
        foreach (var actor in actors.ToList())
        {
            if (!actor.Alive) continue; var far = Distance(actor.X, actor.Z, fire.X, fire.Z);
            if (IsBeast(actor) && far < 7) Scare(actor, owner, 4);
            if (actor != owner && far <= FireRadius + ActorRadius && Burnable(fire, actor)) Damage(owner, actor, FireBurst, "Огненная смесь", fire.X, fire.Z, blunt: true);
        }
    }
}
