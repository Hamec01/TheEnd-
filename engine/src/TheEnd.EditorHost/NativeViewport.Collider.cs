using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Library;
using XColor = Microsoft.Xna.Framework.Color;
using XPoint = Microsoft.Xna.Framework.Vector2;

namespace TheEnd.EditorHost;

/// <summary>
/// Collision editing on the map: an overlay with every collider (red = blocks, grey = walkable)
/// and, in collider mode, handles on the selected object's collider (drag inside = offset, corner = size).
/// The same <see cref="WorldLaw.FootprintCenter"/> places it here and in Play.
/// </summary>
public sealed partial class NativeViewport
{
    private bool showColliders;
    private bool colliderMode;
    private sealed record ColliderDrag(string Id, string Mode, XPoint Start, PhysicsComponent Original);
    private ColliderDrag? colliderDrag;
    private PhysicsComponent? colliderPreview;
    public event Action<string, PhysicsComponent>? ColliderEdited;
    public bool ShowColliders { get => showColliders; set { showColliders = value; renderDirty = true; } }
    public bool ColliderMode { get => colliderMode; set { colliderMode = value; colliderDrag = null; colliderPreview = null; if (value) showColliders = true; renderDirty = true; } }

    private (XPoint Center, PhysicsComponent Physics, DrawSprite Sprite)? ColliderOf(string id, PhysicsComponent? overridePhysics = null)
    {
        if (drawList?.Sprites.FirstOrDefault(s => s.Id == id) is not { } sprite) return null;
        var physics = overridePhysics ?? drawList.Placements.FirstOrDefault(p => p.Id == id)?.Components.Physics;
        if (physics is null) return null;
        var (x, z) = WorldLaw.FootprintCenter(sprite.Kind, sprite.X, sprite.Z, sprite.Height, physics, sprite.Rotation, sprite.FlipX == true);
        return (new((float)x, (float)z), physics, sprite);
    }
    private XPoint ToLocal(XPoint world, XPoint center, double rotation)
    {
        var r = MathHelper.ToRadians((float)-rotation); var d = world - center;
        return new(d.X * MathF.Cos(r) - d.Y * MathF.Sin(r), d.X * MathF.Sin(r) + d.Y * MathF.Cos(r));
    }
    private static XPoint CornerOf(PhysicsComponent physics) => physics.Shape == "circle" ? new((float)physics.Radius, 0) : new((float)physics.Width / 2, (float)physics.Depth / 2);

    private void DrawColliders(float px)
    {
        if (drawList is null || !showColliders && !colliderMode) return;
        var thickness = Math.Max(px * 1.5f, .02f);
        foreach (var placement in drawList.Placements)
        {
            var physics = colliderDrag?.Id == placement.Id ? colliderPreview : placement.Components.Physics;
            if (physics is null || ColliderOf(placement.Id, physics) is not { } c) continue;
            var selected = placement.Id == selectedObjectId;
            var color = physics.Solid ? new XColor(248, 90, 90) : new XColor(160, 170, 185);
            DrawShape(c.Center, physics, c.Sprite.Rotation, color * (selected ? .35f : .18f), selected ? thickness * 2 : thickness, color);
            if (!colliderMode || !selected) continue;
            var handle = Math.Max(px * 7, .06f);
            var corner = c.Center + Rotate(CornerOf(physics), c.Sprite.Rotation);
            batch!.Draw(circle!, corner, null, new XColor(255, 220, 120), 0, new XPoint(CircleSize / 2f), new XPoint(handle * 2 / CircleSize), SpriteEffects.None, 0);
            batch.Draw(circle!, c.Center, null, new XColor(255, 255, 255, 200), 0, new XPoint(CircleSize / 2f), new XPoint(handle * 1.2f / CircleSize), SpriteEffects.None, 0);
        }
    }
    private void DrawShape(XPoint center, PhysicsComponent physics, double rotation, XColor fill, float thickness, XColor outline)
    {
        if (physics.Shape == "circle")
        {
            batch!.Draw(circle!, center, null, fill, 0, new XPoint(CircleSize / 2f), new XPoint((float)physics.Radius * 2 / CircleSize), SpriteEffects.None, 0);
            DrawCircleOutline(center, (float)physics.Radius, thickness, outline);
            return;
        }
        batch!.Draw(whitePixel!, center, null, fill, MathHelper.ToRadians((float)rotation), new XPoint(.5f), new XPoint((float)physics.Width, (float)physics.Depth), SpriteEffects.None, 0);
        float hw = (float)physics.Width / 2, hd = (float)physics.Depth / 2;
        var corners = new[] { new XPoint(-hw, -hd), new XPoint(hw, -hd), new XPoint(hw, hd), new XPoint(-hw, hd) }.Select(p => center + Rotate(p, rotation)).ToArray();
        for (var i = 0; i < 4; i++) DrawLine(corners[i], corners[(i + 1) % 4], thickness, outline);
    }
    private static XPoint Rotate(XPoint p, double rotation)
    {
        var r = MathHelper.ToRadians((float)rotation);
        return new(p.X * MathF.Cos(r) - p.Y * MathF.Sin(r), p.X * MathF.Sin(r) + p.Y * MathF.Cos(r));
    }

    /// <summary>Collider handles on the selected object. Returns true when consumed.</summary>
    private bool ColliderInput(IntPtr hwnd, int msg, XPoint world, float px)
    {
        if (!colliderMode) return false;
        const int WM_MOUSEMOVE = 0x0200, WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202;
        if (msg == WM_LBUTTONDOWN && selectedObjectId is { } id && ColliderOf(id) is { } c)
        {
            var handle = Math.Max(px * 7, .06f) * 1.8f;
            var local = ToLocal(world, c.Center, c.Sprite.Rotation);
            var nearCorner = XPoint.Distance(local, CornerOf(c.Physics)) <= handle;
            var inside = c.Physics.Shape == "circle" ? local.Length() <= c.Physics.Radius : Math.Abs(local.X) <= c.Physics.Width / 2 && Math.Abs(local.Y) <= c.Physics.Depth / 2;
            if (!nearCorner && !inside) return false;
            SetFocus(hwnd); SetCapture(hwnd);
            colliderDrag = new(id, nearCorner ? "size" : "move", world, c.Physics); colliderPreview = c.Physics; renderDirty = true; return true;
        }
        if (colliderDrag is not { } drag) return false;
        if (msg == WM_MOUSEMOVE && ColliderOf(drag.Id, drag.Original) is { } start)
        {
            var o = drag.Original; var sprite = start.Sprite;
            if (drag.Mode == "size")
            {
                var local = ToLocal(world, start.Center, sprite.Rotation);
                colliderPreview = o.Shape == "circle"
                    ? o with { Radius = Math.Max(.05, local.Length()), Width = Math.Max(.1, local.Length() * 2), Depth = Math.Max(.1, local.Length() * 2) }
                    : o with { Width = Math.Max(.1, Math.Abs(local.X) * 2), Depth = Math.Max(.1, Math.Abs(local.Y) * 2), Radius = Math.Max(.05, Math.Max(Math.Abs(local.X), Math.Abs(local.Y))) };
            }
            else
            {
                // Offset is stored in the object's own frame (mirrored X for flipped art) so it follows rotation and flip.
                var delta = Rotate(world - drag.Start, -sprite.Rotation);
                var flip = sprite.FlipX == true ? -1 : 1;
                colliderPreview = o with { OffsetX = Math.Round((o.OffsetX ?? 0) + delta.X * flip, 3), OffsetZ = Math.Round((o.OffsetZ ?? 0) + delta.Y, 3) };
            }
            renderDirty = true; return true;
        }
        if (msg == WM_LBUTTONUP)
        {
            ReleaseCapture();
            var edited = colliderPreview; colliderDrag = null; colliderPreview = null; renderDirty = true;
            if (edited is not null && !Equals(edited, drag.Original)) ColliderEdited?.Invoke(drag.Id, edited);
            return true;
        }
        return false;
    }
}
