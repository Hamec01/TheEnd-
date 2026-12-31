using System.IO;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;

namespace TheEnd.EditorHost;

/// <summary>
/// The leap with a blow from above: its button (held to prepare, let go to jump), the place of landing under the cursor, the crouch, the
/// flight and the broken ground.
/// </summary>
public sealed partial class NativeViewport
{
    /// <summary>The button of the leap being held, until it is really let go; its skill.</summary>
    private int? leapKey; private string? leapSkill; private bool cursorHidden;
    private readonly Dictionary<string, (double Born, float X, float Z, float Radius, string Look)> craters = [];
    private readonly Dictionary<string, (double Born, XPoint At, float Radius)> slams = [];
    private const double CraterSeconds = 6;
    private Matrix playMatrix = Matrix.Identity;

    private static SkillDefinition? LeapOf(ActorState actor, ProjectDocument project) =>
        actor.CastSkillId is { } id && actor.Action is ("windup" or "active" or "recovery") && project.Skills.FirstOrDefault(s => s.Id == id) is { Shape: GameWorld.Leap } skill ? skill : null;

    private void SendLeap(PlayAttachment attachment, PlayerInput input)
    {
        try { attachment.Sessions.Order(attachment.SessionId, input); }
        catch (Exception error) when (error is InvalidDataException or KeyNotFoundException) { PlayMessage?.Invoke(error.Message); }
    }
    /// <summary>Asked every frame: a button let go in another window sends nothing here, and a window left behind must not jump by itself.</summary>
    private void AskLeap(PlayAttachment attachment)
    {
        var prepares = playWorld is { } world && world.Actors[0].Action == "windup" && LeapOf(world.Actors[0], attachment.Project) is not null;
        if (leapKey is { } key)
        {
            if (GetFocus() != Handle) { leapKey = null; SendLeap(attachment, new() { Type = "stop" }); }
            else if ((GetAsyncKeyState(key) & 0x8000) == 0) LetGoLeap(attachment);
        }
        var hide = prepares && leapKey is not null; if (hide == cursorHidden) return;
        cursorHidden = hide; SetCursor(hide ? IntPtr.Zero : LoadCursor(IntPtr.Zero, 32512));
    }
    private void LetGoLeap(PlayAttachment attachment)
    {
        if (leapKey is null) return;
        leapKey = null; SendLeap(attachment, new() { Type = "release", SkillId = leapSkill });
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr SetCursor(IntPtr cursor);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "LoadCursorW")] private static extern IntPtr LoadCursor(IntPtr instance, int name);

    /// <summary>Where the leap will come down: how far it can be, the ground it strikes, the middle where it strikes hardest, how ready it is.</summary>
    private void DrawLeapAim(ActorState actor, SkillDefinition skill, bool isHero)
    {
        XPoint from = new((float)actor.X, (float)actor.Z), at = new((float)(actor.CastX ?? actor.X), (float)(actor.CastZ ?? actor.Z)); var radius = (float)skill.Radius;
        var ready = actor.Heavy == true; var share = (float)Math.Clamp(actor.ActionTime / Math.Max(.001, skill.WindupMs / 1000), 0, 1);
        var colour = !isHero ? new XColor(255, 60, 45) : ready ? new XColor(255, 196, 60) : new XColor(255, 130, 50);
        if (isHero) DrawRing(from, (float)skill.Range, .04f, Faint(XColor.White, .4f));
        void Disc(float r, float shown) => batch!.Draw(circle!, at, null, Faint(colour, shown), 0, new XPoint(CircleSize / 2f), new XPoint(r * 2 / CircleSize), SpriteEffects.None, 0);
        Disc(radius, .2f); Disc(radius * .4f, .3f); Disc(radius * share, .16f);
        DrawRing(at, radius, ready ? .09f : .05f, Faint(colour, .95f)); DrawRing(at, radius * .4f, .03f, Faint(colour, .7f));
        // A small cross in the middle: the point one aims with.
        DrawLine(at - new XPoint(.14f, 0), at + new XPoint(.14f, 0), .035f, Faint(XColor.White, .9f)); DrawLine(at - new XPoint(0, .14f), at + new XPoint(0, .14f), .035f, Faint(XColor.White, .9f));
    }

    /// <summary>How the body is bent now: height over the ground, metres, how wide and how tall it is, how far it leans to where it goes.</summary>
    private static (float Height, float Wide, float Tall, float Lean) LeapBody(ActorState actor, SkillDefinition skill)
    {
        var t = (float)actor.ActionTime;
        if (actor.Action == "windup")
        {
            var down = Math.Clamp(t / .3f, 0, 1); down = down * down * (3 - 2 * down);
            var tremble = actor.Heavy == true ? MathF.Sin(t * 70) * .012f : MathF.Sin(t * 5) * .008f;
            return (0, 1 + .13f * down, 1 - .26f * down + tremble, .1f * down);
        }
        if (actor.Action == "recovery") { var left = 1 - Math.Clamp(t / .35f, 0, 1); return (0, 1 + .17f * left, 1 - .28f * left, .12f * left); }
        var part = LeapPart(actor, skill);
        return (4 * 1.7f * part * (1 - part), 1 - .07f * MathF.Sin(part * MathF.PI), 1 + .1f * MathF.Sin(part * MathF.PI), .1f + .25f * part);
    }
    private static float LeapPart(ActorState actor, SkillDefinition skill) => (float)Math.Clamp(actor.ActionTime / Math.Max(.001, skill.DelayMs / 1000), 0, 1);

    /// <summary>Draws a figure bent and lifted by its leap: the whole picture of it, hands and weapon with it.</summary>
    private bool DrawLeaping(ActorState actor, SkillDefinition skill, Func<bool> draw)
    {
        var (height, wide, tall, lean) = LeapBody(actor, skill); var feet = new XPoint((float)actor.X, (float)actor.Z); var side = DrawnLeft(actor) ? -1 : 1;
        if (actor.Action == "active")
        {
            batch!.Draw(circle!, feet, null, Faint(XColor.Black, .3f), 0, new XPoint(CircleSize / 2f), new XPoint(.9f, .38f) / CircleSize * (1 - height * .2f), SpriteEffects.None, 0);
            // Lines of speed behind, along the arc already flown.
            var way = new XPoint((float)((actor.CastX ?? actor.X) - actor.X), (float)((actor.CastZ ?? actor.Z) - actor.Z)); var part = LeapPart(actor, skill);
            if (part is > .05f and < .98f) way /= 1 - part; else way = XPoint.Zero;
            for (var line = 0; line < 5 && way != XPoint.Zero; line++)
            {
                XPoint? last = null; var lift = -.35f - line * .38f;
                for (var i = 0; i <= 7; i++)
                {
                    var then = part - (.06f + line % 2 * .05f) - i * .045f; if (then < 0) break;
                    var at = feet - way * (part - then) + new XPoint(0, lift - 4 * 1.7f * then * (1 - then));
                    if (last is { } before) DrawLine(before, at, .09f * (1 - i / 8f), Faint(line % 2 == 0 ? new XColor(255, 236, 190) : new XColor(255, 150, 60), .8f * (1 - i / 8f)));
                    last = at;
                }
            }
        }
        void Restart(Matrix matrix) { batch!.End(); batch.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, transformMatrix: matrix); }
        Restart(Matrix.CreateTranslation(-feet.X, -feet.Y, 0) * Matrix.CreateScale(wide, tall, 1) * Matrix.CreateRotationZ(lean * side) * Matrix.CreateTranslation(feet.X, feet.Y - height, 0) * playMatrix);
        var drawn = draw(); Restart(playMatrix); return drawn;
    }

    /// <summary>The weapon of a leap: drawn back in the crouch, raised over the head in the flight, brought down in front on landing.</summary>
    private void DrawLeapBlade(PlayAttachment attachment, ChibiRig loaded, RigModule weapon, ActorState actor, SkillDefinition skill, XPoint feet, XColor tint, Hands hands)
    {
        var side = hands.Left ? -1 : 1;
        // The hand from the feet, and where the weapon points: degrees from straight up, forward is positive.
        (XPoint Hand, float Angle) back = (new(-.34f, -.72f), -118), over = (new(-.62f, -1.62f), -32), down = (new(.52f, -.55f), 112);
        float t; (XPoint Hand, float Angle) a, b;
        if (actor.Action == "windup") (a, b, t) = ((new(.3f, -.62f), 20), back, Math.Clamp((float)actor.ActionTime / .3f, 0, 1));
        else if (actor.Action == "recovery") (a, b, t) = (down, down, 0);
        else { var part = LeapPart(actor, skill); (a, b, t) = part < .72f ? (back, over, Math.Clamp(part / .45f, 0, 1)) : (over, down, Math.Clamp((part - .72f) / .26f, 0, 1)); }
        t = t * t * (3 - 2 * t);
        XPoint Along(float degrees) { var (sin, cos) = MathF.SinCos(degrees * MathF.PI / 180); return new(sin * side, -cos); }
        var hand = XPoint.Lerp(a.Hand, b.Hand, t); var angle = a.Angle + (b.Angle - a.Angle) * t; hand = HeldBy(feet + new XPoint(0, -HandHeight), feet + new XPoint(hand.X * side, hand.Y), MeleeTrace.LungeHand);
        // The path of the falling weapon glows behind it.
        if (a == over && b == down && t > 0 || actor.Action == "recovery" && actor.ActionTime < .1)
        {
            var reached = actor.Action == "recovery" ? down.Angle : angle; const float length = 1.05f; XPoint? last = null;
            for (var i = 0; i <= 12; i++)
            {
                var at = hand + Along(over.Angle + (reached - over.Angle) * i / 12) * length;
                if (last is { } before) DrawLine(before, at, .3f * i / 12, Faint(new XColor(255, 205, 120), .75f * i / 12));
                last = at;
            }
        }
        DrawHeld(attachment, loaded, weapon, hand, Along(angle), null, tint, hands);
    }

    /// <summary>The broken ground where someone came down, under everyone's feet: seen first with the splinters thrown up, then fading.</summary>
    private void DrawCraters(GameWorldState world, ProjectDocument project)
    {
        foreach (var effect in world.Effects)
            if (effect.Kind == "impact" && !craters.ContainsKey(effect.Id) && project.Skills.FirstOrDefault(s => s.Id == effect.SkillId) is { Shape: GameWorld.Leap or GameWorld.Slam } skill)
            {
                if (skill.Shape == GameWorld.Slam) slams[effect.Id] = (feelNow - effect.Time, new((float)effect.X, (float)effect.Z), (float)skill.Radius);
                craters[effect.Id] = (feelNow - effect.Time, (float)effect.X, (float)effect.Z, (float)(skill.Shape == GameWorld.Slam ? skill.Radius * .6 : skill.Radius), GroundUnder(project, effect.X, effect.Z));
                if (Math.Abs(effect.X - world.Actors[0].X) < 12 && Math.Abs(effect.Z - world.Actors[0].Z) < 12) feel.Stomp(feelNow);
            }
        foreach (var actor in world.Actors) if (actor.CastSkillId is not null && SlamOf(actor, project) is { } held) DrawHoldDust(actor, held);
        foreach (var (id, crater) in craters.ToList())
        {
            var age = feelNow - crater.Born; if (age > CraterSeconds || age < -1) { craters.Remove(id); continue; }
            var at = new XPoint(crater.X, crater.Z); var size = crater.Radius / LeapPictureRadius;
            if (crater.Look == GroundLook.Water)
            {
                // Water does not break: rings run over it.
                for (var ring = 0; ring < 3; ring++) if ((age - ring * .18) / 1.1 is > 0 and < 1 and var part) DrawRing(at, crater.Radius * (.3f + 1.1f * (float)part), .07f, Faint(new XColor(225, 243, 250), .8f * (1 - (float)part)));
                continue;
            }
            string Picture(string id) => GroundLook.Picture(id, crater.Look, known => fxSheets?.ContainsKey(known) == true);
            if (fxSheets?.GetValueOrDefault(Picture("ground_crack")) is { } crack) batch!.Draw(crack.Texture, at, null, Faint(XColor.White, (float)Math.Clamp((CraterSeconds - age) / 1.5, 0, 1)), 0, crack.Pivot, crack.Metres * size, SpriteEffects.None, 0);
            else DrawRing(at, crater.Radius, .08f, Faint(new XColor(90, 45, 30), (float)Math.Clamp(1 - age / CraterSeconds, 0, 1)));
            if (fxSheets?.GetValueOrDefault(Picture("ground_burst")) is { } burst && (int)(Math.Max(0, age) * burst.Fps) is var frame && frame < burst.Frames)
                batch!.Draw(burst.Texture, at, new(frame * burst.Width, 0, burst.Width, burst.Height), XColor.White, 0, burst.Pivot, burst.Metres * size, SpriteEffects.None, 0);
        }
        foreach (var (id, slam) in slams.ToList()) if (feelNow - slam.Born > 1 || feelNow < slam.Born - 1) slams.Remove(id); else DrawSlamWave(slam.At, slam.Radius, feelNow - slam.Born);
    }
    /// <summary>What the ground is at a place, for the pictures of blows into it.</summary>
    private string GroundUnder(ProjectDocument project, double x, double z) =>
        TheEnd.Runtime.Foundation.Rooms.At(project, x, z) is { } room ? GroundLook.Of(room) : GroundLook.Of(covers?.GroundAt(x, z));
    /// <summary>The radius the pictures are drawn for: 154 pixels at 96 to the metre.</summary>
    private const float LeapPictureRadius = 1.6f;
}
