using System.Text.Json;
using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// P2-006 (F2.6) Non-destructive compatibility adapter and report generator for legacy TS quest/zone/item/interaction JSON.
/// Per owner rule Р16, legacy content is never auto-injected into clean worlds; this adapter runs on explicit request or fixture verification.
/// </summary>
public static class LegacyQuestZoneImporter
{
    public sealed record FieldClassification(string EntityKind, string EntityId, string FieldName, string Status, string Reason);

    public sealed record EntityImportRecord(string EntityKind, string EntityId, string Status, string Message);

    public sealed record LegacyImportReport(
        List<ZoneDefinition> Zones,
        List<ItemDefinition> Items,
        List<QuestDefinition> Quests,
        List<QuestInteractionDefinition> Interactions,
        List<EntityImportRecord> Entities,
        List<FieldClassification> Fields,
        GameplayDiagnostics Diagnostics)
    {
        public int ImportedCount => Entities.Count(e => e.Status is "imported" or "converted");
        public int SkippedCount => Entities.Count(e => e.Status == "skipped_by_design");
        public int UnsupportedCount => Entities.Count(e => e.Status == "unsupported_error");
        public int MissingReferenceCount => Entities.Count(e => e.Status == "missing_reference") + Diagnostics.Errors.Count;
    }

    public static LegacyImportReport AnalyzeAndConvert(string legacyJson, ProjectDocument? baseProject = null)
    {
        using var doc = JsonDocument.Parse(legacyJson);
        var root = doc.RootElement;

        var zones = new List<ZoneDefinition>();
        var items = new List<ItemDefinition>();
        var quests = new List<QuestDefinition>();
        var interactions = new List<QuestInteractionDefinition>();
        var entities = new List<EntityImportRecord>();
        var fields = new List<FieldClassification>();

        void ClassifyField(string kind, string id, string field, string status, string reason) =>
            fields.Add(new(kind, id, field, status, reason));

        // 1. Legacy WorldZone[]
        if (root.TryGetProperty("zones", out var zonesArr) && zonesArr.ValueKind == JsonValueKind.Array)
        {
            foreach (var z in zonesArr.EnumerateArray())
            {
                var id = GetStr(z, "id") ?? "";
                var name = GetStr(z, "name") ?? id;
                if (string.IsNullOrWhiteSpace(id))
                {
                    entities.Add(new("zone", "<empty>", "unsupported_error", "Зона без id не может быть импортирована."));
                    continue;
                }
                var shape = GetStr(z, "shape") ?? "circle";
                if (shape is not ("circle" or "rect" or "polygon"))
                {
                    entities.Add(new("zone", id, "unsupported_error", $"Неподдерживаемая форма зоны '{shape}'."));
                    continue;
                }
                var type = MapZoneType(GetStr(z, "type") ?? "location");
                var passability = MapPassability(GetStr(z, "passability"));
                var x = GetNum(z, "x") ?? GetNestedNum(z, "center", "x") ?? 10;
                var zCoord = GetNum(z, "z") ?? GetNum(z, "y") ?? GetNestedNum(z, "center", "y") ?? 10;
                var radius = GetNum(z, "radius") ?? (shape == "circle" ? 5.0 : null);
                var width = GetNum(z, "width") ?? (shape == "rect" ? 8.0 : null);
                var depth = GetNum(z, "depth") ?? GetNum(z, "height") ?? (shape == "rect" ? 8.0 : null);

                var pts = new List<WorldPoint>();
                if (z.TryGetProperty("points", out var ptsArr) && ptsArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var p in ptsArr.EnumerateArray())
                        pts.Add(new WorldPoint { X = GetNum(p, "x") ?? 0, Z = GetNum(p, "z") ?? GetNum(p, "y") ?? 0 });
                }

                foreach (var prop in z.EnumerateObject())
                {
                    switch (prop.Name)
                    {
                        case "id" or "name" or "shape" or "x" or "z" or "radius" or "width" or "depth" or "points" or "priority" or "dangerLevel" or "requiresDiscovery":
                            ClassifyField("zone", id, prop.Name, "imported", "Прямое соответствие схеме v1.");
                            break;
                        case "y" or "height" or "center" or "type" or "passability":
                            ClassifyField("zone", id, prop.Name, "converted", "Преобразовано к координатам/перечислениям схемы v1.");
                            break;
                        case "createdAt" or "updatedAt" or "editorColor":
                            ClassifyField("zone", id, prop.Name, "skipped_by_design", "Служебное поле старой админки (Р16).");
                            break;
                        default:
                            ClassifyField("zone", id, prop.Name, "skipped_by_design", $"Поле '{prop.Name}' зафиксировано в отчёте совместимости.");
                            break;
                    }
                }

                zones.Add(new ZoneDefinition
                {
                    Id = SanitizeId(id),
                    Name = name,
                    Type = type,
                    Shape = shape,
                    X = x,
                    Z = zCoord,
                    Radius = radius,
                    Width = width,
                    Depth = depth,
                    Points = pts,
                    Priority = (int?)(GetNum(z, "priority")),
                    DangerLevel = (int?)(GetNum(z, "dangerLevel")),
                    Passability = passability,
                    RequiresDiscovery = GetBool(z, "requiresDiscovery")
                });
                entities.Add(new("zone", id, "imported", $"Зона «{name}» перенесена."));
            }
        }

        // 2. Legacy QuestItem[] (supports both "questItems" and "items")
        if ((root.TryGetProperty("questItems", out var itemsArr) || root.TryGetProperty("items", out itemsArr)) && itemsArr.ValueKind == JsonValueKind.Array)
        {
            foreach (var it in itemsArr.EnumerateArray())
            {
                var id = GetStr(it, "id") ?? "";
                var name = GetStr(it, "name") ?? id;
                if (string.IsNullOrWhiteSpace(id))
                {
                    entities.Add(new("questItem", "<empty>", "unsupported_error", "Квестовый предмет без id."));
                    continue;
                }
                foreach (var prop in it.EnumerateObject())
                {
                    switch (prop.Name)
                    {
                        case "id" or "name" or "description" or "linkedQuestId" or "canDrop" or "canSell" or "canTrade" or "removeOnQuestComplete" or "showInQuestInventory":
                            ClassifyField("questItem", id, prop.Name, "imported", "Перенесено в ItemDefinition (kind=quest).");
                            break;
                        default:
                            ClassifyField("questItem", id, prop.Name, "skipped_by_design", $"Поле '{prop.Name}' классифицировано как архивное (Р16).");
                            break;
                    }
                }
                var linkedQuest = GetStr(it, "linkedQuestId");
                items.Add(new ItemDefinition
                {
                    Id = SanitizeId(id),
                    Name = name,
                    Kind = "quest",
                    Price = 0,
                    Description = GetStr(it, "description"),
                    LinkedQuestId = string.IsNullOrWhiteSpace(linkedQuest) ? null : SanitizeId(linkedQuest),
                    CanDrop = GetBool(it, "canDrop") ?? false,
                    CanSell = GetBool(it, "canSell") ?? false,
                    CanTrade = GetBool(it, "canTrade") ?? false,
                    RemoveOnQuestComplete = GetBool(it, "removeOnQuestComplete") ?? true,
                    ShowInQuestInventory = GetBool(it, "showInQuestInventory") ?? true
                });
                entities.Add(new("questItem", id, "imported", $"Квестовый предмет «{name}» перенесён."));
            }
        }

        // 3. Legacy QuestInteraction[]
        if (root.TryGetProperty("questInteractions", out var interArr) && interArr.ValueKind == JsonValueKind.Array)
        {
            foreach (var inter in interArr.EnumerateArray())
            {
                var id = GetStr(inter, "id") ?? "";
                var name = GetStr(inter, "name") ?? GetStr(inter, "title") ?? id;
                var targetId = GetStr(inter, "targetId") ?? GetStr(inter, "zoneId") ?? GetStr(inter, "npcId") ?? "";
                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(targetId))
                {
                    entities.Add(new("questInteraction", string.IsNullOrEmpty(id) ? "<empty>" : id, "unsupported_error", "Взаимодействие без id или targetId."));
                    continue;
                }
                var triggerType = MapInteractionTrigger(GetStr(inter, "triggerType") ?? GetStr(inter, "type") ?? "object_interact");
                var choices = new List<QuestInteractionChoice>();
                if (inter.TryGetProperty("choices", out var chArr) && chArr.ValueKind == JsonValueKind.Array)
                {
                    var idx = 1;
                    foreach (var ch in chArr.EnumerateArray())
                    {
                        var cid = GetStr(ch, "id") ?? $"choice_{idx++}";
                        var ctext = GetStr(ch, "text") ?? GetStr(ch, "label") ?? cid;
                        var effects = new List<QuestEffect>();
                        if (ch.TryGetProperty("effects", out var efArr) && efArr.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var ef in efArr.EnumerateArray())
                            {
                                var eType = MapEffectType(GetStr(ef, "type") ?? "set_flag");
                                var eTarget = GetStr(ef, "targetId") ?? GetStr(ef, "flag") ?? GetStr(ef, "itemId") ?? "flag_default";
                                effects.Add(new QuestEffect
                                {
                                    Type = eType,
                                    TargetId = SanitizeId(eTarget),
                                    Value = GetStr(ef, "value"),
                                    Amount = (int?)(GetNum(ef, "amount") ?? GetNum(ef, "count"))
                                });
                            }
                        }
                        choices.Add(new QuestInteractionChoice
                        {
                            Id = SanitizeId(cid),
                            Text = ctext,
                            ResultText = GetStr(ch, "resultText"),
                            Effects = effects
                        });
                    }
                }
                var linkedQ = GetStr(inter, "linkedQuestId") ?? GetStr(inter, "questId");
                interactions.Add(new QuestInteractionDefinition
                {
                    Id = SanitizeId(id),
                    Name = name,
                    TriggerType = triggerType,
                    TargetId = SanitizeId(targetId),
                    LinkedQuestId = string.IsNullOrWhiteSpace(linkedQ) ? null : SanitizeId(linkedQ),
                    Prompt = GetStr(inter, "prompt") ?? "Осмотреть",
                    Description = GetStr(inter, "description") ?? GetStr(inter, "text") ?? name,
                    ConsumeOnUse = GetBool(inter, "consumeOnUse") ?? GetBool(inter, "oneTime") ?? true,
                    Choices = choices
                });
                entities.Add(new("questInteraction", id, "converted", $"Взаимодействие «{name}» перенесено ({choices.Count} вариантов)."));
            }
        }

        // 4. Legacy Quest[]
        if (root.TryGetProperty("quests", out var questsArr) && questsArr.ValueKind == JsonValueKind.Array)
        {
            foreach (var q in questsArr.EnumerateArray())
            {
                var id = GetStr(q, "id") ?? "";
                var name = GetStr(q, "title") ?? GetStr(q, "name") ?? id;
                var giver = GetStr(q, "giverCharacterId") ?? GetStr(q, "giverNpcId") ?? GetStr(q, "giverId") ?? "";
                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(giver))
                {
                    entities.Add(new("quest", string.IsNullOrEmpty(id) ? "<empty>" : id, "missing_reference", "Квест без id или giverCharacterId."));
                    continue;
                }
                var steps = new List<QuestStep>();
                if (q.TryGetProperty("steps", out var stArr) && stArr.ValueKind == JsonValueKind.Array)
                {
                    var sIdx = 1;
                    foreach (var st in stArr.EnumerateArray())
                    {
                        var sid = GetStr(st, "id") ?? $"step_{sIdx++}";
                        var stitle = GetStr(st, "title") ?? sid;
                        var objs = new List<QuestObjective>();
                        if (st.TryGetProperty("objectives", out var oArr) && oArr.ValueKind == JsonValueKind.Array)
                        {
                            var oIdx = 1;
                            foreach (var o in oArr.EnumerateArray())
                            {
                                var oid = GetStr(o, "id") ?? $"obj_{oIdx++}";
                                var otype = MapObjectiveType(GetStr(o, "type") ?? "talk");
                                var otarget = GetStr(o, "targetId") ?? giver;
                                objs.Add(new QuestObjective
                                {
                                    Id = SanitizeId(oid),
                                    Type = otype,
                                    TargetId = SanitizeId(otarget),
                                    Count = Math.Max(1, (int)(GetNum(o, "count") ?? GetNum(o, "requiredCount") ?? 1)),
                                    Text = GetStr(o, "text") ?? GetStr(o, "description") ?? stitle,
                                    Optional = GetBool(o, "optional")
                                });
                            }
                        }
                        if (objs.Count == 0)
                            objs.Add(new QuestObjective { Id = "obj_1", Type = "talk", TargetId = SanitizeId(giver), Count = 1, Text = stitle });

                        steps.Add(new QuestStep
                        {
                            Id = SanitizeId(sid),
                            Title = stitle,
                            JournalText = GetStr(st, "journalText") ?? GetStr(st, "description"),
                            LogicalOperator = GetStr(st, "logicalOperator") == "or" ? "or" : "and",
                            NextStepId = GetStr(st, "nextStepId") is { Length: > 0 } ns ? SanitizeId(ns) : null,
                            FailureStepId = GetStr(st, "failureStepId") is { Length: > 0 } fs ? SanitizeId(fs) : null,
                            Objectives = objs
                        });
                    }
                }

                quests.Add(new QuestDefinition
                {
                    Id = SanitizeId(id),
                    Name = name,
                    GiverCharacterId = SanitizeId(giver),
                    OfferText = GetStr(q, "offerText") ?? GetStr(q, "description") ?? name,
                    ProgressText = GetStr(q, "progressText") ?? name,
                    CompleteText = GetStr(q, "completeText") ?? "Задание выполнено.",
                    RewardGold = Math.Max(0, (int)(GetNum(q, "rewardGold") ?? 0)),
                    RewardXp = Math.Max(0, (int)(GetNum(q, "rewardXp") ?? 0)),
                    StartMode = GetStr(q, "startMode") is "offer_and_accept" or "auto_start" or "hidden_start" ? GetStr(q, "startMode") : null,
                    Steps = steps
                });
                entities.Add(new("quest", id, "converted", $"Квест «{name}» перенесён ({steps.Count} шагов)."));
            }
        }

        var testProject = (baseProject ?? EmptyProject()) with
        {
            Zones = [.. (baseProject?.Zones ?? []), .. zones],
            Items = [.. (baseProject?.Items ?? []), .. items],
            Quests = [.. (baseProject?.Quests ?? []), .. quests],
            QuestInteractions = [.. (baseProject?.QuestInteractions ?? []), .. interactions]
        };
        var diagnostics = GameplayRules.Diagnose(testProject);
        return new LegacyImportReport(zones, items, quests, interactions, entities, fields, diagnostics);
    }

    private static ProjectDocument EmptyProject() => new()
    {
        SchemaVersion = 1,
        Id = "legacy-import-check",
        Name = "Проверка импорта",
        Revision = 1,
        Spaces = [new() { Id = "world-main", Width = 100, Depth = 100, ChunkSize = 64, ReferenceAssetId = null }],
        Chunks = [new() { Id = "chunk-0-0", SpaceId = "world-main", X = 0, Z = 0 }],
        Assets = [],
        Characters = [new() { Id = "hero", Name = "Герой", Role = "player", MaxHp = 100, Armor = 0, MoveSpeed = 5, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = new() { Damage = 10, Range = 1.5, ArcDegrees = 90, WindupMs = 100, ActiveMs = 100, RecoveryMs = 200 } }],
        Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 }
    };

    private static string SanitizeId(string raw)
    {
        var chars = raw.Select(c => char.IsLetterOrDigit(c) || c is '_' or '-' ? c : '_').ToArray();
        return new string(chars);
    }

    private static string MapZoneType(string raw) => raw switch
    {
        "city" or "settlement" or "location" or "quest_area" or "random_event_area" or "danger_area" or "safe" or "faction_area" or "kingdom_area" or "resource_area" or "hidden_area" or "landmark" or "dungeon" or "transition" or "event" or "locked" or "fast_travel" or "rest" or "profession" => raw,
        "hazard" or "danger" => "danger_area",
        "quest" => "quest_area",
        _ => "location"
    };

    private static string? MapPassability(string? raw) => raw switch
    {
        "free" or "blocked" or "slow" or "walkable" or "water" or "swamp" or "road" or "sand" or "danger" => raw,
        "impassable" => "blocked",
        _ => null
    };

    private static string MapInteractionTrigger(string raw) => raw switch
    {
        "zone_inspect" or "zone_enter" or "object_interact" or "item_use" or "npc_interact" or "marker_reached" => raw,
        "zone" => "zone_inspect",
        "npc" => "npc_interact",
        "item" => "item_use",
        _ => "object_interact"
    };

    private static string MapObjectiveType(string raw) => raw switch
    {
        "talk" or "defeat" or "winArena" or "collect" or "enterZone" or "inspect" or "useItem" or "payGold" or "deliver" or "choice" or "reachMarker" or "discoverZone" or "escort" or "kill" or "interact" => raw,
        "visit_zone" => "enterZone",
        "kill_enemy" => "kill",
        "collect_item" => "collect",
        "talk_to_npc" => "talk",
        _ => "inspect"
    };

    private static string MapEffectType(string raw) => raw switch
    {
        "set_flag" or "clear_flag" or "grant_item" or "remove_item" or "grant_gold" or "take_gold" or "grant_xp" or "start_quest" or "offer_quest" or "complete_quest" or "fail_quest" or "advance_quest_step" or "record_world_fact" or "grant_knowledge" or "spawn_npc" or "despawn_npc" or "kill_npc" or "change_zone_danger" or "trigger_world_event" or "log_message" => raw,
        "give_item" => "grant_item",
        "add_gold" => "grant_gold",
        _ => "set_flag"
    };

    private static string? GetStr(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static double? GetNum(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

    private static double? GetNestedNum(JsonElement el, string objProp, string numProp) =>
        el.TryGetProperty(objProp, out var obj) && obj.ValueKind == JsonValueKind.Object ? GetNum(obj, numProp) : null;

    private static bool? GetBool(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;
}

