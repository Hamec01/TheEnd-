using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;

/// <summary>The leap with a blow from above: held to prepare, let go to jump; harm by distance, a stun, stamina.</summary>
static class LeapChecks
{
    private const double Tick = GameWorld.PartSeconds;
    public static void Run(Action<bool, string> check)
    {
        var punch = new AttackProfile { Damage = 10, Range = 1.2, ArcDegrees = 100, WindupMs = 100, ActiveMs = 100, RecoveryMs = 100 };
        CharacterDefinition Someone(string id, string role) => new() { Id = id, Name = id, Role = role, MaxHp = 1000, Armor = 0, MoveSpeed = 5, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = punch };
        var skill = new SkillDefinition { Id = "leap", Name = "Прыжок веры", Shape = "leap", Damage = 10, Range = 4, Radius = 1.6, Speed = 1, WindupMs = 1600, DelayMs = 450, CooldownMs = 8000, StaminaCost = 45, StunMs = 1400, PrepareGuard = .2, WeaponFactor = 3, EdgeShare = .5 };
        ItemDefinition Weapon(string id, string type) => new() { Id = id, Name = id, Kind = "weapon", Description = "", Price = 0, Slot = "mainHand", Artifact = true, Attack = punch,
            Attacks = [new() { Id = "a", Name = "a", Type = type, Damage = 10, WindupMs = 100, ActiveMs = 100, RecoveryMs = 100, Reach = 1.2, Speed = 18 }] };
        ProjectDocument Arena(string? weapon, params (string Id, double X, double Z)[] foes) => new()
        {
            SchemaVersion = 1, Id = "project-leap", Name = "Прыжок", Revision = 1, Assets = [],
            Spaces = [new() { Id = "world-main", Width = 100, Depth = 100, ChunkSize = 64, ReferenceAssetId = null }], Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }],
            Items = [Weapon("sword", "slash"), Weapon("bow", "shot")],
            Placements = [new() { Id = "spawn", AssetId = "a", SpaceId = "world-main", X = 20, Z = 20, Width = 1, Height = 1, Rotation = 0, Kind = "spawn" },
                .. foes.Select(f => new WorldPlacement { Id = f.Id, AssetId = "a", SpaceId = "world-main", X = f.X, Z = f.Z, Width = 1, Height = 1, Rotation = 0, Kind = "npc", Overrides = new() { Links = new() { DefinitionId = "foe" } } })],
            Characters = [Someone("hero", "player") with { SkillIds = ["leap"] }, Someone("foe", "hostile") with { Attack = punch with { Damage = 0 } }],
            Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = weapon is null ? [] : [weapon] },
            Skills = [skill]
        };
        static void For(GameWorld w, double seconds) { for (var n = 0; n < Math.Round(seconds / Tick); n++) w.StepPart(); }
        static GameWorld Holds(ProjectDocument p, double x, double z) { var w = new GameWorld(p); w.Input(new() { Type = "cast", SkillId = "leap", X = x, Z = z, Held = true }); return w; }
        static void LetGo(GameWorld w) => w.Input(new() { Type = "release", SkillId = "leap" });
        static ActorState Hero(GameWorld w) => w.State().Actors[0];
        static double Lost(GameWorld w, int n) => 1000 - w.State().Actors[n].Hp;

        var early = Holds(Arena("sword"), 23, 20); For(early, 1.5); var crouched = Hero(early); LetGo(early); For(early, 1);
        check(crouched is { Action: "windup", Heavy: null } && Hero(early) is { X: 20, Action: "idle", Cooldowns.Count: 0 } && early.Stamina == early.MaxStamina, "leap: let go before 1.6 s, nothing happens and nothing is spent");

        var foes = Arena("sword", ("mid", 24, 20), ("rim", 24, 21.5), ("off", 24, 23)); var held = Holds(foes, 24, 20); For(held, 3);
        check(Hero(held) is { Action: "windup", Heavy: true, X: 20 } && held.Stamina == held.MaxStamina, "leap: the hero waits crouched for as long as the button is held");
        var full = held.MaxStamina; LetGo(held); For(held, .25); var air = Hero(held); held.Input(new() { Type = "moveTo", X = 10, Z = 20 }); For(held, .25); var lands = Hero(held);
        check(air.Action == "active" && air.X is > 20.5 and < 23.5 && Math.Abs(lands.X - 24) < 1.01 && Math.Abs(full - 45 - held.Stamina) < 1, $"leap: let go, they fly and land at {lands.X:0.0} from 20, for {full - held.Stamina:0} stamina");
        double mid = Lost(held, 1), rim = Lost(held, 2), off = Lost(held, 3);
        check(mid > rim * 1.3 && rim > 0 && off == 0, $"leap: the middle takes {mid:0}, the rim {rim:0}, whoever stands outside {off:0}");
        var stunned = held.State().Actors[1]; For(held, 1.2); var still = held.State().Actors[1].Action; var saved = GameWorld.Restore(foes, held.State(), 0); For(held, .3); For(saved, .3);
        check(stunned is { Action: "stagger", StunSeconds: 1.4 } && still == "stagger" && held.State().Actors[1].Action != "stagger" && saved.State().Actors[1].Action != "stagger", "leap: the struck are stunned for 1.4 s, in a saved game too");

        var far = Holds(Arena("sword"), 40, 20); For(far, 1.7); far.Input(new() { Type = "aim", X = 20, Z = 60 }); For(far, .1); LetGo(far); For(far, .6);
        check(Math.Abs(Hero(far).Z - 24) < .11 && Math.Abs(Hero(far).X - 20) < .11, "leap: the aim follows the cursor, no farther than four metres");
        var walks = Holds(Arena("sword"), 24, 20); For(walks, .5); walks.Input(new() { Type = "moveTo", X = 20, Z = 25 }); LetGo(walks); For(walks, .5); check(Hero(walks).Z > 21 && walks.Stamina == walks.MaxStamina, "leap: a step calls the preparation off");

        GameWorld Refused(string? weapon) { var w = Holds(Arena(weapon), 24, 20); For(w, .1); return w; }
        check(Hero(Refused(null)).Action == "idle" && Hero(Refused("bow")).Action == "idle", "leap: neither with bare hands nor with a bow, only with a melee weapon");
        var again = Holds(Arena("sword"), 21, 20); For(again, 1.7); LetGo(again); For(again, 9.5); again.Input(new() { Type = "sprint" }); again.Input(new() { Type = "moveTo", X = 60, Z = 20 }); while (again.Stamina > 40) again.StepPart();
        again.Input(new() { Type = "unsprint" }); again.Input(new() { Type = "stop" }); again.Input(new() { Type = "cast", SkillId = "leap", X = 30, Z = 20, Held = true }); For(again, .1);
        check(Hero(again).Action == "idle", $"leap: refused with {again.Stamina:0} stamina of the 45 it takes");

        string Look(string id) => TheEnd.Runtime.Library.GroundLook.Of(TheEnd.Runtime.Library.TerrainMaterials.Find(id)); bool Has(string id) => id == "ground_crack_snow";
        check((Look("grass"), Look("forest_pine"), Look("snow"), Look("desert"), Look("gravel"), Look("road"), Look("shallow")) == ("grass", "grass", "snow", "sand", "stone", "soil", "water")
            && TheEnd.Runtime.Library.GroundLook.Picture("ground_crack", Look("snow"), Has) == "ground_crack_snow" && TheEnd.Runtime.Library.GroundLook.Picture("ground_crack", Look("sand"), Has) == "ground_crack",
            "blows into the ground: the picture is of the ground under them, the ordinary one where there is none of it yet");

        // The same blow of the same enemy on a hero standing and on one crouched for the leap.
        double Taken(bool prepares)
        {
            var arena = Arena("sword", ("near", 21, 20)); arena = arena with { Characters = [arena.Characters[0], arena.Characters[1] with { AggroRadius = 10, Attack = punch with { Damage = 50 } }] };
            var w = new GameWorld(arena).Alerted(arena); if (prepares) w.Input(new() { Type = "cast", SkillId = "leap", X = 24, Z = 20, Held = true });
            for (var n = 0; n < 6 / Tick && Hero(w).Hp >= Hero(w).MaxHp; n++) w.StepPart(); return Hero(w).MaxHp - Hero(w).Hp;
        }
        double open = Taken(false), guarded = Taken(true); check(open > 0 && Math.Abs(guarded / open - .8) < .01, $"leap: while preparing, a blow of {open:0.0} takes {guarded:0.0}, a fifth less");
    }
}
