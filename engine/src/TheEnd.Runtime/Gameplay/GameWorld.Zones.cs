using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// Zones rebuilt from the old Zone Editor (apps/frontend/src/worldmap/zoneEditorTypes.ts): circle/rect/polygon
/// areas with entry conditions, discovery, quest-dependent visibility, quest launch, random quests,
/// passability (blocked / slow) and safe areas. Same geometry for the editor overlay and for Play.
/// </summary>
public sealed partial class GameWorld
{
    private Dictionary<string, ZoneDefinition>? zoneMap;
    private Dictionary<string, ZoneDefinition> zones => zoneMap ??= project.Zones.ToDictionary(z => z.Id, StringComparer.Ordinal);
    private readonly HashSet<string> discoveredZones = new(StringComparer.Ordinal);
    private readonly HashSet<string> currentZones = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> zoneCooldowns = new(StringComparer.Ordinal);
    private double blockedMessageCooldown;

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
        quests.TryGetValue(questId, out var state);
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
            quests.TryGetValue(quest, out var state);
            var ok = zone.RequiredQuestStatus == "completed" ? state?.Status == "completed" : state?.Status is "active" or "completed";
            if (!ok) return "Сначала нужно задание «" + (questDefinitions.FirstOrDefault(q => q.Id == quest)?.Name ?? quest) + "».";
        }
        if (zone.RequiredItemId is { Length: > 0 } item && Have(item) == 0) return "Нужен предмет «" + (items.TryGetValue(item, out var def) ? def.Name : item) + "».";
        if (zone.RequiredFlag is { Length: > 0 } flag && !flags.Contains(flag)) return "Путь пока закрыт.";
        return zone.Type == "locked" ? "Закрыто." : null;
    }

    /// <summary>Blocked areas stop everyone; a zone with unmet entry conditions stops the hero at its border.</summary>
    private bool ZonesAllow(Actor actor, double x, double z)
    {
        foreach (var zone in zones.Values)
        {
            if (!ZoneActive(zone) || !Contains(zone, x, z)) continue;
            if (zone.Passability == "blocked") return false;
            if (actor.Id != PlayerId || Contains(zone, actor.X, actor.Z) || EntryRefusal(zone) is not { } reason) continue;
            if (blockedMessageCooldown <= 0) { Event("error", $"{zone.Name}: {(zone.BlockedMessage is { Length: > 0 } custom ? custom : reason)}"); blockedMessageCooldown = 2; }
            return false;
        }
        return true;
    }
    private double ZoneSpeed(double x, double z) => zones.Values.Any(zone => zone.Passability == "slow" && ZoneActive(zone) && Contains(zone, x, z)) ? .5 : 1;
    private bool InSafeZone(Actor actor) => zones.Values.Any(zone => (zone.Safe == true || zone.Type == "safe") && ZoneActive(zone) && Contains(zone, actor.X, actor.Z));

    private void UpdateZones(double dt)
    {
        blockedMessageCooldown = Math.Max(0, blockedMessageCooldown - dt);
        foreach (var key in zoneCooldowns.Keys.ToList()) if ((zoneCooldowns[key] -= dt) <= 0) zoneCooldowns.Remove(key);
        var hero = Player;
        var now = zones.Values.Where(zone => ZoneActive(zone) && Contains(zone, hero.X, hero.Z)).OrderByDescending(z => z.Priority ?? 0).ToList();
        foreach (var zone in now.Where(zone => !currentZones.Contains(zone.Id))) EnterZone(zone);
        currentZones.Clear(); currentZones.UnionWith(now.Select(z => z.Id));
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
        if (discoveredZones.Add(zone.Id) && zone.RequiresDiscovery == true) Event("info", $"Открыто место: {zone.Name}.");
        else if (zone.Tooltip is { Length: > 0 } tip) Event("info", $"{zone.Name}: {tip}");
        if (zone.DangerLevel is > 0 and var danger) Event("info", $"Опасность: {danger}/10" + (zone.RecommendedLevel is > 0 and var lvl ? $", рекомендуемый уровень {lvl}." : "."));
        QuestEvent("enterZone", zone.Id);
        if (zone.LaunchQuestId is { Length: > 0 } launch && questDefinitions.FirstOrDefault(q => q.Id == launch) is { } quest && CanStart(quest)) StartQuest(quest, null);
        if (zone.RandomQuestIds.Count > 0 && !zoneCooldowns.ContainsKey(zone.Id))
        {
            zoneCooldowns[zone.Id] = Math.Max(1, zone.RandomCooldownSeconds ?? 60);
            // The same seed, zone and tick give the same outcome in any process.
            if (Roll(zone.Id) * 100 < (zone.RandomChancePercent ?? 0))
                foreach (var id in zone.RandomQuestIds)
                    if (questDefinitions.FirstOrDefault(q => q.Id == id) is { } random && CanStart(random)) { StartQuest(random, null); break; }
        }
    }
}
