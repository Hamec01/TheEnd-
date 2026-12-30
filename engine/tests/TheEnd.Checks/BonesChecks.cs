using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;

/// <summary>A skeleton that gathers itself twice, its flying hands, the crawl to the beloved; healing for mana and the things of a healer.</summary>
static class BonesChecks
{
    public static void Run(Action<bool, string> check)
    {
        const double Tick = GameWorld.PartSeconds;
        var punch = new AttackProfile { Damage = 10, Range = 1.2, ArcDegrees = 100, WindupMs = 300, ActiveMs = 100, RecoveryMs = 300 };
        CharacterDefinition Someone(string id, string role) => new() { Id = id, Name = id, Role = role, MaxHp = 100, Armor = 0, MoveSpeed = 3, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = punch };
        ItemDefinition Thing(string id, string kind, string slot) => new() { Id = id, Name = id, Kind = kind, Price = 0, Slot = slot, Artifact = true };
        var sword = Thing("sword", "weapon", "mainHand") with { Attacks = [new() { Id = "a", Name = "a", Type = "slash", Damage = 60, WindupMs = 100, ActiveMs = 100, RecoveryMs = 100, Reach = 1.6, ArcFrom = -70, ArcTo = 70 }] };
        var heal = new SkillDefinition { Id = "heal", Name = "heal", Shape = "heal", Damage = 0, Range = 1, Radius = 1, Speed = 1, WindupMs = 600, DelayMs = 0, CooldownMs = 8000, HealShare = .3, ManaCost = 30 };
        ProjectDocument Field(double hands = 8, double aggro = 0, double hp = 100, params string[] has) => new()
        {
            SchemaVersion = 1, Id = "project-bones", Name = "Кости", Revision = 1, Assets = [], Spaces = [new() { Id = "world-main", Width = 34, Depth = 34, ChunkSize = 64, ReferenceAssetId = null }], Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }],
            Items = [sword, Thing("robe", "armor", "body") with { ManaBonus = 40, SpellSaving = .2 }, Thing("staff", "armor", "offHand") with { HealPower = .5 }], Skills = [heal],
            Placements = [new() { Id = "spawn", AssetId = "a", SpaceId = "world-main", X = 20, Z = 20, Width = 1, Height = 1, Rotation = 0, Kind = "spawn" }, new() { Id = "mage", AssetId = "a", SpaceId = "world-main", X = 28, Z = 24, Width = 1, Height = 1, Rotation = 0, Kind = "object" },
                new() { Id = "bones", AssetId = "a", SpaceId = "world-main", X = 21.3, Z = 20, Width = 1, Height = 1, Rotation = 0, Kind = "npc", Overrides = new() { Links = new() { DefinitionId = "skeleton" } } }],
            Characters = [Someone("hero", "player") with { MaxHp = 960, MoveSpeed = 5 }, Someone("skeleton", "hostile") with { MaxHp = hp, AggroRadius = aggro, RewardXp = 90, Level = 1, Rises = new() { Times = 2, RiseSeconds = 1, HandDamage = hands, DiesBesideId = "mage" } }],
            Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = [.. has] }
        };
        static void For(GameWorld w, double seconds) { for (var n = 0; n < Math.Round(seconds / Tick); n++) w.StepPart(); }
        static ActorState Bones(GameWorld w) => w.State().Actors[1]; static ActorState Hero(GameWorld w) => w.State().Actors[0];
        static bool Until(GameWorld w, Func<GameWorldState, bool> what, double most) { for (var n = 0; n < most / Tick; n++) { if (what(w.State())) return true; w.StepPart(); } return what(w.State()); }
        void Kill(GameWorld w) => Until(w, s => { if (s.Actors[0].Action == "idle" && s.Actors[1].Action != "dead") w.Input(new() { Type = "attack", TargetId = s.Actors[1].Id }); return s.Actors[1].Scattered is not null || s.Actors[1].Crawls == true || s.Actors[1].Action == "dead"; }, 60);

        // Its blows: five of a whole one, those of one arm, the kick without arms.
        {
            var fight = new GameWorld(Field(aggro: 20)); var seen = new HashSet<string>(); var twice = 0; string? last = null; var leapt = false; ActorState? before = null;
            fight.Input(new() { Type = "toggleCombat" }); fight.Input(new() { Type = "attack", TargetId = Bones(fight).Id }); For(fight, 1); fight.Input(new() { Type = "stop" }); // It has its back to the hero until it is struck.
            for (var n = 0; n < 90 / Tick; n++)
            {
                fight.StepPart(); var foe = Bones(fight); if (foe.Action != "idle" && foe.AttackId is { } id && id != last) { seen.Add(id); if (last == BoneBlows.Haymaker && id == BoneBlows.HaymakerOn) twice++; }
                last = foe.Action == "idle" ? null : foe.AttackId ?? last; if (Hero(fight).Action == "dead") break;
            }
            check(new[] { BoneBlows.Scratch, BoneBlows.Haymaker, BoneBlows.HaymakerOn, BoneBlows.Overhead, BoneBlows.Kick, BoneBlows.Club }.All(seen.Contains) && !seen.Contains(BoneBlows.OneArm) && !seen.Contains(BoneBlows.KickNoArms) && twice > 0, $"bones: whole, it has five ways to strike ({string.Join(", ", seen)})");
            // It leaps back from blows it sees.
            fight = new GameWorld(Field(aggro: 20, hp: 5000, has: "sword")); fight.Input(new() { Type = "toggleCombat" });
            for (var n = 0; n < 25 / Tick && !leapt; n++)
            {
                if (Hero(fight).Action == "idle") fight.Input(new() { Type = "attack", TargetId = Bones(fight).Id }); fight.StepPart(); var foe = Bones(fight);
                leapt = before is not null && foe.Action == "idle" && Math.Sqrt(Math.Pow(foe.X - before.X, 2) + Math.Pow(foe.Z - before.Z, 2)) / Tick > 6; before = foe;
            }
            check(leapt, "bones: it leaps back from a blow it sees coming");
            // Without arms it kicks whoever comes near.
            fight = new GameWorld(Field(hands: 0, aggro: 20, has: "sword")); fight.Input(new() { Type = "toggleCombat" }); Kill(fight); fight.Input(new() { Type = "stop" }); Until(fight, s => s.Actors[1].Scattered is null, 3); var arms = new HashSet<string>();
            for (var n = 0; n < 30 / Tick; n++) { fight.StepPart(); if (Bones(fight) is { Action: not "idle", AttackId: { } id }) arms.Add(id); }
            check(arms.Count > 0 && arms.All(a => a is BoneBlows.OneArm or BoneBlows.Kick), $"bones: with one arm it strikes with that and kicks ({string.Join(", ", arms)})");
            Kill(fight); fight.Input(new() { Type = "stop" }); Until(fight, s => s.Actors[1].Scattered is null, 3); var kicked = false;
            for (var n = 0; n < 40 / Tick && !kicked && Bones(fight).Crawls != true; n++) { if (n % 20 == 0) fight.Input(new() { Type = "moveTo", X = Bones(fight).X, Z = Bones(fight).Z }); fight.StepPart(); kicked = Bones(fight).AttackId == BoneBlows.KickNoArms; }
            check(kicked, "bones: without arms it kicks whoever comes near");
        }

        // Two falls and the end.
        var project = Field(has: "sword"); check(GameplayRules.Diagnose(project).Errors.All(e => !e.Path.Contains("rises") && !e.Path.Contains("skills")), "bones: such a skeleton and such a skill are in order");
        var w = new GameWorld(project); w.Input(new() { Type = "toggleCombat" }); Kill(w); var first = Bones(w); var pieces = Hero(w).Hp;
        check(first is { Action: not "dead", Falls: 1, Scattered: not null } && w.FlyingHands.Count == 0, "bones: the first fatal blow only takes it apart");
        w.Input(new() { Type = "attack", TargetId = first.Id }); For(w, .8); check(Bones(w).Hp == first.Hp && Bones(w).Scattered > first.Scattered, "bones: while in pieces nothing harms it, and it gathers");
        Until(w, s => s.Actors[1].Scattered is null, 3); check(Math.Abs(Bones(w).Hp - 75) < 1 || Bones(w).Hp < 75, "bones: it rises with three quarters of its health"); check(w.FlyingHands is [{ Side: 0 }], "bones: one hand stays in the air");
        w.Input(new() { Type = "stop" }); Until(w, s => s.FlyingHands is [{ Stage: "swoops" }], 8); For(w, .6); var hit = Hero(w).Hp; check(hit < 1000 && w.State().Log.Any(e => e.Kind == "hit" && e.Text.Contains("Рука")), "bones: the hand strikes by itself");
        var saved = GameWorld.Restore(project, w.State(), 0); check(saved.FlyingHands.Count == 1 && Bones(saved).Falls == 1, "bones: a save keeps the fall and the hand");
        Kill(w); check(Bones(w).Falls == 2 && w.FlyingHands.All(h => h.Stage == "lies"), "bones: the second fall, the hand drops with it"); Until(w, s => s.Actors[1].Scattered is null, 3);
        check(w.FlyingHands.Count == 2 && Bones(w).Hp <= 50.1, "bones: then both hands are in the air"); w.Input(new() { Type = "stop" }); var near = Math.Abs(Bones(w).X - Hero(w).X) + Math.Abs(Bones(w).Z - Hero(w).Z); For(w, 2.5);
        var far = Math.Abs(Bones(w).X - Hero(w).X) + Math.Abs(Bones(w).Z - Hero(w).Z); check(far > near + 3 && Bones(w).Action == "idle", $"bones: and the rest of it runs away, {near:0.0} -> {far:0.0} m");
        var one = true; for (var n = 0; n < 10 / Tick; n++) { w.StepPart(); one &= w.FlyingHands.Count(h => h.Stage is "aims" or "swoops") <= 1; } check(one, "bones: the hands strike one at a time");
        for (var n = 0; n < 60 && Bones(w).Crawls != true; n++) Kill(w); var crawls = Bones(w); check(crawls is { Crawls: true, Action: not "dead" }, "bones: the third time it does not rise but crawls");
        Kill(w); check(Until(w, s => s.Actors[1].Action == "dead", 45) && Math.Abs(Bones(w).X - 28) < 1 && Bones(w).Z is > 24.4 and < 25 && w.FlyingHands.Count == 0, $"bones: it dies beside the mage, in front of him ({Bones(w).X:0.0}, {Bones(w).Z:0.0})");
        check(w.Xp is >= 88 and <= 92, $"bones: the experience is spread over all its lives, {w.Xp} of 90");

        // Guard, step aside, blade against a hand.
        GameWorld Handed(double hands) { var h = new GameWorld(Field(hands, has: "sword")); h.Input(new() { Type = "toggleCombat" }); Kill(h); Until(h, s => s.FlyingHands.Count == 1, 3); h.Input(new() { Type = "stop" }); Until(h, s => s.FlyingHands is [{ Stage: "aims" }], 8); return h; }
        var guard = Handed(8); var gh = guard.FlyingHands[0]; guard.Input(new() { Type = "guard", X = gh.X, Z = gh.Z }); var was = Hero(guard).Hp; Until(guard, s => s.FlyingHands[0].Stage is "lies" or "returns", 2);
        check(Hero(guard).Hp == was && guard.FlyingHands[0].Stage == "lies", "bones: a guard throws the hand down");
        var step = Handed(8); Until(step, s => s.FlyingHands[0].Time > GameWorld.HandAims * .85, 2); was = Hero(step).Hp; var sh = step.FlyingHands[0]; step.Input(new() { Type = "dodge", X = Hero(step).X - (sh.DirZ ?? 0) * 3, Z = Hero(step).Z + (sh.DirX ?? 0) * 3 }); Until(step, s => s.FlyingHands[0].Stage == "returns", 2);
        check(Hero(step).Hp == was, "bones: a step aside at the last moment and it flies past");
        // Behind a pillar: the hand breaks upon it.
        {
            var plain = Field(8, has: "sword"); WorldPlacement Pillar(double x, double z) => new() { Id = $"pillar{x:0}-{z:0}", AssetId = "a", SpaceId = "world-main", X = x, Z = z, Width = 2, Height = 6, Rotation = 0, Kind = "object", Overrides = new() { Physics = new() { Shape = "circle", Solid = true, Width = 1.6, Depth = 1.6, OffsetX = 0, OffsetZ = 0, Radius = .8 } } };
            var open = Handed(8); var h = Hero(open); var around = plain with { Placements = [.. plain.Placements, .. Enumerable.Range(0, 8).Select(k => Pillar(h.X + 1.9 * Math.Cos(k * Math.PI / 4), h.Z + 1.9 * Math.Sin(k * Math.PI / 4)))] };
            var covered = GameWorld.Restore(around, open.State(), 0); var broke = Until(covered, s => s.FlyingHands is [{ Stage: "lies", RestFor: GameWorld.HandStruck }], 12); check(broke && Hero(covered).Hp == h.Hp, "bones: a hand breaks on a pillar and the one behind it is safe");
        }
        var blade = Handed(8); var bh = blade.FlyingHands[0]; blade.Input(new() { Type = "moveTo", X = bh.X, Z = bh.Z }); Until(blade, s => Math.Abs(s.FlyingHands[0].X - s.Actors[0].X) + Math.Abs(s.FlyingHands[0].Z - s.Actors[0].Z) < 1.6, 6); var swatted = false;
        for (var n = 0; n < 40 && !swatted; n++) { bh = blade.FlyingHands[0]; blade.Input(new() { Type = "strike", X = bh.X, Z = bh.Z }); swatted = Until(blade, s => s.FlyingHands[0].Stage == "lies", .5); } check(swatted && blade.FlyingHands[0].RestFor == GameWorld.HandStruck, "bones: a blade knocks the hand out of the air for longer");

        // Healing.
        var ill = Field(has: ["robe", "staff"]); var h0 = new GameWorld(ill); check(h0.State().LearnedSkillIds.Count == 0 && h0.State().SkillSlots.All(s => s == ""), "healing: nobody knows it from birth");
        h0.Input(new() { Type = "cast", SkillId = "heal", X = 21, Z = 20 }); check(h0.State().Log.Last().Kind == "error", "healing: what is not learned cannot be cast");
        var st = h0.State(); var knows = GameWorld.Restore(ill, st with { EquippedArmorId = null, EquippedOffHandId = null, WornStacks = [], Bag = ["robe", "staff"], BagStacks = [], LearnedSkillIds = ["heal"], SkillSlots = ["heal", "", "", "", "", "", "", ""], Actors = [st.Actors[0] with { Hp = 400 }, .. st.Actors.Skip(1)] }, 0);
        check(knows.SkillSlots[0] == "heal" && SkillRules.Of(ill, knows.State()).Any(s => s.Id == "heal"), "healing: once learned it lies on a button"); var mana = knows.Mana;
        knows.Input(new() { Type = "cast", SkillId = "heal", X = 21, Z = 20 }); var early = Hero(knows).Hp; For(knows, .8); check(early == 400 && Math.Abs(Hero(knows).Hp - 700) < 1 && Math.Abs(mana - knows.Mana - 30) < 1, $"healing: 30% of the health for 30 mana ({Hero(knows).Hp:0}, {mana - knows.Mana:0.0})");
        check(Hero(knows).Cooldowns.Any(c => c.SkillId == "heal"), "healing: and then it rests");
        var robed = GameWorld.Restore(ill, knows.State() with { Actors = [Hero(knows) with { Hp = 100, Cooldowns = [], Action = "idle", CastSkillId = null, CastX = null, CastZ = null }, .. knows.State().Actors.Skip(1)] }, 0); robed.Input(new() { Type = "equip", ItemId = "robe" }); robed.Input(new() { Type = "equip", ItemId = "staff" }); var full = robed.MaxMana; mana = robed.Mana;
        robed.Input(new() { Type = "cast", SkillId = "heal", X = 21, Z = 20 }); For(robed, .8); check(Math.Abs(Hero(robed).Hp - 550) < 1 && Math.Abs(mana - robed.Mana - 24) < 1 && full == knows.MaxMana + 40, $"healing: the staff makes it stronger, the robe cheaper and the mana more ({Hero(robed).Hp:0}, {mana - robed.Mana:0.0}, {full - knows.MaxMana:0})");
        var poor = GameWorld.Restore(ill, knows.State() with { Mana = 5, Actors = [Hero(knows) with { Hp = 100, Cooldowns = [] }, .. knows.State().Actors.Skip(1)] }, 0); For(poor, 1); poor.Input(new() { Type = "cast", SkillId = "heal", X = 21, Z = 20 }); check(poor.State().Log.Last().Text.Contains("маны"), "healing: without mana there is none");
        For(poor, 20); check(poor.Mana > 5 + poor.MaxMana * .1, $"healing: in peace the mana comes back ({poor.Mana:0} of {poor.MaxMana:0})");
    }
}
