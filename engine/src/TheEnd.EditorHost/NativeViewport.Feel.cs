using System.IO;
using System.Text.Json;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;

namespace TheEnd.EditorHost;

/// <summary>Draws the answer to a blow: the path of the blade, sparks, drops. What and when is decided by <see cref="CombatFeel"/>.</summary>
public sealed partial class NativeViewport
{
    private CombatFeel? feelOf;
    private CombatFeel feel => feelOf ??= new() { DrawnLeft = DrawnLeft };
    private double feelNow;

    /// <summary>
    /// The path of the blade, a ribbon behind it: brightest at the edge, fading back, thicker towards the tip. It follows the game's own
    /// blade exactly and stays a moment after the swing ends.
    /// </summary>
    private void DrawBladeTrail(ActorState actor, AttackDefinition attack, double fx, double fz, double progress, XPoint lift)
    {
        const double Lingers = .11; const int Bands = 5;
        // A whirl leaves more than half a ring behind it, not all of its turns.
        var arc = Math.Abs((attack.ArcTo ?? 0) - (attack.ArcFrom ?? 0)); double Tail = arc > 300 ? 220 / arc : .6; var Parts = arc > 300 ? 30 : 14;
        var left = actor.Action == "active" ? 1 : actor.Action == "recovery" ? 1 - actor.ActionTime / Lingers : 0;
        if (left <= 0) return;
        double from = Math.Max(0, progress - Tail); if (progress - from < 1e-3) return;
        Span<XPoint> before = stackalloc XPoint[Bands]; Span<XPoint> next = stackalloc XPoint[Bands];
        for (var i = 0; i <= Parts; i++)
        {
            var blade = MeleeTrace.At(actor.X, actor.Z, fx, fz, attack, from + (progress - from) * i / Parts);
            XPoint a = new((float)blade.Ax, (float)blade.Az), b = new((float)blade.Bx, (float)blade.Bz);
            var wide = (b - a).Length() * .6f / Bands;
            for (var band = 0; band < Bands; band++)
            {
                next[band] = XPoint.Lerp(a, b, .4f + .6f * (band + .5f) / Bands) + lift;
                if (i > 0) DrawLine(before[band], next[band], wide, Faint(new XColor(240, 247, 255), (float)(left * .7 * i / Parts * (band + 1) / Bands)));
            }
            next.CopyTo(before);
        }
    }

    private sealed record FxSheet(Texture2D Texture, int Width, int Height, int Frames, double Fps, XPoint Pivot, float Metres, bool Loops);
    private Dictionary<string, FxSheet>? fxSheets;
    /// <summary>The drawn sheets of the fight, read once when a game opens and not at the first blow. Cells and pivots come from the pack's own manifest.</summary>
    private void PrepareFeel()
    {
        if (fxSheets is not null) return;
        fxSheets = []; ReadSheets("combat-fx-v1"); ReadSheets("combat-wounds-v1"); ReadSheets("skill-fx-v1");
    }
    private void ReadSheets(string pack)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "asset-packs", pack); if (!Directory.Exists(folder)) return;
        try
        {
            using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "manifest.json")));
            var metres = 1f / manifest.RootElement.GetProperty("pixelsPerMetre").GetSingle();
            foreach (var a in manifest.RootElement.GetProperty("assets").EnumerateArray())
            {
                var id = a.GetProperty("id").GetString()!; if (pack != "skill-fx-v1" && !FxUsed.Contains(id) && !WoundSheets.ContainsValue(id)) continue;
                using var file = File.OpenRead(Path.Combine(folder, Path.GetFileName(a.GetProperty("file").GetString()!)));
                fxSheets![id] = new(Texture2D.FromStream(device, file), a.GetProperty("cellWidth").GetInt32(), a.GetProperty("cellHeight").GetInt32(), a.GetProperty("frames").GetInt32(),
                    a.GetProperty("fps").GetDouble(), new(a.GetProperty("pivot")[0].GetSingle(), a.GetProperty("pivot")[1].GetSingle()), metres, a.GetProperty("playback").GetString() == "loop");
            }
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException or JsonException or KeyNotFoundException) { } // Without a picture that part of the fight is not drawn.
    }
    /// <summary>Sheets kept in video memory: those the fight shows today.</summary>
    private static readonly HashSet<string> FxUsed = ["parry_sparks", "block_sparks", "hit_flash", "blood_spray", "blood_drops", "blood_ground", "stun_stars", "step_dust", "charge_glint", "heavy_impact", "guard_break"];
    private void ClearFeel() { foreach (var sheet in fxSheets?.Values ?? Enumerable.Empty<FxSheet>()) sheet.Texture.Dispose(); fxSheets = null; edgeShade?.Dispose(); edgeShade = null; ClearBeasts(); ClearWalls(); ClearRemains(); ClearBones(); ClearFields(); }

    /// <summary>One moment of a sheet standing by its pivot. The last frames thin out, so an effect goes and does not blink off.</summary>
    private void DrawFx(string id, double age, XPoint at, float angle, float size = 1, double hold = 0)
    {
        if (fxSheets?.GetValueOrDefault(id) is not { } sheet) return;
        // The first frame is the brightest and shows at once; it may stay a little so the eye catches it.
        size *= 1 + (float)Math.Min(age, .3) * (hold > 0 ? 1.2f : 0); age = Math.Max(0, age - hold);
        var frame = (int)(age * sheet.Fps); if (sheet.Loops) frame %= sheet.Frames; else if (frame >= sheet.Frames) return;
        var shown = sheet.Loops ? 1 : (float)Math.Clamp(1.5 - age * sheet.Fps / sheet.Frames * 1.5, 0, 1);
        batch!.Draw(sheet.Texture, at, new XRectangle(frame * sheet.Width, 0, sheet.Width, sheet.Height), Faint(XColor.White, shown), angle, sheet.Pivot, sheet.Metres * size, SpriteEffects.None, 0);
    }
    /// <summary>One of the still variants of a sheet, by its middle, as wide as asked, metres.</summary>
    private void DrawFxStill(string id, int look, XPoint at, float width, float shown)
    {
        if (fxSheets?.GetValueOrDefault(id) is not { } sheet) return;
        batch!.Draw(sheet.Texture, at, new XRectangle(look % sheet.Frames * sheet.Width, 0, sheet.Width, sheet.Height), Faint(XColor.White, shown), 0, new XPoint(sheet.Width / 2f, sheet.Height / 2f), width / sheet.Width, SpriteEffects.None, 0);
    }

    /// <summary>What lies on the ground, under everyone's feet: landed drops and kicked-up dust.</summary>
    private void DrawSpots()
    {
        foreach (var spot in feel.Spots(feelNow)) DrawFxStill("blood_ground", spot.Look, new((float)spot.X, (float)spot.Z), (float)spot.Size * 6, (float)spot.Fade * .8f);
        foreach (var mark in feel.Marks(feelNow)) if (mark.Kind == "dust") DrawFx("step_dust", mark.Age, new((float)mark.X, (float)mark.Z + .08f), 0, .8f);
    }

    /// <summary>Flying drops and flashes over the figures.</summary>
    private void DrawFeel()
    {
        foreach (var drop in feel.Drops(feelNow)) DrawFxStill("blood_drops", drop.Look, new((float)drop.X, (float)(drop.Z - drop.Height)), (float)drop.Size * 3, 1);
        foreach (var mark in feel.Marks(feelNow))
        {
            var at = new XPoint((float)mark.X, (float)mark.Z - HandHeight); var along = MathF.Atan2((float)mark.DirZ, (float)mark.DirX);
            switch (mark.Kind)
            {
                case "parry": DrawFx("parry_sparks", mark.Age, at, 0, 1.1f, .09); break;
                // A block throws its sparks back at the striker, a wound opens along the blow.
                case "block": DrawFx("block_sparks", mark.Age, at, along + MathF.PI, 1.35f, .07); break;
                case "break": DrawFx("guard_break", mark.Age, at, 0, 1.1f, .08); break;
                case "heavy": DrawFx("blood_spray", mark.Age, at, along, 1.1f); DrawFx("heavy_impact", mark.Age, at, 0, .75f, .06); break;
                case "punch": DrawFx("hit_flash", mark.Age, at, along, .85f); break;
                case "hit": DrawFx("blood_spray", mark.Age, at, along, .9f); DrawFx("hit_flash", mark.Age, at, along, .75f, .03); break;
            }
        }
    }

    /// <summary>Words over the fighters: they rise and fade. Drawn on the screen, so the letters stay sharp at any distance.</summary>
    private void DrawCalls(Microsoft.Xna.Framework.Matrix camera, GameWorldState world)
    {
        if (!feel.Calls(feelNow).Any() && !feel.Numbers(feelNow).Any()) return;
        batch!.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
        foreach (var call in feel.Calls(feelNow))
        {
            var over = world.Actors.Find(a => a.Id == call.TargetId);
            var at = XPoint.Transform(new XPoint((float)(over?.X ?? call.X), (float)((over?.Z ?? call.Z) - 2.5 - call.Age * .45)), camera); var shown = (byte)(255 * Math.Clamp((CombatFeel.CallSeconds - call.Age) / .4, 0, 1));
            Words("В голову!", 20, at, call.OnHero ? new XColor((byte)255, (byte)105, (byte)90, shown) : new XColor((byte)255, (byte)214, (byte)92, shown));
        }
        // What each blow took: it springs up beside the body and goes; gold for a heavy one, red on the hero, pale through a guard.
        foreach (var n in feel.Numbers(feelNow))
        {
            var over = world.Actors.Find(a => a.Id == n.TargetId); var aside = (n.Seed % 3 - 1) * .5; var up = 1 - Math.Pow(1 - n.Age / CombatFeel.NumberSeconds, 3);
            var at = XPoint.Transform(new XPoint((float)((over?.X ?? n.X) + aside * (.6 + up * .5)), (float)((over?.Z ?? n.Z) - 1.7 - up * .9)), camera); var shown = (byte)(255 * Math.Clamp((CombatFeel.NumberSeconds - n.Age) / .3, 0, 1));
            var colour = n.Kind == "block" ? new XColor((byte)190, (byte)200, (byte)215, shown) : n.OnHero ? new XColor((byte)255, (byte)95, (byte)80, shown) : n.Kind == "heavy" ? new XColor((byte)255, (byte)206, (byte)74, shown) : new XColor((byte)255, (byte)255, (byte)255, shown);
            Words((n.OnHero ? "−" : "") + Math.Max(1, Math.Round(n.Amount)), n.Kind == "heavy" ? 28 : n.Kind == "block" ? 16 : 21, at, colour);
        }
        batch.End();
    }

    /// <summary>A colour seen through by this much: only its opacity goes down, it does not darken.</summary>
    private static XColor Faint(XColor colour, float shown) => new(colour.R, colour.G, colour.B, (byte)Math.Clamp(shown * 255, 0, 255));
    /// <summary>The flush of a fresh wound.</summary>
    private static XColor Hurt(XColor tint, CombatFeel.Pose pose) => pose.Hurt <= 0 ? tint : XColor.Lerp(tint, new XColor(255, 110, 95), (float)pose.Hurt * .7f);
    private static XPoint Turn(XPoint point, float angle)
    {
        if (angle == 0) return point;
        var (sin, cos) = MathF.SinCos(angle);
        return new(point.X * cos - point.Y * sin, point.X * sin + point.Y * cos);
    }
}
