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
/// The painted ground of the map: strokes baked by <see cref="TerrainRaster"/> into pictures of 32 m squares, on worker threads.
/// The window only uploads and draws them; a square is baked again only when a stroke reaching it changes. Until the new
/// picture is ready the old one stays, so painting never flickers.
/// </summary>
public sealed partial class NativeViewport
{
    private readonly Dictionary<(int X, int Z), (string Key, Texture2D Texture)> terrainChunks = [];
    private readonly HashSet<(int X, int Z, string Key)> terrainBaking = [];
    private readonly Dictionary<(int X, int Z), string> terrainWanted = []; // the newest key of each square: an older bake that finishes late is dropped
    private readonly ConcurrentQueue<(int X, int Z, string Key, byte[] Pixels)> terrainReady = new();
    private Dictionary<string, TerrainTile>? terrainTextures;
    private int terrainLook;
    private bool terrainDirty = true;
    private static int TerrainPixels => (int)(TerrainRaster.ChunkMeters * TerrainRaster.PixelsPerMeter);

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
        var textures = new Dictionary<string, TerrainTile>(StringComparer.Ordinal);
        foreach (var material in TerrainMaterials.All)
            if (TerrainRaster.Texture(material, id => tiles.GetValueOrDefault(id)) is { } texture) textures[material.Id] = texture;
        Dispatcher.BeginInvoke(() => { terrainTextures = textures; terrainLook++; terrainDirty = true; renderDirty = true; });
    });

    /// <summary>Squares whose strokes changed are queued for baking; squares nothing reaches any more are dropped.</summary>
    private void UpdateTerrain()
    {
        while (terrainReady.TryDequeue(out var ready))
        {
            terrainBaking.Remove((ready.X, ready.Z, ready.Key));
            if (device is null || device.IsDisposed || terrainWanted.GetValueOrDefault((ready.X, ready.Z)) != ready.Key) continue;
            var texture = new Texture2D(device, TerrainPixels, TerrainPixels, false, SurfaceFormat.Color);
            texture.SetData(ready.Pixels);
            if (terrainChunks.Remove((ready.X, ready.Z), out var old)) old.Texture.Dispose();
            terrainChunks[(ready.X, ready.Z)] = (ready.Key, texture); renderDirty = true;
        }
        if (!terrainDirty || drawList is null || terrainTextures is not { } textures) return;
        terrainDirty = false;
        var strokes = drawList.TerrainStrokes; var meters = TerrainRaster.ChunkMeters;
        var wanted = new HashSet<(int, int)>();
        foreach (var stroke in strokes)
        {
            if (stroke.Points.Count == 0 || TerrainMaterials.Find(stroke.Material)?.Kind is not ("paint" or "erase")) continue;
            var reach = stroke.Radius + 1;
            int x0 = (int)Math.Floor((stroke.Points.Min(p => p.X) - reach) / meters), x1 = (int)Math.Floor((stroke.Points.Max(p => p.X) + reach) / meters);
            int z0 = (int)Math.Floor((stroke.Points.Min(p => p.Z) - reach) / meters), z1 = (int)Math.Floor((stroke.Points.Max(p => p.Z) + reach) / meters);
            for (var cx = x0; cx <= x1; cx++) for (var cz = z0; cz <= z1; cz++) wanted.Add((cx, cz));
        }
        foreach (var gone in terrainChunks.Keys.Where(k => !wanted.Contains(k)).ToList()) { terrainChunks[gone].Texture.Dispose(); terrainChunks.Remove(gone); }
        foreach (var gone in terrainWanted.Keys.Where(k => !wanted.Contains(k)).ToList()) terrainWanted.Remove(gone);
        var look = terrainLook;
        foreach (var (cx, cz) in wanted)
        {
            var touching = TerrainRaster.Touching(strokes, cx * meters, cz * meters, meters);
            var key = TerrainRaster.Key(touching, look); terrainWanted[(cx, cz)] = key;
            if (terrainChunks.TryGetValue((cx, cz), out var have) && have.Key == key) continue;
            if (!terrainBaking.Add((cx, cz, key))) continue;
            var (x, z) = (cx, cz);
            _ = Task.Run(() => terrainReady.Enqueue((x, z, key, TerrainRaster.Render(touching, x * meters, z * meters, meters, TerrainPixels, id => textures.GetValueOrDefault(id)))));
        }
    }

    /// <summary>
    /// The ground under everything that stands. A stroke whose square is not baked yet shows as its colour for that moment.
    /// Rule brushes (pass, block, danger) show only in the editor, as a tint over the ground.
    /// </summary>
    private void DrawTerrain(bool editor)
    {
        if (drawList is null) return;
        UpdateTerrain();
        var meters = (float)TerrainRaster.ChunkMeters;
        foreach (var ((cx, cz), (_, texture)) in terrainChunks)
            batch!.Draw(texture, new XPoint(cx * meters, cz * meters), null, XColor.White, 0, XPoint.Zero, new XPoint(meters / TerrainPixels), SpriteEffects.None, 0);
        foreach (var stroke in drawList.TerrainStrokes)
        {
            var kind = TerrainMaterials.Find(stroke.Material)?.Kind;
            var waiting = terrainTextures is null && kind == "paint";
            if (waiting || (editor && kind == "mask"))
                DrawStroke(stroke.Points.Select(p => new XPoint((float)p.X, (float)p.Z)).ToList(), stroke.Radius, TerrainColor(stroke.Material) * (kind == "mask" ? .45f : 1f));
        }
    }

    private void ClearTerrain()
    {
        foreach (var (_, texture) in terrainChunks.Values) texture.Dispose();
        terrainChunks.Clear(); terrainBaking.Clear(); terrainWanted.Clear(); while (terrainReady.TryDequeue(out _)) { }
    }
}
