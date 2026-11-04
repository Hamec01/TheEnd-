using System.Text.Json;
using System.Text.Json.Nodes;
using System.IO.Compression;
using System.Text;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;

internal static class FoundationChecks
{
    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        var wirePath = Path.Combine(AppContext.BaseDirectory, "fixtures", "foundation-command.json");
        var wire = ContractJson.Read<EditorCommand>(File.ReadAllText(wirePath));
        check(wire.Operations[0].Name == "Деревня у реки", "foundation: JS wire fixture reads in C# preserving Unicode and null");
        var output = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../tests/fixtures/foundation-roundtrip.json"));
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        File.WriteAllText(output, ContractJson.Write(wire));
        var root = Path.Combine(Path.GetTempPath(), "theend-foundation-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var repo = new ProjectRepository(root);
        var p = repo.Create(new() { Name = "Новый мир", Width = 64, Depth = 48 }).Project;
        check(p.Spaces[0].Width == 64 && p.Assets.Count == 0, "foundation: blank project contains no demo seed");
        EditorCommand Command(string id, long rev, params EditOperation[] ops) => new() { ProtocolVersion = 1, CommandId = id, ProjectId = p.Id, ExpectedRevision = rev, Type = "editor.batch", Operations = [.. ops] };
        EditOperation Rename(string name) => new() { Type = "project.rename", Name = name, Width = null, Depth = null, AssetId = null };
        var rename = Command("cmd-rename", 0, Rename("Деревня"));
        var accepted = repo.Apply(rename);
        check(accepted.Result.Accepted && accepted.Snapshot.Project.Revision == 1, "foundation: editor command changes persisted project");
        repo = new(root);
        check(ContractJson.Write(repo.Apply(rename).Result) == ContractJson.Write(accepted.Result), "foundation: replay after repository restart returns receipt");
        check(repo.Open(p.Id).Project.Revision == 1, "foundation: replay does not add revision or undo");
        check(!repo.Apply(rename with { Operations = [Rename("Другое")] }).Result.Accepted, "foundation: command ID cannot be reused with another body");
        check(!repo.Apply(Command("cmd-stale", 0, Rename("Конфликт"))).Result.Accepted, "foundation: stale revision rejected");
        check(repo.Apply(Command("cmd-stale", 1, Rename("Конфликт"))).Result.Diagnostics[0].Code == "command.id_reused", "foundation: rejected command IDs also keep their receipts");
        var atomic = repo.Apply(Command("cmd-invalid-batch", 1, Rename("Не сохранять"), new() { Type = "world.reference", AssetId = "missing", Name = null, Width = null, Depth = null }));
        check(!atomic.Result.Accepted && repo.Open(p.Id).Project.Name == "Деревня", "foundation: invalid reference rolls back entire batch");
        var undo = repo.Apply(rename with { CommandId = "cmd-undo", ExpectedRevision = 1, Type = "editor.undo", Operations = [] });
        check(undo.Result.Accepted && undo.Snapshot.Project.Name == "Новый мир", "foundation: undo restores previous authoring state");
        repo = new(root);
        var redo = repo.Apply(rename with { CommandId = "cmd-redo", ExpectedRevision = 2, Type = "editor.redo", Operations = [] });
        check(redo.Result.Accepted && redo.Snapshot.Project.Name == "Деревня", "foundation: redo survives repository restart");
        var raw = ContractJson.Write(rename);
        reject(() => ContractJson.Read<EditorCommand>(raw.Replace("editor.batch", "EDITOR.BATCH")), "foundation: enum wire values are case-sensitive");
        reject(() => ContractJson.Read<EditorCommand>(raw.Replace("\"protocolVersion\":1", "\"protocolVersion\":99")), "foundation: incompatible protocol rejected");
        reject(() => ContractJson.Read<EditorCommand>(raw.Replace("\"protocolVersion\":1,", "")), "foundation: required field cannot be omitted");
        reject(() => ContractJson.Read<EditorCommand>(raw.Replace("\"operations\":[", "\"operations\":null,\"unknown\":[")), "foundation: null and unknown fields rejected");
        reject(() => ContractJson.Read<EditorCommand>(raw.Replace("\"type\":\"editor.batch\"", "\"type\":0")), "foundation: numeric enum rejected");
        var missingNullable = JsonNode.Parse(raw)!;
        missingNullable["operations"]![0]!.AsObject().Remove("name");
        reject(() => ContractJson.Read<EditorCommand>(missingNullable.ToJsonString()), "foundation: nullable field still requires presence");
        reject(() => repo.Open("../outside"), "foundation: IDs cannot escape repository");
        var path = Path.Combine(root, "atomic.json");
        AtomicJsonFile.Write(path, "previous");
        try { AtomicJsonFile.Write(path, "next", () => throw new IOException("Injected disk failure")); }
        catch (IOException) { }
        check(File.ReadAllText(path) == "previous" && Directory.GetFiles(root, "*.tmp").Length == 0, "foundation: write failure retains previous file and cleans temp");
        var historyRoot = Path.Combine(Path.GetTempPath(), "theend-history-" + Guid.NewGuid().ToString("N"));
        var historyRepo = new ProjectRepository(historyRoot);
        var historyProject = historyRepo.Create(new() { Name = "History", Width = 32, Depth = 32 }).Project;
        for (var revision = 0; revision < 60; revision++)
        {
            var renamed = historyRepo.Apply(new() { ProtocolVersion = 1, CommandId = $"cmd-history-{revision}", ProjectId = historyProject.Id,
                ExpectedRevision = revision, Type = "editor.batch", Operations = [new() { Type = "project.rename", Name = $"History {revision}", Width = null, Depth = null, AssetId = null }] });
            if (!renamed.Result.Accepted) throw new InvalidDataException("History fixture failed.");
        }
        var compactHistory = ContractJson.Read<ProjectStoreFile>(File.ReadAllText(Path.Combine(historyRoot, historyProject.Id, "project.json")));
        check(compactHistory.UndoSnapshots.Count == 50 && compactHistory.Project.Revision == 60, "foundation: persisted Undo history stays bounded while recent actions remain available");
        var legacyRoot = Path.Combine(Path.GetTempPath(), "theend-legacy-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(legacyRoot, historyProject.Id));
        var legacyJson = ContractJson.Write(new ProjectStore(historyProject with { Revision = 1, Name = "After" }, [historyProject], [], []));
        var legacyFile = Path.Combine(legacyRoot, historyProject.Id, "project.json"); File.WriteAllText(legacyFile, legacyJson);
        var legacyRepo = new ProjectRepository(legacyRoot); legacyRepo.Open(historyProject.Id);
        check(File.ReadAllText(legacyFile + ".legacy-backup") == legacyJson, "foundation: first open preserves an exact backup of legacy project history");
        var legacyUndo = legacyRepo.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-legacy-undo", ProjectId = historyProject.Id, ExpectedRevision = 1, Type = "editor.undo", Operations = [] });
        check(legacyUndo.Result.Accepted && legacyUndo.Snapshot.Project.Name == "History", "foundation: undo survives legacy history migration");
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aL1sAAAAASUVORK5CYII=");
        byte[] ComposerZip(double duration)
        {
            var manifest = """{"frames":{"hero_idle_000":{"frame":{"x":0,"y":0,"w":1,"h":1},"rotated":false,"trimmed":false,"spriteSourceSize":{"x":0,"y":0,"w":1,"h":1},"sourceSize":{"w":1,"h":1},"pivot":{"x":0.5,"y":0.85}}},"animations":{"idle":["hero_idle_000"]},"clipsMeta":{"idle":{"fps":8,"durationMs":__DURATION__,"loops":true,"frameCount":1,"pivot":{"x":0.5,"y":0.85}}},"meta":{"app":"Asset Composer","version":"1","image":"hero.png","format":"RGBA8888","size":{"w":1,"h":1},"scale":"1"}}"""
                .Replace("__DURATION__", duration.ToString(System.Globalization.CultureInfo.InvariantCulture));
            using var output = new MemoryStream();
            using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
            {
                void Add(string name, byte[] data) { var entry = archive.CreateEntry(name); using var stream = entry.Open(); stream.Write(data); }
                Add("hero/hero.png", png); Add("hero/hero.atlas.json", Encoding.UTF8.GetBytes(manifest)); Add("hero/hero.entity.json", Encoding.UTF8.GetBytes("{}"));
            }
            return output.ToArray();
        }
        byte[] StaticComposerZip()
        {
            const string manifest = """{"frames":{"bush_rest_000":{"frame":{"x":0,"y":0,"w":1,"h":1},"rotated":false,"trimmed":false,"spriteSourceSize":{"x":0,"y":0,"w":1,"h":1},"sourceSize":{"w":1,"h":1},"pivot":{"x":0.5,"y":1.0}}},"animations":{},"clipsMeta":{},"meta":{"app":"Asset Composer","version":"1","image":"bush.png","format":"RGBA8888","size":{"w":1,"h":1},"scale":"1"}}""";
            using var output = new MemoryStream();
            using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
            {
                void Add(string name, byte[] data) { var entry = archive.CreateEntry(name); using var stream = entry.Open(); stream.Write(data); }
                Add("bush/bush.png", png); Add("bush/bush.atlas.json", Encoding.UTF8.GetBytes(manifest)); Add("bush/bush.entity.json", Encoding.UTF8.GetBytes("{}"));
            }
            return output.ToArray();
        }
        var composerRoot = Path.Combine(Path.GetTempPath(), "theend-composer-" + Guid.NewGuid().ToString("N"));
        var composerRepo = new ProjectRepository(composerRoot);
        var composerProject = composerRepo.Create(new() { Name = "Composer", Width = 32, Depth = 32 }).Project;
        var composerPackage = ComposerZip(1000);
        var composerFirst = composerRepo.ImportComposerPackage(composerProject.Id, 0, "source-project", "entity", "hero", "100", composerPackage);
        var composerReceipt = composerFirst.Project.ComposerImports.Single();
        check(composerFirst.Project.Revision == 1 && composerFirst.Project.Assets.Count == 3 && composerReceipt.Clips.Single().Name == "idle", "composer: C# validates and persists atlas manifest package and clips");
        var staticProject = composerRepo.Create(new() { Name = "Статичные объекты", Width = 32, Depth = 32 }).Project;
        var staticImported = composerRepo.ImportComposerPackage(staticProject.Id, 0, "source-project", "item", "bush", "1", StaticComposerZip());
        var staticReceipt = staticImported.Project.ComposerImports.Single();
        var staticPlacement = new WorldPlacement { Id = "bush-a", AssetId = staticReceipt.AtlasAssetId, SpaceId = "world-main", X = 7, Z = 9, Width = 8, Height = 5, Rotation = 0 };
        var staticPlaced = composerRepo.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-static-bush", ProjectId = staticProject.Id, ExpectedRevision = 1,
            Type = "editor.batch", Operations = [new() { Type = "object.place", Name = null, Width = null, Depth = null, AssetId = null, Placement = staticPlacement }] });
        check(staticReceipt.Clips.Count == 0 && staticPlaced.Result.Accepted && ProjectPresentation.Build(staticPlaced.Snapshot.Project, 0).Sprites.Single().Id == "bush-a",
            "composer: static environment item without animation clips imports and can be placed");
        var composerRepeat = composerRepo.ImportComposerPackage(composerProject.Id, 1, "source-project", "entity", "hero", "100", composerPackage);
        check(composerRepeat.Project.Revision == 1, "composer: identical import is idempotent");
        var composerUpdated = composerRepo.ImportComposerPackage(composerProject.Id, 1, "source-project", "entity", "hero", "101", ComposerZip(1200));
        check(composerUpdated.Project.Revision == 2 && composerUpdated.Project.ComposerImports.Single().ImportRevision == 2 && composerUpdated.Project.ComposerImports.Single().AtlasAssetId == composerReceipt.AtlasAssetId,
            "composer: reimport keeps stable game asset ID and increments source revision");
        reject(() => composerRepo.ImportComposerPackage(composerProject.Id, 2, "source-project", "entity", "broken", "1", Encoding.UTF8.GetBytes("not a zip")), "composer: invalid package is rejected without changing project");
        check(composerRepo.Open(composerProject.Id).Project.Revision == 2, "composer: rejected package preserves last working revision");
        var composerPlacement = new WorldPlacement { Id = "composer-hero", AssetId = composerReceipt.AtlasAssetId, SpaceId = "world-main", X = 4, Z = 5, Width = 2, Height = 2, Rotation = 0 };
        var composerPlace = new EditorCommand { ProtocolVersion = 1, CommandId = "cmd-composer-place", ProjectId = composerProject.Id, ExpectedRevision = 2, Type = "editor.batch",
            Operations = [new() { Type = "object.place", Name = null, Width = null, Depth = null, AssetId = null, Placement = composerPlacement }] };
        var composerPlaced = composerRepo.Apply(composerPlace);
        var composerDraw = ProjectPresentation.Build(composerPlaced.Snapshot.Project, 0).Sprites.Single();
        check(composerPlaced.Result.Accepted && composerDraw.SourceWidth == 1 && composerDraw.PivotY == .85, "composer: C# draw list uses atlas frame and pivot instead of whole sheet");
        var animatedPrefab = new PrefabDefinition { Id = "prefab-composer-hero", Name = "Анимированный герой", Kind = "npc", Components = new()
        {
            Graphics = new() { AssetId = composerReceipt.AtlasAssetId, DefaultClip = "idle", Autoplay = true }
        } };
        var composerAnimate = new EditorCommand { ProtocolVersion = 1, CommandId = "cmd-composer-animate", ProjectId = composerProject.Id, ExpectedRevision = 3, Type = "editor.batch",
            Operations =
            [
                new() { Type = "prefab.upsert", Name = null, Width = null, Depth = null, AssetId = null, Prefab = animatedPrefab },
                new() { Type = "object.transform", Name = null, Width = null, Depth = null, AssetId = null, Placement = composerPlacement with { PrefabId = animatedPrefab.Id } }
            ] };
        var composerAnimated = composerRepo.Apply(composerAnimate);
        var composerAnimatedDraw = ProjectPresentation.Build(composerAnimated.Snapshot.Project, 0);
        var authoringSprite = composerAnimatedDraw.Sprites.Single();
        var runtimeGraphics = composerAnimatedDraw.Placements.Single().Components.Graphics!;
        check(composerAnimated.Result.Accepted && composerAnimatedDraw.Textures.Single().ManifestAssetId is null &&
            authoringSprite.DefaultClip == "" && authoringSprite.Autoplay == false && runtimeGraphics.DefaultClip == "idle" && runtimeGraphics.Autoplay,
            "composer: editor receives only a still sprite while runtime animation settings stay in the prefab");
        var invalidClip = composerAnimate with { CommandId = "cmd-composer-invalid-clip", ExpectedRevision = 4,
            Operations = [composerAnimate.Operations[0] with { Prefab = animatedPrefab with { Components = animatedPrefab.Components with {
                Graphics = animatedPrefab.Components.Graphics! with { DefaultClip = "missing" } } } }] };
        check(!composerRepo.Apply(invalidClip).Result.Accepted && composerRepo.Open(composerProject.Id).Project.Revision == 4,
            "composer: C# rejects a prefab clip missing from the selected atlas without changing revision");
        var asset = repo.ImportReference(p.Id, png);
        check(repo.Open(p.Id).Project.Revision == 3, "foundation: asset staging does not silently change authoring");
        var attached = repo.Apply(Command("cmd-reference", 3, new EditOperation { Type = "world.reference", Name = null, Width = null, Depth = null, AssetId = asset.Id }));
        check(attached.Result.Accepted, "foundation: reference attached by revisioned command");
        var sceneRoot = Path.Combine(Path.GetTempPath(), "theend-scene-" + Guid.NewGuid().ToString("N"));
        var sceneRepo = new ProjectRepository(sceneRoot);
        var sceneProject = sceneRepo.Create(new() { Name = "Объекты", Width = 64, Depth = 64 }).Project;
        var imported = sceneRepo.ImportReference(sceneProject.Id, png);
        var placement = new WorldPlacement { Id = "object-test", AssetId = imported.Id, SpaceId = "world-main", X = 12.25, Z = 8.75, Width = 4, Height = 6,
            Rotation = 15, Kind = "npc", Name = "Кузнец", Layer = 3, GroupId = "village", Visible = true, Locked = false };
        var place = new EditorCommand { ProtocolVersion = 1, CommandId = "cmd-place", ProjectId = sceneProject.Id, ExpectedRevision = 0, Type = "editor.batch", Operations = [new() { Type = "object.place", Name = null, Width = null, Depth = null, AssetId = null, Placement = placement }] };
        check(sceneRepo.Apply(place).Result.Accepted, "scene: imported asset can be placed at fractional coordinates");
        sceneRepo = new(sceneRoot);
        check(sceneRepo.Open(sceneProject.Id).Project.Placements[0] == placement, "scene: object transform survives repository restart");
        var draw = ProjectPresentation.Build(sceneRepo.Open(sceneProject.Id).Project, 0);
        check(draw.Sprites.Count == 1 && draw.Sprites[0].X == 12.25 && draw.Sprites[0].Rotation == 15 && draw.Sprites[0].Kind == "npc" && draw.Sprites[0].Layer == 3,
            "scene: C# draw list uses persisted transform type and layer");
        var transform = place with { CommandId = "cmd-transform", ExpectedRevision = 1, Operations = [place.Operations[0] with { Type = "object.transform", Placement = placement with { X = 18.5, Width = 5, Height = 7, Rotation = 45 } }] };
        var transformedPlacement = sceneRepo.Apply(transform).Snapshot.Project.Placements[0];
        check(transformedPlacement.X == 18.5 && transformedPlacement.Width == 5 && transformedPlacement.Height == 7 && transformedPlacement.Rotation == 45 && transformedPlacement.GroupId == "village",
            "scene: one transform command changes position scale rotation and preserves metadata");
        var sceneUndo = sceneRepo.Apply(place with { CommandId = "cmd-scene-undo", ExpectedRevision = 2, Type = "editor.undo", Operations = [] });
        check(sceneUndo.Snapshot.Project.Placements[0].X == 12.25, "scene: undo restores object transform");
        var scenePackage = new PackageSessions(sceneRepo).Publish(sceneProject.Id, 3);
        check(scenePackage.Project.Placements.Count == 1, "scene: published package carries placement and imported asset");
        var badObject = place with { CommandId = "cmd-bad-object", ExpectedRevision = 3, Operations = [place.Operations[0] with { Placement = placement with { Id = "object-invalid", AssetId = "missing" } }] };
        check(!sceneRepo.Apply(badObject).Result.Accepted && sceneRepo.Open(sceneProject.Id).Project.Placements.Count == 1, "scene: missing asset rejects placement without partial changes");
        var terrain = new TerrainStroke { Id = "terrain-grass", SpaceId = "world-main", Material = "grass", Radius = 2.5,
            Points = [new() { X = 1.25, Z = 2.5 }, new() { X = 8.75, Z = 9.5 }] };
        var paint = place with { CommandId = "cmd-paint", ExpectedRevision = 3, Operations = [new() { Type = "terrain.paint", Name = null, Width = null, Depth = null, AssetId = null, TerrainStroke = terrain }] };
        var painted = sceneRepo.Apply(paint);
        check(painted.Result.Accepted && ContractJson.Write(painted.Snapshot.Project.TerrainStrokes.Single()) == ContractJson.Write(terrain) && ContractJson.Write(ProjectPresentation.Build(painted.Snapshot.Project, 0).TerrainStrokes.Single()) == ContractJson.Write(terrain),
            "terrain: one continuous brush gesture persists and reaches C# draw list");
        sceneRepo = new(sceneRoot);
        check(sceneRepo.Open(sceneProject.Id).Project.TerrainStrokes.Single().Points.Count == 2, "terrain: stroke survives repository restart");
        var terrainUndo = sceneRepo.Apply(paint with { CommandId = "cmd-terrain-undo", ExpectedRevision = 4, Type = "editor.undo", Operations = [] });
        check(terrainUndo.Result.Accepted && terrainUndo.Snapshot.Project.TerrainStrokes.Count == 0, "terrain: one undo removes one complete stroke");
        var groupRoot = Path.Combine(Path.GetTempPath(), "theend-groups-" + Guid.NewGuid().ToString("N"));
        var groupRepo = new ProjectRepository(groupRoot);
        var groupProject = groupRepo.Create(new() { Name = "Группы", Width = 32, Depth = 32 }).Project;
        var groupAsset = groupRepo.ImportReference(groupProject.Id, png);
        var groupPlacements = new[] {
            new WorldPlacement { Id = "npc-a", AssetId = groupAsset.Id, SpaceId = "world-main", X = 4, Z = 4, Width = 2, Height = 2, Rotation = 0, Kind = "npc", GroupId = "guards", Layer = 2, Visible = true, Locked = false },
            new WorldPlacement { Id = "spawn-b", AssetId = groupAsset.Id, SpaceId = "world-main", X = 8, Z = 8, Width = 2, Height = 2, Rotation = 0, Kind = "spawn", GroupId = "guards", Layer = 2, Visible = true, Locked = false }
        };
        var groupPlace = new EditorCommand { ProtocolVersion = 1, CommandId = "cmd-group-place", ProjectId = groupProject.Id, ExpectedRevision = 0, Type = "editor.batch",
            Operations = groupPlacements.Select(item => new EditOperation { Type = "object.place", Name = null, Width = null, Depth = null, AssetId = null, Placement = item }).ToList() };
        check(groupRepo.Apply(groupPlace).Result.Accepted, "scene: NPC and spawn placements can share a saved group");
        var groupChange = groupPlace with { CommandId = "cmd-group-change", ExpectedRevision = 1,
            Operations = groupPlacements.Select(item => groupPlace.Operations[0] with { Type = "object.transform", Placement = item with { Visible = false, Locked = true, Layer = 5 } }).ToList() };
        var groupChanged = groupRepo.Apply(groupChange);
        check(groupChanged.Result.Accepted && groupChanged.Snapshot.Project.Placements.All(item => item.Visible == false && item.Locked == true && item.Layer == 5) && ProjectPresentation.Build(groupChanged.Snapshot.Project, 0).Sprites.Count == 0,
            "scene: one C# batch updates visibility lock and layer for a group");
        groupRepo = new(groupRoot);
        var groupUndo = groupRepo.Apply(groupChange with { CommandId = "cmd-group-undo", ExpectedRevision = 2, Type = "editor.undo", Operations = [] });
        check(groupUndo.Result.Accepted && groupUndo.Snapshot.Project.Placements.All(item => item.Visible == true && item.Locked == false && item.Layer == 2),
            "scene: one undo restores the complete group operation after repository restart");
        var prefab = new PrefabDefinition { Id = "prefab-guard", Name = "Страж", Kind = "npc", Components = new()
        {
            Graphics = new() { AssetId = groupAsset.Id, DefaultClip = "", Autoplay = true },
            Physics = new() { Shape = "box", Solid = true, Width = 2, Depth = 1, Radius = 1 },
            Interaction = new() { Enabled = true, Action = "talk", Prompt = "Поговорить", Radius = 2 },
            Behavior = new() { Type = "patrol", Speed = 2, Range = 8 },
            Audio = new() { SoundId = "guard-greeting", Volume = .8, Loop = false },
            Vfx = new() { EffectId = "guard-marker" },
            Links = new() { DefinitionId = "npc-guard", TargetPlacementId = "spawn-b" }
        } };
        var prefabUpsert = new EditorCommand { ProtocolVersion = 1, CommandId = "cmd-prefab", ProjectId = groupProject.Id, ExpectedRevision = 3, Type = "editor.batch",
            Operations = [new() { Type = "prefab.upsert", Name = null, Width = null, Depth = null, AssetId = null, Prefab = prefab }] };
        check(groupRepo.Apply(prefabUpsert).Result.Accepted, "prefab: reusable component template is saved by C#");
        var instance = groupUndo.Snapshot.Project.Placements.Single(item => item.Id == "npc-a") with { PrefabId = prefab.Id,
            Overrides = new() { Interaction = prefab.Components.Interaction! with { Radius = 4, Prompt = "Спросить о дороге" } } };
        var instanceCommand = prefabUpsert with { CommandId = "cmd-prefab-instance", ExpectedRevision = 4,
            Operations = [new() { Type = "object.transform", Name = null, Width = null, Depth = null, AssetId = null, Placement = instance }] };
        var instanced = groupRepo.Apply(instanceCommand);
        var resolved = ProjectPresentation.Build(instanced.Snapshot.Project, 0).Placements.Single(item => item.Id == "npc-a");
        check(instanced.Result.Accepted && resolved.PrefabId == prefab.Id && resolved.Components.Physics?.Width == 2 && resolved.Components.Interaction?.Radius == 4 && resolved.Components.Behavior?.Type == "patrol",
            "prefab: C# resolves inherited components and instance override separately");
        var prefabUpdate = prefabUpsert with { CommandId = "cmd-prefab-update", ExpectedRevision = 5,
            Operations = [prefabUpsert.Operations[0] with { Prefab = prefab with { Components = prefab.Components with { Physics = prefab.Components.Physics! with { Width = 5 } } } }] };
        var prefabUpdated = groupRepo.Apply(prefabUpdate);
        var resolvedUpdated = ProjectPresentation.Build(prefabUpdated.Snapshot.Project, 0).Placements.Single(item => item.Id == "npc-a");
        check(resolvedUpdated.Components.Physics?.Width == 5 && resolvedUpdated.Components.Interaction?.Radius == 4, "prefab: shared update reaches instance without overwriting its override");
        var usedRemove = prefabUpsert with { CommandId = "cmd-prefab-remove-used", ExpectedRevision = 6,
            Operations = [new() { Type = "prefab.remove", Name = null, Width = null, Depth = null, AssetId = null, PrefabId = prefab.Id }] };
        check(!groupRepo.Apply(usedRemove).Result.Accepted && groupRepo.Open(groupProject.Id).Project.Revision == 6, "prefab: C# rejects deleting a template used by an instance without changing revision");
        var engine = new PackageSessions(repo);
        var package = engine.Publish(p.Id, 4);
        check(engine.Publish(p.Id, 4).Hash == package.Hash, "foundation: repeat publish reuses immutable package");
        var play = engine.Play(package.Id);
        engine.Tick(); engine.Tick();
        engine.Pause(play.Session.Id, true);
        engine.Tick();
        var saved = engine.Save(play.Session.Id);
        check(saved.WorldTick == 2, "foundation: C# clock advances independently and obeys pause");
        engine = new(repo);
        var restored = engine.Restore(saved.Id, package.Id);
        check(ContractJson.Write(restored.Session) == ContractJson.Write(saved), "foundation: save restart load preserves clock RNG ledger and package");
        check(repo.Open(p.Id).Project.Revision == 4, "foundation: Play and saves do not write authoring");
        _ = repo.Apply(Command("cmd-new-version", 4, Rename("Другой пакет")));
        var newer = engine.Publish(p.Id, 5);
        reject(() => engine.Restore(saved.Id, newer.Id), "foundation: wrong package save rejected");
        check(engine.LoadPackage(package.Id).Project.Name == "Деревня", "foundation: authoring edits cannot mutate published package");
        var savePath = Path.Combine(root, "saves", saved.Id + ".json");
        File.WriteAllText(savePath, ContractJson.Write(saved).Replace("\"schemaVersion\":1", "\"schemaVersion\":999"));
        reject(() => engine.Restore(saved.Id, package.Id), "foundation: incompatible saved schema rejected without fallback");
        var packagePath = Path.Combine(root, "packages", package.Id, "package.json");
        var tampered = JsonNode.Parse(ContractJson.Write(package))!;
        tampered["project"]!["name"] = "Подмена";
        File.WriteAllText(packagePath, tampered.ToJsonString());
        reject(() => engine.LoadPackage(package.Id), "foundation: tampered immutable package rejected");
        var diskStore = ContractJson.Read<ProjectStoreFile>(File.ReadAllText(Path.Combine(root, p.Id, "project.json")));
        check(diskStore.FormatVersion == 2 && diskStore.UndoSnapshots.Count > 0 && diskStore.UndoSnapshots.All(hash => File.Exists(Path.Combine(root, p.Id, "history", hash + ".json"))),
            "foundation: undo snapshots persist separately instead of rewriting every full project per click");
        var detached = repo.Open(p.Id).Project;
        detached.Spaces.Clear();
        check(repo.Open(p.Id).Project.Spaces.Count == 1, "foundation: cached project cannot be changed by mutating a returned snapshot");
        var externalRepo = new ProjectRepository(root);
        var external = externalRepo.Open(p.Id).Project;
        externalRepo.Apply(Command("cmd-external-cache", external.Revision, Rename("Внешнее изменение")));
        check(repo.Open(p.Id).Project.Name == "Внешнее изменение", "foundation: repository cache sees external atomic writes");
        if (Environment.GetEnvironmentVariable("THEEND_BENCH_PROJECT") is { Length: > 0 } benchmarkFile)
        {
            var source = new ProjectStore(ContractJson.Read<ProjectDocument>(JsonDocument.Parse(File.ReadAllText(benchmarkFile)).RootElement.GetProperty("project").GetRawText()), [], [], []);
            var benchmarkRoot = Path.Combine(Path.GetTempPath(), "theend-cache-benchmark-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(benchmarkRoot, source.Project.Id));
            File.Copy(benchmarkFile, Path.Combine(benchmarkRoot, source.Project.Id, "project.json"));
            var sourceHistory = Path.Combine(Path.GetDirectoryName(benchmarkFile)!, "history");
            if (Directory.Exists(sourceHistory))
            {
                var targetHistory = Path.Combine(benchmarkRoot, source.Project.Id, "history"); Directory.CreateDirectory(targetHistory);
                foreach (var file in Directory.GetFiles(sourceHistory, "*.json")) File.Copy(file, Path.Combine(targetHistory, Path.GetFileName(file)));
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (var i = 0; i < 20; i++) new ProjectRepository(benchmarkRoot).Open(source.Project.Id);
            var coldMs = clock.Elapsed.TotalMilliseconds;
            var cachedRepo = new ProjectRepository(benchmarkRoot); cachedRepo.Open(source.Project.Id); clock.Restart();
            for (var i = 0; i < 20; i++) cachedRepo.Open(source.Project.Id);
            Console.WriteLine($"BENCH project {new FileInfo(benchmarkFile).Length} bytes: cold opens {coldMs / 20:F2} ms, cached opens {clock.Elapsed.TotalMilliseconds / 20:F2} ms");
            if (source.Project.Placements.FirstOrDefault() is { } prototype)
            {
                var revision = cachedRepo.Open(source.Project.Id).Project.Revision;
                var timings = new List<double>();
                for (var i = 0; i < 20; i++)
                {
                    clock.Restart();
                    var result = cachedRepo.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-bench-" + i, ProjectId = source.Project.Id, ExpectedRevision = revision + i, Type = "editor.batch",
                        Operations = [new() { Type = "object.place", Name = null, Width = null, Depth = null, AssetId = null, Placement = prototype with { Id = "object-bench-" + i } }] });
                    if (!result.Result.Accepted) throw new Exception("Placement benchmark rejected");
                    timings.Add(clock.Elapsed.TotalMilliseconds);
                }
                Console.WriteLine($"BENCH placement persisted: avg {timings.Average():F2} ms, max {timings.Max():F2} ms (20 placements on a copy)");
            }
        }
        // Kept as reproducible evidence in temp, never touches real project or content storage.
        Console.WriteLine("Foundation fixture repository: " + root);
    }
}
