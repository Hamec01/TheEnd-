using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;

namespace TheEnd.EditorHost;

/// <summary>The lunge: the weapon drawn back to the body, the way it will go, the flight after the point. The whirl round oneself: the ring it reaches, the outer band where the tip strikes hardest, the figure turning with its weapon.</summary>
public sealed partial class NativeViewport
{
    private static SkillDefinition? WhirlOf(ActorState actor, ProjectDocument project) =>
        actor.CastSkillId is { } id && actor.Action is ("windup" or "active" or "recovery") && project.Skills.FirstOrDefault(s => s.Id == id) is { Shape: SkillBlow.Spin } skill ? skill : null;

    private static SkillDefinition? LungeOf(ActorState actor, ProjectDocument project) =>
        actor.CastSkillId is { } id && actor.Action is ("windup" or "active" or "recovery") && project.Skills.FirstOrDefault(s => s.Id == id) is { Shape: SkillBlow.Lunge } skill ? skill : null;
    private static SkillDefinition? GatheredOf(ActorState actor, ProjectDocument project) => WhirlOf(actor, project) ?? LungeOf(actor, project);

    /// <summary>How far the weapon is from its place in a thrust, metres along the blow: drawn back onto the body while held, thrown out past it, then at rest.</summary>
    private static float LungePull(ActorState actor, SkillDefinition skill, AttackDefinition blow)
    {
        const float Back = -.72f, Out = .16f; var t = (float)actor.ActionTime;
        if (actor.Action == "windup") { var part = Math.Clamp(t / (float)Math.Max(.05, SkillBlow.FullSeconds(skill)), 0, 1); return Back * (1 - (1 - part) * (1 - part)); }
        if (actor.Action == "recovery") return Out * (1 - Math.Clamp(t / .15f, 0, 1));
        var thrown = Math.Clamp(t / (float)(blow.ActiveMs / 1000) / .3f, 0, 1); var from = actor.Heavy == true ? Back : Back * .4f; return from + (Out - from) * thrown;
    }
    /// <summary>The body sways back with the weapon and throws itself after it.</summary>
    private static float LungeLean(ActorState actor, ProjectDocument project, AttackDefinition? blow)
    {
        if (blow is null || LungeOf(actor, project) is not { } skill) return 0;
        var pull = LungePull(actor, skill, blow); var bent = actor.Action == "windup" ? pull * .14f : actor.Action == "active" ? .24f : .24f * (1 - Math.Clamp((float)actor.ActionTime / .18f, 0, 1));
        return bent * (float)(actor.AttackFacingX ?? actor.FacingX);
    }
    /// <summary>Lines of speed along the weapon while the body flies after it, gone a moment after.</summary>
    private void DrawLungeStreaks(ActorState actor, AttackDefinition blow, XPoint hand, XPoint tip)
    {
        var shown = actor.Action == "active" ? Math.Min(1, (float)(actor.ActionTime / (blow.ActiveMs / 1000)) * 3) : actor.Action == "recovery" ? 1 - (float)actor.ActionTime / .14f : 0; if (shown <= 0 || tip == hand) return;
        var along = XPoint.Normalize(tip - hand); var across = new XPoint(-along.Y, along.X); var length = actor.Heavy == true ? 1.5f : .8f;
        for (var i = 0; i < 5; i++)
        {
            var aside = (i - 2) * .13f; var end = tip + along * (.2f - Math.Abs(i - 2) * .16f) + across * aside; var part = length * (1 - Math.Abs(i - 2) * .18f); const int Pieces = 6;
            for (var n = 0; n < Pieces; n++) DrawLine(end - along * part * n / Pieces, end - along * part * (n + 1) / Pieces, .05f * (1 - n / (float)Pieces), Faint(i % 2 == 0 ? new XColor(255, 244, 214) : new XColor(255, 176, 92), .75f * shown * (1 - n / (float)Pieces)));
        }
    }
    /// <summary>The strip the point will go along: the short one at once, the whole when the weapon is drawn fully back.</summary>
    private void DrawLungeWay(ActorState actor, SkillDefinition skill, ProjectDocument project, XPoint origin, XPoint facing, bool isHero)
    {
        if (isHero && actor.ActionTime < .12 || playWorld is not { } world || MeleeView.Current(project, world, actor) is not { } blow) return;
        var ready = actor.Heavy == true; var colour = !isHero ? new XColor(255, 50, 40) : ready ? new XColor(255, 196, 60) : new XColor(110, 180, 255);
        DrawBeam(origin, facing, (float)(SkillBlow.Carries(skill, true) + blow.Reach), .5f, new XColor(colour.R, colour.G, colour.B, (byte)(isHero ? 45 : 110)));
        DrawBeam(origin, facing, (float)(SkillBlow.Carries(skill, ready) + blow.Reach), .5f, new XColor(colour.R, colour.G, colour.B, (byte)(isHero ? 60 : 110)));
    }

    /// <summary>To which side the blade points while it goes round; null when nobody whirls.</summary>
    private double? WhirlSide(ActorState actor)
    {
        if (actor.Action != "active" || actor.CastSkillId is null || play is not { } attachment || playWorld is not { } world || WhirlOf(actor, attachment.Project) is null || MeleeView.Current(attachment.Project, world, actor) is not { } blow) return null;
        return Math.Cos(MeleeTrace.At(0, 0, actor.AttackFacingX ?? actor.FacingX, actor.AttackFacingZ ?? actor.FacingZ, blow, actor.ActionTime / (blow.ActiveMs / 1000)).Angle);
    }

    private void DrawWhirlReach(ActorState actor, SkillDefinition skill, ProjectDocument project, bool isHero)
    {
        // A tap turns at once: the ring would only blink.
        if (isHero && actor.ActionTime < .12 || playWorld is not { } world || MeleeView.Current(project, world, actor) is not { } blow) return;
        var at = new XPoint((float)actor.X, (float)actor.Z); var reach = (float)blow.Reach; var ready = actor.Heavy == true; var share = (float)Math.Clamp(actor.ActionTime / Math.Max(.001, SkillBlow.FullSeconds(skill)), 0, 1);
        var colour = !isHero ? new XColor(255, 60, 45) : ready ? new XColor(255, 196, 60) : new XColor(110, 180, 255); var tip = (float)(MeleeTrace.Hand + (blow.Reach - MeleeTrace.Hand) * SkillBlow.TipShare);
        DrawRing(at, reach + .35f, ready ? .07f : .04f, Faint(colour, .8f)); DrawRing(at, tip, .03f, Faint(colour, .55f));
        if (!ready) DrawRing(at, tip * share, .05f, Faint(colour, .5f));
    }
}
