using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using TheEnd.Runtime.Library;

/// <summary>The draft of the smith's game, played by hands of different skill.</summary>
static class ForgeChecks
{
    /// <summary>A player: how far the hand misses, metres and seconds, how many folds are risked, how hot the iron is taken.</summary>
    public sealed record Hand(string Name, double Metres, double Seconds, int Folds, double Heat = .93);
    public static readonly Hand[] Hands = [new("точный", .02, .02, 0), new("обычный", .07, .075, 0), new("обычный, 1 складка", .07, .075, 1), new("обычный, 3 складки", .07, .075, 3), new("точный, 3 складки", .02, .02, 3), new("неловкий", .14, .16, 0)];

    public static ForgeState Play(Hand hand, long seed)
    {
        const double dt = GameWorld.PartSeconds; var random = new Random((int)seed); double Miss(double by) => by * Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(Math.Tau * random.NextDouble());
        var f = Forging.Begin(0, 0, seed); void Pass(string? at, double seconds) { for (var t = 0.0; t < seconds && !Forging.Over(f); t += dt) f = Forging.Step(f, at, dt); }
        while (f.Stage == Forging.Works && f.Seconds < 600)
        {
            f = f with { Held = true }; var wanted = hand.Heat + Miss(hand.Seconds * .3); while (f.Heat < wanted && f.Stage == Forging.Works) Pass(Forging.Hearth, dt); f = f with { Held = false }; Pass(null, .9);
            var late = Miss(hand.Seconds);
            while (f.Stage == Forging.Works && f.Heat >= Forging.Workable + .02 && f.Shape < 1)
            {
                Pass(Forging.Anvil, dt); if (f.SpotTime < Forging.SpotSpan(f) + late) continue;
                f = Forging.Strike(f, f.SpotTo + Miss(hand.Metres) / Forging.Long(f)); late = Miss(hand.Seconds);
            }
            if (f.Shape < 1 || f.Stage != Forging.Works) continue;
            if (f.Folds < hand.Folds) { f = Forging.Fold(f); continue; }
            if (f.Heat < .62) continue; // too cold for the water: once more to the coals
            Pass(null, .8); f = Forging.Dip(f); var take = .24 + Miss(hand.Seconds * .5); while (f.Dipped && f.Heat > take) Pass(Forging.Barrel, dt); f = Forging.Lift(f);
        }
        Pass(null, .8);
        for (var n = 0; n < Forging.EdgeParts && f.Stage == Forging.Grinds; n++) { f = f with { Held = true, Aim = (n + .5) / Forging.EdgeParts }; Pass(Forging.Stone, Math.Max(.1, Forging.Sharp + .12 + Miss(hand.Seconds))); }
        return Forging.Finish(f);
    }
    public static void Table()
    {
        foreach (var hand in Hands)
        {
            var all = Enumerable.Range(1, 400).Select(n => Play(hand, n)).ToList(); var good = all.Where(f => f.Stage == Forging.Done).Select(f => f.Quality).Order().ToList();
            Console.WriteLine($"{hand.Name,-20} брак {all.Count(f => f.Stage == Forging.Scrap) / 4.0,5:0.0}%  секунд {all.Average(f => f.Seconds),4:0}  качество {(good.Count == 0 ? "-" : $"{good[good.Count / 10]:0} / {good[good.Count / 2]:0} / {good[good.Count * 9 / 10]:0}  ({Forging.Tier(good[good.Count / 2])})")}");
        }
    }
    public static void Run(Action<bool, string> check, ProjectDocument project)
    {
        const double dt = GameWorld.PartSeconds;
        double Median(Hand hand) { var some = Enumerable.Range(1, 60).Select(n => Play(hand, n)).Where(f => f.Stage == Forging.Done).Select(f => f.Quality).Order().ToList(); return some[some.Count / 2]; }
        check(Median(Hands[0]) > Median(Hands[1]) + 3 && Median(Hands[1]) > Median(Hands[5]) + 10 && Median(Hands[4]) > Median(Hands[0]) + 8, "forge: a better hand makes a better blade, and only risked folds a masterpiece");
        check(Play(Hands[3], 7) is var one && Play(Hands[3], 7) is var two && one.Stage == two.Stage && one.Quality == two.Quality && one.Marks == two.Marks, "forge: one blank and one hand always end alike");
        var hot = Forging.Begin(0, 0, 1) with { Held = true }; for (var n = 0; n < 800; n++) hot = Forging.Step(hot, Forging.Hearth, dt); check(hot is { Stage: Forging.Scrap, Mark: "burn" }, "forge: iron left in the blast burns up");
        var cold = Forging.Begin(0, 0, 1); for (var n = 0; n < 3; n++) cold = Forging.Strike(cold with { Rest = 0 }, .5); check(cold is { Stage: Forging.Scrap, Cracks: 3 }, "forge: three blows on cold iron break it");
        var long_ = Forging.Begin(0, 0, 1) with { Shape = 1, Heat = .8 }; var dipped = Forging.Dip(long_); for (var n = 0; n < 400; n++) dipped = Forging.Step(dipped, Forging.Barrel, dt); check(dipped is { Stage: Forging.Scrap } && Forging.Dip(long_ with { Shape = .5 }) is { Dipped: false }, "forge: left in the water it bursts, and an unfinished blade does not go in");
        // In the world: beside the hero, walked to and worked with the same orders the mouse gives.
        var world = new GameWorld(project); void Send(string type, double? x = null, bool? held = null, string? what = null) => world.Input(new() { Type = type, X = x, Z = x is null ? null : world.State().Forge!.Z, Held = held, ChoiceId = type == "forgeDo" ? what : null, TargetId = type == "cheat" ? what : null });
        Send("cheat", what: GameWorld.CheatForge); var f = world.State().Forge!; for (var n = 0; n < 20; n++) world.Step(); long Has(string id) => world.State().Bag.LongCount(b => b == id); var iron = Has(SmithGoods.Ingot); Send("forge", f.X - 2.3, true); f = world.State().Forge!;
        check(iron == 6 && f.Stage == Forging.Works && Has(SmithGoods.Ingot) == 4 && Has(SmithGoods.Coal) == 2, "forge: a blank costs the hero two ingots and coal");  for (var n = 0; n < 110; n++) world.Step(); var heated = world.State().Forge!.Heat; Send("forge", held: false);
        Send("forge", f.X, true); Send("forge", held: false); for (var n = 0; n < 60; n++) world.Step(); var there = world.State(); var stands = Forging.At(f, there.Actors[0].X, there.Actors[0].Z); Send("forge", f.X, true); var struck = world.State().Forge!.Marks;
        check(heated > .8 && stands == Forging.Anvil && struck == 1 && world.State().Crafts.Count == 1, $"forge: heated by the hero, carried to the anvil and struck ({heated:0.00}, {stands}, {struck})");
        var back = GameWorld.Restore(project, world.State(), 0).State().Forge!; check(back.Heat == world.State().Forge!.Heat && back.Seed == f.Seed, "forge: the blank is kept in a save");
        // Struck cold three times it is scrap; a finished blade is a sword to carry and wear.
        world = GameWorld.Restore(project, world.State() with { Forge = world.State().Forge! with { Stage = Forging.Grinds, Quality = 70, Edge = [.. Enumerable.Repeat(.5, Forging.EdgeParts)] } }, 0); Send("forgeDo", what: "finish"); Send("forgeDo", what: GameWorld.FitDone); var sword = SmithGoods.SwordOf(70);
        world.Input(new() { Type = "equip", ItemId = sword }); check(world.State().EquippedWeaponId == sword && SmithGoods.Find(sword)!.Attack!.Damage == Forging.Harm(70), "forge: the finished blade is a sword and goes into the hand");
        Send("forgeDo", what: "again"); world = GameWorld.Restore(project, world.State() with { Forge = world.State().Forge! with { Cracks = 2 } }, 0); Send("forge", f.X, true); check(world.State().Forge!.Stage == Forging.Scrap && Has(SmithGoods.Scrap) == 1, "forge: a spoilt blade leaves scrap");
        Send("forgeDo", what: "again"); world = GameWorld.Restore(project, world.State() with { Forge = world.State().Forge! with { Stage = Forging.Scrap } }, 0); Send("forgeDo", what: "again"); check(world.State().Forge!.Stage == Forging.Scrap && Has(SmithGoods.Ingot) == 0, "forge: without iron there is no new blank");
        Send("cheat", what: GameWorld.CheatForge); check(world.State().Forge is null, "forge: the draft smithy goes away");
        // Put together of a blade, a guard and a hilt: picked before the work, told by the sword's own number everywhere it goes.
        world = new GameWorld(project); Send("cheat", what: GameWorld.CheatForge); foreach (var kind in (string[])["blade", "guard", "guard", "hilt"]) Send("forgeDo", what: kind); var picked = world.State().Forge!.Parts; Send("forgeDo", what: "again"); Send("forgeDo", what: "blade"); var kept = world.State().Forge!.Parts;
        world = GameWorld.Restore(project, world.State() with { Forge = world.State().Forge! with { Stage = Forging.Grinds, Quality = 70, Edge = [.. Enumerable.Repeat(.5, Forging.EdgeParts)] } }, 0); Send("forgeDo", what: "finish"); Send("forgeDo", what: GameWorld.FitDone); var made = SmithGoods.SwordOf(70, picked); world.Input(new() { Type = "equip", ItemId = made });
        check(picked == "sabre-dragon-sabre_bent" && kept == picked && made != sword && SmithGoods.Find(made) is { Name: "Отличная сабля своей ковки" or "Добротная сабля своей ковки" or "Мастерская сабля своей ковки" } && SmithGoods.Find(made)!.Price == SmithGoods.Find(sword)!.Price, $"forge: blade, guard and hilt are picked before the work, not in the middle of it ({picked})");
        world = GameWorld.Restore(project, world.State(), 0); check(world.State().EquippedWeaponId == made && HeroRules.Worn.Of(world.State(), project.Items).MainHand?.Id == made && SmithSwords.ModuleOf(SmithGoods.Find(made)!.VisualModuleId!) is { Slot: "token_main" }, "forge: a sword of picked parts is kept in a save, worn and seen in the hand");
        check(SmithSwords.Blades.SelectMany(b => SmithSwords.Guards.SelectMany(g => SmithSwords.Hilts.Select(h => $"{b.Id}-{g.Id}-{h.Id}"))).All(p => SmithSwords.ModuleOf(SmithSwords.Prefix + p) is { } m && m.Rect[0] >= 0 && m.Rect[1] >= 0 && m.Rect[0] + m.Rect[2] <= SmithSwords.Width / SmithSwords.Shrunk && m.Rect[1] + m.Rect[3] <= SmithSwords.Height / SmithSwords.Shrunk) && SmithGoods.Find("smith_sword_9-arming-bar-scale") is null && SmithGoods.Find("smith_sword_1-arming-bar-none") is null, "forge: every set of parts has its picture's place, and an unknown one is no sword");
        // Fitted before it is taken: longer, wider, a bigger guard, each at a price; the number of the sword keeps it.
        SmithSwords.Fit Notch(int l, int w, int g) => new(l, w, g); AttackDefinition Slash(SmithSwords.Fit fit) => SmithGoods.Find(SmithGoods.SwordOf(70, SmithSwords.Fitted("sabre-bar-scale", fit)))!.Attacks![0]; double Lasts(SmithSwords.Fit fit) => Slash(fit) is var a ? a.WindupMs + a.ActiveMs + a.RecoveryMs : 0; bool Near(double a, double b) => Math.Abs(a - b) < .006;
        var plain = SmithSwords.Fit.Plain; check(Near(Slash(Notch(0, 2, 2)).Reach, 1.7) && Near(Slash(Notch(4, 2, 2)).Reach, 2.1) && Near(Lasts(Notch(4, 2, 2)) / Lasts(plain), 1.08) && Near(Lasts(Notch(0, 2, 2)) / Lasts(plain), .92) && Near(Slash(Notch(2, 4, 2)).Damage / Slash(plain).Damage, 1.12) && Near(Lasts(Notch(2, 0, 2)) / Lasts(plain), .9) && Near(Lasts(Notch(2, 2, 4)) / Lasts(plain), 1.03) && Near(SmithGoods.BlockOf(SmithGoods.Find(SmithGoods.SwordOf(70, "sabre-bar-scale-224"))), .58) && Near(SmithGoods.BlockOf(null), GameWorld.WeaponBlock) && Near(SmithGoods.BlockOf(new() { Id = "other", Name = "Меч", Kind = "weapon", Price = 1, VisualModuleId = "weapons_2" }), GameWorld.WeaponBlock) && SmithSwords.Fit.Plain.Block < GameWorld.ShieldBlock, "forge: length, width and guard change the blow as agreed");
        check(SmithSwords.Find("sabre-bar-scale-222") is null && SmithSwords.Find("sabre-bar-scale-205") is null && SmithSwords.Find("sabre-bar-scale-20") is null && SmithGoods.SwordOf(70, "sabre-bar-scale") == SmithGoods.SwordOf(70, SmithSwords.Fitted("sabre-bar-scale-402", plain)), "forge: one sword has one number, and a notch that is not there is no sword");
        check((from b in SmithSwords.Blades from g in SmithSwords.Guards from w in (string[])["444", "040"] select SmithSwords.ModuleOf($"{SmithSwords.Prefix}{b.Id}-{g.Id}-scale-{w}")).All(m => m is not null && m.Rect[0] >= 0 && m.Rect[1] >= 0 && m.Rect[0] + m.Rect[2] <= SmithSwords.Width / SmithSwords.Shrunk), "forge: the longest and the widest sword still find room in the picture");
        GameWorld Ground() { world = new GameWorld(project); Send("cheat", what: GameWorld.CheatForge); Send("forgeDo", what: "again"); world = GameWorld.Restore(project, world.State() with { Forge = world.State().Forge! with { Stage = Forging.Grinds, Quality = 70, Edge = [.. Enumerable.Repeat(.5, Forging.EdgeParts)] } }, 0); Send("forgeDo", what: "finish"); return world; }
        Ground(); var waits = world.State(); Send("forgeDo", what: "again"); Send("forgeDo", what: "fit-409"); Send("forgeDo", what: "fit-402"); for (var n = 0; n < 40; n++) world.Step(); world = GameWorld.Restore(project, world.State(), 0); var fitting = world.State(); Send("forgeDo", what: GameWorld.FitDone); var taken = SmithGoods.SwordOf(70, SmithSwords.Usual + "-402"); Send("forgeDo", what: GameWorld.FitDone);
        check(waits.Forge!.Stage == Forging.Fits && !waits.Bag.Any(b => b.StartsWith(SmithGoods.Sword)) && fitting.Forge is { Stage: Forging.Fits, Parts: SmithSwords.Usual + "-402" } && Has(taken) == 1 && world.State().Forge!.Stage == Forging.Done, "forge: the ground blade waits to be fitted, also over a save, and is taken once");
        // The colour of a part changes the look alone, stays with the sword and is one word of its number.
        Ground(); foreach (var word in (string[])["paint-blade-5f84b4", "paint-hilt-8e2f2a", "paint-guard-zzzzzz", "paint-heart-5f84b4", "fit-402", "paint-guard-a8834a", "paint-guard-x"]) Send("forgeDo", what: word); world = GameWorld.Restore(project, world.State(), 0); var dyed = world.State().Forge!.Parts; Send("forgeDo", what: GameWorld.FitDone); var blue = SmithGoods.SwordOf(70, dyed); var bare = SmithGoods.Find(SmithGoods.SwordOf(70, SmithSwords.Usual + "-402"))!;
        check(dyed == SmithSwords.Usual + "-402-c5f84b4_x_8e2f2a" && Has(blue) == 1 && SmithGoods.Find(blue) is { } worn && worn.Attacks!.SequenceEqual(bare.Attacks!) && worn.Price == bare.Price && SmithSwords.ModuleOf(worn.VisualModuleId!) is not null, $"forge: the parts are painted, the blow stays ({dyed})");
        check(((string[])["-cx_x_x", "-c5F84B4_x_x", "-c5f84b4_x", "-c5f84b4_x_x-402", "-222-c5f84b4_x_x", "-c5f84b4_x_x-c5f84b4_x_x"]).All(w => SmithSwords.Find(SmithSwords.Usual + w) is null) && SmithSwords.Find(SmithSwords.Usual + "-c5f84b4_x_x") is not null, "forge: a painted sword has one number");
        // A sword of Asset Composer is a thing of the world; sent again it keeps what the author has set.
        var ownId = SmithGoods.ReadyId("smith_sword_ab12cd34")!; var ready = SmithGoods.Ready(ownId, "Синий клык", "sabre-bar-scale-424-c5f84b4_x_x", 3)!; var again = SmithGoods.Ready(ownId, "Клык", "sabre-bar-scale", 4, ready with { Price = 7, Description = "Своё" })!;
        check(ready is { Name: "Синий клык", Artifact: true, Slot: "mainHand" or null } && !InventoryRules.LacksRecipe(ready) && Near(SmithGoods.BlockOf(ready), .58) && again is { Price: 7, Description: "Своё", Name: "Клык" } && again.VisualModuleId == SmithSwords.Prefix + "sabre-bar-scale" && again.Attack!.Damage > ready.Attack!.Damage
            && SmithGoods.Ready(ownId, "Меч", "unknown-bar-scale", 3) is null && SmithGoods.Ready(ownId, "Меч", "sabre-bar-scale", 9) is null && SmithGoods.ReadyId("a/b") is null, "forge: a sword of Asset Composer becomes a thing and keeps the author's words");
        var folder = Directory.CreateTempSubdirectory("theend-sword"); var store = new TheEnd.Runtime.Foundation.ProjectRepository(folder.FullName); var kept2 = store.Create(new() { Name = "Мечи", Width = 100, Depth = 60 }).Project; var put = store.Apply(new EditorCommand { ProtocolVersion = 1, CommandId = "cmd-sword", ProjectId = kept2.Id, ExpectedRevision = kept2.Revision, Type = "editor.batch", Operations = [new() { Type = "item.upsert", Name = null, Width = null, Depth = null, AssetId = null, Item = ready }] });
        check(put.Result.Accepted && store.Open(kept2.Id).Project.Items.Any(i => i.Id == ownId && i.VisualModuleId == ready.VisualModuleId), "forge: the world takes and keeps such a sword " + string.Join("; ", put.Result.Diagnostics.Select(d => d.Message))); Directory.Delete(folder.FullName, true);
        var armed = project with { Items = [.. project.Items, ready] }; world = new GameWorld(armed); world = GameWorld.Restore(armed, world.State() with { Bag = [.. world.State().Bag, ownId] }, 0); world.Input(new() { Type = "equip", ItemId = ownId }); check(world.State().EquippedWeaponId == ownId, "forge: the hero takes such a sword into the hand");
        Ground(); Send("forgeDo", what: GameWorld.FitDone); Send("forgeDo", what: "again"); check(world.State().Forge is { Stage: Forging.Works } next && SmithSwords.FitOf(next.Parts) == plain, "forge: the next sword starts unfitted");
        Ground(); Send("cheat", what: GameWorld.CheatForge); check(world.State().Forge is null && Has(SmithGoods.SwordOf(70)) == 1, "forge: a smithy taken away does not take the sword with it");
        Ground(); var far = world.State(); world = GameWorld.Restore(project, far with { Actors = [far.Actors[0] with { X = far.Forge!.X - 12 }, .. far.Actors.Skip(1)] }, 0); for (var n = 0; n < 40; n++) world.Step(); check(Has(SmithGoods.SwordOf(70)) == 1 && world.State().Forge!.Stage == Forging.Empty, "forge: who walks away from the fitting has the sword all the same");
        // A smith in the world has a smithy; it waits for the hero who has learned.
        var hero = new GameWorld(project).State().Actors[0]; var smith = project.Characters.First() with { Id = "smith_c", Role = "neutral", SocialRole = GameWorld.Smith, ShopItemIds = [SmithGoods.Ingot] };
        var place = project.Placements.First(p => p.Kind is "npc" or "spawn"); var town = project with { Characters = [.. project.Characters, smith], Placements = [.. project.Placements, place with { Id = "smith-1", Kind = "npc", X = hero.X + 8, Z = hero.Z, PrefabId = null, Overrides = new() { Links = new() { DefinitionId = "smith_c" } } }] };
        world = new GameWorld(town); for (var n = 0; n < 20; n++) world.Step(); var yard = world.State().Forge; Send("forgeDo", what: "again"); var refused = world.State().Forge?.Stage;
        check(yard is { Stage: Forging.Empty, SmithId: "smith-1" } && Math.Abs(yard.X - hero.X - 8 + GameWorld.SmithAside) < .01 && refused == Forging.Empty, "forge: a smith has a smithy, and who has not learned lays no blank");
    }
}
