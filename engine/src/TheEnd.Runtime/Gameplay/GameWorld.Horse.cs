using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// The hero's horse: bought from a groom, ridden, called, fought from, with bags of its own. It is not among the actors: nobody hunts it and it cannot
/// be killed. While the hero rides, the hero's place is the horse's; whatever takes the hero elsewhere (a door, an arena, a defeat) leaves it where it stood.
/// </summary>
public sealed partial class GameWorld
{
    public const string StableTalk = "stable", MountOrder = "mount";
    /// <summary>From how near one gets into the saddle and reaches the bags; farther than this a called horse comes running from beyond the screen. Metres.</summary>
    public const double MountReach = 1.9, SaddlebagReach = 3.5, CallFar = 34, CallFrom = 24;
    /// <summary>A blow from a galloping horse is so much stronger, and for so long after the gallop, seconds.</summary>
    public const double ChargeFactor = 1.35, ChargeLasts = .8;
    public const int HorseNameMost = 24;
    private const double CallPatience = 12, Beside2 = 2.4;
    private sealed class Steed { public required Actor Body; public required string BreedId, Name; public List<string> Gear = []; public List<ItemStack> Bag = []; public bool Called; public double CalledFor; }
    private Steed? steed; private bool riding; private double chargeFor; private string? stableNpcId;
    public bool Riding => riding;

    private Steed NewSteed(string breed, string name, double x, double z) => new() { BreedId = breed, Name = name, Body = new() { Id = "horse", CharacterId = Player.CharacterId, Team = "neutral", X = x, Z = z, HomeX = x, HomeZ = z } };
    private IEnumerable<HorseGear> GearNow => steed?.Gear.Select(Stables.GearOf).OfType<HorseGear>() ?? [];
    private static (int Places, double Kg) Holds(string breed, IEnumerable<string> gear)
    {
        var own = Stables.BreedOf(breed); var bags = gear.Select(Stables.GearOf).OfType<HorseGear>().ToList(); return ((own?.Places ?? 0) + bags.Sum(g => g.Places), (own?.Kg ?? 0) + bags.Sum(g => g.Kg));
    }
    /// <summary>How many places the bags of this horse have, and how many kilograms they hold.</summary>
    public static (int Places, double Kg) SaddlebagOf(HorseState horse) => Holds(horse.BreedId, horse.Gear);

    /// <summary>How fast somebody goes on four legs, metres a second; null for those on their own two.</summary>
    private double? RideSpeed(Actor actor)
    {
        if (steed is not { } horse || Stables.BreedOf(horse.BreedId) is not { } breed) return null;
        var gear = GearNow.Aggregate(1.0, (speed, g) => speed * g.Speed);
        return actor == horse.Body ? breed.Gallop * gear * .85 : riding && actor.Id == PlayerId ? (sneakAsked ? 2 : MayRun(actor) ? breed.Gallop : breed.Trot) * gear * GuardMoveFactor(actor) : null;
    }
    private double ChargeNow(Actor actor) => riding && actor.Id == PlayerId && chargeFor > 0 ? ChargeFactor + GearNow.Sum(g => g.Charge) : 1;
    private double HorseGuard(Actor target) => riding && target.Id == PlayerId ? GearNow.Sum(g => g.Guard) : 0;

    /// <summary>What cannot be done from the saddle: some of it is refused, for the rest the hero gets off by themselves. True when the order is refused.</summary>
    private bool FromSaddle(PlayerInput input)
    {
        if (!riding) return false;
        switch (input.Type)
        {
            case "dodge": Event("error", "Верхом в сторону не отскочить."); return true;
            case "cast" when input.SkillId is { } id && skills.TryGetValue(id, out var skill) && skill.Shape is Leap or Slam or SkillBlow.Spin or SkillBlow.Lunge or SkillRules.Bash or "dash": Event("error", $"{skill.Name}: сначала слезьте с коня (H)."); return true;
            case "openDoor" or "knockDoor" or "leaveRoom" or "sitThing" or "sleepThing" or "liftThing" or "smashThing" or "drinkThing" or "workBed" or "workYard" or "giveSheaves" or "pickPlant" or "takeStock": GetOff(); return false;
            default: return false;
        }
    }
    private bool Outside(Actor actor) => actor.X >= 0 && actor.Up <= 0 && actor.ArenaRunId is null;

    // ---------- Up and down ----------
    private void OrderMount(Actor hero)
    {
        if (!hero.Alive || riding) return;
        if (steed is not { } horse) { Event("error", "У вас нет коня. Его продаёт конюх."); return; }
        if (carrying is not null) { Say("Руки заняты: бросьте или поставьте."); return; }
        if (!Outside(hero)) { Event("error", "Здесь в седло не сесть."); return; }
        if (Distance(hero, horse.Body) > CallFar) { CallHorse(); return; }
        CancelWindup(hero); hero.Order = MountOrder; hero.OrderTargetId = null;
    }
    private void MountOrders(Actor hero, double dt)
    {
        if (steed is not { } horse || riding) { hero.Order = "none"; return; }
        if (Distance(hero, horse.Body) > MountReach)
        {
            if (hero.Action != "idle" || GoTo(hero, horse.Body.X, horse.Body.Z, dt)) return;
            if (Distance(hero, horse.Body) > MountReach + .8) { hero.Order = "none"; Event("error", $"К коню не подойти. Подзовите его."); return; }
        }
        hero.Order = "none"; hero.Way = null; (hero.X, hero.Z) = (horse.Body.X, horse.Body.Z); riding = true; horse.Called = false; Event("info", $"{horse.Name}: вы в седле. H — слезть, Shift — галоп.");
    }
    private void GetOff(string? told = null)
    {
        if (!riding || steed is not { } horse) return;
        riding = false; horse.Body.Moving = false; chargeFor = 0; var hero = Player; if (hero.Order == "move") hero.Order = "none"; hero.Way = null;
        // Down on the near side, where both are seen.
        foreach (var (dx, dz) in ((double, double)[])[(0, .9), (.9, .6), (-.9, .6), (1.1, 0), (-1.1, 0), (0, -.9)]) if (CanStand(hero, hero.X + dx, hero.Z + dz)) { hero.X += dx; hero.Z += dz; break; }
        if (told is not null) Event("info", told);
    }

    // ---------- Calling ----------
    private void CallHorse()
    {
        var hero = Player; if (!hero.Alive) return;
        if (steed is not { } horse) { Event("error", "У вас нет коня. Его продаёт конюх."); return; }
        if (riding) return;
        if (!Outside(hero)) { Event("error", "Сюда конь не придёт."); return; }
        if (Distance(hero, horse.Body) <= Beside2) { Event("info", $"{horse.Name} уже рядом."); return; }
        if (Distance(hero, horse.Body) > CallFar)
        {
            // From beyond the edge of the screen, by a way it can really run.
            (double X, double Z)? from = null;
            for (var far = CallFrom; far >= 3 && from is null; far -= far > 12 ? 4 : 2)
                for (var i = 0; i < 16 && from is null; i++)
                {
                    var at = i * Math.Tau / 16 + serial; double x = hero.X + Math.Cos(at) * far, z = hero.Z + Math.Sin(at) * far;
                    if (x >= 0 && WalkClear(hero, hero.X, hero.Z, x, z)) from = (x, z);
                }
            if (from is not { } place) { Event("error", "Коню сюда не пройти."); return; }
            (horse.Body.X, horse.Body.Z) = place;
        }
        horse.Called = true; horse.CalledFor = 0; horse.Body.Way = null; horse.Body.Look = null; Event("info", $"Вы свистнули: {horse.Name} бежит к вам.");
    }
    /// <summary>The horse after everybody has moved. Runs in every part of a tick.</summary>
    private void KeepHorse(double dt)
    {
        if (chargeFor > 0) chargeFor -= dt;
        if (steed is not { } horse) { riding = false; return; }
        var (hero, body) = (Player, horse.Body); body.Moving = false;
        if (riding)
        {
            // A door, an arena, a defeat: the hero is somewhere else at once, the horse stays.
            if (!hero.Alive || !Outside(hero) || Distance(hero, body) > 3 || sitting is not null || carrying is not null) { riding = false; chargeFor = 0; return; }
            body.Moving = hero.Moving; (body.X, body.Z) = (hero.X, hero.Z);
            if (hero.Moving) (body.FacingX, body.FacingZ) = (hero.FacingX, hero.FacingZ);
            if (Sprinting) chargeFor = ChargeLasts;
            if (hero.Down && GearNow.All(g => g.Slot != Stables.Saddle)) { riding = false; chargeFor = 0; Event("info", "Вас выбили из седла."); }
            return;
        }
        if (!horse.Called) return;
        if (!hero.Alive || !Outside(hero)) { horse.Called = false; return; }
        if (Distance(hero, body) <= Beside2) { horse.Called = false; return; }
        if ((horse.CalledFor += dt) > CallPatience || !GoTo(body, hero.X, hero.Z, dt) && horse.CalledFor > 1)
        {
            // Stuck behind something: it finds its own way, as horses do.
            foreach (var (dx, dz) in ((double, double)[])[(1.6, 0), (-1.6, 0), (0, 1.4), (0, -1.4), (0, 0)]) if (CanStand(body, hero.X + dx, hero.Z + dz)) { (body.X, body.Z) = (hero.X + dx, hero.Z + dz); break; }
            horse.Called = false;
        }
    }

    // ---------- The groom ----------
    private void AskGroom(Actor groom)
    {
        var who = characters[groom.CharacterId]; Face(groom, Player.X, Player.Z); var gear = who.ShopItemIds.Any(id => Stables.GearOf(id) is not null);
        var text = steed is { } horse ? $"А, {horse.Name}! Помнит меня, гляди-ка. Ну, с чем пришёл?" : "Здравствуй, путник. Лошади у меня крепкие, сам растил. Хочешь купить?";
        activeDialogue = new()
        {
            DialogueId = StableTalk, NodeId = "ask", NpcId = groom.CharacterId, SpeakerId = groom.CharacterId, SpeakerName = who.Name, Participants = [groom.CharacterId], PortraitAssetId = who.AssetId, Text = text,
            Choices = [new() { Id = "horse", Text = steed is null ? "Да, хочу купить лошадь." : "Хочу другую лошадь.", Available = true }, .. gear ? new[] { new ActiveDialogueChoiceView { Id = "gear", Text = "Покажи сумки и снаряжение.", Available = true } } : [], new() { Id = "bye", Text = "Пока просто смотрю.", Available = true }]
        };
        talkNear = true; Event("dialogue", $"{who.Name}: {text}");
    }
    private void AnswerGroom(string choice)
    {
        var id = activeDialogue?.NpcId; activeDialogue = null; talkNear = false; if (id is null || Talker(id) is not { Alive: true } groom) return;
        switch (choice)
        {
            case "horse": stableNpcId = groom.Id; ShopNpcId = null; Event("dialogue", $"{characters[groom.CharacterId].Name}: Какую тебе? Смотри, вон они сено жуют."); break;
            case "gear": stableNpcId = null; OpenShop(groom); break;
        }
    }
    private void KeepStable()
    {
        if (stableNpcId is { } id && (Find(id) is not { Alive: true } groom || !Player.Alive || Distance(Player, groom) > ShopReach)) stableNpcId = null;
    }
    private static string HorseName(string? asked, Breed breed)
    {
        var name = new string([.. (asked ?? "").Where(c => !char.IsControl(c))]).Trim(); return name.Length == 0 ? breed.Usual : name.Length > HorseNameMost ? name[..HorseNameMost].TrimEnd() : name;
    }
    /// <summary>What the groom gives for the horse the hero has: half of what it costs.</summary>
    public long HorseWorth => steed is { } horse && items.TryGetValue(horse.BreedId, out var known) ? known.Price / 2 : 0;
    private void BuyHorse(string? id, string? asked)
    {
        if (stableNpcId is not { } at || Find(at) is not { Alive: true } groom) { Event("error", "Конюха рядом нет."); return; }
        if (Stables.BreedOf(id) is not { } breed || !characters[groom.CharacterId].ShopItemIds.Contains(breed.Id) || !items.TryGetValue(breed.Id, out var item)) { Event("error", "Такой лошади здесь нет."); return; }
        if (steed?.BreedId == breed.Id) { Event("error", "Такая лошадь у вас уже есть."); return; }
        var back = HorseWorth; var price = Marked(item.Price, MarkupOf(groom));
        if (Gold + back < price) { Event("error", $"Не хватает золота: {item.Name} стоит {price}, у вас {Gold}."); return; }
        if (steed is { } old && Holds(breed.Id, old.Gear) is var holds && (old.Bag.Count > holds.Places || InventoryRules.Grams(old.Bag) > holds.Kg * 1000)) { Event("error", "Сначала разгрузите сумки: на новой лошади всё не поместится."); return; }
        if (riding) GetOff(); var before = steed; var hero = Player; double x = hero.X, z = hero.Z;
        foreach (var (dx, dz) in ((double, double)[])[(1.8, .4), (-1.8, .4), (0, 1.8), (1.4, -1.2), (-1.4, -1.2), (0, -1.8)]) if (CanStand(hero, hero.X + dx, hero.Z + dz)) { (x, z) = (hero.X + dx, hero.Z + dz); break; }
        Gold -= price - back; steed = NewSteed(breed.Id, HorseName(asked, breed), x, z); if (before is not null) { steed.Gear = before.Gear; steed.Bag = before.Bag; }
        stableNpcId = null; Event("item", $"Куплено за {price} золота: {steed.Name}, {item.Name.ToLowerInvariant()}{(back > 0 ? $". За прежнюю лошадь вам вернули {back}" : "")}."); Speak(groom, "Береги её, и она тебя вынесет.");
    }
    private void BuyGear(Actor trader, HorseGear gear, ItemDefinition item)
    {
        if (steed is not { } horse) { Event("error", "Сначала нужна лошадь."); return; }
        if (horse.Gear.Contains(gear.Id)) { Event("error", $"{item.Name}: у вашей лошади это уже есть."); return; }
        var price = Marked(item.Price, MarkupOf(trader)); if (Gold < price) { Event("error", $"Не хватает золота: {item.Name} стоит {price}, у вас {Gold}."); return; }
        var after = horse.Gear.Where(g => Stables.GearOf(g)?.Slot != gear.Slot).Append(gear.Id).ToList(); var holds = Holds(horse.BreedId, after);
        if (horse.Bag.Count > holds.Places || InventoryRules.Grams(horse.Bag) > holds.Kg * 1000) { Event("error", "Сначала разгрузите прежние сумки: в эти всё не войдёт."); return; }
        Gold -= price; horse.Gear = after; Event("item", $"Куплено за {price} золота: {item.Name}. {horse.Name} уже в обновке.");
    }
    private void NameHorse(string? asked)
    {
        if (steed is not { } horse || Stables.BreedOf(horse.BreedId) is not { } breed || string.IsNullOrWhiteSpace(asked)) return;
        horse.Name = HorseName(asked, breed); Event("info", $"Теперь вашего коня зовут {horse.Name}.");
    }

    // ---------- The bags ----------
    private bool AtSaddlebag()
    {
        if (steed is not { } horse) { Event("error", "У вас нет коня."); return false; }
        if (riding || Outside(Player) && Distance(Player, horse.Body) <= SaddlebagReach) return true;
        Event("error", $"{horse.Name} слишком далеко: подзовите его."); return false;
    }
    private void PackHorse(string id, long? index, long quantity)
    {
        if (!AtSaddlebag()) return; var at = StackAt(id, index); if (at < 0 || !items.TryGetValue(id, out var item)) return;
        if (item.Kind == "quest") { Event("error", $"«{item.Name}» лучше держать при себе."); return; }
        var (places, kg) = Holds(steed!.BreedId, steed.Gear); if (places == 0) { Event("error", "На лошади нет сумок. Их продаёт конюх."); return; }
        var limit = carry.StackOf(item); var stack = bag[at]; var room = steed.Bag.Where(s => InventoryRules.Same(s, stack)).Sum(s => Math.Max(0, limit - s.Quantity)) + Math.Max(0, places - steed.Bag.Count) * limit;
        var lift = stack.MassGrams == 0 ? long.MaxValue : Math.Max(0, ((long)(kg * 1000) - InventoryRules.Grams(steed.Bag)) / stack.MassGrams); var many = Math.Min(Math.Min(quantity, stack.Quantity), Math.Min(room, lift));
        if (many <= 0) { Event("error", lift <= 0 ? "Для лошади это слишком тяжело." : "В седельных сумках нет места."); return; }
        var moved = InventoryRules.Take(bag, at, many); InventoryRules.Put(steed.Bag, moved, limit); Event("item", $"В седельные сумки: {Told(moved)}."); RecheckQuests();
    }
    private void UnpackHorse(string id, long? index, long quantity)
    {
        if (!AtSaddlebag()) return; var at = index is { } i && i < steed!.Bag.Count && steed.Bag[(int)i].ItemId == id ? (int)i : steed!.Bag.FindIndex(s => s.ItemId == id); if (at < 0) return;
        var wanted = steed.Bag[at] with { Quantity = Math.Min(quantity, steed.Bag[at].Quantity) }; var many = Fits(wanted); if (many <= 0) { Event("error", $"Не взять «{items[id].Name}»: {WhyNot(wanted)}."); return; }
        var moved = InventoryRules.Take(steed.Bag, at, many); InventoryRules.Put(bag, moved, carry.StackOf(items[id])); Event("item", $"Из седельных сумок: {Told(moved)}."); RecheckQuests();
    }

    // ---------- Saves ----------
    private HorseState? HorseNow() => steed is not { } horse ? null : new()
    {
        BreedId = horse.BreedId, Name = horse.Name, Gear = [.. horse.Gear], X = horse.Body.X, Z = horse.Body.Z, FacingX = Math.Clamp(horse.Body.FacingX, -1, 1), FacingZ = Math.Clamp(horse.Body.FacingZ, -1, 1), Mounted = riding,
        Moving = horse.Body.Moving ? true : null, Called = horse.Called ? true : null, Stacks = [.. horse.Bag]
    };
    private void RestoreHorse(GameWorldState state)
    {
        steed = null; riding = false; chargeFor = 0; stableNpcId = state.StableNpcId;
        if (state.Horse is not { } saved || Stables.BreedOf(saved.BreedId) is null) return;
        steed = NewSteed(saved.BreedId, saved.Name, saved.X, saved.Z); (steed.Body.FacingX, steed.Body.FacingZ, steed.Called) = (saved.FacingX, saved.FacingZ, saved.Called == true);
        steed.Gear = [.. saved.Gear.Where(g => Stables.GearOf(g) is not null)]; steed.Bag = [.. saved.Stacks.Where(s => items.ContainsKey(s.ItemId)).Select(Known)]; riding = saved.Mounted;
    }
}
