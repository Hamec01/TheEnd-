using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using Microsoft.Xna.Framework.Graphics;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;

namespace TheEnd.EditorHost;

/// <summary>Draws what a fight has left on a figure: <see cref="BodyMarks"/> says what and where.</summary>
public sealed partial class NativeViewport
{
    private const float RigUnit = (float)(1 / WorldLaw.ComposerUnitsPerMetre);
    private static readonly XColor OldBlood = new(125, 18, 20), DeepBlood = new(78, 10, 14), Graze = new(196, 78, 66);

    /// <summary>The sheet of the wounds' pack for each kind of mark; on the face some have a smaller drawing of their own.</summary>
    private static readonly Dictionary<string, string> WoundSheets = new()
    {
        ["blood"] = "wound_blood", ["smear"] = "blood_clothes_extra", ["pierce"] = "wound_pierce", ["chop"] = "wound_chop_body", ["bruise"] = "bruise_body",
        ["cut"] = "wound_cut", ["scrape"] = "wound_scrape", ["face-splash"] = "blood_face", ["face-chop"] = "wound_chop_face", ["face-bruise"] = "bruise_face"
    };

    private static XPoint OnQuad(in RigQuad quad, double u, double v, bool left, XPoint feet, float lean)
    {
        var (x, y) = ChibiRig.PointOn(quad.Whole, u, v, left); return feet + Turn(new XPoint((float)x, (float)y) * RigUnit, lean);
    }

    /// <summary>Marks of one part, drawn right after it: what lies over the part lies over its blood too.</summary>
    private void DrawWounds(string actorId, in RigQuad quad, bool face, bool left, XPoint feet, float lean, XColor tint, bool helmet = false)
    {
        var (sideX, sideY) = ChibiRig.WayOn(quad, 1, 0, left); var turned = MathF.Atan2((float)sideY, (float)sideX) + lean; if (left) turned += MathF.PI;
        // A face takes up a quarter of its cell; a child's is smaller than a grown man's, and so are its scratches.
        var size = (float)quad.Whole.Width * RigUnit * (face ? .085f : .2f);
        foreach (var wound in feel.Body.Wounds(actorId, face))
        {
            if (wound.Kind == "bruise" && quad.Module != "body") continue; // Under the clothes nobody sees it.
            var (u, v) = helmet ? BodyMarks.UnderHelmet(wound) : (wound.U, wound.V); var at = OnQuad(quad, u, v, left, feet, lean);
            DrawMark(wound, at, turned, size, face, left, tint);
        }
    }
    private void DrawMark(in BodyMarks.Wound wound, XPoint at, float turned, float size, bool face, bool left, XColor tint)
    {
        var angle = turned + (float)wound.Turn * (left ? -1 : 1);
        if (WoundSheets.GetValueOrDefault(wound.Kind) is { } id && fxSheets?.GetValueOrDefault(id) is { } sheet)
        {
            // Seen from the height of the game a scratch as thin as it is drawn would be lost: larger than life, and laid twice, a hair apart.
            var scale = sheet.Metres * size / (face ? .238f : .26f) * (wound.Kind switch { "blood" or "smear" or "chop" or "bruise" => 1.25f, "pierce" => 1.45f, "face-bruise" => 1.6f, _ => 1.3f });
            // Blood runs down: a drawn mark is only a little askew.
            var askew = turned + (angle - turned) * .4f; var cell = new XRectangle(wound.Look % sheet.Frames * sheet.Width, 0, sheet.Width, sheet.Height);
            for (var pass = 0; pass < (face && wound.Kind != "face-splash" ? 2 : 1); pass++)
                batch!.Draw(sheet.Texture, at + new XPoint(0, pass * size * .05f), cell, tint, askew, sheet.Pivot, scale, left ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
            return;
        }
        var along = new XPoint(MathF.Cos(angle), MathF.Sin(angle)); var across = new XPoint(-along.Y, along.X);
        void Stroke(float from, float to, float off, float thick, XColor colour) => DrawLine(at + (along * from + across * off) * size, at + (along * to + across * off) * size, thick * size, Faint(Times(colour, tint), .9f));
        void Blot(float x, float y, float wide, XColor colour) => batch!.Draw(circle!, at + (along * x + across * y) * size, null, Faint(Times(colour, tint), .85f), angle, new XPoint(CircleSize / 2f), new XPoint(wide, wide * .8f) * size / CircleSize, SpriteEffects.None, 0);
        var uneven = (float)CombatFeel.Roll(wound.Look, 5, 1) * .2f;
        switch (wound.Kind)
        {
            case "cut" or "chop" or "face-chop": Stroke(-.5f, .5f, 0, .2f, DeepBlood); Stroke(-.4f, .42f, 0, .1f, OldBlood); Blot(-.1f, .22f, .22f, OldBlood); Blot(-.08f, .5f + uneven, .15f, OldBlood); break;
            case "scrape" or "face-bruise" or "bruise": Stroke(-.45f, .3f, -.22f, .07f, Graze); Stroke(-.3f, .5f, 0, .09f, Graze); Stroke(-.42f, .28f, .22f, .07f, Graze); break;
            case "pierce": Blot(0, 0, .5f, OldBlood); Blot(.02f, .24f, .28f, OldBlood); Blot(0, 0, .22f, DeepBlood); break;
            default: Blot(0, 0, .72f, OldBlood); Blot(.32f, .12f + uneven, .42f, OldBlood); Blot(-.36f, .1f, .34f + uneven, OldBlood); Blot(.05f, .42f, .26f, OldBlood); Blot(-.02f, -.02f, .36f, DeepBlood); Blot(.62f, -.2f, .13f, OldBlood); break;
        }
    }
    private static XColor Times(XColor a, XColor b) => new((byte)(a.R * b.R / 255), (byte)(a.G * b.G / 255), (byte)(a.B * b.B / 255), (byte)255);

    /// <summary>Arrows standing in the chest, in the head, or in the shield where it hangs; they are over the figure, so it is seen what has hit it.</summary>
    private void DrawArrowsIn(PlayAttachment attachment, ChibiRig loaded, string actorId, in RigQuad quad, bool shield, bool head, bool left, XPoint feet, float lean, XColor tint)
    {
        foreach (var arrow in feel.Body.Arrows(actorId, feelNow))
        {
            if (arrow.InShield != shield || arrow.InHead != head) continue;
            var (x, y) = ChibiRig.WayOn(quad, arrow.DirX, arrow.DirY, left);
            DrawStuck(attachment, loaded, OnQuad(quad, arrow.U, arrow.V, left, feet, lean), Turn(new XPoint((float)x, (float)y), lean), tint, (float)arrow.Shown);
        }
    }
    /// <summary>An arrow whose head has gone in: the shaft and the feathers stand out of the place it struck.</summary>
    private void DrawStuck(PlayAttachment attachment, ChibiRig loaded, XPoint at, XPoint way, XColor tint, float shown)
    {
        arrowModule ??= loaded.Modules.Values.FirstOrDefault(m => m.Slot == "token_projectile");
        if (arrowModule is not { } arrow || RigTexture(attachment, loaded.AtlasFile(arrow.Atlas)) is not { } texture) { DrawLine(at - way * .45f, at, .05f, Faint(new XColor(120, 80, 45), shown)); return; }
        var hidden = (int)(arrow.Rect[3] * .26f); var rect = new XRectangle(arrow.Rect[0], arrow.Rect[1] + hidden, arrow.Rect[2], arrow.Rect[3] - hidden);
        batch!.Draw(texture, at, rect, Faint(tint, shown), MathF.Atan2(way.Y, way.X) + MathF.PI / 2, new XPoint(rect.Width / 2f, 0), (float)(arrow.Size[1] / WorldLaw.ComposerUnitsPerMetre) * 1.15f / arrow.Rect[3], SpriteEffects.None, 0);
    }
}
