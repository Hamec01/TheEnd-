using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;

/// <summary>What the character and item panels do with data, through the real project store.</summary>
static class ContentAuthoringChecks
{
    static EditOperation Op(string type) => new() { Type = type, Name = null, Width = null, Depth = null, AssetId = null };

    public static void Run(Action<bool, string> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "theend-authoring-" + Guid.NewGuid().ToString("N"));
        try
        {
            var repository = new ProjectRepository(root);
            var id = repository.Create(new() { Name = "Панели", Width = 100, Depth = 100 }).Project.Id;
            ProjectDocument Now() => repository.Open(id).Project;
            EditResponse Apply(params EditOperation[] operations) => repository.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = id, ExpectedRevision = Now().Revision, Type = "editor.batch", Operations = [.. operations] });

            // Every preset is valid for the contract and for the rules, first time.
            foreach (var role in new[] { "player", "neutral", "ally", "hostile" })
            {
                var created = ContentAuthoring.NewCharacter(Now(), role);
                check(Apply(Op("character.upsert") with { Character = created }).Result.Accepted && Now().Characters.Any(c => c.Id == created.Id && c.Role == role), $"authoring: new {role} is accepted");
            }
            foreach (var kind in new[] { "weapon", "armor", "consumable", "quest", "material" })
            {
                var created = ContentAuthoring.NewItem(Now(), kind);
                check(Apply(Op("item.upsert") with { Item = created }).Result.Accepted, $"authoring: new {kind} is accepted");
            }
            check(GameplayRules.Diagnose(Now()).Errors is { Count: 4 } asked && asked.All(e => e.Code == "item.recipe.missing"), "authoring: new records raise no publish errors but one: a new thing still needs its recipe");
            check(Now().Characters.Select(c => c.Id).Distinct().Count() == 4 && ContentAuthoring.AllIds(Now()).Count == 9, "authoring: new records get free IDs across all kinds");
            var again = ContentAuthoring.NewCharacter(Now(), "hostile");
            check(again.Name != Now().Characters.Single(c => c.Role == "hostile").Name, "authoring: a second new enemy gets its own name");

            // A copy keeps every value and gets a new identity.
            var original = Now().Items.Single(i => i.Kind == "weapon") with { Description = "Острый", Price = 77, VisualModuleId = "axes_fantasy_0" };
            Apply(Op("item.upsert") with { Item = original });
            var copy = ContentAuthoring.Copy(Now(), original);
            check(copy.Id != original.Id && copy.Name != original.Name && copy.Price == 77 && copy.Description == "Острый" && copy.VisualModuleId == "axes_fantasy_0" && copy.Attack == original.Attack, "authoring: an item copy keeps its values under a new ID and name");
            check(Apply(Op("item.upsert") with { Item = copy }).Result.Accepted, "authoring: the copy is accepted");
            var person = Now().Characters.Single(c => c.Role == "neutral") with { Dialogue = "Привет", LootItemIds = [original.Id], MotionSet = "look:citizen" };
            Apply(Op("character.upsert") with { Character = person });
            var twin = ContentAuthoring.Copy(Now(), person);
            check(twin.Id != person.Id && twin.Dialogue == "Привет" && twin.MotionSet == "look:citizen" && twin.LootItemIds.SequenceEqual(person.LootItemIds), "authoring: a character copy keeps its values and look");

            // One hero: a copy of the hero does not claim the role, and turning a used enemy into the hero is spelled out.
            var hero = Now().Characters.Single(c => c.Role == "player");
            check(ContentAuthoring.Copy(Now(), hero).Role == "neutral", "authoring: a copy of the hero is an ordinary character");
            check(ContentAuthoring.HeroConsequences(Now(), ContentAuthoring.NewCharacter(Now())).Count == 0, "authoring: a fresh character becomes the hero without questions");
            check(ContentAuthoring.NewCharacter(Now(), "hostile", "look:viking").MotionSet == "look:viking", "authoring: a new character can start with a look");

            // Search covers name and ID, in any case.
            check(ContentAuthoring.Matches("", "x", "y") && ContentAuthoring.Matches("  МЕЧ ", "a", "Большой меч") && ContentAuthoring.Matches("WEAPON", "weapon_1", "z") && !ContentAuthoring.Matches("лук", "weapon_1", "Меч"), "authoring: search finds by name or ID in any case");

            // Problems are named per record; a used record says who uses it.
            var broken = Now().Characters.Single(c => c.Role == "hostile") with { SkillIds = ["no-such-skill"] };
            Apply(Op("character.upsert") with { Character = broken });
            check(ContentAuthoring.Problems(Now(), "characters", broken.Id).Count == 1 && ContentAuthoring.Problems(Now(), "characters", person.Id).Count == 0, "authoring: a problem shows on the record it belongs to");
            var removal = Apply(Op("item.remove") with { DefinitionId = original.Id });
            check(!removal.Result.Accepted && removal.Result.Diagnostics[0].Message.Contains(person.Name, StringComparison.Ordinal), "authoring: deleting a used item is refused and names the user");

            // Copies on the map are counted from the one definition.
            var art = repository.ImportMarker(id, "npc");
            WorldPlacement Peasant(int n) => new() { Id = "peasant-" + n, AssetId = art.Id, SpaceId = "world-main", X = 10 + n, Z = 10, Width = 2, Height = 2, Rotation = 0, Kind = "npc", Overrides = new() { Links = new() { DefinitionId = person.Id } } };
            Apply(Enumerable.Range(0, 5).Select(n => Op("object.place") with { Placement = Peasant(n) }).ToArray());
            check(ContentAuthoring.PlacedCount(Now(), person.Id) == 5 && ContentAuthoring.PlacedCount(Now(), broken.Id) == 0, "authoring: placed copies are counted per definition");
            check(ContentAuthoring.HeroConsequences(Now(), broken).Any(t => t.Contains("врагом", StringComparison.Ordinal)) && ContentAuthoring.HeroConsequences(Now(), person).Any(t => t.Contains("5", StringComparison.Ordinal)), "authoring: making a used character the hero names what changes");
            var stood = new GameWorld(Now()).State().Actors.Where(a => a.CharacterId == person.Id).ToList();
            check(stood.Count == 5 && stood.All(a => a.PlacementId is not null), "authoring: five placements of one definition stand as five characters in the game");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
