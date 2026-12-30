using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;

namespace TheEnd.EditorHost;

/// <summary>The purse, the quick places over the bar of skills (keys 1 to 0) and the second set of weapons beside them.</summary>
public sealed partial class NativeViewport
{
    /// <summary>The thing chosen in the bag: a number key puts it on that place while the window is open.</summary>
    public string? PickedThing { get; set; }
    private readonly Dictionary<string, (Texture2D? Picture, bool Slanted)> handyPictures = [];
    private void ClearQuick() { foreach (var (picture, _) in handyPictures.Values) picture?.Dispose(); handyPictures.Clear(); }

    /// <summary>The picture of a thing for the map's own drawing: made small once, or the strokes of a large sheet would flicker.</summary>
    private (Texture2D? Picture, bool Slanted, bool Missing) ThingPicture(ItemDefinition item)
    {
        if (handyPictures.TryGetValue(item.Id, out var ready)) return (ready.Picture, ready.Slanted, ready.Picture is null);
        var (bare, slanted, missing) = ItemPictures.Bare(item);
        if (bare is null) { if (missing) handyPictures[item.Id] = (null, false); return (null, false, missing); }
        var share = Math.Min(1, 96.0 / Math.Max(bare.PixelWidth, bare.PixelHeight));
        var small = new FormatConvertedBitmap(share < 1 ? new TransformedBitmap(bare, new ScaleTransform(share, share)) : bare, PixelFormats.Bgra32, null, 0);
        int w = small.PixelWidth, h = small.PixelHeight; var pixels = new byte[w * h * 4]; small.CopyPixels(pixels, w * 4, 0);
        for (var i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
        var texture = new Texture2D(device, w, h); texture.SetData(pixels); handyPictures[item.Id] = (texture, slanted); return (texture, slanted, false);
    }
    private void DrawThing(PlayerHud.Box at, ItemDefinition item, float s, bool pale)
    {
        var (picture, slanted, missing) = ThingPicture(item); var tint = pale ? new XColor(110, 110, 115, 130) : XColor.White;
        if (picture is null) { if (missing) Words(item.Kind switch { "consumable" => "🧪", "quest" => "🔑", "weapon" => "⚔", _ => "🛡" }, (float)at.Height * .5f, Middle(at), tint); return; }
        var room = (float)at.Width * .86f; float w = picture.Width, h = picture.Height;
        var scale = slanted ? room * MathF.Sqrt(2) / (w + h) : room / Math.Max(w, h);
        batch!.Draw(picture, Middle(at), null, tint, slanted ? MathF.PI / 4 : 0, new XPoint(w / 2, h / 2), scale, SpriteEffects.None, 0);
    }
    private void Key(PlayerHud.Box at, string key, float s) { var sign = new PlayerHud.Box(at.X + s, at.Y + s, 13 * s, 13 * s); Fill(sign, new(12, 11, 11, 220)); Words(key, 11 * s, Middle(sign), new(250, 232, 190)); }

    private void DrawPurse(PlayerHud.Layout layout, GameWorldState world, float s)
    {
        var at = layout.Gold; Plate(at, new(24, 21, 19, 215), new(120, 92, 48), s);
        var coin = new XPoint((float)(at.X + 19 * s), (float)(at.Y + at.Height / 2));
        foreach (var (wide, colour) in new[] { (22f, new XColor(122, 78, 18)), (19f, new XColor(240, 190, 62)), (13f, new XColor(206, 146, 36)), (10f, new XColor(250, 214, 104)) })
            batch!.Draw(circle!, coin, null, colour, 0, new XPoint(CircleSize / 2f), wide * s / CircleSize, SpriteEffects.None, 0);
        Words(world.Gold.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture).Replace(',', ' '), 17 * s, new XPoint((float)(at.X + 37 * s), coin.Y), new(250, 224, 160), fromLeft: true);
    }

    private void DrawQuick(PlayerHud.Layout layout, ProjectDocument project, GameWorldState world, float s)
    {
        var placing = PlayerWindow == PlayerHud.Bag; var under = PlayerHud.QuickAt(layout, mouse.X, mouse.Y);
        for (var i = 0; i < layout.Quick.Count; i++)
        {
            var at = layout.Quick[i]; Fill(at, new(24, 21, 19, 205));
            if (HeldItem(project, world.QuickSlots.ElementAtOrDefault(i)) is { } item)
            {
                var on = Wears(world, item.Id); var count = world.BagStacks.Where(b => b.ItemId == item.Id).Sum(b => b.Quantity);
                DrawThing(at, item, s, !on && count == 0);
                if (EquipmentSlots.Of(item) is null) Words(count.ToString(), 12 * s, new XPoint((float)(at.X + at.Width - 8 * s), (float)(at.Y + at.Height - 8 * s)), count == 0 ? new(230, 120, 100) : XColor.White);
                if (on) Frame(at, new(228, 180, 84), 2 * s);
            }
            Frame(at, under == i ? new(255, 214, 110) : placing ? new(200, 158, 78) : new(104, 82, 48), Math.Max(1, 1.3f * s)); Key(at, PlayerHud.QuickKey(i), s);
        }
        var swap = layout.Swap; Plate(swap, new(38, 30, 22, 225), swap.Has(mouse.X, mouse.Y) ? new(255, 214, 110) : new(150, 114, 58), s);
        if (HeldItem(project, world.SpareWeaponId) is { } second) DrawThing(swap, second, s, false);
        else if (world.SpareOffHandId is null) Words("⇄", 18 * s, Middle(swap), new(190, 168, 126));
        if (HeldItem(project, world.SpareOffHandId) is { } shield) DrawThing(world.SpareWeaponId is null ? swap : new(swap.X + swap.Width * .48, swap.Y + swap.Height * .48, swap.Width * .52, swap.Height * .52), shield, s, false);
        Key(swap, "Ё", s);
    }
    private static bool Wears(GameWorldState world, string id) => world.EquippedWeaponId == id || world.EquippedOffHandId == id || world.EquippedArmorId == id || world.EquippedHeadId == id || world.EquippedHandsId == id;

    /// <summary>What lies under the cursor, in words.</summary>
    private string? QuickTold(PlayerHud.Layout layout, ProjectDocument project, GameWorldState world)
    {
        if (layout.Swap.Has(mouse.X, mouse.Y))
        {
            var names = new[] { world.SpareWeaponId, world.SpareOffHandId }.Select(id => HeldItem(project, id)?.Name).OfType<string>().ToList();
            return names.Count == 0 ? "Второй комплект пуст: выберите оружие в сумке (I)" : $"Сменить оружие: {string.Join(" и ", names)} (Ё)";
        }
        if (PlayerHud.QuickAt(layout, mouse.X, mouse.Y) is not { } place) return null;
        return HeldItem(project, world.QuickSlots.ElementAtOrDefault(place)) is { } item ? item.Name + (PlayerWindow == PlayerHud.Bag ? " (правый щелчок: убрать)" : "") : "Быстрый слот: положите вещь из сумки (I)";
    }

    /// <summary>A click on the row: uses the thing; with the bag open it puts the chosen thing there, the right button takes it away.</summary>
    private bool QuickClick(PlayerHud.Layout layout, GameWorldState world, XPoint point, bool right, Action<PlayerInput> Send)
    {
        if (layout.Swap.Has(point.X, point.Y)) { Send(new() { Type = "swapWeapons" }); return true; }
        if (PlayerHud.QuickAt(layout, point.X, point.Y) is not { } place) return false;
        if (PlayerWindow != PlayerHud.Bag) Send(new() { Type = "useQuick", Slot = place });
        else if (right) Send(new() { Type = "assignQuick", ItemId = "", Slot = place });
        else if (PickedThing is { } thing) Send(new() { Type = "assignQuick", ItemId = thing, Slot = place });
        return true;
    }
    /// <summary>Where the pointer is in the world: a pot of fire flies there.</summary>
    private XPoint QuickAim => ScreenToWorld(mouse, playMatrix);
    /// <summary>A number key or the change of weapons. Holding the key is one press.</summary>
    private bool QuickKeyDown(int key, bool again, Action<PlayerInput> Send)
    {
        if (key == 0xC0) { if (!again) Send(new() { Type = "swapWeapons" }); return true; }
        if (key is < 0x30 or > 0x39) return false;
        var place = key == 0x30 ? 9 : key - 0x31; if (again) return true;
        Send(PlayerWindow == PlayerHud.Bag && PickedThing is { } thing ? new() { Type = "assignQuick", ItemId = thing, Slot = place } : new() { Type = "useQuick", Slot = place, X = QuickAim.X, Z = QuickAim.Y }); return true;
    }
    /// <summary>The quick place under a point of the screen, for a thing dropped from the bag.</summary>
    public int? QuickUnder(System.Windows.Point screen)
    {
        if (!IsVisible) return null;
        var at = PointFromScreen(screen); var dpi = VisualTreeHelper.GetDpi(this);
        return PlayerHud.QuickAt(PlayerHud.For(ActualWidth * dpi.DpiScaleX, ActualHeight * dpi.DpiScaleY), at.X * dpi.DpiScaleX, at.Y * dpi.DpiScaleY);
    }
}
