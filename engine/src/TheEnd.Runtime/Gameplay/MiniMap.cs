using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// The small map in the corner: the land around the hero, not the whole continent, on which a village would be one pixel.
/// Where things fall on it and which sign a task wears; the window draws it.
/// </summary>
public static class MiniMap
{
    /// <summary>Metres across: what is shown at first, and how near and far the wheel goes.</summary>
    public const double Usual = 120, Nearest = 60, Farthest = 600;
    /// <summary>From farther than this an offer does not show at the edge: a continent of them would crowd it. The goal of a task taken shows from anywhere.</summary>
    public const double OfferReach = 400;

    /// <summary>What hangs over the head of one who has a task, over a thing that starts one, and on the map: «!» for the main story, «?» for a side task.</summary>
    public static string SignOf(string? category) => category == "main" ? "!" : "?";
    public static string SignOf(ProjectDocument project, QuestMapMarker marker) => SignOf(project.Quests.Find(q => q.Id == marker.QuestId)?.Category);

    /// <summary>The place in the world: who is in a room is shown at the door of its house. Null when no door leads there.</summary>
    public static (double X, double Z)? Outside(ProjectDocument project, double x, double z)
    {
        for (var deep = 0; deep < 6; deep++) // a room may open from another room
        {
            if (Rooms.Around(project, x, z) is not { } room) return x >= 0 ? (x, z) : null;
            if (project.Placements.Find(p => p.Overrides?.Door?.RoomId == room.Id) is not { } house) return null;
            (x, z) = (house.X, house.Z);
        }
        return null;
    }

    /// <summary>The point of the box for a place in the world. What lies outside is drawn in to the edge, <paramref name="margin"/> pixels from the frame, in its own direction.</summary>
    public static (double X, double Y, bool Inside) Place(PlayerHud.Box box, double meters, (double X, double Z) middle, double x, double z, double margin)
    {
        var scale = box.Width / meters; double dx = (x - middle.X) * scale, dy = (z - middle.Z) * scale, w = box.Width / 2 - margin, h = box.Height / 2 - margin;
        var over = Math.Max(Math.Abs(dx) / w, Math.Abs(dy) / h); var inside = over <= 1; if (!inside) { dx /= over; dy /= over; }
        return (box.X + box.Width / 2 + dx, box.Y + box.Height / 2 + dy, inside);
    }
    public static double Zoomed(double meters, double notches) => Math.Clamp(meters * Math.Pow(1.2, -notches), Nearest, Farthest);
}
