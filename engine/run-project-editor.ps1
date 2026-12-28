param([switch]$RebuildFrontend)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework
function Fail([string]$message) {
    [System.Windows.MessageBox]::Show($message, 'THE END - Editor', 'OK', 'Error') | Out-Null
    exit 1
}

# Already running: bring its window forward instead of failing on a locked build or a busy port.
$running = Get-Process TheEnd.EditorHost -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
if ($running) {
    Add-Type -Namespace TheEnd -Name Win -MemberDefinition '[DllImport("user32.dll")] public static extern bool SetForegroundWindow(System.IntPtr h); [DllImport("user32.dll")] public static extern bool ShowWindow(System.IntPtr h, int c);'
    [TheEnd.Win]::ShowWindow($running.MainWindowHandle, 9) | Out-Null
    [TheEnd.Win]::SetForegroundWindow($running.MainWindowHandle) | Out-Null
    exit 0
}
$starting = Get-Process TheEnd.EditorHost -ErrorAction SilentlyContinue | Where-Object { $_.StartTime -gt (Get-Date).AddSeconds(-10) -and $_.MainWindowHandle -ne 0 }
if ($starting) { exit 0 } # just launched, the window is on its way
$stale = Get-Process TheEnd.EditorHost -ErrorAction SilentlyContinue
if ($stale) {
    # A copy without a window (crashed or still closing) keeps files and port 5388 busy.
    $stale | ForEach-Object { try { $_.Kill(); $_.WaitForExit(5000) | Out-Null } catch { } }
    Start-Sleep -Milliseconds 300
}
$port = Get-NetTCPConnection -LocalPort 5388 -State Listen -ErrorAction SilentlyContinue | Where-Object { $_.OwningProcess -gt 0 } | Select-Object -First 1
if ($port) {
    $owner = (Get-Process -Id $port.OwningProcess -ErrorAction SilentlyContinue).ProcessName
    Fail "Port 5388 is occupied by '$owner' (PID $($port.OwningProcess)). Close it and restart the editor."
}

$repo = Split-Path $PSScriptRoot -Parent
$webRoot = Join-Path $repo 'apps/frontend/dist'
$index = Join-Path $webRoot 'index.html'
$sourcesChanged = -not (Test-Path $index)
if (-not $sourcesChanged) {
    $builtAt = (Get-Item $index).LastWriteTimeUtc
    $sourcesChanged = @(Get-ChildItem (Join-Path $repo 'apps/frontend/src') -Recurse -File | Where-Object { $_.LastWriteTimeUtc -gt $builtAt }).Count -gt 0
}
if ($RebuildFrontend -or $sourcesChanged) {
    # Only the temporary web "Content" panel needs this build; the native editor does not wait for anything else.
    Push-Location $repo
    try { & npm.cmd run build --workspace '@theend/frontend'; if ($LASTEXITCODE -ne 0) { Write-Warning 'The temporary web panel "Content" was not rebuilt, see above. The editor starts without the new version of it.' } }
    finally { Pop-Location }
}
$dotnet = Join-Path $PSScriptRoot '.tools/dotnet/dotnet.exe'
if (-not (Test-Path $dotnet)) { $dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source }
if (-not $dotnet) { Fail 'Could not find .NET (engine/.tools/dotnet). Please reinstall engine tools.' }

# Asset Composer is optional (the library reads its packs from disk): its panel is brought up to date first, a failure is only a warning.
# In its own process: whatever happens there, the editor still starts.
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'prepare-composer.ps1')
. (Join-Path $PSScriptRoot 'composer-root.ps1')
$composerRoot = Get-ComposerRoot
$composerProcess = $null
$composerUp = $false
try { $composerUp = (Invoke-WebRequest -UseBasicParsing -Uri 'http://127.0.0.1:5175' -TimeoutSec 1).StatusCode -eq 200 } catch { }
$viteScript = Join-Path $composerRoot 'node_modules/vite/bin/vite.js'
if (-not $composerUp -and (Test-Path -LiteralPath $viteScript) -and (Get-Command node -ErrorAction SilentlyContinue)) {
    try { $composerProcess = Start-Process -FilePath (Get-Command node).Source -ArgumentList @($viteScript, '--config', (Join-Path $composerRoot 'vite.config.ts'), '--host', '127.0.0.1', '--port', '5175', '--strictPort') -WorkingDirectory $composerRoot -PassThru -WindowStyle Hidden }
    catch { Write-Warning "Asset Composer not started: $($_.Exception.Message)" }
}

$editorExitCode = 1
try {
    & $dotnet run --project (Join-Path $PSScriptRoot 'src/TheEnd.EditorHost') --no-launch-profile -- --web-root $webRoot
    $editorExitCode = $LASTEXITCODE
    if ($editorExitCode -ne 0) { Fail "Editor exited with error (code $editorExitCode). See console output above." }
}
finally {
    if ($composerProcess -and -not $composerProcess.HasExited) { Stop-Process -Id $composerProcess.Id -ErrorAction SilentlyContinue }
}
exit $editorExitCode
