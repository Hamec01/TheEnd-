using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;

namespace TheEnd.EditorHost;

/// <summary>Draws bows and arrows. A bow comes as one picture with a straight string; the string is taken off it once, so it can follow the fingers.</summary>
public sealed partial class NativeViewport
{
    /// <summary>The bow without its string; where it is held, where the string ran and its two ends, in pixels of the picture.</summary>
    private sealed record BowLook(Texture2D Limbs, XPoint Grip, float String, float Top, float Bottom);
    private sealed record BowCell(byte[] Pixels, int Width, int Height, XPoint Grip, float String, float Top, float Bottom);
    private readonly Dictionary<string, BowLook> bows = [];
    private const float HoldMetres = .74f, PullMetres = .34f;

    private static bool IsBow(ProjectDocument project, string module) =>
        project.Items.Any(i => i.VisualModuleId == module && i.Attacks.Any(a => a.Type == GameWorld.Shot));

    /// <summary>Across the middle of a bow there are two things: the grip, and past a gap the thin string. Null when the picture is not like that.</summary>
    private static BowCell? Unstring(byte[] pixels, int w, int h)
    {
        bool Solid(int x, int y) => pixels[(y * w + x) * 4 + 3] > 40;
        List<(int From, int To)> Runs(int y)
        {
            var runs = new List<(int, int)>(); var from = -1;
            for (var x = 0; x <= w; x++) { var on = x < w && Solid(x, y); if (on && from < 0) from = x; else if (!on && from >= 0) { runs.Add((from, x - 1)); from = -1; } }
            return runs;
        }
        var middle = Runs(h / 2); if (middle.Count != 2) return null;
        var (thin, thick) = middle[0].To - middle[0].From < middle[1].To - middle[1].From ? (middle[0], middle[1]) : (middle[1], middle[0]);
        var wide = thin.To - thin.From + 1; int at = (thin.From + thin.To) / 2, top = h, bottom = 0;
        var clear = (byte[])pixels.Clone();
        for (var y = 0; y < h; y++)
            foreach (var (from, to) in Runs(y))
            {
                if (from > at || to < at || to - from + 1 > wide + 4) continue; // Here the string has met the limb.
                for (var x = from; x <= to; x++) clear[(y * w + x) * 4] = clear[(y * w + x) * 4 + 1] = clear[(y * w + x) * 4 + 2] = clear[(y * w + x) * 4 + 3] = 0;
                top = Math.Min(top, y); bottom = Math.Max(bottom, y);
            }
        for (var i = 0; i < clear.Length; i += 4) (clear[i], clear[i + 2]) = (clear[i + 2], clear[i]);
        return new(clear, w, h, new((thick.From + thick.To) / 2f, h / 2f), at, top, bottom);
    }
    private void KeepBow(string id, BowCell cell)
    {
        if (device is null || device.IsDisposed || bows.ContainsKey(id)) return;
        var limbs = new Texture2D(device, cell.Width, cell.Height); limbs.SetData(cell.Pixels);
        bows[id] = new(limbs, cell.Grip, cell.String, cell.Top, cell.Bottom);
    }
    private void ClearBows() { foreach (var bow in bows.Values) bow.Limbs.Dispose(); bows.Clear(); }

    /// <summary>
    /// The bow held out towards the shot, the string drawn back by the other hand with the arrow on it. The more strength is gathered, the
    /// farther back; after the shot the string rings for a moment.
    /// </summary>
    private void DrawBow(PlayAttachment attachment, ChibiRig loaded, RigModule weapon, BowLook bow, AttackDefinition? shot, ActorState actor, XPoint feet, XPoint facing, XColor tint, Hands hands)
    {
        var drawing = shot is not null && actor.Action == "windup";
        var full = shot is null ? 1 : GameWorld.HeavyAt(shot);
        var pull = drawing ? (float)Math.Clamp(actor.ActionTime / full, 0, 1) : 0;
        var ring = shot is not null && actor.Action == "recovery" ? MathF.Sin((float)actor.ActionTime * 110) * .035f * MathF.Max(0, 1 - (float)actor.ActionTime / .16f) : 0;
        var ready = drawing && actor.Heavy == true;
        var centre = feet + facing * HoldMetres + new XPoint(ready ? MathF.Sin((float)actor.ActionTime * 90) * .01f : 0, -HandHeight);
        var scale = (float)(weapon.Size[1] / weapon.Rect[3] / WorldLaw.ComposerUnitsPerMetre);
        // The belly of the drawn bow looks away from its string: that side is turned to the target. Turned right over, it is mirrored back upright.
        var belly = bow.Grip.X < bow.String ? MathF.PI : 0; var angle = MathF.Atan2(facing.Y, facing.X) - belly;
        var over = MathF.Cos(angle) < 0; var side = over ? -1 : 1;
        batch!.Draw(bow.Limbs, centre, null, tint, angle, new XPoint(bow.Grip.X, over ? bow.Limbs.Height - bow.Grip.Y : bow.Grip.Y), scale, over ? SpriteEffects.FlipVertically : SpriteEffects.None, 0);
        XPoint End(float y) => centre + Turn(new XPoint(bow.String - bow.Grip.X, (y - bow.Grip.Y) * side) * scale, angle);
        var nock = centre - facing * (Math.Abs(bow.String - bow.Grip.X) * scale + pull * PullMetres + ring);
        foreach (var (thick, colour) in new[] { (.036f, new XColor(50, 35, 25)), (.016f, new XColor(225, 200, 160)) })
        {
            DrawLine(End(bow.Top), nock, thick, colour); DrawLine(End(bow.Bottom), nock, thick, colour);
        }
        if (drawing)
        {
            var length = ArrowPicture(attachment, loaded, nock, facing, tint, 1, true);
            if (ready) DrawFx("charge_glint", Math.Max(0, actor.ActionTime - full), nock + facing * length * .92f, 0, 1.1f, .08);
        }
        // Both arms lie along the shot, thumbs up: one fist round the grip, the other hooked on the string.
        var aimed = hands with { Left = facing.X < 0 }; var back = -facing;
        DrawHand(aimed, Grip, centre, tint, wrist: back); DrawHand(aimed, Grip, nock, tint, wrist: back);
    }

    /// <summary>The arrow of the pack, by its nock or its middle; returns its length.</summary>
    private float ArrowPicture(PlayAttachment attachment, ChibiRig loaded, XPoint at, XPoint way, XColor tint, float shown, bool byNock)
    {
        arrowModule ??= loaded.Modules.Values.FirstOrDefault(m => m.Slot == "token_projectile");
        var angle = MathF.Atan2(way.Y, way.X);
        if (arrowModule is not { } arrow || RigTexture(attachment, loaded.AtlasFile(arrow.Atlas)) is not { } texture)
        {
            DrawLine(byNock ? at : at - way * .35f, byNock ? at + way * .7f : at + way * .35f, .05f, Faint(new XColor(120, 80, 45), shown)); return .7f;
        }
        var rect = new XRectangle(arrow.Rect[0], arrow.Rect[1], arrow.Rect[2], arrow.Rect[3]); var length = (float)(arrow.Size[1] / WorldLaw.ComposerUnitsPerMetre);
        batch!.Draw(texture, at, rect, new XColor(tint.R, tint.G, tint.B, (byte)(255 * shown)), angle + MathF.PI / 2, new XPoint(rect.Width / 2f, byNock ? rect.Height * .97f : rect.Height / 2f), length / rect.Height, SpriteEffects.None, 0);
        return length;
    }
    private RigModule? arrowModule;

    /// <summary>Whether an arrow lies on the ground: it flew its whole way. One stopped by a tree or a wall hangs where it struck.</summary>
    private static bool OnGround(EffectState arrow) => arrow.Kind == "stuck" && arrow.Traveled >= (arrow.Range ?? 0) - .01;
    private void DrawArrow(EffectState arrow)
    {
        if (play is not { } attachment || rig is not { } loaded) return;
        var way = new XPoint((float)arrow.DirX, (float)arrow.DirZ); var ground = new XPoint((float)arrow.X, (float)arrow.Z);
        // It leaves at the height of the hands and comes down over the last quarter of its way.
        var fallen = (float)Math.Clamp((arrow.Traveled / Math.Max(.01, arrow.Range ?? 1) - .75) / .25, 0, 1); var at = ground - new XPoint(0, HandHeight * (1 - fallen * fallen));
        if (arrow.Kind == "stuck") { ArrowPicture(attachment, loaded, at, way, XColor.White, (float)Math.Clamp(GameWorld.StuckSeconds - arrow.Time, 0, 1), false); return; }
        batch!.Draw(circle!, ground, null, new XColor(0, 0, 0, 60), 0, new XPoint(CircleSize / 2f), new XPoint(.4f / CircleSize, .14f / CircleSize), SpriteEffects.None, 0);
        var tail = Math.Min((float)arrow.Traveled, arrow.Heavy == true ? 2.4f : 1.2f);
        for (var i = 0; i < 4; i++) DrawLine(at, at - way * tail * (i + 1) / 4, arrow.Heavy == true ? .06f : .035f, Faint(arrow.Heavy == true ? new XColor(255, 235, 170) : XColor.White, .16f));
        // The strong one burns: a wide hot trail.
        if (arrow.Strong == true)
        {
            var burn = Math.Min((float)arrow.Traveled, 2.8f);
            for (var i = 0; i < 6; i++) DrawLine(at, at - way * burn * (i + 1) / 6, .26f - i * .032f, Faint(i % 2 == 0 ? new XColor(255, 96, 20) : new XColor(255, 196, 70), .42f));
        }
        ArrowPicture(attachment, loaded, at, way, XColor.White, 1, false);
    }
}
