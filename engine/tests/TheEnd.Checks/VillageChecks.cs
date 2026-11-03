using TheEnd.Contracts;
using TheEnd.Runtime;

static class VillageChecks
{
    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        var project = VillageProjects.Create(); VillageProjects.Validate(project);
        var game = new VillageSession(project);
        void Act(string action, string id) => game.Command(new() { Action = action, TargetId = id });
        void Time(double seconds) { for (var i = 0; i < (int)Math.Ceiling(seconds * 60); i++) game.Advance(new() { Aim = new(20, 20) }, 1.0 / 60); }
        check(game.State.Enemies.Count == 2, "village starts with two world enemies");
        project.Objects.Single(o => o.Id == "elder").Position = new(5, 5);
        check(game.Project.Objects.Single(o => o.Id == "elder").Position == new WorldPoint(10, 9), "play authoring snapshot isolated");
        Act("quest", "elder"); check(game.State.Quest == "notStarted", "remote quest interaction rejected");
        game.State.Player = new(18, 10); Act("well", "well"); check(game.State.Quest == "notStarted", "well cannot complete unaccepted quest");
        game.State.Player = new(11, 9); Act("quest", "elder"); check(game.State.Quest == "accepted", "elder accepts quest nearby");
        game.State.Player = new(18, 10); Act("well", "well"); Act("well", "well"); check(game.State.Quest == "found", "well supplies quest sword once");
        game.State.Player = new(11, 9); Act("quest", "elder"); Act("quest", "elder"); check(game.State.Quest == "completed" && game.State.Gold == 50, "return quest reward cannot repeat");
        game.State.Player = new(35, 24); Act("mine", "mine"); Act("mine", "mine"); check(game.State.Ore == 1, "mining cooldown prevents duplicate instant extraction");
        Time(.9); Act("mine", "mine"); Time(.9); Act("mine", "mine");
        game.State.Player = new(11, 19); Act("forge", "smith"); Act("forge", "smith");
        check(game.State.ForgedSword && game.State.Ore == 0 && game.State.Gold == 40 && game.State.EquippedWeaponId == "training_sword" && game.State.Bag.Single().ItemId == "iron_sword", "smith consumes resources once and puts crafted sword in bag without autoequip");
        game.Command(new() { Action = "equip", ItemId = "iron_sword" });
        check(game.State.EquippedWeaponId == "iron_sword" && game.State.Bag.Single().ItemId == "training_sword", "manual equip returns replaced weapon to bag");
        Act("buy", "smith"); check(game.State.Gold == 35 && game.State.Potions == 2, "shop purchase updates money and inventory");
        var save = VillageProjects.Copy(game.Save()); var restored = VillageSession.Restore(save);
        check(restored.State.Quest == "completed" && restored.State.ForgedSword && restored.State.Gold == 35 && restored.State.MineRemaining == 9, "game save restores quest shop crafting and resource depletion");
        save.State.Player = new(double.NaN, 1); reject(() => VillageSession.Restore(save), "corrupt save cannot create invalid player");
        game.State.Player = new(23, 19); game.Command(new() { Action = "arena", TargetId = "guard", EnemyCount = 9 });
        check(!game.State.ArenaActive, "invalid arena size rejected");
        game.Command(new() { Action = "arena", TargetId = "guard", EnemyCount = 3, Difficulty = 2 });
        check(game.State.ArenaActive && game.State.Enemies.Count(e => e.Arena) == 3 && game.State.Enemies.Where(e => e.Arena).All(e => e.Hp == 48), "guard creates chosen count and difficulty in existing world");
        reject(() => game.Save(), "unfinished arena cannot be saved as safe checkpoint");
        game.Command(new() { Action = "enterCombat" });
        var gold = game.State.Gold;
        // Exercise the real attack/projectile/AI loop with a moving player, no forced kills.
        for (var i = 0; i < 12000 && game.State.ArenaActive; i++)
        {
            var target = game.State.Enemies.Where(e => e.Arena && e.Hp > 0).OrderBy(e => VillageSession.Distance(e.Position, game.State.Player)).First();
            var d = VillageSession.Distance(target.Position, game.State.Player);
            var toward = d > 2.1 ? 1 : -1;
            game.Advance(new() { X = (target.Position.X - game.State.Player.X) * toward, Z = (target.Position.Z - game.State.Player.Z) * toward, Aim = target.Position, Attack = true, Cast = true }, 1.0 / 60);
        }
        check(!game.State.ArenaActive && game.State.Gold == gold + 60 && game.State.Message.Contains("Победа"), "playable three-enemy arena victory grants reward and returns to guard");
        Time(1); check(game.State.Gold == gold + 60, "arena victory reward cannot repeat on later ticks");
        var combat = new VillageSession(VillageProjects.Create()); combat.State.Mode = "combat"; combat.State.Player = new(20, 20);
        combat.State.Enemies[0].Position = new(21, 20); combat.State.Enemies[0].Windup = 100;
        combat.State.Enemies[1].Position = new(19, 20); combat.State.Enemies[1].Windup = 100;
        combat.Advance(new() { Aim = new(21, 20), Attack = true }, .2);
        combat.Advance(new() { Aim = new(19, 20) }, .2);
        check(combat.State.Enemies[0].Hp == 24 && combat.State.Enemies[1].Hp == 36, "sword hits once in committed forward sector, misses rear target");
        var dodged = new VillageSession(VillageProjects.Create()); dodged.State.Player = new(20, 20);
        dodged.State.Enemies[0].Position = new(20, 21); dodged.State.Enemies[0].Windup = .3; dodged.State.Enemies[0].AttackPoint = dodged.State.Player;
        dodged.Advance(new() { X = 1, Aim = new(20, 21) }, .25); dodged.Advance(new() { X = 1, Aim = new(20, 21) }, .1);
        check(dodged.State.Hp == 100, "moving out of telegraphed strike avoids damage");
        var hit = new VillageSession(VillageProjects.Create()); hit.State.Player = new(20, 20);
        hit.State.Enemies[0].Position = new(20, 21); hit.State.Enemies[0].Windup = .3; hit.State.Enemies[0].AttackPoint = hit.State.Player;
        hit.Advance(new() { Aim = new(20, 21) }, .25); hit.Advance(new() { Aim = new(20, 21) }, .1);
        check(hit.State.Hp == 94, "remaining in telegraphed strike receives damage");
        var blocked = VillageProjects.Create(); blocked.TerrainStrokes.Clear(); blocked.Terrain[21 * blocked.Width + 18] = "water";
        var movement = new VillageSession(blocked);
        for (var i = 0; i < 60; i++) movement.Advance(new() { X = 1, Aim = new(20, 20) }, 1.0 / 60);
        check(movement.State.Player.X < 18, "painted water blocks player movement");
        var projectile = new VillageSession(VillageProjects.Create()); projectile.State.Mode = "combat"; projectile.State.Player = new(20, 20);
        projectile.State.Enemies[0].Position = new(23, 20); projectile.State.Enemies[0].Windup = 100;
        projectile.Advance(new() { Aim = new(23, 20), Cast = true }, .25);
        projectile.Advance(new() { Aim = new(23, 20) }, .25);
        check(projectile.State.Enemies[0].Hp == 18 && projectile.State.Projectiles.Count == 0, "projectile travels hits once and disappears");
        var wallProject = VillageProjects.Create(); wallProject.Terrain[20 * 40 + 21] = "water";
        var wall = new VillageSession(wallProject); wall.State.Mode = "combat"; wall.State.Player = new(20.5, 20.5); wall.State.Enemies[0].Position = new(22.2, 20.5); wall.State.Enemies[0].Windup = 100;
        wall.Advance(new() { Aim = new(23, 20.5), Attack = true, Cast = true }, .25);
        check(wall.State.Enemies[0].Hp == 36 && wall.State.Projectiles.Count == 0, "terrain obstacle blocks both melee line and projectile");
        var fatal = new VillageSession(VillageProjects.Create()); fatal.State.Player = new(23, 19); fatal.Command(new() { Action = "arena", TargetId = "guard" });
        fatal.State.Hp = 1; fatal.State.Enemies.First(e => e.Arena).Windup = .01; fatal.State.Enemies.First(e => e.Arena).Position = fatal.State.Player; fatal.State.Enemies.First(e => e.Arena).AttackPoint = fatal.State.Player;
        fatal.Advance(new() { Aim = new(20, 20) }, .1);
        check(!fatal.State.ArenaActive && fatal.State.Hp == 100 && fatal.State.Player == fatal.Project.Spawn && fatal.State.Gold == 20, "arena defeat returns player without victory reward or item loss");
        blocked.Objects.RemoveAll(o => o.Kind == "well"); reject(() => VillageProjects.ValidatePlayable(blocked), "missing quest well prevents play");
        var badArena = VillageProjects.Create(); badArena.Terrain[10 * 40 + 31] = "water"; reject(() => VillageProjects.ValidatePlayable(badArena), "blocked arena floor prevents play");
        var missingMoney = new VillageSession(VillageProjects.Create()); missingMoney.State.Player = new(11, 19); missingMoney.State.Gold = 0;
        missingMoney.Command(new() { Action = "buy", TargetId = "smith" }); missingMoney.Command(new() { Action = "forge", TargetId = "smith" });
        check(missingMoney.State.Potions == 1 && !missingMoney.State.ForgedSword && missingMoney.State.Gold == 0, "insufficient funds cannot buy or forge");
    }
}
