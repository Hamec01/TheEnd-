using System.IO;
using System.Windows;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using TheEnd.EditorBridge;
using TheEnd.Runtime.Foundation;

namespace TheEnd.EditorHost;

public static class Program
{
    private static readonly string CrashLog = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TheEnd", "editor-crash.log");
    /// <summary>Never die silently: write the reason to a log the user can send, and say it on screen.</summary>
    private static void Crash(Exception error, string where)
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(CrashLog)!); File.AppendAllText(CrashLog, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {where}{Environment.NewLine}{error}{Environment.NewLine}{Environment.NewLine}"); }
        catch (IOException) { }
        MessageBox.Show($"Редактор столкнулся с ошибкой ({where}):{Environment.NewLine}{error.Message}{Environment.NewLine}{Environment.NewLine}Подробности сохранены в {CrashLog}", "THE END", MessageBoxButton.OK, MessageBoxImage.Error);
    }
    private const int DefaultPort = 5388;
    private static readonly int Port = int.TryParse(Environment.GetEnvironmentVariable("THEEND_PORT"), out var asked) && asked is > 1024 and < 65536 ? asked : DefaultPort;
    [STAThread]
    public static void Main(string[] args)
    {
        // One editor at a time: a second launch brings the first window forward instead of fighting over port 5388.
        // A check run may take another port (THEEND_PORT) and then does not touch the author's open editor.
        using var single = new System.Threading.Mutex(true, "TheEnd.EditorHost.Single" + (Port == DefaultPort ? "" : "." + Port), out var first);
        if (!first)
        {
            var other = System.Diagnostics.Process.GetProcessesByName("TheEnd.EditorHost").FirstOrDefault(p => p.Id != Environment.ProcessId && p.MainWindowHandle != IntPtr.Zero);
            if (other is not null) { ShowWindow(other.MainWindowHandle, 9); SetForegroundWindow(other.MainWindowHandle); }
            return;
        }
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { if (e.ExceptionObject is Exception error) Crash(error, "необработанная ошибка"); };
        try { Run(args); }
        catch (Exception error) { Crash(error, "запуск"); Environment.ExitCode = 1; }
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int command);
    private static void Run(string[] args)
    {
        var application = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        // Errors inside the running editor are reported and the editor keeps working.
        application.DispatcherUnhandledException += (_, e) => { Crash(e.Exception, "работа редактора"); e.Handled = true; };
        Ui.Apply(application);
        var webRoot = Path.GetFullPath(Value(args, "--web-root") ?? Path.Combine(AppContext.BaseDirectory, "web"));
        // The web build only feeds the temporary "Контент" panel; the native editor runs without it.
        var hasWebPanel = File.Exists(Path.Combine(webRoot, "index.html"));
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = [], WebRootPath = hasWebPanel ? webRoot : null });
        builder.WebHost.UseUrls($"http://127.0.0.1:{Port}");
        builder.Logging.ClearProviders();
        var repository = new ProjectRepository(Environment.GetEnvironmentVariable("THEEND_PROJECTS_ROOT")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TheEnd", "projects")) { SavesBehind = true };
        AppDomain.CurrentDomain.UnhandledException += (_, _) => { try { repository.Flush(limit: TimeSpan.FromSeconds(5)); } catch (IOException) { } }; // the last edits go to disk even when the editor falls
        builder.Services.AddSingleton(repository);
        builder.Services.AddSingleton<PackageSessions>();
        builder.Services.AddHostedService<FoundationClock>();
        var stills = new SpriteStills();
        builder.Services.AddSingleton<TheEnd.Runtime.Library.ISpriteStills>(stills);
        builder.Services.AddSingleton(new TheEnd.Runtime.Library.ComposerPackLibrary(TheEnd.Runtime.Library.ComposerPackLibrary.DefaultRoot()) { LookAgainAfter = TimeSpan.FromSeconds(1) });
        var server = builder.Build();
        FoundationEndpoints.Map(server);
        LibraryEndpoints.Map(server);
        if (hasWebPanel)
        {
            server.UseStaticFiles(new StaticFileOptions { FileProvider = new PhysicalFileProvider(webRoot) });
            server.MapFallbackToFile("index.html");
        }
        var session = new EditorSession(repository, server.Services.GetRequiredService<PackageSessions>(), server.Services.GetRequiredService<TheEnd.Runtime.Library.ComposerPackLibrary>(), stills);
        var window = new EditorShell(session, stills, webRoot, Value(args, "--report"));
        server.MapGet("/api/host/metrics", () => window.Viewport.Metrics);
        server.MapGet("/api/host/pace", () => new { parts = NativeViewport.PaceParts, frames = window.Dispatcher.Invoke(window.Viewport.Pace) });
        server.MapGet("/api/host/sounds", () => window.Dispatcher.Invoke(window.Viewport.SoundState));
        server.MapGet("/api/host/title", () => window.Dispatcher.Invoke(() => window.TitleState));
        server.MapGet("/api/host/title-picture", () => window.Dispatcher.Invoke(window.TitlePhoto) is { } png ? Microsoft.AspNetCore.Http.Results.File(png, "image/png") : Microsoft.AspNetCore.Http.Results.NotFound());
        server.MapPost("/api/host/title", () => { window.Dispatcher.Invoke(window.OpenTitle); return Microsoft.AspNetCore.Http.Results.Ok(); });
        server.MapGet("/api/host/startup", () => window.StartupStatus);
        server.MapGet("/api/host/play-session", () => new { sessionId = session.PlaySessionId });
        server.MapPost("/api/host/panel", (string id) => { window.Dispatcher.Invoke(() => window.Show(id)); return Microsoft.AspNetCore.Http.Results.Ok(); });
        server.MapPost("/api/host/panel-hide", (string id) => { window.Dispatcher.Invoke(() => window.HidePanel(id)); return Microsoft.AspNetCore.Http.Results.Ok(); });
        server.MapGet("/api/host/panel-picture", (string id) => window.Dispatcher.Invoke(() => window.PanelPicture(id)) is { Length: > 0 } png ? Microsoft.AspNetCore.Http.Results.File(png, "image/png") : Microsoft.AspNetCore.Http.Results.NotFound());
        server.MapGet("/api/host/selection", () => window.Dispatcher.Invoke(() => window.SelectionState));
        // For checks: the selection a frame drag would make, without the mouse. Only IDs of objects in the open project.
        server.MapPost("/api/host/select", (string ids) => window.Dispatcher.Invoke(() => window.SelectForChecks(ids.Split(',', StringSplitOptions.RemoveEmptyEntries))) ? Microsoft.AspNetCore.Http.Results.Ok() : Microsoft.AspNetCore.Http.Results.NotFound());
        server.MapPost("/api/host/key", (int key, bool ctrl, bool shift) => { window.Dispatcher.Invoke(() => window.PressKey(key, ctrl, shift)); return Microsoft.AspNetCore.Http.Results.Ok(); });
        server.MapPost("/api/host/scene-add", (string id) => { window.Dispatcher.Invoke(() => window.Scene?.AddRowForChecks(id)); return Microsoft.AspNetCore.Http.Results.Ok(); });
        server.MapPost("/api/host/alt", (bool held) => { window.Viewport.AltHeldForChecks = held; return Microsoft.AspNetCore.Http.Results.Ok(); });
        server.MapPost("/api/host/look", (double x, double z, double size) => { window.Dispatcher.Invoke(() => window.Viewport.FocusPoint(x, z, size)); return Microsoft.AspNetCore.Http.Results.Ok(); });
        server.MapGet("/api/host/screenshot", async () => Microsoft.AspNetCore.Http.Results.File(await window.Dispatcher.InvokeAsync(window.Viewport.CaptureAsync).Task.Unwrap(), "image/png"));
        server.MapPost("/api/host/brush", async (string entryId) => await window.Dispatcher.InvokeAsync(() => window.BrushFromLibrary(entryId)).Task.Unwrap() ? Microsoft.AspNetCore.Http.Results.Ok() : Microsoft.AspNetCore.Http.Results.NotFound());
        server.MapPost("/api/host/redraw", (int frames) => { window.Viewport.RequestFrames(frames); return Microsoft.AspNetCore.Http.Results.Ok(); });
        server.MapPost("/api/host/play", (string sessionId) => window.Dispatcher.Invoke(() => window.AttachPlay(sessionId)) ? Microsoft.AspNetCore.Http.Results.Ok() : Microsoft.AspNetCore.Http.Results.NotFound());
        // Composer panel, for checks: its state, and the bridge requests from ComposerPanel.Requests only.
        server.MapGet("/api/host/composer", () => window.Dispatcher.Invoke(() => new { build = ComposerPanel.BuildPresent, buildFolder = ComposerPanel.BuildFolder, ready = window.Composer.Ready, stage = window.Composer.Stage }));
        server.MapPost("/api/host/composer/request", async (string type, string? folder, string? kind, string? id, int? seconds) =>
        {
            if (!ComposerPanel.Requests.Contains(type)) return Microsoft.AspNetCore.Http.Results.BadRequest();
            var fields = new Dictionary<string, object?>();
            if (folder is not null) fields["folderPath"] = folder;
            if (kind is not null && id is not null) fields["ref"] = new { kind, id };
            window.Dispatcher.Invoke(() => window.Show("composer", activate: false)); // the browser starts only on screen
            var answer = await window.Dispatcher.InvokeAsync(() => window.Composer.Request(type, fields, TimeSpan.FromSeconds(seconds ?? 60))).Task.Unwrap();
            return Microsoft.AspNetCore.Http.Results.Text(answer, "application/json");
        });
        server.MapPost("/api/host/close", () => { window.Dispatcher.Invoke(() => window.Close()); return Microsoft.AspNetCore.Http.Results.Ok(); });
        try
        {
            server.StartAsync().GetAwaiter().GetResult();
            application.Run(window);
        }
        catch (IOException e) { MessageBox.Show("Не удалось запустить редактор: " + e.Message, "THE END"); }
        finally { try { repository.Flush(limit: TimeSpan.FromSeconds(5)); } catch (IOException) { } server.StopAsync().GetAwaiter().GetResult(); server.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
    }
    private static string? Value(string[] args, string key)
    {
        var index = Array.IndexOf(args, key); return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}
