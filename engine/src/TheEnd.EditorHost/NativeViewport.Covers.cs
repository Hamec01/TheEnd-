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
    private const int CoverCell = 512, CoverColumns = 8, CoverRows = 4;
    private ComposerPackLibrary? coverLibrary;
    private CoverField? covers; private IReadOnlyList<CoverClearing> coverClearings = [];
    private (string File, GroundMap? Map)? coverMap;
    private readonly HashSet<string> coverAsked = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, CoverPicture> coverPictures = new(StringComparer.Ordinal); // small copies for the baked ground
    private readonly Dictionary<string, (Texture2D Texture, XRectangle Source)> coverSprites = new(StringComparer.Ordinal);
    private Texture2D? coverAtlas; private int coverCells; private (Texture2D Atlas, int X, int Y, int Used)? coverQuarters; // small things share a cell, four in one
    private sealed record CoverUpload(string Id, int Size, int Tall, int Width, int Height, List<byte[]> Levels);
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
        var wanted = covers.Pictures.DistinctBy(p => p.LibraryId).Where(p => coverAsked.Add(p.LibraryId)).ToList();
        if (wanted.Count == 0) return;
        coversLoading++;
        _ = Task.Run(async () =>
        {
            var ready = new List<CoverUpload>(); var broken = false;
            await Parallel.ForEachAsync(wanted, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 6) }, async (plant, _) =>
            {
                try
                {
                    var source = library.Find(plant.LibraryId);
                    var longest = Math.Max(source.Width, source.Height);
                    var size = plant.Kit ? longest > CoverCell * 2 ? CoverCell * 4 : longest > CoverCell ? CoverCell * 2 : CoverCell : plant.Mountain ? longest > CoverCell * 2 - 8 ? CoverCell * 4 : longest > CoverCell - 8 ? CoverCell * 2 : CoverCell : plant.Group == "trees" ? CoverCell : CoverCell / 2;
                    async Task<CoverPicture> Picture(int canvas)
                    {
                        var png = await stills.StillAsync(source.File, source.X, source.Y, source.Width, source.Height, canvas - 8); // a free rim keeps neighbours in the shared texture apart
                        using var bytes = new MemoryStream(png);
                        var frame = new FormatConvertedBitmap(BitmapDecoder.Create(bytes, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0], System.Windows.Media.PixelFormats.Bgra32, null, 0);
                        var pixels = new byte[frame.PixelWidth * frame.PixelHeight * 4]; frame.CopyPixels(pixels, frame.PixelWidth * 4, 0);
                        for (var i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
                        TerrainCovers.Whiten(plant.LibraryId, pixels);
                        CoverRoots.Bury(pixels, frame.PixelWidth, frame.PixelHeight, plant.Base);
                        return CoverPicture.Make(pixels, frame.PixelWidth, frame.PixelHeight, canvas);
                    }
                    var picture = await Picture(size);
                    // The far view gets its own copy that just fills a canvas: a halved one would be a blur there.
                    coverPictures[plant.LibraryId] = !plant.Mountain ? picture.UpTo(128) : size > CoverCell ? await Picture(CoverCell) : picture;
                    var tall = size > CoverCell && picture.Height <= size / 2 ? size / 2 : size; // a wide mountain needs half a square
                    var upload = new CoverUpload(plant.LibraryId, size, tall, picture.Width, picture.Height,
                        [.. picture.Levels.Select((level, i) => TextureBlocks.Pack(level, size >> i, Math.Max(1, tall >> i), true))]);
                    lock (ready) ready.Add(upload);
                }
                // A library without this picture: the forest stands without that tree.
                catch (Exception error) when (error is IOException or InvalidDataException or NotSupportedException or KeyNotFoundException or ArgumentException or InvalidOperationException or UnauthorizedAccessException) { if (error is not KeyNotFoundException) broken = true; }
            });
            _ = Dispatcher.BeginInvoke(() => { coversLoading--; mapBroken |= broken; squaresAbsent.Clear(); coverUpload.AddRange(ready); renderDirty = true; });
        });
    }
    private readonly List<CoverUpload> coverUpload = [];

    private void UploadCovers()
    {
        // A few a frame: all at once they would stop the picture for a quarter of a second.
        var now = Math.Min(6, coverUpload.Count); if (now < coverUpload.Count) renderDirty = true;
        foreach (var (id, size, tall, width, height, packed) in coverUpload.Take(now))
        {
            if (coverSprites.ContainsKey(id)) continue;
            if (size > CoverCell)
            {
                var own = new Texture2D(device, size, tall, true, SurfaceFormat.Dxt5);
                for (var level = 0; level < packed.Count; level++) own.SetData(level, null, packed[level], 0, packed[level].Length);
                coverSprites[id] = (own, new(0, 0, width, height)); continue;
            }
            if (coverAtlas is null || coverCells == CoverColumns * CoverRows)
            {
                coverAtlas = new(device, CoverCell * CoverColumns, CoverCell * CoverRows, true, SurfaceFormat.Dxt5);
                coverCells = 0;
                for (var level = 0; level < coverAtlas.LevelCount; level++) // the smallest copies, where a cell is under one block, stay empty
                {
                    int w = Math.Max(4, coverAtlas.Width >> level), h = Math.Max(4, coverAtlas.Height >> level); var empty = new byte[w * h]; coverAtlas.SetData(level, null, empty, 0, empty.Length);
                }
            }
            int x, y; var atlas = coverAtlas;
            if (size < CoverCell && coverQuarters is { Used: < 4 } shared) { (atlas, x, y) = (shared.Atlas, shared.X + shared.Used % 2 * size, shared.Y + shared.Used / 2 * size); coverQuarters = shared with { Used = shared.Used + 1 }; }
            else { x = coverCells % CoverColumns * CoverCell; y = coverCells / CoverColumns * CoverCell; coverCells++; if (size < CoverCell) coverQuarters = (atlas, x, y, 1); }
            for (var level = 0; size >> level >= 4; level++) atlas.SetData(level, new XRectangle(x >> level, y >> level, size >> level, size >> level), packed[level], 0, packed[level].Length);
            coverSprites[id] = (atlas, new(x, y, width, height));
        }
        coverUpload.RemoveRange(0, now); if (coverUpload.Count == 0) coverUpload.TrimExcess();
    }

    /// <summary>The trees and mountains to draw one by one for this camera, from far to near; none when they are already in the ground picture.</summary>
    private List<CoverItem> VisibleCovers(Microsoft.Xna.Framework.Matrix camera, int width, int height)
    {
        if (coverUpload.Count > 0) UploadCovers();
        if (covers is not { Empty: false } field || drawList is null) return [];
        // Just zoomed out, finer ground without trees in it stands in for a moment: the trees stay until the new picture has them.
        var detail = Math.Max(TerrainRaster.WholeMapDetail(drawList.Width, drawList.Depth), TerrainRaster.DetailFor(camera.M11)); if (detail <= CoverRaster.Finest && !(terrainWaits && detail == CoverRaster.Finest)) return [];
        double left = -camera.M41 / camera.M11, top = -camera.M42 / camera.M22, step = 16; // the list is kept while the camera moves inside a step
        var want = (field, (int)Math.Floor((left - field.Wide) / step), (int)Math.Floor((top - 4) / step), (int)Math.Ceiling((left + width / camera.M11 + field.Wide) / step), (int)Math.Ceiling((top + height / camera.M22 + field.Tall) / step));
        if (want != coverShownFor) { coverShownFor = want; coverShown = field.Items(want.Item2 * step, want.Item3 * step, want.Item4 * step, want.Item5 * step); }
        return coverShown;
    }
    private static (double Left, double Top, double Right, double Bottom) Seen(Microsoft.Xna.Framework.Matrix camera, int width, int height) =>
        (-camera.M41 / camera.M11, -camera.M42 / camera.M22, (width - camera.M41) / camera.M11, (height - camera.M42) / camera.M22);

    private void DrawCover(in CoverItem item, in (double Left, double Top, double Right, double Bottom) seen, float alpha = 1, double lean = 0)
    {
        if (!coverSprites.TryGetValue(item.Plant.LibraryId, out var look) || item.Left + item.Width < seen.Left || item.Left > seen.Right || item.Bottom < seen.Top || item.Top > seen.Bottom) return;
        // A tree in the wind turns around the foot of its trunk.
        var foot = lean == 0 ? XPoint.Zero : new XPoint((float)((item.X - item.Left) / item.Width * look.Source.Width), (float)(item.Plant.Base.Ground * look.Source.Height));
        batch!.Draw(look.Texture, lean == 0 ? new XPoint((float)item.Left, (float)item.Top) : new((float)item.X, (float)item.Z), look.Source, new XColor((int)(item.Tint.R * 255), (int)(item.Tint.G * 255), (int)(item.Tint.B * 255), (int)(alpha * 255)), (float)lean, foot,
            new XPoint((float)(item.Width / look.Source.Width), (float)(item.Height / look.Source.Height)), item.Flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
    }
    /// <summary>A tree or mountain that would hide the hero turns glassy, so the player never loses them.</summary>
    private static bool Hides(in CoverItem item, double x, double z) => item.Plant.Mountain ? z < item.Z && (item.Covers(x, z - .2) || item.Covers(x, z - 1) || item.Covers(x, z - 1.9))
        : item.Plant.Group != "props" && z < item.Z && z > item.Top && Math.Abs(x - item.Left - item.Width / 2) < item.Width / 2;
    /// <summary>Depth of somebody among mountains: who stands below the drawing, in a bay of its foot, is in front of it.</summary>
    private static double DepthAmong(List<CoverItem> items, double x, double z)
    {
        var depth = z;
        foreach (var item in items) if (item.Plant.Mountain && item.Z > depth && item.Z - z < item.Height && item.Foot(x) is { } foot && foot <= z) depth = item.Z + .001;
        return depth;
    }

    /// <summary>Editor: the objects of the map with the forests between them by depth.</summary>
    private void DrawSpritesAndCovers(Microsoft.Xna.Framework.Matrix camera, int width, int height)
    {
        var standing = ShownSprites.Where(s => s.Layer >= 0); if (editRoom is not null) { DrawSprites(standing); return; }
        var trees = VisibleCovers(camera, width, height);
        var stakes = EditorWalls(camera, width, height); var stake = 0;
        stoneCamera = camera; castleView = null; var back = Microsoft.Xna.Framework.Matrix.Invert(camera); var near = Microsoft.Xna.Framework.Vector2.Transform(Microsoft.Xna.Framework.Vector2.Zero, back); var far = Microsoft.Xna.Framework.Vector2.Transform(new(width, height), back);
        GatherFronts(standing.Where(s => s.X + s.Width > near.X && s.X - s.Width < far.X && s.Z + s.Height > near.Y && s.Z - s.Height < far.Y));
        if (trees.Count == 0 && stakes.Count == 0 && fronts.Count == 0) { DrawSprites(standing); return; }
        var seen = Seen(camera, width, height); var next = 0;
        double Depth(DrawSprite s) => s.Layer > 0 ? double.MaxValue : HouseFront.Raise(fronts, s.X, WorldLaw.SortZ(s.Kind, s.Z, s.Height), WorldLaw.SortZ(s.Kind, s.Z, s.Height)) + (onWall.Contains(s.Id) ? 5 + Walls.OnTop : 0);
        if (onWall.Count > 0 || fronts.Count > 0) standing = standing.OrderBy(Depth);
        foreach (var sprite in standing)
        {
            var z = Depth(sprite);
            Upto(z); StoneDone();
            oneSprite[0] = sprite; DrawSprites(oneSprite);
        }
        Upto(double.MaxValue); StoneDone();
        // The trees and the walls between two objects, by depth.
        void Upto(double z)
        {
            while (true)
            {
                var tree = next < trees.Count && trees[next].Z <= z ? trees[next].Z : double.PositiveInfinity; var post = stake < stakes.Count && stakes[stake].Z <= z ? stakes[stake].Z : double.PositiveInfinity;
                if (double.IsPositiveInfinity(tree) && double.IsPositiveInfinity(post)) return;
                if (tree <= post) { StoneDone(); DrawCover(trees[next++], seen); } else DrawStake(stakes[stake++]);
            }
        }
    }

    private void ClearCovers()
    {
        foreach (var texture in coverSprites.Values.Select(s => s.Texture).Append(coverAtlas).OfType<Texture2D>().Distinct()) texture.Dispose();
        coverSprites.Clear(); coverAtlas = null; coverCells = 0; coverQuarters = null; coverAsked.Clear(); coverUpload.Clear();
    }
}
