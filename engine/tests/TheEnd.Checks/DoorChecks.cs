using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>Doors of houses and the rooms behind them: going in and out, what is locked, and that a room never mixes with the world.</summary>
static class DoorChecks
{
    static EditOperation Op(string type) => new() { Type = type, Name = null, Width = null, Depth = null, AssetId = null };

    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        Game(check);
        var root = Path.Combine(Path.GetTempPath(), "theend-doors-" + Guid.NewGuid().ToString("N"));
        try { Editor(root, check, reject); }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    static void Game(Action<bool, string> check)
    {
        AttackProfile blow = new() { Damage = 10, Range = 1.6, ArcDegrees = 120, WindupMs = 100, ActiveMs = 100, RecoveryMs = 100 };
        var room = new RoomDefinition { Id = "room-a", Name = "Лавка", Kind = "house", X = -200, Z = 100, Width = 8, Depth = 6 };
        var mark = new DoorShape { PictureId = "asset:a", X = .2, Y = .7, Width = .1, Height = .2, Arch = "round", Hinge = "left" };
        WorldPlacement House(string id, double x, DoorComponent? door) => new() { Id = id, AssetId = "a", SpaceId = "world-main", X = x, Z = 20, Width = 10, Height = 10, Rotation = 0, Kind = "object", Name = id,
            Overrides = new() { Door = door, Physics = new() { Shape = "box", Solid = true, Width = 9, Depth = 4, OffsetX = 0, OffsetZ = 2, Radius = 1 } } };
        var project = new ProjectDocument
        {
            SchemaVersion = 1, Id = "project-door", Name = "Door", Revision = 1, Spaces = [new() { Id = "world-main", Width = 120, Depth = 60, ChunkSize = 64, ReferenceAssetId = null }],
            Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
            Characters = [new() { Id = "hero", Name = "Герой", Role = "player", MaxHp = 100, Armor = 0, MoveSpeed = 5, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = blow },
                new() { Id = "foe", Name = "Враг", Role = "hostile", MaxHp = 100, Armor = 0, MoveSpeed = 4, AggroRadius = 9, RewardGold = 0, RewardXp = 0, Attack = blow }],
            Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = [] }, Rooms = [room], DoorShapes = [mark],
            Placements = [new() { Id = "spawn", AssetId = "a", SpaceId = "world-main", X = 20, Z = 40, Width = 1, Height = 1, Rotation = 0, Kind = "spawn" },
                House("shop", 20, new() { Locked = false, RoomId = room.Id }), House("shut", 50, null)]
        };
        static void Steps(GameWorld w, double seconds) { for (var i = 0; i < Math.Round(seconds * 30); i++) w.Step(); }
        static ActorState Hero(GameWorld w) => w.State().Actors[0];
        static GameWorld Again(GameWorld w, ProjectDocument p) => GameWorld.Restore(p, ContractJson.Read<GameWorldState>(System.Text.Json.JsonSerializer.Serialize(w.State(), ContractJson.Options)), w.Tick);

        var doors = Doors.All(project); var shop = doors.Single(d => d.PlacementId == "shop");
        check(doors.Count == 2 && shop.Open && !doors.Single(d => d.PlacementId == "shut").Open && Math.Abs(shop.Left - 17) < 1e-9 && Math.Abs(shop.Bottom - 24) < 1e-9 && shop.Hit(17.5, 23) && !shop.Hit(20, 23), "door: it lies where it is drawn, and one nobody spoke of is locked");
        var flipped = Doors.All(project with { Placements = [project.Placements[1] with { FlipX = true }] }).Single(); check(Math.Abs(flipped.Left - 22) < 1e-9, "door: a mirrored house has it on the other side");
        check(Doors.All(project with { Placements = [project.Placements[1] with { Rotation = 30 }] }).Count == 0, "door: a turned house has none");

        var w = new GameWorld(project); w.Input(new() { Type = "openDoor", TargetId = "shop" }); w.Step();
        check(Hero(w).Order == "door" && Hero(w).X > 0, "door: before entering the hero walks up");
        Steps(w, 6); var inside = Hero(w); var exit = Rooms.Exit(room);
        check(Rooms.OnFloor(room, inside.X, inside.Z) && Math.Abs(inside.X - exit.X) < 1 && exit.Z - inside.Z < 1.5 && inside.Order == "none" && w.State().EnteredDoorId == "shop", "door: an open one leads into its room, to the way out of it");
        w.Input(new() { Type = "moveTo", X = -195, Z = 100.5 }); Steps(w, 3); var walked = Hero(w);
        check(Math.Abs(walked.X + 195) < .3 && Math.Abs(walked.Z - 100.5) < .3, "room: the hero walks about in it");
        var saved = Again(w, project); check(Hero(saved).X < 0 && saved.State().EnteredDoorId == "shop", "room: a save made inside opens inside");
        saved.Input(new() { Type = "leaveRoom" }); Steps(saved, 5); var outside = Hero(saved);
        check(outside.X > 0 && Math.Abs(outside.X - shop.Foot.X) < 2 && outside.Z > shop.Bottom && outside.Z < shop.Bottom + 4 && saved.State().EnteredDoorId is null, $"door: out of the room is back at the same door ({outside.X:0.0}, {outside.Z:0.0})");
        var gone = Again(w, project with { Rooms = [], Placements = [project.Placements[0], project.Placements[2]] }); check(Hero(gone).X > 0, "room: with the room taken away since, the hero is in the world");

        var within = new GameWorld(project); var stood = within.StartAt(-197, 103); within.Input(new() { Type = "leaveRoom" }); Steps(within, 5);
        check(stood && Math.Abs(Hero(within).X - shop.Foot.X) < 2, "room: a game begun inside for a trial goes out by the door of the room");
        var locked = new GameWorld(project); locked.Input(new() { Type = "openDoor", TargetId = "shut" }); Steps(locked, 12);
        check(Hero(locked).X > 40 && locked.State().Log.Any(e => e.Kind == "locked"), "door: a locked one lets nobody in and says so");
        locked.Input(new() { Type = "knockDoor", TargetId = "shut" }); Steps(locked, 1); check(locked.State().Log.Any(e => e.Kind == "knock") && Hero(locked).X > 0, "door: one may knock");
        locked.Input(new() { Type = "openDoor", TargetId = "nobody" }); check(locked.State().Log[^1].Kind == "error", "door: a door that is not there is refused");
        var outOfMap = false; try { locked.Input(new() { Type = "moveTo", X = -50, Z = 50 }); } catch (InvalidDataException) { outOfMap = true; } catch (InvalidOperationException) { outOfMap = true; }
        check(outOfMap, "room: between the rooms there is nothing, a point there is refused");

        var chased = new GameWorld(project with { Placements = [.. project.Placements, new() { Id = "wolf", AssetId = "a", SpaceId = "world-main", X = 24, Z = 34, Width = 1, Height = 1, Rotation = 0, Kind = "npc", Overrides = new() { Links = new() { DefinitionId = "foe" } } }] });
        chased.Input(new() { Type = "openDoor", TargetId = "shop" }); Steps(chased, 5); var hp = Hero(chased).Hp; var wolf = chased.State().Actors[1]; Steps(chased, 4);
        check(Hero(chased).X < 0 && Hero(chased).Hp == hp && wolf.X > 0 && chased.State().Actors[1].X >= 0, "room: who chased the hero stays outside, and the world goes on");

        WorldPlacement table = new() { Id = "table", AssetId = "b", SpaceId = "world-main", X = exit.X, Z = exit.Z - 2.5, Width = 4, Height = 1, Rotation = 0, Kind = "object", Overrides = new() { Physics = new() { Shape = "box", Solid = true, Width = 4, Depth = 1, OffsetX = 0, OffsetZ = 0, Radius = 1 } } };
        var furnished = new GameWorld(project with { Placements = [.. project.Placements, table] }); furnished.Input(new() { Type = "openDoor", TargetId = "shop" }); Steps(furnished, 6); furnished.Input(new() { Type = "moveTo", X = exit.X, Z = room.Z + 1 }); Steps(furnished, 4);
        check(Math.Abs(Hero(furnished).X - exit.X) < .4 && Math.Abs(Hero(furnished).Z - room.Z - 1) < .4, "room: the hero walks round the furniture");

        foreach (var name in new[] { "creak", "slam", "locked", "knock", "crack", "smash" }) check(DoorSounds.Make(name) is { Length: > 8000 } s && s.Length % 2 == 0 && s.Any(b => b != 0), $"door: the sound “{name}” is not silence");
    }

    static void Editor(string root, Action<bool, string> check, Action<Action, string> reject)
    {
        var repository = new ProjectRepository(root); var empty = repository.Create(new() { Name = "Двери", Width = 100, Depth = 100 }).Project; var id = empty.Id; var art = repository.ImportMarker(id, "npc");
        ProjectDocument Now() => repository.Open(id).Project;
        EditResponse Command(params EditOperation[] operations) => repository.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = id, ExpectedRevision = Now().Revision, Type = "editor.batch", Operations = [.. operations] });
        WorldPlacement Put(string name, double x, double z, DoorComponent? door = null) => new() { Id = name, AssetId = art.Id, SpaceId = "world-main", X = x, Z = z, Width = 6, Height = 6, Rotation = 0, Kind = "object", Overrides = door is null ? null : new() { Door = door } };
        check(PackageSessions.PackageHash(empty) == PackageSessions.PackageHash(empty with { Rooms = [], DoorShapes = [] }), "rooms: empty lists change no package made before them");

        var room = Rooms.New(Now(), "Лавка", "house", 8, 6);
        check(Command(Op("room.upsert") with { Room = room }, Op("object.place") with { Placement = Put("house", 20, 20, new() { Locked = false, RoomId = room.Id }) }, Op("object.place") with { Placement = Put("bed", room.X + 7, room.Z + 1) },
            Op("doorShape.upsert") with { DoorShape = new() { PictureId = "asset:" + art.Id, X = .4, Y = .6, Width = .2, Height = .3, Arch = "flat", Hinge = "both" } }).Result.Accepted && Doors.All(Now()).Single(d => d.PlacementId == "house").Open, "rooms: a house, its door, a room and a thing in it are one command");
        var second = Rooms.New(Now(), "Вторая", "cave", 60, 60); check(Command(Op("room.upsert") with { Room = second }).Result.Accepted && second.X != room.X, "rooms: the next one takes a place of its own");
        check(!Command(Op("room.upsert") with { Room = second with { Id = "room-over", X = room.X + 1 } }).Result.Accepted, "rooms: two in one place are refused");
        check(!Command(Op("object.place") with { Placement = Put("lost", 40, 20, new() { Locked = false, RoomId = "room-nowhere" }) }).Result.Accepted, "rooms: a door into no room is refused");
        check(Rooms.At(Now(), room.X + 7, room.Z + 1)?.Id == room.Id && Rooms.Around(Now(), 20, 20) is null, "rooms: a thing belongs where it stands");

        var package = new PackageSessions(repository).Publish(id, Now().Revision); check(package is not null, "rooms: a world with rooms is published");
        check(Command(Op("room.upsert") with { Room = room with { Width = 4, Depth = 4 } }).Result.Accepted && Now().Placements.Single(p => p.Id == "bed") is var bed && Rooms.Holds(Now().Rooms.Single(r => r.Id == room.Id), bed.X, bed.Z), "rooms: walls moved closer push the furniture in");
        var other = Rooms.New(Now(), "Копия", "house", 4, 4); var copies = Rooms.CopyInside(Now(), Now().Rooms.Single(r => r.Id == room.Id), other, () => "copy"); check(copies.Count == 1 && Rooms.Holds(other, copies[0].X, copies[0].Z), "rooms: one is furnished as another");
        var twin = GroupEdits.Duplicates(Now().Placements.Where(p => p.Id == "house"), 5, 5, () => "twin"); check(twin.Single().Overrides?.Door is null, "rooms: a copied house does not share the room");
        check(Command(Op("room.remove") with { DefinitionId = room.Id }).Result.Accepted && Now() is var after && after.Placements.Select(p => p.Id).SequenceEqual(["house"]) && after.Placements[0].Overrides?.Door is { Locked: true, RoomId: null }, "rooms: removed with its things, and the door is locked");
        repository.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-undo", ProjectId = id, ExpectedRevision = Now().Revision, Type = "editor.undo", Operations = [] }); check(Now().Rooms.Count == 2 && Now().Placements.Count == 2, "rooms: one Undo brings all of it back");
    }
}
