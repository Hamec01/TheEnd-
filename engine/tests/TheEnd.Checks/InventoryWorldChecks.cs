using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>What things weigh and are made of, how much the hero carries, what lies on the ground and for how long: the task of docs/materials/index.html.</summary>
static class InventoryWorldChecks
{
    public static void Run(Action<bool, string> check)
    {
        AttackProfile blow = new() { Damage = 100, Range = 1.6, ArcDegrees = 120, WindupMs = 100, ActiveMs = 100, RecoveryMs = 100 };
        ItemDefinition Thing(string id, string kind, long? grams = null, long quantity = 0) => new() { Id = id, Name = id, Kind = kind, Price = 1, MassGrams = grams, Attack = kind == "weapon" ? blow : null, Composition = quantity == 0 ? null : new() { Parts = [new() { Part = "всё", MaterialId = "kilo", Quantity = quantity }] } };
        var hero = new CharacterDefinition { Id = "hero", Name = "Герой", Role = "player", MaxHp = 100, Armor = 0, MoveSpeed = 5, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = blow };
        ProjectDocument Project(params string[] start) => new()
        {
            SchemaVersion = 1, Id = "project-bag", Name = "Bag", Revision = 1, Spaces = [new() { Id = "world-main", Width = 400, Depth = 60, ChunkSize = 64, ReferenceAssetId = null }], Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
            Items = [Thing("kilo", "material", 1000), Thing("dust", "material", 10), Thing("potion", "consumable", 0, 1) with { Heal = 5 }, Thing("sword", "weapon", null, 2), Thing("bow", "weapon", null, 1) with { TwoHanded = true }, Thing("shield", "armor", null, 1) with { Slot = "offHand" },
                Thing("letter", "quest", null, 1) with { CanDrop = true }, Thing("epic", "weapon", null, 1) with { Rarity = 4 }, Thing("plain", "weapon", null, 1) with { Rarity = 3 }, Thing("crown", "armor", 100) with { Artifact = true, Slot = "head" }, Thing("excalibur", "weapon", null, 1) with { Named = true }],
            Characters = [hero, new() { Id = "foe", Name = "Враг", Role = "hostile", MaxHp = 20, Armor = 0, MoveSpeed = 1, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = blow, LootItemIds = ["kilo", "kilo", "letter"] }],
            Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = [.. start] },
            Placements = [new() { Id = "spawn", AssetId = "a", SpaceId = "world-main", X = 10, Z = 30, Width = 1, Height = 1, Rotation = 0, Kind = "spawn" }]
        };
        static void Steps(GameWorld w, double seconds) { for (var i = 0; i < Math.Round(seconds * 30); i++) w.Step(); }
        static GameWorld Again(GameWorld w, ProjectDocument p) => GameWorld.Restore(p, ContractJson.Read<GameWorldState>(System.Text.Json.JsonSerializer.Serialize(w.State(), ContractJson.Options)), w.Tick);
        static double Run1(GameWorld w) { var x = w.State().Actors[0].X; w.Input(new() { Type = "moveTo", X = x + 30, Z = 30 }); Steps(w, 1); w.Input(new() { Type = "stop" }); return w.State().Actors[0].X - x; }
        static IEnumerable<string> Kilos(int n) => Enumerable.Repeat("kilo", n);
        GameWorld Load(ProjectDocument p, params string[] more) => GameWorld.Restore(p, new GameWorld(p).State() with { Bag = [.. more], BagStacks = [] }, 0);

        // The weight the hero carries.
        var project = Project(); var light = Load(project, [.. Kilos(30)]); var heavy = Load(project, [.. Kilos(31)]);
        double free = Run1(light), slow = Run1(heavy);
        check(light.CarryLimitGrams == 30000 && !light.Overweight && light.CanFastTravel && heavy.Overweight && !heavy.CanFastTravel && Math.Abs(slow / free - .7) < .01, $"carry: strength 5 and constitution 5 carry 30 kg, the 31st makes the hero 30% slower ({slow / free:0.000})");
        ProjectDocument With(ProjectDocument p, params PouchItem[] inside) => p with { Placements = [.. p.Placements, new() { Id = "found", AssetId = "a", SpaceId = "world-main", X = 14, Z = 30, Width = 1, Height = 1, Rotation = 0, Kind = "object", Overrides = new() { Pouch = new() { Items = [.. inside] } } }] };
        var field = With(project, new PouchItem { ItemId = "kilo", Quantity = 50 }); var taker = new GameWorld(field);
        taker.Input(new() { Type = "takeItem", TargetId = "found", StackIndex = 0, ItemId = "kilo" }); taker.Step();
        check(taker.State().Actors[0].Order == "pickup" && taker.Bag.Count == 0, "pouch: before taking the hero walks up");
        Steps(taker, 3); var state = taker.State();
        check(taker.CarriedGrams == 39000 && state.GroundPouches.Single().Stacks.Single().Quantity == 11 && state.BagStacks.Select(s => s.Quantity).SequenceEqual([20L, 19L]) && Math.Abs(state.Actors[0].X - 14) <= GameWorld.PouchReach + .01 && state.Log.Any(e => e.Kind == "error" && e.Text.Contains("тяжело")),
            $"carry: of 50 kg the hero takes 39 and the 40th stays, in stacks of 20 ({taker.CarriedGrams} g)");
        check(new GameWorld(field with { Gameplay = field.Gameplay! with { Inventory = new() { BaseCarryKg = 0, HardLimitPercent = 100, MaterialStack = 4 } } }) is var tuned && Emptied(tuned) is { } t && t.CarriedGrams == 10000 && t.BagStacks[0].Quantity == 4, "carry: the author's own numbers count instead");
        GameWorld Emptied(GameWorld w) { w.Input(new() { Type = "takeAll", TargetId = "found" }); Steps(w, 3); return w; }

        // Places.
        var full = Emptied(new GameWorld(With(Project([.. Enumerable.Repeat("crown", 24)]), new PouchItem { ItemId = "dust", Quantity = 45 })));
        check(full.State().EquippedHeadId == "crown" && full.BagStacks.Count == 24 && full.State().BagStacks.Single(s => s.ItemId == "dust").Quantity == 20 && full.State().GroundPouches.Single().Stacks[0].Quantity == 25, "bag: 24 places, what is worn takes none, a stack of material is 20");
        full.Input(new() { Type = "unequip", ItemId = "crown" });
        check(full.State().EquippedHeadId == "crown" && full.BagStacks.Count == 24, "bag: with no place left nothing is taken off");
        var drinks = Load(project, [.. Enumerable.Repeat("potion", 11)]); check(drinks.BagStacks.Select(s => s.Quantity).SequenceEqual([10L, 1L]), "bag: potions lie by 10");
        var hands = Load(Project("sword", "shield"), ["bow", .. Enumerable.Repeat("crown", 23)]); hands = GameWorld.Restore(project, hands.State() with { EquippedWeaponId = "sword", EquippedOffHandId = "shield" }, 0); hands.Input(new() { Type = "equip", ItemId = "bow" });
        check(hands.EquippedWeaponId == "sword" && hands.EquippedOffHandId == "shield" && hands.BagStacks.Count == 24, "bag: a two-handed weapon is not taken up when there is no place for what it puts away");
        var old = Load(project, [.. Enumerable.Repeat("crown", 40)]); check(old.BagStacks.Count == 40 && Again(old, project).BagStacks.Count == 40, "bag: an older save with more than fits loses nothing");

        // What things are made of.
        var smith = new GameWorld(Project("sword", "plain")); var other = project with { Items = [.. project.Items.Select(i => i.Id == "plain" ? i with { Composition = new() { Parts = [new() { Part = "новое", MaterialId = "dust", Quantity = 1 }] } } : i)] };
        var kept = Again(smith, other); check(smith.EquippedWeaponId == "sword" && smith.CarriedGrams == 3000 && kept.CarriedGrams == 3000 && kept.State().BagStacks.Single().Parts.Single() is { MaterialId: "kilo", Quantity: 1 } && kept.State().WornStacks.Single().Parts.Single().Quantity == 2,
            "parts: a thing weighs what its parts weigh and keeps them through a save, whatever the recipe has become");

        // The ground.
        GameWorld Dropped(params string[] things) { var w = new GameWorld(Project(["bow", .. things])); foreach (var thing in things) { w.Input(new() { Type = "unequip", ItemId = thing }); w.Input(new() { Type = "dropItem", ItemId = thing }); } return w; }
        var sword = Dropped("sword"); var lying = sword.State();
        check(lying.GroundPouches.Single().Stacks.Single() is { ItemId: "sword", MassGrams: 2000, Parts.Count: 1 } && !sword.Bag.Contains("sword"), "pouch: a dropped sword lies in a pouch with all it is made of");
        Steps(sword, 299); var before = sword.State().GroundPouches.Count; var late = Again(sword, project); Steps(sword, 1.1); Steps(late, 1.1);
        check(before == 1 && sword.State().GroundPouches.Count == 0 && late.State().GroundPouches.Count == 0, "pouch: it vanishes after five minutes, a save does not start the time anew");
        var away = Dropped("sword"); var there = away.State(); there.Actors[0] = there.Actors[0] with { X = 80 }; away = GameWorld.Restore(project, there, 0); Steps(away, 29); var waits = away.State().GroundPouches.Count; Steps(away, 1.1);
        check(waits == 1 && away.State().GroundPouches.Count == 0, "pouch: with the hero 60 m away it vanishes after half a minute");
        check(new[] { "letter", "epic", "crown", "excalibur", "plain" }.Select(id => { var w = Dropped(id); Steps(w, 301); return w.State().GroundPouches.Count; }).SequenceEqual([1, 1, 1, 1, 0]), "pouch: a quest thing, rarity IV, an artifact and a named thing do not vanish, rarity III does");
        var near = Dropped("sword", "plain"); near.Input(new() { Type = "moveTo", X = 13, Z = 30 }); Steps(near, 2); near = GameWorld.Restore(project, near.State() with { Bag = ["dust"], BagStacks = [] }, 0); near.Input(new() { Type = "dropItem", ItemId = "dust" });
        check(near.State().GroundPouches.Select(p => p.Stacks.Count).SequenceEqual([2, 1]), "pouch: what lies nearer than a metre is in one pouch, what is farther in another");

        // Pouches of the author, loot.
        var gone = Again(Emptied(new GameWorld(With(project, new PouchItem { ItemId = "dust", Quantity = 3 }))), With(project, new PouchItem { ItemId = "dust", Quantity = 3 }));
        var waiting = new GameWorld(field); Steps(waiting, 301);
        check(gone.State().GroundPouches.Count == 0 && gone.Bag.Count == 3 && waiting.State().GroundPouches.Count == 1 && Again(light, field).State().GroundPouches.Single().Id == "found", "pouch: the author's one waits for ever, an emptied one does not fill again, an older save gets a new one");
        var hunt = project with { Placements = [.. project.Placements, new() { Id = "foe-1", AssetId = "a", SpaceId = "world-main", X = 11.2, Z = 30, Width = 1, Height = 1, Rotation = 0, Kind = "npc", Overrides = new() { Links = new() { DefinitionId = "foe" } } }] };
        var hunter = new GameWorld(hunt); hunter.Input(new() { Type = "attack", TargetId = "foe-1" }); Steps(hunter, 2);
        check(hunter.Bag.Count == 0 && hunter.State().GroundPouches.Single().Stacks.Select(s => (s.ItemId, s.Quantity)).SequenceEqual([("kilo", 2L), ("letter", 1L)]), "pouch: what an enemy had is on its body");
        // On the body: it waits longer than a pouch, goes over to the body left at a respawn and through a save, and is taken from there.
        var again = hunt with { Characters = [.. hunt.Characters.Select(c => c.Id == "foe" ? c with { RespawnSeconds = 3 } : c)] };
        var search = new GameWorld(again); search.Input(new() { Type = "attack", TargetId = "foe-1" }); Steps(search, 2); var first = search.State().GroundPouches.Single();
        Steps(search, 4); var lain = search.State(); var second = lain.GroundPouches.Single(); search = Again(search, again);
        check(first.BodyId == "foe-1" && second.Id == first.Id && second.BodyId!.StartsWith("foe-1-corpse-", StringComparison.Ordinal) && lain.Actors.Single(a => a.Id == second.BodyId).Action == "dead" && lain.Actors.Single(a => a.Id == "foe-1").Action != "dead" && search.State().GroundPouches.Single().BodyId == second.BodyId,
            "loot: it stays on the body, also when its owner comes back to life elsewhere, and is in the save");
        Steps(search, 301); check(search.State().GroundPouches.Count == 1, "loot: on a body it does not vanish with time");
        search.Input(new() { Type = "takeAll", TargetId = second.Id }); Steps(search, 4);
        check(search.State().GroundPouches.Count == 0 && search.Bag.Contains("kilo") && search.Bag.Contains("letter") && search.State().Actors.Any(a => a.Id == second.BodyId), "loot: all is taken from the body, the body itself stays");
        var lone = new GameWorld(hunt); var begun = lone.State(); var orphan = GameWorld.Restore(hunt, begun with { GroundPouches = [first with { BodyId = "nobody" }] }, 0); Steps(orphan, 1);
        check(orphan.State().GroundPouches.Single().BodyId is null, "loot: when the body is gone its things lie on the ground");
        // Rot: by the hero slowly, unseen faster; bones, then nothing but a pouch.
        var still = hunt with { Characters = [.. hunt.Characters.Select(c => c.Id == "foe" ? c with { RespawnSeconds = 0, MortalityPolicy = "permanent_death" } : c)] };
        GameWorldState Rotting(double decay, bool away) { var had = hunter.State(); had = had with { Actors = [away ? had.Actors[0] with { X = 80, Z = 80 } : had.Actors[0], had.Actors[1] with { Decay = decay }] }; var w = GameWorld.Restore(still, had, 0); Steps(w, 60); return w.State(); }
        double By(bool away) => Rotting(.2, away).Actors[1].Decay!.Value - .2; var hour = 1 / GameWorld.DecayHours; // Sixty seconds are two hours of the game.
        check(Math.Abs(By(false) - 2 * hour) < hour * .05 && Math.Abs(By(true) - 2 * hour * GameWorld.UnseenDecay) < hour * .2, "decay: two days of the game from a body to bones by the hero, four times faster out of sight");
        var bony = Rotting(.99, false); var over = Rotting(1.99, false);
        check(bony.Actors[1].Decay > 1 && bony.GroundPouches.Single().BodyId == "foe-1" && over.Actors[1].Decay == 2 && over.GroundPouches.Single() is { BodyId: null, Stacks.Count: 2 }, "decay: the bones keep what was on the body, and leave a pouch when they are gone");
        var left = lain with { Actors = [.. lain.Actors.Select(a => a.Id == second.BodyId ? a with { Decay = 1.99 } : a)] }; var cleared = GameWorld.Restore(again, left, 0); Steps(cleared, 60);
        check(!cleared.State().Actors.Any(a => a.Id == second.BodyId) && cleared.State().GroundPouches.Single().BodyId is null, "decay: a body left at a respawn goes out of the world, its things stay");

        // No recipe, no game.
        bool Refused(ProjectDocument p, string id) => GameplayRules.Diagnose(p).Errors.Any(e => e.Path == $"items[{id}].composition");
        var bare = project with { Items = [.. project.Items, Thing("bare", "weapon", 500)] };
        check(!project.Items.Any(i => Refused(project, i.Id)) && Refused(bare, "bare") && !Refused(bare with { Items = [.. bare.Items.Select(i => i with { Artifact = i.Id == "bare" ? true : i.Artifact })] }, "bare") && GameplayRules.Usages(project, "kilo").Contains("предмет sword") && GameplayRules.Usages(field, "kilo").Contains("мешочек на карте found"),
            "recipe: a thing without one is refused, an artifact is not; a material in use is known to be in use");

        // The author's page.
        var materials = ItemCatalogue.Materials.ToDictionary(m => m.Id); long Weight(string id) => InventoryRules.MassOf(Thing(id, "weapon") with { Composition = ItemCatalogue.Recipes[id] }, materials.GetValueOrDefault);
        check(materials.Count >= 39 && ItemCatalogue.Recipes.Count >= 17 && materials.Values.All(m => m is { Kind: "material", MassGrams: > 0, Description.Length: > 0, PictureId: not null }) && ItemCatalogue.Recipes.Values.All(r => r.Parts.Count > 0 && r.Parts.All(p => materials.ContainsKey(p.MaterialId))) && ItemCatalogue.Recipes.Keys.All(id => Weight(id) is > 300 and < 20000),
            $"page: {materials.Count} materials and {ItemCatalogue.Recipes.Count} recipes are read, every part is a known material");
        var library = new ComposerPackLibrary(Path.Combine(Path.GetTempPath(), "theend-no-packs-" + Guid.NewGuid().ToString("N"))).Index().Entries.Select(e => e.Id).ToHashSet();
        var lost = ItemCatalogue.Pictures.Where(p => p.Folder is not ("skill-fx-v1" or "skill-icons-v1" or "chibi-wolves-v1" or "chibi-beasts-v1" or "chibi-farm-v1" or "remains-v1")).Where(p => p.Folder == "interiors-v1" ? !library.Contains("interiors_v1_" + p.Name) : p.Folder == ComposerPackLibrary.MarketPack ? Goods.FileOf(p.Name) is null : /* drawn by the game itself, not placed from the library */ !p.World && !library.Contains(ItemCatalogue.PicturePrefix + p.Name) || p.World && p.Folder is not ("matter-fire-v1" or "nature-brush-v2" or "inventory-v1") && !library.Contains(ItemCatalogue.PicturePrefix + p.Name)).Select(p => p.Name).ToList();
        check(ItemCatalogue.Pictures.Count >= 100 && lost.Count == 0, $"page: all {ItemCatalogue.Pictures.Count} ticked pictures are in the library {string.Join(", ", lost)}");
        var materik = project with { Items = [Thing("w_sword", "weapon"), Thing("own", "weapon")] }; var completed = ItemCatalogue.Complete(materik); var after = materik with { Items = [.. completed, materik.Items[1]] };
        check(completed.Count == materials.Count + 1 && completed[^1].Composition!.Parts.Count > 0 && ItemCatalogue.Complete(after).Count == 0 && ItemCatalogue.MissingMaterials(after).Count == 0, "page: a world made before recipes gets them with their materials, once; the author's own things are not touched");
    }
}
