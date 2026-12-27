using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;

/// <summary>Armed enemies fight with sense: they step back, answer a miss, go round a guard and take turns.</summary>
static class TacticsChecks
{
    public static void Run(Action<bool, string> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "theend-tactics-" + Guid.NewGuid().ToString("N"));
        try { Fights(root, check); }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
    static EditOperation Op(string type) => new() { Type = type, Name = null, Width = null, Depth = null, AssetId = null };
    static void Fights(string root, Action<bool, string> check)
    {
        var repository = new ProjectRepository(root); var project = repository.Create(new() { Name = "Ристалище", Width = 300, Depth = 60 }).Project;
        var marker = repository.ImportMarker(project.Id, "arena"); var art = repository.ImportMarker(project.Id, "enemy");
        var fists = new AttackProfile { Damage = 3, Range = 1.2, ArcDegrees = 90, WindupMs = 300, ActiveMs = 120, RecoveryMs = 300 };
        var slash = new AttackDefinition { Id = "slash", Type = "slash", Damage = 5, WindupMs = 300, ActiveMs = 130, RecoveryMs = 260, Reach = 1.9, ArcFrom = -60, ArcTo = 60, MaxTargets = 3 };
        CharacterDefinition Person(string id, string role, double aggro, string? weapon = null) => new() { Id = id, Name = id, Role = role, MaxHp = role == "player" ? 5000 - HeroRules.HpPerConstitution * HeroRules.StartStat : 5000, Armor = 0, MoveSpeed = 2.6, AggroRadius = aggro, RewardGold = 0, RewardXp = 0, Attack = fists, WeaponItemId = weapon };
        WorldPlacement Place(string id, string kind, double x, double z, string? who) => new() { Id = id, AssetId = kind == "spawn" ? marker.Id : art.Id, SpaceId = "world-main", X = x, Z = z, Width = 2, Height = 2, Rotation = 0, Kind = kind, Name = id, Overrides = who is null ? null : new() { Links = new() { DefinitionId = who } } };
        var current = repository.Open(project.Id).Project;
        var made = repository.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = current.Id, ExpectedRevision = current.Revision, Type = "editor.batch", Operations = [
            Op("item.upsert") with { Item = new() { Id = "sword", Name = "Меч", Kind = "weapon", Price = 1, Slot = "mainHand", Attacks = [slash] } },
            Op("item.upsert") with { Item = new() { Id = "bow", Name = "Лук", Kind = "weapon", Price = 1, Slot = "mainHand", TwoHanded = true, Attacks = [slash with { Id = "shot", Type = "shot", Reach = 10, Speed = 20 }] } },
            Op("character.upsert") with { Character = Person("archer", "hostile", 12, "bow") },
            Op("character.upsert") with { Character = Person("hero", "player", 0) }, Op("character.upsert") with { Character = Person("fighter", "hostile", 12, "sword") }, Op("character.upsert") with { Character = Person("brute", "hostile", 12) },
            Op("gameplay.set") with { Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = ["sword"] } },
            Op("object.place") with { Placement = Place("spawn", "spawn", 10, 30, null) }, Op("character.upsert") with { Character = Person("calm", "hostile", 0, "sword") }, Op("object.place") with { Placement = Place("calm", "npc", 15, 30, "calm") }, Op("object.place") with { Placement = Place("one", "npc", 50, 30, "fighter") },
            .. Enumerable.Range(0, 3).Select(i => Op("object.place") with { Placement = Place("three-" + i, "npc", 120, 29 + i, "fighter") }), Op("object.place") with { Placement = Place("brute", "npc", 200, 30, "brute") }, Op("object.place") with { Placement = Place("archer", "npc", 252, 30, "archer") },
            Op("object.place") with { Placement = Place("wall", "object", 248, 30, null) with { Overrides = new() { Physics = new() { Shape = "box", Solid = true, Width = .6, Depth = 3, Radius = 1 } } } }] });
        check(made.Result.Accepted, "tactics: fighters are saved"); project = repository.Open(project.Id).Project;
        GameWorld World(double x)
        {
            var world = new GameWorld(project); var state = world.State(); state.Actors[0] = state.Actors[0] with { X = x, HomeX = x };
            var made = GameWorld.Restore(project, state.Alerted(), 0); made.Input(new() { Type = "toggleCombat" }); return made;
        }
        static double Far(ActorState a, ActorState b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

        // One against a hero who only stands: it strikes, but goes out of reach between its blows.
        List<string> Duel()
        {
            var w = World(46); var seen = new List<string>(); long blow = 0; var away = false;
            for (var i = 0; i < 1200; i++)
            {
                w.StepPart(); var s = w.State(); var foe = s.Actors.Single(a => a.Id == "one");
                if (foe.Action == "windup" && foe.ActionId != blow) { if (blow > 0) seen.Add(away ? "again after stepping back" : "at once"); blow = foe.ActionId; away = false; }
                if (Far(foe, s.Actors[0]) > 2.5) away = true;
            }
            return seen;
        }
        var duel = Duel(); int apart = duel.Count(d => d != "at once");
        check(duel.Count >= 7 && apart >= duel.Count * .4 && apart < duel.Count && duel.SequenceEqual(Duel()), $"tactics: in 20 s a fighter strikes {duel.Count + 1} times, stepping out of reach before {apart} of them, the same in every replay");

        // Rolls of blows in a row are not alike: no long runs of one answer, whoever asks.
        int longest = 0, yes = 0; for (var who = 0; who < 50; who++) { var run = 0; for (var n = 1; n <= 200; n++) if (GameWorld.Chance(n, who * 7919, 1) < 65) { yes++; run = 0; } else longest = Math.Max(longest, ++run); }
        check(yes is > 6300 and < 6700 && longest <= 11, $"tactics: chances fall as they should, {yes / 100.0:0.0}% of 65%, the longest run without a step back {longest} in 10 000 blows");

        // A miss is answered: the fighter that waited out of reach comes in while the hero recovers.
        int Answer(bool miss)
        {
            var w = World(46); for (var i = 0; i < 1500; i++)
            {
                w.StepPart(); var s = w.State(); var foe = s.Actors.Single(a => a.Id == "one"); if (i < 120 || foe.Action != "idle" || Far(foe, s.Actors[0]) < 2.5) continue;
                if (miss) w.Input(new() { Type = "strike", AttackId = "slash", X = s.Actors[0].X * 2 - foe.X, Z = s.Actors[0].Z * 2 - foe.Z });
                for (var n = 0; n < 240; n++) { w.StepPart(); if (w.State().Actors.Single(a => a.Id == "one").Action == "windup") return n; }
                return 240;
            }
            return -1;
        }
        var answered = Answer(true); var unhurried = Answer(false);
        check(answered is > 0 and < 80 && answered < unhurried, $"tactics: a miss is answered, its blow begins {answered * GameWorld.PartSeconds:0.00} s after the hero starts swinging at nothing, {unhurried * GameWorld.PartSeconds:0.00} s when it gives no such chance");

        // A guard kept up in one direction is walked round or beaten through, not struck at for ever.
        var hide = World(46); hide.Input(new() { Type = "guard", X = 50, Z = 30 }); int hurt = 0, blocked = 0; var widest = 0.0;
        for (var i = 0; i < 1500; i++)
        {
            hide.StepPart(); var s = hide.State(); var foe = s.Actors.Single(a => a.Id == "one"); var h = s.Actors[0];
            if (h.Action == "idle") hide.Input(new() { Type = "guard", X = h.X + 4, Z = h.Z });
            if (Far(foe, h) < 3) widest = Math.Max(widest, Math.Acos(Math.Clamp((foe.X - h.X) / Far(foe, h), -1, 1)) * 180 / Math.PI);
            blocked = Math.Max(blocked, s.Log.Count(e => e.Kind == "block")); hurt = Math.Max(hurt, s.Log.Count(e => e.Kind is "hit" or "break" && e.TargetId == "player" && e.Amount is null or >= 4.9));
        }
        check(widest > GameWorld.GuardArc && hurt > blocked, $"tactics: a guard that never turns is walked round ({widest:0}° from its middle)");

        // Of three, one strikes at a time and the others take the other sides.
        var crowd = World(116); int most = 0, blows = 0; var struck = new HashSet<string>(); var spread = 0.0; var samples = 0; var known = new HashSet<long>();
        for (var i = 0; i < 1500; i++)
        {
            crowd.StepPart(); var s = crowd.State(); var foes = s.Actors.Where(a => a.Id.StartsWith("three", StringComparison.Ordinal)).ToList(); var h = s.Actors[0];
            most = Math.Max(most, foes.Count(f => f.Action is "windup" or "active")); foreach (var f in foes) if (f.Action == "windup" && known.Add(f.ActionId)) { blows++; struck.Add(f.Id); }
            if (i < 600) continue;
            var angles = foes.Select(f => Math.Atan2(f.Z - h.Z, f.X - h.X)).Order().ToList(); var gap = Math.Max(angles[0] + 2 * Math.PI - angles[2], Math.Max(angles[1] - angles[0], angles[2] - angles[1])); spread += 360 - gap * 180 / Math.PI; samples++;
        }
        check(most == 1 && struck.Count == 3 && blows >= 8 && spread / samples > 120, $"tactics: three take turns ({blows} blows, never two at once, all three struck) and stand round the hero ({spread / samples:0}° between the outer ones)");
        check(GameWorld.StrikersAllowed(3) == 1 && GameWorld.StrikersAllowed(5) == 2 && GameWorld.StrikersAllowed(20) == 3, "tactics: a crowd strikes by two and three");

        // An archer whose enemy stands behind a wall goes sideways to where it sees it, and does not walk up to it.
        var cover = World(244); var shotFrom = 0.0; var shotAt = 0; for (var i = 0; i < 900 && shotFrom == 0; i++) { cover.StepPart(); var s = cover.State(); if (s.Effects.Any(e => e.Kind == "arrow")) { shotFrom = Far(s.Actors.Single(a => a.Id == "archer"), s.Actors[0]); shotAt = i; } }
        for (var i = 0; i < 120; i++) cover.StepPart();
        check(shotFrom > 6.5 && cover.State().Actors[0].Hp < 5000, $"tactics: an archer finds a place to shoot past a wall, {shotFrom:0.0} m away, after {shotAt * GameWorld.PartSeconds:0.0} s, and hits");

        // One who only answered a blow is done when it has won: the hero comes back near it and is left alone; struck again, it answers again.
        var lost = World(13.4).State(); lost.Actors[0] = lost.Actors[0] with { Hp = 4 }; var beaten = GameWorld.Restore(project, lost with { CombatMode = true }, 0);
        void Hit() => beaten.Input(new() { Type = "strike", AttackId = "slash", X = beaten.State().Actors.Single(a => a.Id == "calm").X, Z = beaten.State().Actors.Single(a => a.Id == "calm").Z });
        Hit(); var fell = false; for (var i = 0; i < 1200 && !fell; i++) { beaten.StepPart(); fell = beaten.State().Actors[0].Action == "dead" || beaten.State().Actors[0].Hp > 100; }
        for (var i = 0; i < 1500; i++) beaten.StepPart(); var after = beaten.State(); var quiet = after.Actors.Single(a => a.Id == "calm");
        check(fell && after.Actors[0].Action != "dead" && after.Actors[0].Hp == after.Actors[0].MaxHp && Far(quiet, after.Actors[0]) < 12 && Math.Abs(quiet.X - quiet.HomeX) < .5, $"tactics: after its win a fighter goes home and leaves the hero alone ({Far(quiet, after.Actors[0]):0.0} m away)");
        beaten.Input(new() { Type = "moveTo", X = 13.4, Z = 30 }); for (var i = 0; i < 200; i++) beaten.StepPart(); if (!beaten.CombatMode) beaten.Input(new() { Type = "toggleCombat" }); Hit(); for (var i = 0; i < 300; i++) beaten.StepPart();
        check(beaten.State().Actors[0].Hp < 5000, "tactics: struck again, it answers again");

        // Bare hands go straight for their enemy, as before.
        var brute = World(197); var gone = 0; var met = false;
        for (var i = 0; i < 600; i++) { brute.StepPart(); var s = brute.State(); var d = Far(s.Actors.Single(a => a.Id == "brute"), s.Actors[0]); if (d < 1.5) met = true; else if (met && d > 2) gone++; }
        check(met && gone == 0, "tactics: one without a weapon does not step back");
    }
}
