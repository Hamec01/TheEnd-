using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace TheEnd.Runtime.Library;

/// <summary>
/// A sword put together of a blade, a guard and a hilt (smith-v1). The three are written in one word, "sabre-bar-scale"; the word is part of the sword's
/// number, of its module on the chibi and of its picture, so any number of parts needs no list of all the swords they make.
/// </summary>
public static class SmithSwords
{
    /// <summary>What the smith picks from: the name on the button and, in the pictures' own points, how far it reaches from the joint or the axis.</summary>
    public record Part(string Id, string Name, int Reach);
    /// <summary>The blade gives the sword its name; She: a word of the feminine gender.</summary>
    public sealed record Blade(string Id, string Name, int Reach, string Sword, bool She = false) : Part(Id, Name, Reach);
    public static readonly IReadOnlyList<Blade> Blades = [new("arming", "прямой", 554, "меч"), new("sabre", "сабля", 594, "сабля", true), new("falchion", "фальшион", 514, "фальшион"), new("flame", "пламенеющий", 714, "фламберг")];
    public static readonly IReadOnlyList<Part> Guards = [new("bar", "прямая", 190), new("sabre_bow", "с дужкой", 134), new("dragon", "дракон", 216)];
    public static readonly IReadOnlyList<Part> Hilts = [new("leather_brown", "кожа", 40), new("sabre_bent", "изогнутая", 40), new("scale", "чешуя", 40)];
    public const string Usual = "arming-bar-leather_brown", Prefix = "smith-sword-";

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
    /// <summary>What the smith has at hand: metals for the blade and the guard, dyes for the winding of the hilt. The same as in Asset Composer.</summary>
    public static readonly IReadOnlyList<(string Name, string Colour)> Metals = [("Чернёная сталь", "4c4f57"), ("Медь", "b8693f"), ("Бронза", "a8834a"), ("Золото", "d2a540"), ("Серебро", "c3cbd6"), ("Синяя сталь", "5f84b4"), ("Зелёный металл", "5f9a78"), ("Красный металл", "a8433b")];
    public static readonly IReadOnlyList<(string Name, string Colour)> Windings = [("Чёрная", "3a3633"), ("Тёмное дерево", "5b3b26"), ("Светлая кожа", "b48a58"), ("Красная", "8e2f2a"), ("Синяя", "33507f"), ("Зелёная", "3f6a45"), ("Белая", "cfc6b4"), ("Пурпурная", "66407a")];

    /// <summary>The words after the three parts: the fitting, then the colours, each left out when it says nothing. Null when one is not as it should be.</summary>
    private static (Fit Fit, Paint Paint)? Rest(ReadOnlySpan<string> words)
    {
        var fit = Fit.Plain; Paint paint = default; var at = 0;
        if (at < words.Length && Fit.Read(words[at]) is { } fitted) { if (fitted == Fit.Plain) return null; fit = fitted; at++; }
        if (at < words.Length && Paint.Read(words[at]) is { } painted) { if (painted == default) return null; paint = painted; at++; }
        return at == words.Length ? (fit, paint) : null;
    }
    private static (Fit Fit, Paint Paint) Look(string? parts) => parts?.Split('-') is { Length: > 3 } words && Rest(words.AsSpan(3)) is { } rest ? rest : (Fit.Plain, default);
    public static Fit FitOf(string? parts) => Look(parts).Fit;
    public static Paint PaintOf(string? parts) => Look(parts).Paint;
    /// <summary>The same parts fitted and painted so.</summary>
    public static string Fitted(string? parts, Fit fit, Paint paint) { var (blade, guard, hilt) = Of(parts); return $"{blade.Id}-{guard.Id}-{hilt.Id}{fit.Word}{paint.Word}"; }
    public static string Fitted(string? parts, Fit fit) => Fitted(parts, fit, PaintOf(parts));
    /// <summary>The bare three parts, as they lie before the work.</summary>
    public static string Plainly(string? parts) => Fitted(parts, Fit.Plain, default);

    /// <summary>The three parts; a word that is unknown or missing gives the usual sword.</summary>
    public static (Blade Blade, Part Guard, Part Hilt) Of(string? parts) => Find(parts) ?? (Blades[0], Guards[0], Hilts[0]);
    public static (Blade Blade, Part Guard, Part Hilt)? Find(string? parts) =>
        parts?.Split('-') is [var b, var g, var h, .. var rest] && Rest(rest) is not null && Blades.FirstOrDefault(p => p.Id == b) is { } blade && Guards.FirstOrDefault(p => p.Id == g) is { } guard && Hilts.FirstOrDefault(p => p.Id == h) is { } hilt ? (blade, guard, hilt) : null;
    /// <summary>The next part of one kind: "blade", "guard" or "hilt".</summary>
    public static string Next(string? parts, string kind)
    {
        var (blade, guard, hilt) = Of(parts); static string After<T>(IReadOnlyList<T> all, T now, bool turn) where T : Part => (turn ? all[(all.ToList().IndexOf(now) + 1) % all.Count] : now).Id;
        return $"{After(Blades, blade, kind == "blade")}-{After(Guards, guard, kind == "guard")}-{After(Hilts, hilt, kind == "hilt")}";
    }

    // ---------- The picture ----------
    /// <summary>The sheet the parts are laid on, 8 points to a centimetre; the axis of the sword is its middle, the blade's joint is at Joint. The picture is kept at half of it.</summary>
    public const int Width = 560, Height = 1400, Joint = 1140, HiltEnd = 216, Shrunk = 2; // In the hand it is a fifth larger than life, as long as the ordinary sword.
    private const double PointsPerUnit = 6.7, HandAt = 1250, HandUnder = 8.3;
    /// <summary>The middle of the guard is never stretched: it hides both joints. Half of it, points.</summary>
    public const int Sleeve = 44;
    /// <summary>The module on the chibi: held where the ordinary sword is held, moving as it does.</summary>
    public static RigModule? ModuleOf(string id)
    {
        if (!id.StartsWith(Prefix, StringComparison.Ordinal) || Find(id[Prefix.Length..]) is not var (blade, guard, _)) return null;
        var fit = FitOf(id[Prefix.Length..]);
        int half = (int)Math.Max(Sleeve + (guard.Reach - Sleeve) * fit.GuardWider, 80 * fit.Wider) / Shrunk + 2, top = (int)(Joint - blade.Reach * fit.Longer) / Shrunk - 4, bottom = (Joint + HiltEnd) / Shrunk + 4, across = Width / Shrunk / 2; double unit = PointsPerUnit / Shrunk;
        return new(id, id, [across - half, top, half * 2, bottom - top], false, "token_main", "token_weapon", "Меч своей ковки", "weapon_main", "iron_sword_attack_slash", false, false, [1, 0, 0, 1, -half / unit, top / unit - HandAt / PointsPerUnit + HandUnder], [half * 2 / unit, (bottom - top) / unit]);
    }

    /// <summary>The modules of the pack, and any forged sword that is asked for by its name.</summary>
    internal sealed class ModuleBook(Dictionary<string, RigModule> pack) : IReadOnlyDictionary<string, RigModule>
    {
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, RigModule> forged = new(StringComparer.Ordinal);
        public bool TryGetValue(string key, [MaybeNullWhen(false)] out RigModule value)
        {
            if (pack.TryGetValue(key, out value) || forged.TryGetValue(key, out value)) return true;
            if (ModuleOf(key) is not { } made) return false; value = forged[key] = made; return true;
        }
        public RigModule this[string key] => TryGetValue(key, out var found) ? found : throw new KeyNotFoundException(key);
        public bool ContainsKey(string key) => TryGetValue(key, out _);
        public IEnumerable<string> Keys => pack.Keys; public IEnumerable<RigModule> Values => pack.Values; public int Count => pack.Count;
        public IEnumerator<KeyValuePair<string, RigModule>> GetEnumerator() => pack.GetEnumerator(); IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
