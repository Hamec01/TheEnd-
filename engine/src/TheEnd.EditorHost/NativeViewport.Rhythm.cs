using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace TheEnd.EditorHost;

/// <summary>
/// The rhythm of the game's frames. The window system gives moments to draw when it finds time for them, unevenly and at most sixty a second.
/// While a game goes on the map keeps its own beat: one frame for each picture the screen really shows, so 144 a second on a 144 Hz screen.
/// </summary>
public sealed partial class NativeViewport
{
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    private const double ShortestFrameMs = 1000.0 / 170, SpareMs = 1.5;
    private volatile bool beating;
    private volatile int beatRun;
    private int beatWaits;
    private long beatDone;

    private void StartBeat()
    {
        if (beating) return;
        beating = true; beatWaits = 0; beatDone = 0; var run = ++beatRun;
        new Thread(() => Beat(run)) { IsBackground = true, Name = "TheEnd frames", Priority = ThreadPriority.AboveNormal }.Start();
    }
    private void StopBeat() => beating = false;

    private void Beat(int run)
    {
        using var timer = new TheEnd.EditorBridge.PreciseTimer();
        var last = Stopwatch.GetTimestamp();
        while (beating && run == beatRun) // A game started right after another has its own beat.
        {
            // Returns when the screen takes its next picture.
            if (DwmFlush() != 0) timer.Wait(.016);
            var left = ShortestFrameMs - Stopwatch.GetElapsedTime(last).TotalMilliseconds;
            if (left > .2) timer.Wait(left / 1000);
            // Orders must get their turn on a slow machine too: after a frame the window's thread is left free for a moment.
            var spare = SpareMs - Stopwatch.GetElapsedTime(Interlocked.Read(ref beatDone)).TotalMilliseconds;
            if (spare > .1) timer.Wait(spare / 1000);
            last = Stopwatch.GetTimestamp();
            if (Interlocked.CompareExchange(ref beatWaits, 1, 0) != 0) continue; // The last one is not drawn yet.
            try
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
                {
                    try { if (beating && play is not null) DrawFrame(); }
                    finally { Interlocked.Exchange(ref beatDone, Stopwatch.GetTimestamp()); Interlocked.Exchange(ref beatWaits, 0); }
                });
            }
            catch (InvalidOperationException) { return; } // The window is gone.
        }
    }
}
