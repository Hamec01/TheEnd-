using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;

namespace TheEnd.EditorHost;

/// <summary>
/// Zone layer of the map (rebuilt Zone Editor): every zone drawn over the world; in zone mode
/// draw rect/circle by dragging, polygons by clicks (Enter / double click / first point closes),
/// select a zone by clicking inside it, move it, drag its corner, radius or polygon vertices.
/// </summary>
public sealed partial class NativeViewport
{
    private List<ZoneDefinition> zones = [];
    private bool zoneMode;
    private bool showZones = true;
    private string zoneTool = "select";
    private string? selectedZoneId;
    private XPoint? zoneDragStart;
    private XPoint zoneCursor;
    private readonly List<XPoint> polygonDraft = [];
    private sealed record ZoneEdit(string Mode, int Vertex, XPoint Start, ZoneDefinition Original);
    private ZoneEdit? zoneEdit;
    private ZoneDefinition? zonePreview;
    /// <summary>New shape drawn on the map: (shape, centre, width, depth, radius, polygon points).</summary>
    public event Action<string, XPoint, double, double, double, IReadOnlyList<XPoint>>? ZoneDrawn;
    public event Action<ZoneDefinition>? ZoneEdited;
    public event Action<string>? ZoneSelected;
    public bool ZoneMode { get => zoneMode; set { zoneMode = value; zoneTool = "select"; polygonDraft.Clear(); zoneDragStart = null; zoneEdit = null; renderDirty = true; } }
    public bool ShowZones { get => showZones; set { showZones = value; renderDirty = true; } }
    public void SetZones(IEnumerable<ZoneDefinition> list) { zones = list.ToList(); if (selectedZoneId is not null && zones.All(z => z.Id != selectedZoneId)) selectedZoneId = null; renderDirty = true; }
    public void SetZoneTool(string tool) { ZoneMode = true; zoneTool = tool is "rect" or "circle" or "polygon" ? tool : "select"; if (child != IntPtr.Zero) SetFocus(child); }
    public void SelectZone(string? id) { selectedZoneId = id; renderDirty = true; }
    public void FocusPoint(double x, double z, double size)
    {
        if (drawList is null || child == IntPtr.Zero || !GetClientRect(child, out var rect) || rect.Right < 2) return;
        var fit = Math.Min(rect.Right / drawList.Width, rect.Bottom / drawList.Depth) * .94;
        zoom = Math.Clamp(Math.Min(rect.Right, rect.Bottom) * .6 / (fit * Math.Max(2, size)), .1, 4096);
        var scale = fit * zoom;
        pan = new((float)(rect.Right * .5 - (rect.Right - drawList.Width * scale) * .5 - x * scale), (float)(rect.Bottom * .5 - (rect.Bottom - drawList.Depth * scale) * .5 - z * scale));
        renderDirty = true;
    }

    public static XColor ZoneColor(ZoneDefinition zone)
    {
        if (zone.Color is { Length: 7 } hex) return new(Convert.ToInt32(hex[1..3], 16), Convert.ToInt32(hex[3..5], 16), Convert.ToInt32(hex[5..7], 16));
        return zone.Passability == "blocked" ? new(120, 120, 130) : zone.Type switch
        {
            "danger_area" or "dungeon" => new(230, 70, 60), "safe" or "rest" => new(90, 210, 120), "quest_area" or "event" or "random_event_area" => new(240, 190, 60),
            "city" or "settlement" or "kingdom_area" or "faction_area" => new(120, 150, 240), "locked" => new(200, 90, 200), "resource_area" or "profession" => new(160, 120, 70),
            _ => new(110, 200, 230)
        };
    }

    private void DrawZones(float px)
    {
        if (!showZones && !zoneMode) return;
        var thin = Math.Max(px * 1.5f, .02f);
        foreach (var source in zones)
        {
            var zone = zoneEdit is not null && source.Id == selectedZoneId ? zonePreview ?? source : source;
            var color = ZoneColor(zone); var selected = zone.Id == selectedZoneId;
            var fill = color * (selected ? .22f : .12f); var line = selected ? thin * 2.2f : thin;
            switch (zone.Shape)
            {
                case "circle":
                    batch!.Draw(circle!, new((float)zone.X, (float)zone.Z), null, fill, 0, new XPoint(CircleSize / 2f), new XPoint((float)(zone.Radius ?? 1) * 2 / CircleSize), SpriteEffects.None, 0);
                    DrawCircleOutline(new((float)zone.X, (float)zone.Z), (float)(zone.Radius ?? 1), line, color); break;
                case "rect":
                    var w = (float)(zone.Width ?? 1); var d = (float)(zone.Depth ?? 1);
                    batch!.Draw(whitePixel!, new((float)zone.X, (float)zone.Z), null, fill, 0, new XPoint(.5f), new XPoint(w, d), SpriteEffects.None, 0);
                    var c = RectCorners(zone); for (var i = 0; i < 4; i++) DrawLine(c[i], c[(i + 1) % 4], line, color); break;
                default:
                    var p = zone.Points.Select(v => new XPoint((float)v.X, (float)v.Z)).ToList();
                    FillPolygon(p, fill, px);
                    for (var i = 0; i < p.Count; i++) DrawLine(p[i], p[(i + 1) % p.Count], line, color); break;
            }
            if (selected && zoneMode) foreach (var handle in Handles(zone)) batch!.Draw(circle!, handle, null, new XColor(255, 230, 140), 0, new XPoint(CircleSize / 2f), new XPoint(Math.Max(px * 7, .06f) * 2 / CircleSize), SpriteEffects.None, 0);
        }
        // Shape being drawn.
        var draft = new XColor(255, 230, 140);
        if (zoneDragStart is { } start && zoneTool == "rect")
        {
            var a = start; var b = zoneCursor; var corners = new[] { a, new XPoint(b.X, a.Y), b, new XPoint(a.X, b.Y) };
            for (var i = 0; i < 4; i++) DrawLine(corners[i], corners[(i + 1) % 4], thin * 2, draft);
        }
        if (zoneDragStart is { } centre && zoneTool == "circle") DrawCircleOutline(centre, XPoint.Distance(centre, zoneCursor), thin * 2, draft);
        if (polygonDraft.Count > 0)
        {
            for (var i = 1; i < polygonDraft.Count; i++) DrawLine(polygonDraft[i - 1], polygonDraft[i], thin * 2, draft);
            DrawLine(polygonDraft[^1], zoneCursor, thin, draft * .7f);
            foreach (var v in polygonDraft) batch!.Draw(circle!, v, null, draft, 0, new XPoint(CircleSize / 2f), new XPoint(Math.Max(px * 6, .05f) * 2 / CircleSize), SpriteEffects.None, 0);
        }
    }
    /// <summary>Light scanline fill so polygon zones read as areas, not just outlines.</summary>
    private void FillPolygon(List<XPoint> points, XColor color, float px)
    {
        if (points.Count < 3) return;
        float minZ = points.Min(p => p.Y), maxZ = points.Max(p => p.Y), step = Math.Max(px * 3, (maxZ - minZ) / 300);
        for (var z = minZ + step / 2; z < maxZ; z += step)
        {
            var xs = new List<float>();
            for (int i = 0, j = points.Count - 1; i < points.Count; j = i++)
                if ((points[i].Y > z) != (points[j].Y > z)) xs.Add(points[i].X + (z - points[i].Y) / (points[j].Y - points[i].Y) * (points[j].X - points[i].X));
            xs.Sort();
            for (var k = 0; k + 1 < xs.Count; k += 2) batch!.Draw(whitePixel!, new XPoint(xs[k], z - step / 2), null, color, 0, XPoint.Zero, new XPoint(xs[k + 1] - xs[k], step), SpriteEffects.None, 0);
        }
    }
    private static XPoint[] RectCorners(ZoneDefinition z)
    {
        float x = (float)z.X, y = (float)z.Z, hw = (float)(z.Width ?? 1) / 2, hd = (float)(z.Depth ?? 1) / 2;
        return [new(x - hw, y - hd), new(x + hw, y - hd), new(x + hw, y + hd), new(x - hw, y + hd)];
    }
    private static List<XPoint> Handles(ZoneDefinition z) => z.Shape switch
    {
        "circle" => [new((float)(z.X + (z.Radius ?? 1)), (float)z.Z)],
        "rect" => [RectCorners(z)[2]],
        _ => z.Points.Select(v => new XPoint((float)v.X, (float)v.Z)).ToList()
    };
    private static bool Inside(ZoneDefinition z, XPoint p) => TheEnd.Runtime.Gameplay.GameWorld.Contains(z, p.X, p.Y);

    /// <summary>Zone-mode input. Returns true when consumed.</summary>
    private bool ZoneInput(IntPtr hwnd, int msg, XPoint world, float px)
    {
        if (!zoneMode) return false;
        const int WM_MOUSEMOVE = 0x0200, WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202, WM_LBUTTONDBLCLK = 0x0203, WM_RBUTTONDOWN = 0x0204;
        zoneCursor = world;
        if (msg == WM_RBUTTONDOWN) { polygonDraft.Clear(); zoneDragStart = null; zoneTool = "select"; renderDirty = true; return true; }
        if (zoneTool == "polygon")
        {
            if (msg == WM_MOUSEMOVE) { renderDirty = true; return false; }
            if (msg is WM_LBUTTONDOWN or WM_LBUTTONDBLCLK)
            {
                SetFocus(hwnd);
                var closes = polygonDraft.Count >= 3 && (msg == WM_LBUTTONDBLCLK || XPoint.Distance(world, polygonDraft[0]) <= Math.Max(px * 10, .3f));
                if (closes) { FinishPolygon(); return true; }
                polygonDraft.Add(world); renderDirty = true; return true;
            }
            return msg == WM_LBUTTONUP;
        }
        if (zoneTool is "rect" or "circle")
        {
            if (msg == WM_LBUTTONDOWN) { SetFocus(hwnd); SetCapture(hwnd); zoneDragStart = world; renderDirty = true; return true; }
            if (msg == WM_MOUSEMOVE) { renderDirty = true; return zoneDragStart is not null; }
            if (msg == WM_LBUTTONUP && zoneDragStart is { } start)
            {
                ReleaseCapture(); zoneDragStart = null; renderDirty = true;
                if (zoneTool == "rect")
                {
                    var w = Math.Abs(world.X - start.X); var d = Math.Abs(world.Y - start.Y);
                    if (w > .2 && d > .2) ZoneDrawn?.Invoke("rect", (start + world) / 2, w, d, 0, []);
                }
                else if (XPoint.Distance(start, world) > .2) ZoneDrawn?.Invoke("circle", start, 0, 0, XPoint.Distance(start, world), []);
                zoneTool = "select"; return true;
            }
            return false;
        }
        // Select / edit.
        if (msg == WM_LBUTTONDOWN)
        {
            SetFocus(hwnd);
            var selected = zones.FirstOrDefault(z => z.Id == selectedZoneId);
            var reach = Math.Max(px * 7, .06f) * 1.8f;
            if (selected is not null)
            {
                var handles = Handles(selected);
                var index = handles.FindIndex(h => XPoint.Distance(h, world) <= reach);
                if (index >= 0) { zoneEdit = new(selected.Shape == "polygon" ? "vertex" : "size", index, world, selected); zonePreview = selected; SetCapture(hwnd); return true; }
                if (Inside(selected, world)) { zoneEdit = new("move", -1, world, selected); zonePreview = selected; SetCapture(hwnd); return true; }
            }
            // Smaller zones win so nested areas stay clickable.
            var hit = zones.Where(z => Inside(z, world)).OrderBy(Area).FirstOrDefault();
            selectedZoneId = hit?.Id; ZoneSelected?.Invoke(hit?.Id ?? ""); renderDirty = true; return true;
        }
        if (zoneEdit is { } edit && msg == WM_MOUSEMOVE)
        {
            var o = edit.Original; var delta = world - edit.Start;
            zonePreview = edit.Mode switch
            {
                "move" => o with { X = Math.Round(o.X + delta.X, 3), Z = Math.Round(o.Z + delta.Y, 3), Points = o.Points.Select(v => new WorldPoint { X = Math.Round(v.X + delta.X, 3), Z = Math.Round(v.Z + delta.Y, 3) }).ToList() },
                "vertex" => o with { Points = o.Points.Select((v, i) => i == edit.Vertex ? new WorldPoint { X = Math.Round(world.X, 3), Z = Math.Round(world.Y, 3) } : v).ToList() },
                _ when o.Shape == "circle" => o with { Radius = Math.Max(.2, Math.Round(Math.Sqrt(Math.Pow(world.X - o.X, 2) + Math.Pow(world.Y - o.Z, 2)), 3)) },
                _ => o with { Width = Math.Max(.2, Math.Round(Math.Abs(world.X - o.X) * 2, 3)), Depth = Math.Max(.2, Math.Round(Math.Abs(world.Y - o.Z) * 2, 3)) }
            };
            renderDirty = true; return true;
        }
        if (zoneEdit is { } finished && msg == WM_LBUTTONUP)
        {
            ReleaseCapture(); var result = zonePreview; zoneEdit = null; zonePreview = null; renderDirty = true;
            if (result is not null && !Equals(result, finished.Original)) ZoneEdited?.Invoke(result);
            return true;
        }
        return false;
    }
    private static double Area(ZoneDefinition z) => z.Shape switch
    {
        "circle" => Math.PI * Math.Pow(z.Radius ?? 1, 2), "rect" => (z.Width ?? 1) * (z.Depth ?? 1),
        _ => Math.Abs(z.Points.Select((p, i) => p.X * z.Points[(i + 1) % z.Points.Count].Z - z.Points[(i + 1) % z.Points.Count].X * p.Z).Sum() / 2)
    };
    private void FinishPolygon()
    {
        if (polygonDraft.Count >= 3)
        {
            var centre = new XPoint(polygonDraft.Average(p => p.X), polygonDraft.Average(p => p.Y));
            ZoneDrawn?.Invoke("polygon", centre, 0, 0, 0, polygonDraft.ToList());
        }
        polygonDraft.Clear(); zoneTool = "select"; renderDirty = true;
    }
    /// <summary>Enter closes the polygon, Esc drops it (called from key handling).</summary>
    private bool ZoneKey(int key)
    {
        if (!zoneMode || polygonDraft.Count == 0) return false;
        if (key == 0x0D) { FinishPolygon(); return true; }
        if (key == 0x1B) { polygonDraft.Clear(); zoneTool = "select"; renderDirty = true; return true; }
        return false;
    }
}
