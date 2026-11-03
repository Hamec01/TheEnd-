using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using TheEnd.Contracts;
using TheEnd.Runtime;

namespace TheEnd.WorldLab;

/// <summary>Temporary native orthographic adapter. No gameplay rules live here.</summary>
public sealed class MapView(Func<WorldScene> getScene, Func<WorldPoint?> getPlayer, WorldArt art, Func<bool> showNavigation) : FrameworkElement
{
    public event Action<WorldPoint>? GroundDown;
    public event Action<WorldPoint>? GroundMove;
    public event Action? StrokeEnd;
    private double zoom = 1;
    private Vector pan;
    private Point? panStart;
    private bool stroke;
    private readonly Dictionary<string, SolidColorBrush> brushes = new();
    public void ResetCamera() { zoom = 1; pan = default; InvalidateVisual(); }
    private SolidColorBrush B(string color)
    {
        if (!brushes.TryGetValue(color, out var brush))
        { brush = new((Color)ColorConverter.ConvertFromString(color)); brush.Freeze(); brushes[color] = brush; }
        return brush;
    }
    private double Unit => Math.Max(2, Math.Round(Math.Max(ActualWidth / getScene().Width, ActualHeight / getScene().Depth) * zoom));
    private Point Project(double x, double z) => new(Math.Round((ActualWidth - getScene().Width * Unit) * .5 + pan.X) + x * Unit,
        Math.Round((ActualHeight - getScene().Depth * Unit) * .5 + pan.Y) + z * Unit);
    private WorldPoint? Pick(Point p)
    {
        var scene = getScene();
        var origin = Project(0, 0);
        var x = (p.X - origin.X) / Unit; var z = (p.Y - origin.Y) / Unit;
        return x >= 0 && z >= 0 && x < scene.Width && z < scene.Depth ? new WorldPoint(x, z) : null;
    }
    private static void Polygon(DrawingContext dc, Brush fill, Pen? pen, params Point[] points)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        { context.BeginFigure(points[0], true, true); context.PolyLineTo(points.Skip(1).ToArray(), true, false); }
        geometry.Freeze(); dc.DrawGeometry(fill, pen, geometry);
    }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        Focusable = true; ClipToBounds = true;
        dc.DrawRectangle(B("#111B20"), null, new Rect(RenderSize));
        var scene = getScene(); var u = Unit;
        for (var z = 0; z < scene.Depth; z++)
            for (var x = 0; x < scene.Width; x++)
            {
                var kind = scene.Terrain[z * scene.Width + x];
                var alternate = (x + z) % 2 == 0;
                var color = kind switch
                {
                    TerrainKind.Grass => alternate ? "#527B53" : "#567F56",
                    TerrainKind.Sand => alternate ? "#D5BB7C" : "#DDC587",
                    TerrainKind.Sea => alternate ? "#275870" : "#295D77",
                    _ => alternate ? "#408FA3" : "#4597AB"
                };
                var assetId = scene.SurfaceAssets[z * scene.Width + x];
                if (assetId is not null)
                {
                    var origin = Project(x, z);
                    dc.PushTransform(new MatrixTransform(u, 0, 0, u, origin.X, origin.Y));
                    var span = art.Library.Assets[assetId].MaterialTileSpan;
                    dc.PushClip(new RectangleGeometry(new Rect(0, 0, 1, 1)));
                    dc.DrawImage(art.Image(assetId), new Rect(-(x % span), -(z % span), span, span)); dc.Pop(); dc.Pop();
                }
                else Polygon(dc, B(color), null, Project(x, z), Project(x + 1, z), Project(x + 1, z + 1), Project(x, z + 1));
                if (assetId is null && kind is TerrainKind.Sea or TerrainKind.River)
                {
                    var p = Project(x + .5, z + .5);
                    dc.DrawLine(new Pen(B("#7FB3BB"), .7), new(p.X - u * .25, p.Y), new(p.X + u * .25, p.Y));
                }
            }
        if (showNavigation()) DrawNavigation(dc, scene);
        var player = getPlayer();
        var drawables = scene.Props.Select(p => (Position: p.Position, Prop: (WorldProp?)p)).ToList();
        drawables.Add((player ?? scene.Spawn, null));
        foreach (var item in drawables.OrderBy(p => p.Position.Z).ThenBy(p => p.Position.X))
        {
            var p = Project(item.Position.X, item.Position.Z);
            dc.DrawEllipse(B("#354A3C"), null, new(p.X, p.Y + u * .13), u * .5, u * .18);
            if (item.Prop is null)
            {
                dc.DrawEllipse(B(player is null ? "#E7C263" : "#F3E1B4"), new Pen(B("#18292B"), 2), new(p.X, p.Y - u * .35), u * .25, u * .4);
                dc.DrawEllipse(B("#FFF1CF"), null, new(p.X, p.Y - u * .9), u * .2, u * .2);
            }
            else if (item.Prop.VisualAssetId is { } id)
            {
                var definition = art.Library.Assets[id]; var image = art.Image(id);
                var width = u * definition.WorldWidth; var height = width * image.PixelHeight / image.PixelWidth;
                dc.DrawImage(image, new Rect(p.X - definition.Pivot[0] / image.PixelWidth * width, p.Y - definition.Pivot[1] / image.PixelHeight * height, width, height));
            }
            else if (item.Prop.Kind == PropKind.Tree)
            {
                dc.DrawRectangle(B("#755342"), null, new Rect(p.X - u * .1, p.Y - u * .8, u * .2, u * .9));
                Polygon(dc, B("#244E3D"), null, new(p.X - u * .72, p.Y - u * .35), new(p.X, p.Y - u * 2), new(p.X + u * .72, p.Y - u * .35));
                Polygon(dc, B("#36725A"), null, new(p.X - u * .55, p.Y - u * .9), new(p.X, p.Y - u * 2), new(p.X, p.Y - u * .6));
            }
            else if (item.Prop.Kind == PropKind.Mountain)
            {
                Polygon(dc, B("#7B8790"), null, new(p.X - u * 1.2, p.Y), new(p.X, p.Y - u * 2.7), new(p.X + u * 1.2, p.Y));
                Polygon(dc, B("#586875"), null, new(p.X, p.Y), new(p.X, p.Y - u * 2.7), new(p.X + u * 1.2, p.Y));
                Polygon(dc, B("#DBE5DD"), null, new(p.X - u * .35, p.Y - u * 1.9), new(p.X, p.Y - u * 2.7), new(p.X + u * .35, p.Y - u * 1.9));
            }
            else dc.DrawEllipse(B("#91948C"), new Pen(B("#5D685F"), 1), new(p.X, p.Y - u * .2), u * .4, u * .35);
        }
    }
    private void DrawNavigation(DrawingContext dc, WorldScene scene)
    {
        string Color(NavigationCell type) => type switch
        {
            NavigationCell.Walkable => "#608CC284", NavigationCell.Blocked => "#A0C0702A", NavigationCell.Impassable => "#B0CC4444",
            NavigationCell.Water => "#A04A7CDB", NavigationCell.Swamp => "#90628048", NavigationCell.Sand => "#90CEAA5E",
            NavigationCell.Road => "#90F3D186", NavigationCell.Danger => "#A0D35B35", _ => "#9054B275"
        };
        void Cell(double x, double z, double width, double depth, NavigationCell type) => Polygon(dc, B(Color(type)), null,
            Project(x, z), Project(x + width, z), Project(x + width, z + depth), Project(x, z + depth));
        // Preserve source resolution in the overlay; do not merge imported cells into coarse visual tiles.
        foreach (var region in scene.Regions)
        {
            var grid = region.GridSize ?? 256;
            foreach (var cell in region.Cells) Cell((double)cell.X / grid * scene.Width, (double)cell.Y / grid * scene.Depth, (double)scene.Width / grid, (double)scene.Depth / grid, region.Type);
        }
        for (var z = 0; z < scene.Depth; z++)
            for (var x = 0; x < scene.Width; x++)
            {
                var type = scene.Navigation[z * scene.Width + x];
                if (type != NavigationCell.Automatic) Cell(x, z, 1, 1, type);
            }
        foreach (var cell in scene.NavigationOverrides)
            Cell((double)cell.X / RegionRaster.Resolution * scene.Width, (double)cell.Y / RegionRaster.Resolution * scene.Depth,
                (double)scene.Width / RegionRaster.Resolution, (double)scene.Depth / RegionRaster.Resolution, cell.Type);
    }
    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        Focus();
        if (e.ChangedButton == MouseButton.Right) { panStart = e.GetPosition(this); CaptureMouse(); }
        if (e.ChangedButton == MouseButton.Left && Pick(e.GetPosition(this)) is { } cell)
        { stroke = true; CaptureMouse(); GroundDown?.Invoke(cell); }
        e.Handled = true;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        if (panStart is { } previous) { pan += p - previous; panStart = p; InvalidateVisual(); }
        else if (stroke && Pick(p) is { } cell) GroundMove?.Invoke(cell);
    }
    protected override void OnMouseUp(MouseButtonEventArgs e) { panStart = null; stroke = false; ReleaseMouseCapture(); StrokeEnd?.Invoke(); }
    protected override void OnLostMouseCapture(MouseEventArgs e) { panStart = null; stroke = false; StrokeEnd?.Invoke(); }
    protected override void OnMouseWheel(MouseWheelEventArgs e) { zoom = Math.Clamp(zoom * (e.Delta > 0 ? 1.15 : 1 / 1.15), .4, 4); InvalidateVisual(); e.Handled = true; }
}
