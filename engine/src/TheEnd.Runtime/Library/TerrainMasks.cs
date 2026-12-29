using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>
/// Where the rule brushes (passage, barrier, danger) still hold. The latest stroke over a place decides, so what was erased or painted over
/// is no rule any more, and the editor must not show it.
/// </summary>
public static class TerrainMasks
{
    public readonly record struct Piece(string Material, double X, double Z, double Width, double Depth);
    private const int MostCells = 40000;

    public static List<Piece> Shown(IReadOnlyList<TerrainStroke> strokes)
    {
        var pieces = new List<Piece>();
        for (var i = 0; i < strokes.Count; i++)
        {
            var stroke = strokes[i]; if (stroke.Points.Count == 0 || TerrainMaterials.Find(stroke.Material)?.Kind != "mask") continue;
            var far = stroke.Radius + TerrainRaster.CoastReach(stroke.Radius);
            double left = stroke.Points.Min(p => p.X) - far, right = stroke.Points.Max(p => p.X) + far, top = stroke.Points.Min(p => p.Z) - far, bottom = stroke.Points.Max(p => p.Z) + far;
            var cell = Math.Max(Math.Clamp(stroke.Radius / 10, .1, 4), Math.Sqrt((right - left) * (bottom - top) / MostCells));
            var over = strokes.Skip(i + 1).Where(s => s.Points.Count > 0 && TerrainMaterials.Find(s.Material)?.Kind is "paint" or "mask" or "erase" && TerrainRaster.Reaches(s, left, top, right, bottom)).ToList();
            for (var z = top; z < bottom; z += cell)
            {
                var from = double.NaN;
                for (var x = left; ; x += cell)
                {
                    var holds = x < right && TerrainRaster.Under(stroke, x + cell / 2, z + cell / 2) && !over.Any(s => TerrainRaster.Under(s, x + cell / 2, z + cell / 2));
                    if (holds && double.IsNaN(from)) from = x;
                    else if (!holds && !double.IsNaN(from)) { pieces.Add(new(stroke.Material, from, z, x - from, cell)); from = double.NaN; }
                    if (x >= right) break;
                }
            }
        }
        return pieces;
    }
}
