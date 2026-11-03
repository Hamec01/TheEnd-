using System.Diagnostics;
using System.Text;
using Microsoft.AspNetCore.Http.Features;

namespace TheEnd.EditorBridge;

internal static class SpriteEndpoints
{
    private static readonly SemaphoreSlim WorkerGate = new(1, 1);

    public static void Map(WebApplication app)
    {
        app.MapPost("/api/editor/sprites/{operation}", async (string operation, HttpRequest request, CancellationToken cancellation) =>
        {
            if (operation is not ("analyze" or "export" or "import")) return Results.NotFound();
            if (operation == "import" && request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } bodyLimit)
                bodyLimit.MaxRequestBodySize = 70 * 1024 * 1024;
            if (!await WorkerGate.WaitAsync(0, cancellation))
                return Results.Json(new { error = "Обработка спрайтов уже идёт. Повторите после её завершения." }, statusCode: 429);
            try
            {
                var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("THEEND_PYTHON") ?? "python")
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardInputEncoding = new UTF8Encoding(false), StandardErrorEncoding = Encoding.UTF8
                };
                start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "sprite_pipeline.py"));
                start.ArgumentList.Add(operation);
                using var process = new Process { StartInfo = start };
                process.Start();
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                timeout.CancelAfter(TimeSpan.FromSeconds(45));
                using var stopWorker = timeout.Token.Register(() => { try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { } });
                using var output = new MemoryStream();
                var outputTask = process.StandardOutput.BaseStream.CopyToAsync(output, timeout.Token);
                var errorTask = process.StandardError.ReadToEndAsync(timeout.Token);
                await request.Body.CopyToAsync(process.StandardInput.BaseStream, timeout.Token);
                process.StandardInput.Close();
                await process.WaitForExitAsync(timeout.Token);
                await outputTask;
                var error = await errorTask;
                if (process.ExitCode != 0)
                {
                    if (error.Contains("No module named")) return Results.Json(new { error = "Для нарезки нужен Python с Pillow. Настройте THEEND_PYTHON; см. engine/scripts/requirements-sprites.txt." }, statusCode: 503);
                    return Results.BadRequest(new { error = error.Length > 2000 ? error[..2000] : error });
                }
                return operation == "export"
                    ? Results.File(output.ToArray(), "application/zip", "theend-sprites.zip")
                    : Results.Content(Encoding.UTF8.GetString(output.ToArray()), "application/json");
            }
            catch (OperationCanceledException) { return Results.Json(new { error = "Нарезка отменена или превысила 45 секунд. Используйте сетку или изображение меньшего размера." }, statusCode: 408); }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or FileNotFoundException or IOException)
            { return Results.Json(new { error = "Не удалось запустить обработчик спрайтов. Проверьте THEEND_PYTHON и Pillow." }, statusCode: 503); }
            finally { WorkerGate.Release(); }
        });
    }
}
