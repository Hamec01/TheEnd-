using TheEnd.Contracts;

namespace TheEnd.Runtime;

public static class VillageSkills
{
    // Existing projectile only: this is not the new ice-arrow definition or a migration of legacy magic.
    public static readonly IReadOnlyList<VillageSkill> Definitions = Array.AsReadOnly<VillageSkill>([
        new("test_projectile", "Тестовый снаряд", "Q", "aimRelease", 12)
    ]);
    public static VillageSkill? Find(string? id) => Definitions.SingleOrDefault(s => s.Id == (id ?? "test_projectile"));
}
