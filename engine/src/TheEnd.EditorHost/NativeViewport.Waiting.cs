using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;

namespace TheEnd.EditorHost;

/// <summary>While the hero waits the hours run by: the picture goes dim, and over it stands the clock.</summary>
public sealed partial class NativeViewport
{
    private double waitDark, waitDarkAt;
    private void DrawWaiting(int width, int height, GameWorldState world)
    {
        var dt = Math.Clamp(feelNow - waitDarkAt, 0, .1); waitDarkAt = feelNow;
        waitDark = Math.Clamp(waitDark + (world.WaitingUntil is null ? -dt / .4 : dt / .25), 0, 1); if (waitDark <= 0) return;
        batch!.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
        batch.Draw(whitePixel!, new XRectangle(0, 0, width, height), new XColor(8, 8, 14, (int)(168 * waitDark)));
        if (world.WaitingUntil is { } until && world.WorldClockTicks is { } clock)
        {
            // Quarters of an hour: a new word for every minute would be a new picture for every minute.
            var s = (float)Math.Clamp(height / 1000.0, .7, 2); var quarter = clock * 4 / GameWorld.TicksPerHour % 96; var hour = quarter / 4; var goal = until / GameWorld.TicksPerHour % 24; var y = height * .4f;
            Words($"{hour:00}:{quarter % 4 * 15:00}", 76 * s, new XPoint(width / 2f, y), new(250, 224, 160));
            Words($"{DayLight.Name(hour)}, ждём до {goal:00}:{until % GameWorld.TicksPerHour * 60 / GameWorld.TicksPerHour / 15 * 15:00}", 24 * s, new XPoint(width / 2f, y + 66 * s), XColor.White);
            Words("Esc или шаг: прервать", 16 * s, new XPoint(width / 2f, y + 102 * s), new(200, 196, 186));
        }
        batch.End();
    }
}
