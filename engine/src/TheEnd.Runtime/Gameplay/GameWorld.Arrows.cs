using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// Shots. A bow is drawn during the windup and lets an arrow go at its end; the arrow then flies by itself, straight, and hits whom it really
/// meets: who stepped aside is missed, a tree or a wall stops it. It carries what the bow gave it, so putting the bow away or dying after the
/// shot changes nothing about an arrow in the air.
/// </summary>
public sealed partial class GameWorld
{
    public const string Shot = "shot";
    /// <summary>Metres a second when the weapon does not say; how much faster and farther a fully drawn arrow flies; half the thickness it hits with.</summary>
    public const double ArrowSpeed = 20, FullDrawSpeed = 1.35, FullDrawRange = 1.3, ArrowRadius = .08;
    /// <summary>How long an arrow stays where it stuck, seconds.</summary>
    public const double StuckSeconds = 6;
    /// <summary>An archer whose enemy is this near steps back after a shot, for this long: a chance to catch it, not an endless chase.</summary>
    public const double TooClose = 4, BackOffSeconds = .7;

    /// <summary>How often an arrow that hits a body hits the head, percent: loosed at once, and from a fully drawn bow. How much more it harms there.</summary>
    public const int HeadPercent = 10, HeadFullPercent = 20;
    public const double HeadHarm = 1.75;
    /// <summary>What a helmet leaves of the added harm.</summary>
    public const double HelmetLeaves = .25;
    /// <summary>Ready-made looks drawn with an iron helmet on: who is seen in one has it (Composer's chibi pack; a check compares them).</summary>
    public static readonly IReadOnlySet<string> HelmetLooks = new HashSet<string>(StringComparer.Ordinal) { "knight", "viking", "paladin", "artalon_warrior", "artalon_wind_guard", "telfaren_mage" };

    /// <summary>Whether the arrow goes into the head: the same in every replay, and the same for the hero and for everybody else.</summary>
    public static bool InHead(string arrowId, string targetId, bool fullyDrawn) => Chance(StableHash(arrowId), StableHash(targetId), 11) < (fullyDrawn ? HeadFullPercent : HeadPercent);
    /// <summary>A helmet is head armour that protects: a circlet or a hat without armour does not count.</summary>
    private bool Helmeted(Actor actor)
    {
        bool Protects(ItemDefinition item) => item.Kind == "armor" && item.Slot == EquipmentSlots.Head && item.Armor is > 0;
        if (actor.Id == PlayerId && EquippedHeadId is { } worn && items.TryGetValue(worn, out var own)) return Protects(own);
        if (actor.Id != PlayerId && WornBy(actor, EquipmentSlots.Head) is { } helmet) return Protects(helmet);
        var character = characters[actor.CharacterId]; var look = Variations.LookOf(project, character);
        return TheEnd.Runtime.Library.ChibiRig.LookOf(look?.MotionSet ?? character.MotionSet) is { } known && HelmetLooks.Contains(known)
            || look is not null && look.Modules.Values.Any(m => items.Values.Any(i => i.VisualModuleId == m && Protects(i)));
    }

    private static bool IsShot(AttackDefinition? attack) => attack?.Type == Shot;
    private bool Shoots(Actor actor) => IsShot(AttacksOf(actor)[0]);
    /// <summary>Whether the fighter can strike at the target from here: near enough, and for a shot with nothing in the way.</summary>
    private bool InReach(Actor actor, Actor target) => Distance(actor, target) <= Reach(actor) + BodyRadius(target) - ActorRadius * .5
        && (Shoots(actor) ? ClearLine(actor, target) : SameFloor(actor, target));

    /// <summary>Whether the hero has what the weapon shoots. Others always do: nobody counts the arrows of an NPC.</summary>
    private bool HasAmmo(Actor actor, AttackDefinition attack)
    {
        if (actor.Id != PlayerId || attack.AmmoItemId is not { } ammo || bag.Any(s => s.ItemId == ammo)) return true;
        Event("error", $"Нечем стрелять: нужны «{ItemOf(ammo)?.Name ?? ammo}»."); return false;
    }
    /// <summary>The string is let go. The arrow leaves the bag only now: a shot broken off keeps it.</summary>
    private void Loose(Actor archer, AttackDefinition attack)
    {
        if (!HasAmmo(archer, attack)) { archer.Action = "idle"; archer.ActionTime = 0; archer.Attack = null; archer.Order = "none"; return; }
        if (archer.Id == PlayerId && attack.AmmoItemId is { } ammo) RemoveItem(ammo);
        var strong = StrongShot(archer);
        effects.Add(new()
        {
            Id = "fx-" + (++serial), OwnerId = archer.Id, SkillId = attack.Id, Kind = "arrow", X = archer.X, Z = archer.Z, Up = archer.Up, Rise = SlopeOf(archer, archer.AttackFacingX, archer.AttackFacingZ, attack.Reach * 1.1), DirX = archer.AttackFacingX, DirZ = archer.AttackFacingZ,
            Damage = attack.Damage * BlowPower(archer, attack) * (archer.Heavy ? HeavyDamage : 1) * (strong?.ShotFactor ?? 1), Push = (attack.Push ?? MatterLaw.BlowOf(attack.Damage)) * (archer.Heavy ? HeavyPush : 1) * .5,
            Speed = (attack.Speed ?? ArrowSpeed) * (archer.Heavy ? FullDrawSpeed : 1), Range = attack.Reach * (archer.Heavy ? FullDrawRange : 1.1), Heavy = archer.Heavy, Strong = strong is not null
        });
        archer.Action = "recovery"; archer.ActionTime = 0;
        if (archer.Id != PlayerId && Find(archer.LastTargetId ?? "") is { Alive: true } near && Distance(archer, near) < TooClose) archer.BackOff = BackOffSeconds;
    }

    private void Fly(Effect arrow, double dt)
    {
        if (arrow.Kind == "stuck") { if (arrow.Time >= StuckSeconds) effects.Remove(arrow); return; }
        if (Find(arrow.OwnerId) is not { } owner) { effects.Remove(arrow); return; }
        var travel = Math.Min(arrow.Speed * dt, arrow.Range - arrow.Traveled); var parts = Math.Max(1, (int)Math.Ceiling(travel / .15));
        for (var i = 0; i < parts; i++)
        {
            arrow.X += arrow.DirX * travel / parts; arrow.Z += arrow.DirZ * travel / parts; arrow.Traveled += travel / parts; arrow.Up += arrow.Rise * travel / parts; if (arrow.Up < -ShotHigh) { arrow.Up = 0; Stick(arrow); return; }
            if (arrow.X < 0 && RoomAt(arrow.X, arrow.Z) is null || arrow.Z < 0 || arrow.X > Width || arrow.Z > Depth) { effects.Remove(arrow); return; }
            Actor? met = null; var nearest = double.MaxValue;
            ActorsNear(arrow.X, arrow.Z, ActorRadius * Beasts.MostGirth + ArrowRadius, nearBuffer);
            foreach (var target in nearBuffer)
            {
                if (target == owner || !target.Alive || !Harms(owner, target) || Math.Abs(arrow.Up - target.Up) > SameFloorWithin) continue;
                var far = Distance(arrow.X, arrow.Z, target.X, target.Z);
                if (far <= BodyRadius(target) + ArrowRadius && far < nearest) (met, nearest) = (target, far);
            }
            if (met is not null) { Strikes(arrow, owner, met); effects.Remove(arrow); return; }
            if (MountainAt(arrow.X, arrow.Z) || ObstaclesNear(arrow.X, arrow.Z, 0).Any(o => Inside(o, arrow.X, arrow.Z, 0) && (arrow.Up == 0 && arrow.Rise == 0 || Stops(o, arrow.X, arrow.Z, arrow.Up + ShotHigh))) || arrow.Traveled > 2.5 && InMerlon(arrow))
            {
                foreach (var body in BodiesNear(arrow.X, arrow.Z, 0).ToList()) if (Inside(body.Shape, arrow.X, arrow.Z, 0)) { Shove(body, arrow.DirX, arrow.DirZ, arrow.Push); if (owner.Id == PlayerId) HarmThing(body, arrow.Damage * .4); }
                Stick(arrow); return;
            }
        }
        if (arrow.Traveled >= arrow.Range - 1e-9) Stick(arrow);
    }
    private static void Stick(Effect arrow) { arrow.Kind = "stuck"; arrow.Time = 0; }

    /// <summary>An arrow meets a body. A guard in time turns it aside whatever is held; after that only a shield stops it, a blade does not.</summary>
    private void Strikes(Effect arrow, Actor owner, Actor target)
    {
        var guard = GuardFrom(target, -arrow.DirX, -arrow.DirZ);
        if (guard == "block" && !HasShield(target)) guard = null;
        if (guard is null)
        {
            var head = InHead(arrow.Id, target.Id, arrow.Heavy); var harm = head ? 1 + (HeadHarm - 1) * (Helmeted(target) ? HelmetLeaves : 1) : 1;
            Damage(owner, target, arrow.Damage * harm, arrow.Strong ? Passives(owner).FirstOrDefault(SkillRules.CountsShots)?.Name : null, arrow.X, arrow.Z, arrow.Heavy, true, head); ShoveByBlow(target, arrow.DirX, arrow.DirZ, arrow.Push);
            return;
        }
        if (guard == "parry") target.Parried = true; else ShoveByBlow(target, arrow.DirX, arrow.DirZ, arrow.Push * .5);
        log.Add(new() { Tick = Tick, Kind = guard, Text = target.Id == PlayerId ? guard == "parry" ? "Вы отбиваете стрелу." : "Стрела в щите." : guard == "parry" ? $"{Name(target)} отбивает стрелу." : $"{Name(target)}: стрела в щите.",
            Shot = true, X = target.X, Z = target.Z - target.Up, ContactX = arrow.X, ContactZ = arrow.Z - target.Up, SourceId = owner.Id, TargetId = target.Id }); TrimLog();
    }
}
