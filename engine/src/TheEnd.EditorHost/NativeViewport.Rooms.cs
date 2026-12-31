using System.IO;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;

namespace TheEnd.EditorHost;

/// <summary>
/// A room on the map: its floor and walls, the same in the game and in the editor. In the editor one place is open at a time, the world or a
/// room, and everything (camera, clicks, lists) keeps to it.
/// </summary>
public sealed partial class NativeViewport
{
    private RoomDefinition? editRoom;
    /// <summary>The project behind the map: the editor asks it where the doors are.</summary>
    private ProjectDocument? editProject;
    public RoomDefinition? EditRoom => editRoom;
    private List<WorldDoor> editDoors = [];

    /// <summary>Opens a room for editing, or the world with null. The camera shows the whole of a room just opened.</summary>
    public void SetPlace(ProjectDocument? project, RoomDefinition? room)
    {
        var other = editRoom?.Id != room?.Id; var sized = editRoom is not null && room is not null && editRoom != room;
        if (other && editRoom is null) worldCamera = (zoom, pan);
        editProject = project; editDoors = project is null ? [] : Doors.All(project); editRoom = room; renderDirty = true; shownSprites = null;
        if (!other) { if (sized) ResetCamera(); return; }
        objectTransform = null; marqueeStart = marqueeEnd = null; marqueeClick = null; markDoorId = null; markFrom = markTo = null;
        // Back in the world the camera is where the author left it.
        if (room is null && worldCamera is { } left) { (zoom, pan) = left; worldCamera = null; } else ResetCamera();
    }
    private (double Zoom, XPoint Pan)? worldCamera;

    private (double X, double Z, double Width, double Depth) Place => editRoom is { } r && Rooms.Box(r) is var b ? (b.Left, b.Top, b.Right - b.Left, b.Bottom - b.Top) : (0, 0, drawList?.Width ?? 1, drawList?.Depth ?? 1);
    private double Fit(double width, double height) { var p = Place; return Math.Min(width / p.Width, height / p.Depth) * .94; }
    private (double X, double Y) Origin(double width, double height, double scale) { var p = Place; return ((width - p.Width * scale) * .5 - p.X * scale, (height - p.Depth * scale) * .5 - p.Z * scale); }
    private bool InPlace(XPoint at) { var p = Place; return at.X >= p.X && at.Y >= p.Z && at.X <= p.X + p.Width && at.Y <= p.Z + p.Depth && InRegion(at.X, at.Y); }
    private XPoint KeepInPlace(XPoint at) { var p = Place; return new((float)Math.Clamp(at.X, p.X, p.X + p.Width), (float)Math.Clamp(at.Y, p.Z, p.Z + p.Depth)); }

    private List<DrawSprite>? shownSprites;
    /// <summary>What stands in the place that is open: the world does not show the furniture of its rooms, nor a room the world.</summary>
    private List<DrawSprite> ShownSprites => shownSprites ??= [.. (drawList?.Sprites ?? []).Where(InOpenPlace)];
    private bool InOpenPlace(DrawSprite s) => editRoom is { } room ? Rooms.Holds(room, s.X, s.Z) : s.Id == "reference" || (editProject is null || Rooms.Around(editProject, s.X, s.Z) is null) && InRegion(s.X, s.Z);

    // ---------- How a room looks ----------
    private readonly Dictionary<string, Texture2D?> roomPictures = [];
    /// <summary>A picture of the artist for floors and walls; null until it is there, and then the room is drawn plainly.</summary>
    private Texture2D? RoomPicture(string name)
    {
        if (roomPictures.TryGetValue(name, out var known)) return known;
        try { using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "asset-packs", "interiors-v1", name + ".png")); return roomPictures[name] = Texture2D.FromStream(device, file); }
        catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException) { return roomPictures[name] = null; }
    }
    private static float Vary(int a, int b) { unchecked { var h = (uint)(a * 374761393 + b * 668265263); h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 1023) / 1023f; } }
    private static XColor Tone(int r, int g, int b, float by) => new((int)Math.Clamp(r * by, 0, 255), (int)Math.Clamp(g * by, 0, 255), (int)Math.Clamp(b * by, 0, 255));
    private void Block(double x, double z, double width, double height, XColor colour) =>
        batch!.Draw(whitePixel!, new XPoint((float)x, (float)z), null, colour, 0, XPoint.Zero, new XPoint((float)width, (float)height), SpriteEffects.None, 0);
    /// <summary>Lays a picture side by side over a rectangle; a tile that does not fit is cut, not squeezed.</summary>
    private void Tiles(Texture2D picture, double x, double z, double width, double height, double tileWidth, double tileHeight, bool mirrored = false)
    {
        for (var tz = 0.0; tz < height - 1e-6; tz += tileHeight)
            for (var tx = 0.0; tx < width - 1e-6; tx += tileWidth)
            {
                double w = Math.Min(tileWidth, width - tx), h = Math.Min(tileHeight, height - tz);
                var part = new XRectangle(0, 0, Math.Max(1, (int)(picture.Width * w / tileWidth)), Math.Max(1, (int)(picture.Height * h / tileHeight)));
                batch!.Draw(picture, new XPoint((float)(x + tx), (float)(z + tz)), part, XColor.White, 0, XPoint.Zero, new XPoint((float)(w / part.Width), (float)(h / part.Height)), mirrored ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
            }
    }

    private void DrawRoom(RoomDefinition room)
    {
        double x = room.X, z = room.Z, w = room.Width, d = room.Depth; const double wall = Rooms.WallHeight, side = .4; var cave = room.Kind == "cave"; var ruin = room.Kind == "ruin"; var stone = ruin || room.Kind == "forge";
        // Floor.
        if ((ruin ? RoomPicture("floor_sandstone") : null) is { } sands) Tiles(sands, x, z, w, d, 4, 4);
        else if (RoomPicture(cave ? "ground_cave" : stone ? "floor_stone" : "floor_wood") is { } floor) Tiles(floor, x, z, w, d, 4, 4);
        else if (cave)
        {
            Block(x, z, w, d, new(74, 68, 64));
            for (var i = 0; i < w * d * 1.2; i++)
            {
                var size = .15 + Vary(i, 3) * .5; var at = new XPoint((float)(x + size / 2 + Vary(i, 1) * (w - size)), (float)(z + size / 2 + Vary(i, 2) * (d - size)));
                batch!.Draw(circle!, at, null, Tone(80, 74, 70, .8f + Vary(i, 4) * .4f), 0, new XPoint(CircleSize / 2f), new XPoint((float)size / CircleSize, (float)size * .6f / CircleSize), SpriteEffects.None, 0);
            }
        }
        else
        {
            // Boards run from left to right, slabs lie as bricks do; each its own shade.
            double row = stone ? .8 : .34, length = stone ? 1.1 : 2.4; Block(x, z, w, d, stone ? new(66, 64, 62) : new(70, 44, 26));
            for (var r = 0; r * row < d; r++)
                for (var start = -Vary(r, 7) * length; start < w; start += length)
                {
                    double from = Math.Max(0, start), to = Math.Min(w, start + length - .025), high = Math.Min(row - .025, d - r * row); if (to <= from || high <= 0) continue;
                    var tone = .88f + Vary(r, (int)(start * 10)) * .24f; Block(x + from, z + r * row, to - from, high, stone ? Tone(122, 119, 114, tone) : Tone(150, 100, 60, tone));
                    if (!stone) Block(x + from, z + r * row, to - from, .03, Tone(176, 124, 78, tone));
                }
        }
        // The back wall.
        if ((ruin ? RoomPicture("wall_in_sandstone") : null) is { } sanded) Tiles(sanded, x, z - wall, w, wall, 4, wall);
        else if (RoomPicture(cave ? "wall_cave" : stone ? "wall_in_stone" : "wall_in_plaster") is { } back) Tiles(back, x, z - wall, w, wall, 4, wall);
        else if (cave)
        {
            Block(x, z - wall, w, wall, new(46, 43, 44));
            for (var i = 0; i < w * 5; i++) { var h = .4 + Vary(i, 11) * 1.3; Block(x + i * .2, z - h, .21, h, Tone(66, 61, 60, .85f + Vary(i, 12) * .3f)); }
        }
        else
        {
            Block(x, z - wall, w, wall, stone ? new(104, 100, 96) : new(214, 196, 162));
            if (stone)
                for (var r = 0; r * .4 < wall; r++)
                    for (var start = r % 2 * -.4; start < w; start += .8)
                    { double from = Math.Max(0, start), to = Math.Min(w, start + .77); if (to > from) Block(x + from, z - wall + r * .4, to - from, .37, Tone(130, 125, 118, .86f + Vary(r, (int)(start * 10)) * .26f)); }
            else for (var post = 0.0; post <= w - .1; post += Math.Max(1.6, w / Math.Max(1, Math.Round(w / 2.4)))) Block(x + post, z - wall, .2, wall, new(92, 58, 34));
            Block(x, z - wall, w, .28, new(84, 52, 30)); Block(x, z - wall + .28, w, .05, new(50, 30, 18)); if (!stone) Block(x, z - .3, w, .3, new(104, 66, 38));
        }
        if (ruin && RoomPicture("floor_sandstone") is null) Block(x, z - wall, w, d + wall, new(214, 150, 78, 62)); // The sand gives its colour to the stone.
        // The shadow of the wall on the floor, so that things do not float.
        for (var i = 0; i < 6; i++) Block(x, z + i * .08, w, .08, new(0, 0, 0, 70 - i * 11));
        // Side walls from above, and the near one with the way out in it.
        if (RoomPicture(cave ? "wall_cave_side" : "wall_in_side") is { } edge)
        {
            var wide = cave ? 1 : .5; Tiles(edge, x - wide, z - wall, wide, wall + d + side, wide, 4); Tiles(edge, x + w, z - wall, wide, wall + d + side, wide, 4, mirrored: true);
        }
        else
        {
            var dark = cave ? new XColor(38, 35, 36) : stone ? new XColor(82, 78, 74) : new XColor(78, 49, 29); var light = cave ? new XColor(58, 53, 52) : stone ? new XColor(118, 113, 106) : new XColor(122, 80, 48);
            Block(x - side, z - wall, side, wall + d + side, dark); Block(x + w, z - wall, side, wall + d + side, dark); Block(x - .07, z - wall, .07, wall + d, light); Block(x + w, z - wall, .07, wall + d, light);
        }
        var near = cave ? new XColor(38, 35, 36) : stone ? new XColor(82, 78, 74) : new XColor(78, 49, 29); var (ex, ez) = Rooms.Exit(room);
        Block(x - side, ez, ex - Rooms.ExitHalf - x + side, side, near); Block(ex + Rooms.ExitHalf, ez, x + w + side - ex - Rooms.ExitHalf, side, near);
        // Daylight falls in through the doorway onto the mat.
        Block(ex - Rooms.ExitHalf, ez, Rooms.ExitHalf * 2, side, cave ? new(150, 164, 178) : new(226, 206, 160));
        for (var i = 0; i < 8; i++) Block(ex - Rooms.ExitHalf + i * .05, ez - .16 * (i + 1), (Rooms.ExitHalf - i * .05) * 2, .16, new(255, 236, 190, 62 - i * 7));
        if (!cave) { Block(ex - .62, ez - .72, 1.24, .6, new(104, 40, 34)); Block(ex - .54, ez - .64, 1.08, .44, new(140, 62, 46)); }
    }
    private void ClearRooms() { foreach (var picture in roomPictures.Values) picture?.Dispose(); roomPictures.Clear(); }
}
