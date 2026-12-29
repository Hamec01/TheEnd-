using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>For trying the game out faster: endless stats and endless stamina. What the player has really put into the stats is kept and comes back.</summary>
public sealed partial class GameWorld
{
    public const string CheatStats = "stats", CheatStamina = "stamina", CheatZones = "zones";
    private static readonly StatPoints Endless = new()
    {
        Strength = HeroRules.MaxStat - HeroRules.StartStat, Constitution = HeroRules.MaxStat - HeroRules.StartStat, Dexterity = HeroRules.MaxStat - HeroRules.StartStat, Intelligence = HeroRules.MaxStat - HeroRules.StartStat,
        Willpower = HeroRules.MaxStat - HeroRules.StartStat, Perception = HeroRules.MaxStat - HeroRules.StartStat, Luck = HeroRules.MaxStat - HeroRules.StartStat, Hp = 1000, Mana = 1000, Stamina = 0
    };
    private bool cheatStats, cheatStamina, cheatZones; private StatPoints ownPoints = HeroRules.None;
    public StatPoints SpentPoints { get => cheatStats ? Endless : ownPoints; private set => ownPoints = value; }

    private void Cheat(string? what)
    {
        if (what == CheatStats) { cheatStats = !cheatStats; SyncHero(); if (cheatStats && Player.Alive) Player.Hp = Player.MaxHp; Stamina = Math.Min(Stamina, MaxStamina); Event("info", cheatStats ? "Чит: бесконечные статы включены." : "Чит: статы снова ваши."); }
        else if (what == CheatStamina) { cheatStamina = !cheatStamina; Event("info", cheatStamina ? "Чит: бесконечная стамина включена." : "Чит: стамина снова тратится."); }
        else if (what == CheatZones) { cheatZones = !cheatZones; Event("info", cheatZones ? "Чит: видно, куда ударят враги." : "Чит: зоны ударов врагов скрыты."); }
        KeepCheats();
    }
    private void KeepCheats()
    {
        if (cheatStats && Player.Alive) Player.Hp = Player.MaxHp;
        if (cheatStamina) { Stamina = MaxStamina; winded = false; staminaRest = 0; }
    }
    private CheatState? CheatsNow() => cheatStats || cheatStamina || cheatZones ? new() { Stats = cheatStats, Stamina = cheatStamina, Zones = cheatZones ? true : null, Own = cheatStats ? ownPoints : null } : null;
    private void RestoreCheats(GameWorldState state)
    {
        (cheatStats, cheatStamina, cheatZones) = (state.Cheats?.Stats == true, state.Cheats?.Stamina == true, state.Cheats?.Zones == true); if (cheatStats) ownPoints = state.Cheats!.Own ?? HeroRules.None;
    }
}
