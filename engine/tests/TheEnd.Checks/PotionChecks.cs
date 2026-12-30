using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>Draughts, the thrown pot of fire, a pillar to hide behind, books that teach once.</summary>
static class PotionChecks
{
    public static void Run(Action<bool, string> check)
    {
        const double Tick = GameWorld.PartSeconds;
        var punch = new AttackProfile { Damage = 10, Range = 1.2, ArcDegrees = 100, WindupMs = 300, ActiveMs = 100, RecoveryMs = 300 };
        CharacterDefinition Someone(string id, string role) => new() { Id = id, Name = id, Role = role, MaxHp = 100, Armor = 0, MoveSpeed = 3, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = punch };
        ProjectDocument Field(bool pillar, params string[] has) => new()
        {
            SchemaVersion = 1, Id = "project-potions", Name = "Зелья", Revision = 1, Assets = [], Spaces = [new() { Id = "world-main", Width = 34, Depth = 34, ChunkSize = 64, ReferenceAssetId = null }], Chunks = [new() { Id = "chunk-origin", SpaceId = "world-main", X = 0, Z = 0 }],
            Items = [], Skills = [], Characters = [Someone("hero", "player"), Someone("foe", "hostile")], Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0, StartingItemIds = [.. has] },
            Placements = [new() { Id = "spawn", AssetId = "a", SpaceId = "world-main", X = 10, Z = 20, Width = 1, Height = 1, Rotation = 0, Kind = "spawn" },
                new() { Id = "foe", AssetId = "a", SpaceId = "world-main", X = 16, Z = 20, Width = 1, Height = 1, Rotation = 0, Kind = "npc", Overrides = new() { Links = new() { DefinitionId = "foe" } } },
                .. pillar ? new WorldPlacement[] { new() { Id = "pillar", AssetId = "a", SpaceId = "world-main", X = 13, Z = 22, Width = 2, Height = 6, Rotation = 0, Kind = "object", Overrides = new() { Physics = new() { Shape = "box", Solid = true, Width = 1.6, Depth = 8, OffsetX = 0, OffsetZ = 0, Radius = 1 } } } } : []]
        };
        static void For(GameWorld w, double seconds) { for (var n = 0; n < Math.Round(seconds / Tick); n++) w.StepPart(); }
        static long Has(GameWorld w, string id) => w.State().BagStacks.Where(s => s.ItemId == id).Sum(s => s.Quantity);
        check(Potions.All.All(p => Goods.Known(Field(false)).Items.Any(i => i.Id == p.Id)), "potions: every world knows them");
        check(Potions.All.All(p => Potions.FileOf(p.Id) is not null), "potions: each has its picture");

        // Fire: it flies, bursts, burns the foe and the ground, and goes out.
        var w = new GameWorld(Field(false, Potions.FireMix, Potions.FireMix, Potions.HealSmall)); ActorState Foe() => w.State().Actors[1]; ActorState Hero() => w.State().Actors[0];
        w.Input(new() { Type = "use", ItemId = Potions.FireMix, X = 16, Z = 20 }); check(w.Fires is [{ Stage: "flies" }] && Has(w, Potions.FireMix) == 1, "fire: the pot leaves the bag and flies");
        w.Input(new() { Type = "use", ItemId = Potions.FireMix, X = 16, Z = 20 }); check(Has(w, Potions.FireMix) == 1, "fire: the next one must wait"); For(w, .8); var burst = Foe();
        check(w.Fires is [{ Stage: "burns" }] && burst.Hp <= 100 - GameWorld.FireBurst + .01 && burst.BurnSeconds > 0, $"fire: it bursts and the foe burns ({burst.Hp:0})");
        var saved = GameWorld.Restore(Field(false, Potions.FireMix), w.State(), 0); check(saved.Fires.Count == 1 && saved.State().Actors[1].BurnSeconds > 0, "fire: a save keeps it burning");
        For(w, 3); check(Foe().Hp < burst.Hp - GameWorld.BurnHarm * 2 + .01, $"fire: each second takes its share ({Foe().Hp:0})"); For(w, 9); var left = Foe().Hp; check(w.Fires.Count == 0 && Foe().BurnSeconds is null, "fire: it goes out"); For(w, 2); check(Foe().Hp == left, "fire: and harms no more");
        // Whoever throws it at their own feet burns too, and drinks.
        w.Input(new() { Type = "use", ItemId = Potions.FireMix, X = Hero().X, Z = Hero().Z }); var full = Hero().Hp; For(w, 2.2); var hurt = Hero().Hp; check(hurt < full, $"fire: it does not know its master ({hurt:0})"); For(w, 4); hurt = Hero().Hp; w.Input(new() { Type = "use", ItemId = Potions.HealSmall });
        check(Hero().Action == "dead" || Hero().Hp > hurt && Has(w, Potions.HealSmall) == 0, $"potions: a draught heals ({hurt:0} -> {Hero().Hp:0})");
        var well = new GameWorld(Field(false, Potions.HealSmall)); well.Input(new() { Type = "use", ItemId = Potions.HealSmall }); check(Has(well, Potions.HealSmall) == 1, "potions: nobody drinks in vain");
        // A pillar is a cover.
        var hidden = new GameWorld(Field(true, Potions.FireMix)); hidden.Input(new() { Type = "use", ItemId = Potions.FireMix, X = 16, Z = 20 }); For(hidden, .8); check(hidden.Fires is [{ Stage: "burns", X: < 13.5 }] && hidden.State().Actors[1].Hp == 100, $"fire: against a pillar it breaks there ({hidden.Fires.FirstOrDefault()?.X:0.0})");

        // The main screen.
        var pictures = TitleScreens.Read(TitleScreens.Root); var dice = new Random(5); string? seen = null; var twice = false; var met = new HashSet<string>();
        for (var i = 0; i < 300; i++) { var p = TitleScreens.Next(pictures, seen, dice)!; twice |= p.Id == seen; seen = p.Id; met.Add(p.Id); }
        check(pictures.Count == 11 && met.Count == 11 && !twice, $"title: every picture comes, none twice running ({pictures.Count}, {met.Count})");
        check(TitleScreens.Next([], null, dice) is null && TitleScreens.Read("nowhere").Count == 0 && TitleScreens.Next(pictures.Take(1).ToList(), pictures[0].Id, dice) is not null, "title: without pictures, or with one, the screen still opens");
        // Books.
        var shelf = Field(false); shelf = shelf with { Placements = [.. shelf.Placements, new() { Id = "shelf", AssetId = "a", SpaceId = "world-main", X = 12, Z = 18, Width = 2, Height = 2, Rotation = 0, Kind = "object", Overrides = new() { Contents = new() { Items = [new() { ItemId = Books.Orcs, Quantity = 1 }] } } }] };
        check(GameplayRules.Diagnose(shelf).Errors.All(e => !e.Path.Contains("contents")), "books: may lie in a shelf"); 
        var reader = new GameWorld(Field(false, Books.Orcs)); reader.Input(new() { Type = "use", ItemId = Books.Orcs }); var xp = reader.Xp; reader.Input(new() { Type = "use", ItemId = Books.Orcs });
        check(xp == Books.Of(Books.Orcs)!.Xp && reader.Xp == xp && Has(reader, Books.Orcs) == 1, $"books: the first reading teaches, the book stays ({xp})");
        var again = GameWorld.Restore(Field(false, Books.Orcs), reader.State(), 0); again.Input(new() { Type = "use", ItemId = Books.Orcs }); check(again.Xp == xp, "books: a save remembers what was read");
        check(Books.All.All(b => b.Pages.Count > 0 && b.Pages.All(p => p.Length is > 0 and < 420) && Books.IconOf(b.Id) is not null), "books: the words fit their pages and each has a picture");
    }
}
