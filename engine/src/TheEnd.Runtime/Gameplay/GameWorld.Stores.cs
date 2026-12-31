using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// What people own lies under a roof: the harvest in the barn of the village, the rest at home, the baker's in the bakery. Only the work itself is
/// done outside. Who wants to steal has to go in, and may be found there. The barn is locked for the night; the less there is in it, the dearer the
/// bread. An honest hero may help with the harvest for coins. And who is spoken to stands and waits.
/// </summary>
public sealed partial class GameWorld
{
    public const string HelpTalk = "help";
    /// <summary>Hours when the barn is open.</summary>
    public const int BarnFrom = 5, BarnTo = 20;
    /// <summary>How much dearer food gets when the village has none left, percent; and how much of it, for each person, is plenty.</summary>
    public const int DearthMost = 60; public const double PlentyEach = 2;
    /// <summary>A trader begins with so much; every so many days the city buys what is left over, till the purse holds the most.</summary>
    public const long TraderPurse = 300, TraderLeast = 150, TraderMost = 450; public const int CityDays = 2;
    /// <summary>What the hero gets for a sheaf brought to the barn.</summary>
    public const long SheafPay = 1;
    /// <summary>How long one who was called waits, seconds, and from how far the call is heard, metres.</summary>
    public const double WaitsFor = 20, WaitsAfter = 10, WaitsWithin = 18;

    // ---------- Waiting for the hero ----------
    private (string Id, long Until)? attended;
    private void Call(string id, double seconds) { if (Find(id) is { Alive: true, Team: not "hostile" } one && one.Id != PlayerId && !IsBeast(one)) attended = (id, Tick + (long)(seconds / TickSeconds)); else attended = null; }
    /// <summary>Whether this one stands and waits: the hero walks up to them, talks or trades with them.</summary>
    private bool Attends(Actor actor) => ShopNpcId == actor.Id || attended is { } call && call.Id == actor.Id && Player.Alive && (activeDialogue is not null && activeDialogue.NpcId == actor.CharacterId || Tick < call.Until && Distance(actor, Player) < WaitsWithin);
    private void StandAndWait(Actor actor) { actor.Work = null; actor.Way = null; if (actor.Action == "idle") Face(actor, Player.X, Player.Z); }

    // ---------- Under a roof ----------
    private string? BarnOf(NpcSocialState who) => who.CurrentRole == Trades.Farmer ? VillageOf(who)?.Barn : null;
    /// <summary>Where the things of this one are: a ploughman's in the barn, if there is one, else at home.</summary>
    private string YardKey(NpcSocialState who) => BarnOf(who) ?? who.HomePlacementId ?? who.NpcId;
    /// <summary>Who ploughs no more leaves the harvest in the barn, to those who still do; only a new baker or trader takes the flour along.</summary>
    private void LeaveHarvest(Village village, string npcId)
    {
        if (village.Barn is null || npcStates[npcId].CurrentRole == Trades.Farmer || PeopleOf(village).Where(s => s.CurrentRole == Trades.Farmer).MinBy(s => s.NpcId, StringComparer.Ordinal) is not { } heir) return;
        foreach (var item in new[] { Goods.Sheaf, Goods.Straw, Goods.Grain, Goods.Flour }) if ((item != Goods.Flour || npcStates[npcId].CurrentRole is not (Trades.Baker or Trades.Trader)) && Stored(npcStates[npcId], item) is > 0 and var many) { Store(npcId, item, -many); Store(heir.NpcId, item, many); }
    }
    private bool Roofed(string yard) => DoorsById.ContainsKey(yard) || villages?.Any(v => v.Barn == yard || v.Bakery == yard) == true;
    private RoomDefinition? RoomOf(string yard) => DoorsById.TryGetValue(yard, out var door) && door.RoomId is { } id ? project.Rooms.Find(r => r.Id == id) : null;
    /// <summary>Where one stands to put things in: at the door, or where the things lie when there is no roof.</summary>
    private (double X, double Z) DropOf(Village village, NpcSocialState who, bool baskets = false) => YardKey(who) is var key && Roofed(key) ? StepTo(key) : baskets ? YardFor(village, who).Baskets : YardFor(village, who).Sheaves;
    private (double X, double Z) StepTo(string yard) => DoorsById.TryGetValue(yard, out var door) ? StepOf(door) : placements.TryGetValue(yard, out var p) ? (p.Placement.X, p.Placement.Z + p.Placement.Height / 2 + .8) : (0, 0);
    private readonly Dictionary<string, List<(double X, double Z)>> shelves = new(StringComparer.Ordinal);
    /// <summary>The place of a kind of thing in a room: along the back wall first, never in the way out.</summary>
    private (double X, double Z)? ShelfOf(string yard, string item)
    {
        if (RoomOf(yard) is not { } room) return null;
        if (!shelves.TryGetValue(yard, out var free))
        {
            free = shelves[yard] = []; var (ex, _) = Foundation.Rooms.Exit(room);
            for (var z = room.Z + 1.2; z < room.Z + room.Depth - .5; z += 1.35) for (var x = room.X + 1; x < room.X + room.Width - .6; x += 1.5) if ((Math.Abs(x - ex) > 1.2 || z < room.Z + room.Depth - 2) && CanStand(x, z)) free.Add((x, z));
        }
        var order = Array.IndexOf(ShelfOrder, item); return free.Count == 0 || order < 0 ? null : free[order % free.Count];
    }
    private static readonly string[] ShelfOrder = [Goods.Sheaf, Goods.Straw, Goods.Grain, Goods.Flour, Goods.Bread, Goods.Flatbread, Goods.Apple, Goods.Berries, Goods.Mushrooms, Goods.Vatrushka, Goods.BerryPie, Goods.ApplePie, Goods.MushroomPie];
    private bool BarnShut(string placementId) => WorldHour is < BarnFrom or >= BarnTo && Villages.Any(v => v.Barn == placementId);

    /// <summary>Somebody of the house comes in and finds the hero there.</summary>
    private void Enters(Actor actor, string yard)
    {
        if (Player.X >= 0 || !Player.Alive || RoomOf(yard) is not { } room || RoomAt(Player.X, Player.Z)?.Id != room.Id || !npcStates.TryGetValue(actor.Id, out var who)) return;
        var at = thefts.FindLastIndex(t => t.Owner == yard && t.Stage is Hidden or Missed && Clock - t.At < 3 * TicksPerHour);
        if (at < 0) { if (helpDay != (int)WorldDay && (!spokeAt.TryGetValue(actor.Id, out var last) || Tick - last > 900)) { spokeAt[actor.Id] = Tick; Event("dialogue", $"{who.Name}: Ты что здесь забыл? Это не твоё."); } return; }
        var theft = thefts[at]; Convince(actor, theft, saw: true); Put(theft = theft with { Proven = true, Stage = KnownTheft }); Event("dialogue", $"{who.Name}: Вор! Держите вора!");
        if (lawLevel == 0 && GuardFor(actor) is { } guard) { Convince(guard, theft, saw: false); Summon(guard, theft); }
    }

    // ---------- Plenty and want ----------
    private readonly Dictionary<string, (long At, double Share)> dearths = new(StringComparer.Ordinal);
    /// <summary>How empty the village is of food, 0..1: flour, grain and sheaves, and what is baked already.</summary>
    private double DearthOf(Village village)
    {
        if (village.Barn is null) return 0; var town = village.Land.Habitat.Id; if (dearths.TryGetValue(town, out var known) && Tick - known.At < 300 && Tick >= known.At) return known.Share;
        var people = PeopleOf(village); double food = people.Sum(s => Stored(s, Goods.Flour) + Stored(s, Goods.Grain) + Stored(s, Goods.Sheaf) * GrainOfSheaf + Goods.Baked.Sum(b => Stored(s, b)));
        var share = people.Count == 0 ? 0 : Math.Clamp(1 - food / (people.Count * PlentyEach), 0, 1); dearths[town] = (Tick, share); return share;
    }
    private long Dearer(NpcSocialState who, string item) => Supplied(who) ? (long)Math.Round(ShortOf(who, item) * SmithSupply.Dearest) : (item is Goods.Flour or Goods.Grain || Goods.Baked.Contains(item)) && VillageOf(who) is { } village ? (long)Math.Round(DearthOf(village) * DearthMost) : 0;

    // ---------- The city ----------
    private readonly Dictionary<string, long> cityDays = new(StringComparer.Ordinal);
    /// <summary>Every second morning what the village cannot use goes to the city, and coins come back. So a trader the hero has sold a sackful to is not poor for ever.</summary>
    private void SellToCity(Village village)
    {
        if (!HasTrade(village)) return; var town = village.Land.Habitat.Id; var day = (long)WorldDay; var first = !cityDays.TryGetValue(town, out var last);
        if (!first && (day - last < CityDays && day >= last || WorldHour is < 6 or >= 7)) return; var traders = PeopleOf(village).Where(s => s.CurrentRole == Trades.Trader).ToList(); if (traders.Count == 0) return; cityDays[town] = day;
        foreach (var one in traders)
        {
            foreach (var tool in Goods.Tools) if (Stored(npcStates[one.NpcId], tool) == 0 && (first || Purse(npcStates[one.NpcId]) > items[tool].Price + TraderLeast)) { Store(one.NpcId, tool, 1); if (!first) Pay(one.NpcId, -items[tool].Price); }
            var purse = Purse(npcStates[one.NpcId]); if (first) { Pay(one.NpcId, Math.Max(0, TraderPurse - purse)); continue; }
            foreach (var thing in one.Stock.ToList())
            {
                var keeps = Goods.Is(thing.Id) ? EnoughOf(village) : 2; var worth = items.TryGetValue(thing.Id, out var known) ? Math.Max(1, known.Price) : 1; var goes = Math.Min(thing.Quantity - keeps, (TraderMost - purse) / worth);
                if (goes > 0) { Store(one.NpcId, thing.Id, -goes); Pay(one.NpcId, goes * worth); purse += goes * worth; }
            }
            if (purse < TraderLeast) Pay(one.NpcId, TraderLeast - purse);
        }
        // Straw and flour nobody will use this week: the ploughmen's coins.
        foreach (var one in PeopleOf(village).Where(s => s.CurrentRole == Trades.Farmer && !first).ToList())
            foreach (var (item, keeps) in new[] { (Goods.Straw, 8L), (Goods.Flour, 12L) })
                if (Math.Min(Stored(npcStates[one.NpcId], item) - keeps, (80 - Purse(npcStates[one.NpcId])) / Math.Max(1, items[item].Price)) is > 0 and var goes) { Store(one.NpcId, item, -goes); Pay(one.NpcId, goes * Math.Max(1, items[item].Price)); }
    }
    private void Pay(string npcId, long coins) { if (coins != 0) npcStates[npcId] = npcStates[npcId] with { Purse = Purse(npcStates[npcId]) + coins }; }

    // ---------- Honest work ----------
    private long? helpDay;
    private bool OfferWork(Actor npc)
    {
        if (!npcStates.TryGetValue(npc.Id, out var who) || who.CurrentRole != Trades.Farmer || VillageOf(who) is not { Barn: not null } village || village.Beds.Count == 0 || Knows(who.NpcId, "hero_stole")) return false;
        var brings = Hired && owed > 0; if (!brings && (WorldHour is < 5 or >= 14 || helpDay == (long)WorldDay)) return false;
        Face(npc, Player.X, Player.Z); spokeAt[npc.Id] = Tick; var text = brings ? $"Вижу, с поля! Давай снопы сюда, сам отнесу. А то амбар {WayTo(village)}." : $"Руки нужны! Поможешь? Косу, мотыгу и семена дадим. За вспаханную или засеянную грядку монета, и за каждый сноп монета. Снопы неси в амбар: он {WayTo(village)}, домик на каменных ножках.";
        activeDialogue = new() { DialogueId = HelpTalk, NodeId = "ask", NpcId = npc.CharacterId, SpeakerId = npc.CharacterId, SpeakerName = who.Name, Participants = [npc.CharacterId], PortraitAssetId = characters[npc.CharacterId].AssetId, Text = text,
            Choices = [brings ? new() { Id = "bring", Text = $"Отдать снопы ({owed})", Available = true } : new() { Id = "help", Text = "Помогу в поле", Available = true }, new() { Id = "no", Text = "Не сейчас", Available = true }] };
        Event("dialogue", $"{who.Name}: {text}"); return true;
    }
    private void AnswerWork(string choice)
    {
        activeDialogue = null; if (choice == "bring" && Villages.Find(v => v.Barn is not null && v.Beds.Count > 0) is { Barn: { } barn }) { Deliver(barn); return; }
        if (choice != "help") return; helpDay = (long)WorldDay; Event("info", "Сегодня вы работаете на поле: щёлкайте по грядкам левой кнопкой. Снопы сдайте до 20 часов, в амбар или пахарю.");
    }
    /// <summary>The sheaves mown for the village are handed over at the barn, a coin for each while the ploughmen have any.</summary>
    private void Deliver(string barn)
    {
        if (Villages.Find(v => v.Barn == barn) is not { } village) return; long brought = 0, paid = 0; var each = owed > 0 ? SheafPay : OwnSheafPay; var most = owed > 0 ? owed : long.MaxValue;
        for (var i = bag.Count - 1; i >= 0; i--) if (bag[i].ItemId == SheafItem && bag[i].StolenFrom is null && Math.Min(most - brought, bag[i].Quantity) is > 0 and var some) { brought += some; InventoryRules.Take(bag, i, some); }
        if (brought == 0) { Event("error", "Своих снопов у вас нет. Краденые здесь не примут."); return; }
        if (PeopleOf(village).Where(s => s.CurrentRole == Trades.Farmer).MaxBy(Purse) is not { } host) { bag.Add(Make(items[SheafItem], brought)); Event("error", "Принять снопы некому."); return; }
        owed = 0; Store(host.NpcId, SheafItem, brought);
        foreach (var one in PeopleOf(village).Where(s => s.CurrentRole == Trades.Farmer).OrderByDescending(Purse)) { var gives = Math.Min(Purse(one), brought * each - paid); Pay(one.NpcId, -gives); paid += gives; }
        Gold += paid; AdjustRelationship(host.NpcId, PlayerId, trustDelta: Math.Min(5, brought), affectionDelta: Math.Min(4, brought)); Event("item", $"Сдано в амбар снопов: {brought}. Получено золота: {paid}." + (paid < brought * each ? " Больше монет у пахарей нет, но вас запомнят добром." : "")); RecheckQuests();
    }
}
