using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XColor = Microsoft.Xna.Framework.Color;
using XRectangle = Microsoft.Xna.Framework.Rectangle;
using Microsoft.Xna.Framework.Graphics;
using XPoint = Microsoft.Xna.Framework.Vector2;

namespace TheEnd.EditorHost;

/// <summary>A talk on the screen: the camera goes to the one who speaks and a little closer. And the guests of a tavern with what they drink and eat.</summary>
public sealed partial class NativeViewport
{
    /// <summary>How much closer the camera comes to who speaks: more in a scene the hero only watches than in a talk of their own.</summary>
    private const float SceneCloser = .95f, TalkCloser = .5f;
    private XPoint stageAt; private float stageNear; private double stageSeen, spokenAt; private string? spoken;
    private ActorState? stageSpeaker; private float spotShare; private Texture2D? spotDark;

    /// <summary>One who crawls to die is all the picture shows, and a moment longer; Esc lets the player look away.</summary>
    private string? LastCrawl; private string? crawlLeft; private double crawlEnds;
    private const double StaysWithDead = 3.5;
    private ActorState? CrawlsNow(GameWorldState world)
    {
        var hero = world.Actors[0]; bool Here(ActorState a) => Math.Abs(a.X - hero.X) + Math.Abs(a.Z - hero.Z) < 40 && a.X < 0 == hero.X < 0;
        var one = hero.Action == "dead" ? null : world.Actors.FirstOrDefault(a => a.Crawls == true && a.Action != "dead" && a.Id != crawlLeft && Here(a));
        if (one is not null) { LastCrawl = one.Id; crawlEnds = feelNow + StaysWithDead; return one; }
        one = LastCrawl is { } id && id != crawlLeft && feelNow < crawlEnds && hero.Action != "dead" ? world.Actors.FirstOrDefault(a => a.Id == id && Here(a)) : null; if (one is null) LastCrawl = null; return one;
    }
    private void LookAtSpeaker(GameWorldState world)
    {
        var dt = (float)Math.Clamp(feelNow - stageSeen, 0, .1); stageSeen = feelNow; var hero = world.Actors[0]; float wanted = 0; ActorState? speaker = null;
        if (world.ActiveDialogue is { } talk && hero.Action != "dead")
        {
            speaker = talk.SpeakerId is null ? null : talk.SpeakerId == GameWorld.PlayerId ? hero : world.Actors.Where(a => a.CharacterId == talk.SpeakerId && a.Action != "dead").MinBy(a => Math.Pow(a.X - hero.X, 2) + Math.Pow(a.Z - hero.Z, 2));
            if (speaker is not null && Math.Abs(speaker.X - hero.X) + Math.Abs(speaker.Z - hero.Z) > 60) speaker = null; // words from another place
            // The author's own words belong to nobody: the camera steps back and shows everyone.
            wanted = speaker is null ? 0 : talk.DialogueId.StartsWith(GameWorld.SceneTalk, StringComparison.Ordinal) ? SceneCloser : TalkCloser;
        }
        var low = 1.1f; if (CrawlsNow(world) is { } dies && speaker is null) { speaker = dies; wanted = SceneCloser; low = .45f; }
        stageSpeaker = speaker; var line = world.ActiveDialogue is { } said ? said.DialogueId + said.NodeId + said.Text : null; if (line != spoken) { spoken = line; spokenAt = feelNow; }
        spotShare += ((speaker is null ? 0 : 1) - spotShare) * (1 - MathF.Exp(-dt * 4)); if (speaker is null && spotShare < .004f) spotShare = 0;
        if (speaker is not null)
        {
            var to = new XPoint((float)speaker.X, (float)speaker.Z - low); if (stageNear < .01f) stageAt = to; // from the usual view straight to them
            stageAt += (to - stageAt) * (1 - MathF.Exp(-dt * 4.2f));
        }
        stageNear += (wanted - stageNear) * (1 - MathF.Exp(-dt * 3.2f)); if (wanted == 0 && stageNear < .003f) stageNear = 0;
    }
    /// <summary>The usual view, drawn towards the speaker by as much as the camera has come closer. The words lie along the bottom, so the face stays above the middle.</summary>
    private Matrix Closer(int width, int height, float scale, XPoint middle)
    {
        if (stageNear > 0)
        {
            var share = Math.Clamp(stageNear / TalkCloser, 0, 1); scale *= 1 + stageNear;
            middle += (stageAt + new XPoint(0, height * .1f / scale) - middle) * share;
        }
        return Matrix.CreateScale(scale, scale, 1) * Matrix.CreateTranslation(width * .5f - middle.X * scale, height * .5f - middle.Y * scale, 0);
    }

    /// <summary>Who speaks stands in light; the rest of the room goes into shade.</summary>
    private void DrawSpotlight(Matrix camera, int width, int height)
    {
        if (spotShare <= 0) return; const int size = 512; const float hole = .075f;
        if (spotDark is null)
        {
            var pixels = new XColor[size * size];
            for (var y = 0; y < size; y++) for (var x = 0; x < size; x++)
            {
                double u = (x + .5) / size * 2 - 1, v = (y + .5) / size * 2 - 1, far = Math.Sqrt(u * u + v * v); var dark = Ease((far - hole * .55) / (hole * 1.35));
                pixels[y * size + x] = new XColor(10, 7, 14, (int)(dark * 255));
            }
            spotDark = new(device, size, size); spotDark.SetData(pixels);
        }
        var at = XPoint.Transform(stageAt, camera); var metre = Math.Abs(camera.M11); var across = metre * 2.3f / hole; // the lit circle is a little wider than the figure
        batch!.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
        var tint = new XColor(255, 255, 255, (int)(spotShare * 118));
        batch.Draw(spotDark, at, null, tint, 0, new XPoint(size / 2f), across / size, SpriteEffects.None, 0);
        // The picture is wide, yet a wide screen may reach past it.
        int left = (int)(at.X - across / 2), top = (int)(at.Y - across / 2), right = (int)(at.X + across / 2), bottom = (int)(at.Y + across / 2); var plain = new XColor(10, 7, 14, (int)(spotShare * 118));
        if (left > 0) batch.Draw(whitePixel!, new XRectangle(0, 0, left, height), plain); if (right < width) batch.Draw(whitePixel!, new XRectangle(right, 0, width - right, height), plain);
        batch.End();
    }
    /// <summary>What the face of somebody shows in the talk now, with the mouth of this moment; null for those who have no part in it.</summary>
    private (string Face, string Emotion, double Seconds)? FaceInTalk(ActorState actor)
    {
        if (playWorld?.ActiveDialogue is not { SpeakerId: { } by } talk || actor.Action == "dead" || actor.Gesture is GameWorld.Hanged or SleepsInBed) return null; var seconds = Math.Max(0, feelNow - spokenAt); var hero = actor.Id == GameWorld.PlayerId;
        var felt = talk.Emotion ?? Emotions.Neutral;
        if (by == GameWorld.PlayerId ? hero : !hero && actor.CharacterId == by) return (Emotions.Speaking(felt, seconds, talk.Text.Length), felt, seconds);
        if (!hero && !talk.Participants.Contains(actor.CharacterId) || seconds < .35) return null; var answer = Emotions.Listening(felt); return answer == Emotions.Neutral ? null : (answer, Emotions.Neutral, seconds);
    }
    private readonly Dictionary<(RigClip, string), RigClip> facedClips = [];
    /// <summary>The same movement with one face from beginning to end.</summary>
    private RigClip WithFace(RigClip clip, string face) => facedClips.TryGetValue((clip, face), out var known) ? known : facedClips[(clip, face)] = clip with { Faces = [.. clip.Frames.Select(_ => face)] };

    /// <summary>What a guest holds: a mug in both hands, or bread over a pie on the table.</summary>
    private void DrawGuest(ActorState actor, XPoint feet, XColor tint, Hands hands)
    {
        const float unit = (float)(1 / WorldLaw.ComposerUnitsPerMetre); var side = hands.Left ? -1 : 1; XPoint On(double x, double y) => feet + new XPoint((float)x * side, (float)y) * unit;
        var seed = 0; foreach (var letter in actor.PlacementId ?? actor.Id) seed = (seed * 31 + letter) % 100003; var pose = TavernMotion.At(actor.Gesture!, feelNow, seed); var hand = On(pose.X, pose.Y);
        if (actor.Gesture == TavernMotion.Drinks) { DrawHand(hands, Grip, On(pose.X - 9, pose.Y + 10), tint, second: true); DrawHand(hands, Grip, hand + new XPoint(.07f * side, .13f), tint); DrawMug(hand - new XPoint(0, .06f), (float)pose.Turn * side, true, tint); return; }
        DrawFieldPicture(seed % 2 == 0 ? "pie_mushroom" : "flatbread", On(76, -20), .8f, flip: hands.Left, tint: tint); DrawHand(hands, Relaxed, On(30, -26), tint, second: true);
        DrawFieldPicture("loaf", hand + new XPoint(.05f * side, .06f), .5f, (float)pose.Turn * side, flip: hands.Left, tint: tint); DrawHand(hands, Grip, hand + new XPoint(0, .08f), tint);
    }

    // ---------- One who hanged himself ----------
    private readonly Dictionary<RigClip, RigClip> stillClips = new(ReferenceEqualityComparer.Instance);
    /// <summary>The first frame of a clip, the eyes closed.</summary>
    private RigClip StillClip(RigClip clip) => stillClips.TryGetValue(clip, out var known) ? known : stillClips[clip] = clip with { Name = "hanged", Frames = [clip.Frames[0]], Faces = ["blink"] };
    /// <summary>The feet are off the floor, and the whole of it sways slowly under the beam. The rope is drawn here, behind the figure.</summary>
    private (XPoint Feet, float Lean) OnRope(ActorState actor, XPoint floor, ProjectDocument project)
    {
        const float neck = 1.15f, off = .75f; var beam = TheEnd.Runtime.Foundation.Rooms.Around(project, actor.X, actor.Z) is { } room ? new XPoint(floor.X, (float)(room.Z - TheEnd.Runtime.Foundation.Rooms.WallHeight + .25)) : floor - new XPoint(0, 4.2f);
        var sway = (float)Math.Sin(feelNow * .9) * .022f; var hangs = floor.Y - off - beam.Y; var feet = beam + new XPoint(-MathF.Sin(sway) * hangs, MathF.Cos(sway) * hangs); var at = feet + Turn(new XPoint(0, -neck), sway);
        DrawLine(beam, at, .085f, new(62, 46, 30)); DrawLine(beam, at, .05f, new(176, 144, 98)); return (feet, sway);
    }

    // ---------- In a bed ----------
    private const string SleepsInBed = "sleeps_in_bed";
    /// <summary>How far down the picture of a bed the pillow and the edge of the blanket are, shares of its height.</summary>
    private const double PillowShare = .22, BlanketShare = .4;
    private DrawSprite? BedUnder(GameWorldState world) => world.Sitting is { } seat && playThings.TryGetValue(seat.Id, out var thing) && thing.Rule.Bed ? spriteById.GetValueOrDefault(seat.Id) : null;
    /// <summary>The blanket over the one who sleeps: the lower part of the bed once more, over the figure.</summary>
    private void DrawBlanket(GameWorldState world)
    {
        if (BedUnder(world) is not { } bed || !textures.TryGetValue(bed.TextureId, out var texture)) return;
        var (mx, mz) = MovedBy(bed.Id); var pivot = PlacementPivot(bed); var from = (int)(texture.Height * BlanketShare); var part = new XRectangle(0, from, texture.Width, texture.Height - from);
        batch!.Draw(texture, new XPoint((float)(bed.X + mx - pivot.X * bed.Width), (float)(bed.Z + mz - pivot.Y * bed.Height + bed.Height * from / texture.Height)), part, XColor.White, 0, XPoint.Zero, new XPoint((float)bed.Width / texture.Width, (float)bed.Height / texture.Height), bed.FlipX == true ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
    }
}
