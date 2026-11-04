using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;

/// <summary>P0-003 acceptance: round trips, references, ID collisions, versions, recovery, reimport, save rebase (ADR-006).</summary>
static class DataModelChecks
{
    static readonly AttackProfile Blow = new() { Damage = 20, Range = 1.6, ArcDegrees = 90, WindupMs = 100, ActiveMs = 100, RecoveryMs = 200 };
    static EditOperation Op(string type) => new() { Type = type, Name = null, Width = null, Depth = null, AssetId = null };

    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        var root = Path.Combine(Path.GetTempPath(), "theend-datamodel-" + Guid.NewGuid().ToString("N"));
        try { Scenario(root, check, reject); }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    static string Refusal(Action action)
    {
        try { action(); return ""; }
        catch (Exception e) when (e is InvalidDataException or System.Text.Json.JsonException or IOException) { return e.Message; }
    }

    static void Scenario(string root, Action<bool, string> check, Action<Action, string> reject)
    {
        var repository = new ProjectRepository(root);
        var project = repository.Create(new() { Name = "Модель данных", Width = 60, Depth = 60 }).Project;
        EditResponse Edit(params EditOperation[] operations)
        {
            var current = repository.Open(project.Id).Project;
            return repository.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = current.Id,
                ExpectedRevision = current.Revision, Type = "editor.batch", Operations = [.. operations] });
        }
        var art = repository.ImportMarker(project.Id, "npc");
        WorldPlacement Place(string id, string kind, double x, double z, string? definition) => new()
        {
            Id = id, AssetId = art.Id, SpaceId = "world-main", X = x, Z = z, Width = 2, Height = 2, Rotation = 0, Kind = kind, Name = id,
            Overrides = definition is null ? null : new() { Links = new() { DefinitionId = definition } }
        };
        check(Edit(
            Op("item.upsert") with { Item = new() { Id = "sword", Name = "Меч", Kind = "weapon", Price = 10, Attack = Blow } },
            Op("item.upsert") with { Item = new() { Id = "potion", Name = "Зелье", Kind = "consumable", Price = 5, Heal = 40 } },
            Op("skill.upsert") with { Skill = new() { Id = "bolt", Name = "Стрела", Shape = "projectile", Damage = 30, Range = 12, Radius = .35, Speed = 18, WindupMs = 100, DelayMs = 0, CooldownMs = 4000 } },
            Op("character.upsert") with { Character = new() { Id = "hero", Name = "Герой «Ё»", Role = "player", MaxHp = 100, Armor = 0, MoveSpeed = 5, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = Blow, SkillIds = ["bolt"] } },
            Op("character.upsert") with { Character = new() { Id = "master", Name = "Мастер", Role = "neutral", MaxHp = 50, Armor = 0, MoveSpeed = 2, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = Blow, Dialogue = "Привет." } },
            Op("zone.upsert") with { Zone = new() { Id = "field", Name = "Поле", Type = "location", Shape = "circle", X = 30, Z = 30, Radius = 4, RequiresDiscovery = true } },
            Op("quest.upsert") with { Quest = new() { Id = "walk", Name = "Прогулка", GiverCharacterId = "master", OfferText = "Иди.", ProgressText = "Иди дальше.", CompleteText = "Спасибо.", RewardGold = 7, RewardXp = 3,
                Steps = [new() { Id = "s1", Title = "К полю", Objectives = [new() { Id = "go", Type = "enterZone", TargetId = "field", Count = 1, Text = "Дойти до поля" }] }] } },
            Op("gameplay.set") with { Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 11, StartingItemIds = ["sword", "potion"] } },
            Op("object.place") with { Placement = Place("spawn", "spawn", 10, 10, null) },
            Op("object.place") with { Placement = Place("master-1", "npc", 12, 10, "master") }).Result.Accepted, "data model: complete project saved through one command");

        // Round trips: every value survives write -> read -> write, including non-ASCII text.
        var current = repository.Open(project.Id).Project;
        var projectJson = ContractJson.Write(current);
        check(current.Items.Count == 2 && current.Skills.Count == 1 && current.Zones.Count == 1 && current.Quests[0].Steps.Count == 1 && current.Placements.Count == 2
            && ContractJson.Write(ContractJson.Read<ProjectDocument>(projectJson)) == projectJson, "data model: full project round trip is exact");
        var sessions = new PackageSessions(repository);
        var first = sessions.Publish(project.Id, current.Revision);
        var packageJson = ContractJson.Write(first);
        check(ContractJson.Write(ContractJson.Read<ContentPackage>(packageJson)) == packageJson, "data model: package round trip is exact");
        var play = sessions.Play(first.Id);
        var saveId = play.Session.Id;
        sessions.Input(saveId, new() { Type = "moveTo", X = 20, Z = 10 });
        for (var i = 0; i < 30; i++) sessions.Tick();
        var saved = sessions.Save(saveId);
        var saveJson = ContractJson.Write(saved);
        check(saved.World is { } savedWorld && savedWorld.Gold == 11 && savedWorld.Actors.Count == 2 && ContractJson.Write(ContractJson.Read<GameSave>(saveJson)) == saveJson, "data model: full save round trip is exact");

        // Missing references: a draft may be incomplete, Publish may not.
        check(Edit(Op("quest.upsert") with { Quest = new() { Id = "broken", Name = "Сломанный", GiverCharacterId = "master", OfferText = "-", ProgressText = "-", CompleteText = "-", RewardGold = 0, RewardXp = 0, RewardItemIds = ["nope"],
            Steps = [new() { Id = "s1", Title = "-", Objectives = [new() { Id = "go", Type = "enterZone", TargetId = "field", Count = 1, Text = "-" }] }] } }).Result.Accepted, "data model: draft may hold a missing reference");
        var draft = repository.Open(project.Id).Project;
        check(GameplayRules.Diagnose(draft).Errors.Any(e => e.Path == "quests[broken].rewardItemIds"), "data model: missing reference is reported with its path");
        reject(() => sessions.Publish(project.Id, draft.Revision), "data model: missing reference blocks Publish");
        check(Edit(Op("quest.remove") with { DefinitionId = "broken" }).Result.Accepted, "data model: draft repaired");
        var before = repository.Open(project.Id).Project.Revision;
        var badAsset = Edit(Op("object.place") with { Placement = Place("ghost", "object", 5, 5, null) with { AssetId = "no-such-asset" } });
        check(!badAsset.Result.Accepted && repository.Open(project.Id).Project.Revision == before, "data model: missing asset rejects the whole command");

        // ID collisions.
        check(!Edit(Op("skill.upsert") with { Skill = new() { Id = "sword", Name = "X", Shape = "projectile", Damage = 1, Range = 1, Radius = 1, Speed = 1, WindupMs = 0, DelayMs = 0, CooldownMs = 0 } }).Result.Accepted, "data model: skill cannot take an item ID");
        check(!Edit(Op("zone.upsert") with { Zone = new() { Id = "bolt", Name = "X", Type = "location", Shape = "circle", X = 1, Z = 1, Radius = 1 } }).Result.Accepted, "data model: zone cannot take a skill ID");
        check(!Edit(Op("object.place") with { Placement = Place("spawn", "object", 5, 5, null) }).Result.Accepted, "data model: placement ID cannot repeat");

        // Damaged or foreign files are refused, stay as found, and work again once a good copy returns.
        var projectFile = Path.Combine(repository.DirectoryFor(project.Id), "project.json");
        void Refused(string file, Func<string, string> damage, Action read, string text)
        {
            var good = File.ReadAllBytes(file);
            var bad = damage(Encoding.UTF8.GetString(good));
            File.WriteAllText(file, bad);
            check(Refusal(read).Length > 0 && File.ReadAllText(file) == bad, text + " is refused and the file stays as found");
            File.WriteAllBytes(file, good);
            check(Refusal(read).Length == 0, text + " recovers after a good copy returns");
        }
        static string Set(string json, Action<JsonNode> change) { var node = JsonNode.Parse(json)!; change(node); return node.ToJsonString(); }
        void OpenFresh() => new ProjectRepository(root).Open(project.Id);
        Refused(projectFile, json => Set(json, n => n["project"]!["items"]![1]!["id"] = "sword"), OpenFresh, "data model: repeated definition ID on disk");
        Refused(projectFile, json => Set(json, n => n["project"]!["schemaVersion"] = 2), OpenFresh, "data model: unknown project schema version");
        Refused(projectFile, json => Set(json, n => n["formatVersion"] = 3), OpenFresh, "data model: unknown storage format version");
        Refused(projectFile, json => json[..(json.Length / 2)], OpenFresh, "data model: truncated project file");
        var packageFile = Path.Combine(root, "packages", first.Id, "package.json");
        Refused(packageFile, json => Set(json, n => n["rulesVersion"] = "foundation-2"), () => sessions.LoadPackage(first.Id), "data model: unknown package rules version");
        var saveFile = Path.Combine(root, "saves", saveId + ".json");
        void RestoreSave() => sessions.Restore(saveId, first.Id);
        Refused(saveFile, json => Set(json, n => n["rulesVersion"] = "foundation-2"), RestoreSave, "data model: unknown save rules version");
        Refused(saveFile, json => Set(json, n => n["schemaVersion"] = 2), RestoreSave, "data model: unknown save schema version");
        Refused(saveFile, json => json[..(json.Length / 2)], RestoreSave, "data model: truncated save");

        // Known limit (ADR-006): a missing history snapshot blocks opening; the project file itself is untouched.
        var snapshot = Directory.GetFiles(Path.Combine(repository.DirectoryFor(project.Id), "history"), "*.json")
            .First(path => File.ReadAllText(projectFile).Contains(Path.GetFileNameWithoutExtension(path), StringComparison.Ordinal));
        File.Move(snapshot, snapshot + ".away");
        check(Refusal(OpenFresh).Length > 0, "data model: missing history snapshot is refused, not silently dropped");
        File.Move(snapshot + ".away", snapshot);
        check(Refusal(OpenFresh).Length == 0, "data model: project opens again when its history returns");

        // Reimporting Composer art keeps game IDs and every authored property.
        Definitions Authored() { var p = repository.Open(project.Id).Project; return new(ContractJson.Write(p.Items), ContractJson.Write(p.Skills), ContractJson.Write(p.Characters), ContractJson.Write(p.Quests), ContractJson.Write(p.Zones)); }
        var imported = repository.ImportComposerPackage(project.Id, repository.Open(project.Id).Project.Revision, "composer-project", "entity", "hero", "1", ComposerZip(1000)).Project.ComposerImports.Single();
        check(Edit(Op("object.place") with { Placement = Place("statue", "object", 20, 20, null) with { AssetId = imported.AtlasAssetId } }).Result.Accepted, "data model: imported art placed on the map");
        var authored = Authored();
        var reimported = repository.ImportComposerPackage(project.Id, repository.Open(project.Id).Project.Revision, "composer-project", "entity", "hero", "2", ComposerZip(1500)).Project;
        check(reimported.ComposerImports.Single().AtlasAssetId == imported.AtlasAssetId && reimported.ComposerImports.Single().ImportRevision == 2
            && reimported.Placements.Single(x => x.Id == "statue").AssetId == imported.AtlasAssetId, "data model: reimport keeps the asset ID and the placement");
        check(Authored() == authored, "data model: reimport does not touch items, skills, characters, quests or zones");

        // Rebase: a save continues on a new publication without touching the save file.
        check(Edit(Op("item.upsert") with { Item = new() { Id = "potion", Name = "Большое зелье", Kind = "consumable", Price = 9, Heal = 60 } },
                   Op("item.upsert") with { Item = new() { Id = "gem", Name = "Камень", Kind = "material", Price = 1 } }).Result.Accepted, "data model: content edited after the save");
        var second = sessions.Publish(project.Id, repository.Open(project.Id).Project.Revision);
        var fileBefore = File.ReadAllBytes(saveFile);
        check(second.Id != first.Id, "data model: edited content gets a new package");
        reject(() => sessions.Restore(saveId, second.Id), "data model: plain load still refuses a foreign package");
        var rebased = sessions.RebaseSave(saveId, second.Id).Session;
        var hero = saved.World!.Actors[0]; var moved = rebased.World!.Actors[0];
        check(rebased.Id != saveId && rebased.PackageId == second.Id && rebased.PackageHash == second.Hash && rebased.WorldTick == saved.WorldTick
            && moved.X == hero.X && moved.Z == hero.Z && rebased.World.Gold == 11 && rebased.World.Bag.SequenceEqual(saved.World.Bag), "data model: rebase keeps tick, position, gold and bag on the new package");
        check(File.ReadAllBytes(saveFile).SequenceEqual(fileBefore), "data model: rebase leaves the original save file untouched");
        check(sessions.Restore(saveId, first.Id).Session.WorldTick == saved.WorldTick, "data model: the original save still loads on its own package");
        sessions.Tick();
        check(sessions.Snapshot(rebased.Id).WorldTick == rebased.WorldTick + 1, "data model: rebased session runs");
        check(Edit(Op("gameplay.set") with { Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 11, StartingItemIds = ["sword"] } },
                   Op("item.remove") with { DefinitionId = "potion" }).Result.Accepted, "data model: item removed from content");
        var third = sessions.Publish(project.Id, repository.Open(project.Id).Project.Revision);
        check(Refusal(() => sessions.RebaseSave(saveId, third.Id)).Contains("potion", StringComparison.Ordinal), "data model: rebase refuses removed content and names it");
        var other = repository.Create(new() { Name = "Другой", Width = 20, Depth = 20 }).Project;
        var foreign = sessions.Publish(other.Id, other.Revision);
        check(Refusal(() => sessions.RebaseSave(saveId, foreign.Id)).Contains("другому проекту", StringComparison.Ordinal), "data model: rebase refuses a package of another project");
    }

    sealed record Definitions(string Items, string Skills, string Characters, string Quests, string Zones);

    static byte[] ComposerZip(double duration)
    {
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aL1sAAAAASUVORK5CYII=");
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
}
