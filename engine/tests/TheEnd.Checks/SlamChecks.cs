using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;

/// <summary>The blow of the men of Artalon: the shield into the ground, those near it on the ground, four stabs, and wounds that bleed.</summary>
internal static class SlamChecks
{
    public static void Run(Action<bool, string> check)
    {
        const double Tick = 1.0 / 60; var punch = new AttackProfile { Damage = 0, Range = 1.2, ArcDegrees = 90, WindupMs = 200, ActiveMs = 100, RecoveryMs = 200 };
        var skill = new SkillDefinition
        {
            Id = "slam", Name = "Удар арталонца", Shape = GameWorld.Slam, Damage = 16, Range = 2.6, Radius = 2.5, Speed = 1, WindupMs = 600, DelayMs = 0, CooldownMs = 10000, StaminaCost = 30,
            HeldMs = 900, HeldFactor = 1.6, HeldCost = 45, StunMs = 2000, WeaponFactor = .5, BleedDamage = 1, BleedMs = 5000, PrepareGuard = .3
        };
        CharacterDefinition Someone(string id, string role) => new() { Id = id, Name = id, Role = role, MaxHp = 1000, Armor = 0, MoveSpeed = 3, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = punch };
        ItemDefinition Spear(bool pole) => new()
        {
            Id = "spear", Name = "Копьё", Kind = "weapon", Price = 1, Slot = "mainHand", Polearm = pole ? true : null, Attack = punch with { Damage = 14, Range = 2.4 },
            Attacks = [new() { Id = "thrust", Name = "Колющий", Type = "thrust", Damage = 14, WindupMs = 140, ActiveMs = 96, RecoveryMs = 250, Reach = 2.4, ReachFrom = 1, TraceRadius = .06, MaxTargets = 1 }]
        };
        ItemDefinition Shield(bool tall) => new() { Id = "shield", Name = "Щит", Kind = "armor", Price = 1, Armor = 0, Slot = "offHand", TallShield = tall ? true : null };
        ProjectDocument Field(bool pole, bool tall, double hp, params (string Id, double X, double Z)[] foes) => new()
        {
            SchemaVersion = 1, Id = "project-slam", Name = "Удар", Revision = 1, Assets = [],
            Spaces = [new() { Id = "world-main", Width = 100, Depth = 100, ChunkSize = 64, ReferenceAssetId = null }], Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }],
            Items = [Spear(pole), Shield(tall)],
            Placements = [new() { Id = "spawn", AssetId = "a", SpaceId = "world-main", X = 20, Z = 20, Width = 1, Height = 1, Rotation = 0, Kind = "spawn" },
                .. foes.Select(f => new WorldPlacement { Id = f.Id, AssetId = "a", SpaceId = "world-main", X = f.X, Z = f.Z, Width = 1, Height = 1, Rotation = 0, Kind = "npc", Overrides = new() { Links = new() { DefinitionId = "foe" } } })],
            Characters = [Someone("hero", "player") with { SkillIds = ["slam"] }, Someone("foe", "hostile") with { MaxHp = hp, RewardXp = 40 }],
            Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = ["spear", "shield"] }, Skills = [skill]
        };
        static void For(GameWorld w, double seconds) { for (var n = 0; n < Math.Round(seconds / Tick); n++) w.StepPart(); }
        GameWorld Starts(ProjectDocument p) { var w = new GameWorld(p); w.Input(new() { Type = "cast", SkillId = "slam", X = 30, Z = 20, Held = true }); return w; }
        static void LetGo(GameWorld w) => w.Input(new() { Type = "release", SkillId = "slam" });
        static ActorState One(GameWorld w, int n) => w.State().Actors[n];

        check(!GameplayRules.Diagnose(Field(true, true, 1000)).Errors.Any(e => e.Path.StartsWith("skills", StringComparison.Ordinal)) && GameplayRules.Diagnose(Field(true, true, 1000) with { Skills = [skill with { Radius = 0 }] }).Errors.Any(e => e.Path.StartsWith("skills", StringComparison.Ordinal)), "slam: the rules know it and want a circle for it");
        check(One(Starts(Field(false, true, 1000)), 0).Action == "idle" && One(Starts(Field(true, false, 1000)), 0).Action == "idle" && One(Starts(Field(true, true, 1000)), 0).Action == "windup", "slam: only with a spear in one hand and a tall shield in the other");

        (string, double, double)[] three = [("near", 21.5, 20), ("behind", 18.5, 20), ("off", 20, 23.6)];
        var field = Field(true, true, 1000, three); var quick = Starts(field); LetGo(quick); For(quick, .55); var raises = One(quick, 0).Action; For(quick, .2); var fell = quick.State();
        check(raises == "windup" && fell.Actors[1] is { Action: "stagger", Down: true, StunSeconds: 2 } && fell.Actors[2].Down == true && fell.Actors[3] is { Down: null, Hp: 1000 }, "slam: let go at once the shield still goes up first, then everyone round within its reach is on the ground, whoever is farther stands");
        var byShield = 1000 - fell.Actors[1].Hp; For(quick, 1.1); var after = quick.State(); var stabbed = fell.Actors[1].Hp - after.Actors[1].Hp;
        check(stabbed is >= 26 and <= 34 && after.Actors[2].Hp == fell.Actors[2].Hp && after.Actors[1].BleedDamage == 4, $"slam: four stabs of half a blow into who lies before one ({stabbed:0.#}), none behind; four wounds bleed");
        var again = GameWorld.Restore(field, quick.State(), 0); For(quick, 8); For(again, 8);
        var lost = after.Actors[1].Hp - One(quick, 1).Hp;
        check(lost is >= 12 and <= 20 && One(quick, 1) is { BleedSeconds: null, Down: null } && Math.Abs(One(again, 1).Hp - One(quick, 1).Hp) < .01, $"slam: the wounds take {lost:0} more and close by themselves, in a saved game too; who fell is up again");

        var full = Starts(field); For(full, 1.7); var ready = One(full, 0); full.Input(new() { Type = "aim", X = 20, Z = 30 }); full.Input(new() { Type = "aim", X = 30, Z = 20 }); var had = full.Stamina; LetGo(full); For(full, .2); var heavy = 1000 - One(full, 1).Hp;
        check(ready is { Action: "windup", Heavy: true, X: 20 } && Math.Abs(heavy - byShield * 1.6) < .5 && Math.Abs(had - full.Stamina - 45) < 1, $"slam: held it gathers strength, {heavy:0} instead of {byShield:0}, for more stamina");
        var pair = Starts(Field(true, true, 1000, ("a", 21.4, 19.6), ("b", 21.4, 20.6))); LetGo(pair); For(pair, 1.8);
        check(One(pair, 1).BleedDamage == 2 && One(pair, 2).BleedDamage == 2, "slam: two on the ground share the stabs");
        var weak = Starts(Field(true, true, 48, ("a", 21.4, 20))); var xp = weak.State().Xp; LetGo(weak); For(weak, 9); var dead = weak.State();
        check(dead.Actors[1].Action == "dead" && dead.Xp > xp && dead.Log.Any(e => e.Bleeding == true), $"slam: one can bleed to death, and it is the hero's work ({dead.Xp - xp} experience)");
        var walks = Starts(field); For(walks, .4); walks.Input(new() { Type = "moveTo", X = 20, Z = 28 }); For(walks, .6); check(One(walks, 0) is { Z: > 21, Cooldowns.Count: 0 }, "slam: a step calls it off, nothing is spent");
    }
}
