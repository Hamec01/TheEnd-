using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// What a smith who trades has, and where it comes from. Suppliers come on their days and are paid from his purse; he works up a part of it, the hero buys and
/// brings the rest. It is reckoned once a day, however far the hero is and however long they slept: nobody walks for it. Who comes when is in <see cref="SmithSupply"/>.
/// </summary>
public sealed partial class GameWorld
{
    private const int CartsAt = 8;
    private static bool Supplied(NpcSocialState who) => who.CurrentRole == Trades.Smith && who.SuppliedDay is not null;
    /// <summary>The smith as one who has a store and a purse; null for anybody else, and for a smith who sells nothing.</summary>
    private NpcSocialState? SmithTrader(Actor? npc) => npc is { Alive: true } && characters[npc.CharacterId] is { SocialRole: Smith, ShopItemIds.Count: > 0 } && (ResolveNpcState(npc.Id) ?? ResolveNpcState(npc.CharacterId)) is { } who && KeepStore(who) is { } kept ? kept : null;
    private void KeepSmithStores() { if (Tick % 150 == 7) foreach (var actor in actors) if (characters[actor.CharacterId].SocialRole == Smith) SmithTrader(actor); }

    /// <summary>The days since the last reckoning are made up for, one by one.</summary>
    private NpcSocialState KeepStore(NpcSocialState who)
    {
        long today = WorldHour < CartsAt ? WorldDay - 1 : WorldDay;
        if (who.SuppliedDay is not { } last)
        {
            // He has worked here for years: the store is neither empty nor full.
            npcStates[who.NpcId] = who with { SuppliedDay = today, Purse = (who.Purse ?? 0) + SmithSupply.Purse, CurrentRole = Trades.Smith }; var n = 0;
            foreach (var (id, plenty) in KeepsOf(who)) Store(who.NpcId, id, Math.Max(1, (long)Math.Round(plenty * (.6 + .4 * Whim(who, 21000 + n++))))); return npcStates[who.NpcId];
        }
        if (last >= today) return who;
        for (var day = Math.Max(last + 1, today - 30); day <= today; day++) SmithDay(who.NpcId, day);
        npcStates[who.NpcId] = npcStates[who.NpcId] with { SuppliedDay = today }; return npcStates[who.NpcId];
    }
    /// <summary>All he keeps, and how much of each is plenty.</summary>
    private IEnumerable<(string Id, long Plenty)> KeepsOf(NpcSocialState who) => SmithSupply.Suppliers.SelectMany(s => s.Wares).Where(w => items.ContainsKey(w.Id)).Select(w => (w.Id, w.Plenty)).Concat(OwnWares(who).Select(id => (id, SmithSupply.Own)));
    private IEnumerable<string> OwnWares(NpcSocialState who) => characters[who.CharacterId].ShopItemIds.Where(id => items.ContainsKey(id) && SmithSupply.Of(id) is null).Distinct();
    private bool Due(NpcSocialState who, int supplier, long day) => (day + supplier + who.Seed % 7) % SmithSupply.Suppliers[supplier].Days == 0;
    /// <summary>A bad road, a broken wheel: the same day always has the same carts, so nothing of it has to be kept.</summary>
    private bool Comes(NpcSocialState who, int supplier, long day) => Due(who, supplier, day) && Whim(who, 22000 + (int)(day % 100000) * 8 + supplier) >= SmithSupply.Fails;

    private void SmithDay(string npcId, long day)
    {
        NpcSocialState Now() => npcStates[npcId]; long Worth(string id) => Math.Max(1, items[id].Price);
        // Old iron goes back into the fire.
        if (Stored(Now(), SmithGoods.Scrap) / SmithSupply.ScrapToIngot is > 0 and var melted) { Store(npcId, SmithGoods.Scrap, -melted * SmithSupply.ScrapToIngot); Store(npcId, SmithGoods.Ingot, melted); }
        // His work for the village: what goes into it is paid with his labour on top. Without iron or coal the hammer is silent.
        if (SmithSupply.DayWork.All(w => Stored(Now(), w.Id) >= w.Quantity)) { foreach (var (id, count) in SmithSupply.DayWork) Store(npcId, id, -count); Pay(npcId, SmithSupply.DayWork.Sum(w => w.Quantity * Worth(w.Id)) * SmithSupply.Labour / 100); }
        // One finished thing finds its buyer.
        if (Now().Stock.Where(s => s.Quantity > 0 && items.TryGetValue(s.Id, out var made) && made.Kind is "weapon" or "armor").OrderBy(s => s.Id, StringComparer.Ordinal).ToList() is { Count: > 0 } wares && wares[(int)(Whim(Now(), 23000 + (int)(day % 100000)) * .999 * wares.Count)] is var gone) { Store(npcId, gone.Id, -1); Pay(npcId, Worth(gone.Id)); }
        for (var n = 0; n < SmithSupply.Suppliers.Count; n++)
        {
            if (!Comes(Now(), n, day)) continue; var wares2 = SmithSupply.Suppliers[n].Wares.Where(w => items.ContainsKey(w.Id)); if (n == SmithSupply.Suppliers.Count - 1) wares2 = wares2.Concat(OwnWares(Now()).Select(id => new SmithSupply.Ware(id, SmithSupply.Own, SmithSupply.Own)));
            // What he is shortest of first, and never more than a third of his coins on one thing: something is left for the others.
            foreach (var ware in wares2.OrderBy(w => Stored(Now(), w.Id) / (double)w.Plenty).ToList())
                if (Math.Min(Math.Min(ware.Brings, ware.Plenty - Stored(Now(), ware.Id)), (Purse(Now()) + 2) / 3 / Worth(ware.Id)) is > 0 and var takes) { Store(npcId, ware.Id, takes); Pay(npcId, -takes * Worth(ware.Id)); }
        }
        if (Purse(Now()) > SmithSupply.MostPurse) Pay(npcId, SmithSupply.MostPurse - Purse(Now())); // The rest goes home, to the family.
    }

    // ---------- The hire of the smithy, and the lesson ----------
    /// <summary>What a blank at another's hearth costs: at first, for the best friend and for one he cannot stand; how much trust takes a coin off, and how much a paid blank adds.</summary>
    public const long Rent = 20, RentLeast = 5, RentMost = 30, TrustToCoin = 5, TrustOfWork = 5; private const string CraftTalk = "smith-lesson";
    private long RentOf(ForgeState f) => f.SmithId is { } id && Find(id) is { Alive: true } smith ? Math.Clamp(Rent - (GetRelationship(KnownAs(smith), PlayerId).Trust ?? 0) / TrustToCoin, RentLeast, RentMost) : 0;
    private void PayRent(ForgeState f)
    {
        if (RentOf(f) is not (> 0 and var rent) || Find(f.SmithId!) is not { } smith) return; Gold -= rent; if (SmithTrader(smith) is { } who) Pay(who.NpcId, rent);
        AdjustRelationship(KnownAs(smith), PlayerId, trustDelta: TrustOfWork, familiarityDelta: 3); var next = RentOf(f); if (NewLessons(f, TrustOfWork) is { } offers) Speak(smith, offers); Event("info", $"За кузницу отдано золота: {rent}. {characters[smith.CharacterId].Name} {(next < rent ? $"относится к вам лучше: в следующий раз {next}." : "вам рад, дешевле уже некуда.")}");
    }
    private readonly HashSet<string> learnedParts = new(StringComparer.Ordinal);
    private long TrustOf(ForgeState f) => Find(f.SmithId ?? "") is { } smith ? GetRelationship(KnownAs(smith), PlayerId).Trust ?? 0 : 0;
    /// <summary>The name under which his relations are kept: a person of whom there is one is known by the character, not by the place on the map.</summary>
    private string KnownAs(Actor npc) => (ResolveNpcState(npc.Id) ?? ResolveNpcState(npc.CharacterId))?.NpcId ?? npc.Id;
    /// <summary>What he has just become ready to teach, now that the hero has gained so much trust; null when nothing.</summary>
    private string? NewLessons(ForgeState f, long gained)
    {
        var trust = TrustOf(f); var ready = SmithLessons.Of(f.SmithId!).Where(l => l.Trust <= trust && l.Trust > trust - gained && !learnedParts.Contains(l.Key)).Select(l => l.Part.Name).ToList();
        return ready.Count == 0 ? null : $"Вижу, руки у тебя на месте. Могу научить: {string.Join(", ", ready.Take(3))}{(ready.Count > 3 ? " и ещё кое-чему" : "")}.";
    }
    /// <summary>A unique part is taught for coins to one he trusts enough, and stays with the hero for good.</summary>
    private void LearnPart(ForgeState f, string kind, string part)
    {
        if (!Forging.Over(f) || SmithLessons.Find(f.SmithId, kind, part) is not { } lesson || learnedParts.Contains(lesson.Key)) return;
        if (Find(f.SmithId!) is not { Alive: true } smith) { Event("error", "Учить некому."); return; }
        if (crafts.All(c => c.Id != Crafts.Smith)) { Event("error", "Сначала научитесь ковать. Спросите кузнеца."); return; }
        if (TrustOf(f) is var trust && trust < lesson.Trust) { Event("error", $"Кузнец ещё не доверяет вам настолько: нужно {lesson.Trust}, сейчас {trust}. Работайте у него."); return; }
        if (Gold < lesson.Price) { Event("error", $"Урок стоит {lesson.Price} золота, у вас {Gold}."); return; }
        Gold -= lesson.Price; if (SmithTrader(smith) is { } who) Pay(who.NpcId, lesson.Price); learnedParts.Add(lesson.Key); AdjustRelationship(KnownAs(smith), PlayerId, respectDelta: 3, familiarityDelta: 3);
        Speak(smith, "Смотри и запоминай. Дважды не показываю."); Event("level", $"Вы научились делать особую деталь: {lesson.Part.Name}. За урок отдано золота: {lesson.Price}.");
        WorkForge(new() { Type = "forgeDo", ChoiceId = $"part-{kind}-{part}" });
    }

    /// <summary>Every smith teaches the trade. If the author has written the lesson himself, that is the one heard.</summary>
    private bool OfferCraft(Actor npc)
    {
        var who = characters[npc.CharacterId]; if (who.SocialRole != Smith || crafts.Any(c => c.Id == Crafts.Smith) || dialogues.Values.Any(d => d.NpcCharacterId == who.Id && d.Nodes.Any(n => n.OnEnterEffects.Concat(n.Choices.SelectMany(c => c.Effects)).Any(e => e.Type == "teach_craft")))) return false;
        Face(npc, Player.X, Player.Z); spokeAt[npc.Id] = Tick; var text = "Хочешь ковать? Покажу, как держать молот. Горн мой, за работу плати, железо твоё. Поработаешь у меня подольше, возьму меньше.";
        activeDialogue = new() { DialogueId = CraftTalk, NodeId = "ask", NpcId = npc.CharacterId, SpeakerId = npc.CharacterId, SpeakerName = who.Name, Participants = [npc.CharacterId], PortraitAssetId = who.AssetId, Text = text,
            Choices = [new() { Id = "learn", Text = "Научи меня ковать", Available = true }, .. who.ShopItemIds.Count > 0 ? new ActiveDialogueChoiceView[] { new() { Id = "goods", Text = "Покажи товар", Available = true } } : [], new() { Id = "no", Text = "Не сейчас", Available = true }] };
        teacher = npc.Id; Event("dialogue", $"{who.Name}: {text}"); return true;
    }
    private string? teacher;
    private void AnswerCraft(string choice)
    {
        activeDialogue = null; if (Find(teacher ?? "") is not { Alive: true } smith) return;
        if (choice == "goods") { OpenShop(smith); return; } if (choice != "learn") return;
        TeachCraft(Crafts.Smith, 0); AdjustRelationship(KnownAs(smith), PlayerId, trustDelta: 2, familiarityDelta: 5); Speak(smith, "Грей до жёлтого, бей, пока светится. Остальное руки поймут.");
    }

    // ---------- The counter ----------
    /// <summary>How short he is of a material, 0 for plenty to 1 for none.</summary>
    private double ShortOf(NpcSocialState who, string item) => (SmithSupply.Of(item)?.Plenty ?? (characters[who.CharacterId].ShopItemIds.Contains(item) ? SmithSupply.Own : null as long?)) is { } plenty ? Math.Clamp(1 - Stored(who, item) / (double)plenty, 0, 1) : 0;
    /// <summary>What he takes from the hero: materials of his trade a little beyond plenty, scrap, weapons and armour.</summary>
    private long SmithTakes(NpcSocialState who, string item) => items.TryGetValue(item, out var known) ? SmithSupply.Of(item) is { } ware ? Math.Max(0, ware.Plenty * 3 / 2 - Stored(who, item)) : item == SmithGoods.Scrap ? 30 - Stored(who, item) : known.Kind is "weapon" or "armor" ? Math.Max(0, 4 - Stored(who, item)) : 0 : 0;
    /// <summary>He knows what good work is worth and pays it in full; for material a little less than its worth, and all of it when he has none. Never more: nobody shall live by carrying it out of the door and in again.</summary>
    private long SmithGives(NpcSocialState who, string item) => Math.Max(1, items[item].Kind is "weapon" or "armor" || item == SmithGoods.Scrap ? items[item].Price : items[item].Price * (90 + (long)(10 * ShortOf(who, item)) - Math.Max(0, who.Personality.Greed) / 4) / 100);
    /// <summary>Who came today, who is awaited, and what runs out: said at the counter.</summary>
    private string? SmithNews()
    {
        if (SmithTrader(Find(ShopNpcId ?? "")) is not { } who) return null; List<string> came = [], failed = [], awaited = []; var day = who.SuppliedDay!.Value;
        for (var n = 0; n < SmithSupply.Suppliers.Count; n++)
        {
            var one = SmithSupply.Suppliers[n]; if (Comes(who, n, day)) { came.Add(one.Name); continue; } if (Due(who, n, day)) failed.Add(one.Name);
            var wait = Enumerable.Range(1, one.Days).First(d => Due(who, n, day + d)) - (WorldDay - day); awaited.Add($"{one.Whom} {(wait <= 0 ? "сегодня" : wait == 1 ? "завтра" : $"через {wait} дня")}");
        }
        var said = new List<string>(); var now = day == WorldDay ? "Сегодня" : "Вчера"; string Row(IEnumerable<string> all) => string.Join(", ", all);
        if (came.Count > 0) said.Add($"{now} товар {(came.Count == 1 ? "привёз" : "привезли")} {Row(came)}."); if (failed.Count > 0) said.Add($"{now} не {(failed.Count == 1 ? "доехал" : "доехали")} {Row(failed)}."); if (awaited.Count > 0) said.Add($"Ждёт {Row(awaited)}.");
        var none = KeepsOf(who).Where(k => Stored(who, k.Id) == 0).Select(k => SmithGoods.Word(k.Id)).ToList(); var few = KeepsOf(who).Where(k => Stored(who, k.Id) > 0 && ShortOf(who, k.Id) >= .6).Select(k => SmithGoods.Word(k.Id)).ToList();
        if (none.Count > 0) said.Add($"Кончилось: {Row(none.Take(6))}."); if (few.Count > 0) said.Add($"Мало и потому дороже: {Row(few.Take(6))}."); return string.Join(" ", said);
    }
}
