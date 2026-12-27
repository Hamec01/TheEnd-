using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;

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

        var town = World(Npc("trader", 26, 50)); var visit = new GameWorld(town); visit.Input(new() { Type = "approach", TargetId = "npc-trader" }); For(visit, 3); var beside = Hero(visit);
        check(beside.Order == "none" && Math.Abs(26 - beside.X) is > 1 and < 1.7 && visit.State().ActiveDialogue is null && !visit.CombatMode, $"approach: the hero stops {26 - beside.X:0.0} m from the trader and does not speak first");
        var chase = new GameWorld(World(Npc("hare", 24, 50))); chase.Input(new() { Type = "approach", TargetId = "npc-hare" }); For(chase, 1); check(Hero(chase) is { Order: "approach", Moving: true } && chase.State().Actors[1].Hp == chase.State().Actors[1].MaxHp && !chase.CombatMode, "approach: after one who runs away the hero goes on, without touching a weapon");

        CharacterDefinition Who(string id) => town.Characters.First(c => c.Id == id); var trader = visit.State().Actors[1]; var card = TargetCard.Of(trader, Who("trader"), false); var hare = TargetCard.Of(chase.State().Actors[1] with { Mood = GameWorld.Alert, Hp = 1 }, Who("hare"), false);
        check(card is { Talks: true, Share: 1 } && card.Hint.Contains("поговорить") && !hare.Talks && hare.About.Contains("насторожен") && hare.Share < .5 && hare.Hint.Contains("оружие"), $"card: «{card.Name}, {card.About}», «{hare.Name}, {hare.About}, {hare.Health}»");
        foreach (var (w, h) in new[] { (1024, 600), (1904, 993), (3840, 2160) })
        {
            var at = TargetCard.At(w, h, 148); var hud = PlayerHud.For(w, h).Panel;
            check(at.Panel.X + at.Panel.Width <= w && at.Panel.Y >= 148 && at.Panel.X > hud.X + hud.Width && at.Portrait.Y + at.Portrait.Height <= at.Panel.Y + at.Panel.Height && at.Bar.X >= at.Portrait.X + at.Portrait.Width && at.Bar.X + at.Bar.Width <= at.Panel.X + at.Panel.Width, $"card: at {w}×{h} it lies under the small map and beside the hero's corner");
        }
    }
}
