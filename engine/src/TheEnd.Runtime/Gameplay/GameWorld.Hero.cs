using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>The hero in the world: experience, levels, points; <see cref="HeroRules"/> has the numbers. NPCs have no points, their data is their strength.</summary>
public sealed partial class GameWorld
{
    /// <summary>What the player has put in, stat by stat; what everybody starts with is not in it.</summary>
    private string? BodyWeight => EquippedArmorId is { } id && items.TryGetValue(id, out var item) ? item.Weight : null;

    /// <summary>The hero's greatest health follows level and points; what is gained is also healed, what the wounds took stays taken.</summary>
    private void SyncHero()
    {
        var hero = Player; var most = HeroRules.MaxHp(characters[hero.CharacterId].MaxHp, Level, SpentPoints); var more = most - hero.MaxHp;
        if (more == 0) return;
        hero.MaxHp = most; if (hero.Alive) hero.Hp = Math.Clamp(hero.Hp + more, 1, most);
    }
    private void GainXp(long amount)
    {
        var before = Level; Xp = Math.Max(0, Xp + amount); SyncHero();
        if (Level > before) Event("level", $"Новый уровень: {Level}! Свободных очков: {HeroRules.Free(Level, SpentPoints)} (C — распределить).");
    }
    /// <summary>
    /// The hero learns with every blow, by the harm done. What was taken from an enemy counts once until it rises again: beating one that
    /// cannot fall, or coming back to a healed one after a defeat, teaches nothing twice.
    /// </summary>
    private void LearnFrom(Actor enemy, double harmBefore)
    {
        var character = characters[enemy.CharacterId];
        if (character.RewardXp <= 0 && enemy.Team != "hostile") return;
        var learned = HeroRules.HarmXp(character.RewardXp, harmBefore, enemy.HeroDamage, enemy.MaxHp, Level, character.Level);
        if (learned == 0) return;
        var factor = HeroRules.XpFactor(Level, character.Level);
        Event("item", $"+{learned} опыта{(factor < 1 ? $" (противник слабее вас: {factor * 100:0}%)" : factor > 1 ? $" (противник сильнее вас: {factor * 100:0}%)" : "")}.");
        GainXp(learned);
    }
    private void SpendPoints(StatPoints more)
    {
        if (HeroRules.CannotSpend(Level, SpentPoints, more) is { } why) { Event("error", why); return; }
        var stamina = MaxStamina; SpentPoints = HeroRules.Add(SpentPoints, more); SyncHero(); Stamina += MaxStamina - stamina;
        Event("info", $"Очки вложены: {string.Join(", ", HeroRules.All.Where(s => HeroRules.Get(more, s) > 0).Select(s => $"{HeroRules.Name(s)} +{HeroRules.Get(more, s)}"))}.");
    }

    /// <summary>How fast the hero runs and strikes against an ordinary person.</summary>
    private double Pace(Actor actor) => actor.Id == PlayerId ? HeroRules.Speed(SpentPoints, null, BodyWeight) : (1 + Over(actor, HeroRules.Dexterity) * .01) * (Bony(actor) is null ? 1 : BonePace[Math.Min(actor.Falls, 2)]);
    private double BlowPower(Actor actor, AttackDefinition attack) => actor.Id == PlayerId
        ? ChargeNow(actor) * HeroRules.WeaponPower(SpentPoints, null, EquippedWeaponId is { } id && items.TryGetValue(id, out var weapon) ? weapon.DamageStat : null, IsShot(attack)) : Might(actor);
    private double SkillDamage(Actor actor, SkillDefinition skill) => skill.Damage * (actor.Id == PlayerId ? HeroRules.SkillPower(SpentPoints) : 1 + Over(actor, HeroRules.Intelligence) * .02);
}
