using System.IO;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;

namespace TheEnd.EditorHost;

/// <summary>What time makes of the dead: the body darkens, slowly gives way to bones, and the bones sink into the ground. How far it is comes from the rules.</summary>
public sealed partial class NativeViewport
{
    private const float BonesPerMetre = 192; private static readonly XPoint BonesPivot = new(160, 152);
    /// <summary>From here on the bones show through the body.</summary>
    private const double BonesShow = .65, BodyFades = .8;
    private readonly Dictionary<string, Texture2D?> remains = [];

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
        var name = Beasts.BeastOf(character?.MotionSet) is { } beast ? "bones_" + Beasts.KindOf(beast) : "bones_human";
        if (!remains.TryGetValue(name, out var bones))
        {
            var file = Path.Combine(AppContext.BaseDirectory, "asset-packs", "remains-v1", name + ".png");
            try { using var stream = File.OpenRead(file); bones = Texture2D.FromStream(device, stream); } catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException) { bones = null; }
            remains[name] = bones;
        }
        if (bones is null) return false;
        var shown = (float)Math.Clamp(Math.Min((rot - BonesShow) / (BodyFades - BonesShow), (GameWorld.Gone - rot) / .2), 0, 1);
        batch!.Draw(bones, at, null, Faint(XColor.White, shown), 0, BonesPivot, 1 / BonesPerMetre, DrawnLeft(actor) ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
        return rot >= GameWorld.Bones;
    }
    private void ClearRemains() { foreach (var bones in remains.Values) bones?.Dispose(); remains.Clear(); }
}
