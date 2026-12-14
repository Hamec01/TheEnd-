using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;

/// <summary>One variation system for houses, doors, trees and characters: deterministic, constrained, shared by copies, stable across a restart.</summary>
static class VariationChecks
{
    static EditOperation Op(string type) => new() { Type = type, Name = null, Width = null, Depth = null, AssetId = null };

    public static void Run(Action<bool, string> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "theend-variation-" + Guid.NewGuid().ToString("N"));
        try { Village(root, check); }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    static VariationPart Part(string id, string asset, double weight, double x, string[]? tags = null, string[]? requires = null) =>
        new() { Id = id, Name = id, Weight = weight, AssetId = asset, X = x, Z = 0, Width = 2, Height = 3, Tags = [.. tags ?? []], Requires = [.. requires ?? []] };

    static void Village(string root, Action<bool, string> check)
    {
        var repository = new ProjectRepository(root);
        var id = repository.Create(new() { Name = "Деревня", Width = 500, Depth = 500 }).Project.Id;
        var stone = repository.ImportMarker(id, "npc").Id; var wood = repository.ImportMarker(id, "enemy").Id;
        ProjectDocument Now() => repository.Open(id).Project;
        EditResponse Command(params EditOperation[] operations) => repository.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = id,
            ExpectedRevision = Now().Revision, Type = "editor.batch", Operations = [.. operations] });
        // A picture joins the project when first placed.
        Command(Op("object.place") with { Placement = new() { Id = "a", AssetId = stone, SpaceId = "world-main", X = 1, Z = 1, Width = 1, Height = 1, Rotation = 0 } },
            Op("object.place") with { Placement = new() { Id = "b", AssetId = wood, SpaceId = "world-main", X = 2, Z = 1, Width = 1, Height = 1, Rotation = 0 } });
        Command(Op("object.remove") with { PlacementId = "a" }, Op("object.remove") with { PlacementId = "b" });

        var house = new VariationTemplate
        {
            Id = "house", Name = "Дом", Kind = "object", Revision = 1,
            Slots =
            [
                new() { Id = "wall", Name = "Стена", Optional = false, Parts = [Part("wall-stone", stone, 1, 0, ["stone"]), Part("wall-wood", wood, 1, 0, ["wood"])] },
                new() { Id = "door", Name = "Дверь", Optional = false, Parts = [Part("door-iron", stone, 1, .5, ["door"], ["stone"]), Part("door-plank", wood, 1, .5, ["door"], ["wood"])] },
                new() { Id = "sign", Name = "Вывеска", Optional = true, Parts = [Part("sign", wood, 1, -1)] },
            ],
            Palettes = [new() { Id = "warm", Name = "Тёплый", Weight = 1, Tint = "#ffe0c0" }, new() { Id = "cold", Name = "Холодный", Weight = 1, Tint = "#c0d0ff" }],
        };
        var a = Variations.Generate(house, 42); var b = Variations.Generate(house, 42);
        check(a.Parts.Select(p => p.Part.Id).SequenceEqual(b.Parts.Select(p => p.Part.Id)) && a.Palette == b.Palette, "variation: the same seed gives the same house");
        var many = Enumerable.Range(0, 200).Select(seed => Variations.Generate(house, seed)).ToList();
        check(many.All(v => v.Problems.Count == 0 && (v.In("wall")!.Id == "wall-stone") == (v.In("door")!.Id == "door-iron")), "variation: a door always fits its wall");
        check(many.Select(v => string.Join("+", v.Parts.Select(p => p.Part.Id)) + v.Palette!.Id).Distinct().Count() >= 6, "variation: seeds give different houses (walls, doors, sign, palette)");
        var stoneShare = many.Count(v => v.In("wall")!.Id == "wall-stone") / 200.0; var signShare = many.Count(v => v.In("sign") is not null) / 200.0;
        check(stoneShare is > .35 and < .65 && signShare is > .3 and < .7, $"variation: weights are honoured (stone {stoneShare:0.00}, sign {signShare:0.00})");
        var heavy = house with { Slots = [house.Slots[0] with { Parts = [house.Slots[0].Parts[0] with { Weight = 9 }, house.Slots[0].Parts[1]] }, .. house.Slots[1..]] };
        check(Enumerable.Range(0, 200).Count(s => Variations.Generate(heavy, s).In("wall")!.Id == "wall-stone") > 160, "variation: a heavier part is picked more often");
        var unchanged = Enumerable.Range(0, 200).Count(s => Variations.Generate(house with { Palettes = [house.Palettes[0]] }, s).In("wall")!.Id == many[s].In("wall")!.Id);
        check(unchanged == 200, "variation: changing one slot does not reshuffle the others");
        var broken = house with { Slots = [house.Slots[1]] };
        check(Variations.Generate(broken, 1).Problems.Count == 1, "variation: a part that fits nothing is reported, not thrown");

        check(Command(Op("variation.upsert") with { VariationTemplate = house }).Result.Accepted, "variation: the template is saved by a command");
        var placed = Enumerable.Range(0, 30).Select(i => new VariationInstance { Id = $"house-{i:00}", TemplateId = "house", Seed = Variations.SeedFor(7, i), GeneratorVersion = 1, X = 20 + i * 10, Z = 100, Rotation = 0, Scale = 1 }).ToArray();
        var response = Command([.. placed.Select(i => Op("variation.place") with { VariationInstance = i })]);
        var objects = Now().Placements.Where(p => p.VariationInstanceId is not null).ToList();
        check(response.Result.Accepted && objects.Count >= 60 && objects.Select(o => o.Id).Distinct().Count() == objects.Count, $"variation: 30 houses are {objects.Count} ordinary objects with unique IDs");
        check(objects.GroupBy(o => o.VariationInstanceId).All(g => g.All(o => o.GroupId == g.Key)) && objects.All(o => o.Tint is "#ffe0c0" or "#c0d0ff"), "variation: a house is selected together and tinted by its palette");
        var looks = objects.GroupBy(o => o.VariationInstanceId).Select(g => string.Join("+", g.OrderBy(o => o.Id).Select(o => o.Name)) + g.First().Tint).Distinct().Count();
        check(looks >= 4, $"variation: the map shows different houses ({looks} looks among 30)");

        // By hand: the door of one house moves. Then the template gets a new door.
        var door = Now().Placements.Single(p => p.Id == "house-03-door");
        Command(Op("object.transform") with { Placement = door with { X = door.X + 2 } });
        var newHouse = house with { Slots = [house.Slots[0], house.Slots[1] with { Parts = [.. house.Slots[1].Parts.Select(p => p with { Width = 1.5 })] }, house.Slots[2]] };
        check(Command(Op("variation.upsert") with { VariationTemplate = newHouse }).Result.Accepted, "variation: the template can change with houses on the map");
        var doors = Now().Placements.Where(p => p.Id.EndsWith("-door", StringComparison.Ordinal)).ToList();
        check(doors.Count == 30 && doors.Where(d => d.Id != "house-03-door").All(d => d.Width == 1.5) && doors.Single(d => d.Id == "house-03-door") is { Width: 2 } kept && Math.Abs(kept.X - door.X - 2) < 1e-9,
            "variation: houses follow the new door, the one changed by hand stays as it was");
        check(Now().VariationTemplates.Single().Revision == 2, "variation: the template revision grows");

        // A restart: the same houses come back.
        var before = string.Join("|", Now().Placements.OrderBy(p => p.Id).Select(p => $"{p.Id}:{p.AssetId}:{p.X:0.###}:{p.Tint}"));
        var reopened = new ProjectRepository(root).Open(id).Project;
        check(before == string.Join("|", reopened.Placements.OrderBy(p => p.Id).Select(p => $"{p.Id}:{p.AssetId}:{p.X:0.###}:{p.Tint}")), "variation: the map looks the same after a restart");
        check(Command(Op("variation.remove") with { DefinitionId = "house" }).Result.Accepted == false, "variation: a template in use is not removed");
        check(Command(Op("variation.detach") with { DefinitionId = "house-05" }).Result.Accepted && Now().Placements.Where(p => p.Id.StartsWith("house-05-", StringComparison.Ordinal)).All(p => p.VariationInstanceId is null && p.GroupId is null),
            "variation: a detached house becomes free objects where it stood");

        // Characters: copies share one instance; the sword and clothes are slots.
        var sword = ContentAuthoring.NewItem(Now(), "weapon") with { Id = "item_sword" }; var axe = ContentAuthoring.NewItem(Now(), "weapon") with { Id = "item_axe" };
        Command(Op("item.upsert") with { Item = sword }); Command(Op("item.upsert") with { Item = axe });
        var guard = new VariationTemplate
        {
            Id = "guard", Name = "Стражник", Kind = "character", Revision = 1, Palettes = [],
            Slots =
            [
                new() { Id = "look", Name = "Образ", Optional = false, Parts = [new() { Id = "knight", Name = "Рыцарь", Weight = 1, Look = "look:knight" }, new() { Id = "viking", Name = "Викинг", Weight = 1, Look = "look:viking" }] },
                new() { Id = "token_main", Name = "Оружие", Optional = false, Parts = [new() { Id = "sword", Name = "Меч", Weight = 1, ItemId = "item_sword" }, new() { Id = "axe", Name = "Топор", Weight = 1, ItemId = "item_axe" }] },
                new() { Id = "token_torso", Name = "Одежда", Optional = false, Parts = [new() { Id = "mail", Name = "Кольчуга", Weight = 1, Module = "torso_mail" }, new() { Id = "coat", Name = "Куртка", Weight = 1, Module = "torso_coat" }] },
            ],
        };
        check(Command(Op("variation.upsert") with { VariationTemplate = guard }, Op("variation.place") with { VariationInstance = new() { Id = "guard-a", TemplateId = "guard", Seed = 3, GeneratorVersion = 1 } }).Result.Accepted && Now().Placements.Count == objects.Count,
            "variation: a character instance places no objects");
        var first = ContentAuthoring.NewCharacter(Now()) with { Id = "npc_guard_1", VariationInstanceId = "guard-a" };
        var copy = first with { Id = "npc_guard_2", Name = "Копия" };
        check(Command(Op("character.upsert") with { Character = first }, Op("character.upsert") with { Character = copy }).Result.Accepted, "variation: characters name the shared instance");
        var baked = Variations.Bake(Now());
        var one = baked.Characters.Single(c => c.Id == "npc_guard_1"); var two = baked.Characters.Single(c => c.Id == "npc_guard_2");
        var look = Variations.LookOf(Now(), first)!;
        check(one.MotionSet == two.MotionSet && one.WeaponItemId == two.WeaponItemId && one.MotionSet is "look:knight" or "look:viking" && one.WeaponItemId is "item_sword" or "item_axe", "variation: copies share one look and one weapon");
        check(look.Modules.TryGetValue("token_torso", out var torso) && torso is "torso_mail" or "torso_coat" && !look.Modules.ContainsKey("look"), "variation: clothes come from their slot");
        var armed = Variations.Apply(Now(), first with { WeaponItemId = "item_axe" });
        check(armed.WeaponItemId == "item_axe", "variation: a weapon set by hand wins over the template");
        var weapons = Enumerable.Range(0, 100).Select(s => Variations.LookOf(Now() with { VariationInstances = [new() { Id = "guard-a", TemplateId = "guard", Seed = s, GeneratorVersion = 1 }] }, first)!.WeaponItemId).Distinct().Count();
        check(weapons == 2, "variation: other seeds give other weapons");
        check(Command(Op("variation.detach") with { DefinitionId = "guard-a" }).Result.Accepted && Now().Characters.Single(c => c.Id == "npc_guard_2") is { VariationInstanceId: null } freed && freed.MotionSet == one.MotionSet && freed.WeaponItemId == one.WeaponItemId,
            "variation: a detached character keeps the look it had");

        // Authoring with buttons: a tree template from two objects on the map, a second crown as a variant, a new seed.
        var trunk = new WorldPlacement { Id = "t1", AssetId = wood, SpaceId = "world-main", X = 300, Z = 300, Width = 1, Height = 4, Rotation = 0, Name = "Ствол", Layer = 0 };
        var crown = trunk with { Id = "t2", AssetId = stone, Z = 299, Width = 3, Height = 3, Name = "Крона", Layer = 1 };
        var tree = Variations.FromSelection([crown, trunk], "tree", "Дерево");
        check(tree.Slots.Count == 2 && tree.Slots[0].Name == "Ствол" && tree.Slots.All(sl => sl.Parts.Count == 1) && Math.Abs(tree.Slots[1].Parts[0].Z!.Value + .5) < 1e-9, "variation: a template from selected objects, one slot each, around their middle");
        var other = crown with { Id = "t3", AssetId = wood, X = 10, Z = 10, Width = 4, Name = "Крона осенняя" };
        tree = Variations.AddPart(tree, tree.Slots[1].Id, other);
        var second = tree.Slots[1].Parts[1];
        check(second.Id == "part-2" && second.AssetId == wood && second.Width == 4 && second.X == tree.Slots[1].Parts[0].X && second.Z == tree.Slots[1].Parts[0].Z && second.Layer == 1, "variation: an object from the map becomes a variant in the slot's place");
        check(Variations.AddSlot(tree, "Вывеска").Slots[^1] is { Id: "slot", Parts.Count: 0 } && Variations.AddSlot(tree, "Sign").Slots[^1].Id == "sign" && Variations.Tags(" камень, дерево ,камень;") is ["камень", "дерево"], "variation: slots and tags from plain words");
        check(Command(Op("variation.upsert") with { VariationTemplate = tree }, Op("variation.place") with { VariationInstance = new() { Id = "tree-1", TemplateId = "tree", Seed = 1, GeneratorVersion = 1, X = 250, Z = 250 } }).Result.Accepted, "variation: the tree is placed");
        var crowns = new HashSet<string>();
        for (var i = 0; i < 12; i++)
        {
            var current = Now().VariationInstances.Single(x => x.Id == "tree-1");
            check(Command(Op("variation.instance.set") with { VariationInstance = current with { Seed = Variations.NextSeed(current.Seed) } }).Result.Accepted, "variation: another variant is one command");
            var kids = Now().Placements.Where(o => o.VariationInstanceId == "tree-1").ToList();
            if (kids.Count != 2) { check(false, "variation: a new seed keeps one object per slot"); break; }
            crowns.Add(kids.Single(k => k.Layer == 1).AssetId);
        }
        check(crowns.Count == 2, "variation: \"another variant\" reaches both crowns");

        // Validation.
        var bad = Command(Op("variation.upsert") with { VariationTemplate = house with { Id = "bad", Slots = [new() { Id = "x", Name = "X", Optional = false, Parts = [Part("p", "missing", 1, 0)] }] } });
        check(!bad.Result.Accepted, "variation: a part with a missing picture is refused");
        var negative = false;
        try { negative = !Command(Op("variation.upsert") with { VariationTemplate = house with { Id = "neg", Slots = [new() { Id = "x", Name = "X", Optional = false, Parts = [Part("p", stone, -1, 0)] }] } }).Result.Accepted; }
        catch (InvalidDataException) { negative = true; }
        check(negative && Now().VariationTemplates.All(t => t.Id != "neg"), "variation: a negative weight is refused");
        check(!Command(Op("character.upsert") with { Character = first with { Id = "npc_ghost", VariationInstanceId = "nobody" } }).Result.Accepted, "variation: a character cannot name a missing instance");
    }
}
