using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>The hero's skills on their buttons, and the skills that work by themselves.</summary>
public sealed partial class GameWorld
{
    private readonly string[] slots = new string[SkillRules.Slots];
    private int shots; private bool pressed;
    /// <summary>What lies on the buttons: a skill's id or an empty line, in the order of <see cref="SkillRules.Keys"/>.</summary>
    public IReadOnlyList<string> SkillSlots => slots;

    /// <summary>What the hero knows lies on the buttons in its order until the player puts it otherwise.</summary>
    private void FillSlots()
    {
        Array.Fill(slots, ""); var at = 0;
        foreach (var id in characters[Player.CharacterId].SkillIds) if (at < slots.Length && skills.TryGetValue(id, out var skill) && !SkillRules.IsPassive(skill)) slots[at++] = id;
    }
    /// <summary>Puts a skill on a button. One already there changes places with it; an empty skill frees the button.</summary>
    private void AssignSkill(string id, int slot)
    {
        if (slot < 0 || slot >= slots.Length) throw new InvalidDataException("Нет такого слота.");
        if (id.Length == 0) { slots[slot] = ""; return; }
        if (!characters[Player.CharacterId].SkillIds.Contains(id) || !skills.TryGetValue(id, out var skill)) { Event("error", "Это умение не изучено."); return; }
        if (SkillRules.IsPassive(skill)) { Event("error", $"{skill.Name}: действует само, кнопка не нужна."); return; }
        var from = Array.IndexOf(slots, id); if (from >= 0) slots[from] = slots[slot];
        slots[slot] = id;
    }
    private void RestoreSkills(GameWorldState state)
    {
        shots = (int)(state.ShotCount ?? 0); if (state.SkillSlots.Count == 0) return; // A save from before the buttons: as in a new game.
        for (var i = 0; i < slots.Length; i++)
        {
            var id = i < state.SkillSlots.Count ? state.SkillSlots[i] : "";
            slots[i] = characters[Player.CharacterId].SkillIds.Contains(id) && skills.TryGetValue(id, out var skill) && !SkillRules.IsPassive(skill) && Array.IndexOf(slots, id, 0, i) < 0 ? id : "";
        }
    }

    private IEnumerable<SkillDefinition> Passives(Actor actor) =>
        characters[actor.CharacterId].SkillIds.Select(id => skills.GetValueOrDefault(id)).OfType<SkillDefinition>().Where(SkillRules.IsPassive);
    /// <summary>How much faster the hero runs and which share of the stamina it costs now.</summary>
    private (double Speed, double Cost) RunNow(Actor hero)
    {
        double speed = 1, cost = 1;
        foreach (var skill in Passives(hero)) if (skill.BelowHp is not { } share || hero.Hp < hero.MaxHp * share) { speed += skill.RunSpeed ?? 0; cost *= 1 - (skill.RunSaving ?? 0); }
        return (speed, cost);
    }
    /// <summary>Tells once that the last breath has opened, and again only after the hero has recovered.</summary>
    private void NoticeBreath(Actor hero)
    {
        var skill = Passives(hero).FirstOrDefault(s => s.BelowHp is { } share && hero.Hp < hero.MaxHp * share);
        if (skill is not null && !pressed) Event("info", $"{skill.Name}: бегите!"); pressed = skill is not null;
    }
    /// <summary>One more arrow is loosed. Every so many of them is a strong one, if there is stamina for it; without it the strong one waits.</summary>
    private SkillDefinition? StrongShot(Actor archer)
    {
        if (Passives(archer).FirstOrDefault(SkillRules.CountsShots) is not { } skill) return null;
        if (archer.Id != PlayerId) return Roll(archer.ActionId, archer, 5) * skill.EveryShot < 100 ? skill : null; // Nobody counts an enemy's arrows: one of so many is strong.
        if (shots < skill.EveryShot - 1) { shots++; return null; }
        if (Stamina < (skill.StaminaCost ?? 0)) return null;
        shots = 0; PayStamina(skill); return skill;
    }

    /// <summary>The shield thrown forward: harm by the strength of the arm to everyone before it, and they fly back.</summary>
    private void Bash(Actor caster, SkillDefinition skill)
    {
        var (dx, dz) = (caster.AttackFacingX, caster.AttackFacingZ); var cosHalf = Math.Cos(Math.Min(360, skill.ArcDegrees ?? 110) * Math.PI / 360);
        var harm = skill.Damage * (caster.Id == PlayerId ? HeroRules.WeaponPower(SpentPoints, null, null, false) : 1);
        foreach (var target in actors.ToList())
        {
            if (target == caster || !target.Alive || !Hostile(caster, target) || !SameFloor(caster, target) || Distance(caster, target) > skill.Range + ActorRadius) continue;
            var (tx, tz) = Distance(caster, target) > .01 ? Direction(caster.X, caster.Z, target.X, target.Z) : (dx, dz);
            if (tx * dx + tz * dz < cosHalf || !ClearLine(caster, target)) continue;
            Damage(caster, target, harm, skill.Name, target.X - tx * ActorRadius, target.Z - tz * ActorRadius, blunt: true); Shove(target, tx, tz, PushOf(skill)); target.Thrown = target.Alive;
            // A blow being raised is knocked aside.
            if (target.Alive && target.Action == "windup") { CancelWindup(target); target.Heavy = false; }
        }
        Blast(caster.X + dx * skill.Range * .6, caster.Z + dz * skill.Range * .6, skill.Range * .5, PushOf(skill), caster, harm);
        Impact(caster, skill, caster.X + dx * .8, caster.Z + dz * .8);
    }
}
