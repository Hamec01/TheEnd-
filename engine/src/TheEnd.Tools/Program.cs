using System.Text.Json;
using TheEnd.Runtime;

try
{
    if (args is ["benchmark-world"])
    {
        Console.WriteLine(JsonSerializer.Serialize(WorldLoadProbe.Run(), new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("Synthetic CPU scheduling/spatial-index workload only; not combat or graphics FPS.");
    }
    else if (args is ["benchmark-editor"])
        Console.WriteLine(JsonSerializer.Serialize(TheEnd.Runtime.EditorBenchmark.Run([100, 1000, 5000, 10000], quick: false), new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    else if (args is ["benchmark-game"])
        Console.WriteLine(JsonSerializer.Serialize(GameBenchmark.Run(quick: false), new JsonSerializerOptions { WriteIndented = true }));
    else if (args is ["benchmark-variations", .. var rest])
    {
        // An optional folder of Composer packs: with the chibi pack the frame assembly is measured too.
        var rig = rest is [var packs] ? new TheEnd.Runtime.Library.ComposerPackLibrary(packs).Rig : null;
        Console.WriteLine(JsonSerializer.Serialize(GameBenchmark.RunVariations(rig, quick: false), new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }
    else if (args is ["library-sizes", var sizesRoot])
    {
        // Every library entry with its lawful height in metres and in chibi heights: for checking the scale by eye.
        foreach (var e in new TheEnd.Runtime.Library.ComposerPackLibrary(sizesRoot).Index().Entries.OrderBy(e => e.Category).ThenBy(e => e.Group).ThenBy(e => e.Name))
            Console.WriteLine($"{e.Category}\t{e.Group}\t{e.Id}\t{e.Name}\t{e.Height ?? 0:0.00}\t{(e.Height ?? 0) / TheEnd.Runtime.Library.WorldLaw.ChibiHeight:0.00}");
    }
    else if (args is ["benchmark-project-copy", var copyRoot, var projectId])
        Console.WriteLine(JsonSerializer.Serialize(GameBenchmark.RunProjectCopy(copyRoot, projectId), new JsonSerializerOptions { WriteIndented = true }));
    else if (args is ["import-map", var input, var output])
    {
        if (File.Exists(output)) throw new InvalidDataException("Выходной файл уже существует. Выберите новое имя.");
        var scene = LegacyMapImport.Read(File.ReadAllText(input), input);
        SceneFiles.Save(output, scene);
        var archive = scene.LegacyArchive!.WorldMap;
        Console.WriteLine(JsonSerializer.Serialize(new { scene.SchemaVersion, regionCount = scene.Regions.Count, regionCells = scene.Regions.Sum(r => r.Cells.Count),
            archivedZones = archive.TryGetProperty("zones", out var zones) ? zones.GetArrayLength() : 0,
            archivedMarkers = archive.TryGetProperty("questMarkers", out var markers) ? markers.GetArrayLength() : 0,
            notice = "Regions active; zone and marker behavior pending M2. Source file unchanged." }));
    }
    else if (args is ["validate-assets", var root])
    {
        var library = new WorldAssetLibrary(root);
        Console.WriteLine($"VALID: {library.Assets.Count} assets; PNG dimensions, rectangles, pivots, roles and paths checked by C# runtime.");
    }
    else if (args is ["validate-map", var map])
    {
        var scene = SceneFiles.Load(map);
        Console.WriteLine($"VALID v{scene.SchemaVersion}: {scene.Name}; {scene.Regions.Count} regions. Resource references require an asset catalog.");
    }
    else { Console.Error.WriteLine("Usage: import-map <source.json> <new.world.json> | validate-map <map.world.json> | validate-assets <package-directory> | benchmark-world"); return 2; }
    return 0;
}
catch (Exception error) when (error is IOException or InvalidDataException or JsonException or UnauthorizedAccessException or KeyNotFoundException or InvalidOperationException or FormatException)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}
