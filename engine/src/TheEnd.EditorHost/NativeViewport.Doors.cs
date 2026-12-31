using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace TheEnd.EditorHost;

/// <summary>
/// Doors on the picture of a house. The leaf is cut out of the house's own picture and turns on its hinge, light from the room behind it.
/// Going in, the camera comes up to the door and the room opens through a doorway growing to the whole window; going out, the other way round.
/// The rules put the hero into the room at once: all of this is only shown.
/// </summary>
public sealed partial class NativeViewport
{
    // ---------- The leaf ----------
    private sealed record DoorArt(Texture2D From, Texture2D Leaf, Texture2D Opening);
    private readonly Dictionary<(string Texture, DoorShape Shape), DoorArt> doorArt = [];
    /// <summary>The picture drawn last and its part without the empty margin: the door lies on it.</summary>
    private (Texture2D Texture, XRectangle Part)? lastDrawn;
    private ProjectDocument? playDoorsOf; private Dictionary<string, WorldDoor> playDoors = [];
    private Dictionary<string, WorldDoor> PlayDoors(ProjectDocument project)
    {
        if (!ReferenceEquals(playDoorsOf, project)) { playDoorsOf = project; playDoors = Doors.All(project).ToDictionary(d => d.PlacementId, StringComparer.Ordinal); }
        return playDoors;
    }
    /// <summary>Whether a point of the door's rectangle (shares, from the left top) is in the opening.</summary>
    private static bool InArch(string arch, double u, double v, double aspect)
    {
        var from = Math.Abs(u * 2 - 1);
        return arch switch
        {
            "circle" => from * from + (v * 2 - 1) * (v * 2 - 1) <= 1,
            "round" => v >= Math.Min(.5, aspect / 2) * (1 - Math.Sqrt(Math.Max(0, 1 - from * from))),
            "pointed" => v >= Math.Min(.6, aspect * .8) * Math.Pow(from, 1.6),
            _ => true
        };
    }
    private DoorArt? ArtOf(string textureId, WorldDoor door)
    {
        if (lastDrawn is not { } drawn) return null;
        var key = (textureId, door.Shape);
        if (doorArt.TryGetValue(key, out var known)) { if (ReferenceEquals(known.From, drawn.Texture)) return known; known.Leaf.Dispose(); known.Opening.Dispose(); doorArt.Remove(key); }
        var (texture, part) = drawn; var s = door.Shape;
        var cut = XRectangle.Intersect(new(part.X + (int)(s.X * part.Width), part.Y + (int)(s.Y * part.Height), Math.Max(2, (int)(s.Width * part.Width)), Math.Max(2, (int)(s.Height * part.Height))), new(0, 0, texture.Width, texture.Height));
        if (cut.Width < 2 || cut.Height < 2) return null;
        var pixels = new XColor[cut.Width * cut.Height]; texture.GetData(0, cut, pixels, 0, pixels.Length); var inside = new XColor[pixels.Length]; var slope = Doors.SlopeOf(s.PictureId); var upright = 1 - Math.Abs(slope); var aspect = door.Width / door.Height / upright;
        for (var y = 0; y < cut.Height; y++) for (var x = 0; x < cut.Width; x++)
        {
            var i = y * cut.Width + x; double u = (x + .5) / cut.Width, v = ((y + .5) / cut.Height - (slope > 0 ? slope * u : -slope * (1 - u))) / upright;
            if (v is < 0 or > 1 || pixels[i].A < 8 || !InArch(s.Arch, u, v, aspect)) { pixels[i] = XColor.Transparent; continue; }
            // Light stands low in the doorway and fades towards the arch and the jambs.
            var light = Math.Clamp(.25 + v * .8, 0, 1) * (1 - Math.Pow(Math.Abs(u * 2 - 1), 3) * .55);
            inside[i] = new((int)(40 + 215 * light), (int)(24 + 170 * light), (int)(12 + 92 * light), 255);
        }
        var leaf = new Texture2D(device, cut.Width, cut.Height); leaf.SetData(pixels); var opening = new Texture2D(device, cut.Width, cut.Height); opening.SetData(inside);
        return doorArt[key] = new(texture, leaf, opening);
    }
    /// <summary>Draws the open door over the house just drawn. A shut one is part of the house's picture already.</summary>
    private void DrawDoor(string placementId, string textureId, ProjectDocument project, float alpha)
    {
        if (!PlayDoors(project).TryGetValue(placementId, out var door)) return;
        var open = passage is { } p && p.Door?.PlacementId == placementId ? p.Swing(feelNow, door.Open) : door.Open ? Ajar : 0;
        if (open <= .01 || door.Shape.Hinge == "none" || ArtOf(textureId, door) is not { } art) return;
        var dark = project.Rooms.Find(r => r.Id == door.RoomId)?.Kind == "cave"; var see = new XColor(255, 255, 255, (int)(alpha * 255));
        batch!.Draw(art.Opening, new XPoint((float)door.Left, (float)door.Top), null, dark ? new XColor(40, 40, 46, (int)(alpha * 255)) : see, 0, XPoint.Zero, new XPoint((float)door.Width / art.Opening.Width, (float)door.Height / art.Opening.Height), project.Placements.Find(x => x.Id == placementId)?.FlipX == true ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
        var shade = (int)(255 - 110 * open); var tint = new XColor(shade, shade, shade, (int)(alpha * 255)); var wide = 1 - .82 * open;
        var mirrored = project.Placements.Find(x => x.Id == placementId)?.FlipX == true; var hinge = door.Shape.Hinge;
        if (mirrored) hinge = hinge switch { "left" => "right", "right" => "left", _ => hinge };
        var flip = mirrored ? SpriteEffects.FlipHorizontally : SpriteEffects.None; int half = art.Leaf.Width / 2;
        void Leaf(XRectangle part, double left, double width) => batch.Draw(art.Leaf, new XPoint((float)left, (float)door.Top), part, tint, 0, XPoint.Zero, new XPoint((float)(width / part.Width), (float)door.Height / art.Leaf.Height), flip, 0);
        var whole = new XRectangle(0, 0, art.Leaf.Width, art.Leaf.Height);
        if (hinge == "both")
        {
            var (first, second) = (new XRectangle(0, 0, half, art.Leaf.Height), new XRectangle(half, 0, art.Leaf.Width - half, art.Leaf.Height)); if (mirrored) (first, second) = (second, first);
            Leaf(first, door.Left, door.Width / 2 * wide); Leaf(second, door.Right - door.Width / 2 * wide, door.Width / 2 * wide);
        }
        else if (hinge == "left") Leaf(whole, door.Left, door.Width * wide);
        else Leaf(whole, door.Right - door.Width * wide, door.Width * wide);
    }
    /// <summary>A door one may walk through stands a little open: seen from afar, without a word.</summary>
    private const double Ajar = .38;

    // ---------- Going through ----------
    /// <summary>One going in or out: first the place left behind, then the new one.</summary>
    private sealed record Passage(double Start, GameWorldState Before, WorldDoor? Door, RoomDefinition? From, bool In, bool Dark)
    {
        /// <summary>Up a staircase one goes longer than over a threshold.</summary>
        public double Leaving => In && Door?.Step is not null ? 1.15 : .55; public const double Coming = .6;
        public bool Behind(double now) => now - Start < Leaving;
        public bool Over(double now) => now - Start >= Leaving + Coming;
        /// <summary>How open the leaf is: it swings wide on the way in, and falls to on the way out.</summary>
        public double Swing(double now, bool stays)
        {
            var rest = stays ? Ajar : 0; var t = now - Start;
            return In ? rest + (1 - rest) * Ease(t / .4) : 1 - (1 - rest) * Ease((t - Leaving - .15) / .4);
        }
    }
    private static double Ease(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }
    private Passage? passage; private GameWorldState? actualWorld;
    private Texture2D? doorway;

    /// <summary>Notices that the hero is now in another place, and gives the state to draw: for half a second still the old one.</summary>
    private GameWorldState ThroughDoors(GameWorldState world, ProjectDocument project, double now)
    {
        var before = actualWorld; actualWorld = world;
        if (before is not null && project.Rooms.Count > 0)
        {
            var (old, hero) = (before.Actors[0], world.Actors[0]); var from = Rooms.At(project, old.X, old.Z); var to = Rooms.At(project, hero.X, hero.Z);
            if (from?.Id != to?.Id)
            {
                doorMenu = null;
                var through = world.EnteredDoorId is { } id ? PlayDoors(project).GetValueOrDefault(id) : null;
                var goingIn = to is not null && through?.RoomId == to.Id && Rooms.Around(project, through.Foot.X, through.Foot.Z)?.Id == from?.Id;
                var door = goingIn ? through : before.EnteredDoorId is { } left ? PlayDoors(project).GetValueOrDefault(left) : null;
                passage = new(now, passage?.Before ?? before, door, from, goingIn, (goingIn ? to : from)?.Kind == "cave"); PlaySound("creak", .75);
            }
        }
        if (passage is not { } p) return world;
        if (p.Over(now)) { passage = null; return world; }
        if (!p.Behind(now)) { if (!passageSlam) { passageSlam = true; PlaySound("slam", .75); }
            // Out of a house on stairs one comes down them.
            if (p.In || p.Door is not { Step: not null } high || world.Actors[0] is not { Moving: false } comes || Math.Abs(comes.X - high.Foot.X) + Math.Abs(comes.Z - high.Foot.Z) > 9) return world;
            var down = Ease((now - p.Start - p.Leaving) / Passage.Coming); return world with { Actors = [comes with { X = high.Foot.X + (comes.X - high.Foot.X) * down, Z = high.Foot.Z + (comes.Z - high.Foot.Z) * down, Moving = true, FacingX = Math.Sign(comes.X - high.Foot.X), FacingZ = 1 }, .. world.Actors.Skip(1)] }; }
        passageSlam = false;
        // The hero of the old picture goes on into the doorway.
        var walker = p.Before.Actors[0]; var goal = p.In ? p.Door is { } into ? (into.Foot.X, into.Foot.Z - into.Up) : ((double X, double Z)?)null : p.From is { } room ? Rooms.Exit(room) : null;
        if (goal is not { } g) return p.Before;
        var part = Ease((now - p.Start) / p.Leaving) * .85;
        return p.Before with { Actors = [walker with { X = walker.X + (g.X - walker.X) * part, Z = walker.Z + (g.Z - walker.Z) * part, Moving = true, Action = "idle", Order = "none", FacingX = p.In && p.Door?.Step is not null ? Math.Sign(g.X - walker.X) : 0, FacingZ = p.In ? -1 : 1 }, .. p.Before.Actors.Skip(1)] };
    }
    private bool passageSlam;
    /// <summary>The camera comes up to the door while the old place is shown, and settles in the new one.</summary>
    private Matrix PassageCamera(Matrix camera, int width, int height)
    {
        if (passage is not { } p) return camera;
        var t = feelNow - p.Start; double zoomed; XPoint at;
        if (p.Behind(feelNow))
        {
            var e = Ease(t / p.Leaving); zoomed = 1 + (p.In ? 1.9 : .5) * e;
            var goal = p.In && p.Door is { } d ? new XPoint((float)(d.Left + d.Width / 2), (float)(d.Top + d.Height / 2)) : p.From is { } room ? new XPoint((float)Rooms.Exit(room).X, (float)Rooms.Exit(room).Z) : XPoint.Zero;
            at = goal == XPoint.Zero ? new(width / 2f, height / 2f) : XPoint.Transform(goal, camera);
            var to = XPoint.Lerp(at, new(width / 2f, height / 2f), (float)e);
            return camera * Matrix.CreateTranslation(-at.X, -at.Y, 0) * Matrix.CreateScale((float)zoomed, (float)zoomed, 1) * Matrix.CreateTranslation(to.X, to.Y, 0);
        }
        zoomed = 1 + .25 * (1 - Ease((t - p.Leaving) / Passage.Coming)); at = new(width / 2f, height / 2f);
        return camera * Matrix.CreateTranslation(-at.X, -at.Y, 0) * Matrix.CreateScale((float)zoomed, (float)zoomed, 1) * Matrix.CreateTranslation(at.X, at.Y, 0);
    }
    /// <summary>What lies over the picture: the colour of the doorway, and then a doorway in it growing to the edges.</summary>
    private void DrawPassage(int width, int height, double hour)
    {
        if (passage is not { } p) return;
        var t = feelNow - p.Start; var day = Math.Clamp(1 - Math.Abs(hour - 13) / 8, 0, 1);
        var colour = p.In ? p.Dark ? new XColor(8, 8, 11) : new XColor(58, 34, 18) : new XColor((int)(16 + 150 * day), (int)(20 + 160 * day), (int)(34 + 140 * day));
        batch!.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
        if (p.Behind(feelNow)) { var a = Ease((t / p.Leaving - .45) / .55); batch.Draw(whitePixel!, new XRectangle(0, 0, width, height), new XColor(colour.R, colour.G, colour.B, (byte)(a * 255))); }
        else
        {
            const int w = 128, h = 192;
            if (doorway is null)
            {
                var pixels = new XColor[w * h];
                for (var y = 0; y < h; y++) for (var x = 0; x < w; x++)
                {
                    // Outside of the arch the colour, inside nothing, two pixels between them.
                    double u = (x + .5) / w * 2 - 1, v = (y + .5) / h, top = .36, edge = v < top ? 1 - Math.Sqrt(u * u + Math.Pow((top - v) / top, 2)) : 1 - Math.Abs(u);
                    pixels[y * w + x] = new(255, 255, 255, (int)(255 * (1 - Math.Clamp(edge * 30, 0, 1))));
                }
                doorway = new(device, w, h); doorway.SetData(pixels);
            }
            var e = Math.Pow(Math.Clamp((t - p.Leaving) / Passage.Coming, 0, 1), 1.7); int high = (int)(height * (.12 + 3.6 * e)), wide = high * w / h;
            // The threshold stays under the hero's feet while the arch rises.
            int left = width / 2 - wide / 2, top2 = (int)(height * .56 - high * .62);
            batch.Draw(doorway, new XRectangle(left, top2, wide, high), colour);
            batch.Draw(whitePixel!, new XRectangle(0, 0, width, Math.Max(0, top2)), colour); batch.Draw(whitePixel!, new XRectangle(0, top2 + high, width, Math.Max(0, height - top2 - high)), colour);
            batch.Draw(whitePixel!, new XRectangle(0, top2, Math.Max(0, left), high), colour); batch.Draw(whitePixel!, new XRectangle(left + wide, top2, Math.Max(0, width - left - wide), high), colour);
        }
        batch.End();
    }

    // ---------- The mouse ----------
    private (string DoorId, XPoint At)? doorMenu;
    /// <summary>What the door answered: shown over the hero for a while.</summary>
    private (string Text, double At)? doorReply;
    private WorldDoor? DoorAt(ProjectDocument project, XPoint at)
    {
        WorldDoor? found = null; foreach (var door in PlayDoors(project).Values) if (door.Hit(at.X, at.Y) && (door.PlacementId.StartsWith(WallTops.TowerHatch, StringComparison.Ordinal) ? playWorld?.Actors[0].Up is > 3 : !door.PlacementId.StartsWith(WallTops.TowerDoor, StringComparison.Ordinal) || playWorld?.Actors[0].Up is null) && (found is null || door.Bottom > found.Bottom)) found = door; return found;
    }
    private static bool ExitAt(RoomDefinition? room, XPoint at) => room is not null && Rooms.Exit(room) is var (x, z) && Math.Abs(at.X - x) <= Rooms.ExitHalf + .2 && at.Y >= z - .75 && at.Y <= z + 1.2;
    /// <summary>The choices at a locked door, in pixels of the window.</summary>
    private List<(PlayerHud.Box Box, string Order, string Text)> DoorMenuRows(int width, int height)
    {
        if (doorMenu is not { } menu) return [];
        const double w = 178, h = 34; double x = Math.Clamp(menu.At.X - w / 2, 4, Math.Max(4, width - w - 4)), y = Math.Clamp(menu.At.Y + 10, 34, Math.Max(34, height - h * 2 - 8));
        if (doorSheaves > 0) return [(new(x, y, w, h), "openDoor", "Войти"), (new(x, y + h, w, h), "giveSheaves", $"Сдать снопы ({doorSheaves})")];
        return [(new(x, y, w, h), "openDoor", "Открыть"), (new(x, y + h, w, h), "knockDoor", "Постучаться")];
    }
    /// <summary>A click on a door or on the way out. True when it was one.</summary>
    private bool DoorClick(PlayAttachment attachment, GameWorldState world, XPoint at, XPoint point, Action<PlayerInput> send)
    {
        var hero = world.Actors[0];
        if (ExitAt(Rooms.At(attachment.Project, hero.X, hero.Z), at)) { chosenTargetId = null; send(new() { Type = "leaveRoom" }); return true; }
        if (DoorAt(attachment.Project, at) is not { } door) return false;
        chosenTargetId = null; doorSheaves = IsBarn(attachment.Project, door.PlacementId) ? world.BagStacks.Where(s => s.ItemId == Goods.Sheaf && s.StolenFrom is null).Sum(s => s.Quantity) : 0; if (doorSheaves > 0 && world.HelpOwed is > 0 and var due) doorSheaves = Math.Min(doorSheaves, due);
        if (door.Open && doorSheaves == 0) send(new() { Type = "openDoor", TargetId = door.PlacementId }); else doorMenu = (door.PlacementId, point);
        return true;
    }
    /// <summary>An edge of light round the door under the cursor, so it is seen that it can be used.</summary>
    private void DrawDoorHover(ProjectDocument project, RoomDefinition? room, XPoint at, float px)
    {
        if (passage is not null) return;
        double left, top, width, height, slope = 0; string arch;
        if (doorMenu is { } menu && PlayDoors(project).TryGetValue(menu.DoorId, out var asked)) (left, top, width, height, arch, slope) = (asked.Left, asked.Top, asked.Width, asked.Height, asked.Shape.Arch, SlopeOf(project, asked));
        else if (ExitAt(room, at)) { var (x, z) = Rooms.Exit(room!); (left, top, width, height, arch) = (x - Rooms.ExitHalf, z - .75, Rooms.ExitHalf * 2, 1.1, "flat"); }
        else if (DoorAt(project, at) is { } door) (left, top, width, height, arch, slope) = (door.Left, door.Top, door.Width, door.Height, door.Shape.Arch, SlopeOf(project, door));
        else return;
        DrawArch(left, top, width, height, arch, Math.Max(px * 2.5f, .035f), new XColor(255, 222, 140, 235), slope);
    }
    /// <summary>The slope as it is seen: a mirrored house leans the other way.</summary>
    private static double SlopeOf(ProjectDocument project, WorldDoor door) => Doors.SlopeOf(door.Shape.PictureId) * (project.Placements.Find(p => p.Id == door.PlacementId)?.FlipX == true ? -1 : 1);
    private void DrawArch(double left, double top, double width, double height, string arch, float thick, XColor colour, double slope = 0)
    {
        // The line where the opening begins, column by column; the circle also where it ends.
        const int steps = 24; var points = new List<XPoint>(); var upright = 1 - Math.Abs(slope); var aspect = width / height / upright;
        double Down(double u, double v) => top + height * (v * upright + (slope > 0 ? slope * u : -slope * (1 - u)));
        for (var i = 0; i <= steps; i++) { var u = Math.Clamp(i / (double)steps, .001, .999); var v = 0.0; while (v < 1 && !InArch(arch, u, v, aspect)) v += .01; points.Add(new((float)(left + u * width), (float)Down(u, v))); }
        if (arch == "circle") for (var i = steps; i >= 0; i--) { var u = Math.Clamp(i / (double)steps, .001, .999); var v = 1.0; while (v > 0 && !InArch(arch, u, v, aspect)) v -= .01; points.Add(new((float)(left + u * width), (float)Down(u, v))); }
        else { points.Add(new((float)(left + width), (float)Down(1, 1))); points.Add(new((float)left, (float)Down(0, 1))); }
        for (var i = 0; i < points.Count; i++) DrawLine(points[i], points[(i + 1) % points.Count], thick, colour);
    }
    /// <summary>The name of the door under the cursor, or the choices at a locked one.</summary>
    private void DrawDoorWords(int width, int height, ProjectDocument project, RoomDefinition? room, XPoint at)
    {
        if (passage is not null) return;
        batch!.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
        if (doorReply is { } reply)
        {
            var left = 2.6 - (feelNow - reply.At);
            if (left <= 0) doorReply = null; else Words(reply.Text, 17, new(width / 2f, height / 2f - 118), new XColor(255, 236, 190, (int)(255 * Math.Min(1, left / .5))));
        }
        if (doorMenu is { } menu && PlayDoors(project).TryGetValue(menu.DoorId, out var asked))
        {
            var rows = DoorMenuRows(width, height); var head = rows[0].Box with { Y = rows[0].Box.Y - 28, Height = 28 };
            Plate(head, new(24, 21, 19, 240), new(120, 92, 48), 1); Words(asked.Name.Length > 22 ? asked.Name[..21] + "…" : asked.Name, 14, Middle(head), new(228, 180, 84));
            foreach (var row in rows)
            {
                var lit = mouse.X >= row.Box.X && mouse.X <= row.Box.X + row.Box.Width && mouse.Y >= row.Box.Y && mouse.Y < row.Box.Y + row.Box.Height;
                Plate(row.Box, lit ? new(92, 68, 30, 245) : new(24, 21, 19, 240), lit ? new(228, 180, 84) : new(120, 92, 48), 1); Words(row.Text, 15, Middle(row.Box), XColor.White);
            }
        }
        else
        {
            var text = ExitAt(room, at) ? "Выйти" : DoorAt(project, at) is { } door ? door.Name + (door.Open ? " · открыто" : "") : null;
            if (text is not null) Words(text, 15, mouse + new XPoint(0, -22), XColor.White);
        }
        batch.End();
    }

    // ---------- Marking a door in the editor ----------
    private string? markDoorId; private XPoint? markFrom, markTo;
    /// <summary>The author drew a rectangle round the door of an object: the object and the corners, in metres of the map.</summary>
    public event Action<string, XPoint, XPoint>? DoorMarked;
    /// <summary>A double click on a door with a room, or on the way out of the open room (null).</summary>
    public event Action<string?>? DoorOpened;
    public bool MarkingDoor => markDoorId is not null;
    public void MarkDoor(string? placementId) { markDoorId = placementId; markFrom = markTo = null; renderDirty = true; if (placementId is not null) FocusMap(); }
    private bool MarkInput(IntPtr hwnd, int msg, XPoint world)
    {
        if (markDoorId is not { } id) return false;
        if (msg == 0x0201) { SetFocus(hwnd); markFrom = markTo = world; SetCapture(hwnd); renderDirty = true; return true; }
        if (msg == 0x0200 && markFrom is not null) { markTo = world; renderDirty = true; return true; }
        if (msg == 0x0202 && markFrom is { } from)
        {
            markFrom = markTo = null; ReleaseCapture(); renderDirty = true;
            if (Math.Abs(from.X - world.X) > .15 && Math.Abs(from.Y - world.Y) > .15) { markDoorId = null; DoorMarked?.Invoke(id, new(Math.Min(from.X, world.X), Math.Min(from.Y, world.Y)), new(Math.Max(from.X, world.X), Math.Max(from.Y, world.Y))); }
            return true;
        }
        if (msg == 0x0204) { MarkDoor(null); return true; }
        return false;
    }
    private bool DoubleClick(XPoint world)
    {
        if (editRoom is { } room && ExitAt(room, world)) { DoorOpened?.Invoke(null); return true; }
        var door = editDoors.Where(d => d.RoomId is not null && ShownSprites.Any(s => s.Id == d.PlacementId) && d.Hit(world.X, world.Y)).MaxBy(d => d.Bottom);
        if (door is null) return false;
        DoorOpened?.Invoke(door.RoomId); return true;
    }
    /// <summary>In the editor: the door of the selected house, all doors that have a room, and the rectangle being drawn.</summary>
    private void DrawEditorDoors(float px)
    {
        foreach (var door in editDoors)
        {
            if (door.PlacementId != selectedObjectId && door.RoomId is null) continue;
            if (!spriteById.TryGetValue(door.PlacementId, out var sprite) || !InOpenPlace(sprite) || objectTransform is not null && selection.Contains(door.PlacementId)) continue;
            var colour = door.Open ? new XColor(110, 231, 130) : door.RoomId is not null ? new XColor(250, 190, 70) : new XColor(200, 200, 205);
            DrawArch(door.Left, door.Top, door.Width, door.Height, door.Shape.Arch, Math.Max(px * 2, .02f), colour, Doors.SlopeOf(door.Shape.PictureId) * (sprite.FlipX == true ? -1 : 1));
        }
        if (markFrom is { } a && markTo is { } b)
        {
            var box = new[] { a, new XPoint(b.X, a.Y), b, new XPoint(a.X, b.Y) };
            for (var i = 0; i < 4; i++) DrawLine(box[i], box[(i + 1) % 4], Math.Max(px * 2, .015f), new XColor(255, 222, 140));
        }
    }
    private void ClearDoors()
    {
        foreach (var art in doorArt.Values) { art.Leaf.Dispose(); art.Opening.Dispose(); } doorArt.Clear(); doorway?.Dispose(); doorway = null;
        StopContinuousAudio(); foreach (var sound in sounds.Values) sound?.Dispose(); sounds.Clear(); lastDrawn = null;
    }
}
