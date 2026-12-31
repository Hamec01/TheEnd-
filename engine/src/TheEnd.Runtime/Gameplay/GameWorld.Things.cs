using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// Things under the hero's hands: looked at, sat on, read, lifted over the head, thrown and broken to pieces. What lay inside falls out in a pouch.
/// Breaking gives no experience; what the guards say to it is in GameWorld.Law.
/// </summary>
public sealed partial class GameWorld
{
    /// <summary>From how far a thing is used, metres from its side.</summary>
    public const double ThingReach = 1;
    /// <summary>A throw: how long the hero gathers strength for the farthest one, how far it goes at once and at full strength, metres.</summary>
    public const double ThrowGathers = 1.1, ThrowNear = 2.4, ThrowFar = 7;
    /// <summary>The pace of one who carries a thing.</summary>
    public const double CarryPace = .6;
    private CarryState? carrying; private SeatState? sitting; private string? boardId;

    private Body? ThingOf(string? id) => id is not null && bodies.TryGetValue(id, out var body) && body.Rule is not null && !body.Broken ? body : null;
    private static (double X, double Z) Nearest(Body body, double x, double z)
    {
        var o = body.Shape;
        if (o.Shape == "circle") { var (dx, dz) = Direction(o.X, o.Z, x, z); var far = Math.Min(o.Radius, Distance(o.X, o.Z, x, z)); return (o.X + dx * far, o.Z + dz * far); }
        double lx = Math.Clamp((x - o.X) * o.Cos + (z - o.Z) * o.Sin, -o.HalfWidth, o.HalfWidth), lz = Math.Clamp(-(x - o.X) * o.Sin + (z - o.Z) * o.Cos, -o.HalfDepth, o.HalfDepth);
        return (o.X + lx * o.Cos - lz * o.Sin, o.Z + lx * o.Sin + lz * o.Cos);
    }
    private static double Gap(Body body, double x, double z) { var (nx, nz) = Nearest(body, x, z); return Distance(x, z, nx, nz); }
    private long HeroStat(string stat) => HeroRules.Value(SpentPoints, null, stat);
    /// <summary>How hard the hero pushes against a grown strong person: strength and constitution together. An ordinary one does not move a bench.</summary>
    private double PushMight => (HeroStat(HeroRules.Strength) + HeroStat(HeroRules.Constitution)) * .04;
    /// <summary>Strength and constitution together it takes to move a thing; null when nobody moves it.</summary>
    private static long? PushNeeds(Body body) => body.Rooted ? null : (long)Math.Floor(MatterLaw.Hold(body.Mass, body.Grip) / MatterLaw.ManPush / .04) + 1;

    // ---------- Orders ----------
    /// <summary>Everything the hands or the legs are needed for is refused with a barrel over the head.</summary>
    private bool HandsBusy(string type) => carrying is not null && type is "strike" or "charge" or "cast" or "guard" or "attack" or "toggleCombat" or "jump" or "liftThing" or "smashThing" or "sitThing" or "sleepThing" or "drinkThing" or "takeItem" or "takeAll" or "takeStock";
    private static bool NeedsLegs(string type) => type is "moveTo" or "strike" or "charge" or "cast" or "guard" or "attack" or "jump" or "dodge" or "approach" or "interact" or "openDoor" or "knockDoor" or "leaveRoom" or "takeItem" or "takeAll" or "stop"
        or "lookThing" or "sitThing" or "drinkThing" or "sleepThing" or "readThing" or "liftThing" or "smashThing" or "takeStock";
    private void OrderThing(Actor hero, string order, string? id, bool held = false)
    {
        if (!hero.Alive) return;
        if (ThingOf(id) is not { } body || order == "sit" && !body.Rule!.Seat || order == "read" && !body.Rule!.Board || order == "lift" && body.Rule!.Strength == 0 || order == Drinks && !body.Rule!.Water || order == "smash" && body.Rule!.Health <= 0) { Event("error", "С этим ничего не сделать."); return; }
        if (order == "sleep" && !body.Rule!.Bed) { Event("error", "На этом не спят."); return; }
        if (order == "smash" && !CombatMode) { Event("info", "Оружие убрано: Z — достать."); return; }
        if (order == "lift" && HeroStat(HeroRules.Strength) < body.Rule!.Strength) { Say($"Не поднять: нужна сила {body.Rule.Strength}, а у вас {HeroStat(HeroRules.Strength)}."); return; }
        if (order == Drinks && HadEnough()) { SayEnough(); return; }
        StopDrinking(hero); CancelWindup(hero); if (hero.Action == "recovery" && order != "smash") { hero.Action = "idle"; hero.ActionTime = 0; hero.Attack = null; hero.CastSkillId = null; }
        hero.Order = order; hero.OrderTargetId = id; hero.Pressed = held;
    }
    /// <summary>A word over the hero's head.</summary>
    private void Say(string text) => Event("look", text);
    private void ThingOrders(Actor hero, double dt)
    {
        if (ThingOf(hero.OrderTargetId) is not { State: BodyState.Stands } body) { hero.Order = "none"; hero.Pressed = false; return; }
        var gap = Gap(body, hero.X, hero.Z);
        if (hero.Order == "smash")
        {
            var gathering = hero.Held && hero.Action == "windup"; var (tx, tz) = Nearest(body, hero.X, hero.Z); if (Distance(hero.X, hero.Z, tx, tz) < .05) (tx, tz) = (body.Shape.X, body.Shape.Z);
            if (gap > Math.Min(Reach(hero) * .85, 6)) { if (hero.Action == "idle" && !GoTo(hero, body.Shape.X, body.Shape.Z, dt)) { hero.Order = "none"; Event("error", "Не подойти: путь перекрыт."); } }
            else if (hero.Action == "idle")
            {
                if (!HasAmmo(hero, AttacksOf(hero)[0])) { hero.Order = "none"; return; }
                if (hero.NextBlow > 0) return;
                StartStrike(hero, AttacksOf(hero)[0], tx - hero.X, tz - hero.Z); hero.Held = hero.Pressed;
            }
            if (gathering) Face(hero, tx, tz);
            return;
        }
        if (gap > ThingReach) { if (hero.Action == "idle" && !GoTo(hero, body.Shape.X, body.Shape.Z, dt) && gap > InteractDistance) { hero.Order = "none"; Event("error", "Не подойти: путь перекрыт."); return; } else if (hero.Moving || hero.Action != "idle") return; }
        if (hero.Order == Drinks) { Drink(hero, body, dt); return; }
        var order = hero.Order; hero.Order = "none"; Face(hero, body.Shape.X, body.Shape.Z);
        switch (order)
        {
            case "look": if (body.Rule!.Hollow && Inside(body).Count > 0) OpenThing(body); else Say(Told(body)); QuestEvent("inspect", body.Id); break;
            case "read": boardId = body.Id; QuestEvent("inspect", body.Id); break;
            case "sleep": LieDown(hero, body); break;
            case "sit": CombatMode = false; sitting = new() { Id = body.Id, BackX = hero.X, BackZ = hero.Z }; (hero.X, hero.Z) = (body.Shape.X, body.Shape.Z); (hero.FacingX, hero.FacingZ) = (hero.FacingX < 0 ? -1 : 1, 0); break;
            case "lift":
                CombatMode = false; carrying = new() { Id = body.Id }; bodyCells[body.Cell].Remove(body); body.State = BodyState.Carried; body.Lifted = true; body.VX = body.VZ = 0; break;
        }
    }
    private string Told(Body body)
    {
        var rule = body.Rule!; var words = body.Harm <= 0 ? "целая вещь" : body.Harm < rule.Health / 2 ? "потрескалась" : "еле держится";
        var told = $"{body.Name}: {words}, около {body.Mass:0} кг.";
        if (rule.Told is { } own) return body.Harm > 0 ? $"{body.Name}: {words}." : own;
        if (rule.Water) told += " Вода чистая, можно попить."; if (rule.Hollow) told += Inside(body).Count > 0 ? " Внутри что-то есть." : " Внутри пусто.";
        if (rule.Strength > 0) told += $" Поднять — сила {rule.Strength}.";
        return told + (PushNeeds(body) is { } might ? $" Сдвинуть — сила и телосложение вместе {might} (у вас {HeroStat(HeroRules.Strength) + HeroStat(HeroRules.Constitution)})." : " С места не сдвинуть.");
    }
    private List<PouchItem> Inside(Body body) => body.Emptied ? [] : placements.TryGetValue(body.Id, out var p) && p.Components.Contents is { } inside ? inside.Items : [];
    // ---------- What lies inside ----------
    public const string ThingTalk = "thing"; private const string TakeInside = "take", LeaveInside = "leave"; private string? openThingId;
    private void OpenThing(Body body)
    {
        openThingId = body.Id; talkNear = false; var inside = Inside(body).Where(i => items.ContainsKey(i.ItemId)).Select(i => i.Quantity > 1 ? $"{items[i.ItemId].Name} ×{i.Quantity}" : items[i.ItemId].Name);
        var owned = OwnerInside(body) is not null;
        activeDialogue = new() { DialogueId = ThingTalk, NodeId = "inside", NpcId = "narrator", SpeakerName = body.Name, Text = "Внутри: " + string.Join(", ", inside) + "." + (owned ? " Это чужое." : ""),
            Choices = [new() { Id = TakeInside, Text = owned ? "Забрать (кража)" : "Взять", Available = true }, new() { Id = LeaveInside, Text = "Оставить", Available = true }] };
    }
    /// <summary>The house whose people the things in this room belong to; null when nobody lives there.</summary>
    private string? OwnerInside(Body body) => RoomOfThing(body.Shape.X, body.Shape.Z) is { } room && DoorsById.Values.FirstOrDefault(d => d.RoomId == room.Id) is { } door
        ? npcStates.Values.Any(s => s.Alive && Owns(s, door.PlacementId)) ? door.PlacementId
            // Where the story houses people they own what stands there while they live in it.
            : actors.FirstOrDefault(a => a.Alive && a.Id != PlayerId && a.Team != "hostile" && !IsBeast(a) && LivesIn(a, room) && npcStates.ContainsKey(a.Id) && (!Homes.TryGetValue(a.Id, out var places) || PlaceNow(places) is not null))?.Id : null;
    private void AnswerThing(string choice)
    {
        activeDialogue = null; if (choice != TakeInside || ThingOf(openThingId) is not { } body || Gap(body, Player.X, Player.Z) > InteractDistance) return;
        var owner = OwnerInside(body); var inside = Inside(body); body.Emptied = true;
        foreach (var thing in inside)
        {
            if (!items.TryGetValue(thing.ItemId, out var item)) continue; var stack = Make(item, thing.Quantity); if (owner is not null) stack = stack with { StolenFrom = owner };
            var taken = TakeIn(stack, owner is null ? "Взято" : "Украдено"); if (taken < thing.Quantity) { Lay(stack with { Quantity = thing.Quantity - taken }, Player.X, Player.Z); Event("info", "Всё не унести: остальное лежит рядом."); }
            if (owner is not null && taken > 0) Accuse(owner, item.Id, taken);
        }
    }
    private void TakeNote(string? questId)
    {
        if (boardId is null || questId is null || !placements.TryGetValue(boardId, out var p) || p.Components.Board?.Notes.Any(n => n.QuestId == questId) != true) return;
        if (FindQuestDefinition(questId) is not { } quest || quests.TryGetValue(questId, out var known) && known.Status is not ("offered" or "available") && !CanStart(quest) || !CanStart(quest)) { Event("error", "За это уже не взяться."); return; }
        StartQuest(quest, p.Placement.Name ?? "Доска объявлений");
    }

    // ---------- Sitting ----------
    private void StandUp()
    {
        if (sitting is not { } seat) return;
        sitting = null; var hero = Player; if (Distance(hero.X, hero.Z, seat.BackX, seat.BackZ) < 6) (hero.X, hero.Z) = (seat.BackX, seat.BackZ);
    }

    // ---------- Carrying and throwing ----------
    private void PutDown()
    {
        if (carrying is not { } load || !bodies.TryGetValue(load.Id, out var body)) return;
        var hero = Player; var far = body.Reach + ActorRadius + .12;
        for (var i = 0; i < 12; i++)
        {
            var (sin, cos) = Math.SinCos((i + 1) / 2 * (i % 2 == 0 ? 1 : -1) * Math.PI / 6); double x = hero.X + (hero.FacingX * cos - hero.FacingZ * sin) * far, z = hero.Z + (hero.FacingX * sin + hero.FacingZ * cos) * far;
            body.Shape = body.Shape with { X = hero.X, Z = hero.Z }; if (!Fits(body, x, z, PlayerId, out _)) continue;
            body.State = BodyState.Stands; body.Shape = body.Shape with { X = x, Z = z }; body.Cell = CellAt(x, z); Put(body); carrying = null; return;
        }
        Event("error", "Здесь не поставить: мало места.");
    }
    /// <summary>How far the thing in the hands would fly now.</summary>
    public static double ThrowRange(double charge, double spare) => (ThrowNear + (ThrowFar - ThrowNear) * Math.Clamp(charge / ThrowGathers, 0, 1)) * Math.Clamp(spare, .8, 1.5);
    /// <summary>The hero's strength against what the thing in their hands asks for.</summary>
    public double ThrowSpare => carrying is { } load && bodies.TryGetValue(load.Id, out var body) && body.Rule is { Strength: > 0 } rule ? SpareOf(HeroStat(HeroRules.Strength), rule.Strength) : 1;
    public static double SpareOf(long strength, int needed) => .6 + .4 * strength / Math.Max(1, needed);
    private void Throw(double x, double z)
    {
        if (carrying is not { } load || !bodies.TryGetValue(load.Id, out var body)) return;
        var hero = Player; var (dx, dz) = Distance(hero.X, hero.Z, x, z) < .05 ? (hero.FacingX, hero.FacingZ) : Direction(hero.X, hero.Z, x, z);
        var charge = load.Charge ?? 0; var far = ThrowRange(charge, ThrowSpare); var (tx, tz) = KeepIn(hero.X, hero.Z, hero.X + dx * far, hero.Z + dz * far);
        hero.FacingX = dx; hero.FacingZ = dz; hero.Order = "none"; carrying = null; body.State = BodyState.Flies; body.Shape = body.Shape with { X = hero.X, Z = hero.Z };
        body.Flight = new() { FromX = hero.X, FromZ = hero.Z, ToX = tx, ToZ = tz, Time = 0, Seconds = .32 + .06 * Distance(hero.X, hero.Z, tx, tz), Power = Math.Clamp(charge / ThrowGathers, 0, 1) }; flying.Add(body);
    }
    private readonly List<Body> flying = [];
    private void UpdateHands(double dt)
    {
        var hero = Player;
        if (carrying is { } load)
        {
            if (!hero.Alive || hero.ArenaRunId is not null || !bodies.TryGetValue(load.Id, out var held)) { DropLoad(); }
            else { held.Shape = held.Shape with { X = hero.X, Z = hero.Z }; if (load.Charge is { } gathered) carrying = load with { Charge = Math.Min(ThrowGathers, gathered + dt) }; }
        }
        if (sitting is { } seat && (!hero.Alive || ThingOf(seat.Id) is not { State: BodyState.Stands } bench || Distance(hero.X, hero.Z, bench.Shape.X, bench.Shape.Z) > .3)) StandUp();
        if (boardId is not null && (ThingOf(boardId) is not { } board || Gap(board, hero.X, hero.Z) > ShopReach)) boardId = null;
        for (var i = flying.Count - 1; i >= 0; i--) { var body = flying[i]; if (Fly(body, dt)) flying.Remove(body); }
    }
    /// <summary>It falls out of the hands where the hero stood; without a place there it goes to pieces.</summary>
    private void DropLoad()
    {
        if (carrying is not { } load || !bodies.TryGetValue(load.Id, out var body)) { carrying = null; return; }
        PutDown(); if (carrying is null) return;
        carrying = null; Break(body);
    }
    /// <summary>The next part of the flight. True when it is over: wherever it comes down it breaks.</summary>
    private bool Fly(Body body, double dt)
    {
        var flight = body.Flight!; var time = flight.Time + dt; var share = Math.Clamp(time / flight.Seconds, 0, 1);
        double x = flight.FromX + (flight.ToX - flight.FromX) * share, z = flight.FromZ + (flight.ToZ - flight.FromZ) * share; var hero = Player;
        Actor? met = null; if (share > .12) { ActorsNear(x, z, ActorRadius * Beasts.MostGirth + .4, nearBuffer); met = nearBuffer.Where(a => a.Id != PlayerId && a.Alive && Distance(a.X, a.Z, x, z) < BodyRadius(a) + .35).MinBy(a => Distance(a.X, a.Z, x, z)); }
        var wall = met is null && (MountainAt(x, z) || ObstaclesNear(x, z, .15).Any(o => !o.Low && Inside(o, x, z, .15)));
        if (!wall) body.Shape = body.Shape with { X = x, Z = z };
        body.Flight = flight with { Time = time }; if (met is null && !wall && share < 1) return false;
        body.Flight = null;
        if (met is not null)
        {
            var (dx, dz) = Direction(flight.FromX, flight.FromZ, flight.ToX, flight.ToZ);
            Damage(hero, met, (6 + body.Mass * .16) * (.6 + .8 * flight.Power), body.Name, x, z, heavy: flight.Power > .8, blunt: true); Shove(met, dx, dz, body.Mass * (2 + 3 * flight.Power));
            if (met.Alive && flight.Power > .5) { Stagger(met); met.StunFor = .9; }
        }
        else if (ObstaclesNear(x, z, .3).FirstOrDefault(o => Inside(o, x, z, .3) && o.PlacementId != body.Id) is { } struck && ThingOf(struck.PlacementId) is { State: BodyState.Stands } other) HarmThing(other, 12 + 20 * flight.Power);
        if (wall)
        {
            // It bounces off the wall: what falls out lies where one can come to it.
            var (backX, backZ) = Direction(flight.ToX, flight.ToZ, flight.FromX, flight.FromZ); var far = Math.Min(.6, Distance(body.Shape.X, body.Shape.Z, flight.FromX, flight.FromZ)); body.Shape = body.Shape with { X = body.Shape.X + backX * far, Z = body.Shape.Z + backZ * far };
        }
        Break(body); return true;
    }

    // ---------- Breaking ----------
    /// <summary>The hero's blow on a thing. What cannot be broken only takes the push.</summary>
    private void HarmThing(Body body, double damage)
    {
        if (body.Rule is not { Health: > 0 } || body.State != BodyState.Stands || damage <= 0) return;
        if (body.Harm + damage >= body.Rule.Health) { Break(body); return; }
        body.Harm += damage; body.Age = body.Mended = 0;
        log.Add(new() { Tick = Tick, Kind = "crack", Text = "", X = body.Shape.X, Z = body.Shape.Z, TargetId = body.Id }); TrimLog(); Heard(body.Shape.X, body.Shape.Z); Offend(Priced(body, damage)); HostSeesHarm(body, broken: false);
    }
    /// <summary>The part of a thing's price for this much harm: all the blows on it together cost no more than the thing.</summary>
    private static long Priced(Body body, double harm) => (long)Math.Round(body.Rule!.Fine * Math.Max(0, harm) / body.Rule.Health);
    /// <summary>The room a thing belongs to. One against the wall has the middle of its base in the wall itself, a hand's breadth outside the room.</summary>
    private RoomDefinition? RoomOfThing(double x, double z) => RoomAt(x, z) ?? (x < 0 ? project.Rooms.FirstOrDefault(r => x > r.X - InWall && x < r.X + r.Width + InWall && z > r.Z - InWall && z < r.Z + r.Depth + InWall) : null);
    private const double InWall = 1;
    /// <summary>Where the things out of a broken one land: before its pieces, inside the room, on the free ground nearest to the hero, so that they are seen and can be taken.</summary>
    private (double X, double Z) SpillsAt(Body body)
    {
        double x = body.Shape.X, z = body.Shape.Z + (body.Shape.Shape == "circle" ? body.Shape.Radius : body.Shape.HalfDepth) + .05;
        if (RoomOfThing(body.Shape.X, body.Shape.Z) is { } room) (x, z) = (Math.Clamp(x, room.X + FromWall, room.X + room.Width - FromWall), Math.Clamp(z, room.Z + FromWall, room.Z + room.Depth - FromWall / 2));
        if (CanStand(x, z)) return (x, z);
        for (var far = .3; far <= 2.4; far += .3)
        {
            (double X, double Z)? best = null;
            for (var i = 0; i < 12; i++)
            {
                var (sin, cos) = Math.SinCos(i * Math.PI / 6); double px = x + cos * far, pz = z + sin * far;
                if (CanStand(px, pz) && (best is not { } b || Distance(px, pz, Player.X, Player.Z) < Distance(b.X, b.Z, Player.X, Player.Z))) best = (px, pz);
            }
            if (best is { } found) return found;
        }
        return (x, z);
    }
    private void Break(Body body)
    {
        if (body.State == BodyState.Stands) bodyCells[body.Cell].Remove(body);
        body.State = BodyState.Broken; body.VX = body.VZ = 0; awake.Remove(body); body.Awake = false;
        log.Add(new() { Tick = Tick, Kind = "smash", Text = body.Rule!.Wood ? $"{body.Name}: в щепки!" : $"{body.Name}: вдребезги!", X = body.Shape.X, Z = body.Shape.Z, TargetId = body.Id }); TrimLog();
        if (Inside(body) is { Count: > 0 } inside) { var (x, z) = SpillsAt(body); foreach (var thing in inside) if (items.TryGetValue(thing.ItemId, out var item)) Lay(Make(item, thing.Quantity), x, z); }
        body.Emptied = Inside(body).Count > 0 || body.Emptied; body.Age = body.Mended = 0;
        QuestEvent("destroy", body.Id); Heard(body.Shape.X, body.Shape.Z); Offend(Priced(body, body.Rule.Health - body.Harm)); HostSeesHarm(body, broken: true);
    }

    private void RestoreThings(GameWorldState state)
    {
        carrying = state.Carrying is { } load && bodies.TryGetValue(load.Id, out var held) && held.State == BodyState.Carried ? load : null;
        foreach (var lost in bodies.Values.Where(b => b.State == BodyState.Carried && b.Id != carrying?.Id).ToList()) { lost.State = BodyState.Stands; lost.Cell = CellAt(lost.Shape.X, lost.Shape.Z); Put(lost); }
        sitting = state.Sitting is { } seat && ThingOf(seat.Id) is not null ? seat : null; boardId = ThingOf(state.BoardId)?.Id;
    }
}
