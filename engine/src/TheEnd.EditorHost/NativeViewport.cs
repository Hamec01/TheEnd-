using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace TheEnd.EditorHost;

public sealed record ViewportMetrics(string Renderer, string Adapter, long Frames, int Sprites, long DrawCalls, double CpuP95Ms, double Width, double Height, double DpiScale, string? Error, double CpuP50Ms = 0, double CpuP99Ms = 0);

/// <summary>Native Direct3D surface. No gameplay calculations or frame-image transport.</summary>
public sealed partial class NativeViewport(string webRoot, string? reportPath, SpriteStills stills) : HwndHost
{
    // Textures decode on worker threads through the disk still cache; the render loop never waits for a PNG.
    private readonly Dictionary<string, string> loadingTextures = [];
    private readonly HashSet<string> failedTextures = [];
    public int PendingTextures => loadingTextures.Count;
    private IntPtr child;
    private GraphicsDevice? device;
    private SpriteBatch? batch;
    private Texture2D? whitePixel;
    private Texture2D? circle;
    private const int CircleSize = 256;
    private readonly Dictionary<string, Texture2D> textures = [];
    private readonly Dictionary<string, string> textureSignatures = [];
    private readonly Dictionary<(string TextureId, int X, int Y, int Width, int Height, float PivotX, float PivotY), AtlasFrame> croppedFrames = [];
    private readonly HashSet<string> oversizedTextures = [];
    private readonly HashSet<string> stillTextures = [];
    private readonly HashSet<string> warmedTextures = [];
    private readonly Dictionary<string, string> pendingPreloads = [];
    private readonly SemaphoreSlim preloadGate = new(1, 1);
    private DrawList? drawList;
    // Bottom to top: the reference image, painted terrain, ground tiles, then everything that stands on them sorted by depth.
    private List<DrawSprite> belowTerrain = [], ground = [];
    private Dictionary<string, DrawTexture> textureSpecs = [];
    private Dictionary<string, string> actorTextureOf = [];
    private Dictionary<string, DrawSprite> definitionSprite = [];
    private string? projectDirectory;
    private readonly List<double> samples = [];
    private long frames;
    private double zoom = 1;
    private XPoint pan;
    private XPoint? drag;
    private List<XPoint>? terrainDrag;
    private ObjectTransform? objectTransform;
    private SelectionModel selection = new();
    /// <summary>The session's selection. The map keeps no copy, so it cannot disagree with the panels.</summary>
    public SelectionModel Selection
    {
        get => selection;
        set { selection.Changed -= SelectionMoved; selection = value; selection.Changed += SelectionMoved; renderDirty = true; }
    }
    private void SelectionMoved() => renderDirty = true;
    private string? selectedObjectId => selection.Primary;
    private Dictionary<string, DrawSprite> spriteById = new(StringComparer.Ordinal);
    /// <summary>The objects that are selected together with this one. Set by the shell; a click takes the whole group.</summary>
    public Func<string, IReadOnlyList<string>>? GroupOf { get; set; }
    public Func<IEnumerable<string>, IReadOnlyList<string>>? GroupsOf { get; set; }
    private IReadOnlyList<string> Together(string id) => GroupOf?.Invoke(id) ?? [id];
    private HashSet<string> hiddenInEditor = new(StringComparer.Ordinal);
    private XPoint? marqueeStart, marqueeEnd;
    private DrawSprite? marqueeClick; // Pressed on a ground tile: without a drag this click selects the tile.
    private string? collapseTo; // Pressed on one object of a set: without a drag this click leaves only it.
    private const long MkControl = 0x0008;
    /// <summary>Diagnostics: a key press without the desktop's keyboard state.</summary>
    public void PressKey(int key, bool ctrl, bool shift) => KeyPressed?.Invoke(key, ctrl, shift);
    /// <summary>Diagnostics: Alt for the brush, since mouse messages do not carry it.</summary>
    public bool AltHeldForChecks { get; set; }
    private string activeTool = "select";
    private string terrainMaterial = "grass";
    private double terrainRadius = 2;
    private double objectSnap;
    private double rotationSnap;
    private bool renderDirty = true;
    private ViewportMetrics metrics = new("MonoGame / Direct3D 11", "not-initialized", 0, 0, 0, 0, 0, 0, 1, null);
    public ViewportMetrics Metrics => Volatile.Read(ref metrics);
    public long Revision => drawList?.Revision ?? -1;
    private TaskCompletionSource<byte[]>? screenshotRequest;
    /// <summary>Diagnostics: PNG of the next rendered frame (used to verify Play rendering without a human at the screen).</summary>
    public Task<byte[]> CaptureAsync() { screenshotRequest = new(TaskCreationOptions.RunContinuationsAsynchronously); renderDirty = true; return screenshotRequest.Task; }
    public event Action<XPoint>? Picked;
    public event Action? PlacementCancelled;
    public event Action<string, string?>? SpritePreloadFinished;
    public event Action<IReadOnlyList<XPoint>, string, double>? StrokeCommitted;
    /// <summary>A finished gesture on the set: the change, the object under the handle, its exact size.</summary>
    public event Action<GroupChange, string, double, double>? SelectionTransformed;
    public void SetTool(string tool, string material, double radius, double snap, double angleSnap)
    {
        if (tool is not ("select" or "terrain" or "place")) throw new InvalidDataException("Неизвестный инструмент карты.");
        if (TheEnd.Runtime.Library.TerrainMaterials.Find(material) is null || !double.IsFinite(radius) || radius is < .1 or > 1000) throw new InvalidDataException("Некорректные параметры кисти.");
        if (!double.IsFinite(snap) || snap is < 0 or > 1000) throw new InvalidDataException("Некорректный шаг привязки.");
        if (!double.IsFinite(angleSnap) || angleSnap is < 0 or > 180) throw new InvalidDataException("Некорректный шаг поворота.");
        activeTool = tool; terrainMaterial = material; terrainRadius = radius; terrainDrag = null; objectTransform = null; renderDirty = true;
    }
    private readonly Dictionary<string, double> restingOn = new(StringComparer.Ordinal); private readonly Dictionary<string, string> restingBy = new(StringComparer.Ordinal);
    private volatile int forcedFrames;
    /// <summary>Diagnostics: the map draws only on change, so measurements ask for frames.</summary>
    public void RequestFrames(int frames) => forcedFrames = Math.Clamp(frames, 0, 5000);
    public void ResetCamera() { if (openRegion is not null && editRoom is null) { FrameRegion(); return; } zoom = 1; pan = XPoint.Zero; renderDirty = true; }
    /// <summary>Frames the placed objects (a big empty world must not shrink them to a dot).</summary>
    public void FrameContent()
    {
        if (editRoom is not null || openRegion is not null) { ResetCamera(); return; }
        var sprites = drawList is null ? null : ShownSprites.Where(s => s.Id != "reference").ToList();
        if (sprites is not { Count: > 0 } || child == IntPtr.Zero || !GetClientRect(child, out var rect) || rect.Right < 2 || rect.Bottom < 2) { pendingFrame = sprites is { Count: > 0 }; ResetCamera(); return; }
        pendingFrame = false;
        double minX = sprites.Min(s => s.X - s.Width), maxX = sprites.Max(s => s.X + s.Width), minZ = sprites.Min(s => s.Z - s.Height), maxZ = sprites.Max(s => s.Z + s.Height);
        var fit = Fit(rect.Right, rect.Bottom);
        zoom = Math.Clamp(Math.Min(rect.Right / Math.Max(4, maxX - minX), rect.Bottom / Math.Max(4, maxZ - minZ)) * .9 / fit, .1, 4096);
        var scale = fit * zoom;
        var (baseX, baseY) = Origin(rect.Right, rect.Bottom, scale);
        pan = new((float)(rect.Right * .5 - baseX - (minX + maxX) / 2 * scale), (float)(rect.Bottom * .5 - baseY - (minZ + maxZ) / 2 * scale));
        renderDirty = true;
    }
    private bool pendingFrame;
    private bool showMinimap = true;
    public bool ShowMinimap { get => showMinimap; set { showMinimap = value; renderDirty = true; } }
    private const int MinimapSize = 180, MinimapMargin = 10;
    /// <summary>The corner of the map that shows the whole world: (left, top, pixels per metre). Only for finding one's way: it is not the game's map of the world.</summary>
    private (float Left, float Top, float Scale, float Width, float Height) MinimapBox(int width, int height)
    {
        var scale = (float)(MinimapSize / Math.Max(drawList!.Width, drawList.Depth));
        var (w, h) = ((float)drawList.Width * scale, (float)drawList.Depth * scale);
        return (width - w - MinimapMargin, height - h - MinimapMargin, scale, w, h);
    }
    private void DrawMinimap(int width, int height)
    {
        if (!showMinimap || editRoom is not null || drawList is null || width < MinimapSize * 2 || height < MinimapSize * 2) return;
        var (left, top, scale, w, h) = MinimapBox(width, height);
        batch!.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied);
        batch.Draw(whitePixel!, new XPoint(left - 1, top - 1), null, new XColor(0, 0, 0, 200), 0, XPoint.Zero, new XPoint(w + 2, h + 2), SpriteEffects.None, 0);
        batch.Draw(whitePixel!, new XPoint(left, top), null, new XColor(47, 66, 59, 235), 0, XPoint.Zero, new XPoint(w, h), SpriteEffects.None, 0);
        DrawTerrainSmall(left, top, scale);
        foreach (var sprite in ShownSprites)
        {
            if (sprite.Id == "reference" || hiddenInEditor.Contains(sprite.Id)) continue;
            var color = GroupEdits.IsGround(sprite) ? new XColor(120, 110, 90, 140) : selection.Contains(sprite.Id) ? new XColor(96, 165, 250) : sprite.Kind == "npc" ? new XColor(103, 232, 148) : sprite.Kind == "spawn" ? new XColor(251, 191, 36) : new XColor(225, 225, 225);
            batch.Draw(whitePixel!, new XPoint(left + (float)sprite.X * scale - 1, top + (float)sprite.Z * scale - 1), null, color, 0, XPoint.Zero, new XPoint(2), SpriteEffects.None, 0);
        }
        // What the map shows now.
        var inverse = Matrix.Invert(Camera(width, height)); var a = XPoint.Transform(XPoint.Zero, inverse); var b = XPoint.Transform(new XPoint(width, height), inverse);
        var box = new[] { new XPoint(left + Math.Clamp(a.X * scale, 0, w), top + Math.Clamp(a.Y * scale, 0, h)), new XPoint(left + Math.Clamp(b.X * scale, 0, w), top + Math.Clamp(a.Y * scale, 0, h)),
            new XPoint(left + Math.Clamp(b.X * scale, 0, w), top + Math.Clamp(b.Y * scale, 0, h)), new XPoint(left + Math.Clamp(a.X * scale, 0, w), top + Math.Clamp(b.Y * scale, 0, h)) };
        for (var i = 0; i < 4; i++) DrawLine(box[i], box[(i + 1) % 4], 1, new XColor(255, 255, 255, 230));
        batch.End();
    }
    /// <summary>A click in the corner moves the camera there. It selects nothing and changes nothing in the project.</summary>
    private bool MinimapClick(IntPtr hwnd, XPoint point)
    {
        if (!showMinimap || editRoom is not null || drawList is null || !GetClientRect(hwnd, out var rect) || rect.Right < MinimapSize * 2 || rect.Bottom < MinimapSize * 2) return false;
        var (left, top, scale, w, h) = MinimapBox(rect.Right, rect.Bottom);
        if (point.X < left || point.Y < top || point.X > left + w || point.Y > top + h) return false;
        SetFocus(hwnd);
        var fit = Math.Min(rect.Right / drawList.Width, rect.Bottom / drawList.Depth) * .94; var view = fit * zoom;
        var baseX = (rect.Right - drawList.Width * view) * .5; var baseY = (rect.Bottom - drawList.Depth * view) * .5;
        pan = new((float)(rect.Right * .5 - baseX - (point.X - left) / scale * view), (float)(rect.Bottom * .5 - baseY - (point.Y - top) / scale * view));
        renderDirty = true;
        return true;
    }
    public void FocusObject(string id)
    {
        if (drawList?.Sprites.SingleOrDefault(sprite => sprite.Id == id) is not { } sprite || child == IntPtr.Zero || !GetClientRect(child, out var rect) || rect.Right < 2 || rect.Bottom < 2) return;
        var fit = Fit(rect.Right, rect.Bottom);
        var size = Math.Max(.01, Math.Max(sprite.Width, sprite.Height));
        zoom = Math.Clamp(180 / (fit * size), .1, 4096);
        var scale = fit * zoom;
        var (baseX, baseY) = Origin(rect.Right, rect.Bottom, scale);
        pan = new((float)(rect.Right * .5 - baseX - sprite.X * scale), (float)(rect.Bottom * .5 - baseY - sprite.Z * scale));
        renderDirty = true;
    }
    public void SetDrawList(DrawList list, string directory, HashSet<string>? hidden = null)
    {
        hiddenInEditor = hidden ?? new(StringComparer.Ordinal);
        var projectChanged = drawList?.ProjectId != list.ProjectId || !string.Equals(projectDirectory, directory, StringComparison.OrdinalIgnoreCase);
        if (projectChanged) { ClearTextureCache(); }
        projectDirectory = directory;
        var incoming = list.Textures.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var id in textureSignatures.Keys.Concat(textures.Keys).Distinct(StringComparer.Ordinal).Where(id => !incoming.Contains(id) && !warmedTextures.Contains(id)).ToList())
        { InvalidateTexture(id); textureSignatures.Remove(id); }
        foreach (var spec in list.Textures)
        {
            var signature = TextureSignature(spec);
            if (textureSignatures.TryGetValue(spec.Id, out var previous) && previous != signature) InvalidateTexture(spec.Id);
            textureSignatures[spec.Id] = signature;
        }
        drawList = list; renderDirty = true; terrainDirty = true; shownSprites = null;
        spriteById = list.Sprites.ToDictionary(s => s.Id, StringComparer.Ordinal);
        textureSpecs = list.Textures.ToDictionary(t => t.Id, StringComparer.Ordinal);
        // An actor without its own placement (the hero) looks like the first object that names its definition: found once, not per frame.
        definitionSprite = [];
        foreach (var placement in list.Placements)
            if (placement.Components.Links?.DefinitionId is { } definition && !definitionSprite.ContainsKey(definition) && spriteById.TryGetValue(placement.Id, out var linked)) definitionSprite[definition] = linked;
        actorTextureOf = list.ActorTextures.GroupBy(t => t.CharacterId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().TextureId, StringComparer.Ordinal);
        // What the author raised a layer up lies on the thing under it: a candle on a table is drawn right after the table, behind whoever stands before it.
        restingOn.Clear(); restingBy.Clear();
        foreach (var top in list.Sprites.Where(s => s.Layer > 0))
            if (list.Sprites.Where(s => s.Layer == 0 && s.Kind is not ("npc" or "spawn") && Math.Abs(s.X - top.X) <= s.Width / 2 && Math.Abs(s.Z - top.Z - top.Height / 2) <= s.Height / 2)
                .MaxBy(s => TheEnd.Runtime.Library.WorldLaw.SortZ(s.Kind, s.Z, s.Height)) is { } under) (restingOn[top.Id], restingBy[top.Id]) = (TheEnd.Runtime.Library.WorldLaw.SortZ(under.Kind, under.Z, under.Height) + .001 * top.Layer, under.Id);
        belowTerrain = [.. list.Sprites.Where(s => s.Layer < TheEnd.Runtime.Library.WorldLaw.GroundLayer)];
        ground = [.. list.Sprites.Where(s => s.Layer >= TheEnd.Runtime.Library.WorldLaw.GroundLayer && s.Layer < 0).OrderBy(s => TheEnd.Runtime.Library.WorldLaw.SortZ(s.Kind, s.Z, s.Height))];
        if (projectChanged) FrameContent();
    }
    protected override HandleRef BuildWindowCore(HandleRef hwndParent)
    {
        child = CreateWindowEx(0, "static", "", 0x40000000 | 0x10000000 | 0x04000000 | 0x00010000 | 0x00000100,
            0, 0, 1, 1, hwndParent.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (child == IntPtr.Zero) throw new InvalidOperationException("Не удалось создать окно viewport.");
        CompositionTarget.Rendering += Render;
        return new(this, child);
    }
    protected override void DestroyWindowCore(HandleRef hwnd)
    {
        CompositionTarget.Rendering -= Render; StopBeat();
        ClearTerrain(); ClearCovers(); ClearWater(); ClearRain(); ClearDesert(); ClearAir(); ClearFeel(); ClearHud(); ClearBows(); ClearHands(); DisposeThings(); ClearLight(); ClearDoors(); ClearRooms(); ClearTextureCache(); textureSignatures.Clear(); whitePixel?.Dispose(); circle?.Dispose(); batch?.Dispose(); device?.Dispose();
        WriteReport(); DestroyWindow(hwnd.Handle);
    }

    private void ClearTextureCache()
    {
        foreach (var texture in textures.Values) texture.Dispose();
        textures.Clear(); solidParts.Clear(); houseFeet.Clear(); veils.Clear(); croppedFrames.Clear(); stillTextures.Clear(); warmedTextures.Clear(); pendingPreloads.Clear(); oversizedTextures.Clear(); textureSignatures.Clear();
        loadingTextures.Clear(); failedTextures.Clear();
    }
    private void InvalidateTexture(string id)
    {
        loadingTextures.Remove(id); failedTextures.Remove(id);
        if (textures.Remove(id, out var texture)) texture.Dispose();
        oversizedTextures.Remove(id); stillTextures.Remove(id); solidParts.Remove(id); houseFeet.Remove(id); warmedTextures.Remove(id);
        foreach (var key in croppedFrames.Keys.Where(key => key.TextureId == id).ToList()) croppedFrames.Remove(key);
    }
    private string SourcePath(DrawTexture spec, string uri)
    {
        if (uri.StartsWith("/api/foundation/", StringComparison.Ordinal))
        {
            var metadataPath = Path.Combine(projectDirectory!, "assets", spec.Id + ".json");
            var asset = TheEnd.Runtime.Foundation.ContractJson.Read<AssetRef>(File.ReadAllText(metadataPath));
            if (asset.Id != spec.Id) throw new InvalidDataException("ID metadata текстуры не совпадает.");
            return Path.Combine(projectDirectory!, asset.Uri);
        }
        var path = Path.GetFullPath(Path.Combine(webRoot, uri.TrimStart('/')));
        if (!path.StartsWith(Path.GetFullPath(webRoot) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Небезопасный путь текстуры.");
        return path;
    }
    private string TextureSignature(DrawTexture spec)
    {
        static string Stamp(string path)
        {
            var file = new FileInfo(path); return file.Exists ? $"{path}|{file.Length}|{file.LastWriteTimeUtc.Ticks}" : path + "|missing";
        }
        var sources = string.Join(";", spec.Sources.Select(source => Stamp(SourcePath(spec, source))));
        var manifest = spec.ManifestAssetId is null ? "" : Stamp(Path.Combine(projectDirectory!, "assets", spec.ManifestAssetId + ".json"));
        if (spec.ManifestAssetId is not null)
        {
            var metadata = Path.Combine(projectDirectory!, "assets", spec.ManifestAssetId + ".json");
            if (File.Exists(metadata))
            {
                var asset = TheEnd.Runtime.Foundation.ContractJson.Read<AssetRef>(File.ReadAllText(metadata));
                manifest += ";" + Stamp(Path.Combine(projectDirectory!, asset.Uri));
            }
        }
        return $"{spec.Columns}|{spec.CellPixels}|{sources}|{manifest}";
    }
    private Matrix Camera(int width, int height)
    {
        var scale = (float)((drawList is null ? 1 : Fit(width, height)) * zoom); var (x, y) = Origin(width, height, scale);
        return Matrix.CreateScale(scale, scale, 1) * Matrix.CreateTranslation((float)x + pan.X, (float)y + pan.Y, 0);
    }
    private void Render(object? sender, EventArgs e) { if (!beating) DrawFrame(); }
    private void DrawFrame()
    {
        if (child == IntPtr.Zero || !IsVisible || !GetClientRect(child, out var rect) || rect.Right < 2 || rect.Bottom < 2) return;
        var resized = device is null || device.PresentationParameters.BackBufferWidth != rect.Right || device.PresentationParameters.BackBufferHeight != rect.Bottom;
        // Play redraws every frame: the world moves without input.
        if (pendingRegion && drawList is not null) FrameRegion();
        if (pendingFrame && drawList is not null) FrameContent(); // first layout pass gives the real size
        if (!terrainReady.IsEmpty) renderDirty = true; // a baked piece of ground waits to be shown
        if (forcedFrames > 0) { forcedFrames--; renderDirty = true; }
            if (!renderDirty && !resized && play is null) return;
        renderDirty = false;
        var start = Stopwatch.GetTimestamp();
        try
        {
            if (device is null)
            {
                device = new(GraphicsAdapter.DefaultAdapter, GraphicsProfile.HiDef, Parameters(rect.Right, rect.Bottom));
                batch = new(device);
                whitePixel = new(device, 1, 1); whitePixel.SetData(new[] { XColor.White });
                // 256 px with an anti-aliased rim: brush strokes and arenas stay smooth when zoomed in.
                circle = new(device, CircleSize, CircleSize);
                var pixels = new XColor[CircleSize * CircleSize]; var r = CircleSize / 2.0;
                for (var y = 0; y < CircleSize; y++) for (var x = 0; x < CircleSize; x++)
                {
                    var alpha = Math.Clamp(r - Math.Sqrt(Math.Pow(x + .5 - r, 2) + Math.Pow(y + .5 - r, 2)), 0, 1);
                    pixels[y * CircleSize + x] = XColor.White * (float)alpha;
                }
                circle.SetData(pixels);
            }
            if (device.PresentationParameters.BackBufferWidth != rect.Right || device.PresentationParameters.BackBufferHeight != rect.Bottom)
                device.Reset(Parameters(rect.Right, rect.Bottom));
            device.Clear(new XColor(21, 35, 37));
            if (play is not null) RenderPlay(rect.Right, rect.Bottom);
            else if (drawList is not null)
            {
                EnsureTextures();
                batch!.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone,
                    transformMatrix: Camera(rect.Right, rect.Bottom));
                if (editRoom is { } open) DrawRoom(open);
                else
                {
                    batch.Draw(whitePixel!, XPoint.Zero, null, new XColor(47, 66, 59), 0, XPoint.Zero,
                        new XPoint((float)drawList.Width, (float)drawList.Depth), SpriteEffects.None, 0);
                    DrawSprites(belowTerrain.Where(InOpenPlace));
                    DrawTerrain(true, Camera(rect.Right, rect.Bottom), rect.Right, rect.Bottom);
                }
                if (terrainDrag is { Count: > 0 }) DrawStroke(terrainDrag, terrainRadius, TerrainColor(terrainMaterial) * .65f);
                DrawSprites((editRoom is null ? ground : belowTerrain.Concat(ground)).Where(InOpenPlace));
                DrawSpritesAndCovers(Camera(rect.Right, rect.Bottom), rect.Right, rect.Bottom);
                DrawEditorDoors((float)(1 / Math.Abs(Camera(rect.Right, rect.Bottom).M11)));
                DrawSnapGrid(rect.Right, rect.Bottom);
                DrawZones((float)(1 / Math.Abs(Camera(rect.Right, rect.Bottom).M11)));
                DrawHabitats((float)(1 / Math.Abs(Camera(rect.Right, rect.Bottom).M11)));
                DrawWallMarks((float)(1 / Math.Abs(Camera(rect.Right, rect.Bottom).M11)));
                DrawSpawnSources((float)(1 / Math.Abs(Camera(rect.Right, rect.Bottom).M11)));
                DrawRegions(Camera(rect.Right, rect.Bottom), rect.Right, rect.Bottom);
                DrawSelectionHandles((float)(1 / Math.Abs(Camera(rect.Right, rect.Bottom).M11)));
                DrawColliders((float)(1 / Math.Abs(Camera(rect.Right, rect.Bottom).M11)));
                DrawBrush((float)(1 / Math.Abs(Camera(rect.Right, rect.Bottom).M11)));
                batch.End();
                DrawRegionNames(Camera(rect.Right, rect.Bottom), rect.Right, rect.Bottom);
                DrawMinimap(rect.Right, rect.Bottom);
            }
            var calls = device.Metrics.DrawCount;
            if (screenshotRequest is { } request)
            {
                screenshotRequest = null;
                var w = device.PresentationParameters.BackBufferWidth; var h = device.PresentationParameters.BackBufferHeight;
                var pixels = new XColor[w * h]; device.GetBackBufferData(pixels);
                using var target = new RenderTarget2D(device, w, h); target.SetData(pixels);
                using var png = new MemoryStream(); target.SaveAsPng(png, w, h); request.TrySetResult(png.ToArray());
            }
            if (play is not null) paceMark = Stopwatch.GetTimestamp();
            device.Present(); frames++;
            if (play is not null) { PaceEnd(6); PaceFrameDone(start); } else { paceLast = 0; if (pace.Count > 0) pace.Clear(); }
            samples.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            if (samples.Count > 600) samples.RemoveAt(0);
            if (frames % 60 == 0)
            {
                var sorted = samples.Order().ToArray();
                metrics = new("MonoGame / Direct3D 11", GraphicsAdapter.DefaultAdapter.Description, frames, drawList?.Sprites.Count ?? 0, calls,
                    sorted[Math.Min(sorted.Length - 1, (int)(sorted.Length * .95))], rect.Right, rect.Bottom, VisualTreeHelper.GetDpi(this).DpiScaleX, null, sorted[sorted.Length / 2], sorted[Math.Min(sorted.Length - 1, (int)(sorted.Length * .99))]);
                if (frames % 300 == 0) WriteReport();
            }
        }
        catch (Exception error)
        {
            metrics = metrics with { Error = error.Message }; WriteReport();
            CompositionTarget.Rendering -= Render; StopBeat();
        }
    }
    /// <summary>The part of the texture that a sprite shows, without its empty edges.</summary>
    private AtlasFrame FrameOf(DrawSprite sprite, Texture2D texture)
    {
        var spec = textureSpecs[sprite.TextureId];
        var columns = (int)spec.Columns; var rows = (spec.Sources.Count + columns - 1) / columns;
        var w = sprite.SourceWidth is { } sourceWidth ? checked((int)sourceWidth) : texture.Width / columns;
        var h = sprite.SourceHeight is { } sourceHeight ? checked((int)sourceHeight) : texture.Height / rows;
        var sourceX = sprite.SourceX is { } explicitX ? checked((int)explicitX) : (int)sprite.Frame % columns * w;
        var sourceY = sprite.SourceY is { } explicitY ? checked((int)explicitY) : (int)sprite.Frame / columns * h;
        // Stills are already cropped (and possibly downscaled) frames: use the whole texture.
        if (stillTextures.Contains(sprite.TextureId)) { sourceX = 0; sourceY = 0; w = texture.Width; h = texture.Height; }
        var pivotX = sprite.PivotX; var pivotY = sprite.PivotY;
        var key = (sprite.TextureId, sourceX, sourceY, w, h, (float)pivotX, (float)pivotY);
        if (!croppedFrames.TryGetValue(key, out var cropped))
        {
            var source = new XRectangle(sourceX, sourceY, w, h);
            cropped = CropFrame(new(source, new((float)pivotX, (float)pivotY)), FindOpaqueBounds(texture, source));
            croppedFrames[key] = cropped;
        }
        return cropped;
    }
    private void DrawSprites(IEnumerable<DrawSprite> sprites)
    {
        foreach (var sprite in sprites)
        {
            if (play is null && hiddenInEditor.Contains(sprite.Id)) continue; // A folder hidden for editing; the game still shows it.
            if (oversizedTextures.Contains(sprite.TextureId))
            {
                var (fallbackPosition, fallbackWidth, fallbackHeight, fallbackRotation) = Live(sprite);
                if (sprite.Kind == "object") fallbackPosition = LocalToWorld(new(((float)sprite.PivotX - .5f) * fallbackWidth, ((float)sprite.PivotY - .5f) * fallbackHeight), fallbackPosition, fallbackRotation);
                batch!.Draw(whitePixel!, fallbackPosition, null, new XColor(190, 50, 70, 180), MathHelper.ToRadians((float)fallbackRotation),
                    new XPoint((float)sprite.PivotX, (float)sprite.PivotY), new XPoint(fallbackWidth, fallbackHeight), SpriteEffects.None, 0);
                continue;
            }
            if (!textures.TryGetValue(sprite.TextureId, out var texture))
            {
                // Still decoding (or failed): a light footprint keeps the scene readable without blocking.
                if (sprite.Id == "reference") continue;
                var color = failedTextures.Contains(sprite.TextureId) ? new XColor(190, 50, 70, 120) : new XColor(255, 255, 255, 40);
                batch!.Draw(whitePixel!, new XPoint((float)sprite.X, (float)sprite.Z), null, color, MathHelper.ToRadians((float)sprite.Rotation),
                    new XPoint((float)sprite.PivotX, (float)sprite.PivotY), new XPoint((float)sprite.Width, (float)sprite.Height), SpriteEffects.None, 0);
                continue;
            }
            var cropped = FrameOf(sprite, texture); double pivotX, pivotY; int sourceX, sourceY, w, h;
            lastDrawn = (texture, cropped.Source);
            sourceX = cropped.Source.X; sourceY = cropped.Source.Y; w = cropped.Source.Width; h = cropped.Source.Height;
            pivotX = cropped.Pivot.X; pivotY = cropped.Pivot.Y;
            var (position, width, height, rotation) = Live(sprite);
            var sx = width / w; var sy = height / h;
            // Mirrored placements flip around their own pivot, so the object stays where it was put.
            var flip = sprite.FlipX == true;
            if (flip) pivotX = 1 - pivotX;
            if (sprite.Kind == "object") position = LocalToWorld(new(((float)pivotX - .5f) * width, ((float)pivotY - .5f) * height), position, rotation);
            if (sprite.Fit == "contain") { sx = sy = Math.Min(sx, sy); position += new XPoint((width - w * sx) * .5f, (height - h * sy) * .5f); }
            var tint = sprite.Tint is { Length: 7 } hex ? new XColor(Convert.ToInt32(hex[1..3], 16), Convert.ToInt32(hex[3..5], 16), Convert.ToInt32(hex[5..7], 16)) : XColor.White;
            if (spriteAlpha < 1) tint.A = (byte)(spriteAlpha * 255); // The batch is not premultiplied.
            if (bending is { } bend) { DrawBent(texture, position - new XPoint((float)(pivotX * w * sx), (float)(pivotY * h * sy)), new(sourceX, sourceY, w, h), new(sx, sy), tint, flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None, bend); continue; }
            batch!.Draw(texture, position, new XRectangle(sourceX, sourceY, w, h), tint, MathHelper.ToRadians((float)rotation),
                new XPoint((float)(pivotX * w), (float)(pivotY * h)), new XPoint(sx, sy), flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
        }
    }
    /// <summary>Where a sprite is right now: the same rule as the command that will be sent when the mouse is released.</summary>
    private (XPoint Position, float Width, float Height, double Rotation) Live(DrawSprite sprite)
    {
        var position = new XPoint((float)sprite.X, (float)sprite.Z);
        if (objectTransform is not { } drag || !drag.Group.Contains(sprite.Id)) return (position, (float)sprite.Width, (float)sprite.Height, sprite.Rotation);
        if (drag.Id == sprite.Id) return (drag.Position, drag.Width, drag.Height, drag.Rotation);
        switch (drag.Mode)
        {
            case "move": return (position + drag.Position - drag.StartPosition, (float)sprite.Width, (float)sprite.Height, sprite.Rotation);
            case "scale":
                var factor = drag.Width / drag.StartWidth;
                return (drag.StartPosition + (position - drag.StartPosition) * factor, (float)sprite.Width * factor, (float)sprite.Height * factor, sprite.Rotation);
            default:
                var degrees = drag.Rotation - drag.StartRotation;
                return (LocalToWorld(position - drag.StartPosition, drag.StartPosition, degrees), (float)sprite.Width, (float)sprite.Height, GroupEdits.NormalizeDegrees(sprite.Rotation + degrees));
        }
    }
    private void DrawSelectionHandles(float worldUnitsPerPixel)
    {
        // Every member gets a frame; only the primary object carries the handles.
        foreach (var id in selection.Ids)
        {
            if (id == selectedObjectId || !spriteById.TryGetValue(id, out var member)) continue;
            var (memberPosition, memberWidth, memberHeight, memberRotation) = Live(member);
            var frame = SelectionCorners(PlacementPivot(member), memberPosition, memberWidth, memberHeight, memberRotation);
            var memberColor = member.Locked is true ? new XColor(150, 150, 150) : new XColor(96, 165, 250);
            for (var i = 0; i < 4; i++) DrawLine(frame[i], frame[(i + 1) % 4], Math.Max(worldUnitsPerPixel * 1.5f, .015f), memberColor);
        }
        if (marqueeStart is { } from && marqueeEnd is { } to)
        {
            var box = new[] { from, new XPoint(to.X, from.Y), to, new XPoint(from.X, to.Y) };
            for (var i = 0; i < 4; i++) DrawLine(box[i], box[(i + 1) % 4], Math.Max(worldUnitsPerPixel * 1.5f, .015f), new XColor(255, 255, 255, 220));
        }
        if (selectedObjectId is null || !spriteById.TryGetValue(selectedObjectId, out var sprite)) return;
        var (position, width, height, rotation) = Live(sprite);
        var handle = Math.Max(worldUnitsPerPixel * 8, .05f);
        var components = drawList?.Placements.SingleOrDefault(item => item.Id == sprite.Id)?.Components;
        if (!colliderMode) DrawComponentShapes(components, position, rotation, worldUnitsPerPixel, sprite.Kind, height, sprite.FlipX == true);
        var pivot = PlacementPivot(sprite);
        var corners = SelectionCorners(pivot, position, width, height, rotation);
        var color = sprite.Locked is true ? new XColor(150, 150, 150) : sprite.Kind switch { "npc" => new XColor(103, 232, 148), "spawn" => new XColor(251, 191, 36), _ => new XColor(96, 165, 250) };
        for (var i = 0; i < 4; i++) DrawLine(corners[i], corners[(i + 1) % 4], Math.Max(worldUnitsPerPixel * 2, .02f), color);
        // The measure: a chibi beside the object, feet on its ground line.
        if (sprite.Kind is not ("npc" or "spawn") && !GroupEdits.IsGround(sprite)) DrawChibiGhost(new(corners.Max(c => c.X) + .7f, corners.Max(c => c.Y)));
        if (sprite.Locked is true) return;
        var (scale, rotate) = SelectionHandles(pivot, position, width, height, rotation, handle * 3);
        if (gizmo == "scale") batch!.Draw(circle!, scale, null, color, 0, new XPoint(CircleSize / 2f), new XPoint(handle * 2 / CircleSize), SpriteEffects.None, 0);
        if (gizmo != "rotate") return;
        DrawLine((corners[0] + corners[1]) * .5f, rotate, Math.Max(worldUnitsPerPixel * 2, .02f), color);
        batch!.Draw(circle!, rotate, null, new XColor(244, 114, 182), 0, new XPoint(CircleSize / 2f), new XPoint(handle * 2 / CircleSize), SpriteEffects.None, 0);
    }
    private void DrawComponentShapes(PrefabComponents? components, XPoint position, double rotation, float worldUnitsPerPixel, string? kind, float height, bool flip = false)
    {
        if (components?.Interaction is { Enabled: true } interaction)
            batch!.Draw(circle!, position, null, new XColor(250, 204, 21, 55), 0, new XPoint(CircleSize / 2f), new XPoint((float)(interaction.Radius * 2 / CircleSize)), SpriteEffects.None, 0);
        if (components?.Physics is not { } physics) return;
        // Same anchor as Play: the collider sits on the ground line of the image.
        var (fx, fz) = TheEnd.Runtime.Library.WorldLaw.FootprintCenter(kind, position.X, position.Y, height, physics, rotation, flip);
        position = new XPoint((float)fx, (float)fz);
        var color = physics.Solid ? new XColor(248, 113, 113) : new XColor(148, 163, 184);
        if (physics.Shape == "circle")
            batch!.Draw(circle!, position, null, color * .28f, 0, new XPoint(CircleSize / 2f), new XPoint((float)(physics.Radius * 2 / CircleSize)), SpriteEffects.None, 0);
        else
        {
            var halfWidth = (float)physics.Width * .5f; var halfDepth = (float)physics.Depth * .5f;
            var corners = new[] { LocalToWorld(new(-halfWidth, -halfDepth), position, rotation), LocalToWorld(new(halfWidth, -halfDepth), position, rotation),
                LocalToWorld(new(halfWidth, halfDepth), position, rotation), LocalToWorld(new(-halfWidth, halfDepth), position, rotation) };
            for (var i = 0; i < 4; i++) DrawLine(corners[i], corners[(i + 1) % 4], Math.Max(worldUnitsPerPixel * 2, .02f), color);
        }
    }
    private void DrawLine(XPoint from, XPoint to, float thickness, XColor color)
    {
        var delta = to - from; var length = delta.Length(); if (length <= 0) return;
        batch!.Draw(whitePixel!, (from + to) * .5f, null, color, MathF.Atan2(delta.Y, delta.X), new XPoint(.5f), new XPoint(length, thickness), SpriteEffects.None, 0);
    }
    private static XPoint EffectivePivot(DrawSprite sprite) => new((float)sprite.PivotX, (float)sprite.PivotY);
    private XPoint PlacementPivot(DrawSprite sprite) => sprite.Kind == "object" ? new(.5f, .5f) : EffectivePivot(sprite);
    private static XPoint[] SelectionCorners(XPoint pivot, XPoint position, float width, float height, double rotation)
    {
        var left = -pivot.X * width; var top = -pivot.Y * height;
        return [LocalToWorld(new(left, top), position, rotation), LocalToWorld(new(left + width, top), position, rotation),
            LocalToWorld(new(left + width, top + height), position, rotation), LocalToWorld(new(left, top + height), position, rotation)];
    }
    private static (XPoint Scale, XPoint Rotate) SelectionHandles(XPoint pivot, XPoint position, float width, float height, double rotation, float rotateDistance)
    {
        var scale = LocalToWorld(new((1 - pivot.X) * width, (1 - pivot.Y) * height), position, rotation);
        var rotate = LocalToWorld(new((.5f - pivot.X) * width, -pivot.Y * height - rotateDistance), position, rotation);
        return (scale, rotate);
    }
    private static XPoint LocalToWorld(XPoint local, XPoint position, double rotation)
    {
        var radians = MathHelper.ToRadians((float)rotation); var cos = MathF.Cos(radians); var sin = MathF.Sin(radians);
        return position + new XPoint(local.X * cos - local.Y * sin, local.X * sin + local.Y * cos);
    }
    private bool Hit(DrawSprite sprite, XPoint world)
    {
        var delta = world - new XPoint((float)sprite.X, (float)sprite.Z); var radians = MathHelper.ToRadians((float)-sprite.Rotation);
        var local = new XPoint(delta.X * MathF.Cos(radians) - delta.Y * MathF.Sin(radians), delta.X * MathF.Sin(radians) + delta.Y * MathF.Cos(radians));
        var pivot = PlacementPivot(sprite);
        return local.X >= -pivot.X * sprite.Width && local.X <= (1 - pivot.X) * sprite.Width && local.Y >= -pivot.Y * sprite.Height && local.Y <= (1 - pivot.Y) * sprite.Height;
    }
    private static double NormalizeRotation(double value) => GroupEdits.NormalizeDegrees(value);
    /// <summary>The unlocked part of the selection: what a gesture moves.</summary>
    private HashSet<string> EditableIds() => [.. selection.Ids.Where(id => spriteById.TryGetValue(id, out var s) && s.Locked is not true)];
    private ObjectTransform StartTransform(DrawSprite primary, string mode, XPoint offset, float startDistance, float startAngle)
    {
        var position = new XPoint((float)primary.X, (float)primary.Z);
        return new(primary.Id, mode, offset, position, position, (float)primary.Width, (float)primary.Height, (float)primary.Width, (float)primary.Height,
            primary.Rotation, primary.Rotation, startDistance, startAngle, EditableIds());
    }
    private void FinishMarquee(XPoint world, float worldUnitsPerPixel, bool add)
    {
        if (marqueeStart is not { } start) return;
        var click = marqueeClick; marqueeStart = marqueeEnd = null; marqueeClick = null; ReleaseCapture(); renderDirty = true;
        // A drag of a few pixels is a shaky click, not a rectangle.
        if (XPoint.Distance(start, world) < worldUnitsPerPixel * 4)
        {
            if (click is not null) selection.Replace([click.Id], click.Id);
            else
            {
                if (!add) selection.Clear();
                Picked?.Invoke(world);
            }
            return;
        }
        var taken = GroupEdits.InRectangle(ShownSprites.Where(s => !hiddenInEditor.Contains(s.Id)), start.X, start.Y, world.X, world.Y) is var inside && GroupsOf is { } expand ? [.. expand(inside)] : GroupEdits.InRectangle(ShownSprites, start.X, start.Y, world.X, world.Y);
        if (add) selection.Add(taken); else selection.Replace(taken);
    }
    private void DrawStroke(IReadOnlyList<XPoint> points, double radius, XColor color)
    {
        var diameter = (float)(radius * 2);
        foreach (var point in points) batch!.Draw(circle!, point, null, color, 0, new XPoint(CircleSize / 2f), new XPoint(diameter / CircleSize), SpriteEffects.None, 0);
        for (var i = 1; i < points.Count; i++)
        {
            var delta = points[i] - points[i - 1]; var length = delta.Length(); if (length <= 0) continue;
            batch!.Draw(whitePixel!, (points[i] + points[i - 1]) * .5f, null, color, MathF.Atan2(delta.Y, delta.X), new XPoint(.5f), new XPoint(length, diameter), SpriteEffects.None, 0);
        }
    }
    private static XColor TerrainColor(string material) => TheEnd.Runtime.Library.TerrainMaterials.Find(material) is { } m ? new(m.Base.R, m.Base.G, m.Base.B) : XColor.Magenta;
    private PresentationParameters Parameters(int width, int height) => new()
    {
        DeviceWindowHandle = child, BackBufferWidth = width, BackBufferHeight = height, BackBufferFormat = SurfaceFormat.Color,
        IsFullScreen = false, DepthStencilFormat = DepthFormat.None, PresentationInterval = PresentInterval.Immediate
    };
    private static byte[] CropStill(Stream stream, int x, int y, int width, int height)
    {
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.None);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(new CroppedBitmap(decoder.Frames[0], new Int32Rect(x, y, width, height))));
        using var png = new MemoryStream(); encoder.Save(png); return png.ToArray();
    }
    public async void PreloadSprite(string id, int x, int y, int width, int height)
    {
        if (drawList is null || projectDirectory is null || width < 1 || height < 1) return;
        var directory = projectDirectory;
        var spec = new DrawTexture { Id = id, Columns = 1, CellPixels = 256, Sources = [$"/api/foundation/projects/{drawList.ProjectId}/assets/{id}"] };
        var signature = TextureSignature(spec);
        if (textures.ContainsKey(id) && textureSignatures.GetValueOrDefault(id) == signature) { warmedTextures.Add(id); SpritePreloadFinished?.Invoke(id, null); return; }
        if (pendingPreloads.GetValueOrDefault(id) == signature) return;
        pendingPreloads[id] = signature;
        var file = SourcePath(spec, spec.Sources[0]);
        try
        {
            await preloadGate.WaitAsync();
            byte[] png;
            try { png = await Task.Run(() => { using var stream = File.OpenRead(file); return CropStill(stream, x, y, width, height); }); }
            finally { preloadGate.Release(); }
            if (projectDirectory != directory || pendingPreloads.GetValueOrDefault(id) != signature) return;
            if (device is null || device.IsDisposed) throw new InvalidOperationException("Видеокарта ещё не готова.");
            pendingPreloads.Remove(id);
            InvalidateTexture(id);
            using var bytes = new MemoryStream(png);
            textures[id] = Texture2D.FromStream(device, bytes); stillTextures.Add(id); warmedTextures.Add(id); textureSignatures[id] = signature;
            // Bound authoring GPU memory: prepared 256px frames, never full animation sheets.
            if (warmedTextures.Count > 256)
            {
                var old = warmedTextures.FirstOrDefault(key => drawList?.Textures.Any(t => t.Id == key) is not true);
                if (old is not null) { InvalidateTexture(old); textureSignatures.Remove(old); }
            }
            renderDirty = true; SpritePreloadFinished?.Invoke(id, null);
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or ArgumentException or NotSupportedException)
        { pendingPreloads.Remove(id); SpritePreloadFinished?.Invoke(id, error.Message); } // A later placement still has the validated normal loading path.
    }
    private void EnsureTextures()
    {
        foreach (var spec in drawList!.Textures)
        {
            if (textures.ContainsKey(spec.Id) || loadingTextures.ContainsKey(spec.Id) || failedTextures.Contains(spec.Id)) continue;
            if (spec.Sources.Count == 1) LoadStill(spec);
            else
            {
                var cell = checked((int)spec.CellPixels); var columns = checked((int)spec.Columns);
                var atlas = new Texture2D(device!, cell * columns, cell * ((spec.Sources.Count + columns - 1) / columns));
                try
                {
                    for (var i = 0; i < spec.Sources.Count; i++)
                    {
                        using var stream = File.OpenRead(SourcePath(spec, spec.Sources[i])); using var source = Texture2D.FromStream(device!, stream);
                        if (source.Width != cell || source.Height != cell) throw new InvalidDataException("Размер кадра не совпадает с atlas manifest.");
                        var colors = new XColor[cell * cell]; source.GetData(colors);
                        atlas.SetData(0, new XRectangle(i % columns * cell, i / columns * cell, cell, cell), colors, 0, colors.Length);
                    }
                    textures.Add(spec.Id, atlas);
                }
                catch { atlas.Dispose(); throw; }
            }
        }
    }
    private async void LoadStill(DrawTexture spec)
    {
        var signature = textureSignatures.GetValueOrDefault(spec.Id) ?? TextureSignature(spec);
        loadingTextures[spec.Id] = signature;
        try
        {
            var file = SourcePath(spec, spec.Sources[0]);
            // Authoring needs one frame, never a multi-megabyte animation atlas on the GPU.
            var still = drawList!.Sprites.FirstOrDefault(sprite => sprite.TextureId == spec.Id && sprite.SourceWidth is not null && sprite.SourceHeight is not null);
            var maxSize = spec.CellPixels >= 2048 ? 4096 : 1024;
            var png = spec.StillWidth is { } sw && spec.StillHeight is { } sh
                ? await stills.StillAsync(file, checked((int)(spec.StillX ?? 0)), checked((int)(spec.StillY ?? 0)), checked((int)sw), checked((int)sh), maxSize)
                : still is null
                ? await stills.StillAsync(file, 0, 0, 1_000_000, 1_000_000, maxSize)
                : await stills.StillAsync(file, checked((int)(still.SourceX ?? 0)), checked((int)(still.SourceY ?? 0)), checked((int)still.SourceWidth!.Value), checked((int)still.SourceHeight!.Value), maxSize);
            if (loadingTextures.GetValueOrDefault(spec.Id) != signature || device is null || device.IsDisposed) return;
            loadingTextures.Remove(spec.Id);
            using var bytes = new MemoryStream(png);
            textures[spec.Id] = Texture2D.FromStream(device, bytes); stillTextures.Add(spec.Id);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException or ArgumentException or NotSupportedException or UnauthorizedAccessException or OverflowException or JsonException)
        {
            if (loadingTextures.GetValueOrDefault(spec.Id) == signature) { loadingTextures.Remove(spec.Id); failedTextures.Add(spec.Id); }
        }
        renderDirty = true;
    }
    private static XRectangle FindOpaqueBounds(Texture2D texture, XRectangle source)
    {
        var pixels = new XColor[checked(source.Width * source.Height)];
        texture.GetData(0, source, pixels, 0, pixels.Length);
        return FindOpaqueBounds(pixels, source.Width, new(0, 0, source.Width, source.Height));
    }
    private static XRectangle FindOpaqueBounds(XColor[] pixels, int stride, XRectangle source)
    {
        var minX = source.Width; var minY = source.Height; var maxX = -1; var maxY = -1;
        for (var y = 0; y < source.Height; y++) for (var x = 0; x < source.Width; x++)
        {
            if (pixels[(source.Y + y) * stride + source.X + x].A <= 2) continue;
            minX = Math.Min(minX, x); minY = Math.Min(minY, y); maxX = Math.Max(maxX, x); maxY = Math.Max(maxY, y);
        }
        if (maxX < minX || maxY < minY) return new(0, 0, source.Width, source.Height);
        minX = Math.Max(0, minX - 1); minY = Math.Max(0, minY - 1);
        maxX = Math.Min(source.Width - 1, maxX + 1); maxY = Math.Min(source.Height - 1, maxY + 1);
        return new(minX, minY, maxX - minX + 1, maxY - minY + 1);
    }
    private static XRectangle Union(XRectangle left, XRectangle right)
    {
        var x = Math.Min(left.X, right.X); var y = Math.Min(left.Y, right.Y);
        var rightEdge = Math.Max(left.Right, right.Right); var bottom = Math.Max(left.Bottom, right.Bottom);
        return new(x, y, rightEdge - x, bottom - y);
    }
    private static AtlasFrame CropFrame(AtlasFrame frame, XRectangle localCrop)
    {
        var crop = XRectangle.Intersect(localCrop, new(0, 0, frame.Source.Width, frame.Source.Height));
        if (crop.Width < 1 || crop.Height < 1) return frame;
        var source = new XRectangle(frame.Source.X + crop.X, frame.Source.Y + crop.Y, crop.Width, crop.Height);
        var pivot = new XPoint((frame.Pivot.X * frame.Source.Width - crop.X) / crop.Width,
            (frame.Pivot.Y * frame.Source.Height - crop.Y) / crop.Height);
        return new(source, pivot);
    }
    private XPoint? menuPressed;
    /// <summary>A right click on the map with nothing to cancel: the place in the world and the point of the window, in its pixels.</summary>
    public event Action<XPoint, XPoint>? MenuRequested;
    private void ZoomAt(XPoint screenPoint, double factor, int width, int height)
    {
        if (drawList is null) return;
        var world = XPoint.Transform(screenPoint, Matrix.Invert(Camera(width, height)));
        zoom = Math.Clamp(zoom * factor, .1, 4096);
        var scale = Fit(width, height) * zoom; var (baseX, baseY) = Origin(width, height, scale);
        pan = new((float)(screenPoint.X - baseX - world.X * scale), (float)(screenPoint.Y - baseY - world.Y * scale));
        renderDirty = true;
    }
    protected override IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x0020 && cursorHidden) { SetCursor(IntPtr.Zero); handled = true; return new IntPtr(1); } // WM_SETCURSOR: the circle of the leap stands for it.
        if (msg == 0x0084) { handled = true; return new IntPtr(1); } // HTCLIENT: static HWND must receive viewport input.
        // The system "static" class would paint itself white over the frame, and the map draws only on change, so it stayed white
        // until the next zoom. Any request to repaint means: draw the frame again.
        if (msg == 0x0014) { handled = true; return new IntPtr(1); } // WM_ERASEBKGND
        if (msg == 0x000F) { ValidateRect(hwnd, IntPtr.Zero); renderDirty = true; handled = true; return IntPtr.Zero; } // WM_PAINT
        var point = new XPoint((short)(lParam.ToInt64() & 0xffff), (short)((lParam.ToInt64() >> 16) & 0xffff));
        if (msg == 0x0200) lastMouse = point;
        // A press on the map takes the keyboard from WPF as well: otherwise Space would still go to the list row or button used last.
        if (msg is 0x0201 or 0x0204 or 0x0207 && !IsKeyboardFocusWithin) { Focusable = true; System.Windows.Input.Keyboard.Focus(this); }
        if (play is not null)
        {
            if (msg == 0x0087) { handled = true; return new IntPtr(0x0004 | 0x0001); } // WM_GETDLGCODE: keep Q/W/E/R/Z/S keys in the viewport.
            if (msg == 0x020A && GetClientRect(hwnd, out var mapRect) && TheEnd.Runtime.Gameplay.PlayerHud.For(mapRect.Right, mapRect.Bottom).Map.Has(mouse.X, mouse.Y)) { miniMeters = TheEnd.Runtime.Gameplay.MiniMap.Zoomed(miniMeters, (short)(wParam.ToInt64() >> 16) / 120.0); handled = true; return IntPtr.Zero; } // over the small map the wheel is for it
            if (msg == 0x020A) { playViewMeters = Math.Clamp(playViewMeters * Math.Pow(1.12, -(short)(wParam.ToInt64() >> 16) / 120.0), 6, 120); handled = true; return IntPtr.Zero; }
            if (PlayInput(hwnd, msg, wParam, point, (lParam.ToInt64() & 0x40000000) != 0)) { handled = true; return IntPtr.Zero; }
            if (msg is 0x0201 or 0x0202 or 0x0204 or 0x0205) { handled = true; return IntPtr.Zero; }
        }
        if (msg == 0x0087) { handled = true; return new IntPtr(0x0004 | 0x0001 | 0x0080); } // WM_GETDLGCODE: all keys stay in the map.
        if (msg is 0x0100 or 0x0104) // WM_KEYDOWN / WM_SYSKEYDOWN
        {
            var key = (int)wParam.ToInt64();
            if (key == 0x20) spaceHeld = true;
            else if (habitatMode && key == 0x1B) HabitatLeft?.Invoke();
            else if (wallMode && key == 0x1B) WallEscape();
            else if (ZoneKey(key)) { }
            else if (key == 0x1B && regionsShown && play is null) RegionsClosed?.Invoke();
            else if (key == 0x1B && markDoorId is not null) MarkDoor(null);
            else if (key == 0x1B && brush is not null) { SetBrush(null); BrushCancelled?.Invoke(); }
            else if (key != 0x12) KeyPressed?.Invoke(key, (GetKeyState(0x11) & 0x8000) != 0, (GetKeyState(0x10) & 0x8000) != 0);
            handled = true; return IntPtr.Zero;
        }
        if (msg is 0x0101 or 0x0105) { if ((int)wParam.ToInt64() == 0x20) spaceHeld = false; handled = true; return IntPtr.Zero; } // Alt release must not open the window menu while painting.
        if (msg == 0x0201 && play is null && MinimapClick(hwnd, point)) { handled = true; return IntPtr.Zero; }
        if (msg == 0x0201 && spaceHeld) { SetFocus(hwnd); drag = point; SetCapture(hwnd); handled = true; return IntPtr.Zero; }
        if (msg == 0x0202 && drag is not null) { drag = null; ReleaseCapture(); handled = true; return IntPtr.Zero; }
        if (play is null && (regionsShown || openRegion is not null) && drag is null && msg is 0x0200 or 0x0201 or 0x0202 or 0x0203 or 0x0204 && GetClientRect(hwnd, out var regionRect) && drawList is not null)
        {
            var camera = Camera(regionRect.Right, regionRect.Bottom);
            if (RegionInput(hwnd, msg, XPoint.Transform(point, Matrix.Invert(camera)), (float)(1 / Math.Abs(camera.M11)))) { handled = true; return IntPtr.Zero; }
        }
        if (play is null && drawList is not null && drag is null && msg is 0x0200 or 0x0201 or 0x0202 or 0x0203 or 0x0204 && (markDoorId is not null || msg == 0x0203 && brush is null && !zoneMode && !habitatMode && !wallMode && !colliderMode && activeTool == "select") && GetClientRect(hwnd, out var doorRect))
        {
            var at = XPoint.Transform(point, Matrix.Invert(Camera(doorRect.Right, doorRect.Bottom)));
            if (MarkInput(hwnd, msg, at) || msg == 0x0203 && DoubleClick(at)) { handled = true; return IntPtr.Zero; }
        }
        if (brush is not null && drawList is not null && msg is 0x0200 or 0x0201 or 0x0202 or 0x0204 && drag is null && GetClientRect(hwnd, out var brushRect))
        {
            if (BrushInput(hwnd, msg, XPoint.Transform(point, Matrix.Invert(Camera(brushRect.Right, brushRect.Bottom))))) { handled = true; return IntPtr.Zero; }
        }
        if (habitatMode && drawList is not null && msg is 0x0200 or 0x0201 or 0x0202 or 0x0204 or 0x0205 && drag is null && GetClientRect(hwnd, out var landRect)
            && HabitatInput(hwnd, msg, XPoint.Transform(point, Matrix.Invert(Camera(landRect.Right, landRect.Bottom))))) { handled = true; return IntPtr.Zero; }
        if (wallMode && drawList is not null && msg is 0x0200 or 0x0201 or 0x0202 or 0x0204 or 0x0205 && drag is null && GetClientRect(hwnd, out var wallRect))
        {
            var camera = Camera(wallRect.Right, wallRect.Bottom);
            if (WallInput(hwnd, msg, XPoint.Transform(point, Matrix.Invert(camera)), (float)(1 / Math.Abs(camera.M11)))) { handled = true; return IntPtr.Zero; }
        }
        if (zoneMode && drawList is not null && msg is 0x0200 or 0x0201 or 0x0202 or 0x0203 or 0x0204 && drag is null && GetClientRect(hwnd, out var zoneRect))
        {
            var camera = Camera(zoneRect.Right, zoneRect.Bottom);
            if (ZoneInput(hwnd, msg, XPoint.Transform(point, Matrix.Invert(camera)), (float)(1 / Math.Abs(camera.M11)))) { handled = true; return IntPtr.Zero; }
        }
        if ((spawnMode || spawnTool != "select" || spawnEdit is not null || (showSpawnSources && spawnSources.Count > 0)) && drawList is not null && msg is 0x0200 or 0x0201 or 0x0202 or 0x0204 && drag is null && GetClientRect(hwnd, out var spawnRect))
        {
            var camera = Camera(spawnRect.Right, spawnRect.Bottom);
            if (SpawnSourceInput(hwnd, msg, XPoint.Transform(point, Matrix.Invert(camera)), (float)(1 / Math.Abs(camera.M11)))) { handled = true; return IntPtr.Zero; }
        }
        if (colliderMode && drawList is not null && msg is 0x0200 or 0x0201 or 0x0202 && GetClientRect(hwnd, out var colliderRect))
        {
            var camera = Camera(colliderRect.Right, colliderRect.Bottom);
            if (ColliderInput(hwnd, msg, XPoint.Transform(point, Matrix.Invert(camera)), (float)(1 / Math.Abs(camera.M11)))) { handled = true; return IntPtr.Zero; }
        }
        if (msg == 0x0205 && menuPressed is { } pressed) // WM_RBUTTONUP: a plain right click, nothing was being placed or drawn.
        {
            menuPressed = null; handled = true;
            if (Math.Abs(pressed.X - point.X) + Math.Abs(pressed.Y - point.Y) < 8 && drawList is not null && GetClientRect(hwnd, out var menuRect))
            {
                var world = XPoint.Transform(point, Matrix.Invert(Camera(menuRect.Right, menuRect.Bottom)));
                if (InPlace(world)) MenuRequested?.Invoke(world, point);
            }
            return IntPtr.Zero;
        }
        if (msg == 0x0204) // WM_RBUTTONDOWN: cancel placement without editing the world.
        {
            menuPressed = activeTool == "select" && terrainDrag is null && objectTransform is null && marqueeStart is null ? point : null;
            activeTool = "select"; selection.Clear(); terrainDrag = null; objectTransform = null; marqueeStart = marqueeEnd = null; marqueeClick = null; collapseTo = null;
            ReleaseCapture(); renderDirty = true; PlacementCancelled?.Invoke(); handled = true;
        }
        else if (msg == 0x0201)
        {
            SetFocus(hwnd);
            if (drawList is not null && GetClientRect(hwnd, out var rect))
            {
                var world = XPoint.Transform(point, Matrix.Invert(Camera(rect.Right, rect.Bottom)));
                var inside = InPlace(world);
                if (activeTool == "terrain") { if (inside && editRoom is null) { terrainDrag = [world]; SetCapture(hwnd); renderDirty = true; } }
                else if (activeTool == "place") { if (inside) Picked?.Invoke(world); }
                else
                {
                    var worldUnitsPerPixel = (float)(1 / Math.Abs(Camera(rect.Right, rect.Bottom).M11));
                    var ctrl = (wParam.ToInt64() & MkControl) != 0; // From the message itself: the state of Ctrl at the moment of this press.
                    var selected = selectedObjectId is not null && spriteById.TryGetValue(selectedObjectId, out var primarySprite) ? primarySprite : null;
                    if (selected is not null && selected.Locked is not true && !ctrl)
                    {
                        var position = new XPoint((float)selected.X, (float)selected.Z); var handle = Math.Max(worldUnitsPerPixel * 8, .05f);
                        var handles = SelectionHandles(PlacementPivot(selected), position, (float)selected.Width, (float)selected.Height, selected.Rotation, handle * 3);
                        if (gizmo == "scale" && XPoint.Distance(world, handles.Scale) <= handle * 1.6f)
                        {
                            objectTransform = StartTransform(selected, "scale", XPoint.Zero, Math.Max(.001f, XPoint.Distance(world, position)), 0);
                            SetCapture(hwnd); renderDirty = true; handled = true; return IntPtr.Zero;
                        }
                        if (gizmo == "rotate" && XPoint.Distance(world, handles.Rotate) <= handle * 1.6f)
                        {
                            objectTransform = StartTransform(selected, "rotate", XPoint.Zero, 0, MathF.Atan2(world.Y - position.Y, world.X - position.X));
                            SetCapture(hwnd); renderDirty = true; handled = true; return IntPtr.Zero;
                        }
                    }
                    var hit = inside ? ShownSprites.Where(s => s.Id != "reference" && !hiddenInEditor.Contains(s.Id)).Reverse().FirstOrDefault(s => Hit(s, world)) : null;
                    if (hit is not null && ctrl)
                    {
                        var together = Together(hit.Id);
                        if (selection.Contains(hit.Id)) selection.Replace(selection.Ids.Except(together), selection.Primary is { } kept && !together.Contains(kept) ? kept : null);
                        else selection.Replace(selection.Ids.Concat(together), hit.Id);
                    }
                    // Roads cover the map: a press on a tile that is not selected may start a rectangle, or else no rectangle could ever start there.
                    else if (hit is null || (GroupEdits.IsGround(hit) && !selection.Contains(hit.Id)))
                    {
                        marqueeStart = marqueeEnd = world; marqueeClick = hit; SetCapture(hwnd); renderDirty = true;
                    }
                    else
                    {
                        // The first click takes the whole group; a click on a member of what is already selected narrows down to it, to edit it alone.
                        if (!selection.Contains(hit.Id)) selection.Replace(Together(hit.Id), hit.Id);
                        else if (selection.Count > 1) collapseTo = hit.Id;
                        if (hit.Locked is not true)
                        {
                            var position = new XPoint((float)hit.X, (float)hit.Z);
                            objectTransform = StartTransform(hit, "move", world - position, 0, 0);
                            SetCapture(hwnd); renderDirty = true;
                        }
                    }
                }
            }
            handled = true;
        }
        else if (msg == 0x0200 && terrainDrag is { } stroke && drawList is not null && GetClientRect(hwnd, out var terrainRect))
        {
            var world = XPoint.Transform(point, Matrix.Invert(Camera(terrainRect.Right, terrainRect.Bottom)));
            world.X = Math.Clamp(world.X, 0, (float)drawList.Width); world.Y = Math.Clamp(world.Y, 0, (float)drawList.Depth);
            if (InPlace(world) && stroke.Count < 4096 && XPoint.DistanceSquared(stroke[^1], world) >= Math.Pow(Math.Max(.05, terrainRadius * .15), 2)) stroke.Add(world);
            renderDirty = true; handled = true;
        }
        else if (msg == 0x0200 && marqueeStart is not null && GetClientRect(hwnd, out var marqueeRect))
        {
            marqueeEnd = XPoint.Transform(point, Matrix.Invert(Camera(marqueeRect.Right, marqueeRect.Bottom)));
            renderDirty = true; handled = true;
        }
        else if (msg == 0x0202 && marqueeStart is not null && drawList is not null && GetClientRect(hwnd, out var finishRect))
        {
            var camera = Camera(finishRect.Right, finishRect.Bottom);
            FinishMarquee(XPoint.Transform(point, Matrix.Invert(camera)), (float)(1 / Math.Abs(camera.M11)), (wParam.ToInt64() & MkControl) != 0);
            handled = true;
        }
        else if (msg == 0x0200 && objectTransform is { } changing && drawList is not null && GetClientRect(hwnd, out var objectRect))
        {
            var world = XPoint.Transform(point, Matrix.Invert(Camera(objectRect.Right, objectRect.Bottom)));
            if (changing.Mode == "move")
            {
                world -= changing.Offset;
                if (objectSnap > 0) { world.X = (float)(Math.Round(world.X / objectSnap) * objectSnap); world.Y = (float)(Math.Round(world.Y / objectSnap) * objectSnap); }
                // The set stops at the edge as a whole, so the distances inside it stay exact.
                var points = changing.Group.Select(id => spriteById.TryGetValue(id, out var s) ? (s.X, s.Z) : (changing.StartPosition.X, changing.StartPosition.Y)).ToList();
                var (dx, dz) = GroupEdits.ClampMove([.. points.Select(p => (p.Item1 - Place.X, p.Item2 - Place.Z))], Place.Width, Place.Depth, world.X - changing.StartPosition.X, world.Y - changing.StartPosition.Y);
                objectTransform = changing with { Position = changing.StartPosition + new XPoint((float)dx, (float)dz) };
            }
            else if (changing.Mode == "scale")
            {
                var factor = Math.Max(.001f, XPoint.Distance(world, changing.Position)) / changing.StartDistance;
                var width = Math.Clamp(changing.StartWidth * factor, .01f, 1_000_000); var height = Math.Clamp(changing.StartHeight * factor, .01f, 1_000_000);
                if (objectSnap > 0) { width = (float)Math.Max(.01, Math.Round(width / objectSnap) * objectSnap); height = (float)Math.Max(.01, Math.Round(height / objectSnap) * objectSnap); }
                objectTransform = changing with { Width = width, Height = height };
            }
            else
            {
                var angle = MathF.Atan2(world.Y - changing.Position.Y, world.X - changing.Position.X);
                var rotation = NormalizeRotation(changing.StartRotation + MathHelper.ToDegrees(angle - changing.StartAngle));
                if (rotationSnap > 0) rotation = NormalizeRotation(Math.Round(rotation / rotationSnap) * rotationSnap);
                objectTransform = changing with { Rotation = rotation };
            }
            renderDirty = true; handled = true;
        }
        else if (msg == 0x0202 && terrainDrag is { } completed)
        {
            terrainDrag = null; ReleaseCapture(); StrokeCommitted?.Invoke(completed, terrainMaterial, terrainRadius); handled = true;
        }
        else if (msg == 0x0202 && objectTransform is { } changed)
        {
            // Releasing the capture sends its own message at once, and that one clears the gesture: keep what is needed first.
            var clickedMember = collapseTo; objectTransform = null; ReleaseCapture(); renderDirty = true;
            var moved = XPoint.DistanceSquared(changed.StartPosition, changed.Position) > .000001f || Math.Abs(changed.StartWidth - changed.Width) > .000001f ||
                Math.Abs(changed.StartHeight - changed.Height) > .000001f || Math.Abs(changed.StartRotation - changed.Rotation) > .000001;
            if (moved)
            {
                var pivot = spriteById.TryGetValue(changed.Id, out var primary) ? primary : null;
                var (pivotX, pivotZ) = (pivot?.X ?? changed.StartPosition.X, pivot?.Z ?? changed.StartPosition.Y);
                GroupChange change = changed.Mode switch
                {
                    // With the grid on, the object in hand lands exactly on a line; the rest keep their distance from it.
                    "move" => new("move", Dx: Snapped(pivotX + changed.Position.X - changed.StartPosition.X) - pivotX, Dz: Snapped(pivotZ + changed.Position.Y - changed.StartPosition.Y) - pivotZ),
                    "scale" => new("scale", Factor: changed.Width / changed.StartWidth, PivotX: pivotX, PivotZ: pivotZ),
                    _ => new("rotate", Degrees: changed.Rotation - changed.StartRotation, PivotX: pivotX, PivotZ: pivotZ)
                };
                SelectionTransformed?.Invoke(change, changed.Id, changed.Width, changed.Height);
            }
            else if (clickedMember is { } only && (wParam.ToInt64() & MkControl) == 0) selection.Replace([only], only); // A click on a member without a drag leaves only it.
            collapseTo = null;
            handled = true;
        }
        else if (msg == 0x0207) { SetFocus(hwnd); drag = point; SetCapture(hwnd); handled = true; }
        else if (msg == 0x0200 && drag is { } previous) { pan += point - previous; drag = point; renderDirty = true; handled = true; }
        else if (msg == 0x0208) { drag = null; ReleaseCapture(); handled = true; }
        else if (msg == 0x020A && GetClientRect(hwnd, out var wheelRect))
        {
            var wheelPoint = new ClientPoint { X = (short)(lParam.ToInt64() & 0xffff), Y = (short)((lParam.ToInt64() >> 16) & 0xffff) };
            if (!ScreenToClient(hwnd, ref wheelPoint)) wheelPoint = new() { X = wheelRect.Right / 2, Y = wheelRect.Bottom / 2 };
            ZoomAt(new(wheelPoint.X, wheelPoint.Y), Math.Pow(1.12, (short)(wParam.ToInt64() >> 16) / 120.0), wheelRect.Right, wheelRect.Bottom);
            handled = true;
        }
        else if (msg == 0x0215 && lParam != hwnd) { terrainDrag = null; objectTransform = null; drag = null; marqueeStart = marqueeEnd = null; marqueeClick = null; collapseTo = null; renderDirty = true; }
        return base.WndProc(hwnd, msg, wParam, lParam, ref handled);
    }
    private void WriteReport()
    {
        if (reportPath is null) return;
        try { Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(reportPath))!); File.WriteAllText(reportPath, JsonSerializer.Serialize(Metrics, new JsonSerializerOptions { WriteIndented = true })); }
        catch (IOException) { }
    }
    [StructLayout(LayoutKind.Sequential)] private struct ClientRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct ClientPoint { public int X, Y; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr CreateWindowEx(int exStyle, string className, string title, int style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ValidateRect(IntPtr hwnd, IntPtr rect);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hwnd, out ClientRect rect);
    [DllImport("user32.dll")] private static extern bool ScreenToClient(IntPtr hwnd, ref ClientPoint point);
    [DllImport("user32.dll")] private static extern IntPtr SetFocus(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr SetCapture(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    private sealed record ObjectTransform(string Id, string Mode, XPoint Offset, XPoint Position, XPoint StartPosition, float Width, float Height,
        float StartWidth, float StartHeight, double Rotation, double StartRotation, float StartDistance, float StartAngle, IReadOnlySet<string> Group);
    private sealed record AtlasFrame(XRectangle Source, XPoint Pivot);
}
