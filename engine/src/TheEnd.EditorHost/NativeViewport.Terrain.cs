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
/// Only the squares on screen are kept, at the detail the screen shows, and a rough picture of the whole map, so the cost does
/// not grow with the world. A square is baked again only when a stroke reaching it changes.
/// </summary>
public sealed partial class NativeViewport
{
    // A weak machine gets less of both: memory for squares out of sight, and workers, so the window and the game stay smooth.
    private static readonly long TerrainMemory = Math.Clamp(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 256, 24L << 20, 96L << 20);
    // Looking at the map everything goes into painting it, two cores stay for the window; a game being played keeps half of them.
    private int BakesAtOnce => play is null ? Math.Clamp(Environment.ProcessorCount - 2, 1, 8) : Math.Clamp(Environment.ProcessorCount / 2 - 1, 1, 6);
    private static readonly MapSquareStore squareStore = new(MapSquareStore.DefaultFolder, 1L << 30);
    private const string Bare = "|bare"; // the ground without its trees, shown while their pictures are read
    private string? mapLook; // the painting code and its pictures in one name; null: squares are not kept on disk
    private bool mapBroken; // a picture or a map could not be read: such squares are shown but never kept
    private readonly HashSet<string> mapsLoading = new(StringComparer.OrdinalIgnoreCase); private int coversLoading;
    private readonly HashSet<string> squaresAbsent = new(StringComparer.Ordinal); // not on disk, and must wait for the pictures of the trees
    [ThreadStatic] private static byte[]? bakeBuffer; // one megabyte a worker, reused, instead of one a square
    private readonly Dictionary<(double Detail, int X, int Z), long> terrainSeen = []; // when each square was last on screen
    private long terrainFrame;
    private HashSet<(double Detail, int X, int Z)> terrainShown = []; // squares drawn from their own picture in the last frame
    private long terrainBytes;
    private readonly Dictionary<(double Detail, int X, int Z), (string Key, Texture2D? Texture, int Bytes)> terrainChunks = []; // no texture: nothing is painted there
    private readonly Dictionary<(double Detail, int X, int Z), (string Key, List<TerrainStroke> Strokes)> terrainKeys = []; // what each square should show now
    private readonly HashSet<((double Detail, int X, int Z) Square, string Key)> terrainBaking = [];
    private readonly ConcurrentQueue<((double Detail, int X, int Z) Square, string Key, bool Alpha, List<byte[]>? Pictures, bool Absent)> terrainReady = new();
    private Dictionary<(string Material, double Detail), TerrainTile>? terrainTextures;
    private bool terrainDirty = true;
    private (string File, GroundMap? Map)? groundMap; // the drawn map of the land; the map is null while it loads
    private double terrainWhole = 1; // the detail at which the whole map is kept

    /// <summary>
    /// Loads the terrain pack's ground tiles from the library folder and makes every material's texture, off the window thread.
    /// Without the pack the materials use their painted fallback.
    /// </summary>
    public void SetTerrainLibrary(string libraryRoot) => _ = Task.Run(() =>
    {
        var broken = false; var look = LookOfMap(libraryRoot);
        Dispatcher.BeginInvoke(() => { mapLook = look; terrainDirty = true; renderDirty = true; }); // finished squares are shown while the pictures are still read
        _ = Task.Run(squareStore.Trim);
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
            catch (Exception error) when (error is IOException or NotSupportedException or ArgumentException or InvalidOperationException or IndexOutOfRangeException) { broken = true; }
        }
        Parallel.ForEach(TerrainMaterials.OwnTiles, own =>
        {
            var (id, file) = own;
            try
            {
                using var stream = File.OpenRead(file);
                var frame = new FormatConvertedBitmap(BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0], System.Windows.Media.PixelFormats.Bgra32, null, 0);
                var rgba = new byte[frame.PixelWidth * frame.PixelHeight * 4]; frame.CopyPixels(rgba, frame.PixelWidth * 4, 0);
                for (var i = 0; i < rgba.Length; i += 4) (rgba[i], rgba[i + 2]) = (rgba[i + 2], rgba[i]);
                lock (tiles) tiles[id] = new(frame.PixelWidth, rgba);
            }
            catch (Exception error) when (error is IOException or NotSupportedException or ArgumentException or InvalidOperationException or UnauthorizedAccessException) { broken = true; }
        });
        var textures = new ConcurrentDictionary<(string, double), TerrainTile>();
        Parallel.ForEach(TerrainMaterials.All, material =>
        {
            if (TerrainRaster.FullTexture(material, id => tiles.GetValueOrDefault(id)) is { } full)
                foreach (var detail in TerrainRaster.Details) textures[(material.Id, detail)] = TerrainRaster.AtDetail(material, full, detail);
        });
        Parallel.ForEach(MountainKit.Grounds, material =>
        {
            try
            {
                using var stream = File.OpenRead(Path.Combine(ComposerPackLibrary.BundledMountains, material.Tile + ".png"));
                var frame = new FormatConvertedBitmap(BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0], System.Windows.Media.PixelFormats.Bgra32, null, 0);
                var rgba = new byte[frame.PixelWidth * frame.PixelHeight * 4]; frame.CopyPixels(rgba, frame.PixelWidth * 4, 0);
                for (var i = 0; i < rgba.Length; i += 4) (rgba[i], rgba[i + 2]) = (rgba[i + 2], rgba[i]);
                var whole = new TerrainTile(frame.PixelWidth, rgba); if (TerrainMaterials.Variants(material.Tile!).Select(v => tiles.GetValueOrDefault(v)).OfType<TerrainTile>().Where(v => v.Size == whole.Size).ToArray() is { Length: > 0 } others) whole = whole with { Others = others };
                foreach (var detail in TerrainRaster.Details) textures[(material.Id, detail)] = TerrainRaster.AtDetail(material, whole, detail); // drawn without a seam already
            }
            catch (Exception error) when (error is IOException or NotSupportedException or ArgumentException or InvalidOperationException or UnauthorizedAccessException) { broken = true; }
        });
        // The ledge kit: its strips, decoded once.
        var ledgeSprites = new List<(string, string, string?, LedgeSprite)>();
        try
        {
            foreach (var (file, biome, part, height, pivot) in LedgeKit.Entries(LedgeKit.Bundled))
            {
                using var stream = File.OpenRead(file);
                var frame = new FormatConvertedBitmap(BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0], System.Windows.Media.PixelFormats.Bgra32, null, 0);
                var rgba = new byte[frame.PixelWidth * frame.PixelHeight * 4]; frame.CopyPixels(rgba, frame.PixelWidth * 4, 0);
                for (var i = 0; i < rgba.Length; i += 4) (rgba[i], rgba[i + 2]) = (rgba[i + 2], rgba[i]);
                ledgeSprites.Add((biome, part, height, new(frame.PixelWidth, frame.PixelHeight, rgba, pivot)));
            }
        }
        catch (Exception error) when (error is IOException or NotSupportedException or ArgumentException or InvalidOperationException or UnauthorizedAccessException or System.Text.Json.JsonException or KeyNotFoundException) { broken = true; }
        var ledgeKit = new LedgeArt(ledgeSprites);
        // The passage kit: the stones of its edges and the trodden ground.
        var passSprites = new List<(string, string, LedgeSprite)>();
        try
        {
            foreach (var (file, biome, part) in PassKit.Entries(PassKit.Bundled))
            {
                using var stream = File.OpenRead(file);
                var frame = new FormatConvertedBitmap(BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0], System.Windows.Media.PixelFormats.Bgra32, null, 0);
                var rgba = new byte[frame.PixelWidth * frame.PixelHeight * 4]; frame.CopyPixels(rgba, frame.PixelWidth * 4, 0);
                for (var i = 0; i < rgba.Length; i += 4) (rgba[i], rgba[i + 2]) = (rgba[i + 2], rgba[i]);
                passSprites.Add((biome, part, new(frame.PixelWidth, frame.PixelHeight, rgba, 0)));
            }
        }
        catch (Exception error) when (error is IOException or NotSupportedException or ArgumentException or InvalidOperationException or UnauthorizedAccessException or System.Text.Json.JsonException or KeyNotFoundException) { broken = true; }
        var passKit = new PassArt(passSprites);
        // Stairs and ramps.
        var climbSprites = new List<(string, LedgeSprite)>();
        try
        {
            foreach (var (file, key) in ClimbKit.Entries())
            {
                using var stream = File.OpenRead(file);
                var frame = new FormatConvertedBitmap(BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0], System.Windows.Media.PixelFormats.Bgra32, null, 0);
                var rgba = new byte[frame.PixelWidth * frame.PixelHeight * 4]; frame.CopyPixels(rgba, frame.PixelWidth * 4, 0);
                for (var i = 0; i < rgba.Length; i += 4) (rgba[i], rgba[i + 2]) = (rgba[i + 2], rgba[i]);
                climbSprites.Add((key, new(frame.PixelWidth, frame.PixelHeight, rgba, 0)));
            }
        }
        catch (Exception error) when (error is IOException or NotSupportedException or ArgumentException or InvalidOperationException or UnauthorizedAccessException or System.Text.Json.JsonException or KeyNotFoundException) { broken = true; }
        var climbKit = new ClimbArt(climbSprites, ledgeKit);
        Dispatcher.BeginInvoke(() => { terrainTextures = new(textures); ledgeArt = ledgeKit.Empty ? null : ledgeKit; passArt = passKit.Empty ? null : passKit; climbArt = climbKit.Empty ? null : climbKit; mapBroken |= broken; terrainDirty = true; renderDirty = true; });
    });
    /// <summary>One name for all that squares are painted with: the code, the ground, the walls, every tree and rock. Null when it cannot be told.</summary>
    private string? LookOfMap(string libraryRoot)
    {
        try
        {
            var files = TerrainMaterials.PackTiles(libraryRoot).Values.Select(t => t.File).Concat(TerrainMaterials.OwnTiles.Select(t => t.File)).ToList(); var notes = TerrainMaterials.PackTiles(libraryRoot).OrderBy(t => t.Key, StringComparer.Ordinal).Select(t => t.ToString()).ToList();
            foreach (var folder in new[] { ComposerPackLibrary.BundledMountains, LedgeKit.Bundled, PassKit.Bundled }) if (Directory.Exists(folder)) files.AddRange(Directory.EnumerateFiles(folder));
            foreach (var id in TerrainCovers.Rows.Values.SelectMany(rows => rows).SelectMany(row => row.Plants).Concat(PassKit.Plants).Select(p => p.LibraryId).Distinct().Order(StringComparer.Ordinal))
                try { var source = coverLibrary!.Find(id); files.Add(source.File); notes.Add($"{id}|{source.X},{source.Y},{source.Width},{source.Height}"); } catch (KeyNotFoundException) { notes.Add(id + "|none"); }
            return MapSquareStore.Look(files, notes, typeof(TerrainRaster).Assembly, typeof(NativeViewport).Assembly);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or NullReferenceException or System.Text.Json.JsonException) { return null; }
    }

    /// <summary>Takes finished pictures, then queues what is missing: first what the author looks at, then the rough whole map.</summary>
    private void UpdateTerrain(List<(double Detail, int X, int Z)> seen)
    {
        while (terrainReady.TryDequeue(out var ready))
        {
            terrainBaking.Remove((ready.Square, ready.Key));
            if (ready.Absent) squaresAbsent.Add(ready.Key);
            if (ready.Pictures is null || device is null || device.IsDisposed || !terrainKeys.TryGetValue(ready.Square, out var now) || (now.Key != ready.Key && now.Key + Bare != ready.Key)) continue;
            var texture = new Texture2D(device, TerrainRaster.ChunkPixels, TerrainRaster.ChunkPixels, ready.Pictures.Count > 1, ready.Alpha ? SurfaceFormat.Dxt5 : SurfaceFormat.Dxt1);
            for (var level = 0; level < ready.Pictures.Count; level++) texture.SetData(level, null, ready.Pictures[level], 0, ready.Pictures[level].Length);
            Keep(ready.Square, ready.Key, texture, ready.Pictures.Sum(p => p.Length));
        }
        if (drawList is null || (terrainTextures is null && mapLook is null)) return;
        var textures = terrainTextures;
        LoadMap(drawList.GroundMapUri, () => groundMap, map => groundMap = map); LoadMap(drawList.CoverMapUri, () => coverMap, map => coverMap = map); LoadHeight(drawList.HeightMapUri);
        if (mapsLoading.Count > 0) return; // painted once, when all of the land is there
        // The height brushes are strokes too: the relief is made again when they or the height map change.
        if (!ReferenceEquals(reliefOf.Strokes, drawList.TerrainStrokes) || !ReferenceEquals(reliefOf.Map, heightMap?.Map)) { reliefOf = (drawList.TerrainStrokes, heightMap?.Map); relief = new(heightMap?.Map, drawList.TerrainStrokes, drawList.Width, drawList.Depth); }
        if (terrainDirty) { terrainDirty = false; terrainKeys.Clear(); terrainWhole = TerrainRaster.WholeMapDetail(drawList.Width, drawList.Depth); coversStale = true; }
        var ground = drawList.Ground is { } groundId ? TerrainMaterials.Find(groundId) : null; var land = groundMap?.Map?.Over(drawList.Width, drawList.Depth);
        var under = (land is null ? drawList.Ground : $"{drawList.Ground}|{drawList.GroundMapUri}|{drawList.Width}|{drawList.Depth}") + (drawList.HeightMapUri is { } high ? "|" + high : "");
        if (coversStale) { coversStale = false; RefreshCovers(land, ground); }
        // Ledges where the land climbs steeply: made again when the relief or the ground under them changes.
        if (!ReferenceEquals(ledgesOf.Relief, relief) || !ReferenceEquals(ledgesOf.Covers, covers))
        {
            ledgesOf = (relief, covers); var coverNow = covers; var flat = land; var one = ground;
            ledges = relief is { Flat: false } lay0 ? new(lay0, coverNow is not null ? coverNow.GroundAt : (x, z) => flat?.At(x, z) ?? one, drawList.Width, drawList.Depth) : null;
        }
        var walls = ledges; var wallArt = ledgeArt; var ways = covers is { HasPasses: true } ? covers : null; var wayArt = passArt; var stairArt = climbArt;
        if (!ReferenceEquals(mistOf, drawList.TerrainStrokes)) { mistOf = drawList.TerrainStrokes; mist = new(drawList.TerrainStrokes); }
        var fog = mist is { Empty: false } ? mist : null;
        var field = covers is { Empty: false } ? covers : null;
        // The rough ground under the view first: until the fine squares come there is something to show, never a hole.
        var rough = TerrainRaster.ChunkMeters(terrainWhole);
        foreach (var square in seen.Select(s => { var m = TerrainRaster.ChunkMeters(s.Detail); return (terrainWhole, (int)Math.Floor((s.X + .5) * m / rough), (int)Math.Floor((s.Z + .5) * m / rough)); }).Distinct()) Bake(square);
        foreach (var square in seen) Bake(square);
        var small = play is null ? [] : miniSquares; foreach (var square in small) Bake(square);
        var whole = Squares(terrainWhole, 0, 0, drawList.Width, drawList.Depth);
        foreach (var square in whole) Bake(square);
        // With nothing else to do, the editor paints one step further out around the view: the next turn of the wheel finds it ready.
        var ahead = new List<(double Detail, int X, int Z)>();
        if (play is null && terrainBaking.Count == 0 && seen.Count > 0 && seen[0].Detail / 2 > terrainWhole)
        {
            var meters = TerrainRaster.ChunkMeters(seen[0].Detail); double x0 = seen.Min(s => s.X) * meters, z0 = seen.Min(s => s.Z) * meters, x1 = (seen.Max(s => s.X) + 1) * meters, z1 = (seen.Max(s => s.Z) + 1) * meters, w = (x1 - x0) / 2, d = (z1 - z0) / 2;
            ahead = Squares(seen[0].Detail / 2, Math.Max(0, x0 - w), Math.Max(0, z0 - d), Math.Min(drawList.Width, x1 + w), Math.Min(drawList.Depth, z1 + d));
            foreach (var square in ahead) Bake(square);
        }
        // Over the limit, the squares not looked at for the longest go first. What is on screen and the rough whole map always stay.
        terrainFrame++; foreach (var square in seen) terrainSeen[square] = terrainFrame; foreach (var square in whole.Concat(ahead).Concat(small)) terrainSeen[square] = terrainFrame;
        if (terrainBytes > TerrainMemory || terrainKeys.Count > 4096)
            foreach (var gone in terrainKeys.Keys.Union(terrainChunks.Keys).Where(k => terrainSeen.GetValueOrDefault(k) != terrainFrame).OrderBy(k => terrainSeen.GetValueOrDefault(k)).ToList())
            {
                if (terrainChunks.Remove(gone, out var old)) { old.Texture?.Dispose(); terrainBytes -= old.Bytes; }
                terrainKeys.Remove(gone); terrainSeen.Remove(gone);
                if (terrainBytes <= TerrainMemory * 3 / 4 && terrainKeys.Count <= 3072) break;
            }

        void Keep((double Detail, int X, int Z) square, string key, Texture2D? texture, int bytes)
        {
            if (terrainChunks.Remove(square, out var old)) { old.Texture?.Dispose(); terrainBytes -= old.Bytes; }
            terrainChunks[square] = (key, texture, bytes); terrainBytes += bytes;
        }
        void Bake((double Detail, int X, int Z) square)
        {
            var meters = TerrainRaster.ChunkMeters(square.Detail); double left = square.X * meters, top = square.Z * meters;
            if (!terrainKeys.TryGetValue(square, out var want))
            {
                var touching = TerrainRaster.Touching(drawList!.TerrainStrokes, left, top, meters);
                var key = $"{square.Detail}|{square.X}|{square.Z}|{drawList.Width}|{drawList.Depth}|" + TerrainRaster.Key(touching, null, under);
                // A tree reaches over the edge of its square: what is painted or built beside it matters too.
                if (field is not null && square.Detail <= CoverRaster.Finest)
                {
                    var more = CoverRaster.Reach(square.Detail, field);
                    key += TerrainRaster.Key(TerrainRaster.Touching(drawList!.TerrainStrokes, left - more, top - more, meters + more * 2), field.ClearingsKey(left - more, top - more, left + meters + more, top + meters + more), drawList.CoverMapUri);
                }
                else if (field is not null) key += drawList!.CoverMapUri; // only the stone of the mountains is in the ground here
                // The stone and the rocks of a brushed ridge lie far beside its thin stroke.
                if (field is not null) { var beside = square.Detail <= CoverRaster.Finest ? CoverRaster.Reach(square.Detail, field) : 4; key += "|ridges" + field.RidgesKey(left - beside, top - beside, left + meters + beside, top + meters + beside); }
                // A wall hangs below its edge: a height stroke above the square may put one into it.
                if (walls is not null && square.Detail >= LedgeRaster.FromDetail)
                    key += "|ledges" + TerrainRaster.Key(TerrainRaster.Touching(drawList!.TerrainStrokes, left - 12, top - LedgeRaster.Below - 12, meters + LedgeRaster.Below + 24), null);
                // Stairs and ramps reach farther to the side than any wall.
                if (walls is { Climbs.Count: > 0 } && square.Detail >= LedgeRaster.FromDetail && walls.Climbs.Where(c => c.Touches(left, top, left + meters, top + meters)).Select(c => c.Stroke).ToList() is { Count: > 0 } stairs)
                    key += "|climbs" + TerrainRaster.Key(stairs, null) + TerrainRaster.Key(TerrainRaster.Touching(drawList!.TerrainStrokes, left - 20, top - 10, meters + 40), null);
                // The stones along a passage lie beside its stroke, and depend on the rock and the cliffs just behind them.
                if (ways is not null && square.Detail >= PassRaster.FromDetail) key += "|pass" + TerrainRaster.Key(TerrainRaster.Touching(drawList!.TerrainStrokes, left - 6, top - 6, meters + 12), null) + field?.RidgesKey(left - 6, top - 6, left + meters + 6, top + meters + 6);
                terrainKeys[square] = want = (key, touching);
            }
            if (terrainChunks.TryGetValue(square, out var have) && have.Key == want.Key) return;
            if (ground is null && land is null && field is null && !want.Strokes.Any(s => TerrainMaterials.Find(s.Material)?.Kind == "paint")) { Keep(square, want.Key, null, 0); return; }
            // The rest waits: every finished picture asks for a new frame, and the frame queues the next ones.
            // Trees are still being read: such a square may come from disk, but is not painted without them.
            var waits = textures is null || (coversLoading > 0 && field is not null && square.Detail <= CoverRaster.Finest); var bare = waits && squaresAbsent.Contains(want.Key);
            if (bare && (textures is null || terrainChunks.ContainsKey(square))) return; // the ground alone stands in until then, never a hole
            var wanted = bare ? want.Key + Bare : want.Key;
            if (terrainBaking.Count >= BakesAtOnce || !terrainBaking.Add((square, wanted))) return;
            var brushes = textures ?? []; var pictureOf = coverPictures; var lay = relief;
            var name = !bare && mapLook is { } look ? MapSquareStore.NameOf(look + "|" + want.Key) : null; var keep = !mapBroken;
            var smaller = square.Detail == terrainWhole; // the whole map is also drawn shrunk: smaller copies, so it does not sparkle
            _ = Task.Run(() =>
            {
                List<byte[]>? pictures = null; bool alpha = false, absent = false; var thread = Thread.CurrentThread; var usual = thread.Priority;
                try
                {
                    thread.Priority = ThreadPriority.BelowNormal; // drawing and the game come first
                    if (name is not null && squareStore.Read(name) is { } kept) { (alpha, pictures) = kept; return; }
                    if (waits && !bare) { absent = true; return; }
                    var picture = TerrainRaster.Render(want.Strokes, left, top, meters, TerrainRaster.ChunkPixels, id => brushes.GetValueOrDefault((id, square.Detail)), ground, bakeBuffer ??= new byte[TerrainRaster.ChunkPixels * TerrainRaster.ChunkPixels * 4], land, lay);
                    if (field is not null) MountainKit.DrawGround(picture, left, top, meters, TerrainRaster.ChunkPixels, field, id => brushes.GetValueOrDefault((id, square.Detail)));
                    if (walls is not null && wallArt is not null) LedgeRaster.Draw(picture, left, top, meters, TerrainRaster.ChunkPixels, walls, wallArt);
                    if (ways is not null && wayArt is not null) PassRaster.Draw(picture, left, top, meters, TerrainRaster.ChunkPixels, ways, lay, wayArt);
                    if (walls is not null && stairArt is not null) ClimbRaster.Draw(picture, left, top, meters, TerrainRaster.ChunkPixels, walls, stairArt, id => brushes.GetValueOrDefault((id, TerrainRaster.Details[0])));
                    if (field is not null && !bare && square.Detail <= CoverRaster.Finest)
                        CoverRaster.Draw(picture, left, top, meters, TerrainRaster.ChunkPixels, field, id => pictureOf.GetValueOrDefault(id));
                    fog?.Draw(picture, left, top, meters, TerrainRaster.ChunkPixels);
                    alpha = !TextureBlocks.Opaque(picture); var packed = new List<byte[]> { TextureBlocks.Pack(picture, TerrainRaster.ChunkPixels, alpha) };
                    if (smaller) for (var size = TerrainRaster.ChunkPixels; size > 1; size /= 2) { picture = TerrainRaster.Half(picture, size); packed.Add(TextureBlocks.Pack(picture, size / 2, alpha)); }
                    pictures = packed; if (name is not null && keep) squareStore.Write(name, alpha, packed);
                }
                finally { thread.Priority = usual; terrainReady.Enqueue((square, wanted, alpha, pictures, absent)); }
            });
        }
    }

    private bool coversStale;
    /// <summary>What a click of the stairs brush does here.</summary>
    internal (TerrainStroke? Put, string? Remove, string Say) ClickClimb(string spaceId, string id, string material, double x, double z) => ClimbKit.Click(ledges, spaceId, id, material, x, z);
    private ClimbArt? climbArt; private PassArt? passArt; private MistField? mist; private object? mistOf;
    private LedgeField? ledges; private LedgeArt? ledgeArt; private (Relief? Relief, CoverField? Covers) ledgesOf;
    private (string File, HeightMap? Map)? heightMap; private Relief? relief; private (object? Strokes, HeightMap? Map) reliefOf;
    /// <summary>Keeps the height map in step with the draw list, reading it off the window thread.</summary>
    private void LoadHeight(string? uri)
    {
        if (uri is null) { heightMap = null; return; }
        var file = Path.Combine(projectDirectory!, uri); if (heightMap?.File == file) return;
        heightMap = (file, null); mapsLoading.Add(file);
        _ = Task.Run(() =>
        {
            HeightMap? loaded = null;
            try { loaded = HeightMap.Load(file); } catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException) { }
            Dispatcher.BeginInvoke(() => { mapsLoading.Remove(file); mapBroken |= loaded is null; terrainDirty = true; renderDirty = true; if (loaded is not null && heightMap?.File == file) heightMap = (file, loaded); });
        });
    }
    /// <summary>Keeps one drawn map (of the land, of the forests) in step with the draw list, reading it off the window thread.</summary>
    private void LoadMap(string? uri, Func<(string File, GroundMap? Map)?> now, Action<(string File, GroundMap? Map)?> set)
    {
        if (uri is null) { set(null); return; }
        var file = Path.Combine(projectDirectory!, uri); if (now()?.File == file) return;
        set((file, null)); mapsLoading.Add(file);
        _ = Task.Run(() =>
        {
            GroundMap? loaded = null;
            try { loaded = GroundMap.Load(file); } catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException) { }
            Dispatcher.BeginInvoke(() => { mapsLoading.Remove(file); mapBroken |= loaded is null; terrainDirty = true; renderDirty = true; if (loaded is not null && now()?.File == file) set((file, loaded)); });
        });
    }

    /// <summary>The squares of one detail that a rectangle of the map touches.</summary>
    private static List<(double Detail, int X, int Z)> Squares(double detail, double x0, double z0, double x1, double z1)
    {
        var meters = TerrainRaster.ChunkMeters(detail); var found = new List<(double, int, int)>();
        for (var z = (int)Math.Floor(z0 / meters); z * meters < z1; z++) for (var x = (int)Math.Floor(x0 / meters); x * meters < x1; x++) found.Add((detail, x, z));
        return found;
    }

    /// <summary>
    /// The ground under everything that stands. Where the square for this zoom is not ready or is older than the last stroke, the
    /// nearest rougher picture that is up to date shows instead, so erased ground never comes back.
    /// Rule brushes (pass, block, danger) show only in the editor, as a tint over the ground.
    /// </summary>
    private void DrawTerrain(bool editor, Microsoft.Xna.Framework.Matrix camera, int width, int height)
    {
        if (drawList is null) return;
        var whole = TerrainRaster.WholeMapDetail(drawList.Width, drawList.Depth); var detail = Math.Max(whole, TerrainRaster.DetailFor(camera.M11));
        double left = -camera.M41 / camera.M11, top = -camera.M42 / camera.M22, right = left + width / camera.M11, bottom = top + height / camera.M22;
        var seen = Squares(detail, Math.Max(0, left), Math.Max(0, top), Math.Min(drawList.Width, right), Math.Min(drawList.Depth, bottom));
        UpdateTerrain(seen);
        var meters = TerrainRaster.ChunkMeters(detail);
        var shown = new HashSet<(double, int, int)>(); terrainWaits = false;
        foreach (var square in seen)
        {
            var found = false;
            // A square already on screen keeps its picture for the moment the new one takes: no flash of rough ground after a stroke.
            var steady = terrainShown.Contains(square) && terrainChunks.ContainsKey(square);
            if (steady || (terrainChunks.TryGetValue(square, out var own) && terrainKeys.TryGetValue(square, out var due) && due.Key == own.Key)) shown.Add(square);
            for (var pass = 0; pass < 2 && !found; pass++) // up to date first; an old picture only when there is no other
                for (var (from, x, z, per) = (detail, square.X, square.Z, 1); from >= whole; from /= 2, x >>= 1, z >>= 1, per *= 2)
                {
                    if (per > TerrainRaster.ChunkPixels) break;
                    if (!terrainChunks.TryGetValue((from, x, z), out var have) || (pass == 0 && !(steady && per == 1) && (!terrainKeys.TryGetValue((from, x, z), out var want) || want.Key != have.Key))) continue;
                    found = true; if (have.Texture is null) break;
                    var part = TerrainRaster.ChunkPixels / per;
                    // The edge of the map cuts the ground: strokes may reach past it.
                    double x0 = square.X * meters, z0 = square.Z * meters, w = Math.Min(meters, drawList.Width - x0), d = Math.Min(meters, drawList.Depth - z0); var scale = meters / part;
                    batch!.Draw(have.Texture, new XPoint((float)x0, (float)z0), new((square.X - x * per) * part, (square.Z - z * per) * part, Math.Max(1, (int)Math.Round(w / scale)), Math.Max(1, (int)Math.Round(d / scale))),
                        XColor.White, 0, XPoint.Zero, new XPoint((float)scale), SpriteEffects.None, 0);
                    break;
                }
            if (!shown.Contains(square)) DrawFiner(square, meters);
        }
        terrainShown = shown;
        foreach (var stroke in drawList.TerrainStrokes)
        {
            var kind = TerrainMaterials.Find(stroke.Material)?.Kind;
            if (terrainTextures is not null || kind != "paint") continue;
            if (!stroke.Points.Any(p => p.X + stroke.Radius + 100 > left && p.X - stroke.Radius - 100 < right && p.Z + stroke.Radius + 100 > top && p.Z - stroke.Radius - 100 < bottom)) continue;
            DrawStroke(stroke.Points.Select(p => new XPoint((float)p.X, (float)p.Z)).ToList(), stroke.Radius, TerrainColor(stroke.Material));
        }
        if (!editor) return;
        // Rules are shown only where they still hold: not where they were erased or painted over.
        if (!ReferenceEquals(masksOf, drawList.TerrainStrokes)) { masksOf = drawList.TerrainStrokes; masks = TerrainMasks.Shown(drawList.TerrainStrokes); }
        foreach (var m in masks)
            if (m.X < right && m.X + m.Width > left && m.Z < bottom && m.Z + m.Depth > top) batch!.Draw(whitePixel!, new XPoint((float)m.X, (float)m.Z), null, TerrainColor(m.Material) * .45f, 0, XPoint.Zero, new XPoint((float)m.Width, (float)m.Depth), SpriteEffects.None, 0);
    }
    private object? masksOf; private List<TerrainMasks.Piece> masks = [];

    private bool terrainWaits; // squares of this zoom are still being painted, and finer ones stand in for them
    /// <summary>After zooming out, the finer pictures just on screen stand in for a square until its own is ready: the view never goes blurred.</summary>
    private void DrawFiner((double Detail, int X, int Z) square, double meters)
    {
        for (var per = 4; per >= 2; per /= 2) // the nearest zoom last, on top
            for (var z = 0; z < per; z++) for (var x = 0; x < per; x++)
            {
                // Farther out there would be too many trees to draw one by one, so finer ground without them does not help.
                if (square.Detail < CoverRaster.Finest && square.Detail * per > CoverRaster.Finest && covers is { Empty: false }) continue;
                var child = (square.Detail * per, square.X * per + x, square.Z * per + z);
                if (!terrainChunks.TryGetValue(child, out var have) || have.Texture is null || !terrainKeys.TryGetValue(child, out var want) || want.Key != have.Key) continue;
                double side = meters / per, x0 = child.Item2 * side, z0 = child.Item3 * side, w = Math.Min(side, drawList!.Width - x0), d = Math.Min(side, drawList.Depth - z0); if (w <= 0 || d <= 0) continue;
                terrainWaits = true; var scale = side / TerrainRaster.ChunkPixels;
                batch!.Draw(have.Texture, new XPoint((float)x0, (float)z0), new(0, 0, Math.Max(1, (int)Math.Round(w / scale)), Math.Max(1, (int)Math.Round(d / scale))), XColor.White, 0, XPoint.Zero, new XPoint((float)scale), SpriteEffects.None, 0);
            }
    }

    /// <summary>The ground in the corner map: the rough whole map, drawn small.</summary>
    private void DrawTerrainSmall(float left, float top, float scale)
    {
        var meters = TerrainRaster.ChunkMeters(terrainWhole);
        foreach (var (_, x, z) in Squares(terrainWhole, 0, 0, drawList!.Width, drawList.Depth))
        {
            if (!terrainChunks.TryGetValue((terrainWhole, x, z), out var have) || have.Texture is null) continue;
            var pixel = meters / TerrainRaster.ChunkPixels;
            int w = (int)Math.Round(Math.Min(meters, drawList.Width - x * meters) / pixel), d = (int)Math.Round(Math.Min(meters, drawList.Depth - z * meters) / pixel);
            batch!.Draw(have.Texture, new XPoint(left + (float)(x * meters) * scale, top + (float)(z * meters) * scale), new(0, 0, Math.Max(1, w), Math.Max(1, d)), XColor.White, 0, XPoint.Zero, new XPoint((float)(pixel * scale)), SpriteEffects.None, 0);
        }
    }

    private void ClearTerrain()
    {
        foreach (var (_, texture, _) in terrainChunks.Values) texture?.Dispose();
        terrainChunks.Clear(); terrainSeen.Clear(); terrainShown.Clear(); terrainBytes = 0; terrainKeys.Clear(); terrainDirty = true;
    }
}
