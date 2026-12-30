using System.IO;
using System.Text.Json;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;

namespace TheEnd.EditorHost;

/// <summary>
/// The painted movements of Lorik's skeleton. They come with their own list (frames, speed, the frames that strike), so new ones are only put in the
/// folder. Without them the skeleton is put together out of its parts (DrawSkeleton).
/// </summary>
public sealed partial class NativeViewport
{
    private sealed record BoneStrip(string File, int Width, int Height, int Frames, double Fps, bool Loops, XPoint Pivot, float Metres, (int From, int To)[] Strikes);
    private Dictionary<string, BoneStrip>? boneStrips; private readonly Dictionary<string, Texture2D> boneSheets = []; private readonly Queue<string> boneQueue = [];
    /// <summary>How long a leap back is seen, and of the time the bones lie: when they have fallen and when they begin to gather.</summary>
    private const double LeapSeen = .55, Fallen = .3, Gathers = .52;

    private Dictionary<string, BoneStrip> BoneStrips()
    {
        if (boneStrips is not null) return boneStrips; boneStrips = new(StringComparer.Ordinal); var folder = Path.Combine(AppContext.BaseDirectory, "asset-packs", "lorik-skeleton-v1");
        try
        {
            using var told = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "manifest.json")));
            foreach (var a in told.RootElement.GetProperty("animations").EnumerateArray())
            {
                var file = Path.Combine(folder, Path.GetFileName(a.GetProperty("files").GetProperty("right").GetProperty("file").GetString()!)); if (!File.Exists(file)) continue; var id = a.GetProperty("id").GetString()!;
                boneStrips[id] = new(file, a.GetProperty("frameWidth").GetInt32(), a.GetProperty("frameHeight").GetInt32(), a.GetProperty("frames").GetInt32(), a.GetProperty("fps").GetDouble(), a.GetProperty("loop").GetBoolean(),
                    new(a.GetProperty("pivot")[0].GetSingle(), a.GetProperty("pivot")[1].GetSingle()), 1 / a.GetProperty("pixelsPerMetre").GetSingle(), a.GetProperty("hitFrames").EnumerateArray().Select(h => (h[0].GetInt32(), h[1].GetInt32())).ToArray());
                if (!id.StartsWith("skeleton_arm_", StringComparison.Ordinal)) boneQueue.Enqueue(id); // The flying hands turn to where they strike: they are drawn from the part.
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException) { }
        return boneStrips;
    }
    private bool DrawBoneStrip(ActorState actor, XPoint foot)
    {
        var strips = BoneStrips(); if (strips.Count == 0) return false;
        if (boneQueue.TryDequeue(out var next)) try { using var file = File.OpenRead(strips[next].File); boneSheets[next] = Texture2D.FromStream(device, file); } catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException) { }
        if (!gaits.TryGetValue(actor.Id, out var gait)) gaits[actor.Id] = gait = new() { X = actor.X, Z = actor.Z, At = feelNow, Left = actor.FacingX < 0, Since = feelNow };
        var passed = feelNow - gait.At;
        if (passed > 0)
        {
            double dx = actor.X - gait.X, dz = actor.Z - gait.Z, went = Math.Sqrt(dx * dx + dz * dz); if (went > 3) went = 0;
            gait.Speed += (went / passed - gait.Speed) * Math.Min(1, passed * 12); (gait.X, gait.Z, gait.At) = (actor.X, actor.Z, feelNow);
        }
        var falls = (int)(actor.Falls ?? 0); var left = DrawnLeft(actor); var pose = feel.PoseOf(actor, feelNow); var tint = Hurt(XColor.White, pose); var body = foot + new XPoint((float)pose.Shiver, 0);
        // With an arm gone its own picture is taken where there is one.
        string Own(string name) => falls switch { 1 when boneSheets.ContainsKey(name + "_one_arm") => name + "_one_arm", >= 2 when boneSheets.ContainsKey(name + "_no_arms") => name + "_no_arms", _ => name };
        var stands = falls == 0 ? "skeleton_idle" : falls == 1 ? boneSheets.ContainsKey("skeleton_idle_one_arm") ? "skeleton_idle_one_arm" : "skeleton_gather_one_arm" : boneSheets.ContainsKey("skeleton_idle_no_arms") ? "skeleton_idle_no_arms" : "skeleton_gather_no_arms";
        string clip; double? share = null; int? at = null; var bob = 0f;
        void Stand() { clip = stands; if (stands.Contains("gather")) { at = int.MaxValue; bob = actor.Moving ? Math.Abs(MathF.Sin((float)feelNow * 10)) * .06f : MathF.Sin((float)feelNow * 2.2f) * .01f; } }
        clip = "skeleton_idle";
        if (actor.Scattered is { } lies)
        {
            if (lies < Gathers) { clip = falls >= 2 ? "skeleton_scatter_one_arm" : "skeleton_scatter"; share = Math.Min(.999, lies / Fallen); }
            else { clip = falls >= 2 ? "skeleton_gather_no_arms" : "skeleton_gather_one_arm"; share = (lies - Gathers) / (1 - Gathers); }
        }
        else if (actor.Action == "dead") { clip = "skeleton_last"; }
        else if (actor.Crawls == true) { clip = "skeleton_crawl"; if (!actor.Moving) at = 0; }
        else if (actor.Gesture == GameWorld.Mourns) clip = "skeleton_mourn";
        else if (actor.Action is "windup" or "active" or "recovery" && play?.Project is { } project && playWorld is { } fighting && MeleeView.Current(project, fighting, actor) is { } blow)
        {
            // The painted strike falls when the game's does.
            var (name, strike) = BoneBlows.StripOf(blow.Id); if (!strips.ContainsKey(name)) name = "skeleton_attack"; clip = name; var strip = strips[clip]; var hits = strip.Strikes; if (strike >= hits.Length) strike = 0;
            var (from, to) = hits.Length > 0 ? hits[strike] : (strip.Frames / 2, strip.Frames * 2 / 3); var start = strike > 0 ? hits[strike - 1].To + 1 : 0; var end = strike + 1 < hits.Length ? to + 1 : strip.Frames;
            double Part(double ms) => Math.Clamp(actor.ActionTime * 1000 / Math.Max(1, ms), 0, .999);
            at = actor.Action switch { "windup" => start + (int)((from - start) * Part(blow.WindupMs)), "active" => from + (int)((to - from) * Part(blow.ActiveMs)), _ => to + (int)((end - to) * Part(blow.RecoveryMs)) };
        }
        else if (gait.Clip == Own("skeleton_dodge_back") && feelNow - gait.Since < LeapSeen) { clip = gait.Clip; share = (feelNow - gait.Since) / LeapSeen; }
        else if (actor.Action == "idle" && gait.Speed > 5.5 && falls < 2 && (falls == 0 || boneSheets.ContainsKey("skeleton_dodge_back_one_arm"))) { clip = Own("skeleton_dodge_back"); share = 0; }
        else if (actor.Action == "guard" && falls == 0) clip = "skeleton_guard";
        else if (falls >= 2 && (actor.Moving || actor.Cowers == true)) clip = "skeleton_flee";
        else if ((actor.Action == "stagger" || pose.Hurt > .25) && (falls == 0 || boneSheets.ContainsKey(Own("skeleton_hurt")) && Own("skeleton_hurt") != "skeleton_hurt")) clip = Own("skeleton_hurt");
        else if (actor.Moving && Own(gait.Speed > 3 ? "skeleton_run" : "skeleton_walk") is var goes && (falls == 0 || goes.EndsWith("_arm", StringComparison.Ordinal))) clip = goes;
        else Stand();
        if (gait.Clip != clip) { gait.Clip = clip; gait.Since = feelNow; }
        if (!boneSheets.TryGetValue(clip, out var sheet) && !boneSheets.TryGetValue(clip = stands, out sheet)) return false;
        var shown = strips[clip]; var frame = at ?? (share is { } part ? (int)(part * shown.Frames) : (int)((feelNow - gait.Since) * shown.Fps)); frame = shown.Loops && at is null && share is null ? frame % shown.Frames : Math.Clamp(frame, 0, shown.Frames - 1);
        BoneShadow(foot, actor.Scattered is null && actor.Crawls != true && actor.Action != "dead" ? .95f : 1.5f, 1);
        batch!.Draw(sheet, body - new XPoint(0, bob), new XRectangle(frame * shown.Width, 0, shown.Width, shown.Height), tint, 0, left ? new XPoint(shown.Width - shown.Pivot.X, shown.Pivot.Y) : shown.Pivot, shown.Metres, left ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
        return true;
    }
    private void ClearBoneStrips() { foreach (var sheet in boneSheets.Values) sheet.Dispose(); boneSheets.Clear(); boneQueue.Clear(); boneStrips = null; }
}
