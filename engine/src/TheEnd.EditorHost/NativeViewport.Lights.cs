using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace TheEnd.EditorHost;

/// <summary>
/// The light of the world on one small picture: the colour of the hour, with lamps, fires and windows added to it. The finished frame is
/// multiplied by it, so a lit place keeps its own colours. Half the size of the window; costs the lights on the screen.
/// </summary>
public sealed partial class NativeViewport
{
    private const int GlowSize = 128;
    private RenderTarget2D? lightMap; private Texture2D? glow; private LightMap? lights; private ProjectDocument? lightsOf; private bool lightReady;
    private readonly List<(WorldLight Light, double X, double Z, float Strength)> litNow = [];

    private static double HourOf(GameWorldState world) => world.WorldClockTicks is { } clock ? clock / (double)GameWorld.TicksPerHour % 24 : world.WorldHour ?? 12;

    /// <summary>Done before anything is drawn on the screen: a second picture cannot be painted in the middle of the first.</summary>
    private void PrepareLight(GameWorldState world, ProjectDocument project, Matrix camera, int width, int height, double left, double top, double right, double bottom, RoomDefinition? room = null)
    {
        // A room has its own light at any hour: a dusk of candles, a cave almost none.
        var hour = room is null ? HourOf(world) : 21; var rain = room is null ? world.Rain ?? 0 : 0;
        var (r, g, b) = room is null ? DayLight.At(hour, rain) : room.Kind switch { "cave" => (.26, .28, .38), "ruin" => (.66, .56, .46), "forge" => (.60, .50, .43), _ => (.74, .64, .55) }; litNow.Clear(); flames.Clear(); lightReady = false;
        if (r > .995 && g > .995 && b > .995) return;
        if (room is not null || NightLights.Dusk(hour, rain) > 0)
        {
            if (!ReferenceEquals(lightsOf, project)) { lights = new(project); lightsOf = project; }
            var time = (DateTime.UtcNow - playStarted).TotalSeconds;
            foreach (var light in lights!.In(left, top, right, bottom))
            {
                var strength = NightLights.Strength(light.Kind, light.Seed, hour, rain); if (room is not null) strength = 1; if (strength <= .01) continue;
                var phase = light.Seed % 628 / 100.0;
                if (light.Kind == LightKind.Fire) strength *= .86 + .09 * Math.Sin(time * 9 + phase) + .05 * Math.Sin(time * 23 + phase * 3);
                else if (light.Kind == LightKind.Lamp) strength *= .97 + .03 * Math.Sin(time * 5 + phase);
                if (light.Flame > 0) flames[light.PlacementId] = light;
                var (dx, dz) = MovedBy(light.PlacementId); litNow.Add((light, light.X + dx, light.Z + dz, (float)strength));
            }
            foreach (var fire in world.Fires)
            {
                var part = fire.Stage == "flies" ? GameWorld.Flown(fire) : 1; double fx = fire.FromX + (fire.X - fire.FromX) * part, fz = fire.FromZ + (fire.Z - fire.FromZ) * part, bright = (fire.Stage == "flies" ? .4 : Math.Min(1, (GameWorld.FireBurns - fire.Time) / 1.5)) * (.9 + .1 * Math.Sin(time * 11));
                litNow.Add((new("fire", fx, fz, 0, 4.5, LightKind.Fire, 1, NightLights.ColorOf(LightKind.Fire)), fx, fz, (float)Math.Max(0, bright)));
            }
            foreach (var actor in world.Actors) if (actor.BurnSeconds is > 0) litNow.Add((new("fire", actor.X, actor.Z - .5, 0, 2, LightKind.Fire, 1, NightLights.ColorOf(LightKind.Fire)), actor.X, actor.Z - .5, .7f));
            // Light falls out of an open door.
            var evening = room is null ? NightLights.Dusk(hour, rain) : 0;
            if (evening > 0)
                foreach (var door in PlayDoors(project).Values)
                    if (door.Open && door.Right > left && door.Left < right && door.Bottom > top && door.Top < bottom)
                        litNow.Add((new(door.PlacementId, door.Foot.X, door.Top + door.Height * .6, 0, 2.4, LightKind.Window, 1, NightLights.ColorOf(LightKind.Window)), door.Foot.X, door.Top + door.Height * .6, (float)evening));
        }
        int w = Math.Max(1, width / 2), h = Math.Max(1, height / 2);
        if (lightMap is null || lightMap.Width != w || lightMap.Height != h) { lightMap?.Dispose(); lightMap = new(device, w, h); }
        if (glow is null)
        {
            glow = new(device, GlowSize, GlowSize); var pixels = new XColor[GlowSize * GlowSize];
            for (var y = 0; y < GlowSize; y++) for (var x = 0; x < GlowSize; x++)
            {
                var d = Math.Sqrt(Math.Pow((x + .5) / GlowSize * 2 - 1, 2) + Math.Pow((y + .5) / GlowSize * 2 - 1, 2)); var v = (int)(Math.Pow(Math.Clamp(1 - d, 0, 1), 1.6) * 255); pixels[y * GlowSize + x] = new(v, v, v, 255);
            }
            glow.SetData(pixels);
        }
        device!.SetRenderTarget(lightMap); device.Clear(new XColor((float)r, (float)g, (float)b));
        batch!.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, transformMatrix: camera * Matrix.CreateScale(w / (float)width, h / (float)height, 1));
        foreach (var (light, x, z, strength) in litNow)
        {
            // A window is bright in itself and throws little around; a lamp and a fire light the place they stand in.
            Glow(light, x, z, light.Radius, strength * (light.Kind == LightKind.Window ? .75f : 1.05f));
            if (light.Kind == LightKind.Window) Glow(light, x, z, light.Radius * .45, strength * .7f);
        }
        batch.End(); device.SetRenderTarget(null); device.Clear(new XColor(21, 35, 37)); lightReady = true;
    }
    private void Glow(WorldLight light, double x, double z, double radius, float strength)
    {
        var (r, g, b) = light.Color; var color = new XColor((float)Math.Min(1, r * strength), (float)Math.Min(1, g * strength), (float)Math.Min(1, b * strength));
        batch!.Draw(glow!, new XPoint((float)x, (float)z), null, color, 0, new XPoint(GlowSize / 2f), new XPoint((float)((radius + light.Wide) * 2 / GlowSize), (float)(radius * 2 / GlowSize)), SpriteEffects.None, 0);
    }
    /// <summary>The hour, the clouds and the lights colour the finished picture; the minimap and the window are drawn after it and stay bright.</summary>
    private void DrawLight(Matrix camera, int width, int height)
    {
        if (!lightReady) return;
        batch!.Begin(SpriteSortMode.Deferred, Multiply, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
        batch.Draw(lightMap!, new XRectangle(0, 0, width, height), XColor.White); batch.End();
        if (litNow.Count == 0) return;
        // A soft halo in the air right at the flame, so it looks brighter than what it lights.
        batch.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, transformMatrix: camera);
        foreach (var (light, x, z, strength) in litNow) Glow(light, x, z, light.Kind == LightKind.Window ? .55 : light.Kind == LightKind.Fire ? 1.8 : 1.3, strength * (light.Kind == LightKind.Window ? .22f : .42f));
        batch.End();
    }
    private readonly Dictionary<string, WorldLight> flames = new(StringComparer.Ordinal); private Texture2D? flameSmall, flameBig; private bool flamesAsked;
    /// <summary>The flame of a torch or a fire, drawn right over its thing: eight frames, sixteen a second, each fire at its own moment.</summary>
    private void DrawFlame(string placement)
    {
        if (!flames.TryGetValue(placement, out var light)) return;
        AskFlames();
        if ((light.Flame > .8 ? flameBig : flameSmall) is not { } sheet) return;
        int side = sheet.Height, frame = (int)(((DateTime.UtcNow - playStarted).TotalSeconds * 16 + light.Seed % 8) % 8); var (dx, dz) = MovedBy(placement);
        batch!.Draw(sheet, new XPoint((float)(light.X + dx), (float)(light.Z + dz)), new XRectangle(frame * side, 0, side, side), XColor.White, 0, new XPoint(side / 2f, side - 4), new XPoint((float)(light.Flame / side)), SpriteEffects.None, 0);
    }
    private void AskFlames()
    {
        if (flamesAsked) return;
        flamesAsked = true;
        Texture2D? Sheet(string name)
        {
            try { using var file = System.IO.File.OpenRead(System.IO.Path.Combine(AppContext.BaseDirectory, "asset-packs", "matter-fire-v1", name)); return Texture2D.FromStream(device, file); }
            catch (Exception error) when (error is System.IO.IOException or InvalidOperationException or UnauthorizedAccessException) { return null; } // without the picture only the light is there
        }
        flameSmall = Sheet("flame_small.png"); flameBig = Sheet("flame_big.png");
    }
    private void ClearLight() { ClearFires(); sunShadows.Dispose(); flameSmall?.Dispose(); flameBig?.Dispose(); flameSmall = flameBig = null; flamesAsked = false; lightMap?.Dispose(); lightMap = null; glow?.Dispose(); glow = null; }

    // Loose things are drawn where the game has them now.
    private readonly Dictionary<string, (double X, double Z)> movedThings = new(StringComparer.Ordinal);
    private void ReadMoved(GameWorldState world) { movedThings.Clear(); thingStates.Clear(); foreach (var thing in world.MovedThings) { movedThings[thing.Id] = (thing.Dx, thing.Dz); thingStates[thing.Id] = thing; } }
    private (double X, double Z) MovedBy(string id) => movedThings.GetValueOrDefault(id);
}
