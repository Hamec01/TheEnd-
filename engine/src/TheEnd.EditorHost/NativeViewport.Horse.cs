using System.IO;
using System.Text.Json;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;

namespace TheEnd.EditorHost;

/// <summary>
/// The hero's horse: its painted strips, the rider in the saddle that goes with every step of it, and what is said over it. The strips are large,
/// so they are read one to a frame, only those that are needed.
/// </summary>
public sealed partial class NativeViewport
{
    private sealed record HorseStrip(string File, int Width, int Height, int Frames, double Fps, bool Loops, XPoint Pivot, float PerMetre, (XPoint Saddle, XPoint Bit, float Tilt, float Size)[] Marks);
    private Dictionary<string, HorseStrip>? horseStrips; private readonly Queue<string> horsesToRead = []; private readonly HashSet<string> horsesAsked = [];
    /// <summary>The movements an animal of the paddock needs.</summary>
    private static readonly string[] Pastured = ["idle", "walk", "run", "eat", "sleep", "hurt", "death"];
    /// <summary>Where the rider's feet are from the saddle's mark, and one round of each gait, metres.</summary>
    private static readonly XPoint SeatFit = new(18, 14);
    /// <summary>The bags and the bedroll as one picture, and the pixel of it that lies on the saddle's mark.</summary>
    private static readonly XPoint BagsFit = new(91, 34);
    private const double WalkRound = 1.9, TrotRound = 2.9, GallopRound = 5.2, GrazesAfter = 5;
    /// <summary>The horse as last drawn: where its feet are and where the rider sits, for the ring, the reins and the clicks.</summary>
    private (XPoint Feet, XPoint Seat, XPoint Bit, bool Left, float Lean)? mounted;

    private Dictionary<string, HorseStrip> HorseStrips()
    {
        if (horseStrips is not null) return horseStrips; horseStrips = new(StringComparer.Ordinal);
        try
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "asset-packs", Stables.Pack); using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "manifest.json")));
            using var found = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "saddles.json"))); // Where the saddle really is: x, y, tilt, size.
            foreach (var a in manifest.RootElement.GetProperty("animations").EnumerateArray())
            {
                XPoint At(JsonElement of, string name) => of.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Array ? new(p[0].GetSingle(), p[1].GetSingle()) : new(248, 112);
                var id = a.GetProperty("id").GetString()!; var saddles = found.RootElement.TryGetProperty(id, out var known) ? known : default;
                var marks = a.TryGetProperty("registration", out var frames) && frames.ValueKind == JsonValueKind.Array ? frames.EnumerateArray().Select((f, i) => saddles.ValueKind == JsonValueKind.Array && i < saddles.GetArrayLength() && saddles[i] is var s
                    ? (new XPoint(s[0].GetSingle(), s[1].GetSingle()), At(f, "bit"), (float)(s[2].GetDouble() * Math.PI / 180), s[3].GetSingle()) : (At(f, "saddle"), At(f, "bit"), 0f, 1f)).ToArray() : [];
                horseStrips[id] = new(Path.Combine(folder, Path.GetFileName(a.GetProperty("directions").GetProperty("right").GetString()!)), a.GetProperty("frameWidth").GetInt32(), a.GetProperty("frameHeight").GetInt32(), a.GetProperty("frames").GetInt32(),
                    a.GetProperty("fps").GetDouble(), a.GetProperty("loop").GetBoolean(), new(a.GetProperty("pivot")[0].GetSingle(), a.GetProperty("pivot")[1].GetSingle()), a.GetProperty("pixelsPerMetre").GetSingle(), marks);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { } // Without its strips the horse is a brown spot.
        return horseStrips;
    }
    private void AskHorse(string look, params string[] actions) { foreach (var action in actions) if (look + "_" + action is var id && horsesAsked.Add(id) && HorseStrips().ContainsKey(id)) horsesToRead.Enqueue(id); }
    /// <summary>One strip a frame: a paddock comes into sight without a halt.</summary>
    private void ReadNextHorse()
    {
        if (!horsesToRead.TryDequeue(out var id) || HorseStrips().GetValueOrDefault(id) is not { } strip) return;
        try
        {
            using var file = File.OpenRead(strip.File); var picture = Texture2D.FromStream(device, file); var seen = new XColor[picture.Width * picture.Height]; picture.GetData(seen); var row = picture.Width;
            beastSheets[id] = new(picture, strip.Width, strip.Height, strip.Frames, strip.Fps, strip.Loops, strip.Pivot, 1 / strip.PerMetre, BeastShape.Read((x, y) => seen[y * row + x].A > 128, strip.Width, strip.Height, strip.Frames));
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException) { }
    }
    private void ClearHorses() { horsesToRead.Clear(); horsesAsked.Clear(); mounted = null; }
    /// <summary>What the horse of this world is drawn with, asked for before it is seen.</summary>
    private void PrepareHorse(GameWorldState world)
    {
        ReadNextHorse(); if (world.Horse is not { } horse) { mounted = null; return; }
        AskHorse(Stables.LookOf(horse.BreedId, horse.Gear), "idle", "run", "walk", "trot", "eat", "jump"); if (!horse.Mounted) mounted = null;
    }

    /// <summary>The horse on its feet; under the hero it also says where the saddle is. Lift: how high it is over the ground in a leap.</summary>
    private void DrawHorse(HorseState horse, double x, double z, bool under, ActorState hero)
    {
        var look = Stables.LookOf(horse.BreedId, horse.Gear); var feet = new XPoint((float)x, (float)z);
        if (!gaits.TryGetValue("horse", out var gait)) gaits["horse"] = gait = new() { X = x, Z = z, At = feelNow, Left = horse.FacingX < 0, Since = feelNow };
        var passed = feelNow - gait.At;
        if (passed > 0)
        {
            double dx = x - gait.X, dz = z - gait.Z, went = Math.Sqrt(dx * dx + dz * dz); if (went > 3) went = dx = 0;
            gait.Speed += (went / passed - gait.Speed) * Math.Min(1, passed * 10); gait.Way += went;
            var side = horse.Moving == true && Math.Abs(dx) > went * .2 ? dx : under && horse.Moving != true ? hero.Action is "windup" or "active" or "recovery" or "guard" ? hero.AttackFacingX ?? hero.FacingX : hero.FacingX : 0;
            if (Math.Abs(side) > (horse.Moving == true ? 1e-4 : .15)) gait.Left = side < 0; (gait.X, gait.Z, gait.At) = (x, z, feelNow);
        }
        bool Has(string name) => beastSheets.ContainsKey(look + "_" + name);
        var hop = under && playWorld?.Hop is not null ? BendOf(hero)?.Height * 1.5f ?? 0 : 0; var leaps = hop > 0; double part = playWorld?.Hop is { } jump ? Math.Clamp(jump.Time / GameWorld.HopSeconds, 0, .999) : 0;
        var clip = leaps && (Has("jump") || Has("run")) ? Has("jump") ? "jump" : "run" : horse.Moving != true || gait.Speed < .2 ? !under && Has("eat") && feelNow - gait.Since > GrazesAfter && gait.Clip is "idle" or "eat" && !under && horse.Moving != true ? "eat" : "idle" : gait.Speed < 3.4 ? "walk" : gait.Speed < 8.4 && Has("trot") ? "trot" : "run";
        if (!Has(clip)) clip = Has("run") && clip is "trot" or "walk" ? "run" : "idle"; if (gait.Clip != clip) { gait.Clip = clip; gait.Since = feelNow; }
        if (!beastSheets.TryGetValue(look + "_" + clip, out var sheet)) { if (under) mounted = (feet, feet - new XPoint(0, 1.6f), feet, gait.Left, 0); return; }
        var frame = clip switch { "jump" => (int)(part * sheet.Frames), _ when leaps => 3 + (int)(part * 3), "walk" => (int)(gait.Way / WalkRound * sheet.Frames), "trot" => (int)(gait.Way / TrotRound * sheet.Frames), "run" => (int)(gait.Way / GallopRound * sheet.Frames), _ => (int)((feelNow - gait.Since) * sheet.Fps) };
        frame = sheet.Loops ? frame % sheet.Frames : Math.Clamp(frame, 0, sheet.Frames - 1); var at = feet - new XPoint(0, hop); var turn = gait.Left ? -1 : 1;
        if (hop > 0) batch!.Draw(circle!, feet, null, Faint(XColor.Black, .3f), 0, new XPoint(CircleSize / 2f), new XPoint(2.1f, .5f) / CircleSize, SpriteEffects.None, 0);
        batch!.Draw(sheet.Texture, at, new XRectangle(frame * sheet.Width, 0, sheet.Width, sheet.Height), XColor.White, 0, gait.Left ? new XPoint(sheet.Width - sheet.Pivot.X, sheet.Pivot.Y) : sheet.Pivot, sheet.Metres, gait.Left ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
        var marks = HorseStrips()[look + "_" + clip].Marks; var (saddle, bit, tilt, size) = frame < marks.Length ? marks[frame] : (new XPoint(248, 112), new XPoint(400, 80), 0, 1);
        XPoint On(XPoint pixel) => at + new XPoint((pixel.X - sheet.Pivot.X) * turn, pixel.Y - sheet.Pivot.Y) * sheet.Metres;
        if (Stables.HasBags(horse.Gear) && HorseBags() is { } bags) batch!.Draw(bags, On(saddle), null, XColor.White, tilt * turn, gait.Left ? new XPoint(bags.Width - BagsFit.X, BagsFit.Y) : BagsFit, sheet.Metres * size, gait.Left ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
        if (!under) return;
        // The rider rises and leans with the gait, a little after the horse.
        var cycle = (frame + .5) / sheet.Frames * Math.Tau; var (lean, lift) = leaps ? (12 * Math.Sin(part * Math.PI), 4 * Math.Sin(part * Math.PI)) : clip switch { "walk" => (2 * Math.Sin(cycle - .45), .6 * (1 - Math.Cos(cycle))), "trot" => (4 + 3 * Math.Sin(cycle - .6), 2.5 * (1 - Math.Cos(cycle - .25))), "run" => (11 + 6 * Math.Sin(cycle - .6), 2 + 2 * (1 - Math.Cos(cycle - .2))), _ => (0.0, 0.0) };
        mounted = (feet, On(saddle + SeatFit) - new XPoint(0, (float)lift * sheet.Metres), On(bit), gait.Left, (float)(lean * Math.PI / 180) * turn);
    }
    private Texture2D? horseBags; private bool bagsAsked;
    private Texture2D? HorseBags()
    {
        if (bagsAsked) return horseBags; bagsAsked = true;
        try { using var file = File.OpenRead(Stables.BagsFile); horseBags = Texture2D.FromStream(device, file); } catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException) { }
        return horseBags;
    }
    /// <summary>The hero as they sit: at the saddle, legs still. The rest of the drawing takes this place for the feet.</summary>
    private ActorState InSaddle(ActorState hero) => mounted is { } seat ? hero with { X = seat.Seat.X, Z = seat.Seat.Y, Moving = false } : hero;
    private float SaddleLean(ActorState actor) => mounted is { } seat && actor.Id == playWorld?.PlayerId ? seat.Lean : 0;
    private void DrawReins()
    {
        if (mounted is not { } seat) return; var hand = seat.Seat + new XPoint(seat.Left ? -.42f : .42f, -.62f); var sag = (hand + seat.Bit) / 2 + new XPoint(0, .16f); var from = seat.Bit;
        for (var i = 1; i <= 6; i++) { var t = i / 6f; var to = seat.Bit * ((1 - t) * (1 - t)) + sag * (2 * t * (1 - t)) + hand * (t * t); DrawLine(from, to, .045f, new XColor(52, 32, 20)); from = to; }
    }
    /// <summary>Whether this point of the world is on the horse that stands by itself.</summary>
    private static bool OnHorse(GameWorldState world, XPoint at) => world.Horse is { Mounted: false } horse && Math.Abs(at.X - horse.X) < 1.15 && at.Y < horse.Z + .15 && at.Y > horse.Z - 2.1;
    /// <summary>The name over the horse, and what the buttons do with it.</summary>
    private void DrawHorseWords(GameWorldState world, Matrix camera)
    {
        if (world.Horse is not { Mounted: false } horse || world.ActiveDialogue is not null) return; var hero = world.Actors[0]; var under = OnHorse(world, ScreenToWorld(mouse, camera));
        if (!under && Math.Abs(horse.X - hero.X) + Math.Abs(horse.Z - hero.Z) > 5) return;
        var over = XPoint.Transform(new XPoint((float)horse.X, (float)horse.Z - 2.55f), camera); batch!.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
        Words(horse.Name, 15, over, new(246, 222, 160)); if (under) Words("правая кнопка — в седло, левая — сумки", 12, over + new XPoint(0, 17), XColor.White); batch.End();
    }
}
