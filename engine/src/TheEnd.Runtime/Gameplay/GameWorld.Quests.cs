using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// Quest engine supporting linear and branching quests (ADR-P2-02), story dependency policies (ADR-P2-01),
/// start modes offer/accept, auto, and hidden (ADR-P2-03), navigation hints (ADR-P2-04),
/// dynamic quest templates (ADR-P2-05), separated world facts vs hero knowledge (ADR-P2-06),
/// authoritative tick deadlines (ADR-P2-07), scripted interactions, and idempotent rewards.
/// </summary>
public sealed partial class GameWorld
{
    private sealed class QuestState
    {
        public required string QuestId;
        public string Status = "active";
        public required string StepId;
        public HashSet<string> Done = new(StringComparer.Ordinal);
        public Dictionary<string, long> Counts = new(StringComparer.Ordinal);
        public bool? IsHidden;
        public string? OutcomeId;
        public long? StartedAtTick;
        public long? DeadlineDueTick;
        public long? StepDeadlineDueTick;
        public bool? DeadlineExpired;
        public bool? RewardChanged;
        public string? DynamicInstanceId;
        public string? TitleOverride;
        public string? PendingFactId;
        public string? KnownStatus;
        public string? KnownStepId;
    }

    private readonly HashSet<string> flags = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<QuestStep>> stepCache = new(StringComparer.Ordinal);
    private readonly HashSet<string> rewardReceipts = new(StringComparer.Ordinal);
    private readonly HashSet<string> consumedInteractions = new(StringComparer.Ordinal);
    private readonly List<WorldFactState> worldFacts = [];
    private readonly List<HeroKnowledgeState> heroKnowledge = [];
    private readonly List<DynamicQuestInstance> dynamicQuests = [];
    private readonly Dictionary<string, long> dynamicCooldowns = new(StringComparer.Ordinal);
    private PendingInteractionState? activeInteraction;
    private string navigationHintPreference = "all";
    /// <summary>The task the arrow leads by. A task just taken is followed at once; in the journal the player picks another or none.</summary>
    private string? trackedQuestId;
    private bool Followed(string? id) => id is not null && quests.TryGetValue(id, out var state) && state.Status == "active" && state.IsHidden != true;
    /// <summary>An author's talk that fits only now, such as a report to a guard, comes before trade, work and small talk.</summary>
    private bool HasNews(Actor npc) => project.Dialogues.Any(d => (d.NpcCharacterId == npc.CharacterId || characters[npc.CharacterId].DialogueIds.Contains(d.Id)) && d.Conditions.Count > 0 && EvaluateDialogueConditions(d.Conditions, npc.Id));

    public long Level => HeroRules.LevelAt(Xp);

    private IEnumerable<QuestDefinition> AllQuestDefinitions() =>
        questDefinitions.Concat(dynamicQuests.Select(d => d.Quest));

    private QuestDefinition? FindQuestDefinition(string questId) =>
        AllQuestDefinitions().FirstOrDefault(q => q.Id == questId);

    private QuestState? FindQuestState(string questId) =>
        quests.TryGetValue(questId, out var state) ? state : null;

    private List<QuestStep> Steps(QuestDefinition quest)
    {
        if (stepCache.TryGetValue(quest.Id, out var cached)) return cached;
        var steps = quest.Steps.Count > 0 ? quest.Steps : quest.Objectives.Select((o, i) => new QuestStep
        {
            Id = "objective-" + o.Id,
            Title = o.Text,
            Objectives = [o],
            NextStepId = i + 1 < quest.Objectives.Count ? "objective-" + quest.Objectives[i + 1].Id : null
        }).ToList();
        return stepCache[quest.Id] = steps;
    }

    private QuestStep? StepOf(QuestDefinition quest, QuestState state) =>
        Steps(quest).FirstOrDefault(s => s.Id == state.StepId);

    // ---------- Initialization & Per-Tick Systems ----------
    private void InitializeHiddenAutoQuests()
    {
        foreach (var quest in questDefinitions)
        {
            if (quest.Triggers.Count > 0) continue;
            if (quest.StartMode == "auto_start" && string.IsNullOrEmpty(quest.GiverCharacterId) && CanStart(quest))
            {
                StartQuest(quest, null);
            }
            else if (quest.StartMode == "hidden_start" && CanStart(quest))
            {
                StartHiddenQuest(quest);
            }
        }
    }

    private void UpdateP2Systems()
    {
        TickDeadlines();
        CheckProximityKnowledge();
        RefreshHiddenQuests();
    }

    // ---------- Conditions, Start Modes, Triggers ----------
    private bool Condition(QuestCondition c) => PlainCondition(c) ?? ConditionWithSpeaker(c);

    /// <summary>Conditions that need no speaker; null means the type is answered by ConditionWithSpeaker.</summary>
    private bool? PlainCondition(QuestCondition c) => c.Type switch
    {
        "questCompleted" => quests.TryGetValue(c.TargetId ?? "", out var s) && s.Status == "completed"
            && (string.IsNullOrEmpty(c.ExpectedValue) || s.OutcomeId == c.ExpectedValue),
        "questNotCompleted" => !(quests.TryGetValue(c.TargetId ?? "", out var s) && s.Status == "completed"),
        "questActive" => quests.TryGetValue(c.TargetId ?? "", out var s) && s.Status == "active",
        "questFailed" => quests.TryGetValue(c.TargetId ?? "", out var s) && s.Status == "failed",
        "questOutcome" => quests.TryGetValue(c.TargetId ?? "", out var s) && s.OutcomeId == (c.ExpectedValue ?? ""),
        "hasItem" => Have(c.TargetId ?? "") >= Math.Max(1L, (long)(c.Value ?? 1)),
        "hasNotItem" => Have(c.TargetId ?? "") == 0,
        "goldAtLeast" => Gold >= (long)(c.Value ?? 0),
        "levelAtLeast" => Level >= (long)(c.Value ?? 1),
        "flagTrue" => flags.Contains(c.TargetId ?? ""),
        "flagFalse" => !flags.Contains(c.TargetId ?? ""),
        "zoneDiscovered" => discoveredZones.Contains(c.TargetId ?? ""),
        "npcAlive" => actors.Any(a => a.CharacterId == (c.TargetId ?? "") && a.Alive)
            && !worldFacts.Any(f => f.Kind == "npc_dead" && f.SubjectId == (c.TargetId ?? "")),
        "npcDead" => worldFacts.Any(f => f.Kind == "npc_dead" && f.SubjectId == (c.TargetId ?? ""))
            || (actors.Any(a => a.CharacterId == (c.TargetId ?? "")) && actors.Where(a => a.CharacterId == (c.TargetId ?? "")).All(a => !a.Alive)),
        "heroKnowsFact" => heroKnowledge.Any(k => k.FactId == (c.TargetId ?? "")),
        _ => TaleCondition(c)
    };

    private long Have(string itemId) =>
        bag.Where(s => s.ItemId == itemId).Sum(s => s.Quantity) + WornItems.Count(id => id == itemId);

    private bool CanStart(QuestDefinition quest)
    {
        if (Steps(quest).Count == 0) return false;
        if (!quest.Conditions.All(Condition)) return false;
        if (!quests.TryGetValue(quest.Id, out var s)) return true;
        if (s.Status == "offered") return true;
        if (s.Status is "unavailable" or "definition_missing") return false;
        return s.Status != "active" && quest.Repeatable == true;
    }

    private void OfferQuest(QuestDefinition quest, string? speaker)
    {
        var steps = Steps(quest);
        if (steps.Count == 0) return;
        quests.TryGetValue(quest.Id, out var existing);
        var state = existing ?? new QuestState
        {
            QuestId = quest.Id,
            Status = "offered",
            StepId = steps[0].Id,
            StartedAtTick = Tick,
            KnownStatus = "offered",
            KnownStepId = steps[0].Id
        };
        state.Status = "offered";
        state.KnownStatus = "offered";
        state.StartedAtTick ??= Tick;
        if (quest.Deadline is { StartTrigger: "on_offer" } dl && state.DeadlineDueTick is null)
        {
            state.DeadlineDueTick = Tick + Math.Max(1L, dl.DurationTicks);
        }
        quests[quest.Id] = state;
        if (speaker is not null && quest.OfferText.Length > 0) Event("dialogue", $"{speaker}: {quest.OfferText}");
        Event("quest", $"Предложено задание: {quest.Name}");
    }

    private void AcceptQuest(string? questId)
    {
        if (string.IsNullOrEmpty(questId) || FindQuestDefinition(questId) is not { } quest) return;
        if (quests.TryGetValue(questId, out var state))
        {
            if (state.Status is "unavailable" or "failed" or "completed" && quest.Repeatable != true)
            {
                Event("error", $"Задание «{quest.Name}» больше недоступно.");
                return;
            }
            if (state.Status != "offered" && !CanStart(quest)) return;
        }
        else if (!CanStart(quest))
        {
            return;
        }
        StartQuest(quest, null);
    }

    private void DeclineQuest(string? questId)
    {
        if (string.IsNullOrEmpty(questId) || !quests.TryGetValue(questId, out var state) || state.Status != "offered") return;
        var quest = FindQuestDefinition(questId);
        if (state.DeadlineDueTick is null)
        {
            quests.Remove(questId);
        }
        if (quest is not null) Event("quest", $"Задание отложено: {quest.Name}");
    }

    private void StartHiddenQuest(QuestDefinition quest)
    {
        var steps = Steps(quest);
        if (steps.Count == 0) return;
        var firstStep = steps[0];
        var revealed = firstStep.RevealOnEnter == true || (quest.RevealConditions.Count > 0 && quest.RevealConditions.All(Condition));
        var state = new QuestState
        {
            QuestId = quest.Id,
            Status = "active",
            StepId = firstStep.Id,
            StartedAtTick = Tick,
            KnownStatus = revealed ? "active" : null,
            KnownStepId = revealed ? firstStep.Id : null,
            IsHidden = !revealed
        };
        if (quest.Deadline is { StartTrigger: null or "on_accept" } qdl)
        {
            state.DeadlineDueTick = Tick + Math.Max(1L, qdl.DurationTicks);
        }
        if (firstStep.Deadline is { StartTrigger: null or "on_step_start" } sdl)
        {
            state.StepDeadlineDueTick = Tick + Math.Max(1L, sdl.DurationTicks);
        }
        quests[quest.Id] = state;
        ApplyEffects(firstStep.OnEnterEffects, quest.Id, firstStep.Id);
        if (revealed)
        {
            Event("quest", $"Новое задание: {quest.Name}");
            if (firstStep.JournalText is { Length: > 0 } journal) Event("quest", journal);
        }
        Advance(quest, state);
    }

    private void StartOrRevealQuestFromTrigger(QuestDefinition quest, string? speaker)
    {
        if (quest.StartMode == "hidden_start")
        {
            if (!quests.TryGetValue(quest.Id, out var state))
            {
                StartHiddenQuest(quest);
            }
            else if (state.IsHidden == true && (quest.RevealConditions.Count == 0 || quest.RevealConditions.All(Condition)))
            {
                RevealQuest(quest, state);
            }
            return;
        }
        if (quest.StartMode == "offer_and_accept" && speaker is not null)
        {
            OfferQuest(quest, speaker);
            return;
        }
        StartQuest(quest, speaker);
    }

    private void StartQuest(QuestDefinition quest, string? speaker)
    {
        var firstStep = Steps(quest)[0];
        quests.TryGetValue(quest.Id, out var existing);
        var dynInst = dynamicQuests.FirstOrDefault(d => d.Quest.Id == quest.Id);
        var usesP2Metadata = quest.StartMode is not null || quest.Deadline is not null || firstStep.Deadline is not null || quest.Dependencies.Count > 0 || dynInst is not null;

        var state = new QuestState
        {
            QuestId = quest.Id,
            Status = "active",
            StepId = firstStep.Id,
            StartedAtTick = usesP2Metadata ? Tick : null,
            DeadlineDueTick = existing?.DeadlineDueTick,
            StepDeadlineDueTick = existing?.StepDeadlineDueTick,
            DeadlineExpired = existing?.DeadlineExpired,
            RewardChanged = existing?.RewardChanged,
            DynamicInstanceId = dynInst?.InstanceId,
            KnownStatus = usesP2Metadata ? "active" : null,
            KnownStepId = usesP2Metadata ? firstStep.Id : null,
            IsHidden = null
        };
        if (quest.Deadline is { StartTrigger: null or "on_accept" } qdl && state.DeadlineDueTick is null)
        {
            state.DeadlineDueTick = Tick + Math.Max(1L, qdl.DurationTicks);
        }
        if (firstStep.Deadline is { StartTrigger: null or "on_step_start" } sdl)
        {
            state.StepDeadlineDueTick = Tick + Math.Max(1L, sdl.DurationTicks);
        }

        quests[quest.Id] = state;
        if (speaker is not null && quest.OfferText.Length > 0) Event("dialogue", $"{speaker}: {quest.OfferText}");
        if (Tick > 0) trackedQuestId = quest.Id;
        Event("quest", $"Новое задание: {quest.Name}");
        if (firstStep.JournalText is { Length: > 0 } journal) Event("quest", journal);
        ApplyEffects(firstStep.OnEnterEffects, quest.Id, firstStep.Id);
        Advance(quest, state);
    }

    private void RevealQuest(QuestDefinition quest, QuestState state)
    {
        if (state.IsHidden != true) return;
        state.IsHidden = false;
        state.KnownStatus = state.Status;
        state.KnownStepId = state.StepId;
        trackedQuestId = quest.Id;
        Event("quest", $"Новое задание: {quest.Name}");
        if (StepOf(quest, state)?.JournalText is { Length: > 0 } journal) Event("quest", journal);
    }

    private void RefreshHiddenQuests()
    {
        foreach (var quest in AllQuestDefinitions().ToList())
        {
            if (quest.StartMode != "hidden_start") continue;
            if (!quests.TryGetValue(quest.Id, out var state))
            {
                if (quest.Triggers.Count == 0 && CanStart(quest)) StartHiddenQuest(quest);
            }
            else if (state.IsHidden == true && quest.RevealConditions.Count > 0 && quest.RevealConditions.All(Condition))
            {
                RevealQuest(quest, state);
            }
        }
    }

    /// <summary>Quests whose triggers match this event start by themselves (zone entry, used item, defeated enemy, inspected object).</summary>
    private void Triggers(string type, string targetId)
    {
        foreach (var quest in AllQuestDefinitions().ToList())
        {
            if (quest.Deadline is { StartTrigger: "on_world_event" } dl && quest.Triggers.Any(t => t.Type == type && t.TargetId == targetId))
            {
                if (!quests.TryGetValue(quest.Id, out var existing) && CanStart(quest))
                {
                    StartOrRevealQuestFromTrigger(quest, null);
                    if (quests.TryGetValue(quest.Id, out existing))
                    {
                        existing.DeadlineDueTick = Tick + Math.Max(1L, dl.DurationTicks);
                    }
                    continue;
                }
            }
            if (quest.Triggers.Any(t => t.Type == type && t.TargetId == targetId) && CanStart(quest))
            {
                StartOrRevealQuestFromTrigger(quest, null);
            }
        }
    }

    // ---------- Progress & Branching Transitions ----------
    /// <summary>Game event for active quests and start triggers. Returns true when something quest-related happened.</summary>
    private bool QuestEvent(string type, string targetId, long amount = 1)
    {
        var happened = false;
        foreach (var quest in AllQuestDefinitions().ToList())
        {
            if (!quests.TryGetValue(quest.Id, out var state) || state.Status != "active" || StepOf(quest, state) is not { } step) continue;
            foreach (var objective in step.Objectives.Where(o => ObjectiveMatchesEvent(o.Type, type) && o.TargetId == targetId && !state.Done.Contains(o.Id)))
            {
                happened = true;
                var count = state.Counts[objective.Id] = state.Counts.GetValueOrDefault(objective.Id) + amount;
                if (count >= objective.Count)
                {
                    state.Done.Add(objective.Id);
                    if (state.IsHidden == true && step.RevealOnEnter == true) RevealQuest(quest, state);
                    if (state.IsHidden != true) Event("quest", $"Цель выполнена: {objective.Text}");
                }
                else if (state.IsHidden != true)
                {
                    Event("quest", $"{quest.Name}: {objective.Text} ({count}/{objective.Count})");
                }
            }
            Advance(quest, state);
        }
        var before = quests.Count(q => q.Value.Status == "active");
        Triggers(type, targetId);
        return happened || quests.Count(q => q.Value.Status == "active") != before;
    }

    private static bool ObjectiveMatchesEvent(string objectiveType, string eventType)
    {
        if (objectiveType == eventType) return true;
        if (objectiveType == "kill" && eventType == "defeat") return true;
        if (objectiveType == "defeat" && eventType == "kill") return true;
        if (objectiveType == "reachMarker" && eventType == "enterZone") return true;
        return false;
    }

    /// <summary>Objectives that depend on what the hero owns or world flags are re-checked whenever state changes.</summary>
    private void RecheckQuests()
    {
        foreach (var quest in AllQuestDefinitions().ToList())
            if (quests.TryGetValue(quest.Id, out var state) && state.Status == "active") Advance(quest, state);
    }

    private static bool StepObjectivesSatisfied(QuestStep step, QuestState state)
    {
        var required = step.Objectives.Where(o => o.Optional != true).ToList();
        if (required.Count == 0)
        {
            return step.Objectives.Count == 0 || step.Objectives.Any(o => state.Done.Contains(o.Id));
        }
        if (string.Equals(step.LogicalOperator, "or", StringComparison.OrdinalIgnoreCase))
        {
            return required.Any(o => state.Done.Contains(o.Id));
        }
        return required.All(o => state.Done.Contains(o.Id));
    }

    private readonly HashSet<string> advancing = [];
    /// <summary>One pass at a time per quest: a flag set by a transition re-checks the quests, and the quest being moved must not begin the same transition again. The pass under way looks at everything anew after each step.</summary>
    private void Advance(QuestDefinition quest, QuestState state)
    {
        if (!advancing.Add(quest.Id)) return;
        try { MoveOn(quest, state); } finally { advancing.Remove(quest.Id); }
    }
    private void MoveOn(QuestDefinition quest, QuestState state)
    {
        for (var guard = 0; guard < 100 && state.Status == "active" && StepOf(quest, state) is { } step; guard++)
        {
            foreach (var o in step.Objectives.Where(o => !state.Done.Contains(o.Id)))
            {
                if (o.Type == "collect")
                {
                    state.Counts[o.Id] = Math.Min(o.Count, Have(o.TargetId));
                    if (state.Counts[o.Id] >= o.Count)
                    {
                        state.Done.Add(o.Id);
                        if (state.IsHidden != true) Event("quest", $"Цель выполнена: {o.Text}");
                    }
                }
                else if (o.Type == "discoverZone" && discoveredZones.Contains(o.TargetId))
                {
                    state.Counts[o.Id] = 1;
                    state.Done.Add(o.Id);
                    if (state.IsHidden != true) Event("quest", $"Цель выполнена: {o.Text}");
                }
            }

            var objectivesMet = StepObjectivesSatisfied(step, state);
            QuestTransition? matchedTransition = null;

            if (step.Transitions.Count > 0)
            {
                var ordered = step.Transitions
                    .OrderByDescending(t => t.Priority)
                    .ToList();

                foreach (var t in ordered.Where(t => t.IsFallback != true))
                {
                    var reqObj = t.RequireObjectives ?? true;
                    if (reqObj && !objectivesMet) continue;
                    if (t.Conditions.All(Condition))
                    {
                        matchedTransition = t;
                        break;
                    }
                }

                if (matchedTransition is null && objectivesMet)
                {
                    matchedTransition = ordered
                        .Where(t => t.IsFallback == true)
                        .FirstOrDefault(t => t.Conditions.All(Condition));
                }

                if (matchedTransition is null && !objectivesMet) return;
                // A step with branches of its own waits for one of them: aims met alone do not push it on to whatever stands next in the list.
                if (matchedTransition is null && step.NextStepId is null)
                {
                    return;
                }
            }
            else if (!objectivesMet)
            {
                return;
            }

            if (quest.Steps.Count > 0 && step.Title.Length > 0 && state.IsHidden != true)
            {
                Event("quest", $"Этап завершён: {step.Title}");
            }

            ApplyEffects(step.OnCompleteEffects, quest.Id, step.Id);
            if (matchedTransition is not null)
            {
                ApplyEffects(matchedTransition.Effects, quest.Id, step.Id);
                if (!string.IsNullOrEmpty(matchedTransition.OutcomeId) || !string.IsNullOrEmpty(matchedTransition.TerminalStatus))
                {
                    CompleteWithOutcome(quest, state, matchedTransition.OutcomeId, matchedTransition.TerminalStatus);
                    return;
                }
            }

            if (step.IsTerminal == true || !string.IsNullOrEmpty(step.OutcomeId) || !string.IsNullOrEmpty(step.TerminalStatus))
            {
                CompleteWithOutcome(quest, state, step.OutcomeId, step.TerminalStatus);
                return;
            }

            var steps = Steps(quest);
            QuestStep? next = null;
            if (matchedTransition?.TargetStepId is { Length: > 0 } transTarget)
            {
                next = steps.FirstOrDefault(s => s.Id == transTarget);
            }
            else if (step.NextStepId is { Length: > 0 } explicitNext)
            {
                next = steps.FirstOrDefault(s => s.Id == explicitNext);
            }
            else if (matchedTransition is null)
            {
                next = steps.SkipWhile(s => s.Id != step.Id).Skip(1).FirstOrDefault();
            }

            if (next is null)
            {
                CompleteWithOutcome(quest, state, matchedTransition?.OutcomeId, matchedTransition?.TerminalStatus);
                return;
            }

            TransitionToStep(quest, state, next, notifyHero: state.IsHidden != true);
        }
    }

    private void TransitionToStep(QuestDefinition quest, QuestState state, QuestStep next, bool notifyHero)
    {
        state.StepId = next.Id;
        state.Done.Clear();
        state.Counts.Clear();
        state.StepDeadlineDueTick = null;
        if (next.RevealOnEnter == true && state.IsHidden == true)
        {
            RevealQuest(quest, state);
            notifyHero = true;
        }
        if (notifyHero)
        {
            if (state.KnownStepId is not null || quest.Dependencies.Count > 0 || quest.StartMode is not null)
            {
                state.KnownStepId = next.Id;
                state.KnownStatus = state.Status;
            }
            if (next.JournalText is { Length: > 0 } journal) Event("quest", journal);
        }
        if (next.Deadline is { StartTrigger: null or "on_step_start" } sdl)
        {
            state.StepDeadlineDueTick = Tick + Math.Max(1L, sdl.DurationTicks);
        }
        ApplyEffects(next.OnEnterEffects, quest.Id, next.Id);
    }

    private void CompleteWithOutcome(QuestDefinition quest, QuestState state, string? outcomeId, string? terminalStatus)
    {
        if (state.IsHidden == true) state.IsHidden = false;
        var outcome = !string.IsNullOrEmpty(outcomeId)
            ? quest.Outcomes.FirstOrDefault(o => o.Id == outcomeId)
            : null;
        var finalStatus = outcome?.Status ?? terminalStatus ?? "completed";
        state.Status = finalStatus;
        state.OutcomeId = outcome?.Id ?? outcomeId;
        state.DeadlineDueTick = null;
        state.StepDeadlineDueTick = null;
        if (state.KnownStatus is not null || quest.Dependencies.Count > 0 || quest.StartMode is not null)
        {
            state.KnownStatus = finalStatus;
            state.KnownStepId = state.StepId;
        }

        if (finalStatus == "completed")
        {
            var giver = characters.TryGetValue(quest.GiverCharacterId, out var who) ? who.Name : "";
            var completeText = outcome?.CompleteText ?? quest.CompleteText;
            if (completeText.Length > 0) Event("dialogue", $"{giver}: {completeText}");

            var rewardGold = state.RewardChanged == true && quest.Deadline?.AlternateRewardGold is { } altG
                ? altG
                : outcome?.RewardGold ?? quest.RewardGold;
            var rewardXp = state.RewardChanged == true && quest.Deadline?.AlternateRewardXp is { } altX
                ? altX
                : outcome?.RewardXp ?? quest.RewardXp;
            var rewardItems = state.RewardChanged == true && quest.Deadline is { AlternateRewardItemIds.Count: > 0 } altDlItems
                ? altDlItems.AlternateRewardItemIds
                : outcome is not null && outcome.RewardItemIds.Count > 0 ? outcome.RewardItemIds : quest.RewardItemIds;
            var rewardFlags = state.RewardChanged == true && quest.Deadline is { AlternateRewardFlags.Count: > 0 } altDlFlags
                ? altDlFlags.AlternateRewardFlags
                : outcome is not null && outcome.RewardFlags.Count > 0 ? outcome.RewardFlags : quest.RewardFlags;

            var runKey = quest.Repeatable == true ? (state.StartedAtTick ?? Tick) : 0L;
            var receiptKey = $"quest-{quest.Id}-outcome-{state.OutcomeId ?? "default"}-run-{runKey}";
            if (rewardReceipts.Add(receiptKey))
            {
                Gold += rewardGold;
                GainXp(rewardXp);
                foreach (var flag in rewardFlags) flags.Add(flag);
                Event("quest", $"Задание «{quest.Name}» выполнено. Награда: {rewardGold} золота, {rewardXp} опыта.");
                foreach (var item in rewardItems) AddItem(item);
            }
            if (outcome is not null) ApplyEffects(outcome.Effects, quest.Id, state.StepId);
            ApplyEffects(quest.CompletionEffects, quest.Id, state.StepId);
            CleanupQuestItemsOnTerminal(quest.Id);
            RecordDynamicQuestCompletion(quest.Id);
            Triggers("questCompleted", quest.Id);
            RecheckQuests();
        }
        else
        {
            if (outcome is not null) ApplyEffects(outcome.Effects, quest.Id, state.StepId);
            CleanupQuestItemsOnTerminal(quest.Id);
            RecordDynamicQuestCompletion(quest.Id);
            Event("quest", finalStatus == "unavailable"
                ? $"Задание «{quest.Name}» стало недоступным."
                : $"Задание «{quest.Name}» провалено.");
            RecheckQuests();
        }
    }

    private void CleanupQuestItemsOnTerminal(string questId)
    {
        bool Over(ItemStack stack) => items.TryGetValue(stack.ItemId, out var item) && item.LinkedQuestId == questId && (item.RemoveOnQuestComplete ?? true);
        bag.RemoveAll(Over);
        // Left on the ground such a thing would lie there for ever.
        foreach (var pouch in pouches.Where(p => !p.Placed).ToList()) if (pouch.Stacks.RemoveAll(Over) > 0) Sweep(pouch);
    }

    // ---------- Story Dependency Policies (ADR-P2-01) & Hero Knowledge (ADR-P2-06) ----------
    private bool IsDependencyActiveForQuest(QuestDefinition quest, QuestState state, QuestDependencyPolicy dep)
    {
        var scope = dep.Scope ?? "while_quest_active";
        if (scope == "always")
        {
            return state.Status is not ("completed" or "failed" or "unavailable" or "definition_missing");
        }
        if (scope == "until_step")
        {
            if (state.Status is not ("active" or "offered")) return false;
            if (string.IsNullOrEmpty(dep.UntilStepId)) return true;
            var steps = Steps(quest);
            var curIdx = steps.FindIndex(s => s.Id == state.StepId);
            var untilIdx = steps.FindIndex(s => s.Id == dep.UntilStepId);
            return curIdx >= 0 && untilIdx >= 0 ? curIdx < untilIdx : state.StepId != dep.UntilStepId;
        }
        return state.Status == "active";
    }

    private bool IsCharacterProtected(string characterId, out string reason)
    {
        foreach (var quest in AllQuestDefinitions())
        {
            foreach (var dep in quest.Dependencies)
            {
                if (dep.TargetKind is not ("npc" or "character") || dep.TargetId != characterId || dep.Policy != "protected") continue;
                if (dep.Scope == "always")
                {
                    if (!quests.TryGetValue(quest.Id, out var s) || s.Status is not ("completed" or "failed" or "unavailable" or "definition_missing"))
                    {
                        reason = $"Персонаж «{(characters.TryGetValue(characterId, out var ch) ? ch.Name : characterId)}» защищён сюжетом задания «{quest.Name}».";
                        return true;
                    }
                }
                else if (quests.TryGetValue(quest.Id, out var state) && IsDependencyActiveForQuest(quest, state, dep))
                {
                    reason = $"Персонаж «{(characters.TryGetValue(characterId, out var ch) ? ch.Name : characterId)}» защищён сюжетом задания «{quest.Name}».";
                    return true;
                }
            }
        }
        reason = "";
        return false;
    }

    public bool IsSettlementProtected(string settlementId, out string reason)
    {
        foreach (var quest in AllQuestDefinitions())
        {
            foreach (var dep in quest.Dependencies)
            {
                if (dep.TargetKind is not ("settlement" or "city") || dep.TargetId != settlementId || dep.Policy != "protected") continue;
                if (dep.Scope == "always")
                {
                    if (!quests.TryGetValue(quest.Id, out var s) || s.Status is not ("completed" or "failed" or "unavailable" or "definition_missing"))
                    {
                        reason = $"Поселение «{(settlements.TryGetValue(settlementId, out var st) ? st.Name : settlementId)}» защищено сюжетом задания «{quest.Name}».";
                        return true;
                    }
                }
                else if (quests.TryGetValue(quest.Id, out var state) && IsDependencyActiveForQuest(quest, state, dep))
                {
                    reason = $"Поселение «{(settlements.TryGetValue(settlementId, out var st) ? st.Name : settlementId)}» защищено сюжетом задания «{quest.Name}».";
                    return true;
                }
            }
        }
        reason = "";
        return false;
    }

    public bool CaptureSettlement(string settlementId)
    {
        if (!settlements.TryGetValue(settlementId, out var st)) return false;
        if (IsSettlementProtected(settlementId, out var reason))
        {
            Event("quest", reason);
            return false;
        }

        settlements[settlementId] = st with { DefenseLevel = 0, Morale = 0, Prosperity = Math.Min(st.Prosperity, 10.0) };
        Event("world", $"Поселение «{st.Name}» захвачено!");

        var factId = $"settlement_captured_{settlementId}";
        if (!worldFacts.Any(f => f.Id == factId))
        {
            worldFacts.Add(new WorldFactState
            {
                Id = factId,
                Kind = "settlement_captured",
                SubjectId = settlementId,
                Value = "captured",
                Tick = Tick,
                NotificationPolicy = "immediate",
                X = Player.X,
                Z = Player.Z
            });
            RecordLocalWitnessedWorldFact(worldFacts[^1], Player.X, Player.Z);
        }

        OnSettlementCaptured(settlementId, factId);
        return true;
    }

    private void OnSettlementCaptured(string settlementId, string factId)
    {
        foreach (var quest in AllQuestDefinitions().ToList())
        {
            var dep = quest.Dependencies.FirstOrDefault(d => d.TargetKind is ("settlement" or "city") && d.TargetId == settlementId);
            if (dep is null) continue;

            quests.TryGetValue(quest.Id, out var state);
            if (state is null)
            {
                if (dep.Policy == "allow_permanent_loss")
                {
                    var loss = dep.LossStatus == "unavailable" ? "unavailable" : "failed";
                    var stepId = Steps(quest).FirstOrDefault()?.Id ?? "";
                    quests[quest.Id] = new QuestState
                    {
                        QuestId = quest.Id,
                        Status = loss,
                        StepId = stepId,
                        KnownStatus = loss,
                        KnownStepId = stepId
                    };
                    Event("quest", $"Задание «{quest.Name}» недоступно: поселение захвачено.");
                }
                continue;
            }

            if (state.Status is "completed" or "failed" or "unavailable") continue;

            if (dep.Policy == "alternate_path" && !string.IsNullOrEmpty(dep.AlternateStepId))
            {
                var altStep = Steps(quest).FirstOrDefault(s => s.Id == dep.AlternateStepId);
                if (altStep is not null)
                {
                    TransitionToStep(quest, state, altStep, notifyHero: true);
                    state.KnownStepId = altStep.Id;
                    state.KnownStatus = state.Status;
                    Event("quest", $"{quest.Name}: город захвачен, открыт альтернативный путь.");
                    Advance(quest, state);
                }
            }
            else if (dep.Policy == "allow_permanent_loss")
            {
                state.Status = dep.LossStatus ?? "failed";
                state.KnownStatus = state.Status;
                CleanupQuestItemsOnTerminal(quest.Id);
                Event("quest", $"Задание «{quest.Name}» провалено: поселение захвачено.");
            }
        }
    }

    private bool HasPermanentLossPolicy(string characterId)
    {
        foreach (var quest in AllQuestDefinitions())
        {
            foreach (var dep in quest.Dependencies)
            {
                if (dep.TargetKind is "npc" or "character" && dep.TargetId == characterId && dep.Policy is "allow_permanent_loss" or "alternate_path")
                {
                    return true;
                }
            }
        }
        return false;
    }

    private void OnCharacterDied(Actor actor, bool witnessed)
    {
        if (actor.ArenaRunId is not null) return;
        var factId = $"npc_dead_{actor.CharacterId}";
        var zoneId = ActiveZonesAt(actor.X, actor.Z).FirstOrDefault()?.Id;
        var primaryDep = AllQuestDefinitions()
            .SelectMany(q => q.Dependencies)
            .FirstOrDefault(d => d.TargetKind is "npc" or "character" && d.TargetId == actor.CharacterId);

        if (!worldFacts.Any(f => f.Id == factId))
        {
            worldFacts.Add(new WorldFactState
            {
                Id = factId,
                Kind = "npc_dead",
                SubjectId = actor.CharacterId,
                Value = "true",
                Tick = Tick,
                NotificationPolicy = primaryDep?.NotificationPolicy ?? "immediate",
                DiscoveryZoneId = primaryDep?.DiscoveryZoneId ?? zoneId,
                DiscoveryItemId = primaryDep?.DiscoveryItemId,
                X = actor.X,
                Z = actor.Z
            });
            RecordLocalWitnessedWorldFact(worldFacts[^1], actor.X, actor.Z);
        }

        foreach (var quest in AllQuestDefinitions().ToList())
        {
            var dep = quest.Dependencies.FirstOrDefault(d => d.TargetKind is "npc" or "character" && d.TargetId == actor.CharacterId);
            if (dep is null) continue;

            quests.TryGetValue(quest.Id, out var state);
            if (state is null)
            {
                if (dep.Policy == "allow_permanent_loss")
                {
                    var loss = dep.LossStatus == "unavailable" ? "unavailable" : "failed";
                    var steps = Steps(quest);
                    var stepId = steps.FirstOrDefault()?.Id ?? "";
                    var policy = dep.NotificationPolicy ?? "immediate";
                    var knows = policy == "immediate" || (policy == "on_witness" && witnessed);
                    quests[quest.Id] = new QuestState
                    {
                        QuestId = quest.Id,
                        Status = loss,
                        StepId = stepId,
                        PendingFactId = knows ? null : factId,
                        KnownStatus = knows ? loss : "available",
                        KnownStepId = stepId
                    };
                    if (knows)
                    {
                        RecordKnowledge(factId, witnessed ? "witness" : "immediate");
                        if (policy != "silent") Event("quest", $"Задание «{quest.Name}» недоступно: погиб ключевой персонаж.");
                    }
                }
                continue;
            }

            if (state.Status is "completed" or "failed" or "unavailable") continue;

            var notifPolicy = dep.NotificationPolicy ?? "immediate";
            var heroKnowsNow = notifPolicy == "immediate" || (notifPolicy == "on_witness" && witnessed);
            if (heroKnowsNow)
            {
                RecordKnowledge(factId, witnessed ? "witness" : "immediate");
            }

            // Preserve previously known status/step before mutating objective quest state
            state.KnownStatus ??= state.Status;
            state.KnownStepId ??= state.StepId;
            if (!heroKnowsNow) state.PendingFactId = factId;

            if (dep.Policy == "alternate_path" && !string.IsNullOrEmpty(dep.AlternateStepId))
            {
                var altStep = Steps(quest).FirstOrDefault(s => s.Id == dep.AlternateStepId);
                if (altStep is not null)
                {
                    TransitionToStep(quest, state, altStep, notifyHero: heroKnowsNow && notifPolicy != "silent");
                    if (heroKnowsNow && notifPolicy != "silent")
                    {
                        state.KnownStepId = altStep.Id;
                        state.KnownStatus = state.Status;
                        state.PendingFactId = null;
                        Event("quest", $"{quest.Name}: сюжет пошёл по запасному пути.");
                        Advance(quest, state);
                    }
                }
            }
            else if (dep.Policy == "allow_permanent_loss")
            {
                var lossStatus = dep.LossStatus == "unavailable" ? "unavailable" : "failed";
                state.Status = lossStatus;
                state.DeadlineDueTick = null;
                state.StepDeadlineDueTick = null;
                if (heroKnowsNow)
                {
                    state.PendingFactId = null;
                    if (notifPolicy != "silent")
                    {
                        state.KnownStatus = lossStatus;
                        state.KnownStepId = state.StepId;
                        Event("quest", lossStatus == "unavailable"
                            ? $"Задание «{quest.Name}» стало недоступным."
                            : $"Задание «{quest.Name}» провалено из-за гибели персонажа.");
                    }
                    CleanupQuestItemsOnTerminal(quest.Id);
                }
            }
        }
    }

    private void RecordKnowledge(string factId, string channel)
    {
        if (heroKnowledge.Any(k => k.FactId == factId)) return;
        heroKnowledge.Add(new HeroKnowledgeState
        {
            FactId = factId,
            LearnedAtTick = Tick,
            Channel = channel
        });
    }

    private void GrantKnowledge(string factId, string channel)
    {
        var isNew = !heroKnowledge.Any(k => k.FactId == factId);
        RecordKnowledge(factId, channel);
        var fact = worldFacts.FirstOrDefault(f => f.Id == factId);
        var subjectId = fact?.SubjectId
            ?? (factId.StartsWith("npc_dead_", StringComparison.Ordinal) ? factId["npc_dead_".Length..]
                : factId.StartsWith("npc_dead:", StringComparison.Ordinal) ? factId["npc_dead:".Length..] : factId);

        foreach (var quest in AllQuestDefinitions().ToList())
        {
            if (!quests.TryGetValue(quest.Id, out var state)) continue;
            var dep = quest.Dependencies.FirstOrDefault(d => d.TargetId == subjectId);
            var notifPolicy = dep?.NotificationPolicy ?? fact?.NotificationPolicy ?? "immediate";
            if (notifPolicy == "silent") continue;

            if (state.KnownStatus != state.Status || state.KnownStepId != state.StepId)
            {
                state.KnownStatus = state.Status;
                state.KnownStepId = state.StepId;
                state.PendingFactId = null;
                if (state.Status is "failed" or "unavailable")
                {
                    CleanupQuestItemsOnTerminal(quest.Id);
                    Event("quest", state.Status == "unavailable"
                        ? $"Обнаружено: задание «{quest.Name}» больше недоступно."
                        : $"Обнаружено: задание «{quest.Name}» провалено.");
                }
                else if (StepOf(quest, state) is { } currentStep)
                {
                    Event("quest", $"Обновлено задание «{quest.Name}»: {currentStep.Title}");
                    if (currentStep.JournalText is { Length: > 0 } journal) Event("quest", journal);
                    Advance(quest, state);
                }
            }
            else if (isNew)
            {
                Advance(quest, state);
            }
        }
    }

    private void DiscoverFactsAboutSubject(string subjectId, string channel)
    {
        foreach (var fact in worldFacts.Where(f => f.SubjectId == subjectId || f.Id == subjectId).ToList())
        {
            if (CanLearnViaChannel(fact, channel))
            {
                GrantKnowledge(fact.Id, channel);
            }
        }
    }

    private void DiscoverFactsInZone(string zoneId, string channel)
    {
        foreach (var fact in worldFacts.Where(f => f.DiscoveryZoneId == zoneId).ToList())
        {
            if (CanLearnViaChannel(fact, channel))
            {
                GrantKnowledge(fact.Id, channel);
            }
        }
    }

    private void CheckRegionEntryKnowledge(string zoneId)
    {
        foreach (var fact in worldFacts.Where(f => f.DiscoveryZoneId == zoneId).ToList())
        {
            if (CanLearnViaChannel(fact, "region_entry"))
            {
                GrantKnowledge(fact.Id, "region_entry");
            }
        }
    }

    private void CheckProximityKnowledge()
    {
        if (worldFacts.Count == 0) return;
        var hero = Player;
        foreach (var fact in worldFacts)
        {
            if (heroKnowledge.Any(k => k.FactId == fact.Id)) continue;
            if (fact.X is { } fx && fact.Z is { } fz && Distance(hero.X, hero.Z, fx, fz) <= 5.0)
            {
                if (CanLearnViaChannel(fact, "discovery"))
                {
                    GrantKnowledge(fact.Id, "discovery");
                }
            }
        }
    }

    private bool CanLearnViaChannel(WorldFactState fact, string channel)
    {
        var policies = AllQuestDefinitions()
            .SelectMany(q => q.Dependencies)
            .Where(d => d.TargetId == fact.SubjectId)
            .Select(d => d.NotificationPolicy ?? "immediate")
            .ToList();
        if (policies.Count == 0 && !string.IsNullOrEmpty(fact.NotificationPolicy))
        {
            policies.Add(fact.NotificationPolicy);
        }
        if (policies.Count == 0) return true;
        if (policies.All(p => p == "silent")) return false;
        return channel switch
        {
            "region_entry" => policies.Any(p => p is "on_region_entry" or "immediate"),
            "discovery" => policies.Any(p => p is "on_discovery" or "on_witness" or "on_region_entry" or "immediate"),
            "message" => policies.Any(p => p is "on_message" or "on_discovery" or "immediate"),
            "rumor" => policies.Any(p => p is "on_rumor" or "on_discovery" or "immediate"),
            _ => true
        };
    }

    // ---------- Deadlines (ADR-P2-07) ----------
    private void TickDeadlines()
    {
        foreach (var quest in AllQuestDefinitions().ToList())
        {
            if (!quests.TryGetValue(quest.Id, out var state)) continue;
            if (state.Status is not ("active" or "offered")) continue;

            // TIME-04: Deterministic order: check objective completion before expiration
            Advance(quest, state);
            if (state.Status is not ("active" or "offered")) continue;

            // Step deadline check first
            var step = StepOf(quest, state);
            if (state.Status == "active" && state.StepDeadlineDueTick is { } stepDue && Tick >= stepDue && step?.Deadline is { } sdl)
            {
                state.StepDeadlineDueTick = null;
                state.DeadlineExpired = true;
                ApplyDeadlineOutcome(quest, state, sdl);
                continue;
            }

            // Quest deadline check
            if (state.DeadlineDueTick is { } questDue && Tick >= questDue && quest.Deadline is { } qdl)
            {
                state.DeadlineDueTick = null;
                state.DeadlineExpired = true;
                ApplyDeadlineOutcome(quest, state, qdl);
            }
        }
    }

    private void ApplyDeadlineOutcome(QuestDefinition quest, QuestState state, QuestDeadline dl)
    {
        var outcome = dl.Outcome;
        ApplyEffects(dl.Effects, quest.Id, "deadline");
        if (!string.IsNullOrEmpty(dl.ExpiredText)) Event("quest", dl.ExpiredText);

        switch (outcome)
        {
            case "unavailable":
                state.Status = "unavailable";
                state.KnownStatus = "unavailable";
                CleanupQuestItemsOnTerminal(quest.Id);
                Event("quest", $"Время истекло: задание «{quest.Name}» больше недоступно.");
                break;

            case "alternate_path":
                if (!string.IsNullOrEmpty(dl.TargetStepId) && Steps(quest).FirstOrDefault(s => s.Id == dl.TargetStepId) is { } altStep)
                {
                    state.Status = "active";
                    state.KnownStatus = "active";
                    TransitionToStep(quest, state, altStep, notifyHero: true);
                    Event("quest", $"Время истекло: задание «{quest.Name}» перешло на этап «{altStep.Title}».");
                    Advance(quest, state);
                }
                else
                {
                    goto default;
                }
                break;

            case "skip_step":
                var steps = Steps(quest);
                var nextStep = !string.IsNullOrEmpty(dl.TargetStepId)
                    ? steps.FirstOrDefault(s => s.Id == dl.TargetStepId)
                    : StepOf(quest, state)?.NextStepId is { Length: > 0 } expNext
                        ? steps.FirstOrDefault(s => s.Id == expNext)
                        : steps.SkipWhile(s => s.Id != state.StepId).Skip(1).FirstOrDefault();
                if (nextStep is not null)
                {
                    state.Status = "active";
                    state.KnownStatus = "active";
                    TransitionToStep(quest, state, nextStep, notifyHero: true);
                    Event("quest", $"Время этапа истекло: переход к «{nextStep.Title}».");
                    Advance(quest, state);
                }
                else
                {
                    CompleteWithOutcome(quest, state, dl.OutcomeId, "completed");
                }
                break;

            case "change_reward":
                state.RewardChanged = true;
                Event("quest", $"Срок срочного выполнения «{quest.Name}» истёк: награда изменена.");
                break;

            default: // "fail"
                state.Status = "failed";
                state.KnownStatus = "failed";
                CleanupQuestItemsOnTerminal(quest.Id);
                Event("quest", $"Время истекло: задание «{quest.Name}» провалено.");
                break;
        }
    }

    // ---------- Scripted Quest Interactions & Effects ----------
    private bool TryTriggerQuestInteraction(string triggerType, string targetId)
    {
        foreach (var inter in interactionDefinitions)
        {
            if (inter.TriggerType != triggerType || inter.TargetId != targetId) continue;
            if (inter.ConsumeOnUse && consumedInteractions.Contains(inter.Id)) continue;
            if (!inter.Conditions.All(Condition)) continue;

            if (inter.Choices.Count == 0)
            {
                if (inter.ConsumeOnUse) consumedInteractions.Add(inter.Id);
                if (inter.Description.Length > 0) Event("info", $"{inter.Name}: {inter.Description}");
                return true;
            }

            var choices = inter.Choices
                .Select(c =>
                {
                    var ok = c.Conditions.All(Condition);
                    return new PendingInteractionChoice
                    {
                        Id = c.Id,
                        Text = c.Text,
                        Available = ok,
                        LockedReason = ok ? null : "Не выполнены условия"
                    };
                })
                .Where(c => c.Available || inter.HideWhenUnavailable != true)
                .ToList();

            activeInteraction = new PendingInteractionState
            {
                InteractionId = inter.Id,
                Title = inter.Name,
                Description = inter.Description,
                Choices = choices
            };
            Event("dialogue", $"{inter.Name}: {inter.Description}");
            return true;
        }
        return false;
    }

    private void ChooseInteraction(string? interactionId, string? choiceId)
    {
        if (string.IsNullOrEmpty(choiceId)) return;
        var targetId = interactionId ?? activeInteraction?.InteractionId;
        if (string.IsNullOrEmpty(targetId)) return;
        var inter = interactionDefinitions.FirstOrDefault(i => i.Id == targetId);
        if (inter is null) return;
        if (inter.ConsumeOnUse && consumedInteractions.Contains(inter.Id))
        {
            Event("error", "Это действие уже было выполнено.");
            activeInteraction = null;
            return;
        }
        var choice = inter.Choices.FirstOrDefault(c => c.Id == choiceId);
        if (choice is null || !choice.Conditions.All(Condition))
        {
            Event("error", "Этот вариант сейчас недоступен.");
            return;
        }

        if (inter.ConsumeOnUse) consumedInteractions.Add(inter.Id);
        activeInteraction = null;
        if (!string.IsNullOrEmpty(choice.ResultText)) Event("dialogue", choice.ResultText);
        ApplyEffects(choice.Effects, inter.Id, choice.Id);
        QuestEvent("choice", choice.Id);
        QuestEvent("interact", inter.Id);
        QuestEvent("inspect", inter.Id);
    }

    // Allowed by the schema but not implemented yet. GameplayRules warns the author about them.
    internal static readonly HashSet<string> UnsupportedQuestEffects = new(StringComparer.Ordinal) { "spawn_npc", "despawn_npc", "change_zone_danger", "assign_job", "open_training" };
    internal static readonly HashSet<string> UnsupportedQuestTriggers = new(StringComparer.Ordinal) { "zoneEnter", "worldEvent", "interaction", "clockTick" };

    private void ApplyEffects(IReadOnlyList<QuestEffect> effectsList, string contextId, string subId)
    {
        for (var i = 0; i < effectsList.Count; i++)
        {
            var effect = effectsList[i];
            var receiptKey = $"effect-{contextId}-{subId}-{i}-{effect.Type}-{effect.TargetId}";
            if (UnsupportedQuestEffects.Contains(effect.Type))
            {
                Event("warning", $"Эффект «{effect.Type}» пока не работает и пропущен.");
                continue;
            }

            if (TaleEffect(effect)) continue;
            switch (effect.Type)
            {
                case "setFlag":
                case "set_flag":
                    if (!string.IsNullOrEmpty(effect.TargetId))
                    {
                        flags.Add(effect.TargetId);
                        RecheckQuests();
                    }
                    break;
                case "clearFlag":
                case "clear_flag":
                    if (!string.IsNullOrEmpty(effect.TargetId))
                    {
                        flags.Remove(effect.TargetId);
                        RecheckQuests();
                    }
                    break;
                case "make_hungry":
                    if (Library.Beasts.Wild.Any(b => Library.Beasts.KindOf(Library.Beasts.BeastOf(b.MotionSet)!) == effect.TargetId)) flags.Add(HungryFlag + effect.TargetId);
                    break;
                case "set_weather":
                    OrderWeather(effect.TargetId, effect.Amount ?? 0);
                    break;
                case "giveItem":
                case "grant_item":
                    if (!string.IsNullOrEmpty(effect.TargetId) && rewardReceipts.Add(receiptKey))
                    {
                        var count = Math.Max(1L, effect.Amount ?? 1L);
                        AddItem(effect.TargetId, count);
                    }
                    break;
                case "removeItem":
                case "remove_item":
                    if (!string.IsNullOrEmpty(effect.TargetId))
                    {
                        var count = Math.Max(1L, effect.Amount ?? 1L);
                        while (count-- > 0 && RemoveItem(effect.TargetId)) { }
                        RecheckQuests();
                    }
                    break;
                case "giveGold":
                case "grant_gold":
                    if (rewardReceipts.Add(receiptKey))
                    {
                        Gold = Math.Max(0L, Gold + (effect.Amount ?? 0L));
                    }
                    break;
                case "take_gold":
                    if (rewardReceipts.Add(receiptKey))
                    {
                        Gold = Math.Max(0L, Gold - Math.Abs(effect.Amount ?? 0L));
                    }
                    break;
                case "giveXp":
                case "grant_xp":
                    if (rewardReceipts.Add(receiptKey))
                    {
                        GainXp(effect.Amount ?? 0L);
                    }
                    break;
                case "startQuest":
                case "start_quest":
                    if (!string.IsNullOrEmpty(effect.TargetId) && FindQuestDefinition(effect.TargetId) is { } qToStart && CanStart(qToStart))
                    {
                        StartQuest(qToStart, null);
                    }
                    break;
                case "offer_quest":
                    if (!string.IsNullOrEmpty(effect.TargetId) && FindQuestDefinition(effect.TargetId) is { } qToOffer && CanStart(qToOffer))
                    {
                        OfferQuest(qToOffer, null);
                    }
                    break;
                case "advanceQuest":
                case "advance_quest_step":
                    if (!string.IsNullOrEmpty(effect.TargetId))
                    {
                        QuestEvent("interact", effect.TargetId);
                    }
                    break;
                case "completeQuest":
                case "complete_quest":
                    if (!string.IsNullOrEmpty(effect.TargetId) && FindQuestDefinition(effect.TargetId) is { } qToComp && quests.TryGetValue(qToComp.Id, out var qsComp))
                    {
                        CompleteWithOutcome(qToComp, qsComp, effect.Value, "completed");
                    }
                    break;
                case "failQuest":
                case "fail_quest":
                    if (!string.IsNullOrEmpty(effect.TargetId) && FindQuestDefinition(effect.TargetId) is { } qToFail && quests.TryGetValue(qToFail.Id, out var qsFail))
                    {
                        CompleteWithOutcome(qToFail, qsFail, effect.Value, "failed");
                    }
                    break;
                case "grantKnowledge":
                case "grant_knowledge":
                case "recordFact":
                case "record_world_fact":
                    if (!string.IsNullOrEmpty(effect.TargetId))
                    {
                        if (effect.Type is "recordFact" or "record_world_fact" && !worldFacts.Any(f => f.Id == effect.TargetId))
                        {
                            worldFacts.Add(new WorldFactState
                            {
                                Id = effect.TargetId,
                                Kind = "custom",
                                SubjectId = effect.TargetId,
                                Value = effect.Value ?? "true",
                                Tick = Tick,
                                NotificationPolicy = effect.NotificationPolicy ?? "immediate",
                                DiscoveryZoneId = effect.DiscoveryZoneId,
                                DiscoveryItemId = effect.DiscoveryItemId
                            });
                        }
                        if (effect.Type is "grantKnowledge" or "grant_knowledge" || (effect.NotificationPolicy ?? "immediate") == "immediate")
                        {
                            GrantKnowledge(effect.TargetId, "message");
                        }
                    }
                    break;
                case "trigger_world_event":
                    if (!string.IsNullOrEmpty(effect.TargetId))
                    {
                        TriggerWorldEvent(effect.TargetId, effect.Value ?? "world");
                    }
                    break;
                case "logMessage":
                case "log_message":
                    if (!string.IsNullOrEmpty(effect.Value))
                    {
                        Event("info", effect.Value);
                    }
                    break;
                case "kill_npc":
                    if (!string.IsNullOrEmpty(effect.TargetId))
                    {
                        var targetActor = actors.FirstOrDefault(a => (a.Id == effect.TargetId || a.CharacterId == effect.TargetId) && a.Alive);
                        if (targetActor is not null)
                        {
                            if (IsCharacterProtected(targetActor.CharacterId, out var protMsg))
                            {
                                Event("info", protMsg, targetActor.X, targetActor.Z);
                            }
                            else
                            {
                                targetActor.Hp = 0;
                                Die(targetActor);
                            }
                        }
                    }
                    break;
                case "start_dialogue":
                    if (!string.IsNullOrEmpty(effect.TargetId))
                    {
                        StartDialogue(effect.SecondaryId ?? effect.Value, effect.TargetId);
                    }
                    break;
                case "change_relationship":
                    if (!string.IsNullOrEmpty(effect.TargetId))
                    {
                        var delta = effect.Amount ?? 15;
                        AdjustRelationship(effect.TargetId, string.IsNullOrEmpty(effect.SecondaryId) ? PlayerId : effect.SecondaryId!,
                            trustDelta: delta, affectionDelta: delta, familiarityDelta: 10, forcedKind: effect.Value);
                    }
                    break;
                case "trigger_quarrel":
                    if (!string.IsNullOrEmpty(effect.TargetId))
                    {
                        SocialInteract(effect.TargetId, string.IsNullOrEmpty(effect.SecondaryId) ? PlayerId : effect.SecondaryId!, "quarrel");
                    }
                    break;
                case "reconcile_npcs":
                    if (!string.IsNullOrEmpty(effect.TargetId))
                    {
                        SocialInteract(effect.TargetId, string.IsNullOrEmpty(effect.SecondaryId) ? PlayerId : effect.SecondaryId!, "reconcile");
                    }
                    break;
                case "spread_rumor":
                    if (!string.IsNullOrEmpty(effect.TargetId))
                    {
                        if (!string.IsNullOrEmpty(effect.SecondaryId))
                        {
                            PropagateRumor(effect.TargetId, effect.SecondaryId!, effect.Value ?? effect.TargetId);
                        }
                        else
                        {
                            RecordNpcBelief(effect.TargetId, effect.Value ?? "rumor_fact", effect.TargetId, effect.Value ?? "rumor", "rumor", confidence: 75);
                        }
                    }
                    break;
                case "record_npc_memory":
                    if (!string.IsNullOrEmpty(effect.TargetId))
                    {
                        RecordNpcMemory(effect.TargetId, "quest_event", effect.SecondaryId ?? effect.TargetId, effect.Value ?? "event", importance: effect.Amount ?? 75, pinned: true);
                    }
                    break;
                case "change_npc_goal":
                    if (!string.IsNullOrEmpty(effect.TargetId) && ResolveNpcState(effect.TargetId) is { } goalNpc)
                    {
                        npcStates[goalNpc.NpcId] = goalNpc with
                        {
                            CurrentGoal = effect.Value ?? "custom_goal",
                            GoalHoldUntilTick = Tick + (effect.Amount ?? 300)
                        };
                    }
                    break;
                case "open_vacancy":
                    if (!string.IsNullOrEmpty(effect.TargetId) && settlements.TryGetValue(effect.TargetId, out var stOpen))
                    {
                        EnsureOpenVacancyForRole(stOpen.SettlementId, effect.Value ?? "worker");
                        if (settlements.TryGetValue(effect.TargetId, out var stOpenUpd))
                            EvaluateSettlementVacancies(stOpenUpd.SettlementId);
                    }
                    break;
                case "assign_vacancy":
                    if (!string.IsNullOrEmpty(effect.TargetId))
                    {
                        AssignVacancy(effect.TargetId, effect.Value ?? "", effect.SecondaryId ?? "", forced: (effect.Amount ?? 0) < 0);
                    }
                    break;
                case "change_settlement_metric":
                    if (!string.IsNullOrEmpty(effect.TargetId))
                    {
                        ReportSettlementDeficit(effect.TargetId, effect.Value ?? "food", Math.Abs(effect.Amount ?? 25));
                    }
                    break;
                case "enable_spawn_source":
                    if (!string.IsNullOrEmpty(effect.TargetId) && spawnLedgers.TryGetValue(effect.TargetId, out var slEn))
                    {
                        spawnLedgers[slEn.SourceId] = slEn with { Enabled = true, LastStatusReason = "enabled" };
                        UpdateSpawnSources(initial: false);
                    }
                    break;
                case "disable_spawn_source":
                    if (!string.IsNullOrEmpty(effect.TargetId) && spawnLedgers.TryGetValue(effect.TargetId, out var slDis))
                    {
                        spawnLedgers[slDis.SourceId] = slDis with { Enabled = false, LastStatusReason = "disabled" };
                    }
                    break;
            }
        }
    }

    // ---------- Dynamic Quests from Templates (ADR-P2-05) ----------
    private void TriggerWorldEvent(string eventType, string subjectId, string? worldEventId = null)
    {
        var safeSub = new string(subjectId.Select(ch => char.IsLetterOrDigit(ch) || ch is '_' or '-' ? ch : '_').ToArray());
        var evId = string.IsNullOrEmpty(worldEventId) ? $"{eventType}_{safeSub}_{Tick}" : worldEventId;
        if (dynamicQuests.Any(d => d.WorldEventId == evId))
        {
            return;
        }

        foreach (var tpl in dynamicTemplates.Where(t => t.WorldEventType == eventType))
        {
            if (!tpl.Conditions.All(Condition)) continue;

            var activeCount = dynamicQuests.Count(d =>
                d.TemplateId == tpl.Id
                && quests.TryGetValue(d.Quest.Id, out var qs)
                && qs.Status is "active" or "offered");
            if (activeCount >= tpl.MaxActiveInstances) continue;

            var cooldownKey = $"{tpl.Id}_{safeSub}";
            if (dynamicCooldowns.TryGetValue(cooldownKey, out var availAt) && Tick < availAt) continue;
            if (dynamicCooldowns.TryGetValue(tpl.Id, out var tplAvailAt) && Tick < tplAvailAt) continue;

            var materialized = MaterializeDynamicQuestFromTemplate(tpl, subjectId, out var instanceId);
            if (materialized is null)
            {
                Event("error", $"Шаблон динамического задания «{tpl.Id}»: не удалось связать обязательные параметры для «{subjectId}».");
                continue;
            }

            var instanceSeed = ComputeDynamicSeed(tpl.Id, subjectId);
            var instance = new DynamicQuestInstance
            {
                InstanceId = instanceId,
                TemplateId = tpl.Id,
                WorldEventId = evId,
                SubjectId = subjectId,
                CreatedAtTick = Tick,
                Seed = (long)(instanceSeed & 0x7FFFFFFFFFFFFFFFUL),
                Quest = materialized
            };
            dynamicQuests.Add(instance);
            stepCache.Remove(materialized.Id);
            if (tpl.CooldownTicks > 0)
            {
                dynamicCooldowns[cooldownKey] = Tick + tpl.CooldownTicks;
                dynamicCooldowns[tpl.Id] = Tick + tpl.CooldownTicks;
            }

            if (materialized.StartMode == "offer_and_accept")
            {
                OfferQuest(materialized, characters.TryGetValue(materialized.GiverCharacterId, out var giver) ? giver.Name : null);
            }
            else if (materialized.StartMode == "hidden_start")
            {
                StartHiddenQuest(materialized);
            }
            else
            {
                StartQuest(materialized, null);
            }
        }
    }

    private QuestDefinition? MaterializeDynamicQuestFromTemplate(DynamicQuestTemplate tpl, string subjectId, out string instanceId)
    {
        var safeSub = new string(subjectId.Select(ch => char.IsLetterOrDigit(ch) || ch is '_' or '-' ? ch : '_').ToArray());
        instanceId = $"dyn_{tpl.Id}_{safeSub}_{Tick}";

        var bindings = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var part in subjectId.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = part.IndexOf('=');
            if (eq > 0) bindings[part[..eq]] = part[(eq + 1)..];
        }

        var giverId = bindings.GetValueOrDefault("giver") ?? tpl.GiverCharacterId ?? "";
        var zoneId = bindings.GetValueOrDefault("zone") ?? tpl.TargetZoneId ?? (zones.ContainsKey(subjectId) ? subjectId : "");
        var itemId = bindings.GetValueOrDefault("item") ?? tpl.TargetItemId ?? (items.ContainsKey(subjectId) ? subjectId : "");
        var charId = bindings.GetValueOrDefault("character") ?? tpl.TargetCharacterId ?? (characters.ContainsKey(subjectId) ? subjectId : "");

        var targetId = tpl.ObjectiveType switch
        {
            "collect" or "deliver" or "useItem" => itemId,
            "enterZone" or "discoverZone" or "reachMarker" => zoneId,
            "talk" or "payGold" or "defeat" or "kill" => !string.IsNullOrEmpty(charId) ? charId : giverId,
            _ => !string.IsNullOrEmpty(itemId) ? itemId : !string.IsNullOrEmpty(zoneId) ? zoneId : charId
        };

        if (string.IsNullOrEmpty(targetId)) return null;
        if (string.IsNullOrEmpty(giverId)) giverId = characters.Keys.FirstOrDefault() ?? "";
        if (!characters.ContainsKey(giverId)) return null;

        // DYN-04: If dynamic quest tries to bind to dead NPC
        var isGiverDead = permanentDeadNpcIds.Contains(giverId)
            || (npcStates.TryGetValue(giverId, out var gs) && !gs.Alive)
            || (actors.FirstOrDefault(a => a.CharacterId == giverId || a.Id == giverId) is { } ga && !ga.Alive);

        if (isGiverDead)
        {
            var fallbackGiver = bindings.GetValueOrDefault("fallbackGiver");
            if (!string.IsNullOrEmpty(fallbackGiver) && characters.ContainsKey(fallbackGiver)
                && !permanentDeadNpcIds.Contains(fallbackGiver)
                && (!npcStates.TryGetValue(fallbackGiver, out var fgs) || fgs.Alive)
                && (actors.FirstOrDefault(a => a.CharacterId == fallbackGiver || a.Id == fallbackGiver) is not { Alive: false }))
            {
                giverId = fallbackGiver;
            }
            else
            {
                Event("error", $"Динамическое задание «{tpl.Id}»: квестодатель «{giverId}» мёртв, генерация отклонена без битых ссылок.");
                return null;
            }
        }

        var validTarget = tpl.ObjectiveType switch
        {
            "collect" or "deliver" or "useItem" => items.ContainsKey(targetId),
            "enterZone" or "discoverZone" or "reachMarker" => zones.ContainsKey(targetId),
            "talk" or "payGold" or "defeat" or "kill" => characters.ContainsKey(targetId),
            _ => true
        };
        if (!validTarget) return null;

        bindings["target"] = targetId;
        bindings["giver"] = characters.TryGetValue(giverId, out var gDef) ? gDef.Name : giverId;
        bindings["zone"] = zones.TryGetValue(zoneId, out var zDef) ? zDef.Name : zoneId;
        bindings["item"] = items.TryGetValue(itemId, out var iDef) ? iDef.Name : itemId;
        bindings["character"] = characters.TryGetValue(charId, out var cDef) ? cDef.Name : charId;
        bindings["count"] = tpl.TargetCount.ToString();

        var title = BindString(tpl.TitleTemplate, bindings);
        var offer = BindString(tpl.OfferTextTemplate, bindings);
        var progress = BindString(tpl.ProgressTextTemplate, bindings);
        var complete = BindString(tpl.CompleteTextTemplate, bindings);
        if (title.Contains('{') || offer.Contains('{') || progress.Contains('{') || complete.Contains('{')) return null;

        var objective = new QuestObjective
        {
            Id = "dyn_obj_1",
            Type = tpl.ObjectiveType,
            TargetId = targetId,
            Count = Math.Max(1L, tpl.TargetCount),
            Text = title,
            NavigationHint = tpl.NavigationHint
        };

        return new QuestDefinition
        {
            Id = instanceId,
            Name = title,
            GiverCharacterId = giverId,
            OfferText = offer,
            ProgressText = progress,
            CompleteText = complete,
            RewardGold = tpl.RewardGold,
            RewardXp = tpl.RewardXp,
            RewardItemIds = [.. tpl.RewardItemIds],
            RewardFlags = [.. tpl.RewardFlags],
            StartMode = tpl.StartMode,
            NavigationHint = tpl.NavigationHint,
            Deadline = tpl.DeadlineTicks is > 0 and var dTicks
                ? new QuestDeadline
                {
                    StartTrigger = tpl.StartMode == "offer_and_accept" ? "on_offer" : "on_accept",
                    DurationTicks = dTicks,
                    Outcome = tpl.DeadlineOutcome ?? "fail"
                }
                : null,
            Steps =
            [
                new QuestStep
                {
                    Id = "step_1",
                    Title = title,
                    JournalText = offer,
                    Objectives = [objective],
                    NavigationHint = tpl.NavigationHint
                }
            ]
        };
    }

    private static string BindString(string input, Dictionary<string, string> bindings)
    {
        var result = input;
        foreach (var (k, v) in bindings)
        {
            if (!string.IsNullOrEmpty(v))
            {
                result = result.Replace("{" + k + "}", v, StringComparison.Ordinal);
            }
        }
        return result;
    }

    private ulong ComputeDynamicSeed(string templateId, string subjectId)
    {
        var hash = 14695981039346656037UL;
        void Mix(byte value) { hash ^= value; hash *= 1099511628211UL; }
        for (var i = 0; i < 8; i++) Mix((byte)(seed >> (8 * i)));
        for (var i = 0; i < 8; i++) Mix((byte)((ulong)Tick >> (8 * i)));
        foreach (var b in System.Text.Encoding.UTF8.GetBytes(templateId + ":" + subjectId)) Mix(b);
        return hash;
    }

    private void RecordDynamicQuestCompletion(string questId)
    {
        var inst = dynamicQuests.FirstOrDefault(d => d.Quest.Id == questId);
        if (inst is null) return;
        var tpl = dynamicTemplates.FirstOrDefault(t => t.Id == inst.TemplateId);
        if (tpl is not null && tpl.CooldownTicks > 0)
        {
            var safeSub = new string(inst.SubjectId.Select(ch => char.IsLetterOrDigit(ch) || ch is '_' or '-' ? ch : '_').ToArray());
            dynamicCooldowns[tpl.Id] = Tick + tpl.CooldownTicks;
            dynamicCooldowns[$"{tpl.Id}_{safeSub}"] = Tick + tpl.CooldownTicks;
        }
    }

    // ---------- Navigation Hints & Map Markers (ADR-P2-04) ----------
    private List<QuestMapMarker> ComputeQuestMarkers()
    {
        if (navigationHintPreference == "off") return [];
        var markers = new List<QuestMapMarker>();

        // Offer markers (!) on quest givers for available or offered quests
        foreach (var quest in AllQuestDefinitions())
        {
            if (quest.StartMode == "hidden_start" || quest.Triggers.Count > 0 || string.IsNullOrEmpty(quest.GiverCharacterId)) continue;
            quests.TryGetValue(quest.Id, out var qState);
            if (qState is not null && qState.Status != "offered") continue;
            if (qState is null && !CanStart(quest)) continue;
            var giverActor = actors.FirstOrDefault(a => a.CharacterId == quest.GiverCharacterId && a.Alive);
            if (giverActor is null) continue;
            markers.Add(new QuestMapMarker
            {
                Id = $"offer-{quest.Id}",
                QuestId = quest.Id,
                Kind = "quest_offer",
                Label = quest.Name,
                X = giverActor.X,
                Z = giverActor.Z,
                Radius = 1.5
            });
        }

        // Active quest step/objective markers
        foreach (var quest in AllQuestDefinitions())
        {
            if (!quests.TryGetValue(quest.Id, out var state) || state.Status != "active" || state.IsHidden == true) continue;
            var visibleStepId = state.KnownStepId ?? state.StepId;
            var step = Steps(quest).FirstOrDefault(s => s.Id == visibleStepId);
            if (step is null) continue;

            foreach (var obj in step.Objectives.Where(o => !state.Done.Contains(o.Id)))
            {
                var rawHint = obj.NavigationHint ?? step.NavigationHint ?? quest.NavigationHint ?? "exact_marker";
                var effectiveHint = ApplyHintPreference(rawHint, navigationHintPreference);
                if (effectiveHint is "hidden" or "text_only") continue;

                if (TryResolveObjectiveLocation(quest, obj, out var x, out var z, out var radius))
                {
                    if (effectiveHint == "approximate_area")
                    {
                        var areaRadius = obj.SearchRadius ?? step.SearchRadius ?? (radius > 0 ? radius : 12.0);
                        markers.Add(new QuestMapMarker
                        {
                            Id = $"obj-{quest.Id}-{step.Id}-{obj.Id}",
                            QuestId = quest.Id,
                            ObjectiveId = obj.Id,
                            Kind = "objective_area",
                            Label = obj.Text,
                            X = x,
                            Z = z,
                            Radius = areaRadius
                        });
                    }
                    else
                    {
                        markers.Add(new QuestMapMarker
                        {
                            Id = $"obj-{quest.Id}-{step.Id}-{obj.Id}",
                            QuestId = quest.Id,
                            ObjectiveId = obj.Id,
                            Kind = "objective_exact",
                            Label = obj.Text,
                            X = x,
                            Z = z,
                            Radius = radius > 0 ? radius : 1.5
                        });
                    }
                }
            }
        }

        return markers;
    }

    private static string ApplyHintPreference(string rawHint, string preference) => preference switch
    {
        "off" => "hidden",
        "text_only" => "text_only",
        "approximate" => rawHint == "exact_marker" ? "approximate_area" : rawHint,
        _ => rawHint
    };

    private bool TryResolveObjectiveLocation(QuestDefinition quest, QuestObjective obj, out double x, out double z, out double radius)
    {
        x = 0; z = 0; radius = 0;
        if (obj.TargetX is { } tx && obj.TargetZ is { } tz)
        {
            x = tx; z = tz; radius = obj.SearchRadius ?? 0;
            return true;
        }

        var targetCharId = obj.Type == "deliver" ? quest.GiverCharacterId : obj.TargetId;
        if (obj.Type is "talk" or "payGold" or "deliver" or "defeat" or "kill")
        {
            var npc = actors.FirstOrDefault(a => a.CharacterId == targetCharId && a.Alive)
                ?? actors.FirstOrDefault(a => a.CharacterId == targetCharId);
            if (npc is not null)
            {
                x = npc.X; z = npc.Z;
                return true;
            }
        }

        if (zones.TryGetValue(obj.TargetId, out var zone))
        {
            x = zone.X; z = zone.Z;
            radius = zone.Radius ?? Math.Max(zone.Width ?? 6, zone.Depth ?? 6) * 0.5;
            return true;
        }

        var placement = placements.Values.FirstOrDefault(p => p.Placement.Id == obj.TargetId || p.Components.Links?.DefinitionId == obj.TargetId);
        if (placement.Placement is not null)
        {
            x = placement.Placement.X; z = placement.Placement.Z;
            return true;
        }

        return false;
    }

    // ---------- Defeat & Talking ----------
    /// <summary>Defeat sends steps with a failure path there; quests without one keep their progress.</summary>
    private void QuestsOnHeroDefeat()
    {
        foreach (var quest in AllQuestDefinitions().ToList())
            if (quests.TryGetValue(quest.Id, out var state) && state.Status == "active" && StepOf(quest, state)?.FailureStepId is { Length: > 0 } failure)
            {
                if (Steps(quest).Any(s => s.Id == failure))
                {
                    state.StepId = failure;
                    if (state.KnownStepId is not null) state.KnownStepId = failure;
                    state.Done.Clear();
                    state.Counts.Clear();
                    Event("quest", $"{quest.Name}: этап провален.");
                }
                else
                {
                    state.Status = "failed";
                    if (state.KnownStatus is not null) state.KnownStatus = "failed";
                    CleanupQuestItemsOnTerminal(quest.Id);
                    Event("quest", $"Задание «{quest.Name}» провалено.");
                }
            }
    }

    private void Talk(CharacterDefinition npc)
    {
        // Share rumors for any pending world facts with on_rumor policy
        foreach (var fact in worldFacts.ToList())
        {
            if (CanLearnViaChannel(fact, "rumor") && !heroKnowledge.Any(k => k.FactId == fact.Id))
            {
                var requiresRumor = AllQuestDefinitions()
                    .SelectMany(q => q.Dependencies)
                    .Any(d => d.TargetId == fact.SubjectId && d.NotificationPolicy == "on_rumor")
                    || fact.NotificationPolicy == "on_rumor";
                if (requiresRumor)
                {
                    GrantKnowledge(fact.Id, "rumor");
                }
            }
        }

        var said = QuestEvent("talk", npc.Id);
        if (StartDialogue(npc.Id))
        {
            said = true;
        }
        else if (ResolveNpcState(npc.Id) is { } shopNpc && !IsNpcShopOpen(shopNpc, out _))
        {
            said = true;
        }
        foreach (var quest in AllQuestDefinitions().ToList())
        {
            if (!quests.TryGetValue(quest.Id, out var state) || state.Status != "active" || StepOf(quest, state) is not { } step) continue;
            // Paying and handing over items happen in conversation with the right character.
            foreach (var o in step.Objectives.Where(o => !state.Done.Contains(o.Id)))
            {
                if (o.Type == "payGold" && o.TargetId == npc.Id)
                {
                    if (Gold < o.Count) { Event("dialogue", $"{npc.Name}: Нужно {o.Count} золота."); said = true; continue; }
                    Gold -= o.Count; state.Done.Add(o.Id); Event("quest", $"Оплачено {o.Count} золота: {o.Text}"); said = true;
                }
                else if (o.Type == "deliver" && quest.GiverCharacterId == npc.Id && Have(o.TargetId) >= o.Count)
                {
                    for (var i = 0; i < o.Count; i++)
                    {
                        if (!RemoveItem(o.TargetId))
                        {
                            if (EquipmentSlots.All.FirstOrDefault(slot => Worn(slot) == o.TargetId) is { } from) worn.Remove(from);
                        }
                    }
                    state.Done.Add(o.Id); Event("quest", $"Передано: {items[o.TargetId].Name} ×{o.Count}."); said = true;
                }
            }
            Advance(quest, state);
        }
        foreach (var quest in AllQuestDefinitions().ToList())
        {
            if (quest.GiverCharacterId != npc.Id) continue;
            quests.TryGetValue(quest.Id, out var state);
            // Giver offers or starts the quest unless it starts only by its own triggers.
            // One whose talk itself asks the hero ("yes, I will do it") needs no second offer beside it.
            if (CanStart(quest) && quest.Triggers.Count == 0 && quest.StartMode != "hidden_start" && !AskedInTalk(quest))
            {
                if (quest.StartMode == "offer_and_accept")
                {
                    OfferQuest(quest, npc.Name);
                }
                else
                {
                    StartQuest(quest, npc.Name);
                }
                said = true;
                continue;
            }
            if (!said && state is { Status: "active" })
            {
                Event("dialogue", $"{npc.Name}: {quest.ProgressText}");
                said = true;
            }
        }
        // A trader with nothing to say shows the goods instead (see Interact).
        if (!said && (npc.Dialogue is { Length: > 0 } || npc.ShopItemIds.Count == 0)) Event("dialogue", $"{npc.Name}: {(npc.Dialogue is { Length: > 0 } line ? line : "…")}");
    }

    private bool AskedInTalk(QuestDefinition quest) => activeDialogue is { } talk && project.Dialogues.FirstOrDefault(d => d.Id == talk.DialogueId) is { } said && said.Nodes.Any(n => n.Choices.Any(c => c.ActionType == "start_quest" && c.ActionTargetId == quest.Id));

    // ---------- Saves ----------
    private List<QuestProgress> QuestStates() => quests.Values.Select(q =>
    {
        var quest = FindQuestDefinition(q.QuestId);
        var index = quest is not null ? Math.Max(0, Steps(quest).FindIndex(s => s.Id == q.StepId)) : 0;
        return new QuestProgress
        {
            QuestId = q.QuestId,
            Status = q.Status,
            ObjectiveIndex = index,
            Count = q.Counts.Values.DefaultIfEmpty(0).Max(),
            StepId = q.StepId,
            DoneObjectiveIds = [.. q.Done],
            Counts = q.Counts.Select(c => new ObjectiveCount { ObjectiveId = c.Key, Count = c.Value }).ToList(),
            IsHidden = q.IsHidden,
            OutcomeId = q.OutcomeId,
            StartedAtTick = q.StartedAtTick,
            DeadlineDueTick = q.DeadlineDueTick,
            StepDeadlineDueTick = q.StepDeadlineDueTick,
            DeadlineExpired = q.DeadlineExpired,
            RewardChanged = q.RewardChanged,
            DynamicInstanceId = q.DynamicInstanceId,
            TitleOverride = q.TitleOverride,
            PendingFactId = q.PendingFactId,
            KnownStatus = q.KnownStatus,
            KnownStepId = q.KnownStepId
        };
    }).ToList();

    private void RestoreQuests(GameWorldState state)
    {
        rewardReceipts.Clear();
        rewardReceipts.UnionWith(state.RewardReceiptIds);
        consumedInteractions.Clear();
        consumedInteractions.UnionWith(state.ConsumedInteractionIds);
        worldFacts.Clear();
        worldFacts.AddRange(state.WorldFacts);
        heroKnowledge.Clear();
        heroKnowledge.AddRange(state.HeroKnowledge);
        dynamicQuests.Clear();
        dynamicQuests.AddRange(state.DynamicQuests);
        dynamicCooldowns.Clear();
        foreach (var dc in state.DynamicCooldowns) dynamicCooldowns[dc.Key] = dc.AvailableAtTick;
        activeInteraction = state.ActiveInteraction;
        trackedQuestId = state.TrackedQuestId;
        navigationHintPreference = string.IsNullOrEmpty(state.NavigationHintPreference) ? "all" : state.NavigationHintPreference;

        quests.Clear();
        stepCache.Clear();
        foreach (var q in state.Quests)
        {
            var quest = FindQuestDefinition(q.QuestId);
            if (quest is null)
            {
                var missingState = new QuestState
                {
                    QuestId = q.QuestId,
                    Status = "definition_missing",
                    StepId = q.StepId ?? "missing",
                    KnownStatus = "definition_missing",
                    KnownStepId = q.StepId ?? "missing"
                };
                quests[q.QuestId] = missingState;
                Event("error", $"Сохранение: описание задания «{q.QuestId}» больше не найдено (переведено в definition_missing).");
                continue;
            }

            var steps = Steps(quest);
            string stepId;
            var status = q.Status;
            var knownStatus = q.KnownStatus;

            if (q.StepId is { Length: > 0 } savedStepId)
            {
                if (steps.Any(s => s.Id == savedStepId))
                {
                    stepId = savedStepId;
                }
                else
                {
                    stepId = savedStepId;
                    status = "definition_missing";
                    knownStatus = "definition_missing";
                    Event("error", $"Сохранение: этап «{savedStepId}» задания «{q.QuestId}» больше не найден (переведено в definition_missing).");
                }
            }
            else
            {
                stepId = steps.Count > 0 ? steps[(int)Math.Clamp(q.ObjectiveIndex, 0, steps.Count - 1)].Id : "missing";
            }

            var restored = new QuestState
            {
                QuestId = q.QuestId,
                Status = status,
                StepId = stepId,
                IsHidden = q.IsHidden,
                OutcomeId = q.OutcomeId,
                StartedAtTick = q.StartedAtTick,
                DeadlineDueTick = q.DeadlineDueTick,
                StepDeadlineDueTick = q.StepDeadlineDueTick,
                DeadlineExpired = q.DeadlineExpired,
                RewardChanged = q.RewardChanged,
                DynamicInstanceId = q.DynamicInstanceId,
                TitleOverride = q.TitleOverride,
                PendingFactId = q.PendingFactId,
                KnownStatus = knownStatus,
                KnownStepId = q.KnownStepId
            };
            restored.Done.UnionWith(q.DoneObjectiveIds);
            foreach (var c in q.Counts) restored.Counts[c.ObjectiveId] = c.Count;
            if (q.StepId is null && q.Count > 0 && steps.FirstOrDefault(s => s.Id == stepId)?.Objectives.FirstOrDefault() is { } legacy)
            {
                restored.Counts[legacy.Id] = q.Count;
            }
            quests[q.QuestId] = restored;
        }
    }
}
