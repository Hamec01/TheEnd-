using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;

/// <summary>Combat v0.1, Phase B: a blow hits only where its moving blade meets a body.</summary>
static class MeleeChecks
{
    static readonly AttackDefinition Slash = new() { Id = "slash", Type = "slash", Damage = 10, WindupMs = 300, ActiveMs = 150, RecoveryMs = 300, Reach = 1.6, ArcFrom = -60, ArcTo = 60, MaxTargets = 3 };
    static readonly AttackDefinition Thrust = new() { Id = "thrust", Type = "thrust", Damage = 14, WindupMs = 300, ActiveMs = 120, RecoveryMs = 350, Reach = 2.2, ReachFrom = .8, MaxTargets = 1 };
    static EditOperation Op(string type) => new() { Type = type, Name = null, Width = null, Depth = null, AssetId = null };

    public static void Run(Action<bool, string> check)
    {
        Pure(check);
        var root = Path.Combine(Path.GetTempPath(), "theend-melee-" + Guid.NewGuid().ToString("N"));
        try { Worlds(root, check); }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    static void Pure(Action<bool, string> check)
    {
        // A fast slash turns 120° in one step: the target in the middle is between the two blades and still hit.
        var before = MeleeTrace.At(0, 0, 1, 0, Slash, 0); var now = MeleeTrace.At(0, 0, 1, 0, Slash, 1);
        check(MeleeTrace.Touch(before, 1, 0, .48) is null && MeleeTrace.Touch(now, 1, 0, .48) is null && MeleeTrace.Sweep(before, now, 1, 0, .48) is not null,
            "melee: a blade that jumps over a body between two steps still meets it (swept test)");
        check(MeleeTrace.Sweep(before, now, -1, 0, .48) is null && MeleeTrace.Sweep(before, now, 2.3, 0, .48) is null, "melee: behind the fighter or beyond the reach the sweep meets nothing");
        var shove = MeleeTrace.At(0, 0, 1, 0, Thrust, 0); var full = MeleeTrace.At(0, 0, 1, 0, Thrust, 1);
        check(Math.Abs(shove.Length - .8) < 1e-9 && Math.Abs(full.Length - 2.2) < 1e-9 && MeleeTrace.Sweep(shove, full, 2, 0, .48) is not null && MeleeTrace.Sweep(shove, full, 1.5, .7, .48) is null,
            "melee: a thrust reaches forward along a narrow line; a step aside leaves it");
        // Two dummies a step apart, the hero aiming at the nearer one (as in the author's meadow): a sword's slash meets both.
        var sword = Slash with { Reach = 1.9, ArcFrom = -60, ArcTo = 60 };
        double r = GameWorld.ActorRadius + .08; var swept = 0;
        for (var i = 1; i <= 5; i++) foreach (var (x, z) in new[] { (1.3, 0.0), (2.1, .7) }) if (MeleeTrace.Sweep(MeleeTrace.At(0, 0, 1, 0, sword, (i - 1) / 5.0), MeleeTrace.At(0, 0, 1, 0, sword, i / 5.0), x, z, r) is not null) { swept |= x < 2 ? 1 : 2; }
        check(swept == 3, "melee: a sword's slash aimed at the nearer of two dummies a step apart meets both");
        var old = MeleeTrace.Plain(new() { Damage = 5, Range = 1.3, ArcDegrees = 90, WindupMs = 250, ActiveMs = 120, RecoveryMs = 350 });
        check(old.Type == "slash" && old.ArcFrom == -45 && old.ArcTo == 45 && old.Reach == 1.3 && ReferenceEquals(old, MeleeTrace.Plain(new() { Damage = 5, Range = 1.3, ArcDegrees = 90, WindupMs = 250, ActiveMs = 120, RecoveryMs = 350 })),
            "melee: an old single attack becomes a slash sweeping the same cone, made once");
    }

    static void Worlds(string root, Action<bool, string> check)
    {
        var repository = new ProjectRepository(root);
        var project = repository.Create(new() { Name = "Полигон", Width = 200, Depth = 60 }).Project;
        var marker = repository.ImportMarker(project.Id, "arena"); var enemyArt = repository.ImportMarker(project.Id, "enemy");
        var plain = new AttackProfile { Damage = 3, Range = 1.2, ArcDegrees = 90, WindupMs = 300, ActiveMs = 120, RecoveryMs = 300 };
        CharacterDefinition Person(string id, string role, double hp, double aggro, string? weapon = null) => new()
        {
            Id = id, Name = id, Role = role, MaxHp = hp, Armor = 0, MoveSpeed = 5, AggroRadius = aggro, RewardGold = 0, RewardXp = 0, Attack = plain, WeaponItemId = weapon
        };
        WorldPlacement Place(string id, string kind, double x, double z, string? definition) => new()
        {
            Id = id, AssetId = kind == "spawn" ? marker.Id : enemyArt.Id, SpaceId = "world-main", X = x, Z = z, Width = 2, Height = 2, Rotation = 0, Kind = kind, Name = id,
            Overrides = definition is null ? null : new() { Links = new() { DefinitionId = definition } }
        };
        var current = repository.Open(project.Id).Project;
        var made = repository.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = current.Id, ExpectedRevision = current.Revision, Type = "editor.batch", Operations = [
            Op("item.upsert") with { Item = new() { Id = "sword", Name = "Меч", Kind = "weapon", Price = 1, Slot = "mainHand", Attacks = [Slash, Thrust] } },
            Op("item.upsert") with { Item = new() { Id = "spear", Name = "Копьё", Kind = "weapon", Price = 1, Slot = "mainHand", TwoHanded = true, Attacks = [Thrust with { Id = "jab" }] } },
            Op("character.upsert") with { Character = Person("hero", "player", 1000 - HeroRules.HpPerConstitution * HeroRules.StartStat, 0) },
            Op("character.upsert") with { Character = Person("dummy", "hostile", 1000, 0) },
            Op("character.upsert") with { Character = Person("bandit", "hostile", 1000, 8, "sword") },
            Op("character.upsert") with { Character = Person("spearman", "hostile", 1000, 8, "spear") },
            Op("character.upsert") with { Character = Person("sparring", "hostile", 1000, 0, "sword") },
            Op("gameplay.set") with { Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = ["sword"] } },
            Op("object.place") with { Placement = Place("spawn", "spawn", 10, 30, null) },
            Op("object.place") with { Placement = Place("d1", "npc", 11.2, 30, "dummy") },
            Op("object.place") with { Placement = Place("d2", "npc", 11.0, 30.8, "dummy") },
            Op("object.place") with { Placement = Place("bandit", "npc", 60, 30, "bandit") },
            Op("object.place") with { Placement = Place("spear", "npc", 120, 30, "spearman") },
            Op("object.place") with { Placement = Place("sparring", "npc", 150, 30, "sparring") },
            .. Enumerable.Range(0, 40).Select(i => Op("object.place") with { Placement = Place("crowd-" + i, "npc", 25 + i % 10 * 1.5, 50 + i / 10 * 1.5, "dummy") })] });
        check(made.Result.Accepted, "melee: weapons with slash and thrust, dummies and fighters saved through one editor command");
        project = repository.Open(project.Id).Project;

        GameWorld World(double heroX = 10, double heroZ = 30, long serial = 0)
        {
            var world = new GameWorld(project); var state = world.State(); if (serial > 0) state = state with { NextSerial = serial };
            state.Actors[0] = state.Actors[0] with { X = heroX, Z = heroZ, HomeX = heroX, HomeZ = heroZ };
            return GameWorld.Restore(project, state.Alerted(), world.Tick);
        }
        // The hero starts with stats of five: its blows and its pace are the rules' own, an NPC's are its data's.
        double might = HeroRules.WeaponPower(null, null, null, false), pace = HeroRules.Speed(null, null, null); static bool Same(double a, double b) => Math.Abs(a - b) < 1e-6;
        static double Hp(GameWorld w, string id) => w.State().Actors.Single(a => a.Id == id).Hp;
        static void Steps(GameWorld w, int n) { for (var i = 0; i < n; i++) w.Step(); }
        static void Strike(GameWorld w, string kind, double x, double z) => w.Input(new() { Type = "strike", AttackId = kind, X = x, Z = z });

        // At peace a press does nothing: the weapon is drawn on purpose.
        var w1 = World(); Strike(w1, "slash", 11.2, 30); Steps(w1, 30);
        check(!w1.CombatMode && Hp(w1, "d1") == 1000 && w1.State().Actors[0].Action == "idle", "melee: at peace a strike neither draws the weapon nor swings");
        w1.Input(new() { Type = "toggleCombat" }); Strike(w1, "slash", 11.2, 30); Steps(w1, 30);
        check(Same(Hp(w1, "d1"), 1000 - 10 * might) && Same(Hp(w1, "d2"), 1000 - 10 * might), $"melee: one wide slash meets both dummies in its arc, each once ({Hp(w1, "d1")}, {Hp(w1, "d2")})");
        check(w1.State().Log.Count(e => e.Kind == "hit") == 2 && w1.State().Log.Where(e => e.Kind == "hit").All(e => e.ContactX is not null), "melee: a whole swing deals one hit per body, with the point of contact");
        Strike(w1, "thrust", 11.2, 30); Steps(w1, 30);
        check(Same(Hp(w1, "d1"), 1000 - 24 * might) && Same(Hp(w1, "d2"), 1000 - 10 * might), "melee: a thrust stops in the first body");

        // Every direction is the same: the hero standing anywhere round a dummy and striking at it meets it.
        var sides = 0;
        for (var k = 0; k < 8; k++)
        {
            var (sin, cos) = Math.SinCos(k * Math.PI / 4);
            var round = World(11.2 + cos * 1.2, 30 + sin * 1.2); round.Input(new() { Type = "toggleCombat" }); Strike(round, "slash", 11.2, 30); Steps(round, 30);
            if (Hp(round, "d1") < 1000) sides++;
        }
        check(sides == 8, $"melee: a slash at a dummy meets it from all eight sides ({sides})");

        // A peaceful armed fighter (aggro 0) leaves the hero alone until struck, then answers; a bare dummy never does.
        var spar = World(148.8, 30); Steps(spar, 60); var calm = Hp(spar, "player");
        spar.Input(new() { Type = "toggleCombat" }); Strike(spar, "slash", 150, 30); Steps(spar, 90);
        var bare = World(); bare.Input(new() { Type = "toggleCombat" }); Strike(bare, "slash", 11.2, 30); Steps(bare, 90);
        check(calm == 1000 && Hp(spar, "sparring") < 1000 && Hp(spar, "player") < 1000 && Hp(bare, "player") == 1000,
            $"melee: an armed fighter that would not start a fight answers once struck; a bare dummy does not ({calm}, {Hp(spar, "player")}, {Hp(bare, "player")})");

        // A charged blow: the weapon stays raised while held, turns after the cursor and lands only when let go, where it points then.
        var charged = World(); charged.Input(new() { Type = "toggleCombat" });
        charged.Input(new() { Type = "charge", AttackId = "slash", X = 8, Z = 30 }); Steps(charged, 60);
        var raised = charged.State().Actors[0];
        charged.Input(new() { Type = "aim", X = 11.2, Z = 30 }); var turned = charged.State().Actors[0];
        check(raised.Action == "windup" && Hp(charged, "d1") == 1000 && turned.AttackFacingX > .99, $"melee: a charged blow waits raised for two seconds and turns to where it is aimed ({raised.Action})");
        charged.Input(new() { Type = "release" }); Steps(charged, 30);
        check(Hp(charged, "d1") < 1000 && charged.State().Actors[0].Action == "idle", "melee: let go, the charged blow lands where it was turned");
        var quick = World(); quick.Input(new() { Type = "toggleCombat" });
        quick.Input(new() { Type = "charge", AttackId = "slash", X = 11.2, Z = 30 }); quick.Input(new() { Type = "release" }); Steps(quick, 30);
        check(Hp(quick, "d1") < 1000, "melee: a click (charge let go at once) is one ordinary blow");

        // The heavy blow: the same press, kept down. Let go within the ordinary windup nothing changes; kept, it gathers, glints and strikes hard.
        GameWorld Pressed(double hold, bool release = true)
        {
            var w = World(); w.Input(new() { Type = "toggleCombat" }); w.Input(new() { Type = "attack", TargetId = "d1", Held = true });
            for (var t = 0.0; t < hold - 1e-9; t += GameWorld.PartSeconds) w.StepPart();
            if (release) w.Input(new() { Type = "release" });
            return w;
        }
        static int UntilHit(GameWorld w) { var n = 0; while (n < 200 && !w.State().Log.Any(e => e.Kind == "hit")) { w.StepPart(); n++; } return n; }
        double First(GameWorld w) { UntilHit(w); return 1000 - Hp(w, "d1"); }
        var clicked = World(); clicked.Input(new() { Type = "toggleCombat" }); clicked.Input(new() { Type = "attack", TargetId = "d1" });
        var tapped = Pressed(GameWorld.PartSeconds * 2); int plainTime = UntilHit(clicked), tapTime = UntilHit(tapped) + 2;
        var full = GameWorld.HeavyAt(Slash); var half = Pressed(full - .1); var heavy = Pressed(full + .05); var ready = heavy.State().Actors[0]; var kept = Pressed(3, false);
        check(plainTime == tapTime && Same(1000 - Hp(tapped, "d1"), 10 * might), $"heavy: a click is as quick as ever, {tapTime * GameWorld.PartSeconds * 1000:0} ms to the hit, and an ordinary blow");
        check(half.State().Actors[0].Heavy is null && Same(First(half), 10 * might) && ready is { Action: "windup", Heavy: true } && Same(First(heavy), 20 * might) && heavy.State().Log.First(e => e.Kind == "hit").Heavy == true,
            "heavy: let go early it is an ordinary blow, let go after the glint it does twice the harm");
        check(kept.State().Actors[0] is { Action: "windup", Heavy: true } && Hp(kept, "d1") == 1000, "heavy: kept down, the blow waits raised");
        Steps(heavy, 40); check(heavy.State().Log.Where(e => e.Kind == "hit" && e.TargetId == "d1").Skip(1).All(e => e.Heavy is null) && heavy.State().Log.Count(e => e.Kind == "hit" && e.TargetId == "d1") > 1, "heavy: the blows after it are ordinary again");
        // Against a guard: an ordinary blow is blocked, a heavy one beats it aside and its holder is open; a parry still turns it.
        // The one who only blocks raises the guard while the blow still gathers: up for so long it is no parry any more.
        static bool Gathers(ActorState a, bool glints) => a is { Action: "windup", AttackId: "slash" } && (a.Heavy == true || !glints && a.ActionTime > Slash.WindupMs / 1000.0 + .1);
        GameWorld Broken(bool parry)
        {
            var w = World(57); Steps(w, 1);
            for (var i = 0; i < 4000 && !Gathers(w.State().Actors.Single(a => a.Id == "bandit"), parry); i++) w.StepPart();
            var b = w.State().Actors.Single(a => a.Id == "bandit"); w.Input(new() { Type = "toggleCombat" });
            if (parry) for (var i = 0; i < 6; i++) w.StepPart();
            w.Input(new() { Type = "guard", X = b.X, Z = b.Z }); var had = w.State().Log.Count(e => e.Kind is "break" or "parry");
            for (var i = 0; i < 60 && w.State().Log.Count(e => e.Kind is "break" or "parry") == had; i++) w.StepPart();
            return w;
        }
        var beaten = Broken(false); var turnedAside = Broken(true);
        check(beaten.State().Log.Any(e => e.Kind == "break" && e.TargetId == "player") && beaten.State().Actors[0].Action == "stagger", $"heavy: an armed enemy strikes heavy blows too, one beats a block aside and leaves its holder open ({beaten.State().Actors[0].Action})");
        check(turnedAside.State().Log.Any(e => e.Kind == "parry") && turnedAside.State().Actors.Single(a => a.Id == "bandit").Action == "stagger" && turnedAside.State().Actors[0].Action != "stagger", "heavy: a parry turns even a heavy blow");
        var broke = new CombatFeel(); broke.Read(beaten.State() with { Log = [] }, 10); broke.Read(beaten.State() with { Log = [.. beaten.State().Log.SkipWhile(e => e.Kind != "break")] }, 10);
        check(broke.Marks(10).Any(m => m.Kind == "break") && !broke.Marks(10).Any(m => m.Kind is "hit" or "heavy"), "feel: a guard beaten aside has its own flash");

        // Strike and step away: once the blow has landed, a step cuts its recovery short and the hero walks off at once.
        var kite = World(); kite.Input(new() { Type = "toggleCombat" }); Strike(kite, "slash", 11.2, 30);
        for (var i = 0; i < 60 && kite.State().Actors[0].Action != "recovery"; i++) kite.Step();
        var landed = Hp(kite, "d1"); kite.Input(new() { Type = "moveTo", X = 6, Z = 30 }); var cut = kite.State().Actors[0]; kite.Step();
        check(landed < 1000 && cut.Action == "idle" && kite.State().Actors[0].X < 10, $"melee: a step cuts a landed blow's recovery short and the hero walks off ({cut.Action})");

        // A step while the blow is still raised calls it off: walking away never swings the other way. A swing already moving finishes, slowed.
        var still = World(9.7); still.Input(new() { Type = "toggleCombat" }); Strike(still, "slash", 11.2, 30); Steps(still, 30);
        var back = World(9.7); back.Input(new() { Type = "toggleCombat" }); Strike(back, "slash", 11.2, 30); Steps(back, 3); back.Input(new() { Type = "moveTo", X = 7, Z = 30 });
        var dropped = back.State().Actors[0].Action; Steps(back, 6); var during = back.State().Actors[0].X; Steps(back, 24);
        check(Same(Hp(still, "d1"), 1000 - 10 * might) && Hp(back, "d1") == 1000 && dropped == "idle", $"melee: a step while the blow is raised calls it off ({dropped})");
        check(Math.Abs(during - (9.7 - 5 * pace * 6 / 30.0)) < .02, $"melee: once the blow is called off the hero walks at full speed (x {during:0.00})");
        var swinging = World(9.7); swinging.Input(new() { Type = "toggleCombat" }); Strike(swinging, "slash", 11.2, 30);
        for (var i = 0; i < 60 && swinging.State().Actors[0].Action != "active"; i++) swinging.Step();
        var from = swinging.State().Actors[0].X; swinging.Input(new() { Type = "moveTo", X = 7, Z = 30 }); swinging.Step(); var moved = from - swinging.State().Actors[0].X;
        check(swinging.State().Actors[0].Action is "active" or "recovery" && moved > 0 && moved < 5 / 30.0 * .5, $"melee: a swing already moving is not called off by a step, only slowed ({moved:0.000})");

        // Which blows are heavy goes by their number: and an armed enemy has two of them: these scenes need an ordinary slash.
        var plainSerial = Enumerable.Range(100, 50).First(s =>
        {
            var w = World(57, 30, s); var seen = false;
            for (var i = 0; i < 600; i++) { w.StepPart(); var act = w.State().Actors.Single(a => a.Id == "bandit"); if (act.Heavy == true) return false; if (act.Action == "active") { seen = act.AttackId == "slash"; break; } }
            return seen;
        });
        // An enemy's blow: standing still costs health, stepping out during its windup does not.
        GameWorld Duel(string enemy, bool dodge, double dx, double dz)
        {
            var w = enemy == "bandit" ? World(57, 30, plainSerial) : World(117); Steps(w, 1);
            for (var i = 0; i < 300 && w.State().Actors.Single(a => a.Id == enemy).Action != "windup"; i++) w.Step();
            var hero = w.State().Actors[0];
            if (dodge) w.Input(new() { Type = "moveTo", X = hero.X + dx, Z = hero.Z + dz });
            for (var i = 0; i < 30 && w.State().Actors.Single(a => a.Id == enemy).Action != "recovery"; i++) w.Step();
            if (dodge) w.Input(new() { Type = "stop" });
            return w;
        }
        check(Duel("bandit", false, 0, 0).State().Actors[0].Hp < 1000 && Duel("bandit", true, -2.5, 0).State().Actors[0].Hp == 1000,
            $"melee: an enemy's slash lands on a hero who stands and misses one who steps back ({string.Join(" / ", Duel("bandit", true, -2.5, 0).State().Actors.Where(a => a.Id is "player" or "bandit").Select(a => $"{a.X:0.00} {a.Action} {a.Hp}"))})");
        check(Duel("spear", false, 0, 0).State().Actors[0].Hp < 1000 && Duel("spear", true, 0, 2.5).State().Actors[0].Hp == 1000,
            "melee: an enemy's thrust misses a hero who steps aside");
        var into = World(57, 30, plainSerial); Steps(into, 1);
        for (var i = 0; i < 300 && into.State().Actors.Single(a => a.Id == "bandit").Action != "windup"; i++) into.Step();
        var at = into.State().Actors[0]; into.Input(new() { Type = "moveTo", X = at.X - 1.2, Z = at.Z }); Steps(into, 4); into.Input(new() { Type = "moveTo", X = at.X, Z = at.Z });
        for (var i = 0; i < 30 && into.State().Actors.Single(a => a.Id == "bandit").Action != "recovery"; i++) into.Step();
        check(into.State().Actors[0].Hp < 1000, "melee: walking back into the blade while it is active is a hit");

        // Guard on one button: a guard raised just before the blade parries it, one held longer blocks half of it, one facing away does nothing.
        GameWorld Guarded(double raiseAt, bool away)
        {
            var w = World(57, 30, plainSerial); Steps(w, 1);
            for (var i = 0; i < 300 && w.State().Actors.Single(a => a.Id == "bandit").Action != "windup"; i++) w.Step();
            while (w.State().Actors.Single(a => a.Id == "bandit") is { Action: "windup" } b && b.ActionTime < raiseAt) w.Step();
            var bandit = w.State().Actors.Single(a => a.Id == "bandit"); var hero = w.State().Actors[0];
            w.Input(new() { Type = "toggleCombat" });
            w.Input(new() { Type = "guard", X = away ? hero.X - 5 : bandit.X, Z = bandit.Z });
            for (var i = 0; i < 30 && w.State().Actors.Single(a => a.Id == "bandit").Action is "windup" or "active"; i++) w.Step();
            return w;
        }
        var parried = Guarded(.27, false); var blocked = Guarded(0, false); var facedAway = Guarded(0, true);
        check(Hp(parried, "player") == 1000 && parried.State().Actors.Single(a => a.Id == "bandit").Action == "stagger" && parried.State().Log.Any(e => e.Kind == "parry"),
            $"melee: a guard raised just before the blade parries it: no harm, the striker is thrown off balance ({Hp(parried, "player")}, {parried.State().Actors.Single(a => a.Id == "bandit").Action})");
        check(Hp(blocked, "player") == 995 && blocked.State().Log.Any(e => e.Kind == "block"), $"melee: a guard held up blocks half a blow from the front ({Hp(blocked, "player")})");
        check(Hp(facedAway, "player") == 990, $"melee: a guard turned away does not stop a blow from behind ({Hp(facedAway, "player")})");
        // The answer to a blow: read from the same events, at once, and gone in a moment.
        CombatFeel Felt(GameWorldState end)
        {
            var seen = new CombatFeel(); seen.Read(end with { Log = [] }, 10); seen.Read(end, 10); return seen;
        }
        ActorState Who(GameWorld w, string id) => w.State().Actors.Single(a => a.Id == id);
        var byParry = Felt(parried.State()); var byBlock = Felt(blocked.State()); var byWound = Felt(facedAway.State());
        check(parried.State().Log.Single(e => e.Kind == "parry") is { SourceId: "bandit", TargetId: "player" } && byParry.Marks(10).Single(m => m.Kind != "dust").Kind == "parry" && !byParry.Drops(10).Any()
            && byParry.PoseOf(Who(parried, "player"), 10).Recoil < 0 && Math.Abs(byParry.PoseOf(Who(parried, "bandit") with { ActionTime = 0 }, 10).Lean) > .2,
            "feel: a parry flashes in the same frame, throws the guard out and rocks the striker, no blood");
        check(byBlock.Marks(10).Single(m => m.Kind != "dust").Kind == "block" && !byBlock.Drops(10).Any() && byBlock.PoseOf(Who(blocked, "player"), 10) is { Recoil: > .1, Hurt: > 0 and < .5 },
            "feel: a block knocks the guard back, what came through is a faint flush without blood");
        var bled = byWound.Drops(10).Count(); var wounded = byWound.PoseOf(Who(facedAway, "player"), 10);
        check(byWound.Marks(10).Single(m => m.Kind != "dust").Kind == "hit" && bled >= 3 && wounded is { Hurt: 1 } && Math.Abs(wounded.Lean) > .1, $"feel: a wound flushes, bends the body and bleeds at once ({bled} drops)");
        var shakes = Enumerable.Range(0, 60).Select(i => byWound.ShakeAt(10 + i * .005)).Select(s => Math.Sqrt(s.X * s.X + s.Z * s.Z)).ToList();
        check(shakes.Max() is > 0 and <= CombatFeel.MaxShake && shakes[^1] == 0, $"feel: the picture shakes no more than {CombatFeel.MaxShake * 100:0} cm and stands still after it");
        var idle = Who(facedAway, "player") with { Action = "idle" };
        check(byWound.PoseOf(idle, 11) == new CombatFeel.Pose(0, 0, 0) && !byWound.Marks(11).Any() && byWound.Spots(11.5).Count() == bled && !byWound.Spots(30).Any(), "feel: a second later the body is still, the drops lie on the ground and then fade");
        var late = new CombatFeel(); late.Read(facedAway.State(), 10); var twice = Felt(facedAway.State()); twice.Read(facedAway.State(), 10);
        check(!late.Marks(10).Any() && twice.Drops(10).Count() == bled, "feel: old blows are not shown when a game is opened, and no blow is shown twice");
        var tap = World(); tap.Input(new() { Type = "toggleCombat" }); tap.Input(new() { Type = "guard", X = 12, Z = 30 }); tap.Input(new() { Type = "unguard" }); Steps(tap, 7);
        var open = tap.State().Actors[0].Action; Strike(tap, "slash", 11.2, 30); var after = tap.State().Actors[0].Action;
        var held = World(); held.Input(new() { Type = "toggleCombat" }); held.Input(new() { Type = "guard", X = 12, Z = 30 }); Steps(held, 15); held.Input(new() { Type = "unguard" });
        check(open == "fumble" && after == "fumble" && held.State().Actors[0].Action == "idle", $"melee: a parry that met nothing leaves a moment open; a block let go ends at once ({open}, {after})");
        var busy = World(); busy.Input(new() { Type = "toggleCombat" }); busy.Input(new() { Type = "attack", TargetId = "d1" });
        for (var i = 0; i < 200 && busy.State().Actors[0].Action != "active"; i++) busy.Step();
        busy.Input(new() { Type = "guard", X = 12, Z = 30 }); var midSwing = busy.State().Actors[0].Action; Steps(busy, 15);
        check(midSwing == "active" && busy.State().Actors[0].Action == "guard" && busy.State().Actors[0].Order == "none",
            $"melee: the guard asked for mid-swing goes up when the swing is done and stops the attack order ({busy.State().Actors[0].Action})");
        var sparred = World(148.8, 30); sparred.Input(new() { Type = "toggleCombat" });
        for (var i = 0; i < 12; i++) { sparred.Input(new() { Type = "attack", TargetId = "sparring" }); Steps(sparred, 25); }
        check(sparred.State().Log.Any(e => e.Kind == "block") && sparred.State().Log.Any(e => e.Kind == "hit" && e.Text.Contains("→ sparring")),
            "melee: an armed enemy blocks some of the hero's blows, not all");

        // Time: walking and blows go in halves of a tick, an order is answered in the first of them, the rest of the world keeps its tick.
        var prompt = World(); var stood = prompt.State().Actors[0]; prompt.Input(new() { Type = "moveTo", X = stood.X - 5, Z = stood.Z }); var over = prompt.StepPart(); var set = prompt.State().Actors[0];
        check(!over && set.X < stood.X && prompt.StepPart() && prompt.Tick == 1, $"time: an order is answered within {GameWorld.PartSeconds * 1000:0} ms, two parts are one tick");
        var timed = World(); timed.Input(new() { Type = "toggleCombat" }); Strike(timed, "slash", 8, 30); var parts = 0; // Into the air: nothing holds the blade.
        while (parts < 200 && timed.State().Actors[0].Action != "idle") { timed.StepPart(); parts++; }
        var asked = Slash; var asks = (asked.WindupMs + asked.ActiveMs + asked.RecoveryMs) / 1000 / pace;
        check(Math.Abs(parts * GameWorld.PartSeconds - asks) <= GameWorld.PartSeconds + 1e-9, $"time: a blow lasts what its phases say, {asks * 1000:0} ms, not whole steps for each ({parts * GameWorld.PartSeconds * 1000:0} ms)");
        // What is shown between steps: even walking from uneven steps, never back; a blow's clock runs on to the very moment.
        var walker = World(); walker.Input(new() { Type = "moveTo", X = walker.State().Actors[0].X - 8, Z = walker.State().Actors[0].Z }); var view = new MotionView(); double clock = 0, dueAt = 0; var places = new List<double>(); var stepNo = 0;
        var newestShown = walker.State();
        for (var i = 0; i < 200; i++)
        {
            clock = i / 144.0;
            // Every third step comes 5 ms late.
            while (stepNo * GameWorld.PartSeconds + (stepNo % 3 == 0 ? .005 : 0) <= clock) { dueAt = stepNo * GameWorld.PartSeconds; walker.StepPart(); newestShown = walker.State(); stepNo++; }
            places.Add(view.Show(newestShown, dueAt, clock, .005).Actors[0].X);
        }
        var moves = places.Zip(places.Skip(1), (l, r) => l - r).Skip(20).ToList();
        check(moves.Min() > 0 && moves.Max() < moves.Average() * 1.05, $"time: uneven steps are shown as even walking ({moves.Min() * 1000:0.0}–{moves.Max() * 1000:0.0} mm a frame)");
        var swing = World(); swing.Input(new() { Type = "toggleCombat" }); Strike(swing, "slash", 11.2, 30); swing.StepPart(); var raw = swing.State(); var shown = new MotionView().Show(raw, 1, 1.01);
        check(raw.Actors[0].Action == "windup" && Math.Abs(shown.Actors[0].ActionTime - raw.Actors[0].ActionTime - .01) < 1e-9, "time: a blow is shown from the newest step, its clock carried on to this moment");
        var leap = new MotionView(); leap.Show(raw, 1, 1); var far = raw with { Actors = [raw.Actors[0] with { X = raw.Actors[0].X + 30 }, .. raw.Actors.Skip(1)] };
        check(leap.Show(far, 1 + GameWorld.PartSeconds, 1 + GameWorld.PartSeconds * 1.5).Actors[0].X == far.Actors[0].X, "time: who is put somewhere else is shown there at once, not flying over");

        // A crowd far away costs nothing; the same inputs give the same world.
        var crowd = World(); crowd.Input(new() { Type = "toggleCombat" }); Strike(crowd, "slash", 11.2, 30); var most = 0;
        for (var i = 0; i < 20; i++) { crowd.Step(); most = Math.Max(most, (int)crowd.MeleeCounters.Candidates); }
        check(most is > 0 and <= 4, $"melee: a blade tests only the bodies near it, not the crowd of 40 nearby ({most} at most)");
        var a1 = World(); var a2 = World();
        foreach (var w in new[] { a1, a2 }) { w.Input(new() { Type = "toggleCombat" }); Strike(w, "slash", 12, 31); w.Input(new() { Type = "moveTo", X = 12, Z = 29 }); Steps(w, 40); }
        check(ContractJson.Write(a1.State()) == ContractJson.Write(a2.State()), "melee: the same inputs give exactly the same world");
        var mid = World(); mid.Input(new() { Type = "toggleCombat" }); Strike(mid, "thrust", 11.2, 30); Steps(mid, 10);
        var saved = GameWorld.Restore(project, mid.State(), mid.Tick);
        check(mid.State().Actors[0].AttackId == "thrust" && saved.State().Actors[0].AttackId == "thrust", "melee: a blow under way survives a save");
        Weight(World, Strike, check, pace, project);
    }

    /// <summary>The weight of a blow: the arm has its pace whatever is clicked, the blade stays in what it met, a guard throws it back.</summary>
    static void Weight(Func<double, double, long, GameWorld> world, Action<GameWorld, string, double, double> strike, Action<bool, string> check, double pace, ProjectDocument project)
    {
        const double part = GameWorld.PartSeconds; var whole = (Slash.WindupMs + Slash.ActiveMs + Slash.RecoveryMs) / 1000 / pace;
        static ActorState Hero(GameWorld w) => w.State().Actors[0];
        // The trick: a click on the ground after every hit, then on the enemy again.
        double Between(bool tricky)
        {
            var w = world(10, 30, 0); w.Input(new() { Type = "toggleCombat" }); w.Input(new() { Type = "attack", TargetId = "d1" }); var starts = new List<double>(); long last = 0; var skipped = 0L;
            for (var i = 0; i < 6 / part; i++)
            {
                w.StepPart(); var h = Hero(w); if (h.Action == "active" && h.ActionId != last) { last = h.ActionId; starts.Add(i * part); }
                if (tricky && h.Action == "recovery" && skipped != last) { skipped = last; w.Input(new() { Type = "moveTo", X = h.X, Z = h.Z }); w.Input(new() { Type = "attack", TargetId = "d1" }); }
            }
            return starts.Zip(starts.Skip(1), (a, b) => b - a).Min();
        }
        double honest = Between(false), sly = Between(true);
        check(sly >= whole - 2 * part && honest >= whole - 2 * part, $"weight: blows come no closer than the weapon allows, {whole:0.00} s; clicking the ground between them wins nothing ({honest:0.00} and {sly:0.00} s)");

        // The blade stays in the body it cut, once a blow, and the picture knows it.
        (double Stay, int Hits) Stay(double x) { var w = world(10, 30, 0); w.Input(new() { Type = "toggleCombat" }); strike(w, "slash", x, 30); var n = 0; for (var i = 0; i < 2 / part; i++) { w.StepPart(); if (Hero(w).Stuck is not null) n++; } return (n * part, w.State().Log.Count(e => e.Kind == "hit")); }
        var met = Stay(11.2); var air = Stay(8);
        check(met.Hits == 2 && Math.Abs(met.Stay - GameWorld.BiteSeconds) <= 2 * part && air is { Stay: 0, Hits: 0 }, $"weight: the blade stays {met.Stay * 1000:0} ms in the first of two bodies, not at all in the air");

        // A guard throws the blow back.
        GameWorld Facing(string action, double time, bool guard)
        {
            var w = world(148.8, 30, 0); w.Input(new() { Type = "toggleCombat" }); var s = w.State(); var i = s.Actors.FindIndex(a => a.Id == "sparring");
            s.Actors[i] = s.Actors[i] with { X = 150, Z = 30, FacingX = -1, FacingZ = 0, AttackFacingX = -1, AttackFacingZ = 0, Action = action, ActionTime = time, AttackId = guard ? null : "slash", ActionId = 900 };
            return GameWorld.Restore(project, s, w.Tick);
        }
        var blocked = Facing("guard", .5, true); strike(blocked, "slash", 150, 30); ActorState? thrown = null; for (var i = 0; i < 1 / part && thrown is null; i++) { blocked.StepPart(); if (Hero(blocked).StoppedAt is not null) thrown = Hero(blocked); }
        check(thrown is { Action: "recovery", StoppedAt: > 0 and < 1 } && blocked.State().Log.Any(e => e.Kind == "block"), $"weight: a blow met by a guard goes no further and springs back ({thrown?.StoppedAt:0.00} of its way)");
        // A heavy blow beats down a weapon being raised, an ordinary one does not.
        string After(bool heavy)
        {
            var w = Facing("windup", 0, false); var s = w.State(); s.Actors[0] = s.Actors[0] with { Action = "active", ActionTime = 0, AttackId = "slash", ActionId = 901, FacingX = 1, FacingZ = 0, AttackFacingX = 1, AttackFacingZ = 0, Heavy = heavy ? true : null };
            w = GameWorld.Restore(project, s, w.Tick); for (var i = 0; i < 1 / part && !w.State().Log.Any(e => e.Kind == "hit"); i++) w.StepPart(); return w.State().Actors.Single(a => a.Id == "sparring").Action;
        }
        string hard = After(true), light = After(false); check(hard == "stagger" && light == "windup", $"weight: a heavy blow beats down a weapon being raised ({hard}), an ordinary one does not ({light})");
        // Struck and gone: the quick step leaves the recovery at once, and the arm still needs its time.
        var gone = world(10, 30, 0); gone.Input(new() { Type = "toggleCombat" }); strike(gone, "slash", 11.2, 30); for (var i = 0; i < 2 / part && Hero(gone).Action != "recovery"; i++) gone.StepPart();
        gone.Input(new() { Type = "dodge", X = 5, Z = 30 }); gone.StepPart(); var left = gone.Stepping; strike(gone, "slash", 11.2, 30); check(left && Hero(gone).Action == "idle", "weight: after a hit one may step out at once, but not strike again sooner");
    }
}
