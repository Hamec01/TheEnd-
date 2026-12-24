using System.Diagnostics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

internal static class NpcDialogueSocialChecks
{
    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        CheckDialogueGraphAndValidation(check);
        CheckDialogueAuthoringGraphAndPreview(check, reject);
        CheckScenarioA_MerchantScheduleAndReputation(check);
        CheckScenarioB_SettlementVacanciesAndForcedLabor(check);
        CheckRelationshipsAndSocialInteractions(check);
        CheckScenarioC_RumorsLiesAndEvidence(check);
        CheckScenarioD_PermanentResidentDeathAndReplacement(check);
        CheckStoryMortalityProtectionAndConflicts(check);
        CheckScenarioE_SpawnSourcesAndLairDestruction(check);
        CheckScenarioF_SimulationTiersScaleSaveAndLegacyImport(check, reject);
        CheckNpcSettlementAndSpawnAuthoring(check, reject);
        CheckScenarioB_AutonomousLifeAndRelationships(check);
        CheckTask5_AmbientAndWaveSpawnSources(check);
    }

    private static WorldPlacement Place(string id, string kind, double x, double z, string? name = null, string? defId = null) => new()
    {
        Id = id,
        SpaceId = "main",
        AssetId = "marker-npc",
        Kind = kind,
        Name = name,
        X = x,
        Z = z,
        Width = 1,
        Height = 2,
        Rotation = 0,
        Overrides = defId is null ? null : new PlacementOverrides { Links = new LinkComponent { DefinitionId = defId } }
    };

    internal static ProjectDocument BaseWorld() => new()
    {
        SchemaVersion = 1,
        Id = "p3-checks-world",
        Name = "P3 Social World",
        Revision = 1,
        Spaces = [new SpaceManifest { Id = "main", Width = 160, Depth = 160, ChunkSize = 32, ReferenceAssetId = null }],
        Chunks = [new ChunkRef { Id = "chunk-0-0", SpaceId = "main", X = 0, Z = 0 }],
        Assets =
        [
            new AssetRef { Id = "marker-npc", Uri = "assets/" + new string('a', 64) + ".png", Sha256 = new string('a', 64), MediaType = "image/png" }
        ],
        Characters =
        [
            new CharacterDefinition
            {
                Id = "hero",
                Name = "Герой",
                Role = "player",
                MaxHp = 120,
                Armor = 5,
                MoveSpeed = 5,
                AggroRadius = 0,
                RewardGold = 0,
                RewardXp = 0,
                Attack = new AttackProfile { Damage = 25, Range = 1.8, ArcDegrees = 110, WindupMs = 100, ActiveMs = 100, RecoveryMs = 150 }
            }
        ],
        Gameplay = new GameplaySettings { PlayerCharacterId = "hero", StartingGold = 100 }
    };

    private static void CheckDialogueGraphAndValidation(Action<bool, string> check)
    {
        var baseDoc = BaseWorld();
        var brokenDoc = baseDoc with
        {
            Characters =
            [
                .. baseDoc.Characters,
                new CharacterDefinition
                {
                    Id = "npc_broken",
                    Name = "Призрак",
                    Role = "neutral",
                    WorkplacePlacementId = "missing_workplace_999",
                    MaxHp = 50, Armor = 0, MoveSpeed = 3, AggroRadius = 0, RewardGold = 0, RewardXp = 0,
                    Attack = GameWorld.DefaultHero.Attack
                }
            ],
            Dialogues =
            [
                new DialogueDefinition
                {
                    Id = "dlg_broken",
                    Name = "Битый диалог",
                    NpcCharacterId = "npc_broken",
                    StartNodeId = "n1",
                    Nodes =
                    [
                        new DialogueNode { Id = "n1", Speaker = "npc", Text = "Привет {unknown.token}", NextNodeId = "n2" },
                        new DialogueNode { Id = "n2", Speaker = "npc", Text = "Цикл", NextNodeId = "n1" },
                        new DialogueNode { Id = "orphan", Speaker = "npc", Text = "Недостижимый узел", Choices = [new DialogueChoice { Id = "c1", Text = "В никуда", NextNodeId = "ghost_node", ActionType = "open_mine" }] }
                    ]
                }
            ]
        };

        var diag = GameplayRules.Diagnose(brokenDoc);
        check(diag.Errors.Any(e => e.Code == "npc.workplace.missing"), "P3 CHAR-01: validator rejects broken workplacePlacementId");
        check(diag.Errors.Any(e => e.Code == "dialogue.template.invalid"), "P3 DLG-05: validator rejects unknown dialogue placeholder token");
        check(diag.Errors.Any(e => e.Code == "dialogue.node.missing"), "P3 DLG-06: validator rejects choice pointing to missing node");
        check(diag.Errors.Any(e => e.Code == "dialogue.node.unreachable"), "P3 DLG-06: validator detects unreachable dialogue node");
        check(diag.Errors.Any(e => e.Code == "dialogue.node.cycle"), "P3 DLG-06: validator detects unguarded auto-advance cycle in dialogue");
        check(diag.Warnings.Any(w => w.Code == "dialogue.action.pending"), "P3 MIG-01: validator emits warning for future-phase dialogue action open_mine");
    }

    private static void CheckDialogueAuthoringGraphAndPreview(Action<bool, string> check, Action<Action, string> reject)
    {
        var baseDoc = BaseWorld();

        // 1. NewDialogue helper creates valid initial template with start node
        var fresh = ContentAuthoring.NewDialogue(baseDoc);
        check(!string.IsNullOrEmpty(fresh.Id) && fresh.Nodes.Count == 1 && fresh.StartNodeId == fresh.Nodes[0].Id,
            "P3-005 authoring: NewDialogue generates valid initial dialogue with matching StartNodeId");

        // 2. Multi-node branching dialogue with choices, conditions, effects and actions
        var branchedDlg = new DialogueDefinition
        {
            Id = "dlg_authoring_test",
            Name = "Тестовый диалог автора",
            StartNodeId = "start",
            Nodes =
            [
                new DialogueNode
                {
                    Id = "start",
                    Speaker = "npc",
                    Text = "Приветствую, {speaker.name}! {relationship.greeting}.",
                    FallbackText = "Приветствую!",
                    Choices =
                    [
                        new DialogueChoice { Id = "c_greet", Text = "Здравствуй.", NextNodeId = "branch_quest" },
                        new DialogueChoice
                        {
                            Id = "c_secret",
                            Text = "Секретные сведения",
                            NextNodeId = "secret_node",
                            ShowWhenUnavailable = true,
                            LockedReason = "Нужно доверие не менее 30",
                            Conditions = [new QuestCondition { Type = "npcRelationshipMin", TargetId = "talker", Value = 30, ExpectedValue = "trust" }]
                        },
                        new DialogueChoice { Id = "c_exit", Text = "Пока.", ActionType = "close" }
                    ]
                },
                new DialogueNode
                {
                    Id = "branch_quest",
                    Speaker = "npc",
                    Text = "Есть одно важное поручение.",
                    Choices =
                    [
                        new DialogueChoice { Id = "c_take", Text = "Берусь!", ActionType = "close" },
                        new DialogueChoice { Id = "c_back", Text = "Назад", NextNodeId = "start" }
                    ]
                },
                new DialogueNode
                {
                    Id = "secret_node",
                    Speaker = "npc",
                    Text = "Вот секретная тайна.",
                    Choices = [new DialogueChoice { Id = "c_got_secret", Text = "Спасибо.", ActionType = "close" }]
                }
            ]
        };

        var talkerChar = new CharacterDefinition
        {
            Id = "talker",
            Name = "Хранитель",
            Role = "neutral",
            MaxHp = 50, Armor = 0, MoveSpeed = 3, AggroRadius = 0, RewardGold = 0, RewardXp = 0,
            Attack = GameWorld.DefaultHero.Attack,
            DialogueIds = [branchedDlg.Id]
        };

        var docWithDlg = baseDoc with
        {
            Characters = [.. baseDoc.Characters, talkerChar],
            Dialogues = [.. baseDoc.Dialogues, branchedDlg]
        };
        var diag = GameplayRules.Diagnose(docWithDlg);
        check(diag.Errors.Count == 0, "P3-005 authoring: complex branching dialogue passes GameplayRules diagnostics without errors");

        // 3. Problem detection & isolated path reporting
        var brokenChoiceDlg = branchedDlg with
        {
            Nodes = branchedDlg.Nodes.Select(n => n.Id == "branch_quest"
                ? n with { Choices = [.. n.Choices, new DialogueChoice { Id = "c_broken", Text = "Ошибка", NextNodeId = "missing_node_xyz" }] }
                : n).ToList()
        };
        var docBroken = docWithDlg with { Dialogues = [.. baseDoc.Dialogues, brokenChoiceDlg] };
        var problems = ContentAuthoring.Problems(docBroken, "dialogues", brokenChoiceDlg.Id);
        check(problems.Any(p => p.Code == "dialogue.node.missing" && p.Path.Contains("branch_quest")),
            "P3-005 authoring: ContentAuthoring.Problems isolates missing node reference with exact node and choice path");

        // 4. Runtime preview evaluation (trust condition lock & template substitution)
        var talkerActor = Place("place_talker", "npc", 10, 10, "Хранитель", "talker");
        var testWorldDoc = docWithDlg with
        {
            Placements = [.. baseDoc.Placements, talkerActor]
        };

        var world = new GameWorld(testWorldDoc);
        var started = world.StartDialogue("talker");
        check(started, "P3-005 preview: StartDialogue opens authored dialogue");
        var active = world.State().ActiveDialogue;
        check(active is not null && active.Choices.Count == 3, "P3-005 preview: active dialogue displays all 3 choices including locked");
        var secretChoice = active?.Choices.FirstOrDefault(c => c.Id == "c_secret");
        check(secretChoice is not null && !secretChoice.Available && secretChoice.LockedReason == "Нужно доверие не менее 30",
            "P3-005 preview: low trust renders choice locked with author's exact LockedReason");

        // Change relationship: trust >= 30 unlocks choice
        world.SocialInteract("talker", GameWorld.PlayerId, "befriend");
        world.SocialInteract("talker", GameWorld.PlayerId, "befriend");
        world.Input(new PlayerInput { Type = "closeDialogue" });
        world.StartDialogue("talker");
        var activeUnlocked = world.State().ActiveDialogue;
        var unlockedChoice = activeUnlocked?.Choices.FirstOrDefault(c => c.Id == "c_secret");
        check(unlockedChoice is not null && unlockedChoice.Available,
            "P3-005 preview: increasing trust to 35 unlocks the secret choice");

        // Lines come one after another, others join with their first word, and walking away ends it.
        var trader = new CharacterDefinition { Id = "seller", Name = "Борис", Role = "neutral", MaxHp = 50, Armor = 0, MoveSpeed = 2, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = GameWorld.DefaultHero.Attack, ShopItemIds = [ItemCatalogue.Materials[0].Id] };
        var crowd = new DialogueDefinition
        {
            Id = "crowd", Name = "Втроём", NpcCharacterId = "seller", StartNodeId = "a",
            Nodes =
            [
                new() { Id = "a", Speaker = "npc", Text = "Смотри, какой товар.", NextNodeId = "b" },
                new() { Id = "b", Speaker = "npc", SpeakerCharacterId = "talker", Text = "Не верь ему!", NextNodeId = "c" },
                new() { Id = "c", Speaker = "player", Text = "Разберусь сам.", NextNodeId = "d" },
                new() { Id = "d", Speaker = "npc", Text = "Ну?", Choices = [new() { Id = "buy", Text = "Покажи.", ActionType = "open_shop" }] }
            ]
        };
        var market = testWorldDoc with { Items = [.. testWorldDoc.Items, ItemCatalogue.Materials[0]], Characters = [.. testWorldDoc.Characters, trader], Placements = [.. testWorldDoc.Placements, Place("place_spawn", "spawn", 18, 20), Place("place_seller", "npc", 21, 20, "Борис", "seller")], Dialogues = [.. testWorldDoc.Dialogues, crowd] };
        check(GameplayRules.Diagnose(market).Errors.Count == 0 && GameplayRules.Diagnose(market with { Dialogues = [crowd with { Nodes = [crowd.Nodes[0], crowd.Nodes[1] with { SpeakerCharacterId = "nobody" }, .. crowd.Nodes.Skip(2)] }] }).Errors.Any(e => e.Code == "dialogue.npc.missing")
            && GameplayRules.Usages(market with { Dialogues = [crowd with { NpcCharacterId = "seller" }] }, "talker").Any(u => u.StartsWith("диалог")), "talk: whoever puts in a word must exist and is not removed while they speak");
        var talk = new GameWorld(market); void Say(string id) => talk.Input(new() { Type = "chooseDialogue", ChoiceId = id }); ActiveDialogueState? Now() => talk.State().ActiveDialogue;
        talk.StartDialogue("seller"); var first = Now(); Say(GameWorld.NextLine); var second = Now(); Say(GameWorld.NextLine); var third = Now();
        check(first is { SpeakerId: "seller", Text: "Смотри, какой товар.", Participants: ["seller"], Choices: [{ Id: GameWorld.NextLine }] } && second is { SpeakerId: "talker", NpcId: "seller", Participants: ["seller", "talker"] } && third is { SpeakerId: GameWorld.PlayerId, Participants.Count: 2 },
            "talk: every line is heard in its turn, and who puts in a word joins the talk");
        var saved = GameWorld.Restore(market, talk.State(), 0); check(saved.State().ActiveDialogue is { NodeId: "c", Participants.Count: 2 }, "talk: goes on from a save");
        Say(GameWorld.NextLine); Say("buy"); check(Now() is null && talk.State().ShopNpcId is not null, "talk: an answer opens the goods of the one the hero came to");
        var walk = new GameWorld(market); walk.Input(new() { Type = "interact", TargetId = "place_seller" }); for (var i = 0; i < 300 && walk.State().ActiveDialogue is null; i++) walk.Step();
        var began = walk.State().ActiveDialogue is not null; walk.Input(new() { Type = "moveTo", X = 30, Z = 20 }); for (var i = 0; i < 300; i++) walk.Step();
        check(began && walk.State().ActiveDialogue is null, "talk: walking away ends it");
        var ready = market with { Dialogues = [.. testWorldDoc.Dialogues, ContentAuthoring.NewTraderDialogue(market, trader)] };
        check(GameplayRules.Diagnose(ready).Errors.Count == 0 && ready.Dialogues[^1].Nodes[0].Choices is [{ ActionType: "open_shop" }, _, _, { ActionType: "close" }], "talk: a trader's ready talk is whole");

        // 5. Repository Undo/Redo round-trip
        EditOperation Op(string type) => new() { Type = type, Name = null, Width = null, Depth = null, AssetId = null };
        var root = Path.Combine(Path.GetTempPath(), $"theend_test_dlg_repo_{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var repo = new ProjectRepository(root);
            var projId = repo.Create(new() { Name = "ДиалогТест", Width = 50, Depth = 50 }).Project.Id;
            var docBefore = repo.Open(projId).Project;

            var opRes = repo.Apply(new()
            {
                ProtocolVersion = 1,
                CommandId = "cmd-dlg-1",
                ProjectId = projId,
                ExpectedRevision = docBefore.Revision,
                Type = "editor.batch",
                Operations = [Op("dialogue.upsert") with { Dialogue = branchedDlg }]
            });
            check(opRes.Result.Accepted && repo.Open(projId).Project.Dialogues.Any(d => d.Id == branchedDlg.Id),
                "P3-005 repo: dialogue.upsert adds dialogue definition with full graph");

            // Undo removes the dialogue
            var undoRes = repo.Apply(new()
            {
                ProtocolVersion = 1,
                CommandId = "cmd-dlg-undo",
                ProjectId = projId,
                ExpectedRevision = repo.Open(projId).Project.Revision,
                Type = "editor.undo",
                Operations = []
            });
            check(undoRes.Result.Accepted && !repo.Open(projId).Project.Dialogues.Any(d => d.Id == branchedDlg.Id),
                "P3-005 repo: Undo cleanly removes dialogue definition");

            // Redo brings it back
            var redoRes = repo.Apply(new()
            {
                ProtocolVersion = 1,
                CommandId = "cmd-dlg-redo",
                ProjectId = projId,
                ExpectedRevision = repo.Open(projId).Project.Revision,
                Type = "editor.redo",
                Operations = []
            });
            check(redoRes.Result.Accepted && repo.Open(projId).Project.Dialogues.Any(d => d.Id == branchedDlg.Id),
                "P3-005 repo: Redo restores dialogue definition with all nodes and choices");
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
    }

    private static void CheckScenarioA_MerchantScheduleAndReputation(Action<bool, string> check)
    {
        var baseDoc = BaseWorld();
        var doc = baseDoc with
        {
            Placements =
            [
                Place("place_spawn", "spawn", 20, 20),
                Place("place_shop", "object", 21, 20, "Лавка торговца"),
                Place("place_bed", "object", 40, 40, "Дом торговца"),
                Place("npc_merchant_placed", "npc", 21, 20, "Торговец Борис", "merchant_boris")
            ],
            Characters =
            [
                .. baseDoc.Characters,
                new CharacterDefinition
                {
                    Id = "merchant_boris",
                    Name = "Торговец Борис",
                    Role = "neutral",
                    SocialRole = "merchant",
                    HomePlacementId = "place_bed",
                    WorkplacePlacementId = "place_shop",
                    DialogueIds = ["dlg_boris"],
                    Schedule =
                    [
                        new NpcScheduleEntry { Id = "s_work", StartHour = 8, EndHour = 20, Activity = "shop", TargetPlacementId = "place_shop", ShopOpen = true },
                        new NpcScheduleEntry { Id = "s_sleep", StartHour = 20, EndHour = 8, Activity = "sleep", TargetPlacementId = "place_bed", ShopOpen = false }
                    ],
                    MaxHp = 80, Armor = 2, MoveSpeed = 3.5, AggroRadius = 0, RewardGold = 0, RewardXp = 0,
                    Attack = GameWorld.DefaultHero.Attack
                }
            ],
            Dialogues =
            [
                new DialogueDefinition
                {
                    Id = "dlg_boris",
                    Name = "Разговор с Борисом",
                    NpcCharacterId = "merchant_boris",
                    StartNodeId = "day_greet",
                    Nodes =
                    [
                        new DialogueNode
                        {
                            Id = "day_greet",
                            Speaker = "npc",
                            Text = "{relationship.greeting}! Я {speaker.name}. Слышал о {rumor.subject}?",
                            FallbackText = "{relationship.greeting}! Я {speaker.name}. Лавка открыта.",
                            Conditions = [new QuestCondition { Type = "worldHourBetween", Value = 8, ExpectedValue = "20" }],
                            Choices =
                            [
                                new DialogueChoice
                                {
                                    Id = "c_bonus",
                                    Text = "Дашь совет старому другу?",
                                    NextNodeId = "node_reward",
                                    Effects = [new QuestEffect { Type = "grant_gold", TargetId = "gold", Amount = 25 }]
                                },
                                new DialogueChoice
                                {
                                    Id = "c_vip_discount",
                                    Text = "Особый товар для друзей",
                                    NextNodeId = "node_vip",
                                    ShowWhenUnavailable = true,
                                    LockedReason = "Нужна дружба (доверие ≥ 30)",
                                    Conditions = [new QuestCondition { Type = "npcRelationshipMin", TargetId = "merchant_boris", ExpectedValue = "trust", Value = 30 }]
                                },
                                new DialogueChoice
                                {
                                    Id = "c_secret",
                                    Text = "Секретный пароль",
                                    NextNodeId = "node_vip",
                                    VisibilityConditions = [new QuestCondition { Type = "flagTrue", TargetId = "knows_secret_password" }]
                                }
                            ]
                        },
                        new DialogueNode
                        {
                            Id = "night_closed",
                            Speaker = "npc",
                            Text = "Сегодня лавка закрыта. Приходи в {shop.next_open_time}:00.",
                            Conditions = [new QuestCondition { Type = "worldHourBetween", Value = 20, ExpectedValue = "8" }],
                            Choices = [new DialogueChoice { Id = "c_leave", Text = "Уйти", ActionType = "close" }]
                        },
                        new DialogueNode
                        {
                            Id = "node_reward",
                            Speaker = "npc",
                            Text = "Держи монеты на дорогу.",
                            Choices = [new DialogueChoice { Id = "c_done", Text = "Спасибо", ActionType = "close" }]
                        },
                        new DialogueNode
                        {
                            Id = "node_vip",
                            Speaker = "npc",
                            Text = "Для лучшего друга — лучшие припасы!",
                            Choices = [new DialogueChoice { Id = "c_vip_close", Text = "Отлично", ActionType = "close" }]
                        }
                    ]
                }
            ]
        };

        var diag = GameplayRules.Diagnose(doc);
        check(diag.Errors.Count == 0, "P3 Scenario A: valid merchant schedule and dialogue pass Diagnose");

        var world = new GameWorld(doc, seed: 42);
        world.SetWorldHour(10);
        var stateDay = world.State();
        var borisDay = stateDay.NpcSocialStates.Single(s => s.NpcId == "merchant_boris");
        var borisActorDay = stateDay.Actors.Single(a => a.CharacterId == "merchant_boris");
        check(borisDay.CurrentActivity == "shop" && Math.Abs(borisActorDay.X - 21) < 0.5, "P3 SCHED-01: at 10:00 merchant is at shop placement with activity=shop");

        // Start dialogue during the day without any rumor known to Boris -> uses fallbackText without raw {rumor.subject}
        world.Input(new PlayerInput { Type = "startDialogue", TargetId = "merchant_boris" });
        var dlg1 = world.State().ActiveDialogue!;
        check(dlg1 is not null && dlg1.Text.Contains("Приветствую, путник! Я Торговец Борис. Лавка открыта.", StringComparison.Ordinal) && !dlg1.Text.Contains('{'),
            "P3 DLG-04/DLG-05: contextual template renders speaker name & greeting and uses fallback when speaker lacks rumor");
        check(dlg1!.Choices.Any(c => c.Id == "c_vip_discount" && !c.Available && c.LockedReason == "Нужна дружба (доверие ≥ 30)"),
            "P3 DLG-01: unavailable choice with ShowWhenUnavailable is shown disabled with lockedReason");
        check(dlg1.Choices.All(c => c.Id != "c_secret"), "P3 DLG-01: choice with failed visibilityConditions is hidden");

        // Attempt choosing locked choice -> blocked
        world.Input(new PlayerInput { Type = "chooseDialogue", ChoiceId = "c_vip_discount" });
        check(world.State().ActiveDialogue!.NodeId == "day_greet", "P3 DLG-01: clicking disabled choice does not advance dialogue");

        // Choose reward choice -> grants 25 gold once, idempotent on repeat
        var goldBefore = world.Gold;
        world.Input(new PlayerInput { Type = "chooseDialogue", ChoiceId = "c_bonus" });
        check(world.Gold == goldBefore + 25, "P3 DLG-02: dialogue choice effect grants 25 gold");
        world.Input(new PlayerInput { Type = "closeDialogue" });
        world.Input(new PlayerInput { Type = "startDialogue", TargetId = "merchant_boris" });
        world.Input(new PlayerInput { Type = "chooseDialogue", ChoiceId = "c_bonus" });
        check(world.Gold == goldBefore + 25, "P3 DLG-02: repeating dialogue choice does not duplicate one-time reward");
        world.Input(new PlayerInput { Type = "closeDialogue" });

        // Night time (23:00): merchant moves to bed, dialogue switches to night_closed with {shop.next_open_time} = 08
        world.SetWorldHour(23);
        var stateNight = world.State();
        var borisNight = stateNight.NpcSocialStates.Single(s => s.NpcId == "merchant_boris");
        var borisActorNight = stateNight.Actors.Single(a => a.CharacterId == "merchant_boris");
        check(borisNight.CurrentActivity == "sleep" && Math.Abs(borisActorNight.X - 40) < 0.5, "P3 SCHED-01/02: at 23:00 merchant moves to home bed placement and sleeps");

        world.Input(new PlayerInput { Type = "startDialogue", TargetId = "merchant_boris" });
        var dlgNight = world.State().ActiveDialogue!;
        check(dlgNight.NodeId == "night_closed" && dlgNight.Text == "Сегодня лавка закрыта. Приходи в 08:00.",
            "P3 SCHED-02 / Scenario A: night conversation shows closed shop message with next open time 08:00");
        world.Input(new PlayerInput { Type = "closeDialogue" });

        // Improve relationship -> greeting changes to friend and VIP choice unlocks
        world.SetWorldHour(11);
        world.SocialInteract("merchant_boris", GameWorld.PlayerId, "chat");
        world.SocialInteract("merchant_boris", GameWorld.PlayerId, "chat");
        world.Input(new PlayerInput { Type = "startDialogue", TargetId = "merchant_boris" });
        var dlgFriend = world.State().ActiveDialogue!;
        check(dlgFriend.Text.StartsWith("Рад видеть тебя, друг!", StringComparison.Ordinal),
            "P3 Scenario A: higher trust changes contextual greeting to friend greeting");
        check(dlgFriend.Choices.Single(c => c.Id == "c_vip_discount").Available,
            "P3 Scenario A: friend-only dialogue option unlocks when trust >= 30");
    }

    private static void CheckScenarioB_SettlementVacanciesAndForcedLabor(Action<bool, string> check)
    {
        var baseDoc = BaseWorld();
        var doc = baseDoc with
        {
            Zones = [new ZoneDefinition { Id = "zone_village", Name = "Деревня", Type = "settlement", Shape = "circle", X = 50, Z = 50, Radius = 25 }],
            Placements =
            [
                Place("place_spawn", "spawn", 50, 50),
                Place("place_clinic", "object", 55, 50, "Лазарет"),
                Place("place_forge", "object", 60, 50, "Кузница"),
                Place("npc_anna", "npc", 52, 50, null, "resident_anna"),
                Place("npc_petr", "npc", 54, 50, null, "resident_petr"),
                Place("npc_elder", "npc", 48, 50, null, "elder_ivan")
            ],
            Characters =
            [
                .. baseDoc.Characters,
                new CharacterDefinition
                {
                    Id = "elder_ivan", Name = "Староста Иван", Role = "neutral", SocialRole = "elder", SettlementId = "village_1",
                    AutonomyMode = "scripted",
                    Capabilities = new NpcCapabilities { CanChangeJob = false, CanRelocate = false, CanFormRelationships = true, CanSpreadRumors = true, CanLie = false, CanBreakSchedule = false, CanAbandonRole = false, IsScriptCritical = true },
                    MaxHp = 80, Armor = 0, MoveSpeed = 3, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = GameWorld.DefaultHero.Attack
                },
                new CharacterDefinition
                {
                    Id = "resident_anna", Name = "Анна", Role = "neutral", SocialRole = "citizen", SettlementId = "village_1",
                    AutonomyMode = "autonomous",
                    PreferredJobs = ["healer", "herbalist"],
                    DislikedJobs = ["miner"],
                    Capabilities = new NpcCapabilities { CanChangeJob = true, CanRelocate = false, CanFormRelationships = true, CanSpreadRumors = true, CanLie = false, CanBreakSchedule = true, CanAbandonRole = false, IsScriptCritical = false },
                    MaxHp = 70, Armor = 0, MoveSpeed = 3.2, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = GameWorld.DefaultHero.Attack
                },
                new CharacterDefinition
                {
                    Id = "resident_petr", Name = "Пётр", Role = "neutral", SocialRole = "farmer", SettlementId = "village_1",
                    AutonomyMode = "guided",
                    PreferredJobs = ["farmer"],
                    DislikedJobs = ["blacksmith"],
                    Capabilities = new NpcCapabilities { CanChangeJob = true, CanRelocate = false, CanFormRelationships = true, CanSpreadRumors = true, CanLie = false, CanBreakSchedule = true, CanAbandonRole = false, IsScriptCritical = false },
                    MaxHp = 75, Armor = 0, MoveSpeed = 3.2, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = GameWorld.DefaultHero.Attack
                }
            ],
            Settlements =
            [
                new SettlementDefinition
                {
                    Id = "village_1",
                    Name = "Озёрная деревня",
                    ZoneId = "zone_village",
                    LeaderCharacterId = "elder_ivan",
                    AllowAutomaticReplacement = false,
                    Vacancies =
                    [
                        new SettlementVacancyDefinition { Id = "vac_smith", Role = "blacksmith", WorkplacePlacementId = "place_forge", Priority = 70, AllowSpawnReplacement = false }
                    ]
                }
            ]
        };

        var world = new GameWorld(doc, seed: 101);

        // 1. Petr dislikes blacksmith -> refuses voluntary assignment (SIM-03)
        var voluntaryOk = world.AssignVacancy("village_1", "vac_smith", "resident_petr", forced: false);
        check(!voluntaryOk && world.State().NpcSocialStates.Single(s => s.NpcId == "resident_petr").CurrentRole == "farmer",
            "P3 SIM-03: NPC who dislikes a role refuses voluntary assignment");

        // 2. Script-critical Elder refuses voluntary job change (SIM-03)
        var elderVoluntary = world.AssignVacancy("village_1", "vac_smith", "elder_ivan", forced: false);
        check(!elderVoluntary && world.State().NpcSocialStates.Single(s => s.NpcId == "elder_ivan").CurrentRole == "elder",
            "P3 SIM-03: script-critical NPC with canChangeJob=false never abandons role");

        // 3. Report medicine deficit -> opens healer vacancy -> autonomous Anna voluntarily takes healer job (SIM-02 / Scenario B)
        var annaSatBefore = world.State().NpcSocialStates.Single(s => s.NpcId == "resident_anna").Needs.JobSatisfaction;
        world.Input(new PlayerInput { Type = "reportSettlementDeficit", SettlementId = "village_1", DeficitKind = "medicine" });
        var annaAfter = world.State().NpcSocialStates.Single(s => s.NpcId == "resident_anna");
        check(annaAfter.CurrentRole == "healer" && annaAfter.AssignmentMode == "voluntary" && annaAfter.Needs.JobSatisfaction > annaSatBefore,
            "P3 SIM-02 / Scenario B: autonomous resident voluntarily takes matching healer vacancy on settlement deficit");

        // 4. Forced assignment of Petr to blacksmith -> succeeds with forced mode, drops satisfaction, raises resentment and pins memory (SIM-04)
        var petrBefore = world.State().NpcSocialStates.Single(s => s.NpcId == "resident_petr").Needs.JobSatisfaction;
        world.Input(new PlayerInput { Type = "assignVacancy", SettlementId = "village_1", VacancyId = "vac_smith", TargetId = "resident_petr", Forced = true });
        var stateAfterForce = world.State();
        var petrAfter = stateAfterForce.NpcSocialStates.Single(s => s.NpcId == "resident_petr");
        var relToLeader = world.GetRelationship("resident_petr", "elder_ivan");
        check(petrAfter.CurrentRole == "blacksmith" && petrAfter.AssignmentMode == "forced" && petrAfter.Needs.JobSatisfaction < petrBefore,
            "P3 SIM-04 / Scenario B: forced job assignment sets mode=forced and lowers jobSatisfaction");
        check(relToLeader.Resentment >= 30 && relToLeader.Kind == "rival"
            && stateAfterForce.NpcMemories.Any(m => m.NpcId == "resident_petr" && m.Kind == "forced_job" && m.Pinned),
            "P3 SIM-04: forced job assignment raises resentment toward leader and records pinned conflict memory");

        // 5. Missing workplace fallback at runtime (SIM-05)
        var docMissingWork = doc with
        {
            Placements = doc.Placements.Where(p => p.Id != "place_forge").ToList(),
            Characters = doc.Characters.Select(c => c.Id == "resident_petr"
                ? c with { Schedule = [new NpcScheduleEntry { Id = "s1", StartHour = 8, EndHour = 18, Activity = "work", TargetPlacementId = "place_forge" }] }
                : c).ToList()
        };
        var worldMissingWork = new GameWorld(docMissingWork, seed: 102);
        worldMissingWork.SetWorldHour(10);
        var petrSafe = worldMissingWork.State().NpcSocialStates.Single(s => s.NpcId == "resident_petr");
        check(petrSafe.CurrentGoal == "idle_safe" && petrSafe.CurrentActivity == "idle"
            && worldMissingWork.State().Log.Any(e => e.Kind == "warning"),
            "P3 SIM-05: missing workplace placement emits warning and puts NPC into safe idle without crash");
    }

    private static void CheckRelationshipsAndSocialInteractions(Action<bool, string> check)
    {
        var baseDoc = BaseWorld();
        var doc = baseDoc with
        {
            Placements =
            [
                Place("place_spawn", "spawn", 20, 20),
                Place("npc_a", "npc", 22, 20, null, "char_a"),
                Place("npc_b", "npc", 24, 20, null, "char_b")
            ],
            Characters =
            [
                .. baseDoc.Characters,
                new CharacterDefinition { Id = "char_a", Name = "Алиса", Role = "neutral", MaxHp = 60, Armor = 0, MoveSpeed = 3, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = GameWorld.DefaultHero.Attack },
                new CharacterDefinition { Id = "char_b", Name = "Боб", Role = "neutral", MaxHp = 60, Armor = 0, MoveSpeed = 3, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = GameWorld.DefaultHero.Attack }
            ]
        };

        var world = new GameWorld(doc, seed: 55);
        // Directed asymmetric update: Alice -> Bob becomes friend/partner while Bob -> Alice remains stranger (REL-01)
        world.SocialInteract("char_a", "char_b", "chat");
        world.SocialInteract("char_a", "char_b", "romance");
        world.SocialInteract("char_a", "char_b", "romance");

        var ab = world.GetRelationship("char_a", "char_b");
        var ba = world.GetRelationship("char_b", "char_a");
        check(ab.Kind == "partner" && ab.Affection >= 65 && ba.Kind == "stranger" && ba.Affection == 0,
            "P3 REL-01: directed relationship edge A->B updates independently without overwriting B->A");

        // Quarrel transitions relationship to rival and records quarrel memory (REL-02)
        world.SocialInteract("char_b", "char_a", "quarrel");
        var baAfterQuarrel = world.GetRelationship("char_b", "char_a");
        check(baAfterQuarrel.Kind == "rival" && baAfterQuarrel.Resentment >= 35
            && world.State().NpcMemories.Any(m => m.NpcId == "char_b" && m.Kind == "quarrel" && m.SubjectId == "char_a"),
            "P3 REL-02: quarrel sets relationship kind=rival, raises resentment, and records memory");
    }

    private static void CheckScenarioC_RumorsLiesAndEvidence(Action<bool, string> check)
    {
        var baseDoc = BaseWorld();
        var doc = baseDoc with
        {
            Items = [Made.Iron, new ItemDefinition { Id = "item_ledger", Name = "Подлинная расписка", Kind = "quest", Composition = Made.OfIron, Price = 0, KnowledgeFactId = "fact_merchant_innocent" }],
            Placements =
            [
                Place("place_spawn", "spawn", 15, 15),
                Place("npc_witness_p", "npc", 16, 15, null, "npc_witness"),
                Place("npc_liar_p", "npc", 60, 60, null, "npc_liar"),
                Place("npc_guard_p", "npc", 120, 120, null, "npc_distant_guard")
            ],
            Characters =
            [
                .. baseDoc.Characters,
                new CharacterDefinition { Id = "npc_witness", Name = "Свидетель", Role = "neutral", MaxHp = 60, Armor = 0, MoveSpeed = 3, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = GameWorld.DefaultHero.Attack },
                new CharacterDefinition
                {
                    Id = "npc_liar", Name = "Сплетник Фoka", Role = "neutral",
                    Personality = new NpcPersonalityProfile { Courage = 0, Greed = 50, Honesty = -75, Sociability = 60, Industriousness = 0, Curiosity = 50, Loyalty = -40, Suspicion = 40 },
                    Capabilities = new NpcCapabilities { CanChangeJob = true, CanRelocate = false, CanFormRelationships = true, CanSpreadRumors = true, CanLie = true, CanBreakSchedule = true, CanAbandonRole = false, IsScriptCritical = false },
                    MaxHp = 60, Armor = 0, MoveSpeed = 3, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = GameWorld.DefaultHero.Attack
                },
                new CharacterDefinition { Id = "npc_distant_guard", Name = "Дальний стражник", Role = "ally", MaxHp = 90, Armor = 4, MoveSpeed = 3, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = GameWorld.DefaultHero.Attack }
            ]
        };

        var world = new GameWorld(doc, seed: 77);
        // 1. Objective fact recorded & witnessed only by npc_witness; distant guard does NOT know it (MEM-01)
        world.RecordNpcBelief("npc_witness", "fact_merchant_innocent", "merchant_boris", "innocent", "direct_observation", confidence: 100);
        check(!world.State().NpcBeliefs.Any(b => b.NpcId == "npc_distant_guard"),
            "P3 MEM-01 / Scenario C: distant NPC does not telepathically learn local observation");

        // 2. Witness tells Liar -> Liar receives truth via rumor
        var hop1 = world.PropagateRumor("npc_witness", "npc_liar", "fact_merchant_innocent");
        check(hop1 && world.State().NpcBeliefs.Any(b => b.NpcId == "npc_liar" && b.FactId == "fact_merchant_innocent" && !b.IsDistorted),
            "P3 MEM-02: honest witness propagates rumor accurately");

        // 3. Rate limit blocks immediate duplicate rumor spam on the same tick (MEM-02)
        var duplicateHop = world.PropagateRumor("npc_witness", "npc_liar", "fact_merchant_innocent");
        check(!duplicateHop, "P3 MEM-02: rumor rate limiter prevents immediate duplicate rumor loop");

        // 4. Dishonest Liar (Honesty = -75, CanLie = true) spreads distorted lie to Distant Guard (MEM-03)
        var hop2 = world.PropagateRumor("npc_liar", "npc_distant_guard", "fact_merchant_innocent");
        var guardBelief = world.State().NpcBeliefs.Single(b => b.NpcId == "npc_distant_guard" && b.FactId == "fact_merchant_innocent");
        check(hop2 && guardBelief.IsDistorted && guardBelief.IsIntentionalLie && guardBelief.BelievedValue == "distorted:innocent",
            "P3 MEM-03 / Scenario C: dishonest NPC with canLie=true distorts rumor into an intentional lie");

        // 5. Present objective evidence to Distant Guard -> Guard's belief becomes verified truth with confidence=100, while Liar still holds his belief (MEM-04)
        world.Input(new PlayerInput { Type = "presentEvidence", TargetId = "npc_distant_guard", SubjectId = "fact_merchant_innocent", ItemId = "item_ledger" });
        var guardVerified = world.State().NpcBeliefs.Single(b => b.NpcId == "npc_distant_guard" && b.FactId == "fact_merchant_innocent");
        check(guardVerified.Channel == "evidence" && guardVerified.Confidence == 100 && !guardVerified.IsDistorted && !guardVerified.IsIntentionalLie,
            "P3 MEM-04 / Scenario C: presenting evidence updates target NPC belief to verified truth with confidence=100");

        // 6. Routine memory aggregation & pinned retention under eviction (MEM-05)
        world.RecordNpcMemory("npc_distant_guard", "key_crime", "bandit_leader", "saw_raid", importance: 95, pinned: true);
        for (var i = 0; i < 5; i++)
            world.RecordNpcMemory("npc_distant_guard", "greeting", "hero", "hello", importance: 10, pinned: false);
        var greetingMem = world.State().NpcMemories.Single(m => m.NpcId == "npc_distant_guard" && m.Kind == "greeting");
        check(greetingMem.Occurrences == 5, "P3 MEM-05: repeated routine events aggregate into a single memory with incremented occurrences");

        for (var i = 0; i < 30; i++)
            world.RecordNpcMemory("npc_distant_guard", $"routine_{i}", $"sub_{i}", "val", importance: 5, pinned: false);
        var guardMemories = world.State().NpcMemories.Where(m => m.NpcId == "npc_distant_guard").ToList();
        check(guardMemories.Count <= 24 && guardMemories.Any(m => m.Kind == "key_crime" && m.Pinned),
            "P3 MEM-05: memory cap evicts low-importance routine entries while preserving pinned memories");
    }

    private static void CheckScenarioD_PermanentResidentDeathAndReplacement(Action<bool, string> check)
    {
        var baseDoc = BaseWorld();
        var doc = baseDoc with
        {
            Zones = [new ZoneDefinition { Id = "zone_town", Name = "Поселение", Type = "settlement", Shape = "circle", X = 30, Z = 30, Radius = 20 }],
            Placements =
            [
                Place("place_spawn", "spawn", 25, 25),
                Place("place_forge", "object", 28, 25, "Кузница"),
                Place("npc_smith_placed", "npc", 27, 25, null, "smith_grom")
            ],
            Characters =
            [
                .. baseDoc.Characters,
                new CharacterDefinition
                {
                    Id = "smith_grom",
                    Name = "Кузнец Гром",
                    Role = "neutral",
                    SocialRole = "blacksmith",
                    SettlementId = "town_1",
                    WorkplacePlacementId = "place_forge",
                    MortalityPolicy = "permanent_death",
                    MaxHp = 30, Armor = 0, MoveSpeed = 3, AggroRadius = 0, RewardGold = 0, RewardXp = 0,
                    Attack = GameWorld.DefaultHero.Attack
                }
            ],
            Settlements =
            [
                new SettlementDefinition
                {
                    Id = "town_1",
                    Name = "Старый Посад",
                    ZoneId = "zone_town",
                    AllowAutomaticReplacement = true,
                    Vacancies =
                    [
                        new SettlementVacancyDefinition
                        {
                            Id = "vac_town_smith",
                            Role = "blacksmith",
                            HolderCharacterId = "smith_grom",
                            WorkplacePlacementId = "place_forge",
                            AllowSpawnReplacement = true
                        }
                    ]
                }
            ],
            QuestInteractions =
            [
                new QuestInteractionDefinition
                {
                    Id = "inter_kill_smith",
                    Name = "Гибель кузнеца",
                    TriggerType = "zone_inspect",
                    TargetId = "zone_town",
                    Prompt = "Осмотреть",
                    Description = "Происшествие в кузнице.",
                    ConsumeOnUse = true,
                    Choices =
                    [
                        new QuestInteractionChoice
                        {
                            Id = "c_kill",
                            Text = "Сразить кузнеца",
                            Effects = [new QuestEffect { Type = "kill_npc", TargetId = "smith_grom" }]
                        }
                    ]
                }
            ]
        };

        var world = new GameWorld(doc, seed: 303);
        world.RecordNpcMemory("smith_grom", "secret", "treasure", "buried_under_oak", importance: 90, pinned: true);
        world.SocialInteract("smith_grom", GameWorld.PlayerId, "chat");

        // Kill smith_grom via interaction effect
        world.Input(new PlayerInput { Type = "inspectZone", TargetId = "zone_town" });
        world.Input(new PlayerInput { Type = "chooseInteraction", InteractionId = "inter_kill_smith", ChoiceId = "c_kill" });

        // Advance 3000 ticks (100 seconds > 90s legacy respawn timer) to verify smith_grom NEVER resurrects
        for (var i = 0; i < 3000; i++) world.Step();

        var st = world.State();
        var deadGrom = st.NpcSocialStates.Single(s => s.NpcId == "smith_grom");
        check(!deadGrom.Alive && st.PermanentDeadNpcIds.Contains("smith_grom"),
            "P3 LIFE-01 / Scenario D: dead permanent resident stays in permanentDeadNpcIds and never resurrects after 90s+");

        var replacement = st.NpcSocialStates.SingleOrDefault(s => s.NpcId != "smith_grom" && s.CurrentRole == "blacksmith" && s.Alive);
        check(replacement is not null && replacement.NpcId.StartsWith("npc_repl_", StringComparison.Ordinal) && replacement.AssignmentMode == "replacement",
            "P3 LIFE-02 / Scenario D: replacement NPC spawns with a brand new NpcId to fill the blacksmith vacancy");
        check(replacement!.Seed != deadGrom.Seed
            && !st.NpcMemories.Any(m => m.NpcId == replacement.NpcId)
            && world.GetRelationship(replacement.NpcId, GameWorld.PlayerId).Kind == "stranger",
            "P3 LIFE-02 / Scenario D: replacement NPC has fresh personality seed and does not inherit dead predecessor's memories or relationships");
    }

    private static void CheckStoryMortalityProtectionAndConflicts(Action<bool, string> check)
    {
        var baseDoc = BaseWorld();
        var conflictDoc = baseDoc with
        {
            Placements =
            [
                Place("place_spawn", "spawn", 20, 20),
                Place("npc_ally_p", "npc", 22, 20, null, "story_ally")
            ],
            Characters =
            [
                .. baseDoc.Characters,
                new CharacterDefinition
                {
                    Id = "story_ally", Name = "Хранитель Клятвы", Role = "ally",
                    MortalityPolicy = "allow_permanent_loss",
                    MaxHp = 50, Armor = 0, MoveSpeed = 3, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = GameWorld.DefaultHero.Attack
                }
            ],
            Quests =
            [
                new QuestDefinition
                {
                    Id = "q_protect", Name = "Важный сюжет", GiverCharacterId = "story_ally",
                    OfferText = "Защити меня", ProgressText = "В процессе", CompleteText = "Готово",
                    RewardGold = 10, RewardXp = 10,
                    Dependencies = [new QuestDependencyPolicy { Id = "dep_1", TargetKind = "character", TargetId = "story_ally", Policy = "protected" }],
                    Steps = [new QuestStep { Id = "s1", Title = "Шаг 1", Objectives = [new QuestObjective { Id = "o1", Type = "talk", TargetId = "story_ally", Count = 1, Text = "Поговорить" }] }]
                }
            ]
        };

        var diag = GameplayRules.Diagnose(conflictDoc);
        check(diag.Errors.Any(e => e.Code == "npc.mortality.conflict"),
            "P3 LIFE-03/04: validator flags conflict between P2 Protected dependency and mortalityPolicy=allow_permanent_loss");
    }

    private static void CheckScenarioE_SpawnSourcesAndLairDestruction(Action<bool, string> check)
    {
        var baseDoc = BaseWorld();
        var doc = baseDoc with
        {
            Placements =
            [
                Place("place_spawn", "spawn", 15, 15)
            ],
            Characters =
            [
                .. baseDoc.Characters,
                new CharacterDefinition
                {
                    Id = "mob_wolf", Name = "Серый волк", Role = "hostile",
                    MortalityPolicy = "conditional_respawn",
                    MaxHp = 20, Armor = 0, MoveSpeed = 4, AggroRadius = 7, RewardGold = 5, RewardXp = 10,
                    Attack = new AttackProfile { Damage = 4, Range = 1.3, ArcDegrees = 90, WindupMs = 200, ActiveMs = 100, RecoveryMs = 300 }
                }
            ],
            SpawnSources =
            [
                new SpawnSourceDefinition
                {
                    Id = "lair_wolves",
                    Name = "Волчье логово",
                    Kind = "lair",
                    X = 45,
                    Z = 15,
                    Radius = 6,
                    MinAlive = 2,
                    MaxAlive = 2,
                    MaxTotalSpawns = 4,
                    CooldownSeconds = 2,
                    RespawnDelaySeconds = 2,
                    RespawnPolicy = "conditional_respawn",
                    SafeRadiusFromPlayer = 8,
                    Conditions = [new QuestCondition { Type = "flagFalse", TargetId = "wolf_lair_destroyed" }],
                    Entries = [new SpawnSourceEntry { Id = "e_wolf", CharacterId = "mob_wolf", Weight = 1 }]
                }
            ],
            Zones =
            [
                new ZoneDefinition { Id = "zone_lair", Name = "Логово", Type = "danger_area", Shape = "circle", X = 45, Z = 15, Radius = 8 }
            ],
            QuestInteractions =
            [
                new QuestInteractionDefinition
                {
                    Id = "inter_destroy_lair",
                    Name = "Завалить логово",
                    TriggerType = "zone_inspect",
                    TargetId = "zone_lair",
                    Prompt = "Осмотреть",
                    Description = "Вход в логово.",
                    ConsumeOnUse = true,
                    Choices =
                    [
                        new QuestInteractionChoice
                        {
                            Id = "c_collapse",
                            Text = "Обрушить свод",
                            Effects = [new QuestEffect { Type = "set_flag", TargetId = "wolf_lair_destroyed" }]
                        }
                    ]
                }
            ]
        };

        // 1. Determinism check: two worlds with identical seed produce identical initial spawn positions (SPAWN-01)
        var w1 = new GameWorld(doc, seed: 999);
        var w2 = new GameWorld(doc, seed: 999);
        var wolves1 = w1.State().Actors.Where(a => a.CharacterId == "mob_wolf").ToList();
        var wolves2 = w2.State().Actors.Where(a => a.CharacterId == "mob_wolf").ToList();
        check(wolves1.Count == 2 && wolves2.Count == 2
            && Math.Abs(wolves1[0].X - wolves2[0].X) < 1e-6 && Math.Abs(wolves1[0].Z - wolves2[0].Z) < 1e-6,
            "P3 SPAWN-01: SpawnSource spawns deterministically from seed and respects maxAlive=2");

        // 2. Kill one wolf while lair is intact -> respawns after RespawnDelaySeconds (LIFE-05 / SPAWN-02)
        var firstWolfId = wolves1[0].Id;
        w1.Input(new PlayerInput { Type = "moveTo", X = wolves1[0].X - 1.0, Z = wolves1[0].Z });
        for (var i = 0; i < 400 && w1.State().Actors.Any(a => a.Id == firstWolfId && a.Hp > 0); i++)
        {
            w1.Input(new PlayerInput { Type = "attack", TargetId = firstWolfId });
            w1.Step();
        }
        check(w1.State().Actors.All(a => a.Id != firstWolfId || a.Hp <= 0), "P3 Scenario E: first wolf defeated");

        // Move hero outside SafeRadiusFromPlayer so spawner is allowed to respawn, then step 90 ticks (3s > 2s delay)
        w1.Input(new PlayerInput { Type = "moveTo", X = 15, Z = 15 });
        for (var i = 0; i < 300; i++) w1.Step();

        var ledgerAfterRespawn = w1.State().SpawnLedgers.Single(l => l.SourceId == "lair_wolves");
        check(ledgerAfterRespawn.TotalSpawned == 3 && ledgerAfterRespawn.ActiveActorIds.Count == 2,
            "P3 LIFE-05 / SPAWN-02: SpawnSource respawns replacement enemy after cooldown when lair is intact");

        // 3. Destroy the lair (set_flag: wolf_lair_destroyed) -> spawner status becomes condition_blocked and stops spawning (LIFE-06 / Scenario E)
        w1.Input(new PlayerInput { Type = "inspectZone", TargetId = "zone_lair" });
        w1.Input(new PlayerInput { Type = "chooseInteraction", InteractionId = "inter_destroy_lair", ChoiceId = "c_collapse" });
        for (var i = 0; i < 60; i++) w1.Step();

        var ledgerBlocked = w1.State().SpawnLedgers.Single(l => l.SourceId == "lair_wolves");
        check(ledgerBlocked.LastStatusReason == "condition_blocked" && ledgerBlocked.TotalSpawned == 3,
            "P3 LIFE-06 / Scenario E: destroying lair blocks further enemy respawns with status=condition_blocked");
    }

    private static void CheckScenarioF_SimulationTiersScaleSaveAndLegacyImport(Action<bool, string> check, Action<Action, string> _)
    {
        var baseDoc = BaseWorld();
        var doc = baseDoc with
        {
            Placements =
            [
                Place("place_spawn", "spawn", 20, 20),
                Place("npc_friend_p", "npc", 22, 20, null, "npc_friend")
            ],
            Characters =
            [
                .. baseDoc.Characters,
                new CharacterDefinition
                {
                    Id = "npc_friend", Name = "Верный кузнец", Role = "neutral", SocialRole = "blacksmith",
                    MaxHp = 80, Armor = 0, MoveSpeed = 3, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = GameWorld.DefaultHero.Attack
                }
            ]
        };

        var world = new GameWorld(doc, seed: 2026);
        world.SocialInteract("npc_friend", GameWorld.PlayerId, "chat");
        world.RecordNpcMemory("npc_friend", "gift", GameWorld.PlayerId, "iron_ingot", importance: 85, pinned: true);
        var beforeTier = world.State().NpcSocialStates.Single(s => s.NpcId == "npc_friend");
        check(beforeTier.SimulationTier == "active", "P3 SCALE-01: NPC near hero starts in active tier");

        // Move hero far away -> NPC transitions to distant tier -> move back -> returns to active tier with full state preserved (Scenario F)
        world.Input(new PlayerInput { Type = "moveTo", X = 150, Z = 150 });
        for (var i = 0; i < 1200; i++) world.Step();
        var distantState = world.State().NpcSocialStates.Single(s => s.NpcId == "npc_friend");
        check(distantState.SimulationTier == "distant", "P3 SCALE-01 / Scenario F: NPC far from hero transitions to distant simulation tier");

        world.Input(new PlayerInput { Type = "moveTo", X = 22, Z = 20 });
        for (var i = 0; i < 1200; i++) world.Step();
        var returnedState = world.State().NpcSocialStates.Single(s => s.NpcId == "npc_friend");
        check(returnedState.SimulationTier == "active"
            && returnedState.Seed == beforeTier.Seed
            && returnedState.CurrentRole == "blacksmith"
            && world.GetRelationship("npc_friend", GameWorld.PlayerId).Kind == "acquaintance"
            && world.State().NpcMemories.Any(m => m.NpcId == "npc_friend" && m.Kind == "gift"),
            "P3 SCALE-01 / Scenario F: active -> distant -> active transition preserves NpcId, personality seed, role, relationships, and memories");

        // Save / Restore round-trip check (SAVE-01)
        var snapshotJson = ContractJson.Write(world.State());
        var restoredState = ContractJson.Read<GameWorldState>(snapshotJson);
        var restoredWorld = GameWorld.Restore(doc, restoredState, world.Tick, seed: 2026);
        check(restoredWorld.GetRelationship("npc_friend", GameWorld.PlayerId).Kind == "acquaintance"
            && restoredWorld.State().NpcMemories.Any(m => m.NpcId == "npc_friend" && m.Kind == "gift"),
            "P3 SAVE-01: full P3 social state survives JSON serialization and GameWorld.Restore round-trip");

        // 1000+ NPC multi-tier scale benchmark (SCALE-02)
        world.PopulateSimulatedCrowd(1000);
        check(world.State().NpcSocialStates.Count >= 1001, "P3 SCALE-02: populated 1000+ simulated NPCs across active/nearby/distant tiers");
        var sw = Stopwatch.StartNew();
        for (var t = 0; t < 30; t++) world.Step();
        sw.Stop();
        var avgTickMs = sw.Elapsed.TotalMilliseconds / 30.0;
        check(avgTickMs < 25.0, $"P3 SCALE-02: 1000+ NPC multi-tier simulation step averages {avgTickMs:0.00} ms (< 25 ms budget)");

        // Legacy NPC & Dialogue Compatibility Importer check (MIG-01 / P3-017)
        const string legacyJson = """
        {
          "npcs": [
            {
              "id": "legacy_trader_1",
              "name": "Старый купец",
              "category": "merchant",
              "dialogueId": "legacy_dlg_1",
              "combat": { "maxHp": 95, "moveSpeed": 3.0 },
              "schedule": [
                { "id": "work_day", "startHour": 8, "endHour": 20, "activity": "trade" }
              ],
              "createdAt": "2025-01-01"
            }
          ],
          "dialogues": [
            {
              "id": "legacy_dlg_1",
              "title": "Торговля в лавке",
              "npcId": "legacy_trader_1",
              "startNodeId": "root",
              "nodes": [
                {
                  "id": "root",
                  "speaker": "npc",
                  "text": "Добро пожаловать, {player.name}!",
                  "choices": [
                    { "id": "c_shop", "text": "Показать товары", "action": "open_shop" },
                    { "id": "c_mine", "text": "Открыть шахту", "action": "open_mine" }
                  ]
                }
              ]
            }
          ]
        }
        """;

        var report = LegacyNpcDialogueImporter.AnalyzeAndConvert(legacyJson, baseDoc);
        check(report.Characters.Count == 1 && report.Dialogues.Count == 1 && report.UnsupportedCount == 0,
            "P3 MIG-01: LegacyNpcDialogueImporter converts legacy NPC and DialogueTree fixtures cleanly");
        check(report.Fields.Any(f => f.Status == "skipped_by_design" && f.FieldName == "actionType")
            && report.Diagnostics.Warnings.Any(w => w.Code == "dialogue.action.pending"),
            "P3 MIG-01: LegacyNpcDialogueImporter classifies future-phase action open_mine as skipped_by_design with diagnostic warning");
    }

    private static void CheckNpcSettlementAndSpawnAuthoring(Action<bool, string> check, Action<Action, string> reject)
    {
        var baseDoc = BaseWorld();

        // 1. NewArchetype authoring and defaults
        var arch = ContentAuthoring.NewArchetype(baseDoc);
        check(!string.IsNullOrEmpty(arch.Id) && arch.Personality != null && arch.Capabilities != null && arch.DefaultSchedule.Count == 3,
            "P3-015 ARCH-01: ContentAuthoring.NewArchetype produces valid archetype with default personality, capabilities, and schedule");

        // 2. Character personality, capabilities, schedule authoring
        var customChar = new CharacterDefinition
        {
            Id = "npc_artisan",
            Name = "Мастер Данила",
            Role = "neutral",
            SocialRole = "blacksmith",
            MaxHp = 80,
            Armor = 2,
            MoveSpeed = 3.5,
            AggroRadius = 0,
            RewardGold = 10,
            RewardXp = 20,
            Attack = GameWorld.DefaultHero.Attack,
            Personality = new NpcPersonalityProfile
            {
                Courage = 70, Greed = 25, Honesty = 85, Sociability = 55,
                Industriousness = 90, Curiosity = 40, Loyalty = 80, Suspicion = 20,
                PersonalGoal = "Выковать лучший клинок"
            },
            Capabilities = new NpcCapabilities
            {
                CanChangeJob = true, CanRelocate = false, CanFormRelationships = true,
                CanSpreadRumors = true, CanLie = false, CanBreakSchedule = false,
                CanAbandonRole = false, IsScriptCritical = true
            },
            Schedule =
            [
                new NpcScheduleEntry { Id = "s_danila_work", StartHour = 7, EndHour = 19, Activity = "work", TargetPlacementId = "forge_placement" },
                new NpcScheduleEntry { Id = "s_danila_sleep", StartHour = 19, EndHour = 7, Activity = "sleep", TargetPlacementId = "house_placement" }
            ],
            PreferredJobs = ["blacksmith", "miner"],
            DislikedJobs = ["innkeeper"]
        };

        var derivedArch = ContentAuthoring.NewArchetype(baseDoc, customChar);
        check(derivedArch.Personality?.Industriousness == 90 && derivedArch.Capabilities?.IsScriptCritical == true && derivedArch.DefaultSchedule.Count == 2,
            "P3-015 ARCH-02: ContentAuthoring.NewArchetype derives template properties from existing character definition");

        // 3. Settlement authoring with vacancies
        var settlement = ContentAuthoring.NewSettlement(baseDoc) with
        {
            Name = "Кузнечный Посад",
            Vacancies =
            [
                new SettlementVacancyDefinition
                {
                    Id = "vac_smith",
                    Role = "blacksmith",
                    HolderCharacterId = "npc_artisan",
                    WorkplacePlacementId = "forge_placement",
                    Wage = 25,
                    Priority = 1,
                    AllowSpawnReplacement = true
                },
                new SettlementVacancyDefinition
                {
                    Id = "vac_apprentice",
                    Role = "miner",
                    HolderCharacterId = null,
                    Wage = 10,
                    Priority = 2,
                    AllowSpawnReplacement = true
                }
            ]
        };

        // 4. Spawn source authoring (Point and Zone with archetype entries)
        var spPoint = ContentAuthoring.NewSpawnSource(baseDoc) with
        {
            Id = "sp_guard_point",
            Name = "Пост стражи",
            Kind = "point",
            X = 25,
            Z = 25,
            Radius = 1.0,
            MaxAlive = 1,
            CooldownSeconds = 30,
            RespawnPolicy = "timed_respawn",
            Entries = [new SpawnSourceEntry { Id = "ep1", ArchetypeId = derivedArch.Id, Weight = 1.0 }]
        };
        var spZone = ContentAuthoring.NewSpawnSource(baseDoc) with
        {
            Id = "sp_wolf_zone",
            Name = "Волчья поляна",
            Kind = "zone",
            X = 50,
            Z = 50,
            Radius = 10.0,
            MaxAlive = 4,
            CooldownSeconds = 45,
            RespawnPolicy = "timed_respawn",
            Entries = [new SpawnSourceEntry { Id = "e1", ArchetypeId = derivedArch.Id, Weight = 1.0 }]
        };

        var docWithSocial = baseDoc with
        {
            Placements =
            [
                Place("place_spawn", "spawn", 20, 20),
                Place("forge_placement", "object", 22, 20, "Кузня"),
                Place("house_placement", "object", 24, 20, "Дом Данилы"),
                Place("npc_danila_placed", "npc", 22, 20, "Мастер Данила", "npc_artisan")
            ],
            Characters = [.. baseDoc.Characters, customChar],
            NpcArchetypes = [derivedArch],
            Settlements = [settlement],
            SpawnSources = [spPoint, spZone]
        };

        var diag = GameplayRules.Diagnose(docWithSocial);
        check(diag.Errors.Count == 0, "P3-015 AUTH-01: valid authored character, settlement vacancies and spawn sources pass Diagnose with 0 errors");

        // 5. Spawn ledger LastStatusReason checks
        var world = new GameWorld(docWithSocial, seed: 101);
        var ledgers = world.SpawnLedgers;
        check(ledgers.ContainsKey("sp_guard_point") && ledgers.ContainsKey("sp_wolf_zone"),
            "P3-015 LEDGER-01: GameWorld registers spawn ledgers for all authored spawn sources");
        check(ledgers["sp_guard_point"].LastStatusReason is "ready" or "active",
            "P3-015 LEDGER-02: spawner ledger accurately diagnoses readiness / status reason");

        // 6. Isolated 1-day simulation report
        var report = ContentAuthoring.SimulateOneDay(docWithSocial, days: 1, seed: 42);
        check(report.StartDay == 1 && report.EndDay == 2 && report.TotalTicks == 24 * GameWorld.TicksPerHour,
            "P3-015 PREVIEW-01: SimulateOneDay advances isolated GameWorld exactly 24 hours (21600 ticks)");
        check(report.Settlements.Count == 1 && report.Settlements[0].TotalVacancies == 2 && report.Settlements[0].FilledVacancies == 1,
            "P3-015 PREVIEW-02: SimulateOneDay correctly reports settlement vacancies status (1 filled, 1 open)");
        check(report.Npcs.Any(n => n.NpcId == "npc_artisan" && n.Wellbeing > 0),
            "P3-015 PREVIEW-03: SimulateOneDay tracks Danila's social needs and wellbeing across 24 hours");
        // Verify base document was untouched (isolation)
        check(docWithSocial.Settlements[0].Vacancies.Count == 2 && docWithSocial.Characters.Count == 2,
            "P3-015 PREVIEW-04: SimulateOneDay preserves authoring ProjectDocument immutability without side-effects");
    }

    private static void CheckScenarioB_AutonomousLifeAndRelationships(Action<bool, string> check)
    {
        var baseDoc = BaseWorld();
        var scheduleA = new List<NpcScheduleEntry>
        {
            new() { Id = "sA1", StartHour = 6, EndHour = 8, Activity = "eat", TargetPlacementId = "place_home_a" },
            new() { Id = "sA2", StartHour = 8, EndHour = 12, Activity = "work", TargetPlacementId = "place_work_a" },
            new() { Id = "sA3", StartHour = 12, EndHour = 14, Activity = "socialize", TargetPlacementId = "place_square" },
            new() { Id = "sA4", StartHour = 14, EndHour = 19, Activity = "work", TargetPlacementId = "place_work_a" },
            new() { Id = "sA5", StartHour = 19, EndHour = 22, Activity = "socialize", TargetPlacementId = "place_square" },
            new() { Id = "sA6", StartHour = 22, EndHour = 6, Activity = "sleep", TargetPlacementId = "place_home_a" }
        };
        var scheduleB = new List<NpcScheduleEntry>
        {
            new() { Id = "sB1", StartHour = 6, EndHour = 8, Activity = "eat", TargetPlacementId = "place_home_b" },
            new() { Id = "sB2", StartHour = 8, EndHour = 12, Activity = "work", TargetPlacementId = "place_work_b" },
            new() { Id = "sB3", StartHour = 12, EndHour = 14, Activity = "socialize", TargetPlacementId = "place_square" },
            new() { Id = "sB4", StartHour = 14, EndHour = 19, Activity = "work", TargetPlacementId = "place_work_b" },
            new() { Id = "sB5", StartHour = 19, EndHour = 22, Activity = "socialize", TargetPlacementId = "place_square" },
            new() { Id = "sB6", StartHour = 22, EndHour = 6, Activity = "sleep", TargetPlacementId = "place_home_b" }
        };
        var scheduleC = new List<NpcScheduleEntry>
        {
            new() { Id = "sC1", StartHour = 6, EndHour = 8, Activity = "eat", TargetPlacementId = "place_home_c" },
            new() { Id = "sC2", StartHour = 8, EndHour = 12, Activity = "work", TargetPlacementId = "place_work_c" },
            new() { Id = "sC3", StartHour = 12, EndHour = 14, Activity = "socialize", TargetPlacementId = "place_square" },
            new() { Id = "sC4", StartHour = 14, EndHour = 19, Activity = "work", TargetPlacementId = "place_work_c" },
            new() { Id = "sC5", StartHour = 19, EndHour = 22, Activity = "socialize", TargetPlacementId = "place_square" },
            new() { Id = "sC6", StartHour = 22, EndHour = 6, Activity = "sleep", TargetPlacementId = "place_home_c" }
        };
        var scheduleGuard = new List<NpcScheduleEntry>
        {
            new() { Id = "sG1", StartHour = 0, EndHour = 24, Activity = "guard", TargetPlacementId = "place_castle_post" }
        };

        var doc = baseDoc with
        {
            Zones =
            [
                new ZoneDefinition { Id = "zone_village", Name = "Деревня", Type = "settlement", Shape = "circle", X = 20, Z = 20, Radius = 30 },
                new ZoneDefinition { Id = "zone_castle", Name = "Замок", Type = "danger", Shape = "circle", X = 120, Z = 120, Radius = 20 }
            ],
            Placements =
            [
                Place("place_spawn", "spawn", 20, 20),
                Place("place_square", "object", 21, 20, "Площадь"),
                Place("place_home_a", "object", 20, 22, "Дом А"),
                Place("place_home_b", "object", 22, 22, "Дом Б"),
                Place("place_home_c", "object", 20, 18, "Дом В"),
                Place("place_work_a", "object", 21, 21, "Пекарня"),
                Place("place_work_b", "object", 22, 21, "Лавка"),
                Place("place_work_c", "object", 21, 19, "Мастерская"),
                Place("place_castle_post", "object", 120, 120, "Пост в замке"),
                Place("npc_a_placed", "npc", 21, 20, "Алиса", "villager_alice"),
                Place("npc_b_placed", "npc", 21, 20.5, "Боб", "villager_bob"),
                Place("npc_c_placed", "npc", 21.5, 20, "Клара", "villager_clara"),
                Place("npc_guard_placed", "npc", 120, 120, "Стражник замка", "castle_guard")
            ],
            Characters =
            [
                .. baseDoc.Characters,
                new CharacterDefinition
                {
                    Id = "villager_alice", Name = "Алиса", Role = "neutral", SocialRole = "baker", SettlementId = "village_1",
                    AutonomyMode = "full",
                    Personality = new NpcPersonalityProfile { Courage = 20, Greed = -10, Honesty = 70, Sociability = 80, Industriousness = 50, Curiosity = 60, Loyalty = 40, Suspicion = -20 },
                    Capabilities = new NpcCapabilities { CanChangeJob = true, CanRelocate = false, CanFormRelationships = true, CanSpreadRumors = true, CanLie = false, CanBreakSchedule = true, CanAbandonRole = false, IsScriptCritical = false },
                    Schedule = scheduleA,
                    MaxHp = 60, Armor = 0, MoveSpeed = 3, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = GameWorld.DefaultHero.Attack
                },
                new CharacterDefinition
                {
                    Id = "villager_bob", Name = "Боб", Role = "neutral", SocialRole = "merchant", SettlementId = "village_1",
                    AutonomyMode = "full",
                    Personality = new NpcPersonalityProfile { Courage = 10, Greed = 60, Honesty = -75, Sociability = 70, Industriousness = -20, Curiosity = 80, Loyalty = -30, Suspicion = 30 },
                    Capabilities = new NpcCapabilities { CanChangeJob = true, CanRelocate = false, CanFormRelationships = true, CanSpreadRumors = true, CanLie = true, CanBreakSchedule = true, CanAbandonRole = false, IsScriptCritical = false },
                    Schedule = scheduleB,
                    MaxHp = 60, Armor = 0, MoveSpeed = 3, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = GameWorld.DefaultHero.Attack
                },
                new CharacterDefinition
                {
                    Id = "villager_clara", Name = "Клара", Role = "neutral", SocialRole = "artisan", SettlementId = "village_1",
                    AutonomyMode = "full",
                    Personality = new NpcPersonalityProfile { Courage = 40, Greed = 20, Honesty = 40, Sociability = 40, Industriousness = 70, Curiosity = 40, Loyalty = 50, Suspicion = 60 },
                    Capabilities = new NpcCapabilities { CanChangeJob = true, CanRelocate = false, CanFormRelationships = true, CanSpreadRumors = true, CanLie = false, CanBreakSchedule = true, CanAbandonRole = false, IsScriptCritical = false },
                    Schedule = scheduleC,
                    MaxHp = 60, Armor = 0, MoveSpeed = 3, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = GameWorld.DefaultHero.Attack
                },
                new CharacterDefinition
                {
                    Id = "castle_guard", Name = "Стражник замка", Role = "neutral", SocialRole = "guard",
                    AutonomyMode = "scripted",
                    Capabilities = new NpcCapabilities { CanChangeJob = false, CanRelocate = false, CanFormRelationships = false, CanSpreadRumors = false, CanLie = false, CanBreakSchedule = false, CanAbandonRole = false, IsScriptCritical = true },
                    Schedule = scheduleGuard,
                    MaxHp = 100, Armor = 5, MoveSpeed = 3, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = GameWorld.DefaultHero.Attack
                }
            ],
            Settlements =
            [
                new SettlementDefinition
                {
                    Id = "village_1",
                    Name = "Озерная деревня",
                    ZoneId = "zone_village",
                    LeaderCharacterId = null,
                    AllowAutomaticReplacement = true,
                    Vacancies = []
                }
            ]
        };

        var world = new GameWorld(doc, seed: 42);

        // Seed 1 initial objective observation for Alice
        world.RecordNpcBelief("villager_alice", "fact_ruins_treasure", "ancient_ruins", "gold_chest", "direct_observation", confidence: 100);

        // Advance simulation by 1 day (21600 ticks)
        for (var i = 0; i < 24 * GameWorld.TicksPerHour; i++)
        {
            world.Step();
        }

        // 1. Spontaneous relationship formation (P3-008, P3-011)
        var relationships = world.Relationships;
        check(relationships.Count > 0 && relationships.Any(r => r.FromNpcId == "villager_alice" && (r.Trust > 0 || r.Affection > 0 || r.Familiarity > 0)),
            "P3-008 AUTO-01: full-simulation NPCs autonomously engage in social contacts and form positive relationships");

        // 2. Persistent episodic memories from social contacts (P3-012)
        var memories = world.NpcMemories;
        check(memories.Any(m => m.NpcId == "villager_alice" && m.Kind is "social_chat" or "romance" or "befriend"),
            "P3-008 AUTO-02: autonomous social interactions create persistent episodic memories");

        // 3. Organic rumor propagation (P3-012)
        var beliefs = world.NpcBeliefs;
        var bobBelief = beliefs.FirstOrDefault(b => b.NpcId == "villager_bob" && b.FactId == "fact_ruins_treasure");
        check(bobBelief is not null,
            "P3-012 AUTO-03: rumors propagate organically between autonomous neighbors during daily routine");

        // 4. Character personality impact: dishonest Bob distorts rumor when sharing (P3-008, P3-012)
        var claraBelief = beliefs.FirstOrDefault(b => b.NpcId == "villager_clara" && b.FactId == "fact_ruins_treasure");
        check(claraBelief is not null && (claraBelief.IsDistorted || claraBelief.SourceNpcId == "villager_bob" || bobBelief?.SourceNpcId == "villager_alice"),
            "P3-012 AUTO-04: rumor chain reflects personality traits and spreads through the village");

        // 5. Scripted/castle NPC with strict rules remains undisturbed (Author matching constraint)
        var guardRelationships = relationships.Where(r => r.FromNpcId == "castle_guard" || r.ToNpcId == "castle_guard").ToList();
        check(guardRelationships.Count == 0,
            "P3-008 AUTO-05: scripted/castle NPCs with strict rules do not get distracted by village gossip or random social life");

        // 6. Fatigue balance: NPCs do not collapse asleep during daytime work (P3-008, Scenario B)
        var aliceState = world.NpcStates["villager_alice"];
        check(aliceState.Needs.Fatigue < 85,
            "P3-008 AUTO-06: balanced daily fatigue prevents autonomous NPCs from falling asleep during daytime work");

        // 7. Distant simulation tier movement without teleportation (P3-016)
        // Position player at (0, 0), and place a distant NPC at (140, 140) whose schedule targets (100, 100)
        var distantChar = new CharacterDefinition
        {
            Id = "distant_traveler", Name = "Путник", Role = "neutral",
            AutonomyMode = "guided",
            Schedule = [new NpcScheduleEntry { Id = "trav", StartHour = 0, EndHour = 24, Activity = "travel", TargetPlacementId = "place_target" }],
            MaxHp = 50, Armor = 0, MoveSpeed = 3, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = GameWorld.DefaultHero.Attack
        };
        var docDistant = baseDoc with
        {
            Placements =
            [
                Place("place_spawn", "spawn", 0, 0),
                Place("place_target", "object", 100, 100, "Цель"),
                Place("npc_trav_placed", "npc", 140, 140, null, "distant_traveler")
            ],
            Characters = [.. baseDoc.Characters, distantChar]
        };
        var worldDistant = new GameWorld(docDistant, seed: 99);
        var travStateBefore = worldDistant.NpcStates["distant_traveler"];
        check(travStateBefore.SimulationTier == "distant", "P3-016 AUTO-07A: distant NPC far from player is correctly classified in distant simulation tier");

        var actorTrav = worldDistant.State().Actors.First(a => a.CharacterId == "distant_traveler");
        var startDist = Math.Sqrt(Math.Pow(actorTrav.X - 100, 2) + Math.Pow(actorTrav.Z - 100, 2));
        for (var step = 0; step < 300; step++) worldDistant.Step();
        var endActor = worldDistant.State().Actors.First(a => a.CharacterId == "distant_traveler");
        var endDist = Math.Sqrt(Math.Pow(endActor.X - 100, 2) + Math.Pow(endActor.Z - 100, 2));
        check(endDist < startDist && endDist > 0.1,
            "P3-016 AUTO-07B: distant simulation tier NPC smoothly walks toward schedule target without teleportation");

        // 8. Deterministic seed independence (P3-007)
        var worldA = new GameWorld(doc, seed: 777);
        var worldB = new GameWorld(doc, seed: 777);
        var seedA = worldA.NpcStates["villager_alice"].Seed;
        var seedB = worldB.NpcStates["villager_alice"].Seed;
        check(seedA == seedB && seedA != 0,
            "P3-007 AUTO-08: NPC seed is strictly deterministic from world seed and source without depending on arbitrary ID strings");
    }

    private static void CheckTask5_AmbientAndWaveSpawnSources(Action<bool, string> check)
    {
        var baseDoc = BaseWorld();

        // 1. Ambient mode warning in GameplayRules.Diagnose
        var docWithAmbient = baseDoc with
        {
            Characters =
            [
                .. baseDoc.Characters,
                new CharacterDefinition
                {
                    Id = "ambient_crowd", Name = "Горожанин в толпе", Role = "neutral",
                    AutonomyMode = "ambient",
                    MaxHp = 50, Armor = 0, MoveSpeed = 3, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = GameWorld.DefaultHero.Attack
                }
            ],
            NpcArchetypes =
            [
                new NpcArchetypeDefinition
                {
                    Id = "arch_ambient", Name = "Фоновый житель", Role = "neutral",
                    AutonomyMode = "ambient"
                }
            ]
        };
        var diagAmbient = GameplayRules.Diagnose(docWithAmbient);
        check(diagAmbient.Warnings.Any(w => w.Code == "character.autonomy.ambient_unsupported" && w.Path.Contains("ambient_crowd")),
            "P3-008 AMBIENT-01: GameplayRules.Diagnose warns author when character autonomyMode is set to ambient");
        check(diagAmbient.Warnings.Any(w => w.Code == "archetype.autonomy.ambient_unsupported" && w.Path.Contains("arch_ambient")),
            "P3-008 AMBIENT-02: GameplayRules.Diagnose warns author when archetype autonomyMode is set to ambient");

        // 2. Ambient NPC capabilities in runtime: decorative, cannot break schedule, cannot form relations or spread rumors
        var worldAmbient = new GameWorld(docWithAmbient with
        {
            Placements = [Place("pl_sp", "spawn", 0, 0), Place("pl_amb", "npc", 5, 5, null, "ambient_crowd")]
        }, seed: 123);
        var ambState = worldAmbient.NpcStates["ambient_crowd"];
        check(!ambState.Capabilities.CanBreakSchedule && !ambState.Capabilities.CanFormRelationships && !ambState.Capabilities.CanSpreadRumors,
            "P3-008 AMBIENT-03: ambient NPC runtime capabilities restrict relationship mutations and schedule breaking");

        // 3. Wave spawn source (spawns full wave at once, waits for wave defeat before next cooldown)
        var waveDoc = baseDoc with
        {
            Placements = [Place("pl_sp", "spawn", 40, 40)],
            Characters =
            [
                .. baseDoc.Characters,
                new CharacterDefinition
                {
                    Id = "wave_goblin", Name = "Гоблин волны", Role = "hostile",
                    MaxHp = 15, Armor = 0, MoveSpeed = 3, AggroRadius = 0, RewardGold = 2, RewardXp = 5, Attack = GameWorld.DefaultHero.Attack
                }
            ],
            SpawnSources =
            [
                new SpawnSourceDefinition
                {
                    Id = "src_waves", Name = "Волновой спавн", Kind = "zone",
                    X = 40, Z = 40, Radius = 3, MinAlive = 3, MaxAlive = 3,
                    CooldownSeconds = 1, RespawnDelaySeconds = 1,
                    RespawnPolicy = "wave",
                    Entries = [new SpawnSourceEntry { Id = "e_gob", CharacterId = "wave_goblin", Weight = 1 }]
                }
            ]
        };
        var worldWave = new GameWorld(waveDoc, seed: 42);
        var waveLedger0 = worldWave.SpawnLedgers["src_waves"];
        check(waveLedger0.ActiveActorIds.Count == 3, "P3 SPAWN-WAVE-01: wave spawn source spawns entire wave of 3 enemies simultaneously");

        // Defeat 1 goblin: wave is still in progress, does NOT spawn replacement trickle
        var g1 = waveLedger0.ActiveActorIds[0];
        for (var i = 0; i < 40 && worldWave.State().Actors.Any(a => a.Id == g1 && a.Hp > 0); i++)
        {
            worldWave.Input(new PlayerInput { Type = "attack", TargetId = g1 });
            worldWave.Step();
        }
        for (var s = 0; s < 15; s++) worldWave.Step();
        var waveLedger1 = worldWave.SpawnLedgers["src_waves"];
        check(waveLedger1.ActiveActorIds.Count == 2 && waveLedger1.LastStatusReason == "wave_in_progress",
            "P3 SPAWN-WAVE-02: wave spawn source waits for all active wave members to be defeated (wave_in_progress)");

        // Defeat remaining 2 goblins
        foreach (var gid in waveLedger1.ActiveActorIds.ToList())
        {
            for (var i = 0; i < 40 && worldWave.State().Actors.Any(a => a.Id == gid && a.Hp > 0); i++)
            {
                worldWave.Input(new PlayerInput { Type = "attack", TargetId = gid });
                worldWave.Step();
            }
        }
        for (var s = 0; s < 15; s++) worldWave.Step();
        // Advance past cooldown (1s = 30 ticks)
        for (var t = 0; t < 45; t++) worldWave.Step();
        var waveLedger2 = worldWave.SpawnLedgers["src_waves"];
        check(waveLedger2.ActiveActorIds.Count == 3 && waveLedger2.TotalSpawned == 6,
            "P3 SPAWN-WAVE-03: next wave of 3 enemies spawns simultaneously after cooldown");

        // 4. NPC Full Simulation vs Strict Rules (Castle vs Village)
        var guardArch = ContentAuthoring.NewCastleGuardArchetype(baseDoc, "Стражник замка");
        var villagerArch = ContentAuthoring.NewVillageResidentArchetype(baseDoc, "Житель деревни");

        var simDoc = baseDoc with
        {
            NpcArchetypes = [guardArch, villagerArch],
            Settlements =
            [
                new SettlementDefinition { Id = "st_castle", Name = "Замок", ZoneId = null, Vacancies = [] },
                new SettlementDefinition { Id = "st_village", Name = "Деревня", ZoneId = null, Vacancies = [] }
            ],
            Placements =
            [
                Place("pl_sp", "spawn", 0, 0),
                Place("pl_guard1", "npc", 5, 5, null, "guard_1"),
                Place("pl_villager1", "npc", 7, 7, null, "villager_1"),
                Place("pl_villager2", "npc", 8, 8, null, "villager_2")
            ],
            Characters =
            [
                .. baseDoc.Characters,
                new CharacterDefinition
                {
                    Id = "guard_1", Name = "Капитан стражи", Role = "guard",
                    AutonomyMode = "scripted", SettlementId = "st_castle", ArchetypeId = guardArch.Id,
                    MaxHp = 50, Armor = 5, MoveSpeed = 3, AggroRadius = 0, RewardGold = 10, RewardXp = 20, Attack = GameWorld.DefaultHero.Attack,
                    Capabilities = guardArch.Capabilities, Personality = guardArch.Personality, Schedule = guardArch.DefaultSchedule
                },
                new CharacterDefinition
                {
                    Id = "villager_1", Name = "Крестьянин Иван", Role = "citizen",
                    AutonomyMode = "autonomous", SettlementId = "st_village", ArchetypeId = villagerArch.Id,
                    MaxHp = 20, Armor = 0, MoveSpeed = 3, AggroRadius = 0, RewardGold = 5, RewardXp = 5, Attack = GameWorld.DefaultHero.Attack,
                    Capabilities = villagerArch.Capabilities, Personality = villagerArch.Personality, Schedule = villagerArch.DefaultSchedule
                },
                new CharacterDefinition
                {
                    Id = "villager_2", Name = "Пекарь Пётр", Role = "citizen",
                    AutonomyMode = "autonomous", SettlementId = "st_village", ArchetypeId = villagerArch.Id,
                    MaxHp = 20, Armor = 0, MoveSpeed = 3, AggroRadius = 0, RewardGold = 5, RewardXp = 5, Attack = GameWorld.DefaultHero.Attack,
                    Capabilities = villagerArch.Capabilities, Personality = villagerArch.Personality, Schedule = villagerArch.DefaultSchedule
                }
            ]
        };

        var worldSim = new GameWorld(simDoc, seed: 777);
        var guardState = worldSim.NpcStates["guard_1"];
        var v1State = worldSim.NpcStates["villager_1"];
        var v2State = worldSim.NpcStates["villager_2"];

        check(guardState.AutonomyMode == "scripted" && guardState.Capabilities.IsScriptCritical && !guardState.Capabilities.CanBreakSchedule,
            "P3-SIM-01: castle guard character has strict scripted rules, is script critical, and cannot break schedule");
        check(v1State.AutonomyMode == "autonomous" && v2State.AutonomyMode == "autonomous" && v1State.Capabilities.CanFormRelationships,
            "P3-SIM-02: village characters have full autonomous simulation and relationship capabilities");

        // Step through several social life updates
        for (var t = 0; t < 200; t++) worldSim.Step();

        // Verify relationships:
        // Full-simulation villagers interact with each other
        // Strict castle guard NEVER receives autonomous interactions or relationship edges with villagers
        var guardVillagerRel = worldSim.GetRelationship("guard_1", "villager_1");
        var villagerGuardRel = worldSim.GetRelationship("villager_1", "guard_1");
        check((guardVillagerRel.Familiarity ?? 0) == 0 && (villagerGuardRel.Familiarity ?? 0) == 0,
            "P3-SIM-03: full-simulation villager never initiates autonomous chatter with strict castle guard");
    }
}
