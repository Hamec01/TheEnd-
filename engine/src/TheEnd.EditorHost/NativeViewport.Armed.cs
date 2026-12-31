using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;

namespace TheEnd.EditorHost;

/// <summary>The weapon is out, and one cannot fail to see it: the edges of the picture darken to red, its corners close in, a line says how to put it away. Under it, what the guards want.</summary>
public sealed partial class NativeViewport
{
    private Texture2D? edgeShade; private double armedShare, armedAt = double.NegativeInfinity, armedSeen; private bool armedBefore;

    private void DrawArmed(Matrix camera, int width, int height, GameWorldState world)
    {
        var dt = Math.Clamp(feelNow - armedSeen, 0, .1); armedSeen = feelNow; var armed = world.CombatMode && world.Actors[0].Action != "dead" && LastCrawl is null;
        if (armed != armedBefore) { armedBefore = armed; if (armed) { armedAt = feelNow; PlaySound("wield", .8); } }
        armedShare = Math.Clamp(armedShare + (armed ? dt / .16 : -dt / .25), 0, 1); var notice = LawWords.Of(world);
        if (armedShare <= 0 && notice is null || width < 420 || height < 300) return;
        var s = (float)PlayerHud.For(width, height).Scale; var top = 72 * s;
        if (notice is { ShowsGuard: true } && world.Actors.Where(a => a.Action != "dead" && playCharacters.GetValueOrDefault(a.CharacterId)?.SocialRole == "guard" && Math.Abs(a.X - world.Actors[0].X) + Math.Abs(a.Z - world.Actors[0].Z) < 120)
            .MinBy(a => Math.Abs(a.X - world.Actors[0].X) + Math.Abs(a.Z - world.Actors[0].Z)) is { } guard)
            DrawArrowTo(camera, width, height, new((float)guard.X, (float)guard.Z - 2.7f), "Стражник", new XColor(255, 128, 88));
        batch!.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
        if (armedShare > 0)
        {
            var part = (float)armedShare; var flash = (float)Math.Clamp(1 - (feelNow - armedAt) / .45, 0, 1);
            if (edgeShade is null || edgeShade.IsDisposed)
            {
                var line = new XColor[64]; for (var i = 0; i < 64; i++) { var t = 1 - i / 63f; line[i] = new XColor((byte)255, (byte)255, (byte)255, (byte)(255 * t * t)); }
                edgeShade = new(device, 1, 64); edgeShade.SetData(line);
            }
            var red = Faint(XColor.Lerp(new XColor(150, 22, 14), new XColor(255, 120, 60), flash * .7f), part * (.62f + .3f * flash)); var deep = (int)((66 + 60 * flash) * s * part);
            void Edge(XRectangle at, float turn) => batch!.Draw(edgeShade, new XPoint(at.X, at.Y), null, red, turn, XPoint.Zero, new XPoint(at.Width, at.Height / 64f), SpriteEffects.None, 0);
            Edge(new(0, 0, width, deep), 0); Edge(new(width, height, width, deep), MathF.PI); Edge(new(0, height, height, deep), -MathF.PI / 2); Edge(new(width, 0, height, deep), MathF.PI / 2);
            // The corners close in like a visor.
            var gold = Faint(new XColor(238, 150, 70), part); float far = (14 + (1 - part) * 30) * s, arm = 46 * s, thick = Math.Max(2, 3.5f * s);
            foreach (var (x, y, dx, dy) in new[] { (far, far, 1, 1), (width - far, far, -1, 1), (far, height - far, 1, -1), (width - far, height - far, -1, -1) })
            {
                Fill(new(dx > 0 ? x : x - arm, dy > 0 ? y : y - thick, arm, thick), gold); Fill(new(dx > 0 ? x : x - thick, dy > 0 ? y : y - arm, thick, arm), gold);
            }
            Ribbon("⚔  Оружие в руках", "Z — убрать", new(70, 16, 12), new(238, 150, 70), new(255, 226, 190), part); 
        }
        if (notice is { } told) Ribbon(told.Title, told.Hint, told.Hot ? new(92, 24, 14) : new(24, 21, 19), told.Hot ? new(255, 110, 70) : new(196, 152, 76), new(255, 232, 206), told.Hot ? .86f + .14f * MathF.Sin((float)feelNow * 5) : 1);
        batch.End();

        void Ribbon(string title, string hint, XColor inside, XColor edge, XColor words, float shown)
        {
            double w = Math.Max(title.Length * 9.6, hint.Length * 7.6) * s + 34 * s, h = 46 * s; var at = new PlayerHud.Box(width / 2.0 - w / 2, top, w, h);
            Plate(at, Faint(inside, .88f * shown), Faint(edge, shown), s);
            Words(title, 17 * s, new(width / 2f, top + 15 * s), Faint(words, shown)); Words(hint, 13 * s, new(width / 2f, top + 34 * s), Faint(new XColor(226, 196, 160), shown)); top += 54 * s;
        }
    }
}
