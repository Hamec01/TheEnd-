using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;

/// <summary>Four places to wear things, a trader the hero walks up to, and buying.</summary>
static class ShopChecks
{
    static readonly AttackProfile Blade = new() { Damage = 10, Range = 1.6, ArcDegrees = 90, WindupMs = 100, ActiveMs = 100, RecoveryMs = 200 };
    static EditOperation Op(string type) => new() { Type = type, Name = null, Width = null, Depth = null, AssetId = null };

    public static void Run(Action<bool, string> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "theend-shop-" + Guid.NewGuid().ToString("N"));
        try { Scenario(root, check); }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    static void Scenario(string root, Action<bool, string> check)
    {
        var repository = new ProjectRepository(root);
        var project = repository.Create(new() { Name = "Лавка", Width = 60, Depth = 60 }).Project;
        var marker = repository.ImportMarker(project.Id, "arena"); var npcArt = repository.ImportMarker(project.Id, "npc");
        WorldPlacement Place(string id, string kind, double x, double z, string asset, string? definition) => new()
        {
            Id = id, AssetId = asset, SpaceId = "world-main", X = x, Z = z, Width = 2, Height = 2, Rotation = 0, Kind = kind, Name = id,
            Overrides = definition is null ? null : new() { Links = new() { DefinitionId = definition } }
        };
        CharacterDefinition Person(string id, string name, string role, List<string>? goods = null) => new()
        {
            Id = id, Name = name, Role = role, MaxHp = 100, Armor = 0, MoveSpeed = 5, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = Blade with { Damage = 2 }, ShopItemIds = goods ?? []
        };
        var current = repository.Open(project.Id).Project;
        var made = repository.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = current.Id, ExpectedRevision = current.Revision, Type = "editor.batch", Operations = [
            Op("item.upsert") with { Item = Made.Iron }, Op("item.upsert") with { Item = new() { Id = "sword", Name = "Меч", Kind = "weapon", Composition = Made.OfIron, Price = 30, Attack = Blade, Slot = "mainHand" } },
            Op("item.upsert") with { Item = new() { Id = "great", Name = "Двуручный меч", Kind = "weapon", Composition = Made.OfIron, Price = 50, Attack = Blade with { Damage = 18 }, Slot = "mainHand", TwoHanded = true } },
            Op("item.upsert") with { Item = new() { Id = "shield", Name = "Щит", Kind = "armor", Composition = Made.OfIron, Price = 20, Armor = 5, Slot = "offHand" } },
            Op("item.upsert") with { Item = new() { Id = "mail", Name = "Кольчуга", Kind = "armor", Composition = Made.OfIron, Price = 45, Armor = 10 } },
            Op("item.upsert") with { Item = new() { Id = "helm", Name = "Шлем", Kind = "armor", Composition = Made.OfIron, Price = 10, Armor = 3, Slot = "head" } },
            Op("item.upsert") with { Item = new() { Id = "crown", Name = "Корона", Kind = "armor", Composition = Made.OfIron, Price = 5000, Slot = "head" } },
            Op("character.upsert") with { Character = Person("hero", "Герой", "player") },
            Op("character.upsert") with { Character = Person("smith", "Оружейник", "neutral", ["sword", "great", "shield", "mail", "helm", "crown"]) },
            Op("gameplay.set") with { Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 150, StartingItemIds = [] } },
            Op("object.place") with { Placement = Place("spawn", "spawn", 10, 10, marker.Id, null) },
            Op("object.place") with { Placement = Place("smith-1", "npc", 13, 10, npcArt.Id, "smith") }] });
        check(made.Result.Accepted, "a trader with goods, items for both hands, body and head saved through one editor command");
        project = repository.Open(project.Id).Project;

        var world = new GameWorld(project);
        void Steps(int n) { for (var i = 0; i < n; i++) world.Step(); }
        void Input(string type, string? item = null, string? target = null, double? x = null, double? z = null) => world.Input(new() { Type = type, ItemId = item, TargetId = target, X = x, Z = z });
        check(world.ShopNpcId is null && world.ShopGoods().Count == 0, "shop: closed until the hero talks to the trader");
        Input("buyItem", "sword"); Steps(1);
        check(world.Gold == 150 && world.Bag.Count == 0, "shop: nothing is bought from afar");
        Input("interact", target: "smith-1"); Steps(60);
        check(world.ShopNpcId == "smith-1" && world.ShopGoods().Select(i => i.Id).SequenceEqual(["sword", "great", "shield", "mail", "helm", "crown"]), "shop: the hero walks up to the trader and sees the goods in the trader's order");
        foreach (var id in new[] { "sword", "shield", "helm", "great" }) Input("buyItem", id);
        check(world.Gold == 40 && world.Bag.Count == 4, $"shop: buying takes the exact price and puts the thing into the bag (gold {world.Gold})");
        Input("buyItem", "crown"); Input("buyItem", "mail");
        check(world.Gold == 40 && world.Bag.Count == 4 && world.State().Log.Any(e => e.Text.Contains("Не хватает золота")), "shop: without enough gold nothing changes and the hero is told why");
        Input("buyItem", "potion");
        check(world.Gold == 40 && world.Bag.Count == 4, "shop: a thing the trader does not sell cannot be bought");

        foreach (var id in new[] { "sword", "shield", "helm" }) Input("equip", id);
        check(world.EquippedWeaponId == "sword" && world.EquippedOffHandId == "shield" && world.EquippedHeadId == "helm" && world.Bag.SequenceEqual(["great"]), "slots: right hand, left hand and head are worn at once");
        Input("equip", "great");
        check(world.EquippedWeaponId == "great" && world.EquippedOffHandId is null && world.Bag.Count == 2 && world.Bag.Contains("sword") && world.Bag.Contains("shield"), "slots: a two-handed weapon empties the left hand");
        Input("equip", "shield");
        check(world.EquippedOffHandId == "shield" && world.EquippedWeaponId is null && world.Bag.Contains("great"), "slots: taking a shield puts the two-handed weapon away");
        Input("equip", "sword"); Input("unequip", "helm");
        check(world.EquippedHeadId is null && world.Bag.Contains("helm") && world.WornItems.Count() == 2, "slots: a thing taken off goes back into the bag once");

        var saved = GameWorld.Restore(project, world.State(), world.Tick);
        check(saved.EquippedWeaponId == "sword" && saved.EquippedOffHandId == "shield" && saved.ShopNpcId == "smith-1" && saved.Gold == 40, "slots and the open shop survive a save");

        // Gloves have a place of their own, change the hands and win over what the armour gives.
        ItemDefinition Gloves(string id, string look, double armor) => new() { Id = id, Name = id, Kind = "armor", Composition = Made.OfIron, Price = 1, Slot = "hands", HandsLook = look, Armor = armor };
        var gloved = project with { Items = [.. project.Items.Select(i => i.Id == "mail" ? i with { HandsLook = "steel" } : i), Gloves("g_leather", "leather", 1), Gloves("g_steel", "steel", 3)] };
        var hero = GameWorld.Restore(gloved, world.State() with { Bag = [.. world.Bag, "g_leather", "g_steel", "mail"], BagStacks = [] }, world.Tick);
        void Put(string type, string item) => hero.Input(new() { Type = type, ItemId = item });
        string? Look() => TheEnd.Runtime.Library.RigWear.Glove(gloved, hero.EquippedArmorId, hero.EquippedHandsId);
        var bare = Look(); Put("equip", "g_leather"); var leather = Look(); Put("equip", "mail"); var over = Look();
        check(bare is null && leather == "leather" && over == "leather" && hero.EquippedHandsId == "g_leather" && hero.EquippedWeaponId == "sword" && hero.EquippedOffHandId == "shield", "gloves: worn beside sword and shield, they change the hands and win over the armour's own");
        Put("equip", "g_steel"); var parts = hero.State().WornStacks.Single(s => s.ItemId == "g_steel").Parts.Count; var again = GameWorld.Restore(gloved, hero.State(), hero.Tick);
        check(Look() == "steel" && hero.Bag.Contains("g_leather") && parts > 0 && again.EquippedHandsId == "g_steel" && again.State().WornStacks.Single(s => s.ItemId == "g_steel").Parts.Count == parts, "gloves: another pair takes the place of the first, and a save keeps them with what they are made of");
        Put("unequip", "g_steel");
        check(hero.EquippedHandsId is null && Look() == "steel" && hero.Bag.Contains("g_steel"), "gloves: without them the armour's own hands are seen again");

        Input("moveTo", x: 25, z: 10); Steps(90);
        check(world.ShopNpcId is null, "shop: walking away from the trader closes it");
        Input("buyItem", "helm"); check(world.Gold == 40, "shop: a closed shop sells nothing");
        Input("toggleCombat");
        check(world.CombatMode, "the weapon is drawn and put away with one key");
        Sounds(project, check);
    }

    /// <summary>What is heard is worked out from the states of the game alone.</summary>
    static void Sounds(ProjectDocument project, Action<bool, string> check)
    {
        var world = new GameWorld(project); var cues = new SoundCues(); var all = new HashSet<string>();
        List<string> Heard() { var names = cues.Read(world.State()).Select(c => c.Name).ToList(); all.UnionWith(names); return names; }
        List<string> Do(string type, string? item = null, string? target = null, double? x = null, double? z = null, long? quantity = null) { world.Input(new() { Type = type, ItemId = item, TargetId = target, X = x, Z = z, Quantity = quantity }); return Heard(); }
        List<string> Walk(int ticks) { var names = new List<string>(); for (var i = 0; i < ticks; i++) { world.Step(); names.AddRange(Heard()); } return names; }
        void Is(List<string> got, string what, params string[] want) => check(got.SequenceEqual(want), $"sound: {what} ({string.Join(", ", got)})");
        Is(Heard(), "the first state is only taken note of"); Is(Walk(30), "a hero who stands is not heard");
        Do("interact", target: "smith-1"); Walk(60);
        Is(Do("buyItem", "sword"), "a purchase is one sound, not also a thing picked up", "buy");
        Is(Do("buyItem", "crown"), "a refusal", "error");
        Is(Do("equip", "sword"), "a weapon taken in the hand", "wield"); Is(Do("buyItem", "helm"), "the next purchase", "buy"); Is(Do("equip", "helm"), "a helmet put on", "wear");
        Is(Do("unequip", "helm"), "a helmet taken off is not picked up", "takeoff");
        Is(Do("dropItem", "helm"), "a thing thrown away", "drop");
        var before = world.State().Actors[0]; Do("moveTo", x: 25, z: 25); var steps = Walk(60).Count(n => n == "step"); var after = world.State().Actors[0];
        var way = Math.Sqrt(Math.Pow(after.X - before.X, 2) + Math.Pow(after.Z - before.Z, 2));
        check(way > 5 && Math.Abs(steps - way / SoundCues.Stride) <= 2, $"sound: the footfalls follow the way walked ({steps} over {way:0.0} m)");

        // A death near and a death far away, told by the states alone.
        GameWorldState Now(string action, double x, long gold = 0) { var s = world.State(); return s with { Gold = s.Gold + gold, Actors = [s.Actors[0], .. s.Actors.Skip(1).Select(a => a with { Action = action, X = x, Z = s.Actors[0].Z })] }; }
        var here = world.State().Actors[0].X; List<SoundCues.Cue> Dies(double x) { cues.Clear(); cues.Read(Now("idle", x)); return cues.Read(Now("dead", x)); }
        check(Dies(here + 10) is [{ Name: "death", Pan: > 0, Loud: < 1 }] && Dies(here + 60).Count == 0, "sound: a death is heard from its side, and not from afar");
        cues.Clear(); cues.Read(Now("idle", here)); var paid = cues.Read(Now("idle", here, 5)).Select(c => c.Name).ToList(); Is(paid, "gold received", "gold");
        cues.Clear(); check(cues.Read(Now("dead", here)).Count == 0, "sound: a loaded game does not repeat what had happened");

        var folder = Path.Combine(AppContext.BaseDirectory, "asset-packs", "sounds-v1");
        string[] needed = [.. all.Where(n => n != "step"), "click", "open", "close", "tab", "confirm", "notice", "pickup", "gold", "potion", "fight", "death", "fallen", "victory",
            "step_grass_1", "step_grass_2", "step_sand_1", "step_sand_2", "step_sand_3", "step_stone_1", "step_stone_2", "step_dirt_1", "step_dirt_2"];
        var bad = needed.Where(n => { var f = Path.Combine(folder, n + ".wav"); if (!File.Exists(f)) return true; var b = File.ReadAllBytes(f); return b.Length < 2000 || BitConverter.ToInt16(b, 20) != 1 || BitConverter.ToInt16(b, 22) != 1 || BitConverter.ToInt16(b, 34) != 16; }).ToList();
        check(bad.Count == 0, "sound: every sound the game names has its file, mono 16-bit " + string.Join(", ", bad));
    }
}
