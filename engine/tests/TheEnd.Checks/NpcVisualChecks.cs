using TheEnd.Contracts;
using TheEnd.Runtime;

static class NpcVisualChecks
{
    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        var project = VillageProjects.Blank("NPC из админки", 24, 24, "grass");
        project.NpcDefinitions.Add(new() { Id = "catalog-id", Name = "Кузнец", Description = "Описание", SpriteRightUrl = "/assets/npcs/right.png", SpriteLeftUrl = "/assets/npcs/left.png", UpdatedAt = "2026-10-21" });
        project.Objects.Add(new() { Id = "scene-instance", NpcId = "catalog-id", Kind = "blacksmith", Name = "Кузнец", Position = new(10, 10) });
        var session = new VillageSession(project); var loaded = VillageSession.Restore(session.Save());
        project.NpcDefinitions[0].Name = "Изменён исходник";
        check(loaded.Project.Objects[0].NpcId == "catalog-id" && loaded.Project.NpcDefinitions[0].Name == "Кузнец", "admin NPC snapshot identity name and art survive isolated checkpoint copy");
        var missing = VillageProjects.Copy(loaded.Project); missing.NpcDefinitions.Clear(); VillageProjects.Validate(missing);
        reject(() => new VillageSession(missing), "missing NPC snapshot can remain draft but cannot run");
        var invalid = VillageProjects.Copy(loaded.Project); invalid.NpcDefinitions[0].SpriteLeftUrl = "/assets/../private.png";
        reject(() => VillageProjects.Validate(invalid), "NPC sprite cannot traverse outside public assets");
        var renamed = VillageProjects.Copy(loaded.Project); renamed.Objects[0].Name = "Старое имя";
        reject(() => new VillageSession(renamed), "stale NPC instance name requires refresh before play");
    }
}
