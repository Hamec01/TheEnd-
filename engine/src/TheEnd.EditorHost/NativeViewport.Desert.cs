using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;

namespace TheEnd.EditorHost;

/// <summary>What the wind of the desert drives: sand along the ground and a tumbleweed. Asked of <see cref="DesertWind"/>.</summary>
public sealed partial class NativeViewport
{
    private Texture2D? sandStreak, sandPuff, tumbleweed;
    private CoverField? sandOf;
    private readonly Dictionary<(int X, int Z), bool> sandHere = [];
    private bool SandAt(double x, double z)
    {
        if (covers is null || x < 0 || z < 0) return false;
        if (!ReferenceEquals(sandOf, covers) || sandHere.Count > 40000) { sandOf = covers; sandHere.Clear(); }
        var key = ((int)Math.Floor(x / 2), (int)Math.Floor(z / 2));
        return sandHere.TryGetValue(key, out var known) ? known : sandHere[key] = DesertWind.Sandy(covers.GroundAt(key.Item1 * 2 + 1, key.Item2 * 2 + 1));
    }

    private void PrepareDesert()
    {
        if (sandStreak is not null) return;
        Texture2D Soft(int w, int h, Func<double, double, double> cover)
        {
            var picture = new Texture2D(device!, w, h); var points = new XColor[w * h];
            for (var y = 0; y < h; y++) for (var x = 0; x < w; x++) points[y * w + x] = new XColor(255, 255, 255, (int)(255 * Math.Clamp(cover((x + .5) / w * 2 - 1, (y + .5) / h * 2 - 1), 0, 1)));
            picture.SetData(points); return picture;
        }
        // A streak: a thin wisp, thick in front and drawn out behind, with a slight wave.
        sandStreak = Soft(128, 24, (x, y) => { var bend = y - .35 * Math.Sin(x * 2.6 + .6); return Math.Exp(-bend * bend * 22) * Math.Pow(Math.Clamp((x + 1) / 1.5, 0, 1), 1.6) * Math.Clamp((1 - x) * 4, 0, 1); });
        sandPuff = Soft(48, 48, (x, y) => Math.Pow(Math.Clamp(1 - x * x - y * y, 0, 1), 2));
        // The tumbleweed: a ball of thin crooked twigs, darker below. A stand-in until the artist draws one.
        const int side = 96; var ball = new Texture2D(device!, side, side); var dots = new XColor[side * side]; var dice = new Random(5);
        for (var k = 0; k < 120; k++)
        {
            double turn = dice.NextDouble() * Math.Tau, far = 8 + dice.NextDouble() * 30, x = side / 2.0 + Math.Cos(turn) * far, y = side / 2.0 + Math.Sin(turn) * far, way = turn + Math.PI / 2 + (dice.NextDouble() - .5) * 1.4, bend = (.02 + dice.NextDouble() * .05) * (dice.Next(2) * 2 - 1);
            var tone = .55 + dice.NextDouble() * .5; var colour = new XColor((int)(178 * tone), (int)(134 * tone), (int)(78 * tone), 255);
            for (var s = 0; s < 46; s++)
            {
                x += Math.Cos(way); y += Math.Sin(way); way += bend; if (Math.Pow(x - side / 2.0, 2) + Math.Pow(y - side / 2.0, 2) > 44 * 44) break;
                dots[(int)y * side + (int)x] = colour; if (k % 3 == 0) dots[(int)y * side + Math.Min(side - 1, (int)x + 1)] = colour;
            }
        }
        ball.SetData(dots); tumbleweed = ball;
    }

    private static readonly XColor SandLight = new(255, 246, 216), SandShade = new(186, 124, 62);
    /// <summary>Sand that runs along the ground in wisps, under everybody's feet.</summary>
    private void DrawDrift(double left, double top, double right, double bottom, double rain)
    {
        PrepareDesert(); var time = (DateTime.UtcNow - playStarted).TotalSeconds; var cell = Math.Max(1.5, (bottom - top) / 22); const double life = 1.5;
        for (var j = (long)Math.Floor(top / cell); j * cell < bottom; j++)
            for (var i = (long)Math.Floor((left - 6) / cell); i * cell < right; i++)
            {
                var turn = time / life + Chance(i, j, 41); var n = (long)Math.Floor(turn); var t = turn - n;
                double x = (i + Chance(i, j, n * 5 + 42)) * cell, z = (j + Chance(i, j, n * 5 + 43)) * cell; if (!SandAt(x, z)) continue;
                var blow = DesertWind.Blow(x, z, time, rain); if (blow < .08 || Chance(i, j, n * 5 + 44) > .25 + blow * .75) continue;
                x += t * life * (2.5 + 5 * blow); z += t * life * .35; if (!SandAt(x, z)) continue;
                var alpha = (float)(Math.Sin(t * Math.PI) * Math.Min(1, blow * 1.5)); var length = (float)((1.3 + 2.6 * Chance(i, j, n * 5 + 45)) * (.6 + .7 * blow)); var thick = (float)(.16 + .3 * Chance(i, j, n * 5 + 46));
                var bright = Chance(i, j, n * 5 + 47) < .6; Lay(sandStreak!, x, z, length, thick, .07f, bright ? SandLight : SandShade, bright ? alpha : alpha * .7f);
            }
    }

    /// <summary>What the wind rolls: those behind the hero before the people, those in front of the hero after them.</summary>
    private void DrawBlown(double left, double top, double right, double bottom, double rain, double heroZ, bool front)
    {
        PrepareDesert(); var time = (DateTime.UtcNow - playStarted).TotalSeconds;
        foreach (var ball in DesertWind.Tumbleweeds(left, top, right, bottom, time, SandAt, rain))
        {
            if (ball.Z > heroZ != front) continue; var size = (float)ball.Size; var alpha = (float)ball.Alpha;
            Lay(sandPuff!, ball.X + .1, ball.Z, size * 1.15f, size * .36f, 0, new XColor(70, 44, 24), alpha * .5f);
            Lay(tumbleweed!, ball.X, ball.Z - ball.High - size * .46, size, size, (float)ball.Turn, XColor.White, alpha);
            if (ball.High < .1) Lay(sandPuff!, ball.X - size * .5, ball.Z - .05, size * .9f, size * .4f, 0, SandLight, alpha * .5f);
        }
    }

    private void Lay(Texture2D picture, double x, double z, float width, float height, float turn, XColor colour, float alpha) =>
        batch!.Draw(picture, new XPoint((float)x, (float)z), null, new XColor((int)colour.R, colour.G, colour.B, (int)(255 * Math.Clamp(alpha, 0, 1))), turn, new XPoint(picture.Width / 2f, picture.Height / 2f), new XPoint(width / picture.Width, height / picture.Height), SpriteEffects.None, 0);
    private void ClearDesert() { sandStreak?.Dispose(); sandPuff?.Dispose(); tumbleweed?.Dispose(); sandStreak = sandPuff = tumbleweed = null; sandHere.Clear(); }
}
