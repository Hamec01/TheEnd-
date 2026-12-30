using System.IO;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;

namespace TheEnd.EditorHost;

/// <summary>The pot of fire in the air, the burning ground and burning bodies, put together of the flames of torches and campfires until they have pictures of their own.</summary>
public sealed partial class NativeViewport
{
    private Texture2D? firePot; private bool firePotAsked;
    private void Flame(double x, double z, float metres, int seed, float shown = 1)
    {
        AskFlames(); if (flameBig is not { } sheet) return; var side = sheet.Height; var frame = (int)((feelNow * 14 + seed * 3) % 8);
        batch!.Draw(sheet, new XPoint((float)x, (float)z), new XRectangle(frame * side, 0, side, side), XColor.White * shown, 0, new XPoint(side / 2f, side - 4), metres / side, seed % 2 == 0 ? SpriteEffects.None : SpriteEffects.FlipHorizontally, 0);
    }
    /// <summary>Under everybody: the scorched place, and the flames at its far side.</summary>
    private void DrawFireGround(GameWorldState world)
    {
        foreach (var fire in world.Fires)
        {
            if (fire.Stage != "burns") continue; var shown = (float)Math.Clamp(Math.Min(fire.Time / .25, (GameWorld.FireBurns - fire.Time) / 1.2), 0, 1); var wide = (float)GameWorld.FireRadius * 2;
            for (var k = 5; k > 0; k--) batch!.Draw(circle!, new XPoint((float)fire.X, (float)fire.Z), null, new XColor(24, 12, 6, (int)(40 * shown)), 0, new XPoint(CircleSize / 2f), new XPoint(wide * (.6f + k * .1f) / CircleSize, wide * .62f * (.6f + k * .1f) / CircleSize), SpriteEffects.None, 0);
            Flames(fire, shown, false);
        }
    }
    private void Flames(GroundFire fire, float shown, bool near)
    {
        var seed = (int)(Math.Abs(fire.FromX * 7 + fire.FromZ * 13) % 97);
        foreach (var (dx, dz, tall) in new[] { (-.2, -.5, .9f), (.55, -.42, .8f), (-.95, -.16, .75f), (.15, -.12, 1.15f), (1.0, .02, .75f), (-.5, .2, 1.05f), (.55, .32, 1f), (-.05, .55, .85f) })
        {
            seed++; if (dz > 0 != near) continue; var beat = 1 + .12f * MathF.Sin((float)feelNow * 7 + seed); Flame(fire.X + dx, fire.Z + dz, tall * beat * (.35f + .65f * shown), seed, shown);
        }
    }
    /// <summary>Over everybody: the near flames, the burst, bodies on fire and the pot on its way.</summary>
    private void DrawFires(GameWorldState world)
    {
        foreach (var fire in world.Fires)
        {
            if (fire.Stage == "burns")
            {
                Flames(fire, (float)Math.Clamp(Math.Min(fire.Time / .25, (GameWorld.FireBurns - fire.Time) / 1.2), 0, 1), true);
                if (fire.Time < .4) { var t = (float)(fire.Time / .4); for (var i = 0; i < 7; i++) { var a = i * MathF.Tau / 7; Flame(fire.X + MathF.Cos(a) * 1.5 * t, fire.Z - .3 + MathF.Sin(a) * .9 * t, 1.5f * (1 - t * .5f), i, 1 - t); } Flame(fire.X, fire.Z + .2, 2.6f * (.6f + .4f * t), 3, 1 - t); }
                continue;
            }
            var part = GameWorld.Flown(fire); double x = fire.FromX + (fire.X - fire.FromX) * part, z = fire.FromZ + (fire.Z - fire.FromZ) * part, up = .9 + 4.4 * part * (1 - part);
            if (!firePotAsked) { firePotAsked = true; if (Potions.FileOf(Potions.FireMix) is { } name) try { using var file = File.OpenRead(name); firePot = Texture2D.FromStream(device, file); } catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException) { } }
            batch!.Draw(circle!, new XPoint((float)x, (float)z), null, new XColor(0, 0, 0, 90), 0, new XPoint(CircleSize / 2f), new XPoint(.4f / CircleSize, .2f / CircleSize), SpriteEffects.None, 0);
            if (firePot is { } pot) batch.Draw(pot, new XPoint((float)x, (float)(z - up)), null, XColor.White, (float)(fire.Time * 9 * (fire.X < fire.FromX ? -1 : 1)), new XPoint(pot.Width / 2f, pot.Height / 2f), .55f / pot.Width, SpriteEffects.None, 0);
            Flame(x, z - up - .1, .4f, 1);
        }
        foreach (var actor in world.Actors)
        {
            if (actor.BurnSeconds is not > 0 and var left || actor.Action == "dead") continue; var shown = (float)Math.Min(1, actor.BurnSeconds!.Value / .8); var seed = (int)(Math.Abs(actor.HomeX * 3) % 50); var up = actor.Up ?? 0;
            Flame(actor.X - .22, actor.Z - up - .25, .55f, seed, shown * .9f); Flame(actor.X + .2, actor.Z - up - .5, .6f, seed + 1, shown * .9f); Flame(actor.X + .02, actor.Z - up + .04, .5f, seed + 2, shown * .9f);
        }
    }
    private void ClearFires() { firePot?.Dispose(); firePot = null; firePotAsked = false; }
}
