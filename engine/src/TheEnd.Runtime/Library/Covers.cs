using System.Text.Json;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;

namespace TheEnd.Runtime.Library;

/// <summary>One kind of thing that grows in a cover: a library picture, its usual height (m) and the picture's width to height.</summary>
public sealed record CoverPlant(string LibraryId, double Height, double Aspect, string Group = "trees")
{
    public bool Mountain => Group == "mountains";
    internal bool HasLargeMountainArt { get; init; }
    /// <summary>A part of a <see cref="MountainKit"/>: always as large as it is drawn.</summary>
    public bool Kit { get; init; }
    /// <summary>
    /// The usual height of the whole picture in a forest. A tree's <see cref="Height"/> is what is seen above the ground (its roots are buried),
    /// and even the smallest of its kind keeps the law <see cref="WorldLaw.TreePlayers"/>.
    /// </summary>
    public double Stand => Group == "trees" ? Math.Max(Height, WorldLaw.TreePlayers * WorldLaw.ChibiHeight / TerrainCovers.Smallest) / Base.Ground : Height;
    /// <summary>What can be gathered here: "berries", "flowers" or "mushrooms"; null when there is nothing to take.</summary>
    public string? Yield { get; } = YieldOf(LibraryId);
    /// <summary>The outline of a mountain, for the rules.</summary>
    internal MountainShape? Shape { get; } = MountainShape.Of(LibraryId);
    /// <summary>Where the picture goes into the ground.</summary>
    public CoverBase Base { get; } = CoverRoots.Of(LibraryId, Group);
    internal static string? YieldOf(string id)
    {
        bool Has(params string[] parts) => parts.Any(part => id.Contains(part, StringComparison.Ordinal));
        return Has("raspberry", "blackberry", "blueberry", "bilberry", "currant", "elder", "rosehip", "hawthorn_bush", "juniper_bush") ? "berries"
            : Has("flower", "daisies", "poppies") ? "flowers" : Has("mushroom", "fly_agaric") ? "mushrooms" : null;
    }
}
/// <summary>A layer of a cover: about one plant for every square of this side (m), a share of the squares left empty.</summary>
public sealed record CoverRow(double Spacing, double Density, params CoverPlant[] Plants)
{
    /// <summary>The size of a patch (m) for what grows in patches, mostly one kind in each: a meadow of poppies, a raspberry thicket. 0: everywhere alike.</summary>
    public double Patch { get; init; }
    /// <summary>Above 0 the patches are few, with bare ground between them, and all such rows of a brush share them: the rarer row stands in the middle.</summary>
    public double Rare { get; init; }
    /// <summary>For a layer of a <see cref="MountainKit"/>: its spacing in life, so that a layer spread for the far view knows how much larger it is. 0: an ordinary layer.</summary>
    internal double Life { get; init; }
}

/// <summary>What each forest and mountain brush consists of. The brush itself is a <see cref="TerrainMaterial"/> of kind "forest" or "mountain".</summary>
public static class TerrainCovers
{
    public const string None = "cover_erase";
    private static CoverPlant Tree(string id, double aspect, double height = 5.6) => new((id.StartsWith("tree_", StringComparison.Ordinal) ? "composer_" : "nature_v1_") + id, height, aspect);
    private static CoverPlant Bush(string id, double aspect) => new("nature_v1_" + id, 1.45, aspect, "bushes");
    private static CoverPlant Range(string id, double aspect, double height) =>
        new("nature_v1_" + id + "_range", height, aspect, "mountains") { HasLargeMountainArt = true };
    private static readonly CoverPlant Oak = Tree("tree_oak", .865), Pine = Tree("tree_pine", .648), Birch = Tree("tree_birch", .563), Elm = Tree("elm", 1.102), Maple = Tree("maple", 1.089), Autumn = Tree("maple_autumn", 1.109),
        Aspen = Tree("aspen", .591), Willow = Tree("willow", 1.097), Poplar = Tree("poplar", .348, 7), Alder = Tree("alder", .951), Rowan = Tree("rowan", .982), Chestnut = Tree("chestnut", .95), Apple = Tree("apple", 1.091), Cherry = Tree("cherry", 1.1),
        Spruce = Tree("spruce", .725, 6.5), Fir = Tree("fir", .661, 6.5), Larch = Tree("larch", .817), Cedar = Tree("cedar", 1.103), Juniper = Tree("juniper_tree", 1.1), Dead = Tree("dead_tree", .939), SnowSpruce = Tree("snow_spruce", .66, 6.2);
    private static readonly CoverPlant Fern = Bush("fern", 1.13), Hazel = Bush("hazel", 1.1), Heather = Bush("heather", 1.53), Scrub = Bush("dry_scrub", 1.24), SnowBush = Bush("snow_bush", 1.23), Rosehip = Bush("rosehip", 1.08);
    private const string BrushPackPrefix = "nature_v2_";
    private static readonly IReadOnlyDictionary<string, CoverPlant> BrushPlants = ReadBrushPlants();
    private static Dictionary<string, CoverPlant> ReadBrushPlants()
    {
        using var stream = typeof(TerrainCovers).Assembly.GetManifestResourceStream("NatureBrushPack.json")!;
        using var document = JsonDocument.Parse(stream);
        return document.RootElement.GetProperty("assets").EnumerateArray().ToDictionary(a => a.GetProperty("id").GetString()![BrushPackPrefix.Length..], a =>
        {
            var rect = a.GetProperty("sourceRect");
            var width = rect[2].GetInt32();
            var group = a.GetProperty("group").GetString()!;
            return new CoverPlant(a.GetProperty("id").GetString()!, a.GetProperty("coverHeight").GetDouble(),
                (double)width / rect[3].GetInt32(), group) { HasLargeMountainArt = group == "mountains" && width >= 1500 };
        }, StringComparer.Ordinal);
    }

    private static CoverPlant[] Mix(CoverPlant[] original, params string[] added) => [.. original, .. added.Select(id => BrushPlants[id])];
    private static CoverRow Decor(params string[] ids) => new(11, .38, Mix([], ids));
    private static CoverPlant Small(string id, double aspect, double height, string group = "props") => new("nature_v1_" + id, height, aspect, group);
    private static readonly CoverPlant Daisies = Small("daisies", 1.111, .75), Poppies = Small("poppies", 1.091, .85), Cornflowers = Small("cornflowers", 1.11, .8), Wildflowers = Small("wildflowers", 1.534, .6),
        Mushrooms = Small("mushrooms", 1.148, .45), FlyAgaric = Small("fly_agaric", .968, .5), Reeds = Small("reeds", .9, 1.2), Pebbles = Small("pebbles", 2.031, .4), Branches = Small("branches", 1.948, .4),
        Stump = Small("stump", 1.285, .95), OldStump = Small("old_stump", 1.121, 1.15), FallenLog = Small("fallen_log", 1.635, .95), MossLog = Small("moss_log", 1.49, .95), HollowLog = Small("hollow_log", 1.551, .95), BirchLog = Small("birch_log", 1.546, .9),
        Raspberry = Small("raspberry", .932, 1.4, "bushes"), Blackberry = Small("blackberry", 1.525, 1.1, "bushes"), Blueberry = Small("blueberry", 1.072, .95, "bushes"), Currant = Small("currant", 1.1, 1.25, "bushes"), Elder = Small("elder", 1.092, 1.8, "bushes"), JuniperBush = Small("juniper_bush", 1.789, .95, "bushes");
    /// <summary>Flowers in meadows: thick where a patch is, nothing between.</summary>
    private static CoverRow Meadow(double density, params CoverPlant[] plants) => new(1.6, density, plants) { Patch = 20 };
    private static CoverRow Berries(double density, params CoverPlant[] plants) => new(5, density, plants) { Patch = 34 };
    private static CoverRow Fungi(params CoverPlant[] plants) => new(3, .4, plants) { Patch = 12 };
    private static CoverRow Wood(double density, params CoverPlant[] plants) => new(10, density, plants);
    private static CoverPlant Pack(string id) => BrushPlants[id];
    /// <summary>Metres of a big mountain. A picture is drawn big only when it has enough points for it: the smaller ones stand as foothills.</summary>
    internal const double Big = 34;
    private static CoverRow[] Mountains(CoverPlant[] plants)
    {
        var large = plants.Where(plant => plant.HasLargeMountainArt).Select(plant => plant with { Height = Math.Min(plant.Height, Big) }).ToArray();
        var foothills = plants.Select(plant => plant with
        {
            Height = plant.LibraryId.StartsWith(BrushPackPrefix, StringComparison.Ordinal) ? Math.Min(10.5, 22 / plant.Aspect) : 12
        }).ToArray();
        return [new(27, .97, large), new(15, .4, foothills)];
    }

    /// <summary>Rocky ground: a few groups with bare land between them. Large rocks in the middle, then middling ones and slabs, rubble at the edge.</summary>
    private static CoverRow[] RockField(string colour)
    {
        CoverPlant[] Of(params string[] parts) => [.. RockParts.Where(p => parts.Contains(p.Part) && p.Colour == colour).Select(p => p.Plant)];
        return [new(9, .8, Of("big", "fang")) { Patch = 34, Rare = .3 }, new(5, .5, Of("mid", "slab")) { Patch = 34, Rare = .23 }, new(3, .5, Of("small", "pile")) { Patch = 34, Rare = .17 },
            new(5, .4, Of("scree", "edge")) { Patch = 34, Rare = .1 }, new(17, .22, [.. Of("crack"), .. RockParts.Where(p => p.Part is "dry_bush").Select(p => p.Plant)]), new(60, .35, [.. RockParts.Where(p => p.Part is "ribs" or "relic").Select(p => p.Plant)])];
    }
    internal const string RockPack = "rock-field-v1";
    private static readonly (string Colour, string Part, CoverPlant Plant)[] RockParts = ReadRocks();
    private static (string, string, CoverPlant)[] ReadRocks()
    {
        using var stream = typeof(TerrainCovers).Assembly.GetManifestResourceStream("RockField.json")!; using var document = JsonDocument.Parse(stream);
        return [.. document.RootElement.GetProperty("assets").EnumerateArray().Where(a => a.GetProperty("part").GetString() != "ground").Select(a =>
        {
            var rect = a.GetProperty("sourceRect"); double width = rect[2].GetInt32(), height = rect[3].GetInt32(); var part = a.GetProperty("part").GetString()!; var key = a.GetProperty("key").GetString()!;
            return (key[..key.IndexOf('_')], part, new CoverPlant(a.GetProperty("id").GetString()!, height / a.GetProperty("pixelsPerMetre").GetDouble(), width / height, RockGroup(part)));
        })];
    }
    /// <summary>What a part of the rocky ground is by the law of the world: rocks stop, rubble and cracks are walked over.</summary>
    internal static string RockGroup(string part) => part switch { "big" or "fang" or "mid" or "slab" => "stones", "scree" or "edge" or "crack" => Flat, "dry_bush" => "bushes", _ => "props" };

    // Tel'faren: the plants of the lore and the pictures of the desert.
    private static CoverPlant Lore(string id, double aspect, double height, string group = "trees") => new("pic_" + id, height, aspect, group);
    private static CoverPlant Desert(string id, double aspect, double height, string group = Flat) => new("telfaren_desert_v1_" + id, height, aspect, group);
    /// <summary>Lies on the ground, as a dune does: one walks over it, and it is seen from afar.</summary>
    internal const string Flat = "flat";
    /// <summary>Whether this is sand itself, a dune or ripples: it is of the ground it lies on, so it takes that ground's colour.</summary>
    internal static bool IsSand(string id) => id.StartsWith("telfaren_desert_v1_dune_", StringComparison.Ordinal) || id.StartsWith("telfaren_desert_v1_sand_", StringComparison.Ordinal);
    /// <summary>What the sand pictures, painted in the tone of the pale bone sand (190, 150, 112), are multiplied by to look made of another ground. None is above <see cref="Salt"/>.</summary>
    internal static (float R, float G, float B) SandOn(string? ground) => ground switch
    {
        "desert" => (.89f, .75f, .61f), "redclay" => (.70f, .48f, .45f), "redstone" => (.60f, .42f, .43f), "rocksand" => (.70f, .54f, .50f), "duskdesert" => (.59f, .44f, .45f),
        "steppe" => (1, .94f, .60f), "ashstone" => (.55f, .60f, .72f), "basalt" => (.40f, .38f, .50f), "dirt" => (.80f, .70f, .60f), "saltflat" => Salt, _ => (1, 1, 1)
    };
    // The palest ground. A drawn colour can only be made darker, so the sand pictures are kept in this tone and darkened for every other ground.
    private static readonly (float R, float G, float B) Salt = (1, 1.12f, 1.36f);
    internal static (float R, float G, float B) SandTint(string? ground) { var (r, g, b) = SandOn(ground); return (r / Salt.R, g / Salt.G, b / Salt.B); }
    /// <summary>Makes a sand picture (RGBA) as pale as salt, for <see cref="CoverItem.Tint"/> to colour; any other picture stays as it is.</summary>
    public static void Whiten(string id, byte[] rgba)
    {
        if (!IsSand(id)) return;
        for (var i = 0; i < rgba.Length; i += 4) { rgba[i] = (byte)Math.Min(255, rgba[i] * Salt.R + .5f); rgba[i + 1] = (byte)Math.Min(255, rgba[i + 1] * Salt.G + .5f); rgba[i + 2] = (byte)Math.Min(255, rgba[i + 2] * Salt.B + .5f); }
    }
    private static readonly CoverPlant RainPalm = Lore("tree_rain_palm", .667, 8), SaharaShade = Lore("tree_sahara_shade", 1.49, 5.6), SandLord = Lore("tree_sand_lord", 1.049, 7.4), Thorn = Lore("tree_thorntrunk", .66, 6), BloodRoot = Lore("tree_blood_root", .811, 6.4),
        Sunflame = Lore("tree_sunflame", 1.095, 6.4), Tarhol = Lore("tree_tarhol_fire", .947, 7), FlameVortex = Lore("tree_flame_vortex", .831, 6.4),
        Kalendra = Lore("plant_kalendra", .938, .8, "props"), Silidora = Lore("plant_silidora", .691, .9, "props"), Artanvaar = Lore("plant_artanvaar", .879, .8, "props"), Cinderwort = Lore("plant_cinderwort", .805, .8, "props"), WeepGrass = Lore("plant_weep_grass", .848, .9, "props"),
        Flameseed = Lore("bush_flameseed", .98, 1.5, "bushes"), Agave = Desert("desert_agave", 1.1642, 1.1, "bushes"), DesertScrub = Desert("desert_scrub", 1.2062, 1.5, "bushes"),
        Saguaro = Desert("cactus_saguaro", .6306, 3.6, "cactus"), Columnar = Desert("cactus_columnar", .6760, 3.2, "cactus"), Pricklypear = Desert("cactus_pricklypear", 1.1273, 1.9, "cactus"), Barrel = Desert("cactus_barrel", 1.0600, 1.3, "cactus"), MoonCactus = Lore("cactus_moon_cactus", .977, 1.3, "cactus"), PozhenCactus = Lore("cactus_pozhen_cactus", 1.274, 1.1, "cactus"),
        DuneCrescent = Desert("dune_crescent", 2.5871, 6), DuneRidge = Desert("dune_ridge_s", 2.9945, 5.4), DuneMound = Desert("dune_mound", 2.1198, 6), DuneWaves = Desert("dune_twin_wave", 3.1176, 5), Ripples = Desert("sand_ripples", 1.3047, 4), CrackedClay = Desert("sand_cracked_clay", 1.3082, 4), SandPebbles = Desert("sand_pebbles", 1.4127, 2.2), DryGrass = Desert("sand_dry_grass", 1.3867, 1.7), BeastBones = Desert("sand_beast_bones", 1.5991, 3.4), BrokenPots = Desert("sand_broken_pots", 1.5897, 1.6),
        Sandstone = Lore("node_sandstone", 1.016, 5, "stones"), Rock = Lore("node_rock", 1.143, 3.4, "stones"), Basalt = Lore("node_basalt", 1.094, 3, "stones");

    public static readonly IReadOnlyDictionary<string, CoverRow[]> Rows = new Dictionary<string, CoverRow[]>(StringComparer.Ordinal)
    {
        ["forest_leaf"] = [new(4, .72, Mix([Oak, Elm, Maple, Birch, Alder, Chestnut, Aspen], "oak_ancient", "oak_young", "chestnut_shaggy", "birch_forked", "beech_twins", "maple_scarlet", "aspen_gold", "linden_round")),
            new(8, .5, Mix([Fern, Hazel], "fern_spreading", "hawthorn_bush", "bilberry_bush")), Decor("moss_branch", "hollow_birch_log", "fern_stump", "primrose_flowers", "chanterelle_mushrooms"),
            Meadow(.6, Daisies, Wildflowers, Cornflowers, Pack("primrose_flowers")), Berries(.6, Raspberry, Currant, Blackberry, Elder), Fungi(Mushrooms, FlyAgaric, Pack("chanterelle_mushrooms")), Wood(.5, Stump, OldStump, FallenLog, BirchLog, Branches)],
        ["forest_pine"] = [new(4, .75, Mix([Spruce, Fir, Pine, Birch], "pine_scots", "pine_leaning", "spruce_blue", "fir_silver", "tamarack", "larch_gold", "cedar_atlas")),
            new(8, .4, Mix([Fern, Heather], "bilberry_bush", "heather_purple")), Decor("moss_branch", "moss_boulders", "pine_needles"),
            Meadow(.5, Wildflowers, Daisies, Pack("lupine_flowers")), Berries(.6, Blueberry, JuniperBush, Pack("bilberry_bush")), Fungi(Mushrooms, FlyAgaric, Pack("chanterelle_mushrooms")), Wood(.5, Stump, MossLog, HollowLog, Branches, OldStump)],
        ["forest_mixed"] = [new(4, .6, Mix([Oak, Pine, Birch, Autumn, Larch, Maple, Rowan, Spruce], "oak_young", "birch_forked", "maple_scarlet", "aspen_gold", "pine_scots", "fir_silver", "larch_gold", "rowan_amber")),
            new(8, .4, Mix([Hazel, Heather], "wild_rose", "bilberry_bush", "fern_spreading")), Decor("hollow_birch_log", "fern_stump", "moss_boulders", "chanterelle_mushrooms", "lupine_flowers"),
            Meadow(.55, Daisies, Wildflowers, Cornflowers, Poppies, Pack("lupine_flowers")), Berries(.6, Raspberry, Blueberry, Currant, Rosehip), Fungi(Mushrooms, FlyAgaric), Wood(.5, Stump, OldStump, FallenLog, MossLog, BirchLog)],
        ["forest_snow"] = [new(4, .65, Mix([SnowSpruce], "spruce_snow_heavy", "fir_snow", "pine_snow", "birch_tundra")), new(8, .25, Mix([SnowBush], "juniper_snow")),
            Berries(.6, SnowBush, Pack("juniper_snow")), Wood(.2, Branches, Stump)],
        ["forest_tundra"] = [new(8, .75, Mix([Dead, SnowSpruce], "birch_tundra", "pine_snow", "fir_snow", "tree_dead_dry")), new(8, .3, Mix([SnowBush], "juniper_snow", "heather_purple")),
            Berries(.5, Blueberry, Pack("heather_purple"), SnowBush), Wood(.35, Branches, OldStump, Pebbles, Pack("moss_boulders"))],
        ["forest_swamp"] = [new(8, .9, Mix([Willow, Dead, Alder], "alder_swamp", "willow_leaning", "snag_swamp", "poplar_twins")),
            new(8, .5, Mix([Fern, Juniper], "fern_spreading", "sedge_marsh")), Decor("moss_branch", "cattail_reeds", "bulrush_reeds", "moss_boulders"),
            Meadow(.35, Reeds, Wildflowers, Pack("cattail_reeds")), Berries(.4, Blackberry, Elder), Fungi(Mushrooms, FlyAgaric), Wood(.6, OldStump, HollowLog, MossLog, Branches)],
        ["forest_oasis"] = [new(4, .45, Mix([Cedar, Juniper, Poplar, Willow], "cedar_atlas", "cypress_spire", "olive_gnarled", "acacia_umbrella", "poplar_twins")),
            new(8, .4, Mix([Fern, Rosehip], "sagebrush", "sedge_marsh")), Decor("cattail_reeds", "bulrush_reeds", "steppe_grass"),
            Meadow(.5, Poppies, Wildflowers, Pack("lavender_flowers")), Berries(.4, Rosehip, Blackberry), Wood(.2, Branches, Pebbles, Stump)],
        ["forest_bloom"] = [new(4, .6, Mix([Cherry, Apple, Rowan], "cherry_pink", "hawthorn_white", "apple_bloom", "rowan_amber", "linden_round")),
            new(8, .5, Mix([Rosehip], "wild_rose", "hawthorn_bush", "heather_purple")), Decor("primrose_flowers", "lavender_flowers", "lupine_flowers"),
            Meadow(.75, Daisies, Poppies, Cornflowers, Wildflowers, Pack("primrose_flowers"), Pack("lavender_flowers")), Berries(.5, Raspberry, Currant, Elder), Fungi(Mushrooms), Wood(.3, Stump, BirchLog, FallenLog)],
        ["forest_dry"] = [new(8, .5, Mix([Juniper, Dead], "juniper_crooked", "tree_dead_dry", "acacia_umbrella", "olive_gnarled", "pine_leaning")),
            new(8, .5, Mix([Scrub], "sagebrush", "heather_purple")), Decor("lavender_flowers", "steppe_grass"),
            Meadow(.35, Poppies, Pack("lavender_flowers"), Pack("steppe_grass")), Berries(.35, JuniperBush, Rosehip), Wood(.35, Branches, Stump, Pebbles)],
        ["forest_palm"] = [new(6, .5, RainPalm, RainPalm, RainPalm, SaharaShade, Pack("poplar_twins")), new(7, .4, Agave, Fern, Pack("sedge_marsh")),
            Meadow(.6, Silidora, WeepGrass, Artanvaar, Kalendra), new(9, .25, Reeds, Pack("steppe_grass"), Branches)],
        ["forest_sandlord"] = [new(11, .6, SandLord, SandLord, SandLord, SaharaShade), new(9, .3, DesertScrub, Pack("sagebrush"), Agave), new(8, .35, DryGrass, SandPebbles, DryGrass), new(1.8, .4, Kalendra, Silidora) { Patch = 24 }],
        ["forest_cactus"] = [new(9, .5, Saguaro, Columnar, Pricklypear, Barrel, Saguaro, Pricklypear), new(23, .4, MoonCactus, PozhenCactus), new(8, .3, Agave, DesertScrub), new(12, .4, SandPebbles, DryGrass)],
        ["forest_dunes"] = [new(21, .72, DuneCrescent, DuneRidge, DuneMound, DuneWaves), new(13, .45, Ripples, Ripples, DryGrass)],
        ["forest_bones"] = [new(17, .3, Thorn, Dead, Pack("tree_dead_dry")), new(24, .4, BeastBones, BeastBones, BrokenPots), new(14, .45, CrackedClay, SandPebbles, DryGrass), new(12, .3, DesertScrub)],
        ["forest_ember"] = [new(9, .5, Sunflame, Tarhol, FlameVortex, BloodRoot), new(16, .5, Basalt), new(8, .4, Flameseed, DesertScrub), new(1.8, .4, Cinderwort) { Patch = 22 }],
        ["forest_stones"] = RockField("red"),
        ["forest_ash"] = RockField("ash"),
        ["mount_snow"] = MountainKit.Rows("mount_snow") ?? Mountains(Mix([Range("snow", 2.253, Big), Range("glacier", 1.537, Big)], "snow_twin_spires", "glacier_folded", "snow_knife_ridge", "snow_dome")),
        ["mount_rock"] = MountainKit.Rows("mount_rock") ?? Mountains(Mix([Range("granite", 1.659, Big), Range("basalt", 1.556, Big), Range("limestone", 1.499, Big)], "granite_horn", "limestone_split", "basalt_columns")),
        ["mount_green"] = MountainKit.Rows("mount_green") ?? Mountains(Mix([Range("green", 1.502, Big), Range("forest", 1.556, Big)], "granite_horn", "limestone_split", "alpine_shoulders", "forested_foothills", "moss_highlands", "green_karst")),
        // The author took the whole pictures of the desert mountains away: these brushes wait for their kits and draw nothing until then.
        ["mount_sand"] = MountainKit.Rows("mount_sand") ?? [],
        ["mount_mesa"] = MountainKit.Rows("mount_mesa") ?? [],
        ["mount_volcano"] = MountainKit.Rows("mount_volcano") ?? Mountains(Mix([Range("volcanic", 1.729, Big), Range("basalt", 1.556, Big)], "volcano_caldera", "volcano_cone", "volcano_twins", "basalt_columns"))
    };
    /// <summary>The most a picture can reach above its ground line and to its side, metres.</summary>
    public static readonly double Tall = Rows.Values.SelectMany(r => r).SelectMany(r => r.Plants).Max(p => p.Height) * Tallest, Wide = Rows.Values.SelectMany(r => r).SelectMany(r => r.Plants).Max(p => p.Height * p.Aspect) * Tallest / 2;
    internal const double Tallest = 1.2, Smallest = .8;
}

/// <summary>A tree, bush or mountain standing on the map. X and Z are the middle of its ground line.</summary>
public readonly record struct CoverItem(CoverPlant Plant, double X, double Z, double Height, bool Flip)
{
    /// <summary>The same for the same place of the same world, so that a game can remember what was taken.</summary>
    public string Id => $"{Cover}-{Row}-{I}-{J}";
    /// <summary>The colour the picture is multiplied by: sand is of the ground it lies on, all the rest keeps its own.</summary>
    public (float R, float G, float B) Tint { get; init; } = (1, 1, 1);
    internal string Cover { get; init; } = ""; internal int Row { get; init; } internal int I { get; init; } internal int J { get; init; }
    /// <summary>The sides of the picture: the trunk, not the middle of the picture, stands on X, and the buried roots are below Z.</summary>
    public double Left => X - Width * (Flip ? 1 - Plant.Base.X : Plant.Base.X);
    public double Top => Z - Height * Plant.Base.Ground;
    public double Bottom => Top + Height;
    public double Width => Height * Plant.Aspect;
    /// <summary>The picture of this mountain is drawn at the point.</summary>
    public bool Covers(double x, double z) => Plant.Shape is { } shape && shape.Covers(Across(x), (z - Top) / Height);
    /// <summary>Where the drawing ends below at this X: who stands lower is in front of the mountain. Null beside it.</summary>
    public double? Foot(double x) => Plant.Shape is { } shape && shape.At(Across(x), out _, out var to) ? Top + to * Height : null;
    private double Across(double x) { var u = (x - Left) / Width; return Flip ? 1 - u : u; }
    /// <summary>What stops the hero, by the same law as a placed object; null when one walks through: in a forest only trunks stand in the way. A mountain stops by its outline, see <see cref="CoverField.Mountain"/>.</summary>
    public PhysicsComponent? Footprint => Plant.Mountain || Plant.Group is "props" or "bushes" or TerrainCovers.Flat || WorldLaw.Walkable(Plant.LibraryId) ? null : WorldLaw.Footprint("environment", Plant.Group, Width);
}
/// <summary>A place kept free: a house, a person, the hero's start.</summary>
public readonly record struct CoverClearing(double X, double Z, double Radius);

/// <summary>
/// Forests and mountains of a world. The world keeps only the painted areas; every tree is worked out from its place when it is
/// needed, always the same one, so a million trees cost nothing until somebody comes near. The picture and the rules ask this one class.
/// Nothing grows in water, on a road or where an object stands.
/// </summary>
public sealed class CoverField
{
    public const double ChunkMeters = 32;
    private const int Kept = 4096;
    // Mountains and forests are two layers: trees painted over a mountain do not take it away, only the clearing brush does.
    private readonly IReadOnlyList<TerrainStroke> ground, covers, rocks, woods; private readonly Dictionary<string, MountainRidge> ridges = new(StringComparer.Ordinal); private readonly bool rocky; private readonly GroundLayer? land, area; private readonly TerrainMaterial? bottom; private readonly double width, depth;
    private readonly CoverClearing[] allFree; private readonly ChunkGrid<CoverClearing> clearings = new(64);
    private readonly Dictionary<(int X, int Z), (CoverItem[] Items, long Used)> chunks = []; private long clock;

    public CoverField(IReadOnlyList<TerrainStroke> strokes, GroundLayer? land, TerrainMaterial? bottom, GroundLayer? area, IEnumerable<CoverClearing> keepFree, double width, double depth)
    {
        (this.land, this.bottom, this.area, this.width, this.depth) = (land, bottom, area, width, depth);
        // The eraser takes away everything painted before it, trees and mountains too; what is painted after it grows.
        covers = [.. strokes.Where(s => s.Material == "erase" || s.Material == PassKit.Brush || ClimbKit.Is(s.Material) && s.Points.Count == 2 || TerrainMaterials.Find(s.Material)?.IsCover == true).Select(s => s.Material == "erase" ? s with { Material = TerrainCovers.None } : ClimbKit.Is(s.Material) ? new Climb(s).Room(TerrainCovers.None) : s)];
        ground = [.. strokes.Where(s => TerrainMaterials.Find(s.Material)?.Kind is "paint" or "erase")];
        woods = [.. covers.Where(s => !MountainKit.Rocky(s.Material))]; rocks = [.. covers.Where(s => MountainKit.Rocky(s.Material) || Clears(s.Material)).Select(MountainKit.Widened)];
        Passes = [.. covers.Where(s => s.Material == PassKit.Brush && s.Points.Count > 0).Select(s => new PassLine(s))]; dressed = [.. Passes.Select(p => new Lazy<CoverItem[]>(() => Dress(p)))];
        rocky = rocks.Any(s => MountainKit.Rocky(s.Material)) || area?.Map.Materials.Any(m => MountainKit.Rocky(m.Id)) == true;
        foreach (var stroke in rocks) if (MountainRidge.Along(stroke)) ridges[stroke.Id] = new(stroke);
        Largest = rocks.Where(s => s.Mountain is not null).Select(s => MountainKit.SizeOf(s.Mountain)).DefaultIfEmpty(1).Max();
        Tall = Math.Max(TerrainCovers.Tall, MountainKit.Tallest * Largest); Wide = Math.Max(TerrainCovers.Wide, MountainKit.Widest * Largest);
        allFree = [.. keepFree]; foreach (var free in allFree) clearings.Add(free, free.X, free.Z, free.Radius + Tall);
        Empty = area is null && covers.All(s => Clears(s.Material));
    }
    /// <summary>A stroke that takes forests and mountains away and puts nothing in their place.</summary>
    private static bool Clears(string material) => material is TerrainCovers.None or PassKit.Brush;
    /// <summary>The passages of this world, in the order they were cut.</summary>
    internal IReadOnlyList<PassLine> Passes { get; } public bool HasPasses => Passes.Count > 0; private readonly Lazy<CoverItem[]>[] dressed;
    /// <summary>Every picture this world can need.</summary>
    public IEnumerable<CoverPlant> Pictures => Kinds.SelectMany(k => TerrainCovers.Rows[k]).SelectMany(r => r.Plants).Concat(Passes.Count == 0 ? [] : PassKit.Plants.Concat(MountainKit.Crags));
    /// <summary>
    /// What stands along one passage where it was cut through a mountain: a rock at each side of its entrances, low crags along its edges so
    /// that the only way is the passage, and a few fallen stones. None of it reaches into the passage.
    /// </summary>
    private CoverItem[] Dress(PassLine line)
    {
        if (line.Dot || line.Length < 2) return []; var box = line.Stroke.Points; var r = line.Radius; var found = new List<CoverItem>(); const double near = 40;
        var region = new Region(this, box.Min(p => p.X) - near, box.Min(p => p.Z) - near, box.Max(p => p.X) + near, box.Max(p => p.Z) + near, 4); var steps = (int)Math.Floor(line.Length);
        // Where the way runs through rock, metre by metre; short openings between two rocks belong to it.
        var stony = new bool[steps + 1]; for (var s = 0; s <= steps; s++) { var p = line.At(s); stony[s] = region.StoneAt(p.X - p.AlongZ * (r + 2.5), p.Z + p.AlongX * (r + 2.5)) is not null || region.StoneAt(p.X + p.AlongZ * (r + 2.5), p.Z - p.AlongX * (r + 2.5)) is not null; }
        for (int s = 0, last = -100; s <= steps; s++) if (stony[s]) { if (s - last is > 1 and < 9) for (var k = last + 1; k < s; k++) stony[k] = true; last = s; }
        for (var s = 1; s <= steps; s++)
            if (stony[s] != stony[s - 1])
                foreach (var side in new[] { 1, -1 })
                {
                    var p = line.At(s); double nx = -p.AlongZ * side, nz = p.AlongX * side; var turn = (int)(PassKit.Roll(s, line.Salt + side) * 6); var biome = PassKit.Biome(region.GroundAt(p.X, p.Z)?.Id);
                    var high = region.MountainAt(p.X + nx * (r + 2.5), p.Z + nz * (r + 2.5), out _) is not null;
                    // Big rocks only left and right of the way and only at mountains; a way that runs across the screen has low stones, or they would hide it.
                    if (high && Math.Abs(nx) > .55) Put(PassKit.Plant(biome, nx < 0 ? "mouth_left" : "mouth_right", turn), p, nx, nz, 1, false, s, 0);
                    else Put(PassKit.Plant(biome, turn < 3 ? "marker" : "fallen", turn), p, nx, nz, 1, turn % 2 == 0, s, 0);
                }
        foreach (var side in new[] { 1, -1 })
            for (var s = 1.0; s < steps; )
            {
                var p = line.At(s); double nx = -p.AlongZ * side, nz = p.AlongX * side; var step = 1.0; var i = (int)(s * 2);
                if (stony[(int)s] && region.MountainAt(p.X + nx * (r + 1.5), p.Z + nz * (r + 1.5), out _) is { } cover)
                {
                    var crags = MountainKit.CragsOf(cover); var part = crags[(int)(PassKit.Roll(i, line.Salt + side * 3) * crags.Length)];
                    // In front of the way only low rocks: a tall one would stand far from the edge and hide it.
                    foreach (var tall in nz > .35 ? new[] { 1.8 + PassKit.Roll(i, line.Salt + 13) * 2.4, 1.8 } : [3.5 + PassKit.Roll(i, line.Salt + 13) * 5, 3.5, 2.0])
                        if (Put(part, p, nx, nz, tall * (.85 + PassKit.Roll(i, line.Salt + 11) * .3) / part.Height, PassKit.Roll(i, line.Salt + 12) < .5, i, 1) is { } put) { step = Math.Max(1, put.Width * (Math.Abs(p.AlongX) * .45 + Math.Abs(p.AlongZ) * .28)); break; }
                }
                s += step;
            }
        return [.. found];
        CoverItem? Put(CoverPlant plant, PassLine.Spot p, double nx, double nz, double scale, bool flip, int i, int row)
        {
            double height = plant.Height * scale, width = height * plant.Aspect, away = r + Math.Abs(nx) * width * .5 + Math.Max(0, nz) * height * plant.Base.Ground + Math.Max(0, -nz) * height * (1 - plant.Base.Ground) + .15;
            var item = new CoverItem(plant, p.X + nx * away, p.Z + nz * away, height, flip) { Cover = PassKit.Brush, Row = row, I = i, J = (int)Math.Floor(p.X + nz * 9) + (int)Math.Floor(p.Z + nx * 9) * 65536 };
            if (item.X < 0 || item.Z < 0 || item.X >= this.width || item.Z >= depth || region.GroundAt(item.X, item.Z) is { Water: true } || !region.Open(item, Math.Min(1, height / 6))) return null;
            found.Add(item); return item;
        }
    }
    /// <summary>The most a picture of this world can reach above its ground line and to its side, metres; how many times larger than drawn its largest mountains are.</summary>
    public double Tall { get; } public double Wide { get; } internal double Largest { get; }
    /// <summary>A name that changes when the brushed mountains in or near a rectangle change: their width is not the radius of the stroke.</summary>
    public string RidgesKey(double x0, double z0, double x1, double z1) =>
        MapSquareStore.NameOf(string.Join('|', rocks.Where(s => s.Mountain is not null && TerrainRaster.Reaches(s, x0, z0, x1, z1)).Select(MapSquareStore.NameOf)));
    /// <summary>A sunny opening in the forest: no trees, many flowers.</summary>
    internal static bool Glade(double x, double z) => TerrainRaster.WorldNoise(x / 28 + 91.3, z / 28 + 17.9) > .86;
    /// <summary>No forest or mountain anywhere.</summary>
    public bool Empty { get; }
    /// <summary>Every cover that may occur in this world.</summary>
    public IEnumerable<string> Kinds => covers.Select(s => s.Material).Concat(area?.Map.Materials.Select(m => m.Id) ?? []).Where(TerrainCovers.Rows.ContainsKey).Distinct();

    /// <summary>The place a placement keeps free, or null when things may grow over it (a road tile, a flower).</summary>
    public static CoverClearing? Clearing(string? kind, double x, double z, double height, PhysicsComponent? physics, double rotation, bool flip)
    {
        if (kind is "npc" or "spawn") return new(x, z, 3);
        if (physics is not { Solid: true }) return null;
        var (cx, cz) = WorldLaw.FootprintCenter(kind, x, z, height, physics, rotation, flip);
        return new(cx, cz, 1.5 + (physics.Shape == "circle" ? physics.Radius : Math.Sqrt(physics.Width * physics.Width + physics.Depth * physics.Depth) / 2));
    }

    /// <summary>Every place of a world where nothing grows: houses, people and the start. The editor and the game both ask here.</summary>
    public static List<CoverClearing> Clearings(ProjectDocument project)
    {
        var prefabs = project.Prefabs.ToDictionary(p => p.Id, StringComparer.Ordinal); var found = new List<CoverClearing>(); var start = false;
        foreach (var p in project.Placements)
        {
            var prefab = p.PrefabId is { } id ? prefabs.GetValueOrDefault(id) : null; var kind = p.Kind ?? prefab?.Kind ?? "object"; start |= kind == "spawn";
            if (Clearing(kind, p.X, p.Z, p.Height, ProjectPresentation.ResolveComponents(p, prefab).Physics, p.Rotation, p.FlipX == true) is { } free) found.Add(free);
        }
        // No tree grows in a wall.
        foreach (var wall in project.Walls) foreach (var part in Walls.Spans(wall, 2)) found.Add(new(part.X, part.Z, 1.45 + Walls.ThickOf(wall) / 2));
        foreach (var plan in project.Walls.Select(Walls.PlanOf)) { foreach (var t in plan.Towers) found.Add(new(t.X, t.Z, 4)); foreach (var g in plan.Gates) found.Add(new(g.X, g.Z, 4)); foreach (var s in plan.Stairs) for (var along = -1.0; along < 7; along += 2) { var (x, z) = s.At(along, 1); found.Add(new(x, z, 2.2)); } }
        if (!start) found.Add(new(project.Spaces[0].Width / 2, project.Spaces[0].Depth / 2, 3));
        return found;
    }
    /// <summary>A name that changes when the free places in a rectangle change.</summary>
    public string ClearingsKey(double x0, double z0, double x1, double z1)
    {
        var text = new System.Text.StringBuilder(); foreach (var free in allFree) if (free.X + free.Radius > x0 && free.X - free.Radius < x1 && free.Z + free.Radius > z0 && free.Z - free.Radius < z1) text.Append(free.X.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append(',').Append(free.Z.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append(',').Append(free.Radius.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append(';');
        return MapSquareStore.NameOf(text.ToString());
    }

    /// <summary>The trees and mountains whose ground line lies in the rectangle, from far to near.</summary>
    public List<CoverItem> Items(double x0, double z0, double x1, double z1)
    {
        var found = new List<CoverItem>(); if (Empty) return found;
        x0 = Math.Max(0, x0); z0 = Math.Max(0, z0); x1 = Math.Min(width, x1); z1 = Math.Min(depth, z1);
        lock (chunks)
        {
            clock++;
            for (var cz = (int)Math.Floor(z0 / ChunkMeters); cz * ChunkMeters < z1; cz++)
                for (var cx = (int)Math.Floor(x0 / ChunkMeters); cx * ChunkMeters < x1; cx++)
                {
                    var items = chunks.TryGetValue((cx, cz), out var ready) ? ready.Items : Chunk(cx, cz);
                    chunks[(cx, cz)] = (items, clock);
                    foreach (var item in items) if (item.X >= x0 && item.X < x1 && item.Z >= z0 && item.Z < z1) found.Add(item);
                }
            if (chunks.Count > Kept) foreach (var old in chunks.OrderBy(c => c.Value.Used).Take(Kept / 2).Select(c => c.Key).ToList()) chunks.Remove(old);
        }
        found.Sort((a, b) => a.Z.CompareTo(b.Z)); return found;
    }
    private readonly Dictionary<(int X, int Z), CoverItem[]> peaks = [];
    private CoverItem[] Chunk(int cx, int cz)
    {
        double x = cx * ChunkMeters, z = cz * ChunkMeters; Region Here() => new(this, x, z, x + ChunkMeters, z + ChunkMeters, MountainKit.Deepest * Largest);
        if (!rocky) return Passes.Count == 0 ? [.. Here().Grow(row => row)] : [.. Here().Grow(row => row), .. Here().Dressing()];
        // No tree stands on the drawing of a mountain: it would hang on the rock.
        var trees = Here().Grow(row => row, false).ToList(); if (trees.Count == 0) return Peaks(cx, cz);
        var near = new List<CoverItem>(); int side = (int)Math.Ceiling(Wide / ChunkMeters), down = (int)Math.Ceiling(Tall / ChunkMeters);
        for (var j = cz - 1; j <= cz + down; j++) for (var i = cx - side; i <= cx + side; i++) near.AddRange(Peaks(i, j).Where(p => p.Plant.Mountain && p.Left < x + ChunkMeters && p.Left + p.Width > x && p.Top < z + ChunkMeters && p.Bottom > z));
        return [.. trees.Where(t => !near.Any(p => p.Covers(t.X, t.Z))), .. Peaks(cx, cz)];
        CoverItem[] Peaks(int i, int j)
        {
            if (peaks.TryGetValue((i, j), out var found)) return found; if (peaks.Count > Kept * 2) peaks.Clear();
            return peaks[(i, j)] = [.. new Region(this, i * ChunkMeters, j * ChunkMeters, (i + 1) * ChunkMeters, (j + 1) * ChunkMeters, MountainKit.Deepest * Largest)is var here ? here.Grow(row => row, true).Concat(here.Dressing()) : []];
        }
    }
    /// <summary>The same without keeping anything: for pictures of large squares.</summary>
    internal Region Over(double x0, double z0, double x1, double z1, double around = 0) => new(this, Math.Max(0, x0), Math.Max(0, z0), Math.Min(width, x1), Math.Min(depth, z1), around);

    /// <summary>The strokes near one rectangle, so that a point is not asked against the whole world.</summary>
    internal sealed class Region
    {
        private readonly CoverField field; private readonly double x0, z0, x1, z1; private readonly TerrainStroke[] ground, rocks, woods, cuts;
        /// <param name="around">How far outside the rectangle <see cref="CoverAt"/> will be asked, metres.</param>
        public Region(CoverField field, double x0, double z0, double x1, double z1, double around = 0)
        {
            (this.field, this.x0, this.z0, this.x1, this.z1) = (field, x0, z0, x1, z1);
            TerrainStroke[] Near(IReadOnlyList<TerrainStroke> all, double more) => [.. all.Where(s => TerrainRaster.Reaches(s, x0 - more, z0 - more, x1 + more, z1 + more))];
            rocks = Near(field.rocks, around); woods = Near(field.woods, around); ground = Near(field.ground, Math.Max(around * 1.5, (x1 - x0) / 4 + Math.Max(field.Wide, field.Tall)));
            // A picture reaches far above its foot: whether it would hang over a passage is asked farther away than what is painted there.
            cuts = field.Passes.Count == 0 ? [] : Near(field.rocks, Math.Max(around * 1.5, (x1 - x0) / 4 + Math.Max(field.Wide, field.Tall))); if (!cuts.Any(s => s.Material == PassKit.Brush)) cuts = [];
            var more = Math.Max(around * 1.5, 1); Wet = ground.Any(Bars); if (Wet || field.land is null) return;
            var under = new HashSet<string>(StringComparer.Ordinal); field.land.Collect(x0 - more, z0 - more, x1 + more, z1 + more, under); Wet = under.Any(id => TerrainMaterials.Kept(id) || TerrainMaterials.Find(id)?.Water == true);
            static bool Bars(TerrainStroke s) => TerrainMaterials.Kept(s.Material) || TerrainMaterials.Find(s.Material)?.Water == true;
        }
        /// <summary>There may be water or a road here or near.</summary>
        internal bool Wet { get; }
        /// <summary>Whether a passage is open at a point: a mountain, a clearing or the eraser painted over it later takes it away.</summary>
        internal bool PassAt(double x, double z)
        {
            for (var i = cuts.Length - 1; i >= 0; i--) if (TerrainRaster.Under(cuts[i], x, z)) return cuts[i].Material == PassKit.Brush;
            return false;
        }
        /// <summary>Whether a picture would lie over a passage.</summary>
        private bool HidesPass(in CoverItem item)
        {
            foreach (var cut in cuts)
            {
                if (cut.Material != PassKit.Brush || !TerrainRaster.Reaches(cut, item.Left, item.Top, item.Left + item.Width, item.Bottom)) continue;
                double step = Math.Clamp(cut.Radius * .45, .4, 1.5), reach = cut.Radius + step, x0 = Math.Max(item.Left, cut.Points.Min(p => p.X) - reach), x1 = Math.Min(item.Left + item.Width, cut.Points.Max(p => p.X) + reach), z0 = Math.Max(item.Top, cut.Points.Min(p => p.Z) - reach), z1 = Math.Min(item.Bottom, cut.Points.Max(p => p.Z) + reach);
                for (var z = z0; z <= z1; z += step) for (var x = x0; x <= x1; x += step) if (TerrainRaster.Under(cut, x, z) && PassAt(x, z) && (item.Plant.Shape is null || item.Covers(x, z))) return true;
            }
            return false;
        }
        /// <summary>Whether a part of a mountain may stand there: not over a road, not in water, not over a house.</summary>
        internal bool Open(in CoverItem item, double scale)
        {
            if (Wet)
            {
                double step = 2.5 * scale; int wide = (int)Math.Ceiling(item.Width * .92 / step), tall = (int)Math.Ceiling(item.Height / step);
                for (var v = 0; v <= tall; v++)
                    for (var u = 0; u <= wide; u++)
                        if (GroundAt(item.X + item.Width * .92 * ((double)u / wide - .5), item.Bottom - item.Height * v / tall) is { } here && (TerrainMaterials.Kept(here.Id) || here.Water && v * step < item.Height * .4)) return false;
            }
            if (cuts.Length > 0 && HidesPass(item)) return false;
            foreach (var free in field.clearings.Near(item.X, item.Z, 0))
                if (Math.Abs(free.X - item.X) < item.Width / 2 + free.Radius && free.Z < item.Bottom + free.Radius && free.Z > item.Top - free.Radius) return false;
            return true;
        }
        /// <summary>The cover painted at a point, whatever the ground is; null: bare.</summary>
        public string? CoverAt(double x, double z) => MountainAt(x, z, out _) ?? ForestAt(x, z);
        /// <summary>The mountain painted at a point and the stroke it comes from (null: from the drawn map).</summary>
        internal string? MountainAt(double x, double z, out TerrainStroke? stroke)
        {
            stroke = null; if (!field.rocky) return null;
            for (var i = rocks.Length - 1; i >= 0; i--) if (TerrainRaster.Under(rocks[i], x, z)) { if (Clears(rocks[i].Material)) return null; stroke = rocks[i]; return stroke.Material; }
            return field.area?.At(x, z).Id is { } drawn && MountainKit.Rocky(drawn) ? drawn : null;
        }
        /// <summary>The mountain whose stone lies here: under a brushed ridge only at the feet of its own rocks, not as wide as the stroke.</summary>
        internal string? StoneAt(double x, double z) => MountainAt(x, z, out var stroke) is { } cover && (stroke is null || !field.ridges.TryGetValue(stroke.Id, out var ridge) || ridge.Stone(x, z)) ? cover : null;
        private string? ForestAt(double x, double z)
        {
            for (var i = woods.Length - 1; i >= 0; i--) if (TerrainRaster.Under(woods[i], x, z)) return woods[i].Material is var id && !Clears(id) ? id : null;
            return field.area?.At(x, z).Id is { } drawn && drawn != TerrainCovers.None && !MountainKit.Rocky(drawn) ? drawn : null;
        }
        internal TerrainMaterial? GroundAt(double x, double z)
        {
            for (var i = ground.Length - 1; i >= 0; i--)
                if (TerrainRaster.Under(ground[i], x, z)) { if (ground[i].Material == "erase") break; return TerrainMaterials.Find(ground[i].Material); }
            return field.land?.At(x, z) ?? field.bottom;
        }
        internal List<string> Present()
        {
            var found = new HashSet<string>(rocks.Concat(woods).Select(s => s.Material), StringComparer.Ordinal);
            field.area?.Collect(x0, z0, x1, z1, found);
            return [.. found.Where(TerrainCovers.Rows.ContainsKey).Order(StringComparer.Ordinal)];
        }
        /// <param name="mountains">Only the mountains, only the forests, or null for both.</param>
        public IEnumerable<CoverItem> Grow(Func<CoverRow, CoverRow?> drawn, bool? mountains = null)
        {
            foreach (var cover in Present())
            {
                if (mountains is { } only && only != MountainKit.Rocky(cover)) continue;
                var rows = TerrainCovers.Rows[cover];
                for (var r = 0; r < rows.Length; r++)
                {
                    if (drawn(rows[r]) is not { } row) continue; var s = row.Spacing;
                    if (row.Life > 0)
                    {
                        // Plain areas stand in one grid; every size, form and variant of the brush in its own.
                        var parts = field.area is null && !rocks.Any(s => s.Material == cover && s.Mountain is null) ? [] : MountainKit.Grow(this, cover, null, row, r, x0, z0, x1, z1);
                        foreach (var group in rocks.Where(s => s.Material == cover && s.Mountain is not null && !field.ridges.ContainsKey(s.Id)).GroupBy(s => s.Mountain!)) parts = parts.Concat(MountainKit.Grow(this, cover, group.Key, row, r, x0, z0, x1, z1, group.Max(s => s.Radius)));
                        if (r == 0) foreach (var stroke in rocks) if (stroke.Material == cover && field.ridges.TryGetValue(stroke.Id, out var ridge)) parts = parts.Concat(ridge.Parts(this, row.Spacing / row.Life, x0, z0, x1, z1));
                        foreach (var part in parts) yield return part with { Cover = cover, Row = r, I = (int)Math.Floor(part.X / .5), J = (int)Math.Floor(part.Z / .5) };
                        continue;
                    }
                    for (var j = (int)Math.Floor(z0 / s) - 1; j * s < z1 + s; j++)
                        for (var i = (int)Math.Floor(x0 / s) - 1; i * s < x1 + s; i++)
                            if (Plant(row, i, j, r) is { } item && item.X >= x0 && item.X < x1 && item.Z >= z0 && item.Z < z1 && CoverAt(item.X, item.Z) == cover && Free(item)) yield return item with { Cover = cover, Row = r, I = i, J = j, Tint = TintOf(item) };
                }
            }
        }
        /// <summary>What stands along the passages here.</summary>
        internal IEnumerable<CoverItem> Dressing()
        {
            for (var n = 0; n < field.Passes.Count; n++)
                if (TerrainRaster.Reaches(field.Passes[n].Stroke, x0 - 12, z0 - 12, x1 + 12, z1 + 12)) foreach (var item in field.dressed[n].Value) if (item.X >= x0 && item.X < x1 && item.Z >= z0 && item.Z < z1) yield return item;
        }
        // Over the edge of two grounds the colour is between them.
        private (float, float, float) TintOf(in CoverItem item)
        {
            if (!TerrainCovers.IsSand(item.Plant.LibraryId)) return (1, 1, 1);
            float r = 0, g = 0, b = 0; for (var k = -1; k <= 1; k++) { var t = TerrainCovers.SandTint(GroundAt(item.X + item.Width * .3 * k, item.Z)?.Id); r += t.R / 3; g += t.G / 3; b += t.B / 3; }
            return (r, g, b);
        }
        private bool Free(in CoverItem item)
        {
            if (GroundAt(item.X, item.Z) is { } here && (here.Water || TerrainMaterials.Kept(here.Id))) return false;
            if (cuts.Length > 0)
            {
                // A stone beside the passage must not stop who walks in it; a crown may lean over.
                if (item.Plant.Mountain) { if (HidesPass(item)) return false; }
                else if (item.Footprint is { } foot) for (var k = 0; k < 8; k++) if (PassAt(item.X + Math.Cos(k * Math.PI / 4) * (foot.Radius + .5), item.Z + Math.Sin(k * Math.PI / 4) * (foot.Radius + .5))) return false;
            }
            if (item.Plant.Mountain)
            {
                // A road through the mountains is a pass: nothing stands on it nor hides it.
                for (var up = 0; up < 5; up++) for (var across = -2; across <= 2; across++) if (TerrainMaterials.Kept(GroundAt(item.X + item.Width * across * .2, item.Z - item.Height * up * .2)?.Id)) return false;
            }
            else if (item.Plant.Group == "trees" && Glade(item.X, item.Z)) return false;
            if (item.Plant.Mountain) foreach (var side in new[] { -.4, -.2, .2, .4 }) if (GroundAt(item.X + item.Width * side, item.Z - item.Width * .1) is { Water: true }) return false;
            foreach (var free in field.clearings.Near(item.X, item.Z, 0))
                if (item.Plant.Mountain
                    // A mountain must not stand on a house nor hide it.
                    ? Math.Abs(free.X - item.X) < item.Width / 2 + free.Radius && free.Z < item.Z + free.Radius && free.Z > item.Z - item.Height - free.Radius
                    : (free.X - item.X) * (free.X - item.X) + (free.Z - item.Z) * (free.Z - item.Z) < free.Radius * free.Radius) return false;
            return true;
        }
    }

    private readonly System.Collections.Concurrent.ConcurrentDictionary<(int X, int Z), (Region Near, CoverItem[] Peaks)?> massifs = [];
    /// <summary>
    /// Mountains cannot be crossed: closed is exactly what their pictures cover, so nothing unseen stops and nobody walks inside the rock.
    /// A road opens a pass. Forests do not close anything, only their trunks do.
    /// </summary>
    public bool Mountain(double x, double z)
    {
        if (Empty || x < 0 || z < 0 || x >= width || z >= depth) return false;
        const double side = 16; var key = ((int)(x / side), (int)(z / side));
        if (!massifs.TryGetValue(key, out var here))
        {
            if (massifs.Count > 8192) massifs.Clear();
            double x0 = key.Item1 * side, z0 = key.Item2 * side;
            CoverItem[] peaks = [.. Items(x0 - Wide, z0, x0 + side + Wide, z0 + side + Tall).Where(i => i.Plant.Mountain && i.Left < x0 + side && i.Left + i.Width > x0 && i.Top < z0 + side)];
            massifs[key] = here = peaks.Length == 0 ? null : (new Region(this, x0, z0, x0 + side, z0 + side), peaks);
        }
        if (here is not { } massif) return false;
        foreach (var peak in massif.Peaks) if (peak.Covers(x, z)) return !TerrainMaterials.Kept(massif.Near.GroundAt(x, z)?.Id) && !massif.Near.PassAt(x, z);
        return false;
    }
    /// <summary>The ground drawn at a point; null where nothing is.</summary>
    public TerrainMaterial? GroundAt(double x, double z) => new Region(this, x, z, x, z).GroundAt(x, z);
    /// <summary>The painted cover, including erasers and the imported ground map; used by environmental audio too.</summary>
    public string? CoverAt(double x, double z) => new Region(this, x, z, x, z).CoverAt(x, z);
    /// <summary>The nearest thing to gather around a point that was not taken yet.</summary>
    public CoverItem? Gatherable(double x, double z, double radius, Func<string, bool> taken)
    {
        CoverItem? best = null; var nearest = radius * radius;
        foreach (var item in Items(x - radius, z - radius, x + radius, z + radius))
            if (item.Plant.Yield is not null && (item.X - x) * (item.X - x) + (item.Z - z) * (item.Z - z) is var far && far <= nearest && !taken(item.Id)) (best, nearest) = (item, far);
        return best;
    }

    /// <summary>The plant of one square of a row's grid, the same every time; null where the square stays empty.</summary>
    internal static CoverItem? Plant(CoverRow row, int i, int j, int seed)
    {
        static double Roll(int x, int y, int k) { unchecked { var h = (uint)(x * 374761393 + y * 668265263 + k * 974634777); h = (h ^ (h >> 13)) * 1274126177; h = (h ^ (h >> 16)) * 2246822519; h ^= h >> 13; return h / (uint.MaxValue + 1.0); } }
        seed = seed * 8 + (int)row.Spacing * 64;
        var roll = Roll(i, j, seed); if (roll >= row.Density) return null;
        var pick = Roll(i, j, seed + 1);
        double x = (i + .5 + ((j & 1) == 0 ? -.25 : .25) + (Roll(i, j, seed + 2) - .5) * .7) * row.Spacing, z = (j + .5 + (Roll(i, j, seed + 3) - .5) * .8) * row.Spacing;
        if (row.Patch > 0)
        {
            var patch = row.Rare > 0 ? TerrainRaster.WorldNoise(x / row.Patch + 5.3, z / row.Patch * 1.3 - 8.1) - row.Rare : TerrainRaster.WorldNoise(x / row.Patch + seed * 1.7, z / row.Patch - seed * .9);
            if (row.Rare == 0 && patch < .6 && Glade(x, z)) patch = .62;
            if (roll >= row.Density * Math.Clamp((patch - .37) * 5, 0, 1)) return null;
            // One kind rules a patch, a few strangers among it; rocks of a group are all different.
            if (row.Rare > 0) { } else if (pick < .8) pick = Roll((int)Math.Floor(x / row.Patch / 1.5 + pick * .5), (int)Math.Floor(z / row.Patch / 1.5), seed + 6); else pick = (pick - .8) * 5;
        }
        var plant = row.Plants[Math.Min(row.Plants.Length - 1, (int)(pick * row.Plants.Length))];
        return new(plant, x, z, plant.Stand * (TerrainCovers.Smallest + (TerrainCovers.Tallest - TerrainCovers.Smallest) * Roll(i, j, seed + 4)), Roll(i, j, seed + 5) < .5);
    }
}

/// <summary>A cover picture on a square canvas (top left corner), straight alpha, with its smaller copies down to one pixel.</summary>
public sealed record CoverPicture(int Size, int Width, int Height, IReadOnlyList<byte[]> Levels)
{
    public static CoverPicture Make(byte[] rgba, int width, int height, int size)
    {
        if (width > size || height > size) throw new InvalidDataException("Картинка больше холста.");
        var canvas = new byte[size * size * 4]; for (var y = 0; y < height; y++) Array.Copy(rgba, y * width * 4, canvas, y * size * 4, width * 4);
        var levels = new List<byte[]> { canvas }; for (var s = size; s > 1; s /= 2) levels.Add(TerrainRaster.Half(levels[^1], s));
        // Empty points take the colour beside them: otherwise the soft edge of a tree mixes with black.
        for (var l = levels.Count - 2; l >= 0; l--)
        {
            var side = size >> l; var fine = levels[l]; var coarse = levels[l + 1];
            for (var y = 0; y < side; y++) for (var x = 0; x < side; x++) { var i = (y * side + x) * 4; if (fine[i + 3] != 0) continue; var o = (y / 2 * (side / 2) + x / 2) * 4; fine[i] = coarse[o]; fine[i + 1] = coarse[o + 1]; fine[i + 2] = coarse[o + 2]; }
        }
        return new(size, width, height, levels);
    }
    /// <summary>Only the copies up to this size: what far pictures need.</summary>
    public CoverPicture UpTo(int size)
    {
        var skip = 0; while (Size >> skip > size) skip++;
        return new(Size >> skip, Math.Max(1, Width >> skip), Math.Max(1, Height >> skip), [.. Levels.Skip(skip)]);
    }
}

/// <summary>Draws forests and mountains into the baked ground for the far view; close up they are drawn one by one.</summary>
public static class CoverRaster
{
    /// <summary>The finest detail (px/m) with the covers baked in.</summary>
    public const double Finest = 8;

    /// <summary>
    /// How many times larger than life a layer is drawn at a detail: from far away a forest is fewer and bigger trees, as on a drawn map,
    /// not a grey noise of points. One when the things are large enough to be seen as they are.
    /// </summary>
    public static double Scale(CoverRow row, double detail)
    {
        double tall = row.Plants.Max(p => p.Height) * detail, wanted = row.Plants[0].Mountain ? 40 : 9; var scale = 1.0;
        if (row.Plants[0].Mountain) tall = TerrainCovers.Big * detail; // small peaks stay small beside the big ones
        while (tall * scale < wanted) scale *= 2;
        return scale;
    }
    /// <summary>How far beyond its place a thing drawn at this detail can reach, metres.</summary>
    public static double Reach(double detail) => Math.Max(Math.Max(TerrainCovers.Wide, TerrainCovers.Tall) * (detail >= 1 ? 1 : 1 / detail), 8 * 1.2 * 18 / detail);

    /// <summary>The same for one world: its brushed mountains may be larger than any picture, and wider than their stroke.</summary>
    public static double Reach(double detail, CoverField field) => Math.Max(Reach(detail), Math.Max(field.Tall, field.Wide));

    /// <summary>Paints the covers over a baked square.</summary>
    public static void Draw(byte[] rgba, double x0, double z0, double size, int pixels, CoverField field, Func<string, CoverPicture?> pictureOf)
    {
        if (field.Empty) return;
        double detail = pixels / size, reach = Reach(detail, field);
        var items = field.Over(x0 - reach, z0 - reach / 10, x0 + size + reach, z0 + size + reach, MountainKit.Deepest * Math.Max(field.Largest, Scale(TerrainCovers.Rows["mount_rock"][0], detail))) is var seen ? seen.Grow(row =>
        {
            if (row.Plants[0].Group == "props") return detail < 8 ? null : row;
            if (row.Plants[0].Group == "bushes" && detail < 4) return null;
            var scale = Scale(row, detail);
            // From afar only the large rocks of a group are drawn: enlarged pebbles would look like more of them.
            if (row.Rare > 0 && scale > 1.5 && row.Plants[0].Height < 3) return null;
            return scale == 1 ? row : row.Life > 0 ? row with { Spacing = row.Spacing * scale } : new(row.Spacing * scale, row.Density, [.. row.Plants.Select(p => p with { Height = p.Height * scale })]) { Patch = row.Rare > 0 ? row.Patch : 0, Rare = row.Rare };
        }).Concat(detail >= 2 ? seen.Dressing() : []).ToList() : [];
        items.Sort((a, b) => a.Z.CompareTo(b.Z));
        foreach (var item in items) if (pictureOf(item.Plant.LibraryId) is { } picture) Put(rgba, pixels, picture, (item.Left - x0) * detail, (item.Top - z0) * detail, item.Width * detail, item.Height * detail, item.Flip, item.Tint);
    }

    private static void Put(byte[] rgba, int pixels, CoverPicture picture, double left, double top, double width, double height, bool flip, (float R, float G, float B) tint)
    {
        int x0 = Math.Max(0, (int)Math.Floor(left)), x1 = Math.Min(pixels, (int)Math.Ceiling(left + width)), y0 = Math.Max(0, (int)Math.Floor(top)), y1 = Math.Min(pixels, (int)Math.Ceiling(top + height));
        if (x0 >= x1 || y0 >= y1) return;
        var level = 0; while (level < picture.Levels.Count - 1 && (picture.Height >> (level + 1)) >= height) level++;
        var side = picture.Size >> level; var source = picture.Levels[level]; double w = (double)picture.Width / (1 << level), h = (double)picture.Height / (1 << level);
        for (var y = y0; y < y1; y++)
            for (var px = x0; px < x1; px++)
            {
                double u = (px + .5 - left) / width, v = (y + .5 - top) / height; if (u < 0 || u >= 1 || v < 0 || v >= 1) continue; if (flip) u = 1 - u;
                double fx = u * w - .5, fy = v * h - .5; int ix = (int)Math.Floor(fx), iy = (int)Math.Floor(fy); fx -= ix; fy -= iy; double r = 0, g = 0, b = 0, a = 0;
                for (var k = 0; k < 4; k++)
                {
                    int sx = ix + (k & 1), sy = iy + (k >> 1); if (sx < 0 || sy < 0 || sx >= side || sy >= side) continue;
                    var i = (sy * side + sx) * 4; var part = ((k & 1) == 0 ? 1 - fx : fx) * ((k >> 1) == 0 ? 1 - fy : fy) * source[i + 3]; r += source[i] * part; g += source[i + 1] * part; b += source[i + 2] * part; a += part;
                }
                if (a >= 1) Mix(rgba, (y * pixels + px) * 4, r / a * tint.R, g / a * tint.G, b / a * tint.B, a / 255);
            }
    }
    private static void Mix(byte[] rgba, int o, double r, double g, double b, double a)
    {
        var under = rgba[o + 3] / 255.0 * (1 - a); var all = a + under; if (all <= 0) return;
        rgba[o] = (byte)((r * a + rgba[o] * under) / all + .5); rgba[o + 1] = (byte)((g * a + rgba[o + 1] * under) / all + .5); rgba[o + 2] = (byte)((b * a + rgba[o + 2] * under) / all + .5); rgba[o + 3] = (byte)(all * 255 + .5);
    }
}
