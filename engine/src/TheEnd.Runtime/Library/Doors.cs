using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>A door standing in the world: where it is drawn, and what is behind it.</summary>
public sealed record WorldDoor(string PlacementId, string Name, DoorShape Shape, double Left, double Top, double Width, double Height, bool Locked, string? RoomId)
{
    public double Right => Left + Width;
    /// <summary>A door on top of a wall is this high above its place on the ground; and where one stands before it, when that is not just below it.</summary>
    public double Up { get; init; }
    public (double X, double Z)? Step { get; init; }
    public double Bottom => Top + Height;
    /// <summary>The threshold: the middle of the lower edge.</summary>
    public (double X, double Z) Foot => (Left + Width / 2, Bottom + Up);
    /// <summary>One may simply walk in.</summary>
    public bool Open => !Locked && RoomId is not null;
    public bool Hit(double x, double z, double around = .25) => x >= Left - around && x <= Right + around && z >= Top - around && z <= Bottom + around;
}

/// <summary>
/// Where the door is on a picture. The houses of the library are marked here by eye; the author's own mark in the project comes first.
/// The shares are of the picture without its empty margin, as with the windows of <see cref="NightLights"/>.
/// </summary>
public static class Doors
{
    private static DoorShape Mark(double x, double y, double width, double height, string arch, string hinge) => new() { PictureId = "-", X = x, Y = y, Width = width, Height = height, Arch = arch, Hinge = hinge };
    private static readonly IReadOnlyDictionary<string, DoorShape> Table = new Dictionary<string, DoorShape>(StringComparer.Ordinal)
    {
        ["village_v1_bath_house"] = Mark(.245, .575, .145, .225, "flat", "none"),
        ["village_v1_bookshop"] = Mark(.655, .6, .095, .235, "round", "right"),
        ["village_v1_dwarven_home"] = Mark(.225, .465, .165, .255, "round", "left"),
        ["village_v1_elf_home"] = Mark(.28, .65, .105, .205, "pointed", "left"),
        ["village_v1_fisher_home"] = Mark(.343, .445, .085, .185, "flat", "right"),
        ["village_v1_general_store"] = Mark(.585, .65, .095, .18, "round", "right"),
        ["village_v1_gnome_home"] = Mark(.292, .51, .18, .325, "circle", "right"),
        ["village_v1_guest_cottage"] = Mark(.275, .6, .078, .165, "round", "left"),
        ["village_v1_guild_hall"] = Mark(.293, .595, .153, .255, "round", "both"),
        ["village_v1_herbalist_shop"] = Mark(.585, .665, .1, .175, "round", "left"),
        ["village_v1_jeweler_shop"] = Mark(.3, .61, .068, .2, "pointed", "left"),
        ["village_v1_merchant_home"] = Mark(.605, .775, .09, .14, "round", "left"),
        ["village_v1_orchard_home"] = Mark(.28, .6, .085, .2, "round", "right"),
        ["village_v1_potion_shop"] = Mark(.216, .7, .128, .165, "round", "right"),
        ["village_v1_produce_shop"] = Mark(.668, .62, .07, .21, "round", "left"),
        ["village_v1_scholar_home"] = Mark(.346, .65, .08, .195, "round", "left"),
        ["village_v1_small_inn"] = Mark(.555, .685, .145, .175, "round", "both"),
        ["village_v1_stone_home"] = Mark(.402, .645, .102, .21, "round", "left"),
        ["village_v1_tailor_shop"] = Mark(.165, .645, .092, .245, "round", "right"),
        ["village_v1_tea_house"] = Mark(.572, .635, .112, .24, "round", "right"),
        ["village_v1_thatch_cottage"] = Mark(.308, .615, .103, .215, "round", "left"),
        ["village_v1_timber_home"] = Mark(.555, .737, .087, .152, "round", "left"),
        ["village_v1_town_library"] = Mark(.56, .66, .125, .25, "round", "none"),
        ["settlement_seed_store"] = Mark(.322, .47, .145, .195, "flat", "none"),
        ["settlement_blacksmith_house"] = Mark(.732, .613, .072, .183, "flat", "right"),
        ["market_v1_granary"] = Mark(.187, .405, .14, .3, "flat", "left"),
        ["quest_lorik_buried_house"] = Mark(.34, .55, .09, .2, "round", "left"),
        ["interiors_v1_cave_entrance"] = Mark(.27, .27, .45, .73, "round", "none"),
        ["interiors_v1_door_in"] = Mark(.08, .03, .84, .95, "round", "right"),
        ["telfaren_v1_telfaren_sandstone_house"] = Mark(.285, .575, .12, .225, "round", "left"),
        ["telfaren_v1_telfaren_oasis_caravanserai"] = Mark(.15, .6, .15, .2, "round", "none"),
        ["telfaren_v1_telfaren_mud_hut"] = Mark(.17, .53, .125, .315, "round", "left"),
        ["telfaren_v1_telfaren_nomad_tent"] = Mark(.245, .42, .2, .36, "round", "none"),
        ["telfaren_v1_artalon_forge_citadel"] = Mark(.268, .565, .132, .215, "round", "left"),
        ["village_v1_weaver_home"] = Mark(.278, .69, .084, .185, "round", "left"),
        // The second village and the smithies.
        ["village_v2_poor_shack_thatch"] = Mark(.235, .61, .11, .195, "flat", "left"),
        ["village_v2_poor_shack_plank"] = Mark(.23, .605, .12, .265, "flat", "left"),
        ["village_v2_peasant_house_thatch"] = Mark(.305, .605, .12, .245, "round", "left"),
        ["village_v2_peasant_house_shingle"] = Mark(.275, .64, .1, .22, "round", "left"),
        ["village_v2_peasant_house_terracotta"] = Mark(.32, .615, .12, .25, "flat", "left"),
        ["village_v2_merchant_shop"] = Mark(.655, .665, .09, .258, "flat", "left"),
        ["village_v2_guild_hall_warriors"] = Mark(.26, .635, .14, .185, "round", "both"),
        ["village_v2_guild_hall_craft"] = Mark(.225, .672, .15, .208, "round", "both"),
        ["village_v2_magic_school"] = Mark(.215, .755, .08, .12, "round", "right"),
        ["village_v2_warehouse"] = Mark(.2, .57, .18, .295, "round", "both"),
        ["village_v2_barn"] = Mark(.235, .615, .205, .31, "flat", "both"),
        ["village_v2_tavern_village"] = Mark(.28, .7, .095, .15, "flat", "right"),
        ["village_v2_tavern_roadside"] = Mark(.2, .635, .1, .215, "round", "left"),
        ["village_v2_tavern_grand"] = Mark(.25, .708, .105, .167, "round", "both"),
        ["smith_v1_village_smithy"] = Mark(.28, .62, .09, .17, "flat", "left"),
        ["smith_v1_army_smithy"] = Mark(.15, .73, .12, .205, "round", "both"),
    };

    /// <summary>Where the stairs to the door begin, shares of the picture: only for houses whose stairs run aside, so the way in is not just below the door.</summary>
    private static readonly IReadOnlyDictionary<string, (double X, double Y)> Stairs = new Dictionary<string, (double, double)>(StringComparer.Ordinal)
    {
        ["settlement_seed_store"] = (.2, .9), ["market_v1_granary"] = (.15, .99), ["village_v1_fisher_home"] = (.07, .89), ["village_v1_guest_cottage"] = (.13, .95),
        ["village_v2_guild_hall_warriors"] = (.18, .95), ["village_v2_guild_hall_craft"] = (.2, .96), ["village_v2_magic_school"] = (.17, .96), ["village_v2_tavern_village"] = (.15, .95), ["village_v2_tavern_grand"] = (.21, .96), ["smith_v1_village_smithy"] = (.2, .96),
    };
    /// <summary>A wall seen aslant: by what share of the mark's height the right side of the door stands lower than the left (less than nothing: higher).</summary>
    private static readonly IReadOnlyDictionary<string, double> Slopes = new Dictionary<string, double>(StringComparer.Ordinal)
    {
        ["village_v2_poor_shack_thatch"] = .144, ["village_v2_poor_shack_plank"] = .125, ["village_v2_peasant_house_thatch"] = .122, ["village_v2_peasant_house_shingle"] = .114,
        ["village_v2_peasant_house_terracotta"] = .14, ["village_v2_merchant_shop"] = -.124, ["village_v2_guild_hall_warriors"] = .162, ["village_v2_guild_hall_craft"] = .135,
        ["village_v2_warehouse"] = .169, ["village_v2_barn"] = .194, ["village_v2_tavern_village"] = .133, ["village_v2_tavern_roadside"] = .14,
        ["settlement_blacksmith_house"] = -.16, ["village_v2_tavern_grand"] = .132, ["smith_v1_village_smithy"] = .165, ["smith_v1_army_smithy"] = .171,
    };
    public static double SlopeOf(string pictureId) => Slopes.GetValueOrDefault(pictureId);
    /// <summary>The name a picture is known by: of the library, or of the author's own file.</summary>
    public static string PictureOf(ProjectDocument project, WorldPlacement placement, PrefabComponents components) =>
        NightLights.LibraryId(project, placement, components) ?? "asset:" + (components.Graphics?.AssetId ?? placement.AssetId);
    /// <summary>The mark the library itself gives, for those who only have the picture.</summary>
    public static DoorShape? Known(string pictureId) => Table.TryGetValue(pictureId, out var mark) ? mark with { PictureId = pictureId } : null;
    public static DoorShape? ShapeOf(ProjectDocument project, string pictureId) => project.DoorShapes.Find(d => d.PictureId == pictureId) ?? Known(pictureId);

    /// <summary>The door of an object, or null. A turned house has none: its door would no longer stand upright. A door nobody spoke of is locked.</summary>
    public static WorldDoor? Of(ProjectDocument project, WorldPlacement p, PrefabComponents components)
    {
        if (p.Kind is "npc" or "spawn" || p.Visible == false || Math.Abs(p.Rotation) > .01 || ShapeOf(project, PictureOf(project, p, components)) is not { } shape) return null;
        var own = p.Overrides?.Door; var x = p.FlipX == true ? 1 - shape.X - shape.Width : shape.X;
        return new(p.Id, p.Name ?? "Дверь", shape, p.X + (x - .5) * p.Width, p.Z + (shape.Y - .5) * p.Height, shape.Width * p.Width, shape.Height * p.Height, own?.Locked ?? true, own?.RoomId)
            { Step = Stairs.TryGetValue(shape.PictureId, out var foot) ? (p.X + ((p.FlipX == true ? 1 - foot.X : foot.X) - .5) * p.Width, p.Z + (foot.Y - .5) * p.Height) : null };
    }
    public static List<WorldDoor> All(ProjectDocument project)
    {
        var prefabs = project.Prefabs.ToDictionary(p => p.Id, StringComparer.Ordinal); var found = new List<WorldDoor>();
        foreach (var p in project.Placements)
            if (Of(project, p, ProjectPresentation.ResolveComponents(p, p.PrefabId is { } id ? prefabs.GetValueOrDefault(id) : null)) is { } door) found.Add(door);
        found.AddRange(WallTops.DoorsOf(project)); return found;
    }
}
