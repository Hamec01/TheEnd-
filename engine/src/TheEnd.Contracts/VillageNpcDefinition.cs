namespace TheEnd.Contracts;

// Compiled visual/name metadata from the admin NPC catalogue. Service/quest graphs
// are separate migrations and must not be implied by this visual snapshot.
public sealed class VillageNpcDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string SpriteRightUrl { get; set; } = "";
    public string SpriteLeftUrl { get; set; } = "";
    public string UpdatedAt { get; set; } = "";
    public string Personality { get; set; } = "";
    public string? DialogueId { get; set; }
    public string? ShopId { get; set; }
    public List<string> RecipeIds { get; set; } = [];
    public List<WorldRoutineStep> Routine { get; set; } = [];
    public double Hp { get; set; } = 36;
    public double Damage { get; set; } = 6;
    public double AggressionRadius { get; set; } = 7;
    public double FleeAtHpPercent { get; set; }
}
