using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>Stealing from a yard: what a witness does by character, what a guard asks, what happens when nobody saw, and how far the name of a thief goes.</summary>
static class TheftChecks
{
    private const long Hour = GameWorld.TicksPerHour;
    private static readonly AttackProfile Fists = new() { Damage = 4, Range = 1.2, ArcDegrees = 100, WindupMs = 100, ActiveMs = 100, RecoveryMs = 100 };
    private static CharacterDefinition Man(string id, string role, string? social = null, double hp = 100) => new() { Id = id, Name = id, Role = role, MaxHp = hp, Armor = 0, MoveSpeed = 3, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = Fists, SocialRole = social };
    private static AssetRef Picture(string id) => new() { Id = id, MediaType = "image/png", Sha256 = new('a', 64), Uri = "asset://sha256/" + new string('a', 64) };
    private static NpcPersonalityProfile Soul(long courage = 0, long temper = 0, long kindness = 0, long loyalty = 0, long honesty = 0, long sociability = 0) => new() { Courage = courage, Temper = temper, Kindness = kindness, Loyalty = loyalty, Honesty = honesty, Sociability = sociability, Greed = 0, Industriousness = 0, Curiosity = 0, Suspicion = 0 };

    internal static ProjectDocument World(bool guard = false, bool trader = false, int men = 1)
    {
        WorldPlacement At(string id, string? who, double x, double z, string kind) => new() { Id = id, AssetId = "house", SpaceId = "world-main", X = x, Z = z, Width = 1, Height = 1, Rotation = 0, Kind = kind, Overrides = who is null ? null : new() { Links = new() { DefinitionId = who } } };
        HabitatDefinition Village(string id, double x) => new() { Id = id, Name = id, Range = HabitatArea.Paint([], x, 100, 14, false, 9000, 200), Den = HabitatArea.Paint([], x, 100, 4, false, 9000, 200), Members = [new() { CharacterId = "man", Count = men }] };
        return new()
        {
            SchemaVersion = 1, Id = "project-theft", Name = "Кража", Revision = 1, Assets = [Picture("house")], Spaces = [new() { Id = "world-main", Width = 9000, Depth = 200, ChunkSize = 64, ReferenceAssetId = null }], Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }],
            Skills = [], Items = [new() { Id = "pot", Name = "Горшок", Kind = "misc", Price = 100 }], Characters = [Man("hero", "player"), Man("man", "neutral", GameWorld.VillagerRole), Man("guard", "neutral", "guard", 1000) with { WeaponItemId = null }, Man("trader", "trader") with { ShopItemIds = ["pot"] }],
            Placements = [At("spawn", null, 60, 103, "spawn"), .. guard ? new[] { At("post", "guard", 60, 112, "npc") } : [], .. trader ? new[] { At("shop", "trader", 57, 104, "npc") } : []],
            TerrainStrokes = [TerrainMaterials.Stroke("field", "world-main", TerrainMaterials.Field, 8, [new() { X = 72, Z = 104 }, new() { X = 82, Z = 104 }])],
            Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = [] }, Habitats = [Village("village", 60), Village("far", 8000)]
        };
    }

    /// <summary>A yard with twelve sheaves, its owner of the given character beside it, the hero with a hand on the heap.</summary>
    private static (GameWorld World, string Owner) Yard(ProjectDocument p, NpcPersonalityProfile soul, long gold = 0, double away = 4, bool sees = true, double guardAway = 30, long hour = 9, bool trades = false)
    {
        var first = new GameWorld(p, 3); first.Step(); first.Step(); var s = first.State(); var people = s.NpcSocialStates.Where(n => n.CurrentGoal == GameWorld.VillageLife && n.SettlementId == "village").ToList(); var owner = people[0].NpcId;
        s = s with { Gold = gold, NpcSocialStates = [.. s.NpcSocialStates.Select(n => n with { Personality = soul, Stock = n.NpcId == owner ? [new() { Id = GameWorld.SheafItem, Quantity = 12 }] : n.Stock, CurrentRole = n.NpcId == owner ? Trades.Farmer : n.CurrentRole })] };
        var second = GameWorld.Restore(p, s, first.Tick, 3); second.Step(); second.Step(); s = second.State(); var heap = s.YardStacks.First(y => y.Owner == owner && y.Id == GameWorld.SheafItem); var at = 0;
        ActorState Put(ActorState a) => a.Id == s.PlayerId ? a with { X = heap.X + .8, Z = heap.Z + .5 } : a.Id == owner ? a with { X = heap.X + away, Z = heap.Z + 1, FacingX = sees ? -1 : 1, FacingZ = 0 }
            : a.CharacterId == "guard" ? a with { X = heap.X + guardAway, Z = heap.Z + 2, FacingX = guardAway < 12 ? -1 : 1, FacingZ = 0 } : a.CharacterId == "trader" ? a with { X = heap.X - 2, Z = heap.Z + 1.5, FacingX = -1, FacingZ = 0 } : a.CharacterId == "man" && people.Any(n => n.NpcId == a.Id) ? a with { X = heap.X + 9 + 2 * at++, Z = heap.Z + 4, FacingX = 1, FacingZ = 0 } : a;
        s = s with { Actors = [.. s.Actors.Select(Put)], ShopNpcId = trades ? s.Actors.First(a => a.CharacterId == "trader").Id : null }; return (GameWorld.Restore(p, s, second.Tick, 3), owner);
    }
    private static void Take(GameWorld w, string owner, long count = 3) { w.Input(new() { Type = "takeStock", TargetId = owner, ItemId = GameWorld.SheafItem, Quantity = count }); For(w, .1); }
    private static void For(GameWorld w, double seconds) { for (var i = 0; i < seconds * 30; i++) w.Step(); }
    private static bool Until(GameWorld w, double seconds, Func<GameWorldState, bool> done) { for (var i = 0; i < seconds * 30; i++) { w.Step(); if (i % 3 == 0 && done(w.State())) return true; } return false; }
    private static void Say(GameWorld w, string choice) { w.Input(new() { Type = "chooseDialogue", DialogueId = w.State().ActiveDialogue?.DialogueId, ChoiceId = choice }); w.Step(); }
    private static string Stage(GameWorld w) => w.State().Thefts.LastOrDefault()?.Stage ?? "none";
    private static long Hot(GameWorldState s) => s.BagStacks.Where(b => b.StolenFrom is not null).Sum(b => b.Quantity);
    private static long Sheaves(GameWorldState s, string owner) => s.NpcSocialStates.First(n => n.NpcId == owner).Stock.Where(i => i.Id == GameWorld.SheafItem).Sum(i => i.Quantity);
    private static bool Knows(GameWorldState s, string npc, string what) => s.NpcBeliefs.Any(b => b.NpcId == npc && b.FactId.Contains(what));
    private static NpcBeliefState Heard(string npc, string fact, string about, string kind, long tick) => new() { NpcId = npc, FactId = fact, SubjectId = about, BelievedValue = kind, Channel = "direct_observation", Confidence = 100, IsDistorted = false, IsIntentionalLie = false, LearnedAtTick = tick };
    private static readonly NpcPersonalityProfile Bold = Soul(courage: 80, temper: 70), Firm = Soul(courage: 45, temper: -60, kindness: 60), Dutiful = Soul(courage: -40, loyalty: 90, honesty: 80), Chatty = Soul(courage: -40, sociability: 95, loyalty: -40), Timid = Soul(courage: -95, sociability: -90, loyalty: -40);

    public static void Run(Action<bool, string> check)
    {
        var parts = new Action<Action<bool, string>>[] { Characters, Asked, Fist, Told, Guard, Unseen, Traders, Fame, Search, Chased }; var found = parts.Select(_ => new List<(bool, string)>()).ToArray();
        Parallel.For(0, parts.Length, i => { try { parts[i]((ok, name) => found[i].Add((ok, name))); } catch (Exception e) { found[i].Add((false, $"theft: part {i} broke: {e}")); } }); foreach (var (ok, name) in found.SelectMany(f => f)) check(ok, name);
    }

    static void Characters(Action<bool, string> check)
    {
        string Of(NpcPersonalityProfile p, bool guards = true) => GameWorld.ReactionOf(p, true, guards);
        check(Of(Bold) == GameWorld.Asks && Of(Dutiful) == GameWorld.Reports && Of(Chatty) == GameWorld.Tells && Of(Timid) == GameWorld.KnownTheft && Of(Dutiful, guards: false) != GameWorld.Reports, $"theft: the bold ask, the dutiful go to a guard, the talkative tell, the timid keep quiet ({Of(Bold)}, {Of(Dutiful)}, {Of(Chatty)}, {Of(Timid)})");
        var dice = new Random(5); long R() => dice.Next(-100, 101); var many = Enumerable.Range(0, 2000).Select(_ => Soul(R(), R(), R(), R(), R(), R())).ToList(); var ways = many.GroupBy(p => GameWorld.ReactionOf(p, false, true)).ToDictionary(g => g.Key, g => g.Count());
        check(ways.Count == 4 && ways.Values.All(n => n > 100) && many.Count(GameWorld.Brawls) is > 200 and < 1000, $"theft: among many people all of it happens ({string.Join(", ", ways.Select(p => p.Key + " " + p.Value))}; ready for fists {many.Count(GameWorld.Brawls)})");
    }

    static void Asked(Action<bool, string> check)
    {
        var (w, owner) = Yard(World(), Bold, gold: 500); Take(w, owner); var had = w.State(); var asked = Until(w, 20, s => s.ActiveDialogue?.DialogueId == GameWorld.TheftTalk);
        check(Hot(had) == 3 && Sheaves(had, owner) == 9 && asked && Knows(w.State(), owner, "hero_stole"), $"theft: the owner who saw it comes and asks for their own back ({Hot(had)}, {Sheaves(had, owner)}, {Stage(w)})");
        var middle = w.State(); var again = GameWorld.Restore(World(), middle, w.Tick, 3); again.Step(); Say(again, "return"); check(Stage(again) == GameWorld.Settled && Hot(again.State()) == 0 && Sheaves(again.State(), owner) == 12, $"theft: a save in the middle of this talk goes on with it ({Stage(again)})");
        Say(w, "return"); var after = w.State(); For(w, 5); check(Stage(w) == GameWorld.Settled && Hot(after) == 0 && Sheaves(after, owner) == 12 && w.State().ActiveDialogue is null && w.State().Law is null && w.State().Actors.First(a => a.Id == owner).Team != "hostile", $"theft: put back, and they part in peace ({Stage(w)}, {Hot(after)}, {Sheaves(after, owner)})");
        var (paid, seller) = Yard(World(), Bold, gold: 500); Take(paid, seller); Until(paid, 20, s => s.ActiveDialogue is not null); var purse = paid.State().NpcSocialStates.First(n => n.NpcId == seller).Purse ?? 0; Say(paid, "pay"); var s = paid.State(); var gave = 500 - s.Gold;
        check(gave > 0 && s.NpcSocialStates.First(n => n.NpcId == seller).Purse == purse + gave && Hot(s) == 0 && s.BagStacks.Where(b => b.ItemId == GameWorld.SheafItem).Sum(b => b.Quantity) == 3 && Stage(paid) == GameWorld.Settled, $"theft: paid for, the money is in the owner's purse and the sheaves are honest ones ({gave})");
        var (shut, one) = Yard(World(), Firm); Take(shut, one); Until(shut, 20, x => x.ActiveDialogue is not null); shut.Input(new() { Type = "closeDialogue" }); For(shut, 1); check(shut.State().ActiveDialogue is null && Stage(shut) == GameWorld.Tells, $"theft: closing the talk is a refusal, nobody asks twice ({Stage(shut)})");
    }

    static void Fist(Action<bool, string> check)
    {
        var (w, owner) = Yard(World(), Bold); Take(w, owner); Until(w, 20, s => s.ActiveDialogue is not null); Say(w, "refuse"); w.Step(); var hot = w.State().Actors.First(a => a.Id == owner).Team == "hostile" && Stage(w) == GameWorld.Fights;
        var least = 1.0; var over = Until(w, 120, s => { var me = s.Actors.First(a => a.Id == s.PlayerId); least = Math.Min(least, me.Hp / me.MaxHp); return s.Thefts[^1].Stage != GameWorld.Fights; }); var end = w.State();
        check(hot && over && least is > .2 and < .4 && Hot(end) == 0 && Sheaves(end, owner) == 12 && end.Actors.First(a => a.Id == owner).Team != "hostile" && end.Actors.First(a => a.Id == end.PlayerId).Hp > 0, $"theft: refused, the hot-headed use their fists, take their own back and stop there ({hot}, {least:0.00}, {Stage(w)}, {Hot(end)})");
        var (won, loser) = Yard(World(), Bold); Take(won, loser); Until(won, 20, s => s.ActiveDialogue is not null); Say(won, "refuse"); won.Input(new() { Type = "toggleCombat" }); var beaten = false;
        for (var i = 0; i < 120 * 30 && !beaten; i++) { var s = won.State(); var foe = s.Actors.First(a => a.Id == loser); if (i % 10 == 0) won.Input(new() { Type = "attack", TargetId = loser }); won.Step(); beaten = won.State().Thefts[^1].Stage != GameWorld.Fights; }
        var last = won.State(); var man = last.Actors.First(a => a.Id == loser); check(beaten && man.Hp > 0 && man.Team != "hostile" && man.Hp <= man.MaxHp * .31 && Hot(last) == 3 && last.Law is null, $"theft: beaten, the owner gives up and lives ({man.Hp:0}, {Stage(won)}, {Hot(last)})");
    }

    static void Told(Action<bool, string> check)
    {
        var p = World(men: 5); var (w, owner) = Yard(p, Chatty); Take(w, owner); var stage = Stage(w); int Knowing() { var s = w.State(); return s.NpcSocialStates.Count(n => Knows(s, n.NpcId, "hero_stole")); } var one = Knowing(); Until(w, 180, s => Knowing() >= 4); var many = Knowing(); var state = w.State();
        var cold = state.NpcSocialStates.Where(n => n.NpcId != owner && Knows(state, n.NpcId, "hero_stole")).All(n => state.Relationships.Any(r => r.FromNpcId == n.NpcId && r.Trust < 0));
        check(stage == GameWorld.Tells && one <= 2 && many >= 4 && cold && !state.NpcSocialStates.Any(n => n.SettlementId == "far" && Knows(state, n.NpcId, "hero_stole")), $"theft: the talkative tell everyone they meet, who trust the hero less; another village hears nothing ({stage}, {one} → {many})");
        var (still, quiet) = Yard(World(guard: true), Timid); Take(still, quiet); For(still, 20); check(Stage(still) == GameWorld.KnownTheft && still.State().ActiveDialogue is null && still.State().Law is null && Knows(still.State(), quiet, "hero_stole"), $"theft: the timid say nothing, but they know ({Stage(still)})");
    }

    static void Guard(Action<bool, string> check)
    {
        (GameWorld, string) Reported(long gold) { var (w, owner) = Yard(World(guard: true), Dutiful, gold); Take(w, owner); return (w, owner); }
        var (w, owner) = Reported(1000); var goes = Stage(w); var asked = Until(w, 90, s => s.ActiveDialogue?.DialogueId == GameWorld.LawTalk); var fine = w.State().Law?.Fine ?? 0; Say(w, "pay"); var s = w.State();
        check(goes == GameWorld.Reports && asked && fine > 10 && s.Gold == 1000 - fine && Hot(s) == 0 && Sheaves(s, owner) == 12 && s.Law is null && Stage(w) == GameWorld.Settled, $"theft: the dutiful bring a guard, who asks for a fine and gives the sheaves back ({goes}, {asked}, {fine}, {Stage(w)})");
        var (jailed, _) = Reported(0); Until(jailed, 90, x => x.ActiveDialogue?.DialogueId == GameWorld.LawTalk); var before = jailed.WorldHour; Say(jailed, "custody"); check((jailed.WorldHour - before + 24) % 24 == GameWorld.CustodyHours && Hot(jailed.State()) == 0 && jailed.State().Law is null, "theft: or custody, without the stolen things");
        // Seen by the guard itself, refused, fought, asked once more near the end, refused again: death.
        var (bad, victim) = Yard(World(guard: true), Timid, gold: 1000, guardAway: 7); Take(bad, victim); var saw = bad.State().Law is { Summons: true }; var first = Until(bad, 20, x => x.ActiveDialogue?.DialogueId == GameWorld.LawTalk); var whole = bad.State().Actors.First(a => a.Id == "actor-player" || a.Id == bad.State().PlayerId).Hp; Say(bad, "refuse");
        var fights = bad.State().Law is { Level: 2 }; var second = Until(bad, 180, x => x.ActiveDialogue?.DialogueId == GameWorld.LawTalk); var me = bad.State().Actors.First(a => a.Id == bad.State().PlayerId); check(saw && first && whole > 90 && fights && second && me.Hp > 0 && me.Hp <= me.MaxHp * .11, $"theft: a guard who saw it asks at once; refused, it fights, and asks again at a tenth of health ({saw}, {first}, {fights}, {second}, {me.Hp:0})");
        var spared = GameWorld.Restore(World(guard: true), bad.State(), bad.Tick, 3); spared.Step(); Say(spared, "pay"); check(spared.State().Law is null && Hot(spared.State()) == 0 && spared.State().Gold < 1000, "theft: even then one may pay");
        Say(bad, "refuse"); check(Until(bad, 60, x => x.Log.Any(l => l.Kind == "death")) && Hot(bad.State()) == 0 && Stage(bad) == GameWorld.Settled, "theft: and refusing to the end is death; the guards take the stolen things");
    }

    static void Unseen(Action<bool, string> check)
    {
        var (w, owner) = Yard(World(), Chatty, away: 25, sees: false); Take(w, owner); var quiet = Stage(w) == GameWorld.Hidden && w.State().Law is null && !w.State().NpcSocialStates.Any(n => Knows(w.State(), n.NpcId, "hero_stole"));
        var missed = Until(w, 400, s => s.Thefts[^1].Stage != GameWorld.Hidden); var s = w.State(); check(quiet && missed && Knows(s, owner, "stock_stolen") && !Knows(s, owner, "hero_stole") && s.Thefts[^1].Proven != true, $"theft: seen by nobody, it is missed later, and the thief has no name ({quiet}, {missed}, {Stage(w)})");
    }

    /// <summary>The hero walks east out of the village; the guard comes the other way and sees it, or goes off on its round with its back to it, or knows nothing.</summary>
    private static GameWorld Exit(long shift, bool hot = true, bool sees = true, bool heard = true, bool walks = true, NpcPersonalityProfile? soul = null, long quantity = 3, Func<TheftCase, long, IEnumerable<TheftCase>>? cases = null)
    {
        var p = World(guard: true); var (x, own) = Yard(p, Timid, away: 25, sees: false, guardAway: 30); Take(x, own, quantity); var t = x.State(); var guard = t.NpcSocialStates.First(n => n.CharacterId == "guard");
        t = t with
        {
            BagStacks = hot ? t.BagStacks : [], Bag = hot ? t.Bag : [], Thefts = [.. t.Thefts.Select(c => c with { Stage = GameWorld.Missed })],
            NpcSocialStates = [.. t.NpcSocialStates.Select(n => n.NpcId == guard.NpcId ? n with { Personality = soul ?? (Soul(loyalty: 80) with { Suspicion = 50 }) } : n)],
            Actors = [.. t.Actors.Select(a => a.Id == t.PlayerId ? a with { X = 68, Z = 100 } : a.CharacterId == "guard" ? a with { X = sees ? 88 : 76, Z = 104, HomeX = 76, HomeZ = 104, FacingX = -1, FacingZ = 0 } : a.CharacterId == "man" && a.X < 1000 ? a with { X = 52, Z = 96 } : a)],
            NpcBeliefs = heard ? [.. t.NpcBeliefs, Heard(guard.NpcId, $"news:stock_stolen:{own}:{x.WorldDay}", own, "stock_stolen", x.Tick)] : t.NpcBeliefs
        };
        if (cases is not null) { var clock = t.WorldClockTicks!.Value + 10 * 24 * Hour; t = t with { WorldClockTicks = clock, Thefts = [.. cases(t.Thefts[0], clock)] }; }
        var w = GameWorld.Restore(p, t, x.Tick + shift * 30, 3); w.Step(); if (walks) w.Input(new() { Type = "moveTo", X = 110, Z = 100 }); return w;
    }
    private static bool Asked(GameWorld w, double seconds = 12) => Until(w, seconds, s => s.ActiveDialogue?.DialogueId == GameWorld.SearchTalk);

    static void Search(Action<bool, string> check)
    {
        const int Tries = 30; int Stopped(Func<int, GameWorld> of) { var n = 0; for (var i = 0; i < Tries; i++) if (Asked(of(i))) n++; return n; }
        int seen = Stopped(i => Exit(i)), honest = Stopped(i => Exit(i, hot: false)), away = Stopped(i => Exit(i, sees: false)), deaf = Stopped(i => Exit(i, heard: false)), stands = Stopped(i => Exit(i, walks: false));
        check(seen is > 5 and < Tries - 2 && honest is > 5 and < Tries - 2, $"search: a guard who sees one leave stops some and lets others go, the honest like the thief ({seen} and {honest} of {Tries})");
        check(away == 0 && deaf == 0 && stands == 0, $"search: nobody is stopped whom no guard saw go, who does not go, or where nothing is known to be missing ({away}, {deaf}, {stands})");
        GameWorld Caught(bool hot, NpcPersonalityProfile? soul = null, int from = 0) { for (var i = from; ; i++) { var w = Exit(i, hot, soul: soul); if (Asked(w)) return w; if (i > from + 60) throw new InvalidOperationException("nobody was stopped"); } }
        var clean = Caught(false); var text = clean.State().ActiveDialogue!.Text; Say(clean, "show"); For(clean, 2); var c = clean.State(); check(text.Contains("снаряжение") && c.ActiveDialogue is null && c.Law is null && c.Searches.Any(s => s.Stage == GameWorld.LetsBe), $"search: the honest show the bag and go their way ({text})");
        int known = 0, slipped = 0; for (var i = 0; i < 14; i++) { var w = Caught(true, from: i * 40); Say(w, "show"); For(w, 1.5); if (w.State().Law is { Summons: true }) known++; else slipped++; }
        check(known > slipped && slipped < 14, $"search: a stolen thing is mostly known for one, not always ({known} known, {slipped} slipped by)");
        var soft = Caught(true, Soul(kindness: 40) with { Suspicion = 60 }); Say(soft, "refuse"); For(soft, 1); var st = soft.State(); check(st.ActiveDialogue is null && st.Law is null && st.NpcBeliefs.Any(b => b.FactId.Contains("hero_refused")), "search: to refuse is no crime, but it is remembered");
        var strict = Caught(true); Say(strict, "refuse"); var insists = strict.State().ActiveDialogue?.NodeId == "insist"; Say(strict, "refuse"); For(strict, 1); check(insists && strict.State().ActiveDialogue is null && strict.State().Law is null, "search: a strict guard asks twice, and then lets one go");
        var gone = Caught(true); gone.Input(new() { Type = "moveTo", X = 130, Z = 100 }); For(gone, 4); var off = gone.State(); check(off.ActiveDialogue is null && off.Law is null && off.NpcBeliefs.Any(b => b.FactId.Contains("hero_refused")), $"search: to walk off in the middle is a refusal, not a crime ({off.ActiveDialogue?.DialogueId}, {off.Law?.Level})");
        // Things of another village: here they are only things, until the thief's name has come here.
        IEnumerable<TheftCase> Far(TheftCase t, long now, int count) => Enumerable.Range(0, count).Select(i => t with { Id = "far" + i, SettlementId = "far", Stage = GameWorld.KnownTheft, Proven = true, At = now - 5 * 24 * Hour });
        (int Asked, int Known) Shown(int count, bool local) { int asked = 0, taken = 0; for (var i = 0; i < Tries; i++) { var w = Exit(i, heard: local, cases: (t, now) => local ? [.. Far(t, now, count), t with { Id = "local", Owner = "somebody" }] : Far(t, now, count)); if (!Asked(w)) continue; asked++; Say(w, "show"); For(w, 1.5); if (w.State().Law is { Summons: true }) taken++; } return (asked, taken); }
        var quiet = Shown(1, false); var strange = Shown(1, true); var famous = Shown(5, false);
        check(quiet.Asked == 0 && strange is { Asked: > 5, Known: 0 } && famous is { Asked: > 5, Known: > 5 }, $"search: things stolen elsewhere are not known here until the word has come (no word: {quiet}; looks for its own: {strange}; the thief's name has come: {famous})");
        var kept = Caught(true); var again = GameWorld.Restore(World(guard: true), kept.State(), kept.Tick, 3); again.Step(); check(again.State().ActiveDialogue?.DialogueId == GameWorld.SearchTalk, "search: a save in the middle of it goes on with it");
        var card = GameWorld.StolenAt(kept.State(), World(guard: true), kept.State().BagStacks.First(b => b.StolenFrom is not null)); check(card is not null && card.Contains("village") && GameWorld.StolenAt(kept.State(), World(guard: true), kept.State().BagStacks[0] with { StolenFrom = null }) is null, $"search: the thief's own bag says where a thing was stolen ({card})");
        (int Edge, int Places) Watch(bool heard) { var w = Exit(1, heard: heard, walks: false); var spots = new List<(double X, double Z)>(); for (var i = 0; i < 40; i++) { For(w, 15); var g = w.State().Actors.First(a => a.CharacterId == "guard"); spots.Add((g.X, g.Z)); } return (spots.Count(p => Math.Abs(p.X - 60) + Math.Abs(p.Z - 100) > 13), spots.Select(p => (Math.Round(p.X / 4), Math.Round(p.Z / 4))).Distinct().Count()); }
        var calm = Watch(false); var watch = Watch(true); check(watch.Edge > calm.Edge && watch.Edge < 40 && watch.Places >= 5, $"search: while things go missing the guard watches the edges of the village, and does not stay at one ({watch} against {calm})");
        double Of(double trust = 0, bool thief = false, long suspicion = 0) => GameWorld.SearchChance(Soul() with { Suspicion = suspicion }, trust, thief, false, false); check(Of(50) < Of() && Of() < Of(thief: true) && Of() < Of(suspicion: 80) && Of(-1000, true, 100) < 1, "search: friends are stopped less, the known thief and by the suspicious more, and never for certain");
    }

    /// <summary>Caught by a guard, who comes, asks and is refused: from here on it fights.</summary>
    private static GameWorld Hunted(ProjectDocument p) { var (w, owner) = Yard(p, Timid, gold: 1000, guardAway: 7); Take(w, owner); Until(w, 20, x => x.ActiveDialogue?.DialogueId == GameWorld.LawTalk); Say(w, "refuse"); return w; }
    static void Chased(Action<bool, string> check)
    {
        static ActorState Who(GameWorldState s, string kind) => s.Actors.First(a => a.CharacterId == kind);
        var p = World(guard: true); var quick = p with { Characters = [.. p.Characters.Select(c => c.Id == "hero" ? c with { MoveSpeed = 4.4 } : c)] };
        var (w, owner) = Yard(quick, Timid, guardAway: 7); Take(w, owner); var called = w.State().Law is { Summons: true }; var start = w.State(); w = GameWorld.Restore(quick, start with { Actors = [.. start.Actors.Select(a => a.Id == start.PlayerId ? a with { X = 92, Z = 100 } : a)] }, w.Tick, 3); w.Input(new() { Type = "moveTo", X = 900, Z = 100 }); double farthest = 0;
        for (var i = 0; i < 60; i++) { For(w, 1); var g = Who(w.State(), "guard"); farthest = Math.Max(farthest, Math.Sqrt(Math.Pow(g.X - g.HomeX, 2) + Math.Pow(g.Z - g.HomeZ, 2))); } var end = w.State(); var back = Who(end, "guard");
        check(called && farthest is > 20 and < 48 && end.Law is null && Math.Abs(back.X - back.HomeX) + Math.Abs(back.Z - back.HomeZ) < 30, $"chase: a guard runs after a thief, but no farther than its leash, and goes home ({farthest:0} m; law {end.Law?.Level}, left {end.Law?.Left:0}, talk {end.ActiveDialogue?.DialogueId}, hero {end.Actors[0].X:0}, guard {back.X:0},{back.Z:0} home {back.HomeX:0},{back.HomeZ:0} {back.Team})");

        var law = Hunted(p); var guard = Who(law.State(), "guard").Id; var hostile = Who(law.State(), "guard").Team == "hostile"; For(law, .5); var fine = law.State().Law!.Fine;
        law.Input(new() { Type = "toggleCombat" }); law.Input(new() { Type = "interact", TargetId = guard }); For(law, .5); var armed = law.State().ActiveDialogue is null; law.Input(new() { Type = "toggleCombat" });
        law.Input(new() { Type = "interact", TargetId = guard }); var heard = Until(law, 4, s => s.ActiveDialogue?.DialogueId == GameWorld.LawTalk); var hp = law.State().Actors[0].Hp; For(law, 3); var held = law.State().Actors[0].Hp == hp && law.State().Law!.Fine == fine;
        var paid = GameWorld.Restore(p, law.State(), law.Tick, 3); paid.Step(); Say(paid, "pay"); For(paid, 1);
        check(hostile && armed && heard && held && paid.State().Law is null && Who(paid.State(), "guard").Team != "hostile" && paid.State().Gold == 1000 - fine, $"chase: with the weapon put away one may speak to a guard who attacks: they hold, and one pays in peace ({hostile}, {armed}, {heard}, {held}, {fine})");
        Say(law, "refuse"); law.Input(new() { Type = "interact", TargetId = guard }); For(law, 1); var deaf = law.State().ActiveDialogue is null && law.State().Law is { Level: 2 }; var last = Until(law, 180, s => s.ActiveDialogue?.DialogueId == GameWorld.LawTalk);
        check(deaf && last && law.State().Actors[0].Hp > 0 && law.State().Actors[0].Hp <= law.State().Actors[0].MaxHp * .11, $"chase: refused, they do not listen for a while, but still ask at a tenth of health ({deaf}, {last})");

        var wild = p with { Placements = [.. p.Placements, .. Enumerable.Range(0, 3).Select(i => new WorldPlacement { Id = "wolf-" + i, AssetId = "house", SpaceId = "world-main", X = 300 + i * 2, Z = 100, Width = 1, Height = 1, Rotation = 0, Kind = "npc", Overrides = new() { Links = new() { DefinitionId = "wolf" } } })] };
        wild = wild with { Items = [.. wild.Items, new() { Id = "club", Name = "Дубина", Kind = "weapon", Price = 5, Attack = Fists }], Characters = [.. wild.Characters.Select(c => c.Id == "hero" ? c with { MaxHp = 3000 } : c.Id == "guard" ? c with { WeaponItemId = "club" } : c), ContentAuthoring.NewWolf(p, "beast:wolf_grey") with { Id = "wolf", AggroRadius = 14, MaxHp = 400, Stats = null }] };
        var hunt = Hunted(wild); var t = hunt.State(); var hero = t.Actors[0]; var n = 0; var man = Who(t, "guard");
        t = t with { Actors = [.. t.Actors.Select(a => a.CharacterId == "wolf" ? a with { X = (hero.X + man.X) / 2 + 3 * n - 3, Z = hero.Z - 5 - n++ } : a)] }; var pack = GameWorld.Restore(wild, t, hunt.Tick, 3); For(pack, 12); var after = pack.State();
        var bitten = Who(after, "guard").Hp < man.Hp; var heroBitten = after.Actors[0].Hp < hero.Hp; var fought = after.Actors.Where(a => a.CharacterId == "wolf").Any(a => a.Hp < 400);
        check(man.Team == "hostile" && bitten && heroBitten && fought, $"chase: wolves that come upon a thief and a guard bite both, and the guard turns to the wolves ({man.Team}, guard {man.Hp:0}→{Who(after, "guard").Hp:0}, hero {hero.Hp:0}→{after.Actors[0].Hp:0}, {fought})");
    }

    static void Traders(Action<bool, string> check)
    {
        (GameWorld, string) Selling(bool told, string from = "village") { var p = World(trader: true); var (w, owner) = Yard(p, Timid, away: 25, sees: false, trades: true); Take(w, owner); var s = w.State(); var who = s.NpcSocialStates.First(n => n.CharacterId == "trader"); s = s with { ShopNpcId = s.Actors.First(a => a.CharacterId == "trader").Id, Thefts = [.. s.Thefts.Select(t => t with { SettlementId = from })], NpcBeliefs = told ? [.. s.NpcBeliefs, Heard(who.NpcId, $"news:hero_stole:hero:{w.WorldDay}", "hero", "hero_stole", w.Tick)] : s.NpcBeliefs }; return (GameWorld.Restore(p, s, w.Tick, 3), owner); }
        var (w, _) = Selling(true); w.Input(new() { Type = "sellItem", ItemId = GameWorld.SheafItem }); w.Step(); var s = w.State(); check(s.Gold == 0 && Hot(s) == 3 && s.ShopNpcId is null && s.Thefts[^1].Proven == true, $"theft: a trader who has heard of the thief buys nothing stolen and tells ({Stage(w)}, {s.Gold})");
        var (away, _) = Selling(true, "far"); for (var i = 0; i < 3; i++) { away.Input(new() { Type = "sellItem", ItemId = GameWorld.SheafItem }); away.Step(); } check(away.State().Gold > 0 && Hot(away.State()) == 0, $"theft: far from where they were taken, the same things are bought ({away.State().Gold})");
        var dear = Selling(true).Item1; dear.Step(); var plus = dear.State().ShopMarkup ?? 0; var rich = GameWorld.Restore(World(trader: true), dear.State() with { Gold = 1000 }, dear.Tick, 3); rich.Input(new() { Type = "buyItem", ItemId = "pot", Quantity = 1 }); rich.Step();
        var fair = Selling(false).Item1; fair.Step(); check(plus >= 20 && fair.State().ShopMarkup is null && 1000 - rich.State().Gold == GameWorld.Marked(100, plus), $"theft: a known thief pays more, by what the window says ({plus}%, {1000 - rich.State().Gold})");
    }

    static void Fame(Action<bool, string> check)
    {
        var p = World(); var start = new GameWorld(p, 3); start.Step(); start.Step(); var s = start.State(); const long day = 24 * Hour; var now = s.WorldClockTicks!.Value + 40 * day;
        GameWorld With(int count, double days, bool proven = true) { var w = GameWorld.Restore(p, s with { WorldClockTicks = now, Thefts = [.. Enumerable.Range(0, count).Select(i => new TheftCase { Id = "t" + i, Owner = "x", SettlementId = "village", ItemId = GameWorld.SheafItem, Quantity = 1, Value = 5, At = now - (long)(days * day), Stage = proven ? GameWorld.KnownTheft : GameWorld.Missed, Proven = proven ? true : null, Left = 0 })] }, start.Tick, 3); w.Step(); w.Step(); return w; }
        var clock = With(0, 0).State().WorldClockTicks; double One(string where, int count, double days, bool proven = true) => With(count, days, proven).ThiefFame(where);
        check(One("village", 1, 0) > 5 && One("far", 1, 5) == 0 && One("far", 5, .5) == 0 && One("far", 5, 5) > 20 && One("village", 5, 5, proven: false) == 0 && One("village", 5, 31) == 0, $"theft: one theft is known at home only; the name of a habitual thief comes to a far village by itself in some days, and fades in a month ({One("village", 1, 0):0}, {One("far", 1, 5):0}, {One("far", 5, .5):0}, {One("far", 5, 5):0}; {clock == now})");
    }
}
