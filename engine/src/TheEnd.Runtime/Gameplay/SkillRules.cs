using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>What the rules, the bar at the bottom and the window of skills all ask about a skill.</summary>
public static class SkillRules
{
    public const string Passive = "passive", Bash = "bash";
    /// <summary>The places for skills and their buttons, in the order they stand on the screen.</summary>
    public const int Slots = 8;
    public static readonly IReadOnlyList<string> Keys = ["Q", "W", "E", "R", "A", "S", "D", "F"];
    public static bool IsPassive(SkillDefinition skill) => skill.Shape == Passive;

    /// <summary>What a passive skill counts shots for, the blow of every so many.</summary>
    public static bool CountsShots(SkillDefinition skill) => IsPassive(skill) && skill.EveryShot is > 1;
    public static bool IsShield(ItemDefinition? held) => held is not null && held.Kind != "weapon";
    public static bool IsBow(ItemDefinition? held) => held is not null && MeleeTrace.Attacks(held, GameWorld.DefaultHero.Attack).All(a => a.Type == GameWorld.Shot);
    public static bool IsMelee(ItemDefinition? held) => held is not null && MeleeTrace.Attacks(held, GameWorld.DefaultHero.Attack).Any(a => a.Type != GameWorld.Shot);

    /// <summary>What must be in the hands for this skill and is not; null when all is there.</summary>
    public static string? Lacks(SkillDefinition skill, ItemDefinition? main, ItemDefinition? off) =>
        skill.Shape == GameWorld.Slam && main?.Polearm != true ? "нужно копьё под одну руку"
        : skill.Shape == GameWorld.Slam && off?.TallShield != true ? "нужен большой щит"
        : skill.Shape == Bash && !IsShield(off) ? "нужен щит"
        : (skill.Shape == GameWorld.Leap || SkillBlow.Is(skill)) && !IsMelee(main) ? "нужно оружие ближнего боя"
        : CountsShots(skill) && !IsBow(main) ? "нужен лук" : null;

    public static IEnumerable<SkillDefinition> Of(ProjectDocument project, GameWorldState world)
    {
        var hero = project.Characters.FirstOrDefault(c => c.Id == world.Actors[0].CharacterId); if (hero is null) yield break;
        foreach (var id in hero.SkillIds.Concat(world.LearnedSkillIds).Distinct()) if (project.Skills.FirstOrDefault(s => s.Id == id) is { } skill) yield return skill;
    }
    public static SkillDefinition? At(ProjectDocument project, GameWorldState world, int slot) =>
        slot >= 0 && slot < world.SkillSlots.Count && world.SkillSlots[slot] is { Length: > 0 } id ? project.Skills.FirstOrDefault(s => s.Id == id) : null;

    /// <summary>A passive skill does its work at this very moment: the breath of the badly hurt, the arrow about to be the strong one.</summary>
    public static bool Works(SkillDefinition skill, GameWorldState world) => IsPassive(skill)
        && (skill.BelowHp is { } share && world.Actors[0] is { Hp: > 0 } hero && hero.Hp < hero.MaxHp * share
            || CountsShots(skill) && (world.ShotCount ?? 0) >= skill.EveryShot - 1 && (world.Stamina ?? HeroRules.MaxStamina(world.SpentPoints)) >= (skill.StaminaCost ?? 0));

    /// <summary>The numbers of a skill in words, a line each, for its window.</summary>
    public static IEnumerable<string> Facts(SkillDefinition s)
    {
        if (SkillBlow.Is(s))
        {
            if (s.Shape == SkillBlow.Double)
            {
                yield return $"Два удара подряд, каждый: {s.WeaponFactor ?? SkillBlow.DoubleFactor:0.##} удара оружием";
                if ((s.Tempo ?? SkillBlow.Tempo) is < 1 and var tempo) yield return $"Каждый быстрее обычного на {(1 / tempo - 1) * 100:0}%";
            }
            else if (s.Shape == SkillBlow.Lunge)
            {
                yield return $"Отпустить сразу: рывок на {SkillBlow.Carries(s, false):0.#} м, {s.WeaponFactor ?? SkillBlow.LungeFactor:0.##} удара оружием";
                yield return $"Держать {SkillBlow.FullSeconds(s):0.#} с и дольше: рывок на {SkillBlow.Carries(s, true):0.#} м, {s.HeldFactor ?? SkillBlow.LungeHeldFactor:0.##} удара";
                yield return "Бьёт всех на пути острия";
            }
            else
            {
                yield return $"Нажать: один оборот, {s.WeaponFactor ?? SkillBlow.SpinFactor:0.##} удара оружием";
                yield return $"Держать {(s.HeldMs ?? SkillBlow.HeldMs) / 1000:0.#} с: два оборота по {s.HeldFactor ?? SkillBlow.HeldFactor:0.##} удара";
                yield return $"Остриём урон ×{s.TipFactor ?? SkillBlow.TipFactor:0.##}, серединой ×{s.InnerFactor ?? SkillBlow.InnerFactor:0.##}";
                yield return $"В обороте шаг быстрее на {(s.RunSpeed ?? SkillBlow.SpinPace) * 100:0}%";
            }
            if (s.Damage > 0) yield return $"Урон сверх оружия: {s.Damage:0}";
            if (s.StaminaCost is > 0 and var spent) yield return SkillBlow.Gathers(s) && s.HeldCost is { } held ? $"Стамина: {spent:0}, {(s.Shape == SkillBlow.Spin ? "за два оборота" : "полный выпад")} {held:0}" : $"Стамина: {spent:0}";
            if (s.CooldownMs > 0) yield return $"Перезарядка: {s.CooldownMs / 1000:0.#} с";
            yield break;
        }
        if (s.Shape == GameWorld.Heal)
        {
            yield return $"Возвращает {(s.HealShare ?? 0) * 100:0}% вашего здоровья и останавливает кровь"; yield return $"Мана: {s.ManaCost ?? 0:0}"; yield return $"Чтение: {s.WindupMs / 1000:0.#} с";
            if (s.CooldownMs > 0) yield return $"Перезарядка: {s.CooldownMs / 1000:0.#} с"; yield return "Жезл и мантия целителя делают его сильнее и дешевле"; yield break;
        }
        if (s.Shape == GameWorld.Slam)
        {
            yield return $"Щит об землю: урон {s.Damage:0}, поднятый {GameWorld.SlamFullSeconds(s):0.#} с: {s.Damage * (s.HeldFactor ?? GameWorld.SlamHeldFactor):0}";
            if (s.StunMs is > 0 and var lies) yield return $"Сбивает с ног всех в {s.Radius:0.#} м, лежат {lies / 1000:0.#} с";
            yield return $"Потом {GameWorld.SlamStabs} укола, каждый: {s.WeaponFactor ?? GameWorld.StabFactor:0.##} удара оружием";
            if (s.BleedDamage is > 0 and var blood) yield return $"Каждый укол: кровотечение {blood:0.#} в секунду, {(s.BleedMs ?? 5000) / 1000:0.#} с. Раны складываются";
            if (s.StaminaCost is > 0 and var strength) yield return s.HeldCost is { } more ? $"Стамина: {strength:0}, полный удар {more:0}" : $"Стамина: {strength:0}";
            if (s.PrepareGuard is > 0 and var covered) yield return $"Со щитом наверху урон по вам меньше на {covered * 100:0}%";
            if (s.CooldownMs > 0) yield return $"Перезарядка: {s.CooldownMs / 1000:0.#} с";
            yield break;
        }
        if (s.BelowHp is { } below) yield return $"Действует, пока здоровья меньше {below * 100:0}%";
        if (s.RunSpeed is > 0 and var faster) yield return $"Бег быстрее на {faster * 100:0}%";
        if (s.RunSaving is > 0 and var saving) yield return $"Стамина на бег тратится медленнее на {saving * 100:0}%";
        if (CountsShots(s)) yield return $"Каждая {s.EveryShot:0}-я стрела: урон ×{s.ShotFactor ?? 1:0.##}";
        if (s.StaminaCost is > 0 and var cost) yield return CountsShots(s) ? $"Стамина за сильную стрелу: {cost:0}" : $"Стамина: {cost:0}";
        if (IsPassive(s)) yield break;
        if (s.Shape == GameWorld.Leap) yield return $"Урон в центре: {s.WeaponFactor ?? GameWorld.LeapWeaponFactor:0.##} удара оружием + {s.Damage:0}"; else if (s.Damage > 0) yield return $"Урон: {s.Damage:0}";
        if (s.WindupMs >= 300) yield return $"Подготовка: {s.WindupMs / 1000:0.#} с";
        if (s.HealShare is > 0 and var heals) yield return $"Возвращает {heals * 100:0}% здоровья и останавливает кровь"; else yield return $"Дальность: {s.Range:0.#} м";
        if (s.ManaCost is > 0 and var mana) yield return $"Мана: {mana:0}";
        if (s.Shape is "area" or GameWorld.Leap) yield return $"Радиус удара: {s.Radius:0.#} м";
        if (s.StunMs is > 0 and var stun) yield return $"Оглушение: {stun / 1000:0.#} с";
        if (s.Shape == Bash) yield return "Отбрасывает врагов";
        if (s.PrepareGuard is > 0 and var guard) yield return $"При подготовке урон по вам меньше на {guard * 100:0}%";
        if (s.CooldownMs > 0) yield return $"Перезарядка: {s.CooldownMs / 1000:0.#} с";
    }
}
