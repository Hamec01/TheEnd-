using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// Beds, and whose they are. The hero lies down and sleeps till morning. Whoever lives there and finds a stranger in the bed wakes them
/// and asks in the words of their own character; refused, the bold ones use their fists, which is never to the death, and only the most furious take up a weapon.
/// </summary>
public sealed partial class GameWorld
{
    public const string HostTalk = "host";
    /// <summary>What the guest is asked for the night, gold; how long leave to sleep holds, hours; how far away one sees who lies in the bed, metres.</summary>
    public const long NightPrice = 10; private const double LeaveHours = 12, SeesBed = 14, HostSeconds = 40;
    /// <summary>From this temper up they do not ask at all; from the second one up they fight with what they have at hand.</summary>
    public const double StrikesAtOnce = 65, TakesWeapon = 80;
    private sealed record Caught(Actor Who, string BedId) { public double For; }
    private Caught? host; private BrawlState? brawl; private long lookedAt = long.MinValue; private readonly Dictionary<string, int> hostAnger = new(StringComparer.Ordinal);
    private bool FistsOnly(Actor actor) => brawl is { } fight && fight.ActorId == actor.Id && fight.Armed != true;
    private string LeaveFlag(Actor actor) => "sleeps_by_leave_of_" + actor.CharacterId;

    /// <summary>Whoever lives in this room and is in it now.</summary>
    private Actor? HostIn(RoomDefinition room, double x, double z) => actors.Where(a => a.Alive && a.Id != PlayerId && a.Team != "hostile" && !IsBeast(a) && !IsCompanion(a) && a.X < 0 && RoomAt(a.X, a.Z)?.Id == room.Id && Distance(a.X, a.Z, x, z) <= SeesBed && LivesIn(a, room))
        .MinBy(a => Distance(a.X, a.Z, x, z));
    private bool LivesIn(Actor actor, RoomDefinition room)
    {
        bool In(double x, double z) => x < 0 && RoomAt(x, z)?.Id == room.Id;
        // Where the story moves people about, those who come here only as guests of a tavern do not count: they have a pose at a table.
        return Homes.TryGetValue(actor.Id, out var places) ? places.Any(p => In(p.X, p.Z) && p.Pose is null) : In(actor.HomeX, actor.HomeZ);
    }

    // ---------- Lying down ----------
    private void LieDown(Actor hero, Body bed)
    {
        if (CannotWait is { } why) { Event("error", why); return; }
        CombatMode = false; sitting = new() { Id = bed.Id, BackX = hero.X, BackZ = hero.Z }; (hero.X, hero.Z) = (bed.Shape.X, bed.Shape.Z); (hero.FacingX, hero.FacingZ) = (hero.FacingX < 0 ? -1 : 1, 0);
        // An evening's sleep is till morning, a day's one is eight hours.
        if (WorldHour is >= 19 or < 6) Wait(null, 7); else Wait(8, null);
    }

    // ---------- Found in the bed ----------
    private void KeepHost(double dt)
    {
        if (brawl is { } fight)
        {
            brawl = fight with { Left = Math.Max(0, fight.Left - dt) };
            if (Find(fight.ActorId) is not { Alive: true } one) brawl = null;
            else if (brawl.Left <= 0 || !Player.Alive || !SamePlace(one, Player) || Distance(one, Player) > SeesBed) { if (Player.Alive && brawl.Left > 0) Shout(one, "И чтоб духу твоего здесь не было!"); EndBrawl(one); }
        }
        if (activeDialogue?.DialogueId == HostTalk && (host is null || !host.Who.Alive || Distance(host.Who, Player) > 5 || Player.Action is "windup" or "active")) { AnswerHost("sorry"); return; }
        if (host is { } now)
        {
            now.For += dt; if (activeDialogue?.DialogueId == HostTalk) return;
            if (!now.Who.Alive || !SamePlace(now.Who, Player) || now.For > 20) { host = null; return; }
            if (sitting?.Id != now.BedId && Distance(now.Who, Player) > 4) { Shout(now.Who, "Вот так-то! И больше не лезь!"); host = null; return; }
            if (Distance(now.Who, Player) <= 2.4 && now.For > 1.2) Ask(now.Who);
            return;
        }
        if (Tick % 10 != 0 || brawl is not null || activeDialogue is not null || lawLevel > 0 || sitting is not { } seat || ThingOf(seat.Id) is not { Rule.Bed: true } bed || RoomAt(bed.Shape.X, bed.Shape.Z) is not { } room) return;
        if (HostIn(room, bed.Shape.X, bed.Shape.Z) is not { Scared: false } owner || flags.Contains(LeaveFlag(owner)) && Clock - flagTimes.GetValueOrDefault(LeaveFlag(owner), Clock) < LeaveHours * TicksPerHour) return;
        WakeUp("Вас разбудили."); Face(owner, Player.X, Player.Z); owner.Work = null; host = new(owner, seat.Id); var p = NatureOf(owner);
        if (Now(p.Temper) >= StrikesAtOnce && Now(p.Courage) >= 40) { Shout(owner, Words(owner, "strike")); host = null; StandUp(); StartBrawl(owner); } else Shout(owner, Words(owner, "find"));
        static double Now(long? value) => value ?? 0;
    }
    /// <summary>Their nature; what an old save does not know of it is taken from the author.</summary>
    private NpcPersonalityProfile NatureOf(Actor actor) => (ResolveNpcState(actor.Id) ?? ResolveNpcState(actor.CharacterId))?.Personality is { } known
        ? characters[actor.CharacterId].Personality is { } own ? known with { Kindness = known.Kindness ?? own.Kindness, Temper = known.Temper ?? own.Temper } : known : characters[actor.CharacterId].Personality ?? new() { Courage = 0, Greed = 0, Honesty = 0, Sociability = 0, Industriousness = 0, Curiosity = 0, Loyalty = 0, Suspicion = 0 };
    private void Ask(Actor owner)
    {
        StandUp(); Player.Order = "none"; Face(owner, Player.X, Player.Z); Face(Player, owner.X, owner.Z); var name = NameIn(owner); var text = Words(owner, "ask");
        activeDialogue = new()
        {
            DialogueId = HostTalk, NodeId = "ask", NpcId = owner.CharacterId, SpeakerId = owner.CharacterId, SpeakerName = name, Participants = [owner.CharacterId], PortraitAssetId = characters[owner.CharacterId].AssetId, Text = text,
            Choices = [new() { Id = "sorry", Text = "Прости, устал с дороги. Ухожу.", Available = true }, new() { Id = "pay", Text = $"Заплачу за ночлег: {NightPrice} золотых", Available = Gold >= NightPrice, LockedReason = Gold >= NightPrice ? null : "не хватает золота" }, new() { Id = "refuse", Text = "Отстань. Я тут сплю.", Available = true }]
        };
        Event("dialogue", $"{name}: {text}");
    }
    private void AnswerHost(string choice)
    {
        activeDialogue = null; if (host is not { Who: { Alive: true } owner }) { host = null; return; } host = null; var p = NatureOf(owner);
        void Leave() { flags.Add(LeaveFlag(owner)); flagTimes[LeaveFlag(owner)] = Clock; }
        switch (choice)
        {
            case "sorry": if (KindOne(p)) { Leave(); Speak(owner, Words(owner, "stay")); } else { Speak(owner, Words(owner, "go")); AdjustRelationship(owner.Id, PlayerId, trustDelta: -4, resentmentDelta: 4); } break;
            case "pay" when Gold >= NightPrice: Gold -= NightPrice; Leave(); Event("item", $"Заплачено: {NightPrice} золота."); Speak(owner, Words(owner, "paid")); break;
            case "refuse":
                AdjustRelationship(owner.Id, PlayerId, trustDelta: -12, respectDelta: -6, resentmentDelta: 14); Angers(owner, Words(owner, "strike"), Words(owner, "yield")); break;
        }
    }
    /// <summary>Fists, when it is in their nature; otherwise words. The second time patience is shorter.</summary>
    private void Angers(Actor owner, string strikes, string yields)
    {
        var times = hostAnger[owner.Id] = hostAnger.GetValueOrDefault(owner.Id) + 1; var p = NatureOf(owner);
        if (lawLevel == 0 && owner.Hp > owner.MaxHp * .6 && (Brawls(p) || times > 1 && p.Courage > 0)) { Shout(owner, strikes); StartBrawl(owner); } else Shout(owner, yields);
    }
    private void StartBrawl(Actor owner)
    {
        if (brawl is not null) return;
        CancelWindup(owner); owner.Work = null; owner.Way = null; owner.Gesture = null; owner.Team = "hostile"; owner.LastTargetId = PlayerId;
        brawl = new() { ActorId = owner.Id, Left = HostSeconds, Armed = (NatureOf(owner).Temper ?? 0) >= TakesWeapon && characters[owner.CharacterId].WeaponItemId is not null ? true : null };
    }
    private void EndBrawl(Actor owner) { brawl = null; Calm(owner); }
    /// <summary>What the one of the house is doing about the guest. False when it is none of their business.</summary>
    private bool HostBrain(Actor actor, double dt)
    {
        if (brawl?.ActorId == actor.Id) { if (Player.Alive) Fight(actor, characters[actor.CharacterId], Player, dt); return true; }
        if (host?.Who != actor) return false;
        if (actor.Action == "idle") { if (Distance(actor, Player) > 2.1 && host.For > .8) { if (!GoTo(actor, Player.X, Player.Z, dt * 1.3) && Distance(actor, Player) < 4.5) Ask(actor); } else Face(actor, Player.X, Player.Z); }
        return true;
    }
    /// <summary>A brawl in a house stops short of death. True when this blow ends it.</summary>
    private bool EndsHostFight(Actor attacker, Actor target)
    {
        if (attacker.Id == PlayerId && target.Id == brawl!.ActorId)
        {
            target.Hp = Math.Max(1, Math.Min(target.Hp, target.MaxHp * GivesUpBelow)); EndBrawl(target); flags.Add(LeaveFlag(target)); flagTimes[LeaveFlag(target)] = Clock; Shout(target, "Хватит, хватит! Спи где хочешь, только не бей!");
            AdjustRelationship(target.Id, PlayerId, fearDelta: 40, resentmentDelta: 20); if (Player.Order == "attack") Player.Order = "none"; Player.Held = Player.Pressed = false; return true;
        }
        if (target.Id == PlayerId && attacker.Id == brawl!.ActorId && brawl.Armed != true)
        {
            target.Hp = Math.Max(1, Math.Min(target.Hp, target.MaxHp * GivesUpBelow)); EndBrawl(attacker); Shout(attacker, "То-то же! Проваливай из моего дома!"); return true;
        }
        return false;
    }

    // ---------- Their things ----------
    private void HostSeesHarm(Body body, bool broken)
    {
        if (body.HomeX >= 0 || Player.X >= 0 || brawl is not null || host is not null || RoomAt(Player.X, Player.Z) is not { } room || HostIn(room, Player.X, Player.Z) is not { } owner) return;
        if (!broken) { if (Tick - lookedAt > 120) { lookedAt = Tick; Face(owner, Player.X, Player.Z); Shout(owner, Words(owner, "crack")); } return; }
        lookedAt = Tick; AdjustRelationship(owner.Id, PlayerId, trustDelta: -8, resentmentDelta: 10); Face(owner, Player.X, Player.Z); Angers(owner, "Ах ты ж! Моё добро ломать?! Получай!", Words(owner, "broke"));
    }

    // ---------- In their own words ----------
    private static bool KindOne(NpcPersonalityProfile p) => (p.Kindness ?? 0) >= 35;
    /// <summary>The manner of a person: furious, kind, timid, distrustful or plain.</summary>
    public static string MannerOf(NpcPersonalityProfile p) => (p.Temper ?? 0) >= 45 ? "hot" : KindOne(p) ? "kind" : p.Courage <= 5 ? "shy" : p.Suspicion >= 45 ? "wary" : "plain";
    /// <summary>What is said to a stranger in the bed: by the occasion and the manner; one of several, so that neighbours do not repeat each other.</summary>
    public static readonly IReadOnlyDictionary<(string Occasion, string Manner), string[]> HostWords = new Dictionary<(string, string), string[]>
    {
        [("find", "hot")] = ["Это что ещё за херня?!", "Ты совсем охренел?! А ну встал!"], [("find", "kind")] = ["Ой! А ты кто такой?", "Батюшки, да тут спят!"], [("find", "shy")] = ["А-а! Кто здесь?!", "Не подходи! То есть… ты чего тут?"],
        [("find", "wary")] = ["Так. А это ещё кто?", "Знал ведь, что дверь надо запирать!"], [("find", "plain")] = ["Эй! Это моя кровать!", "Это что такое? Подъём!"],
        [("ask", "hot")] = ["Ты как тут оказался, рожа? Говори быстро, пока я добрый. А я не добрый.", "Это мой дом и моя постель! Считаю до трёх. Два уже было."], [("ask", "kind")] = ["Ты как сюда попал, горемычный? Замёрз, что ли? Хоть бы постучал.", "Напугал до смерти. Случилось что? Почему у меня спишь?"],
        [("ask", "shy")] = ["Ты… ты как тут оказался? Бери что хочешь, только не трогай меня.", "Я сейчас закричу. Наверное. Ты кто?"], [("ask", "wary")] = ["Как вошёл? Кто послал? Карманы покажи.", "Ты как тут оказался? И что успел взять, пока я не видел твоей рожи?"],
        [("ask", "plain")] = ["Ты как тут оказался? У нас, вообще-то, в чужие постели не ложатся.", "Сапоги хоть снял? Ладно, шутки в сторону: что ты тут делаешь?"],
        [("stay", "")] = ["Да лежи уж, раз так устал. Утром каши дам.", "Ну спи, спи. Не на улицу же тебя гнать."], [("go", "")] = ["Вот и ступай. Дверь там же, где была.", "Иди, иди. И простыню за тобой теперь стирать."], [("go", "hot")] = ["Бегом отсюда! Ещё раз увижу, ноги выдерну!"],
        [("paid", "")] = ["Другое дело. Спи до утра, только не храпи.", "За деньги хоть с сапогами. Нет, сапоги сними."], [("strike", "")] = ["Ну всё, сам напросился!", "Сейчас я тебя разбужу по-настоящему!"], [("strike", "hot")] = ["Убью, скотина! Из моей постели!", "Ах ты морда наглая! Получай!"],
        [("yield", "")] = ["Вот ведь наглец… Всем расскажу, какой ты гость!", "Чтоб тебе клопы спать не дали!"], [("yield", "shy")] = ["Хорошо-хорошо, лежи! Я на лавке…"], [("crack", "")] = ["Эй! Не трожь мебель!", "Ты что творишь? Это денег стоит!"], [("broke", "")] = ["Сломал! Кто мне теперь за это заплатит?!", "Ну вот. Опять плотника звать…"],
    };
    private string Words(Actor owner, string occasion)
    {
        var manner = MannerOf(NatureOf(owner)); var lines = HostWords.GetValueOrDefault((occasion, manner)) ?? HostWords[(occasion, "")]; var seed = 0; foreach (var letter in owner.CharacterId) seed = (seed * 31 + letter) % 10007;
        return lines[seed % lines.Length];
    }
}
