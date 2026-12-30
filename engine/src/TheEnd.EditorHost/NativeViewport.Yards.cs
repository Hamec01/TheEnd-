using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;

namespace TheEnd.EditorHost;

/// <summary>What stands in a ploughman's yard, the flail and the quern at work, and the choice to steal.</summary>
public sealed partial class NativeViewport
{
    private void DrawFieldPicture(string name, XPoint at, float scale, float turn = 0, float shown = 1, bool flip = false, float footUp = 6, XColor? tint = null)
    {
        if (FieldPicture(name) is not { } picture) return;
        batch!.Draw(picture, at, null, Faint(tint ?? XColor.White, shown), turn, new XPoint(picture.Width / 2f, picture.Height - footUp), scale / FieldPixels, flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
    }
    /// <summary>Straw in a heap that grows, grain and flour in sacks, the quern with its handle at rest.</summary>
    private void DrawHeap(YardStack stack, GameWorldState world)
    {
        var foot = new XPoint((float)stack.X, (float)stack.Z); void Shade(float wide) => batch!.Draw(circle!, foot - new XPoint(0, .06f), null, new XColor(0, 0, 0, 60), 0, new XPoint(CircleSize / 2f), new XPoint(wide / CircleSize, wide * .28f / CircleSize), SpriteEffects.None, 0);
        if (stack.Id == Goods.Straw) { var size = .45f + .6f * MathF.Min(1, stack.Quantity / 40f); Shade(1.5f * size); DrawFieldPicture("straw", foot, size, footUp: 12); }
        else if (stack.Id is Goods.Grain or Goods.Flour)
        {
            var picture = Goods.PictureOf(stack.Id)!; var sacks = FieldMotion.Sacks(stack.Quantity).ToList(); Shade(sacks.Count > 1 ? 1.25f : .65f); var n = 0;
            foreach (var (x, y) in sacks) DrawFieldPicture(picture, foot + new XPoint((float)x, (float)y), 1, flip: n++ % 2 == 1);
        }
        else if (stack.Id != Goods.Quern) DrawWares(stack, foot, Shade);
        else
        {
            Shade(1.05f); DrawFieldPicture("quern", foot, 1, footUp: 14);
            // While somebody grinds, the handle is in their hand and drawn with them.
            if (!world.Actors.Any(a => a.Work == GameWorld.Grinds && !a.Moving && Math.Abs(a.X - stack.X) < 1 && Math.Abs(a.Z - stack.Z) < .5)) DrawFieldPicture("quern_handle", foot + new XPoint((float)FieldMotion.StoneRound, (float)FieldMotion.StoneY + 5) / 100, 1, footUp: 4);
        }
    }
    private void DrawYardWork(ActorState actor, double share, XColor tint, Hands hands, Func<double, double, XPoint> on, int side, float lean)
    {
        var pose = FieldMotion.At(actor.Work, share); var hand = on(pose.X, pose.Y);
        if (actor.Work == GameWorld.Grinds)
        {
            DrawFieldPicture("quern_handle", hand + new XPoint(0, .27f), 1, footUp: 4, tint: tint); DrawHand(hands, Relaxed, on(pose.OtherX, pose.OtherY), tint, second: true); DrawHand(hands, Grip, hand, tint); return;
        }
        // The sheaves on the ground fall to straw stroke after stroke.
        var done = (float)(actor.WorkShare ?? 0); var floor = on(158, 6); DrawFieldPicture("straw", floor + new XPoint(0, .1f), .4f + .3f * done, shown: Math.Min(1, .25f + done * 1.5f), footUp: 12);
        for (var i = 0; i < 3; i++) DrawFieldPicture("sheaf", on(122 + i * 5, -13 + i * 11), .85f, side * 1.45f + (i - 1) * .1f, Math.Clamp((1 - done) * 3 - (2 - i) * .55f, 0, 1));
        if (FieldPicture("flail_handle") is not { } handle || FieldPicture("flail_beater") is not { } beater) return; const float unit = (float)(1 / WorldLaw.ComposerUnitsPerMetre);
        var turn = (float)pose.Turn * side + lean; var swing = (float)FieldMotion.Beater(share) * side + lean; XPoint Along(float a) => new(MathF.Sin(a), -MathF.Cos(a));
        var scale = (float)FieldMotion.FlailHandle * unit / handle.Height; var end = hand + Along(turn) * (float)(FieldMotion.FlailHandle * (1 - FieldMotion.FlailGrip)) * unit;
        // The beater hangs by its cord: its picture has the cord at the top, so it is turned half round.
        batch!.Draw(beater, end, null, tint, swing + MathF.PI, new XPoint(beater.Width * .35f, 6), (float)FieldMotion.FlailBeater * unit / beater.Height, SpriteEffects.None, 0);
        batch.Draw(handle, hand, null, tint, turn, new XPoint(handle.Width / 2f, handle.Height * (1 - (float)FieldMotion.FlailGrip)), scale, SpriteEffects.None, 0);
        DrawHand(hands, Grip, hand + Along(turn) * .34f, tint, second: true); DrawHand(hands, Grip, hand, tint);
    }

    // ---------- Stealing ----------
    private (string Owner, string Item, XPoint At)? heapMenu;
    private long doorSheaves;
    private static bool IsBarn(ProjectDocument project, string placement) => project.Placements.Find(p => p.Id == placement) is { } p && Stores.IsBarn(p.PrefabId);
    private static YardStack? HeapAt(GameWorldState world, XPoint at) => world.YardStacks.Where(s => s.Owner is not null && Math.Abs(s.X - at.X) < (Goods.Heap(s.Id) is not null && s.Id is not (Goods.Table or Goods.Sheaf or Goods.Straw or Goods.Grain or Goods.Flour) ? .4 : .8) && at.Y > s.Z - 1 && at.Y < s.Z + .25).MinBy(s => Math.Abs(s.X - at.X));
    /// <summary>What a click on the ground or on a picture means: a heap itself, or the baker's oven and flour store, which stand for the table and the flour.</summary>
    private YardStack? HeapUnder(ProjectDocument project, GameWorldState world, XPoint at)
    {
        if (HeapAt(world, at) is { } heap) return heap; if (drawList is null || !world.YardStacks.Any(s => s.Id == Goods.Table)) return null;
        foreach (var placement in project.Placements.Where(p => Math.Abs(p.X - at.X) < 6 && Math.Abs(p.Z - at.Y) < 6))
        {
            var what = placement.PrefabId ?? ""; var store = what.EndsWith("_flour_store", StringComparison.Ordinal); if (!store && !what.EndsWith("_oven", StringComparison.Ordinal)) continue;
            if (spriteById.GetValueOrDefault(placement.Id) is not { } sprite || !Hit(sprite, at)) continue;
            double Far(YardStack s) => Math.Max(Math.Abs(s.X - placement.X), Math.Abs(s.Z - placement.Z)); var near = world.YardStacks.Where(s => Far(s) < 16).OrderBy(Far).ToList();
            var table = near.Find(s => s.Id == Goods.Table); return store && near.Find(s => s.Id == Goods.Flour && s.Owner == table?.Owner) is { } flour ? flour : table;
        }
        return null;
    }
    private List<(PlayerHud.Box Box, long? Count, string Text, string? Work)> HeapMenuRows(GameWorldState world, int width, int height)
    {
        if (heapMenu is not { } menu || world.YardStacks.Find(s => s.Owner == menu.Owner && s.Id == menu.Item) is not { } heap) return [];
        var rows = new List<(long? Count, string Text, string? Work)>(); if (heap.Id is Goods.Quern or Goods.Table) rows.AddRange(LabourWords.At(world, heap.Id).Select(r => ((long?)null, r.Text, r.What))); else {
        if (SellerOf(world, menu.Owner) is { } seller) rows.Add((0, "Купить: что продаёт " + seller, null)); rows.Add((1, Goods.Heap(heap.Id) is not null && Goods.Eaten(heap.Id) ? "Украсть одну штуку" : "Украсть одну долю", null)); if (heap.Quantity > 1) rows.Add((null, "Украсть, сколько унесу", null)); }
        const double w = 310, h = 34; double x = Math.Clamp(menu.At.X - w / 2, 4, Math.Max(4, width - w - 4)), y = Math.Clamp(menu.At.Y + 10, 34, Math.Max(34, height - h * rows.Count - 8));
        return [.. rows.Select((r, i) => (new PlayerHud.Box(x, y + h * i, w, h), r.Count, r.Text, r.Work))];
    }
    /// <summary>Whose stall or shop it is, when that one stands beside it.</summary>
    private static string? SellerOf(GameWorldState world, string owner) => world.Actors.FirstOrDefault(a => a.Id == owner && a.Action != "dead") is { } one && world.YardStacks.Any(s => s.Owner == owner && Math.Abs(s.X - one.X) < 9 && Math.Abs(s.Z - one.Z) < 9) ? world.NpcSocialStates.FirstOrDefault(n => n.NpcId == owner)?.Name : null;
    private void HeapMenuClick(GameWorldState world, XPoint point, int width, int height, Action<PlayerInput> send)
    {
        if (heapMenu is not { } menu) return; var row = HeapMenuRows(world, width, height).Find(r => r.Box.Has(point.X, point.Y)); heapMenu = null;
        if (menu.Item is Goods.Quern or Goods.Table) { if (row.Work is not null) send(new() { Type = "workYard", TargetId = menu.Owner, ItemId = row.Work }); return; }
        if (row.Text is not null && row.Count == 0) send(new() { Type = "interact", TargetId = menu.Owner });
        else if (row.Text is not null) send(new() { Type = "takeStock", TargetId = menu.Owner, ItemId = menu.Item, Quantity = row.Count });
    }
    private void DrawHeapWords(int width, int height, GameWorldState world, XPoint at)
    {
        var rows = HeapMenuRows(world, width, height); if (rows.Count == 0) heapMenu = null; if (rows.Count == 0 && (world.CombatMode || guarding || charging || throwing || passage is not null || hoveredThing is not null )) return;
        var heap = heapMenu is { } menu ? world.YardStacks.Find(s => s.Owner == menu.Owner && s.Id == menu.Item) : play is { } shown ? HeapUnder(shown.Project, world, at) : null; 
        if (heap is null && heapMenu is null && play?.Project is { } playing && FigureAt(world, at, hostileOnly: false) is null && PlantAt(playing, world, at) is { } plant)
        {
            batch!.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone); Words($"{Goods.Heap(plant.Item)}: {plant.Left} · собрать", 15, mouse + new XPoint(0, -22), XColor.White); batch.End(); return;
        }
        if (heap is null && heapMenu is null && LabourWords.Bed(world, at.X, at.Y) is { } bed && FigureAt(world, at, hostileOnly: false) is null)
        {
            batch!.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone); Words(bed.Text, 15, mouse + new XPoint(0, -22), bed.Good ? XColor.White : new XColor(255, 190, 170)); batch.End(); return;
        }
        if (heap is null || heapMenu is null && FigureAt(world, at, hostileOnly: false) is not null) return;
        var whose = world.NpcSocialStates.Where(n => (n.NpcId == heap.Owner || (n.HomePlacementId ?? n.NpcId) == heap.Owner) && n.Stock.Any(s => s.Id == heap.Id)).MaxBy(n => n.Stock.First(s => s.Id == heap.Id).Quantity)?.Name; var name = heap.Id == Goods.Quern ? "Жёрнов" + (rows.Count > 0 ? "" : " · молотить и молоть") : heap.Id == Goods.Table ? "Стол пекаря" + (rows.Count > 0 ? "" : " · испечь") : $"{Goods.Heap(heap.Id)}: {heap.Quantity}" + (whose is null ? "" : $" · {whose}");
        batch!.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
        if (rows.Count > 0)
        {
            var head = rows[0].Box with { Y = rows[0].Box.Y - 28, Height = 28 }; Plate(head, new(24, 21, 19, 240), new(120, 92, 48), 1); Words(name, 14, Middle(head), new(228, 180, 84));
            foreach (var row in rows) { var menuWork = heap.Id is Goods.Quern or Goods.Table; var lit = row.Box.Has(mouse.X, mouse.Y) && !(menuWork && row.Work is null); Plate(row.Box, lit ? new(92, 68, 30, 245) : new(24, 21, 19, 240), lit ? new(228, 180, 84) : new(120, 92, 48), 1); Words(row.Text, 15, Middle(row.Box), menuWork && row.Work is null ? new XColor(170, 160, 146) : XColor.White); }
        }
        else Words(name, 15, mouse + new XPoint(0, -22), XColor.White);
        batch.End();
    }

    // ---------- Where the sheaves go ----------
    /// <summary>While the hero has sheaves for the village an arrow stands over the barn; when the barn is off the screen, one at its edge shows the way.</summary>
    private void DrawBarnArrow(Microsoft.Xna.Framework.Matrix camera, int width, int height, ProjectDocument project, GameWorldState world)
    {
        if (world.HelpOwed is not > 0 || world.Actors[0].X < 0) return; var hero = world.Actors[0];
        if (PlayDoors(project).Values.Where(d => IsBarn(project, d.PlacementId)).MinBy(d => Math.Abs(d.Foot.X - hero.X) + Math.Abs(d.Foot.Z - hero.Z)) is not { } door) return;
        DrawArrowTo(camera, width, height, new((float)(door.Left + door.Width / 2), (float)door.Top - .5f), $"Снопы сюда ({world.HelpOwed})", new XColor(255, 206, 92));
    }
    /// <summary>An arrow over a place, or at the edge of the picture when the place is beyond it.</summary>
    private void DrawArrowTo(Microsoft.Xna.Framework.Matrix camera, int width, int height, XPoint place, string words, XColor gold)
    {
        var top = XPoint.Transform(place, camera); var bob = MathF.Sin((float)feelNow * 4) * 5; var dark = new XColor(40, 26, 10, 230);
        batch!.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
        const float edge = 74; var seen = top.X > edge && top.X < width - edge && top.Y > edge && top.Y < height - edge; XPoint tip, way;
        if (seen) (tip, way) = (top + new XPoint(0, bob - 4), new XPoint(0, 1));
        else
        {
            var middle = new XPoint(width / 2f, height / 2f); way = top - middle; var share = Math.Min((width / 2f - edge) / Math.Max(1, Math.Abs(way.X)), (height / 2f - edge - 40) / Math.Max(1, Math.Abs(way.Y))); tip = middle + way * share; way.Normalize(); tip += way * bob;
        }
        var across = new XPoint(-way.Y, way.X); foreach (var (thick, colour) in new[] { (11f, dark), (6f, gold) }) { DrawLine(tip - way * 34, tip, thick, colour); DrawLine(tip, tip - way * 14 + across * 12, thick, colour); DrawLine(tip, tip - way * 14 - across * 12, thick, colour); }
        Words(words, 15, tip - way * 34 + new XPoint(0, way.Y > .3f || seen ? -16 : 18), gold); batch.End();
    }
}
