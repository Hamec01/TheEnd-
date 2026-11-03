using System.Diagnostics;
using TheEnd.Contracts;

namespace TheEnd.Runtime;

public sealed record WorldLoadReport(int Entities, int ActiveEntities, int Frames, int MaxActiveUpdates, int MaxBackgroundUpdates,
    double P50Milliseconds, double P95Milliseconds, int OccupiedChunks, int UpdatedEntities);

/// <summary>Synthetic moving agents; not RPG combat, rendering, pathfinding or a claim of game FPS.</summary>
public static class WorldLoadProbe
{
    public static WorldLoadReport Run(int entities = 2000, int active = 250, int frames = 720)
    {
        if (entities < active || active < 1 || frames < 1) throw new ArgumentOutOfRangeException(nameof(entities));
        var index = new WorldSpatialIndex(); var scheduler = new SimulationScheduler();
        for (var i = 0; i < entities; i++)
        {
            var id = "npc-" + i;
            index.Upsert(id, i < active ? new(i % 25, i / 25) : new(10000 + i * 64, 10000));
            scheduler.Register(id, i < active ? SimulationTier.Active : i < active + 100 ? SimulationTier.Nearby : SimulationTier.Distant, 0);
        }
        var times = new List<double>(frames); var updated = new HashSet<string>();
        var maxActive = 0; var maxBackground = 0;
        for (var frame = 0; frame < frames; frame++)
        {
            var started = Stopwatch.GetTimestamp();
            var tickets = scheduler.TakeDue(frame / 60.0);
            maxActive = Math.Max(maxActive, tickets.Count(t => t.Tier == SimulationTier.Active));
            maxBackground = Math.Max(maxBackground, tickets.Count(t => t.Tier != SimulationTier.Active));
            foreach (var ticket in tickets)
            {
                var p = index.Position(ticket.EntityId);
                index.Upsert(ticket.EntityId, p with { X = p.X + ticket.ElapsedSeconds * .25 });
                if (ticket.ElapsedSeconds > 0) updated.Add(ticket.EntityId);
            }
            _ = index.Query(new(12, 5), 20);
            times.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
        times.Sort();
        return new(entities, active, frames, maxActive, maxBackground, times[times.Count / 2], times[Math.Min(times.Count - 1, (int)(times.Count * .95))], index.OccupiedChunks, updated.Count);
    }
}
