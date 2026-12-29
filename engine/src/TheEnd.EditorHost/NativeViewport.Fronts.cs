using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XRectangle = Microsoft.Xna.Framework.Rectangle;

namespace TheEnd.EditorHost;

/// <summary>Houses stand with a corner towards the viewer: who is before a slanting wall is drawn over the house, whatever its lowest stone says.</summary>
public sealed partial class NativeViewport
{
    /// <summary>The houses of this frame, the lowest on the screen first.</summary>
    private List<HouseFront> fronts = [];
    private readonly Dictionary<string, HouseFoot?> houseFeet = new(StringComparer.Ordinal);
    private readonly HashSet<string> housesHere = new(StringComparer.Ordinal); private DrawList? housesOf;

    private void GatherFronts(IEnumerable<DrawSprite> sprites)
    {
        if (!ReferenceEquals(housesOf, drawList))
        {
            housesOf = drawList; housesHere.Clear(); if (drawList is null) return;
            // Houses are what has a box under it; a trunk and a boulder are round and have no walls.
            foreach (var placement in drawList.Placements) if (placement.Components.Physics is { Solid: true, Shape: "box", Width: >= 3 }) housesHere.Add(placement.Id);
        }
        if (housesHere.Count == 0) { if (fronts.Count > 0) fronts = []; return; }
        fronts = HouseFront.Sorted(sprites.Where(s => s.Layer == 0 && s.Rotation == 0 && housesHere.Contains(s.Id)).Select(s => (Sprite: s, Foot: FootOfHouse(s.TextureId))).Where(h => h.Foot is not null)
            .Select(h => new HouseFront(h.Sprite.Id, h.Sprite.X, h.Sprite.Z, h.Sprite.Width, h.Sprite.Height, h.Sprite.FlipX == true, h.Foot!)));
    }
    private HouseFoot? FootOfHouse(string id)
    {
        if (houseFeet.TryGetValue(id, out var known)) return known;
        if (!stillTextures.Contains(id) || !textures.TryGetValue(id, out var texture)) return null; // still loading: asked again
        var pixels = new XColor[texture.Width * texture.Height]; texture.GetData(pixels); var drawn = FindOpaqueBounds(pixels, texture.Width, new(0, 0, texture.Width, texture.Height));
        var lowest = new double?[HouseFoot.Columns];
        for (var i = 0; i < lowest.Length; i++)
        {
            var x = drawn.X + (int)((i + .5) / lowest.Length * drawn.Width);
            for (var y = drawn.Bottom - 1; y >= drawn.Y; y--) if (pixels[y * texture.Width + x].A > 128) { lowest[i] = (y + 1.0 - drawn.Y) / drawn.Height; break; }
        }
        return houseFeet[id] = HouseFoot.Of(lowest, drawn.Width / (double)drawn.Height);
    }
    private bool BeforeHouse(string id, double x, double z) { foreach (var house in fronts) if (house.Id == id) return house.Before(x, z); return false; }
}
