using TheEnd.Contracts;

namespace TheEnd.Runtime;

/// <summary>Budgets count scheduled updates, not milliseconds. Caller measures work and owns AI.</summary>
public sealed class SimulationScheduler
{
    private sealed class State(string id, SimulationTier tier, double now)
    {
        public string Id { get; } = id;
        public SimulationTier Tier { get; set; } = tier;
        public double LastUpdate { get; set; } = now;
        public double NextDue { get; set; } = now;
        public long Generation { get; set; }
    }
    private sealed record Entry(string Id, long Generation);
    private readonly Dictionary<string, State> states = new(StringComparer.Ordinal);
    private readonly PriorityQueue<Entry, (double Due, long Order)>[] queues = [new(), new(), new()];
    private long sequence;
    private long epoch;
    private double lastTime;
    public int ActiveBudget { get; }
    public int BackgroundBudget { get; }
    public int Count => states.Count;
    public SimulationScheduler(int activeBudget = 256, int backgroundBudget = 32)
    {
        if (activeBudget < 1 || backgroundBudget < 1) throw new ArgumentOutOfRangeException(nameof(activeBudget));
        ActiveBudget = activeBudget; BackgroundBudget = backgroundBudget;
    }
    private void Time(double now)
    {
        if (!double.IsFinite(now) || now < lastTime) throw new ArgumentOutOfRangeException(nameof(now), "Нужны монотонные секунды.");
        lastTime = now;
    }
    private void Enqueue(State s)
    {
        if (s.Tier != SimulationTier.Paused) queues[(int)s.Tier].Enqueue(new(s.Id, s.Generation), (s.NextDue, sequence++));
    }
    public void Register(string id, SimulationTier tier, double now)
    {
        Time(now);
        if (string.IsNullOrWhiteSpace(id) || !Enum.IsDefined(tier)) throw new ArgumentException("Некорректная сущность.");
        var state = new State(id, tier, now) { Generation = ++epoch }; states.Add(id, state); Enqueue(state);
    }
    public void SetTier(string id, SimulationTier tier, double now)
    {
        Time(now); if (!Enum.IsDefined(tier)) throw new ArgumentOutOfRangeException(nameof(tier));
        var state = states[id]; if (state.Tier == tier) return;
        state.Tier = tier; state.Generation = ++epoch; state.NextDue = now; Enqueue(state); CompactIfNeeded();
    }
    public bool Remove(string id) { var removed = states.Remove(id); CompactIfNeeded(); return removed; }
    private void CompactIfNeeded()
    {
        if (queues.Sum(q => q.Count) <= states.Count * 4 + 1024) return;
        foreach (var q in queues) q.Clear(); foreach (var state in states.Values) Enqueue(state);
    }
    private double PeekDue(int tier)
    {
        var queue = queues[tier];
        while (queue.TryPeek(out var entry, out var priority))
        {
            if (states.TryGetValue(entry.Id, out var s) && s.Generation == entry.Generation && (int)s.Tier == tier) return priority.Due;
            queue.Dequeue();
        }
        return double.PositiveInfinity;
    }
    public IReadOnlyList<SimulationTicket> TakeDue(double now)
    {
        Time(now); var result = new List<SimulationTicket>(ActiveBudget + BackgroundBudget);
        void Take(int tier)
        {
            var entry = queues[tier].Dequeue(); var state = states[entry.Id];
            result.Add(new(state.Id, state.Tier, now - state.LastUpdate)); state.LastUpdate = now;
            state.NextDue = now + (state.Tier switch { SimulationTier.Active => 1.0 / 30, SimulationTier.Nearby => .2, _ => 10 });
            Enqueue(state);
        }
        for (var i = 0; i < ActiveBudget && PeekDue(0) <= now + 1e-9; i++) Take(0);
        for (var i = 0; i < BackgroundBudget; i++)
        {
            var nearby = PeekDue(1); var distant = PeekDue(2); var tier = nearby <= distant ? 1 : 2;
            if (Math.Min(nearby, distant) > now + 1e-9) break;
            Take(tier);
        }
        return result;
    }
}
