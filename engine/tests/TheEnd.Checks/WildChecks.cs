using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>The wild: painted land, packs with a leader and pups, hunger, hunting, hungry raids.</summary>
static class WildChecks
{
    private const double Part = GameWorld.PartSeconds, Full = 5040;
    private static List<CellRun> Circle(double x, double z, double radius) => HabitatArea.Paint([], x, z, radius, false, 300, 300);
    private static ProjectDocument World(IEnumerable<HabitatDefinition> habitats, double heroX = 150, double heroZ = 150, BeastNature? nature = null, bool villager = false, bool guard = false, double wolfHp = 45)
    {
        var fists = new AttackProfile { Damage = 10, Range = 1.2, ArcDegrees = 100, WindupMs = 100, ActiveMs = 100, RecoveryMs = 100 };
        var p = new ProjectDocument
        {
            SchemaVersion = 1, Id = "project-wild", Name = "Дикие", Revision = 1, Assets = [], Spaces = [new() { Id = "world-main", Width = 300, Depth = 300, ChunkSize = 64, ReferenceAssetId = null }], Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }], Skills = [],
            Items = [new() { Id = "sword", Name = "Меч", Kind = "weapon", Price = 1, Attack = new() { Damage = 25, Range = 1.8, ArcDegrees = 110, WindupMs = 250, ActiveMs = 120, RecoveryMs = 250 } }],
            Placements = [new() { Id = "spawn", AssetId = "a", SpaceId = "world-main", X = heroX, Z = heroZ, Width = 1, Height = 1, Rotation = 0, Kind = "spawn" }],
            Characters = [new() { Id = "hero", Name = "hero", Role = "player", MaxHp = 5000, Armor = 0, MoveSpeed = 5, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = fists },
                new() { Id = "peasant", Name = "Крестьянин", Role = "neutral", MaxHp = 60, Armor = 0, MoveSpeed = 3, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = fists },
                new() { Id = "guard", Name = "Стражник", Role = "neutral", MaxHp = 200, Armor = 10, MoveSpeed = 4, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = fists, WeaponItemId = "sword" }], Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 }
        };
        WorldPlacement Npc(string id, double x, double z) => new() { Id = "npc-" + id, AssetId = "a", SpaceId = "world-main", X = x, Z = z, Width = 1, Height = 1, Rotation = 0, Kind = "npc", Overrides = new() { Links = new() { DefinitionId = id } } };
        if (villager) p.Placements.Add(Npc("peasant", heroX - 12, heroZ)); if (guard) p.Placements.Add(Npc("guard", heroX - 9, heroZ + 3));
        return p with { Characters = [.. p.Characters, ContentAuthoring.NewWolf(p, "beast:wolf_grey") with { Id = "wolf", MaxHp = wolfHp, Nature = nature ?? new() { Aggression = 0 } }, ContentAuthoring.NewHare(p) with { Id = "hare" }], Habitats = [.. habitats] };
    }
    private static HabitatDefinition Land(string id, string who, long count, double x, double z, double radius, long young = 0, double den = 6) => new() { Id = id, Name = id, Range = Circle(x, z, radius), Den = Circle(x, z, den), Members = [new() { CharacterId = who, Count = count, Young = young }] };
    private static void For(GameWorld w, double seconds, Func<GameWorldState, bool>? until = null) { for (var n = 0; n < seconds / Part; n++) { w.StepPart(); if (until is not null && n % 6 == 0 && until(w.State())) return; } }
    private static GameWorld With(ProjectDocument p, Func<ActorState, ActorState> change, ulong seed = 0, long tick = 0) { var state = new GameWorld(p, seed).State(); return GameWorld.Restore(p, state with { Actors = [.. state.Actors.Select(change)] }, tick, seed); }
    /// <summary>A pack that has made up its mind against the hero.</summary>
    private static GameWorld Angered(ProjectDocument p)
    {
        for (var i = 1; ; i++) { var w = With(p, a => a, tick: i * 41); For(w, 3, s => s.Actors.Any(a => a.QuarryId == GameWorld.PlayerId)); if (i == 30 || w.State().Actors.Any(a => a.QuarryId == GameWorld.PlayerId)) return w; }
    }
    private static double Far(ActorState a, ActorState b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Z - b.Z, 2));
    private static IEnumerable<ActorState> Alive(GameWorldState s, string who) => s.Actors.Where(a => a.CharacterId == who && a.Action != "dead");

    public static void Run(Action<bool, string> check)
    {
        // Side by side: each has its own worlds. What they found is told in order.
        var parts = new Action<Action<bool, string>>[] { Painting, Packs, Territory, Fighting, Hunting, Hungry, Game, Loners, Farm, Theft, Yard, Waits }; var found = parts.Select(_ => new List<(bool, string)>()).ToArray();
        Parallel.For(0, parts.Length, i => parts[i]((ok, name) => found[i].Add((ok, name))));
        foreach (var (ok, name) in found.SelectMany(f => f)) check(ok, name);
    }

    static void Painting(Action<bool, string> check)
    {
        var once = Circle(50, 50, 10); var area = new HabitatArea(once); var two = new HabitatArea(HabitatArea.Paint(once, 62, 50, 10, false, 300, 300)); var hole = new HabitatArea(HabitatArea.Paint(once, 50, 50, 5, true, 300, 300));
        check(area.Contains(50, 50) && area.Contains(58, 50) && !area.Contains(62, 50) && Math.Abs(area.SquareMetres - 314) < 30 && two.Contains(70, 50) && two.Contains(42, 50) && !hole.Contains(50, 50) && hole.Contains(58, 50) && area.Near(63, 50, 4) && !area.Near(70, 50, 4)
            && HabitatArea.Paint(once, 50, 50, 8, false, 300, 300).SequenceEqual(once) && Enumerable.Range(0, (int)area.Cells).All(i => area.At(i) is var (x, z) && area.Contains(x, z)) && Enumerable.Range(0, (int)area.Cells).Select(i => area.At(i)).Distinct().Count() == area.Cells, "habitat: the brush adds and wipes out, every painted square can be chosen");
        var p = World([Land("land", "wolf", 2, 60, 60, 20)]); var plain = p with { Habitats = [] };
        var root = Path.Combine(Path.GetTempPath(), "theend-wild-" + Guid.NewGuid().ToString("N"));
        try
        {
            var repository = new ProjectRepository(root); var made = repository.Create(new() { Name = "Дикие", Width = 300, Depth = 300 }).Project; ProjectDocument Do(params EditOperation[] ops) { repository.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = made.Id, ExpectedRevision = repository.Open(made.Id).Project.Revision, Type = "editor.batch", Operations = [.. ops] }); return repository.Open(made.Id).Project; } EditOperation Op(string type) => new() { Type = type, Name = null, Width = null, Depth = null, AssetId = null };
            var wolf = ContentAuthoring.NewWolf(made, "beast:wolf_grey"); var land = p.Habitats[0] with { Members = [new() { CharacterId = wolf.Id, Count = 2 }] };
            var saved = Do(Op("character.upsert") with { Character = wolf }, Op("habitat.upsert") with { Habitat = land });
            var refused = false; try { refused = Do(Op("character.remove") with { DefinitionId = wolf.Id }).Characters.Any(c => c.Id == wolf.Id); } catch (Exception) { refused = true; }
            var gone = Do(Op("habitat.remove") with { DefinitionId = land.Id });
            check(repository.Open(made.Id).Project.Habitats.Count == 0 && saved.Habitats[0].Range.SequenceEqual(land.Range) && refused && gone.Habitats.Count == 0, "habitat: kept in the project; a wolf who lives there cannot be deleted before it");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        check(GameplayRules.Diagnose(p).Errors.All(e => !e.Message.Contains("Ареал")) && GameplayRules.Diagnose(p with { Habitats = [p.Habitats[0] with { Members = [new() { CharacterId = "nobody", Count = 1 }] }] }).Errors.Any(e => e.Message.Contains("Ареал")), "habitat: an unknown animal is an error");
    }

    static void Packs(Action<bool, string> check)
    {
        var p = World([Land("land", "wolf", 4, 100, 100, 30, 2)]); var w = new GameWorld(p); w.StepPart(); w.StepPart(); var born = w.State(); var wolves = Alive(born, "wolf").ToList(); var pups = wolves.Where(a => a.Growth < 1).ToList();
        check(wolves.Count == 6 && pups.Count == 2 && wolves.Count(a => a.Leader == true) == 1 && pups.All(a => a.MaxHp < 45 && Beasts.SizeOf(a.Growth!.Value, false) < .6) && wolves.All(a => new HabitatArea(p.Habitats[0].Den).Contains(a.HomeX, a.HomeZ)), "pack: four grown and two small ones appear on the spawn land, one of them leads");
        var chief = wolves.Single(a => a.Leader == true); var without = GameWorld.Restore(p, born with { Actors = [.. born.Actors.Select(a => a.Id == chief.Id ? a with { Action = "dead", Hp = 0 } : a)] }, 5); without.StepPart(); without.StepPart();
        check(Alive(without.State(), "wolf").Count(a => a.Leader == true) == 1, "pack: another takes the place of a fallen leader");
        var later = GameWorld.Restore(p, w.State(), 5); For(later, 60); For(w, 60);
        var old = GameWorld.Restore(p, new GameWorld(p with { Habitats = [] }).State(), 5).State();
        check(Alive(later.State(), "wolf").Count() == 6 && Alive(old, "wolf").Count() == 6, "pack: a loaded game has the same six; a game from before the land was painted gets them now");
        // Pups grow in ten days; watched from afar nothing else happens.
        var almost = With(p, a => a.Growth < 1 ? a with { Growth = .97 } : a, tick: 1); For(almost, 60 * 5); check(Alive(almost.State(), "wolf").All(a => a.Growth is null or > .99), "pack: pups grow up");
        // One is lost: with two parents left a litter comes after some days, not at once.
        var few = World([Land("land", "hare", 5, 60, 60, 25)], 200, 200); var start = new GameWorld(few).State(); var hares = start.Actors.Where(a => a.CharacterId == "hare").Take(2).Select(a => a.Id).ToHashSet();
        var fewer = GameWorld.Restore(few, start with { Actors = [.. start.Actors.Where(a => !hares.Contains(a.Id))] }, 1); For(fewer, 30 * 8); var before = Alive(fewer.State(), "hare").Count(); For(fewer, 30 * 3);
        check(before == 3 && Alive(fewer.State(), "hare").Count() == 5 && fewer.State().Actors.Any(a => a.Growth < .1), "herd: hares that were killed are made up for by young ones, not at once and no more than there were");
        var one = GameWorld.Restore(few, start with { Actors = [.. start.Actors.Where(a => a.CharacterId != "hare")] }, 1); For(one, 30 * 60); check(!Alive(one.State(), "hare").Any(), "herd: where all were killed there are none for days");
    }

    static void Territory(Action<bool, string> check)
    {
        // The hero walks on their land; many packs, each decides for itself.
        (int Attacked, int Warned) Try(BeastNature nature, long count, long young, double hunger, int times)
        {
            int attacked = 0, warned = 0;
            Parallel.For(0, times, i =>
            {
                var p = World([Land("land", "wolf", count, 100, 100, 30, young)], 108, 100, nature); var w = With(p, a => a.CharacterId == "wolf" ? a with { Hunger = hunger } : a, tick: 4 * GameWorld.TicksPerHour + i * 977); w.Input(new() { Type = "moveTo", X = 108, Z = 108 }); double low = Full; var snarl = false;
                For(w, 9, s => { low = Math.Min(low, s.Actors[0].Hp); snarl |= s.Actors.Any(a => a.Mood == "snarl"); return low < Full; });
                if (low < Full) Interlocked.Increment(ref attacked); else if (snarl) Interlocked.Increment(ref warned);
            });
            return (attacked, warned);
        }
        var usual = Try(new() { Aggression = 35 }, 3, 0, 5, 40); var mothers = Try(new() { Aggression = 35 }, 3, 2, 5, 40); var hungry = Try(new() { Aggression = 35 }, 3, 0, 90, 40); var lone = Try(new() { Aggression = 35 }, 1, 0, 5, 40);
        check(usual.Attacked is > 1 and < 22 && usual.Attacked + usual.Warned < 40 && usual.Warned > 0, $"land: a fed pack attacks {usual.Attacked} times of 40, warns {usual.Warned}, else lets pass");
        check(mothers.Attacked > usual.Attacked && mothers.Attacked + mothers.Warned >= 38 && hungry.Attacked > usual.Attacked, $"land: with pups they always defend it ({mothers.Attacked} attacks, {mothers.Warned} warnings), hungry ones attack {hungry.Attacked}");
        check(lone.Attacked < usual.Attacked, $"land: a lone wolf is less dangerous ({lone.Attacked})");
        // Whoever runs away is let go beyond their land.
        var run = World([Land("land", "wolf", 3, 100, 100, 20)], 100, 118, new() { Aggression = 100 }); run = run with { Characters = [.. run.Characters.Select(c => c.Id == "hero" ? c with { MoveSpeed = 7 } : c)] };
        var chased = Angered(run); var after = chased.State().Actors.Any(a => a.QuarryId == GameWorld.PlayerId);
        chased.Input(new() { Type = "moveTo", X = 100, Z = 200 }); For(chased, 15); check(after && chased.State().Actors.All(a => a.QuarryId is null) && Alive(chased.State(), "wolf").All(a => a.Z < 150), "land: they do not follow one who has run off their land");
    }

    static void Fighting(Action<bool, string> check)
    {
        var p = World([Land("land", "wolf", 4, 100, 100, 30, 0, 4)], 100, 100, new() { Aggression = 100 }, wolfHp: 4000); var w = Angered(p); double sides = 0; int looks = 0, bites = 0, front = 0, feints = 0, most = 0; Dictionary<string, string> last = []; Dictionary<string, double> close = []; double from = Full;
        For(w, 40, s =>
        {
            var hero = s.Actors[0]; var pack = s.Actors.Skip(1).Where(a => a.QuarryId == hero.Id && Far(a, hero) < 7).ToList(); if (pack.Count < 4) return false;
            var at = pack.Select(a => Math.Atan2(a.Z - hero.Z, a.X - hero.X)).Order().ToList(); var gap = at.Select((a, i) => i + 1 < at.Count ? at[i + 1] - a : at[0] + Math.Tau - a).Max(); looks++; if (gap < Math.PI * 1.05) sides++;
            most = Math.Max(most, pack.Count(a => a.Action is "windup" or "active"));
            foreach (var a in pack)
            {
                if (a.Action == "windup" && last.GetValueOrDefault(a.Id) != "windup") { bites++; close[a.Id] = 99; }
                var d = Far(a, hero); if (a.Action == "idle") { if (d < 2.4 && close.GetValueOrDefault(a.Id, 99) > d) close[a.Id] = d; else if (d > 3 && close.GetValueOrDefault(a.Id, 99) < 2.4) { feints++; close[a.Id] = 99; } }
                last[a.Id] = a.Action; if (a.Leader == true) front++;
            }
            return false;
        });
        check(looks > 50 && sides / looks > .6 && bites > 5 && w.State().Actors[0].Hp < from && most <= 3, $"pack: they stand on all sides of the enemy ({sides / looks:P0} of the time), {bites} bites in 40 s, no more than {most} at once");
        // Half of them fallen: the others leave, unless there are pups to guard.
        bool Leaves(long young)
        {
            var q = World([Land("land", "wolf", 3, 100, 100, 30, young, 4)], 100, 103, new() { Aggression = 100 }, wolfHp: 4000); q = q with { Characters = [.. q.Characters.Select(c => c.Id == "hero" ? c with { Attack = c.Attack with { Range = 6, ArcDegrees = 360 } } : c)] }; var f = Angered(q); For(f, 1);
            var s0 = f.State(); var dead = s0.Actors.Where(a => a.CharacterId == "wolf" && a.Growth is null).Take(2).Select(a => a.Id).ToHashSet();
            var g = GameWorld.Restore(q, s0 with { Actors = [.. s0.Actors.Select(a => dead.Contains(a.Id) ? a with { Hp = .1 } : a)] }, f.Tick); if (!g.CombatMode) g.Input(new() { Type = "toggleCombat" });
            var left = false; For(g, 25, s => { var foe = s.Actors.FirstOrDefault(a => dead.Contains(a.Id) && a.Action != "dead"); if (foe is not null) { if (g.State().Actors[0].Order != "attack") g.Input(new() { Type = "attack", TargetId = foe.Id }); } else left |= s.Actors.Any(a => a.CharacterId == "wolf" && a.Action != "dead" && a.Growth is null && a.QuarryId is null); return left; });
            return left;
        }
        check(Leaves(0) && !Leaves(1), "pack: when half have fallen the rest leave, but not when pups are near");
    }

    static void Hunting(Action<bool, string> check)
    {
        var p = World([Land("wolves", "wolf", 3, 100, 100, 40), Land("hares", "hare", 8, 112, 100, 22, 0, 14)], 130, 130); var w = With(p, a => a.CharacterId == "wolf" ? a with { Hunger = 60 } : a, tick: 1); var fled = false; var ate = false;
        For(w, 90, s => { fled |= Alive(s, "hare").Any(a => a.Moving && s.Actors.Any(o => o.QuarryId == a.Id)); ate |= s.Actors.Any(a => a.Mood == "eat" && a.CharacterId == "wolf"); return false; });
        var hares = Alive(w.State(), "hare").Count(); var hunger = Alive(w.State(), "wolf").Average(a => a.Hunger ?? 0);
        check(fled && ate && hares is >= 5 and < 8 && hunger < GameWorld.HuntAt && w.State().Actors[0].Hp == Full && w.State().GroundPouches.Count == 0, $"hunt: hungry wolves catch hares, eat and stop when full ({8 - hares} eaten, hunger {hunger:0})");
        var sated = With(p, a => a.CharacterId == "wolf" ? a with { Hunger = 5 } : a, tick: 1); For(sated, 60); check(Alive(sated.State(), "hare").Count() == 8, "hunt: full ones leave the hares alone");
        var last = World([Land("wolves", "wolf", 3, 100, 100, 40), Land("hares", "hare", 2, 105, 100, 20) with { Breeds = false }], 130, 130); var kept = With(last, a => a.CharacterId == "wolf" ? a with { Hunger = 80 } : a, tick: 1); For(kept, 60); check(Alive(kept.State(), "hare").Count() == 2, "hunt: the last two are not taken");
        // Far from the hero it is only counted: ten days, both kinds are still there.
        var far = World([Land("wolves", "wolf", 3, 60, 60, 30), Land("hares", "hare", 10, 65, 60, 30)], 280, 280); var long_ = new GameWorld(far); var least = 99; var worst = 0.0; For(long_, 30 * 24 * 5, s => { least = Math.Min(least, Alive(s, "hare").Count()); worst = Math.Max(worst, Alive(s, "wolf").Max(a => a.Hunger ?? 0)); return false; });
        check(Alive(long_.State(), "wolf").Count() == 3 && least >= 2 && worst < GameWorld.RaidAt, $"hunt: five days unseen: never fewer than {least} hares, no wolf hungrier than {worst:0}");
        var scared = World([Land("hares", "hare", 1, 100, 100, 40, 0, 2)], 104, 100); var hare = new GameWorld(scared); For(hare, 3); check(Far(hare.State().Actors[0], hare.State().Actors[1]) > 8, "hare: runs from the hero");
    }

    static void Hungry(Action<bool, string> check)
    {
        // The hares are gone: at night a starving pack comes for people.
        const long Midnight = 15 * GameWorld.TicksPerHour; HabitatDefinition[] empty = [Land("wolves", "wolf", 3, 100, 100, 20), Land("hares", "hare", 6, 100, 100, 20)];
        GameWorld Village(bool guard, double hunger, long wolves = 3)
        {
            var p = World([empty[0] with { Members = [new() { CharacterId = "wolf", Count = wolves }] }, empty[1]], 150, 110, new() { Aggression = 35 }, true, guard); var s = new GameWorld(p).State();
            return GameWorld.Restore(p, s with { Actors = [.. s.Actors.Where(a => a.CharacterId != "hare").Select(a => a.CharacterId == "wolf" ? a with { Hunger = hunger } : a)], WorldClockTicks = null, WorldHour = 23 }, Midnight);
        }
        var raided = Village(false, 92); var hunted = false; double ran = 0; For(raided, 150, s => { var man = s.Actors.First(a => a.CharacterId == "peasant"); hunted |= s.Actors.Any(a => a.QuarryId == man.Id); if (hunted) ran = Math.Max(ran, Math.Abs(man.X - man.HomeX) + Math.Abs(man.Z - man.HomeZ)); return man.Action == "dead"; });
        var hero = raided.State().Actors[0].Hp < Full; check(hunted && ran > 1 || hero, $"hunger: starving wolves leave their land for people (the peasant ran {ran:0} m)");
        var quiet = Village(false, 30); For(quiet, 120); check(quiet.State().Actors[0].Hp == Full && quiet.State().Actors.First(a => a.CharacterId == "peasant").Hp == 60, "hunger: fed ones do not come");
        var guarded = Village(true, 99, 2); var fought = false; For(guarded, 200, s => { fought |= s.Actors.First(a => a.CharacterId == "guard").QuarryId is not null; return fought && Alive(s, "wolf").Any(a => a.Hp < a.MaxHp); });
        check(fought && Alive(guarded.State(), "wolf").Any(a => a.Hp < a.MaxHp) | Alive(guarded.State(), "wolf").Count() < 2, "hunger: a guard with a sword goes for the wolves");
        // Two packs and nothing to eat.
        var war = World([Land("north", "wolf", 4, 100, 80, 20), Land("south", "wolf", 2, 100, 140, 20), Land("hares", "hare", 3, 100, 80, 20)], 150, 110); var ws = new GameWorld(war).State();
        var wars = GameWorld.Restore(war, ws with { Actors = [.. ws.Actors.Where(a => a.CharacterId != "hare").Select(a => a.HabitatId == "north" ? a with { Hunger = 90 } : a)], WorldClockTicks = null, WorldHour = 8 }, 9); var bitten = false;
        For(wars, 150, s => { bitten |= s.Actors.Any(a => a.HabitatId == "south" && a.Hp < a.MaxHp); return bitten; }); check(bitten, "hunger: or they go against another pack");
        var nothing = World([Land("wolves", "wolf", 3, 100, 100, 20)], 150, 110); var calm = With(nothing, a => a.CharacterId == "wolf" ? a with { Hunger = 38 } : a, tick: 1); For(calm, 180); check(Alive(calm.State(), "wolf").All(a => a.Hunger <= GameWorld.NoPreyHunger), "hunger: where the author has given them no prey they do not go mad");
    }

    /// <summary>The world with all the other animals in it, each known by its look: "deer_doe".</summary>
    private static ProjectDocument Zoo(IEnumerable<HabitatDefinition> lands, double x, double z, bool villager = false)
    {
        var p = World(lands, x, z, null, villager); foreach (var (look, _) in Beasts.All.Skip(4)) p = p with { Characters = [.. p.Characters, ContentAuthoring.NewBeast(p, look) with { Id = look["beast:".Length..] }] }; return p;
    }
    static void Game(Action<bool, string> check)
    {
        var pack = Path.Combine(AppContext.BaseDirectory, "asset-packs", Beasts.OtherPack); string[] all = ["idle", "walk", "run", "death", "hurt", "eat", "sleep"];
        var missing = Beasts.Wild.Skip(3).Select(b => Beasts.BeastOf(b.MotionSet)!).SelectMany(b => all.Concat(Beasts.LifeOf(Beasts.KindOf(b)).Timid ? [] : ["attack", "guard"]).Select(a => $"{b}_{a}-right.png")).Where(n => !File.Exists(Path.Combine(pack, n))).ToList();
        check(missing.Count == 0, "beasts: every animal has its movements " + string.Join(", ", missing));
        ActorState Hungry(ActorState a, double hunger) => a.CharacterId is "wolf" or "bear_brown" or "fox_red" ? a with { Hunger = hunger } : a;
        var herd = Zoo([Land("wolves", "wolf", 3, 100, 100, 45), Land("deer", "deer_doe", 4, 118, 100, 30, 0, 8)], 135, 135); var w = With(herd, a => Hungry(a, 60), tick: 1); var ate = false; For(w, 90, s => { ate |= s.Actors.Any(a => a.Mood == "eat" && a.CharacterId == "wolf"); return false; });
        var left = Alive(w.State(), "deer_doe").Count(); check(ate && left is 2 or 3 && Alive(w.State(), "wolf").Average(a => a.Hunger ?? 0) < GameWorld.HuntAt, $"game: a pack brings down a deer and eats it ({left} of 4 left)");
        var one = Zoo([Land("wolves", "wolf", 1, 100, 100, 45), Land("deer", "deer_doe", 4, 110, 100, 30, 0, 8)], 135, 135); var lone = With(one, a => Hungry(a, 60), tick: 1); var tried = false; For(lone, 30, s => tried |= s.Actors.Any(a => a.CharacterId == "wolf" && a.QuarryId is not null)); check(!tried, "game: a lone wolf does not go for a deer");
        var boars = Zoo([Land("wolves", "wolf", 4, 100, 100, 45), Land("boars", "boar_brown", 4, 114, 100, 30, 0, 6)], 135, 135);
        var fed = With(boars, a => Hungry(a, 50), tick: 1); var risked = false; For(fed, 25, s => risked |= s.Actors.Any(a => a.CharacterId == "wolf" && a.QuarryId is not null)); var starved = With(boars, a => Hungry(a, 80), tick: 1); var hurt = false; For(starved, 60, s => hurt |= Alive(s, "wolf").Any(a => a.Hp < a.MaxHp) || Alive(s, "wolf").Count() < 4);
        check(!risked && hurt, "game: only very hungry wolves try a boar, and it fights back");
        var stag = Zoo([Land("deer", "deer_stag", 1, 100, 100, 40, 0, 2)], 100, 101.5); stag = stag with { Characters = [.. stag.Characters.Select(c => c.Id == "deer_stag" ? c with { MoveSpeed = .5 } : c)] }; var s0 = new GameWorld(stag).State(); var horned = GameWorld.Restore(stag, s0 with { Actors = [.. s0.Actors.Select(a => a.CharacterId == "deer_stag" ? a with { X = 100, Z = 100.4, Hp = 60 } : a)] }, 1);
        if (!horned.CombatMode) horned.Input(new() { Type = "toggleCombat" }); horned.Input(new() { Type = "attack", TargetId = s0.Actors[1].Id }); For(horned, 6, s => s.Actors[0].Hp < Full); check(horned.State().Actors[0].Hp < Full, "game: a stag that is caught meets one with its horns");
        var herdFlees = Zoo([Land("deer", "deer_doe", 4, 100, 100, 50, 0, 4)], 108, 100); var away = new GameWorld(herdFlees); For(away, 4); var state = away.State(); check(state.Actors.Skip(1).All(a => Far(a, state.Actors[0]) > 9), "game: the herd runs from the hero");
    }
    /// <summary>Those of a farm: drawn from their own pack, in nobody's way, and used to people.</summary>
    static void Farm(Action<bool, string> check)
    {
        var pack = Path.Combine(AppContext.BaseDirectory, "asset-packs", Beasts.FarmPack); var looks = Beasts.Farm.Select(b => Beasts.BeastOf(b.MotionSet)!).ToList();
        using var manifest = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(Path.Combine(pack, "manifest.json")));
        var known = manifest.RootElement.GetProperty("animations").EnumerateArray().ToDictionary(a => a.GetProperty("id").GetString()!, a => a.GetProperty("directions").GetProperty("right").GetString()!);
        check(looks.Count == 7 && looks.All(b => Beasts.PackOf(b) == Beasts.FarmPack && known.TryGetValue(b + "_idle", out var file) && File.Exists(Path.Combine(pack, file))), "farm: all seven have their standing picture in the game");
        var lacks = looks.SelectMany(b => new[] { "walk", "run", "death" }.Where(a => !known.TryGetValue($"{b}_{a}", out var file) || !File.Exists(Path.Combine(pack, file))).Select(a => $"{b}_{a}")).ToList(); check(lacks.Count == 0, "farm: all seven can walk, run and die " + string.Join(", ", lacks));
        var yard = Zoo([.. looks.Select((b, i) => Land(b, b, 1, 90 + i * 4, 100, 8, 0, 2)), Land("wolves", "wolf", 3, 100, 112, 30)], 100, 103); var w = With(yard, a => a.CharacterId == "wolf" ? a with { Hunger = 90 } : a, tick: 1);
        var before = w.State().Actors.Where(a => looks.Contains(a.CharacterId)).ToDictionary(a => a.Id); var walked = new HashSet<string>(); For(w, 90, s => { foreach (var a in s.Actors) if (before.ContainsKey(a.Id) && a.Moving) walked.Add(a.CharacterId); return false; });
        var after = w.State().Actors.Where(a => before.ContainsKey(a.Id)).ToList(); check(before.Count == 7 && after.Count == 7 && after.All(a => a.Team == "neutral" && a.Hp == before[a.Id].Hp && a.LootItemsNone(yard)), "farm: hungry wolves leave them alone, and they carry nothing"); check(walked.Count == 7, $"farm: they stroll about their yard ({string.Join(", ", walked)})");
        var one = Zoo([Land("cows", "cow_spotted", 1, 100, 100, 8, 0, 1)], 100, 101.5); var cow = new GameWorld(one); var id = cow.State().Actors[1].Id; cow.Input(new() { Type = "interact", TargetId = id }); For(cow, 4); var s0 = cow.State(); check(s0.ActiveDialogue is null && Far(s0.Actors[0], s0.Actors[1]) < 6, "farm: a cow does not run from the hero, nor talk");
        var born = new GameWorld(one).State(); var struck = GameWorld.Restore(one, born with { Actors = [.. born.Actors.Select(a => a.Id == id ? a with { X = 100, Z = 100.5 } : a)] }, 1); if (!struck.CombatMode) struck.Input(new() { Type = "toggleCombat" }); struck.Input(new() { Type = "attack", TargetId = id }); For(struck, 4, s => s.Actors[1].Hp < s.Actors[1].MaxHp); struck.Input(new() { Type = "stop" }); For(struck, 4); var s1 = struck.State();
        check(s1.Actors[1].Hp < s1.Actors[1].MaxHp && Far(s1.Actors[0], s1.Actors[1]) > 2, $"farm: a cow struck with a drawn weapon is hurt ({s1.Actors[1].Hp:0} of {s1.Actors[1].MaxHp:0}) and runs ({Far(s1.Actors[0], s1.Actors[1]):0.0} m)");
        var calm = GameWorld.Restore(one, struck.State() with { CombatMode = false, Actors = [.. born.Actors.Select(a => a.Id == id ? a with { X = 100, Z = 100.5 } : a)] }, 1); calm.Input(new() { Type = "attack", TargetId = id }); For(calm, 3); check(!calm.CombatMode && calm.State().Actors[1].Hp == calm.State().Actors[1].MaxHp, "farm: with the weapon put away nobody peaceful is struck");
    }
    /// <summary>Hungry wolves and what people keep: a pen forty metres from the lair.</summary>
    static void Theft(Action<bool, string> check)
    {
        const long Hour = GameWorld.TicksPerHour;
        var yard = Zoo([Land("wolves", "wolf", 3, 100, 100, 25), Land("pen", "pig_pink", 5, 100, 140, 6, 0, 4)], 112, 150);
        (int Left, double Hunger, bool Raid, GameWorld World) Night(ProjectDocument p, double hunger, long hour, double seconds, bool waits = false)
        {
            var w = With(p, a => a.CharacterId == "wolf" ? a with { Hunger = hunger } : a, tick: 1); w.Input(new() { Type = "setWorldHour", WorldHour = hour }); if (waits) w.Input(new() { Type = "wait", Hours = 6 });
            var raid = false; For(w, seconds, s => { raid |= s.Actors.Any(a => a.CharacterId == "wolf" && a.QuarryId is { } q && s.Actors.Any(x => x.Id == q && x.CharacterId == "pig_pink")); return waits && s.WaitingUntil is null; });
            var end = w.State(); return (Alive(end, "pig_pink").Count(), Alive(end, "wolf").Average(a => a.Hunger ?? 0), raid, w);
        }
        var fed = Night(yard, 20, 21, 60); var day = Night(yard, 70, 11, 60); var night = Night(yard, 70, 21, 60); var starved = Night(yard, 96, 11, 60);
        check(!fed.Raid && fed.Left == 5, "theft: a pack that is not hungry leaves the pen alone at night"); check(!day.Raid && day.Left == 5, "theft: a hungry one waits for the night");
        check(night.Raid && night.Left < 5 && night.Hunger < 45, $"theft: at night a hungry pack comes and eats ({night.Left} pigs of 5 left, hunger {night.Hunger:0})"); check(starved.Raid && starved.Left < 5, "theft: a starving one comes by day too");
        var last = Night(yard with { Habitats = [yard.Habitats[0], yard.Habitats[1] with { Members = [new() { CharacterId = "pig_pink", Count = 2 }] }] }, 90, 21, 60); check(last.Left == 2, "theft: the last two are left to breed from");
        var wood = Night(yard with { Habitats = [.. yard.Habitats, Land("hares", "hare", 12, 100, 100, 25, 0, 20)] }, 70, 21, 12); check(!wood.Raid && Alive(wood.World.State(), "hare").Count() < 12, "theft: while there are hares at hand they hunt hares");
        // Nobody near: counted by the hour, by the same law.
        var far = Zoo([Land("wolves", "wolf", 3, 60, 60, 25), Land("pen", "pig_pink", 5, 60, 100, 6, 0, 4)], 280, 280); check(Night(far, 70, 21, 75).Left < 5 && Night(far, 70, 9, 75).Left == 5, "theft: the same happens where the hero does not see it");
        var woken = Night(yard, 70, 21, 60, true); check(!woken.World.Waiting && woken.World.State().Log.Any(e => e.Text.Contains("вой")) && woken.World.WorldHour is 21, "theft: the howl wakes a hero who waits near");
        check(night.World.Tick < 3 * Hour, "theft: within the night");
    }
    static void Yard(Action<bool, string> check)
    {
        var p = Zoo([Land("wolves", "wolf", 4, 100, 100, 20), Land("pen", "pig_pink", 8, 100, 150, 6, 0, 4)], 135, 150); static IEnumerable<ActorState> Off(GameWorldState s) => Alive(s, "wolf").Where(a => a.Z > 125);
        GameWorld Come(ProjectDocument of) { var w = With(of, a => a.CharacterId == "wolf" ? a with { Hunger = 84 } : a, tick: 1); w.Input(new() { Type = "setWorldHour", WorldHour = 22 }); return w; }
        var alone = Come(p); var each = 0; var eats = false; For(alone, 45, s => { each = Math.Max(each, Alive(s, "wolf").Where(a => a.QuarryId is not null).Select(a => a.QuarryId).Distinct().Count()); eats |= Alive(s, "wolf").Any(a => a.Mood == "eat" && a.Z > 130); return false; });
        check(each >= 3 && eats && Alive(alone.State(), "pig_pink").Count() is >= 2 and <= 5, $"yard: every wolf goes for a pig of its own and eats it ({each} pigs hunted at once, {Alive(alone.State(), "pig_pink").Count()} of 8 left)");
        // Two die: the others run home, though they were hungry, and do not come again this night.
        var guarded = p with { Characters = [.. p.Characters.Select(c => c.Id == "guard" ? c with { SocialRole = "guard", MaxHp = 5000, MoveSpeed = 5 } : c)] }; guarded.Items[0] = guarded.Items[0] with { Attack = guarded.Items[0].Attack! with { Damage = 60 } };
        guarded.Placements.Add(new() { Id = "post", AssetId = "a", SpaceId = "world-main", X = 108, Z = 150, Width = 1, Height = 1, Rotation = 0, Kind = "npc", Overrides = new() { Links = new() { DefinitionId = "guard" } } });
        var watched = Come(guarded); var came = false; var after = -1.0; var back = false; var time = 0.0;
        For(watched, 130, s => { time += 6 * Part; came |= Off(s).Any(); var left = Alive(s, "wolf").Count(); if (left <= 2 && after < 0) after = time; if (after >= 0 && time - after > 25) back |= Off(s).Any(); return false; });
        check(came && after >= 0 && !back && Alive(watched.State(), "wolf").Count() is >= 1, $"yard: when two wolves lie dead the others run home and stay there (after {after:0} s, {Alive(watched.State(), "wolf").Count()} live)");
        // One that is lost near the pen, hunting nobody, is not left in peace.
        var stray = With(guarded with { Habitats = [Land("wolves", "wolf", 1, 100, 60, 10), guarded.Habitats[1]] }, a => a.CharacterId == "wolf" ? a with { X = 118, Z = 158, Hunger = 5, Hp = 20 } : a); var met = false; For(stray, 12, s => { met |= s.Actors.Any(a => a.CharacterId == "guard" && a.QuarryId is not null); return false; });
        check(met && (!Alive(stray.State(), "wolf").Any() || Alive(stray.State(), "wolf").Single().Z < 130), $"yard: a guard goes for a wolf that is lost by the pen, until it is dead or gone ({met}, {string.Join(";", stray.State().Actors.Where(a => a.CharacterId is "wolf" or "guard").Select(a => $"{a.CharacterId} {a.X:0},{a.Z:0} {a.Action} home {a.HomeX:0},{a.HomeZ:0}"))})");
    }
    static void Waits(Action<bool, string> check)
    {
        const long Hour = GameWorld.TicksPerHour; var p = World([], 150, 150); GameWorld At(long hour) { var made = new GameWorld(p); made.Input(new() { Type = "setWorldHour", WorldHour = hour }); return made; }
        long Until(GameWorld w) { long n = 0; while (w.Waiting && n < 30 * Hour) { w.Step(); n++; } return n; }
        var three = At(8); three.Input(new() { Type = "wait", Hours = 3 }); var lived = Until(three); check(lived == 3 * Hour && three.WorldHour == 11, $"wait: three hours are {lived} ticks really lived, then it is {three.WorldHour}:00");
        var night = At(8); night.Step(); night.Input(new() { Type = "wait", WorldHour = 22 }); Until(night); var morning = night; var day = night.WorldDay; check(night.State().WorldClockTicks == 22 * Hour, "wait: until night is until 22:00 sharp");
        morning.Input(new() { Type = "wait", WorldHour = 7 }); Until(morning); check(morning.WorldHour == 7 && morning.WorldDay == day + 1, "wait: until morning is the next morning");
        var again = At(12); again.Input(new() { Type = "wait", WorldHour = 12 }); check(Until(again) == 24 * Hour, "wait: at noon, until noon is a whole day");
        var walk = At(8); walk.Input(new() { Type = "wait", Hours = 5 }); walk.Step(); walk.Input(new() { Type = "moveTo", X = 160, Z = 150 }); For(walk, 1); var s = walk.State(); check(!walk.Waiting && s.WaitingUntil is null && Math.Abs(s.Actors[0].X - 150) < .1, "wait: a step only wakes, the next one goes");
        // With a pack at one's throat there is no waiting, and one that comes up wakes.
        var wolves = World([Land("land", "wolf", 3, 100, 100, 30)], 104, 100, new() { Aggression = 100 }); var hunted = Angered(wolves); hunted.Input(new() { Type = "wait", Hours = 4 }); check(!hunted.Waiting && hunted.CannotWait is not null, "wait: refused while wolves are after the hero");
        var asleep = false; for (var i = 1; i < 30 && !asleep; i++) { var w = With(wolves, a => a, tick: i * 41); w.Input(new() { Type = "wait", Hours = 8 }); if (!w.Waiting) continue; Until(w); asleep = w.State().Actors.Any(a => a.QuarryId == GameWorld.PlayerId) && w.State().Actors[0].Hp > Full - 200; } check(asleep, "wait: whoever comes for the hero wakes them in time");
        var root = Path.Combine(Path.GetTempPath(), "theend-wait-" + Guid.NewGuid().ToString("N"));
        try
        {
            var repository = new ProjectRepository(root); var made = repository.Create(new() { Name = "Ждать", Width = 100, Depth = 100 }).Project; var sessions = new PackageSessions(repository); var id = sessions.Play(sessions.Publish(made.Id, made.Revision).Id).Session.Id;
            sessions.Input(id, new() { Type = "wait", Hours = 2 }); sessions.TickPart(0, 0); var once = sessions.Snapshot(id).WorldTick; var turns = 1; while (sessions.Waiting && turns < 5000) { sessions.TickPart(0, 0); turns++; }
            check(once > 5 && sessions.Snapshot(id).WorldTick == 2 * Hour, $"wait: the window lets time run ({once} ticks in the first piece, two hours in {turns})"); sessions.Stop(id);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
    private static bool LootItemsNone(this ActorState actor, ProjectDocument p) => p.Characters.First(c => c.Id == actor.CharacterId).LootItemIds.Count == 0;
    static void Loners(Action<bool, string> check)
    {
        var foxes = Zoo([Land("foxes", "fox_red", 1, 100, 100, 45, 0, 2)], 104, 100); var fox = new GameWorld(foxes); For(fox, 4); var s = fox.State(); check(Far(s.Actors[0], s.Actors[1]) > 7 && s.Actors[0].Hp == Full, "fox: hides from people");
        var catches = Zoo([Land("foxes", "fox_red", 1, 100, 100, 45, 0, 4), Land("hares", "hare", 6, 108, 100, 25, 0, 8)], 135, 135); var hunting = With(catches, a => a.CharacterId == "fox_red" ? a with { Hunger = 60 } : a, tick: 1); var ate = false; For(hunting, 90, x => ate |= x.Actors.Any(a => a.CharacterId == "fox_red" && a.Mood == "eat")); check(ate, "fox: catches a hare");
        var bears = Zoo([Land("bears", "bear_brown", 1, 100, 100, 45, 0, 6), Land("deer", "deer_doe", 5, 110, 100, 30, 0, 8)], 135, 135); var bear = With(bears, a => a.CharacterId == "bear_brown" ? a with { Hunger = 60 } : a, tick: 1); var fed = false; For(bear, 90, x => fed |= x.Actors.Any(a => a.CharacterId == "bear_brown" && a.Mood == "eat" && x.Actors.Any(d => d.CharacterId == "deer_doe" && d.Action == "dead"))); check(fed, "bear: brings down a deer");
        // Two bears of one wood do not go together against one man.
        var pair = Zoo([Land("bears", "bear_brown", 2, 100, 100, 45, 0, 10)], 100, 100); pair = pair with { Characters = [.. pair.Characters.Select(c => c.Id == "bear_brown" ? c with { AggroRadius = 6 } : c)] }; var both = new GameWorld(pair); var bitten = 0.0; For(both, 25); bitten = Full - both.State().Actors[0].Hp; check(bitten > 30 && !both.State().Actors.Any(a => a.Leader == true), $"bear: comes straight and strikes hard ({bitten:0} harm in 25 s), without a leader");
        var village = Zoo([Land("boars", "boar_brown", 3, 138, 110, 20, 0, 6)], 150, 110, true); var calm = With(village, a => a.CharacterId == "boar_brown" ? a with { Hunger = 90 } : a, tick: 1); var feasts = false; For(calm, 60, x => feasts |= x.Actors.Any(a => a.CharacterId == "boar_brown" && a.Mood == "eat" && x.Actors.Any(d => d.CharacterId == "peasant" && d.Action == "dead" && Far(a, d) < 1))); check(!feasts, "boar: does not eat people");
        // Everybody in one wood, for a week, unseen.
        var wood = Zoo([Land("wolves", "wolf", 3, 60, 60, 40), Land("hares", "hare", 10, 65, 60, 40, 0, 25), Land("deer", "deer_doe", 5, 60, 70, 40, 0, 20), Land("boars", "boar_brown", 3, 70, 50, 30), Land("foxes", "fox_red", 1, 50, 60, 40), Land("bears", "bear_brown", 1, 60, 80, 40)], 280, 280);
        var week = new GameWorld(wood); int hares = 99, deer = 99; For(week, 30 * 24 * 7, x => { hares = Math.Min(hares, Alive(x, "hare").Count()); deer = Math.Min(deer, Alive(x, "deer_doe").Count()); return false; });
        check(hares >= 2 && deer >= 2 && Alive(week.State(), "wolf").Count() == 3 && Alive(week.State(), "boar_brown").Any(), $"wood: a week unseen and every kind lives on (never fewer than {hares} hares and {deer} does)");
    }
}
