using TheEnd.Contracts;
using TheEnd.Runtime;

static class InventoryChecks
{
    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        var modes = new VillageSession(VillageProjects.Create()); modes.State.Player = new(20, 20);
        modes.State.Enemies[0].Position = new(21, 20); modes.State.Enemies[0].Windup = 100;
        modes.Advance(new() { Attack = true, Cast = true, Aim = new(21, 20) }, .2);
        check(modes.State.Mode == "exploration" && modes.State.SwingTime == 0 && modes.State.Projectiles.Count == 0 && modes.State.Enemies[0].Hp == 36, "exploration ignores combat input at the authoritative runtime boundary");
        modes.Command(new() { Action = "enterCombat" }); modes.Advance(new() { Attack = true, Aim = new(21, 20) }, .05);
        modes.Command(new() { Action = "leaveCombat" }); modes.Advance(new() { Aim = new(21, 20) }, .2);
        check(modes.State.Mode == "exploration" && modes.State.Enemies[0].Hp == 24, "sheathing blocks new attacks without erasing an already committed hit");
        modes.State.Enemies[0].Windup = .01; modes.State.Enemies[0].AttackPoint = modes.State.Player;
        modes.Advance(new() { Aim = new(21, 20) }, .1);
        check(modes.State.Hp == 94, "exploration mode does not disable enemy attacks or grant invulnerability");
        modes.Command(new() { Action = "enterCombat" });
        check(VillageSession.Restore(modes.Save()).State.Mode == "combat", "drawn weapon mode survives checkpoint save");
        modes.Advance(new() { Cast = true, SkillId = "invented-skill", Aim = new(22, 20) }, .01);
        check(modes.State.Projectiles.Count == 0 && modes.State.CastCooldown == 0, "unknown skill cannot create a projectile or consume cooldown");
        var game = new VillageSession(VillageProjects.Create()); game.State.Player = new(11, 19); game.State.Gold = 300;
        void Buy() => game.Command(new() { Action = "buyWeapon", TargetId = "smith", ItemId = "iron_sword" });
        Buy(); Buy();
        check(game.State.Gold == 20 && game.State.Bag.Single().Quantity == 2 && game.State.EquippedWeaponId == "training_sword" && VillageInventoryRules.Damage(game.State) == 12, "two purchases debit exact legacy price and add copies without altering equipped damage");
        Buy(); check(game.State.Bag.Single().Quantity == 2 && game.State.Gold == 20, "insufficient funds leave weapon bag and gold unchanged");
        game.State.Gold = 300; game.State.Player = game.Project.Spawn; Buy();
        check(game.State.Gold == 300 && game.State.Bag.Single().Quantity == 2, "remote weapon purchase cannot mutate inventory");
        game.Command(new() { Action = "equip", ItemId = "not-owned" });
        check(game.State.EquippedWeaponId == "training_sword" && game.State.Bag.Single().Quantity == 2, "cannot equip unknown or unowned item");
        game.Command(new() { Action = "equip", ItemId = "iron_sword" });
        check(game.State.Bag.Sum(e => e.Quantity) == 2 && game.State.EquippedWeaponId == "iron_sword" && VillageInventoryRules.Damage(game.State) == 20, "manual equip conserves owned quantity and changes actual damage");
        var saved = game.Save(); var restored = VillageSession.Restore(saved);
        restored.State.Bag[0].Quantity++;
        check(game.State.Bag[0].Quantity == saved.State.Bag[0].Quantity && restored.State.EquippedWeaponId == "iron_sword", "save and restore preserve equipment and isolate bag copies");
        saved.State.Bag.Add(new() { ItemId = "iron_sword", Quantity = 1 });
        reject(() => VillageSession.Restore(saved), "duplicate bag row rejected");
        saved = game.Save(); saved.State.Bag[0].Quantity = -1; reject(() => VillageSession.Restore(saved), "negative bag quantity rejected");
        saved = game.Save(); saved.State.EquippedWeaponId = "deleted-item"; reject(() => VillageSession.Restore(saved), "unknown equipped weapon rejected");
        game.Command(new() { Action = "unequip" }); game.Command(new() { Action = "unequip" });
        check(game.State.EquippedWeaponId is null && game.State.Bag.Sum(e => e.Quantity) == 3, "unequip returns item once and cannot duplicate on repeated command");
        game.State.Mode = "combat";
        game.Advance(new() { Attack = true, Aim = new(20, 20) }, .1);
        check(game.State.SwingTime == 0, "empty weapon slot cannot produce sword attack");
        var legacy = game.Save(); legacy.Version = 1; legacy.State.ForgedSword = true; legacy.State.Bag.Clear();
        var migrated = VillageSession.Restore(legacy);
        check(migrated.State.EquippedWeaponId == "iron_sword" && migrated.State.Bag.Single().ItemId == "training_sword" && migrated.Save().Version == 2, "v1 checkpoint migrates old automatic sword equipment without losing starter weapon");
        var swing = new VillageSession(VillageProjects.Create()); swing.State.Mode = "combat"; swing.State.Player = new(20, 20); VillageInventoryRules.Add(swing.State, "iron_sword");
        swing.State.Enemies[0].Position = new(21, 20); swing.State.Enemies[0].Windup = 100;
        swing.Advance(new() { Attack = true, Aim = new(21, 20) }, .05); swing.Command(new() { Action = "equip", ItemId = "iron_sword" });
        swing.Advance(new() { Aim = new(21, 20) }, .2);
        check(swing.State.Enemies[0].Hp == 24, "weapon swap cannot change damage of an already committed swing");
    }
}
