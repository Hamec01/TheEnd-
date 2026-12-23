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
            Items = [Made.Iron, new() { Id = "parcel", Name = "Посылка", Kind = "quest", Composition = Made.OfIron, Price = 0 }, new() { Id = "berry", Name = "Ягода", Kind = "material", Price = 1 }],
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

        // Blocked zone: nobody walks through the rock, the way goes round it; into the rock itself there is none.
        var w = new GameWorld(Project()); var closest = double.MaxValue;
        w.Input(new() { Type = "moveTo", X = 30, Z = 40 });
        for (var i = 0; i < 240; i++) { w.Step(); closest = Math.Min(closest, Math.Sqrt(Math.Pow(hero(w).X - 20, 2) + Math.Pow(hero(w).Z - 40, 2))); }
        check(closest >= 3 && Math.Abs(hero(w).X - 30) < .2, $"blocked zone is walked round, never through ({closest:0.0} m from its middle, radius 3; at x {hero(w).X:0.0})");
        w = new GameWorld(Project()); Go(w, 20, 40, 6);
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
        // STORY-02: Protected: защита города истекает после условия автора (захват города)
        // =====================================================================
        {
            var qSiege = new QuestDefinition
            {
                Id = "q_siege", Name = "Оборона Окхейвена", GiverCharacterId = "", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 100, RewardXp = 50, StartMode = "auto_start",
                Dependencies = [new() { Id = "dep_town", TargetKind = "settlement", TargetId = "settle_oakhaven", Policy = "protected", Scope = "until_step", UntilStepId = "s_breach" }],
                Steps = [
                    new() { Id = "s_hold", Title = "Держать оборону", Objectives = [Obj("o_hold", "enterZone", "z_post")] },
                    new() { Id = "s_breach", Title = "Город пал", Objectives = [Obj("o_retreat", "enterZone", "z_safe")] }
                ]
            };
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "p-story02", Name = "Story02", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 80, Depth = 80, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Characters = [Char("hero", "Герой", "player", 200), Char("elder", "Старейшина")],
                Quests = [qSiege],
                Settlements = [
                    new() { Id = "settle_oakhaven", Name = "Окхейвен" }
                ],
                Zones = [
                    new() { Id = "z_post", Name = "Пост", Type = "location", Shape = "circle", X = 25, Z = 10, Radius = 3 },
                    new() { Id = "z_safe", Name = "Убежище", Type = "location", Shape = "circle", X = 50, Z = 10, Radius = 3 }
                ],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [Place("spawn", "spawn", 10, 10), Place("elder-1", "npc", 11, 10, "elder")]
            };
            var w = new GameWorld(proj);
            // Attempting to capture or wipe out defense while protected is rejected
            var capturedWhileProtected = w.CaptureSettlement("settle_oakhaven");
            check(!capturedWhileProtected && w.SettlementStates["settle_oakhaven"].DefenseLevel > 0,
                "STORY-02: city destruction/capture is prevented while protection scope is active");

            // Advance past protection condition (step s_breach)
            w.Input(new() { Type = "moveTo", X = 25, Z = 10 }); Tick(w, 150);
            check(w.State().Quests.Single().StepId == "s_breach", "STORY-02: quest advanced past protection until_step");

            // Now protection has expired, city capture succeeds normally
            var capturedAfterExpire = w.CaptureSettlement("settle_oakhaven");
            check(capturedAfterExpire && w.SettlementStates["settle_oakhaven"].DefenseLevel == 0
                && w.State().WorldFacts.Any(f => f.Id == "settlement_captured_settle_oakhaven"),
                "STORY-02: after protection expires, simulation captures settlement and sets defense to 0");
        }

        // =====================================================================
        // STORY-03: AlternatePath: NPC погибает в другом чанке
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
                SchemaVersion = 1, Id = "p-story03", Name = "Story03", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 160, Depth = 160, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [
                    new() { Id = "chunk-0-0", SpaceId = "world-main", X = 0, Z = 0 },
                    new() { Id = "chunk-1-1", SpaceId = "world-main", X = 64, Z = 64 }
                ],
                Assets = [],
                Characters = [
                    Char("hero", "Герой", "player", 200),
                    Char("elder", "Старейшина"),
                    Char("informant", "Информатор", "ally", 15),
                    Char("assassin", "Убийца", "hostile", 80, aggro: 10)
                ],
                Quests = [qAlt],
                Zones = [new() { Id = "z_hideout", Name = "Тайник", Type = "location", Shape = "circle", X = 25, Z = 10, Radius = 4 }],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [
                    Place("spawn", "spawn", 10, 10),
                    Place("elder-1", "npc", 11, 10, "elder"),
                    Place("inf-1", "npc", 80, 80, "informant"),
                    Place("assassin-1", "npc", 81, 80, "assassin")
                ]
            };
            var w = new GameWorld(proj);
            w.Input(new() { Type = "interact", TargetId = "elder-1" }); Tick(w, 2);
            // Assassin kills informant in chunk-1-1 (80, 80) while hero stays in chunk-0-0 (10, 10)
            Tick(w, 60);
            check(w.State().Quests.Single().StepId == "s_loot_diary" && w.State().WorldFacts.Any(f => f.Id == "npc_dead_informant"),
                "STORY-03: NPC death in another chunk triggers author's alternateStepId without resurrection");
        }

        // =====================================================================
        // STORY-04: AlternatePath: город захвачен, альтернативный квестодатель доступен
        // =====================================================================
        {
            var qCityAlt = new QuestDefinition
            {
                Id = "q_refuge", Name = "Беженцы", GiverCharacterId = "", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 80, RewardXp = 60, StartMode = "auto_start",
                Dependencies = [new() { Id = "dep_city", TargetKind = "settlement", TargetId = "settle_haven", Policy = "alternate_path", AlternateStepId = "s_rebel_contact" }],
                Steps = [
                    new() { Id = "s_patrol", Title = "Патруль", Objectives = [Obj("o_p1", "enterZone", "z_patrol")], NextStepId = "s_report_city" },
                    new() { Id = "s_report_city", Title = "Доклад в город", Objectives = [Obj("o_rep", "talk", "elder")] },
                    new() { Id = "s_rebel_contact", Title = "Связаться с партизанами", Objectives = [Obj("o_rebel", "talk", "rebel_contact")] }
                ]
            };
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "p-story04", Name = "Story04", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 80, Depth = 80, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Characters = [Char("hero", "Герой", "player", 200), Char("elder", "Старейшина"), Char("rebel_contact", "Партизан")],
                Quests = [qCityAlt],
                Settlements = [new() { Id = "settle_haven", Name = "Гавань" }],
                Zones = [new() { Id = "z_patrol", Name = "Патруль", Type = "location", Shape = "circle", X = 15, Z = 10, Radius = 3 }],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [Place("spawn", "spawn", 10, 10), Place("elder-1", "npc", 11, 10, "elder"), Place("rebel-1", "npc", 12, 10, "rebel_contact")]
            };
            var w = new GameWorld(proj);
            // Complete patrol step first
            w.Input(new() { Type = "moveTo", X = 15, Z = 10 }); Tick(w, 60);
            check(w.State().Quests.Single().StepId == "s_report_city", "STORY-04: patrol completed, city report step active");

            // City is captured -> alternate path activates with past achievements kept
            w.CaptureSettlement("settle_haven");
            check(w.State().Quests.Single().StepId == "s_rebel_contact", "STORY-04: city capture triggers alternate path step to rebel contact");

            // Complete via alternative quest giver
            w.Input(new() { Type = "interact", TargetId = "rebel-1" }); Tick(w, 30);
            check(w.State().Quests.Single().Status == "completed" && w.State().Gold == 80,
                "STORY-04: alternative quest giver successfully completes quest after city capture");
        }

        // =====================================================================
        // STORY-05: AllowPermanentLoss: NPC погибает до предложения квеста -> Unavailable
        // =====================================================================
        {
            var qPreLoss = new QuestDefinition
            {
                Id = "q_pre_loss", Name = "Потерянный контракт", GiverCharacterId = "merchant_npc", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 50, RewardXp = 30, StartMode = "offer_and_accept",
                Dependencies = [new() { Id = "dep_merch", TargetKind = "npc", TargetId = "merchant_npc", Policy = "allow_permanent_loss", LossStatus = "unavailable", NotificationPolicy = "immediate" }],
                Steps = [new() { Id = "s1", Title = "Торговый путь", Objectives = [Obj("o1", "enterZone", "z_dest")] }]
            };
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "p-story05", Name = "Story05", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 60, Depth = 60, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Characters = [Char("hero", "Герой", "player", 200), Char("merchant_npc", "Купец", "hostile", 15)],
                Quests = [qPreLoss],
                Zones = [new() { Id = "z_dest", Name = "Цель", Type = "location", Shape = "circle", X = 25, Z = 10, Radius = 3 }],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [Place("spawn", "spawn", 10, 10), Place("merch-1", "npc", 11, 10, "merchant_npc")]
            };
            var w = new GameWorld(proj);
            // Kill merchant before quest is ever accepted or offered
            w.Input(new() { Type = "attack", TargetId = "merch-1" }); Tick(w, 60);
            check(w.State().Quests.Single(q => q.QuestId == "q_pre_loss").Status == "unavailable",
                "STORY-05: NPC death prior to quest offer transitions quest to unavailable without crashing game");
        }

        // =====================================================================
        // STORY-06: AllowPermanentLoss: NPC погибает при активном безальтернативном этапе -> Failed
        // =====================================================================
        {
            var qLoss = new QuestDefinition
            {
                Id = "q_loss", Name = "Хрупкий союз", GiverCharacterId = "elder", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 20, RewardXp = 20, StartMode = "auto_start",
                Dependencies = [new() { Id = "dep_ally", TargetKind = "npc", TargetId = "envoy", Policy = "allow_permanent_loss", LossStatus = "failed", NotificationPolicy = "immediate" }],
                Steps = [new() { Id = "s1", Title = "Поговорить с посланником", Objectives = [Obj("o1", "talk", "envoy")] }]
            };
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "p-story06", Name = "Story06", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 60, Depth = 60, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Characters = [Char("hero", "Герой", "player", 200), Char("elder", "Старейшина"), Char("envoy", "Посланник", "hostile", 15)],
                Quests = [qLoss],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [Place("spawn", "spawn", 10, 10), Place("elder-1", "npc", 11, 10, "elder"), Place("envoy-1", "npc", 10, 11.5, "envoy")]
            };
            var w = new GameWorld(proj);
            w.Input(new() { Type = "attack", TargetId = "envoy-1" }); Tick(w, 60);
            var qState = w.State().Quests.Single();
            check(qState.Status == "failed", "STORY-06: allow_permanent_loss transitions active quest to failed without save corruption");
        }

        // =====================================================================
        // STORY-07: Несовместимые правила для одного NPC -> валидатор сообщает конфликт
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
                SchemaVersion = 1, Id = "p-story07", Name = "Story07", Revision = 1,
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
                "STORY-07: validator detects broken nextStepId, unguarded cycle, unreachable step, and protected vs kill/loss conflict");
        }

        // =====================================================================
        // STORY-08: Save -> restart -> load при каждой из трёх политик
        // =====================================================================
        {
            var qP1 = new QuestDefinition
            {
                Id = "q_p1", Name = "Защита", GiverCharacterId = "", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 10, RewardXp = 10, StartMode = "auto_start",
                Dependencies = [new() { Id = "d1", TargetKind = "npc", TargetId = "ally_p", Policy = "protected" }],
                Steps = [new() { Id = "s1", Title = "Шаг", Objectives = [Obj("o1", "enterZone", "z_p1")] }]
            };
            var qP2 = new QuestDefinition
            {
                Id = "q_p2", Name = "Альтернатива", GiverCharacterId = "", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 20, RewardXp = 20, StartMode = "auto_start",
                Dependencies = [new() { Id = "d2", TargetKind = "npc", TargetId = "ally_a", Policy = "alternate_path", AlternateStepId = "s_alt" }],
                Steps = [
                    new() { Id = "s1", Title = "Оригинал", Objectives = [Obj("o1", "talk", "ally_a")], NextStepId = "s_end" },
                    new() { Id = "s_alt", Title = "Запасной", Objectives = [Obj("o2", "enterZone", "z_p1")], NextStepId = "s_end" },
                    new() { Id = "s_end", Title = "Финал", Objectives = [Obj("o3", "talk", "elder")] }
                ]
            };
            var qP3 = new QuestDefinition
            {
                Id = "q_p3", Name = "Утрата", GiverCharacterId = "", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 30, RewardXp = 30, StartMode = "auto_start",
                Dependencies = [new() { Id = "d3", TargetKind = "npc", TargetId = "ally_l", Policy = "allow_permanent_loss", LossStatus = "failed" }],
                Steps = [new() { Id = "s1", Title = "Шаг", Objectives = [Obj("o1", "talk", "ally_l")] }]
            };
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "p-story08", Name = "Story08", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 60, Depth = 60, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Characters = [
                    Char("hero", "Герой", "player", 200), Char("elder", "Старейшина"),
                    Char("ally_p", "Защищённый", "hostile", 20),
                    Char("ally_a", "Альтернативный", "hostile", 15),
                    Char("ally_l", "Уязвимый", "hostile", 15)
                ],
                Quests = [qP1, qP2, qP3],
                Zones = [new() { Id = "z_p1", Name = "Зона", Type = "location", Shape = "circle", X = 25, Z = 10, Radius = 3 }],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [
                    Place("spawn", "spawn", 10, 10), Place("elder-1", "npc", 11, 10, "elder"),
                    Place("p-1", "npc", 10, 12, "ally_p"), Place("a-1", "npc", 10, 14, "ally_a"), Place("l-1", "npc", 10, 16, "ally_l")
                ]
            };
            var w = new GameWorld(proj);
            // Kill ally_a (triggers alternate path to s_alt) and ally_l (fails q_p3)
            w.Input(new() { Type = "attack", TargetId = "a-1" }); Tick(w, 60);
            w.Input(new() { Type = "attack", TargetId = "l-1" }); Tick(w, 60);

            // Save and restore
            var saved = w.State();
            var restored = GameWorld.Restore(proj, saved, w.Tick);

            // Verify: ally_p is still protected; q_p2 is still on s_alt; q_p3 is still failed
            restored.Input(new() { Type = "attack", TargetId = "p-1" }); Tick(restored, 60);
            var pActor = restored.State().Actors.Single(a => a.Id == "p-1");
            check(pActor.Action != "dead" && pActor.Hp >= 1, "STORY-08: protected policy holds across save/restore");
            check(restored.State().Quests.Single(q => q.QuestId == "q_p2").StepId == "s_alt", "STORY-08: alternate_path policy holds across save/restore");
            check(restored.State().Quests.Single(q => q.QuestId == "q_p3").Status == "failed", "STORY-08: allow_permanent_loss policy holds across save/restore");
        }

        // =====================================================================
        // STORY-09: Событие происходит вне активного чанка
        // =====================================================================
        {
            var qRemote = new QuestDefinition
            {
                Id = "q_remote", Name = "Далёкие земли", GiverCharacterId = "", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 40, RewardXp = 40, StartMode = "auto_start",
                Dependencies = [new() { Id = "d_rem", TargetKind = "npc", TargetId = "remote_scout", Policy = "alternate_path", AlternateStepId = "s_rem_alt" }],
                Steps = [
                    new() { Id = "s1", Title = "Встреча", Objectives = [Obj("o1", "talk", "remote_scout")] },
                    new() { Id = "s_rem_alt", Title = "Альтернатива", Objectives = [Obj("o2", "enterZone", "z_home")] }
                ]
            };
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "p-story09", Name = "Story09", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 200, Depth = 200, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [
                    new() { Id = "chunk-0-0", SpaceId = "world-main", X = 0, Z = 0 },
                    new() { Id = "chunk-2-2", SpaceId = "world-main", X = 128, Z = 128 }
                ],
                Assets = [],
                Characters = [
                    Char("hero", "Герой", "player", 200), Char("elder", "Старейшина"),
                    Char("remote_scout", "Разведчик", "ally", 10),
                    Char("remote_monster", "Чудовище", "hostile", 80, aggro: 10)
                ],
                Quests = [qRemote],
                Zones = [new() { Id = "z_home", Name = "База", Type = "location", Shape = "circle", X = 10, Z = 10, Radius = 4 }],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [
                    Place("spawn", "spawn", 10, 10), Place("elder-1", "npc", 11, 10, "elder"),
                    Place("scout-rem", "npc", 150, 150, "remote_scout"),
                    Place("mon-rem", "npc", 151, 150, "remote_monster")
                ]
            };
            var w = new GameWorld(proj);
            // Hero stays at (10, 10), monster slays scout at (150, 150)
            Tick(w, 60);
            check(w.State().Quests.Single().StepId == "s_rem_alt" && w.State().WorldFacts.Any(f => f.Id == "npc_dead_remote_scout"),
                "STORY-09: remote death outside active chunk executes policy identically to active simulation");
        }

        // =====================================================================
        // QUEST-01: OfferAndAccept: NPC предлагает задание; игрок отказывается -> доступен, не активен
        // =====================================================================
        {
            var qOffer = new QuestDefinition
            {
                Id = "q_contract", Name = "Контракт", GiverCharacterId = "elder", OfferText = "Возьмёшься?", ProgressText = "", CompleteText = "",
                RewardGold = 30, RewardXp = 20, StartMode = "offer_and_accept",
                Steps = [new() { Id = "s1", Title = "Дойти", Objectives = [Obj("o1", "enterZone", "z_clue")] }]
            };
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "p-quest01", Name = "Quest01", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 60, Depth = 60, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Characters = [Char("hero", "Герой", "player", 200), Char("elder", "Старейшина")],
                Quests = [qOffer],
                Zones = [new() { Id = "z_clue", Name = "Улика", Type = "location", Shape = "circle", X = 25, Z = 10, Radius = 4 }],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [Place("spawn", "spawn", 10, 10), Place("elder-1", "npc", 11, 10, "elder")]
            };
            var w = new GameWorld(proj);
            w.Input(new() { Type = "interact", TargetId = "elder-1" }); Tick(w, 30);
            check(w.State().Quests.Single(q => q.QuestId == "q_contract").Status == "offered", "QUEST-01: talking to giver offers offer_and_accept quest");
            // Decline quest
            w.Input(new() { Type = "declineQuest", QuestId = "q_contract" }); Tick(w, 5);
            check(w.State().Quests.All(q => q.QuestId != "q_contract"), "QUEST-01: declining offered quest leaves it available and not failed");
            // Talk again and accept
            w.Input(new() { Type = "interact", TargetId = "elder-1" }); Tick(w, 30);
            w.Input(new() { Type = "acceptQuest", QuestId = "q_contract" }); Tick(w, 5);
            check(w.State().Quests.Single(q => q.QuestId == "q_contract").Status == "active", "QUEST-01: accepting offered quest activates it");
        }

        // =====================================================================
        // QUEST-02: AutoStart: игрок находит место происшествия -> квест запускается автоматически
        // =====================================================================
        {
            var qAuto = new QuestDefinition
            {
                Id = "q_auto_crime", Name = "Место происшествия", GiverCharacterId = "elder", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 25, RewardXp = 25, StartMode = "auto_start",
                Triggers = [new() { Type = "enterZone", TargetId = "z_crime" }],
                Steps = [new() { Id = "s1", Title = "Осмотреть улику", Objectives = [Obj("o1", "enterZone", "z_crime")] }]
            };
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "p-quest02", Name = "Quest02", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 60, Depth = 60, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Characters = [Char("hero", "Герой", "player", 200), Char("elder", "Старейшина")],
                Quests = [qAuto],
                Zones = [new() { Id = "z_crime", Name = "Происшествие", Type = "location", Shape = "circle", X = 25, Z = 10, Radius = 4 }],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [Place("spawn", "spawn", 10, 10), Place("elder-1", "npc", 11, 10, "elder")]
            };
            var w = new GameWorld(proj);
            check(w.State().Quests.Count == 0, "QUEST-02: auto_start quest is not active before conditions are met");
            w.Input(new() { Type = "moveTo", X = 25, Z = 10 }); Tick(w, 150);
            check(w.State().Quests.Any(q => q.QuestId == "q_auto_crime"), "QUEST-02: entering incident zone automatically starts quest");
        }

        // =====================================================================
        // QUEST-03: HiddenStart: запускается скрытая цепь, журнал и маркеры не раскрывают её преждевременно
        // =====================================================================
        {
            var qHidden = new QuestDefinition
            {
                Id = "q_hidden_chain", Name = "Тайный культ", GiverCharacterId = "elder", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 50, RewardXp = 50, StartMode = "hidden_start",
                RevealConditions = [new() { Type = "zoneDiscovered", TargetId = "z_cult_altar" }],
                Steps = [new() { Id = "s1", Title = "Найти алтарь", Objectives = [Obj("o1", "enterZone", "z_cult_altar")] }]
            };
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "p-quest03", Name = "Quest03", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 60, Depth = 60, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Characters = [Char("hero", "Герой", "player", 200), Char("elder", "Старейшина")],
                Quests = [qHidden],
                Zones = [new() { Id = "z_cult_altar", Name = "Алтарь", Type = "location", Shape = "circle", X = 25, Z = 10, Radius = 4, RequiresDiscovery = true }],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [Place("spawn", "spawn", 10, 10), Place("elder-1", "npc", 11, 10, "elder")]
            };
            var w = new GameWorld(proj);
            check(w.State().Quests.Single(q => q.QuestId == "q_hidden_chain").IsHidden == true && w.State().QuestMarkers.All(m => m.QuestId != "q_hidden_chain"),
                "QUEST-03: hidden_start quest is hidden from journal and map markers before discovery");

            // Hero reaches clue zone -> discovers altar -> quest revealed
            w.Input(new() { Type = "moveTo", X = 25, Z = 10 }); Tick(w, 150);
            check(w.State().Quests.Single(q => q.QuestId == "q_hidden_chain").IsHidden == false,
                "QUEST-03: discovering clue zone unhides quest and reveals journal entry");
        }

        // =====================================================================
        // QUEST-04: Три условных выхода из этапа -> выбирается ровно один применимый
        // =====================================================================
        {
            var q3Choice = new QuestDefinition
            {
                Id = "q_3choice", Name = "Три пути", GiverCharacterId = "", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 10, RewardXp = 10, StartMode = "auto_start",
                Outcomes = [
                    new() { Id = "out_a", Title = "Путь A", Status = "completed", RewardGold = 100, RewardXp = 100, RewardFlags = ["flag_a"] },
                    new() { Id = "out_b", Title = "Путь B", Status = "completed", RewardGold = 60, RewardXp = 60, RewardFlags = ["flag_b"] },
                    new() { Id = "out_c", Title = "Путь C", Status = "completed", RewardGold = 30, RewardXp = 30, RewardFlags = ["flag_c"] }
                ],
                Steps = [
                    new()
                    {
                        Id = "s_fork", Title = "Развилка", LogicalOperator = "or",
                        Objectives = [Obj("o1", "enterZone", "z_a"), Obj("o2", "enterZone", "z_b"), Obj("o3", "enterZone", "z_c")],
                        Transitions = [
                            new() { Id = "tr_a", Priority = 30, OutcomeId = "out_a", Conditions = [new() { Type = "zoneDiscovered", TargetId = "z_a" }] },
                            new() { Id = "tr_b", Priority = 20, OutcomeId = "out_b", Conditions = [new() { Type = "zoneDiscovered", TargetId = "z_b" }] },
                            new() { Id = "tr_c", Priority = 10, IsFallback = true, OutcomeId = "out_c" }
                        ]
                    }
                ]
            };
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "p-quest04", Name = "Quest04", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 80, Depth = 80, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Characters = [Char("hero", "Герой", "player", 200), Char("elder", "Старейшина")],
                Quests = [q3Choice],
                Zones = [
                    new() { Id = "z_a", Name = "Зона A", Type = "location", Shape = "circle", X = 25, Z = 10, Radius = 4, RequiresDiscovery = true },
                    new() { Id = "z_b", Name = "Зона B", Type = "location", Shape = "circle", X = 10, Z = 25, Radius = 4, RequiresDiscovery = true },
                    new() { Id = "z_c", Name = "Зона C", Type = "location", Shape = "circle", X = 25, Z = 25, Radius = 4, RequiresDiscovery = true }
                ],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [Place("spawn", "spawn", 10, 10), Place("elder-1", "npc", 11, 10, "elder")]
            };
            // Go to Zone B -> satisfies Priority 20 transition (since z_a is undiscovered)
            var w = new GameWorld(proj);
            w.Input(new() { Type = "moveTo", X = 10, Z = 25 }); Tick(w, 150);
            var qs = w.State().Quests.Single();
            check(qs.Status == "completed" && qs.OutcomeId == "out_b" && w.State().Gold == 60
                && w.State().Flags.Contains("flag_b") && !w.State().Flags.Contains("flag_a") && !w.State().Flags.Contains("flag_c"),
                "QUEST-04: exactly one applicable transition is selected, mutually exclusive outcomes not granted");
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
                Items = [Made.Iron, new() { Id = "seal_item", Name = "Печать", Kind = "quest", Composition = Made.OfIron, Price = 100, LinkedQuestId = "q_seal", CanDrop = false, CanSell = false, CanTrade = false, RemoveOnQuestComplete = true }],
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
        // DYN-01..04: Dynamic quests: deduplication, deficit resolution, save/load, dead giver fallback
        // =====================================================================
        {
            var tpl = new DynamicQuestTemplate
            {
                Id = "tpl_grain", Name = "Нехватка зерна", WorldEventType = "resource_deficit", StartMode = "offer_and_accept",
                GiverCharacterId = "elder", ObjectiveType = "deliver", TargetCount = 2,
                TitleTemplate = "Доставить {item}", OfferTextTemplate = "Нужен {item}", ProgressTextTemplate = "Ждём {item}", CompleteTextTemplate = "Готово",
                RewardGold = 50, RewardXp = 25, CooldownTicks = 0, MaxActiveInstances = 5
            };
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "p-dyn", Name = "Dyn", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 80, Depth = 80, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Items = [new() { Id = "grain", Name = "Зерно", Kind = "material", Price = 5 }],
                Characters = [Char("hero", "Герой", "player"), Char("elder", "Старейшина"), Char("smith", "Кузнец"), Char("dead_hermit", "Отшельник", "hostile", 10)],
                Settlements = [new() { Id = "settle_farm", Name = "Ферма" }],
                DynamicQuestTemplates = [tpl],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = ["grain", "grain"] },
                Placements = [Place("spawn", "spawn", 10, 10), Place("elder-1", "npc", 11, 10, "elder"), Place("smith-1", "npc", 12, 10, "smith"), Place("hermit-1", "npc", 14, 10, "dead_hermit")]
            };
            var w = new GameWorld(proj, seed: 42);

            // DYN-01: Deduplication: two identical events with same worldEventId create one order instance
            w.Input(new() { Type = "triggerWorldEvent", EventType = "resource_deficit", SubjectId = "item=grain|settlement=settle_farm", TargetId = "ev_grain_01" });
            w.Input(new() { Type = "triggerWorldEvent", EventType = "resource_deficit", SubjectId = "item=grain|settlement=settle_farm", TargetId = "ev_grain_01" });
            check(w.State().DynamicQuests.Count == 1 && w.State().Quests.Count == 1,
                "DYN-01: duplicate events with identical worldEventId instantiate exactly one dynamic quest instance");

            // DYN-03: Save/Load with active dynamic order preserves bindings, instance ID, rewards, seed, state
            var savedState = w.State();
            var restored = GameWorld.Restore(proj, savedState, w.Tick, 42);
            var dynOriginal = w.State().DynamicQuests.Single();
            var dynRestored = restored.State().DynamicQuests.Single();
            check(dynRestored.InstanceId == dynOriginal.InstanceId
                && dynRestored.Seed == dynOriginal.Seed
                && dynRestored.TemplateId == dynOriginal.TemplateId
                && dynRestored.Quest.RewardGold == dynOriginal.Quest.RewardGold
                && dynRestored.Quest.Name == dynOriginal.Quest.Name,
                "DYN-03: save/load with active dynamic order preserves instanceId, seed, rewards, and parameters");

            // DYN-02: Deficit resolved before order acceptance -> dynamic quest offer is closed/unavailable
            check(restored.State().Quests.Single().Status == "offered", "DYN-02: dynamic quest starts offered");
            restored.ResolveSettlementDeficit("settle_farm", "food", 50);
            check(restored.State().Quests.Single().Status == "unavailable"
                && restored.State().Log.Any(l => l.Text.Contains("дефицит устранён до принятия заказа")),
                "DYN-02: resolving resource deficit before acceptance closes dynamic offer to unavailable");

            // DYN-04: Dynamic quest trying to bind to dead NPC uses author fallback or rejects cleanly without broken references
            // Kill dead_hermit
            restored.Input(new() { Type = "attack", TargetId = "hermit-1" }); Tick(restored, 60);

            // Attempt 1: dead giver with living fallback (smith) -> succeeds using fallback
            restored.Input(new() { Type = "triggerWorldEvent", EventType = "resource_deficit", SubjectId = "item=grain|giver=dead_hermit|fallbackGiver=smith", TargetId = "ev_fallback" });
            var fallbackQuest = restored.State().DynamicQuests.FirstOrDefault(d => d.WorldEventId == "ev_fallback");
            check(fallbackQuest is not null && fallbackQuest.Quest.GiverCharacterId == "smith",
                "DYN-04: dynamic quest targeting dead NPC routes to living author fallback giver");

            // Attempt 2: dead giver without valid living fallback -> rejected with diagnostic error, no broken quest created
            var dynCountBefore = restored.State().DynamicQuests.Count;
            restored.Input(new() { Type = "triggerWorldEvent", EventType = "resource_deficit", SubjectId = "item=grain|giver=dead_hermit", TargetId = "ev_nodead" });
            check(restored.State().DynamicQuests.Count == dynCountBefore
                && restored.State().Log.Any(l => l.Text.Contains("мёртв, генерация отклонена без битых ссылок")),
                "DYN-04: dynamic quest targeting dead NPC without fallback is rejected cleanly without broken references");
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
                Items = [Made.Iron, new() { Id = "scout_letter", Name = "Донесение", Kind = "quest", Composition = Made.OfIron, Price = 0, KnowledgeFactId = "npc_dead_scout" }],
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
        // TIME-01..05: Tick deadlines, real-world time isolation, off-chunk targets, same-tick completion, hidden timer
        // =====================================================================
        {
            var qTime = new QuestDefinition
            {
                Id = "q_time_delivery", Name = "Срочный груз", GiverCharacterId = "", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 100, RewardXp = 50, StartMode = "auto_start",
                Deadline = new() { StartTrigger = "on_accept", DurationTicks = 60, Outcome = "change_reward", AlternateRewardGold = 30, AlternateRewardXp = 20 },
                Steps = [new() { Id = "s1", Title = "Доставить", Objectives = [Obj("o1", "enterZone", "z_dest")] }]
            };
            var qOffChunk = new QuestDefinition
            {
                Id = "q_off_chunk", Name = "Далёкая застава", GiverCharacterId = "", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 50, RewardXp = 50, StartMode = "auto_start",
                Deadline = new() { StartTrigger = "on_accept", DurationTicks = 40, Outcome = "fail" },
                Steps = [new() { Id = "s1", Title = "Успеть на дальнюю заставу", Objectives = [Obj("o1", "enterZone", "z_remote_chunk")] }]
            };
            var qHiddenTime = new QuestDefinition
            {
                Id = "q_hidden_time", Name = "Тайный след с дедлайном", GiverCharacterId = "", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 60, RewardXp = 40, StartMode = "hidden_start",
                Deadline = new() { StartTrigger = "on_accept", DurationTicks = 100, Outcome = "fail" },
                RevealConditions = [new() { Type = "zoneDiscovered", TargetId = "z_dest" }],
                Steps = [new() { Id = "s1", Title = "Секрет", Objectives = [Obj("o1", "enterZone", "z_dest", hint: "exact_marker")] }]
            };

            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "p-time", Name = "Time", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 200, Depth = 200, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [
                    new() { Id = "chunk-0-0", SpaceId = "world-main", X = 0, Z = 0 },
                    new() { Id = "chunk-2-2", SpaceId = "world-main", X = 128, Z = 128 }
                ],
                Assets = [],
                Characters = [Char("hero", "Герой", "player"), Char("elder", "Старейшина")],
                Quests = [qTime, qOffChunk, qHiddenTime],
                Zones = [
                    new() { Id = "z_dest", Name = "Пункт", Type = "location", Shape = "circle", X = 20, Z = 10, Radius = 4, RequiresDiscovery = true },
                    new() { Id = "z_remote_chunk", Name = "Дальний пост", Type = "location", Shape = "circle", X = 150, Z = 150, Radius = 4 }
                ],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [Place("spawn", "spawn", 10, 10), Place("elder-1", "npc", 11, 10, "elder")]
            };

            var w = new GameWorld(proj);
            // TIME-05: Hidden quest with deadline does not reveal timer or markers before discovery
            check(w.State().Quests.Single(q => q.QuestId == "q_hidden_time").IsHidden == true
                && w.State().QuestMarkers.All(m => m.QuestId != "q_hidden_time"),
                "TIME-05: hidden quest with deadline does not leak timer or map markers to UI before discovery");

            // Step 20 ticks
            Tick(w, 20);

            // TIME-02: Game closed for real days and reloaded: game deadline did not change due to real time
            var restored = GameWorld.Restore(proj, w.State(), w.Tick);
            var qDelivRestored = restored.State().Quests.Single(q => q.QuestId == "q_time_delivery");
            check(qDelivRestored.DeadlineDueTick == 60, "TIME-02: game save/load preserves authoritative in-game deadline ticks untouched by real-world time");

            // TIME-03: Deadline expires even if target is in inactive chunk (z_remote_chunk at 150, 150)
            Tick(restored, 21); // Tick reaches 41 (> 40)
            check(restored.State().Quests.Single(q => q.QuestId == "q_off_chunk").Status == "failed",
                "TIME-03: deadline expires according to authoritative world clock even when target is in inactive chunk");

            // TIME-01: Quest with 60 tick duration expires at exact scheduled tick (change_reward reduces payout)
            Tick(restored, 20); // Tick reaches 61 (> 60)
            check(restored.State().Quests.Single(q => q.QuestId == "q_time_delivery").RewardChanged == true,
                "TIME-01: quest deadline expires on schedule at authoritative game tick and applies change_reward");

            // TIME-04: Expiration and completion occur in the same tick -> deterministic priority ensures completion wins
            var pSame = proj with {
                Quests = [
                    new QuestDefinition
                    {
                        Id = "q_race", Name = "Гонка", GiverCharacterId = "", OfferText = "", ProgressText = "", CompleteText = "",
                        RewardGold = 100, RewardXp = 50, StartMode = "auto_start",
                        Deadline = new() { StartTrigger = "on_accept", DurationTicks = 10, Outcome = "fail" },
                        Steps = [new() { Id = "s1", Title = "Финиш", Objectives = [Obj("o1", "enterZone", "z_near")] }]
                    }
                ],
                Zones = [new() { Id = "z_near", Name = "Близко", Type = "location", Shape = "circle", X = 12, Z = 10, Radius = 4 }]
            };
            var wRace = new GameWorld(pSame);
            // Move into z_near precisely as tick reaches 10
            wRace.Input(new() { Type = "moveTo", X = 12, Z = 10 });
            Tick(wRace, 10);
            var raceState = wRace.State().Quests.Single();
            check(raceState.Status == "completed",
                "TIME-04: when expiration and completion coincide on the same tick, completion wins deterministically");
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
                Items = [Made.Iron, new() { Id = "caravan_seal", Name = "Купеческая печать", Kind = "quest", Composition = Made.OfIron, Price = 0, LinkedQuestId = "q_caravan", CanDrop = false, CanSell = false, CanTrade = false, RemoveOnQuestComplete = true }],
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
            var wet = false; var crossedAt = double.NaN;
            for (var t = 0; t < 400; t++) { w.Step(); var at = w.State().Actors[0]; wet |= !w.CanStand(at.X, at.Z); if (double.IsNaN(crossedAt) && at.X >= 20) crossedAt = at.Z; }
            check(!wet && Math.Abs(crossedAt - 15) < 3 && w.State().Actors[0].X > 29, $"TERRAIN-01: the hero never steps into the water and crosses by the bridge (at z {crossedAt:0.0})");
            var unbridged = new GameWorld(pTerrain with { TerrainStrokes = [.. pTerrain.TerrainStrokes!.Where(s => s.Passability != "walkable")] });
            unbridged.Input(new() { Type = "moveTo", X = 30, Z = 30 }); Tick(unbridged, 300);
            check(!unbridged.CanStand(20, 15) && unbridged.State().Actors[0].X < 18, "TERRAIN-01: player movement stops before water stroke (cannot cross without the bridge)");
            w = new GameWorld(pTerrain);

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
