using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;

static class GameplayChecks
{
    static readonly AttackProfile Sword = new() { Damage = 20, Range = 1.6, ArcDegrees = 90, WindupMs = 100, ActiveMs = 100, RecoveryMs = 200 };
    static EditOperation Op(string type) => new() { Type = type, Name = null, Width = null, Depth = null, AssetId = null };

    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        // Read-only: packages published before gameplay definitions existed keep their hash.
        var userRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TheEnd", "projects");
        if (Environment.GetEnvironmentVariable("THEEND_CHECK_USER_WORLDS") == "1" && Directory.Exists(Path.Combine(userRoot, "packages")))
        {
            var existing = new PackageSessions(new ProjectRepository(userRoot));
            var ids = Directory.GetDirectories(Path.Combine(userRoot, "packages"), "package-*").Select(Path.GetFileName).OfType<string>().ToList();
            check(ids.All(id => existing.LoadPackage(id).Id == id), $"{ids.Count} existing published packages still verify");
        }
        var root = Path.Combine(Path.GetTempPath(), "theend-gameplay-" + Guid.NewGuid().ToString("N"));
        try { Scenario(root, check, reject); }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    static void Scenario(string root, Action<bool, string> check, Action<Action, string> reject)
    {
        var repository = new ProjectRepository(root);
        var project = repository.Create(new() { Name = "Арена", Width = 60, Depth = 60 }).Project;
        EditResponse Edit(params EditOperation[] operations)
        {
            var current = repository.Open(project.Id).Project;
            return repository.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = current.Id,
                ExpectedRevision = current.Revision, Type = "editor.batch", Operations = [.. operations] });
        }
        var marker = repository.ImportMarker(project.Id, "arena");
        var npcArt = repository.ImportMarker(project.Id, "npc");
        var enemyArt = repository.ImportMarker(project.Id, "enemy");
        WorldPlacement Place(string id, string kind, double x, double z, string asset, string? definition) => new()
        {
            Id = id, AssetId = asset, SpaceId = "world-main", X = x, Z = z, Width = 2, Height = 2, Rotation = 0, Kind = kind, Name = id,
            Overrides = definition is null ? null : new() { Links = new() { DefinitionId = definition } }
        };
        var definitions = Edit(
            Op("item.upsert") with { Item = Made.Iron }, Op("item.upsert") with { Item = new() { Id = "sword", Name = "Меч", Kind = "weapon", Composition = Made.OfIron, Price = 10, Attack = Sword } },
            Op("item.upsert") with { Item = new() { Id = "potion", Name = "Зелье", Kind = "consumable", Composition = Made.OfIron, Price = 5, Heal = 40 } },
            Op("item.upsert") with { Item = new() { Id = "fang", Name = "Клык", Kind = "quest", Composition = Made.OfIron, Price = 0 } },
            Op("character.upsert") with { Character = new() { Id = "hero", Name = "Герой", Role = "player", MaxHp = 100, Armor = 0, MoveSpeed = 5, AggroRadius = 0, RewardGold = 0, RewardXp = 0,
                Attack = Sword with { Damage = 5 } } },
            Op("character.upsert") with { Character = new() { Id = "master", Name = "Мастер арены", Role = "neutral", MaxHp = 50, Armor = 0, MoveSpeed = 2, AggroRadius = 0, RewardGold = 0, RewardXp = 0,
                Attack = Sword, Dialogue = "Добро пожаловать." } },
            Op("character.upsert") with { Character = new() { Id = "bandit", Name = "Разбойник", Role = "hostile", MaxHp = 40, Armor = 0, MoveSpeed = 2.5, AggroRadius = 6, RewardGold = 3, RewardXp = 5,
                Attack = new() { Damage = 10, Range = 1.3, ArcDegrees = 80, WindupMs = 600, ActiveMs = 100, RecoveryMs = 500 }, LootItemIds = ["fang"] } },
            Op("arena.upsert") with { Arena = new() { Id = "ring", Name = "Песчаная арена", Radius = 9, RewardGold = 50, RewardXp = 20, RewardItemIds = ["potion"],
                Waves = [new() { CharacterId = "bandit", Count = 1 }, new() { CharacterId = "bandit", Count = 2 }] } },
            Op("quest.upsert") with { Quest = new() { Id = "trial", Name = "Испытание", GiverCharacterId = "master", OfferText = "Победи на арене.", ProgressText = "Арена ждёт.",
                CompleteText = "Достойно!", RewardGold = 100, RewardXp = 40, RewardItemIds = [],
                Objectives = [new() { Id = "win", Type = "winArena", TargetId = "ring", Count = 1, Text = "Победить на арене" },
                              new() { Id = "back", Type = "talk", TargetId = "master", Count = 1, Text = "Вернуться к мастеру" }] } },
            Op("gameplay.set") with { Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = ["sword"] } });
        check(definitions.Result.Accepted, "items, characters, arena, quest and player settings saved through one editor command");
        check(!Edit(Op("item.upsert") with { Item = new() { Id = "ring", Name = "Кольцо", Kind = "material", Price = 1 } }).Result.Accepted, "definition IDs are unique across items/characters/arenas/quests");
        check(!Edit(Op("item.upsert") with { Item = new() { Id = "x", Name = "X", Kind = "material", Price = 1 }, Placement = Place("p", "object", 1, 1, marker.Id, null) }).Result.Accepted, "extra payload in an operation is rejected");
        var removal = Edit(Op("character.remove") with { DefinitionId = "bandit" });
        check(!removal.Result.Accepted && removal.Result.Diagnostics[0].Message.Contains("арена"), "used definition cannot be removed; usage is named");

        var sessions = new PackageSessions(repository);
        var current = repository.Open(project.Id).Project;
        reject(() => sessions.Publish(project.Id, current.Revision), "publish blocked while quest giver and arena are not on the map");
        check(GameplayRules.Diagnose(current).Errors.Any(e => e.Path == "quests[trial].giverCharacterId"), "diagnostic names the quest path and reason");

        check(Edit(Op("object.place") with { Placement = Place("spawn", "spawn", 10, 30, marker.Id, null) },
                   Op("object.place") with { Placement = Place("master-1", "npc", 12, 30, npcArt.Id, "master") },
                   Op("object.place") with { Placement = Place("arena-1", "object", 35, 30, marker.Id, "ring") },
                   Op("object.place") with { Placement = Place("bandit-1", "npc", 10, 10, enemyArt.Id, "bandit") }).Result.Accepted, "spawn, quest giver, arena and enemy placed");
        current = repository.Open(project.Id).Project;
        check(GameplayRules.Diagnose(current).Errors.Count == 0, "complete content passes gameplay diagnostics");
        var package = sessions.Publish(project.Id, current.Revision);
        var packageFiles = Directory.GetFiles(Path.Combine(root, "packages", package.Id), "*", SearchOption.AllDirectories);
        check(packageFiles.Length == 1 && current.Assets.All(asset => File.Exists(Path.Combine(root, "packages", "blobs", asset.Uri))),
            "package keeps only package.json; assets go once into the shared content-addressed store");
        var blobTime = File.GetLastWriteTimeUtc(Path.Combine(root, "packages", "blobs", current.Assets[0].Uri));
        check(sessions.Publish(project.Id, current.Revision).Id == package.Id && File.GetLastWriteTimeUtc(Path.Combine(root, "packages", "blobs", current.Assets[0].Uri)) == blobTime,
            "republishing the same project copies nothing again");
        var play = sessions.Play(package.Id);
        var id = play.Session.Id;
        GameWorldState World() => sessions.Snapshot(id).World!;
        ActorState Actor(string actor) => World().Actors.Single(a => a.Id == actor);
        void Steps(int n) { for (var i = 0; i < n; i++) sessions.Tick(); }
        check(World().EquippedWeaponId == "sword" && Actor("player").X == 10, "hero spawns at the spawn point with the starting weapon equipped");

        // Melee: geometry decides the hit, one damage per swing.
        var world = new GameWorld(package.Project);
        world.Input(new() { Type = "attack", TargetId = "bandit-1" });
        for (var i = 0; i < 30 * 8 && world.State().Actors.Single(a => a.Id == "bandit-1").Hp == 40; i++) world.Step();
        var bandit = world.State().Actors.Single(a => a.Id == "bandit-1");
        check(Math.Abs(bandit.Hp - (40 - 20 * HeroRules.WeaponPower(null, null, null, false))) < 1e-6, $"hero walks up and one swing deals exactly one hit (hp {bandit.Hp})");
        for (var i = 0; i < 30 * 6 && world.State().Actors.Single(a => a.Id == "bandit-1").Action != "dead"; i++) world.Step();
        var after = world.State();
        check(after.Actors.Single(a => a.Id == "bandit-1").Action == "dead" && after.Gold == 3 && after.Xp == 5 && !after.Bag.Contains("fang") && after.GroundPouches.Single().Stacks.Single() is { ItemId: "fang", Quantity: 1 }, "killed enemy grants gold and xp, its loot lies in a pouch");
        world.Input(new() { Type = "takeAll", TargetId = after.GroundPouches.Single().Id });
        for (var i = 0; i < 30 * 5 && world.State().GroundPouches.Count > 0; i++) world.Step();
        check(world.Bag.Contains("fang") && world.State().GroundPouches.Count == 0, "the hero walks up, takes the loot and the empty pouch is gone");

        // Dodge: leaving the swing arc during the enemy windup avoids all damage.
        var dodge = new GameWorld(package.Project);
        var hp = dodge.State().Actors[0].Hp;
        dodge.Input(new() { Type = "moveTo", X = 10, Z = 11.2 });
        var windupSeen = false;
        for (var i = 0; i < 30 * 10 && !windupSeen; i++) { dodge.Step(); windupSeen = dodge.State().Actors.Single(a => a.Id == "bandit-1").Action == "windup"; }
        check(windupSeen, "enemy telegraphs its attack with a windup");
        dodge.Input(new() { Type = "moveTo", X = 10, Z = 20 });
        for (var i = 0; i < 30; i++) dodge.Step();
        check(dodge.State().Actors[0].Hp == hp, "stepping out of the telegraphed arc avoids the hit");

        // Arena + quest end to end through the live session.
        sessions.Input(id, new() { Type = "interact", TargetId = "master-1" });
        Steps(30);
        check(World().Quests.Single().QuestId == "trial" && World().Quests.Single().Status == "active", "talking to the giver starts the quest");
        sessions.Input(id, new() { Type = "interact", TargetId = "arena-1" });
        Steps(30 * 8);
        check(World().Arena is { Wave: 0 } && World().Actors.Count(a => a.ArenaRunId is not null && a.Team == "hostile") == 1, "arena run starts with wave 1");
        for (var guard = 0; guard < 30 * 120 && World().Arena is not null; guard++)
        {
            var target = World().Actors.FirstOrDefault(a => a.ArenaRunId is not null && a.Team == "hostile" && a.Action != "dead");
            if (target is not null && Actor("player").Order == "none") sessions.Input(id, new() { Type = "attack", TargetId = target.Id });
            Steps(1);
            if (Actor("player").Hp < 40) sessions.Input(id, new() { Type = "use", ItemId = World().Bag.Contains("potion") ? "potion" : "sword" });
        }
        var won = World();
        check(won.Arena is null && won.Log.Any(e => e.Text.Contains("Победа на арене")) && won.Bag.Contains("potion"), "both waves cleared: arena won with gold and item reward");
        check(won.Quests.Single().ObjectiveIndex == 1, "arena victory advances the quest objective");
        check(won.Actors.Count(a => a.ArenaRunId is not null && a.Action == "dead") == 3, "all three arena enemies stay as corpses after waves and victory");
        sessions.Input(id, new() { Type = "interact", TargetId = "master-1" });
        Steps(30 * 10);
        var done = World();
        check(done.Quests.Single().Status == "completed" && done.Gold >= 150, "returning to the giver completes the quest and pays the reward");

        // Save and load restore the world exactly.
        var saved = sessions.Save(id);
        var restored = sessions.Restore(saved.Id, package.Id);
        check(ContractJson.Write(restored.Session.World) == ContractJson.Write(saved.World), "save/load restores hero, bag, quests and enemies");
        reject(() => GameWorld.Restore(package.Project, saved.World! with { Bag = ["no-such-item"] }, 0), "save with unknown item rejected");
    }
}
