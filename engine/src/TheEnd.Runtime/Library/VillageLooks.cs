using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>
/// Faces and clothes for the people of a village, so that neighbours differ. The looks themselves are baked by the Asset Composer (its villageLooks
/// and southernLooks); here is only which of them a man or a woman of these lands may have. Guards stay alike on purpose: it is a uniform.
/// </summary>
public static class VillageLooks
{
    public static readonly IReadOnlyList<string> Men = [.. Enumerable.Range(0, 10).Select(i => $"village_man_{i}")], Women = [.. Enumerable.Range(0, 8).Select(i => $"village_woman_{i}")];
    public static readonly IReadOnlyList<string> SouthernMen = ["telfaren_nomad", "telfaren_caravaner", "telfaren_merchant", "telfaren_tracker", "telfaren_craftsman"], SouthernWomen = ["telfaren_woman", "telfaren_oasis_woman", "telfaren_sailor", "telfaren_mage"];

    /// <summary>The looks for one whose own look, as the author has set it, is this.</summary>
    public static IReadOnlyList<string> For(string? own, bool woman) => own?.StartsWith("telfaren_", StringComparison.Ordinal) == true ? woman ? SouthernWomen : SouthernMen : woman ? Women : Men;
    /// <summary>The first look nobody near has: one's own, then the others from a place of one's own; when all are taken, the one fewest have.</summary>
    public static string? Choose(string? own, bool woman, IReadOnlyDictionary<string, int> taken, long seed)
    {
        if (own is null) return null; if (!taken.ContainsKey(own)) return own;
        var all = For(own, woman); var from = (int)(Math.Abs(seed) % all.Count); return Enumerable.Range(0, all.Count).Select(i => all[(from + i) % all.Count]).MinBy(l => taken.GetValueOrDefault(l));
    }
    /// <summary>Every look the people of a project may take, for its package.</summary>
    public static IEnumerable<string> Needed(ProjectDocument project)
    {
        var owns = project.Characters.Where(c => c.SocialRole is "villager" or "villageress").Select(c => ChibiRig.LookOf(c.MotionSet)).OfType<string>().ToList();
        return owns.Count == 0 ? [] : owns.SelectMany(o => For(o, false).Concat(For(o, true))).Distinct(StringComparer.Ordinal);
    }
}
