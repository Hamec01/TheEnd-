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
    private void DrawRestingHands(PlayAttachment attachment, ChibiRig loaded, RigClip clip, int frame, RigModule? main, RigModule? off, RigModule? wielded, AttackDefinition? blow, ActorState actor, XPoint feet, XColor tint, Hands hands, float lean, float? stroke = null)
    {
        if (clip.Name is "sit" or "rest" or "council_talk" or "eat_at_hearth" or "tell_stories")
        {
            DrawResting(attachment, loaded, clip, frame, null, false, feet, tint, hands, lean);
            DrawResting(attachment, loaded, clip, frame, null, true, feet, tint, hands, lean);
            return;
        }
        var mainBusy = wielded is not null && wielded == main;
        if (mainBusy && (main!.TwoHanded || bows.ContainsKey(main.Id))) return; // Both are on it.
        // The far hand first, so the near one lies over it.
        if (wielded?.Category != "shield" && off?.Category != "shield") DrawResting(attachment, loaded, clip, frame, off, false, feet, tint, hands, lean);
        if (mainBusy) return;
        if (main is null && blow is not null)
        {
            wieldedLater.Add(() => DrawPunch(blow, actor, feet, tint, hands)); return; // Over whom it lands on, as a blade is.
        }
        DrawResting(attachment, loaded, clip, frame, main, true, feet, tint, hands, lean, stroke);
    }

    private void DrawResting(PlayAttachment attachment, ChibiRig loaded, RigClip clip, int frame, RigModule? held, bool main, XPoint feet, XColor tint, Hands hands, float lean, float? stroke = null)
    {
        const float unit = (float)(1 / WorldLaw.ComposerUnitsPerMetre);
        var bow = held is not null && bows.TryGetValue(held.Id, out var strung) ? strung : null;
        var place = RigHands.At(clip, frame, main, held is not null, bow is not null, hands.Girth, hands.Stature); if (stroke is { } share) place = Hammering(place, share); var side = hands.Left ? -1 : 1;
        XPoint On(double x, double y) => feet + Turn(new XPoint((float)x * side, (float)y) * unit, lean);
        var at = On(place.X, place.Y); hands = hands with { Chest = On(place.ShoulderX, place.ShoulderY) };
        if (held is not null && RigTexture(attachment, loaded.AtlasFile(held.Atlas)) is { } texture)
        {
            var rect = new XRectangle(held.Rect[0], held.Rect[1], held.Rect[2], held.Rect[3]); var flip = held.Mirror != hands.Left;
            var grip = bow?.Grip ?? GripOf(held).Grip;
            batch!.Draw(texture, at, rect, tint, (float)place.Lean * side + lean, new XPoint(flip ? rect.Width - grip.X : grip.X, grip.Y),
                new XPoint((float)held.Size[0] / rect.Width, (float)held.Size[1] / rect.Height) * unit * (float)place.Scale, flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
        }
        var seated = clip.Name is "sit" or "rest" or "council_talk" or "eat_at_hearth" or "tell_stories";
        var angle = (float)place.Lean * side + lean;
        DrawHand(hands, held is null ? Relaxed : Grip, at, tint, second: !main, size: (float)place.Scale,
            wrist: seated ? new XPoint(MathF.Sin(angle), -MathF.Cos(angle)) : null);
    }

    /// <summary>When in a stroke the hammer lands.</summary>
    private const float Lands = .62f;
    /// <summary>Where one is in the stroke of the hammer, 0..1; two carpenters do not strike together.</summary>
    private float StrokeOf(string who) => (float)((feelNow / GameWorld.HammerStroke + (SeedOf(who) & 255) / 256.0) % 1);
    /// <summary>The hammer goes up slowly, comes down at once and rests a moment.</summary>
    private static RigHands.Place Hammering(RigHands.Place place, float share)
    {
        var up = share < .45f ? MathF.Sin(share / .45f * MathF.PI / 2) : share < Lands ? 1 - MathF.Pow((share - .45f) / (Lands - .45f), 2) : 0;
        return place with { X = place.X + 14 - 20 * up, Y = place.Y + 8 - 52 * up, Lean = 1.75 - 2.15 * up };
    }
    private readonly Dictionary<string, long> struckAt = new(StringComparer.Ordinal);
    /// <summary>The knock and the chips when a hammer lands.</summary>
    private void HearHammers(GameWorldState world)
    {
        foreach (var actor in world.Actors)
        {
            if (actor.Mends is not { } id || actor.Moving) { struckAt.Remove(actor.Id); continue; }
            var count = (long)Math.Floor(feelNow / GameWorld.HammerStroke + (SeedOf(actor.Id) & 255) / 256.0 + 1 - Lands);
            if (struckAt.TryGetValue(actor.Id, out var before) && before != count)
            {
                chippedAt[id] = feelNow; var far = Math.Sqrt(Math.Pow(world.Actors[0].X - actor.X, 2) + Math.Pow(world.Actors[0].Z - actor.Z, 2));
                if (far < 22) PlaySound("hammer", .75 * (1 - far / 24), pitch: (count % 3 - 1) * .06);
            }
            struckAt[actor.Id] = count;
        }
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
