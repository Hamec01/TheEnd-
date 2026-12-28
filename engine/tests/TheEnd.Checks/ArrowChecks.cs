using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;

/// <summary>Bows: an arrow is a thing that flies, not a hit at a distance.</summary>
static class ArrowChecks
{
    public static void Run(Action<bool, string> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "theend-arrows-" + Guid.NewGuid().ToString("N"));
        try { Range(root, check); }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
    static void Range(string root, Action<bool, string> check)
    {
        var repository = new ProjectRepository(root); var project = repository.Create(new() { Name = "Стрельбище", Width = 100, Depth = 60 }).Project;
        var marker = repository.ImportMarker(project.Id, "arena"); var art = repository.ImportMarker(project.Id, "enemy");
        var fists = new AttackProfile { Damage = 3, Range = 1.2, ArcDegrees = 90, WindupMs = 300, ActiveMs = 120, RecoveryMs = 300 };
        var shot = new AttackDefinition { Id = "shot", Type = "shot", Damage = 10, WindupMs = 300, ActiveMs = 1, RecoveryMs = 300, Reach = 10, Speed = 20 };
        CharacterDefinition Person(string id, string role, double aggro, string? weapon = null) => new() { Id = id, Name = id, Role = role, MaxHp = 1000, Armor = 0, MoveSpeed = 4, AggroRadius = aggro, RewardGold = 0, RewardXp = 0, Attack = fists, WeaponItemId = weapon };
        WorldPlacement Place(string id, string kind, double x, double z, string? who) => new() { Id = id, AssetId = kind == "spawn" ? marker.Id : art.Id, SpaceId = "world-main", X = x, Z = z, Width = 2, Height = 2, Rotation = 0, Kind = kind, Name = id, Overrides = who is null ? null : new() { Links = new() { DefinitionId = who } } };
        EditOperation Op(string type) => new() { Type = type, Name = null, Width = null, Depth = null, AssetId = null };
        var current = repository.Open(project.Id).Project;
        var made = repository.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = current.Id, ExpectedRevision = current.Revision, Type = "editor.batch", Operations = [
            Op("item.upsert") with { Item = new() { Id = "bow", Name = "Лук", Kind = "weapon", Price = 1, Slot = "mainHand", TwoHanded = true, Attacks = [shot] } },
            Op("item.upsert") with { Item = new() { Id = "shield", Name = "Щит", Kind = "armor", Price = 1, Slot = "offHand" } },
            Op("item.upsert") with { Item = new() { Id = "mail", Name = "Кольчуга", Kind = "armor", Price = 1, Slot = "body", HandsLook = "steel" } },
            Op("character.upsert") with { Character = Person("hero", "player", 0) }, Op("character.upsert") with { Character = Person("dummy", "hostile", 0) }, Op("character.upsert") with { Character = Person("archer", "hostile", 14, "bow") },
            Op("gameplay.set") with { Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = ["bow"] } },
            Op("object.place") with { Placement = Place("spawn", "spawn", 10, 30, null) }, Op("object.place") with { Placement = Place("d1", "npc", 17, 30, "dummy") }, Op("object.place") with { Placement = Place("a1", "npc", 80, 30, "archer") }] });
        check(made.Result.Accepted, "bow: a weapon that shoots is saved like any other"); project = repository.Open(project.Id).Project;
        check(TheEnd.Runtime.Library.RigWear.Glove(project, "mail") == "steel" && TheEnd.Runtime.Library.RigWear.Glove(project, "shield") is null && TheEnd.Runtime.Library.RigWear.Glove(project, null) is null, "hands: worn armour may put gloves on the hands, saved with the item; without it they are bare");
        GameWorld World(double x = 10, bool shield = false)
        {
            var world = new GameWorld(project); var state = world.State(); state.Actors[0] = state.Actors[0] with { X = x, HomeX = x };
            if (shield) state = state with { EquippedWeaponId = null, EquippedOffHandId = "shield" };
            return GameWorld.Restore(project, state.Alerted(), 0);
        }
        static ActorState Who(GameWorld w, string id) => w.State().Actors.Single(a => a.Id == id);
        double might = HeroRules.WeaponPower(null, null, null, true); static bool Same(double a, double b) => Math.Abs(a - b) < 1e-6;
        static int Until(GameWorld w, Func<GameWorldState, bool> met, int most = 600) { for (var n = 0; n < most; n++) { if (met(w.State())) return n; w.StepPart(); } return -1; }
        static bool Flying(GameWorldState s) => s.Effects.Any(e => e.Kind == "arrow");
        GameWorld Ready() { var w = World(); w.Input(new() { Type = "toggleCombat" }); return w; }

        var click = Ready(); click.Input(new() { Type = "attack", TargetId = "d1" }); var leaves = Until(click, Flying); var early = Who(click, "d1").Hp; var lands = Until(click, s => s.Log.Any(e => e.Kind == "hit"));
        check(Math.Abs((leaves - 1) * GameWorld.PartSeconds - .3) < .02 && early == 1000 && lands * GameWorld.PartSeconds is > .25 and < .4 && Same(Who(click, "d1").Hp, 1000 - 10 * might) && Who(click, "player").X == 10,
            $"bow: a click draws, looses in {(leaves - 1) * GameWorld.PartSeconds * 1000:0} ms and the arrow hits when it gets there, {lands * GameWorld.PartSeconds * 1000:0} ms later, from where the hero stands");
        // The head: seldom, oftener from a fully drawn bow, by the same rule for everybody; a helmet takes most of what it adds.
        double Often(bool full) => Enumerable.Range(1, 4000).Count(i => GameWorld.InHead("fx-" + i, "d" + i % 7, full)) / 40.0; double quick = Often(false), drawnFull = Often(true);
        check(Math.Abs(quick - GameWorld.HeadPercent) < 2 && Math.Abs(drawnFull - GameWorld.HeadFullPercent) < 2.5, $"head: of a hundred arrows that hit, {quick:0.0} go into the head, {drawnFull:0.0} from a fully drawn bow");
        (GameEvent Hit, GameWorldState After) IntoHead(ProjectDocument range, string target, Func<GameWorldState, GameWorldState>? dress = null)
        {
            var w = new GameWorld(range); w.Input(new() { Type = "toggleCombat" }); var s = w.State(); var serial = Enumerable.Range(500, 5000).First(i => GameWorld.InHead("fx-" + i, target, false));
            var them = target == "player" ? s.Actors[0] : s.Actors.Single(a => a.Id == target); var by = target == "player" ? "d1" : "player";
            s.Effects.Add(new() { Id = "fx-" + serial, OwnerId = by, SkillId = "shot", Kind = "arrow", X = them.X - 2, Z = them.Z, DirX = 1, DirZ = 0, Time = 0, Traveled = 0, Damage = 100, Push = 0, Speed = 20, Range = 10 });
            var at = GameWorld.Restore(range, dress?.Invoke(s) ?? s, s.Actors.Count); Until(at, x => x.Log.Any(e => e.Kind == "hit")); var end = at.State(); return (end.Log.First(e => e.Kind == "hit"), end);
        }
        ItemDefinition Hat(string id, double armor) => new() { Id = id, Name = id, Kind = "armor", Price = 1, Slot = "head", Armor = armor, VisualModuleId = "helmets_0" };
        var hatted = project with { Items = [.. project.Items, Hat("helm", 4), Hat("circlet", 0)] };
        var knights = project with { Characters = [.. project.Characters.Select(c => c.Id == "dummy" ? c with { MotionSet = "look:knight" } : c)] };
        var bald = IntoHead(project, "d1"); var knight = IntoHead(knights, "d1"); double hero0 = IntoHead(hatted, "player").Hit.Amount!.Value, circlet = IntoHead(hatted, "player", s => s with { EquippedHeadId = "circlet" }).Hit.Amount!.Value,
            helm = IntoHead(hatted, "player", s => s with { EquippedHeadId = "helm" }).Hit.Amount!.Value;
        check(bald.Hit is { Headshot: true, Shot: true } && bald.Hit.Text.Contains("в голову") && Same(bald.Hit.Amount!.Value, 100 * GameWorld.HeadHarm) && Same(knight.Hit.Amount!.Value, 100 * (1 + (GameWorld.HeadHarm - 1) * GameWorld.HelmetLeaves)),
            $"head: an arrow in a bare head does {bald.Hit.Amount:0} for 100, in the helmet of a knight {knight.Hit.Amount:0}");
        check(hero0 > 165 && Same(hero0, circlet) && helm < 118, $"head: the hero is hit by the same rule ({hero0:0}), a helmet saves the head ({helm:0}), a circlet does not ({circlet:0})");
        var pierced = new CombatFeel(); pierced.Read(bald.After with { Log = [] }, 10); pierced.Read(bald.After, 10); var inHead = pierced.Body.Arrows("d1", 10).Single();
        check(inHead is { InHead: true, InShield: false, U: > .27 and < .7, V: > .4 and < .53 } && !pierced.Body.Wounds("d1", false).Any() && pierced.Body.Wounds("d1", true).Count() == 1 && pierced.Calls(10).Single() is { OnHero: false } && !pierced.Calls(12).Any(),
            "head: the arrow stands in the head, blood is on the face, and a word says so for a moment");
        var hold = Ready(); hold.Input(new() { Type = "attack", TargetId = "d1", Held = true }); for (var i = 0; i < 60; i++) hold.StepPart(); var full = Who(hold, "player"); hold.Input(new() { Type = "release" });
        Until(hold, Flying); var fast = hold.State().Effects.Single(); Until(hold, s => s.Log.Any(e => e.Kind == "hit"));
        check(full.Heavy == true && fast.Speed > 20 && Same(Who(hold, "d1").Hp, 1000 - 20 * might), "bow: kept down, the string is drawn full: a faster arrow, twice the harm");
        // A bow that shoots things out of the bag: one an arrow, none without them; the trader sells them by the bundle.
        ItemDefinition arrowItem = new() { Id = "arrows", Name = "Стрелы", Kind = "material", Price = 1, MassGrams = 40 };
        var counted = project with { Items = [.. project.Items.Select(i => i.Id == "bow" ? i with { Attacks = [shot with { AmmoItemId = "arrows" }] } : i), arrowItem],
            Characters = [.. project.Characters.Select(c => c.Id == "archer" ? c with { Role = "neutral", AggroRadius = 0, ShopItemIds = ["arrows"] } : c)], Gameplay = project.Gameplay! with { StartingGold = 45 },
            Placements = [.. project.Placements.Select(p => p.Id == "a1" ? p with { X = 10, Z = 31.5 } : p)] };
        var quiver = new GameWorld(counted); quiver.Input(new() { Type = "toggleCombat" }); quiver.Input(new() { Type = "attack", TargetId = "d1" }); for (var i = 0; i < 90; i++) quiver.StepPart();
        check(Who(quiver, "d1").Hp == 1000 && quiver.State().Effects.Count == 0 && quiver.State().Log.Count(e => e.Text.Contains("Нечем стрелять")) == 1, "bow: without arrows it does not shoot and says so once");
        quiver.Input(new() { Type = "interact", TargetId = "a1" }); quiver.Step(); quiver.Step();
        for (var i = 0; i < 3; i++) quiver.Input(new() { Type = "buyItem", ItemId = "arrows", Quantity = InventoryRules.SoldBy(counted, arrowItem) });
        check(quiver.ShopNpcId == "a1" && quiver.Bag.Count(id => id == "arrows") == 40 && quiver.Gold == 5, "bow: arrows are bought by twenty, a third bundle is not to be had for 5 gold");
        quiver.Input(new() { Type = "attack", TargetId = "d1" }); for (var i = 0; i < 10; i++) quiver.StepPart(); var drawn = quiver.Bag.Count(id => id == "arrows"); Until(quiver, Flying);
        check(drawn == 40 && quiver.Bag.Count(id => id == "arrows") == 39, $"bow: the arrow leaves the bag when the string is let go ({drawn}, then {quiver.Bag.Count(id => id == "arrows")}; {quiver.State().Effects.Count} in the air)");
        check(GameplayRules.Diagnose(counted with { Items = [.. counted.Items.Where(i => i.Id != "arrows")] }).Errors.Any(e => e.Path == "items[bow].attacks"), "bow: arrows that do not exist are reported");
        // The arrow stays in whom it hit, turns and falls with the body, and goes some time after the fight; blood goes with healing.
        var struck = click.State(); var seen = new CombatFeel(); seen.Read(struck with { Log = [] }, 10); seen.Read(struck, 10); var dummy = struck.Actors.Single(a => a.Id == "d1");
        var inside = seen.Body.Arrows("d1", 10).Single(); var torn = seen.Body.Wounds("d1", false).Single();
        check(struck.Log.Single(e => e.Kind == "hit").Shot == true && inside is { InShield: false, U: > .2 and < .8, V: > .4 and < .8, Shown: 1 } && (torn.Kind, torn.U, torn.V) == ("pierce", inside.U, inside.V)
            && Math.Sign(inside.DirX) == (dummy.FacingX < 0 ? -1 : 1), "marks: an arrow stands in the chest it hit from the side it came, in the frame it hit");
        seen.Read(struck, 10 + BodyMarks.ArrowSeconds - .5); var fading = seen.Body.Arrows("d1", 10 + BodyMarks.ArrowSeconds - .5).Single().Shown; seen.Read(struck, 11 + BodyMarks.ArrowSeconds);
        var later = seen.Body.Arrows("d1", 11 + BodyMarks.ArrowSeconds).Any(); var bloody = seen.Body.Wounds("d1", false).Any();
        GameWorldState With(Func<ActorState, ActorState> change) { var s = click.State(); var i = s.Actors.FindIndex(a => a.Id == "d1"); s.Actors[i] = change(s.Actors[i]); return s; }
        seen.Read(With(a => a with { Hp = a.MaxHp }), 40); check(fading is > 0 and < 1 && !later && bloody && !seen.Body.Any("d1"), "marks: arrows fade after the fight, blood stays until the wound is healed");
        var twice = With(a => a with { Hp = a.Hp - 10 }); twice.Log.Add(twice.Log.Last(e => e.Kind == "hit") with { Tick = twice.Log[^1].Tick + 5, Shot = null, Amount = 10 });
        var cutUp = new CombatFeel(); cutUp.Read(struck with { Log = [] }, 10); cutUp.Read(struck, 10); cutUp.Read(twice, 11);
        check(cutUp.Body.Wounds("d1", false).Count() == 2 && cutUp.Body.Wounds("d1", true).Count() == 1 && cutUp.Body.Arrows("d1", 11).Count() == 1, "marks: a second wound bloodies the clothes and marks the face");
        var bled = false; List<string> Marks(Func<GameEvent, GameEvent> blow)
        {
            var end = With(a => a with { Hp = a.Hp - 40 }); var one = end.Log.Last(e => e.Kind == "hit") with { Shot = null, Amount = 10 }; end.Log.Clear();
            for (var i = 0; i < 4; i++) end.Log.Add(blow(one with { Tick = one.Tick + 9 * i }));
            var f = new CombatFeel(); f.Read(end with { Log = [] }, 10); f.Read(end, 10); bled = f.Drops(10).Any(); return [.. f.Body.Wounds("d1", false).Concat(f.Body.Wounds("d1", true)).Select(w => w.Kind).Distinct()];
        }
        var byFists = Marks(e => e with { Blunt = true }); var clean = !bled; var byHeavy = Marks(e => e with { Heavy = true }); var byBlade = Marks(e => e);
        check(clean && bled && byFists.Contains("bruise") && !byFists.Intersect(["blood", "smear", "cut", "chop", "face-splash", "face-chop"]).Any() && byHeavy.Contains("chop") && byHeavy.Contains("face-chop") && byBlade.All(k => k is "blood" or "smear" or "cut" or "scrape" or "face-splash"),
            "marks: fists leave bruises and no blood, a heavy blade a deep wound, an ordinary one blood and cuts");
        var fell = new CombatFeel(); fell.Read(struck with { Log = [] }, 10); fell.Read(struck, 10); fell.Read(With(a => a with { Action = "dead", Hp = 0 }), 11);
        var risen = click.State(); risen.Actors.Add(dummy with { Id = "d1-corpse-9", Action = "dead", Hp = 0 }); fell.Read(risen, 12);
        check(fell.Body.Arrows("d1-corpse-9", 12).Any() && !fell.Body.Any("d1"), "marks: the fallen body keeps its arrows, who comes back to life has none");
        HudChecks.Run(click.State(), check); SprintChecks.Run(project, check); StepsChecks.Run(check); SensesChecks.Run(check); ThingsChecks.Run(check); LeapChecks.Run(check); SkillBarChecks.Run(check); BeastChecks.Run(check);
        // Who steps aside is missed, and the arrow ends in the ground.
        var miss = Ready(); miss.Input(new() { Type = "attack", TargetId = "d1" }); Until(miss, Flying); miss.Input(new() { Type = "stop" }); var moved = miss.State(); var k = moved.Actors.FindIndex(a => a.Id == "d1"); moved.Actors[k] = moved.Actors[k] with { Z = 33 };
        var flown = GameWorld.Restore(project, moved, moved.Actors.Count); Until(flown, s => s.Effects.Any(e => e.Kind == "stuck")); var stuck = flown.State().Effects.Single(); Until(flown, s => s.Effects.Count == 0, 800);
        check(Who(flown, "d1").Hp == 1000 && Math.Abs(stuck.X - 21) < .5 && flown.State().Effects.Count == 0, $"bow: an arrow in the air survives a save, misses who stepped aside, sticks in the ground ({stuck.X - 10:0.0} m away) and is gone later");
        var step = Ready(); step.Input(new() { Type = "attack", TargetId = "d1" }); for (var i = 0; i < 6; i++) step.StepPart(); step.Input(new() { Type = "moveTo", X = 5, Z = 30 }); for (var i = 0; i < 60; i++) step.StepPart();
        check(step.State().Effects.Count == 0 && Who(step, "player").X < 9, "bow: a step while drawing calls the shot off");
        // The archer: shoots from afar; a shield stops the arrow, a guard in time turns it aside, bare hands or a bow do not hold it.
        (GameWorld World, double Lost) Shot(bool shield, bool guard, bool parry)
        {
            var w = World(72, shield); if (guard) w.Input(new() { Type = "toggleCombat" });
            Until(w, s => s.Effects.Any(e => e.Kind == "arrow")); var hp = Who(w, "player").Hp;
            if (parry) Until(w, s => s.Effects.Any(e => e.Kind == "arrow" && e.X - s.Actors[0].X < 2));
            if (guard) w.Input(new() { Type = "guard", X = 80, Z = 30 });
            for (var i = 0; i < (parry ? 9 : 0); i++) w.StepPart();
            Until(w, s => !s.Effects.Any(e => e.Kind == "arrow")); return (w, hp - Who(w, "player").Hp);
        }
        var open = Shot(false, false, false); var shielded = Shot(true, true, false); var bare = Shot(false, true, false); var turned = Shot(false, true, true);
        check(open.Lost is 10 or 20 && Who(open.World, "a1").X > 76, $"bow: an archer shoots from afar and hits who stands still ({open.Lost})");
        check(shielded.Lost == 0 && shielded.World.State().Log.Any(e => e.Kind == "block") && bare.Lost > 0, $"bow: a raised shield stops the arrow whole, a guard without one does not ({shielded.Lost}, {bare.Lost})");
        check(turned.Lost == 0 && turned.World.State().Log.Any(e => e.Kind == "parry") && Who(turned.World, "a1").Action != "stagger", $"bow: a guard in time turns the arrow aside, the far archer keeps its feet ({turned.Lost})");
        var near = World(77.5); var from = Who(near, "a1").X; Until(near, Flying); for (var i = 0; i < 40; i++) near.StepPart();
        check(Who(near, "a1").X > from + .5, $"bow: an archer steps back from an enemy come too near ({Who(near, "a1").X - from:0.0} m)");
    }
}
