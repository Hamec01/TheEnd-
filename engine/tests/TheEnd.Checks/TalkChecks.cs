using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;

/// <summary>Faces of a talk, an answer that is awaited, stairs beside a door, somebody found dead.</summary>
static class TalkChecks
{
    public static void Run(Action<bool, string> check)
    {
        check(Emotions.Of("Вон отсюда!") == Emotions.Angry && Emotions.Of("Сколько?!") == Emotions.Surprised && Emotions.Of("Спасибо тебе.") == Emotions.Happy && Emotions.Of("Она умерла.") == Emotions.Sad && Emotions.Of("Тьфу на тебя!") == Emotions.Disgust, "faces: read from the words");
        check(Emotions.Of("Дорога на закат.") == Emotions.Neutral && Emotions.Of("Она умерла.", Emotions.Happy) == Emotions.Happy && Emotions.Of("Сюда!", null, true) == Emotions.Angry, "faces: plain words leave it calm, what the author says goes first");
        var mouths = Enumerable.Range(0, 60).Select(i => Emotions.Speaking(Emotions.Neutral, i * .05, 60)).Distinct().Count(); check(mouths >= 5 && Emotions.Speaking(Emotions.Sad, 30, 60) == Emotions.Sad, "faces: the lips move while the words are said, then close");
        check(new[] { Emotions.Neutral, Emotions.Happy, Emotions.Angry, Emotions.Sad, Emotions.Surprised, Emotions.Pain, Emotions.Disgust }.All(e => Enumerable.Range(0, 200).All(i => { var (x, up, lean) = Emotions.Sway(e, i * .05); return Math.Abs(x) < .1 && Math.Abs(up) < .25 && Math.Abs(lean) < .2; })), "faces: the figure sways, but does not leave its place");

        // An answer that is awaited.
        AttackProfile fists = new() { Damage = 5, Range = 1.2, ArcDegrees = 90, WindupMs = 200, ActiveMs = 100, RecoveryMs = 200 };
        CharacterDefinition One(string id, string role, params string[] talks) => new() { Id = id, Name = id, Role = role, MaxHp = 100, Armor = 0, MoveSpeed = 4, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = fists, DialogueIds = [.. talks] };
        WorldPlacement Npc(string id, double x, params PresencePlace[] places) => new() { Id = "npc-" + id, AssetId = "a", SpaceId = "world-main", X = x, Z = 20, Width = 1, Height = 1, Rotation = 0, Kind = "npc", Overrides = new() { Links = new() { DefinitionId = id }, Presence = places.Length > 0 ? new() { Places = [.. places] } : null } };
        ProjectDocument Asks(string? silent) => new()
        {
            SchemaVersion = 1, Id = "project-talk", Name = "Talk", Revision = 1, Assets = [], Spaces = [new() { Id = "world-main", Width = 120, Depth = 60, ChunkSize = 64, ReferenceAssetId = null }], Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }],
            Characters = [One("hero", "player"), One("asker", "neutral", "ask"), One("dead", "neutral")], Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = [] },
            Dialogues = [new() { Id = "ask", Name = "ask", NpcCharacterId = "asker", StartNodeId = "q", Conditions = [], Nodes = [new() { Id = "q", Speaker = "npc", Text = "Да или нет?", AnswerSeconds = 2, SilentChoiceId = silent, Emotion = "angry",
                Choices = [new() { Id = "yes", Text = "Да.", ActionType = "close", Effects = [new() { Type = "set_flag", TargetId = "said_yes" }] }, new() { Id = "none", Text = "(Молчать.)", ActionType = "close", Effects = [new() { Type = "set_flag", TargetId = "said_none" }] }] }] }],
            Placements = [new() { Id = "spawn", AssetId = "a", SpaceId = "world-main", X = 20, Z = 20, Width = 1, Height = 1, Rotation = 0, Kind = "spawn" }, Npc("asker", 21),
                Npc("dead", 40, new PresencePlace { X = 112, Z = 20, Pose = GameWorld.Lying, Facing = "left", Conditions = [new() { Type = "flagTrue", TargetId = "said_none" }] })]
        };
        static void For(GameWorld w, double s) { for (var i = 0; i < s * 30; i++) w.Step(); }
        GameWorld Asked(string? silent) { var w = new GameWorld(Asks(silent)); w.Input(new() { Type = "interact", TargetId = w.State().Actors.First(a => a.CharacterId == "asker").Id }); For(w, .5); return w; }
        var talk = Asked("none"); var asked = talk.State().ActiveDialogue; check(asked is { Emotion: "angry", AnswerSeconds: 2, AnswerLeft: > 1 and < 2 }, "answer: the time runs while the hero thinks");
        For(talk, 2); check(talk.State().ActiveDialogue is null && talk.State().Flags.Contains("said_none") && !talk.State().Flags.Contains("said_yes"), "answer: who keeps silent has answered as the author wrote");
        var plain = Asked(null); For(plain, 2); check(plain.State().ActiveDialogue is null && plain.State().Flags.Count(f => f.StartsWith("said")) == 0, "answer: without such an answer the talk just ends");
        var quick = Asked("none"); quick.Input(new() { Type = "chooseDialogue", DialogueId = "ask", ChoiceId = "yes" }); For(quick, 3); check(quick.State().Flags.Contains("said_yes") && !quick.State().Flags.Contains("said_none"), "answer: who answers in time is not asked again");
        ActorState Dead(GameWorld w) => w.State().Actors.First(a => a.CharacterId == "dead"); check(Dead(quick).X < 0 && Dead(talk) is { Action: "dead", Gesture: GameWorld.Lying, X: 112 }, "lying: found dead only when the story has come to it");

        // Stairs beside the door.
        var store = new WorldPlacement { Id = "store", AssetId = "a", PrefabId = "prefab-lib-settlement_seed_store", SpaceId = "world-main", X = 40, Z = 30, Width = 12, Height = 12, Rotation = 0, Kind = "object", Overrides = new() { Door = new() { Locked = false, RoomId = "room" }, Physics = new() { Shape = "box", Solid = true, Width = 9, Depth = 3, OffsetX = 0, OffsetZ = 3, Radius = 1 } } };
        var housed = Asks(null); housed = housed with { Rooms = [new() { Id = "room", Name = "room", Kind = "house", X = -200, Z = 100, Width = 8, Depth = 6 }], Placements = [.. housed.Placements, store] }; var door = TheEnd.Runtime.Library.Doors.All(housed).Single();
        check(door.Step is { } foot && Math.Abs(foot.X - 36.4) < .01 && foot.Z > door.Bottom + 2, "stairs: they begin aside of the door and below it");
        var goes = new GameWorld(housed); goes.Input(new() { Type = "openDoor", TargetId = "store" }); For(goes, 12); var within = goes.State().Actors[0]; goes.Input(new() { Type = "leaveRoom" }); For(goes, 4); var outside = goes.State().Actors[0];
        check(within.X < 0 && outside.X > 0 && Math.Abs(outside.X - door.Step!.Value.X) < 1.5 && Math.Abs(outside.Z - door.Step.Value.Z) < 1.5, $"stairs: in and out by them ({outside.X:0.0}, {outside.Z:0.0})");
    }
}
