using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace TheEnd.Runtime.Library;

/// <summary>
/// A sword put together of a blade, a guard and a hilt (smith-v1). The three are written in one word, "sabre-bar-scale"; the word is part of the sword's
/// number, of its module on the chibi and of its picture, so any number of parts needs no list of all the swords they make.
/// </summary>
public static partial class SmithSwords
{
    /// <summary>What the smith picks from: the name on the button and, in the picture's own points, how wide it is from the axis. The rows are in SmithParts.cs.</summary>
    public record Part(string Id, string Name, int Half, bool Unique);
    public sealed record Hilt(string Id, string Name, int Half, bool Unique, int Cm) : Part(Id, Name, Half, Unique);
    /// <summary>
    /// The blade gives the sword its name; She: a word of the feminine gender. Its length gives the blow: from 70 to 80 cm the ordinary sword's own; a shorter one
    /// is quicker, weaker and has to come nearer, a longer one the other way; from 105 cm it is a sword for two hands, as heavy as the other two-handed ones.
    /// </summary>
    public sealed record Blade(string Id, string Name, int Half, bool Unique, int Cm, string Sword, bool She = false) : Part(Id, Name, Half, Unique)
    {
        private int Short => Math.Max(0, 70 - Cm); private int Long => Math.Max(0, Cm - 80); public bool TwoHanded => Cm >= 105;
        /// <summary>In parts of the ordinary sword's: how far it reaches, how hard it hits, how long a blow takes.</summary>
        public double Reach => 1 + (Long * .0095 - Short * .0145) / 1.9; public double Harm => (1 + Long * .004 - Short * .007) * (TwoHanded ? 1.5 : 1); public double Time => (1 + Long * .004 - Short * .0066) * (TwoHanded ? 1.27 : 1);
        /// <summary>From the joint to the point in the picture, 8 points to a centimetre.</summary>
        public int Up => Cm * 8 - 6;
    }
    public const string Usual = "arming-bar-leather_brown", Prefix = "smith-sword-";

    /// <summary>Whether a module or a sheet is a thing of the smith's, a sword or armour, whose picture is laid together of parts.</summary>
    public static bool Forged(string id) => id.StartsWith(Prefix, StringComparison.Ordinal) || id.StartsWith(SmithArmour.Prefix, StringComparison.Ordinal);

    /// <summary>
    /// How the finished blade was fitted: length, width, guard, each a notch from 0 to 4, the middle one as the parts are drawn. It is the fourth word of the
    /// sword's number, "sabre-bar-scale-402"; a sword left as it was has only three. Every number of the fitting is here (docs/SMITHING.ru.md).
    /// </summary>
    public readonly record struct Fit(int Length, int Width, int Guard)
    {
        public const int Notches = 5, Middle = 2; public static readonly Fit Plain = new(Middle, Middle, Middle);
        private static double Share(int notch) => (notch - Middle) / (double)Middle;
        /// <summary>In parts of the plain sword's: how far it reaches, how hard it hits, how long a blow takes; and what the blade alone takes off a blow in a block, always less than a shield.</summary>
        public double Reach => 1 + .2 / 1.9 * Share(Length); public double Harm => 1 + .12 * Share(Width);
        public double Time => (1 + .08 * Share(Length)) * (1 + .1 * Share(Width)) * (1 + .03 * Share(Guard)); public double Block => Gameplay.GameWorld.WeaponBlock + .08 * Share(Guard);
        /// <summary>The same in the picture, stretched a little more than in the blow so that the eye sees it.</summary>
        public double Longer => 1 + .15 * Share(Length); public double Wider => 1 + .2 * Share(Width); public double GuardWider => 1 + .25 * Share(Guard);
        public string Word => this == Plain ? "" : $"-{Length}{Width}{Guard}";
        public static Fit? Read(string word) => word.Length == 3 && word.All(c => c is >= '0' and < (char)('0' + Notches)) ? new(word[0] - '0', word[1] - '0', word[2] - '0') : null;
    }
    /// <summary>
    /// The colour of each part, six hex digits; null leaves it as painted. The last word of the sword's number, "c5f84b4_x_8e2f2a": blade, guard, hilt. It changes
    /// nothing in the blow. Asset Composer writes the same word (src/lib/smithSword.ts).
    /// </summary>
    public readonly record struct Paint(string? Blade, string? Guard, string? Hilt)
    {
        public string Word => this == default ? "" : $"-c{Blade ?? "x"}_{Guard ?? "x"}_{Hilt ?? "x"}";
        public static bool Colour(string word) => word.Length == 6 && word.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
        public static Paint? Read(string word)
        {
            if (word.Length == 0 || word[0] != 'c' || word[1..].Split('_') is not [var b, var g, var h]) return null; string[] all = [b, g, h];
            return all.All(c => c == "x" || Colour(c)) ? new(b == "x" ? null : b, g == "x" ? null : g, h == "x" ? null : h) : null;
        }
        /// <summary>The same with one part, "blade", "guard" or "hilt", in another colour.</summary>
        public Paint With(string part, string? colour) => part switch { "blade" => this with { Blade = colour }, "guard" => this with { Guard = colour }, "hilt" => this with { Hilt = colour }, _ => this };
    }
    /// <summary>What the smith colours a finished sword with: the metal by fire and etching, the winding by dyes. Metals themselves are not colours here: a bronze blade is made of bronze.</summary>
    public static readonly IReadOnlyList<(string Name, string Colour)> Metals = [("Чернение", "4c4f57"), ("Синева", "5f84b4"), ("Зелень", "5f9a78"), ("Краснота", "a8433b")];
    public static readonly IReadOnlyList<(string Name, string Colour)> Windings = [("Чёрная", "3a3633"), ("Тёмное дерево", "5b3b26"), ("Светлая кожа", "b48a58"), ("Красная", "8e2f2a"), ("Синяя", "33507f"), ("Зелёная", "3f6a45"), ("Белая", "cfc6b4"), ("Пурпурная", "66407a")];

    /// <summary>The words after the three parts: the fitting, the colours, the metals, each left out when it says nothing. Null when one is not as it should be.</summary>
    private static (Fit Fit, Paint Paint, Made Made)? Rest(ReadOnlySpan<string> words)
    {
        var fit = Fit.Plain; Paint paint = default; var made = Made.Iron; var at = 0;
        if (at < words.Length && Fit.Read(words[at]) is { } fitted) { if (fitted == Fit.Plain) return null; fit = fitted; at++; }
        if (at < words.Length && Paint.Read(words[at]) is { } painted) { if (painted == default) return null; paint = painted; at++; }
        if (at < words.Length && Made.Read(words[at]) is { } metals) { if (metals == Made.Iron) return null; made = metals; at++; }
        return at == words.Length ? (fit, paint, made) : null;
    }
    private static (Fit Fit, Paint Paint, Made Made) Look(string? parts) => parts?.Split('-') is { Length: > 3 } words && Rest(words.AsSpan(3)) is { } rest ? rest : (Fit.Plain, default, Made.Iron);
    public static Fit FitOf(string? parts) => Look(parts).Fit;
    public static Paint PaintOf(string? parts) => Look(parts).Paint;
    /// <summary>The same parts of the same metals fitted and painted so.</summary>
    public static string Fitted(string? parts, Fit fit, Paint paint) { var (blade, guard, hilt) = Of(parts); return $"{blade.Id}-{guard.Id}-{hilt.Id}{fit.Word}{paint.Word}{MadeOf(parts).Word}"; }
    public static string Fitted(string? parts, Fit fit) => Fitted(parts, fit, PaintOf(parts));
    /// <summary>The bare three parts and their metals, as they lie before the work.</summary>
    public static string Plainly(string? parts) => Fitted(parts, Fit.Plain, default);

    /// <summary>The three parts; a word that is unknown or missing gives the usual sword.</summary>
    public static (Blade Blade, Part Guard, Hilt Hilt) Of(string? parts) => Find(parts) ?? Find(Usual)!.Value;
    public static (Blade Blade, Part Guard, Hilt Hilt)? Find(string? parts) =>
        parts?.Split('-') is [var b, var g, var h, .. var rest] && Rest(rest) is not null && Blades.FirstOrDefault(p => p.Id == b) is { } blade && Guards.FirstOrDefault(p => p.Id == g) is { } guard && Hilts.FirstOrDefault(p => p.Id == h) is { } hilt ? (blade, guard, hilt) : null;
    public static IReadOnlyList<Part> All(string kind) => kind switch { "blade" => Blades, "guard" => Guards, "hilt" => Hilts, _ => [] };
    public static Part PartOf(string? parts, string kind) { var (blade, guard, hilt) = Of(parts); return kind switch { "guard" => guard, "hilt" => hilt, _ => blade }; }
    /// <summary>The bare three parts and their metals with one of them, "blade", "guard" or "hilt", another; null when there is no such part.</summary>
    public static string? With(string? parts, string kind, string id)
    {
        if (All(kind).All(p => p.Id != id)) return null; var (blade, guard, hilt) = Of(parts); return $"{(kind == "blade" ? id : blade.Id)}-{(kind == "guard" ? id : guard.Id)}-{(kind == "hilt" ? id : hilt.Id)}{MadeOf(parts).Word}";
    }

    // ---------- The picture ----------
    /// <summary>The sheet the parts are laid on, 8 points to a centimetre; the axis of the sword is its middle, the blade's joint is at Joint. The picture is kept at half of it.</summary>
    public const int Width = 580, Height = 1500, Joint = 1140, Shrunk = 2; // In the hand it is a fifth larger than life, as long as the ordinary sword.
    private const double PointsPerUnit = 6.7, HandAt = 1250, HandUnder = 8.3;
    /// <summary>The middle of the guard is never stretched: it hides both joints. Half of it, points.</summary>
    public const int Sleeve = 44;
    /// <summary>The module on the chibi: held where the ordinary sword is held, moving as it does.</summary>
    public static RigModule? ModuleOf(string id)
    {
        if (!id.StartsWith(Prefix, StringComparison.Ordinal) || Find(id[Prefix.Length..]) is not var (blade, guard, hilt)) return null;
        var fit = FitOf(id[Prefix.Length..]);
        int half = (int)Math.Max(Sleeve + (guard.Half - Sleeve) * fit.GuardWider, blade.Half * fit.Wider) / Shrunk + 2, top = (int)(Joint - blade.Up * fit.Longer) / Shrunk - 4, bottom = (Joint + (hilt.Cm > 30 ? 344 : 216)) / Shrunk + 4, across = Width / Shrunk / 2; double unit = PointsPerUnit / Shrunk;
        return new(id, id, [across - half, top, half * 2, bottom - top], false, "token_main", "token_weapon", "Меч своей ковки", "weapon_main", "iron_sword_attack_slash", blade.TwoHanded, false, [1, 0, 0, 1, -half / unit, top / unit - HandAt / PointsPerUnit + HandUnder], [half * 2 / unit, (bottom - top) / unit]);
    }

    /// <summary>Where the second fist closes on a forged sword for two hands: right under the guard, in the points of its cell. Null for any other thing.</summary>
    public static float? SecondHand(RigModule module) => module.TwoHanded && module.Id.StartsWith(Prefix, StringComparison.Ordinal) ? (Joint + 98) / Shrunk - module.Rect[1] : null;

    /// <summary>The modules of the pack, and any forged sword that is asked for by its name.</summary>
    internal sealed class ModuleBook(Dictionary<string, RigModule> pack) : IReadOnlyDictionary<string, RigModule>
    {
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, RigModule> forged = new(StringComparer.Ordinal);
        public bool TryGetValue(string key, [MaybeNullWhen(false)] out RigModule value)
        {
            if (pack.TryGetValue(key, out value) || forged.TryGetValue(key, out value)) return true;
            if ((ModuleOf(key) ?? SmithArmour.ModuleOf(key)) is not { } made) return false; value = forged[key] = made; return true;
        }
        public RigModule this[string key] => TryGetValue(key, out var found) ? found : throw new KeyNotFoundException(key);
        public bool ContainsKey(string key) => TryGetValue(key, out _);
        public IEnumerable<string> Keys => pack.Keys; public IEnumerable<RigModule> Values => pack.Values; public int Count => pack.Count;
        public IEnumerator<KeyValuePair<string, RigModule>> GetEnumerator() => pack.GetEnumerator(); IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
