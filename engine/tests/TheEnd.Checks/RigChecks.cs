using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Gameplay;
using System.Text.Json;
using System.Text.Json.Nodes;
using TheEnd.Runtime.Library;

/// <summary>Chibi assembly against what Composer itself draws: the fixture holds its matrices and order for sampled frames (ADR-010).</summary>
static class RigChecks
{
    private static void Mouths(Func<string, string?> read, Action<bool, string> check)
    {
        // The old fixture intentionally has baked mouths and no overlay. Add a tiny
        // new-format mouth sheet to verify the loader, frame selection and draw order.
        var document = JsonNode.Parse(read("manifest.json")!)!;
        var look = document["looks"]!.AsArray().Single(l => l!["id"]!.GetValue<string>() == "ranger")!;
        look["mouthSheet"] = "looks/ranger-mouths.png";
        look["mouths"] = new JsonObject
        {
            ["/neutral:m"] = JsonSerializer.SerializeToNode(new { rect = new[] { 0, 0, 128, 96 }, local = new double[] { 1, 0, 0, 1, -6, -36 }, size = new double[] { 36, 24 } }),
            ["/neutral:a"] = JsonSerializer.SerializeToNode(new { rect = new[] { 128, 0, 128, 96 }, local = new double[] { 1, 0, 0, 1, -6, -36 }, size = new double[] { 36, 24 } })
        };
        var rig = ChibiRig.Load(name => name == "manifest.json" ? document.ToJsonString() : read(name), "");
        var walk = rig.Clip("adult", "walk")!;
        var talk = walk with { Faces = Enumerable.Range(0, walk.Frames.Count).Select(i => i == 0 ? "neutral:m" : "neutral:a").ToArray() };
        var bare = new Dictionary<string, string?> { ["token_headgear"] = null };
        var closed = rig.Compose("ranger", bare, talk, 0);
        var opened = rig.ComposeCached("ranger", bare, talk, 1);
        var m = closed.Single(q => q.Module == "mouth");
        var a = opened.Single(q => q.Module == "mouth");
        check(m.SourceX == 0 && a.SourceX == 128 && a.Texture == "looks/ranger-mouths.png", "rig mouth: talk frames choose their own painted cells");
        check(closed.FindIndex(q => q.Module == "mouth") > closed.FindIndex(q => q.Module == "head"), "rig mouth: the mouth is drawn over its mouthless head");
        var head = walk.Frames[0]["head"];
        check(Math.Abs(m.E - (head[0] * -6 + head[2] * -36 + head[4])) < .00001 && Math.Abs(m.F - (head[1] * -6 + head[3] * -36 + head[5])) < .00001,
            "rig mouth: its placement follows the head bone exactly");
        check(ChibiRig.ToSprite(m, false).FlipHorizontally != ChibiRig.ToSprite(m, true).FlipHorizontally, "rig mouth: LEFT mirrors the painted cell once");
        check(rig.FilesFor(["ranger"], []).Contains("looks/ranger-mouths.png"), "rig mouth: packages include the mouth atlas");
        var hat = rig.Looks["ranger"].Heads.Keys.First(k => !k.StartsWith('/') && k.EndsWith("/neutral", StringComparison.Ordinal)).Split('/')[0];
        check(!rig.Compose("ranger", new Dictionary<string, string?> { ["token_headgear"] = hat }, talk, 0).Any(q => q.Module == "mouth"), "rig mouth: a baked helmet without an exposed mouth cell hides the mouth");
    }

    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        var root = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "fixtures", "chibi-rig");
        string? Read(string name) { var file = Path.Combine(root, name); return File.Exists(file) ? File.ReadAllText(file) : null; }
        var rig = ChibiRig.Load(Read, "");
        Mouths(Read, check);
        check(rig.Looks.ContainsKey("knight") && rig.Looks.ContainsKey("ranger") && rig.Modules.Count > 300, "rig: pack loads with looks and modules");
        check(rig.FilesFor(["knight"], []).Contains(rig.Looks["knight"].Sheet) && rig.FilesFor(["knight"], ["axes_fantasy_0"]).Any(f => f.EndsWith("axes_fantasy.png", StringComparison.Ordinal)), "rig: a package takes the look's files and the items' atlases");
        Wearing(rig, check);
        Cached(rig, check);
        HandsAtRest(rig, check);
        var sword = new ItemDefinition { Id = "s", Name = "Меч", Kind = "weapon", Composition = Made.OfIron, Price = 1, VisualModuleId = "weapons_2" }; var none = NpcDialogueSocialChecks.BaseWorld() with { Assets = [new() { Id = "icon", Uri = "assets/icon.png", Sha256 = new string('0', 64), MediaType = "image/png" }] };
        var seen = ItemPicture.Of(none, rig, sword); var potion = sword with { VisualModuleId = null };
        check(seen is { Icon: null, Slanted: true } && seen.RigFile == rig.AtlasFile("weapons") && seen.Cell!.SequenceEqual(rig.Modules["weapons_2"].Rect) && ItemPicture.Of(none, rig, sword with { VisualModuleId = "weapons_6" }) is { Slanted: false },
            "item picture: a sword is shown as the one the character holds, laid across; a shield upright");
        check(ItemPicture.Of(none, rig, sword with { IconAssetId = "icon" })?.Icon?.Id == "icon" && ItemPicture.Of(none, rig, potion) is null && ItemPicture.Of(none, rig, sword with { VisualModuleId = "gone" }) is null,
            "item picture: an icon chosen by the author comes first; without any picture there is none");
        check(ChibiRig.LookOf("look:knight") == "knight" && ChibiRig.LookOf("chibi-adult") is null && ChibiRig.LookOf(null) is null, "rig: motion set names a look");

        // Parity: same modules in the same order at the same place as Composer's own evaluation.
        using var parity = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "parity.json")));
        foreach (var look in parity.RootElement.EnumerateObject())
        {
            var samples = 0; var orderProblems = new List<string>(); var worst = 0.0; var worstAt = "";
            foreach (var sample in look.Value.EnumerateArray())
            {
                var clip = rig.Clip("adult", sample.GetProperty("clip").GetString()!)!;
                var quads = rig.Compose(look.Name, null, clip, sample.GetProperty("frame").GetInt32()).Where(q => q.Module != ChibiRig.UnderHead).ToList();
                var expected = sample.GetProperty("quads").EnumerateArray().ToList();
                var names = quads.Select(q => q.Module).ToList();
                var wanted = expected.Select(e => e.GetProperty("module").GetString()!).ToList();
                if (!names.SequenceEqual(wanted)) orderProblems.Add($"{clip.Name}#{sample.GetProperty("frame")}: {string.Join(",", names)} / {string.Join(",", wanted)}");
                else
                    for (var i = 0; i < quads.Count; i++)
                    {
                        var want = expected[i].GetProperty("matrix").EnumerateArray().Select(n => n.GetDouble()).ToArray();
                        var q = quads[i];
                        // The head quad starts at the cell corner; Composer's entry is the head bone.
                        var got = q.Module == "head"
                            ? new[] { q.A, q.B, q.C, q.D, q.E + 140 * q.A + 260 * q.C, q.F + 140 * q.B + 260 * q.D }
                            : [q.A, q.B, q.C, q.D, q.E, q.F];
                        for (var n = 0; n < 6; n++)
                        {
                            var off = Math.Abs(got[n] - want[n]);
                            if (off > worst) { worst = off; worstAt = $"{clip.Name}#{sample.GetProperty("frame")} {q.Module}[{n}]"; }
                        }
                    }
                samples++;
            }
            check(orderProblems.Count == 0, $"rig: {look.Name} draws Composer's modules in Composer's order on {samples} frames" + (orderProblems.Count > 0 ? ": " + string.Join(" | ", orderProblems.Take(4)) : ""));
            check(worst < .02, $"rig: {look.Name} matrices match Composer (worst difference {worst:0.0000}{(worst > 0 ? " at " + worstAt : "")})");
        }

        // Swapping equipment is only another slot value.
        var walk = rig.Clip("adult", "walk")!; var attack = rig.Clip("adult", "sword_attack")!;
        var plain = rig.Compose("knight", null, walk, 0);
        var head = plain.Single(q => q.Module == "head");
        var swapped = rig.Compose("knight", new Dictionary<string, string?> { ["token_main"] = "axes_fantasy_0", ["token_torso"] = "clothes_fantasy_0" }, walk, 0);
        check(swapped.Any(q => q.Module == "axes_fantasy_0") && swapped.Any(q => q.Module == "clothes_fantasy_0") && !swapped.Any(q => q.Module == "weapons_2") && !swapped.Any(q => q.Module == "clothes_5"), "rig: another sword and clothes appear, the old ones are gone");
        check(swapped.Single(q => q.Module == "head") == head, "rig: changing equipment does not touch the head");
        var unarmed = rig.Compose("knight", new Dictionary<string, string?> { ["token_main"] = null }, walk, 0);
        check(!unarmed.Any(q => q.Module == "weapons_2"), "rig: an empty slot draws nothing");
        var bare = rig.Compose("knight", new Dictionary<string, string?> { ["token_torso"] = null }, walk, 0);
        check(bare.Any(q => q.Module == "body") && !bare.Any(q => q.Module == "clothes_5"), "rig: without clothes the body shows");
        var twoHanded = rig.Modules.Values.First(m => m.TwoHanded).Id;
        check(!rig.Compose("knight", new Dictionary<string, string?> { ["token_main"] = twoHanded }, walk, 0).Any(q => q.Module == "weapons_6"), "rig: a two-handed weapon removes the shield");
        var otherHat = rig.Modules.Values.First(m => m.Slot == "token_headgear" && m.Id != "helmets_0" && m.Local is not null).Id;
        // The masks came after the small pack of the checks: they are asked of the pack the game plays with.
        var realRoot = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "worlds", "materik", "asset-packs", "chibi-rig-v1"); var real = ChibiRig.Load(name => File.ReadAllText(Path.Combine(realRoot, name)), ""); var step = real.Clip("adult", "walk")!;
        foreach (var mask in new[] { "artalon_helm", "artalon_officer_helm", "drakkenholm_mask_helm" })
        {
            var under = real.Compose("ranger", new Dictionary<string, string?> { ["token_headgear"] = mask }, step, 0); var face = under.Single(q => q.Module == "head"); var iron = under.Single(q => q.Module == mask);
            var full = real.Compose("ranger", new Dictionary<string, string?> { ["token_headgear"] = null }, step, 0).Single(q => q.Module == "head"); var (wx, wy) = ChibiRig.PointOn(face.Whole, .5, .6, false); var (fx, fy) = ChibiRig.PointOn(full, .5, .6, false);
            check(under.IndexOf(iron) > under.IndexOf(face) && face.E > iron.E && face.E + face.Width < iron.E + iron.Width && Math.Abs(wx - fx) < 1 && Math.Abs(wy - fy) < 1, $"rig: under {mask} only the face shows, no hair beside the iron, and wounds still find their place on the head");
        }
        var loose = rig.Compose("knight", new Dictionary<string, string?> { ["token_headgear"] = otherHat }, walk, 0);
        check(loose.Any(q => q.Module == "head") && loose.Any(q => q.Module == otherHat), "rig: a hat without a prepared head is still drawn over the bare head");
        check(rig.Looks["ranger"].Heads.Count > rig.Looks["knight"].Heads.Count, "rig: the all-hats look carries more heads");
        check(rig.Clip("adult", "no-such-clip") is null && rig.AttackClip("adult", "weapons_2", "sword_attack") == "sword_attack", "rig: an unknown clip is reported, a weapon without its clip falls back");

        // Time: loops wrap, one-shot clips hold, faces follow the clip.
        var death = rig.Clip("adult", "death")!;
        check(ChibiRig.FrameAt(walk, walk.DurationMs * 3) < walk.Frames.Count && ChibiRig.FrameAt(death, 1000000) == death.Frames.Count - 1, "rig: loops wrap and death holds its last frame");
        check(death.Faces[^1] == "blink", "rig: the dead keep their eyes closed");
        check(Math.Abs(walk.Frames[0]["root"][0] - 1) < .5, "rig: bones are real matrices");

        // Sprite form: same corners as the matrix, right and left, reflection as a texture flip.
        foreach (var quad in rig.Compose("knight", null, attack, attack.Frames.Count / 2).Concat(rig.Compose("ranger", null, walk, 3)))
            foreach (var left in new[] { false, true })
            {
                var s = ChibiRig.ToSprite(quad, left);
                var (a, b, c, d, e, f) = left ? (-quad.A, quad.B, -quad.C, quad.D, -quad.E, quad.F) : (quad.A, quad.B, quad.C, quad.D, quad.E, quad.F);
                double cx = quad.Width / 2, cy = quad.Height / 2;
                var wantX = a * cx + c * cy + e; var wantY = b * cx + d * cy + f;
                var (w, h) = (quad.SourceWidth * s.ScaleX / 2, quad.SourceHeight * s.ScaleY / 2);
                var gotX = s.X + Math.Cos(s.Rotation) * w - Math.Sin(s.Rotation) * h;
                var gotY = s.Y + Math.Sin(s.Rotation) * w + Math.Cos(s.Rotation) * h;
                if (Math.Abs(wantX - gotX) > 3 || Math.Abs(wantY - gotY) > 3) throw new Exception($"rig: sprite centre of {quad.Module} moved: {wantX:0.0},{wantY:0.0} / {gotX:0.0},{gotY:0.0}");
            }
        check(true, "rig: sprites keep each quad's centre, facing right and left");
        var mirrored = ChibiRig.ToSprite(plain[0], true);
        check(mirrored.FlipHorizontally != plain[0].Mirror && mirrored.ScaleX > 0 && mirrored.ScaleY > 0, "rig: facing left flips the texture and never the geometry");
        reject(() => ChibiRig.Load(_ => """{"format":"other","version":1}""", ""), "rig: a foreign pack is refused");

        // Depth: in the pack almost every key is "in front", so a clip that puts the weapon behind the body is built here.
        var behind = walk with { Depth = new Dictionary<string, IReadOnlyList<(double TimeMs, string Slot)>> { ["token_main"] = [(0, "BODY_BACK")] } };
        var layered = rig.Compose("knight", null, behind, 0).Select(q => q.Module).ToList();
        check(layered.IndexOf("weapons_2") < layered.IndexOf("clothes_5") && layered.IndexOf("clothes_5") < layered.IndexOf("head"), "rig: a depth key moves the weapon behind the body");
        var later = walk with { Depth = new Dictionary<string, IReadOnlyList<(double TimeMs, string Slot)>> { ["token_main"] = [(0, "BODY_BACK"), (100000, "EQUIPMENT_FRONT")] } };
        check(rig.Compose("knight", null, later, 0).Select(q => q.Module).ToList().IndexOf("weapons_2") == layered.IndexOf("weapons_2"), "rig: a depth key waits for its time");

        Package(root, check);
    }

    /// <summary>The published game carries the pack: everything needed is inside, redrawn art means a new package, copies add nothing.</summary>
    /// <summary>Р17/Р19: what a chibi wears is decided in the core from equipment, definition and its shared variation instance.</summary>
    static void Wearing(ChibiRig rig, Action<bool, string> check)
    {
        var torso = rig.Modules.Values.Where(m => m.Slot == "token_torso").Select(m => m.Id).OrderBy(x => x, StringComparer.Ordinal).Take(2).ToList();
        var axe = rig.Modules["axes_fantasy_0"];
        var project = new ProjectDocument { SchemaVersion = 1, Id = "p", Name = "p", Revision = 1, Spaces = [new() { Id = "world-main", Width = 10, Depth = 10, ChunkSize = 64, ReferenceAssetId = null }], Chunks = [], Assets = [],
            Items = [Made.Iron, new() { Id = "item_axe", Name = "Топор", Kind = "weapon", Composition = Made.OfIron, Price = 1, VisualModuleId = axe.Id }],
            VariationTemplates = [new() { Id = "guard", Name = "Стражник", Kind = "character", Revision = 1, Palettes = [], Slots = [new() { Id = "token_torso", Name = "Одежда", Optional = false, Parts = [.. torso.Select(t => new VariationPart { Id = t, Name = t, Weight = 1, Module = t })] }] }],
            VariationInstances = [new() { Id = "guard-a", TemplateId = "guard", Seed = 1, GeneratorVersion = 1 }] };
        var npc = ContentAuthoring.NewCharacter(project) with { Id = "npc_a", VariationInstanceId = "guard-a", WeaponItemId = "item_axe" };
        var worn = RigWear.Overrides(rig, project, npc, player: false)!;
        check(torso.Count == 2 && worn[axe.Slot] == axe.Id && torso.Contains(worn["token_torso"]!), "rig: an NPC holds its weapon and wears its instance's clothes");
        var plain = rig.Compose("ranger", RigWear.Overrides(rig, project, npc, false), rig.Clip("adult", "idle")!, 0); var thin = rig.Compose("ranger", RigWear.Overrides(rig, project, npc with { Girth = -1 }, false), rig.Clip("adult", "idle")!, 0);
        check(thin.Count == plain.Count && plain.Zip(thin).Count(p => Math.Abs(p.Second.A) < Math.Abs(p.First.A) * .8) == 1 && plain.Zip(thin).Count(p => p.First != p.Second) == 1, "rig: a thin person is narrower with the clothes, the head stays as it was");
        var copy = RigWear.Overrides(rig, project, npc with { Id = "npc_b", WeaponItemId = null }, player: false)!;
        check(copy["token_torso"] == worn["token_torso"] && !copy.ContainsKey(axe.Slot), "rig: a copy wears the same clothes; another weapon changes only the hands");
        var others = Enumerable.Range(0, 40).Select(s => RigWear.Overrides(rig, project with { VariationInstances = [new() { Id = "guard-a", TemplateId = "guard", Seed = s, GeneratorVersion = 1 }] }, npc, false)!["token_torso"]).Distinct().Count();
        check(others == 2, "rig: other seeds give other clothes");
        var hero = RigWear.Overrides(rig, project, npc with { VariationInstanceId = null }, player: true)!;
        check(hero.ContainsKey("token_main") && hero["token_main"] is null, "rig: a hero without a weapon has empty hands");
        var helmet = rig.Modules.Values.First(m => m.Slot == "token_headgear"); var shield = rig.Modules.Values.First(m => m.Slot == "token_off");
        var dressed = project with { Items = [Made.Iron, .. project.Items, new() { Id = "item_helm", Name = "Шлем", Kind = "armor", Composition = Made.OfIron, Price = 1, Slot = "head", VisualModuleId = helmet.Id },
            new() { Id = "item_shield", Name = "Щит", Kind = "armor", Composition = Made.OfIron, Price = 1, Slot = "offHand", VisualModuleId = shield.Id }, new() { Id = "item_mail", Name = "Броня", Kind = "armor", Composition = Made.OfIron, Price = 1, VisualModuleId = torso[0] }] };
        var bare = npc with { VariationInstanceId = null };
        var peace = RigWear.Overrides(rig, dressed, bare, player: true, new("item_axe", "item_shield", "item_mail", "item_helm", Armed: false))!;
        var armed = RigWear.Overrides(rig, dressed, bare, player: true, new("item_axe", "item_shield", "item_mail", "item_helm", Armed: true))!;
        check(peace["token_main"] is null && peace["token_off"] is null && peace["token_headgear"] == helmet.Id && peace["token_torso"] == torso[0], "rig: at peace the hands are empty, armour and helmet stay on");
        check(armed[axe.Slot] == axe.Id && armed["token_off"] == shield.Id && armed["token_headgear"] == helmet.Id, "rig: in combat the weapon and the shield are in the hands");
    }

    /// <summary>The hands stay at the ends of the sleeves, one on each side, and swing against each other on the walk.</summary>
    static void HandsAtRest(ChibiRig rig, Action<bool, string> check)
    {
        RigClip idle = rig.Clip("adult", "idle")!, walk = rig.Clip("adult", "walk")!;
        var still = Enumerable.Range(0, idle.Frames.Count).Select(f => (Main: RigHands.At(idle, f, true), Off: RigHands.At(idle, f, false))).ToList();
        check(still.All(h => h.Main.X is > 58 and < 66 && h.Off.X is > -66 and < -58 && h.Main.Y is > -36 and < -24 && h.Main.ShoulderY < h.Main.Y - 30), "hands: at rest they hang at the ends of the sleeves, wrists to the shoulders");
        var step = Enumerable.Range(0, walk.Frames.Count).Select(f => (Main: RigHands.At(walk, f, true), Off: RigHands.At(walk, f, false), Held: RigHands.At(walk, f, true, holds: true))).ToList();
        double Swing(IEnumerable<double> x) { var all = x.ToList(); return all.Max() - all.Min(); }
        var jump = Enumerable.Range(0, step.Count).Max(i => Math.Abs(step[i].Main.X - step[(i + 1) % step.Count].Main.X));
        check(Swing(step.Select(h => h.Main.X)) > 10 && Swing(step.Select((h, f) => h.Main.X + h.Off.X - 2 * walk.Frames[f]["chest"][4])) < 3 && Swing(step.Select(h => h.Held.X)) < Swing(step.Select(h => h.Main.X)) && jump < 4,
            $"hands: walking swings them against each other without a jump, less with a weapon ({jump:0.0} at most between frames)");
        var seatedFrame = idle.Frames[0].ToDictionary(p => p.Key, p => p.Value);
        seatedFrame["token_palm_main"] = [1, 0, 0, 1, 28, 7];
        seatedFrame["token_palm_off"] = [-1, 0, 0, 1, -24, 7];
        var seated = idle with { Name = "rest", Frames = [seatedFrame] };
        var mainLap = RigHands.At(seated, 0, true); var offLap = RigHands.At(seated, 0, false);
        check(mainLap.X == 28 && mainLap.Y == 7 && offLap.X == -24 && offLap.Y == 7,
            "hands: seated palms use Composer bones instead of hanging beside the sleeves");
    }

    /// <summary>The frame cache gives exactly what assembly gives, and a village of variants measures without errors.</summary>
    static void Cached(ChibiRig rig, Action<bool, string> check)
    {
        var clip = rig.Clip("adult", "idle")!;
        var torso = rig.Modules.Values.First(m => m.Slot == "token_torso").Id;
        Dictionary<string, string?> wear = new() { ["token_torso"] = torso, ["token_main"] = null };
        var same = Enumerable.Range(0, clip.Frames.Count).All(f => rig.ComposeCached("knight", wear, clip, f).SequenceEqual(rig.Compose("knight", wear, clip, f)) && rig.ComposeCached("knight", null, clip, f).SequenceEqual(rig.Compose("knight", null, clip, f)));
        check(same, "rig: a cached frame is the assembled frame");
        var again = rig.ComposeCached("knight", new Dictionary<string, string?> { ["token_main"] = null, ["token_torso"] = torso }, clip, 0);
        check(ReferenceEquals(again, rig.ComposeCached("knight", wear, clip, 0)) && !ReferenceEquals(again, rig.ComposeCached("ranger", wear, clip, 0)), "rig: the same clothes in any order share a frame, another look does not");
        var report = TheEnd.Runtime.GameBenchmark.RunVariations(rig, quick: true);
        check(report.Timings.Count == 7 && report.Sizes.Any(s => s.Measure == "разных домов среди всех" && s.Value >= 4) && report.Sizes.Any(s => s.Measure == "разных образов жителей" && s.Value >= 4), "rig: the variation benchmark runs: " + string.Join(", ", report.Sizes.Select(s => $"{s.Measure} {s.Value}")));
    }

    static void Package(string fixture, Action<bool, string> check)
    {
        var work = Path.Combine(Path.GetTempPath(), "theend-rig-" + Guid.NewGuid().ToString("N"));
        try
        {
            var packs = Path.Combine(work, "packs"); var pack = Path.Combine(packs, ChibiRig.PackFolder);
            Directory.CreateDirectory(pack);
            foreach (var name in new[] { "manifest.json", "animations-adult.json" }) File.Copy(Path.Combine(fixture, name), Path.Combine(pack, name));
            var library = new ComposerPackLibrary(packs);
            var rig = library.Rig!;
            var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aL1sAAAAASUVORK5CYII=");
            foreach (var path in rig.FilesFor(rig.Looks.Keys, rig.Modules.Keys).Where(p => p.EndsWith(".png", StringComparison.Ordinal)))
            {
                var file = library.RigFilePath(path);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllBytes(file, png);
            }
            check(library.CharacterMotionSets().Contains(("look:knight", rig.Looks["knight"].Name)), "rig: looks are offered as character looks");

            var repository = new TheEnd.Runtime.Foundation.ProjectRepository(Path.Combine(work, "projects"));
            var created = repository.Create(new() { Name = "Чиби", Width = 50, Depth = 50 }).Project;
            var art = repository.ImportMarker(created.Id, "npc");
            var punch = new TheEnd.Contracts.Foundation.AttackProfile { Damage = 1, Range = 1, ArcDegrees = 90, WindupMs = 0, ActiveMs = 1, RecoveryMs = 1 };
            TheEnd.Contracts.Foundation.CharacterDefinition Character(string id, string role, string look) => new() { Id = id, Name = id, Role = role, MaxHp = 10, Armor = 0, MoveSpeed = 1, AggroRadius = 0, RewardGold = 0, RewardXp = 0, Attack = punch, MotionSet = look };
            TheEnd.Contracts.Foundation.EditOperation Op(string type) => new() { Type = type, Name = null, Width = null, Depth = null, AssetId = null };
            var operations = new List<TheEnd.Contracts.Foundation.EditOperation>
            {
                Op("item.upsert") with { Item = Made.Iron }, Op("item.upsert") with { Item = new() { Id = "axe", Name = "Топор", Kind = "weapon", Composition = Made.OfIron, Price = 1, Attack = punch, VisualModuleId = "axes_fantasy_0" } },
                Op("character.upsert") with { Character = Character("hero", "player", "look:ranger") },
                Op("gameplay.set") with { Gameplay = new() { PlayerCharacterId = "hero", StartingGold = 0 } },
                Op("object.place") with { Placement = new() { Id = "spawn", AssetId = art.Id, SpaceId = "world-main", X = 5, Z = 5, Width = 1, Height = 1, Rotation = 0, Kind = "spawn" } }
            };
            void Apply(IEnumerable<TheEnd.Contracts.Foundation.EditOperation> list)
            {
                var current = repository.Open(created.Id).Project;
                var result = repository.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = created.Id, ExpectedRevision = current.Revision, Type = "editor.batch", Operations = [.. list] });
                if (!result.Result.Accepted) throw new InvalidDataException(result.Result.Diagnostics[0].Message);
            }
            Apply(operations);
            var sessions = new TheEnd.Runtime.Foundation.PackageSessions(repository, library);
            var package = sessions.Publish(created.Id, repository.Open(created.Id).Project.Revision);
            var paths = package.RigFiles.Select(f => f.Path).ToList();
            check(paths.Contains("chibi-rig-v1/manifest.json") && paths.Contains(rig.Looks["ranger"].Sheet) && paths.Contains("chibi-rig-v1/animations-adult.json") && paths.Any(p => p.EndsWith("axes_fantasy.png", StringComparison.Ordinal)),
                "rig: the package holds the pose data, the look's heads and the item's atlas");
            check(!paths.Contains(rig.Looks["knight"].Sheet), "rig: looks nobody uses stay out of the package");

            Apply(Enumerable.Range(0, 20).Select(i => Op("character.upsert") with { Character = Character("peasant-" + i, "neutral", "look:knight") }));
            var crowd = sessions.Publish(created.Id, repository.Open(created.Id).Project.Revision);
            Apply(Enumerable.Range(20, 80).Select(i => Op("character.upsert") with { Character = Character("peasant-" + i, "neutral", "look:knight") }));
            var bigger = sessions.Publish(created.Id, repository.Open(created.Id).Project.Revision);
            check(bigger.RigFiles.Count == crowd.RigFiles.Count && bigger.RigFiles.Select(f => f.Asset.Sha256).SequenceEqual(crowd.RigFiles.Select(f => f.Asset.Sha256)), "rig: a hundred copies of a look need the same files as twenty");

            Directory.Move(packs, packs + ".away");
            var withoutPack = new TheEnd.Runtime.Foundation.PackageSessions(repository, new ComposerPackLibrary(packs));
            var reloaded = withoutPack.LoadPackage(package.Id);
            var offline = withoutPack.LoadRig(reloaded);
            check(offline is not null && offline.Clip("adult", "walk") is not null && withoutPack.RigFile(reloaded, rig.Looks["ranger"].Sheet) is not null, "rig: the published package works with no pack folder");
            check(withoutPack.RigFile(reloaded, rig.Looks["knight"].Sheet) is null, "rig: a file outside the package is not found, not guessed");
            Directory.Move(packs + ".away", packs);

            var sheet = library.RigFilePath(rig.Looks["ranger"].Sheet);
            File.WriteAllBytes(sheet, [.. png, 0]);
            var redrawn = new TheEnd.Runtime.Foundation.PackageSessions(repository, new ComposerPackLibrary(packs)).Publish(created.Id, repository.Open(created.Id).Project.Revision);
            check(redrawn.Id != bigger.Id, "rig: redrawn art makes a new package");
        }
        finally { if (Directory.Exists(work)) Directory.Delete(work, true); }
    }
}
