using System.Diagnostics;

namespace TheEnd.EditorHost;

/// <summary>One frame of the game as it went: when, how long since the one before, what it cost and where the hero was shown.</summary>
public sealed record PaceFrame(double AtMs, double GapMs, double CpuMs, double HeroX, double HeroZ, int Collections, double[] Parts, double FrameKb = 0, double AllKb = 0, double PausedMs = 0);

/// <summary>How evenly the game's frames go. An average hides a stutter; this keeps every frame of the last minute's worth.</summary>
public sealed partial class NativeViewport
{
    /// <summary>What <see cref="PaceFrame.Parts"/> holds, in order, milliseconds.</summary>
    public static readonly string[] PaceParts = ["state", "ground", "water", "list", "objects", "light", "present"];
    private const int PaceKept = 1800;
    private readonly Queue<PaceFrame> pace = new();
    private readonly double[] paceParts = new double[PaceParts.Length];
    private long paceMark, paceLast;
    private (double X, double Z) paceHero;
    /// <summary>The last game frames, oldest first. Called on the window's thread.</summary>
    public IReadOnlyList<PaceFrame> Pace() => [.. pace];
    private long paceBytes;
    private void PaceBegin() { paceBytes = GC.GetAllocatedBytesForCurrentThread(); Array.Clear(paceParts); paceMark = Stopwatch.GetTimestamp(); }
    private void PaceEnd(int part) { var now = Stopwatch.GetTimestamp(); paceParts[part] += Stopwatch.GetElapsedTime(paceMark, now).TotalMilliseconds; paceMark = now; }
    private void PaceFrameDone(long start)
    {
        var now = Stopwatch.GetTimestamp();
        pace.Enqueue(new(now * 1000.0 / Stopwatch.Frequency, paceLast == 0 ? 0 : Stopwatch.GetElapsedTime(paceLast, now).TotalMilliseconds, Stopwatch.GetElapsedTime(start, now).TotalMilliseconds,
            paceHero.X, paceHero.Z, GC.CollectionCount(0) + GC.CollectionCount(2) * 1000, [.. paceParts],
            (GC.GetAllocatedBytesForCurrentThread() - paceBytes) / 1024.0, GC.GetTotalAllocatedBytes() / 1024.0, GC.GetTotalPauseDuration().TotalMilliseconds));
        paceLast = now; while (pace.Count > PaceKept) pace.Dequeue();
    }
}
