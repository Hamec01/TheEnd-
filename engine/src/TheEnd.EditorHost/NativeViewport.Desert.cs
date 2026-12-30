using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;

namespace TheEnd.EditorHost;

/// <summary>What the wind of the desert drives: sand along the ground and a tumbleweed. Asked of <see cref="DesertWind"/>.</summary>
public sealed partial class NativeViewport
{
    private Texture2D? sandStreak, sandPuff;
    private Texture2D? devilSheet, driftSheet, leafSheet, ragSheet; private Texture2D[] tumbleweeds = [];
    private CoverField? sandOf; private ProjectDocument? livedOf; private LivedIn? lived;
    private readonly Dictionary<(int X, int Z), byte> sandHere = [];
    /// <summary>2 where sand flies, 1 on other dry land, 0 elsewhere and wherever people live.</summary>
    private byte WindOver(double x, double z)
    {
        if (covers is null || x < 0 || z < 0 || play?.Project is not { } project) return 0;
        if (!ReferenceEquals(livedOf, project)) { livedOf = project; lived = new(project); sandHere.Clear(); }
        if (!ReferenceEquals(sandOf, covers) || sandHere.Count > 40000) { sandOf = covers; sandHere.Clear(); }
        var key = ((int)Math.Floor(x / 2), (int)Math.Floor(z / 2)); if (sandHere.TryGetValue(key, out var known)) return known;
        double mx = key.Item1 * 2 + 1, mz = key.Item2 * 2 + 1; var ground = covers.GroundAt(mx, mz);
        return sandHere[key] = !DesertWind.Dry(ground) || lived!.At(mx, mz) ? (byte)0 : DesertWind.Sandy(ground) ? (byte)2 : (byte)1;
    }
    private bool SandAt(double x, double z) => WindOver(x, z) == 2;
    private bool DryAt(double x, double z) => WindOver(x, z) > 0;

    /// <summary>The dust of the ground at a place: its own light colour, a little brighter.</summary>
    private XColor DustOf(double x, double z, float bright)
    {
        if (covers?.GroundAt(x, z) is not { } ground) return SandLight; var (r, g, b) = ground.Light;
        return new((int)Math.Min(255, r * bright), (int)Math.Min(255, g * bright), (int)Math.Min(255, b * bright));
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
        Texture2D? Sheet(string name)
        {
            try { using var file = System.IO.File.OpenRead(System.IO.Path.Combine(AppContext.BaseDirectory, "asset-packs", DesertWind.Pack, name + ".png")); return Texture2D.FromStream(device, file); }
            catch (Exception error) when (error is System.IO.IOException or InvalidOperationException or UnauthorizedAccessException) { return null; } // without the picture the wind goes without it
        }
        tumbleweeds = [.. new[] { Sheet("tumbleweed_1"), Sheet("tumbleweed_2") }.OfType<Texture2D>()]; devilSheet = Sheet("dust_devil"); driftSheet = Sheet("sand_drift"); leafSheet = Sheet("blown_leaf"); ragSheet = Sheet("blown_rag");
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
        // Broad wisps of the artist when a gust is strong: eight pictures, each passing into the next.
        if (driftSheet is not { } sheet) return; const double lane = 11, lasts = 3.2; int w = sheet.Width / DesertWind.DriftFrames, h = sheet.Height;
        for (var j = (long)Math.Floor((top - 2) / lane); j * lane < bottom + 2; j++)
            for (var i = (long)Math.Floor((left - 20) / lane); i * lane < right + 4; i++)
            {
                var turn = time / lasts + Chance(i, j, 51); var n = (long)Math.Floor(turn); var t = turn - n; if (Chance(i, j, n * 5 + 52) > .5) continue;
                double x = (i + Chance(i, j, n * 5 + 53)) * lane + t * lasts * 4.5, z = (j + Chance(i, j, n * 5 + 54)) * lane; var blow = DesertWind.Blow(x, z, time, rain); if (blow < .3 || !SandAt(x, z) || !SandAt(x - 3, z) || !SandAt(x + 3, z)) continue;
                var alpha = Math.Sin(t * Math.PI) * Math.Min(1, (blow - .3) * 2.5) * .85; var at = time * 8 + Chance(i, j, 55) * 8; var frame = (int)Math.Floor(at); var on = at - Math.Floor(at); var scale = (float)((8 + 4 * Chance(i, j, n * 5 + 56)) / w); var flip = Chance(i, j, n * 5 + 57) < .5 ? SpriteEffects.FlipVertically : SpriteEffects.None;
                var dust = DustOf(x, z, 1.45f); Part(frame, 1 - on); Part(frame + 1, on);
                void Part(int k, double part) => batch!.Draw(sheet, new XPoint((float)x, (float)z), new XRectangle(k % DesertWind.DriftFrames * w, 0, w, h), new XColor(dust.R, dust.G, dust.B, (int)(255 * alpha * part)), 0, new XPoint(w / 2f, h / 2f), new XPoint(scale), flip, 0);
            }
    }

    /// <summary>What the wind rolls: those behind the hero before the people, those in front of the hero after them.</summary>
    private void DrawBlown(double left, double top, double right, double bottom, double rain, double heroZ, bool front)
    {
        PrepareDesert(); var time = (DateTime.UtcNow - playStarted).TotalSeconds;
        foreach (var ball in DesertWind.Tumbleweeds(left, top, right, bottom, time, DryAt, rain))
        {
            if (ball.Z > heroZ != front) continue; var size = (float)ball.Size; var alpha = (float)ball.Alpha;
            Lay(sandPuff!, ball.X + .1, ball.Z, size * 1.15f, size * .36f, 0, new XColor(70, 44, 24), alpha * .5f);
            if (tumbleweeds.Length > 0) Lay(tumbleweeds[ball.Size > .78 ? ^1 : 0], ball.X, ball.Z - ball.High - size * .46, size, size, (float)ball.Turn, XColor.White, alpha);
            if (ball.High < .1) Lay(sandPuff!, ball.X - size * .5, ball.Z - .05, size * .9f, size * .4f, 0, SandLight, alpha * .5f);
        }
        if (devilSheet is { } whirl)
            foreach (var devil in DesertWind.Devils(left, top, right, bottom, time, DryAt, rain))
            {
                if (devil.Z > heroZ != front) continue; int w = whirl.Width / DesertWind.DevilFrames, h = whirl.Height; var scale = (float)(devil.Tall / h); var tall = (float)devil.Tall; var alpha = (float)devil.Alpha;
                // Dust it throws up around its foot.
                Lay(sandPuff!, devil.X, devil.Z, tall * .3f, tall * .09f, 0, new XColor(70, 44, 24), alpha * .35f); Lay(sandPuff!, devil.X + Math.Sin(time * 5) * tall * .04, devil.Z - .05, tall * .26f, tall * .1f, 0, SandLight, alpha * .55f);
                var ground = DustOf(devil.X, devil.Z, 1.45f); var air = XColor.Lerp(XColor.White, ground, .5f);
                Turn(devil.Frame, 1 - devil.On); Turn(devil.Next, devil.On);
                void Turn(int k, double part) => batch!.Draw(whirl, new XPoint((float)devil.X, (float)devil.Z), new XRectangle(k * w, 0, w, h), new XColor(air.R, air.G, air.B, (int)(255 * alpha * part)), 0, new XPoint(w / 2f, h * 496 / 512f), new XPoint(scale), devil.Flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
            }
        foreach (var scrap in DesertWind.Scraps(left, top, right, bottom, time, DryAt, rain))
        {
            if (scrap.Z > heroZ != front || (scrap.Rag ? ragSheet : leafSheet) is not { } sheet) continue; int side = sheet.Height; var size = (float)scrap.Size;
            Lay(sandPuff!, scrap.X, scrap.Z, size, size * .35f, 0, new XColor(70, 44, 24), (float)scrap.Alpha * .3f);
            batch!.Draw(sheet, new XPoint((float)scrap.X, (float)(scrap.Z - scrap.High)), new XRectangle((int)scrap.Frame % DesertWind.ScrapFrames * side, 0, side, side), new XColor(255, 255, 255, (int)(255 * scrap.Alpha)), (float)scrap.Turn, new XPoint(side / 2f), new XPoint(size / side), SpriteEffects.None, 0);
        }
    }

    private void Lay(Texture2D picture, double x, double z, float width, float height, float turn, XColor colour, float alpha) =>
        batch!.Draw(picture, new XPoint((float)x, (float)z), null, new XColor((int)colour.R, colour.G, colour.B, (int)(255 * Math.Clamp(alpha, 0, 1))), turn, new XPoint(picture.Width / 2f, picture.Height / 2f), new XPoint(width / picture.Width, height / picture.Height), SpriteEffects.None, 0);
    private void ClearDesert() { sandStreak?.Dispose(); sandPuff?.Dispose(); foreach (var sheet in tumbleweeds.Append(devilSheet).Append(driftSheet).Append(leafSheet).Append(ragSheet)) sheet?.Dispose(); tumbleweeds = []; sandStreak = sandPuff = devilSheet = driftSheet = leafSheet = ragSheet = null; sandHere.Clear(); }
}
