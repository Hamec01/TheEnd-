using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;

namespace TheEnd.EditorHost;

/// <summary>Whom the player looks at: the card in the upper right corner. And how the hero is bent when sneaking and hopping.</summary>
public sealed partial class NativeViewport
{
    private TargetCard.Places? CardAt(GameWorldState world, int width, int height, bool outside) =>
        chosenTargetId is not null && width >= 420 && height >= 300 && world.Actors.Any(a => a.Id == chosenTargetId && a.Action != "dead") ? TargetCard.At(width, height) : null;

    private void DrawTargetCard(int width, int height, PlayAttachment attachment, GameWorldState world, bool outside)
    {
        if (CardAt(world, width, height, outside) is not { } at || world.Actors.First(a => a.Id == chosenTargetId) is not { } actor || !playCharacters.TryGetValue(actor.CharacterId, out var character)) return;
        var card = TargetCard.Of(actor, character, world.CombatMode, world.NpcSocialStates.Find(n => n.NpcId == actor.Id)); var s = (float)at.Scale; var enemy = actor.Team == "hostile";
        void Begin() => batch!.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
        Begin(); Plate(at.Panel, new(24, 21, 19, 215), new(120, 92, 48), s); Fill(at.Portrait, new(58, 66, 60));
        var left = (float)at.Bar.X; var line = (float)at.Bar.Height;
        Words(card.Name, Math.Min(17, 17f * 19 / Math.Max(19, card.Name.Length)) * s, new(left, (float)at.Panel.Y + 20 * s), new(250, 224, 160), fromLeft: true);
        Fill(at.Bar, new(12, 11, 11, 235)); var full = at.Bar with { Width = at.Bar.Width * card.Share };
        Fill(full, enemy ? new(186, 38, 36) : new(66, 140, 58)); Fill(full with { Height = full.Height * .38 }, new(255, 255, 255, 34)); Frame(at.Bar, new(8, 7, 7), Math.Max(1, s));
        Words(card.Health, line * .66f, Middle(at.Bar), XColor.White);
        Words(card.About, 13 * s, new(left, (float)at.Bar.Y + line + 13 * s), new(222, 214, 198), fromLeft: true);
        if (card.Hint.Length > 0) Words(card.Hint, 12 * s, new(left, (float)at.Bar.Y + line + 33 * s), new(170, 160, 140), fromLeft: true);
        batch!.End();
        if (!DrawPortrait(at.Portrait, attachment, actor)) DrawPlainPortrait(at.Portrait, actor, character);
        Begin(); Frame(at.Portrait, new(196, 152, 76), Math.Max(1, 2 * s)); batch.End();
    }

    /// <summary>A beast by its head; anyone else drawn as one picture, by the upper part of it.</summary>
    private void DrawPlainPortrait(PlayerHud.Box at, ActorState actor, CharacterDefinition character)
    {
        Texture2D texture; XRectangle source; XPoint middle; float seen; // The middle of what is shown and its width, pixels of the source.
        if (Beasts.BeastOf(character.MotionSet) is { } beast)
        {
            if (!beastSheets.TryGetValue(beast + "_idle", out var sheet)) return;
            var body = (float)sheet.Shape.Length(0); var (along, down) = BeastShape.PlaceOf(true, .5, .5); var (x, y) = sheet.Shape.At(0, along, down);
            (texture, source, middle, seen) = (sheet.Texture, new(0, 0, sheet.Width, sheet.Height), new((float)x, (float)y), body * .62f);
        }
        else if (character.MotionSet is { } set && LibraryTexture(ComposerPackLibrary.MotionEntryId(set, "idle")) is { } motion && clipMeta.TryGetValue(VisualKey(motion.Entry.Id), out var meta))
        {
            var f = meta.Frames[0]; var perMetre = (float)(meta.FrameWidth * WorldLaw.ComposerUnitsPerMetre / meta.CameraSize);
            (texture, source, middle, seen) = (motion.Texture, new(f.X, f.Y, f.W, f.H), new(f.PivotX, f.PivotY - 1.5f * perMetre), 1.5f * perMetre);
        }
        else if ((actorTextureOf.GetValueOrDefault(actor.CharacterId) ?? (actor.PlacementId is { } id ? spriteById.GetValueOrDefault(id)?.TextureId : null)) is { } drawn && textures.TryGetValue(drawn, out var picture))
            (texture, source, middle, seen) = (picture, new(0, 0, picture.Width, picture.Height), new(picture.Width / 2f, picture.Width * .45f), picture.Width);
        else return;
        var zoom = (float)at.Width / Math.Max(1, seen); var before = device!.ScissorRectangle; device.ScissorRectangle = Whole(at);
        batch!.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, Clipped);
        var tint = character.Tint is { Length: 7 } hex ? new XColor(Convert.ToInt32(hex[1..3], 16), Convert.ToInt32(hex[3..5], 16), Convert.ToInt32(hex[5..7], 16)) : XColor.White;
        batch.Draw(texture, Middle(at), source, Hurt(tint, feel.PoseOf(actor, feelNow)), 0, middle, zoom, SpriteEffects.None, 0);
        batch.End(); device.ScissorRectangle = before;
    }

    private double crouch, crouchAt, hopSeen, hopSeenAt;
    /// <summary>How the hero is bent now: bending down and straightening take a moment; null when standing straight.</summary>
    private (float Height, float Wide, float Tall, float Lean)? BendOf(ActorState hero)
    {
        var dt = Math.Clamp(feelNow - crouchAt, 0, .1); crouchAt = feelNow; var down = playWorld?.Sneaking == true && hero.Action == "idle";
        crouch = Math.Clamp(crouch + (down ? dt : -dt) / .14, 0, 1); var low = (float)(crouch * crouch * (3 - 2 * crouch));
        if (playWorld?.Hop is { } hop)
        {
            // The rules go in steps, the arc does not: between two of them its clock runs on.
            if (hop.Time != hopSeen) (hopSeen, hopSeenAt) = (hop.Time, feelNow);
            var part = (float)Math.Clamp((hop.Time + Math.Min(feelNow - hopSeenAt, GameWorld.PartSeconds)) / GameWorld.HopSeconds, 0, 1); var arc = 4 * part * (1 - part);
            return (.62f * arc, 1 + .07f * (1 - arc) - .03f * arc, 1 - .1f * (1 - arc) + .04f * arc, .06f);
        }
        if (playWorld?.Stepping == true) return (.05f, 1.04f, .94f, .1f);
        return low <= 0 ? null : (0, 1 + .06f * low, 1 - .2f * low, .13f * low);
    }
    private bool DrawBent(ActorState actor, (float Height, float Wide, float Tall, float Lean) bend, Func<bool> draw)
    {
        var feet = new XPoint((float)actor.X, (float)actor.Z); var side = DrawnLeft(actor) ? -1 : 1;
        if (bend.Height > 0) batch!.Draw(circle!, feet, null, Faint(XColor.Black, .3f), 0, new XPoint(CircleSize / 2f), new XPoint(.8f, .34f) / CircleSize * (1 - bend.Height * .3f), SpriteEffects.None, 0);
        void Restart(Matrix matrix) { batch!.End(); batch.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, transformMatrix: matrix); }
        Restart(Matrix.CreateTranslation(-feet.X, -feet.Y, 0) * Matrix.CreateScale(bend.Wide, bend.Tall, 1) * Matrix.CreateRotationZ(bend.Lean * side) * Matrix.CreateTranslation(feet.X, feet.Y - bend.Height, 0) * playMatrix);
        var drawn = draw(); Restart(playMatrix); return drawn;
    }
}
