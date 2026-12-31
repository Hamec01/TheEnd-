using System.Security.Cryptography;
using System.Text;
using TheEnd.Contracts.Foundation;

namespace TheEnd.Runtime.Foundation;

/// <summary>
/// How a project reaches the disk. Without <see cref="SavesBehind"/> every command is on disk when it returns. With it the command is done in
/// memory and one writer follows: several commands made meanwhile are written once, the newest state. The file is replaced whole, so whatever
/// happens to the computer it holds some whole revision, at worst a moment old.
/// </summary>
public sealed partial class ProjectRepository
{
    /// <summary>The editor does not wait for the disk after each edit. Whoever sets it calls <see cref="Flush"/> before leaving.</summary>
    public bool SavesBehind { get; init; }
    /// <summary>Something could not be written; called off the caller's thread. A failed write is tried again until it succeeds. True: the project on disk is another's now and has to be opened anew.</summary>
    public event Action<string, bool>? SaveTrouble;
    /// <summary>Written again after a trouble.</summary>
    public event Action? SaveRecovered;

    /// <summary>One state to write: the lists are its own, the projects in them never change.</summary>
    private sealed record SaveJob(ProjectDocument Project, HistoryStep[] Undo, HistoryStep[] Redo, EditorReceipt[] Receipts, bool Legacy, bool Copy);
    private readonly Dictionary<string, SaveJob> waiting = new(StringComparer.Ordinal); // the newest state of each project not yet on disk
    private readonly Dictionary<string, string> troubles = new(StringComparer.Ordinal);
    private static readonly TimeSpan TryAgain = TimeSpan.FromSeconds(1);
    private readonly Dictionary<string, int> refusals = new(StringComparer.Ordinal); // in a row
    private const int QuietRefusals = 12;
    private bool writerRuns;

    /// <summary>Called with the gate held. <paramref name="copy"/> also puts a recovery copy beside the project.</summary>
    private void Persist(WorkingStore store, bool copy = false)
    {
        TrimOldest(store.Undo, MaxUndoSnapshots); TrimOldest(store.Redo, MaxUndoSnapshots); TrimOldest(store.Receipts, MaxCommandReceipts);
        var id = store.Project.Id;
        var job = new SaveJob(store.Project, [.. store.Undo], [.. store.Redo], [.. store.Receipts], legacyProjects.Contains(id), copy || store.Project.Revision > 0 && store.Project.Revision % RecoveryEveryRevisions == 0);
        if (!SavesBehind) { var kept = Write(job, null); stores[id] = Written(job, kept, store); return; }
        // A state that was never written may have been due a copy: the newest one gets it.
        if (waiting.TryGetValue(id, out var older) && older.Copy) job = job with { Copy = true };
        waiting[id] = job; stores[id] = stores.TryGetValue(id, out var known) ? (known.Ticks, known.Length, store) : (0, 0, store);
        if (!writerRuns) { writerRuns = true; _ = Task.Run(WriteWaiting); }
        Monitor.PulseAll(gate);
    }

    private void WriteWaiting()
    {
        while (true)
        {
            SaveJob job; (long Ticks, long Length) disk;
            lock (gate)
            {
                // A project in trouble lets the others go first.
                if (waiting.Values.OrderBy(j => troubles.ContainsKey(j.Project.Id)).FirstOrDefault() is not { } next) { writerRuns = false; Monitor.PulseAll(gate); return; }
                job = next; var known = stores[job.Project.Id]; disk = (known.Ticks, known.Length);
            }
            var id = job.Project.Id; string? trouble = null; var recovered = false; var wait = false; var another = false;
            try
            {
                var kept = Write(job, disk);
                lock (gate)
                {
                    stores[id] = Written(job, kept, stores[id].Store);
                    if (ReferenceEquals(waiting.GetValueOrDefault(id), job)) waiting.Remove(id);
                    recovered = troubles.Remove(id); refusals.Remove(id); Monitor.PulseAll(gate);
                }
            }
            catch (ChangedOutside)
            {
                // Another program wrote the project meanwhile. Its file stays, what was made here goes beside it, and nothing is lost on either side.
                lock (gate) { job = waiting[id]; }
                try
                {
                    WriteCopy(job.Project, "r{0:D10}-aside.json");
                    lock (gate) { if (ReferenceEquals(waiting.GetValueOrDefault(id), job)) { waiting.Remove(id); stores.Remove(id); troubles.Remove(id); refusals.Remove(id); } Monitor.PulseAll(gate); }
                    another = true; trouble = "Проект на диске изменила другая программа. Открыта её версия, ваши последние правки лежат в снимках панели «История».";
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { trouble = Troubled(id, e); wait = true; }
            }
            // An antivirus or an indexer holds a fresh file for a moment: that passes by itself and is not worth a word.
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && Passing(id)) { Thread.Sleep(100); }
            // Whatever it is, the author hears of it and the state stays in memory: a writer that dies silently would lose the work.
            catch (Exception e) { trouble = Troubled(id, e); wait = true; }
            if (trouble is not null) SaveTrouble?.Invoke(trouble, another);
            if (recovered) SaveRecovered?.Invoke();
            if (wait) Thread.Sleep(TryAgain);
        }
    }
    private bool Passing(string id) { lock (gate) return !troubles.ContainsKey(id) && (refusals[id] = refusals.GetValueOrDefault(id) + 1) <= QuietRefusals; }
    /// <summary>Remembers the trouble; the words for the author, or null when they were said already.</summary>
    private string? Troubled(string id, Exception e)
    {
        lock (gate) { var first = !troubles.ContainsKey(id); troubles[id] = e.Message; Monitor.PulseAll(gate); return first ? "Не записано на диск, пробую снова: " + e.Message : null; }
    }
    /// <summary>
    /// Waits until everything (or one project) is on disk. Throws <see cref="IOException"/> when the disk refuses or it takes too long; the state then
    /// stays in memory and is still being tried.
    /// </summary>
    public void Flush(string? id = null, TimeSpan? limit = null)
    {
        var until = DateTime.UtcNow + (limit ?? TimeSpan.FromSeconds(30));
        lock (gate)
            while (id is null ? waiting.Count > 0 : waiting.ContainsKey(id))
            {
                if (troubles.Where(t => id is null || t.Key == id).Select(t => t.Value).FirstOrDefault() is { } trouble) throw new IOException(trouble);
                var left = until - DateTime.UtcNow; if (left <= TimeSpan.Zero || !Monitor.Wait(gate, left)) throw new IOException("Диск не отвечает.");
            }
    }

    private sealed class ChangedOutside : Exception;
    /// <summary>The files of one state: first the steps of Undo, then the project that names them. Returns the names. Touches nothing the gate guards.</summary>
    private HashSet<string> Write(SaveJob job, (long Ticks, long Length)? disk)
    {
        var id = job.Project.Id; var history = Path.Combine(DirectoryFor(id), "history"); Directory.CreateDirectory(history);
        string Named(HistoryStep step)
        {
            if (step.Hash is not null) return step.Hash;
            var bytes = Encoding.UTF8.GetBytes(ContractJson.Write(step.Project!));
            var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
            var path = Path.Combine(history, hash + ".json");
            if (!File.Exists(path)) AtomicJsonFile.WriteBytes(path, bytes);
            return step.Hash = hash;
        }
        var file = new ProjectStoreFile(2, job.Project, job.Undo.Select(Named).ToList(), job.Redo.Select(Named).ToList(), [.. job.Receipts]);
        var storePath = StorePath(id);
        if (job.Legacy && File.Exists(storePath) && !File.Exists(storePath + ".legacy-backup")) File.Copy(storePath, storePath + ".legacy-backup");
        AtomicJsonFile.Write(storePath, ContractJson.Write(file), () =>
        {
            if (disk is not { Ticks: > 0 } known) return;
            var now = new FileInfo(storePath); if (now.Exists && (now.LastWriteTimeUtc.Ticks, now.Length) != known) throw new ChangedOutside();
        });
        if (job.Copy) try { WriteCopy(job.Project, "r{0:D10}.json"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // A copy that failed must not fail the author's command.
        return file.UndoSnapshots.Concat(file.RedoSnapshots).ToHashSet(StringComparer.Ordinal);
    }
    /// <summary>What is known once a state is on disk. Called with the gate held.</summary>
    private (long Ticks, long Length, WorkingStore Store) Written(SaveJob job, HashSet<string> kept, WorkingStore store)
    {
        var id = job.Project.Id; if (job.Legacy) legacyProjects.Remove(id);
        foreach (var far in job.Undo.SkipLast(StepsInMemory).Concat(job.Redo.SkipLast(StepsInMemory))) far.Project = null; // safely on disk by now
        // A step that left Undo can never be reached again: its file goes, after the project that no longer names it is safely written.
        if (keptHistory.TryGetValue(id, out var before))
            foreach (var gone in before.Where(hash => !kept.Contains(hash)))
                try { File.Delete(Path.Combine(DirectoryFor(id), "history", gone + ".json")); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        keptHistory[id] = kept;
        var file = new FileInfo(StorePath(id));
        return (file.LastWriteTimeUtc.Ticks, file.Length, store);
    }
    /// <summary>A copy of the project beside it, every few steps and on each Save. It never replaces the project.</summary>
    private void WriteCopy(ProjectDocument project, string name)
    {
        var directory = Path.Combine(DirectoryFor(project.Id), "recovery"); Directory.CreateDirectory(directory);
        AtomicJsonFile.Write(Path.Combine(directory, string.Format(System.Globalization.CultureInfo.InvariantCulture, name, project.Revision)), ContractJson.Write(project));
        foreach (var old in Directory.GetFiles(directory, "r*.json").Order(StringComparer.Ordinal).SkipLast(RecoveryKept)) File.Delete(old);
    }
}
