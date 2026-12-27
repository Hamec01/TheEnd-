using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>Wolves: at peace at their lair until one is struck, then all together.</summary>
static class BeastChecks
{
    public static void Run(Action<bool, string> check)
    {
        const double Tick = GameWorld.PartSeconds;
        var fists = new AttackProfile { Damage = 10, Range = 1.2, ArcDegrees = 100, WindupMs = 100, ActiveMs = 100, RecoveryMs = 100 };
        ProjectDocument Wood(double aggro, params (double X, double Z)[] lairs)
        {
            var p = new ProjectDocument
            {
                SchemaVersion = 1, Id = "project-wolves", Name = "Волки", Revision = 1, Assets = [], Spaces = [new() { Id = "world-main", Width = 200, Depth = 200, ChunkSize = 64, ReferenceAssetId = null }], Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }], Items = [], Skills = [],
                Placements = [new() { Id = "spawn", AssetId = "a", SpaceId = "world-main", X = 50, Z = 50, Width = 1, Height = 1, Rotation = 0, Kind = "spawn" },
                    .. lairs.Select((l, i) => new WorldPlacement { Id = "wolf-" + i, AssetId = "a", SpaceId = "world-main", X = l.X, Z = l.Z, Width = 1, Height = 1, Rotation = 0, Kind = "npc", Overrides = new() { Links = new() { DefinitionId = "wolf" } } })],
                Characters = [new() { Id = "hero", Name = "hero", Role = "player", MaxHp = 5000, Armor = 0, MoveSpeed = 5, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = fists }], Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 }
            };
            return p with { Characters = [.. p.Characters, ContentAuthoring.NewWolf(p, "beast:wolf_grey") with { Id = "wolf", AggroRadius = aggro, MaxHp = 400, Stats = null, Nature = new() { Aggression = 0 } }] };
        }
        static void For(GameWorld w, double seconds, Action<GameWorldState>? each = null) { for (var n = 0; n < Math.Round(seconds / Tick); n++) { w.StepPart(); if (each is not null && n % 12 == 0) each(w.State()); } }

        var Full = new GameWorld(Wood(0)).State().Actors[0].MaxHp;
        // A hero walks right through the lair and nobody touches it; two minutes of a wolf's life.
        var calm = new GameWorld(Wood(0, (52, 50), (56, 53), (54, 46))); calm.Input(new() { Type = "moveTo", X = 60, Z = 50 }); var moods = new HashSet<string>(); double farthest = 0; var walked = false;
        For(calm, 120, s => { foreach (var a in s.Actors.Skip(1)) { moods.Add(a.Mood ?? (a.Moving ? "walk" : "stand")); walked |= a.Moving; farthest = Math.Max(farthest, Math.Sqrt(Math.Pow(a.X - a.HomeX, 2) + Math.Pow(a.Z - a.HomeZ, 2))); } });
        check(calm.State().Actors[0].Hp == Full && walked && moods.Contains("sleep") && !moods.Contains("snarl") && farthest is > 1 and < GameWorld.RoamRadius + 1.5, $"wolves: left alone they sleep and walk about their lair, no farther than {farthest:0.0} m, and touch nobody");

        // One is struck: the near ones come, the far one does not hear.
        var fight = new GameWorld(Wood(0, (51.1, 50), (58, 54), (56, 44), (90, 90))); fight.Input(new() { Type = "toggleCombat" }); if (!fight.CombatMode) fight.Input(new() { Type = "toggleCombat" });
        fight.Input(new() { Type = "strike", X = 51.1, Z = 50 }); var sung = false; var came = new HashSet<string>(); double lost = 0; var leapt = 0.0; Dictionary<string, (double X, string Action)> last = [];
        For(fight, 14, s =>
        {
            sung |= s.Actors.Any(a => a.Mood == "howl"); foreach (var a in s.Actors.Skip(1)) { if (Math.Abs(a.X - s.Actors[0].X) < 4 && Math.Abs(a.Z - s.Actors[0].Z) < 4) came.Add(a.Id); if (a.Action == "active") leapt++; } lost = Full - s.Actors[0].Hp;
        });
        var end = fight.State().Actors;
        check(sung && lost > 0 && leapt > 0 && came.Count == 3 && end[4].Mood != "snarl" && Math.Abs(end[4].X - 90) < 7, $"wolves: one is struck, one howls and all three near ones come and bite ({lost:0} harm); the one far off stays");
        check(GameWorld.Restore(Wood(0, (51.1, 50), (58, 54), (56, 44), (90, 90)), fight.State(), 0).State().Actors.Select(a => a.Mood).SequenceEqual(end.Select(a => a.Mood)), "wolves: a save keeps what they are at");
        // Who runs away far enough is let go.
        var state = fight.State(); var away = GameWorld.Restore(Wood(0, (51.1, 50), (58, 54), (56, 44), (90, 90)), state with { Actors = [state.Actors[0] with { X = 120, Z = 20 }, .. state.Actors.Skip(1)] }, 0); For(away, 12);
        check(away.State().Actors.Skip(1).All(a => a.Mood != "snarl" && Math.Abs(a.X - a.HomeX) < 7), "wolves: who gets far away is left alone, and they go home");

        // The leap carries, and one who steps aside is missed.
        GameWorldState Leap(bool aside, out double went)
        {
            var w = new GameWorld(Wood(8, (52.4, 50))); double from = 0; went = 0;
            for (var n = 0; n < 5 / Tick; n++)
            {
                w.StepPart(); var a = w.State().Actors[1];
                if (a.Action == "windup") { from = a.X; if (aside) w.Input(new() { Type = "moveTo", X = 50, Z = 58 }); }
                if (a.Action == "recovery") { went = Math.Abs(a.X - from); break; }
            }
            return w.State();
        }
        var bitten = Leap(false, out var carried); var missed = Leap(true, out var flew);
        check(bitten.Actors[0].Hp < Full && missed.Actors[0].Hp == Full && flew > 1, $"wolves: the leap carries {flew:0.0} m and bites; one who steps aside is missed");

        var stocked = Wood(0) with { Items = [.. ItemCatalogue.Materials] };
        check(ContentAuthoring.NewWolf(stocked, "beast:wolf_grey").LootItemIds.SequenceEqual(ContentAuthoring.WolfLoot) && ContentAuthoring.NewWolf(Wood(0), "beast:wolf_grey").LootItemIds.Count == 0, "wolves: fat, a hide and fangs are on them when the world knows these things");
        // The pictures are there for every colour.
        var folder = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../assets"));
        check(Beasts.All.Take(4).All(b => Beasts.BeastOf(b.MotionSet)! is var beast && System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, Beasts.PackOf(beast), "manifest.json"))).RootElement.GetProperty("animations").EnumerateArray().ToDictionary(a => a.GetProperty("id").GetString()!, a => a.GetProperty("directions").GetProperty("right").GetString()!) is var known
            && (Beasts.KindOf(beast) == "hare" ? new[] { "run", "walk", "idle", "sleep", "eat", "alert", "hurt", "death" } : ["run", "walk", "idle", "sleep", "eat", "attack", "guard", "howl", "hurt", "death"]).All(c => known.TryGetValue(beast + "_" + c, out var file) && File.Exists(Path.Combine(folder, Beasts.PackOf(beast), file)))) && Beasts.BeastOf("look:knight") is null, "beasts: wolves of every colour and the hare have all their movements");
        WildChecks.Run(check);
        Blood(new GameWorld(Wood(0, (30, 30))).State(), check);
    }

    /// <summary>Blood on an animal lies on its fur in every frame, and a body found after loading is not clean.</summary>
    static void Blood(GameWorldState state, Action<bool, string> check)
    {
        // Two frames of 100 by 60: a body with a leg at each end and a speck beside it; in the second it lies lower.
        bool Fur(int x, int y) { var low = x >= 100 ? 20 : 0; x %= 100; return x is >= 10 and < 90 && y >= 10 + low && y < 30 + low || low == 0 && x is >= 15 and < 22 or >= 75 and < 82 && low == 0 && y >= 30 && y < 50 || x is 3 && y is 5; }
        var shape = BeastShape.Read(Fur, 100, 60, 2); var misses = 0;
        for (var f = 0; f < 2; f++) for (var u = .25; u <= .75; u += .05) for (var v = .4; v <= .8; v += .05) foreach (var head in new[] { false, true })
            { var (along, down) = BeastShape.PlaceOf(head, u, v); var (x, y) = shape.At(f, along, down); if (!Fur(f * 100 + (int)x, (int)y)) misses++; }
        check(misses == 0 && shape.Length(0) is > 79 and < 81 && shape.At(1, .5, .5).Y - shape.At(0, .5, .5).Y is > 19 and < 21, $"beasts: a mark stays on the body when it lies down ({misses} beside it)");

        var wolf = state.Actors.First(a => a.Id != GameWorld.PlayerId);
        GameWorldState With(string action) => state with { Actors = [.. state.Actors.Select(a => a.Id == wolf.Id ? a with { Action = action, Hp = action == "dead" ? 0 : a.Hp } : a)] };
        List<BodyMarks.Wound> After(params string[] actions) { var feel = new CombatFeel(); var at = 1.0; foreach (var a in actions) feel.Read(With(a), at += .1); return [.. feel.Body.Wounds(wolf.Id, false)]; }
        check(After("dead").Count == 2 && After("dead").SequenceEqual(After("dead", "dead")) && After("idle", "dead").Count == 0 && After("idle").Count == 0, "beasts: a body found lying has its blood again, always the same; one who fell here keeps what it got");
    }
}
