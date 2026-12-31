using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;

/// <summary>Levels, points, what they do, what things ask for and what a victory teaches: the examples of docs/CHARACTER_TASKS.html.</summary>
static class HeroChecks
{
    public static void Run(Action<bool, string> check)
    {
        static bool Near(double a, double b, double by) => Math.Abs(a - b) <= by + 1e-9;
        AttackProfile Blow(double damage) => new() { Damage = damage, Range = 1.6, ArcDegrees = 120, WindupMs = 100, ActiveMs = 100, RecoveryMs = 100 };
        ItemDefinition Weapon(string id, double damage, string? stat = null) => new() { Id = id, Name = id, Kind = "weapon", Price = 1, Attack = Blow(damage), DamageStat = stat };
        var plate = new ItemDefinition { Id = "plate", Name = "Латы", Kind = "armor", Price = 1, Armor = 10, Slot = "body", Weight = "heavy", Requirements = new() { Strength = 15, Constitution = 10 } };
        var shirt = new ItemDefinition { Id = "shirt", Name = "Рубаха", Kind = "armor", Price = 1, Slot = "body", Weight = "light" };
        var shield = new ItemDefinition { Id = "shield", Name = "Щит", Kind = "armor", Price = 1, Armor = 6, Slot = "offHand" };
        var great = Weapon("great", 30) with { TwoHanded = true };
        var hero = new CharacterDefinition { Id = "hero", Name = "Герой", Role = "player", MaxHp = 100, Armor = 0, MoveSpeed = 5, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = Blow(5) };

        // The examples.
        var a = HeroRules.Of(hero, 1, null, new(Weapon("sword", 10.4), null, shirt, null));
        check(HeroRules.Free(1, null) == 10 && (a.MaxHp, a.MaxMana, a.MaxStamina) == (140, 90, 115) && Near(a.Damage, 11.3, .05) && Near(a.Speed, 1.05, 0), "hero: example A, a newcomer");
        var warrior = new StatPoints { Strength = 15, Constitution = 10, Dexterity = 3, Stamina = 9 }; var fighter = new StatPoints { Strength = 5, Constitution = 3 }; var steel = new HeroRules.Worn(Weapon("sword", 14), null, plate, null);
        var b = HeroRules.Of(hero, 10, warrior, steel, fighter, .5); var c = HeroRules.Of(hero, 10, warrior, steel);
        check(HeroRules.PointsAt(10) == 37 && HeroRules.Total(warrior) == 37 && (b.MaxHp, b.MaxStamina) == (334, 190) && Near(b.Damage, 20.6, .05) && Near(b.Speed, .945, .0005), "hero: example B, a warrior in heavy armour");
        check((c.MaxHp, c.MaxStamina) == (310, 181) && Near(c.Damage, 19.2, .05) && Near(c.Speed, .81, .0005), "hero: example C, the same without the profession");
        var d = HeroRules.Of(hero, 10, new() { Intelligence = 20, Willpower = 7, Hp = 10 }, new(Weapon("staff", 14, HeroRules.Intelligence), null, null, null), new() { Intelligence = 5, Willpower = 3 });
        check((d.MaxHp, d.MaxMana, d.MaxStamina) == (280, 260, 115) && Near(d.Damage, 22.4, .05), "hero: example D, a mage with a staff");
        var needed = new StatPoints { Strength = 10, Constitution = 5, Stamina = 15 };
        check(HeroRules.CannotSpend(7, null, needed) is not null && HeroRules.CannotSpend(8, null, needed) is null && HeroRules.CannotWear(plate, needed) is null && HeroRules.CannotWear(plate, null) is { } why && why.Contains("Сила 15 (у вас 5)")
            && HeroRules.CannotSpend(5, null, new() { Strength = 5, Constitution = 2, Stamina = 15 }) is null && HeroRules.CannotWear(plate, new() { Strength = 5, Constitution = 2 }, fighter) is null, "hero: example E, heavy armour from the eighth level, a warrior from the fifth");

        // Levels and points.
        check(Enumerable.Range(1, 99).All(l => HeroRules.LevelAt(HeroRules.XpAt(l)) == l && (l == 1 || HeroRules.LevelAt(HeroRules.XpAt(l) - 1) == l - 1)) && HeroRules.LevelAt(1000000000000) == 99 && HeroRules.LevelAt(0) == 1 && HeroRules.PointsAt(99) == 304,
            "hero: every level begins where the table says, the last is 99");
        check(HeroRules.CannotSpend(99, null, new() { Strength = 95 }) is null && HeroRules.CannotSpend(99, null, new() { Strength = 96 }) is not null && HeroRules.CannotSpend(99, null, new() { Hp = 304 }) is null && HeroRules.CannotSpend(99, null, new()) is not null
            && HeroRules.CannotSpend(99, new() { Strength = 5 }, new() { Strength = -1, Luck = 1 }) is not null, "hero: a stat stops at 100, health does not, points do not come back");

        // What a fight teaches.
        check(HeroRules.XpFactor(10, 10) == 1 && Near(HeroRules.XpFactor(10, 1), .2, 1e-9) && Near(HeroRules.XpFactor(10, 9), .836, .001) && Near(HeroRules.XpFactor(19, 1), .04, 1e-9) && Near(HeroRules.XpFactor(10, 12), 1.2, 1e-9) && HeroRules.XpFactor(10, 60) == 1.5
            && HeroRules.XpFactor(10, null) == HeroRules.XpFactor(10, 1) && Enumerable.Range(1, 98).All(l => HeroRules.XpFactor(99, l) < HeroRules.XpFactor(99, l + 1)), "xp: one level weaker is already worth less, nine levels five times less, a stronger one up to half more");
        check(HeroRules.HarmXp(100, 0, 40, 40, 1, 1) == 100 && HeroRules.HarmXp(100, 0, 10, 40, 1, 1) == 25 && HeroRules.HarmXp(100, 10, 10, 40, 1, 1) == 0 && HeroRules.HarmXp(100, 0, 40, 40, 10, 1) == 20 && HeroRules.HarmXp(0, 0, 100, 300, 1, 1) == 10
            && Enumerable.Range(0, 7).Sum(i => HeroRules.HarmXp(10, i * 3, Math.Min(20, i * 3 + 3), 20, 1, 1)) == 10, "xp: a blow is worth its share of the enemy's health, and the parts add up to the whole");

        // One thing against another.
        var on = new HeroRules.Worn(Weapon("sword", 10), shield, null, null); var two = on.Wearing(great);
        var rows = HeroRules.Compare(HeroRules.Of(hero, 1, null, on), HeroRules.Of(hero, 1, null, two)).ToDictionary(r => r.Name);
        check(two.OffHand is null && two.Wearing(shield) is { MainHand: null, OffHand.Id: "shield" } && rows["Урон удара"].Better == 1 && rows["Броня"] is { Better: -1, Before: "6", After: "0", Change: "−6" } && rows["Здоровье"].Better == 0,
            "compare: a two-handed weapon gains harm and loses the shield, and the table says both");

        // In the world: a session, a victory, points, armour, a save.
        ProjectDocument Project(long? level, long reward = 400) => new()
        {
            SchemaVersion = 1, Id = "project-hero", Name = "Hero", Revision = 1, Spaces = [new() { Id = "world-main", Width = 60, Depth = 60, ChunkSize = 64, ReferenceAssetId = null }], Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
            Items = [Weapon("sword", 10), great, plate, shirt, shield],
            Characters = [hero, new() { Id = "foe", Name = "Враг", Role = "hostile", Level = level, MaxHp = 20, Armor = 0, MoveSpeed = 1, AggroRadius = 0, RewardGold = 3, RewardXp = reward, Attack = Blow(1) }],
            Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = ["plate", "sword"] },
            Placements = [new() { Id = "spawn", AssetId = "a", SpaceId = "world-main", X = 10, Z = 30, Width = 1, Height = 1, Rotation = 0, Kind = "spawn" },
                new() { Id = "foe-1", AssetId = "a", SpaceId = "world-main", X = 11.2, Z = 30, Width = 1, Height = 1, Rotation = 0, Kind = "npc", Overrides = new() { Links = new() { DefinitionId = "foe" } } }]
        };
        GameWorld Win(ProjectDocument of, Func<GameWorldState, GameWorldState>? before = null)
        {
            var w = new GameWorld(of); if (before is not null) w = GameWorld.Restore(of, before(w.State()), 0);
            w.Input(new() { Type = "toggleCombat" }); for (var i = 0; i < 300 && w.State().Actors.Single(x => x.Id == "foe-1").Action != "dead"; i++) { if (i % 20 == 0) w.Input(new() { Type = "attack", TargetId = "foe-1" }); w.Step(); }
            return w;
        }
        var project = Project(1); var world = new GameWorld(project);
        check(world.EquippedWeaponId == "sword" && world.EquippedArmorId is null && world.Bag.SequenceEqual(["plate"]) && world.State().Actors[0].MaxHp == 140, "hero: what the hero is not strong enough for stays in the bag at the start");
        world.Input(new() { Type = "equip", ItemId = "plate" });
        check(world.EquippedArmorId is null && world.Bag.Contains("plate") && world.State().Log[^1] is { Kind: "error" } refused && refused.Text.Contains("Сила 15"), "hero: armour too heavy is refused, and the refusal says what is missing");
        var won = Win(project); var after = won.State();
        check(after.Xp is > 300 and < 400 && won.Level == 3 && after.Gold == 3 && after.Actors[0].MaxHp == 160 && after.Actors[0].Hp <= 160 && after.Log.Any(e => e.Kind == "level"), $"xp: a beaten enemy teaches blow by blow, less once the hero has outgrown it, the level rises and health with it ({after.Xp}, level {won.Level})");
        won.Input(new() { Type = "spendPoints", Points = new() { Strength = 17 } }); var tooMany = won.SpentPoints;
        won.Input(new() { Type = "spendPoints", Points = new() { Strength = 10, Constitution = 5, Hp = 1 } }); won.Input(new() { Type = "equip", ItemId = "plate" });
        check(tooMany == HeroRules.None && HeroRules.Free(won.Level, won.SpentPoints) == 0 && won.State().Actors[0].MaxHp == 160 + 40 + 5 && won.EquippedArmorId == "plate", "hero: points go in all at once or not at all, and open the armour");
        var saved = ContractJson.Read<GameWorldState>(System.Text.Json.JsonSerializer.Serialize(won.State(), ContractJson.Options)); var back = GameWorld.Restore(project, saved, won.Tick);
        check(back.SpentPoints == won.SpentPoints && back.Level == 3 && back.State().Actors[0].MaxHp == 205 && back.State().Actors[0].Hp == won.State().Actors[0].Hp && back.EquippedArmorId == "plate", "hero: points, level and health come back from a save as they were");
        ForgeChecks.Run(check, project);
        // A trade: begun by its teacher, levels of its own, kept in a save.
        var pupil = new GameWorld(project); var none = pupil.State().Crafts.Count; void Learn() => pupil.Input(new() { Type = "cheat", TargetId = GameWorld.CheatCraft + Crafts.Smith });
        Learn(); var first = pupil.State().Crafts.Single(); for (var n = 0; n < 3; n++) Learn(); var third = pupil.State().Crafts.Single(); pupil.Input(new() { Type = "cheat", TargetId = GameWorld.CheatCraft + "nobody" });
        check(none == 0 && first is { Id: Crafts.Smith, Xp: 0 } && Crafts.PointsAt(first.Xp) == 0 && third.Xp == 300 && HeroRules.LevelAt(third.Xp) == 3 && Crafts.PointsAt(third.Xp) == 2 && pupil.Xp == 0 && GameWorld.Restore(project, pupil.State(), 0).State().Crafts.SequenceEqual([third]),
            "craft: absent until begun, its own experience, a point for a level, kept in a save");
        var tree = Crafts.All.SelectMany(c => c.Branches).SelectMany(b => b.Skills).ToList(); check(Crafts.All.All(c => c.Icons is not null) && tree.Count == 38 && tree.Sum(s => s.Cost) == 59 && tree.Select(s => s.Id).Distinct().Count() == 38 && tree.Select(s => s.Icon).Distinct().Count() == 38 && tree.All(s => s.Icon < 46), "craft: the smith's 38 skills, every one with its own icon");
        var old = new GameWorld(project).State(); old.Actors[0] = old.Actors[0] with { MaxHp = 100, Hp = 60 }; var opened = GameWorld.Restore(project, old with { SpentPoints = null }, 0).State().Actors[0];
        check((opened.MaxHp, opened.Hp) == (140, 100), "hero: an older save opens, its hero gets the health of the new rules and keeps the wounds");
        var ally = Win(project, s => { var i = s.Actors.FindIndex(x => x.Id == "foe-1"); s.Actors[i] = s.Actors[i] with { Hp = 5 }; return s; }).State();
        check(ally.Xp == 100, $"xp: a quarter of the harm is a quarter of the experience, though the last blow was the hero's ({ally.Xp})");
        long Learned(long? level) => Win(Project(level), s => s with { Xp = HeroRules.XpAt(10) }).State().Xp - HeroRules.XpAt(10);
        check((Learned(10), Learned(5), Learned(1), Learned(null)) == (400, 164, 80, 80), "xp: in the world a hero of the tenth level gets five times less from the first, and as much from an enemy without a level");
        check(Win(Project(1, 0)).State().Xp == 2, "xp: an enemy without a reward teaches by the harm alone, a point for ten");
        var tough = Project(1); tough = tough with { Characters = [tough.Characters[0], tough.Characters[1] with { MaxHp = 300, RewardXp = 0 }] };
        var hit = new GameWorld(tough); hit.Input(new() { Type = "toggleCombat" }); hit.Input(new() { Type = "attack", TargetId = "foe-1" }); for (var i = 0; i < 40; i++) hit.Step();
        check(hit.State() is { Xp: > 0 } midway && midway.Actors.Single(x => x.Id == "foe-1").Hp > 0 && midway.Log.Any(e => e.Text.Contains("опыта")), "xp: the very first blow teaches, the enemy need not fall");
        // Healed after the hero's defeat, it does not teach the same again.
        var again = Win(project, s => { var i = s.Actors.FindIndex(x => x.Id == "foe-1"); s.Actors[i] = s.Actors[i] with { HeroDamage = 20 }; return s; }).State();
        check(again.Xp == 0 && again.Actors.Single(x => x.Id == "foe-1").Action == "dead", "xp: what was taken from an enemy once teaches nothing twice");
    }
}
