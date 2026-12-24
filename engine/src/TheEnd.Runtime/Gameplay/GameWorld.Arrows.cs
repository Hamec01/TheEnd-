using TheEnd.Contracts.Foundation;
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

    private static bool IsShot(AttackDefinition? attack) => attack?.Type == Shot;
    private bool Shoots(Actor actor) => IsShot(AttacksOf(actor)[0]);
    /// <summary>Whether the fighter can strike at the target from here: near enough, and for a shot with nothing in the way.</summary>
    private bool InReach(Actor actor, Actor target) => Distance(actor, target) <= Reach(actor) + ActorRadius * .5
        && (!Shoots(actor) || ClearLine(actor.X, actor.Z, target.X, target.Z));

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
        effects.Add(new()
        {
            Id = "fx-" + (++serial), OwnerId = archer.Id, SkillId = attack.Id, Kind = "arrow", X = archer.X, Z = archer.Z, DirX = archer.AttackFacingX, DirZ = archer.AttackFacingZ,
            Damage = attack.Damage * BlowPower(archer, attack) * (archer.Heavy ? HeavyDamage : 1), Push = (attack.Push ?? MatterLaw.BlowOf(attack.Damage)) * (archer.Heavy ? HeavyPush : 1) * .5,
            Speed = (attack.Speed ?? ArrowSpeed) * (archer.Heavy ? FullDrawSpeed : 1), Range = attack.Reach * (archer.Heavy ? FullDrawRange : 1.1), Heavy = archer.Heavy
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
            arrow.X += arrow.DirX * travel / parts; arrow.Z += arrow.DirZ * travel / parts; arrow.Traveled += travel / parts;
            if (arrow.X < 0 && RoomAt(arrow.X, arrow.Z) is null || arrow.Z < 0 || arrow.X > Width || arrow.Z > Depth) { effects.Remove(arrow); return; }
            Actor? met = null; var nearest = double.MaxValue;
            ActorsNear(arrow.X, arrow.Z, ActorRadius + ArrowRadius, nearBuffer);
            foreach (var target in nearBuffer)
            {
                if (target == owner || !target.Alive || !Hostile(owner, target)) continue;
                var far = Distance(arrow.X, arrow.Z, target.X, target.Z);
                if (far <= ActorRadius + ArrowRadius && far < nearest) (met, nearest) = (target, far);
            }
            if (met is not null) { Strikes(arrow, owner, met); effects.Remove(arrow); return; }
            if (MountainAt(arrow.X, arrow.Z) || ObstaclesNear(arrow.X, arrow.Z, 0).Any(o => Inside(o, arrow.X, arrow.Z, 0)))
            {
                foreach (var body in BodiesNear(arrow.X, arrow.Z, 0).ToList()) if (Inside(body.Shape, arrow.X, arrow.Z, 0)) Shove(body, arrow.DirX, arrow.DirZ, arrow.Push);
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
            Damage(owner, target, arrow.Damage, null, arrow.X, arrow.Z, arrow.Heavy, true); Shove(target, arrow.DirX, arrow.DirZ, arrow.Push);
            return;
        }
        if (guard == "parry") target.Parried = true; else Shove(target, arrow.DirX, arrow.DirZ, arrow.Push * .5);
        log.Add(new() { Tick = Tick, Kind = guard, Text = target.Id == PlayerId ? guard == "parry" ? "Вы отбиваете стрелу." : "Стрела в щите." : guard == "parry" ? $"{Name(target)} отбивает стрелу." : $"{Name(target)}: стрела в щите.",
            Shot = true, X = target.X, Z = target.Z, ContactX = arrow.X, ContactZ = arrow.Z, SourceId = owner.Id, TargetId = target.Id }); TrimLog();
    }
}
