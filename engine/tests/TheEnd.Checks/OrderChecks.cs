using TheEnd.Contracts;
using TheEnd.Runtime;

static class OrderChecks
{
    public static void Run(Action<bool, string> check)
    {
        var map = VillageProjects.Blank("Путь", 24, 24, "grass"); map.Spawn = new(5, 12);
        for (var z = 0; z < 22; z++) map.Terrain[z * map.Width + 10] = "water";
        var destination = new WorldPoint(15.37, 12.19);
        foreach (var hz in new[] { 30, 60, 144 })
        {
            var move = new VillageSession(map); move.Command(new() { Action = "moveTo", Destination = destination });
            var safe = true;
            for (var i = 0; i < hz * 14; i++)
            {
                move.Advance(new(), 1.0 / hz);
                safe &= VillageProjects.Walkable(map, move.State.Player) && (move.State.Player.X < 10 || move.State.Player.X >= 11 || move.State.Player.Z >= 22);
            }
            check(safe && VillageSession.Distance(move.State.Player, destination) < .001 && move.State.OrderKind == "idle", $"mouse move routes around river and reaches exact fractional goal at {hz}Hz");
        }
        var orders = new VillageSession(VillageProjects.Blank("Приказы", 24, 24, "grass"));
        orders.Command(new() { Action = "moveTo", Destination = new(20, 20) }); orders.Advance(new(), .25);
        orders.Command(new() { Action = "moveTo", Destination = new(5.1, 5.2) });
        for (var i = 0; i < 200; i++) orders.Advance(new(), .05);
        check(VillageSession.Distance(orders.State.Player, new(5.1, 5.2)) < .001, "new ground click replaces old destination");
        orders.Command(new() { Action = "moveTo", Destination = new(double.NaN, 2) });
        check(orders.State.OrderKind == "idle" && double.IsFinite(orders.State.Player.X), "invalid destination cannot create corrupt order");
        var npcMap = VillageProjects.Blank("Разговор", 24, 24, "grass"); npcMap.Spawn = new(4, 4);
        npcMap.Objects.Add(new() { Id = "well", Kind = "well", Name = "Колодец", Position = new(18, 18) });
        var interact = new VillageSession(npcMap); interact.Command(new() { Action = "interact", TargetId = "well" });
        for (var i = 0; i < 500; i++) interact.Advance(new(), .03);
        check(interact.State.InteractionSerial == 1 && interact.State.InteractionObjectId == "well" && VillageSession.Distance(interact.State.Player, new(18, 18)) <= 2.3 && VillageProjects.Walkable(npcMap, interact.State.Player), "remote interaction approaches solid object and opens it once without entering collider");
        var arena = VillageProjects.Blank("Бой", 24, 24, "grass"); arena.Spawn = new(5, 12);
        arena.Objects.Add(new() { Id = "enemy", Kind = "enemy", Name = "Враг", Position = new(14, 12) });
        var attack = new VillageSession(arena); attack.State.Enemies[0].Windup = 100;
        attack.Command(new() { Action = "attackTarget", TargetId = "enemy" });
        check(attack.State.OrderKind == "idle", "exploration cannot accept an attack order");
        attack.Command(new() { Action = "toggleCombat" }); attack.Command(new() { Action = "attackTarget", TargetId = "enemy" });
        for (var i = 0; i < 600; i++) attack.Advance(new(), 1.0 / 60);
        check(attack.State.Enemies[0].Hp == 0 && attack.State.Player.X > 10 && attack.State.OrderKind == "idle", "one enemy click approaches repeats real sword swings and clears dead target");
        var cancel = new VillageSession(arena); cancel.State.Enemies[0].Windup = 100;
        cancel.Command(new() { Action = "enterCombat" }); cancel.Command(new() { Action = "attackTarget", TargetId = "enemy" });
        cancel.Advance(new(), .2); cancel.Command(new() { Action = "moveTo", Destination = new(3, 3) });
        for (var i = 0; i < 300; i++) cancel.Advance(new(), .03);
        check(cancel.State.Enemies[0].Hp == 36 && VillageSession.Distance(cancel.State.Player, new(3, 3)) < .001, "ground order cancels chasing and repeating attacks");
        cancel.Command(new() { Action = "attackTarget", TargetId = "enemy" }); cancel.Command(new() { Action = "toggleCombat" });
        check(cancel.State.Mode == "exploration" && cancel.State.OrderKind == "idle", "sheathing cancels attack order");
        var blocked = VillageProjects.Copy(arena);
        for (var z = 0; z < 24; z++) blocked.Terrain[z * 24 + 10] = "water";
        var unreachable = new VillageSession(blocked); unreachable.State.Mode = "combat"; unreachable.State.Enemies[0].Windup = 100;
        unreachable.Command(new() { Action = "attackTarget", TargetId = "enemy" });
        for (var i = 0; i < 120; i++) unreachable.Advance(new(), .03);
        check(unreachable.State.Enemies[0].Hp == 36 && unreachable.State.Player.X < 10 && unreachable.State.OrderKind == "idle", "unreachable attack order neither tunnels nor damages target by ID");
        var committed = new VillageSession(arena); committed.State.Mode = "combat"; committed.State.Player = new(12, 12); committed.State.Enemies[0].Windup = 100;
        committed.Command(new() { Action = "attackTarget", TargetId = "enemy" }); committed.Advance(new(), .05);
        committed.State.Enemies[0].Position = new(18, 12); committed.Advance(new(), .2);
        check(committed.State.Enemies[0].Hp == 36, "moving target can leave a committed autoattack hit shape and avoid damage");
    }
}
