using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// Zones rebuilt from the old Zone Editor (apps/frontend/src/worldmap/zoneEditorTypes.ts): circle/rect/polygon
/// areas with entry conditions, discovery, quest-dependent visibility, quest launch, random quests,
/// passability layers (walkable / blocked / water / swamp / road / sand / danger / slow) with priority resolution, and safe areas.
/// Same geometry for the editor overlay and for Play.
/// </summary>
public sealed partial class GameWorld
{
    private Dictionary<string, ZoneDefinition>? zoneMap;
    private Dictionary<string, ZoneDefinition> zones => zoneMap ??= project.Zones.ToDictionary(z => z.Id, StringComparer.Ordinal);
    private readonly HashSet<string> discoveredZones = new(StringComparer.Ordinal);
    private readonly HashSet<string> currentZones = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> zoneCooldowns = new(StringComparer.Ordinal);
    private double blockedMessageCooldown;
    private double terrainDangerCooldown;

    public static bool Contains(ZoneDefinition zone, double x, double z)
    {
        switch (zone.Shape)
        {
            case "circle": return (x - zone.X) * (x - zone.X) + (z - zone.Z) * (z - zone.Z) <= (zone.Radius ?? 0) * (zone.Radius ?? 0);
            case "rect": return Math.Abs(x - zone.X) <= (zone.Width ?? 0) / 2 && Math.Abs(z - zone.Z) <= (zone.Depth ?? 0) / 2;
            default:
                var points = zone.Points; var inside = false;
                for (int i = 0, j = points.Count - 1; i < points.Count; j = i++)
                    if ((points[i].Z > z) != (points[j].Z > z) && x < (points[j].X - points[i].X) * (z - points[i].Z) / (points[j].Z - points[i].Z) + points[i].X) inside = !inside;
                return points.Count >= 3 && inside;
        }
    }

    /// <summary>Quest-dependent visibility; a hidden zone has no effect at all.</summary>
    private bool ZoneActive(ZoneDefinition zone)
    {
        if (zone.VisibleWhenQuestId is not { Length: > 0 } questId) return true;
        var state = FindQuestState(questId);
        return zone.VisibleWhenQuestStatus switch
        {
            "completed" => state?.Status == "completed",
            "not_completed" => state?.Status != "completed",
            _ => state?.Status == "active"
        };
    }

    private string? EntryRefusal(ZoneDefinition zone)
    {
        if (zone.RequiredLevel is > 0 and var level && Level < level) return $"Нужен уровень {level}.";
        if (zone.RequiredQuestId is { Length: > 0 } quest)
        {
            var state = FindQuestState(quest);
            var ok = zone.RequiredQuestStatus == "completed" ? state?.Status == "completed" : state?.Status is "active" or "completed";
            if (!ok) return "Сначала нужно задание «" + (AllQuestDefinitions().FirstOrDefault(q => q.Id == quest)?.Name ?? quest) + "».";
        }
        if (zone.RequiredItemId is { Length: > 0 } item && Have(item) == 0) return "Нужен предмет «" + (items.TryGetValue(item, out var def) ? def.Name : item) + "».";
        if (zone.RequiredFlag is { Length: > 0 } flag && !flags.Contains(flag)) return "Путь пока закрыт.";
        return zone.Type == "locked" ? "Закрыто." : null;
    }

    private List<ZoneDefinition> ActiveZonesAt(double x, double z) =>
        zones.Values
            .Where(zone => ZoneActive(zone) && Contains(zone, x, z))
            .OrderByDescending(zone => zone.Priority ?? 0)
            .ThenBy(zone => zone.Id, StringComparer.Ordinal)
            .ToList();

    private bool ZoneOverridesWalkable(double x, double z)
    {
        var active = ActiveZonesAt(x, z);
        var topPassability = active.FirstOrDefault(z => !string.IsNullOrEmpty(z.Passability))?.Passability;
        return topPassability is "walkable" or "free" or "road" or "sand" or "swamp" or "slow" or "danger";
    }

    /// <summary>
    /// Priority-ordered zone passability and entry conditions.
    /// Higher-priority walkable zones (e.g. a bridge) override lower-priority blocked/water zones;
    /// unmet entry conditions always stop the hero at the zone border.
    /// </summary>
    private bool ZonesAllow(Actor actor, double x, double z)
    {
        var matching = ActiveZonesAt(x, z);
        if (matching.Count == 0) return true;

        foreach (var zone in matching)
        {
            if (actor.Id != PlayerId || Contains(zone, actor.X, actor.Z) || EntryRefusal(zone) is not { } reason) continue;
            if (blockedMessageCooldown <= 0)
            {
                Event("error", $"{zone.Name}: {(zone.BlockedMessage is { Length: > 0 } custom ? custom : reason)}");
                blockedMessageCooldown = 2;
            }
            return false;
        }

        var topWithPassability = matching.FirstOrDefault(zone => !string.IsNullOrEmpty(zone.Passability));
        if (topWithPassability is not null)
        {
            return topWithPassability.Passability is not ("blocked" or "water");
        }
        return true;
    }

    public double ZoneSpeed(double x, double z)
    {
        if (x < 0) return 1; // a floor
        var matching = ActiveZonesAt(x, z);
        foreach (var zone in matching)
        {
            if (zone.SpeedMultiplier is > 0 and var mult) return mult;
            if (!string.IsNullOrEmpty(zone.Passability))
            {
                return zone.Passability switch
                {
                    "slow" => 0.5,
                    "swamp" => 0.55,
                    "water" => 0.45,
                    "sand" => 0.85,
                    "road" => 1.25,
                    "danger" => 0.9,
                    _ => 1.0
                };
            }
        }

        for (var i = strokes.Count - 1; i >= 0; i--)
        {
            var (stroke, minX, minZ, maxX, maxZ) = strokes[i];
            if (x < minX || x > maxX || z < minZ || z > maxZ || !Covers(stroke, x, z)) continue;
            if (stroke.Material == "erase") break;
            if (stroke.SpeedMultiplier is > 0 and var sMult) return sMult;
            var mode = stroke.Passability ?? stroke.Material;
            return mode switch
            {
                "slow" => 0.5,
                "swamp" => 0.55,
                "water" => 0.45,
                "sand" => 0.85,
                "road" => 1.25,
                "danger" => 0.9,
                _ => 1.0
            };
        }
        return GroundAt(x, z)?.Speed ?? 1.0;
    }

    private bool InSafeZone(Actor actor) =>
        zones.Values.Any(zone => (zone.Safe == true || zone.Type == "safe") && ZoneActive(zone) && Contains(zone, actor.X, actor.Z));

    private void UpdateZones(double dt)
    {
        blockedMessageCooldown = Math.Max(0, blockedMessageCooldown - dt);
        terrainDangerCooldown = Math.Max(0, terrainDangerCooldown - dt);
        foreach (var key in zoneCooldowns.Keys.ToList())
            if ((zoneCooldowns[key] -= dt) <= 0) zoneCooldowns.Remove(key);
        var hero = Player;
        var tDanger = TerrainDangerAt(hero.X, hero.Z);
        if (tDanger > 0 && terrainDangerCooldown <= 0)
        {
            Event("info", $"Опасная местность: {tDanger}/10.");
            terrainDangerCooldown = 4.0;
        }
        var now = ActiveZonesAt(hero.X, hero.Z);
        foreach (var zone in now.Where(zone => !currentZones.Contains(zone.Id))) EnterZone(zone);
        currentZones.Clear();
        currentZones.UnionWith(now.Select(z => z.Id));
    }

    /// <summary>Stateless roll in [0, 1): FNV-1a of seed, tick and key. string.GetHashCode differs per process, so it is not used here.</summary>
    private double Roll(string key)
    {
        var hash = 14695981039346656037UL;
        void Mix(byte value) { hash ^= value; hash *= 1099511628211UL; }
        for (var i = 0; i < 8; i++) Mix((byte)(seed >> (8 * i)));
        for (var i = 0; i < 8; i++) Mix((byte)((ulong)Tick >> (8 * i)));
        foreach (var value in System.Text.Encoding.UTF8.GetBytes(key)) Mix(value);
        return (hash >> 11) * (1.0 / (1UL << 53));
    }

    private void EnterZone(ZoneDefinition zone)
    {
        var firstDiscovery = discoveredZones.Add(zone.Id);
        if (firstDiscovery && zone.RequiresDiscovery == true) Event("info", $"Открыто место: {zone.Name}.");
        else if (zone.Tooltip is { Length: > 0 } tip) Event("info", $"{zone.Name}: {tip}");
        if (zone.DangerLevel is > 0 and var danger) Event("info", $"Опасность: {danger}/10" + (zone.RecommendedLevel is > 0 and var lvl ? $", рекомендуемый уровень {lvl}." : "."));

        CheckRegionEntryKnowledge(zone.Id);
        if (firstDiscovery) QuestEvent("discoverZone", zone.Id);
        QuestEvent("enterZone", zone.Id);
        TryTriggerQuestInteraction("zone_enter", zone.Id);
        TryTriggerQuestInteraction("marker_reached", zone.Id);

        if (zone.LaunchQuestId is { Length: > 0 } launch && AllQuestDefinitions().FirstOrDefault(q => q.Id == launch) is { } quest && CanStart(quest))
        {
            StartOrRevealQuestFromTrigger(quest, null);
        }
        if (zone.RandomQuestIds.Count > 0 && !zoneCooldowns.ContainsKey(zone.Id))
        {
            zoneCooldowns[zone.Id] = Math.Max(1, zone.RandomCooldownSeconds ?? 60);
            // The same seed, zone and tick give the same outcome in any process.
            if (Roll(zone.Id) * 100 < (zone.RandomChancePercent ?? 0))
                foreach (var id in zone.RandomQuestIds)
                    if (AllQuestDefinitions().FirstOrDefault(q => q.Id == id) is { } random && CanStart(random))
                    {
                        StartOrRevealQuestFromTrigger(random, null);
                        break;
                    }
        }
    }

    private void InspectZone(string zoneId)
    {
        if (!zones.TryGetValue(zoneId, out var zone) || !ZoneActive(zone)) return;
        discoveredZones.Add(zone.Id);
        DiscoverFactsInZone(zone.Id, "discovery");
        var handled = QuestEvent("inspect", zone.Id) | QuestEvent("interact", zone.Id);
        if (TryTriggerQuestInteraction("zone_inspect", zone.Id)) return;
        if (!handled)
        {
            Event("info", zone.Tooltip is { Length: > 0 } tip ? $"{zone.Name}: {tip}" : $"Осмотрено место: {zone.Name}.");
        }
    }
}
