using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;

static class SkillChecks
{
    public static void Run(Action<bool, string> check)
    {
        var bolt = new SkillDefinition { Id = "bolt", Name = "Огненная стрела", Shape = "projectile", Damage = 30, Range = 12, Radius = .35, Speed = 18, WindupMs = 100, DelayMs = 0, CooldownMs = 4000 };
        var quake = new SkillDefinition { Id = "quake", Name = "Разлом", Shape = "area", Damage = 40, Range = 8, Radius = 1.8, Speed = 1, WindupMs = 0, DelayMs = 700, CooldownMs = 6000 };
        var dash = new SkillDefinition { Id = "dash", Name = "Рывок", Shape = "dash", Damage = 10, Range = 9, Radius = .8, Speed = 1, WindupMs = 0, DelayMs = 0, CooldownMs = 3000 };
        var punch = new AttackProfile { Damage = 5, Range = 1.2, ArcDegrees = 90, WindupMs = 100, ActiveMs = 100, RecoveryMs = 200 };
        ProjectDocument Project(params WorldPlacement[] extra) => new()
        {
            SchemaVersion = 1, Id = "project-skills", Name = "Skills", Revision = 1,
            Spaces = [new() { Id = "world-main", Width = 60, Depth = 60, ChunkSize = 64, ReferenceAssetId = null }],
            Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }], Assets = [],
            Skills = [bolt, quake, dash],
            Characters = [
                new() { Id = "mage", Name = "Маг", Role = "player", MaxHp = 100, Armor = 0, MoveSpeed = 5, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = punch, SkillIds = ["bolt", "quake", "dash"] },
                new() { Id = "dummy", Name = "Чучело", Role = "hostile", MaxHp = 200, Armor = 0, MoveSpeed = .1, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = punch }],
            Gameplay = new() { PlayerCharacterId = "mage", StartingGold = 0 },
            Placements = [
                new() { Id = "spawn", AssetId = "a", SpaceId = "world-main", X = 10, Z = 30, Width = 1, Height = 1, Rotation = 0, Kind = "spawn" },
                new() { Id = "dummy-1", AssetId = "a", SpaceId = "world-main", X = 18, Z = 30, Width = 1, Height = 1, Rotation = 0, Kind = "npc", Overrides = new() { Links = new() { DefinitionId = "dummy" } } },
                .. extra]
        };
        double Hp(GameWorld world) => world.State().Actors.Single(a => a.Id == "dummy-1").Hp;
        void Run(GameWorld world, double seconds) { for (var i = 0; i < seconds * 30; i++) world.Step(); }

        var world = new GameWorld(Project());
        world.Input(new() { Type = "cast", SkillId = "bolt", X = 18, Z = 30 });
        Run(world, 1);
        check(Math.Abs(Hp(world) - (200 - 30 * HeroRules.SkillPower(null))) < 1e-6, $"skillshot flies along the aimed line and hits once (hp {Hp(world)})");
        world.Input(new() { Type = "cast", SkillId = "bolt", X = 18, Z = 30 });
        Run(world, 1);
        check(Math.Abs(Hp(world) - (200 - 30 * HeroRules.SkillPower(null))) < 1e-6 && world.State().Log.Last(e => e.Kind == "error").Text.Contains("перезарядка"), "cooldown blocks an immediate recast");

        world = new GameWorld(Project());
        world.Input(new() { Type = "cast", SkillId = "bolt", X = 18, Z = 40 });
        Run(world, 1.5);
        check(Hp(world) == 200, "skillshot aimed away misses: aim matters");

        var wall = new WorldPlacement { Id = "wall", AssetId = "a", SpaceId = "world-main", X = 14, Z = 30, Width = 1, Height = 3, Rotation = 0, Kind = "object",
            Overrides = new() { Physics = new() { Shape = "box", Solid = true, Width = .6, Depth = 4, Radius = 1 } } };
        world = new GameWorld(Project(wall));
        world.Input(new() { Type = "cast", SkillId = "bolt", X = 18, Z = 30 });
        Run(world, 1.5);
        check(Hp(world) == 200, "a solid wall stops the projectile");

        world = new GameWorld(Project());
        world.Input(new() { Type = "cast", SkillId = "quake", X = 17, Z = 30 });
        world.Step();
        check(world.State().Effects.Any(e => e.Kind == "area"), "area skill shows its zone before it lands");
        Run(world, 1);
        check(Math.Abs(Hp(world) - (200 - 40 * HeroRules.SkillPower(null))) < 1e-6, $"delayed area damages the target standing in it (hp {Hp(world)})");

        world = new GameWorld(Project());
        world.Input(new() { Type = "cast", SkillId = "dash", X = 30, Z = 30 });
        Run(world, .5);
        var hero = world.State().Actors[0];
        check(hero.X > 18.5 && Math.Abs(Hp(world) - (200 - 10 * HeroRules.SkillPower(null))) < 1e-6, $"dash moves the hero and hits enemies on its path once (x {hero.X:0.0}, hp {Hp(world)})");
        // A house drawn 6 m tall at z=30 blocks at its ground line (z≈33), not at the image centre.
        var house = new WorldPlacement { Id = "house", AssetId = "a", SpaceId = "world-main", X = 14, Z = 27, Width = 4, Height = 6, Rotation = 0, Kind = "object",
            Overrides = new() { Physics = new() { Shape = "box", Solid = true, Width = 3, Depth = 1.4, Radius = 1.5 } } };
        var walk = new GameWorld(Project(house));
        walk.Input(new() { Type = "moveTo", X = 10, Z = 25.5 });
        for (var i = 0; i < 60; i++) walk.Step();
        walk.Input(new() { Type = "moveTo", X = 18, Z = 25.5 });
        for (var i = 0; i < 90; i++) walk.Step();
        var hero2 = walk.State().Actors[0];
        check(hero2.X > 17.5, $"hero walks freely across the roof area above the house base (x {hero2.X:0.0})");
        walk = new GameWorld(Project(house)); var aside = 0.0; var through = false;
        walk.Input(new() { Type = "moveTo", X = 18, Z = 29.3 });
        for (var i = 0; i < 150; i++) { walk.Step(); var at = walk.State().Actors[0]; aside = Math.Max(aside, Math.Abs(at.Z - 29.3)); through |= !walk.CanStand(at.X, at.Z); }
        hero2 = walk.State().Actors[0];
        check(!through && aside > .9 && hero2.X > 17.5 && !walk.CanStand(14, 29.3), $"house foundation at the image base blocks the ground line: the hero goes round it ({aside:0.0} m aside, ends at x {hero2.X:0.0})");
        // Author offset moves the obstacle in the game too: shifted 2 m up, the base line is free and the new spot blocks.
        var shifted = house with { Overrides = new() { Physics = house.Overrides!.Physics! with { OffsetZ = -2 } } };
        walk = new GameWorld(Project(shifted));
        walk.Input(new() { Type = "moveTo", X = 18, Z = 29.3 });
        for (var i = 0; i < 90; i++) walk.Step();
        var freed = walk.State().Actors[0].X;
        walk = new GameWorld(Project(shifted));
        walk.Input(new() { Type = "moveTo", X = 10, Z = 27.3 });
        for (var i = 0; i < 30; i++) walk.Step();
        walk.Input(new() { Type = "moveTo", X = 18, Z = 27.3 }); aside = 0; through = false;
        for (var i = 0; i < 150; i++) { walk.Step(); var at = walk.State().Actors[0]; aside = Math.Max(aside, Math.Abs(at.Z - 27.3)); through |= !walk.CanStand(at.X, at.Z); }
        check(freed > 17.5 && walk.CanStand(14, 29.3) && !walk.CanStand(14, 27.3) && !through && aside > .9, $"collider offset moves the obstacle in Play (old line free to x {freed:0.0}, on the new line the hero goes {aside:0.0} m round)");
        var saved = world.State();
        check(saved.Actors[0].Cooldowns.Any(c => c.SkillId == "dash"), "cooldowns are part of the saved world");
        var restored = GameWorld.Restore(Project(), saved, 15);
        check(Newtonsoft(restored.State()) == Newtonsoft(saved), "skills state survives save/load");
    }
    static string Newtonsoft(GameWorldState state) => TheEnd.Runtime.Foundation.ContractJson.Write(state);
}
