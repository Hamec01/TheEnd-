using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>The hero in the world: experience, levels, points; <see cref="HeroRules"/> has the numbers. NPCs have no points, their data is their strength.</summary>
public sealed partial class GameWorld
{
    /// <summary>What the player has put in, stat by stat; what everybody starts with is not in it.</summary>
    public StatPoints SpentPoints { get; private set; } = HeroRules.None;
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
    /// An enemy's experience goes to whoever did the work: the hero gets it by the share of its health the hero took, whoever struck last.
    /// Harm by itself gives nothing, so nobody learns by beating what does not fall.
    /// </summary>
    private void LearnFrom(Actor fallen, CharacterDefinition character)
    {
        if (fallen.HeroDamage <= 0 || character.RewardXp <= 0) return;
        var learned = HeroRules.VictoryXp(character.RewardXp, fallen.HeroDamage, fallen.MaxHp, Level, character.Level); var factor = HeroRules.XpFactor(Level, character.Level);
        Event("item", learned == 0 ? "Противник слишком слаб: опыта нет." : $"+{learned} опыта{(factor < 1 ? $" (противник слабее вас: {factor * 100:0}%)" : factor > 1 ? $" (противник сильнее вас: {factor * 100:0}%)" : "")}.");
        GainXp(learned);
    }
    private void SpendPoints(StatPoints more)
    {
        if (HeroRules.CannotSpend(Level, SpentPoints, more) is { } why) { Event("error", why); return; }
        SpentPoints = HeroRules.Add(SpentPoints, more); SyncHero();
        Event("info", $"Очки вложены: {string.Join(", ", HeroRules.All.Where(s => HeroRules.Get(more, s) > 0).Select(s => $"{HeroRules.Name(s)} +{HeroRules.Get(more, s)}"))}.");
    }

    /// <summary>How fast the hero runs and strikes against an ordinary person.</summary>
    private double Pace(Actor actor) => actor.Id == PlayerId ? HeroRules.Speed(SpentPoints, null, BodyWeight) : 1;
    private double BlowPower(Actor actor, AttackDefinition attack) => actor.Id == PlayerId
        ? HeroRules.WeaponPower(SpentPoints, null, EquippedWeaponId is { } id && items.TryGetValue(id, out var weapon) ? weapon.DamageStat : null, IsShot(attack)) : 1;
    private double SkillDamage(Actor actor, SkillDefinition skill) => skill.Damage * (actor.Id == PlayerId ? HeroRules.SkillPower(SpentPoints) : 1);
}
