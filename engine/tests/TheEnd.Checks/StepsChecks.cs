using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>Sneaking, the hop, walking up to somebody and the card of the one picked.</summary>
static class StepsChecks
{
    private const double Part = GameWorld.PartSeconds;
    internal static ProjectDocument World(params WorldPlacement[] more)
    {
        var fists = new AttackProfile { Damage = 10, Range = 1.2, ArcDegrees = 100, WindupMs = 100, ActiveMs = 100, RecoveryMs = 100 };
        CharacterDefinition Someone(string id, string role, double aggro) => new() { Id = id, Name = id, Role = role, MaxHp = 100, Armor = 0, MoveSpeed = 4, AggroRadius = aggro, RewardGold = 0, RewardXp = 0, Attack = fists };
        var p = new ProjectDocument
        {
            SchemaVersion = 1, Id = "project-steps", Name = "Шаги", Revision = 1, Assets = [], Spaces = [new() { Id = "world-main", Width = 100, Depth = 100, ChunkSize = 64, ReferenceAssetId = null }], Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }],
            Placements = [new() { Id = "spawn", AssetId = "a", SpaceId = "world-main", X = 20, Z = 50, Width = 1, Height = 1, Rotation = 0, Kind = "spawn" }, .. more],
            Characters = [Someone("hero", "player", 0), Someone("trader", "neutral", 0), Someone("bandit", "hostile", 8)], Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = [] }
        };
        return p with { Characters = [.. p.Characters, ContentAuthoring.NewHare(p) with { Id = "hare" }, ContentAuthoring.NewWolf(p, "beast:wolf_grey") with { Id = "wolf", Nature = new() { Aggression = 0 } }] };
    }
    internal static WorldPlacement Npc(string who, double x, double z) => new() { Id = "npc-" + who, AssetId = "a", SpaceId = "world-main", X = x, Z = z, Width = 1, Height = 1, Rotation = 0, Kind = "npc", Overrides = new() { Links = new() { DefinitionId = who } } };
    private static WorldPlacement Thing(double x, double height, double depth) => new() { Id = "thing", AssetId = "a", SpaceId = "world-main", X = x, Z = 50, Width = .6, Height = height, Rotation = 0, Kind = "prop", Overrides = new() { Physics = new() { Solid = true, Shape = "box", Width = .5, Depth = depth, Radius = 0, Movable = false } } };
    internal static void For(GameWorld w, double seconds) { for (var n = 0; n < Math.Round(seconds / Part); n++) w.StepPart(); }
    private static ActorState Hero(GameWorld w) => w.State().Actors[0];
    private static GameWorld Going(ProjectDocument p, params string[] keys) { var w = new GameWorld(p); foreach (var key in keys) w.Input(new() { Type = key }); w.Input(new() { Type = "moveTo", X = 60, Z = 50 }); return w; }

    /// <summary>Forty seconds of the hero swinging at one armed enemy: how often it makes the quick step, and the shortest time between two such steps.</summary>
    private static (int Quick, double Shortest) StepsOutBy(long dexterity)
    {
        var blade = new ItemDefinition { Id = "blade", Name = "blade", Kind = "weapon", Description = "", Price = 0, Attack = new() { Damage = 1, Range = 1.4, ArcDegrees = 100, WindupMs = 400, ActiveMs = 100, RecoveryMs = 300 } };
        var p = World(Npc("bandit", 21.6, 50)); p = p with { Items = [blade], Characters = [.. p.Characters.Select(c => c.Id == "bandit" ? c with { WeaponItemId = "blade", MaxHp = 100000, Stats = new() { Dexterity = dexterity } } : c.Id == "hero" ? c with { MaxHp = 100000 } : c)] };
        var w = new GameWorld(p).Alerted(p); w.Input(new() { Type = "toggleCombat" }); var quick = 0; double shortest = 99, last = -99; var before = false;
        for (var i = 0; i < 40 / Part; i++)
        {
            var foe = w.State().Actors[1]; if (Hero(w).Action == "idle") w.Input(new() { Type = "strike", X = foe.X, Z = foe.Z }); w.StepPart(); var fast = w.StepsOutNow(foe.Id);
            if (fast && !before) { quick++; shortest = Math.Min(shortest, i * Part - last); last = i * Part; }
            before = fast;
        }
        return (quick, shortest);
    }

    public static void Run(Action<bool, string> check)
    {
        var field = World(); var walks = Going(field); var sneaks = Going(field, "sneak"); var both = Going(field, "sprint", "sneak"); foreach (var w in new[] { walks, sneaks, both }) For(w, 1);
        double walked = Hero(walks).X - 20, crept = Hero(sneaks).X - 20;
        check(Math.Abs(crept / walked - GameWorld.SneakPace) < .02 && Math.Abs(Hero(both).X - 20 - crept) < .01 && both.Stamina == both.MaxStamina && sneaks.State().Sneaking == true && walks.State().Sneaking is null, $"sneak: {crept:0.0} m a second instead of {walked:0.0}, with the run button held too, and it costs nothing");
        sneaks.Input(new() { Type = "unsneak" }); For(sneaks, .2); check(!sneaks.Sneaking && !GameWorld.Restore(field, both.State(), 0).Sneaking, "sneak: let go, the hero straightens; a save forgets the held button");

        var stands = new GameWorld(field); stands.Input(new() { Type = "jump" }); For(stands, .2); var air = stands.State(); For(stands, .3);
        check(air.Hop is not null && stands.State().Hop is null && Hero(stands) is { X: 20, Z: 50 } && Math.Abs(stands.MaxStamina - stands.Stamina - GameWorld.HopCost) < .01, "hop: on the spot it is up and down in the same place and takes a little stamina");
        double Hopped(ProjectDocument p, params string[] keys)
        {
            var w = Going(p, keys); For(w, .3); var from = Hero(w).X; w.Input(new() { Type = "jump" }); For(w, GameWorld.HopSeconds); return Hero(w).X - from;
        }
        double plain = Hopped(field), running = Hopped(field, "sprint"), quietly = Hopped(field, "sneak");
        check(Math.Abs(plain - GameWorld.HopMetres) < .15 && running > plain * 1.4 && quietly < plain * .7, $"hop: {plain:0.0} m at a walk, {running:0.0} at a run, {quietly:0.0} sneaking");
        double Past(ProjectDocument p) { var w = Going(p); while (Hero(w).X < 24.3) w.StepPart(); w.Input(new() { Type = "jump" }); For(w, GameWorld.HopSeconds); return Hero(w).X; }
        double low = Past(World(Thing(25, 1, 30))), high = Past(World(Thing(25, 3, 30)));
        check(low > 25.3 && high < 24.8, $"hop: over a low fence at 25 (lands at {low:0.0}), not through a high wall (stays at {high:0.0})");

        var middle = Going(field); For(middle, .3); middle.Input(new() { Type = "jump" }); For(middle, .2); var again = GameWorld.Restore(field, middle.State(), 0); var landed = middle.State().Hop!.X;
        middle.Input(new() { Type = "jump" }); For(middle, .25); For(again, .25); check(middle.State().Hop is null && again.State().Hop is null && Math.Abs(Hero(again).X - Hero(middle).X) < .01 && Hero(again).X >= landed - .01, "hop: a save made in the air lands in the same place, and there is no second hop in the air");
        var tired = Going(field, "sprint"); while (tired.Stamina >= GameWorld.HopCost) tired.StepPart(); tired.Input(new() { Type = "jump" }); check(tired.State().Hop is null, "hop: refused without the strength for it");

        // Dexterity and constitution carry farther and higher, and never over a cliff.
        StatPoints All(long d, long c) => new() { Dexterity = d, Constitution = c }; var first = HeroRules.Hop(null, null, null); var best = HeroRules.Hop(All(95, 95), null, null); var heavy = HeroRules.Hop(All(95, 95), null, "heavy"); var beyond = HeroRules.Hop(All(900, 900), null, null);
        check(Math.Abs(best.Metres - 4) < 1e-9 && Math.Abs(best.Clears - 2.3) < 1e-9 && beyond == best && Math.Abs(first.Clears - 1.5) < 1e-9 && heavy.Metres < best.Metres * .8 && heavy.Clears < best.Clears && best.Clears < Relief.Cliff && HeroRules.Hop(All(50, 0), null, null).Metres > HeroRules.Hop(All(0, 50), null, null).Metres && HeroRules.Hop(All(0, 50), null, null).Clears > first.Clears,
            $"hop: {first.Metres:0.0} m far and {first.Clears:0.0} high at first, {best.Metres:0.0} and {best.Clears:0.0} at the most, {heavy.Metres:0.0} and {heavy.Clears:0.0} in heavy armour");
        GameWorld Trained(ProjectDocument p, StatPoints points) => GameWorld.Restore(p, new GameWorld(p).State() with { SpentPoints = points }, 0);
        double Leapt(StatPoints points, double height) { var p = World(Thing(25, height, 30)); var w = Trained(p, points); w.Input(new() { Type = "moveTo", X = 60, Z = 50 }); while (Hero(w).X < 24.2) w.StepPart(); w.Input(new() { Type = "jump" }); For(w, GameWorld.HopSeconds); return Hero(w).X; }
        check(Leapt(new(), 2.1) < 24.8 && Leapt(All(95, 95), 2.1) > 25.3 && Leapt(All(95, 95), 2.5) < 24.8, "hop: a fence of 2.1 m stops a beginner and not a master, one of 2.5 m stops both");

        // The quick step: toward the pointer or straight back, for stamina, out of a blow and never through a wall.
        var steps = new GameWorld(field); steps.Input(new() { Type = "dodge", X = 20, Z = 60 }); For(steps, .1); var going = steps.Stepping; For(steps, .15); var aside = Hero(steps); steps.Input(new() { Type = "dodge", X = 20, Z = 60 }); For(steps, .1); var soon = Hero(steps).Z;
        check(going && Math.Abs(aside.Z - 51.5) < .05 && Math.Abs(aside.X - 20) < .01 && soon == aside.Z && Math.Abs(steps.MaxStamina - steps.Stamina - 10) < .01, $"step: {aside.Z - 50:0.0} m aside in a fifth of a second for 10 stamina, not twice in a row");
        var backs = new GameWorld(field); var looked = Hero(backs).FacingX; backs.Input(new() { Type = "dodge" }); For(backs, .25); check((Hero(backs).X - 20) * looked < -1.4 && Hero(backs).FacingX == looked, "step: with no direction straight back, still facing the enemy");
        var walled = new GameWorld(World(Thing(21, 3, 30))); walled.Input(new() { Type = "dodge", X = 30, Z = 50 }); For(walled, .3); check(Hero(walled).X < 20.8, "step: never through a wall");
        var armoured = HeroRules.QuickStep(null, null, "heavy"); var free = HeroRules.QuickStep(null, null, null); check(armoured.Metres < free.Metres * .75 && armoured.Cost > free.Cost * 1.4 && HeroRules.QuickStep(All(95, 0), null, null).Metres > 2.3, $"step: {free.Metres:0.0} m for {free.Cost:0}, in heavy armour {armoured.Metres:0.0} m for {armoured.Cost:0}");
        // Against a real blow: who steps back in time is not hit, who stands is; and the answer may come at once.
        {
            var slow = new AttackProfile { Damage = 10, Range = 1.2, ArcDegrees = 100, WindupMs = 500, ActiveMs = 100, RecoveryMs = 600 }; var p = World(Npc("bandit", 21.3, 50)); p = p with { Characters = [.. p.Characters.Select(c => c.Id == "bandit" ? c with { Attack = slow, MoveSpeed = .01 } : c)] };
            (double Lost, bool Struck) Meets(bool steps) { var w = new GameWorld(p).Alerted(p); w.Input(new() { Type = "toggleCombat" }); for (var i = 0; i < 600 && w.State().Actors[1].Action != "windup"; i++) w.StepPart(); For(w, .2); if (steps) w.Input(new() { Type = "dodge", X = 10, Z = 50 }); For(w, .25); var before = w.State().Actors[1].Hp; if (steps) { w.Input(new() { Type = "strike", X = 21.3, Z = 50 }); w.StepPart(); } var struck = Hero(w).Action == "windup"; For(w, .3); return (Hero(w).MaxHp - Hero(w).Hp, struck); }
            var stood = Meets(false); var stepped = Meets(true); check(stood.Lost > 0 && stepped.Lost == 0 && stepped.Struck, $"step: a blow that hits one who stands (−{stood.Lost:0}) misses one who steps back (−{stepped.Lost:0}), and the answer comes at once ({stepped.Struck})");
        }

        // An armed enemy leaves the line of the hero's raised blow by itself: sometimes, the nimble more often, and never twice in a breath.
        var usual = StepsOutBy(5); var nimble = StepsOutBy(90); check(usual.Quick > 0 && nimble.Quick > usual.Quick && usual.Shortest > 3 && nimble.Shortest > 1.8, $"step: an armed enemy steps out of a blow by itself, {usual.Quick} times in forty seconds, a nimble one {nimble.Quick}; at least {usual.Shortest:0.0} and {nimble.Shortest:0.0} s apart");

        var town = World(Npc("trader", 26, 50)); var visit = new GameWorld(town); visit.Input(new() { Type = "approach", TargetId = "npc-trader" }); For(visit, 3); var beside = Hero(visit);
        check(beside.Order == "none" && Math.Abs(26 - beside.X) is > 1 and < 1.7 && visit.State().ActiveDialogue is null && !visit.CombatMode, $"approach: the hero stops {26 - beside.X:0.0} m from the trader and does not speak first");
        var chase = new GameWorld(World(Npc("hare", 24, 50))); chase.Input(new() { Type = "approach", TargetId = "npc-hare" }); For(chase, 1); check(Hero(chase) is { Order: "approach", Moving: true } && chase.State().Actors[1].Hp == chase.State().Actors[1].MaxHp && !chase.CombatMode, "approach: after one who runs away the hero goes on, without touching a weapon");

        CharacterDefinition Who(string id) => town.Characters.First(c => c.Id == id); var trader = visit.State().Actors[1]; var card = TargetCard.Of(trader, Who("trader"), false); var hare = TargetCard.Of(chase.State().Actors[1] with { Mood = GameWorld.Alert, Hp = 1 }, Who("hare"), false);
        check(card is { Talks: true, Share: 1 } && card.Hint.Contains("поговорить") && !hare.Talks && hare.About.Contains("насторожен") && hare.Share < .5 && hare.Hint.Contains("оружие"), $"card: «{card.Name}, {card.About}», «{hare.Name}, {hare.About}, {hare.Health}»");
        foreach (var (w, h) in new[] { (1024, 600), (1904, 993), (3840, 2160) })
        {
            var at = TargetCard.At(w, h); var hud = PlayerHud.For(w, h).Panel; var map = PlayerHud.For(w, h).Map;
            check(at.Panel.X + at.Panel.Width <= w && at.Panel.Y >= map.Y + map.Height && at.Panel.X > hud.X + hud.Width && at.Portrait.Y + at.Portrait.Height <= at.Panel.Y + at.Panel.Height && at.Bar.X >= at.Portrait.X + at.Portrait.Width && at.Bar.X + at.Bar.Width <= at.Panel.X + at.Panel.Width, $"card: at {w}×{h} it lies under the small map and beside the hero's corner");
        }
    }
}
