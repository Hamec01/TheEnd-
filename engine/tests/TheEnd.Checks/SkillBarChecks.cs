using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;

/// <summary>Skills on their buttons, the ones that work by themselves, and the blow of a shield.</summary>
static class SkillBarChecks
{
    public static void Run(Action<bool, string> check)
    {
        const double Tick = GameWorld.PartSeconds;
        var punch = new AttackProfile { Damage = 10, Range = 1.2, ArcDegrees = 100, WindupMs = 100, ActiveMs = 100, RecoveryMs = 100 };
        CharacterDefinition Someone(string id, string role) => new() { Id = id, Name = id, Role = role, MaxHp = 1000, Armor = 0, MoveSpeed = 5, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = punch };
        SkillDefinition Skill(string id, string shape) => new() { Id = id, Name = id, Shape = shape, Damage = 0, Range = 1.6, Radius = 1, Speed = 1, WindupMs = 0, DelayMs = 0, CooldownMs = 0 };
        var breath = Skill("breath", "passive") with { BelowHp = .1, RunSpeed = .3, RunSaving = .4 }; var third = Skill("third", "passive") with { EveryShot = 3, ShotFactor = 1.5, StaminaCost = 15 };
        var bash = Skill("bash", "bash") with { Damage = 14, WindupMs = 250, ArcDegrees = 110, CooldownMs = 5000, StaminaCost = 20, Push = 400 }; var leap = Skill("leap", "leap") with { WindupMs = 1600, DelayMs = 450, StaminaCost = 45 };
        ItemDefinition Thing(string id, string kind, string slot, string type) => new() { Id = id, Name = id, Kind = kind, Description = "", Price = 0, Slot = slot, Artifact = true, Attack = kind == "weapon" ? punch : null,
            Attacks = kind == "weapon" ? [new() { Id = "a", Name = "a", Type = type, Damage = 10, WindupMs = 100, ActiveMs = 1, RecoveryMs = 100, Reach = type == "shot" ? 9 : 1.2, Speed = 18 }] : [] };
        ProjectDocument Field(string[] has, params (double X, double Z)[] foes) => new()
        {
            SchemaVersion = 1, Id = "project-bar", Name = "Навыки", Revision = 1, Assets = [], Spaces = [new() { Id = "world-main", Width = 100, Depth = 100, ChunkSize = 64, ReferenceAssetId = null }], Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }],
            Items = [Thing("sword", "weapon", "mainHand", "slash"), Thing("bow", "weapon", "mainHand", "shot"), Thing("shield", "armor", "offHand", "")], Skills = [breath, third, bash, leap],
            Placements = [new() { Id = "spawn", AssetId = "a", SpaceId = "world-main", X = 20, Z = 20, Width = 1, Height = 1, Rotation = 0, Kind = "spawn" },
                .. foes.Select((f, i) => new WorldPlacement { Id = "foe-" + i, AssetId = "a", SpaceId = "world-main", X = f.X, Z = f.Z, Width = 1, Height = 1, Rotation = 0, Kind = "npc", Overrides = new() { Links = new() { DefinitionId = "foe" } } })],
            Characters = [Someone("hero", "player") with { SkillIds = ["breath", "leap", "third", "bash"] }, Someone("foe", "hostile") with { Attack = punch with { Damage = 0 } }],
            Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = [.. has] }
        };
        static void For(GameWorld w, double seconds) { for (var n = 0; n < Math.Round(seconds / Tick); n++) w.StepPart(); }
        static string Bar(GameWorld w) => string.Join(",", w.SkillSlots);
        static void Put(GameWorld w, string id, int slot) => w.Input(new() { Type = "assignSkill", SkillId = id, Slot = slot });

        var project = Field([]); var bar = new GameWorld(project); var first = Bar(bar);
        Put(bar, "leap", 6); var moved = Bar(bar); Put(bar, "bash", 6); var swapped = Bar(bar); Put(bar, "breath", 0); Put(bar, "", 1); var freed = Bar(bar);
        check((first, moved, swapped, freed) == ("leap,bash,,,,,,", ",bash,,,,,leap,", ",leap,,,,,bash,", ",,,,,,bash,"), "skills: on the buttons in their order, then where the player puts them; two change places, a passive one takes no button");
        check(Bar(GameWorld.Restore(project, bar.State(), 0)) == freed && Bar(GameWorld.Restore(project, bar.State() with { SkillSlots = [] }, 0)) == first, "skills: a save keeps the buttons, one from before them starts as a new game does");
        check(SkillRules.At(project, bar.State(), 6)?.Id == "bash" && SkillRules.At(project, bar.State(), 0) is null && SkillRules.At(project, bar.State(), 9) is null && SkillRules.Keys.Count == SkillRules.Slots, "skills: eight buttons, each knows its own");

        // Hurt to a share of the health, at a run for a second.
        (double Way, double Spent) Runs(double share)
        {
            var w = new GameWorld(project); var s = w.State(); w = GameWorld.Restore(project, s with { Actors = [s.Actors[0] with { Hp = s.Actors[0].MaxHp * share }, .. s.Actors.Skip(1)] }, 0);
            w.Input(new() { Type = "sprint" }); w.Input(new() { Type = "moveTo", X = 60, Z = 20 }); For(w, 1); return (w.State().Actors[0].X - 20, w.MaxStamina - w.Stamina);
        }
        var well = Runs(.5); var edge = Runs(.11); var hurt = Runs(.09);
        check(Math.Abs(hurt.Way / well.Way - 1.3) < .02 && Math.Abs(hurt.Spent / well.Spent - .6) < .02 && Math.Abs(edge.Way - well.Way) < .01, $"skills: under a tenth of the health the hero runs {hurt.Way:0.0} m instead of {well.Way:0.0} for {hurt.Spent:0} stamina instead of {well.Spent:0}");

        // Six arrows into one body; then with no stamina left the strong one waits.
        var shoots = new GameWorld(Field(["bow"], (24, 20))); shoots.Input(new() { Type = "toggleCombat" }); if (!shoots.CombatMode) shoots.Input(new() { Type = "toggleCombat" });
        double Shot() { var was = shoots.State().Actors[1].Hp; shoots.Input(new() { Type = "strike", X = shoots.State().Actors[1].X, Z = shoots.State().Actors[1].Z }); For(shoots, .8); return was - shoots.State().Actors[1].Hp; }
        var before = shoots.Stamina; var hits = new List<bool>(); var strong = 0.0;
        for (var i = 0; i < 6; i++) { Shot(); var line = shoots.State().Log.Last(e => e.Kind == "hit"); hits.Add(line.Text.Contains("third")); }
        var plainLog = shoots.State().Log.Where(e => e.Kind == "hit" && e.Headshot != true).ToList(); double Mean(bool s) => plainLog.Where(e => e.Text.Contains("third") == s).Select(e => e.Amount ?? 0).DefaultIfEmpty(0).Average(); strong = Mean(true);
        check(string.Concat(hits.Select(h => h ? "S" : "-")) == "--S--S" && (strong == 0 || Math.Abs(strong / Mean(false) - 1.5) < .01), $"skills: every third arrow is the strong one, {strong:0.0} instead of {Mean(false):0.0}");
        var spent = new GameWorld(Field(["bow"], (24, 20))); spent = GameWorld.Restore(Field(["bow"], (24, 20)), spent.State() with { ShotCount = 2, Stamina = 5, CombatMode = true }, 0); spent.Input(new() { Type = "strike", X = 24, Z = 20 }); For(spent, .3);
        check(spent.State().ShotCount == 2 && spent.State().Effects.All(e => e.Strong != true), "skills: without stamina the arrow is an ordinary one and the strong one waits");

        // The shield: before the hero, beside, behind.
        var blow = new GameWorld(Field(["sword", "shield"], (21.2, 20), (20.9, 20.9), (18.9, 20))); var full = blow.Stamina; blow.Input(new() { Type = "cast", SkillId = "bash", X = 24, Z = 20 }); var farthest = 0.0;
        for (var n = 0; n < 1.6 / Tick; n++) { blow.StepPart(); farthest = Math.Max(farthest, blow.State().Actors[1].X - 21.2); }
        var after = blow.State();
        check(after.Actors[1].Hp < 1000 && after.Actors[2].Hp < 1000 && after.Actors[3].Hp == 1000 && after.Log.Where(e => e.Kind == "hit").All(e => e.Blunt == true), "skills: the shield strikes those before it, not the one behind, and draws no blood");
        check(farthest is > 1.5 and < 3 && blow.State().Actors[0].Cooldowns.Any(c => c.SkillId == "bash"), $"skills: whoever it strikes flies back {farthest:0.0} m");
        var bare = new GameWorld(Field(["sword"], (21.2, 20))); bare.Input(new() { Type = "cast", SkillId = "bash", X = 24, Z = 20 }); For(bare, 1); check(bare.State().Actors[1].Hp == 1000 && bare.Stamina == bare.MaxStamina && full == bare.MaxStamina, "skills: without a shield there is no blow and nothing is spent");

        foreach (var (w, h) in new[] { (640.0, 480.0), (1138, 646), (1920, 1009), (3840, 2100) })
        {
            var at = PlayerHud.For(w, h); var last = at.Slots[^1];
            check(at.Slots.Count == 8 && at.Slots[0].X >= at.Bar.X && last.X + last.Width <= at.Bar.X + at.Bar.Width && at.Bar.X >= 0 && at.Bar.X + at.Bar.Width <= w && at.Bar.Y + at.Bar.Height <= h && at.Buttons.All(b => b.At.Y + b.At.Height < at.Bar.Y)
                && PlayerHud.SlotAt(at, last.X + 3, last.Y + 3) == 7 && PlayerHud.Covers(at, last.X + 3, last.Y + 3), $"hud: the bar of skills stands whole at the bottom of {w:0}×{h:0}");
        }
    }
}
