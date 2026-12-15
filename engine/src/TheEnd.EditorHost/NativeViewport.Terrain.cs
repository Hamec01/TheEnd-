using System.Collections.Concurrent;
using System.IO;
using System.Windows.Media.Imaging;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;

namespace TheEnd.EditorHost;

/// <summary>
/// The painted ground of the map: strokes baked by <see cref="TerrainRaster"/> into square pictures on worker threads.
/// The whole map is kept at the first detail; close up, the squares on screen are baked at the detail the screen shows.
/// A square is baked again only when a stroke reaching it changes, and the old picture stays until the new one is ready.
/// </summary>
public sealed partial class NativeViewport
{
    private const int FineSquaresKept = 160; // 1 MB each on the video card
    private const int BakesAtOnce = 6;
    private readonly Dictionary<(int Detail, int X, int Z), (string Key, Texture2D Texture)> terrainChunks = [];
    private readonly Dictionary<(int Detail, int X, int Z), (string Key, List<TerrainStroke> Strokes)> terrainKeys = []; // what each square should show now
    private readonly HashSet<(int X, int Z)> terrainCovered = []; // squares of the first detail that any stroke reaches
    private readonly HashSet<((int Detail, int X, int Z) Square, string Key)> terrainBaking = [];
    private readonly ConcurrentQueue<((int Detail, int X, int Z) Square, string Key, List<byte[]>? Pictures)> terrainReady = new();
    private Dictionary<(string Material, int Detail), TerrainTile>? terrainTextures;
    private int terrainLook;
    private bool terrainDirty = true;
    private static int CoarseDetail => TerrainRaster.Details[0];

    /// <summary>
    /// Loads the terrain pack's ground tiles from the library folder and makes every material's texture, off the window thread.
    /// Without the pack the materials use their painted fallback.
    /// </summary>
    public void SetTerrainLibrary(string libraryRoot) => _ = Task.Run(() =>
    {
        var tiles = new Dictionary<string, TerrainTile>(StringComparer.Ordinal);
        var decoded = new Dictionary<string, (byte[] Bgra, int Width)>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, (file, x, y, width, height)) in TerrainMaterials.PackTiles(libraryRoot))
        {
            try
            {
                if (!decoded.TryGetValue(file, out var atlas))
                {
                    using var stream = File.OpenRead(file);
                    var frame = new FormatConvertedBitmap(BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0], System.Windows.Media.PixelFormats.Bgra32, null, 0);
                    var bgra = new byte[frame.PixelWidth * frame.PixelHeight * 4]; frame.CopyPixels(bgra, frame.PixelWidth * 4, 0);
                    decoded[file] = atlas = (bgra, frame.PixelWidth);
                }
                var size = Math.Min(width, height); var rgba = new byte[size * size * 4];
                for (var row = 0; row < size; row++)
                    for (var column = 0; column < size; column++)
                    {
                        int from = ((y + row) * atlas.Width + x + column) * 4, to = (row * size + column) * 4;
                        rgba[to] = atlas.Bgra[from + 2]; rgba[to + 1] = atlas.Bgra[from + 1]; rgba[to + 2] = atlas.Bgra[from]; rgba[to + 3] = 255;
                    }
                tiles[id] = new(size, rgba);
            }
            catch (Exception error) when (error is IOException or NotSupportedException or ArgumentException or InvalidOperationException or IndexOutOfRangeException) { }
        }
        var textures = new Dictionary<(string, int), TerrainTile>();
        foreach (var material in TerrainMaterials.All)
            foreach (var detail in TerrainRaster.Details)
                if (TerrainRaster.Texture(material, id => tiles.GetValueOrDefault(id), detail) is { } texture) textures[(material.Id, detail)] = texture;
        Dispatcher.BeginInvoke(() => { terrainTextures = textures; terrainLook++; terrainDirty = true; renderDirty = true; });
    });

    /// <summary>Takes finished pictures, then queues what is missing: the whole map coarsely first, then the squares on screen.</summary>
    private void UpdateTerrain(IReadOnlyList<(int Detail, int X, int Z)> seen)
    {
        while (terrainReady.TryDequeue(out var ready))
        {
            terrainBaking.Remove((ready.Square, ready.Key));
            if (ready.Pictures is null || device is null || device.IsDisposed || !terrainKeys.TryGetValue(ready.Square, out var now) || now.Key != ready.Key) continue;
            var texture = new Texture2D(device, TerrainRaster.ChunkPixels, TerrainRaster.ChunkPixels, ready.Pictures.Count > 1, SurfaceFormat.Color);
            for (var level = 0; level < ready.Pictures.Count; level++) texture.SetData(level, null, ready.Pictures[level], 0, ready.Pictures[level].Length);
            if (terrainChunks.Remove(ready.Square, out var old)) old.Texture.Dispose();
            terrainChunks[ready.Square] = (ready.Key, texture);
        }
        if (drawList is null || terrainTextures is not { } textures) return;
        if (terrainDirty)
        {
            terrainDirty = false; terrainKeys.Clear(); terrainCovered.Clear();
            var meters = TerrainRaster.ChunkMeters(CoarseDetail);
            foreach (var stroke in drawList.TerrainStrokes)
            {
                if (stroke.Points.Count == 0 || TerrainMaterials.Find(stroke.Material)?.Kind is not ("paint" or "erase")) continue;
                var reach = stroke.Radius + 1;
                int x0 = (int)Math.Floor((stroke.Points.Min(p => p.X) - reach) / meters), x1 = (int)Math.Floor((stroke.Points.Max(p => p.X) + reach) / meters);
                int z0 = (int)Math.Floor((stroke.Points.Min(p => p.Z) - reach) / meters), z1 = (int)Math.Floor((stroke.Points.Max(p => p.Z) + reach) / meters);
                for (var cx = x0; cx <= x1; cx++) for (var cz = z0; cz <= z1; cz++) terrainCovered.Add((cx, cz));
            }
            foreach (var gone in terrainChunks.Keys.Where(k => !terrainCovered.Contains(CoarseOf(k))).ToList()) { terrainChunks[gone].Texture.Dispose(); terrainChunks.Remove(gone); }
        }
        foreach (var square in seen) Bake(square); // what the author looks at comes first
        foreach (var (x, z) in terrainCovered) Bake((CoarseDetail, x, z));
        // Fine squares left behind by panning are dropped once there are too many.
        if (terrainChunks.Count - terrainCovered.Count > FineSquaresKept)
        {
            var keep = seen.ToHashSet();
            foreach (var gone in terrainChunks.Keys.Where(k => k.Detail != CoarseDetail && !keep.Contains(k)).ToList()) { terrainChunks[gone].Texture.Dispose(); terrainChunks.Remove(gone); }
        }

        void Bake((int Detail, int X, int Z) square)
        {
            var meters = TerrainRaster.ChunkMeters(square.Detail); double left = square.X * meters, top = square.Z * meters;
            if (!terrainKeys.TryGetValue(square, out var want))
            {
                var touching = TerrainRaster.Touching(drawList!.TerrainStrokes, left, top, meters);
                terrainKeys[square] = want = (TerrainRaster.Key(touching, terrainLook), touching);
            }
            if (terrainChunks.TryGetValue(square, out var have) && have.Key == want.Key) return;
            // The rest waits: every finished picture asks for a new frame, and the frame queues the next ones.
            if (terrainBaking.Count >= BakesAtOnce || !terrainBaking.Add((square, want.Key))) return;
            _ = Task.Run(() =>
            {
                List<byte[]>? pictures = null;
                try
                {
                    pictures = [TerrainRaster.Render(want.Strokes, left, top, meters, TerrainRaster.ChunkPixels, id => textures.GetValueOrDefault((id, square.Detail)))];
                    // Smaller copies for the view from afar, so the ground does not sparkle.
                    if (square.Detail == CoarseDetail)
                        for (var size = TerrainRaster.ChunkPixels; size > 1; size /= 2) pictures.Add(TerrainRaster.Half(pictures[^1], size));
                }
                finally { terrainReady.Enqueue((square, want.Key, pictures)); }
            });
        }
    }

    /// <summary>True when the picture of this square shows the strokes as they are now.</summary>
    private bool Current((int Detail, int X, int Z) square) =>
        terrainChunks.TryGetValue(square, out var have) && terrainKeys.TryGetValue(square, out var want) && have.Key == want.Key;

    private static (int X, int Z) CoarseOf((int Detail, int X, int Z) square)
    {
        var per = square.Detail / CoarseDetail;
        return ((int)Math.Floor((double)square.X / per), (int)Math.Floor((double)square.Z / per));
    }

    /// <summary>
    /// The ground under everything that stands. Where the fine square is not ready yet, the same place of the coarse one shows.
    /// Rule brushes (pass, block, danger) show only in the editor, as a tint over the ground.
    /// </summary>
    private void DrawTerrain(bool editor, Microsoft.Xna.Framework.Matrix camera, int width, int height)
    {
        if (drawList is null) return;
        var detail = TerrainRaster.DetailFor(camera.M11); var meters = TerrainRaster.ChunkMeters(detail);
        var seen = new List<(int Detail, int X, int Z)>();
        if (detail != CoarseDetail)
        {
            int x0 = (int)Math.Floor(-camera.M41 / camera.M11 / meters), x1 = (int)Math.Floor((width - camera.M41) / camera.M11 / meters);
            int z0 = (int)Math.Floor(-camera.M42 / camera.M22 / meters), z1 = (int)Math.Floor((height - camera.M42) / camera.M22 / meters);
            for (var z = z0; z <= z1; z++) for (var x = x0; x <= x1; x++) seen.Add((detail, x, z));
            if (!terrainDirty) seen.RemoveAll(s => !terrainCovered.Contains(CoarseOf(s)));
        }
        UpdateTerrain(seen);
        if (detail == CoarseDetail)
            foreach (var (square, (_, texture)) in terrainChunks)
            {
                if (square.Detail == CoarseDetail) Draw(texture, null, square.X * meters, square.Z * meters, meters / TerrainRaster.ChunkPixels);
            }
        else
            foreach (var square in seen)
            {
                var hasFine = terrainChunks.TryGetValue(square, out var fine); var parent = CoarseOf(square);
                // A fine picture from before the last edit must not bring erased ground back: the coarse one, if it is up to date, goes first.
                if (hasFine && (Current(square) || !Current((CoarseDetail, parent.X, parent.Z)))) { Draw(fine.Texture, null, square.X * meters, square.Z * meters, meters / TerrainRaster.ChunkPixels); continue; }
                var (px, pz) = parent; if (!terrainChunks.TryGetValue((CoarseDetail, px, pz), out var coarse)) continue;
                var per = detail / CoarseDetail; var part = TerrainRaster.ChunkPixels / per;
                Draw(coarse.Texture, new((square.X - px * per) * part, (square.Z - pz * per) * part, part, part), square.X * meters, square.Z * meters, meters / part);
            }
        foreach (var stroke in drawList.TerrainStrokes)
        {
            var kind = TerrainMaterials.Find(stroke.Material)?.Kind;
            var waiting = terrainTextures is null && kind == "paint";
            if (waiting || (editor && kind == "mask"))
                DrawStroke(stroke.Points.Select(p => new XPoint((float)p.X, (float)p.Z)).ToList(), stroke.Radius, TerrainColor(stroke.Material) * (kind == "mask" ? .45f : 1f));
        }

        void Draw(Texture2D texture, Microsoft.Xna.Framework.Rectangle? part, double x, double z, double scale) =>
            batch!.Draw(texture, new XPoint((float)x, (float)z), part, XColor.White, 0, XPoint.Zero, new XPoint((float)scale), SpriteEffects.None, 0);
    }

    private void ClearTerrain()
    {
        foreach (var (_, texture) in terrainChunks.Values) texture.Dispose();
        terrainChunks.Clear(); terrainKeys.Clear(); terrainCovered.Clear(); terrainDirty = true;
    }
}
