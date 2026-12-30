using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;

/// <summary>Fights arranged by a master of the arena, mixed companies, and enemies with armour, shields and skills of their own.</summary>
static class ArenaChecks
{
    public static void Run(Action<bool, string> check)
    {
        var fist = new AttackProfile { Damage = 10, Range = 1.2, ArcDegrees = 100, WindupMs = 200, ActiveMs = 100, RecoveryMs = 200 };
        CharacterDefinition Someone(string id, string role) => new() { Id = id, Name = id, Role = role, MaxHp = 60, Armor = 0, MoveSpeed = 4, AggroRadius = role == "hostile" ? 8 : 0, RewardGold = 0, RewardXp = 0, Level = 1, Attack = fist };
        AttackDefinition blow = new() { Id = "s", Name = "s", Type = "slash", Damage = 10, WindupMs = 150, ActiveMs = 128, RecoveryMs = 210, Reach = 1.9, ArcFrom = -60, ArcTo = 60, MaxTargets = 3 };
        AttackDefinition shot = new() { Id = "b", Name = "b", Type = "shot", Damage = 8, WindupMs = 450, ActiveMs = 1, RecoveryMs = 400, Reach = 9, Speed = 18 };
        ItemDefinition Thing(string id, string kind, string slot, double? armor = null, params AttackDefinition[] attacks) => new() { Id = id, Name = id, Kind = kind, Description = "", Price = 0, Slot = slot, Armor = armor, Artifact = true, Attacks = [.. attacks] };
        SkillDefinition bash = new() { Id = "bash", Name = "Удар щитом", Shape = "bash", Damage = 14, Range = 1.6, Radius = 1, ArcDegrees = 110, Speed = 1, WindupMs = 250, DelayMs = 0, CooldownMs = 3000, Push = 400 };
        SkillDefinition whirl = new() { Id = "whirl", Name = "Круговой удар", Shape = "spin", Damage = 0, Range = 2, Radius = 2, Speed = 1, WindupMs = 80, DelayMs = 0, CooldownMs = 4000, HeldMs = 700 };
        SkillDefinition lunge = new() { Id = "lunge", Name = "Выпад", Shape = "lunge", Damage = 0, Range = 3, Radius = 1, Speed = 16, WindupMs = 80, DelayMs = 0, CooldownMs = 4000, HeldMs = 500 };
        SkillDefinition leap = new() { Id = "leap", Name = "Прыжок веры", Shape = "leap", Damage = 10, Range = 4, Radius = 1.6, Speed = 1, WindupMs = 800, DelayMs = 450, CooldownMs = 8000, StunMs = 500 };
        SkillDefinition third = new() { Id = "third", Name = "Третья стрела", Shape = "passive", Damage = 0, Range = .5, Radius = .1, Speed = 1, WindupMs = 0, DelayMs = 0, CooldownMs = 0, EveryShot = 3, ShotFactor = 1.5 };
        ArenaDefinition Fight(string id, string? group, params (string Who, int Count, bool Together)[] lots) => new() { Id = id, Name = id, Group = group, MasterId = "master", Radius = 9, RewardGold = 10, RewardXp = 5, Waves = [.. lots.Select(l => new ArenaWave { CharacterId = l.Who, Count = l.Count, Together = l.Together ? true : null })] };
        ProjectDocument World(double heroHp = 5000, Func<ProjectDocument, ProjectDocument>? more = null)
        {
            WorldPlacement Put(string id, string kind, double x, double z, string? what) => new() { Id = id, AssetId = "a", SpaceId = "world-main", X = x, Z = z, Width = 1, Height = 1, Rotation = 0, Kind = kind, Overrides = what is null ? null : new() { Links = new() { DefinitionId = what } } };
            var made = new ProjectDocument
            {
                SchemaVersion = 1, Id = "project-arena", Name = "Арена", Revision = 1, Assets = [],
                Spaces = [new() { Id = "world-main", Width = 100, Depth = 100, ChunkSize = 64, ReferenceAssetId = null }], Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }],
                Items = [Thing("sword", "weapon", "mainHand", null, blow), Thing("bow", "weapon", "mainHand", null, shot), Thing("shield", "armor", "offHand", 6), Thing("mail", "armor", "body", 12), Thing("helm", "armor", "head", 4)],
                Placements = [Put("spawn", "spawn", 20, 20, null), Put("master-1", "npc", 22, 20, "master"), Put("ring", "object", 40, 20, "solo")],
                Characters = [Someone("hero", "player") with { MaxHp = heroHp }, Someone("master", "neutral"), Someone("bare", "hostile"), Someone("clad", "hostile") with { WeaponItemId = "sword", WornItemIds = ["shield", "mail", "helm"], SkillIds = ["bash"] },
                    Someone("noshield", "hostile") with { WeaponItemId = "sword", SkillIds = ["bash"] }, Someone("spinner", "hostile") with { WeaponItemId = "sword", SkillIds = ["whirl"] }, Someone("lancer", "hostile") with { WeaponItemId = "sword", SkillIds = ["lunge"] },
                    Someone("jumper", "hostile") with { WeaponItemId = "sword", SkillIds = ["leap"] }, Someone("archer", "hostile") with { WeaponItemId = "bow", SkillIds = ["third"] }],
                Skills = [bash, whirl, lunge, leap, third],
                Arenas = [Fight("solo", "Один на один", ("bare", 1, false)), Fight("clad1", "Один на один", ("clad", 1, false)), Fight("pair", "Один против двоих", ("clad", 1, false), ("archer", 1, true)), Fight("waves", null, ("bare", 1, false), ("clad", 1, false), ("archer", 1, true))],
                Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = ["sword"] }
            };
            return more?.Invoke(made) ?? made;
        }
        static void For(GameWorld w, double seconds) { for (var n = 0; n < seconds / GameWorld.PartSeconds; n++) w.StepPart(); }
        static List<ActorState> Foes(GameWorld w) => [.. w.State().Actors.Where(a => a.ArenaRunId is not null && a.Id != GameWorld.PlayerId)];
        static void Choose(GameWorld w, string id) => w.Input(new() { Type = "chooseDialogue", DialogueId = w.State().ActiveDialogue?.DialogueId, ChoiceId = id });
        GameWorld Begin(string fight, double hp = 5000, Func<ProjectDocument, ProjectDocument>? more = null) { var w = new GameWorld(World(hp, more), 1); w.Input(new() { Type = "interact", TargetId = "master-1" }); For(w, 2); if (more is null) Choose(w, fight == "waves" ? "fight_waves" : fight == "pair" ? "group_1" : "group_0"); else Choose(w, "group_0"); if (fight != "waves") Choose(w, "fight_" + fight); return w; }

        // ---- The master
        var w = new GameWorld(World(), 1); w.Input(new() { Type = "interact", TargetId = "master-1" }); For(w, 2); var asked = w.State().ActiveDialogue;
        check(asked is { DialogueId: GameWorld.ArenaTalk } && asked.Choices.Select(c => c.Id).SequenceEqual(["group_0", "group_1", "fight_waves", "no"]), "arena master: offers the kinds of fight and those outside any kind");
        Choose(w, "group_0"); check(w.State().ActiveDialogue!.Choices.Select(c => c.Id).SequenceEqual(["fight_solo", "fight_clad1", "back", "no"]), "arena master: a kind opens its own fights");
        Choose(w, "back"); check(w.State().ActiveDialogue!.Choices.Count == 4, "arena master: one can go back to the other kinds"); Choose(w, "no"); check(w.State().ActiveDialogue is null && w.State().Arena is null, "arena master: not now, and nothing begins");
        w.Input(new() { Type = "interact", TargetId = "ring" }); For(w, 8); check(w.State().Arena is null && w.State().Log.Any(e => e.Text.Contains("Поговорите")), "arena with a master: the ring itself sends one to the master");
        w = Begin("pair"); var pair = Foes(w); check(pair.Count == 2 && pair.Select(a => a.CharacterId).Order().SequenceEqual(["archer", "clad"]) && w.State().Arena is { } run && run.CenterX == 40, "arena: a mixed company comes in together, into the ring of the same master");
        check(w.State().Actors[0] is var h && Math.Abs(h.X - 40) < 9, "arena: the hero is led into the ring");

        w = new GameWorld(World(5000, p => p with { Characters = [.. p.Characters.Select(c => c.Id == "master" ? c with { SocialRole = "guard" } : c)] }), 1); For(w, 90); check(w.State().Actors.Single(a => a.Id == "master-1") is { X: 22, Z: 20 }, "arena master: a guard who holds fights stays by the arena");

        // Lots one after another, a mixed one last.
        w = Begin("waves"); check(Foes(w).Count == 1, "arena in waves: the first lot is alone");
        void Kill(GameWorld at, double most) { for (var t = 0.0; t < most && at.State().Arena is not null; t += .2) { if (Foes(at).Find(a => a.Action != "dead") is { } foe && at.State().Actors[0].Order == "none") at.Input(new() { Type = "attack", TargetId = foe.Id }); For(at, .2); } }
        Kill(w, 120); check(!w.CombatMode, "arena: with the win the weapon is put away"); check(w.State().Arena is null && w.State().Gold == 10 && Foes(w).Count == 3 && w.State().Log.Any(e => e.Text.Contains("Волна 2/2")), "arena in waves: the second lot is of two, and the win pays once");

        // Beaten: stopped by the master, back beside them, nothing lost.
        w = Begin("clad1", 30); var before = w.State().Actors[0]; for (var t = 0; t < 60 && w.State().Arena is not null; t++) For(w, 1); var after = w.State().Actors[0];
        check(!w.CombatMode, "arena: so it is with a defeat"); check(w.State().Arena is null && after.Hp == after.MaxHp && Math.Abs(after.X - 20) < 3 && w.State().Gold == 0 && Foes(w).All(a => a.Action == "dead") && w.State().Log.Any(e => e.Text.Contains("Стой")), "arena: a beaten hero stands beside the master again, whole, and gets nothing");
        For(w, 1); w.Input(new() { Type = "interact", TargetId = "master-1" }); For(w, 2); check(w.State().ActiveDialogue is not null, "arena: one can ask for another fight at once");
        w = Begin("pair"); For(w, 3); var again = GameWorld.Restore(World(), w.State(), 0); For(again, 1); check(again.State().Arena is not null && Foes(again).Count == 2, "arena: a game saved in the middle of a fight goes on with it");

        // ---- What enemies have on
        double Hurt(string who)
        {
            var at = Begin("one", 5000, p => p with { Characters = [.. p.Characters.Select(c => c.Id == who ? c with { MaxHp = 5000, MoveSpeed = .1, Attack = fist with { Damage = 0 }, WeaponItemId = null, SkillIds = [] } : c)], Arenas = [Fight("one", "g", (who, 1, false))], Placements = [.. p.Placements.Select(q => q.Id == "ring" ? q with { Overrides = new() { Links = new() { DefinitionId = "one" } } } : q)] });
            for (var t = 0; t < 60; t++) { if (at.State().Actors[0].Order == "none") at.Input(new() { Type = "attack", TargetId = Foes(at)[0].Id }); For(at, .2); if (at.State().Log.FirstOrDefault(e => e.Kind == "hit" && e.SourceId == GameWorld.PlayerId) is { } hit) return hit.Amount ?? 0; }
            return -1;
        }
        double bareHit = Hurt("bare"), cladHit = Hurt("clad"); check(bareHit > 0 && cladHit > 0 && cladHit < bareHit * .85, $"enemy: armour, helmet and shield take their part of a blow: {bareHit:0.#} bare, {cladHit:0.#} clad");
        HashSet<string> Uses(string who, double seconds)
        {
            var at = Begin("one", 100000, p => p with { Arenas = [Fight("one", "g", (who, 1, false))], Placements = [.. p.Placements.Select(q => q.Id == "ring" ? q with { Overrides = new() { Links = new() { DefinitionId = "one" } } } : q)] });
            var seen = new HashSet<string>(); for (var t = 0.0; t < seconds; t += .1) { For(at, .1); if (Foes(at)[0].CastSkillId is { } id) seen.Add(id); foreach (var e in at.State().Log) if (e.Kind == "hit" && e.TargetId == GameWorld.PlayerId) seen.Add(e.Text); } return seen;
        }
        check(Uses("clad", 25).Contains("bash"), "enemy with a shield: strikes with it"); check(!Uses("noshield", 25).Contains("bash"), "enemy without a shield: does not try to");
        foreach (var (who, skill) in new[] { ("spinner", "whirl"), ("lancer", "lunge"), ("jumper", "leap") }) check(Uses(who, 25).Contains(skill), $"enemy: uses its {skill}");
        check(Uses("archer", 40).Any(t => t.Contains("Третья стрела")), "enemy archer: one arrow of so many is strong");

        // ---- What the author is told
        check(GameplayRules.Diagnose(World()).Errors.All(e => !e.Path.StartsWith("arenas") && !e.Path.Contains("worn")), "arena: a right one has no remarks");
        check(GameplayRules.Diagnose(World(100, p => p with { Arenas = [.. p.Arenas.Select(a => a with { MasterId = "nobody" })] })).Errors.Any(e => e.Path.EndsWith("masterId")), "arena: an unknown master is told of");
        check(GameplayRules.Diagnose(World(100, p => p with { Characters = [.. p.Characters.Select(c => c.Id == "clad" ? c with { WornItemIds = ["nothing"] } : c)] })).Errors.Any(e => e.Path.EndsWith("wornItemIds")), "enemy: an unknown thing on it is told of");
    }
}
