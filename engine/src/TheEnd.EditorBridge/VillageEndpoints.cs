using System.Diagnostics;
using System.Text.Json;
using TheEnd.Contracts;
using TheEnd.Runtime;

namespace TheEnd.EditorBridge;

public static class VillageEndpoints
{
    public sealed record NewMap(string Name, int Width, int Depth, string Ground);
    private sealed class Session(VillageSession runtime)
    {
        public VillageSession Runtime { get; } = runtime;
        public long Last { get; set; } = Stopwatch.GetTimestamp();
        public DateTime Used { get; set; } = DateTime.UtcNow;
    }
    public static void Map(WebApplication app)
    {
        var sessions = new Dictionary<Guid, Session>();
        var gate = new object();
        object Snapshot(Guid id, VillageSession runtime) => JsonSerializer.SerializeToElement(new { id, project = runtime.Project, state = runtime.State }, VillageProjects.Json);
        IResult Guard(Func<IResult> action)
        {
            try { lock (gate) return action(); }
            catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException)
            { return Results.BadRequest(new { error = ex.Message }); }
        }
        IResult Start(VillageSession runtime)
        {
            foreach (var key in sessions.Where(s => DateTime.UtcNow - s.Value.Used > TimeSpan.FromMinutes(30)).Select(s => s.Key).ToArray()) sessions.Remove(key);
            if (sessions.Count >= 16) return Results.BadRequest(new { error = "Открыто слишком много тестовых сессий. Остановите предыдущие." });
            var id = Guid.NewGuid(); sessions.Add(id, new(runtime));
            return Results.Json(Snapshot(id, runtime));
        }
        app.MapGet("/api/editor/village/template", () => Results.Json(VillageProjects.Create()));
        app.MapGet("/api/editor/village/weapons", () => Results.Json(VillageInventoryRules.Weapons));
        app.MapGet("/api/editor/village/skills", () => Results.Json(VillageSkills.Definitions));
        app.MapPost("/api/editor/village/new", (NewMap body) => Guard(() => Results.Json(VillageProjects.Blank(body.Name, body.Width, body.Depth, body.Ground))));
        app.MapPost("/api/editor/village/validate", (JsonElement body) => Guard(() =>
        { var project = VillageProjects.Upgrade(body.Deserialize<VillageProject>(VillageProjects.Json) ?? throw new InvalidDataException("Нет проекта.")); return Results.Ok(new { valid = true, project, playIssues = VillageProjects.PlayIssues(project) }); }));
        app.MapPost("/api/editor/village/play", (JsonElement body) => Guard(() => Start(new(body.Deserialize<VillageProject>(VillageProjects.Json) ?? throw new InvalidDataException("Нет проекта.")))));
        app.MapPost("/api/editor/village/load", (JsonElement body) => Guard(() => Start(VillageSession.Restore(body.Deserialize<VillageSave>(VillageProjects.Json) ?? throw new InvalidDataException("Нет сохранения.")))));
        app.MapPost("/api/editor/village/{id:guid}/step", (Guid id, VillageInput input) => Guard(() =>
        {
            if (!sessions.TryGetValue(id, out var entry)) return Results.NotFound(new { error = "Сессия завершена. Запустите игру заново." });
            var now = Stopwatch.GetTimestamp(); var elapsed = Stopwatch.GetElapsedTime(entry.Last, now).TotalSeconds; entry.Last = now; entry.Used = DateTime.UtcNow;
            // Long gaps pause the editor preview; the client never supplies simulation time.
            entry.Runtime.Advance(input, input.Paused || input.Action is not null || elapsed > .5 ? 0 : elapsed);
            entry.Runtime.Command(input);
            return Results.Json(Snapshot(id, entry.Runtime));
        }));
        app.MapPost("/api/editor/village/{id:guid}/save", (Guid id) => Guard(() => sessions.TryGetValue(id, out var entry)
            ? Results.Json(entry.Runtime.Save(), VillageProjects.Json) : Results.NotFound(new { error = "Нет сессии." })));
        app.MapPost("/api/editor/village/{id:guid}/close", (Guid id) => Guard(() => { sessions.Remove(id); return Results.Ok(); }));
    }
}
