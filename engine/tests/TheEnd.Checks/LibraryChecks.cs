using System.Diagnostics;
using TheEnd.Runtime.Library;

static class LibraryChecks
{
    static void Browser(Action<bool, string> check, IReadOnlyList<TheEnd.Contracts.Foundation.LibraryEntry> entries)
    {
        var elm = entries.First(e => e.Category == "environment"); var house = entries.First(e => e.Category == "building");
        check(LibraryBrowser.Filter(entries, "building", null, null, [], []).All(e => e.Category == "building"), "library browser: a category lists its own");
        check(LibraryBrowser.Filter(entries, house.Category, null, house.Id, [], []).Single().Id == house.Id, "library browser: search finds by ID");
        check(LibraryBrowser.Filter(entries, house.Category, house.Pack, null, [], []).All(e => e.Pack == house.Pack) && LibraryBrowser.Filter(entries, house.Category, "no-such-pack", null, [], []).Count == 0, "library browser: the pack filter narrows");
        var favorites = LibraryBrowser.Toggle(LibraryBrowser.Toggle([], elm.Id), house.Id);
        check(LibraryBrowser.Filter(entries, LibraryBrowser.Favorites, null, null, favorites, []).Select(e => e.Id).ToHashSet().SetEquals([elm.Id, house.Id]), "library browser: favourites from any category");
        check(!LibraryBrowser.Toggle(favorites, elm.Id).Contains(elm.Id), "library browser: a second star takes it off");
        var recent = LibraryBrowser.Touch(LibraryBrowser.Touch(LibraryBrowser.Touch([], elm.Id), house.Id), elm.Id);
        check(recent.SequenceEqual([elm.Id, house.Id]), "library browser: the last used comes first, no repeats");
        check(LibraryBrowser.Filter(entries, LibraryBrowser.Recent, null, null, [], recent).Select(e => e.Id).SequenceEqual(recent), "library browser: recent keeps its order");
        check(LibraryBrowser.Filter(entries, LibraryBrowser.Recent, null, null, [], ["gone-from-pack", house.Id]).Single().Id == house.Id, "library browser: an entry that left the pack just drops out");
        var many = Enumerable.Range(0, 40).Aggregate((IReadOnlyList<string>)[], (list, i) => LibraryBrowser.Touch(list, "e" + i));
        check(many.Count == LibraryBrowser.RecentLimit && many[0] == "e39", "library browser: recent is bounded");
        var problems = entries.SelectMany(LibraryBrowser.Diagnose).ToList();
        check(problems.Count == 0, "library browser: the packs of the project have no broken entries: " + string.Join("; ", problems.Take(4)));
        var broken = elm with { WorldWidth = 0, Aspect = 0, PivotX = 3, Frames = 5, Fps = 0 };
        check(LibraryBrowser.Diagnose(broken).Count == 4, "library browser: a broken entry is told in words, not thrown: " + string.Join("; ", LibraryBrowser.Diagnose(broken)));
        var clip = elm with { Frames = 4, Fps = 2, Loop = true };
        check(new[] { 0, .5, 1.9, 2 }.Select(t => LibraryBrowser.FrameAt(clip, t)).SequenceEqual([0, 1, 3, 0]), "library browser: a looping preview comes around");
        check(LibraryBrowser.FrameAt(clip with { Loop = false }, 10) == 3, "library browser: an animation that does not loop stops at its last frame");
        check(LibraryBrowser.FrameAt(elm with { Frames = null }, 10) == 0, "library browser: a still has one frame");
        check(LibraryBrowser.FrameCell(clip with { Columns = 2 }, 3, 10, 20, 200, 100) == (110, 70, 100, 50), "library browser: the frame's cell in a sheet");
        check(LibraryBrowser.FrameCell(clip with { Columns = null }, 2, 0, 0, 400, 50) == (200, 0, 100, 50), "library browser: the frame's cell in a strip");
    }

    /// <summary>A Composer export from the embedded panel lands in the library at once; a new export of the same asset replaces it; a broken one changes nothing.</summary>
    static void Exports(Action<bool, string> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "theend-exports-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "nature-expansion-v1"));
        static byte[] Package(int width)
        {
            var png = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, 73, 72, 68, 82, 0, 0, 0, (byte)width, 0, 0, 0, 2, 8, 6, 0, 0, 0, 0, 0, 0, 0 };
            var atlas = """{"frames":{"bush_rest_000":{"frame":{"x":0,"y":0,"w":WIDTH,"h":2},"pivot":{"x":0.5,"y":1.0}}},"animations":{},"clipsMeta":{},"meta":{"image":"bush.png","size":{"w":WIDTH,"h":2}}}""".Replace("WIDTH", width.ToString());
            using var stream = new MemoryStream();
            using (var zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
                foreach (var (name, bytes) in new[] { ("bush/bush.png", png), ("bush/bush.atlas.json", System.Text.Encoding.UTF8.GetBytes(atlas)) })
                { using var entry = zip.CreateEntry(name).Open(); entry.Write(bytes); }
            return stream.ToArray();
        }
        var library = new ComposerPackLibrary(root);
        check(library.Index().Entries.All(e => e.Pack != ComposerExports.PackFolder), "exports: no exported entries before the first export");
        var source = new ComposerExports.Source("composer-project-1", "item", "bush-1", "1:static-world-v2", "Куст", "object");
        var id = ComposerExports.Save(library.ExportsFolder, source, Package(4));
        var entry = library.Index().Entries.SingleOrDefault(e => e.Id == id);
        check(entry is { Pack: ComposerExports.PackFolder, Category: "environment", Name: "Куст" } && library.Find(id) is { Width: 4, Height: 2 } found && File.Exists(found.File),
            "exports: a Composer export is in the library at once, with its picture");
        ComposerExports.Save(library.ExportsFolder, source with { Revision = "2:static-world-v2", Name = "Куст 2" }, Package(6));
        var again = library.Index().Entries.Where(e => e.Pack == ComposerExports.PackFolder).ToList();
        check(again.Count == 1 && again[0].Name == "Куст 2" && library.Find(id).Width == 6, "exports: a new export of the same asset replaces it");
        check(ComposerExports.SourceOf(library.ExportsFolder, id) is { AssetId: "bush-1", Kind: "item", ProjectId: "composer-project-1" } && ComposerExports.SourceOf(library.ExportsFolder, "nature_v1_elm") is null,
            "exports: the library knows which Composer asset to open again");
        ComposerExports.Save(library.ExportsFolder, source with { Kind = "entity", AssetId = "hero", Name = "Герой", PlacementKind = "npc" }, Package(4));
        check(library.Index().Entries.Single(e => e.Name == "Герой").Category == "character", "exports: a character goes with the characters");
        var threw = false;
        try { ComposerExports.Save(library.ExportsFolder, source with { AssetId = "broken" }, [1, 2, 3]); } catch (InvalidDataException) { threw = true; }
        check(threw && library.Index().Entries.Count(e => e.Pack == ComposerExports.PackFolder) == 2 && Directory.Exists(Path.Combine(root, "nature-expansion-v1")),
            "exports: a broken package is refused and nothing else changes");
        Directory.Delete(root, true);
    }

    public static void Run(Action<bool, string> check)
    {
        var missing = new ComposerPackLibrary(Path.Combine(Path.GetTempPath(), "theend-no-packs-" + Guid.NewGuid().ToString("N"))).Index();
        check(missing.Entries.Count(e => e.Pack == "nature-brush-v2") == 72 && missing.Entries.Count(e => e.Pack == "matter-fire-v1") == 58 && missing.Entries.Count(e => e.Pack == MountainKit.Pack) == 64 && missing.Entries.Count(e => e.Pack == "rock-field-v1") == 92 && missing.Entries.Count(e => e.Pack == "telfaren-river-v1") == 18 && missing.Entries.Count(e => e.Pack == "telfaren-cliffs-v1") == 3 && missing.Entries.Count(e => e.Pack == "inventory-v1") == 3 && missing.Entries.Count(e => e.Pack == "interiors-v1") == 28 && missing.Entries.Count(e => e.Pack == PassKit.Pack) == 39 && missing.Entries.Count(e => e.Pack == VolcanoKit.Pack) == 3 && missing.Entries.Count(e => e.Pack == ArchKit.Pack) == 1 && missing.Entries.Count(e => e.Pack != "materials-page") == 455 && missing.Entries.Count(e => e.Pack == "telfaren-landmarks-v1") == 11 && missing.Entries.Count(e => e.Id == "field_v1_straw") == 1 && missing.Entries.Count(e => e.Pack == "telfaren-desert-v1") == 16 && missing.Entries.Count(e => e.Pack == ComposerPackLibrary.MarketPack) == 19 && missing.Entries.Count(e => e.Pack == ComposerPackLibrary.QuestPack) == 7 &&
            missing.Diagnostics.Any(d => d.Code == "library.root_missing"), "the shipped brush and matter packs are indexed without external Composer packs");
        const string variable = "THEEND_ASSET_COMPOSER_ROOT"; var told = Environment.GetEnvironmentVariable(variable);
        try
        {
            Environment.SetEnvironmentVariable(variable, @"X:\composer"); var set = ComposerPackLibrary.ComposerRoot();
            Environment.SetEnvironmentVariable(variable, null); var found = ComposerPackLibrary.ComposerRoot();
            check(set == @"X:\composer" && (found.EndsWith(Path.Combine("asset-composer", "artifacts", "asset-composer"), StringComparison.Ordinal) || found.StartsWith(@"E:\vectoreditor", StringComparison.Ordinal)), "Asset Composer is found by its variable, or beside the game without one: " + found);
        }
        finally { Environment.SetEnvironmentVariable(variable, told); }
        Exports(check);
        var library = new ComposerPackLibrary(ComposerPackLibrary.DefaultRoot());
        if (!Directory.Exists(library.Root)) { Console.WriteLine("SKIP real Composer packs not found: " + library.Root); return; }
        var timer = Stopwatch.StartNew();
        var index = library.Index();
        check(timer.ElapsedMilliseconds < 2000, $"Composer packs indexed from disk in {timer.ElapsedMilliseconds} ms");
        var problems = index.Diagnostics.Where(d => d.Code != "library.pack_not_connected").ToList();
        check(problems.Count == 0, "all known Composer pack manifests read: " + string.Join("; ", problems.Select(d => d.Path + ": " + d.Message)));
        // A hat with a feather (helmets_7), a turban, a keffiyeh, a hood and a captain's hat are no helmets; every other head cover of a ready-made look is one for the rules too.
        if (library.Rig is { } people)
        {
            var covered = people.Looks.Values.Where(l => l.Slots.TryGetValue("token_headgear", out var cover) && cover is not ("helmets_7" or "telfaren_headgear_0" or "telfaren_headgear_1" or "telfaren_headgear_5" or "telfaren_headgear_6")).Select(l => l.Id).Order(StringComparer.Ordinal).ToList();
            check(covered.SequenceEqual(TheEnd.Runtime.Gameplay.GameWorld.HelmetLooks.Order(StringComparer.Ordinal)), "who is drawn in a helmet has one for the rules too: " + string.Join(", ", covered));
        }
        check(index.Entries.Count >= 100, $"library lists {index.Entries.Count} ready sprites without Composer running");
        check(index.Entries.Select(e => e.Id).Distinct().Count() == index.Entries.Count, "library IDs unique");
        check(index.Entries.All(e => library.Find(e.Id) is { Width: > 0, Height: > 0 } s && File.Exists(s.File)), "every library entry points to an existing PNG rectangle");
        check(index.Entries.Any(e => e.Category == "building") && index.Entries.Any(e => e.Category == "environment") && index.Entries.Any(e => e.Category == "surface"), "buildings, nature and surfaces present");
        // World law: Composer scale (100 units = 1 m, chibi 222 units = 2.22 m) decides sizes.
        double H(string id) => index.Entries.Single(e => e.Id == id).Height ?? 0;
        check(Math.Abs(H("nature_v1_elm") - 5.6) < .01 && Math.Abs(H("village_v1_thatch_cottage") - 14) < .01 && Math.Abs(H("village_v1_rain_barrel") - 1.7) < .01,
            $"world law heights from Composer: elm {H("nature_v1_elm")} m, cottage {H("village_v1_thatch_cottage")} m, barrel {H("village_v1_rain_barrel")} m");
        var cottage = index.Entries.Single(e => e.Id == "village_v1_thatch_cottage");
        // Chibi table over the real packs: every tree stands taller than every house the artist drew as one storey (up to 6.5 chibi), and the brush gives these sizes.
        var trees = index.Entries.Where(e => e.Group == "trees").Select(e => ChibiScale.Sized(e, null).Height ?? 0).ToList();
        var oneStorey = index.Entries.Where(e => e.Group == "buildings").Select(e => ChibiScale.Sized(e, null).Height ?? 0).Where(h => h <= 6.5 * WorldLaw.ChibiHeight).ToList();
        check(trees.Count > 0 && oneStorey.Count > 0 && trees.Min() > oneStorey.Max(),
            $"chibi scale on real packs: {trees.Count} trees from {trees.Min():0.0} m, {oneStorey.Count} one-storey buildings up to {oneStorey.Max():0.0} m");
        var elm = index.Entries.Single(e => e.Id == "nature_v1_elm");
        var planted = new TheEnd.Contracts.Foundation.WorldPlacement { Id = "elm", AssetId = "a", PrefabId = "prefab-lib-" + elm.Id, SpaceId = "world-main", X = 10, Z = 10, Width = elm.WorldWidth, Height = elm.Height ?? 0, Rotation = 0, Kind = "object" };
        var forest = new TheEnd.Contracts.Foundation.ProjectDocument { SchemaVersion = 1, Id = "project-forest", Name = "Лес", Revision = 1,
            Spaces = [new() { Id = "world-main", Width = 100, Depth = 100, ChunkSize = 64, ReferenceAssetId = null }], Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
            Prefabs = [new() { Id = planted.PrefabId, Name = "Вяз", Kind = "object", Components = new() { Physics = new() { Shape = "circle", Solid = true, Width = .4, Depth = .4, Radius = .2 } } }], Placements = [planted] };
        var grown = WorldLawCommand.Plan(forest, library).Operations.Select(o => o.Placement).OfType<TheEnd.Contracts.Foundation.WorldPlacement>().SingleOrDefault(p => p.Id == "elm");
        check(grown is not null && Math.Abs(grown.Height - ChibiScale.Metres(7)) < .01, $"«Привести мир к закону» grows an old elm to the chibi table: {grown?.Height:0.00} m");
        check(ComposerPackLibrary.FootprintFor(cottage, cottage.WorldWidth) is { Shape: "box", Solid: true } && ComposerPackLibrary.FootprintFor(index.Entries.Single(e => e.Id == "nature_v1_daisies"), 2) is null,
            "houses block with a foundation box; flowers stay walkable");
        var userRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TheEnd", "projects");
        // Surfaces are walked on: no collider, and the law puts old ones under everything, once.
        var road = index.Entries.First(e => e.Category == "surface" && e.Group == "roads");
        check(ComposerPackLibrary.FootprintFor(road, road.WorldWidth) is null, "surfaces have no collider");
        var tile = new TheEnd.Contracts.Foundation.WorldPlacement { Id = "tile", AssetId = "a", PrefabId = "prefab-lib-" + road.Id, SpaceId = "world-main", X = 10, Z = 30, Width = road.WorldWidth, Height = road.WorldWidth, Rotation = 0, Kind = "object", Layer = 0 };
        var world = new TheEnd.Contracts.Foundation.ProjectDocument { SchemaVersion = 1, Id = "project-ground", Name = "Земля", Revision = 1,
            Spaces = [new() { Id = "world-main", Width = 100, Depth = 100, ChunkSize = 64, ReferenceAssetId = null }], Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
            Prefabs = [new() { Id = tile.PrefabId, Name = "Дорога", Kind = "object", Components = new() }], Placements = [tile] };
        var grounded = WorldLawCommand.Plan(world, library);
        check(grounded.Grounded == 1 && grounded.Operations.Single().Placement!.Layer == WorldLaw.GroundLayer, "the world law lays an old surface under everything");
        check(WorldLawCommand.Plan(world with { Placements = [tile with { Layer = WorldLaw.GroundLayer }] }, library).Operations.Count == 0, "a surface already under everything is left alone");
        // A world saved before the rule: drawn right, and its document is not touched.
        TheEnd.Contracts.Foundation.DrawSprite Sprite(string id, long layer) => new() { Id = id, TextureId = "t", X = 0, Z = 0, Width = 1, Height = 1, PivotX = 0, PivotY = 0, Frame = 0, Layer = layer, Rotation = 0, Fit = "stretch" };
        var saved = world with { Placements = [tile, tile with { Id = "stone", PrefabId = "prefab-lib-village_v1_thatch_cottage" }] };
        var drawn = WorldLawCommand.LayGround(new TheEnd.Contracts.Foundation.DrawList { ProtocolVersion = 1, ProjectId = world.Id, Revision = 1, Width = 100, Depth = 100, PreviewOnly = true, Textures = [],
            Sprites = [Sprite("reference", WorldLaw.ReferenceLayer), Sprite("tile", 0), Sprite("stone", 0)], TerrainStrokes = [], Placements = [], ActorTextures = [] }, saved, library);
        check(drawn.Sprites.Select(s => s.Id + ":" + s.Layer).SequenceEqual(["reference:-100", "tile:-1", "stone:0"]), "a saved tile is ground without changing the world; a house and the reference image stay where they are");

        Browser(check, index.Entries);

        // Opt-in: opening a project may compact its history on disk.
        foreach (var dir in Environment.GetEnvironmentVariable("THEEND_CHECK_USER_WORLDS") == "1" && Directory.Exists(userRoot) ? Directory.GetDirectories(userRoot, "project-*") : [])
        {
            // Dry run only: reports what "Привести к закону мира" would change in the user's own worlds.
            var plan = WorldLawCommand.Plan(new TheEnd.Runtime.Foundation.ProjectRepository(userRoot).Open(Path.GetFileName(dir)).Project, library);
            Console.WriteLine($"INFO world law dry run {Path.GetFileName(dir)}: resize {plan.Resized}, colliders {plan.Colliders}, unknown {plan.Unknown.Count} [{string.Join(", ", plan.Unknown.Take(6))}]");
        }
    }
}
