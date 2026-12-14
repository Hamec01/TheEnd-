using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using TheEnd.Runtime.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>
/// What Asset Composer exported from inside the editor: one folder per Composer asset in the pack
/// <see cref="PackFolder"/> (<see cref="ComposerPackLibrary.ExportsFolder"/>), listed in its manifest. The library reads it like any other pack, so an export
/// shows up there at once; a second export of the same asset replaces the first. Nothing else is deleted.
/// </summary>
public static class ComposerExports
{
    public const string PackFolder = "composer-exports-v1";
    /// <summary>Where the export came from in Composer: enough to open that asset again.</summary>
    public sealed record Source(string ProjectId, string Kind, string AssetId, string Revision, string Name, string PlacementKind);

    /// <summary>Library ID of a Composer asset; stable, so a new export replaces the old one.</summary>
    public static string EntryId(string kind, string assetId)
    {
        var id = "composer_" + new string((kind + "_" + assetId).Select(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' ? char.ToLowerInvariant(c) : '_').ToArray());
        return id.Length > 100 ? id[..100] : id;
    }

    /// <summary>Checks the ZIP by the import's rules, writes its picture into the pack and lists it. Returns the library ID.</summary>
    public static string Save(string exportsFolder, Source source, byte[] package)
    {
        if (source.Kind.Length is 0 or > 40 || source.AssetId.Length is 0 or > 200) throw new InvalidDataException("Composer: неполное описание экспорта.");
        var peek = ProjectRepository.PeekComposerPackage(package); // the same rules as the import: a bad package stops here
        var (x, y, w, h, pivotX, pivotY) = FirstFrame(package);
        var id = EntryId(source.Kind, source.AssetId);
        var pack = Path.GetFullPath(exportsFolder);
        var folder = Path.Combine(pack, id);
        Directory.CreateDirectory(folder);
        AtomicJsonFile.WriteBytes(Path.Combine(folder, "atlas.png"), peek.Image);
        AtomicJsonFile.WriteBytes(Path.Combine(folder, "package.zip"), package);
        var manifestPath = Path.Combine(pack, "manifest.json");
        var manifest = File.Exists(manifestPath) ? JsonNode.Parse(File.ReadAllText(manifestPath)) as JsonObject ?? [] : new JsonObject();
        var assets = manifest["assets"] as JsonArray ?? [];
        foreach (var old in assets.Where(a => a?["id"]?.GetValue<string>() == id).ToList()) assets.Remove(old);
        assets.Add(new JsonObject
        {
            ["id"] = id, ["name"] = string.IsNullOrWhiteSpace(source.Name) ? peek.Name : source.Name.Trim(),
            ["placementKind"] = source.PlacementKind == "npc" ? "npc" : "object",
            ["sourceProjectId"] = source.ProjectId, ["kind"] = source.Kind, ["assetId"] = source.AssetId, ["revision"] = source.Revision,
            ["file"] = id + "/atlas.png", ["sourceRect"] = new JsonArray(x, y, w, h), ["pivot"] = new JsonArray(pivotX * w, pivotY * h),
            ["clips"] = peek.Clips, ["exportedAt"] = DateTime.UtcNow.ToString("O"),
        });
        manifest["format"] = PackFolder; manifest["assets"] = assets;
        AtomicJsonFile.Write(manifestPath, manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        return id;
    }

    /// <summary>The Composer asset behind a library entry, when the entry came from an export.</summary>
    public static Source? SourceOf(string exportsFolder, string entryId)
    {
        var manifestPath = Path.Combine(Path.GetFullPath(exportsFolder), "manifest.json");
        if (!File.Exists(manifestPath)) return null;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(manifestPath));
            foreach (var a in document.RootElement.GetProperty("assets").EnumerateArray())
                if (a.GetProperty("id").GetString() == entryId)
                    return new(a.GetProperty("sourceProjectId").GetString() ?? "", a.GetProperty("kind").GetString() ?? "", a.GetProperty("assetId").GetString() ?? "",
                        a.GetProperty("revision").GetString() ?? "", a.GetProperty("name").GetString() ?? "", a.GetProperty("placementKind").GetString() ?? "object");
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or IOException) { }
        return null;
    }

    private static (int X, int Y, int W, int H, double PivotX, double PivotY) FirstFrame(byte[] package)
    {
        using var archive = new ZipArchive(new MemoryStream(package, writable: false), ZipArchiveMode.Read);
        using var stream = archive.Entries.Single(e => e.FullName.EndsWith(".atlas.json", StringComparison.OrdinalIgnoreCase)).Open();
        using var document = JsonDocument.Parse(stream);
        var first = document.RootElement.GetProperty("frames").EnumerateObject().First().Value;
        var frame = first.GetProperty("frame");
        var pivot = first.TryGetProperty("pivot", out var p) ? p : default;
        return (frame.GetProperty("x").GetInt32(), frame.GetProperty("y").GetInt32(), frame.GetProperty("w").GetInt32(), frame.GetProperty("h").GetInt32(),
            pivot.ValueKind == JsonValueKind.Object ? pivot.GetProperty("x").GetDouble() : .5, pivot.ValueKind == JsonValueKind.Object ? pivot.GetProperty("y").GetDouble() : 1);
    }
}
