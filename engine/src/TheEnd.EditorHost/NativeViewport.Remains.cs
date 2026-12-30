using System.IO;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;

namespace TheEnd.EditorHost;

/// <summary>What time makes of the dead: the body darkens, slowly gives way to bones, and the bones sink into the ground. How far it is comes from the rules.</summary>
public sealed partial class NativeViewport
{
    private const float BonesPerMetre = 192; private static readonly XPoint BonesPivot = new(160, 152);
    /// <summary>From here on the bones show through the body.</summary>
    private const double BonesShow = .65, BodyFades = .8;
    /// <summary>Bones of any animal that has no skeleton of its own.</summary>
    private const string Heap = "bones_pile";
    private readonly Dictionary<string, (Texture2D Picture, XRectangle Seen)?> remains = [];

    /// <summary>The colour of a body on its way: greyer and browner, and fading once the bones have come through.</summary>
    private static XColor Rotten(XColor tint, ActorState actor)
    {
        if (actor.Action != "dead" || actor.Decay is not { } rot) return tint;
        var dark = XColor.Lerp(tint, new XColor(96, 88, 58), (float)Math.Min(1, rot / BonesShow) * .65f);
        return Faint(dark, (float)Math.Clamp((GameWorld.Bones - rot) / (GameWorld.Bones - BodyFades), 0, 1) * tint.A / 255f);
    }
    /// <summary>The bones under or instead of a body. True when the body itself is not to be drawn any more.</summary>
    private bool DrawRemains(ActorState actor, CharacterDefinition? character, XPoint at)
    {
        if (actor.Action != "dead" || actor.Decay is not { } rot) return false;
        if (rot >= GameWorld.Gone) return true;
        if (rot <= BonesShow) return false;
        var name = Beasts.BeastOf(character?.MotionSet) is { } beast ? Beasts.KindOf(beast) == "scorpion" ? "shell_" + beast : "bones_" + Beasts.KindOf(beast) : "bones_human";
        var bones = BonesPicture(name); if (bones is null && name != "bones_human") bones = BonesPicture(name = Heap);
        if (bones is not { } found) return false;
        var shown = (float)Math.Clamp(Math.Min((rot - BonesShow) / (BodyFades - BonesShow), (GameWorld.Gone - rot) / .2), 0, 1);
        var left = DrawnLeft(actor); var pivot = BonesPivot; var size = 1 / BonesPerMetre;
        if (Beasts.BeastOf(character?.MotionSet) is { } animal && (beastSheets.TryGetValue(animal + "_death", out var body) || beastSheets.TryGetValue(animal + "_idle", out body)))
        {
            // Under the very body that lay there: the pup's are small, the bear's are large.
            if (gaits.TryGetValue(actor.Id, out var gait)) left = gait.Left;
            var frame = body.Loops ? 0 : body.Frames - 1; var (perPixel, aside) = BeastShape.LayBones(body.Shape.Length(frame), body.Shape.Middle(frame), body.Pivot.X, body.Metres * BeastSize(actor), left, found.Seen.Width, name == Heap);
            size = (float)perPixel; at.X += (float)aside; pivot.X = found.Seen.X + found.Seen.Width / 2f;
        }
        if (left) pivot.X = found.Picture.Width - pivot.X;
        batch!.Draw(found.Picture, at, null, Faint(XColor.White, shown), 0, pivot, size, left ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
        return rot >= GameWorld.Bones;
    }
    private (Texture2D Picture, XRectangle Seen)? BonesPicture(string name)
    {
        if (remains.TryGetValue(name, out var known)) return known;
        var file = Path.Combine(AppContext.BaseDirectory, "asset-packs", "remains-v1", name + ".png"); if (!File.Exists(file)) return remains[name] = null;
        try { using var stream = File.OpenRead(file); var picture = Texture2D.FromStream(device, stream); return remains[name] = (picture, FindOpaqueBounds(picture, new(0, 0, picture.Width, picture.Height))); }
        catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException) { return remains[name] = null; }
    }
    private void ClearRemains() { foreach (var bones in remains.Values) bones?.Picture.Dispose(); remains.Clear(); }
}
