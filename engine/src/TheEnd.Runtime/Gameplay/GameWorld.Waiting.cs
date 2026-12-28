using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// The hero sits down and waits. Nothing is skipped: every tick of these hours is lived by everybody, only the window makes them go fast
/// (<see cref="Foundation.PackageSessions.TickPart"/>). It ends at the hour asked for, at any order of the player, or when there is danger.
/// </summary>
public sealed partial class GameWorld
{
    public const long MostWaitHours = 24;
    /// <summary>A pack that goes hunting this near wakes whoever waits, metres.</summary>
    public const double WakesAt = 70;
    private long? waitUntil; private double waitHp;
    public bool Waiting => waitUntil is not null;

    /// <summary>Why the hero cannot sit and wait now, or null.</summary>
    public string? CannotWait => !Player.Alive ? "Сейчас не до ожидания." : Player.ArenaRunId is not null ? "На арене ждать нельзя." : lawLevel > 0 ? "Вас ищет стража: ждать нельзя."
        : Threat() is not null ? "Рядом враг: ждать нельзя." : activeDialogue is not null || ShopNpcId is not null ? "Сначала закончите разговор." : carrying is not null ? "Сначала положите ношу." : null;
    private void Wait(long? hours, long? untilHour)
    {
        if (CannotWait is { } why) { Event("error", why); return; }
        var clock = Tick + hourOffsetTicks; var day = 24 * TicksPerHour;
        var goal = hours is { } h ? clock + Math.Clamp(h, 1, MostWaitHours) * TicksPerHour : untilHour is { } hour ? clock + ((hour % 24 * TicksPerHour - clock % day - 1 + 2 * day) % day + 1) : clock;
        if (goal <= clock) return;
        var hero = Player; hero.Order = "none"; hero.Pressed = hero.Held = false; CancelWindup(hero); sprintAsked = false; waitHp = hero.Hp; waitUntil = goal;
    }
    /// <summary>Once a tick: is it time, or has something happened.</summary>
    private void KeepWaiting()
    {
        if (waitUntil is not { } until) return;
        if (!Player.Alive || Player.Hp < waitHp - .01) WakeUp("На вас напали! Ожидание прервано.");
        else if (Threat() is { } foe) WakeUp($"{Name(foe)} идёт на вас! Ожидание прервано.");
        else if (lawLevel > 0 || activeDialogue is not null) WakeUp("Ожидание прервано.");
        else if (Tick + hourOffsetTicks >= until) WakeUp($"Время прошло. Сейчас {WorldHour:00}:00, {DayLight.Name(WorldHour)}.");
        else waitHp = Player.Hp;
    }
    private void WakeUp(string why) { if (waitUntil is null) return; waitUntil = null; Event("info", why, Player.X, Player.Z); }
    /// <summary>Whoever is after the hero right now.</summary>
    private Actor? Threat() => actors.FirstOrDefault(a => a.Alive && a.Id != PlayerId && a.ArenaRunId == Player.ArenaRunId && Distance(a, Player) < WildAwake
        && (IsBeast(a) ? a.Quarry == PlayerId : a.Team == "hostile" && a.LastTargetId == PlayerId && a.Engaged));
}
