using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>The trades the hero learns, each with experience of its own.</summary>
public sealed partial class GameWorld
{
    /// <summary>For trying the game out: the trade after the colon is begun, or gets a hundred of experience when it is.</summary>
    public const string CheatCraft = "craft:"; private const long CheatCraftXp = 100;
    private readonly List<CraftState> crafts = [];

    /// <summary>Begins the trade if the hero does not know it yet, and adds the experience.</summary>
    private void TeachCraft(string id, long xp)
    {
        if (Crafts.Of(id) is not { } craft) return;
        var at = crafts.FindIndex(c => c.Id == id);
        if (at < 0) { at = crafts.Count; crafts.Add(new() { Id = id, Xp = 0 }); Event("level", $"Новое ремесло: {craft.Name} (P — ремёсла)."); }
        if (xp <= 0) return;
        var before = HeroRules.LevelAt(crafts[at].Xp); crafts[at] = crafts[at] with { Xp = crafts[at].Xp + xp }; var level = HeroRules.LevelAt(crafts[at].Xp);
        if (level > before) Event("level", $"{craft.Name}: уровень {level}. Очков ремесла: {Crafts.PointsAt(crafts[at].Xp)}.");
    }
    private void RestoreCrafts(GameWorldState state) { crafts.Clear(); crafts.AddRange(state.Crafts.DistinctBy(c => c.Id)); }
}
