using System.Reflection;
using System.Text.Json;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;

/// <summary>Conditions that killed the process, the clock lost on save, and settings the schema allows but the game does not do.</summary>
internal static class QuestRuntimeRepairChecks
{
    private static readonly AttackProfile Punch = new() { Damage = 5, Range = 1.2, ArcDegrees = 90, WindupMs = 100, ActiveMs = 100, RecoveryMs = 150 };

    private static CharacterDefinition Character(string id, string role) => new()
    { Id = id, Name = id, Role = role, MaxHp = 100, Armor = 0, MoveSpeed = 4, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = Punch };

    private static WorldPlacement Npc(string id, string characterId, double x, double z) => new()
    {
        Id = id, SpaceId = "main", AssetId = "m", Kind = "npc", X = x, Z = z, Width = 1, Height = 2, Rotation = 0,
        Overrides = new PlacementOverrides { Links = new LinkComponent { DefinitionId = characterId } }
    };

    private static QuestDefinition Quest(string id, string objectiveType = "talk", List<QuestTrigger>? triggers = null, List<QuestEffect>? effects = null, string startMode = "auto_start") => new()
    {
        Id = id, Name = id, GiverCharacterId = "", OfferText = "o", ProgressText = "p", CompleteText = "c", RewardGold = 0, RewardXp = 0, StartMode = startMode,
        Objectives = [new QuestObjective { Id = "goal", Type = objectiveType, TargetId = "shopkeeper", Count = 1, Text = "t" }],
        Triggers = triggers ?? [], CompletionEffects = effects ?? []
    };

    private static ProjectDocument World(params QuestDefinition[] quests) => new()
    {
        SchemaVersion = 1, Id = "repair-world", Name = "repair", Revision = 1,
        Spaces = [new SpaceManifest { Id = "main", Width = 160, Depth = 160, ChunkSize = 32, ReferenceAssetId = null }],
        Chunks = [new ChunkRef { Id = "chunk-0-0", SpaceId = "main", X = 0, Z = 0 }],
        Assets = [new AssetRef { Id = "m", Uri = "assets/" + new string('a', 64) + ".png", Sha256 = new string('a', 64), MediaType = "image/png" }],
        Characters =
        [
            Character("hero", "player"),
            Character("shopkeeper", "neutral") with { Schedule = [new NpcScheduleEntry { Id = "day", StartHour = 8, EndHour = 20, Activity = "shop", ShopOpen = true }, new NpcScheduleEntry { Id = "night", StartHour = 20, EndHour = 8, Activity = "sleep", ShopOpen = false }] }
        ],
        Placements = [Npc("shopkeeper-at-work", "shopkeeper", 20, 20)],
        Zones = [new ZoneDefinition { Id = "far-zone", Name = "far", Type = "location", Shape = "circle", X = 150, Z = 150, Radius = 2 }],
        Quests = [.. quests],
        Gameplay = new GameplaySettings { PlayerCharacterId = "hero", StartingGold = 0 }
    };

    private static bool Eval(GameWorld world, string type, string? target, double? value = null, string? expected = null) =>
        (bool)typeof(GameWorld).GetMethod("Condition", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(world, [new QuestCondition { Type = type, TargetId = target, Value = value, ExpectedValue = expected }])!;

    private static void Apply(GameWorld world, params QuestEffect[] effects) =>
        typeof(GameWorld).GetMethod("ApplyEffects", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(world, [effects.ToList(), "repair", "check"]);

    public static void Run(Action<bool, string> check)
    {
        CheckEveryConditionAnswers(check);
        CheckConditionMeanings(check);
        CheckClockSurvivesSave(check);
        CheckUnsupportedSettingsAreShown(check);
    }

    private static void CheckEveryConditionAnswers(Action<bool, string> check)
    {
        // A type that loops ends the whole check run with a stack overflow: that is the failure this guards against.
        var schemaPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../schemas/v1/foundation.schema.json"));
        using var schema = JsonDocument.Parse(File.ReadAllText(schemaPath));
        var types = schema.RootElement.GetProperty("$defs").GetProperty("QuestCondition").GetProperty("properties").GetProperty("type").GetProperty("enum")
            .EnumerateArray().Select(x => x.GetString()!).ToList();
        var world = new GameWorld(World(), 1);
        foreach (var type in types) Eval(world, type, "no-such-target");
        check(types.Count >= 42, $"every condition type in the schema gives an answer instead of killing the process ({types.Count})");

        var started = new GameWorld(World(Quest("gated") with { Conditions = [new QuestCondition { Type = "worldFact", TargetId = "x" }] }), 1);
        started.Step();
        check(started.State().Quests.All(q => q.QuestId != "gated"), "a quest gated by a world fact that is absent does not start, and the world keeps running");
        check(!Eval(world, "made-up-type", "x"), "an unknown condition type is false, not an endless loop");
    }

    private static void CheckConditionMeanings(Action<bool, string> check)
    {
        var world = new GameWorld(World(Quest("q", startMode: "hidden_start") with { Conditions = [new QuestCondition { Type = "clockAfterTick", Value = 5 }] }), 1);
        check(world.State().Quests.All(q => q.QuestId != "q") && !Eval(world, "clockAfterTick", null, 5) && Eval(world, "clockBeforeTick", null, 5), "before the tick: clockAfterTick false, clockBeforeTick true, the quest waits");
        for (var i = 0; i < 6; i++) world.Step();
        check(Eval(world, "clockAfterTick", null, 5) && !Eval(world, "clockBeforeTick", null, 5), "after the tick: clockAfterTick true, clockBeforeTick false");
        check(world.State().Quests.Any(q => q.QuestId == "q"), "a quest waiting for clockAfterTick starts when the moment comes");

        check(Eval(world, "zoneNotDiscovered", "far-zone") && !Eval(world, "zoneDiscovered", "far-zone"), "zoneNotDiscovered is true for a zone nobody entered");

        check(!Eval(world, "worldFact", "caravan-lost") && Eval(world, "notWorldFact", "caravan-lost"), "a fact that did not happen: worldFact false, notWorldFact true");
        Apply(world, new QuestEffect { Type = "record_world_fact", TargetId = "caravan-lost", Value = "burned", NotificationPolicy = "silent" });
        check(Eval(world, "worldFact", "caravan-lost") && !Eval(world, "notWorldFact", "caravan-lost"), "a recorded fact: worldFact true, notWorldFact false");
        check(Eval(world, "worldFact", "caravan-lost", null, "burned") && !Eval(world, "worldFact", "caravan-lost", null, "robbed"), "worldFact compares the expected value");
        check(!Eval(world, "heroKnowledge", "caravan-lost") && Eval(world, "notHeroKnowledge", "caravan-lost"), "a silent fact is not hero knowledge");
        Apply(world, new QuestEffect { Type = "grant_knowledge", TargetId = "caravan-lost" });
        check(Eval(world, "heroKnowledge", "caravan-lost") && !Eval(world, "notHeroKnowledge", "caravan-lost"), "granted knowledge: heroKnowledge true, notHeroKnowledge false");

        world.SetWorldHour(10);
        check(Eval(world, "shopIsOpen", "shopkeeper"), "shopIsOpen is true during working hours");
        world.SetWorldHour(23);
        check(!Eval(world, "shopIsOpen", "shopkeeper"), "shopIsOpen is false at night");
        check(!Eval(world, "shopIsOpen", "no-such-person"), "shopIsOpen is false for an unknown person");

        check(!Eval(world, "questUnavailable", "q"), "questUnavailable is false for a quest that can still be done");
        var state = world.State();
        var closed = GameWorld.Restore(World(Quest("q", startMode: "hidden_start")), state with { Quests = [.. state.Quests.Select(q => q with { Status = "unavailable" })] }, world.Tick, 1);
        check(Eval(closed, "questUnavailable", "q"), "questUnavailable is true for a quest closed for good");

        var authored = GameplayRules.Diagnose(World(Quest("bad") with
        {
            Conditions = [new QuestCondition { Type = "worldFact" }, new QuestCondition { Type = "clockAfterTick" }, new QuestCondition { Type = "shopIsOpen", TargetId = "nobody" }]
        }));
        check(authored.Errors.Count(e => e.Path.Contains("bad", StringComparison.Ordinal) && e.Path.Contains("conditions", StringComparison.Ordinal)) == 3, "project check names a fact-less, a time-less and a person-less condition");
    }

    private static void CheckClockSurvivesSave(Action<bool, string> check)
    {
        var doc = World();
        var straight = new GameWorld(doc, 7);
        for (var i = 0; i < 1000; i++) straight.Step();
        var saved = ContractJson.Write(straight.State());
        var loaded = GameWorld.Restore(doc, ContractJson.Read<GameWorldState>(saved), straight.Tick, 7);
        var clockAgrees = true;
        for (var i = 0; i < 2000; i++)
        {
            straight.Step(); loaded.Step();
            clockAgrees &= straight.WorldHour == loaded.WorldHour && straight.WorldDay == loaded.WorldDay;
        }
        check(clockAgrees, "after loading, the clock changes hour on the same tick as a world that never saved");
        check(ContractJson.Write(straight.State()) == ContractJson.Write(loaded.State()), "a saved and loaded world stays identical to one that never saved for 2000 ticks");

        var reloaded = new GameWorld(doc, 7);
        for (var round = 0; round < 180; round++)
        {
            for (var i = 0; i < 100; i++) reloaded.Step();
            reloaded = GameWorld.Restore(doc, ContractJson.Read<GameWorldState>(ContractJson.Write(reloaded.State())), reloaded.Tick, 7);
        }
        var control = new GameWorld(doc, 7);
        for (var i = 0; i < 18000; i++) control.Step();
        check(reloaded.WorldHour == control.WorldHour && reloaded.WorldDay == control.WorldDay, "saving and loading every 100 ticks does not stop the clock");

        var moved = new GameWorld(doc, 7);
        moved.SetWorldHour(23);
        for (var i = 0; i < 450; i++) moved.Step();
        var movedBack = GameWorld.Restore(doc, ContractJson.Read<GameWorldState>(ContractJson.Write(moved.State())), moved.Tick, 7);
        for (var i = 0; i < 450; i++) { moved.Step(); movedBack.Step(); }
        check(moved.WorldHour == 0 && movedBack.WorldHour == 0 && movedBack.WorldDay == moved.WorldDay, "a clock moved by hand keeps its minutes through a save, across midnight");

        var old = straight.State() with { WorldClockTicks = null };
        var fromOld = GameWorld.Restore(doc, old, straight.Tick, 7);
        check(fromOld.WorldHour == straight.WorldHour && fromOld.WorldDay == straight.WorldDay, "a save without the exact clock still loads at its saved hour and day");
    }

    private static void CheckUnsupportedSettingsAreShown(Action<bool, string> check)
    {
        foreach (var type in new[] { "zoneEnter", "worldEvent", "interaction", "clockTick" })
        {
            var diagnostics = GameplayRules.Diagnose(World(Quest("q", triggers: [new QuestTrigger { Type = type, TargetId = "far-zone" }])));
            check(diagnostics.Warnings.Any(w => w.Code == "quest.trigger.unsupported" && w.Message.Contains(type, StringComparison.Ordinal)), $"project check warns: trigger {type} does not work yet");
        }
        foreach (var type in new[] { "spawn_npc", "despawn_npc", "change_zone_danger", "assign_job", "open_training" })
        {
            var target = type == "change_zone_danger" ? "far-zone" : "shopkeeper";
            var doc = World(Quest("q", effects: [new QuestEffect { Type = type, TargetId = target }]));
            check(GameplayRules.Diagnose(doc).Warnings.Any(w => w.Code == "quest.effect.unsupported" && w.Message.Contains(type, StringComparison.Ordinal)), $"project check warns: effect {type} does not work yet");
            var world = new GameWorld(doc, 1);
            Apply(world, doc.Quests[0].CompletionEffects[0]);
            check(world.State().Log.Any(e => e.Kind == "warning" && e.Text.Contains(type, StringComparison.Ordinal)), $"the game log says effect {type} was skipped");
        }
        check(GameplayRules.Diagnose(World(Quest("q", "escort"))).Errors.Any(w => w.Code == "quest.objective.escort_where"), "project check says when an escort has no place to lead to");

        var working = GameplayRules.Diagnose(World(Quest("q", triggers: [new QuestTrigger { Type = "enterZone", TargetId = "far-zone" }], effects: [new QuestEffect { Type = "set_flag", TargetId = "done" }])));
        check(!working.Warnings.Any(w => w.Code.EndsWith(".unsupported", StringComparison.Ordinal)), "working triggers, objectives and effects get no such warning");
    }
}
