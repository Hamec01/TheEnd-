using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>A trade of a village: what it is called, how many hands a village wants for it, and what character leans to it.</summary>
public sealed record Trade(string Id, string Name, string Woman, int Hands, double Need, Func<NpcPersonalityProfile, double> Leans)
{
    /// <summary>The hours of the trade: a ploughman is up before the sun, a trader waits for those who come after their own work.</summary>
    public double From { get; init; } = 7;
    public double To { get; init; } = 17.5;
    public string Call(bool woman) => woman ? Woman : Name;
}

/// <summary>
/// The trades and how one is chosen: first of all by the heart, then by what the village lacks, and a little by a whim. The idea and the first
/// numbers come from the author's Planetki (citizen_npc.gd, choose_profession_on_adulthood).
/// </summary>
public static class Trades
{
    public const string Farmer = "farmer", Herder = "herder", Baker = "baker", Woodcutter = "woodcutter", Herbalist = "herbalist", Fisher = "fisher", Smith = "smith", Bath = "bathkeeper", Trader = "trader", Mender = "carpenter", Gatherer = "gatherer";
    public static readonly IReadOnlyList<Trade> All =
    [
        new(Farmer, "Пахарь", "Пахарка", 3, 1.3, p => .6 * p.Industriousness + .3 * p.Loyalty - .2 * p.Curiosity) { From = 5, To = 13 },
        new(Herder, "Скотник", "Скотница", 2, 1.2, p => .7 * Kind(p) + .2 * p.Industriousness - .1 * p.Greed),
        new(Baker, "Пекарь", "Пекарь", 1, 1.1, p => .4 * p.Sociability + .3 * Kind(p) + .2 * p.Industriousness) { From = 7, To = 15 },
        new(Woodcutter, "Лесоруб", "Лесоруб", 2, 1, p => .4 * p.Courage + .3 * p.Industriousness - .4 * p.Sociability),
        new(Herbalist, "Травник", "Травница", 1, .8, p => .6 * p.Curiosity + .4 * Kind(p)),
        new(Fisher, "Рыбак", "Рыбачка", 2, .9, p => -.5 * p.Sociability - .3 * p.Industriousness - .3 * Temper(p)),
        new(Smith, "Кузнец", "Кузнец", 1, .9, p => .4 * p.Industriousness + .3 * Temper(p) + .3 * p.Courage),
        new(Bath, "Банщик", "Банщица", 1, .5, p => .5 * p.Sociability - .3 * p.Industriousness + .2 * Kind(p)),
        new(Trader, "Торговец", "Торговка", 1, .6, p => .6 * p.Greed + .4 * p.Sociability - .1 * p.Honesty) { From = 8, To = 18 },
        new(Gatherer, "Собиратель", "Собирательница", 2, 1.1, p => .4 * p.Curiosity + .3 * Kind(p) + .2 * p.Industriousness - .3 * p.Sociability) { From = 6, To = 14 },
        new(Mender, "Плотник", "Плотница", 1, .8, p => .5 * p.Industriousness + .3 * p.Curiosity + .1 * p.Honesty),
    ];
    private static double Kind(NpcPersonalityProfile p) => p.Kindness ?? 0;
    private static double Temper(NpcPersonalityProfile p) => p.Temper ?? 0;
    public static Trade? Of(string? id) => All.FirstOrDefault(t => t.Id == id);
    /// <summary>What one would be if only the heart were asked, the dearest first.</summary>
    public static IReadOnlyList<Trade> ByHeart(NpcPersonalityProfile p) => [.. All.OrderByDescending(t => t.Leans(p)).ThenBy(t => t.Id, StringComparer.Ordinal)];
    /// <summary>What the village adds to the heart: much for the first pair of hands, little for the next, nothing for more than it wants.</summary>
    public static double Wanted(Trade trade, int hands) => hands >= trade.Hands ? -60 : trade.Need * (hands == 0 ? 32 : 8);
    /// <summary>The choice. <paramref name="whim"/> is -1..1 for each trade; the unpredictable give it more weight.</summary>
    public static Trade? Choose(NpcPersonalityProfile p, IEnumerable<string> open, Func<string, int> hands, Func<string, bool> left, Func<string, double> whim) =>
        open.Select(Of).OfType<Trade>().Where(t => !left(t.Id)).OrderByDescending(t => t.Leans(p) + Wanted(t, hands(t.Id)) + whim(t.Id) * (5 + .25 * (p.Whim ?? 0))).ThenBy(t => t.Id, StringComparer.Ordinal).FirstOrDefault();
}
