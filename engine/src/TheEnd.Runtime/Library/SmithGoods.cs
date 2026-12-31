using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;

namespace TheEnd.Runtime.Library;

/// <summary>What goes into a smith's fire and what comes out of it. Every world has these; a world's own thing with the same id goes first.</summary>
public static class SmithGoods
{
    public const string Ingot = "m_ingot_iron", Coal = "m_coal", Scrap = "smith_scrap_iron", Sword = "smith_sword_";
    /// <summary>For one blade. The hilt is the smith's: a carpenter makes them later.</summary>
    public static readonly IReadOnlyList<(string Id, long Quantity)> Blank = [(Ingot, 2), (Coal, 1)];
    public const string BlankWords = "2 слитка железа и уголь";
    /// <summary>By the tiers of <see cref="Forging.Tiers"/>: poor work does not pay for its iron, a masterpiece pays for several spoilt blades.</summary>
    private static readonly (string Name, long Price)[] swords = [("Грубый меч", 5), ("Обычный меч", 15), ("Добротный меч", 45), ("Отличный меч", 70), ("Мастерский меч", 115), ("Меч-шедевр", 190)];
    /// <summary>The sword's number tells its quality and its parts: "smith_sword_3-sabre-bar-scale".</summary>
    public static string SwordOf(double quality, string? parts = null) { var (blade, guard, hilt) = SmithSwords.Of(parts); return $"{Sword}{Forging.TierAt(quality)}-{blade.Id}-{guard.Id}-{hilt.Id}{SmithSwords.FitOf(parts).Word}{SmithSwords.PaintOf(parts).Word}"; }
    /// <summary>What a weapon takes off a blow it is held up against; only a sword put together of parts differs from the rest.</summary>
    public static double BlockOf(ItemDefinition? weapon) => weapon?.VisualModuleId is { } look && look.StartsWith(SmithSwords.Prefix, StringComparison.Ordinal) ? SmithSwords.FitOf(look[SmithSwords.Prefix.Length..]).Block : GameWorld.WeaponBlock;
    /// <summary>The thing's number in the world for a sword of Asset Composer; null when its own number is not one.</summary>
    public static string? ReadyId(string composerId) => composerId.Length is > 0 and <= 80 && composerId.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-') ? "composer_" + composerId : null;
    /// <summary>
    /// A sword made in Asset Composer as a thing of the world: its look, blow and block are its parts', its harm its quality's. Sent again it changes these and
    /// keeps what the author has set since: price, recipe, rarity, what it asks of the hero. Null when the game does not know a part.
    /// </summary>
    public static ItemDefinition? Ready(string id, string name, string parts, int tier, ItemDefinition? before = null)
    {
        if (tier < 0 || Find($"{Sword}{tier}-{parts}") is not { } sword) return null; var (blade, guard, hilt) = SmithSwords.Of(parts);
        return (before ?? sword with { Rarity = tier switch { < 2 => 1, 2 => 2, 3 => 3, 4 => 4, _ => 5 }, Artifact = true }) with { Id = id, Name = name, Kind = "weapon", Slot = sword.Slot, VisualModuleId = sword.VisualModuleId, Attack = sword.Attack, Attacks = sword.Attacks, Description = before?.Description ?? $"Клинок: {blade.Name}. Гарда: {guard.Name}. Рукоять: {hilt.Name}." };
    }
    public static string PartsOf(TheEnd.Contracts.Foundation.ForgeState f) => SmithSwords.Find(f.Parts) is null ? SmithSwords.Usual : f.Parts!;
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, ItemDefinition> made = new(StringComparer.Ordinal);
    /// <summary>A sword by its number; null when it is no such number.</summary>
    public static ItemDefinition? Find(string? id)
    {
        if (id is null || !id.StartsWith(Sword, StringComparison.Ordinal)) return null; if (made.TryGetValue(id, out var known)) return known;
        var cut = id.IndexOf('-'); if (cut < 0 || !int.TryParse(id.AsSpan(Sword.Length, cut - Sword.Length), System.Globalization.NumberStyles.None, null, out var tier) || tier >= swords.Length || SmithSwords.Find(id[(cut + 1)..]) is not var (blade, guard, hilt)) return null;
        var name = tier == swords.Length - 1 ? $"{char.ToUpperInvariant(blade.Sword[0])}{blade.Sword[1..]}-шедевр" : $"{(blade.She ? hers : his)[tier]} {blade.Sword}";
        var fit = SmithSwords.FitOf(id[(cut + 1)..]); string[] ways = [Way(fit.Length, "короче", "длиннее"), Way(fit.Width, "уже", "шире"), Way(fit.Guard, "гарда меньше", "гарда больше")]; var how = string.Join(", ", ways.Where(w => w.Length > 0));
        return made[id] = Blade(tier, name, swords[tier].Price, fit) with { Id = id, VisualModuleId = SmithSwords.Prefix + id[(cut + 1)..], Description = $"Вы выковали {(blade.She ? "её" : "его")} сами. Клинок: {blade.Name}. Гарда: {guard.Name}. Рукоять: {hilt.Name}.{(how.Length > 0 ? $" Подгонка: {how}." : "")}" };
    }
    private static string Way(int notch, string less, string more) => (notch - SmithSwords.Fit.Middle) switch { -2 => "намного " + less, -1 => less, 1 => more, 2 => "намного " + more, _ => "" };
    private static readonly string[] his = ["Грубый", "Обычный", "Добротный", "Отличный", "Мастерский"], hers = ["Грубая", "Обычная", "Добротная", "Отличная", "Мастерская"];
    /// <summary>The things of a world, and any sword of one's own forging asked for by its number.</summary>
    public sealed class Book : Dictionary<string, ItemDefinition>
    {
        public Book() : base(StringComparer.Ordinal) { }
        public new bool TryGetValue(string id, [System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out ItemDefinition item) => base.TryGetValue(id, out item) || (item = Find(id)) is not null;
        public new bool ContainsKey(string id) => TryGetValue(id, out _);
        public ItemDefinition? GetValueOrDefault(string id) => TryGetValue(id, out var item) ? item : null;
        public new ItemDefinition this[string id] { get => TryGetValue(id, out var item) ? item : throw new KeyNotFoundException(id); set => base[id] = value; }
    }
    public static readonly IReadOnlyList<ItemDefinition> All =
    [
        new() { Id = Ingot, Name = "Слиток: железо", Kind = "material", Price = 10, MassGrams = 500, Description = "Выплавленный слиток, железо.", PictureId = "pic_ingot_iron" },
        new() { Id = Coal, Name = "Каменный уголь", Kind = "material", Price = 5, MassGrams = 500, Description = "Чёрные блестящие куски. Топливо для горна.", PictureId = "pic_icon_coal" },
        new() { Id = Scrap, Name = "Железный лом", Kind = "material", Price = 4, MassGrams = 900, Description = "Испорченный клинок. Кузнец возьмёт за бесценок.", PictureId = "pic_ore_iron" },
        .. swords.Select((s, i) => Blade(i, s.Name, s.Price, SmithSwords.Fit.Plain))
    ];
    private static ItemDefinition Blade(int tier, string name, long price, SmithSwords.Fit fit)
    {
        double harm = Math.Round(Forging.HarmAt(tier) * fit.Harm, 1), reach = fit.Reach; double Ms(double plain) => Math.Round(plain * fit.Time);
        return new()
        {
            Id = Sword + tier, Name = name + " своей ковки", Kind = "weapon", Description = "Вы выковали его сами.", Price = price, MassGrams = 1300, VisualModuleId = "weapons_2", Slot = "mainHand",
            Attack = new() { Damage = harm, Range = 1.6 * reach, ArcDegrees = 90, WindupMs = Ms(250), ActiveMs = Ms(120), RecoveryMs = Ms(350) },
            Attacks =
            [
                new() { Id = "slash", Name = "Рубящий", Type = "slash", Damage = harm, WindupMs = Ms(200), ActiveMs = Ms(136), RecoveryMs = Ms(648), Reach = 1.9 * reach, TraceRadius = .08, ArcFrom = -60, ArcTo = 60, MaxTargets = 3 },
                new() { Id = "thrust", Name = "Колющий", Type = "thrust", Damage = harm + 3, WindupMs = Ms(180), ActiveMs = Ms(96), RecoveryMs = Ms(665), Reach = 1.792 * reach, ReachFrom = .64, TraceRadius = .06, MaxTargets = 1 }
            ]
        };
    }
}
