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
    private GroundPouch? PouchAt(GameWorldState world, XPoint at) => world.GroundPouches
        .Where(p => OwnDrawing(p) is { } own ? Hit(own, at) : Math.Abs(p.X - at.X) < .4 && at.Y > p.Z - PouchHeight - .1 && at.Y < p.Z + .2).MinBy(p => XPoint.Distance(new((float)p.X, (float)p.Z), at));

    private void ReadPouchUnderMouse(GameWorldState world, Microsoft.Xna.Framework.Matrix camera, int width, int height)
    {
        PouchUnderMouse = null;
        if (guarding || charging || aimingSlot is not null || PlayerHud.Covers(PlayerHud.For(width, height), mouse.X, mouse.Y) || PouchAt(world, ScreenToWorld(mouse, camera)) is not { } pouch) return;
        var on = XPoint.Transform(new XPoint((float)pouch.X, (float)pouch.Z), camera); var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
        PouchUnderMouse = (pouch.Id, new(on.X / dpi.DpiScaleX, on.Y / dpi.DpiScaleY));
    }
    private void DrawPouch(GroundPouch pouch, float px)
    {
        var at = new XPoint((float)pouch.X, (float)pouch.Z);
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
}
