using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>A castle: towers, gates and stairs on its line, and life on top of its walls.</summary>
static class CastleChecks
{
    private static WorldPoint At(double x, double z) => new() { X = x, Z = z };
    private static ActorState Hero(GameWorld w) => w.State().Actors[0];
    private static ActorState Actor(GameWorld w, string id) => w.State().Actors.First(a => a.Id == id);
    private static WorldPlacement Npc(string id, string character, double x, double z, bool onWall = false) => new() { Id = id, AssetId = "a", SpaceId = "world-main", X = x, Z = z, Width = 2, Height = 2, Rotation = 0, Kind = "npc", Overrides = new() { Links = new() { DefinitionId = character }, OnWall = onWall ? true : null } };
    /// <summary>A yard 40 by 30 m drawn by the brush: the far wall at z 20, the near one at 50.</summary>
    internal static WallLine Drawn()
    {
        var hand = new List<WorldPoint>(); (double X, double Z)[] corners = [(20, 20), (60, 20), (60, 50), (20, 50), (20, 20.5)];
        for (var i = 1; i < corners.Length; i++) for (var k = 0; k < 40; k++) hand.Add(At(corners[i - 1].X + (corners[i].X - corners[i - 1].X) * k / 40, corners[i - 1].Z + (corners[i].Z - corners[i - 1].Z) * k / 40));
        hand.Add(At(20, 20.5)); var n = 0; return Walls.Draw([], hand, "castle", true, () => "keep" + ++n)!.Put[0];
    }
    private static WallLine Click(WallLine wall, double x, double z, string what) => Walls.Click([wall], At(x, z), what, 2)!.Put[0];
    internal static WallLine Castle() => Click(Click(Click(Drawn(), 40, 50, "gate"), 42, 20, "stairs"), 60, 34, "stairs");

    public static void Run(Action<bool, string> check)
    {
        // ---------- What the author draws ----------
        var bare = Drawn(); var keep = Castle(); var plan = Walls.PlanOf(keep);
        check(bare is { Closed: true, Points.Count: 4, Towers.Count: 4 } && bare.Towers.All(t => bare.Points.Any(p => p.X == t.X && p.Z == t.Z)), "castle: led round, it has a tower at each of its corners");
        check(keep.Gates is [{ X: 40, Open: true }] && keep.Stairs.Count == 2 && plan.Stairs[0] is { Ux: 1, Oz: 1 } && plan.Stairs[1] is { Uz: -1, Ox: -1 }, "castle: gates and stairs go where one clicks; stairs stand in the yard, along a far wall to the right, along a side wall upwards");
        var turned = Click(keep, 42, 20, "stairs"); check(Walls.PlanOf(turned).Stairs[0].Ux == -1 && Click(turned, 42, 20, "stairs").Stairs.Count == 1 && Click(keep, 40, 50, "gate").Gates.Count == 0 && Click(keep, 20, 20, "tower").Towers.Count == 3, "castle: a second click turns the stairs, a third takes them away, and so with gates and towers");
        check(Walls.Click([keep], At(24, 20), "gate", 2) is null && Walls.Click([keep], At(40, 35), "tower", 2) is null, "castle: no gates in a tower, nothing far from a wall");
        var cut = Walls.Erase([keep], 40, 20, 3, () => "x").Put; check(cut is [{ Towers.Count: 4, Gates.Count: 1, Stairs.Count: 1 }], "castle: wiped in one place it keeps what stands elsewhere");
        var dragged = Walls.Move([keep], keep.Points.First(p => p.X == 60 && p.Z < 30), At(64, 18)).Put[0]; check(dragged.Towers.Count == 4 && dragged.Towers.Any(t => t.X == 64 && t.Z == 18), "castle: a dragged corner takes its tower along");
        var parts = Walls.Pieces([keep], 0, 0, 100, 100).Select(p => p.Part!.Kind).ToList();
        check(parts.Count(p => p == WallPartKind.Body) is > 110 and < 150 && parts.Count(p => p == WallPartKind.TowerTop) == 4 && parts.Count(p => p == WallPartKind.GateFront) == 1 && parts.Count(p => p == WallPartKind.Step) == 28 && parts.Contains(WallPartKind.Merlon), $"castle: {parts.Count} parts to draw, everything in its place");
        var pack = Path.Combine(AppContext.BaseDirectory, "asset-packs", "walls-v1"); check(new[] { "castle_face", "castle_walkway", "castle_tower_low", "castle_tower_top", "castle_gatehouse", "castle_gate_leaf", "castle_merlon_front", "castle_merlon_side", "tower_floor", "tower_jamb", "castle_door", "tower_ladder", "tower_hatch", "palisade_gate_frame", "palisade_gate_leaf", "palisade_post", "palisade_watchtower" }.All(n => File.Exists(Path.Combine(pack, n + ".png"))), "castle: its pictures are packed with the game");

        // ---------- Walking ----------
        var field = StepsChecks.World(); field = field with { Placements = [field.Placements[0] with { X = 40, Z = 40 }], Walls = [keep] };
        GameWorld Goes(GameWorld w, double x, double z, double seconds, Action<ActorState>? each = null) { w.Input(new() { Type = "moveTo", X = x, Z = z }); for (var i = 0; i < seconds * 20; i++) { StepsChecks.For(w, .05); each?.Invoke(Hero(w)); } return w; }
        bool Near(ActorState a, double x, double z, double up, double by = .4) => Math.Abs(a.X - x) < by && Math.Abs(a.Z - z) < by && Math.Abs((a.Up ?? 0) - up) < .01;
        double last = 0, jump = 0, most = 0; void Watch(ActorState a) { jump = Math.Max(jump, Math.Abs((a.Up ?? 0) - last)); last = a.Up ?? 0; most = Math.Max(most, last); }
        var climber = Goes(new(field), 48, 20, 12, Watch); check(Near(Hero(climber), 48, 20, 5) && jump < .6, $"castle: sent onto the wall the hero finds the stairs and climbs them step by step (at most {jump:0.00} m at once)");
        var saved = GameWorld.Restore(field, climber.State(), climber.Tick); check(ContractJson.Write(saved.State()) == ContractJson.Write(climber.State()), "castle: a save keeps the hero on the wall");
        Goes(climber, 60, 40, 14, Watch); check(Near(Hero(climber), 60, 40, 5) && jump < .6, "castle: along the top one goes through the corner tower to the next wall, without loading and without coming down");
        Goes(climber, 40, 50, 14); check(Near(Hero(climber), 40, 50, 5), "castle: over the gates the way along the top goes on");
        last = 5; jump = 0; Goes(climber, 40, 35, 25, Watch); check(Near(Hero(climber), 40, 35, 0) && jump < .6, "castle: down again only by the stairs, nobody falls off");
        var pushed = new GameWorld(field with { Placements = [field.Placements[0], Npc("up", "bandit", 45, 15, true)] }); var top = Actor(pushed, "up"); check(top is { Z: > 19 and < 21, Up: 5 }, "castle: a person set where the top of the wall is drawn stands on it");
        var outside = Goes(new(field), 40, 62, 8); check(Near(Hero(outside), 40, 62, 0), "castle: through open gates one goes out");
        var steep = Goes(new(field with { Walls = [keep with { Stairs = [] }] }), 48, 20, 8); check((Hero(steep).Up ?? 0) == 0 && Hero(steep).Z > 21.5, "castle: with no stairs there is no way up for one who only clicks");

        // ---------- Gates ----------
        var shut = new GameWorld(field); shut.Input(new() { Type = "useGate", TargetId = keep.Gates[0].Id }); StepsChecks.For(shut, 5); var closed = !shut.GateOpen(keep.Gates[0].Id); Goes(shut, 40, 62, 10);
        check(closed && Hero(shut).Z < 52, "castle: the hero shuts the gates, and nobody passes"); var again = GameWorld.Restore(field, shut.State(), shut.Tick); check(!again.GateOpen(keep.Gates[0].Id), "castle: shut gates stay shut in a save");
        again.Input(new() { Type = "useGate", TargetId = keep.Gates[0].Id }); StepsChecks.For(again, 4); Goes(again, 40, 62, 10); check(again.GateOpen(keep.Gates[0].Id) && Hero(again).Z > 60, "castle: and open again they let through");

        // ---------- Towers ----------
        var tower = keep.Towers.First(t => t.X == 20 && t.Z > 40).Id; var guest = new GameWorld(field); var housed = WallTops.Housed(field);
        guest.Input(new() { Type = "openDoor", TargetId = WallTops.TowerDoor + tower }); StepsChecks.For(guest, 25); var room = Rooms.At(housed, Hero(guest).X, Hero(guest).Z); check(room?.Id == WallTops.TowerRoom + tower, "castle: the lower door of a tower leads into its room");
        guest.Input(new() { Type = "openDoor", TargetId = WallTops.TowerLadder + tower }); StepsChecks.For(guest, 4); check(Near(Hero(guest), 20, 50.5, 5, 1), "castle: up the ladder one comes out on the wall");
        Goes(guest, 20, 35, 6); check(Near(Hero(guest), 20, 35, 5), "castle: and goes on along it"); guest.Input(new() { Type = "openDoor", TargetId = WallTops.TowerHatch + tower }); StepsChecks.For(guest, 8); var down = Rooms.At(housed, Hero(guest).X, Hero(guest).Z)?.Id == WallTops.TowerRoom + tower;
        var inRoom = GameWorld.Restore(field, guest.State(), guest.Tick); inRoom.Input(new() { Type = "leaveRoom" }); StepsChecks.For(inRoom, 4); check(down && (Hero(inRoom).Up ?? 0) == 0 && Math.Abs(Hero(inRoom).X - 20) < 3.5 && Math.Abs(Hero(inRoom).Z - 50) < 4.5, "castle: down through the hatch, and out by the lower door");

        // ---------- The fight ----------
        var bow = new AttackDefinition { Id = "shot", Type = "shot", Damage = 10, WindupMs = 300, ActiveMs = 1, RecoveryMs = 300, Reach = 16, Speed = 25 };
        var war = field with { Items = [new() { Id = "bow", Name = "Лук", Kind = "weapon", Price = 1, Slot = "mainHand", TwoHanded = true, Attacks = [bow] }], Characters = [.. field.Characters, field.Characters.First(c => c.Id == "bandit") with { Id = "archer", Name = "Лучник", WeaponItemId = "bow", AggroRadius = 14 }] };
        var full = Hero(new GameWorld(field)).MaxHp; double Health(ProjectDocument p, double seconds) { var w = new GameWorld(p).Alerted(p); StepsChecks.For(w, seconds); return Hero(w).Hp; }
        var above = war with { Placements = [field.Placements[0] with { X = 48, Z = 30 }, Npc("up", "archer", 48, 15, true)] }; check(Health(above, 5) < full, "castle: an archer on the wall shoots down into the yard");
        var below = new GameWorld(war with { Placements = [field.Placements[0], Npc("low", "archer", 48, 10)] }); Goes(below, 48, 20, 12); var hurt = below.Alerted(war with { Placements = [field.Placements[0], Npc("low", "archer", 48, 10)] }); StepsChecks.For(hurt, 8); check(Hero(hurt) is { Up: 5 } onTop && onTop.Hp < full, $"castle: an archer below shoots up at the wall (health {Hero(hurt).Hp:0})");
        var swords = war with { Placements = [field.Placements[0] with { X = 48, Z = 30 }, Npc("low", "bandit", 48, 24)], Walls = [keep with { Stairs = [] }] }; var high = new GameWorld(swords); var state = high.State(); state = state with { Actors = [state.Actors[0] with { X = 48, Z = 20, Up = 5 }, state.Actors[1] with { X = 48, Z = 22 }] };
        var parted = GameWorld.Restore(swords, state, 0).Alerted(swords); StepsChecks.For(parted, 5); check(Hero(parted) is { Up: 5 } unhurt && unhurt.Hp == full, "castle: from below nobody reaches with a hand");
        var chase = war with { Characters = [.. war.Characters.Select(c => c.Id == "bandit" ? c with { AggroRadius = 30 } : c)], Placements = [field.Placements[0] with { X = 48, Z = 30 }, Npc("low", "bandit", 40, 30)] }; var hunted = GameWorld.Restore(chase, new GameWorld(chase).State() is var s0 ? s0 with { Actors = [s0.Actors[0] with { X = 48, Z = 20, Up = 5 }, s0.Actors[1] with { X = 44, Z = 24 }] } : null!, 0).Alerted(chase); StepsChecks.For(hunted, 9); check(Hero(hunted).Hp < full && Actor(hunted, "low").Up == 5, $"castle: but by the stairs the enemy comes up ({Hero(hunted).Hp:0}, {Actor(hunted, "low").X:0.0} {Actor(hunted, "low").Z:0.0} {Actor(hunted, "low").Up ?? 0:0.0} {Actor(hunted, "low").Notice} {Actor(hunted, "low").Action})");

        // ---------- The watch ----------
        var watch = war with { Characters = [.. war.Characters, war.Characters.First(c => c.Id == "trader") with { Id = "guard", Name = "Стражник", SocialRole = "guard", WeaponItemId = "bow" }], Placements = [field.Placements[0], Npc("watch", "guard", 30, 15, true)], Walls = [keep with { Stairs = [] }] };
        var post = new GameWorld(watch); StepsChecks.For(post, 3); var stands = Near(Actor(post, "watch"), 30, 20, 5, .8); var fallen = post.State(); fallen = fallen with { Actors = [fallen.Actors[0], fallen.Actors[1] with { X = 30, Z = 32, Up = null, Mood = null }] };
        var back = GameWorld.Restore(watch, fallen, post.Tick); back.Input(new() { Type = "stop" }); check(stands, "castle: an archer of the watch keeps the place given on the wall"); StepsChecks.For(back, 30); check(Near(Actor(back, "watch"), 30, 20, 5, .8), $"castle: from the yard the guard goes back up through a tower ({Actor(back, "watch").X:0.0}, {Actor(back, "watch").Z:0.0}, {Actor(back, "watch").Up ?? 0:0})");

        // ---------- Order ----------
        check(ContractJson.Write(new GameWorld(field with { Walls = [] }).State()).Contains("\"up\"") == false, "castle: without walls nothing is new in a save");
        var clock = System.Diagnostics.Stopwatch.StartNew(); var crowd = new GameWorld(war with { Placements = [field.Placements[0], .. Enumerable.Range(0, 30).Select(i => Npc("g" + i, "trader", 24 + i, 15, true))] }); StepsChecks.For(crowd, 5); var each2 = clock.Elapsed.TotalMilliseconds / 100; check(each2 < 5, $"castle: thirty people on the walls cost {each2:0.00} ms a step");
    }
}
