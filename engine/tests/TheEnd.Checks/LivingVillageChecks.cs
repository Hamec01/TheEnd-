using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>Villagers with their own nature, trades and talk; the hunting task that makes wolves hungry; the cheats; an arrow that does not carry a hare away.</summary>
static class LivingVillageChecks
{
    private const long Hour = 900;
    private static readonly AttackProfile Fists = new() { Damage = 1, Range = 1.2, ArcDegrees = 100, WindupMs = 100, ActiveMs = 100, RecoveryMs = 100 };
    private static CharacterDefinition Man(string id, string role, string? social = null) => new() { Id = id, Name = id, Role = role, MaxHp = 100, Armor = 0, MoveSpeed = 3, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = Fists, SocialRole = social };
    private static HabitatDefinition Land(string id, double x, double z, double radius, params (string Who, long Count)[] who) => new()
    {
        Id = id, Name = id, Range = HabitatArea.Paint([], x, z, radius, false, 200, 200), Den = HabitatArea.Paint([], x, z, 4, false, 200, 200), Members = [.. who.Select(w => new HabitatMember { CharacterId = w.Who, Count = w.Count })]
    };
    private static ProjectDocument World(params HabitatDefinition[] lands)
    {
        var p = new ProjectDocument
        {
            SchemaVersion = 1, Id = "project-living", Name = "Деревня", Revision = 1, Assets = [], Spaces = [new() { Id = "world-main", Width = 200, Depth = 200, ChunkSize = 64, ReferenceAssetId = null }], Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }], Skills = [],
            Items = [new() { Id = "bow", Name = "Лук", Kind = "weapon", Price = 1, Slot = "mainHand", TwoHanded = true, Attacks = [new() { Id = "shot", Type = "shot", Damage = 40, WindupMs = 100, ActiveMs = 1, RecoveryMs = 100, Reach = 14, Speed = 25 }] }],
            Placements = [new() { Id = "spawn", AssetId = "a", SpaceId = "world-main", X = 100, Z = 100, Width = 1, Height = 1, Rotation = 0, Kind = "spawn" }],
            Characters = [Man("hero", "player"), Man("man", "neutral", GameWorld.VillagerRole), Man("woman", "neutral", GameWorld.VillageWomanRole)], Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = ["bow"] }
        };
        return p with { Characters = [.. p.Characters, ContentAuthoring.NewWolf(p, "beast:wolf_grey") with { Id = "wolf" }, ContentAuthoring.NewHare(p) with { Id = "hare", MaxHp = 500 }], Habitats = [.. lands] };
    }
    private static void Steps(GameWorld w, long ticks, Action<GameWorldState>? see = null, int every = 15) { for (var i = 0; i < ticks; i++) { w.Step(); if (see is not null && i % every == 0) see(w.State()); } }

    public static void Run(Action<bool, string> check)
    {
        var parts = new Action<Action<bool, string>>[] { Lives, Remembers, Library, Arrow, Cheats, Task }; var found = parts.Select(_ => new List<(bool, string)>()).ToArray();
        Parallel.For(0, parts.Length, i => parts[i]((ok, name) => found[i].Add((ok, name)))); foreach (var (ok, name) in found.SelectMany(f => f)) check(ok, name);
    }

    static void Library(Action<bool, string> check)
    {
        var trades = Trades.All.Select(t => t.Id).ToList();
        check(trades.Distinct().Count() == trades.Count && trades.Count >= 8 && Talks.Two.Count >= 60 && Talks.Two.Concat(Talks.One).All(t => t.Lines.Count >= 1 && t.Lines.All(l => l.Length is > 0 and < 160)) && Talks.Men.Distinct().Count() == Talks.Men.Count && Talks.Women.Distinct().Count() == Talks.Women.Count, "village: the library of talk holds enough and nothing twice");
    }

    static void Lives(Action<bool, string> check)
    {
        var p = World(Land("village", 100, 100, 25, ("man", 4), ("woman", 4))); List<NpcSocialState> People(GameWorld w) => [.. w.State().NpcSocialStates.Where(n => n.CurrentGoal == GameWorld.VillageLife)];
        var w = new GameWorld(p, 3); w.Step(); w.Step(); var people = People(w); string Told(IEnumerable<NpcSocialState> all) => string.Join("|", all.Select(n => $"{n.Name}/{n.CurrentRole}/{n.Personality.Kindness}/{n.Personality.Whim}"));
        var again = new GameWorld(p, 3); again.Step(); again.Step(); var other = new GameWorld(p, 4); other.Step(); other.Step();
        check(people.Count == 8 && people.Select(n => n.Name).Distinct().Count() == 8 && people.All(n => Trades.All.Any(t => t.Id == n.CurrentRole)) && people.Select(n => n.CurrentRole).Distinct().Count() >= 2, $"village: eight people, eight names, and on bare land a garden and herbs give them work ({Told(people)})");
        check(Told(people) == Told(People(again)) && Told(people) != Told(People(other)), "village: the same world gives the same people, another world others");
        var said = new List<GameEvent>(); var seen = 0L; var works = 0; var asleep = 0; var together = 0;
        Steps(w, 24 * Hour, s =>
        {
            foreach (var e in s.Log.Where(e => e.Kind == "say" && e.Tick > seen)) said.Add(e); seen = w.Tick; if (w.Tick % (Hour / 2) >= 15) return; var now = s.NpcSocialStates.Where(n => n.CurrentGoal == GameWorld.VillageLife).ToList();
            var hour = w.WorldHour; if (hour is 10 or 11 or 15) works = Math.Max(works, now.Count(n => n.CurrentActivity == "work")); if (hour is 0 or 1 or 2) asleep = Math.Max(asleep, now.Count(n => n.CurrentActivity == "sleep")); if (hour is 19 or 20) together = Math.Max(together, now.Count(n => n.CurrentActivity == "socialize"));
        });
        check(works >= 4 && asleep == 8 && together >= 3, $"village: by day they work ({works}), in the evening they gather ({together}), at night they sleep ({asleep})");
        check(said.Count > 20 && said.Select(e => e.SourceId).Distinct().Count() >= 4 && said.All(e => !e.Text.Contains('{') && e.Text.Length > 1) && said.Select(e => e.Text).Distinct().Count() > said.Count / 3, $"village: people talk among themselves, no gaps left in the words ({said.Count})");
        check(w.State().Relationships.Count > 0, "village: living side by side they come to like or dislike each other");
    }

    static void Remembers(Action<bool, string> check)
    {
        var p = World(Land("village", 100, 100, 20, ("man", 3), ("woman", 2))); var w = new GameWorld(p, 7); Steps(w, 3 * Hour); var kept = GameWorld.Restore(p, w.State(), w.Tick, 7);
        string Who(GameWorld x) => string.Join("|", x.State().NpcSocialStates.Select(n => $"{n.NpcId}/{n.Name}/{n.CurrentRole}")); var before = Who(w); Steps(w, 60); Steps(kept, 60); check(before.Length > 0 && Who(kept) == before && Who(w) == before, "village: after loading the game they are the same people with the same trades");
    }

    static void Arrow(Action<bool, string> check)
    {
        double Push(double mass)
        {
            var p = World(Land("wood", 106, 100, 3, ("hare", 1))); p = p with { Characters = [.. p.Characters.Select(c => c.Id == "hare" ? c with { Mass = mass } : c)] }; var w = new GameWorld(p, 2); w.Input(new() { Type = "equip", ItemId = "bow" }); var most = 0.0; var hurt = false;
            for (var i = 0; i < 600; i++) { var hare = w.State().Actors.First(a => a.CharacterId == "hare"); hurt |= hare.Hp < 500; most = Math.Max(most, Math.Sqrt(Math.Pow(hare.PushX ?? 0, 2) + Math.Pow(hare.PushZ ?? 0, 2))); if (hurt && i > 300) break; if (i % 10 == 0 && !hurt) w.Input(new() { Type = "attack", TargetId = hare.Id }); w.Step(); }
            return hurt ? most : -1;
        }
        double small = Push(4), man = Push(80); check(small is >= 0 and < 1.3 && man > 0, $"arrow: a hare is nudged, not thrown ({small:0.0} m/s; a man {man:0.0} m/s)");
    }

    static void Cheats(Action<bool, string> check)
    {
        var p = World(); var w = new GameWorld(p, 1); w.Step(); double hp = w.State().Actors[0].MaxHp, stamina = w.MaxStamina; void Turn(string what) { w.Input(new() { Type = "cheat", TargetId = what }); w.Step(); }
        void Run(int n) { for (var i = 0; i < n; i++) { if (i % 30 == 0) w.Input(new() { Type = "moveTo", X = i % 60 == 0 ? 130 : 70, Z = 100, Forced = true }); w.Step(); } }
        Turn(GameWorld.CheatStamina); Run(300); var tireless = w.Stamina >= w.MaxStamina && w.State().Cheats is { Stamina: true, Stats: false }; Turn(GameWorld.CheatStats); var s = w.State(); var strong = s.Actors[0].MaxHp > hp * 2 && w.MaxStamina > stamina && s.Actors[0].Hp == s.Actors[0].MaxHp && s.Cheats is { Stats: true };
        var kept = GameWorld.Restore(p, s, w.Tick, 1); kept.Step(); var same = kept.State().Cheats == s.Cheats && kept.State().Actors[0].MaxHp == s.Actors[0].MaxHp; kept.Input(new() { Type = "cheat", TargetId = GameWorld.CheatStats }); kept.Input(new() { Type = "cheat", TargetId = GameWorld.CheatStamina }); kept.Step(); var back = kept.State();
        check(tireless && strong && same && back.Cheats is null && back.SpentPoints is null && back.Actors[0].MaxHp == hp && back.Actors[0].Hp <= hp && kept.MaxStamina == stamina, "cheats: endless stats and stamina, kept in a save; switched off, the hero's own come back");
    }

    static void Task(Action<bool, string> check)
    {
        var p = World(Land("wood", 106, 100, 3, ("hare", 3)), Land("den", 30, 30, 15, ("wolf", 2)));
        p = p with
        {
            Characters = [.. p.Characters.Select(c => c.Id == "hare" ? c with { MaxHp = 5 } : c)],
            Quests = [new() { Id = "hunt", Name = "Охота", GiverCharacterId = "", OfferText = "a", ProgressText = "b", CompleteText = "c", RewardGold = 0, RewardXp = 0, StartMode = "auto_start", Steps = [new() { Id = "kill", Title = "Зайцы", IsTerminal = true, TerminalStatus = "completed", Objectives = [new() { Id = "hares", Type = "kill", TargetId = GameWorld.KindTarget + "hare", Count = 2, Text = "Убить зайцев" }], OnCompleteEffects = [new() { Type = "make_hungry", TargetId = "wolf" }] }] }]
        };
        var w = new GameWorld(p, 2); w.Input(new() { Type = "equip", ItemId = "bow" }); w.Step(); double Hunger() => w.State().Actors.Where(a => a.CharacterId == "wolf").Min(a => a.Hunger ?? 0); var before = Hunger(); long? half = null;
        for (var i = 0; i < 9000 && w.State().Quests.FirstOrDefault(q => q.QuestId == "hunt")?.Status != "completed"; i++) { half ??= w.State().Quests.FirstOrDefault(q => q.QuestId == "hunt")?.Counts.FirstOrDefault(c => c.Count == 1)?.Count; if (i % 10 == 0 && w.State().Actors.FirstOrDefault(a => a.CharacterId == "hare" && a.Action != "dead") is { } hare) w.Input(new() { Type = "attack", TargetId = hare.Id }); w.Step(); }
        var done = w.State().Quests.FirstOrDefault(q => q.QuestId == "hunt")?.Status; Steps(w, 90); check(half == 1 && done == "completed" && before < 60 && Hunger() >= GameWorld.MadeHungry - 1, $"task: any two hares count, and the wolves grow hungry after it ({before:0} -> {Hunger():0}, {done})");
    }
}
