using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;

namespace TheEnd.EditorHost;

/// <summary>Hands at rest and on the walk: hanging free, or closed on what the character carries.</summary>
public sealed partial class NativeViewport
{
    /// <summary>Both hands of a figure that does not use them now. What is swung or raised in front has its own hands (DrawWielded).</summary>
    private void DrawRestingHands(PlayAttachment attachment, ChibiRig loaded, RigClip clip, int frame, RigModule? main, RigModule? off, RigModule? wielded, AttackDefinition? blow, ActorState actor, XPoint feet, XColor tint, Hands hands, float lean)
    {
        var mainBusy = wielded is not null && wielded == main;
        if (mainBusy && (main!.TwoHanded || bows.ContainsKey(main.Id))) return; // Both are on it.
        // The far hand first, so the near one lies over it.
        if (wielded?.Category != "shield" && off?.Category != "shield") DrawResting(attachment, loaded, clip, frame, off, false, feet, tint, hands, lean);
        if (mainBusy) return;
        if (main is null && blow is not null)
        {
            wieldedLater.Add(() => DrawPunch(blow, actor, feet, tint, hands)); return; // Over whom it lands on, as a blade is.
        }
        DrawResting(attachment, loaded, clip, frame, main, true, feet, tint, hands, lean);
    }

    private void DrawResting(PlayAttachment attachment, ChibiRig loaded, RigClip clip, int frame, RigModule? held, bool main, XPoint feet, XColor tint, Hands hands, float lean)
    {
        const float unit = (float)(1 / WorldLaw.ComposerUnitsPerMetre);
        var bow = held is not null && bows.TryGetValue(held.Id, out var strung) ? strung : null;
        var place = RigHands.At(clip, frame, main, held is not null, bow is not null); var side = hands.Left ? -1 : 1;
        XPoint On(double x, double y) => feet + Turn(new XPoint((float)x * side, (float)y) * unit, lean);
        var at = On(place.X, place.Y); hands = hands with { Chest = On(place.ShoulderX, place.ShoulderY) };
        if (held is not null && RigTexture(attachment, loaded.AtlasFile(held.Atlas)) is { } texture)
        {
            var rect = new XRectangle(held.Rect[0], held.Rect[1], held.Rect[2], held.Rect[3]); var flip = held.Mirror != hands.Left;
            var grip = bow?.Grip ?? GripOf(held).Grip;
            batch!.Draw(texture, at, rect, tint, (float)place.Lean * side + lean, new XPoint(flip ? rect.Width - grip.X : grip.X, grip.Y),
                new XPoint((float)held.Size[0] / rect.Width, (float)held.Size[1] / rect.Height) * unit * (float)place.Scale, flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
        }
        DrawHand(hands, held is null ? Relaxed : Grip, at, tint, second: !main, size: (float)place.Scale);
    }

    /// <summary>A blow of the bare fist: drawn back while it is prepared, out along the blow while it lands.</summary>
    private void DrawPunch(AttackDefinition blow, ActorState actor, XPoint feet, XColor tint, Hands hands)
    {
        var facing = new XPoint((float)(actor.AttackFacingX ?? actor.FacingX), (float)(actor.AttackFacingZ ?? actor.FacingZ));
        var done = (float)Math.Clamp(actor.ActionTime * 1000 / Math.Max(1, actor.Action switch { "windup" => blow.WindupMs, "active" => blow.ActiveMs, _ => blow.RecoveryMs }), 0, 1);
        var reach = actor.Action switch { "windup" => .5f - .2f * done, "active" => .3f + .7f * done, _ => 1 - .5f * done };
        DrawHand(hands, Fist, feet + facing * reach - new XPoint(0, HandHeight), tint);
    }
}
