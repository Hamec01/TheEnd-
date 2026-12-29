using System.IO;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;

namespace TheEnd.EditorHost;

/// <summary>Fields: ploughed beds on the ground, wheat of every age standing among people, sheaves by the doors, and the ploughman's tools at work.</summary>
public sealed partial class NativeViewport
{
    private const float FieldPixels = 200; // a metre, in the pictures of field-v1
    private readonly Dictionary<string, Texture2D?> fieldPictures = [];
    private readonly List<(FieldBed Bed, int Row, int Look, double Mown)> wheatRows = [];
    private readonly Dictionary<(long, long), (string Work, double Share)> bedsAtWork = [];
    /// <summary>The tool last worked with: carried on to the next bed.</summary>
    private readonly Dictionary<string, (string Tool, double At)> fieldTools = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string Work, int Stroke)> strokesHeard = new(StringComparer.Ordinal);

    private Texture2D? FieldPicture(string name)
    {
        if (fieldPictures.TryGetValue(name, out var known)) return known;
        if (Goods.FileOf(name) is not { } file) return fieldPictures[name] = null;
        try { using var stream = File.OpenRead(file); return fieldPictures[name] = Texture2D.FromStream(device, stream); }
        catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException) { return fieldPictures[name] = null; }
    }
    private void ClearFields() { foreach (var picture in fieldPictures.Values) picture?.Dispose(); fieldPictures.Clear(); }

    /// <summary>The ploughed ground under everything, and what stands on it gathered for the sorting by depth. Only what the camera sees.</summary>
    private void DrawBeds(GameWorldState world, double left, double top, double right, double bottom)
    {
        wheatRows.Clear(); bedsAtWork.Clear(); if (world.Beds.Count == 0) return;
        foreach (var actor in world.Actors) if (actor.WorkBed?.Split('_') is [var bx, var bz] && long.TryParse(bx, out var x) && long.TryParse(bz, out var z)) bedsAtWork[(x, z)] = (actor.Work ?? "", actor.WorkShare ?? 0);
        var soil = FieldPicture("bed_plowed"); var clock = world.WorldClockTicks ?? 0; const double side = GameWorld.BedMetres;
        foreach (var bed in world.Beds)
        {
            double x = (bed.X + .5) * side, z = (bed.Z + .5) * side; if (x < left - 2 || x > right + 2 || z < top - 2 || z > bottom + 2) continue;
            var (work, share) = bedsAtWork.GetValueOrDefault((bed.X, bed.Z), ("", 0));
            // Furrow after furrow while it is being ploughed; stubble lies on ploughed land already.
            var shown = bed.Stage != GameWorld.Bare ? 1 : work == GameWorld.Ploughs ? Math.Floor(share * 5 + .4) / 5 : 0;
            if (shown > 0 && soil is not null)
            {
                var rows = (int)(soil.Height * shown); var scale = (float)(side * 1.125 / soil.Width);
                batch!.Draw(soil, new XPoint((float)x, (float)z), new XRectangle(0, 0, soil.Width, rows), XColor.White, 0, new XPoint(soil.Width / 2f, soil.Height / 2f), scale, SpriteEffects.None, 0);
            }
            var look = GameWorld.WheatLook(bed, clock); var gone = 0.0;
            if (work == GameWorld.Sows) (look, gone) = (1, 1 - share); else if (work is GameWorld.Reaps or GameWorld.Ploughs) gone = share;
            if (look > 0) for (var row = 0; row < 2; row++) wheatRows.Add((bed, row, look, gone));
        }
    }
    private static double WheatZ((FieldBed Bed, int Row, int Look, double Mown) w) => w.Bed.Z * GameWorld.BedMetres + .55 + w.Row * .95;
    /// <summary>Three tufts side by side. Those the scythe has passed are stubble; those the hoe has turned under are gone.</summary>
    private void DrawWheat((FieldBed Bed, int Row, int Look, double Mown) w, double now)
    {
        var work = bedsAtWork.GetValueOrDefault((w.Bed.X, w.Bed.Z)).Work; var z = WheatZ(w);
        for (var i = 0; i < 3; i++)
        {
            var look = w.Look; var hash = unchecked((uint)(w.Bed.X * 73856093 ^ w.Bed.Z * 19349663 ^ (w.Row * 3 + i) * 83492791)); hash ^= hash >> 13; hash *= 1274126177; hash ^= hash >> 16;
            if ((w.Row * 3 + i + .5) / 6 < w.Mown) { if (work == GameWorld.Reaps) look = 6; else continue; }
            if (FieldPicture("wheat_" + look) is not { } picture) continue;
            var x = w.Bed.X * GameWorld.BedMetres + .34 + i * .66 + (hash % 100 / 100.0 - .5) * .16;
            var sway = look is >= 3 and <= 5 ? (float)(Math.Sin(now * 1.5 + x * .8 + z * .35) * .025 + Math.Sin(now * 3.7 + hash % 7) * .008) : 0;
            batch!.Draw(picture, new XPoint((float)x, (float)z), null, XColor.White, sway, new XPoint(picture.Width / 2f, picture.Height - 4), (.94f + hash / 100 % 100 / 100f * .12f) / FieldPixels, (hash & 1) == 0 ? SpriteEffects.None : SpriteEffects.FlipHorizontally, 0);
        }
    }
    private void DrawStack(YardStack stack, GameWorldState world)
    {
        if (stack.Id != Goods.Sheaf) { DrawHeap(stack, world); return; }
        if (FieldPicture("sheaf") is not { } sheaf) return; var foot = new XPoint((float)stack.X, (float)stack.Z);
        batch!.Draw(circle!, foot - new XPoint(0, .1f), null, new XColor(0, 0, 0, 60), 0, new XPoint(CircleSize / 2f), new XPoint(2f / CircleSize, .5f / CircleSize), SpriteEffects.None, 0);
        var n = 0; foreach (var (x, y) in FieldMotion.Stack(stack.Quantity)) batch.Draw(sheaf, foot + new XPoint((float)x, (float)y), null, XColor.White, (n % 3 - 1) * .05f, new XPoint(sheaf.Width / 2f, sheaf.Height - 6), 1 / FieldPixels, n++ % 2 == 0 ? SpriteEffects.None : SpriteEffects.FlipHorizontally, 0);
    }

    /// <summary>The tool a ploughman walks with between two beds: what they worked with a moment ago.</summary>
    private string? ToolCarried(ActorState actor)
    {
        if (actor.Action != "idle" || actor.Id == playWorld?.PlayerId && playWorld.CombatMode) { fieldTools.Remove(actor.Id); return null; }
        if (FieldMotion.ToolOf(actor.Work) is { } tool) { fieldTools[actor.Id] = (tool, feelNow); return null; }
        if (actor.Work is not null || !fieldTools.TryGetValue(actor.Id, out var last)) return null;
        if (feelNow - last.At is >= 0 and < 8) return last.Tool; fieldTools.Remove(actor.Id); return null;
    }
    private static bool AtFieldWork(ActorState actor) => actor.Action == "idle" && !actor.Moving && FieldMotion.Works(actor.Work);

    /// <summary>The ploughman's hands and tool in this moment of the stroke, and what flies from under it.</summary>
    private void DrawFieldWork(PlayAttachment attachment, ChibiRig loaded, ActorState actor, XPoint feet, XColor tint, Hands hands, float lean)
    {
        const float unit = (float)(1 / WorldLaw.ComposerUnitsPerMetre); var side = hands.Left ? -1 : 1; XPoint On(double x, double y) => feet + Turn(new XPoint((float)x * side, (float)y) * unit, lean);
        var (share, stroke) = FieldMotion.StrokeAt(actor.Work, actor.WorkShare ?? 0); var pose = FieldMotion.At(actor.Work, share); var hand = On(pose.X, pose.Y);
        if (actor.Work is GameWorld.Threshes or GameWorld.Grinds) { DrawYardWork(actor, share, tint, hands, On, side, lean); goto flying; }
        if (FieldMotion.Trades(actor.Work)) { DrawTradeWork(actor, share, tint, hands, On, side); goto flying; }
        if (loaded.Modules.TryGetValue(FieldMotion.ToolOf(actor.Work)!, out var tool) && RigTexture(attachment, loaded.AtlasFile(tool.Atlas)) is { } texture)
        {
            var rect = new XRectangle(tool.Rect[0], tool.Rect[1], tool.Rect[2], tool.Rect[3]); var scale = (float)(tool.Size[1] / tool.Rect[3]) * unit; var bag = tool.Id == FieldMotion.SeedBag;
            var (grip, _, other) = GripOf(tool); if (bag) grip = new XPoint(rect.Width * .55f, rect.Height * .5f);
            var at = bag ? On(pose.OtherX, pose.OtherY) : hand; var angle = (float)pose.Turn * side + lean;
            batch!.Draw(texture, at, rect, tint, angle, new XPoint(hands.Left ? rect.Width - grip.X : grip.X, grip.Y), scale, hands.Left ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
            if (bag) DrawHand(hands, Grip, at, tint, second: true);
            else DrawHand(hands, Grip, hand + new XPoint(MathF.Sin(angle), -MathF.Cos(angle)) * (grip.Y - other) * scale, tint, second: true);
        }
        DrawHand(hands, actor.Work == GameWorld.Sows && share is > .5 and < .85 ? Relaxed : Grip, hand, tint);
        flying:
        var (dark, light) = actor.Work switch { GameWorld.Drinks => (new XColor(52, 104, 150), new XColor(168, 216, 244)), GameWorld.PicksPlants => (new XColor(46, 74, 30), new XColor(116, 160, 66)), GameWorld.Grinds or GameWorld.Kneads => (new XColor(196, 186, 164), new XColor(248, 244, 232)), GameWorld.Ploughs => (new XColor(74, 48, 30), new XColor(128, 88, 56)), GameWorld.Sows => (new XColor(150, 104, 40), new XColor(236, 196, 104)), _ => (new XColor(150, 104, 32), new XColor(240, 200, 96)) };
        foreach (var bit in FieldMotion.Flying(actor.Work, share, SeedOf(actor.Id) + stroke * 31))
        {
            var at = On(bit.X, bit.Y); var size = (float)bit.Size * unit; var thick = actor.Work is GameWorld.Reaps or GameWorld.Threshes && bit.Size > 6 ? size * .22f : size * .8f;
            batch!.Draw(circle!, at, null, Faint(dark, (float)bit.Shown), (float)bit.Turn, new XPoint(CircleSize / 2f), new XPoint((size + .025f) / CircleSize, (thick + .025f) / CircleSize), SpriteEffects.None, 0);
            batch.Draw(circle!, at, null, Faint(light, (float)bit.Shown), (float)bit.Turn, new XPoint(CircleSize / 2f), new XPoint(size / CircleSize, thick / CircleSize), SpriteEffects.None, 0);
        }
    }
    /// <summary>The sheaves of a ploughman: at the back while they still mow, in both arms on the way home.</summary>
    private void DrawSheaves(ActorState actor, XPoint feet, XColor tint, Hands hands, float lean, bool front)
    {
        if (actor.Load is not > 0 || actor.LoadItem is not null || actor.Action == "dead" || FieldPicture("sheaf") is not { } sheaf || front != (actor.Work == GameWorld.CarriesSheaves)) return;
        const float unit = (float)(1 / WorldLaw.ComposerUnitsPerMetre); var side = hands.Left ? -1 : 1; XPoint On(double x, double y) => feet + Turn(new XPoint((float)x * side, (float)y) * unit, lean);
        // Held by the rope they are tied with.
        var tie = new XPoint(sheaf.Width / 2f, sheaf.Height * .62f); var count = (int)Math.Min(actor.Load.Value, GameWorld.SheavesAtOnce);
        for (var i = 0; i < count; i++)
        {
            var fan = i - (count - 1) / 2f; batch!.Draw(sheaf, front ? On(14 + fan * 15, -40 - Math.Abs(fan) * 2) : On(-26 + fan * 12, -52), null, tint, (front ? .25f + fan * .3f : -.35f + fan * .25f) * side + lean, tie, .8f / FieldPixels, SpriteEffects.None, 0);
        }
        if (front) { DrawHand(hands, Grip, On(-8 - (count - 1) * 6, -40), tint, second: true); DrawHand(hands, Grip, On(36 + (count - 1) * 6, -40), tint); }
    }

    /// <summary>The hoe in the earth, the seed on it and the scythe through the straw, heard by those near.</summary>
    private void HearField(GameWorldState world)
    {
        foreach (var actor in world.Actors)
        {
            if (!FieldMotion.Works(actor.Work) || actor.Moving) { strokesHeard.Remove(actor.Id); continue; }
            var (share, stroke) = FieldMotion.StrokeAt(actor.Work, actor.WorkShare ?? 0); if (share < FieldMotion.Lands - .05 || strokesHeard.TryGetValue(actor.Id, out var before) && before == (actor.Work!, stroke)) continue;
            strokesHeard[actor.Id] = (actor.Work!, stroke); var far = Math.Sqrt(Math.Pow(world.Actors[0].X - actor.X, 2) + Math.Pow(world.Actors[0].Z - actor.Z, 2));
            if (far < 16 && actor.Work is not (GameWorld.Kneads or GameWorld.Bakes)) PlaySound(actor.Work switch { GameWorld.Drinks => "potion", GameWorld.Ploughs => "hoe", GameWorld.Sows or GameWorld.PicksPlants => "sow", GameWorld.Threshes => "flail", GameWorld.Grinds => "quern", _ => "scythe" }, .5 * (1 - far / 17), pitch: (stroke % 3 - 1) * .05);
        }
    }
}
