using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>P0-006 acceptance: drawn side, Composer characters, self-contained packages, rules independent of art (ADR-009).</summary>
static class VisualChecks
{
    static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aL1sAAAAASUVORK5CYII=");
    static EditOperation Op(string type) => new() { Type = type, Name = null, Width = null, Depth = null, AssetId = null };

    static void WriteClip(string folder, string clip, byte[]? image = null)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, clip + ".png"), image ?? Png);
        File.WriteAllText(Path.Combine(folder, clip + ".json"), JsonSerializer.Serialize(new { label = clip, fps = 12, loops = true, cols = 1, rows = 1, frameWidth = 1, frameHeight = 1,
            camera = new { x = -50, y = -100, size = 300 }, frames = new[] { new { x = 0, y = 0, w = 1, h = 1, rootPivot = new { x = .5, y = 1 } } } }));
    }

    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        var root = Path.Combine(Path.GetTempPath(), "theend-visuals-" + Guid.NewGuid().ToString("N"));
        try { Scenario(root, check, reject); }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    static void Scenario(string root, Action<bool, string> check, Action<Action, string> reject)
    {
        // Drawn side: only left and right, the last side survives vertical movement, no flutter around zero.
        bool Walk(bool start, params double[] directions) { var left = start; foreach (var x in directions) left = VisualFacing.IsLeft(left, x); return left; }
        check(VisualFacing.IsLeft(false, -1) && !VisualFacing.IsLeft(true, 1), "visuals: left and right follow the movement");
        check(VisualFacing.IsLeft(true, 0) && !VisualFacing.IsLeft(false, 0), "visuals: moving straight up or down keeps the last side");
        check(VisualFacing.IsLeft(false, -Math.Sqrt(.5)) && !VisualFacing.IsLeft(true, Math.Sqrt(.5)), "visuals: diagonals take the nearest side");
        check(Walk(true, .1, -.1, .19, -.19, 0) && !Walk(false, .1, -.1, .19, -.19, 0), "visuals: small sideways wobble does not flutter the side");

        // Library: characters exported from Composer next to the bare chibi.
        var packs = Path.Combine(root, "packs");
        foreach (var clip in ComposerPackLibrary.ChibiMotions)
        {
            WriteClip(Path.Combine(packs, "chibi-tokens-v1", "sprites"), clip);
            WriteClip(Path.Combine(packs, "chibi-characters-v1", "knight"), clip);
        }
        File.WriteAllText(Path.Combine(packs, "chibi-characters-v1", "manifest.json"), """{"id":"chibi-characters-v1","characters":[{"id":"knight","name":"Рыцарь","clips":[]}]}""");
        Directory.CreateDirectory(Path.Combine(packs, "unknown-pack"));
        var library = new ComposerPackLibrary(packs);
        check(library.CharacterMotionSets().SequenceEqual([("chibi:knight", "Рыцарь")]) && library.Find("chibi_knight_walk").Entry.Group == "chibi-motion" && library.Find("chibi_walk").Entry.Group == "chibi-motion",
            "visuals: a Composer character is indexed beside the bare chibi");
        check(library.Index().Diagnostics.Any(d => d.Code == "library.pack_not_connected" && d.Path == "unknown-pack"), "visuals: a pack folder nobody reads is reported");
        check(ComposerPackLibrary.MotionEntryId("chibi-adult", "idle") == "chibi_idle" && ComposerPackLibrary.MotionEntryId("chibi:knight", "idle") == "chibi_knight_idle", "visuals: motion set maps to clips");
        reject(() => ContractJson.Read<CharacterDefinition>("""{"id":"x","name":"x","role":"player","maxHp":1,"armor":0,"moveSpeed":1,"aggroRadius":0,"rewardGold":0,"rewardXp":0,"attack":{"damage":1,"range":1,"arcDegrees":1,"windupMs":0,"activeMs":0,"recoveryMs":0},"motionSet":"плохое имя"}"""), "visuals: a malformed motion set is rejected");

        // Package: art goes inside, so the published game does not need the pack folder.
        var repository = new ProjectRepository(Path.Combine(root, "projects"));
        var created = repository.Create(new() { Name = "Внешность", Width = 80, Depth = 80 }).Project;
        var art = repository.ImportMarker(created.Id, "npc");
        var punch = new AttackProfile { Damage = 5, Range = 1.2, ArcDegrees = 90, WindupMs = 100, ActiveMs = 100, RecoveryMs = 200 };
        CharacterDefinition Hero(string? set) => new() { Id = "hero", Name = "Герой", Role = "player", MaxHp = 100, Armor = 0, MoveSpeed = 5, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = punch, MotionSet = set };
        void Command(params EditOperation[] operations)
        {
            var current = repository.Open(created.Id).Project;
            var result = repository.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = created.Id, ExpectedRevision = current.Revision, Type = "editor.batch", Operations = [.. operations] });
            if (!result.Result.Accepted) throw new InvalidDataException(result.Result.Diagnostics[0].Message);
        }
        Command(Op("item.upsert") with { Item = Made.Iron }, Op("item.upsert") with { Item = new() { Id = "sword", Name = "Меч", Kind = "weapon", Composition = Made.OfIron, Price = 1, Attack = punch } },
            Op("skill.upsert") with { Skill = new() { Id = "bolt", Name = "Стрела", Shape = "projectile", Damage = 1, Range = 5, Radius = 1, Speed = 5, WindupMs = 0, DelayMs = 0, CooldownMs = 0 } },
            Op("character.upsert") with { Character = Hero("chibi:knight") },
            Op("gameplay.set") with { Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = ["sword"] } },
            Op("object.place") with { Placement = new() { Id = "spawn", AssetId = art.Id, SpaceId = "world-main", X = 40, Z = 40, Width = 1, Height = 1, Rotation = 0, Kind = "spawn" } });
        ProjectDocument Now() => repository.Open(created.Id).Project;
        var sessions = new PackageSessions(repository, library);
        var package = sessions.Publish(created.Id, Now().Revision);
        check(package.Visuals.Count(v => v.EntryId == ComposerPackLibrary.PouchEntry) == 1 && package.Visuals.Count == ComposerPackLibrary.ChibiMotions.Length + 1 && package.Visuals.Where(v => v.EntryId != ComposerPackLibrary.PouchEntry).All(v => v.EntryId.StartsWith("chibi_knight_", StringComparison.Ordinal) && v.Clip is not null && sessions.VisualFile(v.Image) is not null),
            "visuals: the package holds the character's clips and their data, and the pouch for what lies on the ground");
        check(sessions.Publish(created.Id, Now().Revision).Id == package.Id, "visuals: publishing unchanged art returns the same package");
        var loaded = sessions.LoadPackage(package.Id);
        check(ContractJson.Write(loaded.Visuals) == ContractJson.Write(package.Visuals), "visuals: the list survives reload");

        Directory.Move(packs, packs + ".away");
        var withoutFolder = new PackageSessions(repository, new ComposerPackLibrary(packs));
        var reloaded = withoutFolder.LoadPackage(package.Id);
        check(reloaded.Visuals.All(v => withoutFolder.VisualFile(v.Image) is not null && (v.Clip is null || withoutFolder.VisualFile(v.Clip) is not null)), "visuals: the published package needs no pack folder");
        var played = withoutFolder.Play(package.Id);
        withoutFolder.Tick();
        check(withoutFolder.Snapshot(played.Session.Id).WorldTick == 1, "visuals: Play runs without the pack folder");
        Directory.Move(packs + ".away", packs);

        WriteClip(Path.Combine(packs, "chibi-characters-v1", "knight"), "walk", [.. Png, 0]);
        var redrawn = new PackageSessions(repository, new ComposerPackLibrary(packs)).Publish(created.Id, Now().Revision);
        check(redrawn.Id != package.Id && sessions.LoadPackage(package.Id).Visuals.Single(v => v.EntryId == "chibi_knight_walk").Image.Sha256 != redrawn.Visuals.Single(v => v.EntryId == "chibi_knight_walk").Image.Sha256,
            "visuals: redrawn art makes a new package, the old one keeps its art");
        var file = Path.Combine(repository.Root, "packages", package.Id, "package.json");
        var good = File.ReadAllBytes(file);
        var node = JsonNode.Parse(Encoding.UTF8.GetString(good))!;
        node["visuals"]![0]!["image"]!["sha256"] = new string('0', 64);
        File.WriteAllText(file, node.ToJsonString());
        reject(() => sessions.LoadPackage(package.Id), "visuals: a tampered visual list is rejected");
        File.WriteAllBytes(file, good);

        // Old packages and projects without motion sets stay exactly as they were.
        var noArt = new PackageSessions(repository);
        var plain = noArt.Publish(created.Id, Now().Revision);
        check(plain.Visuals.Count == 0 && plain.Hash == PackageSessions.PackageHash(Now()), "visuals: without a library the package and its hash are as before");

        // A lost art file changes nothing for the rules.
        var lost = sessions.VisualFile(package.Visuals[0].Image)!;
        File.Move(lost, lost + ".away");
        var damaged = sessions.Play(package.Id);
        for (var i = 0; i < 5; i++) sessions.Tick();
        check(sessions.VisualFile(package.Visuals[0].Image) is null && sessions.Snapshot(damaged.Session.Id).WorldTick == 5, "visuals: a missing art file leaves the game running");
        File.Move(lost + ".away", lost);

        // Rules do not depend on art: same inputs give the same state with any look, and looks do not move anyone.
        string Script(string? set)
        {
            var project = Now();
            var world = new GameWorld(project with { Characters = [.. project.Characters.Where(c => c.Id != "hero"), Hero(set)] });
            world.Input(new() { Type = "moveTo", X = 60, Z = 40 });
            for (var i = 0; i < 40; i++) world.Step();
            world.Input(new() { Type = "cast", SkillId = "bolt", X = 40, Z = 40 });
            for (var i = 0; i < 40; i++) world.Step();
            world.Input(new() { Type = "moveTo", X = 60, Z = 10 });
            for (var i = 0; i < 40; i++) world.Step();
            return ContractJson.Write(world.State());
        }
        var baseline = Script(null);
        check(baseline == Script("chibi-adult") && baseline == Script("chibi:knight") && baseline == Script("chibi:never-exported"), "visuals: any look, even a missing one, gives identical game state");
        var gear = new GameWorld(Now());
        var (x, z) = (gear.State().Actors[0].X, gear.State().Actors[0].Z);
        gear.Input(new() { Type = "unequip", ItemId = "sword" }); gear.Step();
        gear.Input(new() { Type = "equip", ItemId = "sword" }); gear.Step();
        gear.Input(new() { Type = "toggleCombat" }); gear.Step();
        check(gear.State().Actors[0].X == x && gear.State().Actors[0].Z == z, "visuals: changing items and combat stance does not move the character");
        var turner = new GameWorld(Now());
        turner.Input(new() { Type = "moveTo", X = 30, Z = 40 });
        for (var i = 0; i < 30; i++) turner.Step();
        var state = turner.State().Actors[0];
        check(Math.Abs(state.X - (40 - 5 * HeroRules.Speed(null, null, null))) < 1e-9 && Math.Abs(state.FacingX + 1) < 1e-9, "visuals: facing follows movement exactly, and turning left costs no distance");
    }
}
