using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// Phase 3 (P3) runtime systems:
/// - Authoritative World Clock (WorldHour, WorldDay) and NPC daily schedules (P3-009)
/// - NPC archetypes, personality profiles, needs, wellbeing, and utility/hysteresis goals (P3-007, P3-008)
/// - Settlements, vacancies, voluntary vs forced job assignment (P3-010)
/// - Directed asymmetric relationships (P3-011)
/// - Three-layer information model: WorldFacts, NpcMemories, NpcBeliefs & rumors (P3-012)
/// - Authored dialogue graphs and speaker-isolated contextual templates (P3-004)
/// - Mortality policies (permanent_death vs replacement vs hostile respawn) & SpawnSources (P3-013, P3-014)
/// - Multi-tier simulation scaling (active, nearby, distant, paused) (P3-016)
/// </summary>
public sealed partial class GameWorld
{
    public const long TicksPerHour = 900; // 30 seconds at 30 Hz = 1 in-game hour
    private const int MaxMemoriesPerNpc = 24;

    private readonly Dictionary<string, DialogueDefinition> dialogues = new(StringComparer.Ordinal);
    private readonly Dictionary<string, NpcArchetypeDefinition> archetypes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SettlementDefinition> settlementDefs = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SpawnSourceDefinition> spawnSourceDefs = new(StringComparer.Ordinal);

    private readonly Dictionary<string, NpcSocialState> npcStates = new(StringComparer.Ordinal);
    private readonly List<RelationshipEdge> relationships = [];
    private readonly Dictionary<(string From, string To), int> relationshipIndexByPair = new();
    private readonly List<NpcMemoryFact> npcMemories = [];
    private readonly Dictionary<string, List<NpcMemoryFact>> memoriesByNpc = new(StringComparer.Ordinal);
    private readonly List<NpcBeliefState> npcBeliefs = [];
    private readonly Dictionary<string, List<NpcBeliefState>> beliefsByNpc = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SettlementRuntimeState> settlements = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SpawnLedgerEntry> spawnLedgers = new(StringComparer.Ordinal);
    private readonly HashSet<string> permanentDeadNpcIds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> rumorRateLimits = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> npcSocialCooldowns = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> socialPairCooldowns = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Actor> npcActorCache = new(StringComparer.Ordinal);
    private readonly HashSet<string> missingWorkplaceWarned = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> settlementInteractionsThisTick = new(StringComparer.Ordinal);

    private ActiveDialogueState? activeDialogue;
    private long hourOffsetTicks = 8 * TicksPerHour; // Start at 08:00 on Day 1 by default

    public long WorldHour => ((Tick + hourOffsetTicks) / TicksPerHour % 24 + 24) % 24;
    public long WorldDay => 1 + Math.Max(0, (Tick + hourOffsetTicks) / (24 * TicksPerHour));

    public IReadOnlyList<RelationshipEdge> Relationships => relationships;
    public IReadOnlyDictionary<string, SpawnLedgerEntry> SpawnLedgers => spawnLedgers;
    public IReadOnlyDictionary<string, SettlementRuntimeState> SettlementStates => settlements;
    public IReadOnlyDictionary<string, NpcSocialState> NpcStates => npcStates;
    public IReadOnlyList<NpcBeliefState> NpcBeliefs => npcBeliefs;
    public IReadOnlyList<NpcMemoryFact> NpcMemories => npcMemories;

    // ---------- Initialization ----------
    private void InitializeP3Systems()
    {
        foreach (var d in project.Dialogues) dialogues[d.Id] = d;
        foreach (var a in project.NpcArchetypes) archetypes[a.Id] = a;
        foreach (var s in project.Settlements) settlementDefs[s.Id] = s;
        foreach (var sp in project.SpawnSources) spawnSourceDefs[sp.Id] = sp;

        // Initialize settlements
        foreach (var sDef in project.Settlements)
        {
            var vacancies = sDef.Vacancies.Select(v => v with { }).ToList();
            settlements[sDef.Id] = new SettlementRuntimeState
            {
                SettlementId = sDef.Id,
                Name = sDef.Name,
                Prosperity = 60,
                FoodSupply = 70,
                MedicineSupply = 70,
                DefenseLevel = 65,
                Morale = 70,
                Vacancies = vacancies,
                OpenVacancyIds = vacancies.Where(v => string.IsNullOrEmpty(v.HolderCharacterId)).Select(v => v.Id).ToList(),
                NeededRole = vacancies.FirstOrDefault(v => string.IsNullOrEmpty(v.HolderCharacterId))?.Role
            };
        }

        // Materialize social state for placed non-player characters
        var charCounts = actors.Where(a => a.Id != PlayerId).GroupBy(a => a.CharacterId).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var genIdx = 0L;
        foreach (var actor in actors)
        {
            if (actor.Id == PlayerId) continue;
            if (IsVillager(actor) || !characters.TryGetValue(actor.CharacterId, out var cDef)) continue;
            // Named/unique characters use CharacterId as their primary NpcId so quests/dialogues/tests can address them directly.
            var npcId = charCounts.GetValueOrDefault(actor.CharacterId) == 1 ? actor.CharacterId : actor.Id;
            var state = CreateNpcSocialState(npcId, actor, cDef, "placed", ++genIdx);
            npcStates[npcId] = state;
            npcActorCache[npcId] = actor;
            BindInitialSettlementJob(npcId);
        }

        // Initialize spawn source ledgers
        foreach (var sp in project.SpawnSources)
        {
            var isEnabled = sp.Enabled ?? true;
            spawnLedgers[sp.Id] = new SpawnLedgerEntry
            {
                SourceId = sp.Id,
                Enabled = isEnabled,
                GenerationIndex = 0,
                TotalSpawned = 0,
                TotalDeaths = 0,
                ActiveActorIds = [],
                LastStatusReason = isEnabled ? "ready" : "disabled"
            };
        }

        UpdateSimulationTiers();
        UpdateNpcSchedules(forceImmediate: true);
        UpdateSpawnSources(initial: true);
    }

    private NpcSocialState CreateNpcSocialState(string npcId, Actor actor, CharacterDefinition cDef, string sourceId, long genIndex)
    {
        archetypes.TryGetValue(cDef.ArchetypeId ?? "", out var arch);
        var npcSeed = ComputeNpcSeed(sourceId, genIndex);
        var personality = MaterializePersonality(cDef.Personality ?? arch?.Personality, npcSeed);
        var capabilities = MaterializeCapabilities(cDef, arch);
        var mortality = cDef.MortalityPolicy
            ?? arch?.MortalityPolicy
            ?? (cDef.Role == "hostile" ? "timed_respawn" : "permanent_death");
        var autonomy = cDef.AutonomyMode
            ?? arch?.AutonomyMode
            ?? (capabilities.IsScriptCritical ? "scripted" : cDef.Role == "hostile" ? "scripted" : "guided");
        var role = cDef.SocialRole ?? arch?.Role ?? cDef.Role;
        var preferred = cDef.PreferredJobs.Count > 0 ? cDef.PreferredJobs : arch?.PreferredJobs ?? [role];
        var disliked = cDef.DislikedJobs.Count > 0 ? cDef.DislikedJobs : arch?.DislikedJobs ?? [];

        return new NpcSocialState
        {
            NpcId = npcId,
            CharacterId = cDef.Id,
            Name = cDef.Name,
            ArchetypeId = cDef.ArchetypeId,
            SettlementId = cDef.SettlementId,
            HomePlacementId = cDef.HomePlacementId,
            WorkplacePlacementId = cDef.WorkplacePlacementId,
            CurrentRole = role,
            AssignedJobId = null,
            AssignmentMode = "initial",
            AutonomyMode = autonomy,
            MortalityPolicy = mortality,
            SimulationTier = "active",
            CurrentGoal = "follow_schedule",
            CurrentActivity = "idle",
            GoalHoldUntilTick = 0,
            Alive = actor.Alive,
            SpawnSourceId = sourceId == "placed" ? null : sourceId,
            GenerationIndex = genIndex,
            Seed = (long)(npcSeed & 0x7FFFFFFFFFFFFFFFUL),
            Personality = personality,
            Capabilities = capabilities,
            Needs = new NpcNeedsState
            {
                Hunger = 15,
                Fatigue = 15,
                Safety = 85,
                Social = 75,
                Income = 70,
                JobSatisfaction = 75,
                Stress = 10,
                Wellbeing = 80
            },
            PreferredJobs = [.. preferred],
            DislikedJobs = [.. disliked]
        };
    }

    private static NpcPersonalityProfile MaterializePersonality(NpcPersonalityProfile? authored, ulong npcSeed)
    {
        int Roll(int slot) => (int)((npcSeed >> (slot * 8)) % 41) - 20;
        if (authored is not null)
        {
            return new NpcPersonalityProfile
            {
                Courage = Math.Clamp(authored.Courage, -100, 100),
                Greed = Math.Clamp(authored.Greed, -100, 100),
                Honesty = Math.Clamp(authored.Honesty, -100, 100),
                Sociability = Math.Clamp(authored.Sociability, -100, 100),
                Industriousness = Math.Clamp(authored.Industriousness, -100, 100),
                Curiosity = Math.Clamp(authored.Curiosity, -100, 100),
                Loyalty = Math.Clamp(authored.Loyalty, -100, 100),
                Suspicion = Math.Clamp(authored.Suspicion, -100, 100),
                Kindness = authored.Kindness, Temper = authored.Temper, Whim = authored.Whim, PersonalGoal = authored.PersonalGoal
            };
        }
        return new NpcPersonalityProfile
        {
            Courage = Roll(0),
            Greed = Roll(1),
            Honesty = Roll(2),
            Sociability = Roll(3),
            Industriousness = Roll(4),
            Curiosity = Roll(5),
            Loyalty = Roll(6),
            Suspicion = Roll(7)
        };
    }

    private static NpcCapabilities MaterializeCapabilities(CharacterDefinition cDef, NpcArchetypeDefinition? arch)
    {
        var src = cDef.Capabilities ?? arch?.Capabilities;
        if (src is not null) return src;
        var isScripted = cDef.AutonomyMode == "scripted" || arch?.AutonomyMode == "scripted";
        var isHostile = cDef.Role == "hostile";
        var isAmbient = cDef.AutonomyMode == "ambient" || arch?.AutonomyMode == "ambient";
        return new NpcCapabilities
        {
            CanChangeJob = !isHostile && !isAmbient && !isScripted,
            CanRelocate = false,
            CanFormRelationships = !isHostile && !isAmbient,
            CanSpreadRumors = !isHostile && !isAmbient,
            CanLie = false,
            CanBreakSchedule = !isHostile && !isAmbient && !isScripted,
            CanAbandonRole = false,
            IsScriptCritical = isScripted
        };
    }

    private void BindInitialSettlementJob(string npcId)
    {
        if (!npcStates.TryGetValue(npcId, out var npc)) return;
        if (npc.AutonomyMode == "ambient") return;
        if (string.IsNullOrEmpty(npc.SettlementId) || !settlements.TryGetValue(npc.SettlementId, out var st)) return;
        var vacancies = st.Vacancies.ToList();
        for (var i = 0; i < vacancies.Count; i++)
        {
            var v = vacancies[i];
            if (v.HolderCharacterId == npc.NpcId || v.HolderCharacterId == npc.CharacterId
                || (string.IsNullOrEmpty(v.HolderCharacterId) && v.Role == npc.CurrentRole && !string.IsNullOrEmpty(npc.WorkplacePlacementId) && v.WorkplacePlacementId == npc.WorkplacePlacementId))
            {
                vacancies[i] = v with { HolderCharacterId = npc.NpcId };
                npcStates[npcId] = npc with
                {
                    AssignedJobId = v.Id,
                    WorkplacePlacementId = string.IsNullOrEmpty(npc.WorkplacePlacementId) ? v.WorkplacePlacementId : npc.WorkplacePlacementId
                };
                break;
            }
        }
        settlements[st.SettlementId] = WithRefreshedVacancies(st, vacancies);
    }

    private static SettlementRuntimeState WithRefreshedVacancies(SettlementRuntimeState st, List<SettlementVacancyDefinition>? updatedVacancies = null)
    {
        var vacs = updatedVacancies ?? st.Vacancies.ToList();
        var openIds = vacs.Where(v => string.IsNullOrEmpty(v.HolderCharacterId)).Select(v => v.Id).ToList();
        var needed = vacs.FirstOrDefault(v => string.IsNullOrEmpty(v.HolderCharacterId))?.Role;
        return st with
        {
            Vacancies = vacs,
            OpenVacancyIds = openIds,
            NeededRole = needed
        };
    }

    private ulong ComputeNpcSeed(string key, long generationIndex)
    {
        var hash = 14695981039346656037UL;
        void Mix(byte b) { hash ^= b; hash *= 1099511628211UL; }
        for (var i = 0; i < 8; i++) Mix((byte)(seed >> (8 * i)));
        for (var i = 0; i < 8; i++) Mix((byte)((ulong)generationIndex >> (8 * i)));
        foreach (var b in System.Text.Encoding.UTF8.GetBytes(key)) Mix(b);
        return hash;
    }

    private NpcSocialState? ResolveNpcState(string? id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        if (npcStates.TryGetValue(id, out var direct)) return direct;
        return npcStates.Values.FirstOrDefault(s => s.CharacterId == id && s.Alive)
            ?? npcStates.Values.FirstOrDefault(s => s.CharacterId == id);
    }

    private Actor? ResolveNpcActor(NpcSocialState state)
    {
        if (npcActorCache.TryGetValue(state.NpcId, out var cached))
            return cached;

        var found = Find(state.NpcId);
        if (found is null && characters.ContainsKey(state.CharacterId))
        {
            found = actors.FirstOrDefault(a => a.CharacterId == state.CharacterId && a.Alive)
                ?? actors.FirstOrDefault(a => a.CharacterId == state.CharacterId);
        }

        if (found is not null)
            npcActorCache[state.NpcId] = found;
        return found;
    }

    // ---------- Per-Tick Social Simulation & Tiers ----------
    private void UpdateP3Systems(double dt)
    {
        if (Tick % 15 == 0) UpdateSimulationTiers();
        if (Tick % 10 == 0) UpdateNpcSchedules(forceImmediate: false);
        UpdateNpcRoutineMovement(dt);
        if (Tick % 30 == 0) UpdateSocialNeedsAndGoals();
        if (Tick % 60 == 0) UpdateAutonomousSocialLife();
        if (Tick % 15 == 0) UpdateSpawnSources(initial: false);
    }

    private void UpdateSimulationTiers()
    {
        var player = Player;
        foreach (var npcId in npcStates.Keys.ToList())
        {
            var state = npcStates[npcId];
            if (!state.Alive)
            {
                if (state.SimulationTier != "paused")
                    npcStates[npcId] = state with { SimulationTier = "paused" };
                continue;
            }
            var actor = ResolveNpcActor(state);
            if (actor is null)
            {
                if (state.SimulationTier != "distant")
                    npcStates[npcId] = state with { SimulationTier = "distant" };
                continue;
            }
            var dist = Distance(player.X, player.Z, actor.X, actor.Z);
            var tier = dist <= 28.0 ? "active" : dist <= 65.0 ? "nearby" : "distant";
            if (state.SimulationTier != tier)
                npcStates[npcId] = state with { SimulationTier = tier };
        }
    }

    public void SetWorldHour(long targetHour)
    {
        var clamped = ((targetHour % 24) + 24) % 24;
        var currentDay = Math.Max(0, (Tick + hourOffsetTicks) / (24 * TicksPerHour));
        hourOffsetTicks = currentDay * 24 * TicksPerHour + clamped * TicksPerHour - Tick;
        UpdateNpcSchedules(forceImmediate: true);
        UpdateSpawnSources(initial: false);
        Event("info", $"Время мира установлено: {WorldHour:00}:00 (День {WorldDay}).");
    }

    private IReadOnlyList<NpcScheduleEntry> GetScheduleFor(NpcSocialState state)
    {
        if (characters.TryGetValue(state.CharacterId, out var cDef) && cDef.Schedule.Count > 0)
            return cDef.Schedule;
        if (!string.IsNullOrEmpty(state.ArchetypeId) && archetypes.TryGetValue(state.ArchetypeId, out var arch) && arch.DefaultSchedule.Count > 0)
            return arch.DefaultSchedule;
        return [];
    }

    private static bool IsHourInWindow(long hour, long startHour, long endHour)
    {
        if (startHour == endHour) return true;
        if (startHour < endHour) return hour >= startHour && hour < endHour;
        return hour >= startHour || hour < endHour; // Overnight window e.g. 22 -> 6
    }

    private NpcScheduleEntry? FindActiveScheduleEntry(NpcSocialState state, long hour)
    {
        var schedule = GetScheduleFor(state);
        if (schedule.Count == 0) return null;
        return schedule
            .Where(s => IsHourInWindow(hour, s.StartHour, s.EndHour) && s.Conditions.All(Condition))
            .OrderByDescending(s => s.Priority ?? 0)
            .FirstOrDefault();
    }

    private bool IsNpcShopOpen(NpcSocialState state, out long nextOpenHour)
    {
        nextOpenHour = 8;
        var schedule = GetScheduleFor(state);
        if (schedule.Count == 0) return true;
        var shopEntries = schedule.Where(s => s.ShopOpen == true || s.Activity is "shop" or "work").ToList();
        if (shopEntries.Count == 0) return true;
        nextOpenHour = shopEntries.OrderBy(s => ((s.StartHour - WorldHour + 24) % 24)).First().StartHour;
        var current = FindActiveScheduleEntry(state, WorldHour);
        if (current is null) return false;
        if (current.ShopOpen.HasValue) return current.ShopOpen.Value;
        return current.Activity is "shop" or "work";
    }

    private void UpdateNpcSchedules(bool forceImmediate)
    {
        var hour = WorldHour;
        foreach (var npcId in npcStates.Keys.ToList())
        {
            var state = npcStates[npcId];
            if (!state.Alive || state.CurrentGoal == VillageLife) continue; // A village keeps its own hours.

            // Emergency needs override if allowed to break schedule
            if (!forceImmediate && state.Capabilities.CanBreakSchedule && state.AutonomyMode is "autonomous" or "full" or "guided")
            {
                if (state.Needs.Safety < 25)
                {
                    npcStates[npcId] = state with { CurrentGoal = "seek_safety", CurrentActivity = "flee", GoalHoldUntilTick = Tick + 90 };
                    continue;
                }
                if (state.Needs.Hunger > 92)
                {
                    npcStates[npcId] = state with { CurrentGoal = "satisfy_hunger", CurrentActivity = "eat", GoalHoldUntilTick = Tick + 60 };
                    continue;
                }
                if (state.Needs.Fatigue > 95)
                {
                    npcStates[npcId] = state with { CurrentGoal = "recover_fatigue", CurrentActivity = "sleep", GoalHoldUntilTick = Tick + 90 };
                    continue;
                }
            }

            if (!forceImmediate && state.GoalHoldUntilTick > Tick && state.CurrentGoal != "follow_schedule")
                continue;

            var entry = FindActiveScheduleEntry(state, hour);
            if (entry is null)
            {
                if (state.CurrentGoal == "follow_schedule" && state.CurrentActivity != "idle")
                {
                    npcStates[npcId] = state with { CurrentActivity = "idle" };
                }
                continue;
            }

            var targetPlaceId = entry.TargetPlacementId
                ?? (entry.Activity is "work" or "shop" ? state.WorkplacePlacementId : entry.Activity is "sleep" or "rest" ? state.HomePlacementId : null);

            if (!string.IsNullOrEmpty(targetPlaceId) && !placements.ContainsKey(targetPlaceId) && !zones.ContainsKey(targetPlaceId))
            {
                if (missingWorkplaceWarned.Add($"{state.NpcId}:{targetPlaceId}"))
                {
                    Event("warning", $"Место «{targetPlaceId}» для NPC «{state.Name}» недоступно или удалено; NPC переведён в безопасное ожидание.");
                }
                npcStates[npcId] = state with { CurrentGoal = "idle_safe", CurrentActivity = "idle" };
                continue;
            }

            npcStates[npcId] = state with { CurrentGoal = "follow_schedule", CurrentActivity = entry.Activity };

            var actor = ResolveNpcActor(state);
            if (actor is not null && actor.Alive && ResolveScheduleCoordinates(entry, state, out var tx, out var tz))
            {
                actor.HomeX = tx;
                actor.HomeZ = tz;
                if (forceImmediate && state.SimulationTier != "distant" && CanStand(actor, tx, tz))
                {
                    actor.X = tx;
                    actor.Z = tz;
                }
            }
        }
    }

    private bool ResolveScheduleCoordinates(NpcScheduleEntry entry, NpcSocialState state, out double x, out double z)
    {
        x = 0; z = 0;
        var placeId = entry.TargetPlacementId
            ?? (entry.Activity is "work" or "shop" ? state.WorkplacePlacementId : entry.Activity is "sleep" or "rest" ? state.HomePlacementId : null);
        if (!string.IsNullOrEmpty(placeId))
        {
            if (placements.TryGetValue(placeId, out var pl))
            {
                x = pl.Placement.X; z = pl.Placement.Z;
                return true;
            }
            if (zones.TryGetValue(placeId, out var zn))
            {
                x = zn.X; z = zn.Z;
                return true;
            }
        }
        if (!string.IsNullOrEmpty(entry.TargetZoneId) && zones.TryGetValue(entry.TargetZoneId, out var targetZn))
        {
            x = targetZn.X; z = targetZn.Z;
            return true;
        }
        return false;
    }

    private void UpdateNpcRoutineMovement(double dt)
    {
        foreach (var state in npcStates.Values)
        {
            if (!state.Alive || state.SimulationTier == "paused") continue;
            var isDistant = state.SimulationTier == "distant";
            if (isDistant && ((Tick + state.Seed) % 3 != 0)) continue;
            var effectiveDt = isDistant ? dt * 3.0 : dt;

            var actor = ResolveNpcActor(state);
            if (actor is null || !actor.Alive || actor.Team == "hostile" || actor.Action != "idle" || actor.Scared || actor.Quarry is not null || IsBeast(actor) || InTale(actor)) continue; // An animal lives by its own ways.
            if (Indoors(actor) || Attends(actor) || Talking(actor.Id) || actor.JobId is not null || actor.GoesHome && (IsCarpenter(actor) || IsGuard(actor))) continue; // Away at work, or on their own way back.
            var dist = Distance(actor.X, actor.Z, actor.HomeX, actor.HomeZ);
            if (dist > 0.35)
            {
                // Out of a wall or a stall one has got into: such people stood there for ever.
                if (!CanStand(actor, actor.X, actor.Z) && !OutOfThings(actor)) continue;
                // Far from the hero they go straight on, as long as nothing stands in the way; round it by the ordinary way.
                var step = Math.Min(dist, (characters.TryGetValue(state.CharacterId, out var cDef) ? cDef.MoveSpeed : 3.0) * effectiveDt); double nx = actor.X + (actor.HomeX - actor.X) / dist * step, nz = actor.Z + (actor.HomeZ - actor.Z) / dist * step;
                if (isDistant && actor.Way is null && actor.Look is null && CanStand(actor, nx, nz)) (actor.X, actor.Z) = (nx, nz); else GoTo(actor, actor.HomeX, actor.HomeZ, effectiveDt);
            }
        }
    }

    private void UpdateSocialNeedsAndGoals()
    {
        foreach (var npcId in npcStates.Keys.ToList())
        {
            var state = npcStates[npcId];
            if (!state.Alive) continue;
            // Distant tier updates less frequently in aggregated steps
            if (state.SimulationTier == "distant" && (Tick / 30) % 4 != 0) continue;
            var stepScale = state.SimulationTier == "distant" ? 4.0 : 1.0;

            var n = state.Needs;
            var isWorking = state.CurrentActivity is "work" or "shop";

            // Fatigue: Awake +0.12/update (~58 over 16h awake), Sleep -0.8/update (fully recovered in ~8h)
            var fatigueDelta = state.CurrentActivity == "sleep"
                ? -0.8 * stepScale
                : (0.12 + (isWorking ? (state.Personality.Industriousness < 0 ? 0.04 : -0.02) : 0)) * stepScale;
            var fatigue = Math.Clamp(n.Fatigue + fatigueDelta, 0, 100);

            // Hunger: Eat -25.0/update, Awake +0.08/update (~12 between meals)
            var hungerDelta = state.CurrentActivity == "eat"
                ? -25.0 * stepScale
                : 0.08 * stepScale;
            var hunger = Math.Clamp(n.Hunger + hungerDelta, 0, 100);

            // Only the people of a village walk to the water: some three times a day. At home by night there is a jug.
            double? thirst = state.CurrentGoal == VillageLife ? Math.Clamp(ThirstOf(state) + (state.CurrentActivity == "sleep" ? -.6 : isWorking ? .4 : .3) * stepScale, 0, 100) : null;

            // Social need: Socialize +1.5/update, Awake alone -0.06/update
            var socialDelta = state.CurrentActivity == "socialize"
                ? 1.5 * stepScale
                : (state.Personality.Sociability > 30 ? -0.08 : -0.05) * stepScale;
            var social = Math.Clamp(n.Social + socialDelta, 0, 100);

            // Stress: Sleep -1.0/update, Social -0.5/update, forced work +0.5/update
            var stressDelta = state.CurrentActivity == "sleep"
                ? -1.0 * stepScale
                : state.CurrentActivity == "socialize"
                    ? -0.5 * stepScale
                    : (state.AssignmentMode == "forced" ? 0.5 : -0.05) * stepScale;
            var stress = Math.Clamp(n.Stress + stressDelta, 0, 100);

            var income = isWorking
                ? Math.Min(100, n.Income + 0.5 * stepScale)
                : n.Income;

            // Job satisfaction: reflects job preference, assignment mode, industriousness, and greed
            var jobSatisfaction = n.JobSatisfaction;
            if (isWorking)
            {
                var satDelta = state.AssignmentMode == "forced" ? -0.25 : 0.15;
                if (state.PreferredJobs.Contains(state.CurrentRole)) satDelta += 0.20;
                if (state.DislikedJobs.Contains(state.CurrentRole)) satDelta -= 0.35;
                if (state.Personality.Industriousness > 30) satDelta += 0.10;
                if (state.Personality.Greed > 30)
                {
                    if (!string.IsNullOrEmpty(state.SettlementId) && settlements.TryGetValue(state.SettlementId, out var stState))
                    {
                        if (stState.Prosperity >= 70) satDelta += 0.10;
                        else if (stState.Prosperity < 40) satDelta -= 0.15;
                    }
                }
                jobSatisfaction = Math.Clamp(jobSatisfaction + satDelta * stepScale, 5, 100);
            }

            var wellbeing = Math.Clamp(
                (100 - hunger) * 0.20
                + (100 - fatigue) * 0.20
                + n.Safety * 0.15
                + social * 0.15
                + jobSatisfaction * 0.20
                + (100 - stress) * 0.10,
                0, 100);

            npcStates[npcId] = state with
            {
                Needs = n with
                {
                    Fatigue = fatigue,
                    Hunger = hunger,
                    Thirst = thirst,
                    Social = social,
                    Stress = stress,
                    Income = income,
                    JobSatisfaction = jobSatisfaction,
                    Wellbeing = wellbeing
                }
            };
        }

        // Autonomous settlement vacancy evaluation
        foreach (var stId in settlements.Keys.ToList())
        {
            if (settlements[stId].OpenVacancyIds.Count > 0)
            {
                EvaluateSettlementVacancies(stId);
            }
        }
    }

    // ---------- Settlements & Vacancies (P3-010) ----------
    public void ReportSettlementDeficit(string settlementId, string deficitKind, double amount)
    {
        if (!settlements.TryGetValue(settlementId, out var st))
        {
            Event("error", $"Поселение «{settlementId}» не найдено.");
            return;
        }
        var delta = Math.Abs(amount > 0 ? amount : 25);
        string neededRole;
        switch (deficitKind)
        {
            case "food" or "farmer" or "baker":
                st = st with { FoodSupply = Math.Max(0, st.FoodSupply - delta) };
                neededRole = deficitKind == "food" ? "farmer" : deficitKind;
                break;
            case "medicine" or "healer" or "herbalist":
                st = st with { MedicineSupply = Math.Max(0, st.MedicineSupply - delta) };
                neededRole = deficitKind == "medicine" ? "healer" : deficitKind;
                break;
            case "defense" or "guard" or "blacksmith":
                if (IsSettlementProtected(settlementId, out var protReason))
                {
                    Event("quest", protReason);
                    st = st with { DefenseLevel = Math.Max(1.0, st.DefenseLevel - delta) };
                }
                else
                {
                    st = st with { DefenseLevel = Math.Max(0, st.DefenseLevel - delta) };
                    if (st.DefenseLevel <= 0)
                    {
                        settlements[settlementId] = st;
                        CaptureSettlement(settlementId);
                        return;
                    }
                }
                neededRole = deficitKind == "defense" ? "guard" : deficitKind;
                break;
            default:
                st = st with { Prosperity = Math.Max(0, st.Prosperity - delta * 0.5) };
                neededRole = deficitKind;
                break;
        }
        settlements[settlementId] = st;
        EnsureOpenVacancyForRole(settlementId, neededRole);
        EvaluateSettlementVacancies(settlementId);
    }

    public void ResolveSettlementDeficit(string settlementId, string deficitKind, double amount = 25)
    {
        if (!settlements.TryGetValue(settlementId, out var st)) return;
        var delta = Math.Abs(amount > 0 ? amount : 25);
        switch (deficitKind)
        {
            case "food" or "farmer" or "baker":
                st = st with { FoodSupply = Math.Min(100, st.FoodSupply + delta) };
                break;
            case "medicine" or "healer" or "herbalist":
                st = st with { MedicineSupply = Math.Min(100, st.MedicineSupply + delta) };
                break;
            case "defense" or "guard" or "blacksmith":
                st = st with { DefenseLevel = Math.Min(100, st.DefenseLevel + delta) };
                break;
            default:
                st = st with { Prosperity = Math.Min(100, st.Prosperity + delta * 0.5) };
                break;
        }
        settlements[settlementId] = st;

        // DYN-02: If resource deficit is resolved before acceptance, close offered dynamic quests
        foreach (var inst in dynamicQuests.ToList())
        {
            if (quests.TryGetValue(inst.Quest.Id, out var qs) && qs.Status == "offered")
            {
                if (inst.SubjectId.Contains(deficitKind, StringComparison.OrdinalIgnoreCase)
                    || inst.SubjectId.Contains(settlementId, StringComparison.OrdinalIgnoreCase))
                {
                    qs.Status = "unavailable";
                    qs.KnownStatus = "unavailable";
                    Event("quest", $"Заказ «{inst.Quest.Name}» закрыт: дефицит устранён до принятия заказа.");
                }
            }
        }
    }

    private void EnsureOpenVacancyForRole(string settlementId, string role)
    {
        if (!settlements.TryGetValue(settlementId, out var st)) return;
        var vacs = st.Vacancies.ToList();
        if (!vacs.Any(v => v.Role == role && string.IsNullOrEmpty(v.HolderCharacterId)))
        {
            var vacId = $"vac_{role}_{vacs.Count + 1}";
            vacs.Add(new SettlementVacancyDefinition
            {
                Id = vacId,
                Role = role,
                Priority = 80,
                AllowSpawnReplacement = true
            });
        }
        var updated = WithRefreshedVacancies(st, vacs) with { NeededRole = role };
        settlements[settlementId] = updated;
    }

    private void EvaluateSettlementVacancies(string settlementId)
    {
        if (!settlements.TryGetValue(settlementId, out var st)) return;
        st = WithRefreshedVacancies(st);
        settlements[settlementId] = st;
        if (st.OpenVacancyIds.Count == 0) return;

        var candidates = npcStates.Values
            .Where(n => n.Alive && n.SettlementId == st.SettlementId && (n.AutonomyMode is "autonomous" or "full")
                && n.Capabilities.CanChangeJob && !n.Capabilities.IsScriptCritical)
            .ToList();

        foreach (var vac in st.Vacancies.Where(v => string.IsNullOrEmpty(v.HolderCharacterId)).OrderByDescending(v => v.Priority ?? 50).ToList())
        {
            var match = candidates.FirstOrDefault(c =>
                c.CurrentRole != vac.Role
                && !c.DislikedJobs.Contains(vac.Role)
                && (c.PreferredJobs.Contains(vac.Role) || string.IsNullOrEmpty(c.AssignedJobId)));
            if (match is not null)
            {
                AssignVacancy(st.SettlementId, vac.Id, match.NpcId, forced: false);
                candidates.Remove(match);
            }
        }
    }

    public bool AssignVacancy(string settlementId, string vacancyId, string npcId, bool forced)
    {
        if (!settlements.TryGetValue(settlementId, out var st))
        {
            Event("error", $"Поселение «{settlementId}» не найдено.");
            return false;
        }
        var vacs = st.Vacancies.ToList();
        var vacIndex = vacs.FindIndex(v => v.Id == vacancyId || v.Role == vacancyId);
        if (vacIndex < 0)
        {
            Event("error", $"Вакансия «{vacancyId}» не найдена в поселении «{st.Name}».");
            return false;
        }
        var vac = vacs[vacIndex];
        var npc = ResolveNpcState(npcId);
        if (npc is null || !npc.Alive)
        {
            Event("error", $"Житель «{npcId}» не найден или мёртв.");
            return false;
        }

        if (!forced)
        {
            if (!npc.Capabilities.CanChangeJob || npc.Capabilities.IsScriptCritical || npc.DislikedJobs.Contains(vac.Role))
            {
                Event("info", $"{npc.Name} отказывается добровольно занять должность «{vac.Role}».");
                return false;
            }
        }

        // Release previous vacancy if any
        for (var i = 0; i < vacs.Count; i++)
        {
            if (vacs[i].HolderCharacterId == npc.NpcId)
                vacs[i] = vacs[i] with { HolderCharacterId = null };
        }

        vacs[vacIndex] = vac with { HolderCharacterId = npc.NpcId };
        st = WithRefreshedVacancies(st, vacs);

        var updatedNpc = npc with
        {
            SettlementId = settlementId,
            AssignedJobId = vac.Id,
            CurrentRole = vac.Role,
            WorkplacePlacementId = !string.IsNullOrEmpty(vac.WorkplacePlacementId) ? vac.WorkplacePlacementId : npc.WorkplacePlacementId
        };

        if (forced)
        {
            updatedNpc = updatedNpc with
            {
                AssignmentMode = "forced",
                CurrentGoal = "forced_labor",
                Needs = updatedNpc.Needs with
                {
                    JobSatisfaction = Math.Max(0, updatedNpc.Needs.JobSatisfaction - 40),
                    Stress = Math.Min(100, updatedNpc.Needs.Stress + 30),
                    Wellbeing = Math.Max(0, updatedNpc.Needs.Wellbeing - 25)
                }
            };
            npcStates[npc.NpcId] = updatedNpc;
            settlements[settlementId] = st with { Morale = Math.Max(0, st.Morale - 10) };

            RecordNpcMemory(npc.NpcId, "forced_job", vac.Role, $"Принудительно назначен на роль {vac.Role}", importance: 90, pinned: true);
            AdjustRelationship(npc.NpcId, PlayerId, trustDelta: -25, affectionDelta: -20, respectDelta: -15, fearDelta: 15, resentmentDelta: 35, familiarityDelta: 5, forcedKind: "rival");
            if (settlementDefs.TryGetValue(settlementId, out var sDef) && !string.IsNullOrEmpty(sDef.LeaderCharacterId))
            {
                AdjustRelationship(npc.NpcId, sDef.LeaderCharacterId, trustDelta: -25, affectionDelta: -20, respectDelta: -15, fearDelta: 15, resentmentDelta: 35, familiarityDelta: 5, forcedKind: "rival");
            }
            Event("info", $"{npc.Name} принудительно назначен на должность «{vac.Role}» (недовольство выросло).");
        }
        else
        {
            updatedNpc = updatedNpc with
            {
                AssignmentMode = "voluntary",
                CurrentGoal = $"work_as_{vac.Role}",
                Needs = updatedNpc.Needs with
                {
                    JobSatisfaction = Math.Min(100, updatedNpc.Needs.JobSatisfaction + 20),
                    Stress = Math.Max(0, updatedNpc.Needs.Stress - 10),
                    Wellbeing = Math.Min(100, updatedNpc.Needs.Wellbeing + 15)
                }
            };
            npcStates[npc.NpcId] = updatedNpc;
            settlements[settlementId] = st with { Morale = Math.Min(100, st.Morale + 5) };

            RecordNpcMemory(npc.NpcId, "voluntary_job", vac.Role, $"Добровольно занял должность {vac.Role}", importance: 70, pinned: false);
            Event("info", $"{npc.Name} добровольно занял должность «{vac.Role}».");
        }
        UpdateNpcSchedules(forceImmediate: false);
        return true;
    }

    // ---------- Autonomous Social Interactions (P3-008, P3-011, P3-012) ----------
    private void UpdateAutonomousSocialLife()
    {
        var livingNpcs = npcStates.Values.Where(s => s.Alive && s.SimulationTier != "paused").ToList();
        if (livingNpcs.Count < 2) return;

        settlementInteractionsThisTick.Clear();
        List<NpcSocialState>? activeOrNearby = null;
        Dictionary<string, List<NpcSocialState>>? bySettlement = null;

        foreach (var npcA in livingNpcs)
        {
            if (npcA.CurrentActivity is "sleep" or "flee" or "combat") continue;

            // Script-critical and scripted NPCs don't initiate random autonomous chatter unless their schedule explicitly says "socialize"
            var isAFullSim = npcA.AutonomyMode is "autonomous" or "full";
            var isAStrict = npcA.AutonomyMode == "scripted" || npcA.Capabilities.IsScriptCritical;
            if (isAStrict && npcA.CurrentActivity != "socialize") continue;

            if (!npcA.Capabilities.CanFormRelationships && !npcA.Capabilities.CanSpreadRumors) continue;

            // Throttle distant settlements: at most 2 autonomous interactions per settlement per social tick
            if (npcA.SimulationTier == "distant" && !string.IsNullOrEmpty(npcA.SettlementId))
            {
                if (settlementInteractionsThisTick.GetValueOrDefault(npcA.SettlementId) >= 2)
                    continue;
            }

            // Personal interaction cooldown
            if (npcSocialCooldowns.TryGetValue(npcA.NpcId, out var cdA) && Tick < cdA) continue;

            // Sociability personality check: higher sociability -> more frequent interactions
            var sociabilityFactor = (npcA.Personality.Sociability + 100) / 200.0;
            var roll = ((ulong)Tick * 6364136223846793005UL + (ulong)npcA.Seed) % 1000UL / 1000.0;
            if (roll > Math.Clamp(sociabilityFactor * 1.5, 0.20, 0.90)) continue;

            // Lazily build spatial partitions only when needed
            if (activeOrNearby is null)
            {
                activeOrNearby = [];
                bySettlement = new(StringComparer.Ordinal);
                foreach (var s in livingNpcs)
                {
                    if (s.SimulationTier != "distant")
                        activeOrNearby.Add(s);
                    if (!string.IsNullOrEmpty(s.SettlementId))
                    {
                        if (!bySettlement.TryGetValue(s.SettlementId, out var list))
                        {
                            list = [];
                            bySettlement[s.SettlementId] = list;
                        }
                        list.Add(s);
                    }
                }
            }

            var actorA = ResolveNpcActor(npcA);

            // Find candidate partner npcB from relevant partition
            NpcSocialState? chosenB = null;
            var bestScore = double.MinValue;

            IEnumerable<NpcSocialState> candidates;
            if (npcA.SimulationTier != "distant")
            {
                if (!string.IsNullOrEmpty(npcA.SettlementId) && bySettlement!.TryGetValue(npcA.SettlementId, out var peers))
                    candidates = activeOrNearby.Concat(peers).DistinctBy(p => p.NpcId);
                else
                    candidates = activeOrNearby;
            }
            else
            {
                if (!string.IsNullOrEmpty(npcA.SettlementId) && bySettlement!.TryGetValue(npcA.SettlementId, out var peers))
                    candidates = peers;
                else
                    continue; // Distant NPC without settlement cannot interact
            }

            foreach (var npcB in candidates)
            {
                if (npcB.NpcId == npcA.NpcId) continue;
                if (npcB.CurrentActivity is "sleep" or "flee" or "combat") continue;

                var isBFullSim = npcB.AutonomyMode is "autonomous" or "full";
                var isBStrict = npcB.AutonomyMode == "scripted" || npcB.Capabilities.IsScriptCritical;

                // An NPC with full simulation contacts only peers with full simulation
                if (isAFullSim != isBFullSim) continue;

                // Scripted/castle NPCs with strict rules don't get distracted by full-sim villagers unless in socialize window
                if (isBStrict && npcB.CurrentActivity != "socialize") continue;

                if (isAStrict && isBStrict)
                {
                    // Strict story NPCs only converse with peers in the same designated settlement / area
                    if (!string.IsNullOrEmpty(npcA.SettlementId) && npcA.SettlementId != npcB.SettlementId)
                        continue;
                }

                // Mutual pair cooldown
                var pairKey = string.CompareOrdinal(npcA.NpcId, npcB.NpcId) < 0
                    ? $"{npcA.NpcId}:{npcB.NpcId}"
                    : $"{npcB.NpcId}:{npcA.NpcId}";
                if (socialPairCooldowns.TryGetValue(pairKey, out var pairCd) && Tick < pairCd) continue;

                // Proximity or spatial context check
                var inProximity = false;
                if (npcA.SimulationTier != "distant" && npcB.SimulationTier != "distant")
                {
                    var actorB = ResolveNpcActor(npcB);
                    if (actorA is not null && actorB is not null)
                    {
                        var dist = Distance(actorA.X, actorA.Z, actorB.X, actorB.Z);
                        inProximity = dist <= 5.0;
                    }
                }
                else
                {
                    // In distant simulation: must share the same settlement, or same workplace
                    inProximity = !string.IsNullOrEmpty(npcA.SettlementId) && npcA.SettlementId == npcB.SettlementId;
                }

                if (!inProximity) continue;

                var rel = GetRelationship(npcA.NpcId, npcB.NpcId);
                var score = 10.0 + (rel.Affection ?? 0) * 0.2 + (rel.Trust ?? 0) * 0.1;
                if (score > bestScore)
                {
                    bestScore = score;
                    chosenB = npcB;
                }
            }

            if (chosenB is null) continue;

            ExecuteAutonomousInteraction(npcA, chosenB);
            if (!string.IsNullOrEmpty(npcA.SettlementId))
                settlementInteractionsThisTick[npcA.SettlementId] = settlementInteractionsThisTick.GetValueOrDefault(npcA.SettlementId) + 1;
        }
    }

    private void ExecuteAutonomousInteraction(NpcSocialState a, NpcSocialState b)
    {
        var pairKey = string.CompareOrdinal(a.NpcId, b.NpcId) < 0
            ? $"{a.NpcId}:{b.NpcId}"
            : $"{b.NpcId}:{a.NpcId}";

        // In a village people live side by side for years: a word now and then, not a flood.
        var village = a.CurrentGoal == VillageLife || b.CurrentGoal == VillageLife;
        npcSocialCooldowns[a.NpcId] = Tick + (village ? 500 : 90);
        npcSocialCooldowns[b.NpcId] = Tick + (village ? 400 : 60);
        socialPairCooldowns[pairKey] = Tick + (village ? 4 * TicksPerHour : 360);

        var relAB = GetRelationship(a.NpcId, b.NpcId);
        var relBA = GetRelationship(b.NpcId, a.NpcId);

        string kind;
        if ((relAB.Resentment ?? 0) >= 35 || (relBA.Resentment ?? 0) >= 35)
        {
            if (a.Personality.Courage > 20)
                kind = "quarrel";
            else if (a.Personality.Honesty > 25 && a.Personality.Suspicion < 20)
                kind = "reconcile";
            else
                return;
        }
        else if ((relAB.Trust ?? 0) >= 25 && (relAB.Affection ?? 0) >= 35)
        {
            if ((relAB.Affection ?? 0) >= 55 && (relBA.Affection ?? 0) >= 35 && a.Personality.Sociability > 20)
                kind = "romance";
            else
                kind = "befriend";
        }
        else
        {
            kind = "chat";
        }

        if (village) { if (VillageMood(a, b, kind) is not { } mood) return; kind = mood; }
        SayAloud(a, b, kind);

        // Primary interaction
        SocialInteract(a.NpcId, b.NpcId, kind);

        // Reciprocal response from b to a
        switch (kind)
        {
            case "chat":
                var trustDelta = b.Personality.Suspicion > 30 ? 3 : 7;
                if (a.Personality.Honesty > 30) trustDelta += 3;
                AdjustRelationship(b.NpcId, a.NpcId, trustDelta: trustDelta, affectionDelta: 5, familiarityDelta: 15);
                RecordNpcMemory(b.NpcId, "social_chat", a.NpcId, $"Разговор с {a.Name}", importance: 25);
                break;
            case "befriend":
                AdjustRelationship(b.NpcId, a.NpcId, trustDelta: 10, affectionDelta: 12, respectDelta: 5, familiarityDelta: 20);
                RecordNpcMemory(b.NpcId, "social_chat", a.NpcId, $"Дружеская беседа с {a.Name}", importance: 40);
                break;
            case "romance":
                AdjustRelationship(b.NpcId, a.NpcId, trustDelta: 12, affectionDelta: 20, familiarityDelta: 20);
                RecordNpcMemory(b.NpcId, "romance", a.NpcId, $"Взаимная симпатия с {a.Name}", importance: 60, pinned: true);
                break;
            case "quarrel":
                AdjustRelationship(b.NpcId, a.NpcId, trustDelta: -15, affectionDelta: -15, resentmentDelta: 25, familiarityDelta: 10, forcedKind: "rival");
                RecordNpcMemory(b.NpcId, "quarrel", a.NpcId, $"Ссора с {a.Name}", importance: 70, pinned: true);
                break;
            case "reconcile":
                AdjustRelationship(b.NpcId, a.NpcId, trustDelta: 15, affectionDelta: 10, resentmentDelta: -25, familiarityDelta: 10);
                RecordNpcMemory(b.NpcId, "reconcile", a.NpcId, $"Примирение с {a.Name}", importance: 50);
                break;
        }

        if (npcStates.TryGetValue(a.NpcId, out var stateA))
            npcStates[a.NpcId] = stateA with { Needs = stateA.Needs with { Social = Math.Min(100, stateA.Needs.Social + 15) } };
        if (npcStates.TryGetValue(b.NpcId, out var stateB))
            npcStates[b.NpcId] = stateB with { Needs = stateB.Needs with { Social = Math.Min(100, stateB.Needs.Social + 15) } };

        // Rumor propagation in positive social contacts
        if (kind is "chat" or "befriend")
        {
            if (a.Capabilities.CanSpreadRumors && b.Capabilities.CanSpreadRumors)
            {
                if (a.Personality.Curiosity > -30)
                {
                    var aBeliefs = beliefsByNpc.GetValueOrDefault(a.NpcId);
                    var bBeliefs = beliefsByNpc.GetValueOrDefault(b.NpcId);
                    if (aBeliefs is not null && aBeliefs.Count > 0)
                    {
                        var aBelief = aBeliefs.FirstOrDefault(bl => bBeliefs is null || !bBeliefs.Any(otherBl => otherBl.FactId == bl.FactId));
                        if (aBelief is not null)
                        {
                            PropagateRumor(a.NpcId, b.NpcId, aBelief.FactId);
                        }
                    }
                }

                if (b.Personality.Curiosity > -30)
                {
                    var aBeliefs = beliefsByNpc.GetValueOrDefault(a.NpcId);
                    var bBeliefs = beliefsByNpc.GetValueOrDefault(b.NpcId);
                    if (bBeliefs is not null && bBeliefs.Count > 0)
                    {
                        var bBelief = bBeliefs.FirstOrDefault(bl => aBeliefs is null || !aBeliefs.Any(otherBl => otherBl.FactId == bl.FactId));
                        if (bBelief is not null)
                        {
                            PropagateRumor(b.NpcId, a.NpcId, bBelief.FactId);
                        }
                    }
                }
            }
        }
    }

    // ---------- Directed Relationships (P3-011) ----------
    public RelationshipEdge GetRelationship(string fromNpcId, string toNpcId)
    {
        var from = ResolveNpcState(fromNpcId)?.NpcId ?? fromNpcId;
        var to = ResolveNpcState(toNpcId)?.NpcId ?? toNpcId;
        if (relationshipIndexByPair.TryGetValue((from, to), out var idx) && idx < relationships.Count)
            return relationships[idx];
        return new RelationshipEdge
        {
            FromNpcId = from,
            ToNpcId = to,
            Kind = "stranger",
            Trust = 0,
            Affection = 0,
            Respect = 0,
            Fear = 0,
            Resentment = 0,
            Familiarity = 0
        };
    }

    private RelationshipEdge AdjustRelationship(
        string fromNpcId,
        string toNpcId,
        long trustDelta = 0,
        long affectionDelta = 0,
        long respectDelta = 0,
        long fearDelta = 0,
        long resentmentDelta = 0,
        long familiarityDelta = 0,
        string? forcedKind = null)
    {
        var from = ResolveNpcState(fromNpcId)?.NpcId ?? fromNpcId;
        var to = ResolveNpcState(toNpcId)?.NpcId ?? toNpcId;
        var key = (from, to);
        var hasExisting = relationshipIndexByPair.TryGetValue(key, out var idx) && idx < relationships.Count;
        var existing = hasExisting
            ? relationships[idx]
            : new RelationshipEdge { FromNpcId = from, ToNpcId = to, Kind = "stranger" };

        var trust = Math.Clamp((existing.Trust ?? 0) + trustDelta, -100, 100);
        var affection = Math.Clamp((existing.Affection ?? 0) + affectionDelta, -100, 100);
        var respect = Math.Clamp((existing.Respect ?? 0) + respectDelta, -100, 100);
        var fear = Math.Clamp((existing.Fear ?? 0) + fearDelta, 0, 100);
        var resentment = Math.Clamp((existing.Resentment ?? 0) + resentmentDelta, 0, 100);
        var familiarity = Math.Clamp((existing.Familiarity ?? 0) + familiarityDelta, 0, 100);

        var kind = existing.Kind;
        if (!string.IsNullOrEmpty(forcedKind))
        {
            kind = forcedKind!;
        }
        else if (resentment >= 35 || trust <= -35)
        {
            kind = "rival";
        }
        else if (affection >= 65 && trust >= 40)
        {
            kind = "partner";
        }
        else if (trust >= 30 || affection >= 30)
        {
            kind = "friend";
        }
        else if (familiarity >= 15)
        {
            kind = "acquaintance";
        }

        var updated = existing with
        {
            Kind = kind,
            Trust = trust,
            Affection = affection,
            Respect = respect,
            Fear = fear,
            Resentment = resentment,
            Familiarity = familiarity,
            UpdatedAtTick = Tick
        };

        if (hasExisting)
        {
            relationships[idx] = updated;
        }
        else
        {
            relationshipIndexByPair[key] = relationships.Count;
            relationships.Add(updated);
        }

        return updated;
    }

    public void SocialInteract(string fromNpcId, string toNpcId, string kind, string? subjectId = null)
    {
        var from = ResolveNpcState(fromNpcId)?.NpcId ?? fromNpcId;
        var to = ResolveNpcState(toNpcId)?.NpcId ?? toNpcId;
        switch (kind)
        {
            case "chat" or "befriend":
                AdjustRelationship(from, to, trustDelta: 15, affectionDelta: 15, respectDelta: 5, familiarityDelta: 20);
                RecordNpcMemory(from, "social_chat", to, $"Дружеский разговор с {to}", importance: 35, pinned: false);
                break;
            case "romance":
                AdjustRelationship(from, to, trustDelta: 20, affectionDelta: 35, familiarityDelta: 25);
                RecordNpcMemory(from, "romance", to, $"Симпатия к {to}", importance: 75, pinned: true);
                break;
            case "quarrel" or "insult":
                AdjustRelationship(from, to, trustDelta: -30, affectionDelta: -25, respectDelta: -15, resentmentDelta: 40, familiarityDelta: 10, forcedKind: "rival");
                RecordNpcMemory(from, "quarrel", to, $"Ссора с {to}", importance: 80, pinned: true);
                break;
            case "reconcile" or "apologize":
                AdjustRelationship(from, to, trustDelta: 20, affectionDelta: 15, resentmentDelta: -35, familiarityDelta: 10, forcedKind: "acquaintance");
                RecordNpcMemory(from, "reconcile", to, $"Примирение с {to}", importance: 60, pinned: false);
                break;
            case "share_rumor":
                if (!string.IsNullOrEmpty(subjectId))
                {
                    PropagateRumor(from, to, subjectId);
                }
                break;
        }
    }

    // ---------- Memory, Beliefs & Rumors (P3-012) ----------
    public void RecordNpcMemory(string npcId, string kind, string subjectId, string value, long importance = 50, bool pinned = false)
    {
        var resolvedId = ResolveNpcState(npcId)?.NpcId ?? npcId;
        if (!memoriesByNpc.TryGetValue(resolvedId, out var npcList))
        {
            npcList = [];
            memoriesByNpc[resolvedId] = npcList;
        }

        var idx = npcList.FindIndex(m => m.Kind == kind && m.SubjectId == subjectId && !m.Pinned);
        if (idx >= 0 && !pinned)
        {
            var existing = npcList[idx];
            var updated = existing with
            {
                Value = value,
                Tick = Tick,
                Importance = Math.Max(existing.Importance, importance),
                Occurrences = existing.Occurrences + 1
            };
            npcList[idx] = updated;
            var gIdx = npcMemories.FindIndex(m => m.Id == existing.Id);
            if (gIdx >= 0) npcMemories[gIdx] = updated;
            return;
        }

        var newMem = new NpcMemoryFact
        {
            Id = $"mem_{resolvedId}_{++serial}",
            NpcId = resolvedId,
            Kind = kind,
            SubjectId = subjectId,
            Value = value,
            Tick = Tick,
            Importance = Math.Clamp(importance, 0, 100),
            Occurrences = 1,
            Pinned = pinned
        };
        npcList.Add(newMem);
        npcMemories.Add(newMem);

        // Bounded memory cleanup per NPC: never evict pinned memories
        if (npcList.Count > MaxMemoriesPerNpc)
        {
            var victim = npcList
                .Where(m => !m.Pinned)
                .OrderBy(m => m.Importance)
                .ThenBy(m => m.Tick)
                .FirstOrDefault();
            if (victim is not null)
            {
                npcList.Remove(victim);
                npcMemories.Remove(victim);
            }
        }
    }

    public NpcBeliefState RecordNpcBelief(
        string npcId,
        string factId,
        string subjectId,
        string believedValue,
        string channel,
        long confidence = 80,
        string? sourceNpcId = null,
        bool isDistorted = false,
        bool isIntentionalLie = false)
    {
        var resolvedId = ResolveNpcState(npcId)?.NpcId ?? npcId;
        if (!beliefsByNpc.TryGetValue(resolvedId, out var npcList))
        {
            npcList = [];
            beliefsByNpc[resolvedId] = npcList;
        }

        var idx = npcList.FindIndex(b => b.FactId == factId);
        var created = new NpcBeliefState
        {
            NpcId = resolvedId,
            FactId = factId,
            SubjectId = subjectId,
            BelievedValue = believedValue,
            Channel = channel,
            Confidence = Math.Clamp(confidence, 0, 100),
            SourceNpcId = sourceNpcId,
            IsDistorted = isDistorted,
            IsIntentionalLie = isIntentionalLie,
            LearnedAtTick = Tick
        };
        if (idx >= 0)
        {
            var old = npcList[idx];
            npcList[idx] = created;
            var gIdx = npcBeliefs.FindIndex(b => b.NpcId == old.NpcId && b.FactId == old.FactId);
            if (gIdx >= 0) npcBeliefs[gIdx] = created;
        }
        else
        {
            npcList.Add(created);
            npcBeliefs.Add(created);
        }
        return created;
    }

    public bool PropagateRumor(string speakerNpcId, string listenerNpcId, string factId)
    {
        var speaker = ResolveNpcState(speakerNpcId);
        var listener = ResolveNpcState(listenerNpcId);
        var fromId = speaker?.NpcId ?? speakerNpcId;
        var toId = listener?.NpcId ?? listenerNpcId;

        if (speaker is not null && !speaker.Capabilities.CanSpreadRumors) return false;
        var rateKey = $"{fromId}->{toId}:{factId}";
        if (rumorRateLimits.TryGetValue(rateKey, out var nextAllowed) && Tick < nextAllowed) return false;

        var belief = beliefsByNpc.TryGetValue(fromId, out var speakerBeliefs)
            ? speakerBeliefs.FirstOrDefault(b => b.FactId == factId)
            : npcBeliefs.FirstOrDefault(b => b.NpcId == fromId && b.FactId == factId);
        if (belief is null) return false;

        rumorRateLimits[rateKey] = Tick + 60;

        var valueToTell = belief.BelievedValue;
        var distorted = belief.IsDistorted;
        var intentionalLie = false;

        if (speaker is not null && speaker.Capabilities.CanLie)
        {
            var relToSubject = GetRelationship(fromId, belief.SubjectId);
            var relToListener = GetRelationship(fromId, toId);
            if (speaker.Personality.Honesty < -25 || (relToSubject.Resentment ?? 0) >= 30 || (relToListener.Trust ?? 0) < -20)
            {
                valueToTell = belief.BelievedValue.StartsWith("distorted:", StringComparison.Ordinal)
                    ? belief.BelievedValue
                    : $"distorted:{belief.BelievedValue}";
                distorted = true;
                intentionalLie = true;
            }
        }

        var passedConfidence = Math.Max(20, belief.Confidence - (distorted ? 25 : 10));
        RecordNpcBelief(toId, factId, belief.SubjectId, valueToTell, "rumor", passedConfidence, fromId, distorted, intentionalLie);
        RecordNpcMemory(toId, "heard_rumor", belief.SubjectId, valueToTell, importance: 45, pinned: false);
        return true;
    }

    public bool PresentEvidence(string targetNpcId, string factId, string? itemId = null)
    {
        var npc = ResolveNpcState(targetNpcId);
        if (npc is null || !npc.Alive) return false;

        var resolvedFactId = factId;
        if (string.IsNullOrEmpty(resolvedFactId) && !string.IsNullOrEmpty(itemId) && items.TryGetValue(itemId, out var itemDef) && !string.IsNullOrEmpty(itemDef.KnowledgeFactId))
        {
            resolvedFactId = itemDef.KnowledgeFactId;
        }
        var objectiveFact = worldFacts.FirstOrDefault(f => f.Id == resolvedFactId || f.SubjectId == resolvedFactId);
        var truthValue = objectiveFact?.Value ?? "verified_truth";
        var subjectId = objectiveFact?.SubjectId ?? resolvedFactId;

        RecordNpcBelief(npc.NpcId, objectiveFact?.Id ?? resolvedFactId, subjectId, truthValue, "evidence", confidence: 100, sourceNpcId: PlayerId, isDistorted: false, isIntentionalLie: false);
        RecordNpcMemory(npc.NpcId, "evidence_presented", subjectId, truthValue, importance: 90, pinned: true);
        AdjustRelationship(npc.NpcId, PlayerId, trustDelta: 15, respectDelta: 10, resentmentDelta: -20);
        Event("dialogue", $"{npc.Name} изучает улику и меняет своё убеждение о «{subjectId}».");
        RecheckQuests();
        return true;
    }

    private void RecordLocalWitnessedWorldFact(WorldFactState fact, double eventX, double eventZ)
    {
        foreach (var state in npcStates.Values)
        {
            if (!state.Alive) continue;
            var actor = ResolveNpcActor(state);
            if (actor is null) continue;
            if (Distance(actor.X, actor.Z, eventX, eventZ) <= 20.0)
            {
                RecordNpcBelief(state.NpcId, fact.Id, fact.SubjectId, fact.Value, "direct_observation", confidence: 100);
                RecordNpcMemory(state.NpcId, fact.Kind, fact.SubjectId, fact.Value, importance: 85, pinned: true);
            }
        }
    }

    // ---------- Authored Dialogue Graph & Contextual Templates (P3-004) ----------
    public bool StartDialogue(string? npcIdOrCharId, string? explicitDialogueId = null)
    {
        var npcState = ResolveNpcState(npcIdOrCharId);
        var charId = npcState?.CharacterId ?? npcIdOrCharId ?? "";
        characters.TryGetValue(charId, out var cDef);
        var speakerName = npcState?.Name ?? cDef?.Name ?? charId;
        var speakerId = npcState?.NpcId ?? charId;

        DialogueDefinition? dlg = null;
        if (!string.IsNullOrEmpty(explicitDialogueId) && dialogues.TryGetValue(explicitDialogueId, out var foundExplicit))
        {
            dlg = foundExplicit;
        }
        else if (cDef is not null)
        {
            foreach (var dId in cDef.DialogueIds)
            {
                if (dialogues.TryGetValue(dId, out var candidate) && EvaluateDialogueConditions(candidate.Conditions, speakerId)) { dlg = candidate; break; }
            }
            dlg ??= dialogues.Values.FirstOrDefault(d => d.NpcCharacterId == cDef.Id && EvaluateDialogueConditions(d.Conditions, speakerId));
        }

        // Check if NPC's shop/work is closed by schedule when no authored dialogue handles it
        var shopOpen = npcState is null || IsNpcShopOpen(npcState, out _);
        long nextOpenHour = 8;
        if (npcState is not null) IsNpcShopOpen(npcState, out nextOpenHour);

        if (dlg is null)
        {
            if (!shopOpen)
            {
                var closedLine = $"Сегодня лавка закрыта. Приходи в {nextOpenHour:00}:00.";
                Event("dialogue", $"{speakerName}: {closedLine}");
                return false;
            }
            return false;
        }

        var startNode = ResolveDialogueNode(dlg, dlg.StartNodeId, speakerId);
        if (startNode is null)
        {
            if (!shopOpen)
            {
                Event("dialogue", $"{speakerName}: Сегодня лавка закрыта. Приходи в {nextOpenHour:00}:00.");
            }
            return false;
        }

        activeDialogue = null; talkNear = false;
        EnterDialogueNode(dlg, startNode, speakerId, speakerName, cDef?.AssetId);
        // Whoever is spoken to turns to the hero. A talk begun from afar by an event does not end because the hero is far.
        if (Talker(speakerId) is { } near && Distance(Player, near) <= ShopReach) { talkNear = true; Face(near, Player.X, Player.Z); Face(Player, near.X, near.Z); }
        return true;
    }

    /// <summary>The one answer to a line that only leads to the next one.</summary>
    public const string NextLine = "next_line";
    private bool talkNear;
    private Actor? Talker(string speakerId) => actors.FirstOrDefault(a => a.Id != PlayerId && a.Alive && (a.Id == speakerId || a.CharacterId == (ResolveNpcState(speakerId)?.CharacterId ?? speakerId)));
    /// <summary>The time for an answer is over: the author's own way on for one who says nothing, else the talk ends.</summary>
    private void KeptSilent(ActiveDialogueState talk)
    {
        var silent = dialogues.GetValueOrDefault(talk.DialogueId)?.Nodes.FirstOrDefault(n => n.Id == talk.NodeId)?.SilentChoiceId;
        if (string.IsNullOrEmpty(silent)) { activeDialogue = null; talkNear = false; Event("info", "Вы промолчали."); return; }
        ChooseDialogue(talk.DialogueId, silent); if (ReferenceEquals(activeDialogue, null) || activeDialogue.NodeId != talk.NodeId) return; activeDialogue = null; talkNear = false; // that answer was not to be had
    }
    /// <summary>A talk goes on while the hero stands by the one spoken to.</summary>
    private void KeepTalk()
    {
        if (activeDialogue is { AnswerLeft: { } left } asked) { if ((left -= TickSeconds) > 0) activeDialogue = asked with { AnswerLeft = left }; else { KeptSilent(asked); return; } }
        if (activeDialogue is not { } talk || !talkNear) return;
        if (Player.Alive && Talker(talk.NpcId) is { } npc && Distance(Player, npc) <= ShopReach) return;
        activeDialogue = null; talkNear = false; Event("info", "Разговор прерван.");
    }

    private DialogueNode? ResolveDialogueNode(DialogueDefinition dlg, string nodeId, string speakerId)
    {
        var node = dlg.Nodes.FirstOrDefault(n => n.Id == nodeId);
        if (node is null) return null;
        if (EvaluateDialogueConditions(node.Conditions, speakerId)) return node;

        // If the requested node's conditions fail, check if another root/fallback node in the dialogue passes
        var alt = dlg.Nodes.FirstOrDefault(n => n.Id != nodeId && n.Conditions.Count > 0 && EvaluateDialogueConditions(n.Conditions, speakerId))
            ?? dlg.Nodes.FirstOrDefault(n => n.Id != nodeId && n.Conditions.Count == 0);
        return alt ?? node;
    }

    private void EnterDialogueNode(DialogueDefinition dlg, DialogueNode node, string speakerId, string speakerName, string? portraitAssetId)
    {
        // Follow automatic chain transitions if node has no choices, is not terminal, and has a valid NextNodeId
        var current = node;
        var guard = 0; var leads = false;
        while (guard++ < 16)
        {
            ApplyEffects(current.OnEnterEffects, dlg.Id, $"node-{current.Id}");
            if (current.Choices.Count == 0 && current.IsTerminal != true && !string.IsNullOrEmpty(current.NextNodeId))
            {
                var next = dlg.Nodes.FirstOrDefault(n => n.Id == current.NextNodeId);
                if (next is not null && EvaluateDialogueConditions(next.Conditions, speakerId))
                {
                    // Words are heard one line after another; only a silent node is passed by.
                    if (!string.IsNullOrWhiteSpace(current.Text)) { leads = true; break; }
                    current = next;
                    continue;
                }
            }
            break;
        }

        var useFallback = !EvaluateDialogueConditions(current.Conditions, speakerId);
        var rawText = useFallback && !string.IsNullOrEmpty(current.FallbackText) ? current.FallbackText! : current.Text;
        var renderedText = FormatContextualDialogueText(rawText, current.FallbackText, speakerId, speakerName);

        var choicesView = new List<ActiveDialogueChoiceView>();
        foreach (var ch in current.Choices)
        {
            if (ch.VisibilityConditions.Count > 0 && !EvaluateDialogueConditions(ch.VisibilityConditions, speakerId))
                continue;
            var ok = EvaluateDialogueConditions(ch.Conditions, speakerId);
            if (!ok && ch.ShowWhenUnavailable != true && string.IsNullOrEmpty(ch.LockedReason))
                continue;
            choicesView.Add(new ActiveDialogueChoiceView
            {
                Id = ch.Id,
                Text = FormatContextualDialogueText(ch.Text, null, speakerId, speakerName),
                Available = ok,
                LockedReason = ok ? null : (ch.LockedReason ?? "Не выполнены условия"),
                ActionType = ch.ActionType
            });
        }

        if (leads) choicesView.Add(new ActiveDialogueChoiceView { Id = NextLine, Text = "Дальше", Available = true });

        // Who says it: the one spoken to, the hero, the author's voice, or someone else who joins the talk with their first line.
        var npcCharacter = ResolveNpcState(speakerId)?.CharacterId ?? speakerId;
        var says = current.Speaker switch { "player" => PlayerId, "npc" => string.IsNullOrEmpty(current.SpeakerCharacterId) ? npcCharacter : current.SpeakerCharacterId!, _ => null };
        var saysName = says is null ? "" : says == PlayerId ? characters[Player.CharacterId].Name : says == npcCharacter ? speakerName : characters.TryGetValue(says, out var other) ? other.Name : says;
        List<string> present = activeDialogue is { } before && before.DialogueId == dlg.Id && before.NpcId == speakerId && before.Participants.Count > 0 ? [.. before.Participants] : [npcCharacter];
        if (says is not null && says != PlayerId && !present.Contains(says)) present.Add(says);

        activeDialogue = new ActiveDialogueState
        {
            DialogueId = dlg.Id,
            NodeId = current.Id,
            NpcId = speakerId,
            SpeakerId = says,
            SpeakerName = saysName,
            Participants = present,
            PortraitAssetId = portraitAssetId,
            Text = renderedText, Emotion = says is null ? null : Emotions.Of(renderedText, current.Emotion),
            AnswerSeconds = choicesView.Count > 0 ? current.AnswerSeconds : null, AnswerLeft = choicesView.Count > 0 ? current.AnswerSeconds : null,
            Choices = choicesView
        };

        Event("dialogue", saysName.Length > 0 ? $"{saysName}: {renderedText}" : renderedText);
    }

    public void ChooseDialogue(string? dialogueId, string? choiceId)
    {
        if (activeDialogue is null || string.IsNullOrEmpty(choiceId)) return;
        if (!string.IsNullOrEmpty(dialogueId) && activeDialogue.DialogueId != dialogueId) return;
        if (activeDialogue.DialogueId == LawTalk) { AnswerLaw(choiceId); return; } if (activeDialogue.DialogueId == HostTalk) { AnswerHost(choiceId); return; } if (activeDialogue.DialogueId == StableTalk) { AnswerGroom(choiceId); return; }
        if (activeDialogue.DialogueId == TheftTalk) { AnswerTheft(choiceId); return; } if (activeDialogue.DialogueId == HelpTalk) { AnswerWork(choiceId); return; } if (activeDialogue.DialogueId == ArenaTalk) { AnswerFight(choiceId); return; }
        if (activeDialogue.DialogueId == SearchTalk) { AnswerSearch(choiceId); return; } if (activeDialogue.DialogueId == ThingTalk) { AnswerThing(choiceId); return; } if (activeDialogue.DialogueId == CraftTalk) { AnswerCraft(choiceId); return; }
        if (!dialogues.TryGetValue(activeDialogue.DialogueId, out var dlg)) { activeDialogue = null; return; }
        var node = dlg.Nodes.FirstOrDefault(n => n.Id == activeDialogue.NodeId);
        if (choiceId == NextLine && node is { Choices.Count: 0 })
        {
            var npcId = activeDialogue.NpcId;
            if (dlg.Nodes.FirstOrDefault(n => n.Id == node.NextNodeId) is { } following && EvaluateDialogueConditions(following.Conditions, npcId)) EnterDialogueNode(dlg, following, npcId, TalkerName(npcId), activeDialogue.PortraitAssetId);
            else activeDialogue = null;
            return;
        }
        var choice = node?.Choices.FirstOrDefault(c => c.Id == choiceId);
        if (node is null || choice is null) return;

        var speakerId = activeDialogue.NpcId;
        var speakerName = TalkerName(speakerId);
        var portraitId = activeDialogue.PortraitAssetId;

        if (!EvaluateDialogueConditions(choice.Conditions, speakerId))
        {
            Event("error", choice.LockedReason ?? "Этот вариант ответа сейчас недоступен.");
            return;
        }

        ApplyEffects(choice.Effects, dlg.Id, $"choice-{node.Id}-{choice.Id}");
        QuestEvent("choice", choice.Id);
        if (ResolveNpcState(speakerId) is { } stNpc)
        {
            QuestEvent("talk", stNpc.CharacterId);
        }

        switch (choice.ActionType)
        {
            case "start_quest":
                if (!string.IsNullOrEmpty(choice.ActionTargetId) && FindQuestDefinition(choice.ActionTargetId) is { } qStart && CanStart(qStart))
                    StartQuest(qStart, speakerName);
                break;
            case "offer_quest":
                if (!string.IsNullOrEmpty(choice.ActionTargetId) && FindQuestDefinition(choice.ActionTargetId) is { } qOffer && CanStart(qOffer))
                    OfferQuest(qOffer, speakerName);
                break;
            case "complete_quest":
                if (!string.IsNullOrEmpty(choice.ActionTargetId) && FindQuestDefinition(choice.ActionTargetId) is { } qComp && quests.TryGetValue(qComp.Id, out var qsComp))
                    CompleteWithOutcome(qComp, qsComp, null, "completed");
                break;
            case "share_rumor":
                ShareRumorInDialogue(speakerId);
                break;
            case "present_evidence":
                if (!string.IsNullOrEmpty(choice.ActionTargetId))
                    PresentEvidence(speakerId, choice.ActionTargetId);
                break;
            case "open_shop":
                if (ResolveNpcState(speakerId) is { } shopNpc && !IsNpcShopOpen(shopNpc, out var openAt))
                {
                    Event("dialogue", $"{speakerName}: Сегодня лавка закрыта. Приходи в {openAt:00}:00.");
                }
                else if (actors.FirstOrDefault(a => a.Alive && (a.Id == speakerId || a.CharacterId == speakerId) && characters[a.CharacterId].ShopItemIds.Count > 0) is { } trader)
                {
                    OpenShop(trader);
                }
                else
                {
                    Event("dialogue", $"{speakerName}: Посмотри мои товары.");
                }
                break;
            case "open_mine" or "change_citizenship" or "open_custom_ui":
                Event("info", $"Действие «{choice.ActionType}» зарезервировано для следующей фазы.");
                break;
            case "close":
                activeDialogue = null;
                return;
        }

        if (string.IsNullOrEmpty(choice.NextNodeId))
        {
            activeDialogue = null;
            return;
        }

        var nextNode = dlg.Nodes.FirstOrDefault(n => n.Id == choice.NextNodeId);
        if (nextNode is null)
        {
            activeDialogue = null;
            return;
        }

        EnterDialogueNode(dlg, nextNode, speakerId, speakerName, portraitId);
    }

    private string TalkerName(string npcId) => ResolveNpcState(npcId)?.Name ?? (characters.TryGetValue(npcId, out var known) ? known.Name : npcId);

    private void ShareRumorInDialogue(string speakerId)
    {
        var belief = npcBeliefs.Where(b => b.NpcId == speakerId).OrderByDescending(b => b.LearnedAtTick).FirstOrDefault();
        if (belief is not null && !heroKnowledge.Any(k => k.FactId == belief.FactId))
        {
            GrantKnowledge(belief.FactId, "rumor");
        }
    }

    private string FormatContextualDialogueText(string template, string? fallbackText, string speakerId, string speakerName)
    {
        if (string.IsNullOrEmpty(template)) return fallbackText ?? "…";
        if (!template.Contains('{')) return template;

        var npc = ResolveNpcState(speakerId);
        var rel = GetRelationship(speakerId, PlayerId);
        var greeting = (rel.Resentment ?? 0) >= 30 || (rel.Trust ?? 0) <= -20
            ? "Чего тебе нужно"
            : (rel.Trust ?? 0) >= 30 || (rel.Affection ?? 0) >= 30
                ? "Рад видеть тебя, друг"
                : (rel.Familiarity ?? 0) >= 15
                    ? "Здравствуй, знакомый"
                    : "Приветствую, путник";

        // Speaker-isolated rumor lookup: ONLY what this specific NPC believes or remembers!
        var speakerBelief = npcBeliefs
            .Where(b => b.NpcId == (npc?.NpcId ?? speakerId))
            .OrderByDescending(b => b.LearnedAtTick)
            .FirstOrDefault();
        var speakerMem = npcMemories
            .Where(m => m.NpcId == (npc?.NpcId ?? speakerId))
            .OrderByDescending(m => m.Importance)
            .ThenByDescending(m => m.Tick)
            .FirstOrDefault();

        var hasRumor = speakerBelief is not null || speakerMem is not null;
        if ((template.Contains("{rumor.subject}", StringComparison.Ordinal) || template.Contains("{rumor.when}", StringComparison.Ordinal)) && !hasRumor)
        {
            if (!string.IsNullOrEmpty(fallbackText))
            {
                return FormatContextualDialogueText(fallbackText!, null, speakerId, speakerName);
            }
        }

        var rumorSubject = speakerBelief is not null
            ? $"{speakerBelief.SubjectId} ({speakerBelief.BelievedValue})"
            : speakerMem is not null
                ? $"{speakerMem.SubjectId} ({speakerMem.Value})"
                : "спокойной жизни в округе";
        var rumorTick = speakerBelief?.LearnedAtTick ?? speakerMem?.Tick ?? Tick;
        var rumorWhen = Tick - rumorTick < TicksPerHour ? "совсем недавно" : "сегодня";

        long nextOpen = 8;
        if (npc is not null) IsNpcShopOpen(npc, out nextOpen);

        SettlementRuntimeState? st = null;
        if (npc?.SettlementId is { Length: > 0 } stId) settlements.TryGetValue(stId, out st);
        st ??= settlements.Values.FirstOrDefault();
        var neededJob = st?.NeededRole ?? st?.Vacancies.FirstOrDefault(v => string.IsNullOrEmpty(v.HolderCharacterId))?.Role;
        if (template.Contains("{settlement.needed_job}", StringComparison.Ordinal) && string.IsNullOrEmpty(neededJob) && !string.IsNullOrEmpty(fallbackText))
        {
            return FormatContextualDialogueText(fallbackText!, null, speakerId, speakerName);
        }

        var playerName = characters.TryGetValue(Player.CharacterId, out var pDef) ? pDef.Name : "Герой";
        var result = template
            .Replace("{speaker.name}", speakerName, StringComparison.Ordinal)
            .Replace("{player.name}", playerName, StringComparison.Ordinal)
            .Replace("{relationship.greeting}", greeting, StringComparison.Ordinal)
            .Replace("{rumor.subject}", rumorSubject, StringComparison.Ordinal)
            .Replace("{rumor.when}", rumorWhen, StringComparison.Ordinal)
            .Replace("{shop.next_open_time}", nextOpen.ToString("00"), StringComparison.Ordinal)
            .Replace("{settlement.needed_job}", neededJob ?? "помощник", StringComparison.Ordinal)
            .Replace("{settlement.name}", st?.Name ?? "поселение", StringComparison.Ordinal)
            .Replace("{world.hour}", WorldHour.ToString("00"), StringComparison.Ordinal)
            .Replace("{world.day}", WorldDay.ToString(), StringComparison.Ordinal)
            .Replace("{npc.role}", npc?.CurrentRole ?? "житель", StringComparison.Ordinal)
            .Replace("{npc.job}", npc?.AssignedJobId ?? npc?.CurrentRole ?? "свободный", StringComparison.Ordinal);

        // Safety net: never leak raw {placeholder} to player UI
        while (result.IndexOf('{') is >= 0 and var start)
        {
            var end = result.IndexOf('}', start + 1);
            if (end < 0) break;
            if (!string.IsNullOrEmpty(fallbackText) && fallbackText != template)
                return FormatContextualDialogueText(fallbackText!, null, speakerId, speakerName);
            result = result[..start] + "…" + result[(end + 1)..];
        }
        return result;
    }

    private bool EvaluateDialogueConditions(IReadOnlyList<QuestCondition> conds, string speakerId)
    {
        foreach (var c in conds)
        {
            if (!ConditionWithSpeaker(c, speakerId)) return false;
        }
        return true;
    }

    private bool ConditionWithSpeaker(QuestCondition c, string? defaultSpeakerId = null)
    {
        var subjId = !string.IsNullOrEmpty(c.SecondaryId) ? c.SecondaryId! : (defaultSpeakerId ?? c.TargetId ?? "");
        switch (c.Type)
        {
            case "worldHourBetween":
            case "timeOfDayBetween":
                var startH = (long)(c.Value ?? 0);
                var endH = long.TryParse(c.ExpectedValue, out var parsedEnd) ? parsedEnd : 24L;
                return IsHourInWindow(WorldHour, startH, endH);
            case "npcActivityIs":
                var actNpc = ResolveNpcState(c.TargetId ?? defaultSpeakerId);
                return actNpc is not null && actNpc.CurrentActivity == (c.ExpectedValue ?? "");
            case "npcGoalIs":
                var goalNpc = ResolveNpcState(c.TargetId ?? defaultSpeakerId);
                return goalNpc is not null && goalNpc.CurrentGoal == (c.ExpectedValue ?? "");
            case "npcRoleIs":
                var roleNpc = ResolveNpcState(c.TargetId ?? defaultSpeakerId);
                return roleNpc is not null && roleNpc.CurrentRole == (c.ExpectedValue ?? "");
            case "npcRelationshipMin":
            case "relationshipAtLeast":
                var relMin = GetRelationship(c.TargetId ?? defaultSpeakerId ?? "", string.IsNullOrEmpty(c.SecondaryId) ? PlayerId : c.SecondaryId!);
                var metricMin = GetRelationshipMetric(relMin, c.ExpectedValue);
                return metricMin >= (c.Value ?? 0);
            case "npcRelationshipMax":
                var relMax = GetRelationship(c.TargetId ?? defaultSpeakerId ?? "", string.IsNullOrEmpty(c.SecondaryId) ? PlayerId : c.SecondaryId!);
                var metricMax = GetRelationshipMetric(relMax, c.ExpectedValue);
                return metricMax <= (c.Value ?? 0);
            case "npcRelationshipKind":
                var relK = GetRelationship(c.TargetId ?? defaultSpeakerId ?? "", string.IsNullOrEmpty(c.SecondaryId) ? PlayerId : c.SecondaryId!);
                return relK.Kind == (c.ExpectedValue ?? "");
            case "npcHasMemory":
            case "npcKnowsFact":
                var memNpc = ResolveNpcState(subjId)?.NpcId ?? subjId;
                return npcMemories.Any(m => m.NpcId == memNpc && (m.SubjectId == c.TargetId || m.Kind == c.TargetId)
                    && (string.IsNullOrEmpty(c.ExpectedValue) || m.Value == c.ExpectedValue));
            case "npcBelieves":
            case "npcBelievesFact":
                var belNpc = ResolveNpcState(subjId)?.NpcId ?? subjId;
                return npcBeliefs.Any(b => b.NpcId == belNpc && (b.FactId == c.TargetId || b.SubjectId == c.TargetId)
                    && (string.IsNullOrEmpty(c.ExpectedValue) || b.BelievedValue == c.ExpectedValue)
                    && b.Confidence >= (long)(c.Value ?? 1));
            case "npcNotBelieves":
                var notBelNpc = ResolveNpcState(subjId)?.NpcId ?? subjId;
                return !npcBeliefs.Any(b => b.NpcId == notBelNpc && (b.FactId == c.TargetId || b.SubjectId == c.TargetId)
                    && (string.IsNullOrEmpty(c.ExpectedValue) || b.BelievedValue == c.ExpectedValue));
            case "settlementHasVacancy":
                return settlements.TryGetValue(c.TargetId ?? "", out var stVac)
                    && (string.IsNullOrEmpty(c.ExpectedValue)
                        ? stVac.OpenVacancyIds.Count > 0
                        : stVac.Vacancies.Any(v => v.Role == c.ExpectedValue && string.IsNullOrEmpty(v.HolderCharacterId)));
            case "settlementNeedBelow":
                if (!settlements.TryGetValue(c.TargetId ?? "", out var stNeed)) return false;
                var metric = (c.ExpectedValue ?? "food") switch
                {
                    "food" => stNeed.FoodSupply,
                    "medicine" => stNeed.MedicineSupply,
                    "defense" => stNeed.DefenseLevel,
                    "morale" => stNeed.Morale,
                    _ => stNeed.Prosperity
                };
                return metric < (c.Value ?? 50);
            case "spawnSourceActive":
                return spawnLedgers.TryGetValue(c.TargetId ?? "", out var ledAct) && ledAct.Enabled && ledAct.ActiveActorIds.Count > 0;
            case "spawnSourceCleared":
                return spawnLedgers.TryGetValue(c.TargetId ?? "", out var ledClr) && ledClr.ActiveActorIds.Count == 0 && ledClr.TotalSpawned > 0;
            case "questUnavailable":
                return quests.TryGetValue(c.TargetId ?? "", out var unavailable) && unavailable.Status == "unavailable";
            case "zoneNotDiscovered":
                return !discoveredZones.Contains(c.TargetId ?? "");
            case "worldFact":
                return HasWorldFact(c);
            case "notWorldFact":
                return !HasWorldFact(c);
            case "heroKnowledge":
                return heroKnowledge.Any(k => k.FactId == (c.TargetId ?? ""));
            case "notHeroKnowledge":
                return heroKnowledge.All(k => k.FactId != (c.TargetId ?? ""));
            case "weatherIs":
                return (c.ExpectedValue ?? c.TargetId) is "clear" ? Rain < .2 : Rain >= .2;
            case "clockAfterTick":
                return Tick >= (long)(c.Value ?? 0);
            case "clockBeforeTick":
                return Tick < (long)(c.Value ?? 0);
            case "shopIsOpen":
                return ResolveNpcState(c.TargetId ?? defaultSpeakerId) is { } shopkeeper && IsNpcShopOpen(shopkeeper, out _);
            default:
                // Never back into Condition: an unknown type must be false, not an endless loop that kills the process.
                return PlainCondition(c) ?? false;
        }
    }

    private bool HasWorldFact(QuestCondition c) =>
        worldFacts.Any(f => (f.Id == c.TargetId || f.Kind == c.TargetId)
            && (string.IsNullOrEmpty(c.ExpectedValue) || f.Value == c.ExpectedValue));

    private static long GetRelationshipMetric(RelationshipEdge rel, string? metricName) => (metricName ?? "trust") switch
    {
        "affection" => rel.Affection ?? 0,
        "respect" => rel.Respect ?? 0,
        "fear" => rel.Fear ?? 0,
        "resentment" => rel.Resentment ?? 0,
        "familiarity" => rel.Familiarity ?? 0,
        _ => rel.Trust ?? 0
    };

    // ---------- Mortality, Permanent Resident Death, Replacement & Spawn Sources (P3-013, P3-014) ----------
    private void HandleActorMortalityAndRespawn(Actor actor, CharacterDefinition character)
    {
        if (actor.ArenaRunId is not null || actor.HabitatId is not null)
        {
            actor.Respawn = 0;
            return;
        }

        var social = ResolveNpcState(actor.Id) ?? (actor.PlacementId is not null ? ResolveNpcState(actor.CharacterId) : null);
        var npcId = social?.NpcId ?? actor.Id;

        var policy = social?.MortalityPolicy
            ?? character.MortalityPolicy
            ?? (character.Role == "hostile" ? "timed_respawn" : "permanent_death");
        if (HasPermanentLossPolicy(actor.CharacterId))
        {
            policy = "permanent_death";
        }

        // Notify spawn ledger if this actor came from a SpawnSource
        SpawnLedgerEntry? sourceLedger = null;
        foreach (var srcId in spawnLedgers.Keys.ToList())
        {
            var ledger = spawnLedgers[srcId];
            if (ledger.ActiveActorIds.Contains(actor.Id))
            {
                var remaining = ledger.ActiveActorIds.Where(id => id != actor.Id).ToList();
                sourceLedger = ledger with
                {
                    ActiveActorIds = remaining,
                    TotalDeaths = ledger.TotalDeaths + 1,
                    LastDeathTick = Tick
                };
                spawnLedgers[srcId] = sourceLedger;
                break;
            }
        }

        // Permanent residents / non-hostile citizens never resurrect with the same npcId!
        if (policy is "permanent_death" or "spawn_replacement" || (character.Role != "hostile" && policy != "timed_respawn" && policy != "conditional_respawn"))
        {
            actor.Respawn = 0;
            permanentDeadNpcIds.Add(npcId);
            permanentDeadNpcIds.Add(actor.Id);
            if (social is not null)
            {
                var deadState = social with
                {
                    Alive = false,
                    CurrentActivity = "dead",
                    CurrentGoal = "dead",
                    SimulationTier = "paused"
                };
                npcStates[social.NpcId] = deadState;
                HandleResidentDeathInSettlement(deadState, character, forceReplacement: policy == "spawn_replacement");
            }
            return;
        }

        // If managed by a SpawnSource, the SpawnSource controls respawn delay & conditions
        if (sourceLedger is not null && spawnSourceDefs.TryGetValue(sourceLedger.SourceId, out var spDef))
        {
            actor.Respawn = 0;
            var delaySeconds = spDef.RespawnDelaySeconds ?? spDef.CooldownSeconds;
            var nextTick = Math.Max(sourceLedger.NextSpawnTick ?? 0, Tick + (long)Math.Round(delaySeconds / TickSeconds));
            var updatedLedger = sourceLedger with { NextSpawnTick = nextTick };
            if (spDef.RespawnPolicy == "never")
            {
                updatedLedger = updatedLedger with { Enabled = false, LastStatusReason = "respawn_disabled" };
            }
            spawnLedgers[sourceLedger.SourceId] = updatedLedger;
            return;
        }

        // Standalone hostile enemy respawn
        if (policy == "script_controlled")
        {
            actor.Respawn = 0;
            return;
        }
        actor.Respawn = character.RespawnSeconds ?? 90;
    }

    private void HandleResidentDeathInSettlement(NpcSocialState deadNpc, CharacterDefinition templateChar, bool forceReplacement)
    {
        if (string.IsNullOrEmpty(deadNpc.SettlementId) || !settlements.TryGetValue(deadNpc.SettlementId, out var st))
            return;

        var vacs = st.Vacancies.ToList();
        SettlementVacancyDefinition? openedVacancy = null;
        for (var i = 0; i < vacs.Count; i++)
        {
            var v = vacs[i];
            if (v.HolderCharacterId == deadNpc.NpcId || v.HolderCharacterId == deadNpc.CharacterId)
            {
                openedVacancy = v with { HolderCharacterId = null };
                vacs[i] = openedVacancy;
                break;
            }
        }

        if (openedVacancy is null && !string.IsNullOrEmpty(deadNpc.CurrentRole) && deadNpc.CurrentRole != "neutral")
        {
            openedVacancy = new SettlementVacancyDefinition
            {
                Id = $"vac_{deadNpc.CurrentRole}_{++serial}",
                Role = deadNpc.CurrentRole,
                WorkplacePlacementId = deadNpc.WorkplacePlacementId,
                Priority = 75,
                AllowSpawnReplacement = forceReplacement
            };
            vacs.Add(openedVacancy);
        }

        st = WithRefreshedVacancies(st, vacs) with { Morale = Math.Max(0, st.Morale - 10) };
        settlements[st.SettlementId] = st;

        settlementDefs.TryGetValue(st.SettlementId, out var sDef);
        var shouldSpawnReplacement = forceReplacement
            || (openedVacancy?.AllowSpawnReplacement == true && sDef?.AllowAutomaticReplacement != false);

        if (shouldSpawnReplacement && openedVacancy is not null)
        {
            SpawnReplacementResident(st.SettlementId, openedVacancy, templateChar, deadNpc);
        }
    }

    private void SpawnReplacementResident(string settlementId, SettlementVacancyDefinition vacancy, CharacterDefinition baseChar, NpcSocialState predecessor)
    {
        if (!settlements.TryGetValue(settlementId, out var st)) return;
        var genIdx = predecessor.GenerationIndex + 1 + (++serial);
        var newNpcId = $"npc_repl_{st.SettlementId}_{vacancy.Id}_{genIdx}";
        var spawnPos = ResolveReplacementPosition(st, vacancy, predecessor);

        var newActor = new Actor
        {
            Id = newNpcId,
            CharacterId = baseChar.Id,
            PlacementId = null,
            Team = TeamOf(baseChar),
            X = spawnPos.X,
            Z = spawnPos.Z,
            HomeX = spawnPos.X,
            HomeZ = spawnPos.Z,
            Hp = MaxHpOf(baseChar),
            MaxHp = MaxHpOf(baseChar)
        };
        AddActor(newActor);

        var newSocial = CreateNpcSocialState(newNpcId, newActor, baseChar, $"replacement:{st.SettlementId}:{vacancy.Id}", genIdx) with
        {
            Name = $"{baseChar.Name} (сменщик #{genIdx})",
            SettlementId = st.SettlementId,
            CurrentRole = vacancy.Role,
            AssignedJobId = vacancy.Id,
            AssignmentMode = "replacement",
            WorkplacePlacementId = vacancy.WorkplacePlacementId ?? predecessor.WorkplacePlacementId,
            ArchetypeId = !string.IsNullOrEmpty(vacancy.ReplacementArchetypeId) ? vacancy.ReplacementArchetypeId : predecessor.ArchetypeId
        };
        npcStates[newNpcId] = newSocial;

        var vacs = st.Vacancies.ToList();
        var vacIdx = vacs.FindIndex(v => v.Id == vacancy.Id);
        if (vacIdx >= 0)
        {
            vacs[vacIdx] = vacs[vacIdx] with { HolderCharacterId = newNpcId };
        }
        settlements[settlementId] = WithRefreshedVacancies(st, vacs);
        Event("info", $"В поселение «{st.Name}» прибыл новый житель «{newSocial.Name}» на вакансию «{vacancy.Role}».");
    }

    private (double X, double Z) ResolveReplacementPosition(SettlementRuntimeState st, SettlementVacancyDefinition vacancy, NpcSocialState predecessor)
    {
        if (!string.IsNullOrEmpty(vacancy.WorkplacePlacementId) && placements.TryGetValue(vacancy.WorkplacePlacementId, out var wp))
            return (wp.Placement.X, wp.Placement.Z);
        if (!string.IsNullOrEmpty(predecessor.HomePlacementId) && placements.TryGetValue(predecessor.HomePlacementId, out var hp))
            return (hp.Placement.X, hp.Placement.Z);
        if (settlementDefs.TryGetValue(st.SettlementId, out var sDef) && !string.IsNullOrEmpty(sDef.ZoneId) && zones.TryGetValue(sDef.ZoneId, out var zn))
            return (zn.X, zn.Z);
        return (spawnX, spawnZ);
    }

    private void UpdateSpawnSources(bool initial)
    {
        var player = Player;
        foreach (var sp in project.SpawnSources)
        {
            if (!spawnLedgers.TryGetValue(sp.Id, out var ledger)) continue;

            // Prune dead or removed actors
            var activeIds = ledger.ActiveActorIds.Where(id => Find(id) is { Alive: true }).ToList();
            ledger = ledger with { ActiveActorIds = activeIds };

            if (!ledger.Enabled)
            {
                spawnLedgers[sp.Id] = ledger with { LastStatusReason = "disabled" };
                continue;
            }
            if (sp.StartHour.HasValue && sp.EndHour.HasValue && !IsHourInWindow(WorldHour, sp.StartHour.Value, sp.EndHour.Value))
            {
                spawnLedgers[sp.Id] = ledger with { LastStatusReason = "out_of_schedule" };
                continue;
            }
            if (sp.Conditions.Count > 0 && !sp.Conditions.All(Condition))
            {
                spawnLedgers[sp.Id] = ledger with { LastStatusReason = "condition_blocked" };
                continue;
            }
            if (sp.RespawnPolicy == "never" && ledger.TotalSpawned > 0 && activeIds.Count == 0)
            {
                spawnLedgers[sp.Id] = ledger with { LastStatusReason = "respawn_disabled" };
                continue;
            }
            if (sp.MaxRespawns is >= 0 and var maxResp && ledger.TotalDeaths > maxResp)
            {
                spawnLedgers[sp.Id] = ledger with { LastStatusReason = "max_respawns_reached" };
                continue;
            }
            if (sp.MaxTotalSpawns is >= 0 and var maxTotal && ledger.TotalSpawned >= maxTotal)
            {
                spawnLedgers[sp.Id] = ledger with { LastStatusReason = "max_total_spawns_reached" };
                continue;
            }
            if (activeIds.Count >= sp.MaxAlive)
            {
                spawnLedgers[sp.Id] = ledger with { LastStatusReason = "at_max_alive" };
                continue;
            }
            if (!initial && sp.RespawnPolicy == "wave" && activeIds.Count > 0)
            {
                spawnLedgers[sp.Id] = ledger with { LastStatusReason = "wave_in_progress" };
                continue;
            }
            var minAlive = sp.MinAlive ?? 0;
            if (!initial && Tick < (ledger.NextSpawnTick ?? 0) && activeIds.Count >= minAlive)
            {
                spawnLedgers[sp.Id] = ledger with { LastStatusReason = "cooldown" };
                continue;
            }
            if (!initial && sp.SafeRadiusFromPlayer is > 0 and var safeRad && Distance(player.X, player.Z, sp.X, sp.Z) < safeRad)
            {
                spawnLedgers[sp.Id] = ledger with { LastStatusReason = "player_too_close" };
                continue;
            }

            var toSpawn = (initial || sp.RespawnPolicy == "wave") ? Math.Max(1L, minAlive > 0 ? minAlive : sp.MaxAlive) : 1L;
            toSpawn = Math.Min(toSpawn, sp.MaxAlive - activeIds.Count);
            if (sp.MaxTotalSpawns is >= 0 and var capTotal)
                toSpawn = Math.Min(toSpawn, capTotal - ledger.TotalSpawned);

            var spawnedAny = false;
            var genIdx = ledger.GenerationIndex;
            var totalSpawned = ledger.TotalSpawned;
            var statusReason = ledger.LastStatusReason;

            for (var s = 0L; s < toSpawn; s++)
            {
                var nextGen = genIdx + 1;
                var entry = SelectSpawnEntry(sp, nextGen);
                if (entry is null)
                {
                    statusReason = "no_valid_entry";
                    break;
                }
                var cDef = ResolveSpawnCharacter(entry);
                if (cDef is null)
                {
                    statusReason = "character_missing";
                    break;
                }
                if (!TryFindSpawnPosition(sp, cDef, nextGen, initial, out var sx, out var sz))
                {
                    statusReason = "blocked_collision";
                    break;
                }

                genIdx = nextGen;
                totalSpawned++;
                var actorId = $"spawn_{sp.Id}_{nextGen}";
                var newActor = new Actor
                {
                    Id = actorId,
                    CharacterId = cDef.Id,
                    PlacementId = null,
                    Team = TeamOf(cDef),
                    X = sx,
                    Z = sz,
                    HomeX = sx,
                    HomeZ = sz,
                    Hp = MaxHpOf(cDef),
                    MaxHp = MaxHpOf(cDef)
                };
                AddActor(newActor);
                activeIds.Add(actorId);

                if (cDef.Role != "hostile" || !string.IsNullOrEmpty(entry.ArchetypeId) || !string.IsNullOrEmpty(cDef.ArchetypeId))
                {
                    var social = CreateNpcSocialState(actorId, newActor, cDef, sp.Id, nextGen);
                    if (!string.IsNullOrEmpty(entry.ArchetypeId))
                        social = social with { ArchetypeId = entry.ArchetypeId };
                    npcStates[actorId] = social;
                }
                spawnedAny = true;
            }

            if (spawnedAny)
            {
                ledger = ledger with
                {
                    GenerationIndex = genIdx,
                    TotalSpawned = totalSpawned,
                    ActiveActorIds = activeIds,
                    LastSpawnTick = Tick,
                    NextSpawnTick = Tick + (long)Math.Round(sp.CooldownSeconds / TickSeconds),
                    LastStatusReason = "active"
                };
            }
            else
            {
                ledger = ledger with
                {
                    ActiveActorIds = activeIds,
                    LastStatusReason = statusReason
                };
            }
            spawnLedgers[sp.Id] = ledger;
        }
    }

    private SpawnSourceEntry? SelectSpawnEntry(SpawnSourceDefinition sp, long genIndex)
    {
        if (sp.Entries.Count == 0) return null;
        if (sp.Entries.Count == 1) return sp.Entries[0];
        var totalWeight = sp.Entries.Sum(e => Math.Max(0.01, e.Weight));
        var hash = ComputeNpcSeed(sp.Id, genIndex);
        var pick = (hash % 10000UL) / 10000.0 * totalWeight;
        var accum = 0.0;
        foreach (var entry in sp.Entries)
        {
            accum += Math.Max(0.01, entry.Weight);
            if (pick <= accum) return entry;
        }
        return sp.Entries[^1];
    }

    private CharacterDefinition? ResolveSpawnCharacter(SpawnSourceEntry entry)
    {
        if (!string.IsNullOrEmpty(entry.CharacterId) && characters.TryGetValue(entry.CharacterId, out var c))
            return c;
        if (!string.IsNullOrEmpty(entry.ArchetypeId) && archetypes.TryGetValue(entry.ArchetypeId, out var arch))
        {
            return characters.Values.FirstOrDefault(ch => ch.ArchetypeId == arch.Id)
                ?? characters.Values.FirstOrDefault(ch => ch.Role == arch.Role);
        }
        return null;
    }

    private bool TryFindSpawnPosition(SpawnSourceDefinition sp, CharacterDefinition cDef, long genIndex, bool ignorePlayerRadius, out double x, out double z)
    {
        var probe = new Actor { Id = "_probe", CharacterId = cDef.Id, Team = TeamOf(cDef), Hp = MaxHpOf(cDef), MaxHp = MaxHpOf(cDef) };
        var safeRad = ignorePlayerRadius ? 0.0 : (sp.SafeRadiusFromPlayer ?? 0.0);

        for (var attempt = 0; attempt < 12; attempt++)
        {
            var h = ComputeNpcSeed($"{sp.Id}:pos:{attempt}", genIndex);
            var angle = (h % 3600UL) / 3600.0 * Math.PI * 2.0;
            var rFrac = attempt == 0 && sp.Kind == "point" ? 0.0 : ((h >> 16) % 1000UL) / 1000.0;
            var dist = sp.Radius * Math.Sqrt(rFrac);
            var cx = Math.Clamp(sp.X + Math.Cos(angle) * dist, 0.5, Width - 0.5);
            var cz = Math.Clamp(sp.Z + Math.Sin(angle) * dist, 0.5, Depth - 0.5);

            if (!CanStand(probe, cx, cz)) continue;
            if (cDef.Role == "hostile" && InSafeZone(cx, cz)) continue;
            if (safeRad > 0 && Distance(Player.X, Player.Z, cx, cz) < safeRad) continue;
            x = cx; z = cz;
            return true;
        }
        x = sp.X; z = sp.Z;
        return false;
    }

    private bool InSafeZone(double x, double z) =>
        zones.Values.Any(zn => zn.Safe == true && Contains(zn, x, z));

    // ---------- Bulk Crowd Generation for Scale / Multi-Tier Testing (P3-016) ----------
    public void PopulateSimulatedCrowd(int count, bool withSettlementsAndSpawn = true)
    {
        var baseChar = characters.Values.FirstOrDefault(c => c.Role != "player" && c.Role != "hostile")
            ?? characters.Values.First();

        if (withSettlementsAndSpawn && settlementDefs.Count == 0)
        {
            var settlementCount = Math.Max(4, Math.Min(16, count / 50));
            for (var s = 1; s <= settlementCount; s++)
            {
                var sId = $"settlement_{s}";
                var sDef = new SettlementDefinition
                {
                    Id = sId,
                    Name = $"Поселение #{s}",
                    AllowAutomaticReplacement = true,
                    Vacancies = [
                        new() { Id = $"{sId}_healer", Role = "healer", Priority = 90 },
                        new() { Id = $"{sId}_guard", Role = "guard", Priority = 80 },
                        new() { Id = $"{sId}_farmer", Role = "farmer", Priority = 60 },
                        new() { Id = $"{sId}_merchant", Role = "merchant", Priority = 70 }
                    ]
                };
                settlementDefs[sId] = sDef;
                settlements[sId] = new SettlementRuntimeState
                {
                    SettlementId = sId,
                    Name = sDef.Name,
                    Prosperity = 65,
                    FoodSupply = 70,
                    MedicineSupply = 50,
                    DefenseLevel = 60,
                    Morale = 70,
                    Vacancies = sDef.Vacancies.Select(v => v with { }).ToList(),
                    OpenVacancyIds = sDef.Vacancies.Select(v => v.Id).ToList(),
                    NeededRole = "healer"
                };
            }
        }

        if (withSettlementsAndSpawn && spawnSourceDefs.Count == 0)
        {
            var spDef = new SpawnSourceDefinition
            {
                Id = "spawn_source_crowd_wolves",
                Name = "Волчье логово",
                Kind = "radius",
                X = Width * 0.75,
                Z = Depth * 0.75,
                Radius = 30.0,
                MaxAlive = 4,
                CooldownSeconds = 4.0,
                Entries = [new() { Id = "crowd_wolves_entry", CharacterId = baseChar.Id, Weight = 1.0 }]
            };
            spawnSourceDefs[spDef.Id] = spDef;
            spawnLedgers[spDef.Id] = new SpawnLedgerEntry
            {
                SourceId = spDef.Id,
                Enabled = true,
                GenerationIndex = 0,
                TotalSpawned = 0,
                TotalDeaths = 0,
                ActiveActorIds = [],
                LastStatusReason = "ready"
            };
        }

        var settlementIds = settlements.Keys.ToList();

        for (var i = 1; i <= count; i++)
        {
            var npcId = $"crowd_npc_{i}";
            if (npcStates.ContainsKey(npcId)) continue;
            var gx = (i * 17) % (int)Math.Max(10, Width - 4) + 2;
            var gz = (i * 31) % (int)Math.Max(10, Depth - 4) + 2;
            var actor = new Actor
            {
                Id = npcId,
                CharacterId = baseChar.Id,
                Team = "neutral",
                X = gx,
                Z = gz,
                HomeX = gx,
                HomeZ = gz,
                Hp = MaxHpOf(baseChar),
                MaxHp = MaxHpOf(baseChar)
            };
            // Keep actors on map for active/nearby/distant tier transitions
            AddActor(actor);

            string? assignedSettlementId = null;
            string? assignedJobId = null;
            string role = baseChar.Role;
            if (settlementIds.Count > 0)
            {
                assignedSettlementId = settlementIds[(i - 1) % settlementIds.Count];
                var st = settlements[assignedSettlementId];
                if (st.OpenVacancyIds.Count > 0 && (i % 7 == 0))
                {
                    var vacId = st.OpenVacancyIds[0];
                    st.OpenVacancyIds.RemoveAt(0);
                    var vacIdx = st.Vacancies.FindIndex(v => v.Id == vacId);
                    if (vacIdx >= 0)
                    {
                        var vac = st.Vacancies[vacIdx];
                        st.Vacancies[vacIdx] = vac with { HolderCharacterId = npcId };
                        assignedJobId = vacId;
                        role = vac.Role;
                    }
                }
            }

            var state = CreateNpcSocialState(npcId, actor, baseChar, "crowd", i) with
            {
                Name = $"Житель #{i}",
                SettlementId = assignedSettlementId,
                CurrentRole = role,
                AssignedJobId = assignedJobId,
                CurrentActivity = (i % 3 == 0) ? "work" : (i % 3 == 1) ? "socialize" : "idle"
            };
            npcStates[npcId] = state;
            npcActorCache[npcId] = actor;

            // Form relationships and memories among neighbors in same settlement
            if (withSettlementsAndSpawn && i > 1 && assignedSettlementId is not null && i % 4 == 0)
            {
                var prevId = $"crowd_npc_{i - 1}";
                if (npcStates.ContainsKey(prevId))
                {
                    var r1 = new RelationshipEdge { FromNpcId = npcId, ToNpcId = prevId, Kind = "friend", Trust = 35, Affection = 40, Respect = 20, Resentment = 0 };
                    var r2 = new RelationshipEdge { FromNpcId = prevId, ToNpcId = npcId, Kind = "friend", Trust = 35, Affection = 40, Respect = 20, Resentment = 0 };
                    relationshipIndexByPair[(r1.FromNpcId, r1.ToNpcId)] = relationships.Count;
                    relationships.Add(r1);
                    relationshipIndexByPair[(r2.FromNpcId, r2.ToNpcId)] = relationships.Count;
                    relationships.Add(r2);

                    var mem = new NpcMemoryFact { Id = $"mem_crowd_{i}", NpcId = npcId, Kind = "routine_interaction", SubjectId = prevId, Value = "Соседский разговор", Importance = 10, Occurrences = 1, Tick = Tick, Pinned = false };
                    npcMemories.Add(mem);
                    if (!memoriesByNpc.TryGetValue(npcId, out var mList))
                    {
                        mList = [];
                        memoriesByNpc[npcId] = mList;
                    }
                    mList.Add(mem);
                }
            }
        }
        UpdateSimulationTiers();
        if (withSettlementsAndSpawn)
        {
            UpdateNpcSchedules(forceImmediate: true);
            UpdateSpawnSources(initial: true);
        }
    }

    // ---------- Save / Restore P3 State ----------
    private void RestoreP3State(GameWorldState state)
    {
        // Saves written before WorldClockTicks hold only whole hours; they lose the part of the hour once.
        hourOffsetTicks = state.WorldClockTicks is { } clock
            ? clock - Tick
            : (state.WorldDay is > 0 and var d ? (d - 1) * 24 * TicksPerHour : 0)
                + (state.WorldHour ?? 8) * TicksPerHour
                - Tick;
        activeDialogue = state.ActiveDialogue is { } told && told.DialogueId.StartsWith(SceneTalk, StringComparison.Ordinal) ? null : state.ActiveDialogue; talkNear = activeDialogue is { } talk && Talker(talk.NpcId) is { } npc && Distance(Player, npc) <= ShopReach;

        if (state.NpcSocialStates.Count > 0)
        {
            npcStates.Clear();
            foreach (var s in state.NpcSocialStates) npcStates[s.NpcId] = s;
        }
        relationships.Clear();
        relationshipIndexByPair.Clear();
        foreach (var r in state.Relationships)
        {
            relationshipIndexByPair[(r.FromNpcId, r.ToNpcId)] = relationships.Count;
            relationships.Add(r);
        }

        npcMemories.Clear();
        memoriesByNpc.Clear();
        foreach (var m in state.NpcMemories)
        {
            npcMemories.Add(m);
            if (!memoriesByNpc.TryGetValue(m.NpcId, out var mList))
            {
                mList = [];
                memoriesByNpc[m.NpcId] = mList;
            }
            mList.Add(m);
        }

        npcBeliefs.Clear();
        beliefsByNpc.Clear();
        foreach (var b in state.NpcBeliefs)
        {
            npcBeliefs.Add(b);
            if (!beliefsByNpc.TryGetValue(b.NpcId, out var bList))
            {
                bList = [];
                beliefsByNpc[b.NpcId] = bList;
            }
            bList.Add(b);
        }
        if (state.Settlements.Count > 0)
        {
            settlements.Clear();
            foreach (var st in state.Settlements) settlements[st.SettlementId] = st;
        }
        if (state.SpawnLedgers.Count > 0)
        {
            spawnLedgers.Clear();
            foreach (var sl in state.SpawnLedgers) spawnLedgers[sl.SourceId] = sl;
        }
        permanentDeadNpcIds.Clear();
        permanentDeadNpcIds.UnionWith(state.PermanentDeadNpcIds);
        npcActorCache.Clear();
    }
}
