using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// Quest engine rebuilt from the old admin runtime (apps/frontend/src/services/questRuntime.ts):
/// steps with several objectives (optional ones do not block), next/failure steps, start conditions,
/// start triggers and rewards with flags. A quest without steps is a chain of one-objective steps,
/// so simple quests and older saves keep working.
/// </summary>
public sealed partial class GameWorld
{
    private sealed class QuestState
    {
        public required string QuestId; public string Status = "active"; public required string StepId;
        public HashSet<string> Done = new(StringComparer.Ordinal); public Dictionary<string, long> Counts = new(StringComparer.Ordinal);
    }
    private readonly HashSet<string> flags = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<QuestStep>> stepCache = new(StringComparer.Ordinal);

    /// <summary>Level until the progression system is rebuilt: 1 + one level per 100 experience.</summary>
    public long Level => 1 + Xp / 100;

    private List<QuestStep> Steps(QuestDefinition quest)
    {
        if (stepCache.TryGetValue(quest.Id, out var cached)) return cached;
        var steps = quest.Steps.Count > 0 ? quest.Steps : quest.Objectives.Select((o, i) => new QuestStep
        {
            Id = "objective-" + o.Id, Title = o.Text, Objectives = [o],
            NextStepId = i + 1 < quest.Objectives.Count ? "objective-" + quest.Objectives[i + 1].Id : null
        }).ToList();
        return stepCache[quest.Id] = steps;
    }
    private QuestStep? StepOf(QuestDefinition quest, QuestState state) => Steps(quest).FirstOrDefault(s => s.Id == state.StepId);

    // ---------- Conditions, start, triggers ----------
    private bool Condition(QuestCondition c) => c.Type switch
    {
        "questCompleted" => quests.TryGetValue(c.TargetId ?? "", out var s) && s.Status == "completed",
        "questNotCompleted" => !(quests.TryGetValue(c.TargetId ?? "", out var s) && s.Status == "completed"),
        "questActive" => quests.TryGetValue(c.TargetId ?? "", out var s) && s.Status == "active",
        "hasItem" => Have(c.TargetId ?? "") >= Math.Max(1, (long)(c.Value ?? 1)),
        "hasNotItem" => Have(c.TargetId ?? "") == 0,
        "goldAtLeast" => Gold >= (long)(c.Value ?? 0),
        "flagTrue" => flags.Contains(c.TargetId ?? ""),
        "flagFalse" => !flags.Contains(c.TargetId ?? ""),
        _ => false
    };
    private long Have(string itemId) => Bag.Count(id => id == itemId) + (EquippedWeaponId == itemId ? 1 : 0) + (EquippedArmorId == itemId ? 1 : 0);
    private bool CanStart(QuestDefinition quest) =>
        (!quests.TryGetValue(quest.Id, out var s) || s.Status != "active" && quest.Repeatable == true) && quest.Conditions.All(Condition) && Steps(quest).Count > 0;

    private void StartQuest(QuestDefinition quest, string? speaker)
    {
        var state = new QuestState { QuestId = quest.Id, StepId = Steps(quest)[0].Id };
        quests[quest.Id] = state;
        if (speaker is not null && quest.OfferText.Length > 0) Event("dialogue", $"{speaker}: {quest.OfferText}");
        Event("quest", $"Новое задание: {quest.Name}");
        if (StepOf(quest, state)?.JournalText is { Length: > 0 } journal) Event("quest", journal);
        Advance(quest, state);
    }
    /// <summary>Quests whose triggers match this event start by themselves (zone entry, used item, defeated enemy, inspected object).</summary>
    private void Triggers(string type, string targetId)
    {
        foreach (var quest in questDefinitions)
            if (quest.Triggers.Any(t => t.Type == type && t.TargetId == targetId) && CanStart(quest)) StartQuest(quest, null);
    }

    // ---------- Progress ----------
    /// <summary>Game event for active quests and start triggers. Returns true when something quest-related happened.</summary>
    private bool QuestEvent(string type, string targetId, long amount = 1)
    {
        var happened = false;
        foreach (var quest in questDefinitions.ToList())
        {
            if (!quests.TryGetValue(quest.Id, out var state) || state.Status != "active" || StepOf(quest, state) is not { } step) continue;
            foreach (var objective in step.Objectives.Where(o => o.Type == type && o.TargetId == targetId && !state.Done.Contains(o.Id)))
            {
                happened = true;
                var count = state.Counts[objective.Id] = state.Counts.GetValueOrDefault(objective.Id) + amount;
                if (count >= objective.Count) { state.Done.Add(objective.Id); Event("quest", $"Цель выполнена: {objective.Text}"); }
                else Event("quest", $"{quest.Name}: {objective.Text} ({count}/{objective.Count})");
            }
            Advance(quest, state);
        }
        var before = quests.Count(q => q.Value.Status == "active");
        Triggers(type, targetId);
        return happened || quests.Count(q => q.Value.Status == "active") != before;
    }
    /// <summary>Objectives that depend on what the hero owns are re-checked whenever the bag changes.</summary>
    private void RecheckQuests()
    {
        foreach (var quest in questDefinitions)
            if (quests.TryGetValue(quest.Id, out var state) && state.Status == "active") Advance(quest, state);
    }
    private void Advance(QuestDefinition quest, QuestState state)
    {
        for (var guard = 0; guard < 100 && state.Status == "active" && StepOf(quest, state) is { } step; guard++)
        {
            foreach (var o in step.Objectives.Where(o => o.Type == "collect" && !state.Done.Contains(o.Id)))
            {
                state.Counts[o.Id] = Math.Min(o.Count, Have(o.TargetId));
                if (state.Counts[o.Id] >= o.Count) { state.Done.Add(o.Id); Event("quest", $"Цель выполнена: {o.Text}"); }
            }
            if (!step.Objectives.Where(o => o.Optional != true).All(o => state.Done.Contains(o.Id))) return;
            if (quest.Steps.Count > 0 && step.Title.Length > 0) Event("quest", $"Этап завершён: {step.Title}");
            var steps = Steps(quest);
            var next = step.NextStepId is { Length: > 0 } explicitNext ? steps.FirstOrDefault(s => s.Id == explicitNext)
                : steps.SkipWhile(s => s.Id != step.Id).Skip(1).FirstOrDefault();
            if (next is null) { Complete(quest, state); return; }
            state.StepId = next.Id;
            if (next.JournalText is { Length: > 0 } journal) Event("quest", journal);
        }
    }
    private void Complete(QuestDefinition quest, QuestState state)
    {
        state.Status = "completed";
        var giver = characters.TryGetValue(quest.GiverCharacterId, out var who) ? who.Name : "";
        if (quest.CompleteText.Length > 0) Event("dialogue", $"{giver}: {quest.CompleteText}");
        Gold += quest.RewardGold; Xp += quest.RewardXp;
        foreach (var flag in quest.RewardFlags) flags.Add(flag);
        Event("quest", $"Задание «{quest.Name}» выполнено. Награда: {quest.RewardGold} золота, {quest.RewardXp} опыта.");
        foreach (var item in quest.RewardItemIds) AddItem(item);
        // Finishing a quest can satisfy start conditions of others (chains).
        Triggers("questCompleted", quest.Id);
    }
    /// <summary>Defeat sends steps with a failure path there; quests without one keep their progress.</summary>
    private void QuestsOnHeroDefeat()
    {
        foreach (var quest in questDefinitions)
            if (quests.TryGetValue(quest.Id, out var state) && state.Status == "active" && StepOf(quest, state)?.FailureStepId is { Length: > 0 } failure)
            {
                if (Steps(quest).Any(s => s.Id == failure)) { state.StepId = failure; state.Done.Clear(); state.Counts.Clear(); Event("quest", $"{quest.Name}: этап провален."); }
                else { state.Status = "failed"; Event("quest", $"Задание «{quest.Name}» провалено."); }
            }
    }

    // ---------- Talking ----------
    private void Talk(CharacterDefinition npc)
    {
        var said = QuestEvent("talk", npc.Id);
        foreach (var quest in questDefinitions)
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
                    for (var i = 0; i < o.Count; i++) { if (!Bag.Remove(o.TargetId)) { if (EquippedWeaponId == o.TargetId) EquippedWeaponId = null; else if (EquippedArmorId == o.TargetId) EquippedArmorId = null; } }
                    state.Done.Add(o.Id); Event("quest", $"Передано: {items[o.TargetId].Name} ×{o.Count}."); said = true;
                }
            }
            Advance(quest, state);
        }
        foreach (var quest in questDefinitions)
        {
            if (quest.GiverCharacterId != npc.Id) continue;
            quests.TryGetValue(quest.Id, out var state);
            // Giver offers the quest unless it starts only by its own triggers.
            if (CanStart(quest) && quest.Triggers.Count == 0) { StartQuest(quest, npc.Name); said = true; continue; }
            if (!said && state is { Status: "active" }) { Event("dialogue", $"{npc.Name}: {quest.ProgressText}"); said = true; }
        }
        if (!said) Event("dialogue", $"{npc.Name}: {(npc.Dialogue is { Length: > 0 } line ? line : "…")}");
    }

    // ---------- Saves ----------
    private List<QuestProgress> QuestStates() => quests.Values.Select(q =>
    {
        var quest = questDefinitions.First(d => d.Id == q.QuestId);
        var index = Math.Max(0, Steps(quest).FindIndex(s => s.Id == q.StepId));
        return new QuestProgress { QuestId = q.QuestId, Status = q.Status, ObjectiveIndex = index, Count = q.Counts.Values.DefaultIfEmpty(0).Max(),
            StepId = q.StepId, DoneObjectiveIds = [.. q.Done], Counts = q.Counts.Select(c => new ObjectiveCount { ObjectiveId = c.Key, Count = c.Value }).ToList() };
    }).ToList();
    private void RestoreQuests(List<QuestProgress> saved)
    {
        quests.Clear();
        foreach (var q in saved)
        {
            var quest = questDefinitions.First(d => d.Id == q.QuestId); var steps = Steps(quest);
            // Saves from before steps existed carry only the objective index and its count.
            var stepId = q.StepId is { } id && steps.Any(s => s.Id == id) ? id : steps[(int)Math.Clamp(q.ObjectiveIndex, 0, steps.Count - 1)].Id;
            var state = new QuestState { QuestId = q.QuestId, Status = q.Status, StepId = stepId };
            state.Done.UnionWith(q.DoneObjectiveIds);
            foreach (var c in q.Counts) state.Counts[c.ObjectiveId] = c.Count;
            if (q.StepId is null && q.Count > 0 && steps.First(s => s.Id == stepId).Objectives.FirstOrDefault() is { } legacy) state.Counts[legacy.Id] = q.Count;
            quests[q.QuestId] = state;
        }
    }
}
