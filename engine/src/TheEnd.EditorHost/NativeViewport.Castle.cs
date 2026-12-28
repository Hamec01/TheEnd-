using System.IO;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Vector3 = Microsoft.Xna.Framework.Vector3;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;

namespace TheEnd.EditorHost;

/// <summary>
/// Castles on the screen. What is high is drawn as much above its place on the ground. The stone of the walls and stairs is a skin over their
/// bodies, so a wall may go any way; towers, gatehouses, battlements and leaves are pictures. What hides the hero goes pale round them.
/// </summary>
public sealed partial class NativeViewport
{
    private readonly Dictionary<string, Texture2D?> wallPictures = new(StringComparer.Ordinal);
    private Texture2D? WallPicture(string name)
    {
        if (wallPictures.TryGetValue(name, out var known)) return known;
        try { using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "asset-packs", "walls-v1", name + ".png")); return wallPictures[name] = Texture2D.FromStream(device, stream); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException) { return wallPictures[name] = null; }
    }
    private void ClearCastle() { foreach (var picture in wallPictures.Values) picture?.Dispose(); wallPictures.Clear(); stoneEffect?.Dispose(); stoneEffect = null; }

    // ---------- Who is where ----------
    private WallTops? topsShown; private IReadOnlyList<WallLine>? topsOf;
    private WallTops TopsOf(ProjectDocument project) { if (!ReferenceEquals(topsOf, project.Walls)) { topsOf = project.Walls; topsShown = new(project.Walls); } return topsShown!; }
    /// <summary>Everybody on a wall as they are seen: lifted by the height they stand at.</summary>
    private static GameWorldState Lifted(GameWorldState world) => world.Actors.All(a => a.Up is null) && world.Effects.All(e => e.Up is null) ? world
        : world with { Actors = [.. world.Actors.Select(a => a.Up is { } up ? a with { Z = a.Z - up } : a)], Effects = [.. world.Effects.Select(e => e.Up is { } up ? e with { Z = e.Z - up } : e)] };
    /// <summary>The place in the order of drawing of somebody who stands on a wall, in a tower or on stairs.</summary>
    private static double RaisedDepth(WallTops tops, ActorState actor)
    {
        double up = actor.Up ?? 0, z = actor.Z + up;
        foreach (var plan in tops.Plans)
        {
            if (!plan.Walk) continue; if (up < plan.Height - .01 && plan.Stairs.Any(s => s.Local(actor.X, z) is { Along: > -1 and < StairsPlace.Run + .1, Off: > 0 and < StairsPlace.Wide })) return z + .25;
            foreach (var t in plan.Towers) if (Math.Abs(actor.X - t.X) < Walls.TowerHalf && Math.Abs(z - t.Z) < 2.4) return Math.Max(z, t.Z) + Walls.OnTop;
        }
        return z + Walls.OnTop;
    }
    /// <summary>For the parts being drawn: who is on top, the hero's middle on the picture, whether the hero is on the ground, their depth. Null in the editor.</summary>
    private (GameWorldState World, XPoint Middle, bool Low, double Depth)? castleView;
    private bool GateOpen(WallGate gate) => gate.Open == true != (castleView?.World.TurnedGateIds.Contains(gate.Id) == true);
    /// <summary>How solid a picture is that may hide the hero: pale with the hero behind it.</summary>
    private float Solid(double depth, double left, double top, double right, double bottom)
    {
        if (castleView is not { } view || depth <= view.Depth) return 1;
        double dx = Math.Max(Math.Max(left - view.Middle.X, view.Middle.X - right), 0), dz = Math.Max(Math.Max(top - view.Middle.Y, view.Middle.Y - bottom), 0);
        return (float)(.38 + .62 * Math.Clamp(Math.Sqrt(dx * dx + dz * dz) / 1.1, 0, 1));
    }

    // ---------- Stone ----------
    private BasicEffect? stoneEffect; private VertexPositionColorTexture[] stonePoints = new VertexPositionColorTexture[1536]; private int stoneCount; private Texture2D? stoneOf; private bool stoneOpen, stoneFades;
    private void StoneQuad(Texture2D? picture, XPoint a, XPoint b, XPoint c, XPoint d, XPoint ta, XPoint tb, XPoint tc, XPoint td, float light)
    {
        if (picture is null) return; if (!stoneOpen) { batch!.End(); stoneOpen = true; }
        if (!ReferenceEquals(stoneOf, picture)) { FlushStone(); stoneOf = picture; }
        // Where the wall goes pale round the hero it is cut finely, or the paleness would have the shape of its corners.
        var fades = stoneFades && castleView is { Low: true } view && Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X)) < view.Middle.X + 2.6f && Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X)) > view.Middle.X - 2.6f && Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y)) < view.Middle.Y + 2.6f && Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y)) > view.Middle.Y - 2.6f;
        int across = fades ? 3 : 1, down = fades ? Math.Max(1, (int)Math.Ceiling(XPoint.Distance(a, d) / .4f)) : 1; if (stoneCount + across * down * 6 > stonePoints.Length) { FlushStone(); if (across * down * 6 > stonePoints.Length) Array.Resize(ref stonePoints, across * down * 6); }
        for (var j = 0; j < down; j++) for (var i = 0; i < across; i++)
        {
            float u0 = i / (float)across, u1 = (i + 1) / (float)across, v0 = j / (float)down, v1 = (j + 1) / (float)down;
            Put(u0, v0); Put(u1, v0); Put(u1, v1); Put(u0, v0); Put(u1, v1); Put(u0, v1);
        }
        void Put(float u, float v)
        {
            var at = XPoint.Lerp(XPoint.Lerp(a, b, u), XPoint.Lerp(d, c, u), v); var on = XPoint.Lerp(XPoint.Lerp(ta, tb, u), XPoint.Lerp(td, tc, u), v); var alpha = 1f;
            if (fades) alpha = .28f + .72f * Math.Clamp((XPoint.Distance(at, castleView!.Value.Middle) - 1.3f) / 1.2f, 0, 1);
            stonePoints[stoneCount++] = new(new Vector3(at, 0), new XColor(light, light, light, alpha), on);
        }
    }
    private void FlushStone()
    {
        if (stoneCount == 0) return; stoneEffect ??= new(device!) { TextureEnabled = true, VertexColorEnabled = true, LightingEnabled = false }; var port = device!.Viewport;
        stoneEffect.World = stoneCamera; stoneEffect.View = Matrix.Identity; stoneEffect.Projection = Matrix.CreateOrthographicOffCenter(0, port.Width, port.Height, 0, 0, 1); stoneEffect.Texture = stoneOf;
        device.BlendState = BlendState.NonPremultiplied; device.DepthStencilState = DepthStencilState.None; device.RasterizerState = RasterizerState.CullNone; device.SamplerStates[0] = SamplerState.LinearWrap;
        foreach (var pass in stoneEffect.CurrentTechnique.Passes) { pass.Apply(); device.DrawUserPrimitives(PrimitiveType.TriangleList, stonePoints, 0, stoneCount / 3); }
        stoneCount = 0;
    }
    /// <summary>The camera the stone is seen by: the same as the batch has.</summary>
    private Matrix stoneCamera;
    /// <summary>Before any picture after the stone.</summary>
    private void StoneDone()
    {
        if (!stoneOpen) return; FlushStone(); stoneOpen = false;
        batch!.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, transformMatrix: stoneCamera);
    }
    /// <summary>
    /// A straight body of stone: along the way (cos, sin) from..to, aside (to the right) near..far, from low to high. Only the top and the sides turned
    /// to the viewer are seen. Ends: which of the two end faces are bare.
    /// </summary>
    private void Block(double x, double z, double cos, double sin, double from, double to, double near, double far, double low, double high, bool first, bool last, float light = 1, List<(double From, double To, double High)>? holes = null)
    {
        var face = WallPicture("castle_face"); var floor = WallPicture("castle_walkway"); const float faceWide = 8.896f, faceHigh = 5, tile = 4;
        XPoint At(double along, double aside, double up) => new((float)(x + cos * along - sin * aside), (float)(z + sin * along + cos * aside - up));
        XPoint Tile(double along, double aside) => new((float)((x + cos * along - sin * aside) / tile % 4096), (float)((z + sin * along + cos * aside) / tile % 4096));
        StoneQuad(floor, At(from, near, high), At(to, near, high), At(to, far, high), At(from, far, high), Tile(from, near), Tile(to, near), Tile(to, far), Tile(from, far), light);
        // The long sides look aside, the ends along.
        if (cos > .01) Side(from, to, far, .88f); else if (cos < -.01) Side(from, to, near, .88f);
        if (first && sin < -.01) End(from); if (last && sin > .01) End(to);
        void Side(double a, double b, double aside, float shade)
        {
            if (holes is null) { Face(a, b, low); return; }
            // Over a gate the stone goes on above the opening.
            var at = a; foreach (var (hf, ht, up) in holes.OrderBy(h => h.From)) { double f = Math.Max(at, hf), t = Math.Min(b, ht); if (t <= f) continue; if (f > at) Face(at, f, low); Face(f, t, up); at = t; } if (at < b) Face(at, b, low);
            void Face(double p, double q, double bottom) => StoneQuad(face, At(p, aside, high), At(q, aside, high), At(q, aside, bottom), At(p, aside, bottom), new((float)(p / faceWide), (float)(1 - high / faceHigh)), new((float)(q / faceWide), (float)(1 - high / faceHigh)), new((float)(q / faceWide), (float)(1 - bottom / faceHigh)), new((float)(p / faceWide), (float)(1 - bottom / faceHigh)), light * shade);
        }
        void End(double along)
        {
            StoneQuad(face, At(along, near, high), At(along, far, high), At(along, far, low), At(along, near, low), new((float)(near / faceWide), (float)(1 - high / faceHigh)), new((float)(far / faceWide), (float)(1 - high / faceHigh)), new((float)(far / faceWide), (float)(1 - low / faceHigh)), new((float)(near / faceWide), (float)(1 - low / faceHigh)), light * .88f);
        }
    }

    // ---------- Pictures ----------
    /// <summary>A picture of the pack into a rectangle of the map, metres.</summary>
    private void WallSprite(string name, double left, double top, double width, double height, float alpha = 1, bool mirrored = false, double cutTop = 0, double fullHeight = 0, XColor? tint = null)
    {
        StoneDone(); if (WallPicture(name) is not { } picture || alpha <= .004f || width <= 0) return;
        var skip = cutTop > 0 ? (int)(picture.Height * cutTop / fullHeight) : 0; var part = new XRectangle(0, skip, picture.Width, picture.Height - skip); var colour = tint ?? XColor.White; colour.A = (byte)(alpha * 255);
        batch!.Draw(picture, new XPoint((float)left, (float)top), part, colour, 0, XPoint.Zero, new XPoint((float)(width / part.Width), (float)(height / part.Height)), mirrored ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
    }
    private void DrawWallPart(WallPart part, double depth)
    {
        var plan = part.Plan; double half = plan.Thick / 2, x = part.X, z = part.Z, high = part.High; stoneFades = castleView is { } view && depth > view.Depth;
        switch (part.Kind)
        {
            case WallPartKind.Body:
                List<(double, double, double)>? holes = null;
                foreach (var g in plan.Gates) if (g.Faces && Math.Abs(g.Cos * part.Cos + g.Sin * part.Sin) > .99) { var at = (g.X - x) * part.Cos + (g.Z - z) * part.Sin; if (Math.Abs(-(g.X - x) * part.Sin + (g.Z - z) * part.Cos) < .1 && at + g.Half > part.From && at - g.Half < part.To) (holes ??= []).Add((at - g.Half, at + g.Half, Walls.GateHigh)); }
                Block(x, z, part.Cos, part.Sin, part.From, part.To, -half, half, 0, high, true, true, holes: holes);
                // The low wall between the teeth of the battlement.
                var outer = plan.Outer > 0 ? -half : half; Block(x, z, part.Cos, part.Sin, part.From, part.To, Math.Min(outer, outer + plan.Outer * .4), Math.Max(outer, outer + plan.Outer * .4), high, high + .4, true, true, 1.04f);
                break;
            case WallPartKind.Merlon:
                if (Math.Abs(part.Cos) >= .5) WallSprite("castle_merlon_front", x - .65, z + .2 - high - .4 - .865, 1.302, .865, Solid(depth, x - .65, z - high - 1.2, x + .65, z - high)); else WallSprite("castle_merlon_side", x - .276, z + .6 - high - .4 - 1.2, .552, 1.583, Solid(depth, x - .3, z - high - 1.2, x + .3, z - high));
                break;
            case WallPartKind.TowerLow when part.Of is TowerPlace t:
                var foot = Solid(depth, t.X - 2.3, t.Z - 4.5, t.X + 2.3, t.Z + 1); WallSprite("castle_tower_low", t.X - 3, t.Z + Walls.TowerFront - 9.771, 6, 9.771, foot);
                if (t.Seen > 0) { var wide = 1.302 * t.Seen; WallSprite("castle_door", t.Sill.X - wide / 2, t.Sill.Z - 2.438, wide, 2.438, foot); }
                break;
            case WallPartKind.TowerFloor when part.Of is TowerPlace t: DrawTowerFloor(plan, t, Solid(depth, t.X - 2.3, t.Z - 7, t.X + 2.3, t.Z - 3)); break;
            case WallPartKind.TowerTop when part.Of is TowerPlace t:
                WallSprite("castle_tower_top", t.X - 3, t.Z + Walls.TowerFront - 9.771, 6, 9.771, Math.Min(CrownOf(plan, t), Solid(depth, t.X - 2.3, t.Z - 7.4, t.X + 2.3, t.Z - 3)));
                // A wall that comes from the viewer goes in by a door.
                if (plan.Walk && t.Exits.Any(e => e.Sin > .7)) WallSprite("castle_door", t.X - .651, t.Z + Walls.TowerFront - high + .12 - 2.438, 1.302, 2.438, CrownOf(plan, t));
                break;
            case WallPartKind.Watchtower: WallSprite("palisade_watchtower", x - 1.6, z + .7 - 6.333, 3.198, 6.333, Solid(depth, x - 1.3, z - 5.2, x + 1.3, z + .4)); break;
            case WallPartKind.GateShade when part.Of is GatePlace g:
                // The floor of the passage, in the shadow of the gatehouse.
                var depthOf = plan.Thick / Math.Abs(g.Cos) / 2; var stone = WallPicture("castle_walkway"); XPoint Floor(double u, double v) => new((float)(g.X + u), (float)(g.Z + v)); XPoint On(double u, double v) => new((float)((g.X + u) / 4), (float)((g.Z + v) / 4));
                StoneQuad(stone, Floor(-g.Half - .1, -depthOf), Floor(g.Half + .1, -depthOf), Floor(g.Half + .1, depthOf), Floor(-g.Half - .1, depthOf), On(-g.Half, -depthOf), On(g.Half, -depthOf), On(g.Half, depthOf), On(-g.Half, depthOf), .42f);
                break;
            case WallPartKind.GateLeaves when part.Of is GatePlace g: DrawLeaves(plan, g, z, Solid(depth, g.X - g.Half, z - 2.6, g.X + g.Half, z)); break;
            case WallPartKind.GateFront when part.Of is GatePlace g:
                if (!plan.Kind.Stone) { WallSprite("palisade_gate_frame", g.X - 1.802, z + .08 - 3.344, 3.604, 3.344, Solid(depth, g.X - 1.6, z - 3.2, g.X + 1.6, z - 2)); break; }
                // The painted gatehouse has its own far battlement; the walk behind the near one is the walk of the wall.
                const double cut = 1.0; WallSprite("castle_gatehouse", g.X - Walls.GateHouse, z + .05 - 6.438 + cut, 8, 6.438 - cut, Solid(depth, g.X - 3.8, z - 5, g.X + 3.8, z), false, cut, 6.438); break;
            case WallPartKind.SideLeaves when part.Of is GatePlace g: DrawSideLeaf(plan, g, part.From); break;
            case WallPartKind.SideRoof when part.Of is GatePlace g:
                // Seen from above a gate in a side wall is only this: high shoulders on both edges of the walk over it.
                foreach (var edge in (double[])[-1, 1]) Block(g.X, g.Z, g.Cos, g.Sin, part.From, part.To, edge * (half + .1) - (edge > 0 ? .5 : 0), edge * (half + .1) + (edge > 0 ? 0 : .5), high, high + 1, true, true, 1.02f);
                break;
            case WallPartKind.Post: WallSprite("palisade_post", x - .2, z + .1 - 1.9, .4, 1.9, Solid(depth, x - .2, z - 1.8, x + .2, z)); break;
            case WallPartKind.Step:
                Block(x, z, part.Cos, part.Sin, part.From - StairsPlace.Run - StairsPlace.Landing / 2, part.To - StairsPlace.Run - StairsPlace.Landing / 2, Aside(part) ? 0 : -StairsPlace.Wide, Aside(part) ? StairsPlace.Wide : 0, 0, high, true, true, high < plan.Height ? 1.06f : 1);
                break;
        }
        // Off the wall is to the right of the way up, or to the left.
        static bool Aside(WallPart p) => p.Of is StairsPlace s && -s.Uz * s.Ox + s.Ux * s.Oz > 0;
    }
    /// <summary>The battlement of a tower gives way to the bare floor while the hero is up there or comes near along the wall; an enemy inside a closed one is not seen.</summary>
    private float CrownOf(WallPlan plan, TowerPlace t)
    {
        if (castleView is not { } view) return 1; var a = view.World.Actors[0]; if (a.Up is not > 3) return 1; var up = a.Up.Value;
        var least = (Math.Sqrt(Math.Pow((a.X - t.X) / Walls.TowerHalf, 2) + Math.Pow((a.Z + up - t.Z) / 2.4, 2)) - 1.1) / .5;
        return (float)Math.Clamp(least, 0, 1);
    }
    private void DrawTowerFloor(WallPlan plan, TowerPlace t, float alpha)
    {
        double high = plan.Height, wide = Math.Min(1.1, plan.Thick / 2 - .4); WallSprite("tower_floor", t.X - 2.729, t.Z - high - 2.4, 5.458, 4.74, alpha); if (CrownOf(plan, t) >= 1) return;
        // The low wall is cut where the walks of the walls come in.
        var floor = WallPicture("castle_walkway"); stoneFades = false;
        foreach (var (cos, sin) in t.Exits)
        {
            XPoint At(double along, double aside) => new((float)(t.X + cos * along - sin * aside), (float)(t.Z + sin * along + cos * aside - high)); XPoint On(double along, double aside) => new((float)((t.X + cos * along - sin * aside) / 4 % 4096), (float)((t.Z + sin * along + cos * aside) / 4 % 4096));
            StoneQuad(floor, At(1.1, -wide), At(3, -wide), At(3, wide), At(1.1, wide), On(1.1, -wide), On(3, -wide), On(3, wide), On(1.1, wide), 1);
        }
        foreach (var (cos, sin) in t.Exits.OrderBy(e => e.Sin)) foreach (var side in (double[])[-1, 1])
        {
            double r = Math.Abs(cos) > .7 ? 2.45 : 2.05, jx = t.X + cos * r - sin * side * (wide + .15), jz = t.Z + sin * r + cos * side * (wide + .15); WallSprite("tower_jamb", jx - .25, jz - high - .85, .5, 1, alpha);
        }
        if (plan.Walk) WallSprite("tower_hatch", t.X - .552, t.Z - high - .75 - .35, 1.104, .698, alpha);
    }
    private void DrawLeaves(WallPlan plan, GatePlace g, double z, float alpha)
    {
        var (name, high) = plan.Kind.Stone ? ("castle_gate_leaf", 3.05) : ("palisade_gate_leaf", 2.417); var wide = GateOpen(g.Gate) ? g.Half * .2 : g.Half;
        WallSprite(name, g.X - g.Half, z - high, wide, high, alpha, true, tint: plan.Kind.Stone ? new XColor(205, 200, 196) : null); WallSprite(name, g.X + g.Half - wide, z - high, wide, high, alpha, tint: plan.Kind.Stone ? new XColor(205, 200, 196) : null);
    }
    /// <summary>One leaf of a gate in a wall that goes away from the viewer. Open it stands across, its face to us; shut it is seen from its edge.</summary>
    private void DrawSideLeaf(WallPlan plan, GatePlace g, double side)
    {
        var (name, high) = plan.Kind.Stone ? ("castle_gate_leaf", 2.573) : ("palisade_gate_leaf", 2.417); double out_ = Math.Sign(g.Sin) * plan.Outer, x = g.X + out_ * (plan.Kind.Stone ? plan.Thick / 2 : 0), z = g.Z + side * g.Half;
        if (GateOpen(g.Gate)) WallSprite(name, out_ > 0 ? x : x - g.Half, z - high, g.Half, high, Solid(z, x - 1, z - high, x + 1, z), out_ < 0);
        else { var end = Math.Max(z, g.Z); WallSprite(name, x - .09 + out_ * .09, end - g.Half - high, .18, high + g.Half, Solid(z, x - .2, z - high, x + .2, z)); }
    }

    // ---------- The mouse ----------
    /// <summary>The gate drawn at a point of the picture. <paramref name="leaves"/>: an open one only by its leaves, through the opening one walks.</summary>
    private string? GateAt(ProjectDocument project, GameWorldState world, XPoint at, bool leaves)
    {
        if (world.Actors[0].Up is > 1) return null;
        foreach (var plan in TopsOf(project).Plans) foreach (var g in plan.Gates)
        {
            var open = g.Gate.Open == true != world.TurnedGateIds.Contains(g.Gate.Id);
            if (g.Faces)
            {
                double front = g.Z + (plan.Kind.Stone ? plan.Thick / 2 / Math.Abs(g.Cos) : 0), off = Math.Abs(at.X - g.X);
                if (off <= g.Half && at.Y <= front && at.Y >= front - 2.7 && (!open || !leaves || off >= g.Half * .78)) return g.Gate.Id;
            }
            else
            {
                double way = Math.Sign(g.Sin) * plan.Outer, x = g.X + way * (plan.Kind.Stone ? plan.Thick / 2 : 0), aside = (at.X - x) * way;
                if (open ? !leaves && aside >= 0 && aside <= g.Half && at.Y <= g.Z + g.Half && at.Y >= g.Z + g.Half - 2.5 : Math.Abs(aside) <= .4 && at.Y <= g.Z + g.Half && at.Y >= g.Z - g.Half - 2.4) return g.Gate.Id;
            }
        }
        return null;
    }
    /// <summary>The place a click on the picture means: the top of a wall when it is drawn there, otherwise the ground.</summary>
    private (double X, double Z) PlaceAt(ProjectDocument project, GameWorldState world, XPoint at)
    {
        var hero = world.Actors[0]; var tops = TopsOf(project); if (tops.Empty || hero.X < 0 || tops.Drawn(at.X, at.Y) is not { } on) return (at.X, at.Y);
        if (hero.Up is null)
        {
            // Nobody gets up there by walking, or the wall is pale just now and the ground behind it is meant.
            if (tops.Ways.All(w => w.Tower) || on.Z > hero.Z && XPoint.Distance(at, new((float)hero.X, (float)hero.Z - .9f)) < 1.9f) return (at.X, at.Y);
        }
        return (on.X, on.Z);
    }
    /// <summary>Where the mark of an order lies on the picture.</summary>
    private XPoint OrderMark(ProjectDocument project, ActorState hero, double x, double z)
    {
        var tops = TopsOf(project); var up = tops.Empty || x < 0 ? 0 : tops.At(x, z) ?? 0; if (up > 0 && hero.Up is null && tops.Plans.Any(p => p.Gates.Any(g => Math.Abs(g.X - x) < 1.6 && Math.Abs(g.Z - z) < 1.6))) up = 0; return new((float)x, (float)(z - up));
    }
}
