using TheEnd.Contracts;
using TheEnd.Runtime;

static class AssetChecks
{
    public static void Run(Action<bool, string> check)
    {
        var library = new WorldAssetLibrary(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../assets")));
        check(library.Assets.Count >= 77 && library.Assets.ContainsKey("planetki_terrain_plains"), "real Composer/Planetki visuals validate against PNG headers");
        var nature = library.Assets.Values.Where(a => a.Id.StartsWith("nature_v1_", StringComparison.Ordinal)).ToArray();
        check(nature.Length == 60 && nature.Count(a => a.PropKind == PropKind.Tree) == 18 && nature.Count(a => a.PropKind == PropKind.Mountain) == 10,
            "60 nature sprites include 18 trees and 10 mountain massifs");
        var natureScene = SceneFiles.CreateEmpty();
        foreach (var (asset, index) in nature.Select((a, i) => (a, i)))
            WorldPainting.PaintAsset(natureScene, asset, index % 10, index / 10, true);
        var natureRestored = SceneFiles.Deserialize(SceneFiles.Serialize(natureScene));
        check(natureRestored.Props.Count == 60 && library.ValidateReferences(natureRestored).Count == 0,
            "all nature sprites place and survive scene save/load with valid art references");
        check(natureRestored.Props.Where(p => p.Kind == PropKind.Rock).All(p => p.CollisionRadius == 0),
            "small nature decorations remain passable even with blocking placement enabled");
        var scene = SceneFiles.CreateEmpty();
        var village = library.Assets.Values.Where(a => a.Id.StartsWith("village_v1_", StringComparison.Ordinal)).ToArray();
        check(village.Length == 58 && village.Count(a => a.Role == WorldAssetRole.Surface) == 16,
            "58 village assets include 16 ground road modules");
        var street = SceneFiles.CreateEmpty();
        foreach (var (asset, index) in village.Select((a, i) => (a, i)))
            WorldPainting.PaintAsset(street, asset, index % 10 + 3, index / 10 + 3);
        var loadedStreet = SceneFiles.Deserialize(SceneFiles.Serialize(street));
        check(loadedStreet.Props.Count == 42 && loadedStreet.SurfaceAssets.Count(a => a is not null) == 16 && library.ValidateReferences(loadedStreet).Count == 0,
            "village props and ground roads survive scene save/load with valid PNG references");
        const int x = 3, z = 4;
        scene.Navigation[z * scene.Width + x] = NavigationCell.Road;
        var originalTerrain = scene.Terrain[z * scene.Width + x];
        WorldPainting.PaintAsset(scene, library.Assets["terrain_v1_water_sea"], x, z);
        check(scene.Navigation[z * scene.Width + x] == NavigationCell.Road && scene.Terrain[z * scene.Width + x] == originalTerrain, "asset brush preserves physical layers");
        WorldPainting.PaintAsset(scene, library.Assets["composer_tree_oak"], x, z, false);
        var id = scene.Props[0].Id;
        check(scene.Props[0].CollisionRadius == 0 && WorldRules.CanStand(scene, new(x + .5, z + .5)), "decorative prop does not block movement");
        WorldPainting.PaintAsset(scene, library.Assets["composer_tree_birch"], x, z, true);
        check(scene.Props.Count == 1 && scene.Props[0].Id == id && !WorldRules.CanStand(scene, new(x + .5, z + .5)), "replace visual preserves entity ID and explicit collision");
        var restored = SceneFiles.Deserialize(SceneFiles.Serialize(scene));
        check(library.ValidateReferences(restored).Count == 0 && restored.SurfaceAssets[z * scene.Width + x] == "terrain_v1_water_sea" && restored.Navigation[z * scene.Width + x] == NavigationCell.Road, "assets and passability survive scene round trip");
        restored.SurfaceAssets[0] = "missing";
        check(library.ValidateReferences(restored).Any(p => p.Code == "visual-asset"), "missing asset produces explicit diagnostic");
        restored.SurfaceAssets[0] = "composer_tree_oak";
        check(library.ValidateReferences(restored).Any(p => p.Path == "surfaceAssets[0]"), "prop cannot be referenced as surface");
        Console.WriteLine("Asset/painting checks passed.");
    }
}
