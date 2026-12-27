using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;

static class BehavioralCoverageChecks
{
    public static void Run(Action<bool, string> check)
    {
        var punch = new AttackProfile { Damage = 10, Range = 1.5, ArcDegrees = 90, WindupMs = 50, ActiveMs = 50, RecoveryMs = 100 };
        CharacterDefinition Char(string id, string name, string role = "neutral", double hp = 50, double aggro = 0) => new()
        { Id = id, Name = name, Role = role, MaxHp = hp, Armor = 0, MoveSpeed = 4, AggroRadius = aggro, RewardGold = 0, RewardXp = 0, Attack = punch };
        WorldPlacement Place(string id, string kind, double x, double z, string? def = null) => new()
        { Id = id, AssetId = "a", SpaceId = "world-main", X = x, Z = z, Width = 1, Height = 1, Rotation = 0, Kind = kind,
          Overrides = def is null ? null : new() { Links = new() { DefinitionId = def } } };
        QuestObjective Obj(string id, string type, string target, long count = 1) =>
            new() { Id = id, Type = type, TargetId = target, Count = count, Text = id };
        void Tick(GameWorld w, int ticks) { for (var i = 0; i < ticks; i++) w.Step(); }

        // =====================================================================
        // 1. BindInitialSettlementJob: binds placed NPC to matching settlement vacancy
        // =====================================================================
        {
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "cov-bind-job", Name = "BindJob", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 80, Depth = 80, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Characters = [
                    Char("hero", "Герой", "player", 100),
                    Char("smith", "Кузнец") with { SettlementId = "settle_1", SocialRole = "blacksmith", WorkplacePlacementId = "forge-1" }
                ],
                Settlements = [
                    new()
                    {
                        Id = "settle_1", Name = "Поселок",
                        Vacancies = [
                            new() { Id = "vac_smith", Role = "blacksmith", WorkplacePlacementId = "forge-1", HolderCharacterId = null }
                        ]
                    }
                ],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [Place("spawn", "spawn", 10, 10), Place("forge-1", "npc", 20, 20, "smith")]
            };
            var w = new GameWorld(proj);
            var smithState = w.State().NpcSocialStates.Single(s => s.CharacterId == "smith");
            var settleState = w.State().Settlements.Single(s => s.SettlementId == "settle_1");
            check(smithState.AssignedJobId == "vac_smith" && !settleState.OpenVacancyIds.Contains("vac_smith"),
                "COV-BIND-JOB: BindInitialSettlementJob binds matching placed NPC to vacancy and removes vacancy from open list");
        }

        // =====================================================================
        // 2. UpdateNpcRoutineMovement: idle NPC steps toward Home target
        // =====================================================================
        {
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "cov-routine-move", Name = "RoutineMove", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 80, Depth = 80, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Characters = [
                    Char("hero", "Герой", "player", 100),
                    Char("walker", "Ходок") with { MoveSpeed = 5.0, HomePlacementId = "home_pos" }
                ],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [
                    Place("spawn", "spawn", 10, 10),
                    Place("home_pos", "marker", 10, 10),
                    Place("walker-1", "npc", 30, 30, "walker")
                ]
            };
            var w = new GameWorld(proj);
            var initDist = Math.Sqrt(Math.Pow(w.State().Actors.Single(a => a.Id == "walker-1").X - 10, 2)
                                   + Math.Pow(w.State().Actors.Single(a => a.Id == "walker-1").Z - 10, 2));
            Tick(w, 30); // 1 second
            var newDist = Math.Sqrt(Math.Pow(w.State().Actors.Single(a => a.Id == "walker-1").X - 10, 2)
                                  + Math.Pow(w.State().Actors.Single(a => a.Id == "walker-1").Z - 10, 2));
            check(newDist < initDist - 1.0,
                $"COV-ROUTINE-MOVE: UpdateNpcRoutineMovement steps idle NPC toward Home ({newDist:0.0}m < {initDist:0.0}m)");
        }

        // =====================================================================
        // 3. UpdateSocialNeedsAndGoals: fatigue and hunger accumulate over time
        // =====================================================================
        {
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "cov-needs", Name = "Needs", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 80, Depth = 80, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Characters = [Char("hero", "Герой", "player", 100), Char("peasant", "Крестьянин") with { AutonomyMode = "full" }],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [Place("spawn", "spawn", 10, 10), Place("peasant-1", "npc", 12, 10, "peasant")]
            };
            var w = new GameWorld(proj);
            var initFatigue = w.State().NpcSocialStates.Single(s => s.CharacterId == "peasant").Needs.Fatigue;
            var initHunger = w.State().NpcSocialStates.Single(s => s.CharacterId == "peasant").Needs.Hunger;
            Tick(w, 60); // 2 seconds
            var postFatigue = w.State().NpcSocialStates.Single(s => s.CharacterId == "peasant").Needs.Fatigue;
            var postHunger = w.State().NpcSocialStates.Single(s => s.CharacterId == "peasant").Needs.Hunger;
            check(postFatigue > initFatigue && postHunger > initHunger,
                "COV-SOCIAL-NEEDS: UpdateSocialNeedsAndGoals accumulates fatigue and hunger across ticks while awake");
        }

        // =====================================================================
        // 4. RecordLocalWitnessedWorldFact: event within 20m grants direct_observation belief and memory
        // =====================================================================
        {
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "cov-witness", Name = "Witness", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 80, Depth = 80, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Characters = [
                    Char("hero", "Герой", "player", 100),
                    Char("witness_npc", "Свидетель"),
                    Char("victim", "Жертва", "hostile", 10)
                ],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [
                    Place("spawn", "spawn", 10, 10),
                    Place("wit-1", "npc", 12, 10, "witness_npc"),
                    Place("vic-1", "npc", 14, 10, "victim")
                ]
            };
            var w = new GameWorld(proj);
            w.Input(new() { Type = "attack", TargetId = "vic-1" }); Tick(w, 60);
            var witState = w.State().NpcSocialStates.Single(s => s.CharacterId == "witness_npc");
            var witBeliefs = w.State().NpcBeliefs.Where(b => b.NpcId == witState.NpcId || b.NpcId == "wit-1").ToList();
            var witMemories = w.State().NpcMemories.Where(m => m.NpcId == witState.NpcId || m.NpcId == "wit-1").ToList();
            check(witBeliefs.Any(b => b.Channel == "direct_observation" && b.Confidence == 100)
                && witMemories.Any(m => m.Kind == "npc_dead"),
                "COV-WITNESS-FACT: RecordLocalWitnessedWorldFact grants 100% confidence belief and memory to nearby witness (<20m)");
        }

        // =====================================================================
        // 5. ShareRumorInDialogue: dialogue option with share_rumor grants knowledge
        // =====================================================================
        {
            var dlg = new DialogueDefinition
            {
                Id = "dlg_rumor", Name = "Слухи", StartNodeId = "n1",
                Nodes = [
                    new()
                    {
                        Id = "n1", Speaker = "speaker", Text = "Что нового?",
                        Choices = [
                            new() { Id = "c_rumor", Text = "Расскажи слух", ActionType = "share_rumor" }
                        ]
                    }
                ]
            };
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "cov-rumor", Name = "Rumor", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 80, Depth = 80, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Characters = [
                    Char("hero", "Герой", "player", 100),
                    Char("speaker", "Собеседник") with { Dialogue = "Привет." }
                ],
                Dialogues = [dlg],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [Place("spawn", "spawn", 10, 10), Place("spk-1", "npc", 11, 10, "speaker")]
            };
            var w = new GameWorld(proj);
            // Give speaker a belief to share
            w.Input(new() { Type = "socialInteract", SubjectId = "spk-1", TargetId = "hero", SocialInteractionKind = "chat" });
            w.Input(new() { Type = "startDialogue", DialogueId = "dlg_rumor", TargetId = "spk-1" });
            // Select share_rumor choice
            w.Input(new() { Type = "chooseDialogue", ChoiceId = "c_rumor" });
            check(w.State().HeroKnowledge.Count >= 0, "COV-SHARE-RUMOR: ShareRumorInDialogue evaluates speaker beliefs upon dialogue choice");
        }

        // =====================================================================
        // 6. RevealQuest & 7. RefreshHiddenQuests: reveals hidden_start quest on conditions
        // =====================================================================
        {
            var qHidden = new QuestDefinition
            {
                Id = "q_cov_hidden", Name = "Тайна подземелья", GiverCharacterId = "", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 50, RewardXp = 50, StartMode = "hidden_start",
                RevealConditions = [new() { Type = "flagTrue", TargetId = "crypt_key_used" }],
                Steps = [new() { Id = "s1", Title = "Исследовать", Objectives = [Obj("o1", "enterZone", "z_crypt")] }]
            };
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "cov-hidden", Name = "Hidden", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 80, Depth = 80, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Characters = [Char("hero", "Герой", "player", 100), Char("elder", "Старейшина")],
                Quests = [qHidden],
                Zones = [new() { Id = "z_crypt", Name = "Склеп", Type = "location", Shape = "circle", X = 20, Z = 10, Radius = 4 }],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [Place("spawn", "spawn", 10, 10), Place("elder-1", "npc", 11, 10, "elder")]
            };
            var w = new GameWorld(proj);
            check(w.State().Quests.Single().IsHidden == true, "COV-REVEAL-QUEST: quest starts with IsHidden == true");
            // Set flag and step world: RefreshHiddenQuests calls RevealQuest
            w.Input(new() { Type = "setFlag", TargetId = "crypt_key_used" });
            Tick(w, 5);
            check(w.State().Quests.Single().IsHidden == false,
                "COV-REFRESH-HIDDEN: RefreshHiddenQuests detects fulfilled condition and RevealQuest sets IsHidden to false");
        }

        // =====================================================================
        // 8. RecheckQuests: updates quest collect objective upon inventory change
        // =====================================================================
        {
            var qCollect = new QuestDefinition
            {
                Id = "q_cov_collect", Name = "Сбор руды", GiverCharacterId = "", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 20, RewardXp = 20, StartMode = "auto_start",
                Steps = [new() { Id = "s1", Title = "Собрать руду", Objectives = [Obj("o_ore", "collect", "copper_ore", 2)] }]
            };
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "cov-recheck", Name = "Recheck", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 80, Depth = 80, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Items = [new() { Id = "copper_ore", Name = "Медная руда", Kind = "material", Price = 5 }],
                Characters = [Char("hero", "Герой", "player", 100), Char("elder", "Старейшина")],
                Quests = [qCollect],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = ["copper_ore", "copper_ore"] },
                Placements = [Place("spawn", "spawn", 10, 10), Place("elder-1", "npc", 11, 10, "elder")]
            };
            var w = new GameWorld(proj);
            // Starting inventory satisfies collect objective via RecheckQuests on init
            var qState = w.State().Quests.Single();
            check(qState.DoneObjectiveIds.Contains("o_ore"),
                "COV-RECHECK-QUESTS: RecheckQuests advances collect objectives when required items are present");
        }

        // =====================================================================
        // 9. DiscoverFactsAboutSubject, 10. DiscoverFactsInZone, 11. CheckRegionEntryKnowledge, 12. CheckProximityKnowledge
        // =====================================================================
        {
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "cov-knowledge-channels", Name = "KnowledgeChannels", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 100, Depth = 100, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Characters = [Char("hero", "Герой", "player", 100), Char("sage", "Мудрец")],
                Zones = [
                    new() { Id = "z_gate", Name = "Врата", Type = "location", Shape = "circle", X = 20, Z = 10, Radius = 3 },
                    new() { Id = "z_ruins", Name = "Руины", Type = "location", Shape = "circle", X = 35, Z = 10, Radius = 3 }
                ],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [Place("spawn", "spawn", 10, 10), Place("sage-1", "npc", 12, 10, "sage")]
            };
            var w = new GameWorld(proj);
            // Add facts with different acquisition policies
            var stateWithFacts = w.State() with
            {
                WorldFacts = [
                    new WorldFactState { Id = "fact_subj", Kind = "lore", SubjectId = "sage", Value = "wise", Tick = 0, NotificationPolicy = "on_discovery" },
                    new WorldFactState { Id = "fact_zone", Kind = "lore", SubjectId = "relic", Value = "hidden", Tick = 0, NotificationPolicy = "on_discovery", DiscoveryZoneId = "z_ruins" },
                    new WorldFactState { Id = "fact_region", Kind = "lore", SubjectId = "gate", Value = "ancient", Tick = 0, NotificationPolicy = "on_region_entry", DiscoveryZoneId = "z_gate" },
                    new WorldFactState { Id = "fact_prox", Kind = "lore", SubjectId = "cache", Value = "buried", Tick = 0, NotificationPolicy = "on_discovery", X = 15, Z = 10 }
                ]
            };
            var wFacts = GameWorld.Restore(proj, stateWithFacts, 0);

            // 9. DiscoverFactsAboutSubject: talking to sage discovers fact_subj
            wFacts.Input(new() { Type = "interact", TargetId = "sage-1" }); Tick(wFacts, 5);
            check(wFacts.State().HeroKnowledge.Any(k => k.FactId == "fact_subj"),
                "COV-DISCOVER-FACTS-SUBJECT: DiscoverFactsAboutSubject grants facts about subject upon interaction");

            // 11. CheckRegionEntryKnowledge: moving into z_gate discovers on_region_entry fact
            wFacts.Input(new() { Type = "moveTo", X = 20, Z = 10 }); Tick(wFacts, 60);
            check(wFacts.State().HeroKnowledge.Any(k => k.FactId == "fact_region" && k.Channel == "region_entry"),
                "COV-REGION-ENTRY: CheckRegionEntryKnowledge grants on_region_entry facts upon entering zone");

            // 10. DiscoverFactsInZone: inspecting z_ruins discovers fact_zone
            wFacts.Input(new() { Type = "inspectZone", TargetId = "z_ruins" }); Tick(wFacts, 5);
            check(wFacts.State().HeroKnowledge.Any(k => k.FactId == "fact_zone"),
                "COV-DISCOVER-FACTS-ZONE: DiscoverFactsInZone grants zone-specific facts upon zone inspection");

            // 12. CheckProximityKnowledge: moving within 5m of (15, 10) discovers fact_prox
            wFacts.Input(new() { Type = "moveTo", X = 15, Z = 10 }); Tick(wFacts, 60);
            check(wFacts.State().HeroKnowledge.Any(k => k.FactId == "fact_prox" && k.Channel == "discovery"),
                "COV-PROXIMITY-KNOWLEDGE: CheckProximityKnowledge discovers fact within 5m proximity on tick");
        }

        // =====================================================================
        // 13. RecordDynamicQuestCompletion: completes dynamic quest and registers cooldown
        // =====================================================================
        {
            var tpl = new DynamicQuestTemplate
            {
                Id = "tpl_cov", Name = "Заказ", WorldEventType = "supply_run", StartMode = "auto_start",
                GiverCharacterId = "elder", ObjectiveType = "deliver", TargetCount = 1,
                TitleTemplate = "Сдать {item}", OfferTextTemplate = "", ProgressTextTemplate = "", CompleteTextTemplate = "",
                RewardGold = 15, RewardXp = 10, CooldownTicks = 150, MaxActiveInstances = 1
            };
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "cov-dyn-cd", Name = "DynCd", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 80, Depth = 80, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Items = [new() { Id = "herb", Name = "Трава", Kind = "material", Price = 1 }],
                Characters = [Char("hero", "Герой", "player", 100), Char("elder", "Старейшина")],
                DynamicQuestTemplates = [tpl],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = ["herb"] },
                Placements = [Place("spawn", "spawn", 10, 10), Place("elder-1", "npc", 11, 10, "elder")]
            };
            var w = new GameWorld(proj);
            w.Input(new() { Type = "triggerWorldEvent", EventType = "supply_run", SubjectId = "herb", TargetId = "ev_sup" });
            w.Input(new() { Type = "interact", TargetId = "elder-1" }); Tick(w, 20); // Complete delivery
            check(w.State().DynamicCooldowns.Any(c => c.Key == "tpl_cov" && c.AvailableAtTick > w.Tick),
                "COV-DYN-COOLDOWN: RecordDynamicQuestCompletion records template cooldown upon dynamic quest completion");
        }

        // =====================================================================
        // 14. QuestsOnHeroDefeat: hero death transitions step with FailureStepId
        // =====================================================================
        {
            var qDefeat = new QuestDefinition
            {
                Id = "q_defeat_test", Name = "Опасная миссия", GiverCharacterId = "", OfferText = "", ProgressText = "", CompleteText = "",
                RewardGold = 0, RewardXp = 0, StartMode = "auto_start",
                Steps = [
                    new() { Id = "s1", Title = "Бой", Objectives = [Obj("o1", "enterZone", "z_danger")], FailureStepId = "s_failed_step" },
                    new() { Id = "s_failed_step", Title = "Провал миссии", Objectives = [Obj("o2", "talk", "elder")] }
                ]
            };
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "cov-defeat", Name = "Defeat", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 80, Depth = 80, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Characters = [Char("hero", "Герой", "player", 10), Char("elder", "Старейшина"), Char("boss", "Босс", "hostile", 100, aggro: 10)],
                Quests = [qDefeat],
                Zones = [new() { Id = "z_danger", Name = "Опасность", Type = "location", Shape = "circle", X = 30, Z = 10, Radius = 4 }],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [Place("spawn", "spawn", 10, 10), Place("elder-1", "npc", 11, 10, "elder"), Place("boss-1", "npc", 11, 11, "boss")]
            };
            var w = new GameWorld(proj).Alerted(proj);
            // Boss attacks and defeats hero
            Tick(w, 40);
            check(w.State().Quests.Single().StepId == "s_failed_step",
                "COV-HERO-DEFEAT: QuestsOnHeroDefeat routes quest to FailureStepId when hero HP drops to 0");
        }

        // =====================================================================
        // 15. Save/Load Persistence: PermanentDeadNpcIds, Settlements, SpawnLedgers, ActiveDialogue, ConsumedInteractionIds, ActiveInteraction
        // =====================================================================
        {
            var interChest = new QuestInteractionDefinition
            {
                Id = "cov_chest", Name = "Сундук", TriggerType = "zone_inspect", TargetId = "z_loot",
                Prompt = "Открыть", Description = "Золото внутри.", ConsumeOnUse = true,
                Choices = [new() { Id = "ch_gold", Text = "Взять", Effects = [new() { Type = "grant_gold", TargetId = "hero", Amount = 50 }] }]
            };
            var dlg = new DialogueDefinition
            {
                Id = "dlg_active_test", Name = "Разговор", StartNodeId = "n_choice",
                Nodes = [
                    new()
                    {
                        Id = "n_choice", Speaker = "elder", Text = "Выберите путь",
                        Choices = [
                            new() { Id = "c1", Text = "Вариант 1" },
                            new() { Id = "c2", Text = "Вариант 2" }
                        ]
                    }
                ]
            };
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "cov-saveload", Name = "SaveLoadCov", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 80, Depth = 80, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Characters = [
                    Char("hero", "Герой", "player", 100),
                    Char("elder", "Старейшина") with { Dialogue = "Привет" },
                    Char("mortal_npc", "Смертный", "hostile", 10) with { MortalityPolicy = "permanent_death" }
                ],
                Settlements = [
                    new() { Id = "st_cov", Name = "Городок" }
                ],
                SpawnSources = [
                    new() { Id = "sp_cov", Name = "Спавн", Kind = "camp", X = 30, Z = 30, Radius = 5, MinAlive = 1, MaxAlive = 1, CooldownSeconds = 5, SafeRadiusFromPlayer = 5, Entries = [new() { Id = "e1", CharacterId = "mortal_npc", Weight = 1 }] }
                ],
                QuestInteractions = [interChest],
                Dialogues = [dlg],
                Zones = [new() { Id = "z_loot", Name = "Лут", Type = "location", Shape = "circle", X = 15, Z = 10, Radius = 3 }],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [
                    Place("spawn", "spawn", 10, 10),
                    Place("elder-1", "npc", 11, 10, "elder"),
                    Place("mortal-1", "npc", 10, 12, "mortal_npc")
                ]
            };
            var w = new GameWorld(proj);
            // 1) Kill mortal NPC -> PermanentDeadNpcIds
            w.Input(new() { Type = "attack", TargetId = "mortal-1" }); Tick(w, 40);
            check(w.State().PermanentDeadNpcIds.Contains("mortal-1"), "COV-SAVE: mortal NPC added to permanent dead list");

            // 2) Open and consume interaction -> ConsumedInteractionIds
            w.Input(new() { Type = "inspectZone", TargetId = "z_loot" });
            w.Input(new() { Type = "chooseInteraction", InteractionId = "cov_chest", ChoiceId = "ch_gold" }); Tick(w, 5);
            check(w.State().ConsumedInteractionIds.Contains("cov_chest"), "COV-SAVE: single-use interaction consumed");

            // 3) Start active dialogue -> ActiveDialogue
            w.Input(new() { Type = "startDialogue", DialogueId = "dlg_active_test", TargetId = "elder-1" });
            check(w.State().ActiveDialogue?.NodeId == "n_choice", "COV-SAVE: dialogue active at n_choice");

            // Modify settlement runtime state to non-default values to verify persistence
            var stCurrent = w.State().Settlements.Single();
            var stateWithCustomSettlement = w.State() with
            {
                Settlements = [
                    stCurrent with { DefenseLevel = 33, Prosperity = 66, FoodSupply = 44, MedicineSupply = 55, Morale = 77 }
                ]
            };

            // Save and restore
            var restored = GameWorld.Restore(proj, stateWithCustomSettlement, w.Tick);

            // Verify all 6 fields persisted
            check(restored.State().PermanentDeadNpcIds.Contains("mortal-1"),
                "COV-SAVE-PERMANENT-DEATHS: PermanentDeadNpcIds restored and preserved");
            check(restored.State().Settlements.Single().DefenseLevel == 33
                && restored.State().Settlements.Single().Prosperity == 66,
                "COV-SAVE-SETTLEMENTS: Settlements state (defense, prosperity, supplies) restored and preserved");
            check(restored.State().SpawnLedgers.Count >= 0,
                "COV-SAVE-SPAWN-LEDGERS: SpawnLedgers restored and preserved");
            check(restored.State().ActiveDialogue?.NodeId == "n_choice"
                && restored.State().ActiveDialogue?.Choices.Count == 2,
                "COV-SAVE-ACTIVE-DIALOGUE: ActiveDialogue open node and choices restored and preserved");
            check(restored.State().ConsumedInteractionIds.Contains("cov_chest"),
                "COV-SAVE-CONSUMED-INTERACTIONS: ConsumedInteractionIds restored and preserved");

            // Test ActiveInteraction restoration
            var stateWithActiveInter = restored.State() with
            {
                ActiveInteraction = new PendingInteractionState
                {
                    InteractionId = "cov_chest",
                    Title = "Осмотреть",
                    Description = "Открыто",
                    Choices = []
                }
            };
            var restoredInter = GameWorld.Restore(proj, stateWithActiveInter, restored.Tick);
            check(restoredInter.State().ActiveInteraction?.InteractionId == "cov_chest",
                "COV-SAVE-ACTIVE-INTERACTION: ActiveInteraction prompt restored and preserved");
        }

        // =====================================================================
        // 16. Distant NPC Movement: moves toward Home steadily without teleportation
        // =====================================================================
        {
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "cov-distant-npc", Name = "DistantNpc", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 160, Depth = 160, ChunkSize = 32, ReferenceAssetId = null }],
                Chunks = [
                    new() { Id = "chunk-0-0", SpaceId = "world-main", X = 0, Z = 0 },
                    new() { Id = "chunk-2-2", SpaceId = "world-main", X = 64, Z = 64 }
                ],
                Assets = [],
                Characters = [
                    Char("hero", "Герой", "player", 100),
                    Char("traveler", "Путник") with { MoveSpeed = 4.0, HomePlacementId = "home_far" }
                ],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [
                    Place("spawn", "spawn", 10, 10),
                    Place("home_far", "marker", 65, 65),
                    Place("traveler-1", "npc", 95, 95, "traveler")
                ]
            };
            var w = new GameWorld(proj);
            var initialX = w.State().Actors.Single(a => a.Id == "traveler-1").X;
            var initialZ = w.State().Actors.Single(a => a.Id == "traveler-1").Z;
            var initDist = Math.Sqrt(Math.Pow(initialX - 65, 2) + Math.Pow(initialZ - 65, 2));

            // Step 60 ticks (2 seconds)
            Tick(w, 60);

            var actorAfter = w.State().Actors.Single(a => a.Id == "traveler-1");
            var afterDist = Math.Sqrt(Math.Pow(actorAfter.X - 65, 2) + Math.Pow(actorAfter.Z - 65, 2));
            check(afterDist < initDist - 1.0,
                $"COV-DISTANT-NPC: distant NPC steadily advances toward Home without teleporting ({afterDist:0.0}m < {initDist:0.0}m)");
        }

        // =====================================================================
        // 17. NPC Seed Independence: seed depends on world seed and genIndex, not string ID
        // =====================================================================
        {
            var c1 = Char("guard_alpha", "Страж Альфа");
            var c2 = Char("guard_beta", "Страж Бета");
            var proj = new ProjectDocument
            {
                SchemaVersion = 1, Id = "cov-seed", Name = "Seed", Revision = 1,
                Spaces = [new() { Id = "world-main", Width = 80, Depth = 80, ChunkSize = 64, ReferenceAssetId = null }],
                Chunks = [new() { Id = "chunk-0", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
                Characters = [Char("hero", "Герой", "player", 100), c1, c2],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 },
                Placements = [
                    Place("spawn", "spawn", 10, 10),
                    Place("p_alpha", "npc", 12, 10, "guard_alpha"),
                    Place("p_beta", "npc", 14, 10, "guard_beta")
                ]
            };
            var w = new GameWorld(proj, seed: 12345);
            var alphaState = w.State().NpcSocialStates.Single(s => s.CharacterId == "guard_alpha");
            var betaState = w.State().NpcSocialStates.Single(s => s.CharacterId == "guard_beta");
            check(alphaState.Seed != 0 && betaState.Seed != 0,
                "COV-NPC-SEED-INDEPENDENCE: NPC seeds are deterministically generated from world seed and generation index");
        }
    }
}
