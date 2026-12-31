using System.IO;
using System.Text.Json;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;

namespace TheEnd.EditorHost;

/// <summary>
/// Walls on the map and their brush. The left button leads a wall, the right one wipes it out, a corner is dragged by its dot. What stands on the
/// screen while the mouse moves is what will stay. One stroke is one step of Undo.
/// </summary>
public sealed partial class NativeViewport
{
    /// <summary>Farther out than this (pixels in a metre) the stakes are finer than a pixel: a line is drawn.</summary>
    private const float StakesFrom = 9;
    private IReadOnlyList<WallLine> walls = []; private List<WallLine>? wallsShown; private bool wallMode; private string? selectedWallId;
    private List<WorldPoint>? wallStroke; private bool wallErasing; private WorldPoint? wallCorner; private List<WallLine>? wallErased; private WorldPoint wallCursor = new() { X = 0, Z = 0 }; private WallEdit? wallEdit;
    private Texture2D? stakeSheet; private bool stakesMissing; private int stakeWidth, stakeHeight, stakeFoot; private float stakeScale;
    /// <summary>A stroke is done: the walls to keep and those that are gone.</summary>
    public event Action<WallEdit>? WallsEdited;
    /// <summary>A click put nothing: no wall there, or no room for the thing.</summary>
    public event Action<string>? WallRefused;
    /// <summary>Esc with nothing under way.</summary>
    public event Action? WallLeft;
    public bool WallMode { get => wallMode; set { wallMode = value; DropWallStroke(); } }
    public string WallKindId { get; set; } = Walls.Kinds[0].Id;
    public bool WallErase { get; set; }
    public bool WallEven { get; set; } = true;
    public double WallEraser { get; set; } = 1.2;
    public void SetWalls(IReadOnlyList<WallLine> list) { walls = list; DropWallStroke(); }
    /// <summary>The people the author has set on a wall: they are drawn before it, at the place they are put.</summary>
    public void SetOnWall(HashSet<string> ids) { onWall = ids; renderDirty = true; }
    private HashSet<string> onWall = [];
    /// <summary>What a click does instead of leading a wall: tower, gate or stairs; empty for the brush.</summary>
    public string WallTool { get; set; } = "";
    public void SelectWall(string? id) { selectedWallId = id; renderDirty = true; }
    private void DropWallStroke() { wallStroke = null; wallCorner = null; wallErased = null; wallEdit = null; wallsShown = null; wallErasing = false; renderDirty = true; }
    private void WallEscape() { if (wallStroke is null) { WallLeft?.Invoke(); return; } ReleaseCapture(); DropWallStroke(); }
    private static string NewWallId() => "wall-" + Guid.NewGuid().ToString("N")[..12];
    private IReadOnlyList<WallLine> ShownWalls => wallsShown ?? walls;

    private List<WallPiece> EditorWalls(Microsoft.Xna.Framework.Matrix camera, int width, int height)
    {
        if (editRoom is not null || ShownWalls.Count == 0) return [];
        var back = Microsoft.Xna.Framework.Matrix.Invert(camera); var a = XPoint.Transform(XPoint.Zero, back); var b = XPoint.Transform(new(width, height), back);
        if (Math.Abs(camera.M11) >= StakesFrom) return Walls.Pieces(ShownWalls, a.X - 1, a.Y - 1, b.X + 1, b.Y + 3);
        var px = 1 / Math.Abs(camera.M11);
        foreach (var wall in ShownWalls) foreach (var (from, to) in Walls.Sides(wall)) DrawLine(At(from), At(to), (float)Math.Max(px * 2, Walls.KindOf(wall.Kind).Stone ? Walls.ThickOf(wall) : .4), Walls.KindOf(wall.Kind).Stone ? new XColor(138, 130, 116) : new XColor(104, 68, 40));
        foreach (var wall in ShownWalls) { var stone = Walls.KindOf(wall.Kind).Stone; foreach (var t in wall.Towers) DrawDot(new((float)t.X, (float)t.Z), (float)Math.Max(px * 3, stone ? 2.5 : 1), stone ? new XColor(158, 150, 134) : new XColor(104, 68, 40)); }
        return [];
    }
    private static XPoint At(WorldPoint p) => new((float)p.X, (float)p.Z);
    private void DrawStake(WallPiece piece)
    {
        if (piece.Part is { } part) { DrawWallPart(part, piece.Z); return; }
        StoneDone();
        if (StakeSheet() is not { } sheet) { batch!.Draw(whitePixel!, new XPoint((float)piece.X, (float)piece.Z), null, new XColor(104, 68, 40), 0, new XPoint(.5f, 1), new XPoint(.2f, 1.75f), SpriteEffects.None, 0); return; }
        batch!.Draw(sheet, new XPoint((float)piece.X, (float)piece.Z), new XRectangle(piece.Look * stakeWidth, 0, stakeWidth, stakeHeight), XColor.White, 0, new XPoint(stakeWidth / 2f, stakeFoot), stakeScale, SpriteEffects.None, 0);
    }
    private Texture2D? StakeSheet()
    {
        if (stakeSheet is not null || stakesMissing) return stakeSheet;
        var folder = Path.Combine(AppContext.BaseDirectory, "asset-packs", "walls-v1");
        try
        {
            using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "manifest.json"))); var cells = manifest.RootElement.GetProperty("sheets").GetProperty("palisade_stakes");
            (stakeWidth, stakeHeight, stakeFoot) = (cells.GetProperty("cellWidth").GetInt32(), cells.GetProperty("cellHeight").GetInt32(), cells.GetProperty("foot").GetInt32()); stakeScale = 1f / manifest.RootElement.GetProperty("pixelsPerMetre").GetInt32();
            using var stream = File.OpenRead(Path.Combine(folder, "palisade_stakes.png")); return stakeSheet = Texture2D.FromStream(device, stream);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or JsonException or KeyNotFoundException) { stakesMissing = true; return null; }
    }
    private void ClearWalls() { stakeSheet?.Dispose(); stakeSheet = null; stakesMissing = false; ClearCastle(); ClearForge(); }

    /// <summary>The line under the wall, its corners and the brush: only while walls are being made.</summary>
    private void DrawWallMarks(float px)
    {
        if (!wallMode || editRoom is not null) return;
        foreach (var wall in ShownWalls)
        {
            var chosen = wall.Id == selectedWallId; var color = chosen ? new XColor(255, 225, 120) : new XColor(255, 255, 255, 150);
            foreach (var (a, b) in Walls.Sides(wall)) DrawLine(At(a), At(b), Math.Max(px * (chosen ? 2.5f : 1.5f), .02f), color);
            foreach (var p in wall.Points) DrawDot(At(p), px * 5, new XColor(255, 230, 140));
        }
        if (WallErase || wallErasing) DrawCircleOutline(At(wallCursor), (float)WallEraser, Math.Max(px * 2, .02f), new XColor(255, 120, 110));
        else if (wallStroke is null) DrawDot(At(Walls.Near(walls, wallCursor, Walls.Joins) ?? wallCursor), px * 5, new XColor(150, 240, 160));
    }
    private void DrawDot(XPoint at, float radius, XColor color) => batch!.Draw(circle!, at, null, color, 0, new XPoint(CircleSize / 2f), radius * 2 / CircleSize, SpriteEffects.None, 0);

    private bool WallInput(IntPtr hwnd, int msg, XPoint world, float px)
    {
        const int WM_MOUSEMOVE = 0x0200, WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202, WM_RBUTTONDOWN = 0x0204, WM_RBUTTONUP = 0x0205;
        if (!wallMode || editRoom is not null || drawList is null) return false;
        var at = new WorldPoint { X = Math.Clamp(world.X, 0, drawList.Width), Z = Math.Clamp(world.Y, 0, drawList.Depth) }; wallCursor = at; renderDirty = true;
        switch (msg)
        {
            case WM_LBUTTONDOWN or WM_RBUTTONDOWN when wallStroke is null:
                if (WallTool.Length > 0 && msg == WM_LBUTTONDOWN)
                {
                    SetFocus(hwnd); if (Walls.Click(walls, at, WallTool, 1.5) is { Empty: false } put) WallsEdited?.Invoke(put); else WallRefused?.Invoke(WallTool); return true;
                }
                SetFocus(hwnd); SetCapture(hwnd); wallStroke = [at]; wallErasing = WallErase || msg == WM_RBUTTONDOWN;
                // The end of a wall is where the next one goes on from; with Alt, and at every other corner, the dot is dragged.
                wallCorner = wallErasing ? null : Walls.Corner(walls, at, px * 9);
                if (wallCorner is { } held && (GetKeyState(0x12) & 0x8000) == 0 && walls.Any(w => w.Closed != true && (w.Points[0] == held || w.Points[^1] == held))) wallCorner = null;
                if (wallErasing) { wallErased = [.. walls]; Wipe(at); }
                return true;
            case WM_MOUSEMOVE when wallStroke is { } stroke:
                var last = stroke[^1]; var far = Math.Sqrt(Math.Pow(at.X - last.X, 2) + Math.Pow(at.Z - last.Z, 2)); if (far < (wallErasing ? WallEraser * .2 : .15)) return true;
                if (wallErasing)
                {
                    // No gaps when the mouse is quick.
                    var steps = Math.Min(400, Math.Max(1, (int)Math.Ceiling(far / (WallEraser * .7))));
                    for (var i = 1; i <= steps; i++) Wipe(new() { X = last.X + (at.X - last.X) * i / steps, Z = last.Z + (at.Z - last.Z) * i / steps });
                }
                else wallEdit = wallCorner is { } corner ? Walls.Move(walls, corner, at) : Walls.Draw(walls, [.. stroke, at], WallKindId, WallEven, NewWallId);
                if (stroke.Count < 20000) stroke.Add(at); else stroke[^1] = at;
                wallsShown = wallErasing ? wallErased : wallEdit?.Over(walls); return true;
            case WM_LBUTTONUP or WM_RBUTTONUP when wallStroke is not null:
                ReleaseCapture(); var done = wallErasing ? Difference(walls, wallErased!) : wallEdit; DropWallStroke();
                if (done is { Empty: false }) WallsEdited?.Invoke(done); return true;
            default: return msg is WM_RBUTTONUP;
        }
        void Wipe(WorldPoint p) => wallErased = Walls.Erase(wallErased!, p.X, p.Z, WallEraser, NewWallId).Over(wallErased!);
    }
    private static WallEdit Difference(IReadOnlyList<WallLine> before, List<WallLine> after)
    {
        var old = before.ToDictionary(w => w.Id); var kept = after.Select(w => w.Id).ToHashSet();
        return new([.. after.Where(w => !ReferenceEquals(old.GetValueOrDefault(w.Id), w))], [.. old.Keys.Where(id => !kept.Contains(id))]);
    }
}
