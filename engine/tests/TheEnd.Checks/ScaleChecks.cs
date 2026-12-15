using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Library;

/// <summary>Heights by chibi: a door a little taller than a chibi, a tree taller than a one-storey house; the table lives in the project.</summary>
static class ScaleChecks
{
    static EditOperation Op(string type) => new() { Type = type, Name = null, Width = null, Depth = null, AssetId = null };
    static LibraryEntry Entry(string id, string category, string group, double height, double aspect = 1.5) =>
        new() { Id = id, Name = id, Pack = "test", Category = category, Group = group, WorldWidth = height / aspect, Aspect = aspect, CollisionRadius = 0, PivotX = .5, PivotY = 1, Height = height };

    public static void Run(Action<bool, string> check)
    {
        var tree = Entry("elm", "environment", "trees", 5.6); var cottage = Entry("cottage", "building", "buildings", 10);
        var manor = Entry("manor", "building", "buildings", 15); var guild = Entry("guild", "building", "civic", 19);
        var rock = Entry("rock", "environment", "props", 1); var road = Entry("road", "surface", "roads", .5);

        check(ChibiScale.Problems(null).Count == 0, "scale: the default table keeps its own rules");
        check(ChibiScale.DefaultClass(tree) == ChibiScale.Tree && ChibiScale.DefaultClass(cottage) is null && ChibiScale.DefaultClass(guild) is null
            && ChibiScale.DefaultClass(rock) is null && ChibiScale.DefaultClass(road) is null,
            "scale: trees get the table by default; buildings keep the artist's height until a door or class is given; rocks and surfaces keep the world law");
        var sizedTree = ChibiScale.Sized(tree, null);
        var oneStorey = ChibiScale.Classes(null).Single(c => c.Id == ChibiScale.House).Chibi;
        check(Math.Abs(sizedTree.Height!.Value - 7 * WorldLaw.ChibiHeight) < 1e-9 && Math.Abs(sizedTree.WorldWidth - sizedTree.Height.Value / tree.Aspect) < 1e-9 && 7 > oneStorey,
            $"scale: a tree is 7 chibi ({sizedTree.Height:0.00} m), taller than a one-storey house ({oneStorey} chibi), width from the picture's proportion");
        check(ReferenceEquals(ChibiScale.Sized(rock, null), rock) && ReferenceEquals(ChibiScale.Sized(cottage, null), cottage), "scale: an asset without a class keeps its size");
        var sizedTreeCollider = ComposerPackLibrary.FootprintFor(tree, sizedTree.WorldWidth)!.Radius;
        check(Math.Abs(sizedTree.CollisionRadius - sizedTreeCollider) < 1e-9, "scale: the collider follows the new width");

        var root = Path.Combine(Path.GetTempPath(), "theend-scale-" + Guid.NewGuid().ToString("N"));
        try
        {
            var repository = new ProjectRepository(root);
            var id = repository.Create(new() { Name = "Масштаб", Width = 100, Depth = 100 }).Project.Id;
            ProjectDocument Now() => repository.Open(id).Project;
            EditResponse Command(params EditOperation[] operations) => repository.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = id,
                ExpectedRevision = Now().Revision, Type = "editor.batch", Operations = [.. operations] });
            bool Refused(Func<EditResponse> act) { try { return !act().Result.Accepted; } catch (InvalidDataException) { return true; } }

            // The author lowers trees below the house: saved (it is the author's table), but the rule speaks up.
            var lowTrees = ChibiScale.WithClass(Now(), ChibiScale.Tree, 2);
            check(Command(Op("scale.set") with { WorldScale = lowTrees }).Result.Accepted && ChibiScale.Problems(Now()).Any(p => p.Contains("выше")),
                "scale: a table with trees below houses is saved and the rule says what is wrong");
            check(Math.Abs(ChibiScale.Sized(tree, Now()).Height!.Value - 2 * WorldLaw.ChibiHeight) < 1e-9, "scale: the project's number wins over the default");
            // One asset gets its own class; another keeps the law of its pack.
            var assigned = ChibiScale.Assign(Now() with { WorldScale = ChibiScale.WithClass(Now(), ChibiScale.Tree, 7) }, "cottage", ChibiScale.Hall, null);
            assigned = ChibiScale.Assign(Now() with { WorldScale = assigned }, "manor", "", null);
            check(Command(Op("scale.set") with { WorldScale = assigned }).Result.Accepted, "scale: classes per asset saved");
            var now = Now();
            check(ChibiScale.ClassOf(cottage, now) == ChibiScale.Hall && Math.Abs(ChibiScale.Sized(cottage, now).Height!.Value - 8.5 * WorldLaw.ChibiHeight) < 1e-9
                && ChibiScale.ClassOf(manor, now) is null && ChibiScale.Problems(now).Count == 0,
                "scale: the author's class decides; «по закону пака» keeps the pack's height");
            check(Refused(() => Command(Op("scale.set") with { WorldScale = ChibiScale.Assign(Now(), "rock", "castle", null) })), "scale: a class that is not in the table is refused");
            check(Refused(() => Command(Op("scale.set") with { WorldScale = ChibiScale.Assign(Now(), "rock", ChibiScale.DoorId, null) })), "scale: the door row is a measure, not a class for an asset");
            // The door mark: the top of the door at a fifth of the picture makes the house as tall as five doors.
            check(Command(Op("scale.set") with { WorldScale = ChibiScale.Assign(Now(), "manor", null, null, .2) }).Result.Accepted, "scale: a door mark is saved");
            var doorHouse = ChibiScale.Sized(manor, Now());
            check(Math.Abs(doorHouse.Height!.Value - ChibiScale.Door(Now()) / .2 * WorldLaw.ChibiHeight) < 1e-9 && Math.Abs(doorHouse.Height.Value * .2 / WorldLaw.ChibiHeight - 1.2) < 1e-9,
                $"scale: by its door the house is {doorHouse.Height:0.0} m and its door {ChibiScale.Door(Now()):0.0} chibi — a chibi passes under it");
            check(Command(Op("scale.set") with { WorldScale = ChibiScale.WithClass(Now(), ChibiScale.DoorId, 1.3) }).Result.Accepted
                && Math.Abs(ChibiScale.Sized(manor, Now()).Height!.Value - 1.3 / .2 * WorldLaw.ChibiHeight) < 1e-9, "scale: a taller door in the table grows every marked house");
            check(Refused(() => Command(Op("scale.set") with { WorldScale = ChibiScale.Assign(Now(), "manor", null, null, 0) })), "scale: a door at the very bottom is refused");
            check(Command(Op("scale.set") with { WorldScale = ChibiScale.WithClass(Now(), ChibiScale.DoorId, .9) }).Result.Accepted && ChibiScale.Problems(Now()).Any(p => p.Contains("проходить")),
                "scale: a door lower than a chibi is named as a problem");
            Command(Op("scale.set") with { WorldScale = ChibiScale.WithClass(Now(), ChibiScale.DoorId, 1.2) });
            check(Refused(() => Command(Op("scale.set") with { WorldScale = new() { Classes = [new() { Id = "x", Name = "X", Chibi = 1 }, new() { Id = "x", Name = "Y", Chibi = 2 }], Assignments = [] } })),
                "scale: repeated classes are refused");
            check(Refused(() => Command(Op("scale.set") with { WorldScale = ChibiScale.WithClass(Now(), ChibiScale.Bush, 0) })), "scale: a zero height is refused");
            check(Refused(() => Command(Op("scale.set"))), "scale: scale.set without a table is refused");
            // A fresh repository reads the same table from disk.
            var before = Now().WorldScale!.Assignments.Count;
            check(new ProjectRepository(root).Open(id).Project.WorldScale!.Assignments.Count == before && ChibiScale.ClassOf(cottage, new ProjectRepository(root).Open(id).Project) == ChibiScale.Hall,
                "scale: the table survives a reopen");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
