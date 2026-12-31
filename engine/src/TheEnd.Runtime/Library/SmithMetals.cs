using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>
/// What the parts of a sword are made of (docs/SMITHING.ru.md, section 8). The rules read the properties of a metal, not its name, so a new one is a row here
/// and a letter in the sword's number: "-msb" is a steel blade with a bronze guard, no such word is iron all through.
/// </summary>
public static partial class SmithSwords
{
    /// <summary>Hard, Tough and Heavy as in docs/MATERIALS.ru.md, 0 to 5; Obeys: how much more of the smith's work it takes with every tier of quality. Colour: null leaves the part as painted.</summary>
    public sealed record Metal(char Letter, string Id, string Name, string Of, string Ingot, int Hard, int Tough, int Heavy, string? Colour, double Obeys = 0)
    {
        /// <summary>In parts of iron's: how hard a blade of it hits at this quality, and how long a blow takes; what a guard of it adds to the block.</summary>
        public double Harm(int tier) => 1 + .05 * (Hard - 2) + Obeys * tier; public double Time => 1 + .03 * (Heavy - 4); public double Block => .02 * (Tough - 3);
    }
    /// <summary>Iron first: it is what a sword is of when nothing is said.</summary>
    public static readonly IReadOnlyList<Metal> Ores =
    [
        new('i', "iron", "железо", "железа", "m_ingot_iron", 2, 3, 4, null),
        new('s', "steel", "сталь", "стали", "m_ingot_steel", 4, 4, 4, "a9bdd2", .02),
        new('b', "bronze", "бронза", "бронзы", "m_ingot_bronze", 2, 3, 4, "b08a45"),
        new('c', "copper", "медь", "меди", "m_ingot_copper", 1, 2, 3, "b8693f"),
        new('v', "silver", "серебро", "серебра", "m_ingot_silver", 1, 1, 3, "dfe4ea"),
        new('g', "gold", "золото", "золота", "m_ingot_gold", 0, 1, 5, "dcab3c")
    ];
    /// <summary>The metals of the blade and the guard, as a word of the sword's number.</summary>
    public readonly record struct Made(char Blade, char Guard)
    {
        public static readonly Made Iron = new('i', 'i'); public string Word => this == Iron ? "" : $"-m{Blade}{Guard}";
        public Metal OfBlade => Known(Blade)!; public Metal OfGuard => Known(Guard)!;
        private static Metal? Known(char letter) => Ores.FirstOrDefault(m => m.Letter == letter);
        public static Made? Read(string word) => word is ['m', var b, var g] && Known(b) is not null && Known(g) is not null ? new(b, g) : null;
    }
    public static Made MadeOf(string? parts) => Look(parts).Made;
    /// <summary>The same parts with the blade or the guard of another metal; null when there is no such metal or part.</summary>
    public static string? OfMetal(string? parts, string kind, string metal)
    {
        if (Ores.FirstOrDefault(m => m.Id == metal) is not { Letter: var letter } || kind is not ("blade" or "guard")) return null; var made = MadeOf(parts); var (blade, guard, hilt) = Of(parts);
        return $"{blade.Id}-{guard.Id}-{hilt.Id}{FitOf(parts).Word}{PaintOf(parts).Word}{(kind == "blade" ? made with { Blade = letter } : made with { Guard = letter }).Word}";
    }
    /// <summary>Ingots for a blade, by its length: a knife one, a sword two, a long one three, a sword for two hands four.</summary>
    public static long IngotsOf(Blade blade) => blade.Cm switch { <= 45 => 1, < 90 => 2, < 105 => 3, _ => 4 };
    /// <summary>What a hilt is wound or cut from: as it is drawn. The unique ones have no material of their own yet and take the nearest there is.</summary>
    public static string StuffOf(Hilt hilt) => hilt.Id switch
    {
        "wood_oak" or "knife" or "great_wood" or "great_tree" or "elf_root" => "m_billet_oak", "wood_walnut" => "m_billet_walnut", "wood_ash" => "m_billet_ash",
        "cord" or "great_cord" => "m_flax", "rag" => "m_cloth", "wire" or "rapier" or "rope_gold" or "key_ring" => "m_wire", "fishskin" or "ray" or "mermaid" => SmithGoods.Fishskin,
        "bone_plain" or "bone_hand" or "great_bone" or "skull_small" => SmithGoods.Bone, "antler" or "horn" => SmithGoods.Antler, _ => "m_leather"
    };
}
