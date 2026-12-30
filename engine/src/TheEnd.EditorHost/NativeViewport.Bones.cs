using System.IO;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;
using XRectangle = Microsoft.Xna.Framework.Rectangle;

namespace TheEnd.EditorHost;

/// <summary>
/// The skeleton that gathers itself again, out of its separate parts: it sits over a body, fights, flies to pieces, gathers, flees without its hands,
/// crawls and dies. Its hands in the air. And the light of healing.
/// </summary>
public sealed partial class NativeViewport
{
    private sealed record BonePart(Texture2D Picture, XPoint Pivot, float Metres);
    private sealed record HealSheet(Texture2D Picture, int Frames, int Cell, XPoint Pivot, float PerMetre);
    private Dictionary<string, BonePart>? boneParts; private Dictionary<string, HealSheet>? healSheets;
    /// <summary>Where the shoulders and the neck are over the foot, metres.</summary>
    private const float ShoulderUp = .66f, ShoulderOut = .2f, NeckUp = .8f;

    private BonePart? Bone(string name, string? instead = null)
    {
        if (boneParts is null)
        {
            boneParts = []; var folder = Path.Combine(AppContext.BaseDirectory, "asset-packs", "skeleton-v1");
            try
            {
                using var told = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "manifest.json")));
                foreach (var part in told.RootElement.GetProperty("parts").EnumerateObject())
                {
                    using var file = File.OpenRead(Path.Combine(folder, Path.GetFileName(part.Value.GetProperty("file").GetString()!))); var picture = Texture2D.FromStream(device, file); var pivot = part.Value.GetProperty("pivot");
                    boneParts[part.Name] = new(picture, new(pivot[0].GetSingle(), pivot[1].GetSingle()), part.Value.GetProperty("metres").GetSingle());
                }
            }
            catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException or JsonException or KeyNotFoundException) { }
        }
        return boneParts.GetValueOrDefault(name) ?? (instead is null ? null : boneParts.GetValueOrDefault(instead));
    }
    /// <summary>A part by its joint. Every part is painted looking right; an arm points right from its shoulder.</summary>
    private void DrawBone(BonePart? part, XPoint at, float turn, bool left, XColor tint, float size = 1)
    {
        if (part is null) return; var pivot = part.Pivot; if (left) pivot.X = part.Picture.Width - pivot.X;
        batch!.Draw(part.Picture, at, null, tint, left ? -turn : turn, pivot, part.Metres / part.Picture.Width * size, left ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
    }
    private void BoneShadow(XPoint at, float wide, float shown) => batch!.Draw(circle!, at, null, new XColor(0, 0, 0, (int)(70 * shown)), 0, new XPoint(CircleSize / 2f), new XPoint(wide / CircleSize, wide * .34f / CircleSize), SpriteEffects.None, 0);

    private bool DrawSkeleton(ActorState actor, XPoint foot)
    {
        if (DrawBoneStrip(actor, foot)) return true;
        if (Bone("ribs") is not { } ribs || Bone("skull") is not { } skull || Bone("arm") is not { } arm) return false;
        var left = DrawnLeft(actor); var side = left ? -1f : 1f; var now = (float)feelNow; var tint = Hurt(XColor.White, feel.PoseOf(actor, feelNow)); var falls = (int)(actor.Falls ?? 0);
        // The hand that flies is not on the body any more.
        bool Has(int hand) => falls <= hand; var seed = actor.Id.Aggregate(7, (a, c) => a * 31 + c & 0xffff);
        void Skull(string face, XPoint at, float turn) => DrawBone(Bone("skull_" + face, "skull"), at, turn, left, tint);
        void Arm(int hand, XPoint shoulder, float turn, string shape = "arm") { if (Has(hand)) DrawBone(Bone(shape, "arm"), shoulder, turn, left, hand == 0 ? tint : new XColor(tint.R * 200 / 255, tint.G * 200 / 255, tint.B * 205 / 255, tint.A), hand == 0 ? 1 : .94f); }

        if (actor.Scattered is { } share) { DrawPieces(actor, foot, (float)share, left, tint, seed, falls); return true; }
        if (actor.Action == "dead" || actor.Crawls == true)
        {
            // Flat on the ground, drawing itself on with what it has left; the hands lie where they fell.
            var dead = actor.Action == "dead"; var pull = dead || !actor.Moving ? 0 : MathF.Sin(now * 3.4f); var low = foot + new XPoint(side * pull * .05f, -.12f); BoneShadow(foot, 1.5f, 1);
            DrawBone(ribs, low + new XPoint(-side * .55f, .02f), 1.42f, left, tint); DrawBone(arm, low + new XPoint(side * .25f, .05f), .25f - pull * .16f, left, tint);
            Skull("sad", low + new XPoint(side * (.62f + pull * .06f), dead ? .1f : -.02f - Math.Abs(pull) * .05f), dead ? .5f : .18f); DrawBone(arm, low + new XPoint(side * .3f, .14f), -.08f + pull * .2f, left, tint); return true;
        }
        if (actor.Gesture == GameWorld.Mourns)
        {
            // It rocks a little over the one it does not leave.
            var rock = MathF.Sin(now * 1.1f + seed); BoneShadow(foot, 1.1f, 1); var waist = foot + new XPoint(0, .04f); var lean = .34f + rock * .03f; XPoint Up(float up, float to) => waist + new XPoint(side * (MathF.Sin(lean) * up + MathF.Cos(lean) * to), -(MathF.Cos(lean) * up) * .82f + MathF.Sin(lean) * to);
            Arm(1, Up(ShoulderUp, ShoulderOut), 1.05f); DrawBone(ribs, waist, lean, left, tint, .94f); Skull("sad", Up(NeckUp, .06f), .3f + rock * .035f); Arm(0, Up(ShoulderUp, -.1f), 1.2f + rock * .03f); return true;
        }
        var cowers = actor.Cowers == true; var stride = actor.Moving ? MathF.Sin(now * 11) : 0; var bob = actor.Moving ? Math.Abs(MathF.Sin(now * 11)) * .07f : MathF.Sin(now * 2.2f) * .018f; var shiver = cowers ? MathF.Sin(now * 46) * .02f : 0;
        var pose = feel.PoseOf(actor, feelNow); var bend = (float)pose.Lean * side + (actor.Moving ? falls >= 2 ? .22f : .1f : 0) + (cowers ? .3f : 0) + stride * .03f; var body = foot + new XPoint((float)pose.Shiver + shiver, -.05f - bob + (cowers ? .06f : 0));
        // The blow: the arm goes back over the skull, then comes down before the body.
        float strike = .95f + stride * .45f, other = 1.15f - stride * .45f; var reach = 0f;
        if (playCharacters.GetValueOrDefault(actor.CharacterId)?.Attack is { } blow && actor.Action is "windup" or "active" or "recovery" && playCharacters.GetValueOrDefault(actor.CharacterId)?.Attack is { } times)
        {
            float Of(double ms) => (float)Math.Clamp(actor.ActionTime / Math.Max(.001, ms / 1000), 0, 1);
            if (actor.Action == "windup") { var t = Ease(Of(times.WindupMs)); strike = (float)(.95 - 2.75 * t); bend -= (float)t * .16f; reach = -(float)t * .08f; }
            else if (actor.Action == "active") { var t = Of(times.ActiveMs); strike = -1.8f + 2.5f * t; bend += .22f * t; reach = .3f * t; }
            else { var t = (float)Ease(Of(times.RecoveryMs)); strike = .7f + .25f * t; bend += .22f * (1 - t); reach = .3f * (1 - t); }
        }
        body.X += side * reach; BoneShadow(foot, 1, 1); XPoint On(float up, float to) => body + new XPoint(side * (MathF.Sin(bend) * up + MathF.Cos(bend) * to), -MathF.Cos(bend) * up + MathF.Sin(bend) * to);
        Arm(1, On(ShoulderUp, ShoulderOut), other + bend); DrawBone(ribs, body, bend, left, tint);
        var face = cowers || falls >= 2 ? "sad" : (float)pose.Hurt > .05f ? "pain" : "angry"; Skull(face, On(NeckUp, cowers ? .12f : .02f), bend * .6f + MathF.Sin(now * 2.2f + 1) * .025f); Arm(0, On(ShoulderUp, -ShoulderOut * .5f), strike + bend);
        if (actor.Action is "windup" or "active" && Has(0)) DrawSpark(On(ShoulderUp, -ShoulderOut * .5f) + new XPoint(side * MathF.Cos(strike + bend), MathF.Sin(strike + bend)) * .6f, .5f, .5f);
        return true;
    }
    /// <summary>It flies to pieces, lies so and gathers: every bone knows its way out and back.</summary>
    private void DrawPieces(ActorState actor, XPoint foot, float share, bool left, XColor tint, int seed, int falls)
    {
        const float burst = .16f, gather = .68f; var side = left ? -1f : 1f; var random = new Random(seed + falls * 97);
        var pieces = new List<(BonePart? Part, XPoint Home, float Turn, float Size)> { (Bone("ribs"), new(0, -.05f), 0, 1), (Bone("arm"), new(-side * .1f, -ShoulderUp), .95f, 1), (Bone("arm"), new(side * ShoulderOut, -ShoulderUp), 1.15f, .94f) };
        for (var i = 0; i < 5; i++) pieces.Add((Bone("bone_" + (i + 1), "bone"), new(side * (random.NextSingle() - .5f) * .3f, -.2f - i * .12f), random.NextSingle() * 6, .6f + random.NextSingle() * .4f));
        pieces.Add((Bone("skull_pain", "skull"), new(0, -NeckUp), 0, 1)); BoneShadow(foot, 1.7f, .8f);
        foreach (var (part, home, turn, size) in pieces)
        {
            var angle = random.NextSingle() * MathF.Tau; var far = .45f + random.NextSingle() * .75f; var spin = (random.NextSingle() - .5f) * 9; var late = random.NextSingle() * .12f; var lie = new XPoint(MathF.Cos(angle) * far, MathF.Sin(angle) * far * .5f - .06f);
            XPoint at; float turned;
            if (share < burst) { var t = share / burst; at = XPoint.Lerp(home, lie, t) - new XPoint(0, MathF.Sin(t * MathF.PI) * (.55f + far * .4f)); turned = turn + spin * t; }
            else if (share < gather + late) { var shakes = share > gather - .14f ? MathF.Sin((float)feelNow * 60 + far * 9) * .018f : 0; at = lie + new XPoint(shakes, 0); turned = turn + spin; }
            else { var t = (float)Ease((share - gather - late) / (1 - gather - late)); at = XPoint.Lerp(lie, home, t) - new XPoint(0, MathF.Sin(t * MathF.PI) * .3f); turned = turn + spin * (1 - t); if (t < 1) DrawSpark(foot + at, .5f, .55f * MathF.Sin(t * MathF.PI)); }
            DrawBone(part, foot + at, turned, left, tint, size);
        }
    }
    /// <summary>The cold light of what holds the bones together.</summary>
    private void DrawSpark(XPoint at, float wide, float shown)
    {
        // Circles one in another: the picture of the lamps has no transparency of its own.
        for (var k = 6; k > 0; k--) batch!.Draw(circle!, at, null, new XColor(120, 236, 190, (int)(Math.Clamp(shown, 0, 1) * 26)), 0, new XPoint(CircleSize / 2f), wide * k / 6 / CircleSize, SpriteEffects.None, 0);
    }
    /// <summary>A hand in the air is drawn larger than on the body: it must be seen coming.</summary>
    private const float HandBig = 1.6f;
    private void DrawFlyingHands(GameWorldState world)
    {
        foreach (var hand in world.FlyingHands)
        {
            if (world.Actors.FirstOrDefault(a => a.Id == hand.OwnerId) is { Scattered: not null }) continue; // It lies among the other bones.
            var foot = new XPoint((float)hand.X, (float)hand.Z); var up = (float)hand.Up; var way = new XPoint((float)(hand.DirX ?? (hand.Side == 0 ? 1 : -1)), (float)(hand.DirZ ?? 0)); var left = way.X < 0; var now = (float)feelNow + hand.Side * 1.7f;
            var lies = hand.Stage == "lies"; var turn = lies ? .15f : MathF.Atan2(way.Y, Math.Abs(way.X)); var at = foot - new XPoint(0, up); var shape = hand.Stage is "aims" or "swoops" ? "arm_fist" : "arm";
            if (hand.Stage is "hovers" or "leaves" or "returns") { at.Y += MathF.Sin(now * 3) * .06f; turn = turn * .4f - .5f + MathF.Sin(now * 2.3f) * .16f; }
            if (hand.Stage == "aims") at += new XPoint(MathF.Sin(now * 70) * .02f, 0);
            BoneShadow(foot, .55f - Math.Min(.2f, up * .12f), lies ? 1 : .7f); if (Bone(shape, "arm") is not { } part) continue; var elbow = at - new XPoint(MathF.Cos(turn) * (left ? -1 : 1), MathF.Sin(turn)) * part.Metres * .5f * HandBig;
            if (hand.Stage == "swoops") for (var k = 3; k > 0; k--) DrawBone(part, elbow - way * k * .22f, turn, left, new XColor(150, 236, 205, 70 - k * 16), HandBig);
            if (!lies) DrawSpark(at, hand.Stage == "aims" ? 1.1f : .7f, hand.Stage == "aims" ? .5f + .5f * (float)Math.Min(1, hand.Time / GameWorld.HandAims) : .4f);
            DrawBone(part, elbow, turn, left, hand.Stage == "aims" ? XColor.Lerp(XColor.White, new XColor(255, 150, 130), (float)Math.Min(1, hand.Time / GameWorld.HandAims) * .6f) : XColor.White, HandBig);
        }
    }

    // ---------- Healing ----------
    private HealSheet? HealPicture(string id)
    {
        if (healSheets is null)
        {
            healSheets = []; var folder = Path.Combine(AppContext.BaseDirectory, "asset-packs", ComposerQuestPack);
            try
            {
                using var told = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "manifest.json")));
                foreach (var one in told.RootElement.GetProperty("effects").EnumerateObject())
                {
                    using var file = File.OpenRead(Path.Combine(folder, Path.GetFileName(one.Value.GetProperty("file").GetString()!))); var pivot = one.Value.GetProperty("pivot");
                    healSheets[one.Name] = new(Texture2D.FromStream(device, file), one.Value.GetProperty("frames").GetInt32(), one.Value.GetProperty("cell").GetInt32(), new(pivot[0].GetSingle(), pivot[1].GetSingle()), one.Value.GetProperty("pixelsPerMetre").GetSingle());
                }
            }
            catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException or JsonException or KeyNotFoundException) { }
        }
        return healSheets.GetValueOrDefault(id);
    }
    private const string ComposerQuestPack = TheEnd.Runtime.Library.ComposerPackLibrary.QuestPack;
    private void DrawHealFrame(string id, float share, XPoint at)
    {
        if (share is < 0 or >= 1 || HealPicture(id) is not { } sheet) return;
        batch!.Draw(sheet.Picture, at, new XRectangle(Math.Min(sheet.Frames - 1, (int)(share * sheet.Frames)) * sheet.Cell, 0, sheet.Cell, sheet.Cell), XColor.White, 0, sheet.Pivot, 1 / sheet.PerMetre, SpriteEffects.None, 0);
    }
    /// <summary>The light goes with the one who is healed, wherever they walk.</summary>
    private void DrawHealing(EffectState effect, ProjectDocument project)
    {
        var who = playWorld?.Actors.FirstOrDefault(a => a.Id == effect.OwnerId); DrawHealFrame("heal_burst", (float)(effect.Time / GameWorld.HealShines), who is null ? new((float)effect.X, (float)effect.Z) : new((float)who.X, (float)(who.Z - (who.Up ?? 0))));
    }
    /// <summary>While the word is being said light gathers between the hands.</summary>
    private void DrawHealCast(ActorState hero, ProjectDocument project)
    {
        if (hero.Action != "windup" || hero.CastSkillId is not { } id || project.Skills.FirstOrDefault(s => s.Id == id) is not { Shape: GameWorld.Heal } skill) return;
        DrawHealFrame("heal_cast", (float)Math.Min(.999, hero.ActionTime / Math.Max(.05, skill.WindupMs / 1000)), new((float)hero.X, (float)hero.Z - 1.05f - (float)(hero.Up ?? 0)));
    }
    private void ClearBones() { ClearBoneStrips(); foreach (var part in boneParts?.Values ?? Enumerable.Empty<BonePart>()) part.Picture.Dispose(); boneParts = null; foreach (var sheet in healSheets?.Values ?? Enumerable.Empty<HealSheet>()) sheet.Picture.Dispose(); healSheets = null; }
}
