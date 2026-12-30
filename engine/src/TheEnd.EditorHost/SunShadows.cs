using Microsoft.Xna.Framework.Graphics;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace TheEnd.EditorHost;

/// <summary>
/// Shadows of the suns and the moon. Every standing thing is drawn once more, black, leaning away from the light and lying on the ground, all in one pass on a
/// picture half the size of the window. That picture is laid over the ground at once, so shadows that cross do not grow darker. Costs one small sprite for a thing on the screen.
/// </summary>
internal sealed class SunShadows : IDisposable
{
    private RenderTarget2D? picture; private float strength; private SpriteBatch? open; private SkyLight sky; private XPoint origin;
    public bool Ready { get; private set; }

    /// <summary>Begins the picture; false when nothing casts a shadow now. Done before anything is drawn on the screen.</summary>
    public bool Begin(GraphicsDevice device, SpriteBatch batch, Matrix camera, int width, int height, SkyLight light, XPoint middle)
    {
        Ready = false; if (light.Strength < .01) return false;
        int w = Math.Max(1, width / 2), h = Math.Max(1, height / 2); if (picture is null || picture.Width != w || picture.Height != h) { picture?.Dispose(); picture = new(device, w, h); }
        (open, sky, origin, strength) = (batch, light, middle, (float)light.Strength); device.SetRenderTarget(picture); device.Clear(XColor.Transparent);
        // A point h metres above the foot falls h·Along to the side and h·Aback up the screen: one slant for all, the feet are put where it leaves them in place.
        var slant = Matrix.Identity; slant.M21 = -(float)light.Along; slant.M22 = (float)Suns.Aback;
        batch.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, transformMatrix: slant * Matrix.CreateTranslation(middle.X, middle.Y, 0) * camera * Matrix.CreateScale(w / (float)width, h / (float)height, 1));
        return true;
    }
    /// <summary>A picture that stands on the ground: the middle of its foot line, the middle of the picture from there, its size and how high its lower edge is, metres.</summary>
    public void Cast(Texture2D texture, XRectangle source, double x, double z, double aside, double wide, double tall, double above = 0, bool flip = false)
    {
        var down = (float)((z - origin.Y) / Suns.Aback);
        open!.Draw(texture, new XPoint((float)(x - origin.X) + (float)sky.Along * down + (float)aside, down - (float)above), source, XColor.Black, 0, new XPoint(source.Width / 2f, source.Height), new XPoint((float)(wide / source.Width), (float)(tall / source.Height)), flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
    }
    public void End(GraphicsDevice device, XColor clear) { open!.End(); open = null; device.SetRenderTarget(null); device.Clear(clear); Ready = true; }
    /// <summary>Over the ground, under everything that stands.</summary>
    public void Lay(SpriteBatch batch, int width, int height)
    {
        if (!Ready) return;
        batch.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
        // Four times a little aside, each with its part of the darkness: the edge of a shadow is soft and does not crawl when the camera moves.
        var part = 1 - (float)Math.Pow(1 - strength, .25);
        for (var i = 0; i < 4; i++) batch.Draw(picture!, new XRectangle(i % 2 * 3 - 1, i / 2 * 3 - 1, width, height), new XColor(1f, 1f, 1f, part));
        batch.End();
    }
    public void Dispose() { picture?.Dispose(); picture = null; Ready = false; }
}
