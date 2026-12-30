using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>Healing of the School of Life: a share of one's own health for mana. And what the hero has learned besides what they were born with.</summary>
public sealed partial class GameWorld
{
    public const string Heal = "heal";
    /// <summary>How long the light of it is seen.</summary>
    public const double HealShines = .9;
    /// <summary>Mana comes back by itself: quickly in peace, in a fight only up to a share of the whole. Seconds of quiet that make peace.</summary>
    public const double ManaPeace = .012, ManaFight = .006, ManaFightMost = .2, PeaceAfter = 6;
    private readonly List<string> learned = []; private double quiet = PeaceAfter;
    public IReadOnlyList<string> Learned => learned;
    private IEnumerable<string> SkillsOf(Actor actor) => actor.Id == PlayerId ? characters[actor.CharacterId].SkillIds.Concat(learned) : characters[actor.CharacterId].SkillIds;

    private void Teach(string id)
    {
        if (!skills.TryGetValue(id, out var skill) || SkillsOf(Player).Contains(id)) return;
        learned.Add(id); var free = Array.IndexOf(slots, ""); if (free >= 0 && !SkillRules.IsPassive(skill)) slots[free] = id;
        Event("level", $"Изучено: «{skill.Name}»{(free >= 0 && !SkillRules.IsPassive(skill) ? $", кнопка {SkillRules.Keys[free]}" : "")}.");
    }
    private HeroRules.Magic MagicNow => HeroRules.MagicOf(WornItems.Select(id => items.GetValueOrDefault(id)).OfType<ItemDefinition>());
    private double ManaFor(SkillDefinition skill) => (skill.ManaCost ?? 0) * (1 - MagicNow.Saving);
    private void PayMana(SkillDefinition skill) { if (skill.ManaCost is > 0) manaSpent = Math.Min(MaxMana, manaSpent + ManaFor(skill)); }
    private void HealSelf(Actor caster, SkillDefinition skill)
    {
        var most = caster.MaxHp * (skill.HealShare ?? 0) * (caster.Id == PlayerId ? 1 + MagicNow.Heals : 1); var given = Math.Min(caster.MaxHp - caster.Hp, most); caster.Hp += given; Staunch(caster);
        log.Add(new() { Tick = Tick, Kind = "heal", Text = $"{skill.Name}: +{given:0} здоровья.", X = caster.X, Z = caster.Z - caster.Up, Amount = given, SourceId = caster.Id, TargetId = caster.Id }); TrimLog();
        Impact(caster, skill, caster.X, caster.Z);
    }
    private void RegainMana(double dt)
    {
        var hero = Player; if (!hero.Alive) return;
        quiet = hero.Action is "windup" or "active" || actors.Any(a => a.Alive && a.Team == "hostile" && a.LastTargetId == PlayerId && Distance(a, hero) < 15) ? 0 : Math.Min(PeaceAfter, quiet + dt);
        manaSpent = Math.Clamp(manaSpent, 0, MaxMana); if (manaSpent <= 0) return;
        if (quiet >= PeaceAfter) manaSpent = Math.Max(0, manaSpent - MaxMana * ManaPeace * dt);
        else if (Mana < MaxMana * ManaFightMost) manaSpent = Math.Max(MaxMana * (1 - ManaFightMost), manaSpent - MaxMana * ManaFight * dt);
    }
    private void RestoreLearned(GameWorldState state) { learned.Clear(); learned.AddRange(state.LearnedSkillIds.Where(skills.ContainsKey).Distinct()); quiet = 0; }
}
