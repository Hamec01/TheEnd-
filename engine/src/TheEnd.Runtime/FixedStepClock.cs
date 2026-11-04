namespace TheEnd.Runtime;

/// <summary>Turns real elapsed time into whole rule steps. Short stalls catch up; a long one (sleep, debugger) is dropped, so game time never jumps.</summary>
public sealed class FixedStepClock(double stepSeconds, int maxStepsPerAdvance)
{
    private double accumulated;
    public long DroppedSteps { get; private set; }

    public int Advance(double elapsedSeconds)
    {
        if (!double.IsFinite(elapsedSeconds) || elapsedSeconds < 0) throw new ArgumentOutOfRangeException(nameof(elapsedSeconds));
        accumulated += elapsedSeconds;
        var due = (long)Math.Floor(accumulated / stepSeconds);
        accumulated -= due * stepSeconds;
        if (due <= maxStepsPerAdvance) return (int)due;
        DroppedSteps += due - maxStepsPerAdvance;
        return maxStepsPerAdvance;
    }
}
