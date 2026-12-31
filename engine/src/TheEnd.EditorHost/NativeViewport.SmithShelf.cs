using System.IO;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;

namespace TheEnd.EditorHost;

/// <summary>The smith's shelf in his house: what lies on it is what he has, so an empty one is seen from the door.</summary>
public sealed partial class NativeViewport
{
    private const int ForgeShelf = int.MaxValue - 2; private const float StoreFoot = -1.2f, StoreAside = 1.55f;
    /// <summary>The boards from the top down, where a thing stands on them, in pixels of the picture; and on each the things: how many of a kind lie there when he has plenty.</summary>
    private static readonly (float Foot, float Tall, (string Id, string Picture, int Most)[] Things)[] shelfBoards =
    [
        (72, 58, [("m_leather", "icon_leather", 2), ("m_cloth", "icon_cloth", 1), ("m_flax", "icon_flax", 1)]),
        (153, 40, [(SmithGoods.Ingot, "ingot_iron", 5)]),
        (234, 40, [("m_ingot_steel", "ingot_steel", 2), ("m_ingot_bronze", "ingot_bronze", 2), ("m_ingot_copper", "ingot_copper", 1)]),
        (317, 44, [(SmithGoods.Coal, "icon_coal", 3), ("m_billet_oak", "icon_billet", 2)])
    ];
    /// <summary>The picture of a material, the one it has in the bag.</summary>
    private Texture2D? MaterialPicture(string name)
    {
        var key = "@" + name; if (forgePictures.TryGetValue(key, out var known)) return known; var packs = Path.Combine(AppContext.BaseDirectory, "asset-packs");
        var file = new[] { ItemCatalogue.Pictures.FirstOrDefault(p => p.Name == name)?.File is { } drawn ? Path.Combine(packs, "materials-page", drawn) : null, Path.Combine(packs, "matter-fire-v1", name + ".png"), Path.Combine(packs, "materials-page", name + ".png") }.FirstOrDefault(File.Exists);
        try { if (file is not null) { using var stream = File.OpenRead(file); return forgePictures[key] = Texture2D.FromStream(device, stream); } }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException) { }
        return forgePictures[key] = null;
    }
    private void DrawSmithShelf(ForgeState f, GameWorldState world)
    {
        if (ForgePicture("ingot_shelf") is not { } shelf) return; float x = (float)f.X + StoreAside, foot = (float)f.Z + StoreFoot; Stand(shelf, x, foot, XColor.White);
        var body = world.Actors.FirstOrDefault(a => a.Id == f.SmithId)?.CharacterId; if ((world.NpcSocialStates.FirstOrDefault(s => s.NpcId == f.SmithId) ?? world.NpcSocialStates.FirstOrDefault(s => s.CharacterId == body)) is not { SuppliedDay: not null } who) return;
        foreach (var (stands, tall, things) in shelfBoards)
        {
            var places = things.Sum(t => t.Most); var at = 0;
            foreach (var (id, picture, most) in things)
            {
                var have = who.Stock.FirstOrDefault(s => s.Id == id)?.Quantity ?? 0; var shown = Math.Min(most, (int)Math.Ceiling(have * most / (double)SmithSupply.Of(id)!.Plenty)); var drawn = shown > 0 ? MaterialPicture(picture) : null;
                for (var n = 0; n < most; n++, at++)
                {
                    if (n >= shown || drawn is null) continue; var scale = Math.Min(tall / drawn.Height, 56f / drawn.Width) / PicturePerMetre;
                    batch!.Draw(drawn, new XPoint(x + ((at + .5f) / places - .5f) * 236 / PicturePerMetre, foot + (stands - shelf.Height) / PicturePerMetre), null, XColor.White, 0, new XPoint(drawn.Width / 2f, drawn.Height), scale, SpriteEffects.None, 0);
                }
            }
        }
    }
}
