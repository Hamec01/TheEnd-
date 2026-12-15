using System.IO;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;

namespace TheEnd.EditorHost;

/// <summary>
/// Draws what the game says about the hour and the rain. No drop is kept in memory: each is worked out from its place and the time,
/// so the rain costs the same on any map. Where a drop may fall is asked of <see cref="ShelterMap"/>, the same as the game asks.
/// </summary>
public sealed partial class NativeViewport
{
    private static readonly BlendState Multiply = new() { ColorSourceBlend = Blend.Zero, ColorDestinationBlend = Blend.SourceColor, AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One };
    private enum Soil : byte { Open, Water, Dry, Roof, Inside }
    private sealed record RainSheet(Texture2D Texture, int Frames, XPoint Anchor, float Scale)
    {
        public int Width => Texture.Width / Frames;
    }
    private Dictionary<string, RainSheet>? rainSheets;
    private ShelterMap? shelters; private ProjectDocument? sheltersOf; private CoverField? soilOf;
    private readonly Dictionary<(int X, int Z), Soil> soils = [];

    private void PrepareRain(ProjectDocument project)
    {
        if (!ReferenceEquals(sheltersOf, project) || !ReferenceEquals(soilOf, covers)) { sheltersOf = project; soilOf = covers; shelters = new(project); soils.Clear(); }
        if (soils.Count > 60000) soils.Clear();
        if (rainSheets is not null) return;
        rainSheets = []; var folder = Path.Combine(AppContext.BaseDirectory, "asset-packs", "rain-sprites-v1");
        // Name, frames, the point of a frame that stands on the place, metres in one pixel. From docs/RAIN_SPRITES_HANDOFF.ru.md.
        foreach (var (name, frames, x, y, scale) in new[] { ("rain-streaks", 4, 5, 20, .07f), ("rain-ground-splash", 7, 12, 11, .036f), ("rain-body-hit", 6, 12, 12, .04f), ("rain-body-runoff", 8, 6, 3, .042f), ("puddle-shapes", 4, 32, 16, .042f), ("puddle-ripple", 8, 16, 8, .03f) })
            try { using var file = File.OpenRead(Path.Combine(folder, name + ".png")); rainSheets[name] = new(Texture2D.FromStream(device, file), frames, new(x, y), scale); }
            catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException) { } // without a picture that part of the rain is not drawn
    }
    private void DrawRain(string name, int frame, double x, double z, float alpha, float size = 1, int layers = 1)
    {
        if (!rainSheets!.TryGetValue(name, out var sheet) || frame < 0 || frame >= sheet.Frames) return;
        // The pictures are faint by design; over a bright painted world the thin ones are laid twice.
        for (var i = 0; i < layers; i++) batch!.Draw(sheet.Texture, new XPoint((float)x, (float)z), new XRectangle(frame * sheet.Width, 0, sheet.Width, sheet.Texture.Height), new XColor(255, 255, 255, (int)(alpha * 255)), 0, sheet.Anchor, sheet.Scale * size, SpriteEffects.None, 0);
    }
    private static double Chance(long x, long z, long k) { unchecked { var h = (uint)(x * 374761393 + z * 668265263 + k * 974634777); h = (h ^ (h >> 13)) * 1274126177; h = (h ^ (h >> 16)) * 2246822519; h ^= h >> 13; return h / (uint.MaxValue + 1.0); } }

    /// <summary>What a drop meets on the ground of a small square; remembered, since thousands of drops ask.</summary>
    private Soil SoilAt(double x, double z)
    {
        var key = ((int)Math.Floor(x * 2), (int)Math.Floor(z * 2)); if (soils.TryGetValue(key, out var known)) return known;
        double cx = (key.Item1 + .5) / 2, cz = (key.Item2 + .5) / 2; if (drawList is null || cx < 0 || cz < 0 || cx > drawList.Width || cz > drawList.Depth) return soils[key] = Soil.Dry;
        var ground = covers?.GroundAt(cx, cz);
        return soils[key] = shelters!.At(cx, cz) switch { Shelter.Roof => Soil.Roof, Shelter.Inside => Soil.Inside, _ => ground?.Id == "snow" ? Soil.Dry : ground?.Water == true || ground?.Id == "shallow" ? Soil.Water : Soil.Open };
    }

    private bool Covered(double x, double z) => SoilAt(x, z) is Soil.Roof or Soil.Inside;
    private const double DropFall = .35, DropSpeed = 20, DropSlant = .25, Person = 2.3;
    /// <summary>One pass over the drops on screen: what lies on the ground (under people and trees), or the falling streaks (over everything).</summary>
    private void DrawDrops(GameWorldState world, double left, double top, double right, double bottom, bool falling)
    {
        var rain = world.Rain ?? 0; if (rain <= 0) return;
        // From further away the drops are fewer and bigger: their number on the screen stays the same.
        var cell = Math.Max(.6, (bottom - top) / 34); var size = (float)Math.Clamp(cell / .53, .8, 2.5); var time = (DateTime.UtcNow - playStarted).TotalSeconds; const double cycle = .7;
        for (var j = (long)Math.Floor(top / cell); j * cell < bottom + (falling ? 4 : 0); j++)
            for (var i = (long)Math.Floor(left / cell); i * cell < right; i++)
            {
                var turn = time / cycle + Chance(i, j, 1); var n = (long)Math.Floor(turn); var since = (turn - n) * cycle;
                if (since < DropFall != falling || Chance(i, j, n + 7) > rain) continue;
                double x = (i + Chance(i, j, n * 3 + 11)) * cell, z = (j + Chance(i, j, n * 3 + 12)) * cell; var soil = SoilAt(x, z);
                if (soil is Soil.Dry or Soil.Inside) continue;
                if (falling)
                {
                    var high = (DropFall - since) * DropSpeed; var (sx, sz) = (x - high * DropSlant, z - high);
                    // Neither over a covered floor nor over the people standing on it, even when the drop falls in front of them.
                    if (Covered(sx, sz) || Covered(sx, sz + Person / 2) || Covered(sx, sz + Person)) continue;
                    DrawRain("rain-streaks", (int)(Chance(i, j, n + 5) * 4), sx, sz, 1, size, 2);
                }
                else if (soil == Soil.Water) DrawRain("puddle-ripple", (int)((since - DropFall) * 20), x, z, .8f, size);
                else if (soil == Soil.Open) DrawRain("rain-ground-splash", (int)((since - DropFall) * 20), x, z, 1, size, 2);
            }
    }
    private void DrawPuddles(GameWorldState world, double left, double top, double right, double bottom)
    {
        var wet = world.Wetness ?? 0; if (wet <= .05 || bottom - top > 70) return; const double cell = 5; var time = (DateTime.UtcNow - playStarted).TotalSeconds;
        for (var j = (long)Math.Floor(top / cell) - 1; j * cell < bottom + cell; j++)
            for (var i = (long)Math.Floor(left / cell) - 1; i * cell < right + cell; i++)
            {
                var strength = Math.Clamp((wet - Chance(i, j, 21) * .8 - .05) * 4, 0, 1); if (strength <= 0 || Chance(i, j, 22) > .45) continue;
                double x = (i + Chance(i, j, 23)) * cell, z = (j + Chance(i, j, 24)) * cell;
                if (SoilAt(x, z) != Soil.Open || SoilAt(x - 1.2, z) != Soil.Open || SoilAt(x + 1.2, z) != Soil.Open) continue;
                var size = (float)(.7 + Chance(i, j, 25) * .6) * (float)(.6 + .4 * strength); DrawRain("puddle-shapes", (int)(Chance(i, j, 26) * 4), x, z, (float)strength * .7f, size);
                if (world.Rain > .2) for (var k = 0; k < 2; k++)
                {
                    var turn = time / .8 + Chance(i, j, 30 + k); var n = (long)Math.Floor(turn);
                    DrawRain("puddle-ripple", (int)((turn - n) * .8 * 16), x + (Chance(i, j, n * 5 + k) - .5) * 1.3 * size, z + (Chance(i, j, n * 5 + k + 2) - .5) * .4 * size, .8f);
                }
            }
    }
    /// <summary>Drops break on the head and shoulders of somebody under the open sky and run down; under a roof or inside nothing does.</summary>
    private void DrawWetActor(ActorState actor, float height)
    {
        if (playWorld?.Rain is not > .1 || actor.Action == "dead" || rainSheets is null || SoilAt(actor.X, actor.Z) is Soil.Dry || shelters!.At(actor.X, actor.Z) != Shelter.Open) return;
        var time = (DateTime.UtcNow - playStarted).TotalSeconds; long who = 0; foreach (var c in actor.Id) who = who * 31 + c;
        for (var k = 0; k < 4; k++)
        {
            var turn = time / .5 + Chance(who, k, 1); var n = (long)Math.Floor(turn); if (Chance(who, k, n + 3) > playWorld.Rain) continue;
            var side = Chance(who, n, k + 5) * 2 - 1; // the head is higher than the shoulders
            DrawRain("rain-body-hit", (int)((turn - n) * .5 * 20), actor.X + side * height * .16, actor.Z - height * (.94 - Math.Abs(side) * .3), 1, 1, 2);
        }
        for (var k = 0; k < 6; k++)
        {
            var turn = time / .6 + Chance(who, k, 2); var n = (long)Math.Floor(turn); if (Chance(who, k, n + 4) > playWorld.Rain) continue;
            DrawRain("rain-body-runoff", (int)((turn - n) * .6 * 18), actor.X + (Chance(who, n, k + 8) - .5) * height * .34, actor.Z - height * (.86 - Chance(who, n, k + 9) * .4), 1, 1, 3);
        }
    }
    /// <summary>The hour and the clouds colour the finished picture; the minimap and the window are drawn after it and stay bright.</summary>
    private void DrawDayLight(GameWorldState world, int width, int height)
    {
        var hour = world.WorldClockTicks is { } clock ? clock / (double)GameWorld.TicksPerHour : world.WorldHour ?? 12; var (r, g, b) = DayLight.At(hour, world.Rain ?? 0);
        if (r > .995 && g > .995 && b > .995) return;
        batch!.Begin(SpriteSortMode.Deferred, Multiply, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone);
        batch.Draw(whitePixel!, new XRectangle(0, 0, width, height), new XColor((float)r, (float)g, (float)b)); batch.End();
    }
    private void ClearRain() { foreach (var sheet in rainSheets?.Values ?? Enumerable.Empty<RainSheet>()) sheet.Texture.Dispose(); rainSheets = null; soils.Clear(); }
}
