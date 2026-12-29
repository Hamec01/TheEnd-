using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// A guard who has heard that things go missing may ask a stranger who is leaving to show what they carry. Nothing here is certain: the guard has to
/// see the hero go with their own eyes, has to think of it, has to catch up, and has to know the thing for a stolen one. What is in the bag the guard
/// learns only by looking: the honest are stopped too. Whoever goes while the guard is on the far side of the village just goes.
/// </summary>
public sealed partial class GameWorld
{
    public const string SearchTalk = "search";
    public const string Notices = "notices", Follows = "follows", AsksBag = "asks", Insists = "insists", LetsBe = "rests";
    /// <summary>How long a guard runs after one who leaves, how long it thinks no more of it, how long an open bag is good for, seconds.</summary>
    private const double FollowsFor = 14, LetsBeFor = 60, TrustsFor = 360;
    /// <summary>How far round the painted land and the doors one is still in the village, how far ahead one's way is judged, and from how far a guard by day sees who goes, metres.</summary>
    private const double WatchSees = 22, VillageEdge = 5, DoorEdge = 11, LooksAhead = 6;
    private readonly Dictionary<string, BagSearch> searches = new(StringComparer.Ordinal);
    private (double X, double Z)? wasAt;

    private NpcSocialState? MindOf(Actor actor) => ResolveNpcState(actor.Id) ?? ResolveNpcState(actor.CharacterId);
    /// <summary>The last place in the village that way where one can stand, or null.</summary>
    private (double X, double Z)? EdgeOf(Village village, double turn)
    {
        (double X, double Z)? last = null; var (dx, dz) = (Math.Cos(turn), Math.Sin(turn));
        for (var far = 4; far < 120; far++) { double x = village.Square.X + dx * far, z = village.Square.Z + dz * far; if (!InVillage(village, x, z)) break; if (CanStand(x, z)) last = (x, z); }
        return last;
    }
    /// <summary>A guard on watch does not stare at one spot: every two seconds it looks another way.</summary>
    private void LookAbout(Actor guard)
    {
        if (guard.Action != "idle" || Talking(guard.Id) || Distance(guard.X, guard.Z, guard.HomeX, guard.HomeZ) > .5) return;
        var turn = Chance(Tick / 60, StableHash(guard.Id), 65) * Math.Tau / 100; Face(guard, guard.X + Math.Cos(turn) * 5, guard.Z + Math.Sin(turn) * 5);
    }
    private bool InVillage(Village village, double x, double z) => (village.Land.Range.Empty ? village.Land.Den : village.Land.Range).Near(x, z, VillageEdge) || village.Homes.Any(d => StepOf(d) is var (sx, sz) && Distance(sx, sz, x, z) < DoorEdge);
    /// <summary>The village the hero is walking out of right now, judged by the last second of the way, or null.</summary>
    private Village? Leaving()
    {
        var (x, z) = (Player.X, Player.Z); var before = wasAt; wasAt = (x, z); if (before is not { } old) return null;
        var far = Distance(old.X, old.Z, x, z); if (far is < .8 or > 12) return null; var (dx, dz) = ((x - old.X) / far, (z - old.Z) / far);
        return Villages.Find(v => InVillage(v, old.X, old.Z) && !InVillage(v, x + dx * LooksAhead, z + dz * LooksAhead) && Distance(v.Square.X, v.Square.Z, x, z) > Distance(v.Square.X, v.Square.Z, old.X, old.Z));
    }
    /// <summary>How likely this guard is to go after one who leaves, 0..1: by character, by what is known, by what the two are to each other.</summary>
    public static double SearchChance(NpcPersonalityProfile p, double trust, bool knownThief, bool refusedBefore, bool laden) =>
        Math.Clamp(.3 + p.Suspicion * .003 + p.Loyalty * .002 - trust * .005 + (knownThief ? .3 : 0) + (refusedBefore ? .2 : 0) + (laden ? .12 : 0), .05, .95);

    /// <summary>Every second: somebody may think of looking into the bag of one who goes away.</summary>
    private void SearchForThief()
    {
        if (thefts.Count > 0) thefts.RemoveAll(t => Clock - t.At > TheftsForgotten * 24L * TicksPerHour);
        foreach (var (id, search) in searches.ToList()) if (search.Stage == LetsBe) { if (search.Left <= 1) searches.Remove(id); else searches[id] = search with { Left = search.Left - 1 }; }
        if (Waiting || !Player.Alive || Player.ArenaRunId is not null) { wasAt = null; return; }
        if (Leaving() is not { } village || lawLevel > 0 || activeDialogue is not null || searches.Values.Any(s => s.Stage != LetsBe)) return;
        var town = village.Land.Habitat.Id; if (!thefts.Any(t => WordCame(t, town))) return; var famed = ThiefFame(town) >= SpokenOf;
        foreach (var guard in actors)
        {
            if (!IsGuard(guard) || !guard.Alive || guard.Team == "hostile" || guard.Action != "idle" || guard.Quarry is not null || searches.ContainsKey(guard.Id) || Talking(guard.Id) || HomeTown(guard) != town || !Witnesses(guard, WatchSees) || MindOf(guard) is not { } mind) continue;
            var thief = famed || Knows(mind.NpcId, "hero_stole"); if (!thief && !Knows(mind.NpcId, "stock_stolen")) continue;
            var trust = GetRelationship(mind.NpcId, PlayerId).Trust ?? 0; var laden = bag.Sum(s => s.Quantity) >= 12;
            // One look, one thought: what the guard has let pass once it does not weigh again every second.
            searches[guard.Id] = Dice(91) < SearchChance(mind.Personality, trust, thief, Knows(mind.NpcId, "hero_refused"), laden)
                ? new() { GuardId = guard.Id, Stage = Notices, Left = .5 + 1.5 * Dice(93) } : new() { GuardId = guard.Id, Stage = LetsBe, Left = LetsBeFor };
            if (searches[guard.Id].Stage == Notices) return;
        }
    }
    private void Rest(Actor guard, double seconds) { searches[guard.Id] = new() { GuardId = guard.Id, Stage = LetsBe, Left = seconds }; guard.GoesHome = true; guard.Way = null; if (activeDialogue?.DialogueId == SearchTalk) activeDialogue = null; }

    /// <summary>What a guard does who wants to see the bag. False when it wants nothing.</summary>
    private bool InspectsBag(Actor guard, double dt)
    {
        if (searches.Count == 0 || searches.GetValueOrDefault(guard.Id) is not { } search || search.Stage == LetsBe) return false; var hero = Player;
        if (!hero.Alive || hero.ArenaRunId is not null || lawLevel > 0 || guard.Team == "hostile" || (guard.X < 0) != (hero.X < 0)) { Rest(guard, LetsBeFor); return false; }
        guard.GoesHome = true; // Its own place does not call it back while it is busy with this.
        if (search.Stage is AsksBag or Insists)
        {
            // To walk off or to draw a blow is an answer too.
            if (activeDialogue?.DialogueId != SearchTalk || Distance(guard, hero) > 5 || hero.Action is "windup" or "active") { RefuseSearch(guard, search, walked: true); return true; }
            Face(guard, hero.X, hero.Z); return true;
        }
        var sees = Witnesses(guard, WatchSees); var left = search.Left - dt * (search.Stage == Follows && !sees ? 4 : 1); searches[guard.Id] = search = search with { Left = Math.Max(0, left) };
        if (search.Stage == Notices)
        {
            if (left > 0 && sees) { Face(guard, hero.X, hero.Z); return true; } // Stops and looks after the hero until the thought is ripe.
            if (!sees || Defends(guard, 0) is not null) { Rest(guard, LetsBeFor); return false; }
            searches[guard.Id] = search with { Stage = Follows, Left = FollowsFor }; Face(guard, hero.X, hero.Z); Shout(guard, KnowsAny(guard, "hero_stole") ? "Эй, а ну постой!" : "Постойте, уважаемый! Одну минуту!"); return true;
        }
        if (left <= 0 || Distance(guard.X, guard.Z, guard.HomeX, guard.HomeZ) > GuardLeash)
        {
            // It was only a request: nobody is wanted for not having heard it. But it is remembered.
            if (Distance(guard, hero) < CallHeard) Shout(guard, "Ушёл… Ну, в другой раз."); if (MindOf(guard) is { } mind) AdjustRelationship(mind.NpcId, PlayerId, trustDelta: -4); Rest(guard, LetsBeFor); return true;
        }
        if (Distance(guard, hero) > SpeaksNear) { if (guard.Action == "idle") GoTo(guard, hero.X, hero.Z, dt * GuardHurry); return true; }
        if (activeDialogue is null && ShopNpcId is null) AskBag(guard, insists: false); else Face(guard, hero.X, hero.Z);
        return true;
    }
    private void AskBag(Actor guard, bool insists)
    {
        Face(guard, Player.X, Player.Z); CancelWindup(Player); Player.Order = "none"; Player.Pressed = false; searches[guard.Id] = new() { GuardId = guard.Id, Stage = insists ? Insists : AsksBag, Left = 0 };
        var name = characters[guard.CharacterId].Name; var text = insists ? "Тогда я настаиваю. Честному человеку прятать нечего." : KnowsAny(guard, "hero_stole") ? "Про вас нехорошее говорят. Покажите-ка, что несёте." : "Извините, но не могли бы вы показать ваше снаряжение? У людей со двора добро пропадает.";
        activeDialogue = new()
        {
            DialogueId = SearchTalk, NodeId = insists ? "insist" : "ask", NpcId = guard.CharacterId, SpeakerId = guard.CharacterId, SpeakerName = name, Participants = [guard.CharacterId], PortraitAssetId = characters[guard.CharacterId].AssetId, Text = text,
            Choices = [new() { Id = "show", Text = "Показать сумку", Available = true }, new() { Id = "refuse", Text = insists ? "Нет. Дайте пройти" : "Это моё дело, что я несу", Available = true }]
        };
        Event("dialogue", $"{name}: {text}");
    }
    private void AnswerSearch(string choice)
    {
        var search = searches.Values.FirstOrDefault(s => s.Stage is AsksBag or Insists); if (search is null || Find(search.GuardId) is not { Alive: true } guard) { activeDialogue = null; return; }
        if (choice == "refuse") { RefuseSearch(guard, search, walked: false); return; }
        if (choice != "show" || MindOf(guard) is not { } mind) return; activeDialogue = null; var town = HomeTown(guard); var thief = Knows(mind.NpcId, "hero_stole");
        // Only what is missed here, or what word has come of, can be known for stolen; and grain looks like grain: the eye may slip.
        var theft = town is null ? null : thefts.Find(t => WordCame(t, town) && StolenFrom(t.Owner, t.ItemId) > 0);
        if (theft is not null && Dice(97) < Math.Clamp(.6 + mind.Personality.Suspicion * .003 + (thief ? .3 : 0), 0, 1))
        {
            Speak(guard, $"А это чьё? {items[theft.ItemId].Name}… Такое на днях со двора пропало!"); searches.Remove(guard.Id);
            Put(theft = theft with { Stage = theft.Stage == Missed ? KnownTheft : theft.Stage, Proven = true }); Convince(guard, theft, saw: false); Summon(guard, theft); return;
        }
        Speak(guard, "Всё в порядке. Простите за беспокойство, доброй дороги."); AdjustRelationship(mind.NpcId, PlayerId, trustDelta: 5, respectDelta: 3); Rest(guard, TrustsFor);
        foreach (var other in actors) if (other != guard && other.Alive && IsGuard(other) && HomeTown(other) == town) searches[other.Id] = new() { GuardId = other.Id, Stage = LetsBe, Left = TrustsFor }; // They tell each other.
    }
    /// <summary>A strict guard asks a second time. To refuse is no crime, but one is remembered for it; a known thief is taken at once.</summary>
    private void RefuseSearch(Actor guard, BagSearch search, bool walked)
    {
        activeDialogue = null; if (MindOf(guard) is not { } mind) { Rest(guard, LetsBeFor); return; } var p = mind.Personality; var town = HomeTown(guard);
        if (Knows(mind.NpcId, "hero_stole") && thefts.Find(t => town is not null && WordCame(t, town) && t.Proven == true) is { } theft) { Rest(guard, LetsBeFor); Summon(guard, theft); return; }
        if (!walked && search.Stage == AsksBag && p.Loyalty + p.Suspicion > 90) { AskBag(guard, insists: true); return; }
        Speak(guard, walked ? "Вот как… Запомню." : "Дело ваше. Но я вас запомнил."); Learn(mind.NpcId, "hero_refused", "hero"); AdjustRelationship(mind.NpcId, PlayerId, trustDelta: -8, respectDelta: -3); Rest(guard, LetsBeFor);
    }
    private void RestoreSearches(GameWorldState state) { searches.Clear(); wasAt = null; foreach (var search in state.Searches) if (Find(search.GuardId) is not null) searches[search.GuardId] = search; }
}
