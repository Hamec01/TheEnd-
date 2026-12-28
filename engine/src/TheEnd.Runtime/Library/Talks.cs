using System.Text.Json;

namespace TheEnd.Runtime.Library;

/// <summary>One talk or one remark of the library: what must be true for it, and what is said.</summary>
public sealed record Speech(string Id, IReadOnlyList<string> When, double Weight, IReadOnlyList<string> Lines);

/// <summary>The library of what people say (assets/speech-v1/talks.json): a text file the author may add to. The rules only pick what fits.</summary>
public static class Talks
{
    private sealed record Book(List<string> Men, List<string> Women, List<Speech> Two, List<Speech> One);
    private static readonly Lazy<Book> book = new(() =>
    {
        using var stream = typeof(Talks).Assembly.GetManifestResourceStream("Talks.json")!; using var json = JsonDocument.Parse(stream); var root = json.RootElement;
        static List<string> Strings(JsonElement list) => [.. list.EnumerateArray().Select(v => v.GetString()!)];
        static List<Speech> Speeches(JsonElement list) => [.. list.EnumerateArray().Select(s => new Speech(s.GetProperty("id").GetString()!, Strings(s.GetProperty("when")), s.TryGetProperty("weight", out var w) ? w.GetDouble() : 1, Strings(s.GetProperty("lines"))))];
        return new(Strings(root.GetProperty("names").GetProperty("men")), Strings(root.GetProperty("names").GetProperty("women")), Speeches(root.GetProperty("talks")), Speeches(root.GetProperty("remarks")));
    });
    public static IReadOnlyList<string> Men => book.Value.Men;
    public static IReadOnlyList<string> Women => book.Value.Women;
    public static IReadOnlyList<Speech> Two => book.Value.Two;
    public static IReadOnlyList<Speech> One => book.Value.One;

    /// <summary>What fits what is true now. The more exactly it fits, the likelier; what was said lately only when nothing else is left. <paramref name="roll"/> is 0..1.</summary>
    public static Speech? Pick(IReadOnlyList<Speech> from, IReadOnlySet<string> truth, IReadOnlyCollection<string> lately, double roll)
    {
        var fit = from.Where(s => s.When.All(truth.Contains)).ToList(); var fresh = fit.Where(s => !lately.Contains(s.Id)).ToList(); if (fresh.Count > 0) fit = fresh;
        if (fit.Count == 0) return null;
        static double Worth(Speech s) => s.Weight * (1 + 1.5 * s.When.Count); var left = Math.Clamp(roll, 0, .999999) * fit.Sum(Worth);
        foreach (var speech in fit) if ((left -= Worth(speech)) < 0) return speech;
        return fit[^1];
    }

    /// <summary>Puts names in; {a:one|two} is the word for a man and for a woman.</summary>
    public static string Fill(string line, IReadOnlyDictionary<string, string> names, IReadOnlyDictionary<string, bool> women)
    {
        var text = new System.Text.StringBuilder();
        for (var i = 0; i < line.Length; i++)
        {
            var end = line[i] == '{' ? line.IndexOf('}', i) : -1; if (end < 0) { text.Append(line[i]); continue; }
            var key = line[(i + 1)..end]; i = end; var colon = key.IndexOf(':');
            if (colon < 0) text.Append(names.GetValueOrDefault(key, "")); else { var both = key[(colon + 1)..].Split('|'); text.Append(both[women.GetValueOrDefault(key[..colon]) && both.Length > 1 ? 1 : 0]); }
        }
        for (var i = 0; i < text.Length; i++) if (char.IsLetter(text[i])) { if (i == 0) text[i] = char.ToUpperInvariant(text[i]); break; }
        return text.ToString();
    }
}
