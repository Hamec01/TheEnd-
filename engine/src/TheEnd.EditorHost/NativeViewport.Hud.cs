using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;

namespace TheEnd.EditorHost;

/// <summary>Draws the hero's corner: <see cref="PlayerHud"/> says what and where. In the map's own picture, so it never lags behind the fight.</summary>
public sealed partial class NativeViewport
{
    /// <summary>The player asks for a window of theirs: <see cref="PlayerHud.Bag"/> or <see cref="PlayerHud.Quests"/>; empty closes what is open.</summary>
    public event Action<string>? PlayerWindowRequested;
    /// <summary>The window of the player open now, set by who shows it: its button is lit and Esc closes it first.</summary>
    public string? PlayerWindow { get => playerWindow; set { playerWindow = value; if (value != "reading") CloseBookReading(); PlayerHud.BottomNeeded = value is PlayerHud.Bag or PlayerHud.Skills; } }
    private string? playerWindow;
    /// <summary>The player hides or brings back the panels at the bottom.</summary>
    public event Action? PanelsToggled;
    /// <summary>Into a picture of its own the panels are laid with their own light, so that the picture can be shown paler as a whole.</summary>
    private static readonly BlendState IntoPicture = new() { ColorSourceBlend = Blend.SourceAlpha, ColorDestinationBlend = Blend.InverseSourceAlpha, AlphaSourceBlend = Blend.One, AlphaDestinationBlend = Blend.InverseSourceAlpha };
    private BlendState hudBlend = BlendState.NonPremultiplied; private RenderTarget2D? hudPicture; private bool hudPainted; private float hudSeen = 1;
    /// <summary>Before the world is drawn: paler panels are first painted by themselves. In a scene they go away altogether.</summary>
    private void PrepareHud(int width, int height, Matrix camera, PlayAttachment attachment, GameWorldState world, ActorState hero)
    {
        hudPainted = false; var wanted = LastCrawl is null ? 1 - (float)PlayerHud.Liked.Clear : 0;
        hudSeen += (wanted - hudSeen) * .12f; if (Math.Abs(hudSeen - wanted) < .01f) hudSeen = wanted;
        if (hudSeen is >= 1 or <= .01f) return;
        if (hudPicture is null || hudPicture.Width != width || hudPicture.Height != height) { hudPicture?.Dispose(); hudPicture = new(device, width, height); }
        device!.SetRenderTarget(hudPicture); device.Clear(XColor.Transparent); hudBlend = IntoPicture;
        try { DrawMiniMap(width, height, camera, attachment.Project, world, hero); DrawHud(width, height, attachment, world, hero); } finally { hudBlend = BlendState.NonPremultiplied; device.SetRenderTarget(null); device.Clear(new XColor(21, 35, 37)); }
        hudPainted = true;
    }
    private void DrawPanels(int width, int height, Matrix camera, PlayAttachment attachment, GameWorldState world, ActorState hero)
    {
        if (hudSeen <= .01f) return;
        if (!hudPainted) { DrawMiniMap(width, height, camera, attachment.Project, world, hero); DrawHud(width, height, attachment, world, hero); return; }
        batch!.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone); batch.Draw(hudPicture!, XPoint.Zero, XColor.White * hudSeen); batch.End();
    }

    private readonly Dictionary<(string Text, int Size), Texture2D> hudWords = [];
    private static readonly RasterizerState Clipped = new() { CullMode = CullMode.None, ScissorTestEnable = true };
    private double hudHp = double.NaN, hudHpAt;
    private void ClearHud() { foreach (var word in hudWords.Values) word.Dispose(); hudWords.Clear(); hudHp = double.NaN; hudPicture?.Dispose(); hudPicture = null; hudSeen = 1; ClearSkillIcons(); ClearQuick(); ClearPortraits(); ClearMiniMap(); }

    private void DrawHud(int width, int height, PlayAttachment attachment, GameWorldState world, ActorState hero)
    {
        if (width < 420 || height < 300) return;
        var layout = PlayerHud.For(width, height); var s = (float)layout.Scale; var bars = PlayerHud.Bars(world);
        // The bar drops at once; what was just lost stays pale for a moment and runs after it.
        var dt = Math.Clamp(feelNow - hudHpAt, 0, .1); hudHpAt = feelNow;
        hudHp = double.IsNaN(hudHp) || hudHp < bars[0].Share ? bars[0].Share : Math.Max(bars[0].Share, hudHp - dt * .45);
        var hover = PlayerHud.ButtonAt(layout, mouse.X, mouse.Y);
        batch!.Begin(SpriteSortMode.Deferred, hudBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
        Plate(layout.Panel, new(24, 21, 19, 215), new(120, 92, 48), s);
        Fill(layout.Portrait, new(58, 66, 60));
        for (var i = 0; i < bars.Count; i++)
        {
            var (bar, at) = (bars[i], layout.Bars[i]);
            var colour = bar.Id switch { "hp" => new XColor(186, 38, 36), "mana" => new XColor(44, 98, 190), "stamina" => new XColor(66, 140, 58), _ => new XColor(196, 148, 44) };
            Fill(at, new(12, 11, 11, 235));
            if (bar.Id == "hp") Fill(at with { Width = at.Width * hudHp }, new(240, 214, 170));
            var full = at with { Width = at.Width * bar.Share };
            Fill(full, bar.Known ? colour : XColor.Lerp(colour, new(40, 40, 44), .45f)); Fill(full with { Height = full.Height * .38 }, new(255, 255, 255, 34));
            Frame(at, new(8, 7, 7), Math.Max(1, s));
            Words(bar.Text, (float)at.Height * (bar.Id == "xp" ? .84f : .66f), Middle(at), bar.Known ? XColor.White : new(210, 210, 215, 170));
        }
        foreach (var button in layout.Buttons)
        {
            var lit = button.Id == PlayerWindow || button.Id == PlayerHud.Weapon && world.CombatMode;
            Plate(button.At, lit ? new(92, 68, 30, 235) : button == hover ? new(58, 50, 40, 235) : new(24, 21, 19, 215), lit || button == hover ? new(228, 180, 84) : new(120, 92, 48), s);
            Words(button.Icon, 23 * s, Middle(button.At) + new XPoint(0, -3 * s), new(236, 208, 150));
            Words(button.Key, 11 * s, new XPoint((float)(button.At.X + button.At.Width - 8 * s), (float)(button.At.Y + button.At.Height - 8 * s)), XColor.White);
        }
        if (hover is not null) Words(hover.Name, 14 * s, new XPoint((float)(layout.Buttons[^1].At.X + layout.Buttons[^1].At.Width + 14 * s), Middle(hover.At).Y), XColor.White, fromLeft: true);
        DrawPurse(layout, world, s); DrawQuick(layout, attachment.Project, world, s);
        DrawSkillBar(layout, attachment.Project, world, hero);
        batch.End();
        DrawPortrait(layout.Portrait, attachment, hero);
        batch.Begin(SpriteSortMode.Deferred, hudBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
        Frame(layout.Portrait, new(196, 152, 76), Math.Max(1, 2 * s));
        var badge = new PlayerHud.Box(layout.Portrait.X - 4 * s, layout.Portrait.Y + layout.Portrait.Height - 20 * s, 26 * s, 24 * s);
        Plate(badge, new(24, 21, 19), new(228, 180, 84), s); Words(HeroRules.LevelAt(world.Xp).ToString(), 15 * s, Middle(badge), new(250, 224, 160));
        batch.End();
    }

    /// <summary>The hero as it is now: its helmet, its clothes, its wounds; head and shoulders, cut by the frame.</summary>
    private bool DrawPortrait(PlayerHud.Box at, PlayAttachment attachment, ActorState hero)
    {
        if (!playCharacters.TryGetValue(hero.CharacterId, out var character) || LookIdOf(hero, character) is not { } lookId || RigFor(attachment) is not { } loaded || !loaded.Looks.TryGetValue(lookId, out var look)) return false;
        if (loaded.Clip(look.Age, "idle") is not { } clip) return false; if (FaceInTalk(hero) is { } shows) clip = WithFace(clip, shows.Face);
        var (overrides, key) = RigOverrides(loaded, hero, character, attachment.Project); var quads = loaded.ComposeCached(lookId, overrides, clip, 0, key);
        bool Shown(in RigQuad quad) => quad.Module is "head" or "mouth" or "body" or ChibiRig.UnderHead || loaded.Modules.TryGetValue(quad.Module, out var part) && part.Slot is "token_torso" or "token_headgear";
        var head = quads.FirstOrDefault(q => q.Module == "head"); if (head.Module is null) return false; head = head.Whole;
        // The head fills most of the frame: of its cell it takes the middle half.
        var (x, y) = ChibiRig.PointOn(head, .5, .6, false); var zoom = (float)(at.Width / (head.Width * RigUnit * .6));
        var view = Matrix.CreateTranslation(-(float)x * RigUnit, -(float)y * RigUnit, 0) * Matrix.CreateScale(zoom, zoom, 1) * Matrix.CreateTranslation(Middle(at).X, Middle(at).Y, 0);
        var before = device!.ScissorRectangle; device.ScissorRectangle = Whole(at);
        batch!.Begin(SpriteSortMode.Deferred, hudBlend, SamplerState.LinearClamp, DepthStencilState.None, Clipped, transformMatrix: view);
        var tint = hero.Action == "dead" ? new XColor(120, 120, 120) : Hurt(XColor.White, feel.PoseOf(hero, feelNow));
        var whole = true; // False while a picture of it is still being read.
        foreach (var quad in quads)
        {
            if (!Shown(quad)) continue;
            if (RigTexture(attachment, quad.Texture) is not { } texture) { whole = false; continue; }
            var sprite = ChibiRig.ToSprite(quad, false);
            batch.Draw(texture, new XPoint((float)sprite.X, (float)sprite.Y) * RigUnit, new XRectangle(quad.SourceX, quad.SourceY, quad.SourceWidth, quad.SourceHeight), tint, (float)sprite.Rotation, XPoint.Zero,
                new XPoint((float)sprite.ScaleX, (float)sprite.ScaleY) * RigUnit, sprite.FlipHorizontally ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
            if (feel.Body.Any(hero.Id) && quad.Module != ChibiRig.UnderHead) DrawWounds(hero.Id, quad, quad.Module == "head", false, XPoint.Zero, 0, tint, quads.Any(q => q.Module == ChibiRig.UnderHead));
        }
        batch.End(); device.ScissorRectangle = before; return whole;
    }

    private static XPoint Middle(PlayerHud.Box at) => new((float)(at.X + at.Width / 2), (float)(at.Y + at.Height / 2));
    private static XRectangle Whole(PlayerHud.Box at) => new((int)at.X, (int)at.Y, (int)Math.Round(at.Width), (int)Math.Round(at.Height));
    private void Fill(PlayerHud.Box at, XColor colour) => batch!.Draw(whitePixel!, Whole(at), colour);
    private void Frame(PlayerHud.Box at, XColor colour, float thick)
    {
        Fill(at with { Height = thick }, colour); Fill(at with { Y = at.Y + at.Height - thick, Height = thick }, colour);
        Fill(at with { Width = thick }, colour); Fill(at with { X = at.X + at.Width - thick, Width = thick }, colour);
    }
    private void Plate(PlayerHud.Box at, XColor inside, XColor edge, float s) { Fill(at, inside); Frame(at, edge, Math.Max(1, 1.5f * s)); }

    /// <summary>A short line over the picture with a dark edge. Each is made once and kept: the map has no letters of its own.</summary>
    private void Words(string text, float size, XPoint at, XColor colour, bool fromLeft = false)
    {
        var whole = Math.Max(8, (int)MathF.Round(size));
        if (!hudWords.TryGetValue((text, whole), out var picture))
        {
            if (hudWords.Count > 300) { foreach (var old in hudWords.Values) old.Dispose(); hudWords.Clear(); }
            var line = new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI, Segoe UI Emoji"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), whole, Brushes.White, 1);
            int w = Math.Max(1, (int)Math.Ceiling(line.WidthIncludingTrailingWhitespace) + 2), h = Math.Max(1, (int)Math.Ceiling(line.Height) + 2);
            var drawn = new DrawingVisual(); using (var context = drawn.RenderOpen()) context.DrawText(line, new Point(1, 1));
            var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); bitmap.Render(drawn);
            var pixels = new byte[w * h * 4]; bitmap.CopyPixels(pixels, w * 4, 0);
            for (var i = 0; i < pixels.Length; i += 4) pixels[i] = pixels[i + 1] = pixels[i + 2] = 255;
            picture = new Texture2D(device, w, h); picture.SetData(pixels); hudWords[(text, whole)] = picture;
        }
        var corner = new XPoint(MathF.Round(at.X - (fromLeft ? 0 : picture.Width / 2f)), MathF.Round(at.Y - picture.Height / 2f)); var dark = new XColor((byte)0, (byte)0, (byte)0, (byte)(colour.A * .8f * colour.A / 255));
        foreach (var off in new[] { new XPoint(1, 1), new XPoint(-1, 1), new XPoint(1, -1), new XPoint(-1, -1) }) batch!.Draw(picture, corner + off, dark);
        batch!.Draw(picture, corner, colour);
    }
}
