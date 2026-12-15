using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>Rain over the world: by itself (<see cref="RainSchedule"/>) or ordered by a quest.</summary>
public sealed partial class GameWorld
{
    private ShelterMap? shelters;
    private string? weatherOrder; private long weatherOrderUntil;
    /// <summary>How hard it rains now, 0..1. Comes and goes gradually.</summary>
    public double Rain { get; private set; }
    /// <summary>How wet the ground is, 0..1: puddles gather during the rain and dry up after it.</summary>
    public double Wetness { get; private set; }
    /// <summary>What is over a point: open sky, a roof, or a cave or a room.</summary>
    public Shelter ShelterAt(double x, double z) => (shelters ??= new(project)).At(x, z);
    /// <summary>Whether drops reach this point now. Snow country has no rain.</summary>
    public bool RainsOn(double x, double z) => Rain > 0 && covers.GroundAt(x, z)?.Id != "snow" && ShelterAt(x, z) == Shelter.Open;

    /// <summary>"rain" or "clear" hold until the given time is over or, without a time, until another order; "auto" gives the weather back to itself.</summary>
    private void OrderWeather(string kind, long minutes)
    {
        if (kind is not ("rain" or "clear" or "auto")) { Event("warning", $"Неизвестная погода «{kind}»."); return; }
        weatherOrder = kind == "auto" ? null : kind; weatherOrderUntil = weatherOrder is null || minutes <= 0 ? 0 : Tick + minutes * 60 * 30;
    }
    private void UpdateWeather()
    {
        if (weatherOrderUntil > 0 && Tick >= weatherOrderUntil) { weatherOrder = null; weatherOrderUntil = 0; }
        var falls = weatherOrder is { } order ? order == "rain" : RainSchedule.Falls(seed, Tick);
        Rain = Math.Clamp(Rain + (falls ? 1.0 / RainSchedule.FadeIn : -1.0 / RainSchedule.FadeOut), 0, 1);
        Wetness = Math.Clamp(Wetness + (Rain > 0 ? Rain / (45 * 30) : -1.0 / (75 * 30)), 0, 1);
    }
    private void RestoreWeather(GameWorldState state)
    {
        Rain = state.Rain ?? 0; Wetness = state.Wetness ?? 0; weatherOrder = state.WeatherOrder; weatherOrderUntil = state.WeatherOrderUntil ?? 0;
    }
}
