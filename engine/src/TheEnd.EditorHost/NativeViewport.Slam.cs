using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;

namespace TheEnd.EditorHost;

/// <summary>
/// The blow of the men of Artalon: the shield raised and brought down by its own movements, the wave of dust along the ground, the stabs, and
/// those who lie. Movements and pictures the artist has not drawn yet are stood in for; once they are in the packs they are taken by name.
/// </summary>
public sealed partial class NativeViewport
{
    private static SkillDefinition? SlamOf(ActorState actor, ProjectDocument project) =>
        actor.CastSkillId is { } id && actor.Action is ("windup" or "active" or "recovery") && project.Skills.FirstOrDefault(s => s.Id == id) is { Shape: GameWorld.Slam } skill ? skill : null;

    /// <summary>Which movement of the blow it is now and how far into it, ms.</summary>
    private static (RigClip Clip, double Ms)? SlamClip(ChibiRig loaded, string age, ActorState actor, SkillDefinition skill)
    {
        var t = actor.ActionTime; (string Name, double Share) now;
        if (actor.Action == "windup")
        {
            // The stance takes 25 parts of 60, the raising the rest; then the shield is held.
            var up = Math.Max(.01, skill.WindupMs / 1000); const double Stance = 25 / 60.0;
            if (t >= up) return loaded.Clip(age, "artalon_hold") is { } hold ? (hold, (t - up) * 1000) : null;
            now = t / up < Stance ? ("artalon_ready", t / up / Stance) : ("artalon_raise", (t / up - Stance) / (1 - Stance));
        }
        else if (actor.Action == "active" && t >= GameWorld.SlamSeconds && loaded.Clip(age, "artalon_flurry") is { } flurry) return (flurry, Math.Min(.999, (t - GameWorld.SlamSeconds) / (GameWorld.SlamStabs * GameWorld.StabSeconds)) * flurry.DurationMs);
        else now = ("artalon_slam", actor.Action == "active" ? t / GameWorld.SlamSeconds : 1);
        return loaded.Clip(age, now.Name) is { } clip ? (clip, Math.Clamp(now.Share, 0, .999) * clip.DurationMs) : null;
    }
    /// <summary>The stab under way, 0..1, when it has no movement of its own yet; null when nobody stabs.</summary>
    private static float? StabOf(ActorState actor) => actor.Action == "active" && actor.ActionTime >= GameWorld.SlamSeconds
        ? (float)((actor.ActionTime - GameWorld.SlamSeconds) % GameWorld.StabSeconds / GameWorld.StabSeconds) : null;

    /// <summary>The spear thrown out from behind the shield to whom it is meant for, and back.</summary>
    private void DrawStab(PlayAttachment attachment, ChibiRig loaded, RigModule spear, ActorState actor, float part, XPoint feet, XColor tint, Hands hands)
    {
        var goal = new XPoint((float)(actor.CastX ?? actor.X), (float)(actor.CastZ ?? actor.Z)) + new XPoint(0, -.22f); var side = hands.Left ? -1 : 1;
        var number = (int)((actor.ActionTime - GameWorld.SlamSeconds) / GameWorld.StabSeconds); var shoulder = feet + new XPoint(.12f * side, -.95f - .07f * (number % 2));
        var way = goal - shoulder; if (way.LengthSquared() < .05f) way = new(side, .3f); way.Normalize();
        var thrown = part < .5f ? part / .5f : 1 - (part - .5f) / .5f; thrown = thrown * thrown * (3 - 2 * thrown);
        var hand = HeldBy(feet + new XPoint(0, -HandHeight), shoulder + way * (-.3f + .85f * thrown), MeleeTrace.LungeHand);
        if (part is > .3f and < .75f) for (var i = 0; i < 3; i++) { var aside = new XPoint(-way.Y, way.X) * (i - 1) * .1f; DrawLine(hand + aside, hand + aside + way * (.8f - Math.Abs(i - 1) * .2f), .05f, Faint(new XColor(255, 240, 210), .5f * thrown)); }
        DrawHeld(attachment, loaded, spear, hand, way, null, tint, hands);
    }

    private const float FallsFor = .3f, RisesFor = .45f;
    /// <summary>Draws a figure thrown on its back and getting up at the end: the whole picture of it turned about its feet.</summary>
    private bool DrawFallen(ActorState actor, Func<bool> draw)
    {
        var t = (float)actor.ActionTime; var left = (float)(actor.StunSeconds ?? GameWorld.StaggerSeconds) - t;
        var down = Math.Clamp(Math.Min(t / FallsFor, left / RisesFor), 0, 1); down = down * down * (3 - 2 * down); var hop = t < FallsFor ? MathF.Sin(t / FallsFor * MathF.PI) * .35f : 0;
        var breath = down >= 1 ? 1 + MathF.Sin(t * 5) * .015f : 1; var feet = new XPoint((float)actor.X, (float)actor.Z); var away = DrawnLeft(actor) ? 1 : -1;
        void Restart(Matrix matrix) { batch!.End(); batch.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, transformMatrix: matrix); }
        // Lying, the middle of the body is where the feet were, and the back is on the ground.
        Restart(Matrix.CreateTranslation(-feet.X, -feet.Y, 0) * Matrix.CreateScale(breath, 1, 1) * Matrix.CreateRotationZ(away * down * 1.45f) * Matrix.CreateTranslation(feet.X - away * .8f * down, feet.Y - hop - .3f * down, 0) * playMatrix);
        var drawn = draw(); Restart(playMatrix); return drawn;
    }

    /// <summary>The ring of dust and small stones running along the ground from the shield.</summary>
    private void DrawSlamWave(XPoint at, float radius, double age)
    {
        if (age is < 0 or > .6) return;
        if (fxSheets?.GetValueOrDefault("shield_slam_wave") is { } wave)
        {
            var frame = (int)(age * wave.Fps); if (frame < wave.Frames) batch!.Draw(wave.Texture, at, new(frame * wave.Width, 0, wave.Width, wave.Height), XColor.White, 0, wave.Pivot, wave.Metres * (radius / 3), SpriteEffects.None, 0);
            return;
        }
        var part = (float)(age / .6); var far = radius * (1 - (1 - part) * (1 - part)); const int Puffs = 16;
        for (var i = 0; i < Puffs; i++)
        {
            var (sin, cos) = MathF.SinCos(i * MathF.Tau / Puffs + .2f * (i % 3)); var here = at + new XPoint(cos, sin * .5f) * far * (.92f + .08f * (i % 3));
            DrawFx("step_dust", age * .8, here, 0, .9f + .5f * (i % 2));
            if (i % 2 == 0) batch!.Draw(circle!, here + new XPoint(0, -.5f * MathF.Sin(part * MathF.PI) * (.5f + .25f * (i % 4))), null, Faint(new XColor(96, 80, 62), 1 - part), 0, new XPoint(CircleSize / 2f), new XPoint(.07f / CircleSize), SpriteEffects.None, 0);
        }
    }
    /// <summary>What trembles on the ground while the shield is held up.</summary>
    private void DrawHoldDust(ActorState actor, SkillDefinition skill)
    {
        if (actor.Action != "windup" || actor.ActionTime < skill.WindupMs / 1000) return;
        var at = new XPoint((float)actor.X, (float)actor.Z);
        if (fxSheets?.GetValueOrDefault("shield_hold_dust") is not null) { DrawFx("shield_hold_dust", feelNow, at, 0); return; }
        var strength = (float)Math.Clamp((actor.ActionTime - skill.WindupMs / 1000) / Math.Max(.05, (skill.HeldMs ?? GameWorld.SlamHeldMs) / 1000), 0, 1);
        for (var i = 0; i < 7; i++)
        {
            var (sin, cos) = MathF.SinCos(i * MathF.Tau / 7); var jump = MathF.Abs(MathF.Sin((float)feelNow * (13 + i) + i)) * .12f * strength;
            batch!.Draw(circle!, at + new XPoint(cos * .75f, sin * .32f - jump), null, new XColor(104, 88, 68), 0, new XPoint(CircleSize / 2f), new XPoint(.06f / CircleSize), SpriteEffects.None, 0);
        }
    }
    private void DrawSlamAim(ActorState actor, SkillDefinition skill, bool isHero)
    {
        var at = new XPoint((float)actor.X, (float)actor.Z); var ready = actor.Heavy == true; var share = (float)Math.Clamp(actor.ActionTime / Math.Max(.001, GameWorld.SlamFullSeconds(skill)), 0, 1);
        var colour = !isHero ? new XColor(255, 60, 45) : ready ? new XColor(255, 196, 60) : new XColor(110, 180, 255);
        DrawRing(at, (float)skill.Radius, ready ? .07f : .04f, Faint(colour, .8f)); if (!ready) DrawRing(at, (float)skill.Radius * share, .05f, Faint(colour, .5f));
    }
}
