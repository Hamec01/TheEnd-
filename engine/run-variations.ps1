# Variations under load: the core benchmark (no window), then the real editor with 250 different NPCs and 2000 different objects in Play.
# On an isolated folder; real worlds and the author's Composer profile are never opened. Usage: run-variations.ps1 [-Out folder]. Close your editor first.
param([string]$Out)
$ErrorActionPreference = 'Stop'
$engineRoot = $PSScriptRoot
$dotnetRoot = Join-Path $engineRoot '.tools/dotnet'; $dotnet = Join-Path $dotnetRoot 'dotnet.exe'
$webRoot = Join-Path (Split-Path $engineRoot) 'apps/frontend/dist'
$exe = Join-Path $engineRoot 'src/TheEnd.EditorHost/bin/Debug/net10.0-windows/TheEnd.EditorHost.exe'
if (Get-Process TheEnd.EditorHost -ErrorAction SilentlyContinue) { throw 'The editor is running. Close it first.' }
$work = if ($Out) { $Out } else { Join-Path ([IO.Path]::GetTempPath()) ('theend-variations-' + [Guid]::NewGuid().ToString('N')) }
New-Item -ItemType Directory -Force $work | Out-Null
& $dotnet build (Join-Path $engineRoot 'src/TheEnd.EditorHost') --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
[Console]::OutputEncoding = New-Object Text.UTF8Encoding($false)
$packs = if ($env:THEEND_COMPOSER_PACKS) { $env:THEEND_COMPOSER_PACKS } else { Join-Path ($(if ($env:THEEND_ASSET_COMPOSER_ROOT) { $env:THEEND_ASSET_COMPOSER_ROOT } else { 'E:\vectoreditor\artifacts\asset-composer' })) 'public\asset-packs' }
$json = & $dotnet run --project (Join-Path $engineRoot 'src/TheEnd.Tools') -c Release -- benchmark-variations $packs
if ($LASTEXITCODE -ne 0) { throw 'Core measurement failed.' }
[IO.File]::WriteAllText((Join-Path $work 'variations-core.json'), ($json -join "`n"), (New-Object Text.UTF8Encoding($false)))
$env:DOTNET_ROOT = $dotnetRoot; $env:THEEND_QUIET_WINDOW = '1'
$env:THEEND_PROJECTS_ROOT = Join-Path $work 'projects'; $env:THEEND_SETTINGS_ROOT = Join-Path $work 'settings'; $env:THEEND_WEBVIEW_ROOT = Join-Path $work 'webview'
New-Item -ItemType Directory -Force $env:THEEND_PROJECTS_ROOT | Out-Null
$editor = Start-Process $exe -ArgumentList @('--web-root', $webRoot) -WorkingDirectory (Split-Path $exe) -PassThru
try {
    $ErrorActionPreference = 'Continue'
    & python (Join-Path $engineRoot 'scripts/measure-variations.py') $work $editor.Id
    $ErrorActionPreference = 'Stop'
    $file = Join-Path $work 'variations-live.json'
    if (Test-Path -LiteralPath $file) { $data = Get-Content -LiteralPath $file -Raw -Encoding UTF8 | ConvertFrom-Json; $data | Add-Member memoryMb ([math]::Round((Get-Process -Id $editor.Id).WorkingSet64 / 1MB)) -Force; [IO.File]::WriteAllText($file, ($data | ConvertTo-Json -Depth 5), (New-Object Text.UTF8Encoding($false))) }
} finally {
    if (-not $editor.HasExited) { [void]$editor.CloseMainWindow(); if (-not $editor.WaitForExit(20000)) { Stop-Process -Id $editor.Id -Force } }
    Remove-Item Env:\THEEND_PROJECTS_ROOT, Env:\THEEND_SETTINGS_ROOT, Env:\THEEND_WEBVIEW_ROOT, Env:\THEEND_QUIET_WINDOW -ErrorAction SilentlyContinue
}
Write-Output "Measurements: $work"
