using System.Text.Json;
using TheEnd.Runtime;
using TheEnd.EditorBridge;
using TheEnd.Runtime.Foundation;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://127.0.0.1:5387");
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 8 * 1024 * 1024);
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins("http://localhost:5173", "http://127.0.0.1:5173", "http://localhost:5174", "http://127.0.0.1:5174")
    .WithMethods("GET", "POST").WithHeaders("Content-Type")));
builder.Services.AddSingleton(new ProjectRepository(Environment.GetEnvironmentVariable("THEEND_PROJECTS_ROOT")
    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TheEnd", "projects")));
builder.Services.AddSingleton<PackageSessions>();
builder.Services.AddHostedService<FoundationClock>();
var app = builder.Build();
app.UseCors();
FoundationEndpoints.Map(app);
SpriteEndpoints.Map(app);
VillageEndpoints.Map(app);
app.MapGet("/health", () => Results.Ok(new { service = "TheEnd.EditorBridge", schemaVersion = 2 }));
app.MapPost("/api/editor/world/compile", async (HttpRequest request) =>
{
    try
    {
        using var reader = new StreamReader(request.Body);
        var scene = LegacyMapImport.Read(await reader.ReadToEndAsync(), "THE-END-ZoneEditor.json");
        // Pure compilation: no access to user-selected paths and no disk writes.
        return Results.Content(SceneFiles.Serialize(scene), "application/json");
    }
    catch (Exception error) when (error is InvalidDataException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException or OverflowException)
    { return Results.BadRequest(new { error = error.Message }); }
});
app.Run();
