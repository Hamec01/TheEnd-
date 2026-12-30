using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using XColor = Microsoft.Xna.Framework.Color;

namespace TheEnd.EditorHost;

/// <summary>Faces for the talk window: painted by the game itself, so they wear what the figures on the map wear, wounds included.</summary>
public sealed partial class NativeViewport
{
    private const int PortraitSize = 320; private const double PortraitEvery = .5, SpeakingEvery = .11;
    private sealed class Face { public readonly WriteableBitmap Picture = new(PortraitSize, PortraitSize, 96, 96, PixelFormats.Bgra32, null); public double At = double.NegativeInfinity; public string? Whose; }
    private readonly Dictionary<string, Face> faces = new(StringComparer.Ordinal);
    private RenderTarget2D? faceTarget;

    /// <summary>The face of a character (<see cref="GameWorld.PlayerId"/> for the hero). Comes at once and is painted by the next frames.</summary>
    public ImageSource PortraitOf(string id) => FaceOf(id).Picture;
    private Face FaceOf(string id) { if (!faces.TryGetValue(id, out var face)) faces[id] = face = new(); return face; }

    /// <summary>Before the frame itself: painting aside empties the screen.</summary>
    private void PreparePortraits(PlayAttachment attachment, GameWorldState world)
    {
        if (world.ActiveDialogue is not { } talk) return;
        foreach (var id in talk.Participants.Prepend(GameWorld.PlayerId))
        {
            var face = FaceOf(id); var hero = world.Actors[0]; if (talk.Participants.Count > 3 && id != talk.SpeakerId && face.Whose is not null && feelNow - face.At < PortraitEvery) continue;
            // One who only joins with words may not stand on the map: then the face as the character is made.
            var who = id == GameWorld.PlayerId ? hero : world.Actors.Where(a => a.CharacterId == id && a.Action != "dead").MinBy(a => Math.Pow(a.X - hero.X, 2) + Math.Pow(a.Z - hero.Z, 2)) ?? hero with { Id = "face-" + id, CharacterId = id, Look = null, Action = "idle" };
            // Neighbours of one kind have faces of their own: another one to talk with is painted at once.
            if (face.Whose == who.Id && feelNow - face.At < (FaceInTalk(who) is not null && feelNow - spokenAt < 10 ? SpeakingEvery : PortraitEvery) && feelNow >= face.At) continue;
            faceTarget ??= new(device!, PortraitSize, PortraitSize, false, SurfaceFormat.Color, DepthFormat.None);
            device!.SetRenderTarget(faceTarget); device.Clear(new XColor(58, 66, 60));
            var done = DrawPortrait(new(0, 0, PortraitSize, PortraitSize), attachment, who);
            device.SetRenderTarget(null); device.Clear(new XColor(21, 35, 37));
            if (!done) continue; // Its pictures are still being read; the next frame asks again.
            var pixels = new byte[PortraitSize * PortraitSize * 4]; faceTarget.GetData(pixels);
            for (var i = 0; i < pixels.Length; i += 4) { (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]); pixels[i + 3] = 255; }
            face.Picture.WritePixels(new Int32Rect(0, 0, PortraitSize, PortraitSize), pixels, PortraitSize * 4, 0); face.At = feelNow; face.Whose = who.Id;
        }
    }
    private void ClearPortraits() { faceTarget?.Dispose(); faceTarget = null; faces.Clear(); }
}
