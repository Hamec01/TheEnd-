using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// Blows with a blade. A hit happens only where the moving blade meets a body during the active part of the blow: whoever stepped out of
/// its way is missed, whoever stepped into it is hit, choosing a target guarantees nothing. Candidates come from a grid of fighters, so a
/// crowd costs the fighters near a blade, not every pair.
/// </summary>
public sealed partial class GameWorld
{
    private const double CellSize = 4;
    private readonly Dictionary<(int X, int Z), List<Actor>> cells = []; private readonly Stack<List<Actor>> spareCells = new();
    private readonly List<Actor> nearBuffer = []; private readonly List<(Actor Target, double X, double Z, double Far)> contactBuffer = [];
    private int meleeAttackers, meleeQueries, meleeCandidates, meleeHits;
    /// <summary>What the blades did during the last step: fighters in the active part, sweeps, bodies tested, hits.</summary>
    public MeleeCounters MeleeCounters { get; private set; } = new() { Attackers = 0, Queries = 0, Candidates = 0, Hits = 0 };

    private void BuildCells()
    {
        foreach (var list in cells.Values) { list.Clear(); spareCells.Push(list); }
        cells.Clear();
        foreach (var actor in actors)
        {
            if (!actor.Alive) continue;
            var key = ((int)Math.Floor(actor.X / CellSize), (int)Math.Floor(actor.Z / CellSize));
            if (!cells.TryGetValue(key, out var list)) cells[key] = list = spareCells.Count > 0 ? spareCells.Pop() : [];
            list.Add(actor);
        }
    }
    private void ActorsNear(double x, double z, double radius, List<Actor> into)
    {
        into.Clear();
        int x0 = (int)Math.Floor((x - radius) / CellSize), x1 = (int)Math.Floor((x + radius) / CellSize), z0 = (int)Math.Floor((z - radius) / CellSize), z1 = (int)Math.Floor((z + radius) / CellSize);
        for (var cz = z0; cz <= z1; cz++) for (var cx = x0; cx <= x1; cx++) if (cells.TryGetValue((cx, cz), out var list)) into.AddRange(list);
    }

    /// <summary>The attacks of a fighter now: the hero's from the weapon in the right hand, an NPC's from its weapon or its own.</summary>
    private IReadOnlyList<AttackDefinition> AttacksOf(Actor actor)
    {
        var weapon = actor.Id == PlayerId ? EquippedWeaponId : characters[actor.CharacterId].WeaponItemId;
        return MeleeTrace.Attacks(weapon is not null && items.TryGetValue(weapon, out var item) ? item : null, characters[actor.CharacterId].Attack);
    }
    /// <summary>The blow under way, chosen when it began: changing weapons mid-swing changes nothing.</summary>
    private AttackDefinition CurrentAttack(Actor actor) => actor.Attack ?? AttacksOf(actor)[0];
    private double Reach(Actor actor) => AttacksOf(actor)[0].Reach;

    private void StartStrike(Actor actor, AttackDefinition attack, double dx, double dz)
    {
        var length = Math.Sqrt(dx * dx + dz * dz); if (length < 1e-9) (dx, dz, length) = (actor.FacingX, actor.FacingZ, 1);
        actor.FacingX = actor.AttackFacingX = dx / length; actor.FacingZ = actor.AttackFacingZ = dz / length;
        actor.Action = "windup"; actor.ActionTime = 0; actor.ActionId = ++serial; actor.HitIds.Clear();
        actor.Attack = attack; actor.HasBlade = false; actor.CastSkillId = null; actor.Held = false;
    }
    /// <summary>The hero strikes towards a point with the attack asked for (by id, or by kind: slash, thrust). At peace nothing happens: the weapon is drawn on purpose (Z).</summary>
    private void Strike(Actor player, string? attackId, double x, double z)
    {
        if (!player.Alive) return;
        if (!CombatMode) { Event("info", "Оружие убрано: Z — достать."); return; }
        if (player.Action != "idle") return;
        var attacks = AttacksOf(player);
        var attack = attacks.FirstOrDefault(a => a.Id == attackId) ?? attacks.FirstOrDefault(a => a.Type == attackId) ?? attacks[0];
        if (player.Order == "attack") player.Order = "none";
        StartStrike(player, attack, x - player.X, z - player.Z);
    }

    /// <summary>While the weapon is still raised the blow turns after the cursor: it goes where the player points when it is let go.</summary>
    private void Aim(Actor player, double x, double z)
    {
        if (!player.Alive || player.Action != "windup" || player.CastSkillId is not null) return;
        double dx = x - player.X, dz = z - player.Z, length = Math.Sqrt(dx * dx + dz * dz);
        if (length < .05) return;
        player.FacingX = player.AttackFacingX = dx / length; player.FacingZ = player.AttackFacingZ = dz / length;
    }

    /// <summary>One step of the active part: the blade moves on, what it met is hit once.</summary>
    private void SweepBlade(Actor attacker, AttackDefinition attack, double progress)
    {
        meleeAttackers++;
        var now = MeleeTrace.At(attacker.X, attacker.Z, attacker.AttackFacingX, attacker.AttackFacingZ, attack, progress);
        var before = attacker.HasBlade ? attacker.Blade : now;
        attacker.Blade = now; attacker.HasBlade = true;
        var thickness = attack.TraceRadius ?? MeleeTrace.DefaultTraceRadius; var limit = attack.MaxTargets ?? (attack.Type == "thrust" ? 1 : 3);
        if (attacker.HitIds.Count >= limit) return;
        meleeQueries++;
        ActorsNear(attacker.X, attacker.Z, Math.Max(before.Length, now.Length) + ActorRadius + thickness, nearBuffer);
        contactBuffer.Clear();
        foreach (var target in nearBuffer)
        {
            if (target == attacker || !target.Alive || !Hostile(attacker, target) || attacker.HitIds.Contains(target.Id)) continue;
            meleeCandidates++;
            if (MeleeTrace.Sweep(before, now, target.X, target.Z, ActorRadius + thickness) is not { } contact) continue;
            if (!ClearLine(attacker.X, attacker.Z, contact.X, contact.Z)) continue;
            contactBuffer.Add((target, contact.X, contact.Z, Distance(attacker.X, attacker.Z, contact.X, contact.Z)));
        }
        // The nearest are met first; a blade that may hit one stops in the first body.
        contactBuffer.Sort((a, b) => a.Far.CompareTo(b.Far));
        var push = attack.Push ?? MatterLaw.BlowOf(attack.Damage);
        foreach (var (target, cx, cz, _) in contactBuffer)
        {
            if (attacker.HitIds.Count >= limit) break;
            attacker.HitIds.Add(target.Id); meleeHits++;
            Damage(attacker, target, attack.Damage, null, cx, cz);
            var (px, pz) = Distance(attacker, target) > .01 ? Direction(attacker.X, attacker.Z, target.X, target.Z) : (attacker.AttackFacingX, attacker.AttackFacingZ); Shove(target, px, pz, push);
        }
        foreach (var body in BodiesNear(attacker.X, attacker.Z, now.Length).ToList())
        {
            if (attacker.HitIds.Contains(body.Id) || MeleeTrace.Sweep(before, now, body.Shape.X, body.Shape.Z, body.Round + thickness) is null) continue;
            attacker.HitIds.Add(body.Id); var (bx, bz) = Direction(attacker.X, attacker.Z, body.Shape.X, body.Shape.Z); Shove(body, bx, bz, push);
        }
    }
}
