using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>What the hero has at hand: the quick places, the second set of weapons, the purse; and how a blow is shown and heard.</summary>
static class QuickChecks
{
    public static void Run(Action<bool, string> check)
    {
        foreach (var (wide, high) in new[] { (420.0, 300.0), (1138, 646), (1904, 993), (3840, 2160) })
        {
            var at = PlayerHud.For(wide, high); var row = at.Quick.Append(at.Swap).ToList(); var all = row.Append(at.Bar).Append(at.Panel).ToList();
            var apart = all.All(a => all.All(b => a == b || a.X + a.Width <= b.X || b.X + b.Width <= a.X || a.Y + a.Height <= b.Y || b.Y + b.Height <= a.Y));
            check(row.Count == 11 && apart && row.All(b => b.X >= 0 && b.X + b.Width <= wide && b.Y >= 0 && b.Width >= 18) && row.All(b => PlayerHud.Covers(at, b.X + 2, b.Y + 2)), $"quick: the ten places and the second set fit over the bar at {wide}x{high}");
        }
        check(PlayerHud.QuickKey(0) == "1" && PlayerHud.QuickKey(8) == "9" && PlayerHud.QuickKey(9) == "0", "quick: the keys are 1 to 9 and 0");

        AttackDefinition Cut(string id) => new() { Id = id, Name = id, Type = "slash", Damage = 10, WindupMs = 200, ActiveMs = 100, RecoveryMs = 300, Reach = 1.8, ArcFrom = -60, ArcTo = 60 };
        ItemDefinition Thing(string id, string kind, string? slot = null, bool two = false) => new() { Id = id, Name = id, Kind = kind, Price = 1, Slot = slot, TwoHanded = two ? true : null, Heal = kind == "consumable" ? 20 : null, Attacks = kind == "weapon" ? [Cut("slash")] : [], Attack = kind == "weapon" ? new() { Damage = 10, WindupMs = 200, ActiveMs = 100, RecoveryMs = 300, Range = 1.8, ArcDegrees = 120 } : null };
        var p = StoreChecks.World();
        p = p with { Items = [.. p.Items, Thing("qk_sword", "weapon"), Thing("qk_axe", "weapon", null, true), Thing("qk_shield", "armor", EquipmentSlots.OffHand), Thing("qk_potion", "consumable"), Thing("qk_ore", "material")], Gameplay = p.Gameplay! with { StartingItemIds = ["qk_sword", "qk_shield", "qk_axe", "qk_potion", "qk_potion", "qk_ore"] } };
        var w = new GameWorld(p, 3); void Do(string type, string? id = null, long? place = null) => w.Input(new() { Type = type, ItemId = id, Slot = place });
        check(w.QuickSlots[0] == "qk_potion" && w.QuickSlots.Skip(1).All(q => q == ""), "quick: what heals lies at hand from the start");
        Do("useQuick", null, 0); check(w.State().BagStacks.Single(b => b.ItemId == "qk_potion").Quantity == 1, "quick: its key uses one");
        Do("useQuick", null, 0); Do("useQuick", null, 0); check(!w.Bag.Contains("qk_potion") && w.QuickSlots[0] == "qk_potion" && w.State().Log.Any(e => e.Kind == "error" && e.Text.Contains("закончилось")), "quick: used up, it keeps its place and says so");
        Do("assignQuick", "qk_axe", 9); Do("assignQuick", "qk_ore", 1); check(w.QuickSlots[9] == "qk_axe" && w.QuickSlots[1] == "", "quick: a weapon may lie there, ore may not");
        Do("assignQuick", "qk_axe", 0); check(w.QuickSlots[0] == "qk_axe" && w.QuickSlots[9] == "qk_potion", "quick: two things change places"); Do("assignQuick", "", 9); check(w.QuickSlots[9] == "", "quick: a place is freed");

        Do("equip", "qk_sword"); Do("equip", "qk_shield"); Do("setSpare", "qk_axe"); var weight = w.CarriedGrams; var many = w.Bag.Count;
        Do("swapWeapons"); var axe = w.State(); check(axe.EquippedWeaponId == "qk_axe" && axe.EquippedOffHandId is null && axe.SpareWeaponId == "qk_sword" && axe.SpareOffHandId == "qk_shield" && w.CarriedGrams == weight, "sets: the axe comes into both hands, sword and shield go behind it");
        var kept = GameWorld.Restore(p, axe, w.Tick, 3).State(); check(kept.SpareWeaponId == "qk_sword" && kept.SpareOffHandId == "qk_shield" && kept.QuickSlots.SequenceEqual(axe.QuickSlots), "sets: a save keeps both sets and the quick places");
        Do("swapWeapons"); var back = w.State(); check(back.EquippedWeaponId == "qk_sword" && back.EquippedOffHandId == "qk_shield" && back.SpareWeaponId == "qk_axe" && back.SpareOffHandId is null && w.Bag.Count == many, "sets: and back again, nothing lost or doubled");
        Do("equip", "qk_axe"); check(w.State() is { SpareWeaponId: "qk_sword", EquippedWeaponId: "qk_axe" }, "sets: put on from the bag, a thing of the second set gives its place to the one it replaced");
        w = new GameWorld(p, 3); Do("equip", "qk_sword"); w.Input(new() { Type = "toggleCombat" }); w.Input(new() { Type = "strike", X = w.State().Actors[0].X + 2, Z = w.State().Actors[0].Z }); while (w.State().Actors[0].Action == "windup") w.StepPart();
        Do("swapWeapons"); check(w.State().Actors[0].Action == "active" && w.EquippedWeaponId == "qk_sword", "sets: a swing already moving is finished with what it was begun with");
        for (var i = 0; i < 40; i++) w.Step(); Do("swapWeapons"); check(w.EquippedWeaponId == "qk_axe" && w.EquippedOffHandId is null, "sets: with none chosen the other weapon of the bag is taken");

        check(w.State().Cheats?.Zones != true, "zones: where enemies will strike is hidden at first"); w.Input(new() { Type = "cheat", TargetId = GameWorld.CheatZones }); var shown = w.State();
        check(shown.Cheats is { Zones: true, Stats: false } && GameWorld.Restore(p, shown, w.Tick, 3).State().Cheats?.Zones == true, "zones: the switch shows them and a save keeps it"); w.Input(new() { Type = "cheat", TargetId = GameWorld.CheatZones }); check(w.State().Cheats is null, "zones: and hides them again");

        // The drawn swing: no jumps between the parts of a blow, and it is where the game's blade is while it hurts.
        foreach (var blow in new[] { Cut("slash"), Cut("thrust") with { Type = "thrust" } })
        {
            var line = new List<MeleeView.Swing>(); foreach (var (part, ms) in new[] { ("windup", blow.WindupMs), ("active", blow.ActiveMs), ("recovery", blow.RecoveryMs) }) for (var t = 0.0; t <= ms; t += 1) line.Add(MeleeView.SwingOf(blow, part, t / 1000));
            var jump = line.Zip(line.Skip(1), (a, b) => Math.Max(Math.Abs(a.Turn - b.Turn) / 60, Math.Max(Math.Abs(a.Lean - b.Lean), Math.Abs(a.Pull - b.Pull)))).Max(); var mid = MeleeView.SwingOf(blow, "active", .05); var up = MeleeView.SwingOf(blow, "windup", .2);
            check(jump < .06 && line[^1] is { Turn: < .01 and > -.01, Step: < .01 } && mid is { Turn: 0, Pull: 0 } && (up.Turn < -30 || up.Pull < -.3) && up.Lean < 0 && mid.Lean > 0, $"swing: {blow.Type}: drawn back, thrown through and back to rest without a jump ({jump:0.000})");
        }
        // The law of the held weapon: the fist by the body, 45 cm in a blow and 60 in a lunge; what is within stays as it is.
        var near = MeleeTrace.Held(.1, -.2, MeleeTrace.Hand); var brought = MeleeTrace.Held(-.62, -1, MeleeTrace.LungeHand);
        check(near == (.1, -.2) && Math.Abs(Math.Sqrt(brought.X * brought.X + brought.Y * brought.Y) - .6) < 1e-9 && Math.Abs(brought.X / brought.Y - .62) < 1e-9 && MeleeTrace.Held(0, 0, .45) == (0, 0) && MeleeTrace.Hand == .45, "swing: a fist beyond its limit is brought back to the body the same way");
        check(BlowSounds.Names.All(n => BlowSounds.Make(n) is { Length: > 3000 } s && s.Length % 2 == 0 && s.Any(b => b != 0)), "sounds: every blow has its sound");
        var cues = new SoundCues(); w = new GameWorld(p, 3); w.Input(new() { Type = "toggleCombat" }); cues.Read(w.State()); w.Input(new() { Type = "strike", X = w.State().Actors[0].X + 2, Z = w.State().Actors[0].Z }); var heard = new List<string>();
        for (var i = 0; i < 40; i++) { w.Step(); heard.AddRange(cues.Read(w.State()).Select(c => c.Name)); }
        check(heard.Count(h => h == "swing") == 1, "sounds: one swing is heard once");
    }
}
