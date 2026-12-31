using System.Diagnostics;
using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;

/// <summary>The editor does not wait for the disk after an edit (<see cref="ProjectRepository.SavesBehind"/>): nothing may be lost by that.</summary>
static class SavingChecks
{
    public static void Run(Action<bool, string> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "theend-saving-" + Guid.NewGuid().ToString("N"));
        try
        {
            var repo = new ProjectRepository(root) { SavesBehind = true }; var said = new List<(string Text, bool Another)>(); var well = 0;
            repo.SaveTrouble += (text, another) => { lock (said) said.Add((text, another)); }; repo.SaveRecovered += () => Interlocked.Increment(ref well);
            var now = repo.Create(new() { Name = "Запись", Width = 200, Depth = 200 }).Project; var id = now.Id; var file = Path.Combine(repo.DirectoryFor(id), "project.json");
            ProjectDocument Disk() => new ProjectRepository(root).Open(id).Project;
            check(File.Exists(file), "Запись: новый проект сразу на диске");
            var n = 0;
            EditResponse Send(string type, params EditOperation[] operations) { var r = repo.Apply(new() { ProtocolVersion = 1, CommandId = "c-" + Guid.NewGuid().ToString("N"), ProjectId = id, ExpectedRevision = now.Revision, Type = type, Operations = [.. operations] }); now = r.Snapshot.Project; return r; }
            EditOperation Stroke() => new() { Type = "terrain.paint", Name = null, Width = null, Depth = null, AssetId = null, TerrainStroke = new() { Id = "s-" + n++, SpaceId = now.Spaces[0].Id, Material = "road", Radius = 2, Points = [new() { X = 5 + n, Z = 5 }, new() { X = 9 + n, Z = 9 }], Passability = "road", SpeedMultiplier = 1.25 } };
            for (var i = 0; i < 70; i++) Send("editor.batch", Stroke());
            check(now.TerrainStrokes.Count == 70 && repo.Open(id).Project.Revision == 70, "Запись: правки видны сразу, не дожидаясь диска");
            repo.Flush(); var read = Disk();
            check(read.Revision == 70 && read.TerrainStrokes.Count == 70, "Запись: после ожидания на диске последняя правка");
            var again = new ProjectRepository(root); var snap = again.Open(id); var steps = 0;
            while (snap.CanUndo) { var r = again.Apply(new() { ProtocolVersion = 1, CommandId = "u-" + steps++, ProjectId = id, ExpectedRevision = snap.Project.Revision, Type = "editor.undo", Operations = [] }); if (!r.Result.Accepted) break; snap = r.Snapshot; }
            check(steps == 50 && snap.Project.TerrainStrokes.Count == 20 && again.LostHistorySnapshots(id) == 0, "Запись: все пятьдесят шагов отмены целы и после быстрых правок");
            check(Directory.GetFiles(Path.Combine(repo.DirectoryFor(id), "history")).Length <= 52 && Directory.GetFiles(repo.DirectoryFor(id), "*.tmp").Length == 0, "Запись: лишних файлов не остаётся");
            now = repo.Open(id).Project; check(now.Revision == snap.Project.Revision, "Запись: чужая правка подхватывается, когда своих в очереди нет");
            // Edits and steps back mixed, faster than the disk.
            for (var i = 0; i < 40; i++) { Send("editor.batch", Stroke()); if (i % 3 == 2) Send("editor.undo"); if (i % 9 == 8) Send("editor.redo"); }
            var want = ContractJson.Write(now); repo.Flush(); check(ContractJson.Write(Disk()) == want, "Запись: правки вперемешку с отменой доходят до диска точно");

            // Somebody holds the file for a moment, as an antivirus does.
            using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None)) { Send("editor.batch", Stroke()); Thread.Sleep(300); }
            repo.Flush(); check(Disk().Revision == now.Revision && said.Count == 0, "Запись: файл, занятый на миг, дописан без тревоги");

            // The disk refuses: the file is held by somebody.
            using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                var clock = Stopwatch.StartNew(); Send("editor.batch", Stroke()); var refused = false; try { repo.Flush(limit: TimeSpan.FromSeconds(8)); } catch (IOException) { refused = true; }
                check(refused && now.TerrainStrokes[^1].Id == "s-" + (n - 1) && repo.Open(id).Project.Revision == now.Revision, "Запись: занятый файл не отнимает правку, а ожидание честно говорит об отказе");
                Send("editor.batch", Stroke());
            }
            for (var i = 0; i < 80 && Volatile.Read(ref well) == 0; i++) Thread.Sleep(50);
            repo.Flush(); check(Disk().Revision == now.Revision && well == 1 && said.Count == 1 && !said[0].Another, "Запись: как только файл свободен, всё дописано само, сказано один раз");

            // Another program writes the project while an edit is on its way.
            var mine = now.Revision;
            using (var held = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Send("editor.batch", Stroke()); for (var i = 0; i < 80; i++) { lock (said) if (said.Count == 2) break; Thread.Sleep(50); }
                held.Seek(0, SeekOrigin.End); held.Write("\n\n"u8);
            }
            var theirs = File.ReadAllBytes(file); for (var i = 0; i < 80; i++) { lock (said) if (said.Any(s => s.Another)) break; Thread.Sleep(50); }
            check(said.Count(s => s.Another) == 1 && File.ReadAllBytes(file).SequenceEqual(theirs) && repo.Open(id).Project.Revision == mine, "Запись: файл, изменённый другой программой, не затёрт");
            check(repo.Recoveries(id).Any(p => p.Revision == mine + 1 && p.File.EndsWith("-aside.json", StringComparison.Ordinal)), "Запись: свои правки при этом лежат в снимках");

            now = repo.Open(id).Project; var saved = repo.Save(id, now.Revision); check(File.Exists(Path.Combine(repo.DirectoryFor(id), "recovery", $"r{saved.Project.Revision:D10}.json")), "Запись: «Сохранить» дожидается диска и кладёт снимок");
        }
        finally { try { Directory.Delete(root, true); } catch (IOException) { } }
    }
}
