using System.Collections.Concurrent;
using System.IO;
using System.Windows.Media.Imaging;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;

namespace TheEnd.EditorHost;

/// <summary>
/// Forests and mountains on screen. From afar they are part of the baked ground; close up every tree is drawn by itself, in depth
/// order with houses and people. Only what the camera sees is worked out, so the number of trees in the world costs nothing.
/// </summary>
public sealed partial class NativeViewport
{
    private const int CoverCell = 512, CoverColumns = 8, CoverRows = 4; // trees share one texture: a forest is a few draw calls
    private ComposerPackLibrary? coverLibrary;
    private CoverField? covers; private IReadOnlyList<CoverClearing> coverClearings = [];
    private (string File, GroundMap? Map)? coverMap;
    private readonly HashSet<string> coverAsked = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, CoverPicture> coverPictures = new(StringComparer.Ordinal); // small copies for the baked ground
    private readonly Dictionary<string, (Texture2D Texture, XRectangle Source)> coverSprites = new(StringComparer.Ordinal);
    private Texture2D? coverAtlas; private int coverCells;
    private List<CoverItem> coverShown = []; private (CoverField? Field, int X0, int Z0, int X1, int Z1) coverShownFor;

    /// <summary>Where the pictures of trees and mountains come from. They are read when a world first needs them.</summary>
    public void SetCoverLibrary(ComposerPackLibrary library) => coverLibrary = library;
    /// <summary>Places of houses, people and the start, where nothing grows: the same list the game uses.</summary>
    public void SetClearings(IReadOnlyList<CoverClearing> clearings) => coverClearings = clearings;

    /// <summary>Builds the forests of the current draw list; called when anything on the map changed.</summary>
    private void RefreshCovers(GroundLayer? land, TerrainMaterial? ground)
    {
        covers = new(drawList!.TerrainStrokes, land, ground, coverMap?.Map?.Over(drawList.Width, drawList.Depth), coverClearings, drawList.Width, drawList.Depth);
        if (covers.Empty || coverLibrary is not { } library) return;
        var wanted = covers.Kinds.SelectMany(k => TerrainCovers.Rows[k]).SelectMany(r => r.Plants).DistinctBy(p => p.LibraryId).Where(p => coverAsked.Add(p.LibraryId)).ToList();
        if (wanted.Count == 0) return;
        _ = Task.Run(async () =>
        {
            var ready = new List<(CoverPlant Plant, CoverPicture Picture, List<byte[]> Packed)>();
            foreach (var plant in wanted)
                try
                {
                    var source = library.Find(plant.LibraryId); var size = plant.Mountain ? CoverCell * 2 : CoverCell;
                    var png = await stills.StillAsync(source.File, source.X, source.Y, source.Width, source.Height, size - 8); // a free rim keeps neighbours in the shared texture apart
                    using var bytes = new MemoryStream(png);
                    var frame = new FormatConvertedBitmap(BitmapDecoder.Create(bytes, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0], System.Windows.Media.PixelFormats.Bgra32, null, 0);
                    var pixels = new byte[frame.PixelWidth * frame.PixelHeight * 4]; frame.CopyPixels(pixels, frame.PixelWidth * 4, 0);
                    for (var i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
                    var picture = CoverPicture.Make(pixels, frame.PixelWidth, frame.PixelHeight, size);
                    coverPictures[plant.LibraryId] = picture.UpTo(plant.Mountain ? 512 : 128);
                    ready.Add((plant, picture, [.. picture.Levels.Select((level, i) => TextureBlocks.Pack(level, size >> i, true))]));
                }
                // A library without this picture: the forest stands without that tree.
                catch (Exception error) when (error is IOException or InvalidDataException or NotSupportedException or KeyNotFoundException or ArgumentException or InvalidOperationException or UnauthorizedAccessException) { }
            var done = ready;
            _ = Dispatcher.BeginInvoke(() => { terrainLook++; terrainDirty = true; coverUpload.AddRange(done); renderDirty = true; });
            // The full pictures were needed only for a moment: give their memory back now, not when the system runs short.
            ready = []; await Task.Delay(2000); System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce; GC.Collect();
        });
    }
    private readonly List<(CoverPlant Plant, CoverPicture Picture, List<byte[]> Packed)> coverUpload = [];

    private void UploadCovers()
    {
        foreach (var (plant, picture, packed) in coverUpload)
        {
            if (coverSprites.ContainsKey(plant.LibraryId)) continue;
            if (plant.Mountain || coverCells == CoverColumns * CoverRows)
            {
                var own = new Texture2D(device, picture.Size, picture.Size, true, SurfaceFormat.Dxt5);
                for (var level = 0; level < packed.Count; level++) own.SetData(level, null, packed[level], 0, packed[level].Length);
                coverSprites[plant.LibraryId] = (own, new(0, 0, picture.Width, picture.Height)); continue;
            }
            if (coverAtlas is null)
            {
                coverAtlas = new(device, CoverCell * CoverColumns, CoverCell * CoverRows, true, SurfaceFormat.Dxt5);
                for (var level = 0; level < coverAtlas.LevelCount; level++) // the smallest copies, where a cell is under one block, stay empty
                {
                    int w = Math.Max(4, coverAtlas.Width >> level), h = Math.Max(4, coverAtlas.Height >> level); var empty = new byte[w * h]; coverAtlas.SetData(level, null, empty, 0, empty.Length);
                }
            }
            int x = coverCells % CoverColumns * CoverCell, y = coverCells / CoverColumns * CoverCell; coverCells++;
            for (var level = 0; CoverCell >> level >= 4; level++) coverAtlas.SetData(level, new XRectangle(x >> level, y >> level, CoverCell >> level, CoverCell >> level), packed[level], 0, packed[level].Length);
            coverSprites[plant.LibraryId] = (coverAtlas, new(x, y, picture.Width, picture.Height));
        }
        coverUpload.Clear(); coverUpload.TrimExcess();
    }

    /// <summary>The trees and mountains to draw one by one for this camera, from far to near; none when they are already in the ground picture.</summary>
    private List<CoverItem> VisibleCovers(Microsoft.Xna.Framework.Matrix camera, int width, int height)
    {
        if (coverUpload.Count > 0) UploadCovers();
        if (covers is not { Empty: false } field || drawList is null || Math.Max(TerrainRaster.WholeMapDetail(drawList.Width, drawList.Depth), TerrainRaster.DetailFor(camera.M11)) <= CoverRaster.Finest) return [];
        double left = -camera.M41 / camera.M11, top = -camera.M42 / camera.M22, step = 16; // the list is kept while the camera moves inside a step
        var want = (field, (int)Math.Floor((left - TerrainCovers.Wide) / step), (int)Math.Floor(top / step), (int)Math.Ceiling((left + width / camera.M11 + TerrainCovers.Wide) / step), (int)Math.Ceiling((top + height / camera.M22 + TerrainCovers.Tall) / step));
        if (want != coverShownFor) { coverShownFor = want; coverShown = field.Items(want.Item2 * step, want.Item3 * step, want.Item4 * step, want.Item5 * step); }
        return coverShown;
    }
    private static (double Left, double Top, double Right, double Bottom) Seen(Microsoft.Xna.Framework.Matrix camera, int width, int height) =>
        (-camera.M41 / camera.M11, -camera.M42 / camera.M22, (width - camera.M41) / camera.M11, (height - camera.M42) / camera.M22);

    private void DrawCover(in CoverItem item, in (double Left, double Top, double Right, double Bottom) seen, float alpha = 1)
    {
        if (!coverSprites.TryGetValue(item.Plant.LibraryId, out var look) || item.X + item.Width / 2 < seen.Left || item.X - item.Width / 2 > seen.Right || item.Z < seen.Top || item.Z - item.Height > seen.Bottom) return;
        batch!.Draw(look.Texture, new XPoint((float)(item.X - item.Width / 2), (float)(item.Z - item.Height)), look.Source, new XColor(255, 255, 255, (int)(alpha * 255)), 0, XPoint.Zero,
            new XPoint((float)(item.Width / look.Source.Width), (float)(item.Height / look.Source.Height)), item.Flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
    }
    /// <summary>A tree or mountain that would hide the hero turns glassy, so the player never loses them.</summary>
    private static bool Hides(in CoverItem item, double x, double z) => z < item.Z && z > item.Z - item.Height && Math.Abs(x - item.X) < item.Width / 2 * (item.Plant.Mountain ? .35 + .65 * (1 - (item.Z - z) / item.Height) : 1);

    /// <summary>Editor: the objects of the map with the forests between them by depth.</summary>
    private void DrawSpritesAndCovers(Microsoft.Xna.Framework.Matrix camera, int width, int height)
    {
        var standing = drawList!.Sprites.Where(s => s.Layer >= 0); var trees = VisibleCovers(camera, width, height);
        if (trees.Count == 0) { DrawSprites(standing); return; }
        var seen = Seen(camera, width, height); var next = 0;
        foreach (var sprite in standing)
        {
            var z = sprite.Layer > 0 ? double.MaxValue : WorldLaw.SortZ(sprite.Kind, sprite.Z, sprite.Height);
            for (; next < trees.Count && trees[next].Z <= z; next++) DrawCover(trees[next], seen);
            oneSprite[0] = sprite; DrawSprites(oneSprite);
        }
        for (; next < trees.Count; next++) DrawCover(trees[next], seen);
    }

    private void ClearCovers()
    {
        foreach (var texture in coverSprites.Values.Select(s => s.Texture).Append(coverAtlas).OfType<Texture2D>().Distinct()) texture.Dispose();
        coverSprites.Clear(); coverAtlas = null; coverCells = 0; coverAsked.Clear(); coverUpload.Clear();
    }
}
