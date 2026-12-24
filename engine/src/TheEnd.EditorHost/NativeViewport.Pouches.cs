using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;

namespace TheEnd.EditorHost;

/// <summary>Pouches on the ground: a pouch of the author keeps its own drawing, all others share one.</summary>
public sealed partial class NativeViewport
{
    /// <summary>The pouch under the mouse and where it is on the screen, in the units of the window.</summary>
    public (string Id, System.Windows.Point At)? PouchUnderMouse { get; private set; }
    private const float PouchHeight = .55f;
    private ProjectDocument? pouchesOf; private HashSet<string> authorPouches = [];

    private bool IsAuthorPouch(PlayAttachment attachment, string placementId)
    {
        if (!ReferenceEquals(pouchesOf, attachment.Project)) { pouchesOf = attachment.Project; authorPouches = attachment.Project.Placements.Where(p => p.Overrides?.Pouch is not null).Select(p => p.Id).ToHashSet(StringComparer.Ordinal); }
        return authorPouches.Contains(placementId);
    }
    private DrawSprite? OwnDrawing(GroundPouch pouch) => pouch.Placed == true ? drawList?.Sprites.FirstOrDefault(s => s.Id == pouch.Id) : null;
    /// <summary>The dead body the player has clicked, and where it is on the screen; a click elsewhere drops it.</summary>
    public string? SearchedBody { get; set; }
    public System.Windows.Point SearchedAt { get; private set; }
    /// <summary>The body under the mouse: of those that lie together, the one with something on it.</summary>
    private static ActorState? BodyAt(GameWorldState world, XPoint at) => world.Actors.Skip(1)
        .Where(a => a.Action == "dead" && a.Decay is not >= GameWorld.Gone && Math.Abs(a.X - at.X) < .85 && at.Y > a.Z - .8 && at.Y < a.Z + .3)
        .OrderBy(a => world.GroundPouches.Any(p => p.BodyId == a.Id) ? 0 : 1).ThenBy(a => XPoint.Distance(new((float)a.X, (float)a.Z - .25f), at)).FirstOrDefault();
    private string? bodyUnderMouse;
    private GroundPouch? PouchAt(GameWorldState world, XPoint at) => world.GroundPouches.Where(p => p.BodyId is null)
        .Where(p => OwnDrawing(p) is { } own ? Hit(own, at) : Math.Abs(p.X - at.X) < .4 && at.Y > p.Z - PouchHeight - .1 && at.Y < p.Z + .2).MinBy(p => XPoint.Distance(new((float)p.X, (float)p.Z), at));

    private void ReadPouchUnderMouse(GameWorldState world, Microsoft.Xna.Framework.Matrix camera, int width, int height)
    {
        PouchUnderMouse = null; bodyUnderMouse = null; var screen = System.Windows.Media.VisualTreeHelper.GetDpi(this);
        if (SearchedBody is { } searched && world.Actors.FirstOrDefault(a => a.Id == searched) is { } body)
        { var where = XPoint.Transform(new XPoint((float)body.X, (float)body.Z), camera); SearchedAt = new(where.X / screen.DpiScaleX, where.Y / screen.DpiScaleY); }
        if (guarding || charging || aimingSlot is not null || PlayerHud.Covers(PlayerHud.For(width, height), mouse.X, mouse.Y)) return;
        bodyUnderMouse = BodyAt(world, ScreenToWorld(mouse, camera))?.Id;
        if (PouchAt(world, ScreenToWorld(mouse, camera)) is not { } pouch) return;
        var on = XPoint.Transform(new XPoint((float)pouch.X, (float)pouch.Z), camera);
        PouchUnderMouse = (pouch.Id, new(on.X / screen.DpiScaleX, on.Y / screen.DpiScaleY));
    }
    private void DrawPouch(GroundPouch pouch, float px)
    {
        var at = new XPoint((float)pouch.X, (float)pouch.Z);
        if (pouch.BodyId is not null) { DrawGlints(pouch, at, px); return; }
        if (PouchUnderMouse?.Id == pouch.Id) DrawRing(at, .38f, Math.Max(px * 2, .03f), new XColor(255, 215, 120, 230));
        if (OwnDrawing(pouch) is { } own) { oneSprite[0] = own; DrawSprites(oneSprite); return; }
        if (LibraryTexture(ComposerPackLibrary.PouchEntry) is { } drawn)
        {
            var scale = PouchHeight / drawn.Texture.Height;
            batch!.Draw(drawn.Texture, at, null, XColor.White, 0, new XPoint((float)drawn.Entry.PivotX * drawn.Texture.Width, (float)drawn.Entry.PivotY * drawn.Texture.Height), new XPoint(scale), SpriteEffects.None, 0);
            return;
        }
        // Until there is a drawing: a tied sack.
        batch!.Draw(circle!, at + new XPoint(0, -.2f), null, new XColor(150, 108, 62), 0, new XPoint(CircleSize / 2f), new XPoint(.44f / CircleSize, .4f / CircleSize), SpriteEffects.None, 0);
        batch.Draw(circle!, at + new XPoint(0, -.43f), null, new XColor(118, 82, 44), 0, new XPoint(CircleSize / 2f), new XPoint(.2f / CircleSize, .16f / CircleSize), SpriteEffects.None, 0);
    }
    /// <summary>A body with something on it: three golden glints that flare in turn, and a ring when the mouse is on it.</summary>
    private void DrawGlints(GroundPouch pouch, XPoint at, float px)
    {
        if (bodyUnderMouse == pouch.BodyId || SearchedBody == pouch.BodyId) DrawRing(at - new XPoint(0, .15f), .6f, Math.Max(px * 2, .03f), new XColor(255, 215, 120, 230));
        for (var i = 0; i < 3; i++)
        {
            var beat = (feelNow * .7 + i / 3.0) % 1; var shine = (float)Math.Max(0, Math.Sin(beat * Math.PI)); if (shine <= .02f) continue;
            var spot = at + new XPoint((i - 1) * .32f, -.28f - (i == 1 ? .2f : 0)); var colour = new XColor(255, 226, 130, (int)(230 * shine)); var length = .55f * shine;
            batch!.Draw(whitePixel!, spot, null, colour, 0, new XPoint(.5f), new XPoint(length, .06f), SpriteEffects.None, 0);
            batch.Draw(whitePixel!, spot, null, colour, 0, new XPoint(.5f), new XPoint(.06f, length), SpriteEffects.None, 0);
        }
    }
}
