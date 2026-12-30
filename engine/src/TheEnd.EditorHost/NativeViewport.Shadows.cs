using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;
using XColor = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace TheEnd.EditorHost;

/// <summary>Who and what casts a shadow of the suns: objects, trees, walls, people and beasts out of doors. Mountains have their shade painted on.</summary>
public sealed partial class NativeViewport
{
    private readonly SunShadows sunShadows = new();
    /// <summary>Lower things lie on the ground and cast nothing.</summary>
    private const double LeastShadow = .5;

    private void PrepareShadows(GameWorldState world, PlayAttachment attachment, Matrix camera, int width, int height, bool inside)
    {
        var hero = world.Actors[0];
        if (!sunShadows.Begin(device!, batch!, camera, width, height, inside ? default : Suns.At(HourOf(world), world.Rain ?? 0), new((float)hero.X, (float)hero.Z))) return;
        double halfWidth = width * .5 / camera.M11, halfHeight = height * .5 / camera.M11;
        // A thing beyond the edge of the screen is taken while its shadow can still reach into it.
        bool Near(double x, double z, double wide, double tall) => Math.Abs(x - hero.X) <= halfWidth + wide / 2 + tall * Suns.Longest && z >= hero.Z - halfHeight && z <= hero.Z + halfHeight + tall * Suns.Aback;
        if (drawList is not null)
        {
            var people = world.Actors.Select(a => a.PlacementId).OfType<string>().ToHashSet(StringComparer.Ordinal);
            foreach (var s in drawList.Sprites)
            {
                if (s.Layer < 0 || s.Height < LeastShadow || s.Kind is "npc" or "spawn" || Math.Abs(s.Rotation) > 1) continue;
                var (mx, mz) = MovedBy(s.Id); double x = s.X + mx, foot = s.Z + mz + s.Height / 2; if (!Near(x, foot, s.Width, s.Height)) continue;
                if (people.Contains(s.Id) || onWall.Contains(s.Id) || !textures.TryGetValue(s.TextureId, out var texture) || oversizedTextures.Contains(s.TextureId) || IsAuthorPouch(attachment, s.Id)) continue;
                sunShadows.Cast(texture, FrameOf(s, texture).Source, x, foot, 0, s.Width, s.Height, 0, s.FlipX == true);
            }
        }
        foreach (var tree in VisibleCovers(camera, width, height))
        {
            // The roots under the ground cast nothing.
            var tall = tree.Height * tree.Plant.Base.Ground; if (tree.Plant.Mountain || tall < LeastShadow || !Near(tree.X, tree.Z, tree.Width, tall) || !coverSprites.TryGetValue(tree.Plant.LibraryId, out var look)) continue;
            var source = look.Source; source.Height = Math.Max(1, (int)(source.Height * tree.Plant.Base.Ground)); sunShadows.Cast(look.Texture, source, tree.X, tree.Z, tree.Left + tree.Width / 2 - tree.X, tree.Width, tall, 0, tree.Flip);
        }
        var dot = new XRectangle(0, 0, 1, 1); var round = new XRectangle(0, 0, CircleSize, CircleSize); const double reach = 10;
        foreach (var piece in Walls.Pieces(attachment.Project.Walls, hero.X - halfWidth - reach, hero.Z - halfHeight, hero.X + halfWidth + reach, hero.Z + halfHeight + reach * Suns.Aback))
        {
            if (piece.Part is not { } part) { sunShadows.Cast(whitePixel!, dot, piece.X, piece.Z, 0, .24, 1.75); continue; }
            switch (part.Kind)
            {
                // A wall is upright strips one after another along its line, close enough for one to go over into the next.
                case WallPartKind.Body:
                    var steps = Math.Abs(part.Sin) < .05 ? 1 : Math.Max(1, (int)Math.Ceiling((part.To - part.From) * Math.Abs(part.Sin) / .4)); var length = (part.To - part.From) / steps;
                    for (var i = 0; i < steps; i++) { var at = part.From + length * (i + .5); sunShadows.Cast(whitePixel!, dot, part.X + part.Cos * at, part.Z + part.Sin * at, 0, Math.Abs(part.Cos) * length + Math.Abs(part.Sin) * part.Plan.Thick, part.High + .4); }
                    break;
                case WallPartKind.TowerLow when part.Of is TowerPlace t: sunShadows.Cast(whitePixel!, dot, t.X, t.Z + Walls.TowerFront - .4, 0, 5, 9); break;
                case WallPartKind.Watchtower: sunShadows.Cast(whitePixel!, dot, part.X, part.Z, 0, 2.6, 5.8); break;
            }
        }
        if (world.Horse is { } horse && Near(horse.X, horse.Z, 2, 3)) { sunShadows.Cast(circle!, round, horse.X, horse.Z, 0, 2.1, 1.1, .7); sunShadows.Cast(circle!, round, horse.X, horse.Z, .55, .3, .9); sunShadows.Cast(circle!, round, horse.X, horse.Z, -.55, .3, .9); }
        // People and beasts: a head and a body are enough at this size, and they move with every step.
        foreach (var a in world.Actors)
        {
            if (a.Action == "dead" || a.Up is not null || !Near(a.X, a.Z, 2, 3)) continue; var size = a.Growth is { } grown && grown < 1 ? BeastSize(a) : 1;
            if (a.CharacterId is { } id && playCharacters.TryGetValue(id, out var character) && Beasts.BeastOf(character.MotionSet) is { } beast)
            {
                var high = Beasts.TallOf(beast) * size; sunShadows.Cast(circle!, round, a.X, a.Z, 0, high * 1.05, high * .8); continue;
            }
            const double tall = WorldLaw.ChibiHeight; sunShadows.Cast(circle!, round, a.X, a.Z, 0, tall * .4, tall * .68, -.06); sunShadows.Cast(circle!, round, a.X, a.Z, 0, tall * .46, tall * .46, tall * .54);
        }
        sunShadows.End(device!, new XColor(21, 35, 37));
    }
}
