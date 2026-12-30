using TheEnd.Contracts;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>Weight and motion of loose things and people, and what shines at night.</summary>
public static class MatterChecks
{
    public static void Run(Action<bool, string> check)
    {
        check(MatterLaw.PushPace(900, 90, .6) > MatterLaw.PushPace(900, 140, .6) && MatterLaw.PushPace(900, 1600, .6) == 0 && MatterLaw.PushPace(900, 220, .12) > MatterLaw.PushPace(900, 90, .6), "matter: a light barrel goes easily, a boulder not at all, a heavy cart rolls on its wheels");
        check(new[] { "village_v1_carved_bench", "village_v1_notice_board", "village_v1_market_cart" }.All(id => Things.Of(id)?.Pieces is { } left && File.Exists(Path.Combine(AppContext.BaseDirectory, "asset-packs", "matter-fire-v1", left + ".png"))), "matter: a broken bench, notice board and cart have their drawn pieces");
        check(MatterLaw.Of("village_v1_rain_barrel").Loose && !MatterLaw.Of("village_v1_stone_home").Loose && !MatterLaw.Of("nature_v1_granite_range").Loose && !MatterLaw.Of(null).Loose, "matter: houses, ranges and unknown things are rooted");
        var root = Path.Combine(Path.GetTempPath(), "theend-matter-" + Guid.NewGuid().ToString("N"));
        try
        {
            var made = new ProjectRepository(root).Create(new() { Name = "Matter", Width = 100, Depth = 100 }).Project; var space = made.Spaces[0].Id;
            WorldPlacement Thing(string id, double x, double z, double mass, bool loose = true, double size = 1) => new() { Id = id, AssetId = "none", SpaceId = space, Kind = "object", X = x, Z = z, Width = size, Height = .02, Rotation = 0, Visible = true, Locked = false,
                Overrides = new() { Physics = new() { Shape = "circle", Solid = true, Width = size, Depth = size, Radius = size / 2, Mass = mass, Movable = loose } } };
            var enemy = new CharacterDefinition { Id = "foe", Name = "Foe", Role = "hostile", MaxHp = 1000, Armor = 0, MoveSpeed = .1, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = new() { Damage = 1, Range = 1, ArcDegrees = 90, WindupMs = 100, ActiveMs = 100, RecoveryMs = 100 } };
            var hero = enemy with { Id = "hero", Name = "Hero", Role = "player", MoveSpeed = 5, Attack = new() { Damage = 10, Range = 1.6, ArcDegrees = 120, WindupMs = 100, ActiveMs = 100, RecoveryMs = 100, Push = 320 } };
            ProjectDocument With(double heroX, double heroZ, params WorldPlacement[] things) => made with
            {
                Characters = [hero, enemy], Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = [] },
                Placements = [new() { Id = "spawn", AssetId = "none", SpaceId = space, Kind = "spawn", X = heroX, Z = heroZ, Width = 1, Height = 1, Rotation = 0, Visible = true, Locked = false }, .. things]
            };
            (double X, double Z) Push(double mass, bool loose = true, params WorldPlacement[] more)
            {
                var w = new GameWorld(With(20, 50, [Thing("box", 25, 50, mass, loose), .. more])); w.Input(new() { Type = "moveTo", X = 40, Z = 50 }); for (var i = 0; i < 90; i++) w.Step(); return w.MovedBy("box");
            }
            var light = Push(35); var heavy = Push(60);
            check(light.X > heavy.X && heavy.X > .5 && Math.Abs(light.Z) < .5, $"matter: walking into a box pushes it, a heavy one slower ({light.X:0.0} m against {heavy.X:0.0} m)");
            check(Push(1600) == (0, 0) && Push(120) == (0, 0) && Push(50, false) == (0, 0), "matter: too heavy for an ordinary hero or rooted things do not move");
            var wall = Push(50, true, Thing("wall", 28, 50, 1, false, 2)); check(wall.X is > .5 and < 1.6, $"matter: a pushed box stops at a wall ({wall.X:0.0} m)");
            var world = new GameWorld(With(20, 50, Thing("box", 25, 50, 50))); world.Input(new() { Type = "moveTo", X = 26, Z = 50 }); for (var i = 0; i < 70; i++) world.Step();
            check(world.MovedBy("box").X > 0 && world.CanStand(24.7, 50) == (Math.Abs(24.7 - 25 - world.MovedBy("box").X) >= .9) && !world.CanStand(25 + world.MovedBy("box").X, 50), "matter: people are stopped where the box is now, not where it was");

            WorldPlacement Foe(double x) => new() { Id = "foe-1", AssetId = "none", SpaceId = space, Kind = "npc", X = x, Z = 50, Width = 1, Height = 2, Rotation = 0, Visible = true, Locked = false, Overrides = new() { Links = new() { DefinitionId = "foe" } } };
            GameWorld Hit(double push, double mass, params WorldPlacement[] more)
            {
                var doc = With(20, 50, [Foe(21.2), .. more]); doc = doc with { Characters = [hero with { Attack = hero.Attack with { Push = push } }, enemy with { Mass = mass }] };
                var w = new GameWorld(doc); w.Input(new() { Type = "attack", TargetId = "foe-1" }); for (var i = 0; i < 8; i++) w.Step(); w.Input(new() { Type = "stop" }); for (var i = 0; i < 40; i++) w.Step(); return w;
            }
            double At(GameWorld w) => w.State().Actors.First(a => a.Id == "foe-1").X;
            var small = At(Hit(320, 80)); var giant = At(Hit(320, 800)); var none = At(Hit(0, 80));
            check(small > 21.9 && giant < small - .5 && Math.Abs(none - 21.2) < .05, $"matter: a blow throws a man back ({small - 21.2:0.0} m), a giant hardly ({giant - 21.2:0.00} m), a soft one not at all");
            check(At(Hit(1100, 80, Thing("wall", 23, 50, 1, false, 1))) < 22.2, "matter: nobody is thrown through a wall");
            var both = Hit(320, 80, Thing("box", 20.9, 50.9, 20)); check(both.MovedBy("box").Z > .3, "matter: a swing also throws loose things in its arc");

            var flying = new GameWorld(With(20, 50, Foe(21.2), Thing("box", 21.2, 51, 20)) with { Characters = [hero, enemy] }); flying.Input(new() { Type = "attack", TargetId = "foe-1" }); for (var i = 0; i < 10; i++) flying.Step();
            var saved = flying.State(); var project = With(20, 50, Foe(21.2), Thing("box", 21.2, 51, 20)); var restored = GameWorld.Restore(project, saved, flying.Tick);
            for (var i = 0; i < 120; i++) { flying.Step(); restored.Step(); }
            check(saved.MovedThings.Count == 1 && ContractJson.Write(flying.State()) == ContractJson.Write(restored.State()), "matter: a game saved in the middle of a flight goes on the same");
            // At any moment of a blow: raised, stuck in a body, on its way back, waiting for the next.
            var astray = new List<int>(); var stuckSaves = 0;
            for (var at = 1; at <= 24; at++)
            {
                var one = new GameWorld(With(20, 50, Foe(21.2))); one.Input(new() { Type = "attack", TargetId = "foe-1" }); for (var i = 0; i < at; i++) one.Step();
                var kept = one.State(); if (kept.Actors[0].Stuck is not null) stuckSaves++; var two = GameWorld.Restore(With(20, 50, Foe(21.2)), kept, one.Tick); for (var i = 0; i < 40; i++) { one.Step(); two.Step(); }
                if (ContractJson.Write(one.State()) != ContractJson.Write(two.State())) astray.Add(at);
            }
            check(astray.Count == 0 && stuckSaves > 0, $"matter: a fight saved at any step of a blow goes on the same ({string.Join(", ", astray)}; {stuckSaves} with the blade stuck)");
            flying.Input(new() { Type = "stop" }); for (var i = 0; i < 120; i++) flying.Step(); // no more blows
            var still = flying.State().MovedThings[0]; check(still.Vx is null && flying.State().Actors.All(a => a.PushX is null), "matter: friction brings everything to rest");

            var full = NightLights.Dusk(0); check(full == 1 && NightLights.Dusk(12) == 0 && NightLights.Dusk(12, 1) < .2 && NightLights.Dusk(20) is > .0 and < 1, "lights: needed at night, not at noon, coming on in the evening");
            double Lit(double hour) => Enumerable.Range(0, 1000).Count(i => NightLights.Strength(LightKind.Window, (uint)i * 2654435761, hour) > .5) / 1000.0;
            check(Lit(21.8) > .95 && Lit(23.5) is > .35 and < .8 && Lit(3) is > .03 and < .25 && NightLights.Strength(LightKind.Lamp, 5, 3) == 1, $"lights: windows go out one by one ({Lit(21.8):P0}, {Lit(23.5):P0}, {Lit(3):P0}), lamps burn all night");
            string[] great = ["aurelia_garden_temple", "drakkenholm_forge", "drakkenholm_gate", "gildenfort_gate", "gildenfort_palace", "harrowdell_lighthouse", "knowledge_tower_base", "knowledge_tower_summit", "abyss_tower_base", "abyss_tower_shaft", "abyss_tower_summit"];
            check(great.All(id => NightLights.Of("telfaren_landmarks_v1_" + id) is { Count: > 0 } spots && spots.All(s => s.X is > 0 and < 1 && s.Y is > 0 and < 1)), "lights: every great building of the south shines at night");
            var lamp = new LightMap(made with { Placements = [Thing("torch", 30, 30, 1) with { Overrides = new() { Light = new() { On = true, Kind = "fire", Radius = 5 } } }, Thing("dark", 60, 60, 1)] });
            check(lamp.Count == 1 && lamp.In(33, 28, 40, 32).Count() == 1 && !lamp.In(50, 28, 60, 32).Any(), "lights: a thing the author lit shines where it stands and no further");
            var torch = Thing("torch", 30, 30, 1) with { PrefabId = "prefab-lib-matter_v1_torch_post", Width = 1, Height = 4, Overrides = null }; var fire = torch with { PrefabId = "prefab-lib-matter_v1_campfire_unlit" };
            check(new LightMap(made with { Placements = [torch] }).In(28, 26, 32, 32).Single() is { Kind: LightKind.Fire, Flame: > 1 } top && top.Z < 28.5 && new LightMap(made with { Placements = [fire] }).Count == 0
                && new LightMap(made with { Placements = [fire with { Overrides = new() { Light = new() { On = true, Kind = "fire" } } }] }).In(28, 28, 32, 32).Single().Flame > 1, "lights: a torch burns at its top by itself, a campfire when the author lights it");
            check(MatterLaw.Of("matter_v1_crate").Loose && !MatterLaw.Of("matter_v1_fence").Loose && !MatterLaw.Of("matter_v1_vein_iron").Loose && WorldLaw.Walkable("matter_v1_crate_broken") && !WorldLaw.Walkable("matter_v1_crate"), "matter: a crate can be pushed, a fence and a vein cannot, one walks over splinters");
            var post = Thing("post", 30, 30, 1) with { PrefabId = "prefab-lib-village_v1_lantern_post", Width = 3, Height = 5, Overrides = null };
            check(new LightMap(made with { Placements = [post] }).In(30, 28, 32, 30).Single() is { Kind: LightKind.Lamp } bulb && bulb.X > 30 && new LightMap(made with { Placements = [post with { FlipX = true }] }).In(28, 28, 30, 30).Single().X < 30
                && new LightMap(made with { Placements = [post with { Overrides = new() { Light = new() { On = false } } }] }).Count == 0, "lights: a library lantern shines from its glass, mirrored too, and can be put out");
        }
        finally { try { Directory.Delete(root, true); } catch (IOException) { } }
    }
}
