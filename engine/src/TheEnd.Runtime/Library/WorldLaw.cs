using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>
/// World scale and collision law shared by the editor, the library and Play.
/// One source of truth: Asset Composer's own scale. 1 game metre = 100 Composer units;
/// an adult chibi is 222 units (2.22 m) in every clip, so houses, trees and props keep
/// the proportions the artist saw in Composer. See engine/WORLD_LAWS.ru.md.
/// </summary>
public static class WorldLaw
{
    public const double ComposerUnitsPerMetre = 100;
    public const double ChibiHeight = 2.22;
    public const double ChibiCollisionRadius = .4;
    /// <summary>The author's law: a tree stands at least this many players tall, counted from the ground and not from the ends of its roots.</summary>
    public const double TreePlayers = 2;
    /// <summary>Surfaces lie under everything but the reference image: they are walked on, so they never cover a character or take part in depth sorting.</summary>
    public const long GroundLayer = -1;
    /// <summary>The traced reference image: under the painted terrain, which is under the ground tiles.</summary>
    public const long ReferenceLayer = -100;

    /// <summary>Visible height (m) for packs without a Composer height, by group.</summary>
    public static double DefaultHeight(string category, string group) => (category, group) switch
    {
        (_, "trees") => 5.6,
        (_, "bushes") => 1.6,
        (_, "settlement") => 12,
        (_, "metallurgy") => 5,
        ("building", _) => 12,
        ("surface", _) => 0,
        _ => 2
    };

    /// <summary>Height from Composer units when the pack states it, otherwise the group default.</summary>
    public static double Height(double? composerHeight, string category, string group) =>
        composerHeight is > 0 ? Metres(composerHeight.Value) : DefaultHeight(category, group);
    public static double Metres(double composerUnits) => composerUnits / ComposerUnitsPerMetre;

    /// <summary>
    /// Footprint collider at the sprite base: what stops the hero. Buildings block with their
    /// foundation, trees with the trunk, rocks with their body; flowers, grass, roads and
    /// effects never block. Sizes follow the drawn width so a scaled object stays consistent.
    /// </summary>
    public static PhysicsComponent? Footprint(string category, string group, double width)
    {
        if (width <= 0) return null;
        PhysicsComponent Box(double w, double d) => new() { Shape = "box", Solid = true, Width = Math.Max(.05, w), Depth = Math.Max(.05, d), Radius = Math.Max(.05, Math.Max(w, d) / 2) };
        PhysicsComponent Circle(double r) => new() { Shape = "circle", Solid = true, Width = r * 2, Depth = r * 2, Radius = Math.Max(.05, r) };
        return (category, group) switch
        {
            ("surface", _) or ("vfx", _) or ("character", _) => null,
            (_, "roads" or "signs" or "smoke" or "tableware") => null,
            (_, "trees" or "orchard") => Circle(Math.Clamp(width * .07, .2, .8)),
            (_, "bushes") => Circle(width * .3),
            (_, "mountains") => Box(width * .8, width * .25),
            (_, "props") => Circle(width * .3),
            (_, "furniture") => Box(width * .9, width * .35),
            (_, "beds") => Box(width * .9, width * 1.1),
            (_, "fire") => Circle(Math.Clamp(width * .25, .15, .6)),
            (_, "veins") => Circle(width * .38),
            ("building", _) or (_, "buildings" or "shops" or "civic" or "settlement" or "metallurgy") => Box(width * .78, width * .35),
            (_, "decor") => Circle(width * .3),
            (_, "relief") => Circle(width * .35),
            _ => Circle(width * .3)
        };
    }

    /// <summary>
    /// Where the footprint sits. Object placements are anchored at the image centre, so the
    /// collider goes to the image base (the ground line), not to the middle of a tall house.
    /// NPC/spawn placements are already anchored at the feet.
    /// </summary>
    public static (double X, double Z) FootprintCenter(string? kind, double x, double z, double height, PhysicsComponent physics, double rotationDegrees = 0, bool flipX = false)
    {
        var depth = physics.Shape == "circle" ? physics.Radius : physics.Depth / 2;
        var (cx, cz) = kind is "npc" or "spawn" ? (x, z) : (x, z + Math.Max(0, height / 2 - depth));
        // Author offset moves the collider relative to the drawn image; it turns and mirrors with the object.
        var ox = (physics.OffsetX ?? 0) * (flipX ? -1 : 1); var oz = physics.OffsetZ ?? 0;
        if (ox == 0 && oz == 0) return (cx, cz);
        var r = rotationDegrees * Math.PI / 180;
        return (cx + ox * Math.Cos(r) - oz * Math.Sin(r), cz + ox * Math.Sin(r) + oz * Math.Cos(r));
    }

    /// <summary>Ready collider shapes for the inspector (null = walkable).</summary>
    public static PhysicsComponent? Preset(string preset, double width, double height) => preset switch
    {
        "foundation" => new() { Shape = "box", Solid = true, Width = width * .78, Depth = Math.Max(.3, width * .35), Radius = width * .39 },
        "deep" => new() { Shape = "box", Solid = true, Width = width * .85, Depth = Math.Max(.3, Math.Min(height * .6, width * .7)), Radius = width * .43 },
        "trunk" => new() { Shape = "circle", Solid = true, Width = .5, Depth = .5, Radius = Math.Clamp(width * .07, .2, .8) },
        "round" => new() { Shape = "circle", Solid = true, Width = width * .6, Depth = width * .6, Radius = width * .3 },
        "roof" => new() { Shape = "box", Solid = false, Roof = true, Width = width * .9, Depth = Math.Max(.5, width * .55), Radius = width * .45 },
        _ => null
    };
    /// <summary>Depth-sort key: the ground line of the drawn image.</summary>
    public static double SortZ(string? kind, double z, double height) => kind is "npc" or "spawn" ? z : z + height / 2;

    /// <summary>Flowers, ferns and ground cover are walkable even inside a group that usually blocks.</summary>
    public static bool Walkable(string id) =>
        !id.Contains("planter", StringComparison.OrdinalIgnoreCase) && WalkableParts.Any(part => id.Contains(part, StringComparison.OrdinalIgnoreCase));
    private static readonly string[] WalkableParts = ["flower", "daisies", "poppies", "cornflowers", "fern", "heather", "reeds", "pebbles", "mushroom", "fly_agaric", "branches", "grass", "pine_needles", "sedge_marsh",
        "matter_v1_ore_", "matter_v1_ingot_", "matter_v1_icon_", "matter_v1_campfire_", "matter_v1_torch_wall", "_broken", "interiors_v1_window_in", "interiors_v1_door_in", "interiors_v1_candle"];
}
