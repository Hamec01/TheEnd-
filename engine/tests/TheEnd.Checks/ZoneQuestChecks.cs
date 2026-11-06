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

        RunP2Checks(check);
    }

    private static void RunP2Checks(Action<bool, string> check)
    {
        var strike = new AttackProfile { Damage = 30, Range = 2.0, ArcDegrees = 120, WindupMs = 50, ActiveMs = 50, RecoveryMs = 100 };
        CharacterDefinition Char(string id, string name, string role = "neutral", double hp = 40, double aggro = 0) => new()
        { Id = id, Name = name, Role = role, MaxHp = hp, Armor = 0, MoveSpeed = 4, AggroRadius = aggro, RewardGold = 0, RewardXp = 0, Attack = strike };
        WorldPlacement Place(string id, string kind, double x, double z, string? def = null) => new()
        { Id = id, AssetId = "a", SpaceId = "world-main", X = x, Z = z, Width = 1, Height = 1, Rotation = 0, Kind = kind,
          Overrides = def is null ? null : new() { Links = new() { DefinitionId = def } } };
        QuestObjective Obj(string id, string type, string target, long count = 1, bool optional = false, string? hint = null, double? searchRadius = null) =>
            new() { Id = id, Type = type, TargetId = target, Count = count, Text = id, Optional = optional ? true : null, NavigationHint = hint, SearchRadius = searchRadius };
        void Tick(GameWorld w, int ticks) { for (var i = 0; i < ticks; i++) w.Step(); }

        // =====================================================================
        // STORY-01: Protected NPC cannot be killed until protection step expires
        // =====================================================================
        {
            var qProt = new QuestDefinition
            {
                Id = "q_prot", Name = "Охрана свидетеля", GiverCharacterId = "elder", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 10, RewardXp = 10,
                Dependencies = [new() { Id = "dep_witness", TargetKind = "npc", TargetId = "witness", Policy = "protected", Scope = "until_step", UntilStepId = "s2" }],
                Steps = [
                    new() { Id = "s1", Title = "Поговорить со старейшиной", Objectives = [Obj("o1", "talk", "elder")] },
                    new() { Id = "s2", Title = "Финал", Objectives = [Obj("o2", "enterZone", "z_end")] }
                ]
            };
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "p-story01", Name = "Story01", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 60, Depth = 60, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Characters = [Char("hero", "Герой", "player", 200), Char("elder", "Старейшина"), Char("witness", "Свидетель", "hostile", 20)],
                Quests = [qProt],
                Zones = [new() { Id = "z_end", Name = "Конец", Type = "location", Shape = "circle", X = 40, Z = 10, Radius = 4 }],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [Place("spawn", "spawn", 10, 10), Place("elder-1", "npc", 12, 10, "elder"), Place("witness-1", "npc", 10, 12, "witness")]
            };
            var w = new GameWorld(proj);
            // Start quest so s1 is active and witness is protected until s2
            w.Input(new() { Type = "interact", TargetId = "elder-1" });
            // Wait — talking to elder both starts the quest AND completes o1 if we talk again, so let's check protection on a quest where o1 is z_mid
        }
        {
            var qProt = new QuestDefinition
            {
                Id = "q_prot", Name = "Охрана свидетеля", GiverCharacterId = "elder", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 10, RewardXp = 10, StartMode = "auto_start",
                Dependencies = [new() { Id = "dep_witness", TargetKind = "npc", TargetId = "witness", Policy = "protected", Scope = "until_step", UntilStepId = "s2" }],
                Steps = [
                    new() { Id = "s1", Title = "Дойти до поста", Objectives = [Obj("o1", "enterZone", "z_post")] },
                    new() { Id = "s2", Title = "Финал", Objectives = [Obj("o2", "enterZone", "z_end")] }
                ]
            };
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "p-story01", Name = "Story01", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 60, Depth = 60, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Characters = [Char("hero", "Герой", "player", 200), Char("elder", "Старейшина"), Char("witness", "Свидетель", "hostile", 20)],
                Quests = [qProt],
                Zones = [
                    new() { Id = "z_post", Name = "Пост", Type = "location", Shape = "circle", X = 25, Z = 10, Radius = 3 },
                    new() { Id = "z_end", Name = "Конец", Type = "location", Shape = "circle", X = 40, Z = 10, Radius = 3 }
                ],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [Place("spawn", "spawn", 10, 10), Place("elder-1", "npc", 11, 10, "elder"), Place("witness-1", "npc", 10, 11.5, "witness")]
            };
            var w = new GameWorld(proj);
            w.Input(new() { Type = "interact", TargetId = "elder-1" }); Tick(w, 30);
            w.Input(new() { Type = "attack", TargetId = "witness-1" }); Tick(w, 90);
            var wit = w.State().Actors.Single(a => a.Id == "witness-1");
            check(wit.Action != "dead" && wit.Hp >= 1 && w.State().Log.Any(l => l.Text.Contains("защищён сюжетом")),
                "STORY-01: protected NPC cannot be killed while protection scope is active");

            // Advance to s2 -> protection expires -> witness can now be killed
            w.Input(new() { Type = "moveTo", X = 25, Z = 10 }); Tick(w, 150);
            check(w.State().Quests.Single().StepId == "s2", "STORY-01: quest advanced to s2");
            w.Input(new() { Type = "moveTo", X = 10, Z = 11.5 }); Tick(w, 150);
            w.Input(new() { Type = "attack", TargetId = "witness-1" }); Tick(w, 90);
            wit = w.State().Actors.Single(a => a.Id == "witness-1");
            check(wit.Action == "dead", "STORY-01: once until_step is reached, protection expires and NPC can be killed");
        }

        // =====================================================================
        // STORY-02: AlternatePath switches quest to alternateStepId when NPC dies
        // =====================================================================
        {
            var qAlt = new QuestDefinition
            {
                Id = "q_alt", Name = "Информатор", GiverCharacterId = "elder", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 50, RewardXp = 50,
                Dependencies = [new() { Id = "dep_inf", TargetKind = "npc", TargetId = "informant", Policy = "alternate_path", AlternateStepId = "s_loot_diary", NotificationPolicy = "immediate" }],
                Steps = [
                    new() { Id = "s_talk", Title = "Расспросить информатора", Objectives = [Obj("o_talk", "talk", "informant")], NextStepId = "s_report" },
                    new() { Id = "s_loot_diary", Title = "Осмотреть место гибели", Objectives = [Obj("o_zone", "enterZone", "z_hideout")], NextStepId = "s_report" },
                    new() { Id = "s_report", Title = "Доложить старейшине", Objectives = [Obj("o_rep", "talk", "elder")] }
                ]
            };
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "p-story02", Name = "Story02", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 60, Depth = 60, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Characters = [Char("hero", "Герой", "player", 200), Char("elder", "Старейшина"), Char("informant", "Информатор", "hostile", 15)],
                Quests = [qAlt],
                Zones = [new() { Id = "z_hideout", Name = "Тайник", Type = "location", Shape = "circle", X = 25, Z = 10, Radius = 4 }],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [Place("spawn", "spawn", 10, 10), Place("elder-1", "npc", 11, 10, "elder"), Place("inf-1", "npc", 10, 11.5, "informant")]
            };
            var w = new GameWorld(proj);
            w.Input(new() { Type = "interact", TargetId = "elder-1" }); Tick(w, 30);
            w.Input(new() { Type = "attack", TargetId = "inf-1" }); Tick(w, 60);
            check(w.State().Quests.Single().StepId == "s_loot_diary", "STORY-02: killing NPC with alternate_path policy switches quest to alternateStepId");
            w.Input(new() { Type = "moveTo", X = 25, Z = 10 }); Tick(w, 150);
            check(w.State().Quests.Single().StepId == "s_report", "STORY-02: completing alternate step advances to final report step");
            w.Input(new() { Type = "moveTo", X = 11, Z = 10 }); Tick(w, 150);
            w.Input(new() { Type = "interact", TargetId = "elder-1" }); Tick(w, 30);
            check(w.State().Quests.Single().Status == "completed" && w.State().Gold == 50, "STORY-02: quest completes via alternate path");
        }

        // =====================================================================
        // STORY-03: AllowPermanentLoss marks quest failed/unavailable when NPC dies
        // =====================================================================
        {
            var qLoss = new QuestDefinition
            {
                Id = "q_loss", Name = "Хрупкий союз", GiverCharacterId = "elder", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 20, RewardXp = 20,
                Dependencies = [new() { Id = "dep_ally", TargetKind = "npc", TargetId = "envoy", Policy = "allow_permanent_loss", LossStatus = "failed", NotificationPolicy = "immediate" }],
                Steps = [new() { Id = "s1", Title = "Поговорить с посланником", Objectives = [Obj("o1", "talk", "envoy")] }]
            };
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "p-story03", Name = "Story03", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 60, Depth = 60, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Characters = [Char("hero", "Герой", "player", 200), Char("elder", "Старейшина"), Char("envoy", "Посланник", "hostile", 15)],
                Quests = [qLoss],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [Place("spawn", "spawn", 10, 10), Place("elder-1", "npc", 11, 10, "elder"), Place("envoy-1", "npc", 10, 11.5, "envoy")]
            };
            var w = new GameWorld(proj);
            w.Input(new() { Type = "interact", TargetId = "elder-1" }); Tick(w, 30);
            w.Input(new() { Type = "attack", TargetId = "envoy-1" }); Tick(w, 60);
            var qState = w.State().Quests.Single();
            check(qState.Status == "failed", "STORY-03: allow_permanent_loss transitions active quest to failed (never stuck in active)");
        }

        // =====================================================================
        // STORY-04 & STORY-05: Branching transitions with priority/fallback, Outcomes, and AND/OR objectives
        // =====================================================================
        {
            var qBranch = new QuestDefinition
            {
                Id = "q_branch", Name = "Развилка", GiverCharacterId = "elder", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 10, RewardXp = 10,
                Outcomes = [
                    new() { Id = "out_peace", Title = "Мирный исход", Status = "completed", RewardGold = 100, RewardXp = 200, RewardFlags = ["peace_flag"] },
                    new() { Id = "out_force", Title = "Силовой исход", Status = "completed", RewardGold = 40, RewardXp = 80, RewardFlags = ["force_flag"] }
                ],
                Steps = [
                    new()
                    {
                        Id = "s_choice", Title = "Выбрать путь", LogicalOperator = "or",
                        Objectives = [Obj("o_north", "enterZone", "z_north"), Obj("o_south", "enterZone", "z_south")],
                        Transitions = [
                            new() { Id = "tr_peace", Priority = 20, OutcomeId = "out_peace", Conditions = [new() { Type = "zoneDiscovered", TargetId = "z_north" }] },
                            new() { Id = "tr_force", Priority = 10, IsFallback = true, OutcomeId = "out_force" }
                        ]
                    }
                ]
            };
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "p-story04", Name = "Story04", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 60, Depth = 60, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Characters = [Char("hero", "Герой", "player", 200), Char("elder", "Старейшина")],
                Quests = [qBranch],
                Zones = [
                    new() { Id = "z_north", Name = "Север", Type = "location", Shape = "circle", X = 25, Z = 10, Radius = 4, RequiresDiscovery = true },
                    new() { Id = "z_south", Name = "Юг", Type = "location", Shape = "circle", X = 10, Z = 25, Radius = 4, RequiresDiscovery = true }
                ],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [Place("spawn", "spawn", 10, 10), Place("elder-1", "npc", 11, 10, "elder")]
            };
            // Branch A: go North -> OR satisfied -> priority 20 transition -> out_peace
            var wA = new GameWorld(proj);
            wA.Input(new() { Type = "interact", TargetId = "elder-1" }); Tick(wA, 30);
            wA.Input(new() { Type = "moveTo", X = 25, Z = 10 }); Tick(wA, 150);
            var qsA = wA.State().Quests.Single();
            check(qsA.Status == "completed" && qsA.OutcomeId == "out_peace" && wA.State().Gold == 100 && wA.State().Flags.Contains("peace_flag") && !wA.State().Flags.Contains("force_flag"),
                "STORY-04/05: OR objective + priority transition selects out_peace and grants only its reward");

            // Branch B: go South -> OR satisfied -> fallback transition -> out_force
            var wB = new GameWorld(proj);
            wB.Input(new() { Type = "interact", TargetId = "elder-1" }); Tick(wB, 30);
            wB.Input(new() { Type = "moveTo", X = 10, Z = 25 }); Tick(wB, 150);
            var qsB = wB.State().Quests.Single();
            check(qsB.Status == "completed" && qsB.OutcomeId == "out_force" && wB.State().Gold == 40 && wB.State().Flags.Contains("force_flag") && !wB.State().Flags.Contains("peace_flag"),
                "STORY-04/05: OR objective + fallback transition selects out_force and grants only its reward");
        }

        // =====================================================================
        // STORY-06 & STORY-07: OfferAndAccept (decline keeps available) & HiddenStart
        // =====================================================================
        {
            var qOffer = new QuestDefinition
            {
                Id = "q_offer", Name = "Контракт", GiverCharacterId = "elder", OfferText = "Возьмёшься?", ProgressText = "", CompleteText = "",
                RewardGold = 25, RewardXp = 25, StartMode = "offer_and_accept",
                Steps = [new() { Id = "s1", Title = "Дойти", Objectives = [Obj("o1", "enterZone", "z_clue")] }]
            };
            var qHidden = new QuestDefinition
            {
                Id = "q_hidden", Name = "Тайный след", GiverCharacterId = "elder", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 30, RewardXp = 30, StartMode = "hidden_start",
                RevealConditions = [new() { Type = "zoneDiscovered", TargetId = "z_clue" }],
                Steps = [new() { Id = "s1", Title = "Вернуться к старейшине", Objectives = [Obj("o1", "talk", "elder")] }]
            };
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "p-story06", Name = "Story06", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 60, Depth = 60, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Characters = [Char("hero", "Герой", "player", 200), Char("elder", "Старейшина")],
                Quests = [qOffer, qHidden],
                Zones = [new() { Id = "z_clue", Name = "Улика", Type = "location", Shape = "circle", X = 25, Z = 10, Radius = 4, RequiresDiscovery = true }],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [Place("spawn", "spawn", 10, 10), Place("elder-1", "npc", 11, 10, "elder")]
            };
            var w = new GameWorld(proj);
            check(w.State().Quests.Single(q => q.QuestId == "q_hidden").IsHidden == true && w.State().QuestMarkers.All(m => m.QuestId != "q_hidden"),
                "STORY-07: hidden_start quest starts hidden from journal and markers");

            // Talk to elder -> offers q_offer
            w.Input(new() { Type = "interact", TargetId = "elder-1" }); Tick(w, 30);
            check(w.State().Quests.Single(q => q.QuestId == "q_offer").Status == "offered", "STORY-06: talking to giver offers offer_and_accept quest");
            // Decline -> quest is removed from active/offered and NOT failed
            w.Input(new() { Type = "declineQuest", QuestId = "q_offer" }); Tick(w, 5);
            check(w.State().Quests.All(q => q.QuestId != "q_offer"), "STORY-06: declining offered quest leaves it available (not failed)");
            // Talk again -> re-offered -> accept -> active
            w.Input(new() { Type = "interact", TargetId = "elder-1" }); Tick(w, 30);
            w.Input(new() { Type = "acceptQuest", QuestId = "q_offer" }); Tick(w, 5);
            check(w.State().Quests.Single(q => q.QuestId == "q_offer").Status == "active", "STORY-06: accepting offered quest activates it");

            // Walk into z_clue -> completes q_offer AND reveals q_hidden
            w.Input(new() { Type = "moveTo", X = 25, Z = 10 }); Tick(w, 150);
            check(w.State().Quests.Single(q => q.QuestId == "q_offer").Status == "completed" && w.State().Quests.Single(q => q.QuestId == "q_hidden").IsHidden == false,
                "STORY-07: discovering clue zone reveals hidden_start quest");
        }

        // =====================================================================
        // STORY-08: Validator catches broken step refs, unreachable steps, cycles, and policy conflicts
        // =====================================================================
        {
            var badQuest1 = new QuestDefinition
            {
                Id = "q_bad1", Name = "Ошибки графа", GiverCharacterId = "elder", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 0, RewardXp = 0,
                Dependencies = [new() { Id = "d1", TargetKind = "npc", TargetId = "bandit", Policy = "protected" }],
                Steps = [
                    new() { Id = "s1", Title = "Цикл1", Objectives = [Obj("o1", "kill", "bandit")], NextStepId = "s2" },
                    new() { Id = "s2", Title = "Цикл2", Objectives = [Obj("o2", "talk", "elder")], NextStepId = "s1" },
                    new() { Id = "s_orphan", Title = "Остров", Objectives = [Obj("o3", "talk", "elder")], NextStepId = "s_missing" }
                ]
            };
            var badQuest2 = new QuestDefinition
            {
                Id = "q_bad2", Name = "Конфликт", GiverCharacterId = "elder", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 0, RewardXp = 0,
                Dependencies = [new() { Id = "d2", TargetKind = "npc", TargetId = "bandit", Policy = "allow_permanent_loss", LossStatus = "failed" }],
                Steps = [new() { Id = "s1", Title = "Этап", Objectives = [Obj("o1", "talk", "elder")] }]
            };
            var badProj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "p-story08", Name = "Story08", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 60, Depth = 60, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Characters = [Char("hero", "Герой", "player"), Char("elder", "Старейшина"), Char("bandit", "Бандит", "hostile")],
                Quests = [badQuest1, badQuest2],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [Place("spawn", "spawn", 10, 10), Place("elder-1", "npc", 12, 10, "elder"), Place("bandit-1", "npc", 20, 20, "bandit")]
            };
            var diag = GameplayRules.Diagnose(badProj);
            check(diag.Errors.Any(e => e.Code == "quest.step.missing")
                && diag.Errors.Any(e => e.Code == "quest.step.cycle")
                && diag.Errors.Any(e => e.Code == "quest.dependency.conflict")
                && diag.Errors.Any(e => e.Code == "quest.step.unreachable"),
                "STORY-08: validator detects broken nextStepId, unguarded cycle, unreachable step, and protected vs kill/loss conflict");
        }

        // =====================================================================
        // STORY-09: Save/Load with removed questId or stepId transitions to definition_missing without crash
        // =====================================================================
        {
            var qOrig = new QuestDefinition
            {
                Id = "q_orig", Name = "Временный", GiverCharacterId = "elder", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 0, RewardXp = 0,
                Steps = [new() { Id = "s_old", Title = "Старый", Objectives = [Obj("o1", "talk", "elder")] }]
            };
            var proj1 = new ProjectDocument
            {
                SchemaVersion = 1, Id = "p-story09", Name = "Story09", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 60, Depth = 60, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Characters = [Char("hero", "Герой", "player"), Char("elder", "Старейшина")],
                Quests = [qOrig],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [Place("spawn", "spawn", 10, 10), Place("elder-1", "npc", 11, 10, "elder")]
            };
            var w1 = new GameWorld(proj1);
            var savedWithMissingStep = w1.State() with
            {
                Quests = [
                    new QuestProgress { QuestId = "q_orig", Status = "active", StepId = "s_deleted_step", ObjectiveIndex = 0, Count = 0 },
                    new QuestProgress { QuestId = "q_deleted_quest", Status = "active", StepId = "s1", ObjectiveIndex = 0, Count = 0 }
                ]
            };
            var restored = GameWorld.Restore(proj1, savedWithMissingStep, 10);
            check(restored.State().Quests.All(q => q.Status == "definition_missing"),
                "STORY-09: restoring save with removed questId or stepId sets status to definition_missing without throwing");
        }

        // =====================================================================
        // QUEST-01, QUEST-02, QUEST-03: Quest items protection/auto-removal, scripted interactions, idempotent rewards
        // =====================================================================
        {
            var qItemTest = new QuestDefinition
            {
                Id = "q_seal", Name = "Печать гильдии", GiverCharacterId = "elder", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 75, RewardXp = 50,
                Steps = [
                    new() { Id = "s1", Title = "Найти печать", Objectives = [Obj("o_collect", "collect", "seal_item")] },
                    new() { Id = "s2", Title = "Вернуться", Objectives = [Obj("o_talk", "talk", "elder")] }
                ]
            };
            var interChest = new QuestInteractionDefinition
            {
                Id = "inter_chest", Name = "Разбитый сундук", TriggerType = "zone_inspect", TargetId = "z_wreck",
                Prompt = "Осмотреть сундук", Description = "В обломках блестит печать.", ConsumeOnUse = true,
                Choices = [
                    new()
                    {
                        Id = "ch_take", Text = "Забрать печать", ResultText = "Печать у вас.",
                        Effects = [new() { Type = "grant_item", TargetId = "seal_item", Amount = 1 }, new() { Type = "grant_gold", TargetId = "hero", Amount = 15 }]
                    }
                ]
            };
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "p-quest01", Name = "Quest01", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 60, Depth = 60, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Items = [new() { Id = "seal_item", Name = "Печать", Kind = "quest", Price = 100, LinkedQuestId = "q_seal", CanDrop = false, CanSell = false, CanTrade = false, RemoveOnQuestComplete = true }],
                Characters = [Char("hero", "Герой", "player"), Char("elder", "Старейшина")],
                Quests = [qItemTest],
                QuestInteractions = [interChest],
                Zones = [new() { Id = "z_wreck", Name = "Место крушения", Type = "quest_area", Shape = "circle", X = 20, Z = 10, Radius = 4 }],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [Place("spawn", "spawn", 10, 10), Place("elder-1", "npc", 11, 10, "elder")]
            };
            var w = new GameWorld(proj);
            w.Input(new() { Type = "interact", TargetId = "elder-1" }); Tick(w, 30);
            w.Input(new() { Type = "inspectZone", TargetId = "z_wreck" }); Tick(w, 5);
            check(w.State().ActiveInteraction?.InteractionId == "inter_chest", "QUEST-02: inspecting zone opens scripted QuestInteraction");
            w.Input(new() { Type = "chooseInteraction", InteractionId = "inter_chest", ChoiceId = "ch_take" }); Tick(w, 5);
            check(w.State().Bag.Contains("seal_item") && w.State().Gold == 15 && w.State().Quests.Single().StepId == "s2",
                "QUEST-02: choosing interaction option grants quest item, gold, and advances collect objective");

            // Repeat interaction after save/load is blocked by ConsumeOnUse & rewardReceipts
            var wReload = GameWorld.Restore(proj, w.State(), w.Tick);
            wReload.Input(new() { Type = "inspectZone", TargetId = "z_wreck" });
            wReload.Input(new() { Type = "chooseInteraction", InteractionId = "inter_chest", ChoiceId = "ch_take" });
            check(wReload.State().Bag.Count(i => i == "seal_item") == 1 && wReload.State().Gold == 15,
                "QUEST-02/03: ConsumeOnUse and rewardReceiptIds prevent duplicate item/gold after save/load");

            // Quest item cannot be dropped, sold, or traded
            wReload.Input(new() { Type = "dropItem", ItemId = "seal_item" });
            wReload.Input(new() { Type = "sellItem", ItemId = "seal_item" });
            wReload.Input(new() { Type = "tradeItem", ItemId = "seal_item" });
            check(wReload.State().Bag.Contains("seal_item") && wReload.State().Gold == 15,
                "QUEST-01: quest item cannot be dropped, sold, or traded");

            // Complete quest -> quest item is automatically removed from bag
            wReload.Input(new() { Type = "interact", TargetId = "elder-1" }); Tick(wReload, 30);
            check(wReload.State().Quests.Single().Status == "completed" && !wReload.State().Bag.Contains("seal_item") && wReload.State().Gold == 90,
                "QUEST-01/03: completing quest removes linked quest item and pays completion reward once");
        }

        // =====================================================================
        // NAV-01 & NAV-02: Passability layers, priority overlap, and navigation hint preferences
        // =====================================================================
        {
            var qNav = new QuestDefinition
            {
                Id = "q_nav", Name = "Разведка", GiverCharacterId = "elder", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 10, RewardXp = 10,
                Steps = [new() { Id = "s1", Title = "Найти лагерь", Objectives = [Obj("o1", "enterZone", "z_target", hint: "exact_marker", searchRadius: 15)] }]
            };
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "p-nav01", Name = "Nav01", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 60, Depth = 60, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Characters = [Char("hero", "Герой", "player"), Char("elder", "Старейшина")],
                Quests = [qNav],
                Zones = [
                    // River is blocked (priority 1), Bridge overlaps it with walkable (priority 10)
                    new() { Id = "z_river", Name = "Река", Type = "location", Shape = "rect", X = 20, Z = 10, Width = 6, Depth = 20, Passability = "water", Priority = 1 },
                    new() { Id = "z_bridge", Name = "Мост", Type = "transition", Shape = "rect", X = 20, Z = 10, Width = 8, Depth = 4, Passability = "walkable", Priority = 10 },
                    new() { Id = "z_target", Name = "Лагерь", Type = "location", Shape = "circle", X = 35, Z = 10, Radius = 4 }
                ],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [Place("spawn", "spawn", 10, 10), Place("elder-1", "npc", 11, 10, "elder")]
            };
            var w = new GameWorld(proj);
            w.Input(new() { Type = "interact", TargetId = "elder-1" }); Tick(w, 30);
            check(w.State().QuestMarkers.Any(m => m.Kind == "objective_exact"), "NAV-02: exact_marker produces objective_exact marker by default");
            w.Input(new() { Type = "setNavigationHintPreference", HintPreference = "approximate" });
            check(w.State().QuestMarkers.Any(m => m.Kind == "objective_area" && m.Radius == 15), "NAV-02: approximate preference converts exact marker into objective_area circle");
            w.Input(new() { Type = "setNavigationHintPreference", HintPreference = "off" });
            check(w.State().QuestMarkers.Count == 0, "NAV-02: off preference hides all quest map markers");

            // Walk across the bridge over the blocked river
            w.Input(new() { Type = "moveTo", X = 30, Z = 10 }); Tick(w, 180);
            check(w.State().Actors[0].X > 25, "NAV-01: higher-priority walkable bridge zone overrides lower-priority blocked water zone");
        }

        // =====================================================================
        // DYN-01..04: Dynamic quest templates, parameter validation, deduplication, cooldown, save/load
        // =====================================================================
        {
            var tpl = new DynamicQuestTemplate
            {
                Id = "tpl_deficit", Name = "Дефицит", WorldEventType = "resource_deficit", StartMode = "auto_start",
                GiverCharacterId = "elder", ObjectiveType = "deliver", TargetCount = 2,
                TitleTemplate = "Доставить {item}", OfferTextTemplate = "Нужен {item}", ProgressTextTemplate = "Ждём {item}", CompleteTextTemplate = "Готово",
                RewardGold = 35, RewardXp = 20, CooldownTicks = 300, MaxActiveInstances = 1
            };
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "p-dyn", Name = "Dyn", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 60, Depth = 60, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Items = [new() { Id = "iron_ore", Name = "Руда", Kind = "material", Price = 5 }],
                Characters = [Char("hero", "Герой", "player"), Char("elder", "Старейшина")],
                DynamicQuestTemplates = [tpl],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = ["iron_ore", "iron_ore"] },
                Placements = [Place("spawn", "spawn", 10, 10), Place("elder-1", "npc", 11, 10, "elder")]
            };
            var w = new GameWorld(proj, seed: 42);
            // Invalid subject ("no_such_item") is rejected cleanly without creating a dynamic quest
            w.Input(new() { Type = "triggerWorldEvent", EventType = "resource_deficit", SubjectId = "no_such_item", TargetId = "ev_bad" });
            check(w.State().DynamicQuests.Count == 0, "DYN-02: unbound/invalid dynamic quest parameters are rejected without creating broken quests");

            // Valid subject creates dynamic quest instance
            w.Input(new() { Type = "triggerWorldEvent", EventType = "resource_deficit", SubjectId = "iron_ore", TargetId = "ev_1" });
            check(w.State().DynamicQuests.Count == 1 && w.State().Quests.Count == 1, "DYN-01: valid world event instantiates dynamic quest from template");

            // Duplicate WorldEventId or MaxActiveInstances=1 blocks second instance
            w.Input(new() { Type = "triggerWorldEvent", EventType = "resource_deficit", SubjectId = "iron_ore", TargetId = "ev_1" });
            w.Input(new() { Type = "triggerWorldEvent", EventType = "resource_deficit", SubjectId = "iron_ore", TargetId = "ev_2" });
            check(w.State().DynamicQuests.Count == 1, "DYN-03: deduplication and maxActiveInstances prevent duplicate dynamic quests");

            // Save/load preserves dynamic quest instance and allows completing it
            var wRestored = GameWorld.Restore(proj, w.State(), w.Tick, 42);
            wRestored.Input(new() { Type = "interact", TargetId = "elder-1" }); Tick(wRestored, 30);
            check(wRestored.State().Quests.Single().Status == "completed" && wRestored.State().Gold == 35,
                "DYN-04: dynamic quest instance survives save/load and completes with reward");
        }

        // =====================================================================
        // KNOW-01..03: Separation of WorldFacts and HeroKnowledge (on_discovery, on_message, silent)
        // =====================================================================
        {
            var qKnow = new QuestDefinition
            {
                Id = "q_know", Name = "Связанный на заставе", GiverCharacterId = "elder", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 40, RewardXp = 40,
                Dependencies = [new() { Id = "dep_scout", TargetKind = "npc", TargetId = "scout", Policy = "alternate_path", AlternateStepId = "s_avenge", NotificationPolicy = "on_discovery", DiscoveryZoneId = "z_outpost" }],
                Steps = [
                    new() { Id = "s_meet", Title = "Встретить разведчика", Objectives = [Obj("o_meet", "talk", "scout")] },
                    new() { Id = "s_avenge", Title = "Доложить о гибели разведчика", Objectives = [Obj("o_rep", "talk", "elder")] }
                ]
            };
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "p-know", Name = "Know", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 80, Depth = 80, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Items = [new() { Id = "scout_letter", Name = "Донесение", Kind = "quest", Price = 0, KnowledgeFactId = "npc_dead_scout" }],
                Characters = [Char("hero", "Герой", "player", 200), Char("elder", "Старейшина"), Char("scout", "Разведчик", "ally", 10), Char("raider", "Налётчик", "hostile", 80, aggro: 8)],
                Quests = [qKnow],
                Zones = [new() { Id = "z_outpost", Name = "Дальняя застава", Type = "location", Shape = "circle", X = 65, Z = 65, Radius = 8 }],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = ["scout_letter"] },
                Placements = [Place("spawn", "spawn", 10, 10), Place("elder-1", "npc", 10.5, 10, "elder"), Place("scout-1", "npc", 65, 65, "scout"), Place("raider-1", "npc", 71, 65, "raider")]
            };
            var w = new GameWorld(proj);
            w.Input(new() { Type = "interact", TargetId = "elder-1" }); Tick(w, 2);
            // Raider walks over and kills scout far away at (65, 65) while hero is at (10, 10)
            Tick(w, 90);
            var qAfterDeath = w.State().Quests.Single();
            check(w.State().WorldFacts.Any(f => f.Id == "npc_dead_scout")
                && w.State().HeroKnowledge.Count == 0
                && qAfterDeath.StepId == "s_avenge"
                && qAfterDeath.KnownStepId == "s_meet"
                && w.State().QuestMarkers.Any(m => m.ObjectiveId == "o_meet"),
                "KNOW-01: remote NPC death updates objective WorldFacts and StepId, but KnownStepId and map markers do not leak before discovery");

            // Reading the letter grants knowledge and updates KnownStepId & markers
            w.Input(new() { Type = "use", ItemId = "scout_letter" });
            var qAfterLetter = w.State().Quests.Single();
            check(w.State().HeroKnowledge.Any(k => k.FactId == "npc_dead_scout")
                && qAfterLetter.KnownStepId == "s_avenge"
                && w.State().QuestMarkers.Any(m => m.ObjectiveId == "o_rep"),
                "KNOW-02/03: learning the fact via message/discovery synchronizes KnownStepId and updates map markers");
        }

        // =====================================================================
        // TIME-01..05: Authoritative tick deadlines (fail, alternate_path, change_reward, save/load)
        // =====================================================================
        {
            var qTime = new QuestDefinition
            {
                Id = "q_time", Name = "Срочный груз", GiverCharacterId = "elder", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 100, RewardXp = 50,
                Deadline = new() { StartTrigger = "on_accept", DurationTicks = 60, Outcome = "change_reward", AlternateRewardGold = 30, AlternateRewardXp = 20 },
                Steps = [new() { Id = "s1", Title = "Доставить", Objectives = [Obj("o1", "enterZone", "z_dest")] }]
            };
            var qFailTime = new QuestDefinition
            {
                Id = "q_fail_time", Name = "Спасти пленника", GiverCharacterId = "elder", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 50, RewardXp = 50,
                Deadline = new() { StartTrigger = "on_accept", DurationTicks = 40, Outcome = "fail" },
                Steps = [new() { Id = "s1", Title = "Успеть", Objectives = [Obj("o1", "enterZone", "z_dest")] }]
            };
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "p-time", Name = "Time", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 60, Depth = 60, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Characters = [Char("hero", "Герой", "player"), Char("elder", "Старейшина")],
                Quests = [qTime, qFailTime],
                Zones = [new() { Id = "z_dest", Name = "Пункт", Type = "location", Shape = "circle", X = 20, Z = 10, Radius = 4 }],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [Place("spawn", "spawn", 10, 10), Place("elder-1", "npc", 11, 10, "elder")]
            };
            var w = new GameWorld(proj);
            w.Input(new() { Type = "interact", TargetId = "elder-1" }); Tick(w, 20);
            // Save/load mid-deadline preserves remaining ticks
            var wMid = GameWorld.Restore(proj, w.State(), w.Tick);
            Tick(wMid, 25); // Total > 40 ticks -> q_fail_time fails, q_time still active
            check(wMid.State().Quests.Single(q => q.QuestId == "q_fail_time").Status == "failed"
                && wMid.State().Quests.Single(q => q.QuestId == "q_time").Status == "active",
                "TIME-01/04: deadline preserved across save/load and expires at exact tick");

            Tick(wMid, 25); // Total > 60 ticks -> q_time reward changed
            wMid.Input(new() { Type = "moveTo", X = 20, Z = 10 }); Tick(wMid, 120);
            check(wMid.State().Quests.Single(q => q.QuestId == "q_time").Status == "completed" && wMid.State().Gold == 30,
                "TIME-02/05: change_reward deadline reduces completion payout deterministically");
        }

        // =====================================================================
        // DATA-01 (P2-006): LegacyQuestZoneImporter non-destructive compatibility adapter
        // =====================================================================
        {
            const string legacyJson = """
            {
              "zones": [
                { "id": "z_old_town", "name": "Старый город", "type": "city", "shape": "circle", "x": 30, "z": 30, "radius": 12, "passability": "walkable", "priority": 5, "legacyUiZoom": 1.5 }
              ],
              "items": [
                { "id": "old_ledger", "name": "Книга учёта", "kind": "quest", "price": 0, "linkedQuestId": "q_old_audit" }
              ],
              "quests": [
                {
                  "id": "q_old_audit",
                  "title": "Ревизия склада",
                  "giverId": "elder",
                  "startMode": "offer_and_accept",
                  "offerText": "Проверь склад.",
                  "progressText": "Жду отчёт.",
                  "completeText": "Отлично.",
                  "rewardGold": 45,
                  "rewardXp": 60,
                  "steps": [
                    {
                      "id": "s1",
                      "title": "Забрать книгу",
                      "objectives": [
                        { "id": "o1", "type": "collect", "targetId": "old_ledger", "count": 1, "text": "Найти книгу учёта" }
                      ]
                    }
                  ]
                }
              ]
            }
            """;
            var report = LegacyQuestZoneImporter.AnalyzeAndConvert(legacyJson);
            check(report.Zones.Count == 1 && report.Items.Count == 1 && report.Quests.Count == 1
                && report.Fields.Any(f => f.Status == "skipped_by_design" && f.FieldName == "legacyUiZoom"),
                "DATA-01: LegacyQuestZoneImporter converts legacy JSON and classifies imported/converted/skipped_by_design fields");
        }

        // =====================================================================
        // QUEST-04 (P2-009): Vertical Slice «Пропажа каравана» (End-to-End both endings + save/load)
        // =====================================================================
        {
            var caravanQuest = new QuestDefinition
            {
                Id = "q_caravan",
                Name = "Пропажа каравана",
                GiverCharacterId = "merchant",
                StartMode = "offer_and_accept",
                OfferText = "Мой караван пропал у ущелья. Найдёшь печать и груз?",
                ProgressText = "Осмотри место крушения каравана.",
                CompleteText = "Дело закрыто.",
                RewardGold = 80,
                RewardXp = 100,
                Dependencies = [
                    new() { Id = "dep_merchant", TargetKind = "npc", TargetId = "merchant", Policy = "protected", Scope = "while_quest_active" }
                ],
                Outcomes = [
                    new() { Id = "ending_law", Title = "Закон и порядок", Status = "completed", CompleteText = "Груз возвращён купцу!", RewardGold = 120, RewardXp = 150, RewardFlags = ["caravan_saved"] },
                    new() { Id = "ending_shadow", Title = "Тайная сделка", Status = "completed", CompleteText = "Контрабандист щедро заплатил за молчание.", RewardGold = 180, RewardXp = 90, RewardFlags = ["smuggler_ally"] }
                ],
                Steps = [
                    new()
                    {
                        Id = "s_inspect_wreck",
                        Title = "Осмотреть разбитый караван",
                        Objectives = [Obj("o_seal", "collect", "caravan_seal", 1, hint: "approximate_area", searchRadius: 10)],
                        NextStepId = "s_decide"
                    },
                    new()
                    {
                        Id = "s_decide",
                        Title = "Решить судьбу улик",
                        LogicalOperator = "or",
                        Objectives = [
                            Obj("o_return_merchant", "talk", "merchant"),
                            Obj("o_deal_smuggler", "choice", "ch_accept_deal")
                        ],
                        Transitions = [
                            new() { Id = "tr_shadow", Priority = 20, OutcomeId = "ending_shadow", Conditions = [new() { Type = "flagTrue", TargetId = "chose_smuggler" }] },
                            new() { Id = "tr_law", Priority = 10, IsFallback = true, OutcomeId = "ending_law" }
                        ]
                    }
                ]
            };
            var wreckInteraction = new QuestInteractionDefinition
            {
                Id = "inter_wreck", Name = "Разбитая повозка", TriggerType = "zone_inspect", TargetId = "z_wreck",
                Prompt = "Обыскать повозку", Description = "Среди обломков лежит сундучок с купеческой печатью.", ConsumeOnUse = true,
                Choices = [
                    new() { Id = "ch_take_seal", Text = "Взять купеческую печать", ResultText = "Вы забрали печать каравана.", Effects = [new() { Type = "grant_item", TargetId = "caravan_seal", Amount = 1 }] }
                ]
            };
            var smugglerInteraction = new QuestInteractionDefinition
            {
                Id = "inter_smuggler", Name = "Предложение контрабандиста", TriggerType = "npc_interact", TargetId = "smuggler",
                Prompt = "Поговорить о печати", Description = "Отдай печать мне, и получишь больше золота.", ConsumeOnUse = true,
                Conditions = [new() { Type = "hasItem", TargetId = "caravan_seal" }],
                Choices = [
                    new() { Id = "ch_accept_deal", Text = "Тайно отдать печать контрабандисту", ResultText = "Сделка заключена.", Effects = [new() { Type = "set_flag", TargetId = "chose_smuggler" }] }
                ]
            };
            var sliceProj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "p-caravan-slice", Name = "Пропажа каравана", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 80, Depth = 80, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Items = [new() { Id = "caravan_seal", Name = "Купеческая печать", Kind = "quest", Price = 0, LinkedQuestId = "q_caravan", CanDrop = false, CanSell = false, CanTrade = false, RemoveOnQuestComplete = true }],
                Characters = [Char("hero", "Герой", "player", 200), Char("merchant", "Купец Марк"), Char("smuggler", "Контрабандист Велес")],
                Quests = [caravanQuest],
                QuestInteractions = [wreckInteraction, smugglerInteraction],
                Zones = [new() { Id = "z_wreck", Name = "Ущелье каравана", Type = "quest_area", Shape = "circle", X = 30, Z = 10, Radius = 5, RequiresDiscovery = true }],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [Place("spawn", "spawn", 10, 10), Place("merchant-1", "npc", 11, 10, "merchant"), Place("smuggler-1", "npc", 12, 14, "smuggler")]
            };
            check(GameplayRules.Diagnose(sliceProj).Errors.Count == 0, "QUEST-04: vertical slice 'Пропажа каравана' passes all GameplayRules diagnostics");

            // Run up to decision step, then branch via Save/Load into both endings
            var w = new GameWorld(sliceProj);
            w.Input(new() { Type = "interact", TargetId = "merchant-1" }); Tick(w, 30);
            w.Input(new() { Type = "acceptQuest", QuestId = "q_caravan" }); Tick(w, 5);
            w.Input(new() { Type = "inspectZone", TargetId = "z_wreck" });
            w.Input(new() { Type = "chooseInteraction", InteractionId = "inter_wreck", ChoiceId = "ch_take_seal" }); Tick(w, 5);
            check(w.State().Quests.Single().StepId == "s_decide" && w.State().Bag.Contains("caravan_seal"),
                "QUEST-04: inspecting caravan wreck grants quest item and advances to decision step");

            var decisionSnapshot = w.State();

            // Ending 1: Return to Merchant -> Law ending
            var wLaw = GameWorld.Restore(sliceProj, decisionSnapshot, w.Tick);
            wLaw.Input(new() { Type = "interact", TargetId = "merchant-1" }); Tick(wLaw, 30);
            var qsLaw = wLaw.State().Quests.Single();
            check(qsLaw.Status == "completed" && qsLaw.OutcomeId == "ending_law" && wLaw.State().Gold == 120 && !wLaw.State().Bag.Contains("caravan_seal"),
                "QUEST-04: Law branch completes with ending_law, 120 gold, and removes quest item");

            // Ending 2: Deal with Smuggler -> Shadow ending
            var wShadow = GameWorld.Restore(sliceProj, decisionSnapshot, w.Tick);
            wShadow.Input(new() { Type = "interact", TargetId = "smuggler-1" }); Tick(wShadow, 30);
            wShadow.Input(new() { Type = "chooseInteraction", InteractionId = "inter_smuggler", ChoiceId = "ch_accept_deal" }); Tick(wShadow, 5);
            var qsShadow = wShadow.State().Quests.Single();
            check(qsShadow.Status == "completed" && qsShadow.OutcomeId == "ending_shadow" && wShadow.State().Gold == 180 && !wShadow.State().Bag.Contains("caravan_seal"),
                "QUEST-04: Shadow branch completes with ending_shadow, 180 gold, and removes quest item");
        }

        // =====================================================================
        // P2-004: Terrain Passability Brush (walkable, blocked, water, swamp, road, danger, erase)
        // =====================================================================
        {
            var pTerrain = new ProjectDocument
            {
                SchemaVersion = 1, Id = "p-terrain-brush", Name = "Terrain Brush Project", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 120, Depth = 120, ChunkSize = 32, ReferenceAssetId = null }],
                Chunks = [
                    new() { Id = "chunk-0-0", SpaceId = "world-main", X = 0, Z = 0 },
                    new() { Id = "chunk-1-0", SpaceId = "world-main", X = 32, Z = 0 }
                ],
                Assets = [],
                Characters = [
                    Char("hero", "Герой", "player") with { MoveSpeed = 6.0 },
                    Char("runner", "Бегун", "neutral") with { MoveSpeed = 6.0 }
                ],
                TerrainStrokes = [
                    // Stroke 1: Water river stretching along Z at X = 20
                    new() {
                        Id = "str-river", SpaceId = "world-main", Material = "water", Radius = 3.0,
                        Points = [new() { X = 20, Z = 0 }, new() { X = 20, Z = 50 }],
                        Passability = "water", SpeedMultiplier = 0.45
                    },
                    // Stroke 2: Blocked wall at X = 40, Z in [0..30]
                    new() {
                        Id = "str-wall", SpaceId = "world-main", Material = "blocked", Radius = 2.0,
                        Points = [new() { X = 40, Z = 0 }, new() { X = 40, Z = 30 }],
                        Passability = "blocked"
                    },
                    // Stroke 3: Walkable bridge over the river at Z = 15, crossing X from 15 to 25
                    new() {
                        Id = "str-bridge", SpaceId = "world-main", Material = "walkable", Radius = 2.0,
                        Points = [new() { X = 15, Z = 15 }, new() { X = 25, Z = 15 }],
                        Passability = "walkable"
                    },
                    // Stroke 4: Road running from X = 50 to X = 90 at Z = 15 (accelerates by 1.25)
                    new() {
                        Id = "str-road", SpaceId = "world-main", Material = "road", Radius = 2.5,
                        Points = [new() { X = 50, Z = 15 }, new() { X = 90, Z = 15 }],
                        Passability = "road", SpeedMultiplier = 1.25
                    },
                    // Stroke 5: Swamp at X = 50 to X = 90 at Z = 40 (slows down to 0.55)
                    new() {
                        Id = "str-swamp", SpaceId = "world-main", Material = "swamp", Radius = 3.0,
                        Points = [new() { X = 50, Z = 40 }, new() { X = 90, Z = 40 }],
                        Passability = "swamp", SpeedMultiplier = 0.55
                    },
                    // Stroke 6: Danger hazard area at X = 80, Z = 80
                    new() {
                        Id = "str-danger", SpaceId = "world-main", Material = "danger", Radius = 4.0,
                        Points = [new() { X = 80, Z = 80 }],
                        Passability = "danger", SpeedMultiplier = 0.9, DangerLevel = 5
                    },
                    // Stroke 7: Blocked stroke crossing the chunk border at X = 32
                    new() {
                        Id = "str-border-blocked", SpaceId = "world-main", Material = "blocked", Radius = 2.0,
                        Points = [new() { X = 25, Z = 70 }, new() { X = 39, Z = 70 }],
                        Passability = "blocked"
                    }
                ],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [
                    Place("spawn", "spawn", 5, 15),
                    Place("runner-1", "npc", 5, 30, "runner")
                ]
            };

            var w = new GameWorld(pTerrain);

            // TERRAIN-01: Blocked and Water strokes prevent actor standing and passage
            check(w.IsBlockedTerrain(20, 30), "TERRAIN-01: water stroke is recognized as blocked terrain");
            check(!w.CanStand(20, 30), "TERRAIN-01: CanStand returns false inside water stroke");
            check(w.IsBlockedTerrain(40, 15), "TERRAIN-01: blocked stroke is recognized as blocked terrain");
            check(!w.CanStand(40, 15), "TERRAIN-01: CanStand returns false inside blocked stroke");

            // Hero attempts to walk through the river where there is no bridge (Z = 30)
            w.Input(new() { Type = "moveTo", X = 30, Z = 30 });
            Tick(w, 120);
            check(w.State().Actors[0].X < 18, "TERRAIN-01: player movement stops before water stroke (cannot cross)");

            // TERRAIN-02: Walkable bridge stroke overrides underlying water stroke
            check(!w.IsBlockedTerrain(20, 15), "TERRAIN-02: walkable bridge painted over river is not blocked");
            check(w.CanStand(20, 15), "TERRAIN-02: CanStand is true on walkable bridge over water");

            // Hero walks across the bridge at Z = 15
            w.Input(new() { Type = "moveTo", X = 30, Z = 15 });
            Tick(w, 150);
            check(w.State().Actors[0].X > 25, "TERRAIN-02: player successfully walks across walkable bridge over river");

            // TERRAIN-03: Speed multipliers for road (1.25), swamp (0.55), danger (0.9), and normal ground (1.0)
            check(Math.Abs(w.ZoneSpeed(60, 15) - 1.25) < 1e-6, "TERRAIN-03: road stroke provides 1.25 speed multiplier");
            check(Math.Abs(w.ZoneSpeed(60, 40) - 0.55) < 1e-6, "TERRAIN-03: swamp stroke provides 0.55 speed multiplier");
            check(Math.Abs(w.ZoneSpeed(80, 80) - 0.9) < 1e-6, "TERRAIN-03: danger stroke provides 0.9 speed multiplier");
            check(Math.Abs(w.ZoneSpeed(10, 10) - 1.0) < 1e-6, "TERRAIN-03: unpainted terrain provides 1.0 default speed");

            // Measure actual hero speed difference: road vs swamp
            var pRoad = pTerrain with { Placements = [Place("spawn", "spawn", 52, 15)] };
            var wRoad = new GameWorld(pRoad);
            wRoad.Input(new() { Type = "moveTo", X = 85, Z = 15 });
            for (var t = 0; t < 60; t++) wRoad.Step();
            var roadDistance = wRoad.State().Actors[0].X - 52;

            var pSwamp = pTerrain with { Placements = [Place("spawn", "spawn", 52, 40)] };
            var wSwamp = new GameWorld(pSwamp);
            wSwamp.Input(new() { Type = "moveTo", X = 85, Z = 40 });
            for (var t = 0; t < 60; t++) wSwamp.Step();
            var swampDistance = wSwamp.State().Actors[0].X - 52;

            check(roadDistance > swampDistance * 2.0,
                $"TERRAIN-03: road movement ({roadDistance:0.00} m) is more than double swamp movement ({swampDistance:0.00} m)");

            // TERRAIN-04: Layer stacking and Erase stroke
            var eraseProject = pTerrain with
            {
                TerrainStrokes = [
                    .. pTerrain.TerrainStrokes,
                    // Erase stroke cutting an opening through the blocked wall at X = 40, Z = 15
                    new() {
                        Id = "str-erase-wall", SpaceId = "world-main", Material = "erase", Radius = 2.5,
                        Points = [new() { X = 40, Z = 15 }]
                    }
                ]
            };
            var wErase = new GameWorld(eraseProject);
            // Erasing the wall clears the obstacle, making the erased passage walkable
            check(!wErase.IsBlockedTerrain(40, 15), "TERRAIN-04: erase stroke clears obstacle back to unblocked base ground");
            check(wErase.CanStand(40, 15), "TERRAIN-04: CanStand is true through erased passage in wall");
            check(wErase.IsBlockedTerrain(40, 5), "TERRAIN-04: wall outside erase stroke remains blocked");

            // TERRAIN-05: Chunk boundary crossing
            // Blocked stroke crosses chunk border at X = 32, Z = 70
            check(!w.CanStand(30, 70), "TERRAIN-05: border stroke blocks on left side of chunk boundary (x=30, chunk 0)");
            check(!w.CanStand(34, 70), "TERRAIN-05: border stroke blocks on right side of chunk boundary (x=34, chunk 1)");

            // Road crosses chunk boundary seamlessly from X = 25 to X = 45 at Z = 95
            var borderRoadProject = pTerrain with
            {
                Placements = [Place("spawn", "spawn", 26, 95)],
                TerrainStrokes = [
                    .. pTerrain.TerrainStrokes,
                    new() {
                        Id = "str-border-road", SpaceId = "world-main", Material = "road", Radius = 2.0,
                        Points = [new() { X = 25, Z = 95 }, new() { X = 45, Z = 95 }],
                        Passability = "road", SpeedMultiplier = 1.25
                    }
                ]
            };
            var wBorderRoad = new GameWorld(borderRoadProject);
            wBorderRoad.Input(new() { Type = "moveTo", X = 40, Z = 95 });
            Tick(wBorderRoad, 90);
            check(wBorderRoad.State().Actors[0].X > 35, "TERRAIN-05: hero walks across chunk border at X=32 along road without stopping");

            // TERRAIN-06: Danger level reporting and Save/Restore
            var pDanger = pTerrain with { Placements = [Place("spawn", "spawn", 80, 80)] };
            var wDanger = new GameWorld(pDanger);
            for (var t = 0; t < 10; t++) wDanger.Step();
            check(wDanger.TerrainDangerAt(80, 80) == 5, "TERRAIN-06: TerrainDangerAt reports correct stroke danger level");
            check(wDanger.State().Log.Any(l => l.Text.Contains("Опасная местность")), "TERRAIN-06: hero entering danger stroke logs danger warning message");

            // Mid-game Save and Restore preserves all terrain stroke properties
            var saved = w.State();
            var restored = GameWorld.Restore(pTerrain, saved, w.Tick);
            check(restored.IsBlockedTerrain(20, 30) && !restored.IsBlockedTerrain(20, 15),
                "TERRAIN-06: restored GameWorld maintains identical passability for water and walkable bridge");
            check(Math.Abs(restored.ZoneSpeed(60, 15) - 1.25) < 1e-6 && Math.Abs(restored.ZoneSpeed(60, 40) - 0.55) < 1e-6,
                "TERRAIN-06: restored GameWorld maintains identical speed multipliers for road and swamp");
        }
    }
}
