using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>Barrels, benches and boards under the hero's hands, and what the guards say to it.</summary>
static class ThingsChecks
{
    private static WorldPlacement Thing(string id, string look, double x, double z, double radius = .4, double height = 1.7) => new()
    {
        Id = id, AssetId = "a", PrefabId = "prefab-lib-" + look, SpaceId = "world-main", X = x, Z = z, Width = 1.2, Height = height, Rotation = 0, Kind = "prop",
        Overrides = new() { Physics = new() { Shape = "circle", Solid = true, Width = radius * 2, Depth = radius * 2, Radius = radius } }
    };
    private static WorldPlacement Barrel(double x, double z) => Thing("barrel", "matter_v1_barrel", x, z);
    private static ProjectDocument World(params WorldPlacement[] more)
    {
        var p = StepsChecks.World(more); var fists = p.Characters[0].Attack;
        var sword = new ItemDefinition { Id = "sword", Name = "Меч", Kind = "weapon", Price = 1, Attack = new() { Damage = 15, Range = 1.8, ArcDegrees = 110, WindupMs = 200, ActiveMs = 120, RecoveryMs = 250 } };
        var bread = new ItemDefinition { Id = "bread", Name = "Хлеб", Kind = "quest", Price = 1 };
        CharacterDefinition Guard(string id) => new() { Id = id, Name = "Стражник", Role = "neutral", SocialRole = "guard", MaxHp = 160, Armor = 0, MoveSpeed = 4.4, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = fists, WeaponItemId = "sword" };
        return p with { Items = [sword, bread], Characters = [.. p.Characters, Guard("guard"), Guard("guard2")], Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 500, StartingItemIds = ["sword"] } };
    }
    private static GameWorld Strong(ProjectDocument p, long strength = 10, long constitution = 0)
    {
        var fresh = new GameWorld(p); return GameWorld.Restore(p, fresh.State() with { SpentPoints = HeroRules.With(HeroRules.With(HeroRules.None, HeroRules.Strength, strength), HeroRules.Constitution, constitution) }, 0);
    }
    private static void Do(GameWorld w, string type, string? id = null, double? x = null, double? z = null) => w.Input(new() { Type = type, TargetId = id, X = x, Z = z });
    private static void Until(GameWorld w, Func<GameWorldState, bool> done, double most) { for (var t = 0.0; t < most && !done(w.State()); t += .1) StepsChecks.For(w, .1); }
    private static ActorState Hero(GameWorld w) => w.State().Actors[0];
    private static MovedThing? Of(GameWorld w, string id) => w.State().MovedThings.FirstOrDefault(t => t.Id == id);
    private static bool Said(GameWorld w, string kind, string part = "") => w.State().Log.Any(e => e.Kind == kind && e.Text.Contains(part));

    public static void Run(Action<bool, string> check)
    {
        // Strength
        var yard = World(Barrel(22, 50)); var weak = new GameWorld(yard); Do(weak, "liftThing", "barrel"); StepsChecks.For(weak, 1);
        check(weak.State().Carrying is null && Said(weak, "look", "нужна сила 10"), "lift: an ordinary hero is told how much strength a barrel takes");
        double Pushed(GameWorld w, string id) { Do(w, "moveTo", null, 26, 50); StepsChecks.For(w, 2); return Of(w, id)?.Dx ?? 0; }
        var bench = World(Thing("bench", "village_v1_carved_bench", 22, 50, .45, 2.1)); double byWeak = Pushed(new GameWorld(bench), "bench"), byStrong = Pushed(Strong(bench, 5, 5), "bench");
        check(byWeak == 0 && byStrong > .4, $"push: a bench does not move for 5 and 5, for 10 and 10 it goes {byStrong:0.0} m");

        // Carrying, putting down, throwing
        var bearer = Strong(yard); Do(bearer, "liftThing", "barrel"); StepsChecks.For(bearer, 1); var up = bearer.State(); Do(bearer, "moveTo", null, 20, 56); StepsChecks.For(bearer, 1); var loaded = Hero(bearer).Z - Hero(Strong(yard)).Z; Do(bearer, "toggleCombat");
        check(up.Carrying?.Id == "barrel" && loaded is > 1.5 and < 3 && !bearer.CombatMode && Said(bearer, "look", "Руки заняты"), $"carry: over the head, slower ({loaded:0.0} m a second), no weapon meanwhile");
        var saved = GameWorld.Restore(yard, bearer.State(), 0); Do(saved, "putDown"); var stood = Of(saved, "barrel")!; var at = Hero(saved);
        check(saved.State().Carrying is null && stood.Broken is null && !saved.CanStand(22 + stood.Dx, 50 + stood.Dz) && Math.Sqrt(Math.Pow(22 + stood.Dx - at.X, 2) + Math.Pow(50 + stood.Dz - at.Z, 2)) < 1.3, "carry: kept in a save, put down it stands beside the hero, whole");
        double Thrown(double hold) { var w = Strong(yard); Do(w, "liftThing", "barrel"); StepsChecks.For(w, 1); if (hold > 0) { Do(w, "windThrow"); StepsChecks.For(w, hold); } var from = Hero(w).X; Do(w, "throw", null, 60, 50); Until(w, s => s.MovedThings.Any(t => t.Broken == true), 3); return Of(w, "barrel") is { Broken: true } b ? 22 + b.Dx - from : -1; }
        double near = Thrown(0), far = Thrown(1.2); check(near is > 2 and < 4 && far > near * 2 && far < 12, $"throw: {near:0.0} m at once, {far:0.0} m with the button held, and the barrel breaks");
        var foe = World(Barrel(22, 50), StepsChecks.Npc("bandit", 28, 50)); var fight = Strong(foe); Do(fight, "liftThing", "barrel"); StepsChecks.For(fight, .6); Do(fight, "windThrow"); StepsChecks.For(fight, 1); Do(fight, "throw", null, 28, 50); Until(fight, s => s.MovedThings.Any(t => t.Broken == true), 3);
        check(fight.State().Actors.First(a => a.Id == "npc-bandit").Hp < 90 && Of(fight, "barrel")!.Broken == true, $"throw: a bandit hit by it is left with {fight.State().Actors.First(a => a.Id == "npc-bandit").Hp:0} of 100");
        var farm = World(Barrel(22, 50), StepsChecks.Npc("bandit", 28, 50)); farm = farm with { Characters = [.. farm.Characters.Select(c => c.Id == "bandit" ? ContentAuthoring.NewBeast(farm, "beast:cow_spotted") with { Id = "bandit" } : c)] };
        var yardOf = Strong(farm); ActorState Cow() => yardOf.State().Actors.First(a => a.Id == "npc-bandit"); Do(yardOf, "liftThing", "barrel"); StepsChecks.For(yardOf, .6); Do(yardOf, "windThrow"); StepsChecks.For(yardOf, 1); var aim = Cow(); Do(yardOf, "throw", null, aim.X, aim.Z); Until(yardOf, s => s.MovedThings.Any(t => t.Broken == true), 3);
        var hit = Cow(); StepsChecks.For(yardOf, 4); var ran = Cow(); check(hit.Hp < hit.MaxHp && ran.Action != "dead" && Math.Abs(ran.X - Hero(yardOf).X) + Math.Abs(ran.Z - Hero(yardOf).Z) > Math.Abs(hit.X - Hero(yardOf).X) + Math.Abs(hit.Z - Hero(yardOf).Z) + 2, $"throw: a cow is hurt by it ({hit.Hp:0} of {hit.MaxHp:0}) and runs away");

        // Breaking
        var full = World(Barrel(22, 50) with { Overrides = Barrel(22, 50).Overrides! with { Contents = new() { Items = [new() { ItemId = "bread", Quantity = 3 }] } } });
        var calm = new GameWorld(full); Do(calm, "smashThing", "barrel"); StepsChecks.For(calm, 1); Do(calm, "lookThing", "barrel"); StepsChecks.For(calm, 1); check(Of(calm, "barrel") is null && calm.State().ActiveDialogue is { DialogueId: GameWorld.ThingTalk, Text: "Внутри: Хлеб ×3.", Choices.Count: 2 }, "smash: not with the weapon put away; a look tells what is inside and offers it");
        var takes = GameWorld.Restore(full, calm.State(), 0); void Pick(GameWorld w, string what) => w.Input(new() { Type = "chooseDialogue", DialogueId = GameWorld.ThingTalk, ChoiceId = what });
        Do(takes, "lookThing", "barrel"); StepsChecks.For(takes, 1); Pick(takes, "take"); var got = takes.State(); check(got.ActiveDialogue is null && got.BagStacks.Concat(got.WornStacks).Any(s => s.ItemId == "bread" && s.Quantity == 3), "look: what is taken lies in the bag");
        Do(takes, "lookThing", "barrel"); StepsChecks.For(takes, 1); check(takes.State().ActiveDialogue is null && takes.State().BagStacks.Where(s => s.ItemId == "bread").Sum(s => s.Quantity) == 3, "look: and is not there a second time");
        Pick(calm, "leave"); check(calm.State().ActiveDialogue is null && calm.State().BagStacks.All(s => s.ItemId != "bread"), "look: or it is left where it lies");
        Do(calm, "toggleCombat"); Do(calm, "smashThing", "barrel"); Until(calm, s => s.MovedThings.Any(t => t.Broken == true), 8); var after = calm.State();
        check(Of(calm, "barrel")?.Broken == true && calm.CanStand(22, 50) && after.GroundPouches.Any(p => p.Stacks.Any(s => s.ItemId == "bread" && s.Quantity == 3)) && after.Xp == 0, "smash: to pieces, the way is free, what was inside lies in a pouch, no experience");
        var again = GameWorld.Restore(full, after, 0); check(Of(again, "barrel")?.Broken == true && again.State().GroundPouches.Count == 1 && again.CanStand(22, 50), "smash: a save keeps it broken");
        // A shelf against the wall: the middle of its base is outside the room, what was on it must not be.
        var hut = new RoomDefinition { Id = "hut", Name = "Дом", Kind = "house", X = -100, Z = 100, Width = 10, Depth = 7 };
        foreach (var (where, sx, sz) in new[] { ("back wall", -95.0, 98.934), ("left wall", -100.1, 102.0), ("right wall", -89.9, 102.0), ("corner", -100.05, 98.934) })
        {
            var shelf = new WorldPlacement { Id = "shelf", AssetId = "a", PrefabId = "prefab-lib-interiors_v1_shelf", SpaceId = "world-main", X = sx, Z = sz, Width = 1.67, Height = 2.6325, Rotation = 0, Kind = "object",
                Overrides = new() { Physics = new() { Shape = "box", Solid = true, Width = 1.5, Depth = .5833, Radius = .75 }, Contents = new() { Items = [new() { ItemId = "bread", Quantity = 2 }, new() { ItemId = "sword", Quantity = 1 }] } } };
            var walled = World(shelf) with { Rooms = [hut] }; var start = new GameWorld(walled).State();
            var raid = GameWorld.Restore(walled, start with { Actors = [.. start.Actors.Select((a, i) => i == 0 ? a with { X = -95, Z = 104 } : a)] }, 0);
            Do(raid, "toggleCombat"); Do(raid, "smashThing", "shelf"); Until(raid, s => s.MovedThings.Any(t => t.Broken == true), 20); var dropped = raid.State().GroundPouches;
            check(dropped is [{ Stacks.Count: 2 } lies] && lies.X > hut.X && lies.X < hut.X + hut.Width && lies.Z > hut.Z && lies.Z < hut.Z + hut.Depth, $"smash: a shelf at the {where} drops everything inside the room ({string.Join("; ", dropped.Select(p => $"{p.X:0.0}, {p.Z:0.0}"))})");
            Do(raid, "takeAll", dropped[0].Id); Until(raid, s => s.GroundPouches.Count == 0, 8); check(raid.State().GroundPouches.Count == 0 && raid.State().BagStacks.Where(s => s.ItemId == "bread").Sum(s => s.Quantity) == 2, $"smash: and it can be picked up ({where})");
        }
        var post = World(Thing("board", "village_v1_notice_board", 23, 50, 1, 3.8) with { Overrides = Barrel(0, 0).Overrides! with { Board = new() { Notes = [new() { Id = "n1", Title = "Пропал кот", Text = "Рыжий." }] } } }); var reads = new GameWorld(post); Do(reads, "readThing", "board"); StepsChecks.For(reads, 2);
        var open = reads.State().BoardId; Do(reads, "moveTo", null, 10, 50); StepsChecks.For(reads, 3); check(open == "board" && reads.State().BoardId is null && Of(reads, "board") is null, "board: opens beside it, closes when the hero walks away, never moves");

        // The bench
        var rest = new GameWorld(bench); Do(rest, "sitThing", "bench"); StepsChecks.For(rest, 1.5); var sits = rest.State(); var kept = GameWorld.Restore(bench, sits, 0); Do(rest, "moveTo", null, 15, 50); StepsChecks.For(rest, 1);
        check(sits.Sitting?.Id == "bench" && Math.Abs(sits.Actors[0].X - 22) < .01 && kept.State().Sitting is not null && rest.State().Sitting is null && Hero(rest).X < 20.5, "bench: the hero sits on it, a save keeps them there, a step gets them up");

        // A weapon turned on the peaceful
        ProjectDocument Street(double z = 50) => World(StepsChecks.Npc("trader", 22, 50), StepsChecks.Npc("guard", 14, z));
        var sheathed = Strong(Street()); Do(sheathed, "attack", "npc-trader"); StepsChecks.For(sheathed, 2); ActorState One(GameWorld w, string id) => w.State().Actors.First(a => a.Id == "npc-" + id);
        check(!sheathed.CombatMode && One(sheathed, "trader").Hp == One(sheathed, "trader").MaxHp, "peaceful: with the weapon put away nobody is struck");
        var assault = Strong(Street()); Do(assault, "toggleCombat"); Do(assault, "attack", "npc-trader"); Until(assault, s => s.Actors.First(a => a.Id == "npc-trader").Hp < 100, 3); var wounded = One(assault, "trader"); Do(assault, "stop"); StepsChecks.For(assault, 2);
        check(wounded.Hp < wounded.MaxHp && One(assault, "trader").X > wounded.X + 3 && assault.State().Law is not null, $"peaceful: with it drawn they are hurt ({wounded.Hp:0} of {wounded.MaxHp:0}), run, and a guard who saw it acts");
        var by = Strong(World(StepsChecks.Npc("bandit", 21.3, 50), StepsChecks.Npc("trader", 21.3, 50.7))); Do(by, "toggleCombat"); Do(by, "attack", "npc-bandit"); Until(by, s => s.Actors.First(a => a.Id == "npc-bandit").Hp < 60, 8);
        check(One(by, "bandit").Hp < 100 && One(by, "trader").Hp == One(by, "trader").MaxHp, "peaceful: one who only stands beside the enemy is not touched");
        // The guards
        ProjectDocument Town(double guardX, params WorldPlacement[] more) => World([Barrel(22, 50), Thing("second", "matter_v1_barrel", 22, 53), StepsChecks.Npc("guard", guardX, 50), .. more]);
        GameWorld Breaks(ProjectDocument p, string id, GameWorld? w = null) { w ??= new GameWorld(p); if (!w.CombatMode) Do(w, "toggleCombat"); Do(w, "smashThing", id); Until(w, s => s.Actors[0].Order != "smash", 8); return w; }
        var town = Town(12); var warned = Breaks(town, "barrel"); var first = warned.State();
        check(first.Law is { Level: 1 } && Said(warned, "shout", "чужое") && first.Actors.All(a => a.Team != "hostile") && Of(warned, "barrel")!.Broken is null, "guard: the first blow brings a warning and stops the hero's hand");
        StepsChecks.For(warned, 1.5); Breaks(town, "barrel", warned); check(warned.State() is { Law.Level: 2 } && warned.State().Actors.Any(a => a.Id == "npc-guard" && a.Team == "hostile"), "guard: the second one brings the guard");
        var blind = Breaks(World(Barrel(22, 50), StepsChecks.Npc("guard", 60, 50)), "barrel"); check(blind.State().Law is null && Of(blind, "barrel")!.Broken == true, "guard: what none of them saw does not count");

        Until(warned, s => s.ActiveDialogue is not null, 60); var asked = warned.State(); var hp = asked.Actors[0].Hp;
        check(asked.ActiveDialogue is { DialogueId: GameWorld.LawTalk, Choices.Count: 3 } && hp > 0 && hp <= asked.Actors[0].MaxHp * GameWorld.AsksBelow, $"guard: at {hp:0.#} of {asked.Actors[0].MaxHp:0} they stop and ask");
        GameWorld Answer(string choice, long? gold = null) { var w = GameWorld.Restore(town, gold is { } g ? asked with { Gold = g } : asked, 0); w.Input(new() { Type = "chooseDialogue", DialogueId = GameWorld.LawTalk, ChoiceId = choice }); return w; }
        StepsChecks.For(warned, 3); check(Hero(warned).Hp == hp, "guard: nobody strikes while the hero thinks");
        var paid = Answer("pay"); check(paid.State() is { Law: null, ActiveDialogue: null } && paid.Gold == 500 - asked.Law!.Fine && paid.State().Actors.All(a => a.Team != "hostile"), $"guard: the fine of {asked.Law!.Fine} is paid and it is peace");
        StepsChecks.For(paid, 8); var home = paid.State().Actors.First(a => a.Id == "npc-guard"); check(Math.Abs(home.X - 12) < .5 && Hero(paid).Hp == hp, "guard: goes back to the post");
        var held = Answer("custody"); check(held.State() is { Law: null } && (held.WorldHour - asked.WorldHour + 24) % 24 == GameWorld.CustodyHours && Said(held, "jail") && Hero(held).Hp >= 50, "guard: custody takes half a day and then the hero is free");
        var fights = Answer("refuse"); Until(fights, s => s.Log.Any(e => e.Text.StartsWith("Вы пали")), 20); check(Said(fights, "death", "Вы пали") && fights.State() is { Law: null, ActiveDialogue: null }, "guard: refused, the fight goes on to the end, and with it the matter is closed");
        var poor = Answer("pay", 3); check(poor.State().ActiveDialogue is not null && poor.Gold == 3, "guard: no gold, no fine"); Do(poor, "closeDialogue"); check(poor.State().ActiveDialogue is not null, "guard: the question cannot be waved away");
        var brawl = Strong(World(Barrel(22, 50), StepsChecks.Npc("trader", 27, 50), StepsChecks.Npc("guard", 14, 50))); Do(brawl, "liftThing", "barrel"); StepsChecks.For(brawl, .8); Do(brawl, "windThrow"); StepsChecks.For(brawl, 1); Do(brawl, "throw", null, 27, 50); Until(brawl, s => s.MovedThings.Any(t => t.Broken == true), 3);
        check(brawl.State().Law is { Level: 1, Fine: >= 60 } && brawl.State().Actors.First(a => a.Id == "npc-trader").Hp < 100, "guard: a barrel thrown at a trader costs more");


        // A slip of the hand: one blow at a guard is answered with words, the second with the watch.
        var street = Street(); var slip = Strong(street); Do(slip, "toggleCombat"); Do(slip, "attack", "npc-guard"); Until(slip, s => s.Actors.First(a => a.Id == "npc-guard").Hp < 100, 6); var hurt = slip.State();
        check(hurt.Law is { Level: 1, DisarmGuardId: "npc-guard" } && hurt.Actors.All(a => a.Team != "hostile") && hurt.Actors[0].Order == "none" && LawWords.Of(hurt) is { } told && told.Title.Contains("убрать оружие"), $"armed: a guard struck once shouts and has the weapon put away, nobody is seized ({LawWords.Of(hurt)?.Title})");
        var meek = GameWorld.Restore(street, hurt, slip.Tick); StepsChecks.For(meek, 1.5); Do(meek, "toggleCombat"); StepsChecks.For(meek, 20); check(meek.State() is { Law: { Level: 1, DisarmGuardId: null } } && meek.State().Actors.All(a => a.Team != "hostile") && LawWords.Of(meek.State()) is { Hot: false }, "armed: put away, it stays at a warning");
        StepsChecks.For(slip, 1.5); Do(slip, "attack", "npc-guard"); Until(slip, s => s.Law is { Level: 2 }, 6); check(slip.State() is { Law.Level: 2 } && LawWords.Of(slip.State()) is { ShowsGuard: true, Hot: true } hunt && hunt.Hint.Contains("Z"), $"armed: the second blow is no slip, and the player is told what to do ({LawWords.Of(slip.State())?.Hint})");
        Until(slip, s => s.Actors.First(a => a.Id == "npc-guard") is var g && Math.Abs(g.X - s.Actors[0].X) < 4, 6); Do(slip, "toggleCombat"); check(slip.State().ActiveDialogue?.DialogueId == GameWorld.LawTalk, "armed: the weapon put away before a guard in pursuit, they hold and speak");
        // Walking about with a bare weapon.
        GameWorld Bare(ProjectDocument p) { var w = Strong(p); Do(w, "toggleCombat"); return w; }
        var walks = Bare(street); StepsChecks.For(walks, 1); var asks = walks.State(); StepsChecks.For(walks, GameWorld.SeizedAfter - 3); var still = walks.State().Actors.All(a => a.Team != "hostile") && Said(walks, "shout", "Последний раз"); StepsChecks.For(walks, 5);
        check(asks.Law is { Level: 0, DisarmGuardId: not null } && still && walks.State() is { Law: { Level: 2, Fine: GameWorld.DrawnFine } }, $"armed: a guard asks, asks again, and then takes the hero ({asks.Law?.DisarmFor:0.0} s, level {walks.State().Law?.Level})");
        var obeys = Bare(street); StepsChecks.For(obeys, 3); Do(obeys, "toggleCombat"); StepsChecks.For(obeys, 1); check(obeys.State().Law is null && Said(obeys, "say", "Ступай"), "armed: put away, the matter is closed at once");
        var calmStreet = Strong(street); StepsChecks.For(calmStreet, 20); check(calmStreet.State().Law is null && !Said(calmStreet, "shout", ""), "armed: nobody minds a hero whose weapon is away");
        var folk = Bare(World(StepsChecks.Npc("trader", 22, 50))); var heroAt = Hero(folk).X; StepsChecks.For(folk, 4); check(One(folk, "trader").X - heroAt > 2.9 && folk.State().Log.Any(e => e.Kind is "say" or "shout" && e.SourceId == "npc-trader") && folk.State().Law is null, $"armed: people speak up and back away from a bare weapon ({One(folk, "trader").X - heroAt:0.0} m)");
        var kept2 = GameWorld.Restore(street, asks, walks.Tick); check(kept2.State().Law?.DisarmGuardId == asks.Law!.DisarmGuardId, "armed: a guard's demand is kept in a save");

        // The carpenter
        CharacterDefinition joiner = new() { Id = "joiner", Name = "Плотник", Role = "neutral", SocialRole = GameWorld.Carpenter, MaxHp = 90, Armor = 0, MoveSpeed = 3, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = full.Characters[0].Attack };
        ProjectDocument Yard(ProjectDocument p) => p with { Characters = [.. p.Characters, joiner], Placements = [.. p.Placements, StepsChecks.Npc("joiner", 30, 56)] };
        ActorState Joiner(GameWorld w) => w.State().Actors.First(a => a.Id == "npc-joiner");
        var mends = Yard(full); var broke = Breaks(mends, "barrel"); Do(broke, "moveTo", null, 12, 50); StepsChecks.For(broke, 8); var early = Joiner(broke); check(Math.Abs(early.X - 30) < .5 && early.Mends is null, "carpenter: does not come at once");
        Until(broke, _ => Joiner(broke).Mends == "barrel", 30); StepsChecks.For(broke, 2); var midway = broke.State(); check(Of(broke, "barrel") is { Broken: true, Mended: > 1 }, "carpenter: comes and hammers");
        var goesOn = GameWorld.Restore(mends, midway, 0); foreach (var (w, how) in new[] { (broke, "mended"), (goesOn, "mended after a save too") })
        {
            Until(w, s => s.MovedThings.All(t => t.Broken != true), 30); check(Of(w, "barrel") is { Emptied: true, Harm: null } && !w.CanStand(22, 50), $"carpenter: {how}, it stands in its place again");
            StepsChecks.For(w, 12); check(Math.Abs(Joiner(w).X - 30) < .5 && Joiner(w).Mends is null, "carpenter: goes home");
        }
        var pouches = broke.State().GroundPouches.Sum(p => p.Stacks.Count); Breaks(mends, "barrel", broke); check(Of(broke, "barrel")!.Broken == true && broke.State().GroundPouches.Sum(p => p.Stacks.Count) == pouches, "carpenter: a mended barrel is empty, its goods do not come twice");
        var tossed = Strong(Yard(yard)); Do(tossed, "liftThing", "barrel"); StepsChecks.For(tossed, 1); Do(tossed, "throw", null, 22, 60); Until(tossed, s => s.MovedThings.Any(t => t.Broken == true), 5); var fell = Of(tossed, "barrel")!; Do(tossed, "moveTo", null, 12, 50);
        Until(tossed, _ => Of(tossed, "barrel") is { Broken: not true }, 60); var back = Of(tossed, "barrel"); check(Math.Abs(fell.Dx) + Math.Abs(fell.Dz) > 1 && (back is null || Math.Abs(back.Dx) + Math.Abs(back.Dz) < .01) && !tossed.CanStand(22, 50), "carpenter: the pieces of a thrown one go back to its place");
        var chipped = Yard(yard); var touched = new GameWorld(chipped); touched = GameWorld.Restore(chipped, touched.State() with { MovedThings = [new() { Id = "barrel", Dx = 0, Dz = 0, Harm = 15 }] }, 0); Until(touched, s => s.MovedThings.Count == 0, 45); check(Of(touched, "barrel") is null, "carpenter: mends a cracked one");
        var blocked = GameWorld.Restore(mends, midway with { Actors = [midway.Actors[0] with { X = 22, Z = 50 }, .. midway.Actors.Skip(1)] }, 0); StepsChecks.For(blocked, 20); var waits = Of(blocked, "barrel")!.Broken == true; Do(blocked, "moveTo", null, 12, 50); StepsChecks.For(blocked, 14); check(waits && Of(blocked, "barrel")!.Broken is null, "carpenter: does not build a barrel around the hero");
    }
}
