using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;

namespace TheEnd.EditorHost;

/// <summary>Wares on the stalls and in the bakery, the baker and the gatherer at work, what is carried in the arms, and apples on the trees.</summary>
public sealed partial class NativeViewport
{
    private Dictionary<string, PickedPlant> pickedNow = []; private List<PickedPlant>? pickedFrom; private readonly Dictionary<string, string?> bearing = new(StringComparer.Ordinal); private ProjectDocument? bearingOf;
    /// <summary>What has been picked lately; the same table until the world tells something new.</summary>
    private void ReadPicked(GameWorldState world) { if (ReferenceEquals(pickedFrom, world.PickedPlants)) return; pickedFrom = world.PickedPlants; pickedNow = world.PickedPlants.ToDictionary(p => p.Id, StringComparer.Ordinal); }
    private long LeftOn(string id, string item, GameWorldState world) => GameWorld.LeftOn(item, pickedNow.GetValueOrDefault(id), world.WorldClockTicks ?? 0);

    /// <summary>Baskets, piles and trays: the more there is, the more of them stand there, three at most.</summary>
    private void DrawWares(YardStack stack, XPoint foot, Action<float> shade)
    {
        if (stack.Id == Goods.Table) { shade(1.9f); DrawFieldPicture("dough_table", foot + new XPoint(0, .12f), 1); return; }
        if (Goods.Bulk(stack.Id) is not { } picture) return; var each = stack.Id switch { Goods.BerryPie or Goods.ApplePie or Goods.MushroomPie => 1, Goods.Vatrushka => 2, Goods.Flatbread => 5, _ => 6 };
        var count = (int)Math.Clamp((stack.Quantity + each - 1) / each, 1, 3); shade(count > 1 ? .8f : .6f); var flat = stack.Id is Goods.BerryPie or Goods.ApplePie or Goods.MushroomPie or Goods.Vatrushka;
        // Pies are piled one on another, baskets stand one behind another.
        for (var i = 0; i < count; i++) DrawFieldPicture(picture, foot + (flat ? new XPoint((i % 2) * .04f, -i * .11f) : new XPoint((i - (count - 1) / 2f) * .22f, (i % 2) * .1f - .05f)), count > 1 && !flat ? .85f : 1, flip: i % 2 == 1);
    }
    /// <summary>In both arms before them: a basket, a sack or a tray on its way.</summary>
    private void DrawBurden(ActorState actor, XPoint feet, XColor tint, Hands hands, float lean)
    {
        const float unit = (float)(1 / WorldLaw.ComposerUnitsPerMetre); var side = hands.Left ? -1 : 1; XPoint On(double x, double y) => feet + Turn(new XPoint((float)x * side, (float)y) * unit, lean);
        DrawFieldPicture(Goods.Bulk(actor.LoadItem!) ?? "basket_empty", On(18, -24), .9f, lean, flip: hands.Left, tint: tint); DrawHand(hands, Grip, On(-4, -42), tint, second: true); DrawHand(hands, Grip, On(41, -42), tint);
    }
    private void DrawTradeWork(ActorState actor, double share, XColor tint, Hands hands, Func<double, double, XPoint> on, int side)
    {
        var high = actor.Work == GameWorld.PicksPlants && actor.LoadItem == Goods.Apple; var pose = FieldMotion.At(high ? "gather_high" : actor.Work, share); var hand = on(pose.X, pose.Y);
        if (actor.Work == GameWorld.PicksPlants)
        {
            // The basket stands by the feet and fills; what has just been picked is in the hand on its way down.
            DrawFieldPicture((actor.Load ?? 0) > 0 || (actor.WorkShare ?? 0) > .35 ? actor.LoadItem == Goods.Apple ? "basket_apples" : Goods.Bulk(actor.LoadItem ?? "") ?? "basket_empty" : "basket_empty", on(-34, 6), .85f, tint: tint);
            DrawHand(hands, Relaxed, on(pose.OtherX, pose.OtherY), tint, second: true); if (high && share is > .45 and < .9) DrawFieldPicture("apple", hand + new XPoint(0, .06f), .9f, tint: tint); DrawHand(hands, share is > .4 and < .9 ? Grip : Relaxed, hand, tint); return;
        }
        if (actor.Work == GameWorld.Drinks)
        {
            // Held from below: the hands are as big as the mug and would hide it.
            DrawHand(hands, Grip, on(pose.OtherX, pose.OtherY), tint, second: true); DrawHand(hands, Grip, hand + new XPoint(.07f * side, .13f), tint); DrawMug(hand - new XPoint(0, .06f), (float)pose.Turn * side, share is > .16 and < .8, tint); return;
        }
        if (actor.Work == GameWorld.Kneads) { DrawHand(hands, Relaxed, on(pose.OtherX, pose.OtherY), tint, second: true); DrawHand(hands, Relaxed, hand, tint); return; }
        // The peel: its picture lies aslant, the handle up to the right. It is turned to point into the oven; what is baked rides on the blade.
        if (FieldPicture("peel") is not { } peel) return; var handle = new XPoint(peel.Width * .97f, peel.Height * .05f); var blade = new XPoint(peel.Width * .3f, peel.Height * .64f); var along = blade - handle; var length = along.Length() / FieldPixels; along.Normalize();
        var way = new XPoint(MathF.Sin((float)pose.Turn) * side, -MathF.Cos((float)pose.Turn)); var turn = MathF.Atan2(way.Y, way.X) - MathF.Atan2(along.Y, along.X); var grip = handle + (blade - handle) * .3f;
        batch!.Draw(peel, hand, null, tint, turn, grip, 1 / FieldPixels, SpriteEffects.None, 0);
        // In with raw dough, out with what has come of it.
        var inside = share is > .42 and < .58; var raw = (actor.WorkShare ?? 0) < .5; if (!inside && (raw ? share < .5 : share > .5) && Goods.PictureOf(actor.LoadItem ?? "") is { } made) DrawFieldPicture(made, hand + way * length * .68f + new XPoint(0, .06f), .75f, tint: raw ? new XColor(255, 244, 214, 255) : tint);
        DrawHand(hands, Grip, hand + way * .3f, tint, second: true); DrawHand(hands, Grip, hand, tint);
    }

    /// <summary>A wooden mug: the artist's picture when there is one, till then staves and hoops drawn here.</summary>
    private void DrawMug(XPoint at, float turn, bool full, XColor tint)
    {
        if (FieldPicture("wooden_mug") is { } picture) { batch!.Draw(picture, at, null, tint, turn, new XPoint(picture.Width / 2f, picture.Height / 2f), 1 / FieldPixels, SpriteEffects.None, 0); return; }
        var (sin, cos) = MathF.SinCos(turn); XPoint Of(float x, float y) => at + new XPoint(x * cos - y * sin, x * sin + y * cos); XColor Lit(int r, int g, int b) => new(r * tint.R / 255, g * tint.G / 255, b * tint.B / 255, tint.A);
        void Bar(float x, float y, float w, float h, XColor colour) => batch!.Draw(whitePixel!, Of(x, y), null, colour, turn, new XPoint(whitePixel!.Width / 2f, whitePixel.Height / 2f), new XPoint(w / whitePixel.Width, h / whitePixel.Height), SpriteEffects.None, 0);
        void Round(float x, float y, float w, float h, XColor colour) => batch!.Draw(circle!, Of(x, y), null, colour, turn, new XPoint(CircleSize / 2f), new XPoint(w, h) / CircleSize, SpriteEffects.None, 0);
        var dark = Lit(44, 28, 18); Bar(0, 0, .27f, .3f, dark); Round(0, .15f, .27f, .08f, dark); Round(0, -.15f, .29f, .13f, dark);
        Bar(0, 0, .23f, .3f, Lit(166, 108, 60)); Bar(-.07f, 0, .05f, .3f, Lit(196, 138, 82)); Bar(0, -.05f, .24f, .035f, Lit(92, 84, 80)); Bar(0, .1f, .24f, .035f, Lit(92, 84, 80));
        Round(0, -.15f, .25f, .1f, full ? Lit(120, 188, 226) : Lit(74, 46, 28));
    }

    // ---------- Apples ----------
    private static readonly (float X, float Y)[] AppleSpots = [(.31f, .24f), (.5f, .15f), (.69f, .25f), (.18f, .42f), (.41f, .38f), (.6f, .42f), (.83f, .43f), (.5f, .55f)];
    /// <summary>What an object of the author bears; looked up once.</summary>
    private string? BearsAt(ProjectDocument project, string placementId)
    {
        if (!ReferenceEquals(bearingOf, project)) { bearing.Clear(); bearingOf = project; }
        if (bearing.TryGetValue(placementId, out var known)) return known;
        var placed = drawList?.Placements.FirstOrDefault(p => p.Id == placementId); return bearing[placementId] = placed is null ? null : GameWorld.BearsOf(placed.PrefabId is { } id && id.StartsWith("prefab-lib-", StringComparison.Ordinal) ? id["prefab-lib-".Length..] : null);
    }
    /// <summary>As many apples hang on the orchard tree as are left on it.</summary>
    private void DrawApples(DrawSprite sprite, ProjectDocument project, GameWorldState world)
    {
        if (BearsAt(project, sprite.Id) != Goods.Apple || drawList?.Placements.FirstOrDefault(p => p.Id == sprite.Id)?.PrefabId?.Contains("market_v1", StringComparison.Ordinal) != true) return;
        var left = (int)Math.Min(AppleSpots.Length, LeftOn(sprite.Id, Goods.Apple, world)); for (var i = 0; i < left; i++) DrawFieldPicture("apple", new XPoint((float)(sprite.X + (AppleSpots[i].X - .5f) * sprite.Width), (float)(sprite.Z + (AppleSpots[i].Y - .46f) * sprite.Height)), 1.3f);
    }

    // ---------- Picking with the mouse ----------
    private List<CoverItem> plantsSeen = [];
    /// <summary>The bush, the mushroom or the apple tree under the mouse that has something on it.</summary>
    private (string Id, string Item, long Left)? PlantAt(ProjectDocument project, GameWorldState world, XPoint at)
    {
        (string Id, string Item, long Left)? best = null; var least = double.MaxValue;
        foreach (var plant in plantsSeen)
        {
            if (Math.Abs(plant.X - at.X) > plant.Width / 2 || at.Y > plant.Z + .15 || at.Y < plant.Z - plant.Height || GameWorld.BearsOf(plant.Plant.LibraryId) is not { } item) continue;
            var far = Math.Abs(plant.X - at.X) + Math.Abs(plant.Z - at.Y); if (far < least && LeftOn(plant.Id, item, world) is > 0 and var left) (best, least) = ((plant.Id, item, left), far);
        }
        if (best is null && drawList is not null) foreach (var sprite in drawList.Sprites) if (Math.Abs(sprite.X - at.X) < sprite.Width / 2 && Math.Abs(sprite.Z - at.Y) < sprite.Height / 2 && BearsAt(project, sprite.Id) is { } item && Hit(sprite, at) && LeftOn(sprite.Id, item, world) is > 0 and var left) return (sprite.Id, item, left);
        return best;
    }
}
