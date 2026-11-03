using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;

static class ZoneQuestChecks
{
    public static void Run(Action<bool, string> check)
    {
        var punch = new AttackProfile { Damage = 5, Range = 1.2, ArcDegrees = 90, WindupMs = 100, ActiveMs = 100, RecoveryMs = 200 };
        CharacterDefinition Npc(string id, string name, string role = "neutral", double aggro = 0) => new()
        { Id = id, Name = name, Role = role, MaxHp = 50, Armor = 0, MoveSpeed = 3, AggroRadius = aggro, RewardGold = 0, RewardXp = 0, Attack = punch };
        WorldPlacement At(string id, string kind, double x, double z, string? definition = null) => new()
        { Id = id, AssetId = "a", SpaceId = "world-main", X = x, Z = z, Width = 1, Height = 1, Rotation = 0, Kind = kind,
          Overrides = definition is null ? null : new() { Links = new() { DefinitionId = definition } } };
        QuestObjective O(string id, string type, string target, long count = 1, bool optional = false) => new() { Id = id, Type = type, TargetId = target, Count = count, Text = id, Optional = optional ? true : null };
        var village = new QuestDefinition
        {
            Id = "q_village", Name = "Посылка", GiverCharacterId = "elder", OfferText = "Отнеси.", ProgressText = "Жду.", CompleteText = "Спасибо.",
            RewardGold = 5, RewardXp = 120, RewardFlags = ["bridge_open"],
            Steps = [
                new() { Id = "s1", Title = "Поговорить с кузнецом", Objectives = [O("talk_smith", "talk", "smith"), O("berries", "collect", "berry", 3, optional: true)] },
                new() { Id = "s2", Title = "Дойти до поля", Objectives = [O("field", "enterZone", "zone_field")] },
                new() { Id = "s3", Title = "Отдать и заплатить", Objectives = [O("give", "deliver", "parcel"), O("pay", "payGold", "smith", 10)] }]
        };
        var bridge = new QuestDefinition
        {
            Id = "q_bridge", Name = "За мостом", GiverCharacterId = "elder", OfferText = "", ProgressText = "", CompleteText = "", RewardGold = 0, RewardXp = 0,
            Conditions = [new() { Type = "flagTrue", TargetId = "bridge_open" }], Triggers = [new() { Type = "enterZone", TargetId = "zone_bridge" }],
            Objectives = [O("cross", "enterZone", "zone_beyond")]
        };
        ProjectDocument Project() => new()
        {
            SchemaVersion = 1, Id = "project-zones", Name = "Zones", Revision = 1,
            Spaces = [new() { Id = "world-main", Width = 80, Depth = 80, ChunkSize = 64, ReferenceAssetId = null }],
            Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
            Items = [new() { Id = "parcel", Name = "Посылка", Kind = "quest", Price = 0 }, new() { Id = "berry", Name = "Ягода", Kind = "material", Price = 1 }],
            Characters = [Npc("elder", "Старейшина"), Npc("smith", "Кузнец"), Npc("wolf", "Волк", "hostile", 8)],
            Quests = [village, bridge],
            Gameplay = new() { PlayerCharacterId = "builtin-hero-like", StartingGold = 20, StartingItemIds = ["parcel"] },
            Zones = [
                new() { Id = "zone_field", Name = "Поле", Type = "location", Shape = "rect", X = 40, Z = 10, Width = 6, Depth = 6, RequiresDiscovery = true },
                new() { Id = "zone_rock", Name = "Скала", Type = "landmark", Shape = "circle", X = 20, Z = 40, Radius = 3, Passability = "blocked" },
                new() { Id = "zone_bridge", Name = "Мост", Type = "transition", Shape = "polygon", X = 60, Z = 40,
                    Points = [new() { X = 57, Z = 37 }, new() { X = 63, Z = 37 }, new() { X = 63, Z = 43 }, new() { X = 57, Z = 43 }],
                    RequiredQuestId = "q_village", RequiredQuestStatus = "completed", BlockedMessage = "Стража не пускает." },
                new() { Id = "zone_beyond", Name = "За мостом", Type = "location", Shape = "circle", X = 70, Z = 40, Radius = 3 },
                new() { Id = "zone_mud", Name = "Болото", Type = "danger_area", Shape = "rect", X = 20, Z = 70, Width = 10, Depth = 6, Passability = "slow", DangerLevel = 3 },
                new() { Id = "zone_camp", Name = "Лагерь", Type = "safe", Shape = "circle", X = 40, Z = 60, Radius = 6 }],
            Placements = [At("spawn", "spawn", 10, 40), At("elder-1", "npc", 12, 40, "elder"), At("smith-1", "npc", 14, 44, "smith"), At("wolf-1", "npc", 40, 64, "wolf")]
        };
        void Run(GameWorld world, double seconds) { for (var i = 0; i < seconds * 30; i++) world.Step(); }
        void Go(GameWorld world, double x, double z, double seconds = 8) { world.Input(new() { Type = "moveTo", X = x, Z = z }); Run(world, seconds); }
        void Talk(GameWorld world, string id) { world.Input(new() { Type = "interact", TargetId = id }); Run(world, 4); }
        QuestProgress Q(GameWorld world, string id) => world.State().Quests.Single(q => q.QuestId == id);
        var hero = (GameWorld world) => world.State().Actors[0];

        // Blocked zone: walking straight through the rock stops at its edge.
        var w = new GameWorld(Project());
        Go(w, 30, 40, 6);
        check(hero(w).X < 17.2, $"blocked zone stops movement at its border (x {hero(w).X:0.0}, rock edge 17)");

        // Locked bridge: refused until the first quest is completed, with the zone's own message.
        w = new GameWorld(Project());
        Go(w, 10, 30, 4); Go(w, 56, 30, 12); Go(w, 56, 40, 4); Go(w, 66, 40, 4); // around the rock
        check(hero(w).X < 57.1 && w.State().Log.Any(e => e.Text.Contains("Стража не пускает")), $"locked zone refuses entry with its message (x {hero(w).X:0.0})");

        // Multi-step quest with optional objective, zone objective, delivery and payment.
        w = new GameWorld(Project());
        Talk(w, "elder-1");
        check(Q(w, "q_village").StepId == "s1", "talking to the giver starts a multi-step quest at its first step");
        Talk(w, "smith-1");
        check(Q(w, "q_village").StepId == "s2", "optional objective (berries) does not block the step");
        Go(w, 40, 10, 12);
        check(Q(w, "q_village").StepId == "s3" && w.State().DiscoveredZoneIds.Contains("zone_field") && w.State().Log.Any(e => e.Text.Contains("Открыто место: Поле")),
            "entering the zone completes the step and discovers the place");
        Go(w, 14, 42, 12); Talk(w, "smith-1");
        check(Q(w, "q_village").DoneObjectiveIds.Contains("pay") && w.State().Gold == 10, "paying the smith takes the gold");
        Talk(w, "elder-1");
        var done = w.State();
        check(Q(w, "q_village").Status == "completed" && !done.Bag.Contains("parcel") && done.Flags.Contains("bridge_open") && done.Xp == 120,
            "delivering to the giver completes the quest: item handed over, flag and reward granted");

        // Chain: the bridge quest starts by entering the bridge zone, only once its flag condition holds.
        Go(w, 40, 30, 10); Go(w, 56, 30, 6); Go(w, 60, 40, 6);
        check(w.State().Quests.Any(q => q.QuestId == "q_bridge" && q.Status == "active"), "zone trigger starts the next quest after the flag condition is met");
        Go(w, 70, 40, 6);
        check(Q(w, "q_bridge").Status == "completed", "the triggered quest completes by entering its target zone");

        // Save/load keeps steps, flags, discovered zones.
        var restored = GameWorld.Restore(Project(), w.State(), 99);
        check(ContractJson.Write(restored.State().Quests) == ContractJson.Write(w.State().Quests) && restored.State().Flags.SequenceEqual(w.State().Flags)
            && restored.State().DiscoveredZoneIds.Order().SequenceEqual(w.State().DiscoveredZoneIds.Order()), "save/load restores quest steps, flags and discovered zones");

        // Slow zone halves speed; safe zone keeps a hostile wolf calm.
        w = new GameWorld(Project());
        Go(w, 16, 70, 10); var start = hero(w).X;
        w.Input(new() { Type = "moveTo", X = 24, Z = 70 }); Run(w, 1);
        var slowStep = hero(w).X - start;
        w = new GameWorld(Project()); Go(w, 10, 50, 6); start = hero(w).Z;
        w.Input(new() { Type = "moveTo", X = 10, Z = 60 }); Run(w, 1);
        check(slowStep < (hero(w).Z - start) * .6, $"slow zone halves speed ({slowStep:0.00} m/s vs {hero(w).Z - start:0.00} m/s)");
        w = new GameWorld(Project());
        Go(w, 40, 58, 14); Run(w, 3);
        check(hero(w).Hp == hero(w).MaxHp, "a hostile next to a safe zone does not attack the hero inside it");
    }
}
