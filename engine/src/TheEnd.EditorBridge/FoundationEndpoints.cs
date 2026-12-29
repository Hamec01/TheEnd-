using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Gameplay;

namespace TheEnd.EditorBridge;

public static class FoundationEndpoints
{
    public static void Map(WebApplication app)
    {
        var repository = app.Services.GetRequiredService<ProjectRepository>();
        var sessions = app.Services.GetRequiredService<PackageSessions>();
        IResult Guard(Func<object> action)
        {
            try { return Results.Json(action(), ContractJson.Options); }
            catch (Exception e) when (e is InvalidDataException or System.Text.Json.JsonException or FormatException or IOException or UnauthorizedAccessException or KeyNotFoundException or OverflowException)
            {
                var missing = e is FileNotFoundException or DirectoryNotFoundException or KeyNotFoundException;
                var storage = e is IOException or UnauthorizedAccessException && !missing;
                var diagnostic = new Diagnostic { Code = missing ? "source.not_found" : storage ? "storage.write_or_read_failed" : "contract.invalid", Path = "$", Message =
                    storage ? "Ошибка чтения/записи. Предыдущий файл сохранён; проверьте доступ и свободное место." : missing ? "Проект, пакет или сохранение не найдено." : e.Message };
                return Results.Json(diagnostic, ContractJson.Options, statusCode: missing ? 404 : storage ? 500 : 400);
            }
        }
        async Task<IResult> Body<T>(HttpRequest request, Func<T, object> action)
        {
            using var reader = new StreamReader(request.Body);
            var json = await reader.ReadToEndAsync();
            return Guard(() => action(ContractJson.Read<T>(json)));
        }
        app.MapGet("/api/foundation/handshake", () => new Handshake { ProtocolVersion = 1, ProjectSchemaVersion = 1, PackageSchemaVersion = 1,
            SaveSchemaVersion = 1, RulesVersion = GameVersions.Rules, Capabilities = ["project.create", "project.open", "project.save", "project.rename", "world.resize", "world.reference", "composer.package.import", "editor.batch", "editor.undo", "editor.redo", "package.publish", "session.play", "session.save", "session.load", "session.rebase", "session.input", "gameplay.definitions", "gameplay.diagnostics", "library.disk"] });
        app.MapGet("/api/foundation/projects", () => Guard(() => repository.List()));
        app.MapPost("/api/foundation/projects/{id}/composer-import", async (string id, long revision, string sourceProjectId, string sourceKind, string sourceAssetId, string sourceRevision, HttpRequest request) =>
        {
            const long limit = 128 * 1024 * 1024;
            if (request.ContentLength > limit) return Results.Json(new Diagnostic { Code = "composer.package_too_large", Path = "package", Message = "Пакет Composer должен быть не больше 128 МБ." }, statusCode: 413);
            var feature = request.HttpContext.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
            if (feature is { IsReadOnly: false }) feature.MaxRequestBodySize = limit;
            try
            {
                using var bytes = new MemoryStream(); await request.Body.CopyToAsync(bytes);
                return Guard(() => repository.ImportComposerPackage(id, revision, sourceProjectId, sourceKind, sourceAssetId, sourceRevision, bytes.ToArray()));
            }
            catch (BadHttpRequestException) { return Results.Json(new Diagnostic { Code = "composer.package_too_large", Path = "package", Message = "Пакет Composer должен быть не больше 128 МБ." }, statusCode: 413); }
        });
        app.MapPost("/api/foundation/projects", (HttpRequest request) => Body<NewProjectRequest>(request, repository.Create));
        app.MapGet("/api/foundation/projects/{id}", (string id) => Guard(() => repository.Open(id)));
        app.MapGet("/api/foundation/projects/{id}/draw-list", (string id, int previewActors) => Guard(() => ProjectPresentation.Build(repository.Open(id).Project, previewActors)));
        app.MapPost("/api/foundation/projects/{id}/save", (string id, long revision) => Guard(() => repository.Save(id, revision)));
        app.MapPost("/api/foundation/commands", (HttpRequest request) => Body<EditorCommand>(request, repository.Apply));
        // A drawn map of the ground (or of forests and mountains) as its file; the command world.groundMap or world.coverMap then puts it under the world.
        app.MapPost("/api/foundation/projects/{id}/land-map", async (string id, bool covers, HttpRequest request) =>
        {
            using var bytes = new MemoryStream(); await request.Body.CopyToAsync(bytes);
            return Guard(() => { var map = TheEnd.Runtime.Library.GroundMap.FromFile(bytes.ToArray()); return covers ? repository.ImportCoverMap(id, map) : repository.ImportGroundMap(id, map); });
        });
        app.MapPost("/api/foundation/projects/{id}/reference", async (string id, HttpRequest request) =>
        {
            const long limit = 64 * 1024 * 1024;
            if (request.ContentLength > limit) return Results.Json(new Diagnostic { Code = "asset.too_large", Path = "reference", Message = "Подложка должна быть не больше 64 МБ." }, statusCode: 413);
            var feature = request.HttpContext.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
            if (feature is { IsReadOnly: false }) feature.MaxRequestBodySize = limit;
            try
            {
                using var bytes = new MemoryStream(); await request.Body.CopyToAsync(bytes);
                return Guard(() => repository.ImportReference(id, bytes.ToArray()));
            }
            catch (BadHttpRequestException) { return Results.Json(new Diagnostic { Code = "asset.too_large", Path = "reference", Message = "Подложка должна быть не больше 64 МБ." }, statusCode: 413); }
        });
        app.MapGet("/api/foundation/projects/{id}/reference", (string id) =>
        {
            try
            {
                var p = repository.Open(id).Project;
                var asset = p.Assets.Single(a => a.Id == p.Spaces[0].ReferenceAssetId);
                return Results.File(Path.Combine(repository.DirectoryFor(id), asset.Uri), asset.MediaType);
            }
            catch (Exception e) when (e is InvalidOperationException or IOException or InvalidDataException) { return Results.NotFound(); }
        });
        app.MapPost("/api/foundation/projects/{id}/publish", (string id, long revision) => Guard(() => sessions.Publish(id, revision)));
        app.MapGet("/api/foundation/projects/{id}/assets/{assetId}", (string id, string assetId) =>
        {
            try
            {
                var p = repository.Open(id).Project;
                var asset = p.Assets.Single(a => a.Id == assetId);
                return Results.File(Path.Combine(repository.DirectoryFor(id), asset.Uri), asset.MediaType);
            }
            catch (Exception e) when (e is InvalidOperationException or IOException or InvalidDataException) { return Results.NotFound(); }
        });
        app.MapGet("/api/foundation/saves", () => Guard(() => sessions.ListSaves()));
        app.MapPost("/api/foundation/packages/{id}/play", (string id, double? x, double? z) => Guard(() => sessions.Play(id, x is { } px && z is { } pz ? (px, pz) : null)));
        app.MapGet("/api/foundation/sessions/{id}", (string id) => Guard(() => sessions.Snapshot(id)));
        app.MapPost("/api/foundation/sessions/{id}/pause", (string id, bool paused) => Guard(() => sessions.Pause(id, paused)));
        app.MapPost("/api/foundation/sessions/{id}/save", (string id) => Guard(() => sessions.Save(id)));
        app.MapPost("/api/foundation/saves/{id}/load", (string id, string packageId) => Guard(() => sessions.Restore(id, packageId)));
        app.MapPost("/api/foundation/saves/{id}/rebase", (string id, string packageId) => Guard(() => sessions.RebaseSave(id, packageId)));
        app.MapPost("/api/foundation/sessions/{id}/input", (string id, HttpRequest request) => Body<PlayerInput>(request, input => sessions.Input(id, input)));
        app.MapGet("/api/foundation/projects/{id}/gameplay-diagnostics", (string id) => Guard(() => GameplayRules.Diagnose(repository.Open(id).Project)));
        app.MapPost("/api/foundation/projects/{id}/marker-asset", (string id, string kind) => Guard(() => repository.ImportMarker(id, kind)));
        app.MapPost("/api/foundation/sessions/{id}/stop", (string id) => Guard(() => { var state = sessions.Pause(id, true); sessions.Stop(id); return state; }));
    }
}

public sealed class FoundationClock(PackageSessions sessions) : IHostedService, IDisposable
{
    /// <summary>The steady clock steps and frames are measured by, seconds.</summary>
    public static double Now => System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;
    private readonly ManualResetEventSlim stop = new();
    private Thread? thread;
    public Task StartAsync(CancellationToken cancellationToken)
    {
        // Its own thread, before ordinary work: a step that waits its turn in a busy pool is a blow that lands late.
        thread = new(Run) { IsBackground = true, Name = "TheEnd game clock", Priority = ThreadPriority.Highest };
        thread.Start(); return Task.CompletedTask;
    }
    public Task StopAsync(CancellationToken cancellationToken) { stop.Set(); return Task.CompletedTask; }
    public void Dispose() { stop.Set(); thread?.Join(500); }
    private void Run()
    {
        using var timer = new PreciseTimer();
        var next = Now;
        while (!stop.IsSet)
        {
            if (!sessions.Running) { stop.Wait(20); next = Now + GameWorld.PartSeconds; continue; }
            if (sessions.Waiting) { var at = Now; sessions.TickPart(at, at); timer.Wait(.004); next = Now + GameWorld.PartSeconds; continue; }
            var left = next - Now;
            if (left > 0) { timer.Wait(left); continue; }
            // A short stall is caught up; a long one (sleep, debugger) is dropped, so game time never jumps.
            if (left < -.5) next = Now;
            sessions.TickPart(next, Now);
            next += GameWorld.PartSeconds;
        }
    }
}

/// <summary>Waits a few milliseconds and means it. The usual Windows timer wakes only every 15.6 ms, which is a whole step of the game.</summary>
public sealed class PreciseTimer : IDisposable
{
    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] private static extern IntPtr CreateWaitableTimerExW(IntPtr attributes, string? name, uint flags, uint access);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern bool SetWaitableTimer(IntPtr timer, in long due, int period, IntPtr routine, IntPtr argument, bool resume);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    private const uint HighResolution = 2, AllAccess = 0x1F0003;
    private readonly IntPtr timer = OperatingSystem.IsWindows() ? CreateWaitableTimerExW(IntPtr.Zero, null, HighResolution, AllAccess) : IntPtr.Zero;
    public void Wait(double seconds)
    {
        if (timer != IntPtr.Zero && SetWaitableTimer(timer, -Math.Max(1, (long)(seconds * 1e7)), 0, IntPtr.Zero, IntPtr.Zero, false)) _ = WaitForSingleObject(timer, 100);
        else Thread.Sleep(Math.Max(1, (int)(seconds * 1000)));
    }
    public void Dispose() { if (timer != IntPtr.Zero) CloseHandle(timer); }
}
