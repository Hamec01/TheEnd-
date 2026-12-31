namespace TheEnd.Runtime.Library;

/// <summary>
/// The unique parts and who teaches them (docs/SMITHING.ru.md, section 8). Each smith knows about a quarter of every kind, his own quarter, always the same;
/// the first is taught to one he hardly trusts, the last only to a friend. What is learned once is made at any hearth.
/// </summary>
public static class SmithLessons
{
    public sealed record Lesson(string Kind, SmithSwords.Part Part, long Trust, long Price) { public string Key => KeyOf(Kind, Part.Id); }
    /// <summary>One smith knows one unique part in so many; the trust for the first lesson of a kind, for the last, and for the only one.</summary>
    private const int OneIn = 4; private const long First = 20, Last = 80, Only = 40;
    private static readonly (string Kind, long Price)[] kinds = [("blade", 120), ("guard", 80), ("hilt", 60), ("helm", 120), ("cuirass", 180), ("pauldrons", 80), ("belt", 60), ("shield", 120), ("boss", 60)];
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, IReadOnlyList<Lesson>> known = new(StringComparer.Ordinal);
    private static readonly Dictionary<SmithSwords.Part, string> keys = kinds.SelectMany(k => PartsOf(k.Kind).Where(p => p.Unique).Select(p => (Part: p, Key: KeyOf(k.Kind, p.Id)))).GroupBy(p => p.Part).ToDictionary(g => g.Key, g => g.First().Key);

    public static string KeyOf(string kind, string id) => kind + "-" + id;
    /// <summary>The word under which a unique part is remembered as learned; null for an ordinary one, that everybody makes.</summary>
    public static string? KeyOf(SmithSwords.Part part) => keys.GetValueOrDefault(part);
    public static IReadOnlyList<SmithSwords.Part> PartsOf(string kind) => SmithSwords.All(kind) is { Count: > 0 } ofSword ? ofSword : SmithArmour.All(kind);
    public static IReadOnlyList<Lesson> Of(string smithId) => known.GetOrAdd(smithId, id =>
    [
        .. kinds.SelectMany(k =>
        {
            var all = PartsOf(k.Kind).Where(p => p.Unique).OrderBy(p => Lot(id + "/" + KeyOf(k.Kind, p.Id))).ThenBy(p => p.Id, StringComparer.Ordinal).ToList(); var his = all.Take((all.Count + OneIn - 1) / OneIn).ToList();
            return his.Select((p, n) => { var far = his.Count < 2 ? 0 : n / (double)(his.Count - 1); return new Lesson(k.Kind, p, his.Count < 2 ? Only : First + (long)Math.Round((Last - First) * far / 5) * 5, (long)Math.Round(k.Price * (1 + far) / 10) * 10); });
        })
    ]);
    public static Lesson? Find(string? smithId, string kind, string part) => smithId is null ? null : Of(smithId).FirstOrDefault(l => l.Kind == kind && l.Part.Id == part);
    private static uint Lot(string word) { var lot = 2166136261u; foreach (var c in word) lot = (lot ^ c) * 16777619u; lot ^= lot >> 15; lot *= 2246822519u; return lot ^ lot >> 13; }
}
