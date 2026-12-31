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
        if (Bony(actor) is not null) return BoneBlows.Of(characters[actor.CharacterId].Attack);
        var weapon = actor.Id == PlayerId ? EquippedWeaponId : FistsOnly(actor) ? null : characters[actor.CharacterId].WeaponItemId;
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
        actor.Attack = attack; actor.HasBlade = false; actor.CastSkillId = null; actor.Held = actor.Heavy = false; actor.StoppedAt = null;
    }

    // ---------- The weight of a blow ----------
    /// <summary>How long a weapon stays in a body it has cut, in a heavy blow, and in a guard or a thing; a fist hardly at all. Seconds.</summary>
    public const double BiteSeconds = .07, BiteHeavySeconds = .13, BiteHardSeconds = .05;
    /// <summary>A heavy blow that lands on one who is raising a weapon throws them off it for this long, seconds.</summary>
    public const double BeatenSeconds = .45;
    /// <summary>Once in a blow, in the first thing it meets: a sweep through three bodies does not stop three times.</summary>
    private void Stick(Actor actor, double seconds)
    {
        if (IsBeast(actor) || actor.StuckIn == actor.ActionId || actor.CastSkillId is { } id && skills[id].Shape == SkillBlow.Lunge) return;
        actor.StuckIn = actor.ActionId; actor.Stuck = seconds;
    }
    /// <summary>True while the weapon is held in what it met: the blow waits. A guard asked for meanwhile does not.</summary>
    private static bool Sticks(Actor actor, double dt)
    {
        if (actor.Stuck <= 0) return false;
        if (actor.Action is not ("active" or "recovery") || actor.GuardQueued) { actor.Stuck = 0; return false; }
        actor.Stuck -= dt; if (actor.Stuck < 1e-9) actor.Stuck = 0; return true;
    }
    /// <summary>A guard throws an ordinary blow back: it goes no further, and its striker has all of the recovery before them.</summary>
    private void ThrowBack(Actor striker, double progress)
    {
        striker.StoppedAt = Math.Clamp(progress, 0, 1); striker.Action = "recovery"; striker.ActionTime = 0; striker.HasBlade = false;
    }

    /// <summary>The hero strikes towards a point with the attack asked for (by id, or by kind: slash, thrust). At peace nothing happens: the weapon is drawn on purpose (Z).</summary>
    private void Strike(Actor player, string? attackId, double x, double z)
    {
        if (!player.Alive) return;
        if (!CombatMode) { Event("info", "Оружие убрано: Z — достать."); return; }
        if (player.Action != "idle" || player.NextBlow > 0) return;
        var attacks = AttacksOf(player);
        var attack = attacks.FirstOrDefault(a => a.Id == attackId) ?? attacks.FirstOrDefault(a => a.Type == attackId) ?? attacks[0];
        if (player.Order == "attack") player.Order = "none";
        if (!HasAmmo(player, attack)) return;
        StartStrike(player, attack, x - player.X, z - player.Z);
    }

    // ---------- Heavy blow ----------
    /// <summary>How long a raised blow gathers its strength after its ordinary windup; how long an NPC shows it is ready before it strikes. Seconds.</summary>
    public const double ChargeSeconds = .45, HeavyWarnSeconds = .15;
    /// <summary>What a heavy blow does more: harm and push.</summary>
    public const double HeavyDamage = 2, HeavyPush = 1.8;
    /// <summary>The share of an armed NPC's blows that are heavy, percent.</summary>
    public const int NpcHeavyPercent = 20;
    /// <summary>The moment of the windup, seconds, from which a blow kept raised is heavy.</summary>
    public static double HeavyAt(AttackDefinition attack) => attack.WindupMs / 1000 + ChargeSeconds;
    /// <summary>Decided once per blow, the same in every replay. Bare hands never.</summary>
    private bool GoesHeavy(Actor actor, Actor target) => characters[actor.CharacterId].WeaponItemId is not null
        && ((uint)(actor.ActionId * 2246822519L) ^ (uint)StableHash(actor.Id)) % 100 < (target.Action == "guard" && target.ActionTime > GuardSeen && GuardCovers(target, actor) ? GuardBreakPercent : NpcHeavyPercent);

    // ---------- Guard: block and parry (one button) ----------
    /// <summary>The first moments of a guard parry: a blow met then is turned aside and its striker is thrown off balance. Seconds.</summary>
    public const double ParryWindow = .2;
    /// <summary>How long a parried striker cannot act; how long a parry that met nothing leaves the guard open. Seconds.</summary>
    public const double StaggerSeconds = .7, FumbleSeconds = .35;
    /// <summary>A guard covers this far either side of where it faces, degrees: a blow from behind or the flank is not stopped.</summary>
    public const double GuardArc = 75;
    /// <summary>What a block takes off a blow from the front: with a shield, with the weapon alone.</summary>
    public const double ShieldBlock = .8, WeaponBlock = .5;

    /// <summary>The guard goes up towards a point. A blow still being raised is called off for it; a swing already moving is not.</summary>
    private void Guard(Actor actor, double x, double z)
    {
        if (!actor.Alive) return;
        if (actor.Id == PlayerId && !CombatMode) { Event("info", "Оружие убрано: Z — достать."); return; }
        // The guard stops the fight on the right button; a blow being raised is called off, a recovery cut (as a step does), a moving swing is
        // finished first and the guard goes up after it.
        if (actor.Order == "attack") actor.Order = "none";
        actor.Pressed = false;
        if (actor.Action == "windup") CancelWindup(actor);
        if (actor.Action == "recovery") { actor.Action = "idle"; actor.ActionTime = 0; actor.Attack = null; actor.CastSkillId = null; }
        if (actor.Action == "active") { actor.GuardQueued = true; actor.GuardX = x; actor.GuardZ = z; return; }
        if (actor.Action != "idle") return;
        actor.Action = "guard"; actor.ActionTime = 0; actor.ActionId = ++serial; actor.GuardLetGo = actor.Parried = false; actor.Attack = null; actor.HasBlade = false; actor.GuardFor = 0;
        Face(actor, x, z);
    }
    /// <summary>The button is let go: a block ends at once; a tap keeps the parry window open to its end.</summary>
    private void LetGoGuard(Actor actor)
    {
        actor.GuardQueued = false;
        if (actor.Action != "guard") return;
        if (actor.ActionTime >= ParryWindow) { actor.Action = "idle"; actor.ActionTime = 0; }
        else actor.GuardLetGo = true;
    }
    /// <summary>Guard, stagger and fumble run on their own clocks. True when the actor was in one of them.</summary>
    private bool AdvanceGuard(Actor actor, double dt)
    {
        switch (actor.Action)
        {
            case "guard":
                actor.ActionTime += dt;
                // A tap that parried nothing leaves the fighter open for a moment: the price of guessing.
                if (actor.GuardLetGo && actor.ActionTime >= ParryWindow) { actor.Action = actor.Parried ? "idle" : "fumble"; actor.ActionTime = 0; }
                else if (actor.GuardFor > 0 && actor.ActionTime >= actor.GuardFor) { actor.Action = "idle"; actor.ActionTime = 0; }
                return true;
            case "stagger" or "fumble":
                actor.ActionTime += dt;
                if (actor.ActionTime >= (actor.Action != "stagger" ? FumbleSeconds : actor.StunFor > 0 ? actor.StunFor : StaggerSeconds)) { actor.Action = "idle"; actor.ActionTime = 0; }
                return true;
        }
        return false;
    }
    private static double GuardMoveFactor(Actor actor) => actor.Action switch { "guard" => .5, "stagger" => 0, "fumble" => .6, _ => 1 };
    private static void Face(Actor actor, double x, double z)
    {
        double dx = x - actor.X, dz = z - actor.Z, length = Math.Sqrt(dx * dx + dz * dz);
        if (length < .05) return;
        actor.FacingX = actor.AttackFacingX = dx / length; actor.FacingZ = actor.AttackFacingZ = dz / length;
    }
    /// <summary>
    /// How a guard meets a blow from <paramref name="attacker"/>: "parry" in its first moments (the player's only), "block" after, null when there is
    /// no guard or the blow comes from outside it.
    /// </summary>
    private string? GuardAgainst(Actor target, Actor attacker)
    {
        if (target.Action != "guard") return null;
        var (dx, dz) = Distance(target, attacker) > .01 ? Direction(target.X, target.Z, attacker.X, attacker.Z) : (target.AttackFacingX, target.AttackFacingZ);
        return GuardFrom(target, dx, dz);
    }
    /// <summary>The same for a blow coming from the side dx, dz points to.</summary>
    private static string? GuardFrom(Actor target, double dx, double dz)
    {
        if (target.Action != "guard") return null;
        if (dx * target.AttackFacingX + dz * target.AttackFacingZ < Math.Cos(GuardArc * Math.PI / 180)) return null;
        return target.Id == PlayerId && target.ActionTime <= ParryWindow ? "parry" : "block";
    }
    private bool HasShield(Actor actor) => actor.Id == PlayerId ? EquippedOffHandId is { } off && items.TryGetValue(off, out var item) && item.Kind != "weapon" : WornBy(actor, EquipmentSlots.OffHand) is { } held && held.Kind != "weapon";
    private double BlockShare(Actor actor) => HasShield(actor) ? TheEnd.Runtime.Library.SmithGoods.ShieldOf(actor.Id == PlayerId ? items.GetValueOrDefault(EquippedOffHandId!) : WornBy(actor, EquipmentSlots.OffHand)) : TheEnd.Runtime.Library.SmithGoods.BlockOf(Held(actor.Id == PlayerId ? EquippedWeaponId : characters[actor.CharacterId].WeaponItemId));
    /// <summary>The parried striker is thrown off balance: its blow ends and it cannot act for a moment.</summary>
    private static void Stagger(Actor actor)
    {
        actor.Action = "stagger"; actor.ActionTime = actor.StunFor = 0; actor.Attack = null; actor.HasBlade = false; actor.Held = actor.Heavy = false; actor.CastSkillId = null; actor.Down = false;
    }
    /// <summary>An armed NPC sometimes raises its guard against a blow it sees coming: decided once per blow, the same in every replay.</summary>
    private bool MaybeBlock(Actor actor, CharacterDefinition character, Actor target)
    {
        if (actor.Action != "idle" || character.WeaponItemId is null || target.Action != "windup" || target.Attack is not { } blow || target.CastSkillId is not null) return false;
        if (IsShot(blow) || Shoots(actor)) return false; // A blade does not stop an arrow, and a bow is no guard.
        if (Distance(actor, target) > blow.Reach + ActorRadius + .3) return false;
        var roll = (uint)(target.ActionId * 2654435761L) ^ (uint)StableHash(actor.Id);
        if (roll % 100 >= NpcBlockPercent) return false;
        Guard(actor, target.X, target.Z); actor.GuardFor = .6;
        return true;
    }
    /// <summary>The share of blows an armed NPC tries to block, percent.</summary>
    public const int NpcBlockPercent = 35;
    private static int StableHash(string text) { unchecked { var h = (int)2166136261; foreach (var c in text) h = (h ^ c) * 16777619; return h; } }

    /// <summary>While the weapon is still raised the blow turns after the cursor: it goes where the player points when it is let go.</summary>
    private void Aim(Actor player, double x, double z)
    {
        if (player is { Alive: true, Action: "windup", CastSkillId: { } prepared } && skills[prepared].Shape == Leap) { player.CastX = x; player.CastZ = z; return; }
        if (!player.Alive || player.Action is not ("windup" or "guard") || player.CastSkillId is not null && !Lunges(player) && !Slams(player)) return;
        double dx = x - player.X, dz = z - player.Z, length = Math.Sqrt(dx * dx + dz * dz);
        if (length < .05) return;
        player.FacingX = player.AttackFacingX = dx / length; player.FacingZ = player.AttackFacingZ = dz / length;
    }

    /// <summary>A long thing is met by its nearest side, not by its middle.</summary>
    private static bool Meets(MeleeTrace.Blade before, MeleeTrace.Blade now, Body body, Actor attacker, double thickness)
    {
        if (MeleeTrace.Sweep(before, now, body.Shape.X, body.Shape.Z, body.Round + thickness) is not null) return true;
        if (body.Rule is null || body.Shape.Shape == "circle") return false;
        var (x, z) = Nearest(body, attacker.X, attacker.Z); return MeleeTrace.Sweep(before, now, x, z, .15 + thickness) is not null;
    }
    /// <summary>One step of the active part: the blade moves on, what it met is hit once.</summary>
    private void SweepBlade(Actor attacker, AttackDefinition attack, double progress, SkillDefinition? skill = null)
    {
        meleeAttackers++;
        var now = MeleeTrace.At(attacker.X, attacker.Z, attacker.AttackFacingX, attacker.AttackFacingZ, attack, progress);
        var before = attacker.HasBlade ? attacker.Blade : now;
        attacker.Blade = now; attacker.HasBlade = true;
        var thickness = attack.TraceRadius ?? MeleeTrace.DefaultTraceRadius; var limit = attack.MaxTargets ?? (attack.Type == "thrust" ? 1 : 3);
        if (attacker.HitIds.Count >= limit) return;
        meleeQueries++;
        ActorsNear(attacker.X, attacker.Z, Math.Max(before.Length, now.Length) + ActorRadius * Beasts.MostGirth + thickness, nearBuffer);
        contactBuffer.Clear();
        foreach (var target in nearBuffer)
        {
            if (target == attacker || !target.Alive || !Harms(attacker, target) || !SameFloor(attacker, target) || attacker.HitIds.Contains(target.Id)) continue;
            meleeCandidates++;
            if (MeleeTrace.Sweep(before, now, target.X, target.Z, BodyRadius(target) + thickness) is not { } contact) continue;
            if (!ClearLine(attacker.X, attacker.Z, contact.X, contact.Z, attacker.Up, target.Up)) continue;
            contactBuffer.Add((target, contact.X, contact.Z, Distance(attacker.X, attacker.Z, contact.X, contact.Z)));
        }
        // The nearest are met first; a blade that may hit one stops in the first body.
        contactBuffer.Sort((a, b) => a.Far.CompareTo(b.Far));
        var heavy = attacker.Heavy && skill is null; // In a skill the mark means its second blow, not a raised one.
        var whole = attack.Damage * BlowPower(attacker, attack) * (heavy ? HeavyDamage : 1) + (skill is null ? 0 : SkillDamage(attacker, skill)); var push = (attack.Push ?? MatterLaw.BlowOf(attack.Damage)) * (heavy ? HeavyPush : 1);
        foreach (var (target, cx, cz, _) in contactBuffer)
        {
            var far = Distance(attacker, target); var tip = skill is not null && SkillBlow.ByTip(skill, far, now.Length);
            var damage = whole * (skill is null ? 1 : SkillBlow.Share(skill, far, now.Length)); var called = skill is null ? null : tip ? skill.Name + ", остриём" : skill.Name;
            if (attacker.HitIds.Count >= limit) break;
            attacker.HitIds.Add(target.Id); meleeHits++;
            var (px, pz) = Distance(attacker, target) > .01 ? Direction(attacker.X, attacker.Z, target.X, target.Z) : (attacker.AttackFacingX, attacker.AttackFacingZ);
            switch (GuardAgainst(target, attacker))
            {
                case "parry":
                    // Turned aside: no harm, the blow ends here and its striker is open.
                    target.Parried = true;
                    log.Add(new() { Tick = Tick, Kind = "parry", Text = target.Id == PlayerId ? $"Вы парируете: {Name(attacker)} открыт." : $"{Name(target)} парирует удар.", X = target.X, Z = target.Z - target.Up, ContactX = cx, ContactZ = cz - target.Up, SourceId = attacker.Id, TargetId = target.Id }); TrimLog();
                    Stagger(attacker);
                    return;
                case "block" when heavy:
                    // The guard is beaten aside: it still took its share of the harm, but its holder is open now.
                    log.Add(new() { Tick = Tick, Kind = "break", Text = target.Id == PlayerId ? "Ваш блок пробит!" : $"Блок пробит: {Name(target)} открыт.", X = target.X, Z = target.Z - target.Up, ContactX = cx, ContactZ = cz - target.Up, SourceId = attacker.Id, TargetId = target.Id }); TrimLog();
                    var share = BlockShare(target); Stagger(target); target.GuardQueued = false;
                    Damage(attacker, target, damage * (1 - share), called, cx, cz); ShoveByBlow(target, px, pz, push * .6);
                    Stick(attacker, BiteHeavySeconds); if (attack.Type == "thrust") return;
                    continue;
                case "block":
                    log.Add(new() { Tick = Tick, Kind = "block", Text = target.Id == PlayerId ? "Вы блокируете." : $"{Name(target)} блокирует.", X = target.X, Z = target.Z - target.Up, ContactX = cx, ContactZ = cz - target.Up, SourceId = attacker.Id, TargetId = target.Id }); TrimLog();
                    Damage(attacker, target, damage * (1 - BlockShare(target)), called, cx, cz); ShoveByBlow(target, px, pz, push * .3);
                    Stick(attacker, BiteHardSeconds); if (skill is null) { ThrowBack(attacker, progress); return; }
                    continue;
            }
            var raising = heavy && target.Action == "windup" && !IsBeast(target);
            Damage(attacker, target, damage, called, cx, cz, heavy || tip); Stick(attacker, heavy ? BiteHeavySeconds : BiteSeconds);
            if (raising && target.Alive) { Stagger(target); target.StunFor = BeatenSeconds; }
            ShoveByBlow(target, px, pz, push);
        }
        foreach (var body in BodiesNear(attacker.X, attacker.Z, now.Length).ToList())
        {
            if (attacker.HitIds.Contains(body.Id) || !Meets(before, now, body, attacker, thickness)) continue;
            attacker.HitIds.Add(body.Id); var (bx, bz) = Direction(attacker.X, attacker.Z, body.Shape.X, body.Shape.Z); Shove(body, bx, bz, push); Stick(attacker, BiteHardSeconds);
            if (attacker.Id == PlayerId) HarmThing(body, whole * (skill is null ? 1 : SkillBlow.Share(skill, Distance(attacker.X, attacker.Z, body.Shape.X, body.Shape.Z), now.Length)));
        }
    }
}
