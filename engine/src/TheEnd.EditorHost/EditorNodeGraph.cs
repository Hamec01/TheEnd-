using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace TheEnd.EditorHost;

public sealed class GraphNodeItem
{
    public required string Id { get; init; }
    public required string Title { get; set; }
    public string? Subtitle { get; set; }
    public string? Snippet { get; set; }
    public string? FallbackSnippet { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public bool IsStart { get; set; }
    public bool IsTerminal { get; set; }
    public List<string> Warnings { get; } = [];
    public List<GraphPortItem> Outputs { get; } = [];
    public object? Tag { get; set; }
}

public sealed class GraphPortItem
{
    public required string Id { get; init; }
    public required string Label { get; set; }
    public string? TargetNodeId { get; set; }
    public string? ActionSummary { get; set; }
    public bool HasConditions { get; set; }
    public bool HasEffects { get; set; }
    public bool IsBroken { get; set; }
    public object? Tag { get; set; }
}

/// <summary>Reusable WPF Node Graph Canvas with Pan, Zoom, Dragging, Bezier connections and Auto-Layout.</summary>
public sealed class NodeGraphControl : ContentControl
{
    private readonly Canvas mainCanvas = new() { Width = 10000, Height = 10000 };
    private readonly Canvas linksCanvas = new() { Width = 10000, Height = 10000, IsHitTestVisible = false };
    private readonly Canvas nodesCanvas = new() { Width = 10000, Height = 10000 };
    private readonly TransformGroup transformGroup = new();
    private readonly ScaleTransform scaleTransform = new(1.0, 1.0);
    private readonly TranslateTransform translateTransform = new(100.0, 100.0);

    private readonly List<GraphNodeItem> currentNodes = [];
    private readonly Dictionary<string, (Border Element, GraphNodeItem Data, List<FrameworkElement> PortElements)> nodeViews = new(StringComparer.Ordinal);
    private string? selectedNodeId;
    private string? searchQuery;

    // Pan state
    private bool isPanning;
    private Point panStartMouse;
    private Point panStartTranslate;

    // Drag node state
    private bool isDraggingNode;
    private GraphNodeItem? draggingNode;
    private Point dragStartMouse;
    private Point dragStartNodePos;

    private readonly TextBlock zoomText = new() { Text = "100%", Foreground = Ui.Muted, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 0) };

    public event Action<string>? NodeSelected;
    public event Action<string, double, double>? NodeMoved;
    public event Action<string>? NodeDoubleClicked;

    public string? SelectedNodeId => selectedNodeId;
    public double ZoomScale => scaleTransform.ScaleX;

    public NodeGraphControl()
    {
        Background = Ui.Background;
        ClipToBounds = true;
        Focusable = true;

        transformGroup.Children.Add(scaleTransform);
        transformGroup.Children.Add(translateTransform);
        mainCanvas.RenderTransform = transformGroup;

        mainCanvas.Children.Add(linksCanvas);
        mainCanvas.Children.Add(nodesCanvas);

        var rootGrid = new Grid();
        rootGrid.Children.Add(mainCanvas);

        // Overlay toolbar at bottom-left
        var toolbar = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(12),
            Background = Ui.Panel,
            BorderBrush = Ui.Border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(4)
        };
        var toolRow = new StackPanel { Orientation = Orientation.Horizontal };
        toolRow.Children.Add(Ui.Button("＋", () => Zoom(1.2), "Приблизить"));
        toolRow.Children.Add(Ui.Button("－", () => Zoom(1.0 / 1.2), "Отдалить"));
        toolRow.Children.Add(Ui.Button("1:1", ResetZoom, "Масштаб 100%"));
        toolRow.Children.Add(Ui.Button("⤢", ZoomToFit, "Вместить всё"));
        toolRow.Children.Add(Ui.Button("📐", AutoLayout, "Авто-расстановка"));
        toolRow.Children.Add(zoomText);
        toolbar.Child = toolRow;
        rootGrid.Children.Add(toolbar);

        Content = rootGrid;

        // Mouse handlers for pan & zoom
        MouseDown += OnRootMouseDown;
        MouseMove += OnRootMouseMove;
        MouseUp += OnRootMouseUp;
        MouseWheel += OnRootMouseWheel;
    }

    private void OnRootMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton is MouseButton.Right or MouseButton.Middle || (e.ChangedButton == MouseButton.Left && e.OriginalSource == mainCanvas))
        {
            isPanning = true;
            panStartMouse = e.GetPosition(this);
            panStartTranslate = new Point(translateTransform.X, translateTransform.Y);
            CaptureMouse();
            e.Handled = true;
        }
        else if (e.ChangedButton == MouseButton.Left && e.OriginalSource == mainCanvas)
        {
            SelectNode(null);
        }
    }

    private void OnRootMouseMove(object sender, MouseEventArgs e)
    {
        if (isPanning)
        {
            var cur = e.GetPosition(this);
            translateTransform.X = panStartTranslate.X + (cur.X - panStartMouse.X);
            translateTransform.Y = panStartTranslate.Y + (cur.Y - panStartMouse.Y);
            e.Handled = true;
        }
        else if (isDraggingNode && draggingNode is not null)
        {
            var cur = e.GetPosition(mainCanvas);
            draggingNode.X = dragStartNodePos.X + (cur.X - dragStartMouse.X);
            draggingNode.Y = dragStartNodePos.Y + (cur.Y - dragStartMouse.Y);
            if (nodeViews.TryGetValue(draggingNode.Id, out var view))
            {
                Canvas.SetLeft(view.Element, draggingNode.X);
                Canvas.SetTop(view.Element, draggingNode.Y);
            }
            RedrawLinks();
            e.Handled = true;
        }
    }

    private void OnRootMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (isPanning && e.ChangedButton is MouseButton.Right or MouseButton.Middle or MouseButton.Left)
        {
            isPanning = false;
            ReleaseMouseCapture();
            e.Handled = true;
        }
        if (isDraggingNode && e.ChangedButton == MouseButton.Left)
        {
            isDraggingNode = false;
            if (draggingNode is not null)
            {
                NodeMoved?.Invoke(draggingNode.Id, draggingNode.X, draggingNode.Y);
            }
            draggingNode = null;
            ReleaseMouseCapture();
            e.Handled = true;
        }
    }

    private void OnRootMouseWheel(object sender, MouseWheelEventArgs e)
    {
        var factor = e.Delta > 0 ? 1.15 : (1.0 / 1.15);
        Zoom(factor, e.GetPosition(this));
        e.Handled = true;
    }

    public void Zoom(double factor, Point? center = null)
    {
        var pos = center ?? new Point(ActualWidth * 0.5, ActualHeight * 0.5);
        var oldScale = scaleTransform.ScaleX;
        var newScale = Math.Clamp(oldScale * factor, 0.25, 2.5);
        if (Math.Abs(newScale - oldScale) < 0.001) return;

        var worldX = (pos.X - translateTransform.X) / oldScale;
        var worldY = (pos.Y - translateTransform.Y) / oldScale;

        scaleTransform.ScaleX = newScale;
        scaleTransform.ScaleY = newScale;
        translateTransform.X = pos.X - worldX * newScale;
        translateTransform.Y = pos.Y - worldY * newScale;

        zoomText.Text = $"{(int)Math.Round(newScale * 100)}%";
    }

    public void ResetZoom()
    {
        scaleTransform.ScaleX = 1.0;
        scaleTransform.ScaleY = 1.0;
        zoomText.Text = "100%";
    }

    public void SetNodes(IEnumerable<GraphNodeItem> nodes, string? selectId = null)
    {
        currentNodes.Clear();
        currentNodes.AddRange(nodes);
        nodesCanvas.Children.Clear();
        linksCanvas.Children.Clear();
        nodeViews.Clear();

        foreach (var n in currentNodes)
        {
            var card = BuildNodeCard(n);
            Canvas.SetLeft(card, n.X);
            Canvas.SetTop(card, n.Y);
            nodesCanvas.Children.Add(card);
        }

        SelectNode(selectId ?? selectedNodeId ?? currentNodes.FirstOrDefault()?.Id);
        HighlightQuery(searchQuery);

        // Schedule link drawing after WPF layout pass
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, RedrawLinks);
    }

    private Border BuildNodeCard(GraphNodeItem node)
    {
        var border = new Border
        {
            Width = 240,
            Background = Ui.Field,
            BorderBrush = node.IsStart ? Ui.Good : node.Warnings.Count > 0 ? Ui.Bad : Ui.Border,
            BorderThickness = new Thickness(node.Id == selectedNodeId ? 2.5 : node.IsStart ? 2 : 1),
            CornerRadius = new CornerRadius(5),
            Cursor = Cursors.Arrow,
            Tag = node.Id
        };

        var root = new StackPanel();
        border.Child = root;

        // Header bar (Draggable)
        var header = new Border
        {
            Background = Ui.Panel,
            CornerRadius = new CornerRadius(4, 4, 0, 0),
            Padding = new Thickness(6, 4, 6, 4),
            Cursor = Cursors.SizeAll
        };
        var headerRow = new DockPanel();
        header.Child = headerRow;

        // Speaker badge
        var speakerText = node.Subtitle ?? "NPC";
        var isPlayer = string.Equals(speakerText, "player", StringComparison.OrdinalIgnoreCase) || string.Equals(speakerText, "Игрок", StringComparison.OrdinalIgnoreCase);
        var speakerBadge = new Border
        {
            Background = isPlayer ? new SolidColorBrush(Color.FromArgb(40, 56, 189, 248)) : new SolidColorBrush(Color.FromArgb(40, 228, 180, 84)),
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(4, 1, 4, 1),
            Margin = new Thickness(0, 0, 6, 0)
        };
        speakerBadge.Child = new TextBlock
        {
            Text = isPlayer ? "Игрок" : "NPC",
            Foreground = isPlayer ? new SolidColorBrush(Color.FromRgb(56, 189, 248)) : Ui.Accent,
            FontSize = 10,
            FontWeight = FontWeights.Bold
        };
        DockPanel.SetDock(speakerBadge, Dock.Left);
        headerRow.Children.Add(speakerBadge);

        // Badges on right: [СТАРТ], [КОНЕЦ], ⚠
        if (node.IsStart)
        {
            var startBadge = new TextBlock { Text = "★ СТАРТ", Foreground = Ui.Good, FontSize = 10, FontWeight = FontWeights.Bold, Margin = new Thickness(4, 0, 0, 0) };
            DockPanel.SetDock(startBadge, Dock.Right);
            headerRow.Children.Add(startBadge);
        }
        else if (node.IsTerminal)
        {
            var endBadge = new TextBlock { Text = "⚑ КОНЕЦ", Foreground = Ui.Muted, FontSize = 10, Margin = new Thickness(4, 0, 0, 0) };
            DockPanel.SetDock(endBadge, Dock.Right);
            headerRow.Children.Add(endBadge);
        }

        if (node.Warnings.Count > 0)
        {
            var warnBadge = new TextBlock
            {
                Text = $"⚠ {node.Warnings.Count}",
                Foreground = Ui.Bad,
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(4, 0, 0, 0),
                ToolTip = string.Join(Environment.NewLine, node.Warnings)
            };
            DockPanel.SetDock(warnBadge, Dock.Right);
            headerRow.Children.Add(warnBadge);
        }

        var idText = new TextBlock
        {
            Text = node.Id,
            Foreground = Ui.Text,
            FontWeight = FontWeights.SemiBold,
            FontSize = 11,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        headerRow.Children.Add(idText);

        header.MouseLeftButtonDown += (s, e) =>
        {
            SelectNode(node.Id);
            isDraggingNode = true;
            draggingNode = node;
            dragStartMouse = e.GetPosition(mainCanvas);
            dragStartNodePos = new Point(node.X, node.Y);
            CaptureMouse();
            e.Handled = true;
        };
        header.MouseLeftButtonDown += (s, e) =>
        {
            if (e.ClickCount == 2)
            {
                NodeDoubleClicked?.Invoke(node.Id);
                e.Handled = true;
            }
        };
        root.Children.Add(header);

        // Body: Text Snippet
        var body = new StackPanel { Margin = new Thickness(6, 4, 6, 4) };
        var snippetText = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(node.Snippet) ? "— нет реплики —" : node.Snippet,
            Foreground = string.IsNullOrWhiteSpace(node.Snippet) ? Ui.Muted : Ui.Text,
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = 44,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        body.Children.Add(snippetText);

        if (!string.IsNullOrWhiteSpace(node.FallbackSnippet))
        {
            var fbText = new TextBlock
            {
                Text = $"↳ запасной: {node.FallbackSnippet}",
                Foreground = Ui.Muted,
                FontSize = 10,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 2, 0, 0)
            };
            body.Children.Add(fbText);
        }
        root.Children.Add(body);

        // Choices / Outgoing ports
        var portElements = new List<FrameworkElement>();
        if (node.Outputs.Count > 0)
        {
            var portStack = new StackPanel { Margin = new Thickness(4, 2, 4, 4) };
            for (var i = 0; i < node.Outputs.Count; i++)
            {
                var port = node.Outputs[i];
                var pRow = new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)),
                    CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(4, 2, 4, 2),
                    Margin = new Thickness(0, 1, 0, 1)
                };
                var pGrid = new DockPanel();
                pRow.Child = pGrid;

                var bullet = new Ellipse
                {
                    Width = 6,
                    Height = 6,
                    Fill = port.IsBroken ? Ui.Bad : port.HasConditions ? Ui.Accent : Ui.Good,
                    Margin = new Thickness(0, 0, 4, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                DockPanel.SetDock(bullet, Dock.Left);
                pGrid.Children.Add(bullet);

                var targetLabel = port.TargetNodeId is { Length: > 0 } tid
                    ? $"→ {tid}"
                    : (port.ActionSummary ?? "✕ конец");
                var targetText = new TextBlock
                {
                    Text = targetLabel,
                    Foreground = port.IsBroken ? Ui.Bad : Ui.Muted,
                    FontSize = 10,
                    FontWeight = FontWeights.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center
                };
                DockPanel.SetDock(targetText, Dock.Right);
                pGrid.Children.Add(targetText);

                var choiceLabel = new TextBlock
                {
                    Text = (port.HasConditions ? "🔒 " : "") + port.Label,
                    Foreground = Ui.Text,
                    FontSize = 10,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 4, 0)
                };
                pGrid.Children.Add(choiceLabel);

                portElements.Add(pRow);
                portStack.Children.Add(pRow);
            }
            root.Children.Add(portStack);
        }

        border.MouseLeftButtonDown += (s, e) =>
        {
            SelectNode(node.Id);
            e.Handled = true;
        };

        nodeViews[node.Id] = (border, node, portElements);
        return border;
    }

    public void SelectNode(string? nodeId, bool center = false)
    {
        selectedNodeId = nodeId;
        foreach (var (id, view) in nodeViews)
        {
            var isSel = id == selectedNodeId;
            view.Element.BorderBrush = isSel
                ? Ui.Accent
                : view.Data.IsStart
                    ? Ui.Good
                    : view.Data.Warnings.Count > 0
                        ? Ui.Bad
                        : Ui.Border;
            view.Element.BorderThickness = new Thickness(isSel ? 2.5 : view.Data.IsStart ? 2 : 1);
        }

        if (nodeId is not null)
        {
            NodeSelected?.Invoke(nodeId);
            if (center && nodeViews.TryGetValue(nodeId, out var v))
            {
                CenterOnNode(v.Data);
            }
        }
        RedrawLinks();
    }

    public void CenterOnNode(GraphNodeItem node)
    {
        var targetX = ActualWidth * 0.5 - (node.X + 120) * scaleTransform.ScaleX;
        var targetY = ActualHeight * 0.5 - (node.Y + 60) * scaleTransform.ScaleY;
        translateTransform.X = targetX;
        translateTransform.Y = targetY;
    }

    public void HighlightQuery(string? query)
    {
        searchQuery = query;
        if (string.IsNullOrWhiteSpace(query))
        {
            foreach (var view in nodeViews.Values) view.Element.Opacity = 1.0;
            return;
        }

        var q = query.Trim();
        var anyMatch = false;
        foreach (var (id, view) in nodeViews)
        {
            var matches = id.Contains(q, StringComparison.OrdinalIgnoreCase)
                || (view.Data.Title?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
                || (view.Data.Snippet?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
                || view.Data.Outputs.Any(o => o.Label.Contains(q, StringComparison.OrdinalIgnoreCase) || (o.TargetNodeId?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false));

            view.Element.Opacity = matches ? 1.0 : 0.35;
            if (matches && !anyMatch)
            {
                anyMatch = true;
                SelectNode(id, center: true);
            }
        }
    }

    public void RedrawLinks()
    {
        linksCanvas.Children.Clear();

        foreach (var (sourceId, sourceView) in nodeViews)
        {
            var sourceNode = sourceView.Data;
            var isSourceSelected = sourceId == selectedNodeId;

            for (var i = 0; i < sourceNode.Outputs.Count; i++)
            {
                var port = sourceNode.Outputs[i];
                if (string.IsNullOrEmpty(port.TargetNodeId)) continue;

                if (!nodeViews.TryGetValue(port.TargetNodeId, out var targetView))
                {
                    // Target node does not exist: draw broken stub link
                    DrawBrokenLink(sourceNode, i, sourceView.PortElements.ElementAtOrDefault(i));
                    continue;
                }

                var targetNode = targetView.Data;
                var isTargetSelected = targetNode.Id == selectedNodeId;
                var isLinkSelected = isSourceSelected || isTargetSelected;

                // Port right edge
                var portOffsetY = 40.0 + (i * 22.0) + 10.0;
                if (i < sourceView.PortElements.Count)
                {
                    var portElem = sourceView.PortElements[i];
                    var pt = portElem.TranslatePoint(new Point(portElem.ActualWidth, portElem.ActualHeight * 0.5), nodesCanvas);
                    if (!double.IsNaN(pt.X) && !double.IsNaN(pt.Y))
                    {
                        portOffsetY = pt.Y - sourceNode.Y;
                    }
                }

                var start = new Point(sourceNode.X + 240, sourceNode.Y + portOffsetY);
                var end = new Point(targetNode.X, targetNode.Y + 28);

                var brush = isLinkSelected
                    ? Ui.Accent
                    : sourceNode.IsStart
                        ? Ui.Good
                        : port.HasConditions
                            ? new SolidColorBrush(Color.FromRgb(210, 170, 90))
                            : new SolidColorBrush(Color.FromRgb(140, 140, 150));

                var thickness = isLinkSelected ? 2.5 : 1.75;

                DrawBezierLink(start, end, brush, thickness);
            }
        }
    }

    private void DrawBezierLink(Point start, Point end, Brush stroke, double thickness)
    {
        var dx = Math.Max(40.0, Math.Abs(end.X - start.X) * 0.5);
        if (end.X < start.X) dx = Math.Max(80.0, Math.Abs(end.X - start.X) * 0.7);

        var p1 = new Point(start.X + dx, start.Y);
        var p2 = new Point(end.X - dx, end.Y);

        var figure = new PathFigure { StartPoint = start, IsClosed = false };
        figure.Segments.Add(new BezierSegment(p1, p2, end, true));

        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);

        var path = new Path
        {
            Data = geometry,
            Stroke = stroke,
            StrokeThickness = thickness
        };
        linksCanvas.Children.Add(path);

        // Arrow head at end
        var arrow = new Polygon
        {
            Fill = stroke,
            Points =
            [
                new Point(end.X, end.Y),
                new Point(end.X - 8, end.Y - 4),
                new Point(end.X - 8, end.Y + 4)
            ]
        };
        linksCanvas.Children.Add(arrow);
    }

    private void DrawBrokenLink(GraphNodeItem sourceNode, int portIndex, FrameworkElement? portElem)
    {
        var portOffsetY = 40.0 + (portIndex * 22.0) + 10.0;
        if (portElem is not null)
        {
            var pt = portElem.TranslatePoint(new Point(portElem.ActualWidth, portElem.ActualHeight * 0.5), nodesCanvas);
            if (!double.IsNaN(pt.X) && !double.IsNaN(pt.Y)) portOffsetY = pt.Y - sourceNode.Y;
        }

        var start = new Point(sourceNode.X + 240, sourceNode.Y + portOffsetY);
        var end = new Point(start.X + 35, start.Y);

        var figure = new PathFigure { StartPoint = start, IsClosed = false };
        figure.Segments.Add(new LineSegment(end, true));
        var geom = new PathGeometry();
        geom.Figures.Add(figure);

        var path = new Path
        {
            Data = geom,
            Stroke = Ui.Bad,
            StrokeThickness = 2,
            StrokeDashArray = [3, 2]
        };
        linksCanvas.Children.Add(path);

        var cross = new TextBlock
        {
            Text = "✕",
            Foreground = Ui.Bad,
            FontSize = 11,
            FontWeight = FontWeights.Bold
        };
        Canvas.SetLeft(cross, end.X + 2);
        Canvas.SetTop(cross, end.Y - 8);
        linksCanvas.Children.Add(cross);
    }

    public void AutoLayout()
    {
        if (currentNodes.Count == 0) return;

        // BFS Layer assignment starting from Start node (or first node)
        var start = currentNodes.FirstOrDefault(n => n.IsStart) ?? currentNodes[0];
        var levels = new Dictionary<string, int>(StringComparer.Ordinal);
        var queue = new Queue<string>();

        levels[start.Id] = 0;
        queue.Enqueue(start.Id);

        while (queue.Count > 0)
        {
            var curId = queue.Dequeue();
            var curLvl = levels[curId];
            var cur = currentNodes.FirstOrDefault(n => n.Id == curId);
            if (cur is null) continue;

            foreach (var outPort in cur.Outputs)
            {
                if (!string.IsNullOrEmpty(outPort.TargetNodeId) && currentNodes.Any(n => n.Id == outPort.TargetNodeId))
                {
                    var targetId = outPort.TargetNodeId!;
                    if (!levels.TryGetValue(targetId, out var targetLvl) || targetLvl < curLvl + 1)
                    {
                        levels[targetId] = curLvl + 1;
                        queue.Enqueue(targetId);
                    }
                }
            }
        }

        // Any unreached nodes go to level max + 1
        var maxLevel = levels.Values.Count > 0 ? levels.Values.Max() : 0;
        foreach (var n in currentNodes)
        {
            if (!levels.ContainsKey(n.Id))
            {
                levels[n.Id] = maxLevel + 1;
            }
        }

        // Position nodes by column per level
        var grouped = currentNodes.GroupBy(n => levels[n.Id]).OrderBy(g => g.Key);
        foreach (var group in grouped)
        {
            var level = group.Key;
            var colX = 60.0 + (level * 320.0);
            var rowIdx = 0;
            foreach (var n in group)
            {
                n.X = colX;
                n.Y = 60.0 + (rowIdx * 200.0);
                rowIdx++;

                if (nodeViews.TryGetValue(n.Id, out var view))
                {
                    Canvas.SetLeft(view.Element, n.X);
                    Canvas.SetTop(view.Element, n.Y);
                }
            }
        }

        ZoomToFit();
        RedrawLinks();
    }

    public void ZoomToFit()
    {
        if (currentNodes.Count == 0 || ActualWidth <= 0 || ActualHeight <= 0) return;

        var minX = currentNodes.Min(n => n.X);
        var minY = currentNodes.Min(n => n.Y);
        var maxX = currentNodes.Max(n => n.X + 240);
        var maxY = currentNodes.Max(n => n.Y + 160);

        var boundsW = Math.Max(200, maxX - minX + 80);
        var boundsH = Math.Max(200, maxY - minY + 80);

        var scaleX = (ActualWidth - 60) / boundsW;
        var scaleY = (ActualHeight - 60) / boundsH;
        var newScale = Math.Clamp(Math.Min(scaleX, scaleY), 0.35, 1.25);

        scaleTransform.ScaleX = newScale;
        scaleTransform.ScaleY = newScale;

        translateTransform.X = (ActualWidth - (maxX - minX) * newScale) * 0.5 - (minX * newScale);
        translateTransform.Y = (ActualHeight - (maxY - minY) * newScale) * 0.5 - (minY * newScale);

        zoomText.Text = $"{(int)Math.Round(newScale * 100)}%";
    }
}

