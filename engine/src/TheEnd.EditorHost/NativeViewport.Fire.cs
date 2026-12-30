using System.IO;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;

namespace TheEnd.EditorHost;

/// <summary>The pot of fire in the air, the burning ground and burning bodies, painted in assets/fire-mix-v1; where a picture is missing, put together of the flames of torches and campfires.</summary>
public sealed partial class NativeViewport
{
    private Texture2D? firePot; private bool firePotAsked;
    private readonly Dictionary<string, Texture2D?> fireArt = [];
    /// <summary>Places burnt black: they outlive the flames for a while.</summary>
    private readonly Dictionary<(double X, double Z), double> scorched = []; private const double ScorchStays = 20;
    private Texture2D? FireArt(string name)
    {
        if (fireArt.TryGetValue(name, out var had)) return had;
        Texture2D? art = null;
        try { using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "asset-packs", "fire-mix-v1", name + ".png")); art = Texture2D.FromStream(device, file); }
        catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException) { }
        if (art is not null) { var dots = new XColor[art.Width * art.Height]; art.GetData(dots); for (var i = 0; i < dots.Length; i++) dots[i] = XColor.FromNonPremultiplied(dots[i].R, dots[i].G, dots[i].B, dots[i].A); art.SetData(dots); }
        return fireArt[name] = art;
    }
    /// <summary>One frame of a strip with its pivot at the place; from..to are the rows shown.</summary>
    private bool FireFrame(string name, int frames, int frame, double x, double z, float pivotX, float pivotY, float dotsPerMetre, float shown = 1, int from = 0, int to = int.MaxValue, bool flip = false)
    {
        if (FireArt(name) is not { } art) return false; var wide = art.Width / frames; to = Math.Min(to, art.Height);
        batch!.Draw(art, new XPoint((float)x, (float)z), new XRectangle(Math.Clamp(frame, 0, frames - 1) * wide, from, wide, to - from), XColor.White * shown, 0, new XPoint(pivotX, pivotY - from), 1 / dotsPerMetre, flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
        return true;
    }
    private const int FirePivot = 200; private const float FireDots = 137;
    /// <summary>The burning ground: far half under everybody, near half over them.</summary>
    private bool PaintedGround(GroundFire fire, bool near)
    {
        const double Dies = .6; var left = GameWorld.FireBurns - fire.Time; var dying = left < Dies; var shown = (float)Math.Clamp(fire.Time / .3, 0, 1); int from = near ? FirePivot : 0, to = near ? int.MaxValue : FirePivot;
        return dying ? FireFrame("fire_ground_out", 6, (int)((Dies - left) * 10), fire.X, fire.Z, 256, FirePivot, FireDots, 1, from, to) : FireFrame("fire_ground", 8, (int)(fire.Time * 12) % 8, fire.X, fire.Z, 256, FirePivot, FireDots, shown, from, to);
    }
    private void Flame(double x, double z, float metres, int seed, float shown = 1)
    {
        AskFlames(); if (flameBig is not { } sheet) return; var side = sheet.Height; var frame = (int)((feelNow * 14 + seed * 3) % 8);
        batch!.Draw(sheet, new XPoint((float)x, (float)z), new XRectangle(frame * side, 0, side, side), XColor.White * shown, 0, new XPoint(side / 2f, side - 4), metres / side, seed % 2 == 0 ? SpriteEffects.None : SpriteEffects.FlipHorizontally, 0);
    }
    /// <summary>Under everybody: the scorched place, and the flames at its far side.</summary>
    private void DrawFireGround(GameWorldState world)
    {
        foreach (var (place, since) in scorched.ToList())
        {
            var age = feelNow - since; if (age is > ScorchStays or < 0) { scorched.Remove(place); continue; }
            FireFrame("scorch", 1, 0, place.X, place.Z, 286, 210, 95, .75f * (float)Math.Clamp((ScorchStays - age) / 6, 0, 1)); // Painted aside of the middle and smaller than the fire.
        }
        foreach (var fire in world.Fires)
        {
            if (fire.Stage == "burns") scorched[(fire.X, fire.Z)] = feelNow;
            if (fire.Stage != "burns" || PaintedGround(fire, false)) continue; var shown = (float)Math.Clamp(Math.Min(fire.Time / .25, (GameWorld.FireBurns - fire.Time) / 1.2), 0, 1); var wide = (float)GameWorld.FireRadius * 2;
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
                if (PaintedGround(fire, true)) { if (fire.Time < 10 / 18.0) FireFrame("fire_burst", 10, (int)(fire.Time * 18), fire.X, fire.Z, 192, 300, 96); continue; }
                Flames(fire, (float)Math.Clamp(Math.Min(fire.Time / .25, (GameWorld.FireBurns - fire.Time) / 1.2), 0, 1), true);
                if (fire.Time < .4) { var t = (float)(fire.Time / .4); for (var i = 0; i < 7; i++) { var a = i * MathF.Tau / 7; Flame(fire.X + MathF.Cos(a) * 1.5 * t, fire.Z - .3 + MathF.Sin(a) * .9 * t, 1.5f * (1 - t * .5f), i, 1 - t); } Flame(fire.X, fire.Z + .2, 2.6f * (.6f + .4f * t), 3, 1 - t); }
                continue;
            }
            var part = GameWorld.Flown(fire); double x = fire.FromX + (fire.X - fire.FromX) * part, z = fire.FromZ + (fire.Z - fire.FromZ) * part, up = .9 + 4.4 * part * (1 - part);
            if (FireArt("fire_pot_fly") is not null)
            {
                batch!.Draw(circle!, new XPoint((float)x, (float)z), null, new XColor(0, 0, 0, 90), 0, new XPoint(CircleSize / 2f), new XPoint(.4f / CircleSize, .2f / CircleSize), SpriteEffects.None, 0);
                FireFrame("fire_pot_fly", 8, (int)(fire.Time * 14) % 8, x, z - up, 64, 64, 125, flip: fire.X < fire.FromX); continue;
            }
            if (!firePotAsked) { firePotAsked = true; if (Potions.FileOf(Potions.FireMix) is { } name) try { using var file = File.OpenRead(name); firePot = Texture2D.FromStream(device, file); } catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException) { } }
            batch!.Draw(circle!, new XPoint((float)x, (float)z), null, new XColor(0, 0, 0, 90), 0, new XPoint(CircleSize / 2f), new XPoint(.4f / CircleSize, .2f / CircleSize), SpriteEffects.None, 0);
            if (firePot is { } pot) batch.Draw(pot, new XPoint((float)x, (float)(z - up)), null, XColor.White, (float)(fire.Time * 9 * (fire.X < fire.FromX ? -1 : 1)), new XPoint(pot.Width / 2f, pot.Height / 2f), .55f / pot.Width, SpriteEffects.None, 0);
            Flame(x, z - up - .1, .4f, 1);
        }
        foreach (var actor in world.Actors)
        {
            if (actor.BurnSeconds is not > 0 and var left || actor.Action == "dead") continue; var shown = (float)Math.Min(1, actor.BurnSeconds!.Value / .8); var seed = (int)(Math.Abs(actor.HomeX * 3) % 50); var up = actor.Up ?? 0;
            if (FireFrame("fire_body", 8, (int)(feelNow * 12 + seed) % 8, actor.X, actor.Z - up + .08, 96, 240, 150, shown)) continue;
            Flame(actor.X - .22, actor.Z - up - .25, .55f, seed, shown * .9f); Flame(actor.X + .2, actor.Z - up - .5, .6f, seed + 1, shown * .9f); Flame(actor.X + .02, actor.Z - up + .04, .5f, seed + 2, shown * .9f);
        }
    }
    private void ClearFires() { foreach (var art in fireArt.Values) art?.Dispose(); fireArt.Clear(); scorched.Clear(); firePot?.Dispose(); firePot = null; firePotAsked = false; }
}
