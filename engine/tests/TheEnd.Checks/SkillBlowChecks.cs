using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;

/// <summary>Skills struck with the weapon in hand: the quick double blow and the whirl round oneself.</summary>
static class SkillBlowChecks
{
    private const double Tick = GameWorld.PartSeconds;
    public static void Run(Action<bool, string> check)
    {
        var punch = new AttackProfile { Damage = 10, Range = 1.2, ArcDegrees = 100, WindupMs = 100, ActiveMs = 100, RecoveryMs = 100 };
        CharacterDefinition Someone(string id, string role) => new() { Id = id, Name = id, Role = role, MaxHp = 1000, Armor = 0, MoveSpeed = 5, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = punch };
        SkillDefinition twice = new() { Id = "twice", Name = "Двойной удар", Shape = "double", Damage = 0, Range = 2, Radius = 1, Speed = 1, WindupMs = 0, DelayMs = 0, CooldownMs = 3000, StaminaCost = 18 };
        SkillDefinition whirl = new() { Id = "whirl", Name = "Круговой удар", Shape = "spin", Damage = 0, Range = 2, Radius = 2, Speed = 1, WindupMs = 80, DelayMs = 0, CooldownMs = 4000, StaminaCost = 15, HeldMs = 700, HeldCost = 35 };
        SkillDefinition lunge = new() { Id = "lunge", Name = "Выпад", Shape = "lunge", Damage = 0, Range = 3, Radius = 1, Speed = 16, WindupMs = 80, DelayMs = 0, CooldownMs = 4000, StaminaCost = 14, HeldMs = 500, HeldCost = 28 };
        ItemDefinition Weapon(string id, params AttackDefinition[] attacks) => new() { Id = id, Name = id, Kind = "weapon", Description = "", Price = 0, Slot = "mainHand", Artifact = true, Attack = punch, Attacks = [.. attacks] };
        AttackDefinition Slash(double windup, double active, double recovery, double reach, double arc, double damage = 10) => new() { Id = "s", Name = "s", Type = "slash", Damage = damage, WindupMs = windup, ActiveMs = active, RecoveryMs = recovery, Reach = reach, ArcFrom = -arc, ArcTo = arc, MaxTargets = 3 };
        AttackDefinition Thrust(double reach) => new() { Id = "t", Name = "t", Type = "thrust", Damage = 14, WindupMs = 143, ActiveMs = 96, RecoveryMs = 251, Reach = reach };
        ProjectDocument Arena(string? weapon, params (string Id, double X, double Z)[] foes) => new()
        {
            SchemaVersion = 1, Id = "project-blows", Name = "Удары", Revision = 1, Assets = [],
            Spaces = [new() { Id = "world-main", Width = 100, Depth = 100, ChunkSize = 64, ReferenceAssetId = null }], Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }],
            Items = [Weapon("sword", Slash(150, 128, 210, 1.9, 60)), Weapon("greatsword", Slash(252, 144, 312, 2.2, 75, 22)), Weapon("spear", Thrust(2.4), Slash(168, 128, 228, 2.7, 75)), Weapon("lance", Thrust(2.4)),
                Weapon("bow", new AttackDefinition { Id = "b", Name = "b", Type = "shot", Damage = 8, WindupMs = 450, ActiveMs = 1, RecoveryMs = 400, Reach = 9, Speed = 18 })],
            Placements = [new() { Id = "spawn", AssetId = "a", SpaceId = "world-main", X = 20, Z = 20, Width = 1, Height = 1, Rotation = 0, Kind = "spawn" },
                .. foes.Select(f => new WorldPlacement { Id = f.Id, AssetId = "a", SpaceId = "world-main", X = f.X, Z = f.Z, Width = 1, Height = 1, Rotation = 0, Kind = "npc", Overrides = new() { Links = new() { DefinitionId = "foe" } } })],
            Characters = [Someone("hero", "player") with { SkillIds = ["whirl", "twice", "lunge"] }, Someone("foe", "hostile") with { Mass = 100000, Attack = punch with { Damage = 0 } }],
            Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = weapon is null ? [] : [weapon] },
            Skills = [twice, whirl, lunge]
        };
        static void For(GameWorld w, double seconds) { for (var n = 0; n < Math.Round(seconds / Tick); n++) w.StepPart(); }
        static void Cast(GameWorld w, string id, double x, double z, bool held = false) => w.Input(new() { Type = "cast", SkillId = id, X = x, Z = z, Held = held });
        static void LetGo(GameWorld w, string id = "whirl") => w.Input(new() { Type = "release", SkillId = id });
        static ActorState Hero(GameWorld w) => w.State().Actors[0];
        static List<GameEvent> Hits(GameWorld w) => [.. w.State().Log.Where(e => e.Kind == "hit" && e.SourceId == GameWorld.PlayerId)];
        static double Busy(GameWorld w) { var n = 0; while (Hero(w).Action != "idle" && n < 900) { w.StepPart(); n++; } return n * Tick; }

        // ---- The double blow
        foreach (var weapon in new[] { "sword", "greatsword", "spear" })
        {
            var arena = Arena(weapon, ("foe1", 21.4, 20)); var plain = new GameWorld(arena); plain.Input(new() { Type = "toggleCombat" }); plain.Input(new() { Type = "strike", AttackId = "slash", X = 24, Z = 20 }); var one = Busy(plain); var usual = Hits(plain).Sum(h => h.Amount ?? 0);
            var w = new GameWorld(arena); Cast(w, "twice", 24, 20); var two = Busy(w); var hits = Hits(w);
            check(hits.Count == 2 && two < one * 1.05 && hits.Sum(h => h.Amount ?? 0) > usual * 1.4 && Math.Abs(w.MaxStamina - w.Stamina - 18) < 1, $"double blow, {weapon}: two hits of {hits.FirstOrDefault()?.Amount:0.#} in {two:0.00} s, one ordinary blow of {usual:0.#} takes {one:0.00} s");
        }
        var side = new GameWorld(Arena("sword", ("front", 21.4, 20), ("back", 18.6, 20))); Cast(side, "twice", 24, 20); For(side, 1);
        check(Hits(side).Count(h => h.TargetId == side.State().Actors[1].Id) == 2 && Hits(side).Count == 2, "double blow: strikes ahead there and back, nobody behind");
        var off = new GameWorld(Arena("sword")); Cast(off, "twice", 24, 20); For(off, .03); off.Input(new() { Type = "moveTo", X = 20, Z = 25 }); For(off, .3); check(off.Stamina == off.MaxStamina && Hero(off) is { Action: "idle", Cooldowns.Count: 0, Z: > 20.5 }, "double blow: a step calls it off while it is raised, and nothing is spent");
        var flows = new GameWorld(Arena("sword")); flows.Input(new() { Type = "toggleCombat" }); flows.Input(new() { Type = "strike", X = 24, Z = 20 }); while (Hero(flows).Action != "recovery") flows.StepPart(); Cast(flows, "twice", 24, 20); check(Hero(flows) is { Action: "windup", CastSkillId: "twice" }, "double blow: goes on at once from an ordinary blow that has landed");

        // ---- The whirl
        var round = Arena("sword", ("e", 21.9, 20), ("w", 18.1, 20), ("n", 20, 18.1), ("s", 20, 21.9), ("far", 20, 24));
        var quick = new GameWorld(round); Cast(quick, "whirl", 24, 20, true); For(quick, .02); LetGo(quick); var t = Busy(quick); var tapped = Hits(quick);
        check(tapped.Count == 4 && tapped.Select(h => h.TargetId).Distinct().Count() == 4 && Math.Abs(quick.MaxStamina - quick.Stamina - 15) < 1 && t < .75, $"whirl: pressed and let go, one turn meets all four around once, {t:0.00} s and 15 stamina");
        var slow = new GameWorld(round); Cast(slow, "whirl", 24, 20, true); For(slow, 1.5); var waits = Hero(slow); var unspent = slow.Stamina == slow.MaxStamina; LetGo(slow); Busy(slow); var held = Hits(slow);
        check(waits is { Action: "windup", Heavy: true } && unspent && held.Count == 8 && held.GroupBy(h => h.TargetId).All(g => g.Count() == 2) && held[0].Amount > tapped[0].Amount && slow.MaxStamina - slow.Stamina is > 30 and < 36, $"whirl: held for 0.7 s, two turns meet everyone twice, {held[0].Amount:0.#} each against {tapped[0].Amount:0.#}");
        var almost = new GameWorld(round); Cast(almost, "whirl", 24, 20, true); For(almost, .6); LetGo(almost); Busy(almost); check(Hits(almost).Count == 4, "whirl: let go before 0.7 s, one turn");
        double At(double far) { var w = new GameWorld(Arena("sword", ("foe1", 20 + far, 20))); Cast(w, "whirl", 24, 20, true); For(w, .02); LetGo(w); Busy(w); return Hits(w).Sum(h => h.Amount ?? 0); }
        double tip = At(1.95), between = At(1.45), middle = At(.95); check(tip > between && between > middle && Math.Abs(tip / middle - 2.5) < .05 && tip < 10.9 && Math.Abs(middle - 10.9 * .65 * .6) < .05, $"whirl: the tip does {tip:0.0}, nearer {between:0.0}, the middle of the blade {middle:0.0}");
        check(held.All(h => h.Heavy == true && h.Text.Contains("остриём")), "whirl: a hit with the tip is told and shown as a strong one");
        foreach (var weapon in new[] { "greatsword", "spear", "lance" }) { var w = new GameWorld(Arena(weapon, ("a", 21.6, 20), ("b", 18.4, 20))); Cast(w, "whirl", 24, 20, true); For(w, .02); LetGo(w); Busy(w); check(Hits(w).Count == 2, $"whirl: works with the {weapon}"); }

        // Walking while it turns: faster than an ordinary step, in any direction, without breaking it off.
        double Walks(bool turning, double x) { var w = new GameWorld(Arena("sword")); if (turning) { Cast(w, "whirl", 24, 20, true); For(w, .8); LetGo(w); For(w, .05); } w.Input(new() { Type = "moveTo", X = x, Z = 20 }); var from = Hero(w).X; For(w, .5); return turning && Hero(w).Action != "active" ? 0 : Math.Abs(Hero(w).X - from); }
        double ahead = Walks(true, 40), backwards = Walks(true, 5), ordinary = Walks(false, 40); check(ahead > ordinary * 1.5 && Math.Abs(ahead - backwards) < .05, $"whirl: turning, the hero covers {ahead:0.0} m forward and {backwards:0.0} m back in half a second, walking {ordinary:0.0}");
        var gathers = new GameWorld(Arena("sword")); gathers.Input(new() { Type = "moveTo", X = 40, Z = 20 }); For(gathers, .2); Cast(gathers, "whirl", 40, 20, true); var x0 = Hero(gathers).X; For(gathers, .3); gathers.Input(new() { Type = "moveTo", X = 20, Z = 40 }); For(gathers, .2); check(Hero(gathers) is { Action: "windup", CastSkillId: "whirl" } now && now.X > x0 + .5, "whirl: one goes on walking while gathering for it, a new step does not call it off");
        gathers.Input(new() { Type = "stop" }); check(Hero(gathers) is { Action: "idle", CastSkillId: null } && gathers.Stamina == gathers.MaxStamina, "whirl: called off on purpose, nothing is spent");

        // Tired: only what there is strength for.
        var tired = new GameWorld(round); tired.Input(new() { Type = "sprint" }); tired.Input(new() { Type = "moveTo", X = 60, Z = 60 }); while (tired.Stamina > 20) tired.StepPart(); tired.Input(new() { Type = "unsprint" }); tired.Input(new() { Type = "stop" }); Cast(tired, "whirl", 24, 20, true); For(tired, .75); var weak = Hero(tired).Heavy; LetGo(tired); For(tired, .05);
        check(weak is null && Hero(tired).Action == "active", $"whirl: with too little stamina for two turns it stays one");
        GameWorld Refused(string? weapon, string id) { var w = new GameWorld(Arena(weapon)); Cast(w, id, 24, 20, true); return w; }
        check(new[] { "twice", "whirl" }.All(id => Hero(Refused(null, id)).Action == "idle" && Hero(Refused("bow", id)).Action == "idle"), "double blow and whirl: only with a melee weapon in hand");

        // A saved game goes on with the same turn.
        var kept = new GameWorld(round); Cast(kept, "whirl", 24, 20, true); For(kept, .8); LetGo(kept); For(kept, .3); var again = GameWorld.Restore(round, kept.State(), 0); Busy(kept); Busy(again); check(Hits(kept).Count == 8 && Hits(again).Count == 8, "whirl: a game saved in the middle of it goes on to the same end");
        // An enemy with the skill shows it is coming and hurts the hero.
        var enemy = Arena("sword", ("foe1", 21.6, 20)); enemy = enemy with { Characters = [enemy.Characters[0], enemy.Characters[1] with { AggroRadius = 10, WeaponItemId = "sword", SkillIds = ["whirl"] }] };
        var meets = new GameWorld(enemy).Alerted(enemy); var shown = 0d; for (var n = 0; n < 4 / Tick && !meets.State().Log.Any(e => e.Kind == "hit" && e.TargetId == GameWorld.PlayerId && e.Text.Contains("Круговой")); n++) { meets.StepPart(); if (meets.State().Actors[1] is { Action: "windup", CastSkillId: "whirl" }) shown += Tick; }
        check(shown >= .7 && Hero(meets).Hp < Hero(meets).MaxHp, $"whirl: an enemy gathers for it in sight for {shown:0.0} s before it strikes");
        // Peaceful people standing by are not cut down by a whirl meant for an enemy.
        var crowd = Arena("sword", ("foe1", 21.6, 20), ("man", 18.4, 20)); crowd = crowd with { Characters = [.. crowd.Characters, Someone("villager", "npc")], Placements = [.. crowd.Placements.Select(p => p.Id == "man" ? p with { Overrides = new() { Links = new() { DefinitionId = "villager" } } } : p)] };
        var among = new GameWorld(crowd); Cast(among, "whirl", 24, 20, true); For(among, .02); LetGo(among); Busy(among); check(Hits(among).Count == 1, "whirl: the peaceful standing by are not hurt");

        // ---- Everyone the blade meets, not the first three
        var crowdAhead = Arena("sword", ("c1", 21.5, 19.2), ("c2", 21.6, 19.6), ("c3", 21.7, 20), ("c4", 21.6, 20.4), ("c5", 21.5, 20.8)); var many = new GameWorld(crowdAhead); Cast(many, "twice", 24, 20); Busy(many);
        check(Hits(many).Count == 10, $"double blow: all five the blade goes through are hit both ways ({Hits(many).Count} hits)");

        // ---- The lunge
        var line = Arena("sword", ("l1", 21.6, 20), ("l2", 22.8, 20.1), ("l3", 24, 19.9), ("aside", 22.5, 21.8), ("behind", 18.5, 20), ("beyond", 27.5, 20));
        var full = new GameWorld(line); Cast(full, "lunge", 30, 20, true); For(full, 2); var drawnBack = Hero(full); var free = full.Stamina == full.MaxStamina; LetGo(full, "lunge"); var lasts = Busy(full); var struckAll = Hits(full);
        check(drawnBack is { Action: "windup", Heavy: true, X: 20 } && free, "lunge: the weapon stays drawn back for as long as the button is held, nothing spent");
        check(Math.Abs(Hero(full).X - 23) < .11 && Math.Abs(Hero(full).Z - 20) < .01 && lasts < .5 && full.MaxStamina - full.Stamina is > 26 and < 29, $"lunge: let go, the hero flies {Hero(full).X - 20:0.0} m after the point, {lasts:0.00} s in all");
        check(struckAll.Count == 3 && struckAll.Select(h => h.TargetId).Distinct().Count() == 3, $"lunge: all three in line are hit once, those aside, behind and beyond are not ({struckAll.Count})");
        var early = new GameWorld(line); Cast(early, "lunge", 30, 20, true); For(early, .02); LetGo(early, "lunge"); Busy(early); check(Math.Abs(Hero(early).X - 21.5) < .11 && Hits(early).Count >= 2 && Hits(early)[0].Amount < struckAll[0].Amount * .7, $"lunge: let go at once it carries {Hero(early).X - 20:0.0} m and does {Hits(early)[0].Amount:0.#} instead of {struckAll[0].Amount:0.#}");
        var turned = new GameWorld(Arena("sword")); Cast(turned, "lunge", 30, 20, true); For(turned, .6); turned.Input(new() { Type = "aim", X = 20, Z = 30 }); LetGo(turned, "lunge"); Busy(turned); check(Math.Abs(Hero(turned).Z - 23) < .11 && Math.Abs(Hero(turned).X - 20) < .01, "lunge: goes where the cursor points when it is let go");
        var walled = Arena("sword"); walled = walled with { Walls = [new() { Id = "w1", Kind = "palisade", Points = [new() { X = 21.5, Z = 15 }, new() { X = 21.5, Z = 25 }] }] }; var stopped = new GameWorld(walled); Cast(stopped, "lunge", 30, 20, true); For(stopped, .6); LetGo(stopped, "lunge"); Busy(stopped); check(Hero(stopped).X is > 20.5 and < 21.4, $"lunge: a wall stops it at {Hero(stopped).X:0.0}");
        foreach (var weapon in new[] { "greatsword", "spear" }) { var w = new GameWorld(Arena(weapon, ("a", 22, 20), ("b", 23.5, 20))); Cast(w, "lunge", 30, 20, true); For(w, .6); LetGo(w, "lunge"); Busy(w); check(Hits(w).Count == 2, $"lunge: works with the {weapon}"); }
        var saves = new GameWorld(line); Cast(saves, "lunge", 30, 20, true); For(saves, .6); LetGo(saves, "lunge"); For(saves, .08); var loaded = GameWorld.Restore(line, saves.State(), 0); Busy(saves); Busy(loaded); check(Math.Abs(Hero(loaded).X - Hero(saves).X) < .05 && Hits(loaded).Count == 3, "lunge: a game saved in the flight goes on to the same end");
        check(Hero(Refused(null, "lunge")).Action == "idle" && Hero(Refused("bow", "lunge")).Action == "idle" && SkillRules.Facts(lunge).Count() >= 5, "lunge: only with a melee weapon, its window tells the numbers");

        // What the picture is drawn from is what strikes.
        var seen = new GameWorld(round); Cast(seen, "whirl", 24, 20, true); For(seen, .8); LetGo(seen); For(seen, .1); check(MeleeView.Current(round, seen.State(), Hero(seen)) is { ArcFrom: -60, ArcTo: 660 }, "whirl: the picture takes the two turns from the same blow the rules strike with");
        check(SkillRules.Facts(whirl).Count() >= 5 && SkillRules.Facts(twice).Count() >= 3, "double blow and whirl: their windows tell the numbers");
    }
}
