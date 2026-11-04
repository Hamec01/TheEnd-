using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>What the Library panel lists: plain rules over the index, so they can be checked without a window.</summary>
public static class LibraryBrowser
{
    public const string Favorites = "favorites", Recent = "recent";
    public const int RecentLimit = 24;

    /// <summary>Entries of a category, a list of favourites or the recent ones, narrowed by pack and text. Recent keeps its order: the last used first.</summary>
    public static List<LibraryEntry> Filter(IEnumerable<LibraryEntry> entries, string category, string? pack, string? needle, IReadOnlyCollection<string> favorites, IReadOnlyList<string> recent)
    {
        var text = needle?.Trim() ?? "";
        bool Matches(LibraryEntry e) => (pack is null || e.Pack == pack) && (text.Length == 0 || e.Name.Contains(text, StringComparison.OrdinalIgnoreCase) || e.Group.Contains(text, StringComparison.OrdinalIgnoreCase) || e.Id.Contains(text, StringComparison.OrdinalIgnoreCase) || e.Pack.Contains(text, StringComparison.OrdinalIgnoreCase));
        if (category == Recent)
        {
            var byId = entries.ToDictionary(e => e.Id, StringComparer.Ordinal);
            return [.. recent.Where(byId.ContainsKey).Select(id => byId[id]).Where(Matches)];
        }
        return [.. entries.Where(e => (category == Favorites ? favorites.Contains(e.Id) : e.Category == category) && Matches(e))];
    }
    public static List<string> Touch(IReadOnlyList<string> recent, string id) => [.. new[] { id }.Concat(recent.Where(x => x != id)).Take(RecentLimit)];
    public static List<string> Toggle(IReadOnlyList<string> favorites, string id) => favorites.Contains(id) ? [.. favorites.Where(x => x != id)] : [.. favorites, id];

    /// <summary>What may go wrong with an asset, in words. A warning here is never a crash: the entry stays in the list. Chibi have no back or front view by decision, so that is no problem.</summary>
    public static List<string> Diagnose(LibraryEntry entry)
    {
        var problems = new List<string>();
        if (entry.WorldWidth <= 0 || !double.IsFinite(entry.WorldWidth)) problems.Add("нет размера в мире");
        if (entry.Aspect <= 0 || !double.IsFinite(entry.Aspect)) problems.Add("нет пропорций картинки");
        if (entry.PivotX is < 0 or > 1 || entry.PivotY is < 0 or > 1) problems.Add($"точка опоры вне картинки ({entry.PivotX:0.##}, {entry.PivotY:0.##})");
        if (entry.Frames is <= 0) problems.Add("анимация без кадров");
        if (entry.Frames is > 1 && entry.Fps is null or <= 0) problems.Add("анимация без скорости кадров");
        return problems;
    }
    /// <summary>The frame shown at a moment of the preview. It stops at the last frame unless the animation loops.</summary>
    public static int FrameAt(LibraryEntry entry, double seconds)
    {
        var frames = (int)Math.Max(1, entry.Frames ?? 1);
        if (frames == 1) return 0;
        var at = (long)Math.Floor(Math.Max(0, seconds) * Math.Max(1, entry.Fps ?? 12));
        return entry.Loop == false ? (int)Math.Min(at, frames - 1) : (int)(at % frames);
    }
    /// <summary>Which pack cell holds a frame, for a sheet in rows and columns or a strip.</summary>
    public static (int X, int Y, int Width, int Height) FrameCell(LibraryEntry entry, int frame, int sheetX, int sheetY, int sheetWidth, int sheetHeight)
    {
        var frames = (int)Math.Max(1, entry.Frames ?? 1);
        var columns = (int)Math.Max(1, entry.Columns ?? frames);
        var rows = (frames + columns - 1) / columns;
        var (cellWidth, cellHeight) = (sheetWidth / columns, sheetHeight / rows);
        return (sheetX + frame % columns * cellWidth, sheetY + frame / columns * cellHeight, cellWidth, cellHeight);
    }
}
