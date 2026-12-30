using System.Text.Json;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>The hero's horse: bought and named, ridden, fought from, called, with bags of its own; the paddock; the purse without a bottom.</summary>
static class HorseChecks
{
    private static readonly AttackProfile Fists = new() { Damage = 10, Range = 1.4, ArcDegrees = 100, WindupMs = 100, ActiveMs = 100, RecoveryMs = 100 };
    private static CharacterDefinition Man(string id, string role, double hp = 100, params string[] sells) => new() { Id = id, Name = id, Role = role, MaxHp = hp, Armor = 0, MoveSpeed = 3, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = Fists, ShopItemIds = [.. sells] };
    private static AssetRef Picture(string id) => new() { Id = id, MediaType = "image/png", Sha256 = new('a', 64), Uri = "asset://sha256/" + new string('a', 64) };
    private static ProjectDocument World(long gold = 5000)
    {
        WorldPlacement At(string id, string who, double x, double z) => new() { Id = id, AssetId = "house", SpaceId = "world-main", X = x, Z = z, Width = 1, Height = 1, Rotation = 0, Kind = "npc", Overrides = new() { Links = new() { DefinitionId = who } } };
        return new()
        {
            SchemaVersion = 1, Id = "project-horse", Name = "Конюшня", Revision = 1, Assets = [Picture("house")], Spaces = [new() { Id = "world-main", Width = 300, Depth = 300, ChunkSize = 64, ReferenceAssetId = null }], Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }],
            Items = [new() { Id = "ore", Name = "Руда", Kind = "material", Price = 1, MassGrams = 1000 }], Skills = [new() { Id = "jumpy", Name = "Прыжок", Shape = GameWorld.Leap, Damage = 10, Range = 5, Radius = 1.5, Speed = 1, WindupMs = 300, DelayMs = 0, CooldownMs = 1000 }],
            Characters = [Man("hero", "player") with { SkillIds = ["jumpy"] }, Man("groom", "neutral", 100, [.. Stables.Items.Select(i => i.Id)]), Man("dummy", "neutral", 100000)],
            Placements = [new() { Id = "spawn", AssetId = "house", SpaceId = "world-main", X = 100, Z = 100, Width = 1, Height = 1, Rotation = 0, Kind = "spawn" }, At("groom-1", "groom", 102, 100), At("dummy-1", "dummy", 100, 140)],
            Gameplay = new() { PlayerCharacterId = "hero", StartingGold = gold, StartingItemIds = ["ore", "ore", "ore"] }, TerrainStrokes = []
        };
    }
    private static void For(GameWorld w, double seconds) { for (var i = 0; i < seconds * 30; i++) w.Step(); }
    private static bool Until(GameWorld w, double seconds, Func<GameWorldState, bool> done) { for (var i = 0; i < seconds * 30; i++) { w.Step(); if (done(w.State())) return true; } return false; }
    private static void Do(GameWorld w, string type, string? item = null, string? name = null, long? many = null) { w.Input(new() { Type = type, ItemId = item, Name = name, Quantity = many }); w.Step(); }
    private static bool Told(GameWorld w, string words) => w.State().Log.Any(e => e.Text.Contains(words, StringComparison.OrdinalIgnoreCase));
    private static double Far(ActorState a, HorseState b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Z - b.Z, 2));
    private static GameWorld Talk(ProjectDocument p, string choice)
    {
        var w = new GameWorld(p, 3); w.Step(); w.Input(new() { Type = "interact", TargetId = w.State().Actors.First(a => a.CharacterId == "groom").Id }); Until(w, 5, s => s.ActiveDialogue is not null);
        var talk = w.State().ActiveDialogue; w.Input(new() { Type = "chooseDialogue", DialogueId = talk?.DialogueId, ChoiceId = choice }); w.Step(); return w;
    }
    private static GameWorld Owner(string breed = "horse_bay", long gold = 5000, string? name = null) { var w = Talk(World(gold), "horse"); Do(w, "buyHorse", breed, name); return w; }

    public static void Run(Action<bool, string> check)
    {
        var parts = new Action<Action<bool, string>>[] { Bought, Ridden, Fought, Called, Bags, Kept, Purse, Paddock }; var found = parts.Select(_ => new List<(bool, string)>()).ToArray();
        Parallel.For(0, parts.Length, i => { try { parts[i]((ok, name) => found[i].Add((ok, name))); } catch (Exception e) { found[i].Add((false, $"horse: part {i} broke: {e}")); } }); foreach (var (ok, name) in found.SelectMany(f => f)) check(ok, name);
    }
    static void Bought(Action<bool, string> check)
    {
        var w = new GameWorld(World(), 3); w.Step(); w.Input(new() { Type = "interact", TargetId = w.State().Actors.First(a => a.CharacterId == "groom").Id }); var asks = Until(w, 5, s => s.ActiveDialogue is not null); var talk = w.State().ActiveDialogue;
        check(asks && talk!.Choices.Select(c => c.Id).SequenceEqual(["horse", "gear", "bye"]) && talk.Text.Length > 10, "horse: the groom greets and asks what one came for");
        w = Talk(World(), "horse"); check(w.State().StableNpcId is not null && w.State().ShopNpcId is null, "horse: asked about horses, he shows them");
        Do(w, "buyHorse", "horse_black", "  Уголёк  "); var s = w.State(); check(s.Horse is { BreedId: "horse_black", Name: "Уголёк", Mounted: false } && s.Gold == 5000 - 450 && s.StableNpcId is null && s.Bag.Count == 3, $"horse: it is bought with a name, is not in the bag, costs what it says ({s.Gold})");
        w = Owner("horse_grey", name: "   "); check(w.State().Horse?.Name == "Туман", "horse: without a name it keeps its own"); Do(w, "nameHorse", name: "Очень длинное имя, которое не влезет никуда"); check(w.State().Horse!.Name.Length <= GameWorld.HorseNameMost, "horse: a new name can be given, not longer than fits");
        w = Owner(gold: 100); check(w.State().Horse is null && w.State().Gold == 100 && Told(w, "не хватает"), "horse: without the money there is no horse");
        w = Owner(); w.Input(new() { Type = "interact", TargetId = w.State().Actors.First(a => a.CharacterId == "groom").Id }); Until(w, 6, x => x.ActiveDialogue is not null); w.Input(new() { Type = "chooseDialogue", DialogueId = GameWorld.StableTalk, ChoiceId = "horse" }); w.Step(); var had = w.State().Gold; Do(w, "buyHorse", "horse_titan");
        check(w.State().Horse?.BreedId == "horse_titan" && w.State().Gold == had - 1600 + 150, "horse: a second one takes the place of the first, half its price is given back");
        w = Talk(World(), "horse"); w.Input(new() { Type = "moveTo", X = 60, Z = 100 }); check(Until(w, 10, x => x.StableNpcId is null), "horse: walking away closes the choice"); Do(w, "buyHorse", "horse_bay"); check(w.State().Horse is null, "horse: from afar nothing is bought");
        check(Stables.Breeds.All(b => File.Exists(Stables.FileOf(b.Look)) && File.Exists(Stables.FileOf(b.Look, "run")) && File.Exists(Stables.FileOf(b.Look, "walk"))) && Stables.Gear.All(g => g.Look is null || File.Exists(Stables.FileOf(g.Look))), "horse: every one for sale is drawn");
        check(Stables.LookOf("horse_bay", ["horse_bags_small", "horse_barding_heavy"]) == "horse_armor_heavy" && Stables.LookOf("horse_black", ["horse_bags_small", "horse_barding_heavy"]) == "horse_common_black_tack", "horse: armour shows on the bay one, others keep their coat");
        check(Stables.LookOf("horse_bay", ["horse_bags_large"]) == Stables.Bay && Stables.HasBags(["horse_shoes", "horse_bags_large"]) && !Stables.HasBags(["horse_shoes"]) && File.Exists(Stables.BagsFile), "horse: the bags are put on any horse");
    }
    static void Ridden(Action<bool, string> check)
    {
        var w = Owner(); Do(w, "mount"); check(Until(w, 5, s => s.Horse!.Mounted), "horse: one walks up and gets into the saddle");
        double Went(bool sprint) { var from = w.State().Actors[0]; w.Input(new() { Type = "moveTo", X = from.X, Z = from.Z + (sprint ? 90 : -30) }); w.Input(new() { Type = sprint ? "sprint" : "unsprint" }); For(w, 2); var to = w.State().Actors[0]; return Math.Abs(to.Z - from.Z) / 2; }
        var trot = Went(false); w.Input(new() { Type = "stop" }); var before = w.State().Stamina; var gallop = Went(true); var after = w.State();
        check(trot is > 5 and < 6.5, $"horse: at a trot {trot:0.0} m/s"); check(gallop is > 9.5 and < 11.5, $"horse: at the gallop {gallop:0.0} m/s"); check((after.Stamina ?? 1e9) >= (before ?? 1e9), "horse: the gallop does not tire the rider"); check(Far(after.Actors[0], after.Horse!) < .01 && after.Horse!.Moving == true, "horse: it is where its rider is");
        w.Input(new() { Type = "stop" }); Do(w, "dismount"); var s = w.State(); check(!s.Horse!.Mounted && Far(s.Actors[0], s.Horse) is > .3 and < 2, "horse: off it one stands beside it");
        Do(w, "mount"); Until(w, 3, x => x.Horse!.Mounted); w.Input(new() { Type = "dodge", X = 100, Z = 90 }); w.Step(); check(w.State().Horse!.Mounted && Told(w, "Верхом"), "horse: no jumping aside from the saddle");
        var none = new GameWorld(World(), 3); none.Step(); Do(none, "mount"); Do(none, "callHorse"); check(none.State().Horse is null && Told(none, "нет коня"), "horse: without one there is nothing to mount or to call");
    }
    static void Fought(Action<bool, string> check)
    {
        double Blow(bool rides, bool gallops, params string[] gear)
        {
            var p = World(); var w = Owner(); var s = w.State(); s = s with { CombatMode = true, Horse = s.Horse! with { Mounted = rides, Gear = [.. gear], X = 100, Z = gallops ? 118 : 138.9 }, Actors = [.. s.Actors.Select((a, i) => i == 0 ? a with { X = rides ? 100 : 101, Z = gallops ? 118 : 138.9 } : a)] };
            w = GameWorld.Restore(p, s, 3); var id = s.Actors.First(a => a.CharacterId == "dummy").Id; if (gallops) { w.Input(new() { Type = "sprint", Held = true }); }
            w.Input(new() { Type = "attack", TargetId = id }); Until(w, 6, x => x.Actors.First(a => a.Id == id).Hp < 100000); return 100000 - w.State().Actors.First(a => a.Id == id).Hp;
        }
        double foot = Blow(false, false), saddle = Blow(true, false), charge = Blow(true, true), war = Blow(true, true, "horse_war_saddle"); check(saddle > 0 && Math.Abs(saddle - foot) < foot * .35, $"horse: one can fight from the saddle ({saddle:0.0}, on foot {foot:0.0})");
        check(charge > saddle * 1.2, $"horse: a blow at the gallop is stronger ({charge:0.0} against {saddle:0.0})"); check(war > charge * 1.05, $"horse: stronger still from a war saddle ({war:0.0})");
        var r = Owner(); Do(r, "mount"); Until(r, 5, s => s.Horse!.Mounted); r.Input(new() { Type = "cast", SkillId = "jumpy", X = 103, Z = 103, Held = true }); r.Step(); check(Told(r, "слезьте") && r.State().Actors[0].Action == "idle", "horse: a leap needs one's own feet");
        r.Input(new() { Type = "toggleCombat" }); r.Input(new() { Type = "guard", X = 110, Z = 100 }); r.Step(); check(r.State().Horse!.Mounted && r.State().Actors[0].Action == "guard", "horse: one can guard from the saddle");
    }
    static void Called(Action<bool, string> check)
    {
        var p = World(); var w = Owner(); var s = w.State(); GameWorld Away(double x, double z) => GameWorld.Restore(p, s with { Actors = [.. s.Actors.Select((a, i) => i == 0 ? a with { X = x, Z = z } : a)] }, 3);
        var near = Away(115, 100); Do(near, "callHorse"); check(near.State().Horse!.Called == true && Until(near, 6, x => Far(x.Actors[0], x.Horse!) < 2.6 && x.Horse!.Called is null), "horse: called, it comes");
        var far = Away(260, 260); Do(far, "callHorse"); var start = Far(far.State().Actors[0], far.State().Horse!); check(start is > 8 and < 30 && Until(far, 8, x => Far(x.Actors[0], x.Horse!) < 2.6), $"horse: from the other end of the land it comes from beyond the screen ({start:0} m)");
        Do(far, "mount"); check(Until(far, 4, x => x.Horse!.Mounted), "horse: and then one rides on");
        var lost = Away(260, 260); Do(lost, "mount"); check(lost.State().Horse!.Called == true, "horse: to mount one that is far is to call it");
    }
    static void Bags(Action<bool, string> check)
    {
        var w = Owner(); Do(w, "packHorse", "ore"); check(w.State().Horse!.Stacks.Count == 0 && Told(w, "нет сумок"), "horse: no bags, nowhere to put things");
        w = Talk(World(), "gear"); check(w.State().ShopNpcId is not null, "horse: asked for gear, the groom sells it"); Do(w, "buyItem", "horse_bags_small"); check(w.State().Gold == 5000 && Told(w, "Сначала нужна лошадь"), "horse: bags are not sold without a horse");
        w = Owner(); w.Input(new() { Type = "interact", TargetId = w.State().Actors.First(a => a.CharacterId == "groom").Id }); Until(w, 6, x => x.ActiveDialogue is not null); w.Input(new() { Type = "chooseDialogue", DialogueId = GameWorld.StableTalk, ChoiceId = "gear" }); w.Step(); var gold = w.State().Gold;
        Do(w, "buyItem", "horse_bags_small"); Do(w, "buyItem", "horse_shoes"); var s = w.State(); check(s.Horse!.Gear.SequenceEqual(["horse_bags_small", "horse_shoes"]) && s.Gold == gold - 140 && !s.Bag.Contains("horse_shoes"), "horse: bags and shoes are bought apart and put on the horse at once");
        Do(w, "buyItem", "horse_shoes"); check(w.State().Gold == gold - 140, "horse: the same is not sold twice"); Do(w, "buyItem", "horse_bags_large"); check(w.State().Horse!.Gear.SequenceEqual(["horse_shoes", "horse_bags_large"]), "horse: larger bags take the place of the small ones");
        Do(w, "packHorse", "ore", many: 2); s = w.State(); check(s.Horse!.Stacks.Sum(x => x.Quantity) == 2 && s.Bag.Count(b => b == "ore") == 1, "horse: things go into its bags"); Do(w, "unpackHorse", "ore", many: 2); check(w.State().Horse!.Stacks.Count == 0 && w.State().Bag.Count(b => b == "ore") == 3, "horse: and back");
        Do(w, "closeShop"); Do(w, "packHorse", "ore"); w.Input(new() { Type = "moveTo", X = 80, Z = 100 }); For(w, 5); Do(w, "unpackHorse", "ore"); check(w.State().Horse!.Stacks.Count == 1 && Told(w, "слишком далеко"), "horse: from afar the bags cannot be reached");
        Do(w, "mount"); Until(w, 12, x => x.Horse!.Mounted); Do(w, "unpackHorse", "ore"); check(w.State().Horse!.Stacks.Count == 0, "horse: from the saddle they can");
    }
    static void Kept(Action<bool, string> check)
    {
        var p = World(); var w = Owner(name: "Буран"); Do(w, "mount"); Until(w, 5, s => s.Horse!.Mounted); var s = w.State(); s = s with { Horse = s.Horse! with { Gear = ["horse_bags_small"], Stacks = [.. s.BagStacks] } }; var saved = JsonSerializer.Serialize(GameWorld.Restore(p, s, 3).State().Horse); var again = JsonSerializer.Serialize(s.Horse);
        check(saved == again, "horse: it is kept with the game: its name, gear and bags"); var back = GameWorld.Restore(p, s, 3); For(back, .2); check(back.State().Horse!.Mounted, "horse: one goes on riding after loading");
        var dead = GameWorld.Restore(p, s with { Actors = [.. s.Actors.Select((a, i) => i == 0 ? a with { X = 200, Z = 200 } : a)] }, 3); For(dead, .2); check(!dead.State().Horse!.Mounted && dead.State().Horse!.X < 120, "horse: carried off elsewhere the hero leaves it behind");
    }
    static void Purse(Action<bool, string> check)
    {
        var w = Owner(gold: 1000); var own = w.State().Gold; w.Input(new() { Type = "cheat", TargetId = GameWorld.CheatGold }); w.Step(); check(w.State().Gold == GameWorld.EndlessGold && w.State().Cheats?.Gold == true, "cheats: gold without end");
        w.Input(new() { Type = "interact", TargetId = w.State().Actors.First(a => a.CharacterId == "groom").Id }); Until(w, 6, x => x.ActiveDialogue is not null); w.Input(new() { Type = "chooseDialogue", DialogueId = GameWorld.StableTalk, ChoiceId = "gear" }); w.Step(); Do(w, "buyItem", "horse_barding_heavy");
        check(w.State().Horse!.Gear.Count == 1 && w.State().Gold == GameWorld.EndlessGold, "cheats: it does not grow less"); var kept = GameWorld.Restore(World(), w.State(), 3); check(kept.State().Gold == GameWorld.EndlessGold, "cheats: endless gold is kept in the save");
        kept.Input(new() { Type = "cheat", TargetId = GameWorld.CheatGold }); kept.Step(); check(kept.State().Gold == own && kept.State().Cheats is null, $"cheats: switched off, the hero's own purse is back ({kept.State().Gold} of {own})");
    }
    static void Paddock(Action<bool, string> check)
    {
        var p = World(); var looks = Beasts.Stable.Take(2).Append(Beasts.Stable[4]).Append(Beasts.Stable[5]).ToList(); foreach (var (look, _) in looks) p = p with { Characters = [.. p.Characters, ContentAuthoring.NewBeast(p, look) with { Id = look["beast:".Length..] }] };
        p = p with { Prefabs = [new() { Id = "prefab-lib-" + GameWorld.HayPicture, Name = "Сено", Kind = "object", Components = new() { Graphics = new() { AssetId = "house", DefaultClip = "", Autoplay = false } } }],
            Placements = [.. p.Placements, new() { Id = "hay", AssetId = "house", PrefabId = "prefab-lib-" + GameWorld.HayPicture, SpaceId = "world-main", X = 112, Z = 105, Width = 2.3, Height = 1, Rotation = 0, Kind = "object" },
                .. looks.Select((l, i) => new WorldPlacement { Id = "tame-" + i, AssetId = "house", SpaceId = "world-main", X = 109 + i * 2, Z = 107, Width = 1, Height = 1, Rotation = 0, Kind = "npc", Overrides = new() { Links = new() { DefinitionId = l.MotionSet["beast:".Length..] } } })] };
        var w = new GameWorld(p, 3); var ate = new HashSet<string>(); var away = 0.0; for (var i = 0; i < 150 * 30; i++) { w.Step(); if (i % 15 != 0) continue; foreach (var a in w.State().Actors) if (looks.Any(l => l.MotionSet.EndsWith(a.CharacterId, StringComparison.Ordinal))) { away = Math.Max(away, Math.Abs(a.X - 112) + Math.Abs(a.Z - 105)); if (a.Mood == "eat" && Math.Abs(Math.Abs(a.X - 112) - 1.75) < .7 && Math.Abs(a.Z - 105.5) < 1.2) ate.Add(a.CharacterId); } }
        check(ate.Count == looks.Count, $"horse: all in the paddock come to the hay and eat ({string.Join(", ", ate)})"); check(away < 16, $"horse: and stay at home ({away:0.0} m)");
        check(Beasts.Stable.Concat(Beasts.Desert).All(b => Beasts.BeastOf(b.MotionSet) is { } beast && new[] { "idle", "walk", "run", "death" }.All(a => File.Exists(Path.Combine(AppContext.BaseDirectory, "asset-packs", Beasts.PackOf(beast), $"{beast}_{a}-right.png")))), "beasts: those of the paddock and of the sands have their pictures");
    }
}
