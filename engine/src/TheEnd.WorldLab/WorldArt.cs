using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TheEnd.Contracts;
using TheEnd.Runtime;

namespace TheEnd.WorldLab;

public sealed class WorldArt(WorldAssetLibrary library)
{
    private readonly Dictionary<string, BitmapSource> cropped = new();
    private readonly Dictionary<string, BitmapSource> atlases = new();
    public WorldAssetLibrary Library => library;
    public BitmapSource Image(string id)
    {
        if (cropped.TryGetValue(id, out var existing)) return existing;
        var asset = library.Assets[id];
        if (!atlases.TryGetValue(asset.File, out var source))
        {
            var bitmap = new BitmapImage(); bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(library.ResolveFile(asset)); bitmap.EndInit(); bitmap.Freeze();
            source = bitmap; atlases[asset.File] = source;
        }
        var r = asset.SourceRect;
        var image = new CroppedBitmap(source, new Int32Rect(r[0], r[1], r[2], r[3])); image.Freeze();
        return cropped[id] = image;
    }
    public static WorldArt Load() => new(new WorldAssetLibrary(Path.Combine(AppContext.BaseDirectory, "assets")));
    public static void ApplyInitialVisuals(WorldScene scene)
    {
        for (var i = 0; i < scene.Terrain.Length; i++) scene.SurfaceAssets[i] = scene.Terrain[i] switch
        {
            TerrainKind.Sand => "planetki_terrain_sand", TerrainKind.Sea => "planetki_terrain_water_deep",
            TerrainKind.River => "planetki_terrain_water_shallow", _ => "planetki_terrain_plains"
        };
        foreach (var prop in scene.Props) prop.VisualAssetId = prop.Kind switch
        {
            PropKind.Tree => "composer_tree_oak", PropKind.Mountain => "terrain_v1_mountain", _ => "terrain_v1_outcrop"
        };
    }
}
