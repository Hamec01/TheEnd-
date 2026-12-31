using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;

namespace TheEnd.Runtime.Library;

/// <summary>What goes into a smith's fire and what comes out of it. Every world has these; a world's own thing with the same id goes first.</summary>
public static class SmithGoods
{
    public const string Ingot = "m_ingot_iron", Coal = "m_coal", Scrap = "smith_scrap_iron", Sword = "smith_sword_", Bone = "smith_bone", Antler = "smith_antler", Fishskin = "smith_fishskin";
    /// <summary>What a thing of these parts takes, a sword: ingots for the blade by its length, one for the guard, what the hilt is made of, coal. The same thing twice is told once.</summary>
    public static IReadOnlyList<(string Id, long Quantity)> Needs(string? parts)
    {
        if (SmithArmour.Find(parts) is { } work) return [.. SmithArmour.Needs(work).GroupBy(n => n.Id).Select(g => (g.Key, g.Sum(n => n.Quantity)))];
        var (blade, _, hilt) = SmithSwords.Of(parts); var made = SmithSwords.MadeOf(parts); (string Id, long Quantity)[] all = [(made.OfBlade.Ingot, SmithSwords.IngotsOf(blade)), (made.OfGuard.Ingot, 1), (SmithSwords.StuffOf(hilt), 1), (Coal, 1)];
        return [.. all.GroupBy(n => n.Id).Select(g => (g.Key, g.Sum(n => n.Quantity)))];
    }
    /// <summary>What is left whole when the blade is spoilt: the guard's ingot and the hilt's stuff were never in the fire.</summary>
    public static IReadOnlyList<string> Spared(string? parts) => SmithArmour.Find(parts) is { } work ? [.. SmithArmour.Spared(work)] : [SmithSwords.MadeOf(parts).OfGuard.Ingot, SmithSwords.StuffOf(SmithSwords.Of(parts).Hilt)];
    /// <summary>What a village smith sells besides what the author gave him: all that an ordinary sword is made of. Silver and gold he has not.</summary>
    public static readonly IReadOnlyList<string> Sold = [Ingot, Coal, "m_ingot_copper", "m_ingot_bronze", "m_ingot_steel", "m_leather", "m_billet_oak", "m_billet_walnut", "m_billet_ash", "m_flax", "m_cloth", "m_wire", Bone, Antler, Fishskin];
    /// <summary>In few words, for a button: "сталь 2, железо 1, кожа 1, уголь 1".</summary>
    public static string Word(string id) => SmithSwords.Ores.FirstOrDefault(m => m.Ingot == id)?.Name ?? id switch { Coal => "уголь", "m_leather" => "кожа", "m_billet_oak" => "дуб", "m_billet_walnut" => "орех", "m_billet_ash" => "ясень", "m_flax" => "лён", "m_cloth" => "полотно", "m_wire" => "проволока", Bone => "кость", Antler => "олений рог", Fishskin => "рыбья кожа", _ => id };
    /// <summary>The price of the ordinary sword's own materials, two ingots of iron and coal, by which the prices of swords were set.</summary>
    private const long PlainCost = 25;
    /// <summary>Dearer materials make a dearer sword: poor work brings back a part of them, good work all, a masterpiece more.</summary>
    private static long PriceOf(int tier, string parts) => swords[tier].Price + (long)Math.Round((Needs(parts).Sum(n => n.Quantity * All.First(i => i.Id == n.Id).Price) - PlainCost) * (.5 + .15 * tier + (tier > 1 ? .1 : 0)));
    /// <summary>By the tiers of <see cref="Forging.Tiers"/>: poor work does not pay for its iron, a masterpiece pays for several spoilt blades.</summary>
    private static readonly (string Name, long Price)[] swords = [("Грубый меч", 5), ("Обычный меч", 15), ("Добротный меч", 45), ("Отличный меч", 70), ("Мастерский меч", 115), ("Меч-шедевр", 190)];
    /// <summary>The sword's number tells its quality and its parts: "smith_sword_3-sabre-bar-scale".</summary>
    public static string SwordOf(double quality, string? parts = null) { var (blade, guard, hilt) = SmithSwords.Of(parts); return $"{Sword}{Forging.TierAt(quality)}-{blade.Id}-{guard.Id}-{hilt.Id}{SmithSwords.FitOf(parts).Word}{SmithSwords.PaintOf(parts).Word}{SmithSwords.MadeOf(parts).Word}"; }
    /// <summary>What comes out of the fire: a sword, a helmet, armour or a shield.</summary>
    public static string ThingOf(double quality, string? parts) => SmithArmour.Find(parts) is { } work ? $"{SmithArmour.Item}{Forging.TierAt(quality)}-{work.Word}" : SwordOf(quality, parts);
    /// <summary>What a shield takes off a blow: one of the smith's own by its make, any other the common share.</summary>
    public static double ShieldOf(ItemDefinition? shield) => SmithArmour.TierOf(shield?.Id) is { } tier && SmithArmour.Find(shield!.Id[(shield.Id.IndexOf('-') + 1)..]) is { Thing: SmithArmour.Shield } work ? SmithArmour.BlockOf(work, tier) : GameWorld.ShieldBlock;
    /// <summary>What a weapon takes off a blow it is held up against; only a sword put together of parts differs from the rest.</summary>
    public static double BlockOf(ItemDefinition? weapon) => weapon?.VisualModuleId is { } look && look.StartsWith(SmithSwords.Prefix, StringComparison.Ordinal) ? SmithSwords.FitOf(look[SmithSwords.Prefix.Length..]).Block + SmithSwords.MadeOf(look[SmithSwords.Prefix.Length..]).OfGuard.Block : GameWorld.WeaponBlock;
    /// <summary>The thing's number in the world for a sword of Asset Composer; null when its own number is not one.</summary>
    public static string? ReadyId(string composerId) => composerId.Length is > 0 and <= 80 && composerId.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-') ? "composer_" + composerId : null;
    /// <summary>
    /// A sword made in Asset Composer as a thing of the world: its look, blow and block are its parts', its harm its quality's. Sent again it changes these and
    /// keeps what the author has set since: price, recipe, rarity, what it asks of the hero. Null when the game does not know a part.
    /// </summary>
    public static ItemDefinition? Ready(string id, string name, string parts, int tier, ItemDefinition? before = null)
    {
        if (tier < 0 || Find($"{Sword}{tier}-{parts}") is not { } sword) return null; var (blade, guard, hilt) = SmithSwords.Of(parts);
        return (before ?? sword with { Rarity = tier switch { < 2 => 1, 2 => 2, 3 => 3, 4 => 4, _ => 5 }, Artifact = true }) with { Id = id, Name = name, Kind = "weapon", Slot = sword.Slot, VisualModuleId = sword.VisualModuleId, Attack = sword.Attack, Attacks = sword.Attacks, TwoHanded = sword.TwoHanded, MassGrams = before?.MassGrams ?? sword.MassGrams, Description = before?.Description ?? $"Клинок: {blade.Name}. Гарда: {guard.Name}. Рукоять: {hilt.Name}." };
    }
    public static string PartsOf(TheEnd.Contracts.Foundation.ForgeState f) => SmithArmour.Find(f.Parts) is { } work ? work.Word : SmithSwords.Find(f.Parts) is null ? SmithSwords.Usual : f.Parts!;
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, ItemDefinition> made = new(StringComparer.Ordinal);
    /// <summary>A thing of the smith's by its number; null when it is no such number.</summary>
    public static ItemDefinition? Find(string? id)
    {
        if (id is not null && id.StartsWith(SmithArmour.Item, StringComparison.Ordinal)) return made.TryGetValue(id, out var seen) ? seen : SmithArmour.ItemOf(id, PriceOf) is { } armour ? made[id] = armour : null;
        if (id is null || !id.StartsWith(Sword, StringComparison.Ordinal)) return null; if (made.TryGetValue(id, out var known)) return known;
        var cut = id.IndexOf('-'); if (cut < 0 || !int.TryParse(id.AsSpan(Sword.Length, cut - Sword.Length), System.Globalization.NumberStyles.None, null, out var tier) || tier >= swords.Length || SmithSwords.Find(id[(cut + 1)..]) is not var (blade, guard, hilt)) return null;
        var name = tier == swords.Length - 1 ? $"{char.ToUpperInvariant(blade.Sword[0])}{blade.Sword[1..]}-шедевр" : $"{(blade.She ? hers : his)[tier]} {blade.Sword}";
        var fit = SmithSwords.FitOf(id[(cut + 1)..]); var metals = SmithSwords.MadeOf(id[(cut + 1)..]); string[] ways = [Way(fit.Length, "короче", "длиннее"), Way(fit.Width, "уже", "шире"), Way(fit.Guard, "гарда короче", "гарда длиннее"), Way(fit.Deep, "гарда уже", "гарда шире")]; var how = string.Join(", ", ways.Where(w => w.Length > 0));
        return made[id] = Blade(tier, name, PriceOf(tier, id[(cut + 1)..]), fit, blade, metals.OfBlade) with { Id = id, VisualModuleId = SmithSwords.Prefix + id[(cut + 1)..], Description = $"Вы выковали {(blade.She ? "её" : "его")} сами. Клинок: {blade.Name}, {metals.OfBlade.Name}. Гарда: {guard.Name}, {metals.OfGuard.Name}. Рукоять: {hilt.Name}.{(how.Length > 0 ? $" Подгонка: {how}." : "")}" };
    }
    private static string Way(int notch, string less, string more) => (notch - SmithSwords.Fit.Middle) switch { < -2 => "куда " + less, -2 => "намного " + less, -1 => less, 1 => more, 2 => "намного " + more, > 2 => "куда " + more, _ => "" };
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
        new() { Id = Scrap, Name = "Лом", Kind = "material", Price = 4, MassGrams = 900, Description = "Испорченная заготовка. Кузнец возьмёт за бесценок.", PictureId = "pic_ore_iron" },
        Stuff("m_ingot_copper", "Слиток: медь", 12, 500, "ingot_copper", "Выплавленный слиток, медь."), Stuff("m_ingot_bronze", "Слиток: бронза", 16, 500, "ingot_bronze", "Сплав меди и олова."), Stuff("m_ingot_steel", "Слиток: сталь", 30, 500, "ingot_steel", "Железо, закалённое углём. Послушна хорошему кузнецу."),
        Stuff("m_ingot_silver", "Слиток: серебро", 60, 500, "ingot_silver", "Выплавленный слиток, серебро."), Stuff("m_ingot_gold", "Слиток: золото", 250, 500, "ingot_gold", "Выплавленный слиток, золото."),
        Stuff("m_leather", "Дублёная кожа", 6, 600, "icon_leather", "Выделанная мягкая кожа."), Stuff("m_billet_oak", "Дубовый брус", 4, 150, "icon_billet", "Ровная заготовка из дерева."), Stuff("m_billet_walnut", "Ореховый брус", 6, 150, "icon_billet", "Ровная заготовка из дерева."), Stuff("m_billet_ash", "Ясеневый брус", 4, 200, "icon_billet", "Ровная заготовка из дерева."),
        Stuff("m_flax", "Лён", 3, 200, "icon_flax", "Связка стеблей льна. Из них вьют верёвки и ткут полотно."), Stuff("m_cloth", "Полотно", 5, 500, "icon_cloth", "Отрез простой ткани."), Stuff("m_wire", "Проволока", 15, 20, "icon_wire", "Тонкая серебряная проволока."),
        Stuff(Bone, "Кость", 4, 200, "icon_bone", "Крепкая кость. Идёт на накладки."), Stuff(Antler, "Олений рог", 8, 400, "icon_antler", "Рог оленя. Идёт на рукояти."), Stuff(Fishskin, "Рыбья кожа", 10, 100, "icon_water_scale", "Шершавая кожа, не скользит в руке."),
        .. swords.Select((s, i) => Blade(i, s.Name, s.Price, SmithSwords.Fit.Plain, SmithSwords.Of(null).Blade, SmithSwords.Ores[0]))
    ];
    private static ItemDefinition Stuff(string id, string name, long price, long grams, string picture, string about) => new() { Id = id, Name = name, Kind = "material", Price = price, MassGrams = grams, Description = about, PictureId = "pic_" + picture };
    /// <summary>The world's own thing goes first, but a material the author has not priced yet costs what it does here: nothing is made of what is free.</summary>
    public static ItemDefinition Priced(ItemDefinition own) => own is { Price: 0, Kind: "material" } && All.FirstOrDefault(i => i.Id == own.Id) is { } known ? own with { Price = known.Price } : own;
    private static ItemDefinition Blade(int tier, string name, long price, SmithSwords.Fit fit, SmithSwords.Blade blade, SmithSwords.Metal metal)
    {
        double harm = Math.Round(Forging.HarmAt(tier) * fit.Harm * blade.Harm * metal.Harm(tier), 1), reach = fit.Reach * blade.Reach; double Ms(double plain) => Math.Round(plain * fit.Time * blade.Time * metal.Time);
        return new()
        {
            Id = Sword + tier, Name = name + " своей ковки", Kind = "weapon", Description = "Вы выковали его сами.", Price = price, MassGrams = 1300L * blade.Cm / 70, VisualModuleId = "weapons_2", Slot = "mainHand", TwoHanded = blade.TwoHanded ? true : null,
            Attack = new() { Damage = harm, Range = 1.6 * reach, ArcDegrees = 90, WindupMs = Ms(250), ActiveMs = Ms(120), RecoveryMs = Ms(350) },
            Attacks =
            [
                new() { Id = "slash", Name = "Рубящий", Type = "slash", Damage = harm, WindupMs = Ms(200), ActiveMs = Ms(136), RecoveryMs = Ms(648), Reach = 1.9 * reach, TraceRadius = .08, ArcFrom = -60, ArcTo = 60, MaxTargets = 3 },
                new() { Id = "thrust", Name = "Колющий", Type = "thrust", Damage = harm + 3, WindupMs = Ms(180), ActiveMs = Ms(96), RecoveryMs = Ms(665), Reach = 1.792 * reach, ReachFrom = .64, TraceRadius = .06, MaxTargets = 1 }
            ]
        };
    }
}
