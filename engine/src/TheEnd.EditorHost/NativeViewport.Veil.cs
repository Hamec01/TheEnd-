using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XRectangle = Microsoft.Xna.Framework.Rectangle;

namespace TheEnd.EditorHost;

/// <summary>A house (or anything else taller than a person) that hides the hero, or an enemy near the hero, turns glassy, as trees do.</summary>
public sealed partial class NativeViewport
{
    private const double VeilAlpha = .4, VeilSeconds = .2, VeilFoes = 12, VeilTall = 2.6;
    private readonly Dictionary<string, double> veils = []; private double veilStep; private DateTime veilAt;
    private float spriteAlpha = 1;
    /// <summary>Where a picture is not see-through, 48 by 48 squares over the whole of it.</summary>
    private readonly Dictionary<string, bool[]> solidParts = []; private const int SolidSide = 48;

    private void BeginVeils() { var now = DateTime.UtcNow; veilStep = Math.Clamp((now - veilAt).TotalSeconds, 0, .1) / VeilSeconds * (1 - VeilAlpha); veilAt = now; }
    /// <summary>How solid the thing is drawn now: it changes over a moment, not at once.</summary>
    private float Veil(DrawSprite sprite, GameWorldState world)
    {
        if (passage?.Door?.PlacementId == sprite.Id) return 1; // the hero is walking into it, not behind it
        if (sprite.Height < VeilTall || sprite.Kind is "npc" or "spawn") return 1;
        var shown = veils.GetValueOrDefault(sprite.Id, 1); var wanted = HidesSomebody(sprite, world) ? VeilAlpha : 1;
        if (shown == wanted) { if (wanted == 1) veils.Remove(sprite.Id); return (float)shown; }
        shown = shown > wanted ? Math.Max(wanted, shown - veilStep) : Math.Min(wanted, shown + veilStep);
        if (shown >= 1) veils.Remove(sprite.Id); else veils[sprite.Id] = shown;
        return (float)shown;
    }
    private bool HidesSomebody(DrawSprite sprite, GameWorldState world)
    {
        var hero = world.Actors[0]; var depth = WorldLaw.SortZ(sprite.Kind, sprite.Z, sprite.Height);
        for (var i = 0; i < world.Actors.Count; i++)
        {
            var actor = world.Actors[i];
            if (actor.Z >= depth || BeforeHouse(sprite.Id, actor.X, actor.Z) || Math.Abs(actor.X - sprite.X) > sprite.Width / 2 + .4 || i > 0 && (actor.Team != "hostile" || actor.Action == "dead" || Math.Abs(actor.X - hero.X) > VeilFoes || Math.Abs(actor.Z - hero.Z) > VeilFoes)) continue;
            // The face, the chest and the shoulders: a corner over a sleeve hides nobody.
            var hidden = 0;
            foreach (var (dx, up) in (ReadOnlySpan<(double, double)>)[(0, 1.7), (-.4, 1.4), (.4, 1.4), (0, 1), (0, .4)]) if (Solid(sprite, actor.X + dx, actor.Z - up)) hidden++;
            if (hidden >= 2) return true;
        }
        return false;
    }
    private bool Solid(DrawSprite sprite, double x, double z)
    {
        var angle = -sprite.Rotation * Math.PI / 180; var (sin, cos) = Math.SinCos(angle); double dx = x - sprite.X, dz = z - sprite.Z;
        var u = (dx * cos - dz * sin) / sprite.Width + .5; var v = (dx * sin + dz * cos) / sprite.Height + .5;
        if (u is < 0 or >= 1 || v is < 0 or >= 1) return false;
        // A sheet of frames is not looked into: its whole rectangle counts.
        if (!stillTextures.Contains(sprite.TextureId) || !textures.TryGetValue(sprite.TextureId, out var texture)) return true;
        if (!solidParts.TryGetValue(sprite.TextureId, out var parts)) solidParts[sprite.TextureId] = parts = SolidParts(texture);
        if (sprite.FlipX == true) u = 1 - u;
        return parts[(int)(v * SolidSide) * SolidSide + (int)(u * SolidSide)];
    }
    private static bool[] SolidParts(Texture2D texture)
    {
        var pixels = new XColor[texture.Width * texture.Height]; texture.GetData(0, new XRectangle(0, 0, texture.Width, texture.Height), pixels, 0, pixels.Length);
        // The drawing is stretched from its opaque part to the whole of the placement, so the squares lie over that part.
        var drawn = FindOpaqueBounds(pixels, texture.Width, new(0, 0, texture.Width, texture.Height));
        var parts = new bool[SolidSide * SolidSide];
        for (var y = 0; y < SolidSide; y++) for (var x = 0; x < SolidSide; x++)
            parts[y * SolidSide + x] = pixels[(drawn.Y + (int)((y + .5) / SolidSide * drawn.Height)) * texture.Width + drawn.X + (int)((x + .5) / SolidSide * drawn.Width)].A > 128;
        return parts;
    }
}
