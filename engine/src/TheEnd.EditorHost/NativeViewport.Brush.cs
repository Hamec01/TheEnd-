using System.IO;
using TheEnd.Runtime.Foundation;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace TheEnd.EditorHost;

/// <summary>One asset the brush can paint (several = random mix, e.g. a forest of oak, pine and birch).</summary>
public sealed record BrushItem(string PrefabId, string AssetId, string Name, string Kind, double Width, double Height, TheEnd.Contracts.Foundation.PrefabDefinition? Prefab = null, string? DefinitionId = null, long Layer = 0, string? CompositeId = null, string? LibraryId = null, double Weight = 1, double MinScale = 1, double MaxScale = 1, string? VariationTemplateId = null, TheEnd.Contracts.Foundation.PouchComponent? Pouch = null);
/// <summary>Scatter settings. Spacing 0 = by object size.</summary>
public sealed record BrushSettings(double Spacing, double ScatterRadius, double ScaleJitter, bool RandomMirror, double RotationJitter, double Density = 1, double MinDistance = 0, bool PreventOverlap = false, long Seed = 1, bool FixedSeed = false)
{
    /// <summary>Where the rules of the active preset forbid an object; not saved with the settings.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public Func<double, double, bool>? Forbidden { get; init; }
}
public sealed record BrushStamp(BrushItem Item, double X, double Z, double Scale, bool FlipX, double Rotation);

/// <summary>
/// Placement brush: click places one, Alt+drag paints along the mouse, right click / Esc drops the brush.
/// The viewport only proposes stamps; the shell turns them into one editor command (one Undo).
/// </summary>
public sealed partial class NativeViewport
{
    private IReadOnlyList<BrushItem>? brush;
    private BrushSettings brushSettings = new(0, 0, .15, true, 0);
    private readonly List<BrushStamp> pendingStamps = [];
    private bool scattering;
    private XPoint brushCursor;
    private bool brushCursorInside;
    private readonly List<(double X, double Z)> strokePath = [];
    private List<(double X, double Z, double Radius)> strokeStanding = [];
    private ulong strokeSeed, clickSeed = 1;
    public SmartBrushResult? LastStroke { get; private set; }
    /// <summary>A stroke is finished: the seed it used, what was refused and why.</summary>
    public event Action<ulong, SmartBrushResult>? BrushStrokeFinished;
    private List<SmartBrushEntry> BrushEntries() => [.. brush!.Select(item => new SmartBrushEntry(item.Weight, item.Width, item.MinScale, item.MaxScale))];
    private SmartBrushRules BrushRules() => new(brushSettings.Spacing, brushSettings.ScatterRadius, brushSettings.Density, brushSettings.MinDistance, brushSettings.PreventOverlap, brushSettings.RotationJitter, brushSettings.ScaleJitter, brushSettings.RandomMirror, strokeSeed);
    /// <summary>The stamps of the stroke so far: the preview under the mouse is what the release will place.</summary>
    private void Regenerate()
    {
        LastStroke = SmartBrush.Generate(strokePath, BrushEntries(), BrushRules(), drawList?.Width ?? double.MaxValue, drawList?.Depth ?? double.MaxValue, strokeStanding, brushSettings.Forbidden);
        pendingStamps.Clear();
        foreach (var s in LastStroke.Stamps) pendingStamps.Add(new(brush![s.Entry], s.X, s.Z, s.Scale, s.FlipX, s.Rotation));
    }
    private readonly Dictionary<string, Texture2D> ghostTextures = [];
    private readonly HashSet<string> ghostLoading = [];
    private bool spaceHeld;
    private string gizmo = "move";
    public event Action<IReadOnlyList<BrushStamp>>? BrushStamped;
    public event Action? BrushCancelled;
    /// <summary>Keys pressed while the map has focus (virtual key, ctrl, shift). The shell maps them to commands.</summary>
    public event Action<int, bool, bool>? KeyPressed;
    public bool HasBrush => brush is not null;
    public string Gizmo => gizmo;

    public void SetBrush(IReadOnlyList<BrushItem>? items, BrushSettings? settings = null)
    {
        brush = items is { Count: > 0 } ? items : null; if (settings is not null) brushSettings = settings;
        if (scattering) ReleaseCapture(); // A stroke given up halfway must not keep the mouse.
        pendingStamps.Clear(); scattering = false; activeTool = "select"; objectTransform = null; renderDirty = true;
        if (brush is not null && child != IntPtr.Zero) SetFocus(child);
    }
    public void SetBrushSettings(BrushSettings settings) { brushSettings = settings; renderDirty = true; }
    /// <summary>Steps in metres and degrees, the same at any zoom; 0 means free.</summary>
    public void SetSnap(double step, double angle) { objectSnap = Math.Max(0, step); rotationSnap = Math.Max(0, angle); renderDirty = true; }
    private double Snapped(double value) => objectSnap > 0 ? Math.Round(value / objectSnap) * objectSnap : value;
    private XPoint? lastMouse;
    /// <summary>Where the mouse is on the map: the point a paste goes to.</summary>
    public (double X, double Z)? CursorWorld
    {
        get
        {
            if (lastMouse is not { } point || drawList is null || child == IntPtr.Zero || !GetClientRect(child, out var rect)) return null;
            var world = XPoint.Transform(point, Matrix.Invert(Camera(rect.Right, rect.Bottom)));
            return (world.X, world.Y);
        }
    }
    private void DrawSnapGrid(int width, int height)
    {
        if (objectSnap <= 0 || drawList is null) return;
        var camera = Camera(width, height); var perMetre = Math.Abs(camera.M11);
        if (objectSnap * perMetre < 10) return; // Denser than this is noise.
        var inverse = Matrix.Invert(camera); var topLeft = XPoint.Transform(XPoint.Zero, inverse); var bottomRight = XPoint.Transform(new XPoint(width, height), inverse);
        var (left, right) = ((float)Math.Max(Place.X, topLeft.X), (float)Math.Min(Place.X + Place.Width, bottomRight.X)); var (top, bottom) = ((float)Math.Max(Place.Z, topLeft.Y), (float)Math.Min(Place.Z + Place.Depth, bottomRight.Y));
        var thickness = 1 / perMetre; var color = new XColor(255, 255, 255, 28);
        for (var x = Math.Ceiling(left / objectSnap) * objectSnap; x <= right; x += objectSnap) DrawLine(new((float)x, top), new((float)x, bottom), thickness, color);
        for (var z = Math.Ceiling(top / objectSnap) * objectSnap; z <= bottom; z += objectSnap) DrawLine(new(left, (float)z), new(right, (float)z), thickness, color);
    }
    public void SetGizmo(string mode) { gizmo = mode is "rotate" or "scale" ? mode : "move"; renderDirty = true; }

    /// <summary>Brush mouse handling in authoring mode. Returns true when consumed.</summary>
    private bool BrushInput(IntPtr hwnd, int msg, XPoint world)
    {
        if (brush is null) return false;
        const int WM_MOUSEMOVE = 0x0200, WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202, WM_RBUTTONDOWN = 0x0204;
        switch (msg)
        {
            case WM_MOUSEMOVE:
                brushCursor = world; brushCursorInside = true;
                if (scattering && (strokePath.Count == 0 || Math.Abs(strokePath[^1].X - world.X) + Math.Abs(strokePath[^1].Z - world.Y) > .05))
                {
                    strokePath.Add((world.X, world.Y)); Regenerate();
                }
                renderDirty = true; return false;
            case WM_LBUTTONDOWN:
                SetFocus(hwnd);
                if (!InPlace(world)) return true;
                if (editRoom is null && ((GetKeyState(0x12) & 0x8000) != 0 || AltHeldForChecks))
                {
                    scattering = true; strokePath.Clear(); strokePath.Add((world.X, world.Y));
                    strokeSeed = brushSettings.FixedSeed ? (ulong)brushSettings.Seed : (ulong)Environment.TickCount64;
                    // What stands on the map counts for the distance; the ground under it does not.
                    strokeStanding = brushSettings.MinDistance > 0 || brushSettings.PreventOverlap ? [.. drawList!.Sprites.Where(s => s.Id != "reference" && !GroupEdits.IsGround(s)).Select(s => (s.X, s.Z, s.Width / 2))] : [];
                    Regenerate(); SetCapture(hwnd);
                }
                else
                {
                    // A plain click is exact: under the cursor, lawful size, no mirror or tilt. Variety is for Alt+drag painting.
                    var entry = SmartBrush.PickOne(BrushEntries(), clickSeed++);
                    if (entry >= 0) BrushStamped?.Invoke([new(brush![entry], Snapped(world.X), Snapped(world.Y), 1, false, 0)]);
                }
                renderDirty = true; return true;
            case WM_LBUTTONUP when scattering:
                scattering = false; ReleaseCapture();
                var stroke = pendingStamps.ToList(); pendingStamps.Clear();
                if (stroke.Count > 0) BrushStamped?.Invoke(stroke);
                if (LastStroke is { } finished) BrushStrokeFinished?.Invoke(strokeSeed, finished);
                renderDirty = true; return true;
            case WM_RBUTTONDOWN:
                SetBrush(null); BrushCancelled?.Invoke(); return true;
        }
        return false;
    }

    private void DrawBrush(float px)
    {
        if (brush is null) return;
        foreach (var stamp in pendingStamps) DrawGhost(stamp, .75f);
        if (!brushCursorInside) return;
        if (!scattering)
        {
            DrawGhost(new(brush[0], brushCursor.X, brushCursor.Y, 1, false, 0), .5f);
            if (brush[0].Kind == "object" && brush[0].Layer >= 0) DrawChibiGhost(new((float)(brushCursor.X + brush[0].Width / 2 + .7), (float)(brushCursor.Y + brush[0].Height / 2)));
        }
        if (brushSettings.ScatterRadius > 0) DrawCircleOutline(brushCursor, (float)brushSettings.ScatterRadius, Math.Max(px * 1.5f, .02f), new XColor(120, 200, 255, 180));
        DrawCircleOutline(brushCursor, Math.Max(px * 4, .08f), Math.Max(px * 1.5f, .02f), new XColor(255, 255, 255, 200));
    }
    private void DrawGhost(BrushStamp stamp, float alpha)
    {
        var width = (float)(stamp.Item.Width * stamp.Scale); var height = (float)(stamp.Item.Height * stamp.Scale);
        var center = new XPoint((float)stamp.X, (float)stamp.Z);
        if (GhostTexture(stamp.Item.AssetId) is { } texture)
            batch!.Draw(texture, center, null, XColor.White * alpha, MathHelper.ToRadians((float)stamp.Rotation), new XPoint(texture.Width / 2f, texture.Height / 2f),
                new XPoint(width / texture.Width, height / texture.Height), stamp.FlipX ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
        else batch!.Draw(whitePixel!, center, null, new XColor(120, 200, 255) * (alpha * .4f), 0, new XPoint(.5f), new XPoint(width, height), SpriteEffects.None, 0);
    }
    private Texture2D? GhostTexture(string assetId)
    {
        if (ghostTextures.TryGetValue(assetId, out var ready)) return ready;
        if (textures.TryGetValue(assetId, out var placed) && stillTextures.Contains(assetId)) return placed;
        if (projectDirectory is null || !ghostLoading.Add(assetId)) return null;
        _ = LoadGhost(assetId, projectDirectory);
        return null;
    }
    private async Task LoadGhost(string assetId, string directory)
    {
        try
        {
            var metadata = TheEnd.Runtime.Foundation.ContractJson.Read<TheEnd.Contracts.Foundation.AssetRef>(await File.ReadAllTextAsync(Path.Combine(directory, "assets", assetId + ".json")));
            var png = await stills.StillAsync(Path.Combine(directory, metadata.Uri), 0, 0, 1_000_000, 1_000_000, 512);
            if (device is null || device.IsDisposed) return;
            using var bytes = new MemoryStream(png);
            ghostTextures[assetId] = Texture2D.FromStream(device, bytes); renderDirty = true;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException or ArgumentException or NotSupportedException) { }
    }
    /// <summary>
    /// A chibi-sized figure standing at the given feet point: the measure of the world next to the brush and the selected object.
    /// Height <see cref="TheEnd.Runtime.Library.WorldLaw.ChibiHeight"/>: a door must be a little taller, a tree taller than a one-storey house.
    /// </summary>
    private void DrawChibiGhost(XPoint feet)
    {
        if (circle is null || whitePixel is null) return;
        var tall = (float)TheEnd.Runtime.Library.WorldLaw.ChibiHeight; var color = new XColor(250, 170, 40) * .8f; // amber: seen on grass, sand and snow alike
        var head = tall * .46f; var body = new XPoint(tall * .36f, tall - head * .85f);
        batch!.Draw(whitePixel, new XPoint(feet.X - body.X / 2, feet.Y - body.Y), null, color, 0, XPoint.Zero, body, SpriteEffects.None, 0);
        batch.Draw(circle, new XPoint(feet.X, feet.Y - tall + head / 2), null, color, 0, new XPoint(CircleSize / 2f), new XPoint(head / CircleSize), SpriteEffects.None, 0);
    }
    private void DrawCircleOutline(XPoint center, float radius, float thickness, XColor color)
    {
        const int segments = 40;
        for (var i = 0; i < segments; i++)
        {
            float a = MathF.Tau * i / segments, b = MathF.Tau * (i + 1) / segments;
            DrawLine(center + new XPoint(MathF.Cos(a), MathF.Sin(a)) * radius, center + new XPoint(MathF.Cos(b), MathF.Sin(b)) * radius, thickness, color);
        }
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern short GetKeyState(int key);
}
