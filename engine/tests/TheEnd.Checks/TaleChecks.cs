using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;

/// <summary>What a story needs: somebody who walks with the hero, words spoken in turn, people who are where the story has brought them, an avenger, and quests that wait for their branch.</summary>
static class TaleChecks
{
    const string Friend = "tale_friend", Foe = "tale_foe";
    static QuestCondition If(string type, string? target = null, double? value = null) => new() { Type = type, TargetId = target, Value = value };
    static QuestEffect Do(string type, string target, string? second = null) => new() { Type = type, TargetId = target, SecondaryId = second };
    static ProjectDocument World()
    {
        var p = TheftChecks.World() with { Habitats = [], Quests = [], Dialogues = [] }; var some = p.Characters.First(c => c.Role == "neutral"); var hero = new GameWorld(p, 1).State().Actors[0]; var asset = p.Placements.First().AssetId;
        CharacterDefinition Person(string id) => some with { Id = id, Name = id, MaxHp = 60, MoveSpeed = 3, ShopItemIds = [], DialogueIds = [], Dialogue = null, MortalityPolicy = "permanent_death" };
        WorldPlacement Put(string who, double x, double z, params PresencePlace[] places) => new() { Id = "npc-" + who, AssetId = asset, SpaceId = p.Spaces[0].Id, X = x, Z = z, Width = 1.5, Height = 1.5, Rotation = 0, Kind = "npc", Name = who, Layer = 0, Visible = true, Locked = false, Overrides = new() { Links = new() { DefinitionId = who }, Presence = places.Length == 0 ? null : new() { Places = [.. places] } } };
        var goal = new QuestObjective { Id = "lead", Type = "escort", TargetId = Friend, Count = 1, Text = "Довести", TargetX = hero.X + 12, TargetZ = hero.Z, SearchRadius = 3 };
        QuestTransition Go(string id, string flag, string step, params QuestEffect[] effects) => new() { Id = id, Priority = 5, RequireObjectives = false, Conditions = [If("flagTrue", flag)], Effects = [.. effects], TargetStepId = step };
        return p with
        {
            Characters = [.. p.Characters, Person(Friend), Person(Foe)],
            Placements = [.. p.Placements, Put(Friend, hero.X + 1.5, hero.Z), Put(Foe, hero.X + 60, hero.Z, new PresencePlace { X = hero.X + 60, Z = hero.Z, Conditions = [If("flagFalse", "foe_left")] }, new PresencePlace { X = hero.X + 70, Z = hero.Z, Conditions = [If("flagOlder", "foe_left", 2)] })],
            Scenes = [new() { Id = "tale", Name = "Сказ", Lines = [new() { SpeakerCharacterId = Friend, Text = "Раз.", Pause = .5 }, new() { SpeakerCharacterId = Friend, Text = "Два.", Pause = .5 }], EndEffects = [Do("set_flag", "told")] }],
            Quests = [new() { Id = "q_tale", Name = "Проводить", GiverCharacterId = Friend, Summary = "", OfferText = "", ProgressText = "", CompleteText = "", RewardGold = 0, RewardXp = 0, StartMode = "auto_start", Steps =
            [
                new() { Id = "wait", Title = "Ждать", JournalText = "", Objectives = [new() { Id = "talk", Type = "talk", TargetId = Friend, Count = 1, Text = "Поговорить" }], Transitions = [Go("go", "go", "road", Do("set_flag", "gone_on"), Do("follow_hero", Friend, "lost"), Do("play_scene", "tale"))] },
                new() { Id = "road", Title = "Дорога", JournalText = "", Objectives = [goal], Transitions = [new() { Id = "there", Priority = 5, RequireObjectives = true, Conditions = [], Effects = [Do("stop_following", Friend)], TargetStepId = "end" }, Go("hunt", "hunt", "end", Do("hunt_hero", Foe))] },
                new() { Id = "end", Title = "Конец", JournalText = "", Objectives = [new() { Id = "never", Type = "choice", TargetId = "never", Count = 1, Text = "Ждать" }], Transitions = [Go("over", "over", "wait")] }
            ] }]
        };
    }
    static ActorState Who(GameWorld w, string id) => w.State().Actors.First(a => a.CharacterId == id);
    static bool Until(GameWorld w, double seconds, Func<GameWorldState, bool> done) { for (var i = 0; i < seconds * 30; i++) { w.Step(); if (i % 5 == 0 && done(w.State())) return true; } return done(w.State()); }
    static void Flag(GameWorld w, string flag) => w.Input(new() { Type = "setFlag", TargetId = flag });
    static string? Step(GameWorld w) => w.State().Quests.Find(q => q.QuestId == "q_tale")?.StepId;

    static GameWorld Taken(ProjectDocument p) { var w = new GameWorld(p, 1); w.Input(new() { Type = "interact", TargetId = Who(w, Friend).Id }); Until(w, 8, s => s.Quests.Any(q => q.QuestId == "q_tale")); w.Input(new() { Type = "closeDialogue" }); return w; }
    /// <summary>A scene told as a talk: words along the bottom, the hero stands, the player goes on or skips.</summary>
    static void Staged(Action<bool, string> check)
    {
        var p = World(); p = p with { Scenes = [p.Scenes[0] with { Staged = true, Lines = [new() { SpeakerCharacterId = Friend, Text = "Раз. Это длинная строка, которую надо успеть прочитать." }, new() { Text = "Два." }, new() { SpeakerCharacterId = Friend, Text = "Три." }] }] };
        var w = Taken(p); Flag(w, "go"); Until(w, 1, s => s.ActiveDialogue is not null); var talk = w.State().ActiveDialogue; var x = w.State().Actors[0].X;
        check(talk is { SpeakerId: Friend, Choices.Count: 2 } && talk.Text.StartsWith("Раз", StringComparison.Ordinal) && !w.State().Log.Any(e => e.Kind == "say" && e.Text.StartsWith("Раз", StringComparison.Ordinal)), "staged: the words are shown as a talk, not over the head");
        w.Input(new() { Type = "moveTo", X = x + 5, Z = w.State().Actors[0].Z }); Until(w, 2, _ => false); check(Math.Abs(w.State().Actors[0].X - x) < .1 && w.State().ActiveDialogue?.Text == talk?.Text, "staged: the hero stands and listens, and a long line stays long enough");
        var saved = GameWorld.Restore(p, ContractJson.Read<GameWorldState>(ContractJson.Write(w.State())), w.Tick, 1); Until(saved, .2, _ => false); check(saved.State().ActiveDialogue?.DialogueId.StartsWith(GameWorld.SceneTalk, StringComparison.Ordinal) == true, "staged: a save in the middle of it goes on");
        w.Input(new() { Type = "chooseDialogue", DialogueId = talk?.DialogueId, ChoiceId = GameWorld.NextLine }); Until(w, .2, _ => false); check(w.State().ActiveDialogue is { Text: "Два.", SpeakerId: null }, "staged: the player goes on to the next line, the author's words belong to nobody");
        w.Input(new() { Type = "chooseDialogue", DialogueId = talk?.DialogueId, ChoiceId = GameWorld.SkipScene }); Until(w, .2, _ => false); check(w.State().ActiveDialogue is null && w.State().Flags.Contains("told"), "staged: skipped, it still leads where it leads");
        check(w.State().TrackedQuestId == "q_tale" || w.State().Quests.Any(q => q.QuestId == "q_tale"), "guide: there is a task to follow");
        w.Input(new() { Type = "trackQuest", QuestId = "q_tale" }); if (w.State().TrackedQuestId is null) w.Input(new() { Type = "trackQuest", QuestId = "q_tale" });
        var way = QuestGuide.To(p, w.State()); check(way is { } to && Math.Abs(to.X - w.State().Actors[0].X - 12) < 1.5, $"guide: the arrow points to the goal of the chosen task ({way?.X - w.State().Actors[0].X:0.0} m)");
        w.Input(new() { Type = "trackQuest", QuestId = "q_tale" }); check(QuestGuide.To(p, w.State()) is null, "guide: chosen again it leads no more");
    }
    static void Hails(Action<bool, string> check)
    {
        var p = World(); var hero = new GameWorld(p, 1).State().Actors[0]; var words = new DialogueDefinition { Id = "dlg_hail", Name = "h", NpcCharacterId = Friend, StartNodeId = "a", Conditions = [], Nodes = [new() { Id = "a", Speaker = "npc", Text = "Дело есть.", Conditions = [], OnEnterEffects = [], Choices = [new() { Id = "no", Text = "Нет.", Conditions = [], VisibilityConditions = [], Effects = [], ActionType = "close" }] }] };
        p = p with { Dialogues = [words], Quests = [p.Quests[0] with { StartMode = "offer_and_accept", HailText = "Эй, постой!" }], Placements = [.. p.Placements.Select(q => q.Id == "npc-" + Friend ? q with { X = hero.X + 9 } : q)] };
        var w = new GameWorld(p, 1); check(Until(w, 3, s => s.Log.Any(e => e.Kind == "shout" && e.Text.Contains("постой", StringComparison.Ordinal))), "hail: who has a task calls to the hero");
        var one = w.State().Actors.First(a => a.CharacterId == Friend).Id; double Off(GameWorldState s) => Math.Abs(s.Actors.First(a => a.Id == one).X - s.Actors[0].X);
        check(Until(w, 15, s => s.Log.Any(e => e.Kind == "say" && e.SourceId == one)) && Off(w.State()) < 3, "hail: comes up and speaks over the head"); check(!Until(w, 5, s => s.ActiveDialogue is not null), "hail: does not begin the talk by themselves");
        w.Input(new() { Type = "approach", TargetId = one }); check(Until(w, 5, s => s.ActiveDialogue?.DialogueId == "dlg_hail"), "hail: one click begins it"); Until(w, 3, _ => false); check(w.State().ActiveDialogue?.DialogueId == "dlg_hail", "hail: and stays while they talk"); w.Input(new() { Type = "chooseDialogue", DialogueId = "dlg_hail", ChoiceId = "no" });
        var shouts = w.State().Log.Count(e => e.Kind == "shout"); check(!Until(w, 30, s => s.ActiveDialogue is not null), "hail: refused, they do not come again");
    }
    static void Beds(Action<bool, string> check)
    {
        ProjectDocument With(long temper, long courage, long kind)
        {
            var p = World(); var asset = p.Placements.First().AssetId; var room = new RoomDefinition { Id = "room-bed", Name = "Дом", Kind = "house", X = -5000, Z = 100, Width = 10, Depth = 7 };
            var prefab = new PrefabDefinition { Id = "prefab-lib-interiors_v1_bed", Name = "Кровать", Kind = "object", Components = new() { Graphics = new() { AssetId = asset, DefaultClip = "", Autoplay = false }, Physics = new() { Solid = true, Shape = "box", Radius = .5, Width = 1.5, Depth = 1.2, OffsetX = 0, OffsetZ = 0 } } };
            var bed = p.Placements.First() with { Id = "bed", Kind = "object", AssetId = asset, PrefabId = prefab.Id, X = -4998, Z = 101.5, Width = 1.7, Height = 2.5, Rotation = 0, Overrides = null };
            return p with { Rooms = [.. p.Rooms, room], Items = [.. p.Items, new() { Id = "bed_axe", Name = "Топор", Kind = "weapon", Price = 1 }], Prefabs = [.. p.Prefabs.Where(f => f.Id != prefab.Id), prefab], Characters = [.. p.Characters.Select(c => c.Id == Foe ? c with { WeaponItemId = "bed_axe", Personality = new() { Courage = courage, Greed = 0, Honesty = 0, Sociability = 0, Industriousness = 0, Curiosity = 0, Loyalty = 0, Suspicion = 0, Temper = temper, Kindness = kind } } : c)],
                Placements = [.. p.Placements.Where(q => q.Id != "npc-" + Foe), bed, p.Placements.First(q => q.Id == "npc-" + Foe) with { X = -4992, Z = 104, Overrides = new() { Links = new() { DefinitionId = Foe } } }] };
        }
        GameWorld Lie(ProjectDocument p)
        {
            var w = new GameWorld(p, 1); w.Step(); var s = w.State(); w = GameWorld.Restore(p, s with { Actors = [s.Actors[0] with { X = -4995.5, Z = 104 }, .. s.Actors.Skip(1)] }, w.Tick, 1); w.Input(new() { Type = "sleepThing", TargetId = "bed" }); Until(w, 6, q => q.Sitting is not null || q.Brawl is not null); return w;
        }
        var kind = Lie(With(0, 0, 60)); check(kind.State().Sitting?.Id == "bed" || kind.State().ActiveDialogue is not null, $"beds: the hero lies down ({string.Join("|", kind.State().Log.TakeLast(3).Select(e => e.Text))})");
        check(Until(kind, 12, s => s.ActiveDialogue?.DialogueId == GameWorld.HostTalk), "beds: the owner wakes the stranger and asks"); kind.Input(new() { Type = "chooseDialogue", DialogueId = GameWorld.HostTalk, ChoiceId = "sorry" });
        kind.Input(new() { Type = "sleepThing", TargetId = "bed" }); Until(kind, 6, q => q.Sitting is not null); check(!Until(kind, 6, s => s.ActiveDialogue is not null) && kind.State().Sitting is not null, $"beds: a kind one lets them stay ({kind.State().Sitting?.Id}, {kind.State().ActiveDialogue?.DialogueId}; {string.Join("|", kind.State().Log.TakeLast(4).Select(e => e.Text))})");
        var bold = Lie(With(40, 80, 0)); Until(bold, 12, s => s.ActiveDialogue is not null); bold.Input(new() { Type = "chooseDialogue", DialogueId = GameWorld.HostTalk, ChoiceId = "refuse" });
        check(bold.State().Brawl is { Armed: null } && Who(bold, Foe).BareHands == true, "beds: refused, a bold one uses fists and not the weapon");
        check(Until(bold, 45, s => s.Brawl is null) && bold.State().Actors[0].Hp >= 1 && bold.State().Actors[0].Action != "dead" && Who(bold, Foe).Team != "hostile", $"beds: fists are never to the death ({bold.State().Actors[0].Hp:0} left)");
        var wild = Lie(With(95, 90, 0)); check(Until(wild, 6, s => s.Brawl is { Armed: true }), $"beds: the furious one asks nothing and takes the weapon ({wild.State().Brawl?.Armed}, {wild.State().Sitting?.Id}, {wild.State().ActiveDialogue?.DialogueId}; {string.Join("|", wild.State().Log.TakeLast(4).Select(e => e.Text))})");
        check(new[] { "find", "ask", "stay", "go", "paid", "strike", "yield", "crack", "broke" }.All(o => new[] { "hot", "kind", "shy", "wary", "plain" }.All(m => GameWorld.HostWords.ContainsKey((o, m)) || GameWorld.HostWords.ContainsKey((o, "")))), "beds: there are words for every manner");
    }
    static void Ropes(Action<bool, string> check)
    {
        var p = World(); var hero = new GameWorld(p, 1).State().Actors[0]; p = p with { Placements = [.. p.Placements.Select(q => q.Id == "npc-" + Foe ? q with { Overrides = q.Overrides! with { Presence = new() { Places = [new PresencePlace { X = hero.X + 70, Z = hero.Z, Pose = GameWorld.Hanged, Conditions = [If("flagTrue", "end")] }] } } } : q)] };
        var w = new GameWorld(p, 1); Until(w, 1, _ => false); var before = Who(w, Foe).X; Flag(w, "end"); Until(w, 2, _ => false); var there = Who(w, Foe);
        check(before < -50000 && there is { Action: "dead", Gesture: GameWorld.Hanged } && Math.Abs(there.X - hero.X - 70) < .1, $"tales: found hanged only when the story has come to it ({before:0}, {there.X - hero.X:0}, {there.Gesture})");
        check(PlayPick.Body(w.State(), there.X, there.Z) is null, "tales: the hanged one is not searched");
    }

    public static void Run(Action<bool, string> check)
    {
        var p = World(); var w = new GameWorld(p, 1); for (var i = 0; i < 20; i++) w.Step(); var home = w.State().Actors[0];
        check(!GameplayRules.Diagnose(p).Errors.Any(e => e.Path.Contains("scene", StringComparison.Ordinal) || e.Path.Contains("presence", StringComparison.Ordinal) || e.Path.Contains("q_tale", StringComparison.Ordinal)), "tales: the checker takes scenes, places and an escort with a goal");
        w.Input(new() { Type = "interact", TargetId = Who(w, Friend).Id }); Until(w, 8, s => s.Quests.Any(q => q.QuestId == "q_tale")); for (var i = 0; i < 30; i++) w.Step(); w.Input(new() { Type = "closeDialogue" });
        check(Step(w) == "wait", $"tales: a step with a branch of its own waits for it, though its aim is met ({Step(w)})");
        Flag(w, "go"); check(Step(w) == "road" && w.State().Companion is not null, "tales: a flag set by the branch itself does not send the quest round in circles");
        check(Until(w, 20, s => s.Flags.Contains("told")) && w.State().Scene is null, "tales: the words are spoken to the end, and the end sets its flag");
        w = GameWorld.Restore(p, ContractJson.Read<GameWorldState>(ContractJson.Write(w.State())), w.Tick, 1); check(w.State().Companion is not null, "tales: a save keeps who walks with the hero");
        w.Input(new() { Type = "moveTo", X = home.X + 12, Z = home.Z }); check(Until(w, 20, _ => Step(w) == "end") && w.State().Companion is null, $"tales: brought to the place the companion stays there ({Step(w)})");

        Staged(check); Hails(check); Beds(check); Ropes(check);
        w = new GameWorld(p, 1); w.Input(new() { Type = "interact", TargetId = Who(w, Friend).Id }); Until(w, 8, s => s.Quests.Any(q => q.QuestId == "q_tale")); w.Input(new() { Type = "closeDialogue" }); Flag(w, "go"); Flag(w, "hunt");
        check(Until(w, 60, s => s.Hunters.Any(h => h.Stage == "fight") && Who(w, Foe).Team == "hostile"), "tales: the avenger finds the hero and attacks");

        w = new GameWorld(p, 1); Until(w, 1, _ => false); var before = Who(w, Foe).X; Flag(w, "foe_left"); Until(w, 2, _ => false); var away = Who(w, Foe).X; var s1 = w.State(); w = GameWorld.Restore(p, s1 with { WorldClockTicks = (s1.WorldClockTicks ?? 0) + 3 * GameWorld.TicksPerHour }, w.Tick, 1); Until(w, 2, _ => false); var after = Who(w, Foe).X;
        check(Math.Abs(before - home.X - 60) < 3 && away < 0 && Math.Abs(after - home.X - 70) < 3, $"tales: people are where the story and the hours have brought them ({before - home.X:0}, {away:0}, {after - home.X:0})");
    }
}
