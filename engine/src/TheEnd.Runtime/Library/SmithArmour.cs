using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;

namespace TheEnd.Runtime.Library;

/// <summary>
/// Helmets, armour and shields of the smith (smith-v1), by the same rules as his swords: put together of parts, the parts and metals written in one word,
/// "helm-sallet-msi", "body-ridge-plain-leather-mss", "shield-heater-dome-mis"; "none" is a part left out, no last word is iron all through.
/// </summary>
public static class SmithArmour
{
    /// <summary>One thing the smith picks: what it protects with (at good work, of iron), what it takes: ingots of its own metal and a stuff.</summary>
    public sealed record Piece(string Id, string Name, bool Unique, double Armour, long Ingots, string? Stuff = null, long StuffCount = 0) : SmithSwords.Part(Id, Name, 0, Unique)
    {
        /// <summary>Of the whole armour: light, medium or heavy. Of a helmet: where its picture is, left, top, right, bottom in the artist's points. Of a shield: its size against the common one.</summary>
        public string Weight { get; init; } = "medium"; public int[] Box { get; init; } = []; public double Size { get; init; } = 1; public string? Item { get; init; }
    }
    public const string Prefix = "smith-armor-", Item = "smith_armor_", None = "none", Helm = "helm", Body = "body", Shield = "shield";
    private const string Cloth = "m_cloth", Leather = "m_leather", Oak = "m_billet_oak";
    // The artist still has nasal, spangen, round_cheeks, bull, dragon and thorn to draw again: they are not on the shelf until then.
    public static readonly IReadOnlyList<Piece> Helms =
    [
        H("leather_cap", "кожаная шапка", 2, 1, 322, 361, 923, 961, Leather, 2), H("skullcap", "железная шапка", 3, 1, 357, 339, 899, 814), H("kettle", "шапель", 4, 2, 279, 340, 981, 848), H("mail_coif", "кольчужный капюшон", 4, 2, 175, 359, 899, 1208),
        H("peaked", "островерхий шлем", 4, 2, 207, 114, 936, 1156), H("bascinet", "бацинет", 5, 2, 332, 320, 906, 1000), H("sallet", "саллет", 5, 2, 30, 321, 920, 1055), H("barbute", "барбют", 5, 2, 200, 225, 901, 1165), H("burgonet", "бургиньот", 5, 2, 309, 293, 976, 970),
        H("visor_grid", "шлем с решёткой", 5, 2, 297, 321, 912, 1024), H("gladiator", "гладиаторский шлем", 5, 3, 252, 255, 995, 1022), H("armet", "армет", 6, 3, 279, 315, 916, 1099), H("great", "топфхельм", 6, 3, 283, 326, 897, 1034),
        H("wolf", "волк", 6, 3, 282, 291, 894, 976, unique: true), H("raven", "ворон", 6, 3, 166, 253, 910, 967, unique: true), H("skull", "череп", 6, 3, 321, 322, 998, 1087, unique: true), H("elf_leaf", "эльфийский лист", 6, 3, 183, 303, 933, 1040, unique: true),
        H("dwarf_face", "дворфийская личина", 7, 3, 300, 352, 947, 1102, unique: true), H("crown_war", "боевая корона", 6, 3, 251, 293, 953, 1005, unique: true), H("owl", "сова", 6, 3, 143, 314, 905, 1050, unique: true), H("sun", "солнце", 6, 3, 124, 110, 916, 919, unique: true), H("ship", "ладья", 6, 3, 236, 77, 939, 1031, unique: true)
    ];
    public static readonly IReadOnlyList<Piece> Cuirasses =
    [
        new("leather_plates", "кожа с пластинами", false, 8, 2, Leather, 4) { Weight = "light" }, new("brigandine", "бригантина", false, 10, 3, Leather, 3), new("mail", "кольчуга", false, 10, 5, Cloth, 2), new("scale", "чешуя", false, 11, 4, Leather, 2), new("lamellar", "ламеллярный доспех", false, 11, 4, Leather, 2),
        new("bands", "доспех из полос", false, 13, 5, Leather, 1) { Weight = "heavy" }, new("plain", "гладкая кираса", false, 14, 6, Cloth, 1) { Weight = "heavy" }, new("ridge", "кираса с ребром", false, 15, 6, Cloth, 1) { Weight = "heavy" },
        new("dragon", "драконья кираса", true, 17, 7, Leather, 2) { Weight = "heavy" }, new("elf", "эльфийская кираса", true, 14, 5, Cloth, 2), new("dwarf", "дворфийская кираса", true, 18, 8, Leather, 2) { Weight = "heavy" }, new("sun", "кираса солнца", true, 16, 6, Cloth, 2) { Weight = "heavy" }
    ];
    public static readonly IReadOnlyList<Piece> Pauldrons =
    [
        new(None, "без наплечников", false, 0, 0), new("leather", "кожаные", false, 1, 0, Leather, 2), new("fur", "меховые", false, 1, 1, Leather, 2), new("mail", "кольчужные", false, 1.5, 2), new("scale", "чешуйчатые", false, 2, 2, Leather, 1), new("plain", "гладкие", false, 2, 2),
        new("square", "прямые", false, 2, 2), new("rim", "с каймой", false, 2.5, 2), new("layers", "слоёные", false, 3, 3), new("wings", "крылья", true, 3, 3), new("spikes", "шипы", true, 3, 3), new("beast", "зверь", true, 3, 3), new("flame", "пламя", true, 3, 3)
    ];
    public static readonly IReadOnlyList<Piece> Belts =
    [
        new(None, "без пояса", false, 0, 0), new("leather", "кожаный пояс", false, .3, 0, Leather, 1), new("cloth", "кушак", false, .2, 0, Cloth, 1), new("wide", "широкий пояс", false, .5, 0, Leather, 2), new("skirt_leather", "кожаная юбка", false, 1, 0, Leather, 3), new("skirt_mail", "кольчужная юбка", false, 1.5, 2),
        new("skirt_plates", "юбка из пластин", false, 2, 2, Leather, 1), new("trophy", "пояс с трофеями", true, 1, 0, Leather, 2), new("noble", "знатный пояс", true, 1.5, 1, Leather, 2)
    ];
    public static readonly IReadOnlyList<Piece> Shields =
    [
        S("buckler", "баклер", 2, 1, null, 0, .68), S("targe", "тарч", 3, 1, Leather, 1, .82), S("hide", "обтянутый кожей", 4, 1, Leather, 2, .95), S("round_planks", "круглый из досок", 4, 1, Oak, 3), S("round_wood", "круглый деревянный", 5, 1, Oak, 3), S("lantern", "щит с фонарём", 4, 2, Oak, 2, .9), S("crescent", "полумесяц", 4, 2, Oak, 2),
        S("square", "квадратный", 5, 1, Oak, 3), S("oval", "овальный", 5, 1, Oak, 4), S("heater", "рыцарский", 6, 2, Oak, 2), S("round_iron", "круглый железный", 6, 3, Leather, 1), S("kite", "каплевидный", 7, 2, Oak, 3, 1.05), S("tower", "башенный", 8, 2, Oak, 5, 1.12), S("pavise", "павеза", 8, 2, Oak, 5, 1.12),
        S("leaf", "лист", 6, 2, Oak, 3, unique: true), S("block", "глыба", 8, 4, Oak, 2, unique: true), S("dragon_wing", "крыло дракона", 7, 3, Leather, 3, unique: true), S("turtle", "панцирь черепахи", 8, 2, Leather, 2, unique: true), S("gate", "ворота", 8, 3, Oak, 4, unique: true), S("sun", "солнце", 7, 3, Oak, 2, unique: true),
        S("bark", "кора", 6, 1, Oak, 4, unique: true), S("skull_plate", "черепа", 7, 3, SmithGoods.Bone, 3, unique: true), S("gear", "шестерня", 7, 4, unique: true), S("mirror", "зеркало", 6, 3, unique: true)
    ];
    public static readonly IReadOnlyList<Piece> Bosses =
    [
        new(None, "без умбона", false, 0, 0), new("dome", "купол", false, .5, 1), new("cone", "конус", false, .5, 1), new("bands", "с полосами", false, .5, 1), new("rays", "с лучами", false, .5, 1), new("spike", "с шипом", false, .5, 1), new("ring", "кольцо", false, .5, 1), new("cross", "крест", false, .5, 1), new("studs", "с заклёпками", false, .5, 1),
        new("wolf", "волк", true, 1, 1), new("dragon", "дракон", true, 1, 1), new("sun", "солнце", true, 1, 1), new("eye", "глаз", true, 1, 1), new("bear", "медведь", true, 1, 1), new("raven", "ворон", true, 1, 1), new("tree", "древо", true, 1, 1), new("face", "лик", true, 1, 1)
    ];
    private static Piece H(string id, string name, double armour, long ingots, int left, int top, int right, int bottom, string stuff = Cloth, long count = 1, bool unique = false) => new(id, name, unique, armour, ingots, stuff, count) { Box = [left, top, right, bottom] };
    private static Piece S(string id, string name, double armour, long ingots, string? stuff = null, long count = 0, double size = 1, bool unique = false) => new(id, name, unique, armour, ingots, stuff, count) { Size = size };

    /// <summary>What is picked for each thing: the kind of part, its word on the button. The first is of the first metal, the second of the second; a belt goes with the first.</summary>
    public static IReadOnlyList<(string Kind, string Name)> Kinds(string thing) => thing switch { Helm => [("helm", "Шлем")], Body => [("cuirass", "Доспех"), ("pauldrons", "Наплечники"), ("belt", "Пояс")], Shield => [("shield", "Щит"), ("boss", "Умбон")], _ => [] };
    public static string Usual(string thing) => thing switch { Helm => "helm-kettle", Body => "body-plain-plain-leather", _ => "shield-round_wood-dome" };
    public static IReadOnlyList<Piece> All(string kind) => kind switch { "helm" => Helms, "cuirass" => Cuirasses, "pauldrons" => Pauldrons, "belt" => Belts, "shield" => Shields, "boss" => Bosses, _ => [] };
    /// <summary>A thing read from its word.</summary>
    public sealed record Work(string Thing, IReadOnlyList<Piece> Pieces, SmithSwords.Made Made)
    {
        public string Word => $"{Thing}-{string.Join('-', Pieces.Select(p => p.Id))}{Made.Word}";
        public Piece Main => Pieces[0];
        /// <summary>Whether the second metal is in it at all: pauldrons of leather and a shield without a boss have none.</summary>
        public bool Second => Pieces.Count > 1 && Pieces[1].Ingots > 0;
        public SmithSwords.Metal MetalOf(int piece) => piece == 1 ? Made.OfGuard : Made.OfBlade;
    }
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Work?> read = new(StringComparer.Ordinal);
    public static Work? Find(string? word)
    {
        if (word is null || !(word.StartsWith("helm-", StringComparison.Ordinal) || word.StartsWith("body-", StringComparison.Ordinal) || word.StartsWith("shield-", StringComparison.Ordinal))) return null;
        if (read.TryGetValue(word, out var known)) return known; var made = Read(word); if (made is not null) read[word] = made; return made;
    }
    private static Work? Read(string word)
    {
        var words = word.Split('-'); var kinds = Kinds(words[0]); if (words.Length < kinds.Count + 1 || words.Length > kinds.Count + 2) return null;
        var pieces = kinds.Select((k, i) => All(k.Kind).FirstOrDefault(p => p.Id == words[i + 1])).ToList(); if (pieces.Contains(null)) return null; var made = SmithSwords.Made.Iron;
        if (words.Length == kinds.Count + 2) { if (SmithSwords.Made.Read(words[^1]) is not { } metals || metals == made) return null; made = metals; }
        var work = new Work(words[0], pieces!, made); return work.Second || made.Guard == 'i' ? work : null; // One thing has one number.
    }
    private static Work Neat(Work work) => work.Second ? work : work with { Made = work.Made with { Guard = 'i' } };
    /// <summary>The same with another part; null when there is no such one.</summary>
    public static string? With(string word, string kind, string id)
    {
        if (Find(word) is not { } work || Kinds(work.Thing).ToList().FindIndex(k => k.Kind == kind) is not (>= 0 and var at) || All(kind).FirstOrDefault(p => p.Id == id) is not { } piece) return null;
        return Neat(work with { Pieces = [.. work.Pieces.Select((p, i) => i == at ? piece : p)] }).Word;
    }
    /// <summary>The same with the metal of a part changed; null when that part has none of its own.</summary>
    public static string? OfMetal(string word, string kind, string metal)
    {
        if (Find(word) is not { } work || SmithSwords.Ores.FirstOrDefault(m => m.Id == metal) is not { Letter: var letter }) return null; var at = Kinds(work.Thing).ToList().FindIndex(k => k.Kind == kind);
        return at == 0 ? (work with { Made = work.Made with { Blade = letter } }).Word : at == 1 && work.Second ? (work with { Made = work.Made with { Guard = letter } }).Word : null;
    }
    public static IEnumerable<(string Id, long Quantity)> Needs(Work work)
    {
        for (var i = 0; i < work.Pieces.Count; i++) { var p = work.Pieces[i]; if (p.Ingots > 0) yield return (work.MetalOf(i).Ingot, p.Ingots); if (p.Stuff is { } stuff) yield return (stuff, p.StuffCount); }
        yield return (SmithGoods.Coal, work.Thing == Body ? 2 : 1);
    }
    /// <summary>What was never in the fire when the main piece is spoilt: every stuff, and the ingots of the other parts.</summary>
    public static IEnumerable<string> Spared(Work work) => work.Pieces.SelectMany((p, i) => Enumerable.Repeat(work.MetalOf(i).Ingot, i == 0 ? 0 : (int)p.Ingots).Concat(p.Stuff is { } stuff ? Enumerable.Repeat(stuff, (int)p.StuffCount) : []));

    // ---------- What it does ----------
    private static double Skill(int tier) => tier switch { 0 => .7, 1 => .85, 2 => 1, 3 => 1.12, 4 => 1.22, _ => 1.35 };
    /// <summary>A tough metal holds a blow better; steel obeys a good smith, as in a blade.</summary>
    public static double Holds(SmithSwords.Metal metal, int tier) => 1 + .12 * (metal.Tough - 3) + metal.Obeys * tier;
    public static double ArmourOf(Work work, int tier) => Math.Round(work.Pieces.Select((p, i) => p.Armour * (p.Ingots > 0 ? Holds(work.MetalOf(i), tier) : 1)).Sum() * Skill(tier), 1);
    /// <summary>What a shield of one's own takes off a blow: the ordinary one takes 80 percent, never all.</summary>
    public static double BlockOf(Work work, int tier) => Math.Clamp(GameWorld.ShieldBlock + .02 * (tier - 2) + .02 * (work.Main.Size - 1) / .1 * .5 + work.Made.OfBlade.Block, .6, .92);
    public static int? TierOf(string? id) => id is not null && id.StartsWith(Item, StringComparison.Ordinal) && id.IndexOf('-') is > 0 and var cut && int.TryParse(id.AsSpan(Item.Length, cut - Item.Length), System.Globalization.NumberStyles.None, null, out var tier) && tier < Forging.Tiers.Count ? tier : null;
    public static ItemDefinition? ItemOf(string id, Func<int, string, long> price)
    {
        if (TierOf(id) is not { } tier || Find(id[(id.IndexOf('-') + 1)..]) is not { } work) return null; var what = work.Thing switch { Helm => "шлем", Body => "доспех", _ => "щит" };
        string Of(int i) => work.Pieces[i].Name + (work.Pieces[i].Ingots > 0 ? ", " + work.MetalOf(i).Name : ""); var kinds = Kinds(work.Thing); var grade = Forging.Tiers[tier]; var weight = work.Main.Weight;
        return new()
        {
            Id = id, Name = tier == Forging.Tiers.Count - 1 ? $"{char.ToUpperInvariant(what[0])}{what[1..]}-шедевр" : $"{char.ToUpperInvariant(grade[0])}{grade[1..]} {what}", Kind = "armor", Slot = work.Thing switch { Helm => EquipmentSlots.Head, Body => EquipmentSlots.Body, _ => EquipmentSlots.OffHand },
            Description = "Вы выковали его сами. " + string.Join(" ", kinds.Select((k, i) => (k.Name, i)).Where(k => work.Pieces[k.i].Id != None).Select(k => $"{k.Name}: {Of(k.i)}.")), Price = price(tier, work.Word), Armor = ArmourOf(work, tier),
            Weight = work.Thing == Body ? weight : null, MassGrams = 300 + 500 * work.Pieces.Sum(p => p.Ingots) + 300 * work.Pieces.Sum(p => p.StuffCount), VisualModuleId = Prefix + work.Word
        };
    }

    // ---------- The picture ----------
    /// <summary>The artist's sheet of a thing, points; the picture is kept at half of it. Across and Down: a unit of the figure, points; the joint is at its bone.</summary>
    public readonly record struct Sheet(int Width, int Height, double PerUnit, double JointX, double JointY);
    public static Sheet SheetOf(string thing) => thing switch { Helm => new(1240, 1440, 4, 620, 972), Body => new(1120, 1240, 8, 560, 742), _ => new(880, 1200, 820 / 70.0, 440, 600) };
    /// <summary>The pictures laid one over another, from below; the number of the piece gives its metal.</summary>
    public static IEnumerable<(string File, int Piece)> Layers(Work work) => (work.Thing == Body ? (int[])[0, 2, 1] : [.. Enumerable.Range(0, work.Pieces.Count)]).Where(i => work.Pieces[i].Id != None).Select(i => ($"{Kinds(work.Thing)[i].Kind}_{work.Pieces[i].Id}", i));
    private static int[] BoxOf(Work work) => work.Thing switch { Helm => work.Main.Box, Body => [46, 288, 1086, 1240], _ => [30, 40, 850, 1160] };
    public static RigModule? ModuleOf(string id)
    {
        if (!id.StartsWith(Prefix, StringComparison.Ordinal) || Find(id[Prefix.Length..]) is not { } work) return null;
        var box = BoxOf(work); var sheet = SheetOf(work.Thing); int left = box[0] / 2 - 1, top = box[1] / 2 - 1, wide = box[2] / 2 + 1 - left, tall = Math.Min(sheet.Height / 2, box[3] / 2 + 1) - top; var unit = sheet.PerUnit / 2 / work.Main.Size;
        double[] local = [1, 0, 0, 1, (left - sheet.JointX / 2) / unit, (top - sheet.JointY / 2) / unit], size = [wide / unit, tall / unit]; int[] rect = [left, top, wide, tall];
        return work.Thing switch
        {
            Helm => new(id, id, rect, false, "token_headgear", "head", "Шлем своей ковки", "head_cover", null, false, true, local, size),
            Body => new(id, id, rect, false, "token_torso", "chest", "Доспех своей ковки", "torso", null, false, false, local, size),
            _ => new(id, id, rect, false, "token_off", "token_offhand", "Щит своей ковки", "shield", "shield_block", false, false, local, size)
        };
    }
}
