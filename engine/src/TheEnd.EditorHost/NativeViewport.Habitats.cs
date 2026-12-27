using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;

namespace TheEnd.EditorHost;

/// <summary>
/// Lands of animals on the map. In the habitat mode the left button paints the chosen land, the right one wipes it out: either the whole range or
/// the spawn land inside it, where they appear and have their den. One stroke is one step of Undo.
/// </summary>
public sealed partial class NativeViewport
{
    private List<HabitatDefinition> habitats = []; private bool habitatMode; private string? selectedHabitatId;
    private List<CellRun>? habitatStroke; private bool habitatErasing; private XPoint habitatCursor, habitatLast;
    /// <summary>A stroke is done: which land (null when none is chosen yet), its spawn land or its range, and how it is painted now.</summary>
    public event Action<string?, bool, List<CellRun>>? HabitatPainted;
    public bool HabitatMode { get => habitatMode; set { habitatMode = value; habitatStroke = null; renderDirty = true; } }
    /// <summary>Esc in the habitat mode.</summary>
    public event Action? HabitatLeft;
    public bool HabitatDen { get; set; }
    public bool HabitatErase { get; set; }
    public double HabitatBrush { get; set; } = 10;
    public void SetHabitats(IEnumerable<HabitatDefinition> list) { habitats = [.. list]; renderDirty = true; }
    public void SelectHabitat(string? id) { selectedHabitatId = id; habitatStroke = null; renderDirty = true; }
    public static XColor HabitatColor(HabitatDefinition habitat) => habitat.Color is { Length: 7 } hex ? new(Convert.ToInt32(hex[1..3], 16), Convert.ToInt32(hex[3..5], 16), Convert.ToInt32(hex[5..7], 16)) : new(224, 160, 74);

    private void DrawHabitats(float px)
    {
        if (!habitatMode) return;
        foreach (var habitat in habitats)
        {
            var chosen = habitat.Id == selectedHabitatId; var color = HabitatColor(habitat);
            DrawRuns(chosen && !HabitatDen && habitatStroke is { } range ? range : habitat.Range, Clear(color, chosen ? .42f : .22f), Clear(color, chosen ? 1 : .7f), px);
            var den = XColor.Lerp(color, XColor.White, .55f); DrawRuns(chosen && HabitatDen && habitatStroke is { } spawn ? spawn : habitat.Den, Clear(den, chosen ? .5f : .3f), den, px);
        }
        if (selectedHabitatId is null && habitatStroke is { } first) DrawRuns(first, Clear(new(224, 160, 74), .42f), new(224, 160, 74), px);
        DrawCircleOutline(habitatCursor, (float)HabitatBrush, Math.Max(px * 2, .02f), HabitatErase || habitatErasing ? new(255, 120, 110) : new(255, 230, 140));
    }
    /// <summary>The map is drawn with plain (not premultiplied) transparency: only the alpha changes.</summary>
    private static XColor Clear(XColor color, float alpha) => new(color.R, color.G, color.B, (byte)(alpha * 255));
    private void DrawRuns(IReadOnlyList<CellRun> runs, XColor fill, XColor line, float px)
    {
        const float cell = (float)HabitatArea.Cell; var thin = Math.Max(px * 1.5f, .02f); var rows = runs.GroupBy(r => r.Z).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var run in runs)
        {
            float x = run.From * cell, z = run.Z * cell, wide = (run.To - run.From + 1) * cell;
            batch!.Draw(whitePixel!, new XPoint(x, z), null, fill, 0, XPoint.Zero, new XPoint(wide, cell), SpriteEffects.None, 0);
            DrawLine(new(x, z), new(x, z + cell), thin, line); DrawLine(new(x + wide, z), new(x + wide, z + cell), thin, line);
            Edge(run, -1, z); Edge(run, 1, z + cell);
        }
        // The upper and lower edge: only where the next row is not painted.
        void Edge(CellRun run, int step, float z)
        {
            var from = run.From;
            foreach (var near in rows.GetValueOrDefault(run.Z + step) ?? [])
            {
                if (near.To < from || near.From > run.To) continue;
                if (near.From > from) DrawLine(new(from * cell, z), new(near.From * cell, z), thin, line);
                from = Math.Max(from, near.To + 1);
            }
            if (from <= run.To) DrawLine(new(from * cell, z), new((run.To + 1) * cell, z), thin, line);
        }
    }

    private bool HabitatInput(IntPtr hwnd, int msg, XPoint world)
    {
        const int WM_MOUSEMOVE = 0x0200, WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202, WM_RBUTTONDOWN = 0x0204, WM_RBUTTONUP = 0x0205;
        if (!habitatMode) return false;
        habitatCursor = world; renderDirty = true;
        switch (msg)
        {
            case WM_LBUTTONDOWN or WM_RBUTTONDOWN when habitatStroke is null:
                SetFocus(hwnd); SetCapture(hwnd); habitatErasing = HabitatErase || msg == WM_RBUTTONDOWN;
                var chosen = habitats.FirstOrDefault(h => h.Id == selectedHabitatId); habitatStroke = [.. chosen is null ? [] : HabitatDen ? chosen.Den : chosen.Range]; habitatLast = world; Dab(world); return true;
            case WM_MOUSEMOVE when habitatStroke is not null:
                // No gaps when the mouse is quick.
                var far = XPoint.Distance(habitatLast, world); var steps = Math.Max(1, (int)Math.Ceiling(far / Math.Max(.5, HabitatBrush * .5))); if (far < HabitatArea.Cell * .25) return true;
                for (var i = 1; i <= Math.Min(steps, 400); i++) Dab(XPoint.Lerp(habitatLast, world, i / (float)steps)); habitatLast = world; return true;
            case WM_LBUTTONUP or WM_RBUTTONUP when habitatStroke is { } done:
                ReleaseCapture(); habitatStroke = null; habitatErasing = false; HabitatPainted?.Invoke(selectedHabitatId, HabitatDen, done); return true;
            default: return false;
        }
        void Dab(XPoint at) { if (drawList is not null) habitatStroke = HabitatArea.Paint(habitatStroke!, at.X, at.Y, HabitatBrush, habitatErasing, drawList.Width, drawList.Depth); }
    }
}
