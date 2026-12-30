using System.IO;
using System.Text.Json;
using Microsoft.Xna.Framework.Graphics;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;

namespace TheEnd.EditorHost;

/// <summary>
/// The hands that hold things: drawn sprites of the pack chibi-hands-v1, a closed hand on a handle or a bowstring. Only the hand,
/// never an arm; its wrist looks towards the body, so it sits as a hand would at the end of an arm.
/// </summary>
public sealed partial class NativeViewport
{
    /// <summary>Whose hands: the colour of the skin or the glove, the chest they reach from, and whether the figure looks left (then the hands change sides).</summary>
    private readonly record struct Hands(string Palette, XPoint Chest, bool Left, double Girth = 1, double Stature = 1);
    private const string Grip = "grip", Relaxed = "relaxed", Fist = "fist";
    /// <summary>The cell's width in metres. A chibi's hand is large: the palm, a little under half of the cell, comes out as wide as the fists were.</summary>
    private const float HandCell = .44f;
    /// <summary>The middle of the palm in the cell, pixels: this point closes on the handle.</summary>
    private static readonly XPoint Palm = new(63, 70);
    private Dictionary<string, Texture2D>? handSprites;
    private List<string> handSkins = [];

    private void PrepareHands()
    {
        if (handSprites is not null) return;
        handSprites = []; handSkins = []; var folder = Path.Combine(AppContext.BaseDirectory, "asset-packs", "chibi-hands-v1");
        try
        {
            using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "manifest.json")));
            // The skins stand in the order of the rig's bodies.
            handSkins = [.. manifest.RootElement.GetProperty("palettes").EnumerateArray().Where(p => p.GetProperty("kind").GetString() == "skin").Select(p => p.GetProperty("id").GetString()!)];
            foreach (var a in manifest.RootElement.GetProperty("assets").EnumerateArray())
            {
                var pose = a.GetProperty("pose").GetString()!; if (pose is not (Grip or Relaxed or Fist)) continue;
                using var file = File.OpenRead(Path.Combine(folder, Path.GetFileName(a.GetProperty("file").GetString()!)));
                handSprites[$"{pose}/{a.GetProperty("palette").GetString()}/{a.GetProperty("direction").GetString()}"] = Texture2D.FromStream(device, file);
            }
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException or JsonException or KeyNotFoundException) { } // Plain fists are drawn instead.
    }
    private void ClearHands() { foreach (var hand in handSprites?.Values ?? Enumerable.Empty<Texture2D>()) hand.Dispose(); handSprites = null; }

    /// <summary>What the hands look like: the glove of the armour worn, or bare skin of the body's colour.</summary>
    private Hands HandsOf(int skin, string? glove, XPoint feet, bool left) =>
        new(glove ?? (skin >= 0 && skin < handSkins.Count ? handSkins[skin] : ""), feet - new XPoint(0, HandHeight + .2f), left);

    /// <summary>One hand closed at a point. The second hand is the other one of the pair. The wrist looks to the chest unless told where.</summary>
    private void DrawHand(Hands hands, string pose, XPoint at, XColor tint, bool second = false, float size = 1, XPoint? wrist = null)
    {
        if (handSprites?.GetValueOrDefault($"{pose}/{hands.Palette}/{(hands.Left != second ? "left" : "right")}") is not { } sprite) { DrawFist(at, tint); return; }
        var arm = wrist ?? hands.Chest - at; var angle = arm.LengthSquared() < 1e-4 ? 0 : MathF.Atan2(arm.Y, arm.X) + MathF.PI / 2;
        batch!.Draw(sprite, at, null, tint, angle, Palm, HandCell * size / sprite.Width, SpriteEffects.None, 0);
    }
}
