using TheEnd.Contracts;
using TheEnd.Runtime;

static class SceneAuthoringChecks
{
    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        var blank = VillageProjects.Blank("Моя карта", 64, 48, "sand");
        var emptyGame = new VillageSession(blank);
        emptyGame.Advance(new() { X = 1, Aim = new(40, 24) }, .25);
        check(blank.Objects.Count == 0 && emptyGame.State.Player.X > blank.Spawn.X && VillageSession.Restore(emptyGame.Save()).Project.Width == 64, "empty authored map runs moves and saves without mandatory village objects");
        reject(() => VillageProjects.Blank("", 64, 48, "grass"), "new map needs a name");
        reject(() => VillageProjects.Blank("Bad", 100000, 48, "grass"), "oversized map rejected before terrain allocation");
        blank.Objects.Add(new() { Id = "my-character", Kind = "npc", Name = "Житель", Position = new(30, 24), Appearance = "elder", Dialogue = "Добро пожаловать!" });
        var talk = new VillageSession(blank); talk.Command(new() { Action = "talk", TargetId = "my-character" });
        check(talk.State.Message == "Добро пожаловать!" && VillageSession.Restore(talk.Save()).Project.Objects[0].Appearance == "elder", "custom NPC dialogue appearance and identity survive play save");
        var draft = VillageProjects.Copy(blank); draft.Objects[0].Kind = "guard";
        VillageProjects.Validate(draft);
        check(VillageProjects.PlayIssues(draft).Single().Contains("назначьте"), "unfinished NPC assignment can be saved as draft and explains missing link");
        reject(() => new VillageSession(draft), "unfinished guard cannot start a broken preview");
        var linked = VillageProjects.Blank("Две арены", 96, 72, "grass");
        linked.Objects.Add(new() { Id = "a", Kind = "arena", Name = "Первая", Position = new(20, 20) });
        linked.Objects.Add(new() { Id = "b", Kind = "arena", Name = "Вторая", Position = new(70, 40) });
        linked.Objects.Add(new() { Id = "g", Kind = "guard", Name = "Страж", Position = linked.Spawn, ArenaId = "b" });
        var linkedGame = new VillageSession(linked); linkedGame.Command(new() { Action = "arena", TargetId = "g" });
        check(linkedGame.State.ArenaActive && linkedGame.State.ActiveArenaId == "b" && linkedGame.State.Player.X == 67, "guard starts battle in explicitly assigned arena among several floors");
        var questMap = VillageProjects.Blank("Квест", 48, 36, "grass");
        questMap.Objects.Add(new() { Id = "q", Kind = "elder", Name = "Старик", Position = questMap.Spawn, QuestTargetId = "right" });
        questMap.Objects.Add(new() { Id = "right", Kind = "well", Name = "Цель", Position = new(10, 10) });
        questMap.Objects.Add(new() { Id = "other", Kind = "well", Name = "Другой", Position = new(30, 10) });
        var questGame = new VillageSession(questMap); questGame.Command(new() { Action = "quest", TargetId = "q" });
        questGame.State.Player = new(31, 10); questGame.Command(new() { Action = "well", TargetId = "other" });
        check(questGame.State.Quest == "accepted", "unassigned well cannot supply quest item");
        questGame.State.Player = new(11, 10); questGame.Command(new() { Action = "well", TargetId = "right" });
        check(questGame.State.Quest == "found", "quest item supplied only by explicitly assigned well");
        var project = VillageProjects.Create();
        var house = project.Objects.Single(o => o.Kind == "house");
        house.Position = new(8.37, 6.19); house.Scale = 1.75; house.Rotation = 27.5; house.RenderLayer = -2;
        var copy = VillageProjects.Copy(project); VillageProjects.Validate(copy);
        var restored = copy.Objects.Single(o => o.Kind == "house");
        check(restored.Position == house.Position && restored.Scale == 1.75 && restored.Rotation == 27.5 && restored.RenderLayer == -2, "free transforms survive JSON copy and validation");
        var radius = VillageProjects.Radius(restored); restored.Scale = 3;
        check(VillageProjects.Radius(restored) == radius, "visual scaling does not silently enlarge physical obstacle");
        restored.Scale = double.NaN; reject(() => VillageProjects.Validate(copy), "nonfinite authoring scale rejected");
        restored.Scale = 1; restored.CollisionRadius = -1; reject(() => VillageProjects.Validate(copy), "negative collision radius rejected");
        var legacy = VillageProjects.Create(); legacy.Version = 1; legacy.TerrainStrokes.Clear();
        var legacyJson = System.Text.Json.JsonSerializer.Serialize(legacy, VillageProjects.Json);
        foreach (var name in new[] { "scale", "rotation", "renderLayer", "collisionRadius" })
        {
            var node = System.Text.Json.Nodes.JsonNode.Parse(legacyJson)!;
            foreach (var obj in node["objects"]!.AsArray()) obj!.AsObject().Remove(name);
            legacyJson = node.ToJsonString();
        }
        var loaded = System.Text.Json.JsonSerializer.Deserialize<VillageProject>(legacyJson, VillageProjects.Json)!;
        var session = new VillageSession(loaded);
        check(session.Project.Version == 3 && session.Project.Objects.All(o => o.Scale == 1 && o.Rotation == 0), "v1 project without transforms migrates to v3 defaults");
        var water = VillageProjects.Create(); water.TerrainStrokes.Add(new() { Material = "water", Radius = .35, Points = [new(20.25, 20.2), new(22.7, 21.6)] });
        check(!VillageProjects.Walkable(water, new(21.4, 20.85)) && VillageProjects.Walkable(water, new(21.4, 22)), "free painted water follows its continuous stroke rather than grid cell");
        water.TerrainStrokes.Add(new() { Material = "grass", Radius = .5, Points = [new(21.4, 20.85)] });
        check(VillageProjects.Walkable(water, new(21.4, 20.85)), "later grass stroke restores passage over painted water");
        water.TerrainStrokes[0].Radius = 100; reject(() => VillageProjects.Validate(water), "invalid terrain brush rejected");
        var arena = VillageProjects.Create(); var floor = arena.Objects.Single(o => o.Kind == "arena"); floor.Scale = .8; floor.Rotation = 22;
        VillageProjects.Validate(arena); var fight = new VillageSession(arena); fight.State.Player = new(23, 19); fight.Command(new() { Action = "arena", TargetId = "guard", EnemyCount = 2 });
        check(fight.State.ArenaActive && Math.Abs(fight.State.Player.X - (floor.Position.X - 3 * .8)) < .001, "scaled arena uses its authored size for battle spawn");
    }
}
