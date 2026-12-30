using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// Stealing and what comes of it. Who sees the thief does what their character tells them: asks for the thing back, and is refused at the thief's own
/// risk; runs to a guard; tells everyone they meet; or says nothing. A guard who knows asks for a fine or for custody. What nobody has seen is missed
/// later and looked for, and a trader wonders where the goods come from. News lives where it was heard: another town knows nothing of one theft, but
/// the fame of one who steals all the time comes there by itself, day after day.
/// </summary>
public sealed partial class GameWorld
{
    public const string TheftTalk = "theft";
    public const string Hidden = "hidden", Missed = "missed", Asks = "asks", Fights = "fights", Reports = "reports", Tells = "tells", KnownTheft = "known", Settled = "settled";
    /// <summary>How long one looks for the thief, for a guard, and tells everybody, seconds.</summary>
    private const double AsksFor = 25, ReportsFor = 90, TellsFor = 180;
    /// <summary>How near one speaks to another about it, metres; how much quicker than a walk one goes with such news.</summary>
    private const double SpeaksNear = 2.2, Hurries = 1.45;
    /// <summary>A brawl is over when one of them has less than this share of health.</summary>
    public const double GivesUpBelow = .3;
    /// <summary>Thefts are forgotten after so many days; from so many known ones the fame goes on to other places, so many kilometres a day.</summary>
    public const int TheftsForgotten = 30, FameFrom = 3; public const double FameTravels = 3;
    private const string TheftJob = "thief";
    private readonly List<TheftCase> thefts = [];

    private TheftCase? CaseOf(Actor actor) => thefts.Count == 0 ? null : thefts.Find(t => t.AccuserId == actor.Id && t.Stage is Asks or Fights or Reports or Tells);
    private void Put(TheftCase now) { var at = thefts.FindIndex(t => t.Id == now.Id); if (at >= 0) thefts[at] = now; else thefts.Add(now); while (thefts.Count > 200) thefts.RemoveAt(0); }
    private bool Quarrels(Actor actor) => actor.Team == "hostile" && CaseOf(actor) is { Stage: Fights };
    private static long FineOf(TheftCase theft) => 10 + theft.Value * 3;
    private long StolenFrom(string yard, string item) => bag.Where(s => s.StolenFrom == yard && s.ItemId == item).Sum(s => s.Quantity);

    // ---------- The theft ----------
    private void Steal(YardStack heap, long count)
    {
        var stack = Make(items[heap.Id], count) with { StolenFrom = heap.Owner }; var taken = TakeIn(stack, "Украдено"); if (taken == 0) { Event("error", $"Не унести: {Told(stack)} ({WhyNot(stack)})."); return; }
        var home = Household(heap.Owner!).Select(s => s.SettlementId).FirstOrDefault() ?? "nowhere"; TakeFrom(heap.Owner!, heap.Id, taken, stolen: true); Accuse(heap.Owner!, heap.Id, taken, home);
        // Someone asleep behind the wall may wake.
        if (Player.X < 0 && actors.Find(a => a.Alive && Indoors(a) && npcStates.TryGetValue(a.Id, out var s) && s.HomePlacementId == heap.Owner) is { } sleeper && Dice(92) < (Sneaking ? .1 : .35)) Enters(sleeper, heap.Owner!);
    }
    /// <summary>What was taken is known to whoever has seen it.</summary>
    private void Accuse(string owner, string item, long taken, string? home = null)
    {
        home ??= npcStates.Values.Where(s => s.Alive && Owns(s, owner)).Select(s => s.SettlementId).FirstOrDefault() ?? "nowhere"; var worth = Math.Max(1, items[item].Price) * taken;
        var open = thefts.FindLastIndex(t => t.Owner == owner && t.ItemId == item && t.Stage != Settled && Clock - t.At < 2 * TicksPerHour);
        var theft = open >= 0 ? thefts[open] with { Quantity = thefts[open].Quantity + taken, Value = thefts[open].Value + worth, At = Clock }
            : new TheftCase { Id = $"theft_{++serial}", Owner = owner, SettlementId = home, ItemId = item, Quantity = taken, Value = worth, At = Clock, Stage = Hidden, Left = 0 };
        Put(theft);
        var seen = actors.Where(a => a.Id != PlayerId && a.Alive && a.Team != "hostile" && !IsBeast(a) && !Indoors(a) && a.Fright <= 0 && Witnesses(a)).OrderBy(a => Distance(a, Player)).ToList(); if (seen.Count == 0) return;
        foreach (var one in seen) Convince(one, theft, saw: true);
        Put(theft = theft with { Proven = true, Stage = theft.Stage is Hidden or Missed ? KnownTheft : theft.Stage });
        if (seen.Find(IsGuard) is { } guard) { Summon(guard, theft); return; }
        if (theft.Stage != KnownTheft) return; // Somebody is at it already.
        // The owner speaks for themself, else whoever is nearest. One at a time: a crowd round one sheaf would be a comedy.
        var who = seen.FirstOrDefault(a => npcStates.TryGetValue(a.Id, out var s) && Owns(s, theft.Owner) && CaseOf(a) is null) ?? seen.Find(a => npcStates.ContainsKey(a.Id) && CaseOf(a) is null); if (who is not null) React(who, theft);
    }
    /// <summary>One knows for certain now that the hero is a thief.</summary>
    private void Convince(Actor one, TheftCase theft, bool saw)
    {
        if ((ResolveNpcState(one.Id) ?? ResolveNpcState(one.CharacterId)) is not { } who || !saw && Knows(who.NpcId, "hero_stole")) return; var own = Owns(who, theft.Owner); var what = $"{items[theft.ItemId].Name} ×{theft.Quantity}";
        Learn(who.NpcId, "hero_stole", "hero"); RecordNpcMemory(who.NpcId, saw ? "saw_theft" : "heard_theft", PlayerId, own ? $"Пришлый украл у меня: {what}." : $"Пришлый украл у соседей: {what}.", own ? 90 : 60);
        var hard = own ? 3 : saw ? 1.5 : 1; AdjustRelationship(who.NpcId, PlayerId, trustDelta: (long)(-10 * hard), affectionDelta: (long)(-6 * hard), respectDelta: (long)(-4 * hard), resentmentDelta: (long)(9 * hard));
        if (own && npcStates.TryGetValue(who.NpcId, out var now)) npcStates[who.NpcId] = now with { Missing = null };
    }

    // ---------- By character ----------
    /// <summary>What one does who has seen a thief: the bold and the kind speak up, the dutiful go to a guard, the talkative tell, the timid keep quiet.</summary>
    public static string ReactionOf(NpcPersonalityProfile p, bool own, bool guards)
    {
        double kind = p.Kindness ?? 0, temper = p.Temper ?? 0;
        var ways = new List<(string Way, double Worth)> { (Asks, 25 + .5 * p.Courage + .25 * kind + .2 * temper + (own ? 30 : 0)), (Tells, 22 + .5 * p.Sociability + .2 * p.Curiosity - .1 * p.Loyalty), (KnownTheft, 12 - .6 * p.Courage - .3 * p.Sociability - .2 * p.Loyalty - (own ? 15 : 0)) };
        if (guards) ways.Add((Reports, 25 + .4 * p.Loyalty + .3 * p.Honesty + .2 * p.Suspicion - .15 * p.Courage + (own ? 10 : 0)));
        return ways.MaxBy(w => w.Worth).Way;
    }
    /// <summary>Refused: fists or a guard.</summary>
    public static bool Brawls(NpcPersonalityProfile p) => .5 * p.Courage + .5 * (p.Temper ?? 0) - .15 * (p.Kindness ?? 0) > 18;
    private Actor? GuardFor(Actor actor) => actors.Where(a => a.Alive && IsGuard(a) && a.Team != "hostile" && Distance(a, actor) < 120).MinBy(a => Distance(a, actor));
    private void React(Actor actor, TheftCase theft)
    {
        var who = npcStates[actor.Id]; var own = Owns(who, theft.Owner); var way = ReactionOf(who.Personality, own, GuardFor(actor) is not null); if (way == Asks && lawLevel > 0) way = Tells;
        Take(actor, theft, way); Face(actor, Player.X, Player.Z);
        if (Distance(actor, Player) < TalkHeard) Shout(actor, way switch { Asks => own ? "Эй! Это моё! А ну стой!" : "Эй, ты! Это не твоё!", Reports => "Вор! Сейчас стражу приведу!", Tells => own ? "Обокрали! Люди добрые, обокрали!" : "Видали? Чужое тащит!", _ => own ? "Ох… последнее уносят…" : "Я ничего не видел…" });
    }
    private void Take(Actor actor, TheftCase theft, string way)
    {
        // Under their feet nothing goes on: the work is dropped, the sheaves in the arms are put by.
        if (way == KnownTheft) { Put(theft with { Stage = way, AccuserId = null, Left = 0 }); return; }
        if (actor.Load > 0) PutDown(actor); DropField(actor); conversations.RemoveAll(c => c.A == actor.Id || c.B == actor.Id);
        Put(theft with { Stage = way, AccuserId = actor.Id, Left = way switch { Asks => AsksFor, Fights => 40, Reports => ReportsFor, _ => TellsFor } }); actor.JobId = way == Tells ? null : TheftJob;
    }
    private void LetGo(Actor actor, TheftCase theft, string stage)
    {
        Put(theft with { Stage = stage, AccuserId = null, Left = 0 }); if (actor.JobId == TheftJob) actor.JobId = null; actor.Way = null; if (actor.Team == "hostile" && !IsGuard(actor)) Calm(actor);
    }
    private void Calm(Actor actor)
    {
        actor.Team = TeamOf(characters[actor.CharacterId]); actor.LastTargetId = actor.LastAttackerId = null; actor.Engaged = false; actor.BackOff = actor.Wait = 0; if (actor.Action is "windup" or "guard") { actor.Action = "idle"; actor.ActionTime = 0; actor.Attack = null; actor.Held = actor.Heavy = false; }
    }

    /// <summary>What an accuser is doing now. False when they go about their own business.</summary>
    private bool AccuserBrain(Actor actor, double dt)
    {
        if (thefts.Count == 0 || CaseOf(actor) is not { } theft) { if (actor.JobId == TheftJob) actor.JobId = null; return false; }
        var hero = Player; if (Indoors(actor) || actor.Scared && theft.Stage != Fights) return false;
        var left = theft.Left - dt; var who = npcStates[actor.Id]; Put(theft = theft with { Left = Math.Max(0, left) }); var gone = !hero.Alive || hero.ArenaRunId is not null || (hero.X < 0) != (actor.X < 0);
        switch (theft.Stage)
        {
            case Asks:
                if (activeDialogue is { DialogueId: TheftTalk } asked && asked.NpcId == actor.CharacterId) { Face(actor, hero.X, hero.Z); return true; }
                if (left <= 0 || gone || lawLevel > 0) { Refused(actor, theft, speaks: false); return true; }
                if (Distance(actor, hero) > SpeaksNear) { if (actor.Action == "idle" && !GoTo(actor, hero.X, hero.Z, dt * Hurries) && Distance(actor, hero) > 4) Refused(actor, theft, speaks: false); return true; }
                if (activeDialogue is null && ShopNpcId is null) AskBack(actor, theft); else Face(actor, hero.X, hero.Z);
                return true;
            case Fights:
                if (left <= 0 || gone || Distance(actor, hero) > 14) { LetGo(actor, theft, KnownTheft); Next(actor, thefts.First(t => t.Id == theft.Id)); return true; }
                Fight(actor, characters[actor.CharacterId], hero, dt); return true;
            case Reports:
                if (left <= 0 || GuardFor(actor) is not { } guard) { Take(actor, theft, Tells); return false; }
                if (Distance(actor, guard) > SpeaksNear) { if (actor.Action == "idle" && !GoTo(actor, guard.X, guard.Z, dt * Hurries) && Distance(actor, guard) > 4) Take(actor, theft, Tells); return true; }
                Tell(actor, guard, theft); return true;
            default: // Tells: goes about the usual day, and whoever is met hears of it.
                if (left <= 0) { LetGo(actor, theft, KnownTheft); return false; }
                if (Tick % 30 != 0) return false;
                foreach (var other in actors) if (other != actor && other.Alive && other.Team != "hostile" && !IsBeast(other) && !Indoors(other) && other.Id != PlayerId && Distance(other, actor) < 4 && (ResolveNpcState(other.Id) ?? ResolveNpcState(other.CharacterId)) is { } listener)
                {
                    if (theft.Proven == true ? Knows(listener.NpcId, "hero_stole") : Knows(listener.NpcId, "stock_stolen")) continue;
                    if (theft.Proven == true) Convince(other, theft, saw: false); else Learn(listener.NpcId, "stock_stolen", theft.Owner);
                    if (Distance(actor, hero) < TalkHeard && !Talking(actor.Id)) Speak(actor, theft.Proven == true ? "Слыхал? Тот пришлый — вор! Прячь своё добро." : "У нас со двора добро унесли. Не видал кто?"); break;
                }
                return false;
        }
    }
    private void Tell(Actor actor, Actor guard, TheftCase theft)
    {
        Face(actor, guard.X, guard.Z); Face(guard, actor.X, actor.Z); var near = Distance(actor, Player) < TalkHeard; LetGo(actor, theft, theft.Proven == true ? KnownTheft : Missed); theft = thefts.First(t => t.Id == theft.Id);
        if (theft.Proven == true) { if (near) Speak(actor, "Стража! Меня обокрали, вон тот пришлый!"); Convince(guard, theft, saw: false); Summon(guard, theft); }
        else { if (near) Speak(actor, "Стража! Со двора добро пропадает. Поищите вора!"); if ((ResolveNpcState(guard.Id) ?? ResolveNpcState(guard.CharacterId)) is { } state) Learn(state.NpcId, "stock_stolen", theft.Owner); }
    }

    // ---------- Give it back ----------
    private void AskBack(Actor actor, TheftCase theft)
    {
        Face(actor, Player.X, Player.Z); CancelWindup(Player); Player.Order = "none"; var name = characters[actor.CharacterId].Name; if (npcStates.TryGetValue(actor.Id, out var who)) name = who.Name; var own = who is not null && Owns(who, theft.Owner); var item = items[theft.ItemId];
        var have = StolenFrom(theft.Owner, theft.ItemId); var price = theft.Value * 2; var text = own ? $"Я всё видел{(IsWoman(actor.CharacterId) ? "а" : "")}. Это моё: {item.Name.ToLowerInvariant()}. Верни на место, и разойдёмся по-хорошему." : $"Чужое взял: {item.Name.ToLowerInvariant()}. Положи обратно, пока стража не узнала.";
        activeDialogue = new()
        {
            DialogueId = TheftTalk, NodeId = "ask", NpcId = actor.CharacterId, SpeakerId = actor.CharacterId, SpeakerName = name, Participants = [actor.CharacterId], PortraitAssetId = characters[actor.CharacterId].AssetId, Text = text,
            Choices = [new() { Id = "return", Text = $"Вернуть ({have})", Available = have > 0, LockedReason = have > 0 ? null : "этого у вас уже нет" }, new() { Id = "pay", Text = $"Заплатить за взятое: {price} золотых", Available = Gold >= price, LockedReason = Gold >= price ? null : $"у вас только {Gold}" },
                new() { Id = "refuse", Text = "Ничего не отдам", Available = true }]
        };
        Event("dialogue", $"{name}: {text}");
    }
    private void AnswerTheft(string choice)
    {
        var theft = thefts.Find(t => t.Stage == Asks); activeDialogue = null; if (theft is null || Find(theft.AccuserId ?? "") is not { Alive: true } actor) return;
        if (choice == "return" && StolenFrom(theft.Owner, theft.ItemId) > 0) { GiveBack(theft.Owner); Peace(actor, theft, "Ну вот. И больше так не делай."); }
        else if (choice == "pay" && Gold >= theft.Value * 2) { Gold -= theft.Value * 2; PayOwner(theft.Owner, theft.Value * 2); Launder(theft.Owner); Event("item", $"Заплачено: {theft.Value * 2} золота."); Peace(actor, theft, "Деньги — тоже дело. Но я запомню."); }
        else if (choice == "refuse") Refused(actor, theft, speaks: true);
    }
    /// <summary>Made good between the two of them: it is not held against the hero as a theft unpunished.</summary>
    private void Peace(Actor actor, TheftCase theft, string word)
    {
        LetGo(actor, theft with { Proven = null }, Settled); Speak(actor, word); AdjustRelationship(actor.Id, PlayerId, trustDelta: 8, respectDelta: 6, resentmentDelta: -15); RecheckQuests();
    }
    private void Refused(Actor actor, TheftCase theft, bool speaks) { if (activeDialogue?.DialogueId == TheftTalk) activeDialogue = null; LetGo(actor, theft, KnownTheft); Next(actor, thefts.First(t => t.Id == theft.Id), speaks); }
    /// <summary>Refused, run away or beaten: fists, a guard, or everybody's ears.</summary>
    private void Next(Actor actor, TheftCase theft, bool refused = false)
    {
        var p = npcStates[actor.Id].Personality;
        if (refused && Brawls(p) && lawLevel == 0 && actor.Hp > actor.MaxHp * .6 && Distance(actor, Player) < 6) { Take(actor, theft, Fights); actor.Team = "hostile"; actor.LastTargetId = PlayerId; Shout(actor, "Не хочешь по-хорошему? Получай!"); return; }
        var guard = GuardFor(actor) is not null; Take(actor, theft, guard ? Reports : Tells); if (Distance(actor, Player) < TalkHeard) Shout(actor, guard ? "Ну так со стражей поговоришь!" : "Все узнают, какой ты вор!");
    }
    /// <summary>A brawl over goods is not to the death. True when this blow ends it.</summary>
    private bool EndsBrawl(Actor attacker, Actor target, double damage)
    {
        if (target.Hp - damage > target.MaxHp * GivesUpBelow) return false;
        if (brawl is not null && EndsHostFight(attacker, target)) return true;
        if (attacker.Id == PlayerId && Quarrels(target))
        {
            target.Hp = Math.Max(1, Math.Min(target.Hp, target.MaxHp * GivesUpBelow)); var theft = CaseOf(target)!; LetGo(target, theft, KnownTheft); Shout(target, "Хватит! Забирай, душегуб!"); AdjustRelationship(target.Id, PlayerId, fearDelta: 40, resentmentDelta: 20);
            if (Player.Order == "attack") Player.Order = "none"; Player.Held = Player.Pressed = false; Next(target, thefts.First(t => t.Id == theft.Id)); return true;
        }
        if (target.Id == PlayerId && Quarrels(attacker))
        {
            target.Hp = Math.Max(1, Math.Min(target.Hp, target.MaxHp * GivesUpBelow)); var theft = CaseOf(attacker)!; var had = StolenFrom(theft.Owner, theft.ItemId); GiveBack(theft.Owner); Peace(attacker, theft, had > 0 ? "То-то! Своё я забираю. Проваливай!" : "Будет с тебя. Проваливай!"); return true;
        }
        return false;
    }
    private void GiveBack(string yard)
    {
        for (var i = bag.Count - 1; i >= 0; i--) if (bag[i].StolenFrom == yard)
        {
            var stack = bag[i]; bag.RemoveAt(i); var to = npcStates.Values.Where(s => s.Alive && Owns(s, yard)).OrderBy(s => s.NpcId == yard ? 0 : 1).ThenBy(s => s.CurrentRole == Trades.Farmer ? 0 : 1).ThenBy(s => s.NpcId, StringComparer.Ordinal).FirstOrDefault();
            if (to is not null) { Store(to.NpcId, stack.ItemId, stack.Quantity); npcStates[to.NpcId] = npcStates[to.NpcId] with { Missing = null }; } Event("item", $"Возвращено: {Told(stack)}.");
        }
    }
    private void PayOwner(string yard, long gold) { if (npcStates.Values.Where(s => s.Alive && Owns(s, yard)).OrderBy(s => s.NpcId == yard ? 0 : 1).ThenBy(s => s.NpcId, StringComparer.Ordinal).FirstOrDefault() is { } who) npcStates[who.NpcId] = who with { Purse = (who.Purse ?? 0) + gold, Missing = null }; }
    /// <summary>Paid for: it is the hero's own now.</summary>
    private void Launder(string yard)
    {
        foreach (var stack in bag.Where(s => s.StolenFrom == yard).ToList()) { bag.Remove(stack); InventoryRules.Put(bag, stack with { StolenFrom = null }, carry.StackOf(ItemOf(stack.ItemId))); }
    }

    // ---------- The guard ----------
    private string? summoner;
    /// <summary>A guard goes to the hero to ask for a fine or for custody.</summary>
    private void Summon(Actor guard, TheftCase theft)
    {
        lawFine += FineOf(theft); if (lawLevel == 2) { lawLeft = WantedFor; return; }
        if (summoner is not null) return; summoner = guard.Id; lawLevel = 1; lawLeft = 40; if (Distance(guard, Player) < TalkHeard) Shout(guard, "Стой! Именем закона, стоять!");
    }
    /// <summary>False when this guard has nobody to stop.</summary>
    private bool Summons(Actor guard, double dt)
    {
        if (summoner != guard.Id || lawLevel != 1) return false; var hero = Player;
        if (lawGuard == guard.Id) { Face(guard, hero.X, hero.Z); return true; }
        if (!hero.Alive || hero.ArenaRunId is not null || (guard.X < 0) != (hero.X < 0)) return false; // The time runs on; see UpdateLaw.
        var far = Distance(guard, hero); if (far <= SpeaksNear) { if (activeDialogue is null || activeDialogue.DialogueId == TheftTalk) AskHero(guard, first: true); return true; }
        // It has a post and does not run after one to the end of the world.
        if (Distance(guard.X, guard.Z, guard.HomeX, guard.HomeZ) > GuardLeash) { if (far <= CallHeard) Shout(guard, "Уф… Ушёл. Ничего, вернёшься — поговорим!"); summoner = null; lawLevel = lawFine = 0; guard.GoesHome = true; guard.Way = null; return true; }
        guard.GoesHome = true; if (far > GuardLeash || lawLeft <= 0) { summoner = null; if (far <= CallHeard) { Shout(guard, "Не уйдёшь! Взять вора!"); Pursue(); } else { lawLevel = 0; lawFine = 0; } return true; } // Got away: it stays known.
        if (guard.Action == "idle") GoTo(guard, hero.X, hero.Z, dt * GuardHurry); return true;
    }
    /// <summary>The law has had its due: what was stolen goes back, and the matter is closed. It is still remembered.</summary>
    private void SettleThefts()
    {
        foreach (var yard in bag.Select(s => s.StolenFrom).OfType<string>().Distinct().ToList()) GiveBack(yard);
        foreach (var theft in thefts.Where(t => t.Stage != Settled && t.Proven == true).ToList()) { if (theft.AccuserId is { } id && Find(id) is { } actor) LetGo(actor, theft, Settled); else Put(theft with { Stage = Settled, AccuserId = null }); }
        RecheckQuests();
    }

    // ---------- What nobody saw ----------
    /// <summary>Whether this trader wonders at the goods. Only where they were stolen: elsewhere nobody knows whose they were.</summary>
    private bool Wonders(Actor trader, ItemStack stack, out TheftCase? theft)
    {
        theft = thefts.FindLast(t => t.Owner == stack.StolenFrom && t.ItemId == stack.ItemId && t.Stage != Settled); if (theft is null || HomeTown(trader) is not { } town || theft.SettlementId != town && !WordCame(theft, town)) return false;
        var who = ResolveNpcState(trader.Id) ?? ResolveNpcState(trader.CharacterId); if (who is null) return false; var p = who.Personality;
        if (p.Honesty < -30 && p.Greed > 20) return false; // Such a one asks nothing.
        var chance = Knows(who.NpcId, "hero_stole") ? 1 : (Knows(who.NpcId, "stock_stolen") ? .65 : .12) + p.Suspicion * .003 + p.Honesty * .001; return Dice(95) < chance;
    }
    /// <summary>The trader has understood: no bargain, and the word goes on by their character.</summary>
    private void CatchSeller(Actor trader, TheftCase theft)
    {
        ShopNpcId = null; Put(theft = theft with { Stage = KnownTheft, Proven = true, AccuserId = null }); Convince(trader, theft, saw: false); Shout(trader, "Постой-ка… Это же с чужого двора! Не куплю. И людям скажу.");
        if (npcStates.TryGetValue(trader.Id, out var who) && CaseOf(trader) is null) { var way = ReactionOf(who.Personality, false, GuardFor(trader) is not null); Take(trader, theft, way == Asks ? Tells : way); }
        else if (GuardFor(trader) is { } guard && Distance(trader, guard) < CallHeard) Summon(guard, theft);
    }
    private string? HomeTown(Actor actor) => (ResolveNpcState(actor.Id) ?? ResolveNpcState(actor.CharacterId))?.SettlementId is { } id && Villages.Any(v => v.Land.Habitat.Id == id) ? id
        : Villages.Where(v => (v.Land.Range.Empty ? v.Land.Den : v.Land.Range).Near(actor.X, actor.Z, 30)).Select(v => v.Land.Habitat.Id).FirstOrDefault();

    // ---------- Fame ----------
    /// <summary>
    /// How bad the hero's name is in a place, 0..100. At home every known theft counts, less when it was settled. Elsewhere one theft is nothing;
    /// from the third on they are spoken of, and the word needs days for the way.
    /// </summary>
    public double ThiefFame(string settlement)
    {
        var known = thefts.Where(t => t.Proven == true || t.Stage == Settled).ToList(); double Weight(TheftCase t) => (t.Stage == Settled ? 4 : 12) * (1 - (Clock - t.At) / (TheftsForgotten * 24.0 * TicksPerHour)); var sum = known.Where(t => t.SettlementId == settlement).Sum(Weight);
        var arrived = known.Where(t => t.SettlementId != settlement && Arrived(t, settlement)).ToList();
        return Math.Clamp(sum + (arrived.Count >= FameFrom ? arrived.Sum(Weight) * .7 : 0), 0, 100);
    }
    /// <summary>From this fame on people of a place speak of the hero as of a thief.</summary>
    private const double SpokenOf = 20;
    private bool Arrived(TheftCase theft, string town) => Villages.Find(v => v.Land.Habitat.Id == town) is { } here && Villages.Find(v => v.Land.Habitat.Id == theft.SettlementId) is { } there && (Clock - theft.At) / (24.0 * TicksPerHour) * FameTravels * 1000 >= Distance(here.Square.X, here.Square.Z, there.Square.X, there.Square.Z);
    /// <summary>Whether a town can know of a theft that is still open: its own, once missed; another's only when the hero's fame has come there.</summary>
    private bool WordCame(TheftCase theft, string town) => theft.Stage is not (Hidden or Settled) && (theft.SettlementId == town || theft.Proven == true && thefts.Count(t => t.SettlementId != town && (t.Proven == true || t.Stage == Settled) && Arrived(t, town)) >= FameFrom && Arrived(theft, town));
    /// <summary>Whose a stolen thing is and where it was taken, for the one who took it; null for an honest one.</summary>
    public static string? StolenAt(GameWorldState now, ProjectDocument project, ItemStack stack)
    {
        if (stack.StolenFrom is not { } yard) return null; var people = now.NpcSocialStates.Where(n => n.NpcId == yard || (n.HomePlacementId ?? n.NpcId) == yard).ToList();
        var owner = people.OrderBy(n => n.NpcId == yard ? 0 : 1).ThenBy(n => n.CurrentRole == Trades.Farmer ? 0 : 1).ThenBy(n => n.NpcId, StringComparer.Ordinal).FirstOrDefault(); var town = now.Thefts.FindLast(t => t.Owner == yard)?.SettlementId ?? owner?.SettlementId;
        var place = project.Habitats.FirstOrDefault(h => h.Id == town)?.Name; return string.Join(", ", new[] { place is null ? null : $"«{place}»", owner is null ? null : (owner.CurrentRole == Trades.Trader ? $"с прилавка, торгует {owner.Name}" : owner.CurrentRole == Trades.Baker ? $"из пекарни, печёт {owner.Name}" : $"со двора, где живёт {owner.Name}") }.OfType<string>()) is { Length: > 0 } where ? where : "неизвестно где";
    }
    /// <summary>What a trader adds to every price for one with such a name, percent.</summary>
    private long MarkupOf(Actor trader)
    {
        var who = ResolveNpcState(trader.Id) ?? ResolveNpcState(trader.CharacterId); var fame = thefts.Count > 0 && HomeTown(trader) is { } town ? ThiefFame(town) : 0; return (long)Math.Round((who is not null && Knows(who.NpcId, "hero_stole") ? 20 : 0) + (fame >= 20 ? fame * .6 : 0));
    }
    private long? ShopMarkup() => (ShopNpcId ?? stableNpcId) is { } id && Find(id) is { } trader && MarkupOf(trader) is > 0 and var more ? more : null;
    /// <summary>A price with what is added to it; never less than without it.</summary>
    public static long Marked(long price, long? markup) => price + (long)Math.Ceiling(price * (markup ?? 0) / 100.0);

    private void RestoreThefts(GameWorldState state)
    {
        RestoreSearches(state); thefts.Clear(); thefts.AddRange(state.Thefts); summoner = state.Law is { Summons: true, Level: 1 } ? state.Law.GuardId ?? actors.Find(a => a.Alive && IsGuard(a))?.Id : null;
        foreach (var theft in state.Thefts) if (theft.AccuserId is { } id && Find(id) is { } actor && theft.Stage is Asks or Fights or Reports) actor.JobId = TheftJob;
        if (summoner is not null && activeDialogue?.DialogueId != LawTalk) lawGuard = null;
    }
}
