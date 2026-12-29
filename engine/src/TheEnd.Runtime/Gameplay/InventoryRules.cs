using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// What the hero can carry, how things lie in the bag and how long they lie on the ground. The numbers are the author's proposals:
/// a project may set its own in <see cref="GameplaySettings.Inventory"/>.
/// </summary>
public sealed record InventoryRules
{
    /// <summary>The limit is this many kilograms and one more for each point of strength and constitution.</summary>
    public double BaseKg { get; init; } = 20;
    /// <summary>Above the limit the hero walks slower by this share; beyond this share of the limit nothing more is taken.</summary>
    public double Slow { get; init; } = .30;
    public double Hard { get; init; } = 1.30;
    public int Places { get; init; } = 24;
    public long MaterialStack { get; init; } = 20;
    public long ConsumableStack { get; init; } = 10;
    /// <summary>Things nearer to each other than this lie in one pouch, metres.</summary>
    public double Merge { get; init; } = 1;
    public double LifeSeconds { get; init; } = 300;
    public double FarMetres { get; init; } = 60;
    public double FarSeconds { get; init; } = 30;
    /// <summary>A thing of this rarity or higher does not vanish from the ground.</summary>
    public long KeepRarity { get; init; } = 4;

    private static readonly InventoryRules Usual = new();
    public static InventoryRules Of(ProjectDocument project) => project.Gameplay?.Inventory is not { } s ? Usual : new()
    {
        BaseKg = s.BaseCarryKg ?? Usual.BaseKg, Slow = (s.OverweightSlowPercent ?? Usual.Slow * 100) / 100, Hard = (s.HardLimitPercent ?? Usual.Hard * 100) / 100,
        Places = (int)(s.Places ?? Usual.Places), MaterialStack = s.MaterialStack ?? Usual.MaterialStack, ConsumableStack = s.ConsumableStack ?? Usual.ConsumableStack, Merge = s.MergeMetres ?? Usual.Merge,
        LifeSeconds = s.LifeSeconds ?? Usual.LifeSeconds, FarMetres = s.FarMetres ?? Usual.FarMetres, FarSeconds = s.FarSeconds ?? Usual.FarSeconds, KeepRarity = s.KeepRarity ?? Usual.KeepRarity
    };

    // ---------- Weight ----------
    public long LimitGrams(StatPoints? spent, StatPoints? bonus = null) =>
        (long)Math.Round((BaseKg + HeroRules.Value(spent, bonus, HeroRules.Strength) + HeroRules.Value(spent, bonus, HeroRules.Constitution)) * 1000);
    public long HardGrams(StatPoints? spent, StatPoints? bonus = null) => (long)Math.Round(LimitGrams(spent, bonus) * Hard);
    public static long Grams(IEnumerable<ItemStack> stacks) => stacks.Sum(s => s.MassGrams * s.Quantity);
    /// <summary>Everything the hero has, in the bag and worn.</summary>
    public static long Carried(GameWorldState world) => Grams(world.BagStacks) + Grams(world.WornStacks);
    /// <summary>A thing weighs what its parts weigh; what is not made of parts has a weight of its own. 0 when nobody has set it.</summary>
    public static long MassOf(ItemDefinition item, Func<string, ItemDefinition?> find) => item.Composition is { Parts.Count: > 0 } made
        ? made.Parts.Sum(p => (find(p.MaterialId)?.MassGrams ?? 0) * p.Quantity) : item.MassGrams ?? 0;
    public static string Kg(long grams) => (grams / 1000.0).ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("ru-RU"));

    // ---------- Places ----------
    public long StackOf(ItemDefinition? item) => item is null ? MaterialStack : EquipmentSlots.Of(item) is not null ? 1 : item.Kind == "consumable" ? ConsumableStack : MaterialStack;
    /// <summary>Things as they are made now. What they are made of goes with them, whatever the recipe becomes later.</summary>
    public static ItemStack Make(ItemDefinition item, long quantity, Func<string, ItemDefinition?> find) =>
        new() { ItemId = item.Id, Quantity = quantity, MassGrams = Math.Min(1000000, MassOf(item, find)), Parts = [.. item.Composition?.Parts ?? []] };
    /// <summary>Only things alike in everything lie together.</summary>
    public static bool Same(ItemStack a, ItemStack b) => a.ItemId == b.ItemId && a.MassGrams == b.MassGrams && a.Quality == b.Quality && a.StolenFrom == b.StolenFrom && a.Parts.SequenceEqual(b.Parts);
    public static void Put(List<ItemStack> into, ItemStack stack, long limit = long.MaxValue)
    {
        var left = stack.Quantity;
        for (var i = 0; i < into.Count && left > 0; i++)
            if (Same(into[i], stack) && into[i].Quantity < limit) { var more = Math.Min(left, limit - into[i].Quantity); into[i] = into[i] with { Quantity = into[i].Quantity + more }; left -= more; }
        for (; left > 0; left -= Math.Min(left, limit)) into.Add(stack with { Quantity = Math.Min(left, limit) });
    }
    public static ItemStack Take(List<ItemStack> from, int at, long quantity)
    {
        var stack = from[at]; var taken = Math.Min(quantity, stack.Quantity);
        if (taken == stack.Quantity) from.RemoveAt(at); else from[at] = stack with { Quantity = stack.Quantity - taken };
        return stack with { Quantity = taken };
    }

    // ---------- On the ground ----------
    /// <summary>Things that never vanish: of a quest, rare, with a name of their own, artifacts.</summary>
    public bool Keeps(ItemDefinition item) => item.Kind == "quest" || !string.IsNullOrEmpty(item.LinkedQuestId) || item.Rarity >= KeepRarity || item.Named == true || item.Artifact == true;

    // ---------- Recipes ----------
    /// <summary>No recipe, no thing in the game. Materials are what recipes are made of; an artifact is not made by anyone.</summary>
    /// <summary>How many of the thing a trader sells at once: arrows go by the bundle.</summary>
    public const int Bundle = 20;
    public static int SoldBy(ProjectDocument project, ItemDefinition item) => project.Items.Any(i => i.Attacks.Any(a => a.AmmoItemId == item.Id)) ? Bundle : 1;
    public static bool LacksRecipe(ItemDefinition item) => item.Kind != "material" && item.Artifact != true && item.Composition is not { Parts.Count: > 0 };
}
