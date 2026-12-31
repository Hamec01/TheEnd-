using System.Text.Json;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>Reading audio follows the visible page, independently of first-read XP and quest rewards.</summary>
public sealed class BookAudio
{
    public sealed record Clip(string BookId, int PageIndex, string Text, string File, double Seconds);
    private readonly Dictionary<(string Book, int Page), Clip> pages = [];
    private (string Book, int Page, string Text)? previous;

    public BookAudio(string manifest)
    {
        using var json = JsonDocument.Parse(manifest);
        foreach (var page in json.RootElement.GetProperty("clips").EnumerateArray())
        {
            var file = page.GetProperty("file").GetString()!;
            if (!file.StartsWith("pages/", StringComparison.Ordinal) || !file.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)
                || file.Contains("..", StringComparison.Ordinal) || file.Contains('\\') || file.Contains(':')) continue;
            var clip = new Clip(page.GetProperty("bookId").GetString()!, page.GetProperty("pageIndex").GetInt32(),
                page.GetProperty("text").GetString()!, file, page.GetProperty("seconds").GetDouble());
            if (DialogueAudio.Hash(clip.Text) == page.GetProperty("textSha256").GetString()) pages[(clip.BookId, clip.PageIndex)] = clip;
        }
    }

    /// <summary>A page turn or close interrupts the old page; identical UI refreshes cannot restart it.</summary>
    public (bool Changed, Clip? Clip) Read(Book? book, int page)
    {
        var text = book?.Pages.ElementAtOrDefault(page);
        (string, int, string)? key = book is null || text is null ? null : (book.Id, page, DialogueAudio.Hash(text));
        if (key == previous) return (false, null);
        previous = key;
        return (true, key is { } known && pages.TryGetValue((known.Item1, known.Item2), out var clip) && DialogueAudio.Hash(clip.Text) == known.Item3 ? clip : null);
    }

    public void Clear() => previous = null;
}
