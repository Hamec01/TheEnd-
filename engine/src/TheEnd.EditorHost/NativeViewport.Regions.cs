using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;

namespace TheEnd.EditorHost;

/// <summary>
/// The author's regions on the map. An open region is all one sees: the rest is covered and takes no clicks. While the regions are shown a click
/// opens one; while their borders are edited the points are dragged, for all neighbours at once.
/// </summary>
public sealed partial class NativeViewport
{
    private List<MapRegion> regions = [];
    private MapRegion? openRegion;
    private bool regionsShown, bordersEdited;
    private string? regionHover;
    private WorldPoint? borderPoint;
    private List<MapRegion>? borderPreview;
    private readonly Dictionary<string, (double Zoom, XPoint Pan)> regionCameras = new(StringComparer.Ordinal);
    private string? regionsProject;
    private bool pendingRegion;
    private (double Zoom, XPoint Pan)? beforeShown;
    public event Action<string>? RegionClicked;
    public event Action<List<MapRegion>, string>? RegionsEdited;
    /// <summary>A click on the covered part of the map.</summary>
    public event Action? RegionLeft;
    public event Action? RegionsClosed;

    public void SetRegions(string? projectId, IReadOnlyList<MapRegion> all, MapRegion? open, bool shown, bool borders)
    {
        if (projectId != regionsProject) { regionsProject = projectId; regionCameras.Clear(); openRegion = null; }
        var before = openRegion; regions = [.. all]; openRegion = open; renderDirty = true; shownSprites = null;
        if (regionsShown != shown || bordersEdited != borders || before?.Id != open?.Id) { regionHover = null; borderPoint = null; borderPreview = null; }
        var turned = regionsShown != shown; regionsShown = shown; bordersEdited = shown && borders;
        if (before?.Id == open?.Id)
        {
            // To choose, one must see all the parts; without a choice made the camera goes back to the work.
            if (turned && shown) { beforeShown = (zoom, pan); ResetCamera(); } else if (turned && beforeShown is { } work) { (zoom, pan) = work; beforeShown = null; }
            return;
        }
        beforeShown = null;
        objectTransform = null; terrainDrag = null; marqueeStart = marqueeEnd = null; marqueeClick = null;
        // Up again the camera is where the author left it; a region just opened is seen whole.
        var up = open is null || before is not null && Above(before).Contains(open.Id);
        if (!up) regionCameras[before?.Id ?? ""] = (zoom, pan);
        if (up && regionCameras.Remove(open?.Id ?? "", out var left)) (zoom, pan) = left; else if (open is null) ResetCamera(); else FrameRegion();
    }
    private HashSet<string> Above(MapRegion region)
    {
        var way = new HashSet<string>(StringComparer.Ordinal);
        for (var at = region.ParentId; at is not null && way.Add(at); at = regions.Find(r => r.Id == at)?.ParentId) { }
        return way;
    }
    private void FrameRegion()
    {
        pendingRegion = child == IntPtr.Zero || !GetClientRect(child, out var rect) || rect.Right < 2 || rect.Bottom < 2; if (pendingRegion || openRegion is null || drawList is null) return;
        GetClientRect(child, out rect); (zoom, pan) = RegionCamera(rect.Right, rect.Bottom, openRegion); renderDirty = true;
    }
    private (double Zoom, XPoint Pan) RegionCamera(int width, int height, MapRegion region)
    {
        var box = MapRegions.Box(region); var fit = Fit(width, height);
        var near = Math.Clamp(Math.Min(width / Math.Max(4, box.Right - box.Left), height / Math.Max(4, box.Bottom - box.Top)) * .94 / fit, .1, 4096); var scale = fit * near; var (x, y) = Origin(width, height, scale);
        return (near, new((float)(width * .5 - x - (box.Left + box.Right) / 2 * scale), (float)(height * .5 - y - (box.Top + box.Bottom) / 2 * scale)));
    }
    private bool InRegion(double x, double z) => openRegion is null || editRoom is not null || MapRegions.Contains(openRegion, x, z);
    /// <summary>The parts one may choose now: those inside the open region, or the biggest.</summary>
    private List<MapRegion> ChosenRegions => (borderPreview ?? regions).FindAll(r => r.ParentId == openRegion?.Id);

    // ---------- Drawing ----------
    private static XColor RegionColour(MapRegion r) => r.Color is { Length: 7 } hex ? new(Convert.ToInt32(hex[1..3], 16), Convert.ToInt32(hex[3..5], 16), Convert.ToInt32(hex[5..7], 16)) : new(230, 200, 120);
    private static List<XPoint> Outline(MapRegion r) => [.. r.Points.Select(p => new XPoint((float)p.X, (float)p.Z))];
    /// <summary>Goes over everything that belongs to the world, before the marks of what the author holds.</summary>
    private void DrawRegions(Matrix camera, int width, int height)
    {
        if (editRoom is not null || drawList is null) return;
        var px = (float)(1 / Math.Abs(camera.M11));
        if (openRegion is { } open)
        {
            open = borderPreview?.Find(r => r.Id == open.Id) ?? open; var line = Outline(open); CoverOutside(line, camera, width, height, px);
            for (var i = 0; i < line.Count; i++) DrawLine(line[i], line[(i + 1) % line.Count], px * 3, new XColor(255, 226, 150, 230));
        }
        if (!regionsShown) return;
        var shown = ChosenRegions;
        foreach (var r in shown)
        {
            var line = Outline(r); var colour = RegionColour(r); var under = r.Id == regionHover && !bordersEdited;
            FillPolygon(line, colour * (under ? .5f : .24f), px);
            for (var i = 0; i < line.Count; i++) { DrawLine(line[i], line[(i + 1) % line.Count], px * (under ? 7 : 5), new XColor(20, 24, 28, 190)); }
        }
        foreach (var r in shown) { var line = Outline(r); for (var i = 0; i < line.Count; i++) DrawLine(line[i], line[(i + 1) % line.Count], px * (r.Id == regionHover ? 4 : 2.5f), new XColor(255, 240, 205)); }
        if (!bordersEdited) return;
        foreach (var p in shown.SelectMany(r => r.Points).DistinctBy(p => (p.X, p.Z)))
        {
            var held = borderPoint is { } h && h.X == p.X && h.Z == p.Z; var at = new XPoint((float)p.X, (float)p.Z);
            batch!.Draw(circle!, at, null, new XColor(20, 24, 28), 0, new XPoint(CircleSize / 2f), new XPoint(px * (held ? 20 : 15) / CircleSize), SpriteEffects.None, 0);
            batch.Draw(circle!, at, null, held ? new XColor(255, 255, 255) : new XColor(255, 214, 90), 0, new XPoint(CircleSize / 2f), new XPoint(px * (held ? 15 : 10) / CircleSize), SpriteEffects.None, 0);
        }
    }
    /// <summary>Covers what is on the screen and outside the border, line by line.</summary>
    private void CoverOutside(List<XPoint> border, Matrix camera, int width, int height, float px)
    {
        var inverse = Matrix.Invert(camera); var from = XPoint.Transform(XPoint.Zero, inverse); var to = XPoint.Transform(new XPoint(width, height), inverse); var dark = new XColor(21, 35, 37); var xs = new List<float>();
        void Bar(float a, float b, float top, float high) { a = Math.Max(a, from.X); b = Math.Min(b, to.X); if (b > a) batch!.Draw(whitePixel!, new XPoint(a, top), null, dark, 0, XPoint.Zero, new XPoint(b - a, high), SpriteEffects.None, 0); }
        float first = Math.Clamp(border.Min(p => p.Y), from.Y, to.Y), last = Math.Clamp(border.Max(p => p.Y), from.Y, to.Y);
        Bar(from.X, to.X, from.Y, first - from.Y); Bar(from.X, to.X, last, to.Y - last);
        var rows = (int)Math.Ceiling((last - first) / px);
        for (var row = 0; row < rows; row++)
        {
            var top = first + row * px; var z = top + px / 2; xs.Clear();
            for (int i = 0, j = border.Count - 1; i < border.Count; j = i++)
                if ((border[i].Y > z) != (border[j].Y > z)) xs.Add(border[i].X + (z - border[i].Y) / (border[j].Y - border[i].Y) * (border[j].X - border[i].X));
            xs.Sort(); var at = from.X;
            for (var k = 0; k + 1 < xs.Count; k += 2) { Bar(at, xs[k], top, px * 1.05f); at = xs[k + 1]; }
            Bar(at, to.X, top, px * 1.05f);
        }
    }
    private void DrawRegionNames(Matrix camera, int width, int height)
    {
        if (!regionsShown || editRoom is not null || drawList is null) return;
        batch!.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied);
        foreach (var r in ChosenRegions)
        {
            var at = XPoint.Transform(Middle(r), camera); if (at.X < 0 || at.Y < 0 || at.X > width || at.Y > height) continue;
            Words(r.Name, r.Id == regionHover ? 21 : 18, at, new XColor(255, 250, 235));
        }
        batch.End();
    }
    /// <summary>A place for the name well inside the border, however bent it is.</summary>
    private static XPoint Middle(MapRegion r)
    {
        var box = MapRegions.Box(r); var line = r.Points; (double Room, double X, double Z) best = (-1, line[0].X, line[0].Z);
        for (var i = 1; i < 16; i++) for (var j = 1; j < 16; j++)
        {
            double x = box.Left + (box.Right - box.Left) * i / 16, z = box.Top + (box.Bottom - box.Top) * j / 16; if (!MapRegions.Contains(r, x, z)) continue;
            var room = double.MaxValue; for (var k = 0; k < line.Count; k++) room = Math.Min(room, ToEdge(line[k], line[(k + 1) % line.Count], x, z).Away); if (room > best.Room) best = (room, x, z);
        }
        return new((float)best.X, (float)best.Z);
    }
    private static (double Away, double X, double Z) ToEdge(WorldPoint a, WorldPoint b, double x, double z)
    {
        double dx = b.X - a.X, dz = b.Z - a.Z, long2 = dx * dx + dz * dz, t = long2 == 0 ? 0 : Math.Clamp(((x - a.X) * dx + (z - a.Z) * dz) / long2, 0, 1), px = a.X + t * dx, pz = a.Z + t * dz;
        return (Math.Sqrt((x - px) * (x - px) + (z - pz) * (z - pz)), px, pz);
    }

    // ---------- Mouse ----------
    /// <summary>True when the press belongs to the regions and no tool may have it.</summary>
    private bool RegionInput(IntPtr hwnd, int msg, XPoint world, float px)
    {
        const int WM_MOUSEMOVE = 0x0200, WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202, WM_LBUTTONDBLCLK = 0x0203, WM_RBUTTONDOWN = 0x0204;
        if (editRoom is not null || drawList is null) return false;
        if (!regionsShown)
        {
            if (openRegion is null || msg is not (WM_LBUTTONDOWN or WM_LBUTTONDBLCLK) || MapRegions.Contains(openRegion, world.X, world.Y)) return false;
            SetFocus(hwnd); RegionLeft?.Invoke(); return true;
        }
        if (!bordersEdited)
        {
            var over = ChosenRegions.Find(r => MapRegions.Contains(r, world.X, world.Y))?.Id;
            if (msg == WM_MOUSEMOVE) { if (over != regionHover) { regionHover = over; renderDirty = true; } return false; }
            if (msg == WM_LBUTTONDOWN) { SetFocus(hwnd); if (over is not null) RegionClicked?.Invoke(over); return true; }
            return msg is WM_LBUTTONUP or WM_LBUTTONDBLCLK or WM_RBUTTONDOWN;
        }
        var shown = ChosenRegions; var reach = px * 11;
        WorldPoint? Near() => shown.SelectMany(r => r.Points).Select(p => (Point: p, Away: Math.Sqrt(Math.Pow(p.X - world.X, 2) + Math.Pow(p.Z - world.Y, 2)))).Where(p => p.Away <= reach).OrderBy(p => p.Away).Select(p => p.Point).FirstOrDefault();
        switch (msg)
        {
            case WM_LBUTTONDOWN or WM_LBUTTONDBLCLK:
                SetFocus(hwnd); borderPreview = null; borderPoint = Near();
                if (borderPoint is null)
                {
                    // On the line itself a new point is made, and is in the hand at once.
                    var edge = shown.SelectMany(r => r.Points.Select((p, i) => (A: p, B: r.Points[(i + 1) % r.Points.Count]))).Select(e => (e.A, e.B, Foot: ToEdge(e.A, e.B, world.X, world.Y))).OrderBy(e => e.Foot.Away).FirstOrDefault();
                    if (edge.A is null || edge.Foot.Away > reach) return true;
                    borderPoint = new() { X = Math.Round(edge.Foot.X, 1), Z = Math.Round(edge.Foot.Z, 1) }; borderPreview = MapRegions.SplitEdge(regions, edge.A, edge.B, borderPoint);
                }
                SetCapture(hwnd); renderDirty = true; return true;
            case WM_MOUSEMOVE when borderPoint is { } held:
                var to = new WorldPoint { X = Math.Round(Math.Clamp(world.X, 0, drawList.Width), 1), Z = Math.Round(Math.Clamp(world.Y, 0, drawList.Depth), 1) };
                // Two points in one place could never be parted again.
                if ((to.X != held.X || to.Z != held.Z) && !regions.Exists(r => r.Points.Exists(p => p.X == to.X && p.Z == to.Z))) { borderPreview = MapRegions.MovePoint(borderPreview ?? regions, held, to); borderPoint = to; renderDirty = true; }
                return true;
            case WM_LBUTTONUP:
                var made = borderPreview; borderPoint = null; borderPreview = null; ReleaseCapture(); renderDirty = true;
                if (made is not null) RegionsEdited?.Invoke(made, "Граница сдвинута."); return true;
            case WM_RBUTTONDOWN:
                if (borderPoint is not null) { borderPoint = null; borderPreview = null; ReleaseCapture(); renderDirty = true; return true; }
                if (Near() is { } gone) RegionsEdited?.Invoke(MapRegions.RemovePoint(regions, gone) ?? [], "Точка границы убрана."); return true;
        }
        return false;
    }
}
