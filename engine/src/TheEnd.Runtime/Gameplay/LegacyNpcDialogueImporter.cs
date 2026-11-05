using System.Text.Json;
using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// P3-017 Non-destructive compatibility adapter and report generator for legacy TS NPC and Dialogue JSON
/// (apps/frontend/src/types/npc.ts and apps/frontend/src/types/dialogue.ts).
/// Per owner rule Р16, legacy content is never auto-seeded into clean worlds and legacy files are never deleted;
/// this adapter runs only on explicit import request or fixture verification.
/// </summary>
public static class LegacyNpcDialogueImporter
{
    public sealed record FieldClassification(string EntityKind, string EntityId, string FieldName, string Status, string Reason);

    public sealed record EntityImportRecord(string EntityKind, string EntityId, string Status, string Message);

    public sealed record LegacyNpcDialogueReport(
        List<CharacterDefinition> Characters,
        List<NpcArchetypeDefinition> Archetypes,
        List<DialogueDefinition> Dialogues,
        List<SettlementDefinition> Settlements,
        List<SpawnSourceDefinition> SpawnSources,
        List<EntityImportRecord> Entities,
        List<FieldClassification> Fields,
        GameplayDiagnostics Diagnostics)
    {
        public int ImportedCount => Entities.Count(e => e.Status is "imported" or "converted");
        public int SkippedCount => Entities.Count(e => e.Status == "skipped_by_design");
        public int UnsupportedCount => Entities.Count(e => e.Status == "unsupported_error");
        public int MissingReferenceCount => Entities.Count(e => e.Status == "missing_reference") + Diagnostics.Errors.Count;
    }

    public static LegacyNpcDialogueReport AnalyzeAndConvert(string legacyJson, ProjectDocument? baseProject = null)
    {
        using var doc = JsonDocument.Parse(legacyJson);
        var root = doc.RootElement;

        var characters = new List<CharacterDefinition>();
        var archetypes = new List<NpcArchetypeDefinition>();
        var dialogues = new List<DialogueDefinition>();
        var settlements = new List<SettlementDefinition>();
        var spawnSources = new List<SpawnSourceDefinition>();
        var entities = new List<EntityImportRecord>();
        var fields = new List<FieldClassification>();

        void ClassifyField(string kind, string id, string field, string status, string reason) =>
            fields.Add(new(kind, id, field, status, reason));

        // 1. Legacy NpcDefinition[] ("npcs" or "characters")
        if ((root.TryGetProperty("npcs", out var npcsArr) || root.TryGetProperty("characters", out npcsArr)) && npcsArr.ValueKind == JsonValueKind.Array)
        {
            foreach (var n in npcsArr.EnumerateArray())
            {
                var rawId = GetStr(n, "id") ?? "";
                if (string.IsNullOrWhiteSpace(rawId))
                {
                    entities.Add(new("npc", "<empty>", "unsupported_error", "NPC без id не может быть импортирован."));
                    continue;
                }
                var id = SanitizeId(rawId);
                var name = GetStr(n, "name") ?? id;
                var category = GetStr(n, "category") ?? GetStr(n, "role") ?? "neutral";
                var role = MapCombatRole(category);
                var socialRole = MapSocialRole(category, GetStr(n, "socialRole") ?? GetStr(n, "profession"));

                foreach (var prop in n.EnumerateObject())
                {
                    switch (prop.Name)
                    {
                        case "id" or "name" or "dialogueIds" or "settlementId":
                            ClassifyField("npc", id, prop.Name, "imported", "Прямое соответствие схеме v1.");
                            break;
                        case "category" or "role" or "profession" or "socialRole" or "combat" or "schedule" or "spawn" or "worldBehavior" or "personality" or "dialogueId":
                            ClassifyField("npc", id, prop.Name, "converted", "Преобразовано в контракт CharacterDefinition / SpawnSourceDefinition P3.");
                            break;
                        case "createdAt" or "updatedAt" or "authorNotes" or "legacySpriteUrl":
                            ClassifyField("npc", id, prop.Name, "skipped_by_design", "Служебное поле старой веб-админки (Р16).");
                            break;
                        default:
                            ClassifyField("npc", id, prop.Name, "skipped_by_design", $"Поле '{prop.Name}' зафиксировано в отчёте совместимости.");
                            break;
                    }
                }

                double maxHp = 60, armor = 0, moveSpeed = 3.2, aggroRadius = role == "hostile" ? 8 : 0;
                long rewardGold = 0, rewardXp = 0;
                if (n.TryGetProperty("combat", out var combatObj) && combatObj.ValueKind == JsonValueKind.Object)
                {
                    maxHp = GetNum(combatObj, "maxHp") ?? GetNum(combatObj, "hp") ?? maxHp;
                    armor = GetNum(combatObj, "armor") ?? armor;
                    moveSpeed = GetNum(combatObj, "moveSpeed") ?? moveSpeed;
                    aggroRadius = GetNum(combatObj, "aggroRadius") ?? aggroRadius;
                    rewardGold = (long)(GetNum(combatObj, "rewardGold") ?? 0);
                    rewardXp = (long)(GetNum(combatObj, "rewardXp") ?? 0);
                }

                var dlgIds = new List<string>();
                if (GetStr(n, "dialogueId") is { Length: > 0 } singleDlg)
                    dlgIds.Add(SanitizeId(singleDlg));
                if (n.TryGetProperty("dialogueIds", out var dArr) && dArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var el in dArr.EnumerateArray())
                        if (el.ValueKind == JsonValueKind.String && el.GetString() is { Length: > 0 } ds)
                            dlgIds.Add(SanitizeId(ds));
                }

                var schedule = new List<NpcScheduleEntry>();
                if (n.TryGetProperty("schedule", out var schedArr) && schedArr.ValueKind == JsonValueKind.Array)
                {
                    var sIdx = 1;
                    foreach (var sEl in schedArr.EnumerateArray())
                    {
                        var act = MapActivity(GetStr(sEl, "activity") ?? GetStr(sEl, "action") ?? "work");
                        var startH = (long)(GetNum(sEl, "startHour") ?? GetNum(sEl, "fromHour") ?? 8);
                        var endH = (long)(GetNum(sEl, "endHour") ?? GetNum(sEl, "toHour") ?? 18);
                        schedule.Add(new NpcScheduleEntry
                        {
                            Id = GetStr(sEl, "id") is { Length: > 0 } sid ? SanitizeId(sid) : $"sched_{sIdx++}",
                            StartHour = Math.Clamp(startH, 0, 23),
                            EndHour = Math.Clamp(endH, 0, 24),
                            Activity = act,
                            TargetPlacementId = GetStr(sEl, "targetPlacementId") is { Length: > 0 } tp ? SanitizeId(tp) : null,
                            TargetZoneId = GetStr(sEl, "targetZoneId") is { Length: > 0 } tz ? SanitizeId(tz) : null,
                            ShopOpen = sEl.TryGetProperty("shopOpen", out var so) && so.ValueKind is JsonValueKind.True or JsonValueKind.False
                                ? so.GetBoolean()
                                : act == "shop" ? true : act == "sleep" ? false : null
                        });
                    }
                }

                NpcPersonalityProfile? personality = null;
                if (n.TryGetProperty("personality", out var pObj) && pObj.ValueKind == JsonValueKind.Object)
                {
                    personality = new NpcPersonalityProfile
                    {
                        Courage = (long)(GetNum(pObj, "courage") ?? 0),
                        Greed = (long)(GetNum(pObj, "greed") ?? 0),
                        Honesty = (long)(GetNum(pObj, "honesty") ?? 0),
                        Sociability = (long)(GetNum(pObj, "sociability") ?? 0),
                        Industriousness = (long)(GetNum(pObj, "industriousness") ?? 0),
                        Curiosity = (long)(GetNum(pObj, "curiosity") ?? 0),
                        Loyalty = (long)(GetNum(pObj, "loyalty") ?? 0),
                        Suspicion = (long)(GetNum(pObj, "suspicion") ?? 0)
                    };
                }

                var mortalityPolicy = GetStr(n, "mortalityPolicy")
                    ?? (role == "hostile" ? "timed_respawn" : "permanent_death");
                var autonomyMode = GetStr(n, "autonomyMode")
                    ?? (category == "questGiver" ? "scripted" : role == "hostile" ? "scripted" : "guided");

                characters.Add(new CharacterDefinition
                {
                    Id = id,
                    Name = name,
                    Role = role,
                    SocialRole = socialRole,
                    SettlementId = GetStr(n, "settlementId") is { Length: > 0 } stId ? SanitizeId(stId) : null,
                    WorkplacePlacementId = GetStr(n, "workplacePlacementId") is { Length: > 0 } wpId ? SanitizeId(wpId) : null,
                    HomePlacementId = GetStr(n, "homePlacementId") is { Length: > 0 } hmId ? SanitizeId(hmId) : null,
                    AutonomyMode = autonomyMode,
                    MortalityPolicy = mortalityPolicy,
                    Personality = personality,
                    DialogueIds = dlgIds.Distinct(StringComparer.Ordinal).ToList(),
                    Schedule = schedule,
                    MaxHp = Math.Max(1, maxHp),
                    Armor = Math.Max(0, armor),
                    MoveSpeed = Math.Clamp(moveSpeed, 0.5, 20),
                    AggroRadius = Math.Clamp(aggroRadius, 0, 50),
                    RewardGold = Math.Max(0, rewardGold),
                    RewardXp = Math.Max(0, rewardXp),
                    Attack = new AttackProfile { Damage = 6, Range = 1.4, ArcDegrees = 90, WindupMs = 200, ActiveMs = 120, RecoveryMs = 300 }
                });

                // Extract embedded spawn/worldBehavior into SpawnSourceDefinition if present
                if ((n.TryGetProperty("spawn", out var spObj) || n.TryGetProperty("worldBehavior", out spObj)) && spObj.ValueKind == JsonValueKind.Object)
                {
                    var maxSimultaneous = (long)(GetNum(spObj, "maxSimultaneous") ?? GetNum(spObj, "maxAlive") ?? 1);
                    if (maxSimultaneous > 0 && (role == "hostile" || spObj.TryGetProperty("spawnPoints", out _)))
                    {
                        var spId = $"spawner_{id}";
                        spawnSources.Add(new SpawnSourceDefinition
                        {
                            Id = spId,
                            Name = $"Спавнер: {name}",
                            Kind = role == "hostile" ? "zone" : "point",
                            X = GetNum(spObj, "x") ?? 20,
                            Z = GetNum(spObj, "z") ?? GetNum(spObj, "y") ?? 20,
                            Radius = GetNum(spObj, "radius") ?? 5,
                            MinAlive = 0,
                            MaxAlive = maxSimultaneous,
                            CooldownSeconds = GetNum(spObj, "cooldownSeconds") ?? GetNum(spObj, "respawnTime") ?? 15,
                            RespawnPolicy = role == "hostile" ? "timed_respawn" : "spawn_replacement",
                            Entries = [new SpawnSourceEntry { Id = "entry_1", CharacterId = id, Weight = 1 }]
                        });
                    }
                }

                entities.Add(new("npc", id, "converted", $"NPC «{name}» успешно сконвертирован (роль: {role}/{socialRole})."));
            }
        }

        // 2. Legacy DialogueTree[] ("dialogues" or "dialogueTrees")
        if ((root.TryGetProperty("dialogues", out var dlgsArr) || root.TryGetProperty("dialogueTrees", out dlgsArr)) && dlgsArr.ValueKind == JsonValueKind.Array)
        {
            foreach (var d in dlgsArr.EnumerateArray())
            {
                var rawId = GetStr(d, "id") ?? "";
                if (string.IsNullOrWhiteSpace(rawId))
                {
                    entities.Add(new("dialogue", "<empty>", "unsupported_error", "Диалог без id не может быть импортирован."));
                    continue;
                }
                var id = SanitizeId(rawId);
                var name = GetStr(d, "title") ?? GetStr(d, "name") ?? id;
                var npcCharId = GetStr(d, "npcId") ?? GetStr(d, "npcCharacterId");
                var startNodeId = SanitizeId(GetStr(d, "startNodeId") ?? GetStr(d, "rootNodeId") ?? "start");

                foreach (var prop in d.EnumerateObject())
                {
                    switch (prop.Name)
                    {
                        case "id" or "startNodeId" or "nodes":
                            ClassifyField("dialogue", id, prop.Name, "imported", "Прямое соответствие схеме DialogueDefinition v1.");
                            break;
                        case "title" or "name" or "npcId" or "npcCharacterId" or "rootNodeId":
                            ClassifyField("dialogue", id, prop.Name, "converted", "Преобразовано к полям DialogueDefinition v1.");
                            break;
                        default:
                            ClassifyField("dialogue", id, prop.Name, "skipped_by_design", $"Служебное поле '{prop.Name}' зафиксировано в отчёте.");
                            break;
                    }
                }

                var nodes = new List<DialogueNode>();
                if (d.TryGetProperty("nodes", out var nodesEl))
                {
                    IEnumerable<JsonElement> rawNodes = nodesEl.ValueKind == JsonValueKind.Array
                        ? nodesEl.EnumerateArray()
                        : nodesEl.ValueKind == JsonValueKind.Object
                            ? nodesEl.EnumerateObject().Select(p => p.Value)
                            : [];

                    foreach (var nEl in rawNodes)
                    {
                        var nId = SanitizeId(GetStr(nEl, "id") ?? $"node_{nodes.Count + 1}");
                        var text = GetStr(nEl, "text") ?? "…";
                        var nextNodeId = GetStr(nEl, "nextNodeId") is { Length: > 0 } nn ? SanitizeId(nn) : null;
                        var conds = ParseConditions(nEl, "conditions");
                        var effects = ParseEffects(nEl, "effects", id, nId, ClassifyField);

                        var choices = new List<DialogueChoice>();
                        if (nEl.TryGetProperty("choices", out var chArr) && chArr.ValueKind == JsonValueKind.Array)
                        {
                            var cIdx = 1;
                            foreach (var chEl in chArr.EnumerateArray())
                            {
                                var cId = SanitizeId(GetStr(chEl, "id") ?? $"choice_{cIdx++}");
                                var cText = GetStr(chEl, "text") ?? "Продолжить";
                                var cNext = GetStr(chEl, "nextNodeId") ?? GetStr(chEl, "targetNodeId");
                                var rawAction = GetStr(chEl, "actionType") ?? GetStr(chEl, "action");
                                var mappedAction = MapChoiceAction(rawAction, id, cId, ClassifyField);

                                choices.Add(new DialogueChoice
                                {
                                    Id = cId,
                                    Text = cText,
                                    NextNodeId = !string.IsNullOrEmpty(cNext) ? SanitizeId(cNext!) : null,
                                    ActionType = mappedAction,
                                    ActionTargetId = GetStr(chEl, "actionTargetId") is { Length: > 0 } at ? SanitizeId(at) : null,
                                    LockedReason = GetStr(chEl, "lockedReason") ?? GetStr(chEl, "disabledReason"),
                                    ShowWhenUnavailable = chEl.TryGetProperty("showWhenUnavailable", out var swu) && swu.ValueKind == JsonValueKind.True,
                                    Conditions = ParseConditions(chEl, "conditions"),
                                    Effects = ParseEffects(chEl, "effects", id, cId, ClassifyField)
                                });
                            }
                        }

                        nodes.Add(new DialogueNode
                        {
                            Id = nId,
                            Speaker = MapSpeaker(GetStr(nEl, "speaker")),
                            Text = text,
                            FallbackText = GetStr(nEl, "fallbackText"),
                            NextNodeId = nextNodeId,
                            IsTerminal = nEl.TryGetProperty("isTerminal", out var term) && term.ValueKind == JsonValueKind.True,
                            Conditions = conds,
                            OnEnterEffects = effects,
                            Choices = choices
                        });
                    }
                }

                dialogues.Add(new DialogueDefinition
                {
                    Id = id,
                    Name = name,
                    NpcCharacterId = !string.IsNullOrEmpty(npcCharId) ? SanitizeId(npcCharId!) : null,
                    StartNodeId = startNodeId,
                    Nodes = nodes
                });
                entities.Add(new("dialogue", id, "converted", $"Диалог «{name}» сконвертирован ({nodes.Count} узлов)."));
            }
        }

        // Build verification document and run GameplayRules.Diagnose
        var mergedProject = (baseProject ?? new ProjectDocument
        {
            SchemaVersion = 1,
            Id = "legacy-p3-verify",
            Name = "Legacy P3 Verification",
            Revision = 1,
            Spaces = [new SpaceManifest { Id = "main", Width = 128, Depth = 128, ChunkSize = 32, ReferenceAssetId = null }],
            Chunks = [new ChunkRef { Id = "chunk-0-0", SpaceId = "main", X = 0, Z = 0 }],
            Assets = []
        });

        var allChars = mergedProject.Characters.Concat(characters).GroupBy(c => c.Id).Select(g => g.Last()).ToList();
        var allArchs = mergedProject.NpcArchetypes.Concat(archetypes).GroupBy(a => a.Id).Select(g => g.Last()).ToList();
        var allDlgs = mergedProject.Dialogues.Concat(dialogues).GroupBy(d => d.Id).Select(g => g.Last()).ToList();
        var allSettls = mergedProject.Settlements.Concat(settlements).GroupBy(s => s.Id).Select(g => g.Last()).ToList();
        var allSpawns = mergedProject.SpawnSources.Concat(spawnSources).GroupBy(s => s.Id).Select(g => g.Last()).ToList();

        var testDoc = mergedProject with
        {
            Characters = allChars,
            NpcArchetypes = allArchs,
            Dialogues = allDlgs,
            Settlements = allSettls,
            SpawnSources = allSpawns
        };

        var diag = GameplayRules.Diagnose(testDoc);
        foreach (var err in diag.Errors)
        {
            entities.Add(new("diagnostic", err.Path, "missing_reference", err.Message));
        }

        return new LegacyNpcDialogueReport(characters, archetypes, dialogues, settlements, spawnSources, entities, fields, diag);
    }

    private static List<QuestCondition> ParseConditions(JsonElement parent, string propName)
    {
        var list = new List<QuestCondition>();
        if (!parent.TryGetProperty(propName, out var arr) || arr.ValueKind != JsonValueKind.Array) return list;
        foreach (var c in arr.EnumerateArray())
        {
            var rawType = GetStr(c, "type") ?? "flagTrue";
            var mappedType = rawType switch
            {
                "flag" or "has_flag" or "flagTrue" => "flagTrue",
                "not_flag" or "flagFalse" => "flagFalse",
                "has_item" or "hasItem" => "hasItem",
                "quest_completed" or "questCompleted" => "questCompleted",
                "quest_active" or "questActive" => "questActive",
                "relationship_min" or "npcRelationshipMin" => "npcRelationshipMin",
                "believes" or "npcBelieves" => "npcBelieves",
                "time_between" or "worldHourBetween" => "worldHourBetween",
                _ => rawType
            };
            var targetId = GetStr(c, "targetId") ?? GetStr(c, "key") ?? GetStr(c, "id");
            list.Add(new QuestCondition
            {
                Type = mappedType,
                TargetId = !string.IsNullOrEmpty(targetId) ? SanitizeId(targetId!) : null,
                SecondaryId = GetStr(c, "secondaryId") is { Length: > 0 } sec ? SanitizeId(sec) : null,
                ExpectedValue = GetStr(c, "expectedValue") ?? GetStr(c, "value_str"),
                Value = GetNum(c, "value")
            });
        }
        return list;
    }

    private static List<QuestEffect> ParseEffects(
        JsonElement parent,
        string propName,
        string dlgId,
        string ownerId,
        Action<string, string, string, string, string> classify)
    {
        var list = new List<QuestEffect>();
        if (!parent.TryGetProperty(propName, out var arr) || arr.ValueKind != JsonValueKind.Array) return list;
        foreach (var e in arr.EnumerateArray())
        {
            var rawType = GetStr(e, "type") ?? "set_flag";
            var mappedType = rawType switch
            {
                "set_flag" or "setFlag" => "set_flag",
                "clear_flag" or "clearFlag" => "clear_flag",
                "give_item" or "grant_item" => "grant_item",
                "take_item" or "remove_item" => "remove_item",
                "give_gold" or "grant_gold" => "grant_gold",
                "take_gold" => "take_gold",
                "give_xp" or "grant_xp" => "grant_xp",
                "start_quest" => "start_quest",
                "complete_quest" => "complete_quest",
                "change_relationship" or "add_reputation" => "change_relationship",
                "spread_rumor" => "spread_rumor",
                "record_memory" or "record_npc_memory" => "record_npc_memory",
                _ => rawType
            };
            var targetId = GetStr(e, "targetId") ?? GetStr(e, "key") ?? GetStr(e, "id") ?? "flag_default";
            classify("dialogue_effect", $"{dlgId}:{ownerId}", rawType, "converted", $"Эффект '{rawType}' сопоставлен с '{mappedType}'.");
            list.Add(new QuestEffect
            {
                Type = mappedType,
                TargetId = SanitizeId(targetId),
                SecondaryId = GetStr(e, "secondaryId") is { Length: > 0 } sec ? SanitizeId(sec) : null,
                Value = GetStr(e, "value"),
                Amount = (long?)(GetNum(e, "amount") ?? GetNum(e, "count"))
            });
        }
        return list;
    }

    private static string? MapChoiceAction(string? rawAction, string dlgId, string choiceId, Action<string, string, string, string, string> classify)
    {
        if (string.IsNullOrEmpty(rawAction)) return null;
        switch (rawAction)
        {
            case "open_mine" or "change_citizenship" or "open_custom_ui":
                classify("dialogue_choice", $"{dlgId}:{choiceId}", "actionType", "skipped_by_design",
                    $"Действие '{rawAction}' зависит от будущих фаз (P5/P6/P8) и помечено диагностическим предупреждением.");
                return rawAction;
            case "close" or "exit": return "close";
            case "shop" or "open_shop" or "trade": return "open_shop";
            case "start_quest" or "offer_quest" or "complete_quest" or "share_rumor" or "present_evidence": return rawAction;
            default: return "none";
        }
    }

    private static string MapCombatRole(string category) => category switch
    {
        "enemy" or "hostile" or "monster" or "boss" => "hostile",
        "companion" or "ally" or "guard" => "ally",
        "player" => "player",
        _ => "neutral"
    };

    private static string MapSocialRole(string category, string? explicitRole)
    {
        if (!string.IsNullOrEmpty(explicitRole)) return explicitRole!;
        return category switch
        {
            "merchant" or "trader" => "merchant",
            "questGiver" => "elder",
            "guard" => "guard",
            "blacksmith" => "blacksmith",
            "healer" => "healer",
            "farmer" => "farmer",
            _ => "citizen"
        };
    }

    private static string MapActivity(string raw) => raw switch
    {
        "sleep" or "work" or "shop" or "patrol" or "rest" or "eat" or "socialize" or "pray" or "guard" or "wander" => raw,
        "trade" or "sell" => "shop",
        _ => "work"
    };

    private static string MapSpeaker(string? raw) => raw switch
    {
        "player" or "hero" => "player",
        "narrator" or "system" => "narrator",
        _ => "npc"
    };

    private static string SanitizeId(string raw)
    {
        var chars = raw.Trim().Select(c => char.IsLetterOrDigit(c) || c is '_' or '-' ? c : '_').ToArray();
        var s = new string(chars);
        return string.IsNullOrEmpty(s) ? "id_1" : s;
    }

    private static string? GetStr(JsonElement el, string prop) =>
        el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;

    private static double? GetNum(JsonElement el, string prop) =>
        el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number
            ? v.GetDouble()
            : null;
}
