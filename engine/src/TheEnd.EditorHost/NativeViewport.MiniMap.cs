using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;

namespace TheEnd.EditorHost;

/// <summary>The player's small map: the same ground as in the world, little pictures of the houses, walls, people in sight and the signs of tasks. <see cref="MiniMap"/> says where.</summary>
public sealed partial class NativeViewport
{
    private double miniMeters = MiniMap.Usual;
    private List<(double Detail, int X, int Z)> miniSquares = []; // painted together with the ground on screen
    private readonly Dictionary<string, Texture2D?> miniPictures = []; // null while it is read, or when it cannot be
    private List<DrawSprite> miniShown = []; private (DrawList? List, double X, double Z, double Meters) miniShownFor;
    private Texture2D? miniArrow;
    private static readonly XColor OfferColour = new(255, 214, 64), GoalColour = new(110, 226, 255);

    private void ClearMiniMap()
    {
        foreach (var picture in miniPictures.Values) picture?.Dispose(); miniPictures.Clear();
        miniArrow?.Dispose(); miniArrow = null; miniShown = []; miniShownFor = default; miniSquares = [];
    }

    private void DrawMiniMap(int width, int height, Matrix camera, ProjectDocument project, GameWorldState world, ActorState hero)
    {
        if (width < 420 || height < 300 || drawList is null || MiniMap.Outside(project, hero.X, hero.Z) is not { } middle) { miniSquares = []; return; }
        var layout = PlayerHud.For(width, height); var (box, s) = (layout.Map, (float)layout.Scale); var scale = box.Width / miniMeters; var half = miniMeters / 2;
        double left = middle.X - half, top = middle.Z - half, right = middle.X + half, bottom = middle.Z + half;
        var view = Matrix.CreateScale((float)scale, (float)scale, 1) * Matrix.CreateTranslation((float)(box.X - left * scale), (float)(box.Y - top * scale), 0);
        var before = device!.ScissorRectangle; device.ScissorRectangle = Whole(box);
        void Begin(Matrix? at) => batch!.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, Clipped, transformMatrix: at);
        Begin(null); Fill(box, new(20, 26, 30)); batch!.End();

        Begin(view);
        // The rough whole map first: while the finer squares are painted there is something to see.
        var detail = Math.Max(terrainWhole, Math.Min(TerrainRaster.DetailFor(scale), CoverRaster.Finest));
        MiniGround(terrainWhole, left, top, right, bottom); miniSquares = Squares(detail, Math.Max(0, left), Math.Max(0, top), Math.Min(drawList.Width, right), Math.Min(drawList.Depth, bottom));
        if (detail > terrainWhole) MiniGround(detail, left, top, right, bottom);
        foreach (var line in project.Walls)
            for (var i = 1; i < line.Points.Count + (line.Closed == true ? 1 : 0); i++)
            {
                var (a, b) = (line.Points[i - 1], line.Points[i % line.Points.Count]); var wide = (float)Math.Max(line.Thick ?? 2, 2.5 / scale);
                XPoint from = new((float)a.X, (float)a.Z), to = new((float)b.X, (float)b.Z);
                DrawLine(from, to, wide + (float)(2 / scale), new(30, 27, 24)); DrawLine(from, to, wide, new(150, 144, 134));
            }
        foreach (var sprite in MiniThings(middle)) MiniThing(sprite);
        batch.End();

        Begin(null);
        void Dot(double x, double z, float size, XColor colour)
        {
            var (px, py, _) = MiniMap.Place(box, miniMeters, middle, x, z, 0); var at = new XPoint((float)px, (float)py);
            foreach (var (big, tint) in new[] { (size + 2 * s, new XColor(15, 13, 11, 220)), (size, colour) }) batch!.Draw(circle!, at, null, tint, 0, new XPoint(CircleSize / 2f), new XPoint(big / CircleSize), SpriteEffects.None, 0);
        }
        // Only those who are on the screen anyway: the map gives away nobody who lies in wait beyond it.
        var a0 = ScreenToWorld(XPoint.Zero, camera); var b0 = ScreenToWorld(new(width, height), camera);
        if (hero.X >= 0)
            foreach (var actor in world.Actors)
                if (actor.Id != hero.Id && actor.Action != "dead" && actor.X > a0.X && actor.X < b0.X && actor.Z > a0.Y && actor.Z < b0.Y && Math.Abs(actor.X - middle.X) < half && Math.Abs(actor.Z - middle.Z) < half)
                    Dot(actor.X, actor.Z, 5 * s, actor.Team == "hostile" ? new(226, 62, 50) : playCharacters.TryGetValue(actor.CharacterId, out var who) && Beasts.BeastOf(who.MotionSet) is not null ? new(168, 146, 112) : new(236, 228, 206));
        if (hero.X >= 0 && world.Horse is { Mounted: false } horse && Math.Abs(horse.X - middle.X) < half && Math.Abs(horse.Z - middle.Z) < half) Dot(horse.X, horse.Z, 7 * s, new(186, 116, 56));
        foreach (var mark in world.QuestMarkers.Where(m => m.Kind == "objective_area"))
            if (MiniMap.Outside(project, mark.X, mark.Z) is { } c)
                batch!.Draw(circle!, new XPoint((float)(box.X + (c.X - left) * scale), (float)(box.Y + (c.Z - top) * scale)), null, new XColor(245, 200, 75, 80), 0, new XPoint(CircleSize / 2f), new XPoint((float)(Math.Max(mark.Radius, 4 / scale) * 2 * scale) / CircleSize), SpriteEffects.None, 0);
        var (hx, hy, _) = MiniMap.Place(box, miniMeters, middle, middle.X, middle.Z, 0);
        batch!.Draw(MiniArrow(), new XPoint((float)hx, (float)hy), null, XColor.White, MathF.Atan2((float)hero.FacingZ, (float)hero.FacingX), new XPoint(32), new XPoint(17 * s / 64), SpriteEffects.None, 0);
        // The signs last, the main story over the rest: they are what the map is looked at for.
        foreach (var (mark, sign) in world.QuestMarkers.Select(m => (m, Sign: m.Kind == "quest_offer" ? MiniMap.SignOf(project, m) : "")).OrderBy(m => m.Sign == "!" ? 2 : m.Sign == "?" ? 1 : 0))
        {
            if (MiniMap.Outside(project, mark.X, mark.Z) is not { } at) continue;
            var (x, y, inside) = MiniMap.Place(box, miniMeters, middle, at.X, at.Z, 9 * s);
            if (sign.Length > 0)
            {
                if (inside || Math.Max(Math.Abs(at.X - middle.X), Math.Abs(at.Z - middle.Z)) <= MiniMap.OfferReach) Words(sign, (inside ? 21 : 15) * s, new((float)x, (float)y), OfferColour);
            }
            else if ((mark.Kind != "objective_area" || !inside) && (inside || mark.QuestId == world.TrackedQuestId || world.TrackedQuestId is null))
            {
                var goal = mark.QuestId == world.TrackedQuestId ? OfferColour : GoalColour;
                var point = new XPoint((float)x, (float)y); // a diamond: where a task already taken leads
                foreach (var (big, tint) in new[] { (inside ? 11 * s : 9 * s, new XColor(15, 13, 11, 230)), (inside ? 7.5f * s : 6 * s, goal) }) batch!.Draw(whitePixel!, point, null, tint, MathF.PI / 4, new XPoint(.5f), new XPoint(big), SpriteEffects.None, 0);
            }
        }
        Frame(box, new(24, 21, 19), Math.Max(2, 4 * s)); Frame(box, new(150, 116, 62), Math.Max(1, 2 * s));
        batch!.End(); device.ScissorRectangle = before;
    }

    private void MiniGround(double detail, double left, double top, double right, double bottom)
    {
        var meters = TerrainRaster.ChunkMeters(detail); var pixel = meters / TerrainRaster.ChunkPixels;
        foreach (var (_, x, z) in Squares(detail, Math.Max(0, left), Math.Max(0, top), Math.Min(drawList!.Width, right), Math.Min(drawList.Depth, bottom)))
        {
            if (!terrainChunks.TryGetValue((detail, x, z), out var have) || have.Texture is null) continue;
            int w = (int)Math.Round(Math.Min(meters, drawList.Width - x * meters) / pixel), d = (int)Math.Round(Math.Min(meters, drawList.Depth - z * meters) / pixel);
            batch!.Draw(have.Texture, new XPoint((float)(x * meters), (float)(z * meters)), new(0, 0, Math.Max(1, w), Math.Max(1, d)), XColor.White, 0, XPoint.Zero, new XPoint((float)pixel), SpriteEffects.None, 0);
        }
    }
    /// <summary>What is big enough to be known by its little picture. Chosen again only after some steps, not every frame.</summary>
    private List<DrawSprite> MiniThings((double X, double Z) middle)
    {
        var (list, x, z, meters) = miniShownFor; const double Step = 10;
        if (ReferenceEquals(list, drawList) && meters == miniMeters && Math.Abs(x - middle.X) < Step && Math.Abs(z - middle.Z) < Step) return miniShown;
        miniShownFor = (drawList, middle.X, middle.Z, miniMeters); var reach = miniMeters / 2 + Step; var least = Math.Max(3, miniMeters / 50);
        miniShown = [.. drawList!.Sprites.Where(q => q.Id != "reference" && q.Kind is not ("npc" or "spawn") && Math.Max(q.Width, q.Height) >= least && Math.Abs(q.X - middle.X) < reach + q.Width / 2 && Math.Abs(q.Z - middle.Z) < reach + q.Height / 2)
            .OrderBy(q => GroupEdits.IsGround(q) ? 0 : 1).ThenBy(q => q.Z + q.Height / 2)];
        return miniShown;
    }
    private void MiniThing(DrawSprite sprite)
    {
        if (!stillTextures.Contains(sprite.TextureId) || !textures.TryGetValue(sprite.TextureId, out var full)) return;
        if (!miniPictures.TryGetValue(sprite.TextureId, out var small)) { miniPictures[sprite.TextureId] = null; LoadMini(textureSpecs[sprite.TextureId]); return; }
        if (small is null) return;
        // Laid as in the world (DrawSprites), only from a picture made small beforehand: a large one shrunk on the spot sparkles.
        var cropped = FrameOf(sprite, full); double kx = small.Width / (double)full.Width, ky = small.Height / (double)full.Height; var from = cropped.Source;
        int x0 = (int)Math.Floor(from.X * kx), y0 = (int)Math.Floor(from.Y * ky), w = Math.Clamp((int)Math.Ceiling(from.Right * kx) - x0, 1, small.Width - x0), h = Math.Clamp((int)Math.Ceiling(from.Bottom * ky) - y0, 1, small.Height - y0);
        double wide = sprite.Width, high = sprite.Height, pivotX = cropped.Pivot.X, pivotY = cropped.Pivot.Y; var flip = sprite.FlipX == true; if (flip) pivotX = 1 - pivotX;
        var position = new XPoint((float)sprite.X, (float)sprite.Z); if (sprite.Kind == "object") position = LocalToWorld(new((float)((pivotX - .5) * wide), (float)((pivotY - .5) * high)), position, sprite.Rotation);
        double sx = wide / w, sy = high / h; if (sprite.Fit == "contain") { var one = Math.Min(wide / from.Width, high / from.Height); position += new XPoint((float)((wide - from.Width * one) / 2), (float)((high - from.Height * one) / 2)); sx = from.Width * one / w; sy = from.Height * one / h; }
        batch!.Draw(small, position, new XRectangle(x0, y0, w, h), XColor.White, (float)(sprite.Rotation * Math.PI / 180), new XPoint((float)(pivotX * w), (float)(pivotY * h)), new XPoint((float)sx, (float)sy), flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
    }
    private async void LoadMini(DrawTexture spec)
    {
        const int Side = 48; var on = device;
        try
        {
            var file = SourcePath(spec, spec.Sources[0]); var still = drawList!.Sprites.FirstOrDefault(q => q.TextureId == spec.Id && q.SourceWidth is not null && q.SourceHeight is not null);
            var (x, y, w, h) = spec.StillWidth is { } sw && spec.StillHeight is { } sh ? (spec.StillX ?? 0, spec.StillY ?? 0, sw, sh) : still is null ? (0L, 0L, 1_000_000L, 1_000_000L) : (still.SourceX ?? 0, still.SourceY ?? 0, still.SourceWidth!.Value, still.SourceHeight!.Value);
            var png = await stills.StillAsync(file, checked((int)x), checked((int)y), checked((int)w), checked((int)h), Side);
            if (device is null || device.IsDisposed || !ReferenceEquals(device, on) || !miniPictures.TryGetValue(spec.Id, out var have) || have is not null) return;
            using var bytes = new System.IO.MemoryStream(png); miniPictures[spec.Id] = Texture2D.FromStream(device, bytes);
        }
        catch (Exception error) when (error is System.IO.IOException or System.IO.InvalidDataException or InvalidOperationException or ArgumentException or NotSupportedException or UnauthorizedAccessException or OverflowException) { }
    }
    /// <summary>The hero on the map: a white arrow head with a dark edge, looking right.</summary>
    private Texture2D MiniArrow()
    {
        if (miniArrow is { IsDisposed: false }) return miniArrow;
        const int Side = 64; var pixels = new XColor[Side * Side];
        for (var y = 0; y < Side; y++) for (var x = 0; x < Side; x++)
        {
            // Inside the wedge by this many pixels; the notch behind makes it an arrow and not a triangle.
            double off = Math.Abs(y - 31.5), slope = (61 - x) * .5 - off, notch = x - 4 - (24 - off) * .5, deep = Math.Min(slope * .89, notch);
            var cover = Math.Clamp(deep + .5, 0, 1); var light = Math.Clamp(deep - 5, 0, 1); var tone = (byte)(18 + 237 * light);
            pixels[y * Side + x] = new XColor(tone, tone, tone, (byte)(255 * cover));
        }
        miniArrow = new(device!, Side, Side); miniArrow.SetData(pixels); return miniArrow;
    }

    /// <summary>The arrow beside the hero, towards the task the player follows, and how far it is.</summary>
    private void DrawGuide(Matrix camera, ProjectDocument project, GameWorldState world, float s)
    {
        if (world.ActiveDialogue is not null || QuestGuide.To(project, world) is not { } way) return; var hero = world.Actors[0];
        var from = XPoint.Transform(new XPoint((float)hero.X, (float)hero.Z - .9f), camera); var to = XPoint.Transform(new XPoint((float)way.X, (float)way.Z), camera); var along = to - from; if (along.LengthSquared() < 1) return; along.Normalize();
        var ring = Math.Clamp(camera.M11 * 2.3f, 70 * s, 190 * s) + (float)Math.Sin(feelNow * 4) * 4 * s; var at = from + along * ring;
        batch!.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
        batch.Draw(MiniArrow(), at, null, OfferColour, MathF.Atan2(along.Y, along.X), new XPoint(32), new XPoint(34 * s / 64), SpriteEffects.None, 0);
        Words(QuestGuide.Far(way.Metres), 14 * s, at + along * 34 * s, new(255, 236, 180)); batch.End();
    }
    /// <summary>The sign of a task over the head of the one who has it, over the night and the houses. While they talk or say something it gives way.</summary>
    private void DrawQuestSigns(Matrix camera, ProjectDocument project, GameWorldState world, float s)
    {
        if (world.QuestMarkers.Count == 0) return;
        var shown = new Dictionary<string, (XPoint At, string Sign)>(StringComparer.Ordinal);
        foreach (var mark in world.QuestMarkers.Where(m => m.Kind == "quest_offer"))
        {
            var sign = MiniMap.SignOf(project, mark); var who = project.Quests.Find(q => q.Id == mark.QuestId)?.GiverCharacterId;
            var actor = who is null ? null : world.Actors.Where(a => a.CharacterId == who && a.Action != "dead").MinBy(a => Math.Abs(a.X - mark.X) + Math.Abs(a.Z - mark.Z));
            if (actor is not null && bubbles.ContainsKey(actor.Id)) continue;
            var key = actor?.Id ?? mark.Id; if (shown.TryGetValue(key, out var have) && have.Sign == "!") continue;
            shown[key] = (actor is not null ? new((float)actor.X, (float)actor.Z - 2.75f) : new((float)mark.X, (float)mark.Z - 1.6f), sign); // over a person, or over a thing
        }
        if (shown.Count == 0) return;
        batch!.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
        foreach (var (at, sign) in shown.Values)
        {
            var point = XPoint.Transform(at, camera); var size = Math.Clamp(camera.M11 * 1.1f, 28 * s, 72 * s);
            Words(sign, size, new(point.X, point.Y - size * .35f + (float)Math.Sin(feelNow * 2.6) * 3 * s), OfferColour);
        }
        batch.End();
    }
}
