using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime.Gameplay;

/// <summary>
/// Real-time RPG rules for one Play session: movement, melee actions with hit geometry,
/// enemy AI, arenas, quests and the bag. Everything is data-driven by the published
/// project; no scenario names exist here. Fixed 30 Hz step keeps results independent of FPS.
/// </summary>
public sealed partial class GameWorld
{
    public const double TickSeconds = 1.0 / 30;
    /// <summary>Walking and blows are worked out in parts of a tick: orders are answered and blows timed twice as finely as the world's slow life goes.</summary>
    public const int PartsPerTick = 2;
    public const double PartSeconds = TickSeconds / PartsPerTick;
    public const double ActorRadius = .4;
    public const double InteractDistance = 2.2;
    public const string PlayerId = "player";
    public static readonly CharacterDefinition DefaultHero = new()
    {
        Id = "builtin-hero", Name = "Герой", Role = "player", MaxHp = 100, Armor = 0, MoveSpeed = 4.5, AggroRadius = 0, RewardGold = 0, RewardXp = 0,
        Attack = new() { Damage = 8, Range = 1.4, ArcDegrees = 100, WindupMs = 150, ActiveMs = 120, RecoveryMs = 250 }
    };

    private sealed class Actor
    {
        public required string Id; public required string CharacterId; public string? PlacementId; public required string Team;
        /// <summary>The face and clothes of this one, when they are not those of the character: neighbours differ.</summary>
        public string? Looks;
        /// <summary>What the body does while they speak, seconds left of it; and how they stay at their place (GameWorld.Tales).</summary>
        public string? Gesture, Pose; public double GestureFor;
        public double X, Z, HomeX, HomeZ, FacingX = 1, FacingZ, Hp, MaxHp, ActionTime, PushX, PushZ;
        public string Action = "idle"; public long ActionId; public double AttackFacingX = 1, AttackFacingZ;
        /// <summary>A charged blow: the weapon stays raised at the end of the windup until the player lets go.</summary>
        public bool Held;
        /// <summary>The player's attack button is down: the next blow stays raised until it is let go. Heavy: this blow has gathered its full strength.</summary>
        public bool Pressed, Heavy;
        /// <summary>An archer stepping back from an enemy come too near, seconds left; whom it last fought.</summary>
        public double BackOff; public string? LastTargetId;
        /// <summary>Tactics: how long it still waits, whose turn it is and since when, how long it has walked round a guard, which way it goes round, the last action it has thought over.</summary>
        public double Wait, EngagedFor, Flank; public bool Engaged, WasGuarding; public int Side = 1; public long DoneId;
        /// <summary>Guard: the button was let go during the parry window (the guard ends with it); a blow was parried in this guard; how long an NPC holds it.</summary>
        public bool GuardLetGo, Parried; public double GuardFor;
        /// <summary>How long this stagger lasts, seconds, when something stronger than a parry caused it; 0 is the ordinary one.</summary>
        public double StunFor;
        /// <summary>The weapon stays for a moment in what it met, seconds left, and the blow it has already stayed in. A guard has thrown the blow back: how far it had gone, 0..1.</summary>
        public double Stuck; public long StuckIn; public double? StoppedAt;
        /// <summary>The hero's next ordinary blow is not ready yet, seconds: walking off cuts the recovery short, it does not make the arm quicker.</summary>
        public double NextBlow;
        /// <summary>Flies back from a blow of a shield: no steps until it stops.</summary>
        public bool Thrown;
        /// <summary>Bones that rise again (GameWorld.Bones): how often they have fallen, seconds until they gather, crawling to the end and for how long, covering the skull in a corner.</summary>
        public int Falls; public double Scatter, CrawlTime, Fled, Winded; public bool Crawls, Cowers;
        /// <summary>The last tick this one stood in a talk.</summary>
        public long Stood;
        /// <summary>This stagger is a fall: they lie until it is over (GameWorld.Slam).</summary>
        public bool Down;
        /// <summary>Open wounds: how long they bleed yet, how much they take in a second, whose work they are.</summary>
        public double BleedLeft, BleedRate; public double BurnFor, BurnBeat; public string? BurnBy; public string? BleedBy;
        /// <summary>A beast: what it is at (asleep, howling, snarling, eating) and for how long yet; the painted land it belongs to, how far it has grown (1 is grown up), how hungry it is.</summary>
        public string? Mood; public double MoodFor; public string? HabitatId; public double Growth = 1, Hunger; public bool Leader; public Band? Band;
        /// <summary>Whom a beast hunts, or which beast a person keeps off: these two may harm each other whatever their teams.</summary>
        public string? Quarry;
        /// <summary>A carpenter: the thing taken on, and the one under the hammer now.</summary>
        public string? JobId, Mends;
        /// <summary>A ploughman: what they do to the bed now, how long they have been at it and how long it takes, and the sheaves in their arms (GameWorld.Fields).</summary>
        public string? Work; public double WorkDone, WorkTakes; public long Load; public string? LoadItem, Hauling;
        /// <summary>A beast in a fight (GameWorld.Pack): stepping aside and where to, pretending an attack, having just done so, how long it has looked for its moment, the last blow it has seen coming.</summary>
        public double Dodge, DodgeX, DodgeZ, Feint, Patience; public bool Pretended; public long SeenId;
        /// <summary>A quick step out of a blow's way: the whole of it, seconds left, seconds until the next (GameWorld.QuickStep).</summary>
        public double StepX, StepZ, StepFor, StepRest;
        /// <summary>Running away: how long yet and from where; how much of its breath it has spent. A person runs from beasts.</summary>
        public double Fright, FrightX, FrightZ, Breath; public bool Scared;
        /// <summary>How sure it is that the hero is near, 0..1, whether it knows it, and where they were last sensed (GameWorld.Senses).</summary>
        public double Notice, SenseX, SenseZ; public bool Aware;
        /// <summary>How far a dead body has rotted (GameWorld.Decay).</summary>
        public double Decay;
        /// <summary>A guard whose quarrel is over walks back to its post.</summary>
        public bool GoesHome;
        /// <summary>The guard was asked for while a swing was moving: it goes up the moment the swing is done.</summary>
        public bool GuardQueued; public double GuardX, GuardZ;
        public HashSet<string> HitIds = []; public string Order = "none"; public double OrderX, OrderZ; public string? OrderTargetId;
        /// <summary>Which of the things in the pouch the hero goes for; null is all of them.</summary>
        public long? OrderStack;
        public string? ArenaRunId; public double Respawn; public bool Moving; public string? LastAttackerId;
        public Dictionary<string, double> Cooldowns = new(StringComparer.Ordinal); public string? CastSkillId; public double CastX, CastZ;
        /// <summary>The blow under way and where its blade was at the last step.</summary>
        public AttackDefinition? Attack; public MeleeTrace.Blade Blade; public bool HasBlade;
        /// <summary>How much of its health the hero took: the hero's share of its experience.</summary>
        public double HeroDamage;
        /// <summary>The way it goes round something, and the tick from which it may look for another.</summary>
        public Way? Way; public long NextWay, NextLong; public Look? Look;
        /// <summary>How high above the ground it stands: nought on the ground, the height of the wall on top of one. HomeUp: its place is on a wall.</summary>
        public double Up; public bool HomeUp;
        /// <summary>A raider at the body it has torn, and for how long yet.</summary>
        public string? Feast; public double FeastFor;
        public bool Alive => Action != "dead";
    }
    private sealed record Obstacle(string PlacementId, string Shape, double X, double Z, double Radius, double HalfWidth, double HalfDepth, double Cos, double Sin)
    {
        /// <summary>A mountain stops by its drawing: then X, Z and the halves are those of the picture.</summary>
        public MountainShape? Outline { get; init; }
        public bool Mirrored { get; init; }
        /// <summary>A part of a wall: however short it is, nobody leaps over it.</summary>
        public bool Wall { get; init; }
        /// <summary>Low enough to be jumped over with an ordinary hop.</summary>
        public bool Low => Rises <= HopClears;
        /// <summary>How high it stands, metres: what a jump has to clear.</summary>
        public double Rises { get; init; } = double.MaxValue;
        /// <summary>How high it is, for what flies or looks over it; stairs rise from nothing.</summary>
        public double Tall { get; init; } = double.MaxValue;
        public TheEnd.Runtime.Library.StairsPlace? Stairs { get; init; }
        /// <summary>The leaves of a gate: in the way only while it is shut.</summary>
        public string? GateId { get; init; }
    }
    private sealed class Effect
    {
        public required string Id; public required string OwnerId; public required string SkillId; public required string Kind;
        public double X, Z, DirX, DirZ, Traveled, Time; public HashSet<string> HitIds = [];
        /// <summary>What an arrow carries from its bow.</summary>
        public double Damage, Push, Speed, Range; public bool Heavy, Strong;
        /// <summary>How high it flies above where a person on the ground would shoot, and how much it rises in a metre.</summary>
        public double Up, Rise;
        public bool Arrow => Kind is "arrow" or "stuck";
    }

    private readonly ProjectDocument project;
    private readonly Dictionary<string, CharacterDefinition> characters = new(StringComparer.Ordinal);
    private readonly TheEnd.Runtime.Library.SmithGoods.Book items = new();
    private readonly Dictionary<string, ArenaDefinition> arenas = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SkillDefinition> skills = new(StringComparer.Ordinal);
    private readonly List<Effect> effects = [];
    public const double BashRecoverySeconds = .35;
    private const double SkillRecoverySeconds = .15, ImpactSeconds = .45;
    private readonly List<QuestDefinition> questDefinitions;
    private readonly List<QuestInteractionDefinition> interactionDefinitions;
    private readonly List<DynamicQuestTemplate> dynamicTemplates;
    private readonly Dictionary<string, (WorldPlacement Placement, PrefabComponents Components)> placements = new(StringComparer.Ordinal);
    private readonly ChunkGrid<Obstacle> obstacles;
    private readonly CoverField covers;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(int X, int Z), Obstacle[]> coverObstacles = [];
    /// <summary>What may stop somebody at a point: objects, and the trees and mountains of the painted forests, worked out where somebody walks.</summary>
    private IEnumerable<Obstacle> ObstaclesNear(double x, double z, double radius)
    {
        foreach (var obstacle in obstacles.Near(x, z, radius)) if (obstacle.GateId is not { } gate || !GateOpen(gate)) yield return obstacle;
        foreach (var body in BodiesNear(x, z, radius)) yield return body.Shape;
        if (covers.Empty || x < 0) yield break; // no forest grows in a room
        const double side = 16;
        for (var cz = (int)Math.Floor((z - radius) / side); cz * side <= z + radius; cz++)
            for (var cx = (int)Math.Floor((x - radius) / side); cx * side <= x + radius; cx++)
            {
                if (!coverObstacles.TryGetValue((cx, cz), out var near))
                {
                    if (coverObstacles.Count > 8192) coverObstacles.Clear();
                    coverObstacles[(cx, cz)] = near = [.. covers.Items(cx * side - TerrainCovers.Wide, cz * side - 2, (cx + 1) * side + TerrainCovers.Wide, (cz + 1) * side + TerrainCovers.Wide)
                        .Select(CoverObstacle).OfType<Obstacle>().Where(o => Math.Abs(o.X - (cx + .5) * side) <= side / 2 + Math.Max(o.Radius, o.HalfWidth) && Math.Abs(o.Z - (cz + .5) * side) <= side / 2 + (o.Shape == "circle" ? o.Radius : o.HalfDepth))];
                }
                foreach (var obstacle in near) yield return obstacle;
            }
    }
    private static Obstacle? CoverObstacle(CoverItem item) => item.Footprint is not { } physics ? null
        : new("cover", physics.Shape, item.X, item.Z - (physics.Shape == "circle" ? physics.Radius : physics.Depth / 2), physics.Radius, physics.Width / 2, physics.Depth / 2, 1, 0) { Rises = item.Height, Tall = item.Height * .85 };
    // What the player took from the painted forests. The oldest grow back when there are very many.
    private readonly List<string> gathered = []; private readonly HashSet<string> gatheredIds = new(StringComparer.Ordinal);
    private const int GatheredKept = 20000;
    /// <summary>The nearest berry bush, flower or mushroom the player can reach; null when there is none.</summary>
    public CoverItem? GatherableNear(double reach = InteractDistance) => covers.Empty ? null : covers.Gatherable(Player.X, Player.Z, reach, gatheredIds.Contains);
    /// <summary>
    /// Takes a plant: it is remembered in the save and cannot be taken twice. Returns what it was. Which item the player gets for it
    /// is content the author has not made yet, so nothing is put into the bag here.
    /// </summary>
    public CoverPlant? Gather(string id)
    {
        if (covers.Empty || !Player.Alive || gatheredIds.Contains(id)) return null;
        foreach (var item in covers.Items(Player.X - InteractDistance, Player.Z - InteractDistance, Player.X + InteractDistance, Player.Z + InteractDistance))
        {
            if (item.Plant.Yield is null || item.Id != id || Distance(item.X, item.Z, Player.X, Player.Z) > InteractDistance) continue;
            Remember(id); return item.Plant;
        }
        return null;
    }
    private void Remember(string id)
    {
        if (!gatheredIds.Add(id)) return; gathered.Add(id);
        if (gathered.Count > GatheredKept) { gatheredIds.Remove(gathered[0]); gathered.RemoveAt(0); }
    }
    private readonly ulong seed;
    private readonly List<(TerrainStroke Stroke, double MinX, double MinZ, double MaxX, double MaxZ)> strokes = [];
    /// <summary>What the whole map stands on where nothing is painted: the sea of a continent, the sand of a desert.</summary>
    private readonly TheEnd.Runtime.Library.TerrainMaterial? ground;
    /// <summary>The drawn map of the land, when the world has one: it answers instead of the single ground.</summary>
    private readonly TheEnd.Runtime.Library.GroundLayer? groundLayer;
    private TheEnd.Runtime.Library.TerrainMaterial? GroundAt(double x, double z) => groundLayer?.At(x, z) ?? ground;
    private readonly List<Actor> actors = [];
    private readonly Dictionary<string, Actor> actorsById = new(StringComparer.Ordinal);
    private void AddActor(Actor actor) { actors.Add(actor); actorsById[actor.Id] = actor; }
    private void RemoveActor(Actor actor) { actors.Remove(actor); actorsById.Remove(actor.Id); }
    private readonly Dictionary<string, QuestState> quests = new(StringComparer.Ordinal);
    private readonly List<GameEvent> log = [];
    private ArenaRun? arena;
    private double spawnX, spawnZ;
    public long Tick { get; private set; }
    public long Gold { get => cheatGold ? EndlessGold : ownGold; private set { if (!cheatGold) ownGold = value; else if (value > EndlessGold) ownGold += value - EndlessGold; } }
    public long Xp { get; private set; }
    /// <summary>The trader whose goods the hero is looking at; walking away closes the shop.</summary>
    public string? ShopNpcId { get; private set; }
    /// <summary>Farther from the trader than this the shop closes, metres.</summary>
    public const double ShopReach = 4;
    public bool CombatMode { get; private set; }
    private long serial;
    private Actor Player => actors[0];
    private double Width => project.Spaces[0].Width;
    private double Depth => project.Spaces[0].Depth;

    /// <summary>The height of the land: climbing is slower. Flat when the world has no height map and no height strokes.</summary>
    private readonly TheEnd.Runtime.Library.Relief relief;
    public TheEnd.Runtime.Library.Relief Relief => relief;
    /// <summary>The walls where the land climbs steeply: nobody walks through them, a road makes a way up.</summary>
    private TheEnd.Runtime.Library.LedgeField? ledges;
    public TheEnd.Runtime.Library.LedgeField Ledges => ledges!;

    public GameWorld(ProjectDocument project, ulong seed = 0, TheEnd.Runtime.Library.GroundMap? groundMap = null, TheEnd.Runtime.Library.GroundMap? coverMap = null, TheEnd.Runtime.Library.HeightMap? heightMap = null)
    {
        groundLayer = groundMap?.Over(project.Spaces[0].Width, project.Spaces[0].Depth);
        relief = new(heightMap, project.TerrainStrokes, project.Spaces[0].Width, project.Spaces[0].Depth);
        this.project = project = TheEnd.Runtime.Library.Goods.Known(TheEnd.Runtime.Library.WallTops.Housed(project)); tops = new(project.Walls); this.seed = seed; carry = InventoryRules.Of(project);
        obstacles = new(project.Spaces[0].ChunkSize);
        foreach (var item in project.Items) items[item.Id] = item;
        foreach (var character in project.Characters) characters[character.Id] = character;
        foreach (var definition in project.Arenas) arenas[definition.Id] = definition;
        foreach (var skill in project.Skills) skills[skill.Id] = skill;
        questDefinitions = [.. project.Quests];
        interactionDefinitions = [.. project.QuestInteractions];
        dynamicTemplates = [.. project.DynamicQuestTemplates];
        var hero = project.Gameplay is { } gameplay && characters.TryGetValue(gameplay.PlayerCharacterId, out var chosen) ? chosen : DefaultHero;
        characters.TryAdd(hero.Id, hero);
        foreach (var placement in project.Placements)
        {
            var prefab = placement.PrefabId is null ? null : project.Prefabs.SingleOrDefault(p => p.Id == placement.PrefabId);
            var components = ProjectPresentation.ResolveComponents(placement, prefab);
            placements[placement.Id] = (placement, components);
            if (placement.Kind != "npc" && placement.Overrides?.Pouch is null && components.Physics is { Solid: true } physics)
            {
                var radians = placement.Rotation * Math.PI / 180;
                var (ox, oz) = WorldLaw.FootprintCenter(placement.Kind, placement.X, placement.Z, placement.Height, physics, placement.Rotation, placement.FlipX == true);
                var reach = physics.Shape == "circle" ? physics.Radius : Math.Sqrt(physics.Width * physics.Width + physics.Depth * physics.Depth) / 2;
                var shape = new Obstacle(placement.Id, physics.Shape, ox, oz, physics.Radius, physics.Width / 2, physics.Depth / 2, Math.Cos(radians), Math.Sin(radians)) { Rises = placement.Height, Tall = placement.Height * .85 };
                var matter = MatterLaw.Of(NightLights.LibraryId(project, placement, components));
                var rule = Things.Of(NightLights.LibraryId(project, placement, components)); var loose = physics.Movable ?? matter.Loose;
                if (loose || rule is not null) AddBody(shape, physics.Mass ?? (matter.Loose ? matter.Mass : 100), matter.Loose ? matter.Grip : MatterLaw.Grip, rule, placement.Name ?? rule?.Name, !loose);
                else if (placement.Rotation == 0 && placement.Overrides?.Physics is null && TheEnd.Runtime.Library.ArchKit.Is(NightLights.LibraryId(project, placement, components)))
                    foreach (var leg in TheEnd.Runtime.Library.ArchKit.Legs(placement.X, placement.Z, placement.Width, placement.Height, placement.FlipX == true))
                        obstacles.Add(new(placement.Id, "box", leg.X, leg.Z, 0, leg.HalfWidth, leg.HalfDepth, 1, 0) { Rises = shape.Rises, Tall = shape.Tall }, leg.X, leg.Z, Math.Sqrt(leg.HalfWidth * leg.HalfWidth + leg.HalfDepth * leg.HalfDepth));
                else if (placement.Rotation == 0 && placement.Overrides?.Physics is null && MountainShape.Of(NightLights.LibraryId(project, placement, components)) is { } outline)
                    obstacles.Add(new(placement.Id, "box", placement.X, placement.Z, 0, placement.Width / 2, placement.Height / 2, 1, 0) { Outline = outline, Mirrored = placement.FlipX == true }, placement.X, placement.Z, Math.Max(placement.Width, placement.Height) / 2);
                else obstacles.Add(shape, ox, oz, reach);
            }
        }
        BuildWalls();
        // The whole land is never one field: villages would plough as far as they can walk. It is bare earth then.
        ground = project.Spaces[0].Ground is { } groundId ? TheEnd.Runtime.Library.TerrainMaterials.Find(groundId == TheEnd.Runtime.Library.TerrainMaterials.Field ? "dirt" : groundId) : null;
        foreach (var stroke in project.TerrainStrokes)
        {
            if (TheEnd.Runtime.Library.TerrainMaterials.Find(stroke.Material) is { Overlays: true }) continue; // forests, heights and passages lie over the ground, they do not change it
            var reach = stroke.Radius + TheEnd.Runtime.Library.TerrainRaster.CoastReach(stroke.Radius);
            strokes.Add((stroke, stroke.Points.Min(p => p.X) - reach, stroke.Points.Min(p => p.Z) - reach, stroke.Points.Max(p => p.X) + reach, stroke.Points.Max(p => p.Z) + reach));
        }
        var spawn = project.Placements.FirstOrDefault(p => p.Kind == "spawn");
        (spawnX, spawnZ) = spawn is null ? (Width / 2, Depth / 2) : (spawn.X, spawn.Z);
        covers = new(project.TerrainStrokes, groundLayer, ground, coverMap?.Over(Width, Depth), CoverField.Clearings(project), Width, Depth);
        ledges = new(relief, covers.GroundAt, Width, Depth);
        AddActor(new Actor { Id = PlayerId, CharacterId = hero.Id, Team = "player", X = spawnX, Z = spawnZ, HomeX = spawnX, HomeZ = spawnZ, Hp = hero.MaxHp, MaxHp = hero.MaxHp });
        foreach (var (placement, components) in placements.Values)
        {
            if (placement.Kind != "npc" || components.Links?.DefinitionId is not { } characterId || !characters.TryGetValue(characterId, out var character)) continue;
            var (homeX, homeZ) = OnWall(placement) ?? (placement.X, placement.Z); var (atX, atZ) = (homeX, homeZ);
            if (!string.IsNullOrEmpty(character.HomePlacementId) && placements.TryGetValue(character.HomePlacementId, out var homePl))
            {
                homeX = homePl.Placement.X;
                homeZ = homePl.Placement.Z;
            }
            AddActor(new Actor { Id = placement.Id, CharacterId = character.Id, PlacementId = placement.Id, Team = TeamOf(character),
                X = atX, Z = atZ, HomeX = homeX, HomeZ = homeZ, HomeUp = placement.Overrides?.OnWall == true, Hp = MaxHpOf(character), MaxHp = MaxHpOf(character) });
        }
        foreach (var actor in actors) Settle(actor);
        SyncHero();
        Gold = project.Gameplay?.StartingGold ?? 0;
        foreach (var id in project.Gameplay?.StartingItemIds ?? []) if (items.TryGetValue(id, out var thing)) InventoryRules.Put(bag, Make(thing), carry.StackOf(thing));
        EquipBest(); PlacePouches(); RestoreSprint(null); FillSlots(); FillQuick();
        InitializeHiddenAutoQuests();
        InitializeP3Systems(); KeepPresence(true);
        SettleLands(); foreach (var land in lands.Values) Populate(land); GatherBands();
        Event("info", "Мир запущен. ПКМ — идти, атаковать или говорить; левый Shift — бежать; левый Ctrl — красться; пробел — прыжок; Z — достать/убрать оружие.");
    }

    private static string TeamOf(CharacterDefinition character) => character.Role == "player" ? "ally" : character.Role;

    // ---------- Input ----------
    public void Input(PlayerInput input)
    {
        var player = Player;
        if ((input.X is { } x && (!double.IsFinite(x) || x < 0 || x > Width) || input.Z is { } z && (!double.IsFinite(z) || z < 0 || z > Depth))
            && !(input.X is { } rx && input.Z is { } rz && RoomAt(rx, rz) is not null))
            throw new InvalidDataException("Точка вне карты.");
        // Any order wakes the one who waits; a step or Esc does only that.
        if (Waiting && input.Type is not ("wait" or "sprint" or "unsprint" or "sneak" or "unsneak")) { WakeUp("Ожидание прервано."); if (input.Type is "moveTo" or "stop") return; }
        if (OnStage is not null && NotOnStage(input.Type)) return;
        if (HandsBusy(input.Type)) { Say("Руки заняты: бросьте или поставьте."); return; }
        if (sitting is not null && NeedsLegs(input.Type)) StandUp();
        if (FromSaddle(input)) return;
        if (hop is not null && input.Type is "strike" or "charge" or "cast") return; // Nothing is swung in the air.
        switch (input.Type)
        {
            case "moveTo" when input.X is { } mx && input.Z is { } mz:
                if (!player.Alive) return;
                // A step calls off a blow still being raised (or a spell being prepared): walking away does not swing the other way.
                // A swing already moving finishes, slowed; a blow that has landed (its recovery) is cut short: strike and step away at once.
                player.Order = "move"; player.OrderX = mx; player.OrderZ = mz; player.OrderTargetId = null;
                if (!Whirls(player) && !Gathers(player)) CancelWindup(player); // One walks while gathering for a whirl or a lunge, and while turning.
                if (player.Action == "recovery") { player.Action = "idle"; player.ActionTime = 0; player.Attack = null; player.CastSkillId = null; }
                break;
            case "strike" when input.X is { } sx && input.Z is { } sz: Strike(player, input.AttackId, sx, sz); break;
            case "charge" when input.X is { } cx && input.Z is { } cz: Strike(player, input.AttackId, cx, cz); if (player.Action == "windup" && player.CastSkillId is null) player.Held = player.Pressed = true; break;
            case "aim" when input.X is { } ax && input.Z is { } az: Aim(player, ax, az); break;
            // A skill being prepared answers only its own button.
            case "release" when input.SkillId is { } button: if (player.CastSkillId == button) player.Held = false; break;
            case "release" when player.CastSkillId is not null: player.Pressed = false; break;
            case "release": player.Held = player.Pressed = false; break;
            case "guard" when input.X is { } gx && input.Z is { } gz: Guard(player, gx, gz); break;
            case "unguard": LetGoGuard(player); break;
            case "assignQuick" when input.Slot is { } place: AssignQuick(input.ItemId ?? "", (int)place); break;
            case "useQuick" when input.Slot is { } used: UseQuick((int)used, input.X, input.Z); break;
            case "setSpare" when input.ItemId is { } spare: SetSpare(spare); break;
            case "swapWeapons": SwapSets(); break;
            case "assignSkill" when input.Slot is { } slot: AssignSkill(input.SkillId ?? "", (int)slot); break;
            case "sprint": sprintAsked = true; break;
            case "unsprint": sprintAsked = false; break;
            case "sneak": sneakAsked = true; break;
            case "unsneak": sneakAsked = false; break;
            case "jump": Hop(player); break;
            case "dodge": QuickStep(player, input.X, input.Z); break;
            case "approach" when input.TargetId is { } near:
                if (!player.Alive) return;
                if (near == PlayerId || Find(near) is not { Alive: true }) { Event("error", "К этой цели не подойти."); return; }
                // One who called the hero over is waiting to talk: a single click is enough.
                player.Order = hail?.Who.Id == near ? "interact" : "approach"; player.OrderTargetId = near; CancelWindup(player); Call(near, WaitsFor);
                if (player.Action == "recovery") { player.Action = "idle"; player.ActionTime = 0; player.Attack = null; player.CastSkillId = null; }
                break;
            case "attack" when input.TargetId is { } target:
                if (!player.Alive) return;
                if (Find(target) is not { Alive: true } enemy || !Hostile(player, enemy) && !(CombatMode && (Peaceful(enemy) || IsCompanion(enemy)))) { Event("error", "Эту цель нельзя атаковать."); return; }
                if (!CombatMode) { CombatMode = true; Event("info", "Оружие наготове."); }
                if (Leaps(player)) CancelWindup(player);
                aimedPeaceful = Hostile(player, enemy) ? null : target; player.Order = "attack"; player.OrderTargetId = target; player.Pressed = input.Held == true; break;
            case "interact" when input.TargetId is { } other:
                if (!player.Alive) return;
                if (Find(other) is null && !placements.ContainsKey(other) && !zones.ContainsKey(other)) { Event("error", "Объект не найден."); return; }
                player.Order = "interact"; player.OrderTargetId = other; CancelWindup(player); Call(other, WaitsFor); break;
            case "openDoor": OrderDoor(player, input.TargetId, "door"); break;
            case "knockDoor": OrderDoor(player, input.TargetId, "knock"); break;
            case "giveSheaves": OrderDoor(player, input.TargetId, "deliver"); break;
            case "workBed" when input.X is { } bx && input.Z is { } bz: OrderBed(player, bx, bz); break;
            case "workYard": OrderYard(player, input.TargetId, input.ItemId); break;
            case "leaveRoom": OrderDoor(player, null, "leave"); break;
            case "useGate": OrderGate(player, input.TargetId); break;
            case "pickPlant": OrderPick(player, input.TargetId); break;
            case "takeStock": OrderStock(player, input.TargetId, input.ItemId, input.Quantity); break;
            case "cast" when input.SkillId is { } skillId && input.X is { } cx && input.Z is { } cz:
                if (!player.Alive) return;
                if (!SkillsOf(player).Contains(skillId) || !skills.ContainsKey(skillId)) { Event("error", "Это умение не изучено."); return; }
                if (SkillRules.IsPassive(skills[skillId])) { Event("error", $"{skills[skillId].Name}: действует само."); return; }
                if (player.Cooldowns.GetValueOrDefault(skillId) > 0) { Event("error", $"{skills[skillId].Name}: перезарядка {player.Cooldowns[skillId]:0.0} с."); return; }
                var struck = SkillBlow.Is(skills[skillId]);
                if (player.Action == "recovery" && (struck || player.CastSkillId is null)) { player.Action = "idle"; player.ActionTime = 0; player.Attack = null; player.CastSkillId = null; } // A blow flows into a skill, any skill.
                if (player.Action is "active" or "recovery" or "stagger" or "fumble") { Event("error", "Сначала завершите текущее действие."); return; }
                if (CannotCast(skills[skillId]) is { } cannot) { Event("error", cannot); return; }
                CancelWindup(player); player.Heavy = false;
                if (!CombatMode) { CombatMode = true; Event("info", "Оружие наготове."); }
                StartCast(player, skillId, cx, cz); player.Held = input.Held == true && (skills[skillId].Shape is Leap or Slam || SkillBlow.Gathers(skills[skillId])); if (skills[skillId].Shape is not (Leap or Slam) && !struck) { PayStamina(skills[skillId]); PayMana(skills[skillId]); }
                if (!struck || player.Order is not ("move" or "attack")) player.Order = "none"; // A blow does not stop who walks or fights.
                break;
            case "stop" when carrying is not null: player.Order = "none"; PutDown(); break;
            case "stop": player.Order = "none"; CancelWindup(player); break;
            case "toggleCombat":
                CombatMode = !CombatMode;
                if (CombatMode) StandUp();
                if (!CombatMode) { aimedPeaceful = null; if (player.Order is "attack" or "smash") player.Order = "none"; }
                Event("info", CombatMode ? "Оружие наготове." : "Оружие убрано.");
                // Put away before the guards who are after the hero: they hold and speak.
                if (!CombatMode && lawLevel == 2 && lawDeaf <= 0 && !lawRefused && lawGuard is null && player.ArenaRunId is null && actors.Where(a => a.Alive && Chases(a) && Distance(a, player) <= 6).MinBy(a => Distance(a, player)) is { } near2) Parley(near2);
                break;
            case "equip" when input.ItemId is { } equip: Equip(equip, input.StackIndex); break;
            case "unequip" when input.ItemId is { } unequip: Unequip(unequip); break;
            case "spendPoints" when input.Points is { } points: SpendPoints(points); break;
            case "use" when input.ItemId is { } use: Use(use, input.StackIndex, input.X, input.Z); break;
            case "dropItem" when input.ItemId is { } drop: DropItem(drop, input.StackIndex, input.Quantity ?? 1); break;
            case "takeItem" when input.TargetId is { } from && input.StackIndex is { } at: OrderPickup(from, at, input.ItemId); break;
            case "takeAll" when input.TargetId is { } pouch: OrderPickup(pouch, null, null); break;
            case "sellItem" when input.ItemId is { } sell: SellItem(sell); break;
            case "tradeItem" when input.ItemId is { } trade: TradeItem(trade); break;
            case "buyItem" when input.ItemId is { } buy: Buy(buy, input.Quantity ?? 1); break;
            case "closeShop": ShopNpcId = stableNpcId = null; break;
            case "mount": OrderMount(player); break;
            case "dismount": GetOff(); break;
            case "callHorse": CallHorse(); break;
            case "buyHorse": BuyHorse(input.ItemId, input.Name); break;
            case "nameHorse": NameHorse(input.Name); break;
            case "packHorse" when input.ItemId is { } packed: PackHorse(packed, input.StackIndex, input.Quantity ?? 1); break;
            case "unpackHorse" when input.ItemId is { } unpacked: UnpackHorse(unpacked, input.StackIndex, input.Quantity ?? 1); break;
            case "lookThing": OrderThing(player, "look", input.TargetId); break;
            case "sitThing": OrderThing(player, "sit", input.TargetId); break;
            case "readThing": OrderThing(player, "read", input.TargetId); break;
            case "drinkThing": OrderThing(player, Drinks, input.TargetId); break;
            case "sleepThing": OrderThing(player, "sleep", input.TargetId); break;
            case "liftThing": OrderThing(player, "lift", input.TargetId); break;
            case "smashThing": OrderThing(player, "smash", input.TargetId, input.Held == true); break;
            case "windThrow": if (carrying is { } load) carrying = load with { Charge = 0 }; break;
            case "throw" when input.X is { } tx && input.Z is { } tz: Throw(tx, tz); break;
            case "putDown": PutDown(); break;
            case "closeBoard": boardId = null; break;
            case "takeNote": TakeNote(input.QuestId); break;
            case "acceptQuest": AcceptQuest(input.QuestId); break;
            case "declineQuest": DeclineQuest(input.QuestId); break;
            case "chooseInteraction": ChooseInteraction(input.InteractionId, input.ChoiceId); break;
            case "closeInteraction": activeInteraction = null; break;
            case "inspectZone" when input.TargetId is { } iz: InspectZone(iz); break;
            case "trackQuest": trackedQuestId = string.IsNullOrEmpty(input.QuestId) || trackedQuestId == input.QuestId || !Followed(input.QuestId) ? null : input.QuestId; break;
            case "setNavigationHintPreference": navigationHintPreference = input.HintPreference ?? "all"; break;
            case "triggerWorldEvent" when input.EventType is { } ev: TriggerWorldEvent(ev, input.SubjectId ?? "world", input.TargetId); break;
            case "startDialogue": StartDialogue(input.TargetId, input.DialogueId); break;
            case "chooseDialogue" when OnStage is not null: AnswerStage(input.ChoiceId); break;
            case "closeDialogue" when OnStage is not null: AnswerStage(SkipScene); break;
            case "chooseDialogue": ChooseDialogue(input.DialogueId, input.ChoiceId); break;
            case "closeDialogue" when activeDialogue?.DialogueId == HostTalk: AnswerHost("sorry"); break;
            case "closeDialogue": if (activeDialogue?.DialogueId == TheftTalk) AnswerTheft("refuse"); else if (activeDialogue?.DialogueId == SearchTalk) AnswerSearch("refuse"); else if (lawGuard is null) activeDialogue = null; break; // A guard waits for an answer.
            case "setWeather" when input.TargetId is { } weather: OrderWeather(weather, 0); break;
            case "setWorldHour" when input.WorldHour is { } wh: SetWorldHour(wh); break;
            case "wait" when input.Hours is not null || input.WorldHour is not null: Wait(input.Hours, input.WorldHour); break;
            case "stopWait": break;
            case "cheat": Cheat(input.TargetId); break;
            case "forge" or "forgeAim" or "forgeDo": WorkForge(input); break;
            case "assignVacancy" when input.SettlementId is { } sid && input.VacancyId is { } vid && input.TargetId is { } tid: AssignVacancy(sid, vid, tid, input.Forced == true); break;
            case "reportSettlementDeficit" when input.SettlementId is { } sid && input.DeficitKind is { } dk: ReportSettlementDeficit(sid, dk, 30); break;
            case "resolveSettlementDeficit" when input.SettlementId is { } sid && input.DeficitKind is { } dk: ResolveSettlementDeficit(sid, dk, 30); break;
            case "captureSettlement" when input.SettlementId is { } sid: CaptureSettlement(sid); break;
            case "presentEvidence" when input.TargetId is { } tid: PresentEvidence(tid, input.SubjectId ?? "", input.ItemId); break;
            case "socialInteract" when input.TargetId is { } tid && input.SocialInteractionKind is { } sik: SocialInteract(input.SubjectId ?? PlayerId, tid, sik, input.DialogueId); break;
            case "setFlag" when input.TargetId is { } flag: flags.Add(flag); RefreshHiddenQuests(); RecheckQuests(); break;
            case "clearFlag" when input.TargetId is { } flag: flags.Remove(flag); RecheckQuests(); break;
            default: throw new InvalidDataException("Неполная команда игрока.");
        }
    }
    private static void CancelWindup(Actor actor)
    {
        // Only the preparation can be cancelled; an active swing and its recovery always finish.
        if (actor.Action == "windup") { actor.Action = "idle"; actor.ActionTime = 0; actor.CastSkillId = null; actor.Held = actor.Heavy = false; actor.Attack = null; }
    }

    // ---------- Simulation ----------
    /// <summary>The world goes on to the end of its tick.</summary>
    public void Step() { while (!StepPart()) { } }
    private int part;
    /// <summary>One part of a tick: everyone walks and fights. The last part also does the rest of the world. True when the tick is over.</summary>
    public bool StepPart()
    {
        if (part == 0) { Tick++; KeepShop(); KeepStable(); Chew(TickSeconds); KeepTalk(); UpdateBands(); meleeAttackers = meleeQueries = meleeCandidates = meleeHits = 0; }
        StepActors(PartSeconds); if (!tops.Empty) foreach (var actor in actors) Settle(actor);
        KeepHorse(PartSeconds); UpdateEffects(PartSeconds); UpdateHands(PartSeconds); UpdateBones(PartSeconds); UpdateFires(PartSeconds); UpdateForge(PartSeconds);
        if (++part < PartsPerTick) return false;
        part = 0;
        MeleeCounters = new() { Attackers = meleeAttackers, Queries = meleeQueries, Candidates = meleeCandidates, Hits = meleeHits };
        UpdateBodies(TickSeconds); UpdateBleeding(TickSeconds); RegainMana(TickSeconds);
        UpdateLaw(TickSeconds); UpdateMending(TickSeconds);
        UpdateWeather();
        UpdateArena(TickSeconds); UpdateTales(TickSeconds);
        UpdateDecay();
        UpdateWild();
        UpdateVillages();
        UpdatePouches();
        UpdateZones(TickSeconds);
        UpdateP2Systems();
        UpdateP3Systems(TickSeconds);
        KeepWaiting(); KeepCheats();
        return true;
    }
    private void StepActors(double dt)
    {
        BuildCells(); if (landingFor > 0) landingFor -= dt;
        foreach (var actor in actors.ToList())
        {
            if (!actor.Alive)
            {
                if (actor.Id == PlayerId) hop = null;
                if (actor.Respawn > 0 && (actor.Respawn -= dt) <= 0) { LeaveCorpse(actor); Revive(actor); }
                continue;
            }
            actor.Moving = false;
            foreach (var key in actor.Cooldowns.Keys.ToList()) if ((actor.Cooldowns[key] -= dt) <= 0) actor.Cooldowns.Remove(key);
            AdvanceAction(actor, dt);
            if (actor.Id == PlayerId && Hopping(actor, dt)) { SpendSprint(actor, false, dt); continue; }
            if (QuickStepping(actor, dt)) { if (actor.Id == PlayerId) SpendSprint(actor, false, dt); continue; }
            if (actor.GuardQueued && actor.Action == "idle") { actor.GuardQueued = false; Guard(actor, actor.GuardX, actor.GuardZ); }
            if (BonesBrain(actor, dt)) continue;
            if (actor.Thrown && (actor.Thrown = actor.PushX != 0 || actor.PushZ != 0)) continue;
            if (Leaps(actor) || Slams(actor)) continue; // In a crouch or in the air: no steps.
            if (actor.Id == PlayerId) { var runs = MayRun(actor); PlayerOrders(actor, dt); SpendSprint(actor, runs, dt); } else { if (actor.Team == "hostile" || IsBeast(actor)) Sense(actor, dt); Brain(actor, dt); }
        }
    }

    private void PlayerOrders(Actor player, double dt)
    {
        CallInSheaves(); if (player.Order is not (Labours or Drinks) && (toil is not null || player.Work is not null)) Rest(player);
        switch (player.Order)
        {
            case "move":
                if (Distance(player.X, player.Z, player.OrderX, player.OrderZ) < .12 || !GoTo(player, player.OrderX, player.OrderZ, dt)) player.Order = "none";
                break;
            case "attack":
                if (Find(player.OrderTargetId!) is not { Alive: true } target || target.Crawls) { player.Order = "none"; break; }
                var gathering = (player.Held || IsShot(player.Attack)) && player.Action == "windup" && player.CastSkillId is null;
                if (!InReach(player, target)) { if (player.Action == "idle" || gathering || Whirls(player) || Gathers(player)) GoTo(player, target.X, target.Z, dt); }
                else StartAttack(player, target);
                if (gathering) Face(player, target.X, target.Z); // A blow kept raised follows its enemy.
                break;
            case "interact":
                var id = player.OrderTargetId!;
                var (tx, tz, reach) = Find(id) is { } npc ? (npc.X, npc.Z, InteractDistance)
                    : placements.TryGetValue(id, out var p) ? (p.Placement.X + MovedBy(id).X, p.Placement.Z + MovedBy(id).Z, Math.Max(InteractDistance, p.Components.Interaction?.Radius ?? 0) + (arenaOf(p) is not null ? 1.5 : 0))
                    : zones.TryGetValue(id, out var zn) ? (zn.X, zn.Z, Math.Max(InteractDistance, zn.Radius ?? 2.5))
                    : (player.X, player.Z, 0);
                if (Distance(player.X, player.Z, tx, tz) <= reach && (Find(id) is not { } met || SameFloor(player, met))) { player.Order = "none"; Interact(id); }
                else if (player.Action == "idle" && !GoTo(player, tx, tz, dt)) { player.Order = "none"; Event("error", "Не подойти: путь перекрыт."); }
                break;
            case "approach": Approach(player, dt); break;
            case MountOrder: MountOrders(player, dt); break;
            case ForgeOrder: ForgeOrders(player, dt); break;
            case "pickup": Pickup(player, dt); break;
            case "look" or "sit" or "sleep" or "read" or "lift" or "smash" or Drinks: ThingOrders(player, dt); break;
            case "door" or "knock" or "leave" or "deliver": DoorOrders(player, dt); break;
            case "gate": GateOrders(player, dt); break;
            case "stock": StockOrders(player, dt); break;
            case Labours: LabourOrders(player, dt); break;
            case "pick": PickOrders(player, dt); break;
        }
    }
    private ArenaDefinition? arenaOf((WorldPlacement Placement, PrefabComponents Components) p) =>
        p.Components.Links?.DefinitionId is { } id && arenas.TryGetValue(id, out var definition) ? definition : null;

    /// <summary>How far a provoked fighter follows the one who struck it before it gives up and goes home, metres.</summary>
    public const double ProvokedLeash = 12;
    private void Brain(Actor actor, double dt)
    {
        if (IsBeast(actor)) { BeastBrain(actor, dt); return; }
        var character = characters[actor.CharacterId];
        if (IsGuard(actor) && GuardBrain(actor, character, dt)) return;
        if (HostBrain(actor, dt)) return;
        if (actor.Team == "hostile" && thefts.Count > 0 && !IsGuard(actor) && AccuserBrain(actor, dt)) return;
        if (actor.Team != "hostile")
        {
            if (IsCompanion(actor)) { CompanionBrain(actor, dt); return; }
            if (hail?.Who == actor) { HailBrain(actor, dt); return; }
            if (HunterOf(actor) is { Stage: "seek" or "speak" } hunt) { HunterBrain(actor, hunt, dt); return; }
            if (actor.Fright > 0) { actor.Fright -= dt; actor.Scared = true; actor.LastTargetId = null; Away(actor, actor.FrightX, actor.FrightZ, dt * 1.2); return; }
            // Peaceful people fight only beasts that hunt people.
            if (Defends(actor, dt) is { } beast)
            {
                // A guard runs to a wolf, it does not stroll.
                if (IsGuard(actor) && actor.Action == "idle" && Distance(actor, beast) > 3.5 && !Shoots(actor)) { actor.LastTargetId = beast.Id; GoTo(actor, beast.X, beast.Z, dt * GuardHurry); }
                else Fight(actor, character, beast, dt);
            }
            else if (actor.LastTargetId is not null) { actor.LastTargetId = null; actor.Engaged = false; actor.BackOff = actor.Wait = 0; }
            else if ((thefts.Count > 0 || actor.JobId == TheftJob) && npcStates.ContainsKey(actor.Id) && AccuserBrain(actor, dt)) return;
            else if (MindsWeapon(actor, dt)) return;
            else if (Attends(actor)) { StandAndWait(actor); return; }
            // Who talks stands and talks: the affairs wait. Walked by them and turned by the talk, people trembled on the spot.
            else if (Talking(actor.Id)) { actor.Work = null; actor.Stood = Tick; return; }
            else if (HoldsFights(actor.CharacterId)) { if (actor.Action == "idle" && Distance(actor.X, actor.Z, actor.HomeX, actor.HomeZ) > .5) GoTo(actor, actor.HomeX, actor.HomeZ, dt); return; }
            else if (DrinkBrain(actor, dt)) return;
            else if (IsCarpenter(actor)) CarpenterBrain(actor, dt);
            else if (TradeBrain(actor, dt)) return;
            else if (IsFarmer(actor)) FarmerBrain(actor, dt);
            else if (actor.Work is not null || AtBed(actor) || AtYard(actor)) DropField(actor);
            return;
        }
        var player = Player;
        Actor? target = null;
        if (player.Alive && !InSafeZone(player) && (actor.ArenaRunId is not null ? actor.ArenaRunId == player.ArenaRunId
            : player.ArenaRunId is null && (HunterOf(actor) is { Stage: "fight" } && SamePlace(actor, player) || Distance(actor, player) <= character.AggroRadius && actor.Aware && HunterOf(actor) is null)))
        {
            target = player;
        }
        else if (actor.ArenaRunId is null)
        {
            target = actors
                .Where(a => a.Alive && a.Team == "ally" && !InSafeZone(a) && Distance(actor, a) <= character.AggroRadius)
                .OrderBy(a => Distance(actor, a))
                .FirstOrDefault();
        }
        // Struck by the player, an armed fighter answers even when it would not start a fight (aggro 0): it fights back while the player stays near.
        // Bare hands do not: a training dummy only stands there.
        if (target is null && actor.LastAttackerId == player.Id && player.Alive && actor.ArenaRunId is null && !InSafeZone(player)
            && character.WeaponItemId is not null && Distance(actor, player) <= Math.Max(character.AggroRadius, ProvokedLeash))
            target = player;
        else if (actor.LastAttackerId == player.Id && Distance(actor, player) > Math.Max(character.AggroRadius, ProvokedLeash)) actor.LastAttackerId = null;
        if (target is null)
        {
            actor.Engaged = false; actor.LastTargetId = null; actor.BackOff = actor.Wait = 0;
            if (character.AggroRadius > 0 && !InSafeZone(player) && Wonders(actor, dt, goes: true)) return;
            if (actor.Action == "idle" && Distance(actor.X, actor.Z, actor.HomeX, actor.HomeZ) > .3) GoTo(actor, actor.HomeX, actor.HomeZ, dt);
            return;
        }
        Fight(actor, character, target, dt);
    }
    private void Fight(Actor actor, CharacterDefinition character, Actor target, double dt)
    {
        // Enemies use their skills too, with the same visible windup the hero can dodge.
        if (actor.Action == "idle" && character.SkillIds.FirstOrDefault(id => skills.TryGetValue(id, out var s) && !SkillRules.IsPassive(s) && HasFor(actor, s) && actor.Cooldowns.GetValueOrDefault(id) <= 0
                && Distance(actor, target) <= SkillReach(actor, target, s) && Distance(actor, target) > Reach(actor) * .6) is { } ready)
        { StartCast(actor, ready, target.X, target.Z); return; }
        if (Lunges(actor)) { if (actor.Action == "windup" && !actor.Heavy) Face(actor, target.X, target.Z); return; } // Fully drawn back it goes where it points: time to step aside.
        if (Whirls(actor)) { if (actor.Action == "active" && Distance(actor, target) > Reach(actor) * .7) MoveToward(actor, target.X, target.Z, dt); return; }
        if (actor.Action == "guard") { actor.WasGuarding = true; Face(actor, target.X, target.Z); return; }
        // A heavy blow follows its target until the strength is gathered (the glint); from then on it goes where it points: time to step aside or parry.
        if (actor.Action == "windup" && actor.CastSkillId is null && (actor.Held || IsShot(actor.Attack)) && !actor.Heavy) Face(actor, target.X, target.Z);
        actor.LastTargetId = target.Id;
        var fences = Fences(actor); if (fences) StepIn(actor, target, dt);
        if (!fences && actor.BackOff > 0)
        {
            actor.BackOff -= dt; var (ax, az) = Direction(target.X, target.Z, actor.X, actor.Z);
            var (bx, bz) = KeepIn(actor.X, actor.Z, actor.X + ax * 2, actor.Z + az * 2);
            if (MoveToward(actor, bx, bz, dt)) { Face(actor, target.X, target.Z); return; }
            actor.BackOff = 0; // Its back is against something: it stands and shoots.
        }
        if (MaybeBlock(actor, character, target)) return;
        if (fences && Fence(actor, target, dt)) return;
        if (!fences && Shoots(actor) && !InReach(actor, target) && FindShot(actor, target, dt)) return;
        if (!InReach(actor, target)) { if (actor.Action == "idle") GoTo(actor, target.X, target.Z, Bony(actor) is not null && Distance(actor, target) > BoneRunsFrom ? dt * BoneRuns : dt); }
        else if (actor.Action == "idle" && StepsInToBash(actor, character, target)) GoTo(actor, target.X, target.Z, dt);
        else StartAttack(actor, target);
    }

    private double Armor(Actor actor) => characters[actor.CharacterId].Armor +
        (actor.Id == PlayerId ? WornItems : characters[actor.CharacterId].WornItemIds).Sum(id => items.TryGetValue(id, out var item) ? item.Armor ?? 0 : 0);

    private void StartAttack(Actor actor, Actor target)
    {
        if (actor.Action != "idle" || actor.NextBlow > 0) return;
        if (!HasAmmo(actor, AttacksOf(actor)[0])) { actor.Order = "none"; return; }
        StartStrike(actor, ChooseBlow(actor, target), target.X - actor.X, target.Z - actor.Z);
        actor.Held = actor.Id == PlayerId ? actor.Pressed : GoesHeavy(actor, target); actor.EngagedFor = 0;
    }
    private void AdvanceAction(Actor actor, double dt)
    {
        if (Sticks(actor, dt)) return;
        if (actor.NextBlow > 0) actor.NextBlow = Math.Max(0, actor.NextBlow - dt);
        if (actor.Action == "idle") return;
        if (AdvanceGuard(actor, dt)) return;
        if (actor.CastSkillId is { } casting)
        {
            var skill = skills[casting];
            if (skill.Shape == Leap) { AdvanceLeap(actor, skill, dt); return; }
            if (skill.Shape == Slam) { AdvanceSlam(actor, skill, dt); return; }
            if (SkillBlow.Is(skill)) { AdvanceBlow(actor, skill, dt); return; }
            actor.ActionTime += dt;
            if (actor.Action == "windup" && actor.ActionTime >= skill.WindupMs / 1000) { Release(actor, skill); actor.Action = "recovery"; actor.ActionTime = 0; }
            else if (actor.Action == "recovery" && actor.ActionTime >= (skill.Shape == SkillRules.Bash ? BashRecoverySeconds : SkillRecoverySeconds)) { actor.Action = "idle"; actor.ActionTime = 0; actor.CastSkillId = null; }
            return;
        }
        var attack = CurrentAttack(actor);
        actor.ActionTime += dt * Pace(actor) * Raising(actor, attack);
        if (actor.Held && actor.Action == "windup")
        {
            var full = HeavyAt(attack);
            if (actor.ActionTime >= full - 1e-9) actor.Heavy = true;
            if (actor.Id != PlayerId && actor.ActionTime >= full + HeavyWarnSeconds) actor.Held = false;
        }
        // What is left over of a step goes into the next phase: a blow of 130 ms lasts 130, not as many whole steps as cover it.
        else if (IsShot(attack) && actor.Action == "windup" && actor.ActionTime >= attack.WindupMs / 1000) Loose(actor, attack);
        else if (actor.Action == "windup" && actor.ActionTime >= attack.WindupMs / 1000) { actor.Action = "active"; actor.ActionTime = Left(actor.ActionTime, attack.WindupMs); actor.HasBlade = false; if (actor.Id == PlayerId) actor.NextBlow = (attack.ActiveMs + attack.RecoveryMs) / 1000 / Pace(actor); }
        if (actor.Action == "active")
        {
            if (IsBeast(actor)) Pounce(actor, attack.ActiveMs / 1000, dt);
            SweepBlade(actor, attack, IsBeast(actor) ? .5 : actor.ActionTime / (attack.ActiveMs / 1000)); // The jaws point ahead all through the leap.
            if (actor.Action == "active" && actor.ActionTime >= attack.ActiveMs / 1000) { actor.Action = "recovery"; actor.ActionTime = Left(actor.ActionTime, attack.ActiveMs); }
        }
        else if (actor.Action == "recovery" && attack.Id == BoneBlows.Haymaker && actor.ActionTime >= attack.RecoveryMs / 1000) StartStrike(actor, AttacksOf(actor).First(a => a.Id == BoneBlows.HaymakerOn), Player.X - actor.X, Player.Z - actor.Z);
        else if (actor.Action == "recovery" && actor.ActionTime >= attack.RecoveryMs / 1000 * FollowAfter && actor.DoneId != actor.ActionId && StrikesOn(actor)) { actor.DoneId = actor.ActionId; actor.Action = "idle"; actor.ActionTime = 0; actor.Attack = null; }
        else if (actor.Action == "recovery" && actor.ActionTime >= attack.RecoveryMs / 1000) { actor.Action = "idle"; actor.ActionTime = 0; actor.Attack = null; }
    }
    private static double Left(double time, double phaseMs) => Math.Clamp(time - phaseMs / 1000, 0, PartSeconds);
    /// <summary>Strikes with fists: a person (a chibi has hands, a beast has teeth) with no weapon.</summary>
    private bool BareHands(Actor actor) => (actor.Id == PlayerId ? EquippedWeaponId : FistsOnly(actor) ? null : characters[actor.CharacterId].WeaponItemId) is null
        && TheEnd.Runtime.Library.ChibiRig.LookOf(characters[actor.CharacterId].MotionSet) is not null;
    private void Damage(Actor attacker, Actor target, double amount, string? skillName, double? atX = null, double? atZ = null, bool heavy = false, bool shot = false, bool head = false, bool blunt = false)
    {
        if (!target.Alive || PastHarm(target)) return;
        var damage = Math.Max(1, amount * 100 / (100 + Armor(target)) * (target.Id == PlayerId ? 1 - HeroRules.Weight(BodyWeight).Absorb : 1) * (1 - PreparedGuard(target)) * (1 - HorseGuard(target)));
        
        if ((thefts.Count > 0 || brawl is not null) && EndsBrawl(attacker, target, damage)) return;
        if (AsksInstead(attacker, target, damage))
        {
            if (lawGuard is not null) return;
            var left = Math.Max(1, Math.Min(target.Hp, Math.Max(target.Hp - damage, target.MaxHp * AsksBelow * .8)));
            log.Add(new() { Tick = Tick, Kind = "hit", Text = $"{Name(attacker)} → {Name(target)}: −{target.Hp - left:0.#}", X = target.X, Z = target.Z - target.Up, Amount = Math.Max(0, target.Hp - left), SourceId = attacker.Id, TargetId = target.Id }); TrimLog();
            target.Hp = left; AskHero(attacker); return;
        }
        if (target.Id == PlayerId) StandUp();
        var offence = attacker.Id == PlayerId && target.Team != "hostile" && target.Id != PlayerId && (KindOf(target) is not { } kept || Beasts.LifeOf(kept).Tame);
        if (offence && IsGuard(target)) Face(target, attacker.X, attacker.Z); // It sees who has struck it.
        var harmBefore = target.HeroDamage;
        if (attacker.Id == PlayerId) target.HeroDamage = Math.Min(target.MaxHp, target.HeroDamage + Math.Min(damage, target.Hp) / LivesOf(target));
        if (target.Hp - damage <= 0 && target.Id != PlayerId && IsCharacterProtected(target.CharacterId, out var protReason))
        {
            target.Hp = 1; target.LastAttackerId = attacker.Id;
            Event("info", protReason, target.X, target.Z);
            if (attacker.Id == PlayerId) LearnFrom(target, harmBefore);
            if (offence) Wrong(target, attacker);
            return;
        }
        if (target.Id == PlayerId && damage > 0) { SpoilMeal(); if (target.Order == Drinks) target.Order = "none"; if (toil is not null) Rest(target); } target.Hp = Math.Max(0, target.Hp - damage); target.LastAttackerId = attacker.Id;
        log.Add(new() { Tick = Tick, Kind = "hit", Text = $"{Name(attacker)}{(skillName is null ? "" : " · " + skillName)} → {Name(target)}{(head ? ", в голову" : "")}: −{damage:0.#}", X = target.X, Z = target.Z - target.Up, Amount = damage, Heavy = heavy ? true : null, Shot = shot ? true : null, Headshot = head ? true : null, Blunt = blunt || skillName is null && !shot && BareHands(attacker) ? true : null, ContactX = atX, ContactZ = atZ, SourceId = attacker.Id, TargetId = target.Id }); TrimLog();
        if (attacker.Id == PlayerId) { LearnFrom(target, harmBefore); Realize(target); }
        if (target.Hp <= 0 && !FallsApart(target)) Die(target);
        if (IsBeast(target)) Struck(target, attacker);
        if (offence) Wrong(target, attacker);
    }
    /// <summary>The hero has hurt somebody peaceful: they run, and a guard who saw it does its duty.</summary>
    private void Wrong(Actor target, Actor hero)
    {
        if (target.Alive && !IsBeast(target) && !IsGuard(target)) Scare(target, hero, 5);
        Offend(target.Alive ? 60 : 250, grave: IsGuard(target) || !target.Alive, slip: target.Alive && IsGuard(target));
    }

    // ---------- Skills ----------
    private void StartCast(Actor actor, string skillId, double x, double z)
    {
        var (dx, dz) = Direction(actor.X, actor.Z, x, z);
        actor.FacingX = actor.AttackFacingX = dx; actor.FacingZ = actor.AttackFacingZ = dz;
        actor.Action = "windup"; actor.ActionTime = 0; actor.ActionId = ++serial; actor.HitIds.Clear();
        actor.CastSkillId = skillId; actor.CastX = x; actor.CastZ = z; actor.StoppedAt = null;
        if (SkillBlow.Is(skills[skillId])) { actor.Attack = SkillBlow.Base(skills[skillId], AttacksOf(actor)); actor.HasBlade = actor.Heavy = false; }
    }
    /// <summary>The cast is committed: cooldown starts and the shape enters the world. Damage comes from geometry.</summary>
    private void Release(Actor caster, SkillDefinition skill)
    {
        caster.Cooldowns[skill.Id] = skill.CooldownMs / 1000;
        var (dx, dz) = (caster.AttackFacingX, caster.AttackFacingZ);
        switch (skill.Shape)
        {
            case "projectile":
                effects.Add(new() { Id = "fx-" + (++serial), OwnerId = caster.Id, SkillId = skill.Id, Kind = "projectile", X = caster.X, Z = caster.Z, Up = caster.Up, DirX = dx, DirZ = dz });
                break;
            case "area":
                var distance = Math.Min(skill.Range, Distance(caster.X, caster.Z, caster.CastX, caster.CastZ));
                var (areaX, areaZ) = KeepIn(caster.X, caster.Z, caster.X + dx * distance, caster.Z + dz * distance);
                effects.Add(new() { Id = "fx-" + (++serial), OwnerId = caster.Id, SkillId = skill.Id, Kind = "area",
                    X = areaX, Z = areaZ, Up = caster.Up, DirX = dx, DirZ = dz });
                break;
            case "cone":
                var cosHalf = Math.Cos(Math.Min(360, skill.ArcDegrees ?? 90) * Math.PI / 360);
                foreach (var target in actors.ToList())
                {
                    if (target == caster || !target.Alive || !Hostile(caster, target) || !SameFloor(caster, target) || Distance(caster, target) > skill.Range + ActorRadius) continue;
                    var (tx, tz) = Direction(caster.X, caster.Z, target.X, target.Z);
                    if (Distance(caster, target) > .01 && tx * dx + tz * dz < cosHalf || !ClearLine(caster, target)) continue;
                    Damage(caster, target, SkillDamage(caster, skill), skill.Name); Shove(target, tx, tz, PushOf(skill));
                }
                Blast(caster.X + dx * skill.Range * .5, caster.Z + dz * skill.Range * .5, skill.Range * .5, PushOf(skill), caster, SkillDamage(caster, skill));
                Impact(caster, skill, caster.X + dx * skill.Range * .5, caster.Z + dz * skill.Range * .5);
                break;
            case SkillRules.Bash: Bash(caster, skill); break;
            case Heal: HealSelf(caster, skill); break;
            case "dash":
                var hit = new HashSet<string>();
                var steps = Math.Max(1, (int)Math.Ceiling(skill.Range / .2));
                for (var i = 0; i < steps; i++)
                {
                    double nx = caster.X + dx * skill.Range / steps, nz = caster.Z + dz * skill.Range / steps;
                    if (!CanStand(caster, nx, nz)) break;
                    Stands(caster, nx, nz, caster.Up, out var up); caster.X = nx; caster.Z = nz; caster.Up = up;
                    foreach (var target in actors.ToList())
                        if (target != caster && target.Alive && Hostile(caster, target) && SameFloor(caster, target) && Distance(caster, target) <= skill.Radius + ActorRadius && hit.Add(target.Id))
                        { Damage(caster, target, SkillDamage(caster, skill), skill.Name); Shove(target, dx, dz, PushOf(skill)); }
                }
                Impact(caster, skill, caster.X, caster.Z);
                break;
        }
    }
    private static double PushOf(SkillDefinition skill) => skill.Push ?? MatterLaw.SpellOf(skill.Damage);
    private void Impact(Actor caster, SkillDefinition skill, double x, double z) =>
        effects.Add(new() { Id = "fx-" + (++serial), OwnerId = caster.Id, SkillId = skill.Id, Kind = "impact", X = x, Z = z, Up = caster.Up, DirX = caster.AttackFacingX, DirZ = caster.AttackFacingZ });
    private void UpdateEffects(double dt)
    {
        foreach (var effect in effects.ToList())
        {
            effect.Time += dt;
            if (effect.Arrow) { Fly(effect, dt); continue; }
            var skill = skills[effect.SkillId];
            if (effect.Kind == "impact") { if (effect.Time >= (skill.Shape == Heal ? HealShines : ImpactSeconds)) effects.Remove(effect); continue; }
            if (Find(effect.OwnerId) is not { } owner) { effects.Remove(effect); continue; }
            if (effect.Kind == "area")
            {
                if (effect.Time < skill.DelayMs / 1000) continue;
                foreach (var target in actors.ToList())
                    if (target != owner && target.Alive && Hostile(owner, target) && Math.Abs(effect.Up - target.Up) <= SameFloorWithin && Distance(effect.X, effect.Z, target.X, target.Z) <= skill.Radius + ActorRadius)
                    { Damage(owner, target, SkillDamage(owner, skill), skill.Name); var (ax, az) = Direction(effect.X, effect.Z, target.X, target.Z); Shove(target, ax, az, PushOf(skill)); }
                Blast(effect.X, effect.Z, skill.Radius, PushOf(skill), owner, SkillDamage(owner, skill));
                effects.Remove(effect); Impact(owner, skill, effect.X, effect.Z); continue;
            }
            // Projectile: sub-steps no longer than its radius, so fast shots cannot tunnel through a target.
            var travel = Math.Min(skill.Speed * dt, skill.Range - effect.Traveled);
            var parts = Math.Max(1, (int)Math.Ceiling(travel / Math.Max(.1, skill.Radius)));
            var done = false;
            for (var i = 0; i < parts && !done; i++)
            {
                effect.X += effect.DirX * travel / parts; effect.Z += effect.DirZ * travel / parts; effect.Traveled += travel / parts;
                if (effect.X < 0 && RoomAt(effect.X, effect.Z) is null || effect.Z < 0 || effect.X > Width || effect.Z > Depth || MountainAt(effect.X, effect.Z) || ObstaclesNear(effect.X, effect.Z, 0).Any(o => Inside(o, effect.X, effect.Z, 0) && (effect.Up <= 0 || Stops(o, effect.X, effect.Z, effect.Up + ShotHigh))))
                {
                    foreach (var body in BodiesNear(effect.X, effect.Z, 0).ToList()) if (Inside(body.Shape, effect.X, effect.Z, 0)) { Shove(body, effect.DirX, effect.DirZ, PushOf(skill)); if (owner.Id == PlayerId) HarmThing(body, SkillDamage(owner, skill)); }
                    done = true; break;
                }
                foreach (var target in actors.ToList())
                {
                    if (target == owner || !target.Alive || !Hostile(owner, target) || effect.HitIds.Contains(target.Id) || Math.Abs(effect.Up - target.Up) > SameFloorWithin || Distance(effect.X, effect.Z, target.X, target.Z) > skill.Radius + ActorRadius) continue;
                    effect.HitIds.Add(target.Id); Damage(owner, target, SkillDamage(owner, skill), skill.Name); Shove(target, effect.DirX, effect.DirZ, PushOf(skill));
                    if (skill.Pierce != true) { done = true; break; }
                }
            }
            if (done || effect.Traveled >= skill.Range - 1e-9) { effects.Remove(effect); Impact(owner, skill, effect.X, effect.Z); }
        }
    }

    /// <summary>The peaceful one the hero has turned a drawn weapon on. Nobody else peaceful is hit by a blow, however near.</summary>
    private string? aimedPeaceful;
    /// <summary>Those who are nobody's enemy: people of the land and animals of a farm.</summary>
    private static bool Peaceful(Actor actor) => actor.Team == "neutral";
    /// <summary>Whether a blade or an arrow of the one hurts the other.</summary>
    private bool Harms(Actor a, Actor b) => Hostile(a, b) || a.Id == PlayerId && (Peaceful(b) || IsCompanion(b)) && (b.Id == aimedPeaceful || CombatMode && a.Order == "attack" && a.OrderTargetId == b.Id);
    /// <summary>Who fights in a ring and who does not are no business of each other: a wolf from the wood does not join in.</summary>
    private static bool Hostile(Actor a, Actor b) => a.ArenaRunId == b.ArenaRunId && Foes(a, b);
    private static bool Foes(Actor a, Actor b) => a.Quarry == b.Id || b.Quarry == a.Id || (a.Team == "hostile" ? b.Team is "player" or "ally" : b.Team == "hostile" && a.Team is "player" or "ally");
    private string Name(Actor actor) => actor.Id == PlayerId ? "Вы" : characters[actor.CharacterId].Name;

    private void Die(Actor actor)
    {
        actor.Action = "dead"; actor.ActionTime = 0; actor.Order = "none"; Staunch(actor);
        if (actor.Id == PlayerId) { PlayerDefeated(); return; }
        var character = characters[actor.CharacterId];
        Event("death", $"{character.Name} повержен.", actor.X, actor.Z);
        if (actor.Band is { ArenaRunId: null } pack && Grown(actor) && !Beasts.LifeOf(pack.Kind).Timid) { if (Now - pack.LostAt > MournSeconds) { pack.Lost = 0; pack.Told = false; } pack.Lost++; pack.LostAt = Now; }
        if (!Fallen(actor)) LeaveOnBody(actor, character);
        if (actor.LastAttackerId == PlayerId)
        {
            var gold = IsBeast(actor) ? 0 : character.RewardGold; Gold += gold; // Only people carry gold.
            if (gold > 0) Event("item", $"+{gold} золота.");
            QuestEvent("defeat", character.Id);
            QuestEvent("kill", character.Id);
            if (KindOf(actor) is { } kind) QuestEvent("kill", KindTarget + kind); // "Kill three hares", whichever.
        }
        NewsOfDeath(actor);
        OnCharacterDied(actor, witnessed: actor.LastAttackerId == PlayerId || Distance(Player, actor) <= 18.0);
        HandleActorMortalityAndRespawn(actor, character);
    }
    private const int MaxCorpses = 40;
    /// <summary>A body left behind has lain this long already (seconds): it is drawn lying, it does not fall a second time.</summary>
    public const double CorpseLying = 60;
    private void LeaveCorpse(Actor actor)
    {
        if (actor.Decay >= Gone) return;
        var left = $"{actor.Id}-corpse-{++serial}"; foreach (var pouch in pouches) if (pouch.BodyId == actor.Id) pouch.BodyId = left;
        AddActor(new Actor { Id = left, CharacterId = actor.CharacterId, PlacementId = actor.PlacementId, Team = actor.Team,
            X = actor.X, Z = actor.Z, HomeX = actor.X, HomeZ = actor.Z, FacingX = actor.FacingX, FacingZ = actor.FacingZ, Hp = 0, MaxHp = actor.MaxHp, Action = "dead", ActionTime = CorpseLying, Decay = actor.Decay, Growth = actor.Growth, HabitatId = actor.HabitatId });
        var corpses = actors.Where(IsCorpse).ToList();
        foreach (var old in corpses.Take(Math.Max(0, corpses.Count - MaxCorpses))) RemoveActor(old);
    }
    private void Revive(Actor actor)
    {
        actor.Action = "idle"; actor.Hp = actor.MaxHp; actor.X = actor.HomeX; actor.Z = actor.HomeZ; actor.PushX = actor.PushZ = 0; actor.Mood = actor.JobId = actor.Mends = actor.Work = null; actor.Load = 0; actor.LoadItem = actor.Hauling = null; actor.Quarry = null; actor.Decay = 0; actor.Respawn = 0; actor.LastAttackerId = null; actor.HeroDamage = 0; actor.Way = null; if (Chases(actor)) { actor.Team = TeamOf(characters[actor.CharacterId]); actor.GoesHome = false; }
        if (actor.Id == PlayerId) { Stamina = MaxStamina; winded = false; manaSpent = 0; }
    }
    private void PlayerDefeated()
    {
        // The quarrel is over with the win: who only answered a blow goes home and does not come after the hero again.
        foreach (var foe in actors) if (foe.LastAttackerId == PlayerId && foe.Alive) foe.LastAttackerId = null;
        foreach (var band in bands.Values) if (band.ArenaRunId is null && band.TargetId == PlayerId) { Forgive(band, Player); Calm(band); }
        if (Spared()) return;
        var player = Player;
        DropLoad(); StandUp(); CombatMode = false;
        QuestsOnHeroDefeat();
        if (arena is not null) { Event("arena", "Поражение на арене. Вещи сохранены, можно попробовать снова."); EndArena(); }
        else if (lawLevel == 2 && thefts.Any(t => t.Proven == true && t.Stage != Settled)) { Event("death", "Вы пали. Возвращение к точке появления; стража забрала краденое, остальное при вас."); SettleThefts(); }
        else Event("death", "Вы пали. Возвращение к точке появления; вещи сохранены.");
        player.Action = "idle"; player.Hp = player.MaxHp; player.X = spawnX; player.Z = spawnZ; player.PushX = player.PushZ = 0; player.Order = "none"; player.ArenaRunId = null; player.Way = null;
        foreach (var enemy in actors.Where(a => a.Team == "hostile" && a.ArenaRunId is null)) { enemy.Hp = enemy.MaxHp; enemy.X = enemy.HomeX; enemy.Z = enemy.HomeZ; if (enemy.Alive) enemy.Action = "idle"; }
        ForgetLaw();
    }

    // ---------- Interaction, quests, arena ----------
    private void Interact(string id)
    {
        if (Find(id) is { } npc)
        {
            if (!npc.Alive)
            {
                DiscoverFactsAboutSubject(npc.CharacterId, "discovery");
                return;
            }
            if (Chases(npc) || lawLevel == 2 && IsGuard(npc)) { Parley(npc); return; }
            if (Hostile(Player, npc)) { Event("error", "Враг не будет разговаривать."); return; }
            if (IsBeast(npc)) return;
            DiscoverFactsAboutSubject(npc.CharacterId, "discovery");
            if (OfferFights(npc)) return;
            if (HasNews(npc)) { Talk(characters[npc.CharacterId]); if (activeDialogue is not null) return; }
            if (Stables.IsGroom(characters[npc.CharacterId])) { AskGroom(npc); return; }
            if (IsVillager(npc) && (OpenStall(npc) || OfferWork(npc) || Remark(npc))) return;
            if (OfferCraft(npc)) return;
            Talk(characters[npc.CharacterId]);
            // A trader with nothing else to say shows the goods, unless the shop is shut for the night.
            if (activeDialogue is null && characters[npc.CharacterId].ShopItemIds.Count > 0 && (ResolveNpcState(npc.Id) is not { } trading || IsNpcShopOpen(trading, out _))) OpenShop(npc);
            TryTriggerQuestInteraction("npc_interact", npc.CharacterId);
            return;
        }
        if (zones.TryGetValue(id, out var z))
        {
            InspectZone(z.Id);
            return;
        }
        var (placement, components) = placements[id];
        if (arenaOf((placement, components)) is { } definition)
        {
            if (definition.MasterId is { } master && characters.TryGetValue(master, out var host)) Event("info", $"Бои здесь ведёт {host.Name}. Поговорите с ним."); else StartArena(placement, definition);
            return;
        }
        var handled = QuestEvent("inspect", placement.Id) | QuestEvent("interact", placement.Id);
        if (TryTriggerQuestInteraction("object_interact", placement.Id)) return;
        if (components.Links?.DefinitionId is { } defId)
        {
            handled |= QuestEvent("inspect", defId) | QuestEvent("interact", defId);
            DiscoverFactsAboutSubject(defId, "discovery");
            if (TryTriggerQuestInteraction("object_interact", defId)) return;
        }
        if (handled) return;
        Event("info", components.Interaction?.Prompt is { Length: > 0 } prompt ? $"{placement.Name ?? "Объект"}: {prompt}" : $"{placement.Name ?? "Объект"}: ничего интересного.");
    }

    // ---------- Shop ----------
    /// <summary>What the open shop sells, in the trader's order.</summary>
    public IReadOnlyList<ItemDefinition> ShopGoods() =>
        ShopNpcId is { } npc && Find(npc) is { } trader ? Dealer(trader) is { } dealer ? [.. Offers(dealer).Select(o => items[o.Id])] : [.. SoldBy(characters[trader.CharacterId]).Where(items.ContainsKey).Select(id => items[id])] : [];
    /// <summary>The author's list; a smith who trades also has all that an ordinary sword is made of.</summary>
    public static IEnumerable<string> SoldBy(CharacterDefinition who) => who.SocialRole == Smith && who.ShopItemIds.Count > 0 ? who.ShopItemIds.Union(TheEnd.Runtime.Library.SmithGoods.Sold) : who.ShopItemIds;
    private void OpenShop(Actor trader)
    {
        var character = characters[trader.CharacterId];
        if (character.ShopItemIds.Count == 0) return;
        ShopNpcId = trader.Id; activeDialogue = null;
        Event("dialogue", $"{character.Name}: Посмотри мои товары.");
    }
    /// <summary>One thing, or so many of it at once; all of them or none.</summary>
    private void Buy(string id, long quantity)
    {
        if (ShopNpcId is not { } npc || Find(npc) is not { Alive: true } trader) { ShopNpcId = null; Event("error", "Лавка закрыта."); return; }
        if (Dealer(trader) is { } dealer) { BuyAt(dealer, id, quantity); return; }
        if (!SoldBy(characters[trader.CharacterId]).Contains(id) || !items.TryGetValue(id, out var item)) { Event("error", "Такого товара здесь нет."); return; }
        if (Stables.BreedOf(id) is not null) { stableNpcId = trader.Id; ShopNpcId = null; return; }
        if (Stables.GearOf(id) is { } gear) { BuyGear(trader, gear, item); return; }
        var bought = Make(item, Math.Clamp(quantity, 1, 1000)); var price = Marked(item.Price * bought.Quantity, MarkupOf(trader));
        if (Gold < price) { Event("error", $"Не хватает золота: {Told(bought)} стоит {price}, у вас {Gold}."); return; }
        if (Fits(bought) < bought.Quantity) { Event("error", $"Не купить «{item.Name}»: {WhyNot(bought)}."); return; }
        Gold -= price; TakeIn(bought, $"Куплено за {price} золота");
    }
    /// <summary>The shop stays open while the hero stands by the trader.</summary>
    private void KeepShop()
    {
        if (ShopNpcId is not { } npc) return;
        if (Find(npc) is not { Alive: true } trader || !Player.Alive || Distance(Player, trader) > ShopReach) { ShopNpcId = null; Event("info", "Лавка закрыта: вы отошли."); }
    }

    // ---------- Geometry ----------
    /// <summary>A step towards a place. Straight: only that; otherwise it also slides along what is in the way.</summary>
    private bool MoveToward(Actor actor, double tx, double tz, double dt, bool straight = false)
    {
        var distance = Distance(actor.X, actor.Z, tx, tz);
        if (distance < 1e-6) return true;
        var (dx, dz) = ((tx - actor.X) / distance, (tz - actor.Z) / distance);
        var step = Math.Min(distance, RideSpeed(actor) is { } rides ? rides * dt * ZoneSpeed(actor.X, actor.Z) * (relief.Flat ? 1 : relief.Pace(actor.X, actor.Z, dx, dz)) : characters[actor.CharacterId].MoveSpeed * Pace(actor) * (MayRun(actor) ? SprintFactor * RunNow(actor).Speed : actor.Id == PlayerId && Sneaking ? SneakPace : 1) * (actor.Id == PlayerId && Overweight ? 1 - carry.Slow : 1) * (actor.Id == PlayerId && carrying is not null ? CarryPace : 1) * dt * GuardMoveFactor(actor) * BlowPace(actor) * ZoneSpeed(actor.X, actor.Z) * (relief.Flat ? 1 : relief.Pace(actor.X, actor.Z, dx, dz)));
        actor.FacingX = dx; actor.FacingZ = dz;
        double nx = actor.X + dx * step, nz = actor.Z + dz * step;
        if (CanStand(actor, nx, nz)) { actor.X = nx; actor.Z = nz; actor.Moving = true; return true; }
        if (actor.Id == PlayerId && PushAhead(actor, dx, dz, step)) return true;
        if (straight) return false;
        // Slide along the obstacle instead of sticking to it.
        if (Math.Abs(dx) > .05 && CanStand(actor, actor.X + Math.Sign(dx) * step, actor.Z)) { actor.X += Math.Sign(dx) * step; actor.Moving = true; return true; }
        if (Math.Abs(dz) > .05 && CanStand(actor, actor.X, actor.Z + Math.Sign(dz) * step)) { actor.Z += Math.Sign(dz) * step; actor.Moving = true; return true; }
        // Straight into a trunk: go round it on the nearer side.
        if (ObstaclesNear(nx, nz, ActorRadius).Any(o => o is { PlacementId: "cover", Shape: "circle" } && Inside(o, nx, nz, ActorRadius)))
            foreach (var degrees in (ReadOnlySpan<double>)[30, -30, 55, -55, 75, -75, 88, -88])
            {
                var (sin, cos) = Math.SinCos(degrees * Math.PI / 180); double ax = actor.X + (dx * cos - dz * sin) * step, az = actor.Z + (dx * sin + dz * cos) * step;
                if (CanStand(actor, ax, az)) { actor.X = ax; actor.Z = az; actor.Moving = true; return true; }
            }
        // Along the slope of a mountain, while that still brings nearer.
        if (InRock(nx, nz))
            foreach (var degrees in (ReadOnlySpan<double>)[20, -20, 40, -40, 60, -60, 75, -75])
            {
                var (sin, cos) = Math.SinCos(degrees * Math.PI / 180); double ax = actor.X + (dx * cos - dz * sin) * step, az = actor.Z + (dx * sin + dz * cos) * step;
                if (Distance(ax, az, tx, tz) < distance - step * .1 && CanStand(actor, ax, az)) { actor.X = ax; actor.Z = az; actor.Moving = true; return true; }
            }
        return false;
    }
    /// <summary>Whether the hero could stand on the ground there.</summary>
    public bool CanStand(double x, double z) => Stands(Player, x, z, 0, out _);
    /// <summary>
    /// Starts the hero of a new game at a place instead of the spawn point, or at the nearest one where they can stand (water, a wall or a
    /// mountain may be there). After a defeat they come back here too. False: nowhere to stand within <paramref name="reach"/> metres, nothing changed.
    /// </summary>
    public bool StartAt(double x, double z, double reach = 60)
    {
        for (var radius = 0.0; radius <= reach; radius += radius < 8 ? .5 : 2)
            for (int i = 0, count = Math.Max(1, (int)(radius * 4)); i < count; i++)
            {
                double ax = x + Math.Cos(i * Math.Tau / count) * radius, az = z + Math.Sin(i * Math.Tau / count) * radius;
                if (!CanStand(ax, az)) continue;
                var player = Player; (player.X, player.Z, player.HomeX, player.HomeZ) = (ax, az, ax, az); (spawnX, spawnZ) = (ax, az); return true;
            }
        return false;
    }
    /// <summary>How close to the edge line of a wall a body may come, metres.</summary>
    private const double LedgeReach = .3;
    public bool CanStand(string actorId, double x, double z) => Find(actorId) is { } a ? CanStand(a, x, z) : CanStand(x, z);
    private bool StandsOnGround(Actor actor, double x, double z)
    {
        if (x < 0)
        {
            // A room: its walls and its furniture, no land.
            if (RoomAt(x, z) is null || !Within(Edges(x, z), x, z)) return false;
            foreach (var thing in ObstaclesNear(x, z, ActorRadius)) if (Inside(thing, x, z, ActorRadius)) return false;
            return true;
        }
        if (z < 0 || x > Width || z > Depth || !ZonesAllow(actor, x, z)) return false;
        if (IsBlockedTerrain(x, z) && !ZoneOverridesWalkable(x, z)) return false;
        // A ledge: whoever stands at one already (a save from before it rose) may still step away.
        if (ledges is { Empty: false } && ledges.Blocks(x, z, LedgeReach) && !ledges.Blocks(actor.X, actor.Z, LedgeReach) && !ZoneOverridesWalkable(x, z)) return false;
        if (actor.ArenaRunId is not null && arena is { } run && Distance(x, z, run.CenterX, run.CenterZ) > run.Radius - ActorRadius) return false;
        // Somebody saved inside a range before it closed may still walk out.
        if (InRock(x, z) && !OpenedByHand(x, z) && !ZoneOverridesWalkable(x, z) && !InRock(actor.X, actor.Z)) return false;
        foreach (var obstacle in ObstaclesNear(x, z, ActorRadius)) if (Inside(obstacle, x, z, ActorRadius) && !(obstacle.Outline is not null && Inside(obstacle, actor.X, actor.Z, ActorRadius))) return false;
        return true;
    }
    /// <summary>A person is as wide as their shoulders: the side of a slope stops them before it hides them.</summary>
    private bool InRock(double x, double z) => x >= 0 && !covers.Empty && (covers.Mountain(x, z) || covers.Mountain(x - ActorRadius, z) || covers.Mountain(x + ActorRadius, z));
    private static bool Inside(Obstacle o, double x, double z, double inflate)
    {
        if (o.Outline is { } outline)
        {
            // A placed mountain is drawn over who stands above its ground line, so it is closed down to that line.
            var u = (x - o.X) / (o.HalfWidth * 2) + .5; var v = (z - o.Z) / (o.HalfDepth * 2) + .5;
            return v <= 1 && outline.At(o.Mirrored ? 1 - u : u, out var from, out _) && v >= from;
        }
        if (o.Shape == "circle") return Distance(x, z, o.X, o.Z) < o.Radius + inflate;
        double lx = (x - o.X) * o.Cos + (z - o.Z) * o.Sin, lz = -(x - o.X) * o.Sin + (z - o.Z) * o.Cos;
        return Math.Abs(lx) < o.HalfWidth + inflate && Math.Abs(lz) < o.HalfDepth + inflate;
    }
    /// <summary>The author's "walkable" mask opens a way even through a mountain; ordinary grass painted there does not.</summary>
    private bool OpenedByHand(double x, double z)
    {
        for (var i = strokes.Count - 1; i >= 0; i--)
        {
            var (stroke, minX, minZ, maxX, maxZ) = strokes[i];
            if ((stroke.Passability ?? stroke.Material) is not ("walkable" or "blocked") || x < minX || x > maxX || z < minZ || z > maxZ || !Covers(stroke, x, z)) continue;
            return (stroke.Passability ?? stroke.Material) == "walkable";
        }
        return false;
    }
    public bool IsWater(double x, double z) => IsBlockedTerrain(x, z);
    public bool IsBlockedTerrain(double x, double z)
    {
        if (x < 0 && RoomAt(x, z) is not null) return false;
        // The latest stroke covering the point wins, so grass or walkable painted over a river restores passage.
        // 'erase' brings back the ground of the whole map.
        for (var i = strokes.Count - 1; i >= 0; i--)
        {
            var (stroke, minX, minZ, maxX, maxZ) = strokes[i];
            if (x < minX || x > maxX || z < minZ || z > maxZ || !Covers(stroke, x, z)) continue;
            if (stroke.Material == "erase") break;
            var pass = stroke.Passability ?? stroke.Material;
            if (pass is "walkable" or "road" or "sand" or "swamp" or "danger" or "grass" or "dirt") return false;
            if (pass is "blocked" or "water") return true;
        }
        return GroundAt(x, z)?.Passability is "blocked" or "water";
    }
    public int TerrainDangerAt(double x, double z)
    {
        for (var i = strokes.Count - 1; i >= 0; i--)
        {
            var (stroke, minX, minZ, maxX, maxZ) = strokes[i];
            if (x < minX || x > maxX || z < minZ || z > maxZ || !Covers(stroke, x, z)) continue;
            if (stroke.Material == "erase") return 0;
            if (stroke.DangerLevel is > 0 and var lvl) return (int)lvl;
            if (stroke.Material == "danger" || stroke.Passability == "danger") return 5;
            break;
        }
        return 0;
    }
    private static bool Covers(TerrainStroke stroke, double x, double z)
    {
        // The wandering shore of a big brush is the one drawn: the hero stops where the picture shows water.
        var points = stroke.Points; var radius = stroke.Radius + TheEnd.Runtime.Library.TerrainRaster.Coast(stroke.Radius, x, z); var r2 = radius * radius;
        if (points.Count == 1) return Math.Pow(points[0].X - x, 2) + Math.Pow(points[0].Z - z, 2) <= r2;
        for (var i = 1; i < points.Count; i++)
        {
            double ax = points[i - 1].X, az = points[i - 1].Z, bx = points[i].X - ax, bz = points[i].Z - az;
            var length2 = bx * bx + bz * bz;
            var t = length2 <= 0 ? 0 : Math.Clamp(((x - ax) * bx + (z - az) * bz) / length2, 0, 1);
            if (Math.Pow(ax + bx * t - x, 2) + Math.Pow(az + bz * t - z, 2) <= r2) return true;
        }
        return false;
    }
    private bool ClearLine(double ax, double az, double bx, double bz, double aUp = 0, double bUp = 0)
    {
        var flat = aUp <= 0 && bUp <= 0;
        var steps = Math.Max(1, (int)Math.Ceiling(Distance(ax, az, bx, bz) / .2));
        for (var i = 1; i < steps; i++)
        {
            double x = ax + (bx - ax) * i / steps, z = az + (bz - az) * i / steps;
            if (MountainAt(x, z)) return false;
            foreach (var obstacle in ObstaclesNear(x, z, 0)) if (Inside(obstacle, x, z, 0) && (flat || Stops(obstacle, x, z, aUp + (bUp - aUp) * i / steps + ShotHigh))) return false;
        }
        return true;
    }
    private static double Distance(double ax, double az, double bx, double bz) => Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));
    private static double Distance(Actor a, Actor b) => Distance(a.X, a.Z, b.X, b.Z);
    private static (double X, double Z) Direction(double ax, double az, double bx, double bz)
    {
        var d = Distance(ax, az, bx, bz); return d < 1e-9 ? (1, 0) : ((bx - ax) / d, (bz - az) / d);
    }
    private Actor? Find(string id) => actorsById.GetValueOrDefault(id);

    private void Event(string kind, string text, double? x = null, double? z = null)
    {
        log.Add(new() { Tick = Tick, Kind = kind, Text = text.Length > 2000 ? text[..2000] : text, X = x, Z = z }); TrimLog();
    }
    private void TrimLog() { if (log.Count > 60) log.RemoveRange(0, log.Count - 60); }

    // ---------- State transport and saves ----------
    public GameWorldState State() => new()
    {
        Crafts = [.. crafts], Forge = forge, Cheats = CheatsNow(), Stepping = Stepping ? true : null, PlayerId = PlayerId, Gold = Gold, Xp = Xp, SpentPoints = HeroRules.Total(SpentPoints) > 0 ? SpentPoints : null, Bag = [.. Bag], EquippedWeaponId = EquippedWeaponId, EquippedArmorId = EquippedArmorId, EquippedOffHandId = EquippedOffHandId, EquippedHeadId = EquippedHeadId, EquippedHandsId = EquippedHandsId, Stamina = Stamina < MaxStamina ? Stamina : null, Mana = manaSpent > 0 ? Mana : null, Water = drunk, Sprinting = Sprinting ? true : null, Sneaking = Sneaking ? true : null, Hop = hop, SkillSlots = slots.Any(s => s.Length > 0) ? [.. slots] : [], ShotCount = shots > 0 ? shots : null, QuickSlots = quick.Any(q => q.Length > 0) ? [.. quick] : [], SpareWeaponId = spareWeapon, SpareOffHandId = spareOffHand, ShopNpcId = ShopNpcId, CombatMode = CombatMode,
        BagStacks = [.. bag], WornStacks = [.. EquipmentSlots.All.Where(worn.ContainsKey).Select(slot => worn[slot])], GroundPouches = PouchStates(), EmptiedPouchIds = [.. emptiedPouches], EnteredDoorId = enteredDoorId,
        Arena = arena, Log = [.. log], NextSerial = serial,
        Effects = effects.Select(e => new EffectState { Id = e.Id, OwnerId = e.OwnerId, SkillId = e.SkillId, Kind = e.Kind, X = e.X, Z = e.Z, Up = Math.Abs(e.Up) > .001 ? Math.Clamp(e.Up, -20, 40) : null,
            DirX = Math.Clamp(e.DirX, -1, 1), DirZ = Math.Clamp(e.DirZ, -1, 1), Traveled = e.Traveled, Time = Math.Min(e.Time, 100000), HitIds = [.. e.HitIds],
            Damage = e.Arrow ? e.Damage : null, Push = e.Arrow ? e.Push : null, Speed = e.Arrow ? e.Speed : null, Range = e.Arrow ? e.Range : null, Heavy = e.Arrow && e.Heavy ? true : null, Strong = e.Strong ? true : null }).ToList(),
        Quests = QuestStates(),
        DiscoveredZoneIds = [.. discoveredZones], Flags = [.. flags], ZoneIds = [.. currentZones],
        ZoneCooldowns = zoneCooldowns.Select(c => new ZoneCooldown { ZoneId = c.Key, Remaining = c.Value }).ToList(),
        RewardReceiptIds = [.. rewardReceipts],
        ConsumedInteractionIds = [.. consumedInteractions],
        WorldFacts = [.. worldFacts],
        HeroKnowledge = [.. heroKnowledge],
        DynamicQuests = [.. dynamicQuests],
        DynamicCooldowns = dynamicCooldowns.Select(c => new DynamicCooldownState { Key = c.Key, AvailableAtTick = c.Value }).ToList(),
        ActiveInteraction = activeInteraction,
        QuestMarkers = ComputeQuestMarkers(), TrackedQuestId = Followed(trackedQuestId) ? trackedQuestId : null,
        NavigationHintPreference = navigationHintPreference,
        WorldHour = WorldHour,
        WorldDay = WorldDay,
        WorldClockTicks = Tick + hourOffsetTicks, WaitingUntil = waitUntil,
        ActiveDialogue = activeDialogue ?? StageTalk(),
        NpcSocialStates = [.. npcStates.Values],
        Relationships = [.. relationships],
        NpcMemories = [.. npcMemories],
        NpcBeliefs = [.. npcBeliefs],
        Settlements = [.. settlements.Values],
        SpawnLedgers = [.. spawnLedgers.Values],
        PermanentDeadNpcIds = [.. permanentDeadNpcIds],
        GatheredPlants = [.. gathered], TurnedGateIds = [.. turnedGates.Order(StringComparer.Ordinal)], MovedThings = MovedThings(), Carrying = carrying, Sitting = sitting, BoardId = boardId, Law = LawNow(), Companion = companion, Brawl = brawl, Scene = scene, Hunters = [.. hunters], FlagTimes = [.. flagTimes.OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => new FlagTime { Id = f.Key, Tick = f.Value })], Habitats = HabitatStates(),
        Beds = BedStates(), YardStacks = YardStates(), Thefts = [.. thefts], Searches = [.. searches.Values.OrderBy(s => s.GuardId, StringComparer.Ordinal)], ShopMarkup = ShopMarkup(), ShopOffers = Dealer(Find(ShopNpcId ?? "")) is { } selling ? [.. Offers(selling)] : [], ShopBids = Dealer(Find(ShopNpcId ?? "")) is { } buying ? [.. Bids(buying)] : [], ShopPurse = Dealer(Find(ShopNpcId ?? ""))?.Purse, ShopNews = SmithNews(), LearnedParts = [.. learnedParts.Order(StringComparer.Ordinal)], ForgeTrust = forge is { SmithId: not null } his ? TrustOf(his) : null, ForgeRent = forge is { } hired && RentOf(hired) is > 0 and var rent ? rent : null, ShopDearth = Dealer(Find(ShopNpcId ?? "")) is { } dear && VillageOf(dear) is { } wants && DearthOf(wants) is >= .1 and var want ? (long)Math.Round(want * DearthMost) : null, CityTrades = [.. cityDays.OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => new TownDay { Id = c.Key, Day = c.Value })], HelpOwed = owed > 0 ? owed : null, HelpDay = helpDay, PickedPlants = PickedStates(), Meal = meal,
        Rain = Rain > 0 ? Rain : null, Wetness = Wetness > 0 ? Wetness : null, WeatherOrder = weatherOrder, WeatherOrderUntil = weatherOrderUntil > 0 ? weatherOrderUntil : null,
        Actors = actors.Select(a => new ActorState
        {
            Id = a.Id, CharacterId = a.CharacterId, BareHands = FistsOnly(a) ? true : null, Gesture = a.Gesture ?? (Distance(a.X, a.Z, a.HomeX, a.HomeZ) < .6 ? a.Pose : null), Look = a.Looks, PlacementId = a.PlacementId, Team = a.Team, X = a.X, Z = a.Z, Up = a.Up > 0 ? a.Up : null, HomeX = a.HomeX, HomeZ = a.HomeZ,
            FacingX = Math.Clamp(a.FacingX, -1, 1), FacingZ = Math.Clamp(a.FacingZ, -1, 1), Hp = a.Hp, MaxHp = a.MaxHp, Action = a.Action, ActionTime = Math.Min(a.ActionTime, 100000),
            ActionId = a.ActionId, AttackFacingX = Math.Clamp(a.AttackFacingX, -1, 1), AttackFacingZ = Math.Clamp(a.AttackFacingZ, -1, 1), HitIds = [.. a.HitIds],
            Order = a.Order, OrderX = a.Order == "move" ? a.OrderX : null, OrderZ = a.Order == "move" ? a.OrderZ : null, OrderTargetId = a.OrderTargetId, OrderStackIndex = a.OrderStack,
            ArenaRunId = a.ArenaRunId, Respawn = a.Respawn > 0 ? a.Respawn : null, Moving = a.Moving, PushX = a.PushX != 0 ? a.PushX : null, PushZ = a.PushZ != 0 ? a.PushZ : null,
            Cooldowns = a.Cooldowns.Select(c => new SkillCooldown { SkillId = c.Key, Remaining = c.Value }).ToList(),
            CastSkillId = a.CastSkillId, CastX = a.CastSkillId is null ? null : a.CastX, CastZ = a.CastSkillId is null ? null : a.CastZ, AttackId = a.Attack?.Id, StunSeconds = a.Action == "stagger" && a.StunFor > 0 ? a.StunFor : null, Stuck = a.Stuck > 0 ? a.Stuck : null, HasStuck = a.StuckIn == a.ActionId && a.StuckIn > 0 ? true : null, NextBlow = a.NextBlow > 0 ? Math.Min(60, a.NextBlow) : null, StoppedAt = a.Action == "recovery" ? a.StoppedAt : null, Down = Lies(a) ? true : null, Falls = a.Falls > 0 ? a.Falls : null, Scattered = ScatteredNow(a), Crawls = a.Crawls && a.Alive ? true : null, Cowers = a.Cowers ? true : null, BurnSeconds = a.BurnFor > 0 ? a.BurnFor : null, BurnById = a.BurnFor > 0 ? a.BurnBy : null, BleedSeconds = a.BleedLeft > 0 ? a.BleedLeft : null, BleedDamage = a.BleedLeft > 0 ? a.BleedRate : null, BleedById = a.BleedLeft > 0 ? a.BleedBy : null, Mood = a.Alive ? a.Mood : null, Mends = a.Alive ? a.Mends : null, Work = a.Alive ? a.Work : null, WorkBed = a.Alive && a.Work is not null && AtBed(a) ? a.JobId![4..] : null, WorkShare = a.Alive && a.Work is not null && a.WorkTakes > 0 ? Math.Clamp(a.WorkDone / a.WorkTakes, 0, 1) : null, Load = a.Load > 0 ? a.Load : null, LoadItem = a.Load > 0 ? a.LoadItem : a.Hauling, HabitatId = a.HabitatId, Notice = a.Alive && a.Notice > 0 ? a.Notice : null, Aware = a.Alive && a.Aware ? true : null, SenseX = a.Alive && a.Notice > 0 ? a.SenseX : null, SenseZ = a.Alive && a.Notice > 0 ? a.SenseZ : null, Growth = a.Growth < 1 ? a.Growth : null, Hunger = a.Hunger > 0 ? a.Hunger : null, Leader = a.Leader ? true : null, QuarryId = a.Quarry, Decay = !a.Alive && a.Decay > 0 ? a.Decay : null, HeroDamage = a.HeroDamage > 0 ? a.HeroDamage : null, Heavy = a.Heavy && a.Action is ("windup" or "active" or "recovery") ? true : null
        }).ToList(),
        Horse = HorseNow(), StableNpcId = stableNpcId, FlyingHands = [.. boneHands], Fires = [.. fires], ReadBookIds = [.. readBooks], LearnedSkillIds = [.. learned], MaxMana = MagicNow.Mana > 0 ? MaxMana : null,
        Melee = MeleeCounters
    };
    public static GameWorld Restore(ProjectDocument project, GameWorldState state, long tick, ulong seed = 0, TheEnd.Runtime.Library.GroundMap? groundMap = null, TheEnd.Runtime.Library.GroundMap? coverMap = null, TheEnd.Runtime.Library.HeightMap? heightMap = null)
    {
        var world = new GameWorld(project, seed, groundMap, coverMap, heightMap);
        if (state.PlayerId != PlayerId || state.Actors.FirstOrDefault()?.Id != PlayerId) throw new InvalidDataException("Сохранение: нет героя.");
        if (state.Actors.Select(a => a.Id).Distinct().Count() != state.Actors.Count) throw new InvalidDataException("Сохранение: повтор ID персонажей.");
        foreach (var a in state.Actors)
            if (!world.characters.ContainsKey(a.CharacterId) || a.PlacementId is { } placement && !world.placements.ContainsKey(placement) || a.Hp > a.MaxHp)
                throw new InvalidDataException($"Сохранение не подходит к пакету: персонаж {a.Id}.");
        world.RestoreBag(state); world.RestoreQuick(state); world.RestorePouches(state);
        if (state.Arena is { } run && (!world.arenas.ContainsKey(run.ArenaId) || run.Wave >= world.arenas[run.ArenaId].Waves.Count)) throw new InvalidDataException("Сохранение: неизвестная арена.");
        world.actors.Clear();
        world.actorsById.Clear();
        foreach (var a in state.Actors)
        {
            world.AddActor(new Actor
            {
                Id = a.Id, CharacterId = a.CharacterId, Looks = a.Look, PlacementId = a.PlacementId, Team = a.Team, X = a.X, Z = a.Z, Up = a.Up ?? 0, HomeUp = a.PlacementId is { } where && world.placements[where].Placement.Overrides?.OnWall == true, HomeX = a.HomeX, HomeZ = a.HomeZ,
                FacingX = a.FacingX, FacingZ = a.FacingZ, Hp = a.Hp, MaxHp = a.MaxHp, Action = a.Action, ActionTime = a.ActionTime, ActionId = a.ActionId,
                AttackFacingX = a.AttackFacingX ?? 1, AttackFacingZ = a.AttackFacingZ ?? 0, HitIds = [.. a.HitIds], Order = a.Order, OrderX = a.OrderX ?? 0, OrderZ = a.OrderZ ?? 0,
                OrderTargetId = a.OrderTargetId, OrderStack = a.OrderStackIndex, ArenaRunId = a.ArenaRunId, Respawn = a.Respawn ?? 0, Moving = a.Moving, PushX = a.PushX ?? 0, PushZ = a.PushZ ?? 0,
                Cooldowns = a.Cooldowns.ToDictionary(c => c.SkillId, c => c.Remaining, StringComparer.Ordinal),
                CastSkillId = a.CastSkillId, CastX = a.CastX ?? 0, CastZ = a.CastZ ?? 0, Load = a.Load ?? 0, LoadItem = a.Load > 0 ? a.LoadItem : null, StunFor = a.StunSeconds ?? 0, StoppedAt = a.StoppedAt, Stuck = a.Stuck ?? 0, StuckIn = a.HasStuck == true ? a.ActionId : 0, NextBlow = a.NextBlow ?? 0, Down = a.Down == true, BurnFor = a.BurnSeconds ?? 0, BurnBy = a.BurnById, BleedLeft = a.BleedSeconds ?? 0, BleedRate = a.BleedDamage ?? 0, BleedBy = a.BleedById, Mood = a.Mood, Notice = a.Notice ?? 0, Aware = a.Aware == true, SenseX = a.SenseX ?? 0, SenseZ = a.SenseZ ?? 0, HabitatId = a.HabitatId, Growth = a.Growth ?? 1, Hunger = a.Hunger ?? 0, Leader = a.Leader == true, Quarry = a.QuarryId, LastTargetId = a.QuarryId, Decay = a.Decay ?? 0, HeroDamage = a.HeroDamage ?? 0
            });
        }
        foreach (var a in state.Actors)
            if (a.CastSkillId is { } cast && !world.skills.ContainsKey(cast) || a.Cooldowns.Any(c => !world.skills.ContainsKey(c.SkillId) && !OwnRests.Contains(c.SkillId))) throw new InvalidDataException($"Сохранение: неизвестное умение у {a.Id}.");
        foreach (var e in state.Effects)
            if (e.Kind is not ("arrow" or "stuck") && !world.skills.ContainsKey(e.SkillId)) throw new InvalidDataException("Сохранение: неизвестное умение эффекта.");
        world.effects.AddRange(state.Effects.Select(e => new Effect { Id = e.Id, OwnerId = e.OwnerId, SkillId = e.SkillId, Kind = e.Kind, X = e.X, Z = e.Z, Up = e.Up ?? 0,
            DirX = e.DirX, DirZ = e.DirZ, Traveled = e.Traveled, Time = e.Time, HitIds = [.. e.HitIds],
            Damage = e.Damage ?? 0, Push = e.Push ?? 0, Speed = e.Speed ?? ArrowSpeed, Range = e.Range ?? 0, Heavy = e.Heavy == true, Strong = e.Strong == true }));
        world.Gold = state.Gold; world.Xp = state.Xp; world.SpentPoints = state.SpentPoints ?? HeroRules.None; world.RestoreCheats(state); world.SyncHero(); world.RestoreSprint(state.Stamina); world.RestoreWater(state); world.hop = state.Hop; world.RestoreLearned(state); world.RestoreCrafts(state); world.learnedParts.UnionWith(state.LearnedParts); world.forge = state.Forge; world.RestoreSkills(state); world.RestoreBones(state); world.fires.AddRange(state.Fires); world.readBooks.AddRange(state.ReadBookIds);
        world.ShopNpcId = state.ShopNpcId;
        foreach (var a in state.Actors) if (a.AttackId is { } attackId && world.actorsById.TryGetValue(a.Id, out var fighter)) { fighter.Attack = world.AttacksOf(fighter).FirstOrDefault(x => x.Id == attackId); fighter.Heavy = a.Heavy == true; } world.CombatMode = state.CombatMode;
        world.arena = state.Arena; world.log.Clear(); world.log.AddRange(state.Log); world.serial = state.NextSerial; world.Tick = tick;
        world.RestoreQuests(state);
        world.RestoreP3State(state);
        world.RestoreWeather(state); world.RestoreBodies(state); world.RestoreThings(state); world.RestoreLaw(state); world.RestoreFields(state); world.RestoreThefts(state);
        world.gathered.Clear(); world.gatheredIds.Clear(); foreach (var id in state.GatheredPlants) world.Remember(id); foreach (var plant in state.PickedPlants) world.picked[plant.Id] = plant; world.meal = state.Meal; world.helpDay = state.HelpDay; world.owed = state.HelpOwed ?? 0; foreach (var town in state.CityTrades) world.cityDays[town.Id] = town.Day;
        world.discoveredZones.Clear(); world.discoveredZones.UnionWith(state.DiscoveredZoneIds);
        world.flags.Clear(); world.flags.UnionWith(state.Flags);
        world.currentZones.Clear(); world.currentZones.UnionWith(state.ZoneIds.Where(id => world.zones.ContainsKey(id)));
        world.zoneCooldowns.Clear(); foreach (var c in state.ZoneCooldowns) world.zoneCooldowns[c.ZoneId] = c.Remaining;
        world.RestoreTales(state); world.RestoreDoors(state); world.RestoreWild(state);
        world.RestoreHorse(state);
        world.turnedGates.UnionWith(state.TurnedGateIds.Where(world.gates.ContainsKey)); foreach (var actor in world.actors) world.Settle(actor);
        return world;
    }
}
