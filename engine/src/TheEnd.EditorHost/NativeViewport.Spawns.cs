using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;

namespace TheEnd.EditorHost;

/// <summary>
/// Spawn layer of the viewport: renders Spawn Points (targets), Spawn Zones (areas) and Lairs,
/// allows selecting, moving, resizing radius, and authoring on the map with point or zone tools.
/// </summary>
public sealed partial class NativeViewport
{
    private List<SpawnSourceDefinition> spawnSources = [];
    // On only while a spawn tool from the panel is in hand: when it stayed on, every press on the map went here
    // and the terrain brush, selection and dragging never got it.
    private bool spawnMode;
    private bool showSpawnSources = true;
    private string spawnTool = "select"; // "select", "point", "zone"
    private string? selectedSpawnSourceId;
    private XPoint? spawnDragStart;
    private XPoint spawnCursor;
    private sealed record SpawnEdit(string Mode, XPoint Start, SpawnSourceDefinition Original);
    private SpawnEdit? spawnEdit;
    private SpawnSourceDefinition? spawnPreview;

    public event Action<SpawnSourceDefinition>? SpawnSourceCreated;
    public event Action<SpawnSourceDefinition>? SpawnSourceEdited;
    public event Action<string>? SpawnSourceSelected;

    public bool SpawnMode { get => spawnMode; set { spawnMode = value; spawnTool = "select"; spawnDragStart = null; spawnEdit = null; renderDirty = true; } }
    public bool ShowSpawnSources { get => showSpawnSources; set { showSpawnSources = value; renderDirty = true; } }

    public void SetSpawnSources(IEnumerable<SpawnSourceDefinition> list)
    {
        spawnSources = list.ToList();
        if (selectedSpawnSourceId is not null && spawnSources.All(s => s.Id != selectedSpawnSourceId))
            selectedSpawnSourceId = null;
        renderDirty = true;
    }

    public void SetSpawnTool(string tool)
    {
        SpawnMode = true;
        spawnTool = tool is "point" or "zone" ? tool : "select";
        if (child != IntPtr.Zero) SetFocus(child);
    }

    public void SelectSpawnSource(string? id)
    {
        selectedSpawnSourceId = id;
        renderDirty = true;
    }

    public static XColor SpawnColor(SpawnSourceDefinition sp) => sp.Kind switch
    {
        "lair" => new XColor(220, 38, 38),
        "point" => new XColor(251, 191, 36),
        _ => new XColor(245, 158, 11)
    };

    private void DrawSpawnSources(float px)
    {
        if (!showSpawnSources && !spawnMode && spawnTool == "select") return;
        var thin = Math.Max(px * 1.5f, .02f);

        foreach (var source in spawnSources)
        {
            var sp = spawnEdit is not null && source.Id == selectedSpawnSourceId ? spawnPreview ?? source : source;
            var color = SpawnColor(sp);
            var selected = sp.Id == selectedSpawnSourceId;
            var fill = color * (selected ? .35f : .16f);
            var line = selected ? thin * 2.5f : thin * 1.5f;

            if (sp.Kind == "point")
            {
                var r = (float)Math.Max(.6, sp.Radius > 0 ? sp.Radius : 1.0);
                batch!.Draw(circle!, new((float)sp.X, (float)sp.Z), null, fill, 0, new XPoint(CircleSize / 2f), new XPoint(r * 2 / CircleSize), SpriteEffects.None, 0);
                DrawCircleOutline(new((float)sp.X, (float)sp.Z), r, line, color);
                // Target crosshair
                DrawLine(new((float)sp.X - r * .7f, (float)sp.Z), new((float)sp.X + r * .7f, (float)sp.Z), line, color);
                DrawLine(new((float)sp.X, (float)sp.Z - r * .7f), new((float)sp.X, (float)sp.Z + r * .7f), line, color);
            }
            else
            {
                var r = (float)Math.Max(1.0, sp.Radius);
                batch!.Draw(circle!, new((float)sp.X, (float)sp.Z), null, fill, 0, new XPoint(CircleSize / 2f), new XPoint(r * 2 / CircleSize), SpriteEffects.None, 0);
                DrawCircleOutline(new((float)sp.X, (float)sp.Z), r, line, color);
                // Center crosshair
                DrawLine(new((float)sp.X - .5f, (float)sp.Z), new((float)sp.X + .5f, (float)sp.Z), line, color);
                DrawLine(new((float)sp.X, (float)sp.Z - .5f), new((float)sp.X, (float)sp.Z + .5f), line, color);
            }

            if (selected)
            {
                // Handles: center move handle and perimeter radius resize handle
                var centerHandle = new XPoint((float)sp.X, (float)sp.Z);
                var radiusHandle = new XPoint((float)(sp.X + sp.Radius), (float)sp.Z);
                var handleSize = new XPoint(Math.Max(px * 7, .06f) * 2 / CircleSize);
                batch!.Draw(circle!, centerHandle, null, new XColor(255, 230, 140), 0, new XPoint(CircleSize / 2f), handleSize, SpriteEffects.None, 0);
                if (sp.Kind != "point")
                {
                    batch!.Draw(circle!, radiusHandle, null, new XColor(255, 230, 140), 0, new XPoint(CircleSize / 2f), handleSize, SpriteEffects.None, 0);
                }
            }
        }

        // Active drawing draft
        if (spawnDragStart is { } start && spawnTool == "zone")
        {
            var draft = new XColor(255, 230, 140);
            var r = Math.Max(.5f, XPoint.Distance(start, spawnCursor));
            DrawCircleOutline(start, r, thin * 2, draft);
            batch!.Draw(circle!, start, null, draft * .2f, 0, new XPoint(CircleSize / 2f), new XPoint(r * 2 / CircleSize), SpriteEffects.None, 0);
        }
    }

    private static bool InsideSpawn(SpawnSourceDefinition sp, XPoint p)
    {
        var dist = Math.Sqrt(Math.Pow(sp.X - p.X, 2) + Math.Pow(sp.Z - p.Y, 2));
        var r = sp.Kind == "point" ? Math.Max(.8, sp.Radius) : Math.Max(1.0, sp.Radius);
        return dist <= r;
    }

    private bool SpawnSourceInput(IntPtr hwnd, int msg, XPoint world, float px)
    {
        const int WM_MOUSEMOVE = 0x0200, WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202, WM_RBUTTONDOWN = 0x0204;
        spawnCursor = world;

        if (msg == WM_RBUTTONDOWN)
        {
            if (!spawnMode && spawnTool == "select") return false;
            spawnDragStart = null;
            spawnMode = false;
            spawnTool = "select";
            renderDirty = true;
            return true;
        }

        if (spawnTool == "point")
        {
            if (msg == WM_MOUSEMOVE) { renderDirty = true; return false; }
            if (msg == WM_LBUTTONUP)
            {
                var newSource = new SpawnSourceDefinition
                {
                    Id = "spawn_" + Guid.NewGuid().ToString("N")[..8],
                    Name = $"Точка спавна {spawnSources.Count + 1}",
                    Kind = "point",
                    X = Math.Round(world.X, 2),
                    Z = Math.Round(world.Y, 2),
                    Radius = 1.0,
                    MaxAlive = 2,
                    CooldownSeconds = 45,
                    RespawnPolicy = "timed_respawn",
                    Entries = []
                };
                SpawnSourceCreated?.Invoke(newSource);
                spawnTool = "select"; spawnMode = false;
                renderDirty = true;
                return true;
            }
            return true;
        }

        if (spawnTool == "zone")
        {
            if (msg == WM_MOUSEMOVE) { renderDirty = true; return false; }
            if (msg == WM_LBUTTONDOWN)
            {
                SetFocus(hwnd);
                spawnDragStart = world;
                SetCapture(hwnd);
                renderDirty = true;
                return true;
            }
            if (msg == WM_LBUTTONUP && spawnDragStart is { } start)
            {
                ReleaseCapture();
                var r = Math.Max(2.0, Math.Round(XPoint.Distance(start, world), 2));
                var newSource = new SpawnSourceDefinition
                {
                    Id = "spawn_zone_" + Guid.NewGuid().ToString("N")[..8],
                    Name = $"Зона спавна {spawnSources.Count + 1}",
                    Kind = "zone",
                    X = Math.Round(start.X, 2),
                    Z = Math.Round(start.Y, 2),
                    Radius = r,
                    MaxAlive = 3,
                    CooldownSeconds = 60,
                    RespawnPolicy = "timed_respawn",
                    Entries = []
                };
                spawnDragStart = null;
                spawnTool = "select"; spawnMode = false;
                SpawnSourceCreated?.Invoke(newSource);
                renderDirty = true;
                return true;
            }
            return false;
        }

        // Selection & edit mode
        if (msg == WM_LBUTTONDOWN)
        {
            SetFocus(hwnd);
            var selected = spawnSources.FirstOrDefault(s => s.Id == selectedSpawnSourceId);
            var reach = Math.Max(px * 7, .06f) * 1.8f;
            if (selected is not null)
            {
                // Perimeter radius handle
                var radHandle = new XPoint((float)(selected.X + selected.Radius), (float)selected.Z);
                if (selected.Kind != "point" && XPoint.Distance(radHandle, world) <= reach)
                {
                    spawnEdit = new("radius", world, selected);
                    spawnPreview = selected;
                    SetCapture(hwnd);
                    return true;
                }
                // Center move handle or inside body
                if (XPoint.Distance(new((float)selected.X, (float)selected.Z), world) <= reach || InsideSpawn(selected, world))
                {
                    spawnEdit = new("move", world, selected);
                    spawnPreview = selected;
                    SetCapture(hwnd);
                    return true;
                }
            }

            var hit = showSpawnSources || spawnMode ? spawnSources.Where(s => InsideSpawn(s, world)).OrderBy(s => s.Radius).FirstOrDefault() : null;
            // Outside the spawn tool a press that hits no source belongs to the map: selection, the terrain brush, dragging.
            if (hit is null && !spawnMode) { if (selectedSpawnSourceId is not null) { selectedSpawnSourceId = null; renderDirty = true; } return false; }
            selectedSpawnSourceId = hit?.Id;
            SpawnSourceSelected?.Invoke(hit?.Id ?? "");
            renderDirty = true;
            return true;
        }

        if (spawnEdit is { } edit && msg == WM_MOUSEMOVE)
        {
            var o = edit.Original;
            var delta = world - edit.Start;
            spawnPreview = edit.Mode switch
            {
                "move" => o with { X = Math.Round(o.X + delta.X, 2), Z = Math.Round(o.Z + delta.Y, 2) },
                "radius" => o with { Radius = Math.Max(1.0, Math.Round(Math.Sqrt(Math.Pow(world.X - o.X, 2) + Math.Pow(world.Y - o.Z, 2)), 2)) },
                _ => o
            };
            renderDirty = true;
            return true;
        }

        if (spawnEdit is { } finished && msg == WM_LBUTTONUP)
        {
            ReleaseCapture();
            var result = spawnPreview;
            spawnEdit = null;
            spawnPreview = null;
            renderDirty = true;
            if (result is not null && !Equals(result, finished.Original))
                SpawnSourceEdited?.Invoke(result);
            return true;
        }

        return false;
    }
}

