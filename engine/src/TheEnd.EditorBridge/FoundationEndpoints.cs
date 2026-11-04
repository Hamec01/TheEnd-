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
        app.MapPost("/api/foundation/packages/{id}/play", (string id) => Guard(() => sessions.Play(id)));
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

public sealed class FoundationClock(PackageSessions sessions) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(GameWorld.TickSeconds));
        var clock = new TheEnd.Runtime.FixedStepClock(GameWorld.TickSeconds, maxStepsPerAdvance: 15);
        var last = System.Diagnostics.Stopwatch.GetTimestamp();
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            var now = System.Diagnostics.Stopwatch.GetTimestamp();
            var steps = clock.Advance(System.Diagnostics.Stopwatch.GetElapsedTime(last, now).TotalSeconds);
            last = now;
            for (var i = 0; i < steps; i++) sessions.Tick();
        }
    }
}
