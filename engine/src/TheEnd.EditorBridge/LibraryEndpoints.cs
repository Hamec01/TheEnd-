using TheEnd.Contracts.Foundation;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.EditorBridge;

/// <summary>Disk library of Composer packs: index, cached thumbnails and import into a project.</summary>
public static class LibraryEndpoints
{
    public static void Map(WebApplication app)
    {
        var library = app.Services.GetService<ComposerPackLibrary>();
        var stills = app.Services.GetService<ISpriteStills>();
        if (library is null || stills is null) return;
        var repository = app.Services.GetRequiredService<ProjectRepository>();
        static IResult Problem(Exception e, int status) =>
            Results.Json(new Diagnostic { Code = status == 404 ? "source.not_found" : "library.invalid", Path = "library", Message = e.Message }, ContractJson.Options, statusCode: status);
        app.MapGet("/api/library", () => Results.Json(library.Index(), ContractJson.Options));
        app.MapGet("/api/library/{id}/thumbnail", async (string id, HttpContext context) =>
        {
            try
            {
                var source = library.Find(id);
                var png = await stills.StillAsync(source.File, source.X, source.Y, source.Width, source.Height, 160, context.RequestAborted);
                context.Response.Headers.CacheControl = "public, max-age=86400";
                return Results.File(png, "image/png");
            }
            catch (KeyNotFoundException e) { return Problem(e, 404); }
            catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException or ArgumentException) { return Problem(e, 400); }
        });
        // World law for an existing map: preview (dry run) or apply as one undoable editor command.
        app.MapPost("/api/foundation/projects/{projectId}/world-law", (string projectId, long revision, bool apply) =>
        {
            try
            {
                var project = repository.Open(projectId).Project;
                if (project.Revision != revision) return Problem(new InvalidDataException("Проект изменён. Откройте актуальную ревизию."), 400);
                var plan = WorldLawCommand.Plan(project, library);
                var summary = new Diagnostic { Code = "world-law.summary", Path = "placements",
                    Message = $"Размер по закону: {plan.Resized}; коллайдеров: {plan.Colliders}; поверхностей опущено под персонажей: {plan.Grounded}; не опознано: {plan.Unknown.Count}" + (plan.Unknown.Count > 0 ? " (" + string.Join(", ", plan.Unknown.Take(8)) + ")" : "") };
                if (!apply || plan.Operations.Count == 0) return Results.Json(summary, ContractJson.Options);
                var response = repository.Apply(new EditorCommand { ProtocolVersion = 1, CommandId = "cmd-" + Guid.NewGuid().ToString("N"), ProjectId = projectId,
                    ExpectedRevision = revision, Type = "editor.batch", Operations = plan.Operations });
                return response.Result.Accepted ? Results.Json(summary, ContractJson.Options) : Results.Json(response.Result.Diagnostics[0], ContractJson.Options, statusCode: 400);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or KeyNotFoundException) { return Problem(e, 400); }
        });
        app.MapPost("/api/foundation/projects/{projectId}/library-asset", async (string projectId, string entryId, HttpContext context) =>
        {
            try
            {
                var source = library.Find(entryId);
                var png = await stills.StillAsync(source.File, source.X, source.Y, source.Width, source.Height, 1024, context.RequestAborted);
                var asset = repository.ImportLibraryStill(projectId, png);
                return Results.Json(new LibraryAsset { Asset = asset, Entry = source.Entry, Physics = ComposerPackLibrary.FootprintFor(source.Entry, source.Entry.WorldWidth) }, ContractJson.Options);
            }
            catch (KeyNotFoundException e) { return Problem(e, 404); }
            catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException or ArgumentException) { return Problem(e, 400); }
        });
    }
}
