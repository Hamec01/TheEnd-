using System.IO;
using System.Text.Json;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;

namespace TheEnd.EditorHost;

/// <summary>Animals: painted sheets of the packs, turned to the left by a mirror. What they do comes from the rules; here it is only shown.</summary>
public sealed partial class NativeViewport
{
    private sealed record BeastSheet(Texture2D Texture, int Width, int Height, int Frames, double Fps, bool Loops, XPoint Pivot, float Metres, BeastShape Shape);
    private sealed class BeastGait { public double X, Z, At, Speed, Way; public bool Left; public string Clip = ""; public double Since, Hp = -1, HurtAt = -9; }
    private readonly Dictionary<string, BeastSheet> beastSheets = []; private readonly HashSet<string> beastsRead = [];
    private readonly Dictionary<string, BeastGait> gaits = [];
    private const double WalksBelow = 2.2;

    /// <summary>The sheets of the animals of this world, read once before the first of them is seen.</summary>
    private void PrepareBeasts(ProjectDocument project)
    {
        foreach (var beast in project.Characters.Select(c => Beasts.BeastOf(c.MotionSet)).OfType<string>()) if (beastsRead.Add(beast)) ReadBeast(beast);
    }
    private void ReadBeast(string beast)
    {
        if (Beasts.PackOf(beast) == Stables.Pack) { AskHorse(beast, Pastured); return; }
        try
        {
            XColor[] pixels = []; var folder = Path.Combine(AppContext.BaseDirectory, "asset-packs", Beasts.PackOf(beast));
            using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "manifest.json")));
            foreach (var a in manifest.RootElement.GetProperty("animations").EnumerateArray())
            {
                var id = a.GetProperty("id").GetString()!; if (!id.StartsWith(beast + "_", StringComparison.Ordinal) || id == "monitor_grey_sleep") continue; // That one is cut in two; it rests as it stands.
                using var file = File.OpenRead(Path.Combine(folder, Path.GetFileName(a.GetProperty("directions").GetProperty("right").GetString()!)));
                var picture = Texture2D.FromStream(device, file); int wide = a.GetProperty("frameWidth").GetInt32(), high = a.GetProperty("frameHeight").GetInt32(), frames = a.GetProperty("frames").GetInt32();
                if (pixels.Length < picture.Width * picture.Height) pixels = new XColor[picture.Width * picture.Height]; picture.GetData(pixels, 0, picture.Width * picture.Height); var row = picture.Width; var seen = pixels; if (id.EndsWith("_sleep", StringComparison.Ordinal) && Beasts.PackOf(beast) == Beasts.DesertPack) OneSleeper(picture, seen);
                beastSheets[id] = new(picture, wide, high, frames, a.GetProperty("fps").GetDouble(),
                    a.GetProperty("loop").GetBoolean(), new(a.GetProperty("pivot")[0].GetSingle(), a.GetProperty("pivot")[1].GetSingle()), Beasts.SizeOf(beast, a.GetProperty("action").GetString()!) / a.GetProperty("pixelsPerMetre").GetSingle(), BeastShape.Read((x, y) => seen[y * row + x].A > 128, wide, high, frames));
            }
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException or JsonException or KeyNotFoundException) { } // Without its picture a beast is a token, as anyone else is.
    }
    private void ClearBeasts() { foreach (var sheet in beastSheets.Values) sheet.Texture.Dispose(); beastSheets.Clear(); beastsRead.Clear(); gaits.Clear(); ClearHorses(); }

    private static float BeastSize(ActorState actor) => (float)Beasts.SizeOf(actor.Growth ?? 1, actor.Leader == true);
    private bool DrawBeast(string beast, ActorState actor, CharacterDefinition character, ProjectDocument project, XPoint position)
    {
        if (!beastSheets.ContainsKey(beast + "_idle")) return horsesAsked.Contains(beast + "_idle"); // Its strips are being read.
        if (!gaits.TryGetValue(actor.Id, out var gait)) gaits[actor.Id] = gait = new() { X = actor.X, Z = actor.Z, At = feelNow, Left = actor.FacingX < 0, Since = feelNow };
        if (actor.Hp < gait.Hp - .5 - (actor.BleedDamage ?? 0)) gait.HurtAt = feelNow; gait.Hp = actor.Hp;
        var passed = feelNow - gait.At;
        if (passed > 0)
        {
            double dx = actor.X - gait.X, dz = actor.Z - gait.Z, went = Math.Sqrt(dx * dx + dz * dz); if (went > 3) went = dx = 0; // Put somewhere else.
            gait.Speed += (went / passed - gait.Speed) * Math.Min(1, passed * 10); gait.Way += went;
            // A runner looks where it runs, though its eyes are on the enemy; one that stands turns to him.
            var look = actor.Moving && Math.Abs(dx) > went * .2 ? dx : actor.Moving ? 0 : actor.Action is "windup" or "active" or "recovery" ? actor.AttackFacingX ?? actor.FacingX : actor.FacingX;
            if (Math.Abs(look) > 1e-4 && (actor.Moving || Math.Abs(look) > .15)) gait.Left = look < 0;
            (gait.X, gait.Z, gait.At) = (actor.X, actor.Z, feelNow);
        }
        bool Has(string name) => beastSheets.ContainsKey(beast + "_" + name);
        var blow = playWorld is { } fighting ? MeleeView.Current(project, fighting, actor) : null;
        var walks = Has("walk") && gait.Speed < WalksBelow;
        var life = Beasts.LifeOf(Beasts.KindOf(beast)); // One round of its gait carries so far: the paws keep to the ground.
        var size = BeastSize(actor); var hurt = Has("hurt") && actor.Action is "idle" or "stagger" && blow is null && feelNow - gait.HurtAt < .45;
        var clip = actor.Action == "dead" || actor.Down == true ? "death" : hurt ? "hurt" : blow is not null ? "attack" : actor.Moving && gait.Speed > .1 && (walks || Has("run")) ? walks ? "walk" : "run"
            : actor.Mood switch { GameWorld.Sleeps when Has("sleep") => "sleep", GameWorld.Howls when Has("howl") => "howl", GameWorld.Howls when Has("guard") => "guard", GameWorld.Snarls when Has("guard") => "guard", GameWorld.Eats when Has("eat") => "eat", GameWorld.Alert when Has("alert") => "alert", _ => Has("idle") ? "idle" : "howl:0" };
        if (gait.Clip != clip) { gait.Clip = clip; gait.Since = feelNow; if (clip == "death") gait.Since -= Math.Min(600, actor.ActionTime); }
        var still = clip.EndsWith(":0", StringComparison.Ordinal); if (!beastSheets.TryGetValue(beast + "_" + (still ? clip[..^2] : clip), out var sheet)) return false;
        int frame;
        if (still) frame = 0;
        else if (blow is not null)
        {
            // Crouches while it gathers, is in the air while the teeth can meet somebody, then lands and turns back to its feet.
            double Part(double ms) => Math.Clamp(actor.ActionTime * 1000 / Math.Max(1, ms), 0, .999);
            frame = actor.Action switch { "windup" => (int)(Part(blow.WindupMs) * 2), "active" => 2 + (int)(Part(blow.ActiveMs) * 3), _ => 5 + (int)(Part(blow.RecoveryMs) * 3) };
        }
        else if (clip is "run" or "walk") frame = (int)(gait.Way / ((walks ? life.WalkMetres : life.RunMetres) * (beast == "deer_doe" ? Beasts.ScaleOf(beast) : 1) * size) * sheet.Frames);
        else frame = (int)((feelNow - gait.Since) * sheet.Fps + (sheet.Loops ? Math.Abs(actor.HomeX * 7) % sheet.Frames : 0)); // Two asleep side by side do not breathe as one.
        frame = sheet.Loops ? frame % sheet.Frames : Math.Clamp(frame, 0, sheet.Frames - 1);
        var pose = feel.PoseOf(actor, feelNow); var tint = character.Tint is { Length: 7 } hex ? new XColor(Convert.ToInt32(hex[1..3], 16), Convert.ToInt32(hex[3..5], 16), Convert.ToInt32(hex[5..7], 16)) : XColor.White;
        if (actor.Action == "windup") tint = XColor.Lerp(tint, new XColor(255, 90, 90), .3f);
        tint = Rotten(tint, actor);
        batch!.Draw(sheet.Texture, position, new XRectangle(frame * sheet.Width, 0, sheet.Width, sheet.Height), Hurt(tint, pose), actor.Action == "dead" ? 0 : (float)pose.Lean * .5f,
            gait.Left ? new XPoint(sheet.Width - sheet.Pivot.X, sheet.Pivot.Y) : sheet.Pivot, sheet.Metres * size, gait.Left ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
        if (feel.Body.Any(actor.Id)) DrawBeastMarks(actor, sheet with { Metres = sheet.Metres * size }, frame, position, actor.Action == "dead" ? 0 : (float)pose.Lean * .5f, gait.Left, Rotten(XColor.White, actor));
        return true;
    }
    /// <summary>Blood, cuts and arrows on an animal: they keep to its side and its head in every movement, and lie on the body after its death.</summary>
    private void DrawBeastMarks(ActorState actor, BeastSheet sheet, int frame, XPoint feet, float lean, bool left, XColor tint)
    {
        XPoint On(bool head, double u, double v)
        {
            var (along, down) = BeastShape.PlaceOf(head, u, v); var (x, y) = sheet.Shape.At(frame, along, down);
            return feet + Turn(new XPoint(((float)x - sheet.Pivot.X) * (left ? -1 : 1), (float)y - sheet.Pivot.Y) * sheet.Metres, lean);
        }
        // The same size in every movement: the length of the body changes as it stretches.
        var size = (float)sheet.Shape.Length(0) * sheet.Metres * .14f;
        foreach (var head in new[] { false, true })
            foreach (var wound in feel.Body.Wounds(actor.Id, head))
                if (wound.Kind is not ("bruise" or "face-bruise")) DrawMark(wound, On(head, wound.U, wound.V), lean, head ? size * .5f : size, head, left, tint); // A bruise is under the fur.
        if (play is not { } attachment || RigFor(attachment) is not { } loaded) return;
        foreach (var arrow in feel.Body.Arrows(actor.Id, feelNow))
            DrawStuck(attachment, loaded, On(arrow.InHead, arrow.U, arrow.V), Turn(new XPoint((float)arrow.DirX * (left ? -1 : 1), (float)arrow.DirY), lean), tint, (float)arrow.Shown);
    }
}
