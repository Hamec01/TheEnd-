using System.Text.Json;

namespace TheEnd.Runtime.Library;

/// <summary>A picture of the main screen. Bars of black painted at its top and bottom, in parts of its height, are left out.</summary>
public sealed record TitlePicture(string Id, string File, string Title, double CutTop, double CutBottom);

/// <summary>The pictures behind the main menu (assets/ui-v1). One is chosen each time the player comes to the menu and stays until they leave.</summary>
public static class TitleScreens
{
    public static string Root => Path.Combine(AppContext.BaseDirectory, "asset-packs", "ui-v1");
    /// <summary>Those of the list that are really there.</summary>
    public static IReadOnlyList<TitlePicture> Read(string root)
    {
        try
        {
            using var list = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "manifest.json")));
            return [.. list.RootElement.GetProperty("titleScreens").EnumerateArray().Select(s =>
            {
                double Cut(string side) => s.TryGetProperty(side, out var n) ? Math.Clamp(n.GetDouble() / s.GetProperty("height").GetDouble(), 0, .4) : 0;
                return new TitlePicture(s.GetProperty("id").GetString()!, Path.Combine(root, Path.GetFileName(s.GetProperty("file").GetString()!)), s.GetProperty("title").GetString() ?? "", Cut("cutTop"), Cut("cutBottom"));
            }).Where(p => File.Exists(p.File))];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { return []; }
    }
    /// <summary>Any picture but the one seen last.</summary>
    public static TitlePicture? Next(IReadOnlyList<TitlePicture> all, string? last, Random random)
    {
        var fresh = all.Where(p => p.Id != last).ToList(); if (fresh.Count == 0) fresh = [.. all];
        return fresh.Count == 0 ? null : fresh[random.Next(fresh.Count)];
    }
}
