using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;

namespace TheEnd.Runtime.Library;

public enum LightKind { Window, Lamp, Fire, Rune }
/// <summary>A place on a library picture that shines: shares of the picture from its left top corner; <see cref="Wide"/> is half the width of a long shop window.</summary>
public readonly record struct LightSpot(double X, double Y, double Wide, LightKind Kind);
/// <summary>A light standing in the world. <see cref="Seed"/> tells one from another: windows go out at different hours, fires flicker apart.</summary>
/// <summary>Where a flame burns on a picture (shares of it), its height in shares of the picture's width, and whether it burns without the author asking.</summary>
public readonly record struct FlameSpot(double X, double Y, double Height, bool Lit);
public sealed record WorldLight(string PlacementId, double X, double Z, double Wide, double Radius, LightKind Kind, uint Seed, (double R, double G, double B) Color)
{
    /// <summary>Metres of a drawn flame; 0 when the light has none.</summary>
    public double Flame { get; init; }
}

/// <summary>What shines at night and when: lamps and fires from dusk to dawn, windows until their people go to bed. Data only, the window draws it.</summary>
public static class NightLights
{
    private static readonly (double, double, double) Warm = (1, .80, .50), Candle = (1, .76, .42), Flame = (1, .62, .30), Violet = (.66, .46, 1);
    public static (double R, double G, double B) ColorOf(LightKind kind) => kind switch { LightKind.Window => Candle, LightKind.Fire => Flame, LightKind.Rune => Violet, _ => Warm };
    /// <summary>Metres the light reaches.</summary>
    public static double RadiusOf(LightKind kind) => kind switch { LightKind.Window => 1.9, LightKind.Fire => 7.5, LightKind.Rune => 7, _ => 6 };

    /// <summary>How much the world needs light: 0 by day, 1 in the dark. A heavy rain by day is not dark enough for lamps.</summary>
    public static double Dusk(double hour, double rain = 0)
    {
        var (r, g, b) = DayLight.At(hour, rain); return Math.Clamp((.80 - (r * .3 + g * .6 + b * .1)) / .28, 0, 1);
    }
    /// <summary>How strongly a light shines at an hour, 0..1.</summary>
    public static double Strength(LightKind kind, uint seed, double hour, double rain = 0)
    {
        var dusk = Dusk(hour, rain); if (dusk <= 0 || kind != LightKind.Window) return dusk;
        double share = seed % 1000 / 1000.0, other = seed / 1000 % 1000 / 1000.0;
        if (other < .1) return dusk; // somebody never sleeps
        // To bed between ten in the evening and one at night; a third gets up before the sun.
        var evening = hour > 12 ? hour : hour + 24; var bed = 22 + share * 3;
        if (evening < bed) return dusk * Math.Clamp((bed - evening) * 20, 0, 1);
        return hour < 12 && other > .65 && hour > 4.2 + share ? dusk : 0;
    }

    /// <summary>The library picture behind a placement, or null for one that did not come from the library.</summary>
    public static string? LibraryId(ProjectDocument project, WorldPlacement placement, PrefabComponents components)
    {
        var asset = components.Graphics?.AssetId ?? placement.AssetId;
        if (project.ComposerImports.FirstOrDefault(i => i.AtlasAssetId == asset) is { } import) return import.SourceAssetId;
        return placement.PrefabId is { } prefab && prefab.StartsWith("prefab-lib-", StringComparison.Ordinal) ? prefab["prefab-lib-".Length..] : null;
    }
    /// <summary>The flame of a torch, a brazier or a campfire; null for what does not burn. From docs/MATTER_FIRE_HANDOFF.ru.md.</summary>
    public static FlameSpot? FlameOf(string? libraryId) => libraryId switch
    {
        "matter_v1_torch_post" => new(31 / 63.0, 16 / 248.0, 1.5, true),
        "matter_v1_torch_wall" => new(146 / 176.0, 16 / 248.0, 1.1, true),
        "matter_v1_brazier" => new(126 / 248.0, 68 / 244.0, .95, true),
        "interiors_v1_hearth" => new(.5, .885, .3, true),
        "interiors_v1_candle" => new(.42, .1, .3, true),
        "matter_v1_campfire_unlit" => new(129 / 248.0, 104 / 185.0, 1.15, false),
        "matter_v1_campfire_coals" => new(124 / 248.0, 84 / 167.0, 0, false),
        _ => null
    };
    public static IReadOnlyList<LightSpot> Of(string? libraryId) => FlameOf(libraryId) is { Lit: true } burning ? [new(burning.X, burning.Y, 0, LightKind.Fire)] : libraryId is not null && Table.TryGetValue(libraryId, out var spots) ? spots : [];

    private static LightSpot[] Windows(params double[] xyWide)
    {
        var spots = new LightSpot[xyWide.Length / 3]; for (var i = 0; i < spots.Length; i++) spots[i] = new(xyWide[i * 3], xyWide[i * 3 + 1], xyWide[i * 3 + 2], LightKind.Window); return spots;
    }
    private static LightSpot[] One(LightKind kind, double x, double y) => [new(x, y, 0, kind)];
    // Marked by eye on the pictures of the library.
    private static readonly IReadOnlyDictionary<string, LightSpot[]> Table = new Dictionary<string, LightSpot[]>(StringComparer.Ordinal)
    {
        ["telfaren_landmarks_v1_aurelia_garden_temple"] = [.. Windows(.524, .413, 0, .674, .36, 0), .. One(LightKind.Lamp, .345, .53)],
        ["telfaren_landmarks_v1_drakkenholm_forge"] = [.. Windows(.135, .66, 0, .54, .833, 0, .742, .794, 0, .712, .492, 0, .84, .56, 0), .. One(LightKind.Fire, .32, .725)],
        ["telfaren_landmarks_v1_drakkenholm_gate"] = Windows(.142, .362, 0, .23, .372, 0, .657, .557, 0, .745, .583, 0, .824, .537, 0),
        ["telfaren_landmarks_v1_gildenfort_gate"] = [.. Windows(.19, .214, 0, .77, .5, 0, .81, .47, 0, .89, .39, 0, .93, .37, 0), .. One(LightKind.Lamp, .4, .64)],
        ["telfaren_landmarks_v1_gildenfort_palace"] = [.. Windows(.53, .242, 0, .67, .222, 0, .597, .464, 0, .64, .47, 0, .79, .56, 0, .83, .54, 0, .19, .377, 0, .874, .51, 0), .. One(LightKind.Lamp, .385, .64)],
        ["telfaren_landmarks_v1_harrowdell_lighthouse"] = [.. Windows(.296, .767, 0, .61, .852, 0, .35, .653, 0, .668, .485, 0), .. One(LightKind.Fire, .5, .16)],
        ["telfaren_landmarks_v1_knowledge_tower_base"] = [.. Windows(.363, .066, 0, .632, .07, 0, .37, .311, 0, .52, .27, 0), .. One(LightKind.Lamp, .373, .675)],
        ["telfaren_landmarks_v1_knowledge_tower_summit"] = One(LightKind.Lamp, .5, .52),
        ["telfaren_landmarks_v1_abyss_tower_base"] = One(LightKind.Rune, .56, .87),
        ["telfaren_landmarks_v1_abyss_tower_shaft"] = Windows(.33, .323, 0, .5, .338, 0, .667, .323, 0, .33, .653, 0, .5, .668, 0, .667, .653, 0, .162, .3, 0, .158, .63, 0),
        ["telfaren_landmarks_v1_abyss_tower_summit"] = One(LightKind.Rune, .5, .5),
        ["village_v1_thatch_cottage"] = Windows(0.385, 0.388, 0, 0.176, 0.681, 0, 0.546, 0.759, 0, 0.8, 0.703, 0),
        ["village_v1_timber_home"] = Windows(0.293, 0.383, 0, 0.238, 0.583, 0, 0.62, 0.6, 0, 0.764, 0.314, 0, 0.744, 0.815, 0),
        ["village_v1_stone_home"] = Windows(0.301, 0.337, 0, 0.199, 0.647, 0, 0.726, 0.687, 0, 0.675, 0.363, 0),
        ["village_v1_gnome_home"] = Windows(0.178, 0.673, 0, 0.636, 0.729, 0, 0.698, 0.349, 0),
        ["village_v1_elf_home"] = Windows(0.416, 0.397, 0, 0.21, 0.745, 0, 0.334, 0.731, 0, 0.511, 0.776, 0, 0.692, 0.782, 0, 0.763, 0.76, 0, 0.761, 0.491, 0),
        ["village_v1_dwarven_home"] = Windows(0.639, 0.337, 0, 0.658, 0.697, 0, 0.79, 0.653, 0),
        ["village_v1_fisher_home"] = Windows(0.391, 0.281, 0, 0.72, 0.344, 0, 0.514, 0.528, 0, 0.143, 0.476, 0, 0.826, 0.557, 0),
        ["village_v1_orchard_home"] = Windows(0.32, 0.329, 0, 0.723, 0.386, 0, 0.775, 0.671, 0),
        ["village_v1_weaver_home"] = Windows(0.329, 0.297, 0, 0.681, 0.327, 0, 0.678, 0.546, 0, 0.799, 0.573, 0, 0.775, 0.758, 0),
        ["village_v1_scholar_home"] = Windows(0.463, 0.434, 0, 0.08, 0.492, 0, 0.178, 0.475, 0, 0.744, 0.462, 0, 0.769, 0.682, 0.08, 0.11, 0.69, 0),
        ["village_v1_merchant_home"] = Windows(0.293, 0.288, 0, 0.223, 0.453, 0, 0.418, 0.485, 0, 0.294, 0.615, 0, 0.25, 0.759, 0, 0.374, 0.796, 0, 0.738, 0.417, 0, 0.823, 0.423, 0, 0.774, 0.605, 0, 0.802, 0.824, 0),
        ["village_v1_guest_cottage"] = Windows(0.321, 0.351, 0, 0.728, 0.444, 0, 0.486, 0.686, 0, 0.806, 0.669, 0, 0.185, 0.622, 0),
        ["village_v1_general_store"] = Windows(0.317, 0.417, 0, 0.624, 0.418, 0, 0.321, 0.739, 0.143, 0.846, 0.717, 0),
        ["village_v1_potion_shop"] = Windows(0.179, 0.253, 0, 0.268, 0.416, 0, 0.215, 0.524, 0, 0.66, 0.526, 0, 0.603, 0.75, 0.122, 0.28, 0.751, 0),
        ["village_v1_bookshop"] = Windows(0.353, 0.322, 0, 0.773, 0.402, 0, 0.397, 0.704, 0.117, 0.72, 0.679, 0),
        ["village_v1_tea_house"] = Windows(0.372, 0.315, 0, 0.784, 0.389, 0, 0.308, 0.704, 0.14, 0.812, 0.692, 0),
        ["village_v1_herbalist_shop"] = Windows(0.324, 0.293, 0, 0.688, 0.372, 0, 0.317, 0.668, 0.084, 0.86, 0.678, 0),
        ["village_v1_tailor_shop"] = Windows(0.234, 0.405, 0, 0.667, 0.366, 0, 0.221, 0.714, 0, 0.401, 0.712, 0, 0.679, 0.721, 0.097),
        ["village_v1_jeweler_shop"] = Windows(0.32, 0.426, 0, 0.586, 0.358, 0, 0.821, 0.463, 0, 0.345, 0.671, 0, 0.633, 0.675, 0.117, 0.84, 0.643, 0, 0.217, 0.652, 0),
        ["village_v1_produce_shop"] = Windows(0.33, 0.371, 0, 0.707, 0.344, 0, 0.387, 0.605, 0.15, 0.829, 0.686, 0),
        ["village_v1_small_inn"] = Windows(0.204, 0.438, 0, 0.326, 0.465, 0, 0.707, 0.432, 0, 0.218, 0.72, 0, 0.352, 0.736, 0),
        ["village_v1_guild_hall"] = Windows(0.635, 0.315, 0, 0.224, 0.521, 0, 0.449, 0.497, 0, 0.555, 0.553, 0, 0.876, 0.525, 0, 0.161, 0.77, 0, 0.551, 0.753, 0, 0.738, 0.757, 0, 0.888, 0.786, 0, 0.547, 0.946, 0, 0.781, 0.939, 0),
        ["village_v1_town_library"] = Windows(0.172, 0.457, 0, 0.242, 0.462, 0, 0.404, 0.462, 0, 0.62, 0.443, 0, 0.857, 0.414, 0, 0.158, 0.6, 0, 0.398, 0.628, 0, 0.846, 0.534, 0, 0.176, 0.803, 0, 0.392, 0.811, 0, 0.632, 0.743, 0.069, 0.813, 0.732, 0),
        ["village_v1_bath_house"] = Windows(0.508, 0.327, 0, 0.698, 0.315, 0, 0.3, 0.667, 0.1, 0.621, 0.769, 0, 0.77, 0.76, 0),
        ["village_v2_poor_shack_thatch"] = Windows(.725, .665, 0),
        ["village_v2_poor_shack_plank"] = Windows(.705, .665, 0),
        ["village_v2_peasant_house_thatch"] = Windows(.372, .37, 0, .713, .35, 0, .178, .655, 0, .543, .745, 0, .815, .73, 0),
        ["village_v2_peasant_house_shingle"] = Windows(.322, .37, 0, .18, .675, 0, .49, .755, 0, .7, .72, 0, .838, .655, 0),
        ["village_v2_peasant_house_terracotta"] = Windows(.327, .367, 0, .213, .655, 0, .647, .715, 0),
        ["village_v2_merchant_shop"] = Windows(.272, .32, 0, .725, .455, 0),
        ["village_v2_guild_hall_warriors"] = Windows(.24, .445, 0, .412, .465, 0, .698, .462, 0, .658, .255, 0, .69, .71, 0, .813, .66, 0, .873, .33, 0),
        ["village_v2_guild_hall_craft"] = Windows(.22, .47, 0, .28, .48, 0, .637, .265, 0, .638, .53, 0, .842, .5, 0, .65, .79, 0, .805, .735, 0),
        ["village_v2_magic_school"] = Windows(.395, .46, 0, .583, .39, 0, .643, .585, 0, .13, .305, 0, .568, .805, 0, .625, .81, 0, .843, .6, 0, .787, .81, 0, .862, .76, 0),
        ["village_v2_warehouse"] = Windows(.655, .565, 0, .813, .5, 0),
        ["village_v2_barn"] = Windows(.708, .705, 0, .862, .61, 0, .325, .335, 0),
        ["village_v2_tavern_village"] = [.. Windows(.338, .275, 0, .253, .455, 0, .42, .487, 0, .692, .497, 0, .815, .458, 0, .727, .265, 0, .473, .762, 0, .673, .75, 0, .79, .695, 0), new(.213, .71, 0, LightKind.Lamp)],
        ["village_v2_tavern_roadside"] = [.. Windows(.248, .44, 0, .568, .425, 0, .782, .34, 0, .52, .725, 0), new(.645, .715, 0, LightKind.Lamp), new(.777, .64, 0, LightKind.Lamp), new(.89, .595, 0, LightKind.Lamp)],
        ["village_v2_tavern_grand"] = [.. Windows(.262, .405, 0, .473, .265, 0, .66, .41, 0, .617, .59, 0, .832, .575, 0, .878, .565, 0, .147, .705, 0, .772, .815, 0, .845, .785, 0), new(.178, .735, 0, LightKind.Lamp), new(.385, .785, 0, LightKind.Lamp)],
        ["smith_v1_village_smithy"] = Windows(.495, .665, 0),
        ["smith_v1_army_smithy"] = [.. Windows(.21, .622, 0, .548, .492, 0, .455, .81, 0), new(.727, .765, 0, LightKind.Fire)],
        ["village_v1_lantern_post"] = One(LightKind.Lamp, 0.793, 0.548),
        ["village_v1_market_cart"] = One(LightKind.Lamp, 0.21, 0.32),
        ["telfaren_v1_telfaren_sandstone_house"] = Windows(.557, .69, 0, .835, .665, 0),
        ["telfaren_v1_telfaren_oasis_caravanserai"] = [new(.3, .365, 0, LightKind.Window), new(.055, .625, 0, LightKind.Lamp), new(.285, .695, 0, LightKind.Lamp), new(.47, .37, 0, LightKind.Lamp), new(.72, .675, 0, LightKind.Lamp)],
        ["telfaren_v1_telfaren_mud_hut"] = Windows(.853, .53, 0),
        ["telfaren_v1_telfaren_nomad_tent"] = One(LightKind.Lamp, .474, .825),
        ["telfaren_v1_artalon_forge_citadel"] = One(LightKind.Fire, .845, .75),
        ["settlement_bakery"] = One(LightKind.Fire, 0.74, 0.57),
        ["settlement_fire_square"] = One(LightKind.Fire, 0.471, 0.704),
        ["metallurgy_forge_active"] = One(LightKind.Fire, 0.677, 0.573),
        ["metallurgy_charcoal_pit_burning"] = One(LightKind.Fire, .5, .5),
    };
}

/// <summary>Every light of a map by place, so a night costs what is on the screen.</summary>
public sealed class LightMap
{
    private const double Furthest = 60;
    private readonly ChunkGrid<WorldLight> grid = new(32); private readonly double reach;
    public int Count { get; }
    public LightMap(ProjectDocument project)
    {
        var prefabs = project.Prefabs.ToDictionary(p => p.Id, StringComparer.Ordinal);
        foreach (var p in project.Placements)
        {
            if (p.Kind is "npc" or "spawn" || p.Visible == false) continue;
            var components = ProjectPresentation.ResolveComponents(p, p.PrefabId is { } id ? prefabs.GetValueOrDefault(id) : null);
            foreach (var light in Lights(project, p, components)) { grid.Add(light, light.X, light.Z, 0); reach = Math.Max(reach, light.Radius + light.Wide); Count++; }
        }
    }
    /// <summary>The author's own light goes instead of what the picture has; switched off, the thing is dark.</summary>
    public static IEnumerable<WorldLight> Lights(ProjectDocument project, WorldPlacement p, PrefabComponents components)
    {
        var own = components.Light; if (own is { On: false }) yield break;
        var id = NightLights.LibraryId(project, p, components); var flame = NightLights.FlameOf(id);
        var spots = own is null ? NightLights.Of(id) : [new((flame?.X ?? .5) + (own.OffsetX ?? 0) / p.Width, (flame?.Y ?? .5) + (own.OffsetZ ?? 0) / p.Height, 0, own.Kind == "fire" ? LightKind.Fire : own.Kind == "window" ? LightKind.Window : LightKind.Lamp)];
        var (sin, cos) = Math.SinCos(p.Rotation * Math.PI / 180); uint seed = 2166136261; foreach (var c in p.Id) seed = (seed ^ c) * 16777619;
        for (var i = 0; i < spots.Count; i++)
        {
            var spot = spots[i]; double x = (spot.X - .5) * p.Width * (p.FlipX == true ? -1 : 1), z = (spot.Y - .5) * p.Height;
            var mixed = (seed ^ (uint)(i + 1)) * 2654435761; mixed ^= mixed >> 15;
            yield return new(p.Id, p.X + x * cos - z * sin, p.Z + x * sin + z * cos, spot.Wide * p.Width, Math.Min(Furthest, own?.Radius ?? NightLights.RadiusOf(spot.Kind)), spot.Kind, mixed,
                own?.Color is { Length: 7 } hex ? (Convert.ToInt32(hex[1..3], 16) / 255.0, Convert.ToInt32(hex[3..5], 16) / 255.0, Convert.ToInt32(hex[5..7], 16) / 255.0) : NightLights.ColorOf(spot.Kind)) { Flame = spot.Kind == LightKind.Fire ? (flame?.Height ?? 0) * p.Width : 0 };
        }
    }
    /// <summary>Lights that may touch a rectangle.</summary>
    public IEnumerable<WorldLight> In(double left, double top, double right, double bottom)
    {
        if (Count == 0) yield break;
        double x = (left + right) / 2, z = (top + bottom) / 2, r = Math.Max(right - left, bottom - top) / 2 + reach;
        foreach (var light in grid.Near(x, z, r))
        {
            var far = light.Radius + light.Wide;
            if (light.X + far > left && light.X - far < right && light.Z + far > top && light.Z - far < bottom) yield return light;
        }
    }
}
