using System.Text.Json;
using System.Text.RegularExpressions;
using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>
/// The author's page of materials (docs/materials/index.html) as the engine reads it: what things are made of and which pictures are ready.
/// The page itself is built in, so a number changed or a picture ticked there is in the next build and there is no second list to keep.
/// </summary>
public static partial class ItemCatalogue
{
    /// <summary>A picture ticked in the list. World: it stands on the map, it is not an icon for the bag.</summary>
    public sealed record Picture(string Name, string Title, bool World, string File, string Folder);
    /// <summary>Things that become materials, ready to be put into a project.</summary>
    public static IReadOnlyList<ItemDefinition> Materials => Page.Value.Materials;
    /// <summary>What the game's things are made of, by the id of the thing.</summary>
    public static IReadOnlyDictionary<string, ItemComposition> Recipes => Page.Value.Recipes;
    public static IReadOnlyList<Picture> Pictures => Page.Value.Pictures;
    public const string PicturePrefix = "pic_", MaterialPrefix = "m_";

    private static readonly Lazy<(IReadOnlyList<ItemDefinition> Materials, IReadOnlyDictionary<string, ItemComposition> Recipes, IReadOnlyList<Picture> Pictures)> Page = new(() =>
    {
        using var stream = typeof(ItemCatalogue).Assembly.GetManifestResourceStream("MaterialsPage.html") ?? throw new InvalidDataException("Страница материалов не встроена.");
        using var reader = new StreamReader(stream); return Read(reader.ReadToEnd());
    });
    public static (IReadOnlyList<ItemDefinition> Materials, IReadOnlyDictionary<string, ItemComposition> Recipes, IReadOnlyList<Picture> Pictures) Read(string page)
    {
        page = page[page.IndexOf("<body", StringComparison.Ordinal)..]; // the page speaks of its own blocks before that
        string Block(string id) => Regex.Match(page, $"<script[^>]*id=\"{id}\"[^>]*>(.*?)</script>", RegexOptions.Singleline) is { Success: true } m ? m.Groups[1].Value : throw new InvalidDataException($"На странице материалов нет блока {id}.");
        using var data = JsonDocument.Parse(Block("data")); var root = data.RootElement;
        static string Text(JsonElement of, string name) => of.GetProperty(name).GetString()!;
        var materials = root.GetProperty("stock").EnumerateArray().Select(m => new ItemDefinition
        {
            Id = MaterialPrefix + Text(m, "id"), Name = Text(m, "name"), Kind = "material", Price = 0, Description = Text(m, "desc"),
            MassGrams = (long)Math.Round(m.GetProperty("kg").GetDouble() * 1000), PictureId = PicturePrefix + Text(m, "icon")
        }).ToList();
        var recipes = root.GetProperty("basic").EnumerateArray().ToDictionary(i => Text(i, "id"), i => new ItemComposition
        {
            Parts = [.. i.GetProperty("parts").EnumerateArray().Select(p => new ItemPart { Part = Text(p, "part"), MaterialId = MaterialPrefix + Text(p, "stock"), Quantity = p.GetProperty("n").GetInt64() })]
        }, StringComparer.Ordinal);
        var names = materials.Where(m => m.PictureId is not null).GroupBy(m => m.PictureId!).ToDictionary(g => g.Key, g => g.First().Name, StringComparer.Ordinal);
        var pictures = new List<Picture>();
        foreach (var line in Block("pictures").Split('\n'))
        {
            var cells = line.Split('|', StringSplitOptions.TrimEntries);
            if (cells.Length < 7 || !cells[0].Equals("[x]", StringComparison.OrdinalIgnoreCase) || !SafeName().IsMatch(cells[1])) continue;
            var path = cells[^1].Replace('\\', '/'); var cut = path.LastIndexOf('/');
            pictures.Add(new(cells[1], names.GetValueOrDefault(PicturePrefix + cells[1]) ?? (cells[5].Length is > 0 and <= 60 ? cells[5] : cells[1]), cells[4] == "мир", path[(cut + 1)..], cut < 0 ? "" : path[..cut].Split('/')[^1]));
        }
        return (materials, recipes, pictures);
    }
    [GeneratedRegex("^[a-zA-Z0-9_-]{1,90}$")] private static partial Regex SafeName();

    /// <summary>Materials of the page the project does not have yet. One the author has changed stays as it is.</summary>
    public static List<ItemDefinition> MissingMaterials(ProjectDocument project) { var known = project.Items.Select(i => i.Id).ToHashSet(StringComparer.Ordinal); return [.. Materials.Where(m => !known.Contains(m.Id))]; }
    /// <summary>
    /// The things of the project that stand in the page but have no recipe yet, with it, and the materials for them.
    /// Empty when there is nothing to complete, so an author who has thrown a material away does not get it back.
    /// </summary>
    public static List<ItemDefinition> Complete(ProjectDocument project)
    {
        var made = project.Items.Where(i => i.Kind != "material" && i.Artifact != true && i.Composition is not { Parts.Count: > 0 } && Recipes.ContainsKey(i.Id)).Select(i => i with { Composition = Recipes[i.Id] }).ToList();
        return made.Count == 0 ? [] : [.. MissingMaterials(project), .. made];
    }
}
