using System.Diagnostics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.Runtime;

public sealed record EditorMeasure(string Action, int Objects, int Touched, int Samples, double P50Ms, double P95Ms, double P99Ms, double MaxMs);
public sealed record EditorBenchmarkReport(string Machine, DateTime When, long HistoryBytesPerStep, List<EditorMeasure> Measures);

/// <summary>The editor's actions on the data path, without a window: what one command costs at each size of a world. Measures, never asserts: limits are decided from these numbers.</summary>
public static class EditorBenchmark
{
    private static EditOperation Op(string type) => new() { Type = type, Name = null, Width = null, Depth = null, AssetId = null };

    public static EditorBenchmarkReport Run(int[] sizes, bool quick)
    {
        var measures = new List<EditorMeasure>(); long historyBytes = 0;
        foreach (var size in sizes)
        {
            var root = Path.Combine(Path.GetTempPath(), "theend-editor-bench-" + Guid.NewGuid().ToString("N"));
            try
            {
                var repository = new ProjectRepository(root);
                var id = repository.Create(new() { Name = "Замер", Width = 2000, Depth = 2000 }).Project.Id;
                var art = repository.ImportMarker(id, "npc");
                EditResponse Command(string type, IEnumerable<EditOperation> operations) => repository.Apply(new() { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = id, ExpectedRevision = repository.Open(id).Project.Revision, Type = type, Operations = [.. operations] });
                var side = (int)Math.Ceiling(Math.Sqrt(size));
                Command("editor.batch", Enumerable.Range(0, size).Select(i => Op("object.place") with { Placement = new WorldPlacement { Id = $"o{i}", AssetId = art.Id, SpaceId = "world-main", X = 10 + i % side * 3, Z = 10 + i / side * 3, Width = 2, Height = 2, Rotation = 0, Kind = "object", Name = "Объект " + i } }));
                void Measure(string action, int touched, int samples, Action run)
                {
                    var times = new List<double>();
                    for (var i = 0; i < samples; i++) { var clock = Stopwatch.GetTimestamp(); run(); times.Add(Stopwatch.GetElapsedTime(clock).TotalMilliseconds); }
                    times.Sort();
                    double At(double q) => times[Math.Min(times.Count - 1, (int)(times.Count * q))];
                    measures.Add(new(action, size, touched, samples, At(.5), At(.95), At(.99), times[^1]));
                }
                var n = quick ? 5 : 20;
                ProjectDocument Doc() => repository.Open(id).Project;
                var flip = 1.0;
                EditOperation[] Move(int count) { var d = Doc(); flip = -flip; return [.. d.Placements.Take(count).Select(p => Op("object.transform") with { Placement = GroupEdits.Apply(p, new("move", Dx: flip)) })]; }
                Measure("открыть проект (новый процесс)", size, Math.Max(3, n / 4), () => new ProjectRepository(root).Open(id));
                Measure("сдвинуть 1 объект", 1, n, () => Command("editor.batch", Move(1)));
                Measure("сдвинуть 20 объектов", Math.Min(20, size), n, () => Command("editor.batch", Move(20)));
                var many = Math.Min(1000, size);
                Measure($"сдвинуть {many} объектов", many, Math.Max(3, n / 4), () => Command("editor.batch", Move(many)));
                Measure("отменить и повторить", 1, Math.Max(3, n / 2), () => { Command("editor.undo", []); Command("editor.redo", []); });
                var library = new ComposerPackLibrary(ComposerPackLibrary.DefaultRoot());
                Measure("собрать картину карты", size, n, () => { var d = Doc(); SceneStructure.Apply(WorldLawCommand.LayGround(repository.BuildPresentation(id, 0), d, library), SceneStructure.View(d)); });
                var list = repository.BuildPresentation(id, 0).Sprites;
                Measure("рамка по всему миру", size, n, () => GroupEdits.InRectangle(list, 0, 0, 2000, 2000));
                var clip = GroupEdits.Copy(Doc().Placements.Take(many));
                Measure($"вставить {many} объектов", many, Math.Max(3, n / 4), () => { var d = Doc(); var (placed, _) = GroupEdits.Paste(clip, d, (500, 500), () => "c" + Guid.NewGuid().ToString("N")); Command("editor.batch", placed.Select(p => Op("object.place") with { Placement = p })); Command("editor.undo", []); });
                var path = new (double, double)[] { (0, 0), (1500, 1500) };
                Measure("расчёт штриха кисти, 2000 объектов", 2000, n, () => SmartBrush.Generate(path, [new(3, 3), new(2, 1.5), new(1, 1)], new(.5, 2, 1, 1.5, false, 5, .1, true, 42), 2000, 2000));
                historyBytes = Math.Max(historyBytes, new FileInfo(Path.Combine(repository.DirectoryFor(id), "project.json")).Length);
                var historyFolder = Path.Combine(repository.DirectoryFor(id), "history");
                if (size == sizes[^1] && Directory.Exists(historyFolder)) historyBytes = Directory.GetFiles(historyFolder).Select(f => new FileInfo(f).Length).DefaultIfEmpty(0).Max();
            }
            finally { try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch (IOException) { } }
        }
        return new(Environment.MachineName.Length > 0 ? $"{Environment.ProcessorCount} логических ядер" : "", DateTime.UtcNow, historyBytes, measures);
    }
}
