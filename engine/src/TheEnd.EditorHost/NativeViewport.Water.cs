using Microsoft.Xna.Framework.Graphics;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XMatrix = Microsoft.Xna.Framework.Matrix;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XVector3 = Microsoft.Xna.Framework.Vector3;

namespace TheEnd.EditorHost;

/// <summary>
/// Rivers that run and a sea that heaves, in the game only. The baked ground stays as it is; over its water moves the same water
/// picture on a coarse net of points. The net has about the same number of points at any zoom and covers only what is on screen.
/// </summary>
public sealed partial class NativeViewport
{
    private const int WaterRows = 40, WaterKept = 400; // rows of the net on screen, squares remembered
    private const double RiverSpeed = 1.1, FlowTurn = 3.6; // metres a second; seconds after which the pulled picture starts anew, unseen under its twin
    private WaterMotion? water; private CoverField? waterFor; private bool waterAsked;
    private readonly Dictionary<(double Step, int X, int Z), (WaterPoint[]? Points, long Seen)> waterSquares = []; private long waterFrame;
    private readonly Dictionary<string, Texture2D> waterTiles = new(StringComparer.Ordinal); private object? waterTilesOf;
    private BasicEffect? waterEffect; private VertexPositionColorTexture[] waterPoints = new VertexPositionColorTexture[4096]; private short[] waterIndex = new short[8192];

    /// <summary>Moves the water the camera sees. Called between two sprite batches: <see cref="batch"/> must be closed.</summary>
    private void DrawWater(XMatrix camera, int width, int height)
    {
        if (drawList is null || covers is null || terrainTextures is not { } textures) return;
        if (!ReferenceEquals(waterFor, covers)) PrepareWater();
        if (water is not { Empty: false } motion) return;
        var (left, top, right, bottom) = Seen(camera, width, height); left = Math.Max(0, left); top = Math.Max(0, top); right = Math.Min(drawList.Width, right); bottom = Math.Min(drawList.Depth, bottom);
        var step = .5; while (height / camera.M22 / step > WaterRows) step *= 2;
        var meters = WaterMotion.Cells * step; var time = (DateTime.UtcNow - playStarted).TotalSeconds; waterFrame++; var began = System.Diagnostics.Stopwatch.GetTimestamp(); waterShown.Clear(); Span<bool> present = stackalloc bool[WaterMotion.Kinds.Count]; present.Clear();
        for (var z = (int)Math.Floor(top / meters); z * meters < bottom; z++)
            for (var x = (int)Math.Floor(left / meters); x * meters < right; x++)
            {
                if (!waterSquares.TryGetValue((step, x, z), out var square)) { if (System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds > 2) continue; square = (motion.Square(x, z, step), 0); }
                waterSquares[(step, x, z)] = (square.Points, waterFrame); if (square.Points is null) continue;
                waterShown.Add((x, z, square.Points)); foreach (var point in square.Points) if (point.Kind >= 0) present[point.Kind] = true;
            }
        if (waterSquares.Count > WaterKept) foreach (var old in waterSquares.OrderBy(s => s.Value.Seen).Take(WaterKept / 2).Select(s => s.Key).ToList()) waterSquares.Remove(old);
        if (waterShown.Count == 0) return;
        var calm = (float)Math.Min(1, 1.6 / step); // from afar single waves melt together
        // The waves of every point once a frame, for all the layers drawn over it.
        if (waterWaves.Length < waterShown.Count * WaterRow * WaterRow) waterWaves = new (float, float, XColor)[waterShown.Count * WaterRow * WaterRow];
        for (var s = 0; s < waterShown.Count; s++)
        {
            var (sx, sz, square) = waterShown[s];
            for (var i = 0; i < square.Length; i++)
            {
                if (square[i] is not { Strength: > 0 } point) continue; // the bank and the land stay as they are baked
                // Still water heaves: the picture swings and lighter bands roll over it. A current carries its water instead.
                float x = (float)((sx * WaterMotion.Cells + i % WaterRow) * step % 8192), z = (float)((sz * WaterMotion.Cells + i / WaterRow) * step % 8192), still = 1 - Math.Min(1, Math.Abs(point.FlowX) + Math.Abs(point.FlowZ)), moment = (float)(time % 3600);
                // Long bends break the waves' fronts, or the open sea would be ruled with straight lines.
                float bend = 2.1f * MathF.Sin(x * .083f - z * .061f + moment * .17f) + 1.6f * MathF.Sin(x * .037f + z * .109f - moment * .13f);
                float a = MathF.Sin(x * .35f + z * .52f + moment * .9f + bend), b = MathF.Sin(x * -.47f + z * .28f + moment * .7f - bend * 1.3f), swing = .1f + .16f * still, light = .85f + (.07f * a * (.4f + .6f * still) + .05f * b) * calm;
                waterWaves[s * WaterRow * WaterRow + i] = (a * swing, b * swing, new XColor(light, light, light * .5f + .46f));
            }
        }

        if (!ReferenceEquals(waterTilesOf, textures)) { waterTilesOf = textures; foreach (var old in waterTiles.Values) old.Dispose(); waterTiles.Clear(); }
        waterEffect ??= new(device!) { TextureEnabled = true, VertexColorEnabled = true, LightingEnabled = false };
        waterEffect.World = camera; waterEffect.View = XMatrix.Identity; waterEffect.Projection = XMatrix.CreateOrthographicOffCenter(0, width, height, 0, 0, 1);
        device!.BlendState = BlendState.NonPremultiplied; device.DepthStencilState = DepthStencilState.None; device.RasterizerState = RasterizerState.CullNone; device.SamplerStates[0] = SamplerState.LinearWrap;
        // Two copies of the picture are pulled along the current in turn; while one jumps back, the other hides it.
        double phase = time / FlowTurn % 1, twin = (phase + .5) % 1, over = Math.Abs(1 - 2 * phase);
        for (var kind = 0; kind < WaterMotion.Kinds.Count; kind++)
        {
            if (!present[kind]) continue; var id = WaterMotion.Kinds[kind]; if (WaterTile(id, textures) is not { } tile) continue;
            var size = TerrainMaterials.Find(id)!.TileMeters; waterEffect.Texture = tile;
            Layer(kind, size, (phase - .5) * FlowTurn * RiverSpeed, 0, 1); Layer(kind, size, (twin - .5) * FlowTurn * RiverSpeed, .5, over);
        }

        void Layer(int kind, double size, double pull, double aside, double cover)
        {
            if (cover < .01) return; int points = 0, indices = 0; const int row = WaterRow;
            // Numbers near zero: far in the east of a huge world a float has no room left for fractions.
            double u0 = Math.Floor(left / size), v0 = Math.Floor(top / size), drift = time * .11;
            for (var s = 0; s < waterShown.Count; s++)
            {
                var (sx, sz, square) = waterShown[s];
                if (points + square.Length > 32000) Flush();
                if (points + square.Length > waterPoints.Length) Array.Resize(ref waterPoints, Math.Max(waterPoints.Length * 2, points + square.Length));
                if (indices + row * row * 6 > waterIndex.Length) Array.Resize(ref waterIndex, Math.Max(waterIndex.Length * 2, indices + row * row * 6));
                for (var i = 0; i < square.Length; i++)
                {
                    var point = square[i]; double x = (sx * WaterMotion.Cells + i % row) * step, z = (sz * WaterMotion.Cells + i / row) * step;
                    var (swingX, swingZ, color) = point.Strength > 0 ? waterWaves[s * row * row + i] : (0, 0, new XColor(217, 217, 226)); color.A = point.Kind == kind ? (byte)(point.Strength * cover * 255) : (byte)0;
                    waterPoints[points + i] = new(new((float)x, (float)z, 0), color,
                        new((float)((x + swingX - point.FlowX * pull - drift) / size - u0 + aside), (float)((z + swingZ - point.FlowZ * pull - drift * .6) / size - v0 + aside)));
                }
                for (var i = 0; i < WaterMotion.Cells * WaterMotion.Cells; i++)
                {
                    int at = i / WaterMotion.Cells * row + i % WaterMotion.Cells;
                    if (!(Moves(square[at]) || Moves(square[at + 1]) || Moves(square[at + row]) || Moves(square[at + row + 1]))) continue;
                    short p = (short)(points + at), q = (short)(p + 1), r = (short)(p + row), t = (short)(r + 1);
                    waterIndex[indices++] = p; waterIndex[indices++] = q; waterIndex[indices++] = r; waterIndex[indices++] = q; waterIndex[indices++] = t; waterIndex[indices++] = r;
                }
                points += square.Length;
            }
            Flush();
            bool Moves(in WaterPoint point) => point.Kind == kind && point.Strength > 0;
            void Flush()
            {
                if (indices > 0) foreach (var pass in waterEffect!.CurrentTechnique.Passes) { pass.Apply(); device!.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, waterPoints, 0, points, waterIndex, 0, indices / 3); }
                points = indices = 0;
            }
        }
    }
    private const int WaterRow = WaterMotion.Cells + 1;
    private readonly List<(int X, int Z, WaterPoint[] Points)> waterShown = []; private (float X, float Z, XColor Color)[] waterWaves = [];

    private Texture2D? fallTile;
    /// <summary>The water of waterfalls runs down: light streaks pulled over the baked fall. Only the falls on screen, close enough to be seen.</summary>
    private void DrawFalls(XMatrix camera, int width, int height)
    {
        if (ledges is not { Empty: false } walls || ledgeArt is null || camera.M22 < 4) return;
        var (left, top, right, bottom) = Seen(camera, width, height); int points = 0, indices = 0; const double size = 256 / LedgeKit.PixelsPerMetre; var run = (DateTime.UtcNow - playStarted).TotalSeconds * 5 / size % 1; double from = Math.Floor(left / size);
        foreach (var l in walls.In(left - 1, top - LedgeRaster.Below, right + 1, bottom + 1))
        {
            if (l.Biome != Waterfall.Biome || l.DownZ < .25 || Math.Abs(l.AX - l.BX) < .02 || points > 32000) continue;
            if (points + 4 > waterPoints.Length) Array.Resize(ref waterPoints, waterPoints.Length * 2); if (indices + 6 > waterIndex.Length) Array.Resize(ref waterIndex, waterIndex.Length * 2);
            var glow = new XColor(255, 255, 255, (int)(150 * Math.Min(1, (l.DownZ - .12) / .3)));
            for (var k = 0; k < 4; k++)
            {
                double x = k % 2 == 0 ? l.AX : l.BX, z = (k % 2 == 0 ? l.AZ : l.BZ) + (k < 2 ? .1 : l.Drop);
                waterPoints[points + k] = new(new((float)x, (float)z, 0), glow, new((float)(x / size - from), (float)((k < 2 ? 0 : l.Drop / size) - run)));
            }
            foreach (var k in new[] { 0, 1, 2, 1, 3, 2 }) waterIndex[indices++] = (short)(points + k); points += 4;
        }
        if (indices == 0) return;
        if (fallTile is null) { fallTile = new(device, 256, 256); fallTile.SetData(Waterfall.Streaks.Rgba); }
        waterEffect ??= new(device!) { TextureEnabled = true, VertexColorEnabled = true, LightingEnabled = false };
        waterEffect.World = camera; waterEffect.View = XMatrix.Identity; waterEffect.Projection = XMatrix.CreateOrthographicOffCenter(0, width, height, 0, 0, 1); waterEffect.Texture = fallTile;
        device!.BlendState = BlendState.NonPremultiplied; device.DepthStencilState = DepthStencilState.None; device.RasterizerState = RasterizerState.CullNone; device.SamplerStates[0] = SamplerState.LinearWrap;
        foreach (var pass in waterEffect.CurrentTechnique.Passes) { pass.Apply(); device.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, waterPoints, 0, points, waterIndex, 0, indices / 3); }
    }

    /// <summary>The map changed: the currents are worked out again, those of a drawn map on a worker the first time.</summary>
    private void PrepareWater()
    {
        if (waterAsked) return; waterAsked = true; var field = covers!; var list = drawList!; var map = groundMap?.Map; var walls = ledges;
        var bottom = list.Ground is { } id ? TerrainMaterials.Find(id) : null;
        _ = Task.Run(() =>
        {
            WaterMotion? made = null;
            try { made = new(field, list.TerrainStrokes, map?.Over(list.Width, list.Depth), map is null ? null : RiverMap.Of(map, list.Width, list.Depth), bottom, list.Width, list.Depth, walls); }
            finally { _ = Dispatcher.BeginInvoke(() => { waterAsked = false; waterFor = field; water = made; waterSquares.Clear(); }); }
        });
    }

    private Texture2D? WaterTile(string id, Dictionary<(string Material, double Detail), TerrainTile> textures)
    {
        if (waterTiles.TryGetValue(id, out var ready)) return ready;
        if (!textures.TryGetValue((id, 64), out var tile)) return null;
        var texture = new Texture2D(device, tile.Size, tile.Size, true, SurfaceFormat.Color); var pixels = tile.Rgba;
        for (int level = 0, size = tile.Size; level < texture.LevelCount; level++, size /= 2) { texture.SetData(level, null, pixels, 0, size * size * 4); if (size > 1) pixels = TerrainRaster.Half(pixels, size); }
        return waterTiles[id] = texture;
    }

    private void ClearWater()
    {
        foreach (var texture in waterTiles.Values) texture.Dispose(); waterTiles.Clear(); waterTilesOf = null; fallTile?.Dispose(); fallTile = null; waterEffect?.Dispose(); waterEffect = null; waterSquares.Clear(); water = null; waterFor = null;
    }

    // ---------- Trees in the wind ----------

    private TreesOfProject swaying = new(null, []);
    private sealed record TreesOfProject(object? Of, Dictionary<string, CoverBase> Trees);
    private (double Lean, double X, double Z)? bending; // the tree DrawSprites draws next: its lean and the point of the trunk it turns around
    /// <summary>How the wind holds a placed tree now. Its roots are seen, so they stay: only what is above them leans.</summary>
    private (double Lean, double X, double Z)? InWind(TheEnd.Contracts.Foundation.DrawSprite sprite, TheEnd.Contracts.Foundation.ProjectDocument project, double time, double rain)
    {
        if (!ReferenceEquals(swaying.Of, project))
        {
            var prefabs = project.Prefabs.ToDictionary(p => p.Id, StringComparer.Ordinal);
            swaying = new(project, project.Placements.Select(p => (p.Id, Library: NightLights.LibraryId(project, p, TheEnd.Runtime.Foundation.ProjectPresentation.ResolveComponents(p, p.PrefabId is { } id ? prefabs.GetValueOrDefault(id) : null)))).Where(p => WindLaw.Bends(p.Library)).DistinctBy(p => p.Id).ToDictionary(p => p.Id, p => CoverRoots.Of(p.Library!, "trees"), StringComparer.Ordinal));
        }
        if (sprite.Rotation != 0 || !swaying.Trees.TryGetValue(sprite.Id, out var foot) || WindLaw.Lean(sprite.X, sprite.Z, time, rain) is var lean && lean == 0) return null;
        return (lean, sprite.X + ((sprite.FlipX == true ? 1 - foot.X : foot.X) - .5) * sprite.Width, sprite.Z + (foot.Ground - .12 - .5) * sprite.Height);
    }
    /// <summary>The same picture in two pieces: the crown and trunk turned around the top of the roots, then the roots as they are, a little over the joint.</summary>
    private void DrawBent(Texture2D texture, XPoint corner, Microsoft.Xna.Framework.Rectangle source, XPoint scale, XColor tint, SpriteEffects flip, in (double Lean, double X, double Z) bend)
    {
        var cut = Math.Clamp((int)Math.Round((bend.Z - corner.Y) / scale.Y), 1, source.Height - 1); var foot = new XPoint((float)((bend.X - corner.X) / scale.X), cut); var lower = Math.Max(0, cut - 2);
        batch!.Draw(texture, corner + foot * scale, new(source.X, source.Y, source.Width, cut), tint, (float)bend.Lean, foot, scale, flip, 0);
        batch.Draw(texture, corner + new XPoint(0, lower * scale.Y), new(source.X, source.Y + lower, source.Width, source.Height - lower), tint, 0, XPoint.Zero, scale, flip, 0);
    }
}
