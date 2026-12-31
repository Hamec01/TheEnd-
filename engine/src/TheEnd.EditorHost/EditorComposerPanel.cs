using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using TheEnd.Runtime.Foundation;
using TheEnd.Runtime.Library;

namespace TheEnd.EditorHost;

/// <summary>
/// Asset Composer inside the editor, as a docked panel: its static build is served from disk to a WebView2, with no node and no server.
/// The page keeps the address the old <c>node vite</c> start used (http://127.0.0.1:5175), so the projects Composer saved there
/// (IndexedDB, localStorage of that address) are the ones it sees now: nothing is copied and nothing is lost.
/// The Electron bridge of project folders is answered here; an export goes straight into the library.
/// Composer stays optional (Р15): without its build this panel says so and the editor works with the exported packs.
/// </summary>
public sealed class ComposerPanel : Border
{
    public const string Origin = "http://127.0.0.1:5175";
    public static string Root => ComposerPackLibrary.ComposerRoot();
    /// <summary>Static build made by engine/prepare-composer.ps1, which the editor's launcher runs.</summary>
    public static string BuildFolder => Environment.GetEnvironmentVariable("THEEND_COMPOSER_BUILD") ?? Path.Combine(Root, "dist", "theend");
    public static bool BuildPresent => File.Exists(Path.Combine(BuildFolder, "index.html"));

    private readonly EditorSession session;
    private readonly Func<Task<CoreWebView2Environment>> environment;
    private readonly Action fallback;
    private WebView2? view;
    private bool starting, ready;
    private readonly List<string> waiting = [];
    /// <summary>A Composer export was written into the library: the library ID.</summary>
    public event Action<string>? Exported;
    /// <summary>For checks: the page answered and its bridge is up.</summary>
    public bool Ready => ready;
    /// <summary>For checks: where the start is (shown, browser, page).</summary>
    public string Stage { get; private set; } = "не показана";

    public ComposerPanel(EditorSession session, Func<Task<CoreWebView2Environment>> environment, Action fallback)
    {
        this.session = session; this.environment = environment; this.fallback = fallback;
        Background = Ui.Background;
        Child = Ui.Label("Asset Composer откроется, когда эта панель будет видна.", true);
        // Composer is large: it starts the first time the author looks at it, never with every editor start.
        IsVisibleChanged += (_, _) => { if (IsVisible) _ = Start(); };
    }

    private async Task Start()
    {
        if (view is not null || starting) return;
        if (!BuildPresent)
        {
            var stack = new StackPanel { Margin = new Thickness(12) };
            stack.Children.Add(Ui.Label($"Сборки Asset Composer нет в {BuildFolder}. Редактор работает с уже экспортированными паками.", true));
            stack.Children.Add(Ui.Label("Скачать и собрать: engine\\prepare-composer.ps1 -Download, затем открыть редактор заново.", true, 11));
            stack.Children.Add(Ui.Button("Открыть Composer через node (запасной путь)", fallback));
            Child = stack;
            return;
        }
        starting = true; Stage = "браузер";
        try
        {
            var web = new WebView2();
            System.Windows.Automation.AutomationProperties.SetName(web, "Asset Composer");
            Child = web;
            await web.EnsureCoreWebView2Async(await environment());
            var core = web.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = true;
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.AddWebResourceRequestedFilter(Origin + "/*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
            core.WebResourceRequested += Serve;
            core.WebMessageReceived += Message;
            await core.AddScriptToExecuteOnDocumentCreatedAsync(ProjectFolderBridge);
            view = web; Stage = "страница";
            core.Navigate(Origin + "/?host=theend-native");
        }
        catch (Exception e) when (e is WebView2RuntimeNotFoundException or InvalidOperationException or System.Runtime.InteropServices.COMException or ArgumentException)
        { Child = Ui.Label("Asset Composer не открылся: " + e.Message, true); Stage = "ошибка: " + e.Message; }
        finally { starting = false; }
    }

    /// <summary>The same three calls Electron's preload gives Composer, answered by the editor.</summary>
    private const string ProjectFolderBridge = """
        if (location.origin === "http://127.0.0.1:5175" && !window.assetComposerProjects) {
          const call = async (name, payload) => {
            const response = await fetch("/__theend/" + name, { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(payload) });
            return response.json();
          };
          Object.defineProperty(window, "assetComposerProjects", { value: Object.freeze({
            pickProjectFolder: () => call("pick-project-folder", {}),
            readProjectFromFolder: folderPath => call("read-project-from-folder", { folderPath }),
            saveProjectToFolder: (folderPath, project) => call("save-project-to-folder", { folderPath, project }),
          }) });
        }
        """;

    private readonly Dictionary<string, TaskCompletionSource<string>> answers = [];
    /// <summary>Requests the editor may send to Composer (the bridge protocol, no free script). Allowed list.</summary>
    public static readonly string[] Requests = ["project.state", "project.save", "project.open-folder", "catalog.list", "asset.open", "asset.export"];
    /// <summary>Sends a bridge request and waits for Composer's answer (its JSON). Starts the panel if needed.</summary>
    public async Task<string> Request(string type, Dictionary<string, object?> fields, TimeSpan timeout)
    {
        if (!Requests.Contains(type)) throw new ArgumentException("Запрос не разрешён: " + type);
        for (var i = 0; i < 1200 && !ready; i++) { if (view is null && !starting) await Start(); await Task.Delay(100); }
        if (!ready || view?.CoreWebView2 is not { } core) return JsonSerializer.Serialize(new { type = "error", message = BuildPresent ? "Composer не ответил." : "Сборки Composer нет." });
        var requestId = Guid.NewGuid().ToString("N");
        var message = new Dictionary<string, object?>(fields) { ["channel"] = "theend.composer.v1", ["requestId"] = requestId, ["type"] = type };
        var answer = new TaskCompletionSource<string>(); answers[requestId] = answer;
        core.PostWebMessageAsJson(JsonSerializer.Serialize(message));
        var done = await Task.WhenAny(answer.Task, Task.Delay(timeout));
        answers.Remove(requestId);
        return done == answer.Task ? answer.Task.Result : JsonSerializer.Serialize(new { type = "error", message = "Composer не ответил вовремя." });
    }

    /// <summary>Opens a library entry's Composer asset in the panel (exports know theirs; pack assets are tried by their ID).</summary>
    public void OpenAsset(string entryId)
    {
        var source = ComposerExports.SourceOf(session.Library.ExportsFolder, entryId);
        var reference = new { kind = source?.Kind ?? "entity", id = source?.AssetId ?? entryId };
        var json = JsonSerializer.Serialize(new { channel = "theend.composer.v1", requestId = Guid.NewGuid().ToString("N"), type = "asset.open", @ref = reference });
        if (ready && view?.CoreWebView2 is { } core) core.PostWebMessageAsJson(json); else waiting.Add(json);
        session.Say($"Открываю в Composer: {source?.Name ?? entryId}…");
    }

    private void Message(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var document = JsonDocument.Parse(e.WebMessageAsJson);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("type", out var type)) return;
            if (root.TryGetProperty("requestId", out var rid) && rid.GetString() is { } id && answers.TryGetValue(id, out var waiter))
            {
                // Progress pieces (thumbnails) are not the answer.
                if (type.GetString() is not ("thumbnail.result" or "catalog.changed")) waiter.TrySetResult(e.WebMessageAsJson);
            }
            switch (type.GetString())
            {
                case "bridge.ready":
                    ready = true; Stage = "готова";
                    foreach (var json in waiting) view?.CoreWebView2?.PostWebMessageAsJson(json);
                    waiting.Clear();
                    break;
                case "asset.opened": session.Say("Ассет открыт в Composer."); break;
                case "error": session.Say("Composer: " + (root.TryGetProperty("message", out var m) ? m.GetString() : "ошибка")); break;
            }
        }
        catch (JsonException) { }
    }

    private void Serve(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        if (view?.CoreWebView2 is not { } core) return;
        var uri = new Uri(e.Request.Uri);
        if (uri.AbsolutePath.StartsWith("/__theend/", StringComparison.Ordinal))
        {
            var deferral = e.GetDeferral();
            var name = uri.AbsolutePath["/__theend/".Length..];
            var body = ReadBody(e.Request.Content);
            var sourceHeader = e.Request.Headers.Contains("X-TheEnd-Source") ? e.Request.Headers.GetHeader("X-TheEnd-Source") : null;
            // A folder dialog is modal: answer after the event, on the window's thread, not inside it.
            Dispatcher.BeginInvoke(() =>
            {
                try
                {
                    var (status, json) = e.Request.Method == "POST" ? Bridge(name, body, sourceHeader) : (405, "null");
                    e.Response = Response(core, status, Encoding.UTF8.GetBytes(json), "application/json; charset=utf-8");
                }
                finally { deferral.Complete(); }
            });
            return;
        }
        var file = Resolve(Uri.UnescapeDataString(uri.AbsolutePath));
        if (file is null) { e.Response = Response(core, 404, Encoding.UTF8.GetBytes("not found"), "text/plain"); return; }
        try { e.Response = Response(core, 200, null, ContentType(file), new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { e.Response = Response(core, 500, Encoding.UTF8.GetBytes(x.Message), "text/plain"); }
    }

    /// <summary>The build first, then Composer's public folder (its packs stay where they are, not copied into the build). Unknown pages are the app.</summary>
    public static string? Resolve(string path)
    {
        var relative = path.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
        if (relative.Length == 0) relative = "index.html";
        foreach (var folder in new[] { BuildFolder, Path.Combine(Root, "public") })
        {
            var full = Path.GetFullPath(Path.Combine(folder, relative));
            if (!full.StartsWith(Path.GetFullPath(folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return null;
            if (File.Exists(full)) return full;
        }
        return Path.HasExtension(relative) ? null : Path.Combine(BuildFolder, "index.html");
    }

    private (int Status, string Json) Bridge(string name, byte[] body, string? sourceHeader)
    {
        try
        {
            switch (name)
            {
                case "pick-project-folder":
                {
                    var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Папка проекта Composer" };
                    return (200, dialog.ShowDialog(Window.GetWindow(this)) == true ? JsonSerializer.Serialize(new { folderPath = dialog.FolderName }) : "null");
                }
                case "read-project-from-folder":
                {
                    using var request = JsonDocument.Parse(body);
                    var folder = request.RootElement.GetProperty("folderPath").GetString();
                    if (string.IsNullOrWhiteSpace(folder)) return (200, "null");
                    var file = Path.Combine(folder, "project.json");
                    if (!File.Exists(file)) return (200, "null");
                    var raw = File.ReadAllText(file);
                    using (JsonDocument.Parse(raw)) { } // a broken project.json is "nothing there", as in Electron
                    return (200, "{\"folderPath\":" + JsonSerializer.Serialize(folder) + ",\"project\":" + raw + "}");
                }
                case "save-project-to-folder":
                {
                    using var request = JsonDocument.Parse(body);
                    var folder = request.RootElement.GetProperty("folderPath").GetString();
                    if (string.IsNullOrWhiteSpace(folder) || !request.RootElement.TryGetProperty("project", out var project)) return (200, "false");
                    Directory.CreateDirectory(folder);
                    AtomicJsonFile.Write(Path.Combine(folder, "project.json"), JsonSerializer.Serialize(project, new JsonSerializerOptions { WriteIndented = true }));
                    return (200, "true");
                }
                case "export":
                {
                    if (sourceHeader is null) return (400, Answer(false, "Нет описания экспорта."));
                    using var header = JsonDocument.Parse(Uri.UnescapeDataString(sourceHeader));
                    var h = header.RootElement;
                    string Text(string key) => h.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
                    var source = new ComposerExports.Source(Text("projectId"), Text("kind"), Text("assetId"), Text("revision"), Text("name"), Text("placementKind"));
                    var id = ComposerExports.Save(session.Library.ExportsFolder, source, body);
                    Exported?.Invoke(id);
                    return (200, Answer(true, $"«{source.Name}» в Библиотеке THE END."));
                }
                case "sword":
                {
                    using var request = JsonDocument.Parse(body); var r = request.RootElement;
                    var (ok, message) = session.TakeSword(r.GetProperty("id").GetString() ?? "", r.GetProperty("name").GetString() ?? "", r.GetProperty("parts").GetString() ?? "", r.GetProperty("tier").GetInt32());
                    return (200, Answer(ok, message));
                }
                default: return (404, Answer(false, "Неизвестный запрос " + name));
            }
        }
        catch (Exception x) when (x is JsonException or IOException or UnauthorizedAccessException or InvalidDataException or KeyNotFoundException or InvalidOperationException or ArgumentException or NotSupportedException)
        {
            // Electron's bridge answers a failed read or save with null / false; the export says what went wrong.
            return name switch { "read-project-from-folder" or "pick-project-folder" => (200, "null"), "save-project-to-folder" => (200, "false"), _ => (400, Answer(false, x.Message)) };
        }
    }
    private static string Answer(bool ok, string message) => JsonSerializer.Serialize(new { ok, message });
    private static byte[] ReadBody(Stream? content)
    {
        if (content is null) return [];
        using var copy = new MemoryStream(); content.CopyTo(copy); return copy.ToArray();
    }
    private static CoreWebView2WebResourceResponse Response(CoreWebView2 core, int status, byte[]? bytes, string type, Stream? stream = null) =>
        core.Environment.CreateWebResourceResponse(stream ?? new MemoryStream(bytes ?? []), status, status == 200 ? "OK" : "Error",
            $"Content-Type: {type}\r\nCache-Control: no-cache\r\nAccess-Control-Allow-Origin: {Origin}");
    private static string ContentType(string file) => Path.GetExtension(file).ToLowerInvariant() switch
    {
        ".html" => "text/html; charset=utf-8", ".js" or ".mjs" => "text/javascript; charset=utf-8", ".css" => "text/css; charset=utf-8",
        ".json" or ".webmanifest" => "application/json; charset=utf-8", ".svg" => "image/svg+xml", ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp", ".gif" => "image/gif", ".wasm" => "application/wasm", ".zip" => "application/zip", ".txt" => "text/plain; charset=utf-8",
        ".woff2" => "font/woff2", ".woff" => "font/woff", ".ttf" => "font/ttf", ".mp3" => "audio/mpeg", ".ogg" => "audio/ogg", ".wav" => "audio/wav",
        _ => "application/octet-stream",
    };
}
