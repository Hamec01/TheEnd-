# Measures a real world on a temporary copy: store timings, then frame time in the real editor while the hero walks.
# The original is only read and is verified by hash. Close the editor first; a window opens for about a minute.
# -ApplyWorldLaw presses "Привести мир к закону" on the copy first. -Screenshot saves the game with the hero standing on a surface tile.
# Usage: measure-world-copy.ps1 -ProjectId project-... [-OutFile result.json] [-ApplyWorldLaw] [-Screenshot play.png]
param([Parameter(Mandatory)][string]$ProjectId, [string]$OutFile, [switch]$ApplyWorldLaw, [string]$Screenshot)
$ErrorActionPreference = 'Stop'
$engine = Split-Path $PSScriptRoot
$dotnetRoot = Join-Path $engine '.tools/dotnet'
$dotnet = Join-Path $dotnetRoot 'dotnet.exe'
$userData = Join-Path $env:LOCALAPPDATA 'TheEnd'
$source = Join-Path $userData "projects\$ProjectId"
if (-not (Test-Path -LiteralPath (Join-Path $source 'project.json'))) { throw "No such project: $ProjectId" }
if (Get-Process TheEnd.EditorHost -ErrorAction SilentlyContinue) { throw 'The editor is running. Close it first.' }
function Get-Hash { (Get-FileHash -LiteralPath (Join-Path $source 'project.json')).Hash }
$before = Get-Hash
$work = Join-Path ([IO.Path]::GetTempPath()) ('theend-world-' + [Guid]::NewGuid().ToString('N'))
$store = Join-Path $work 'store'; $live = Join-Path $work 'live'
New-Item -ItemType Directory -Force $store, $live | Out-Null
Copy-Item -LiteralPath $source -Destination $store -Recurse
Copy-Item -LiteralPath $source -Destination $live -Recurse
$settings = 'editor-settings.json', 'editor-layout-v1.xml'
foreach ($name in $settings) { $file = Join-Path $userData $name; if (Test-Path -LiteralPath $file) { Copy-Item -LiteralPath $file (Join-Path $work $name) } }
$result = [ordered]@{ projectId = $ProjectId }
$editor = $null
try {
    $json = & $dotnet run --project (Join-Path $engine 'src/TheEnd.Tools') -c Release -- benchmark-project-copy $store $ProjectId
    if ($LASTEXITCODE -ne 0) { throw 'Store timings failed.' }
    $result.store = ($json -join "`n") | ConvertFrom-Json

    $env:THEEND_PROJECTS_ROOT = $live; $env:DOTNET_ROOT = $dotnetRoot
    $env:THEEND_QUIET_WINDOW = '1' # The window stays behind the author's programs.
    $env:THEEND_SETTINGS_ROOT = Join-Path $work 'editor-settings'
    $exe = Join-Path $engine 'src/TheEnd.EditorHost/bin/Debug/net10.0-windows/TheEnd.EditorHost.exe'
    $web = Join-Path (Split-Path $engine) 'apps/frontend/dist'
    $started = Get-Date
    $editor = Start-Process $exe -ArgumentList @('--web-root', $web) -WorkingDirectory (Split-Path $exe) -PassThru
    $base = 'http://127.0.0.1:5388'
    for ($i = 0; $i -lt 240; $i++) {
        try { if ((Invoke-RestMethod "$base/api/host/startup").ready) { break } } catch { }
        Start-Sleep -Milliseconds 250
    }
    $result.startSeconds = [math]::Round(((Get-Date) - $started).TotalSeconds, 1)
    if ($ApplyWorldLaw) {
        $revision = (Invoke-RestMethod "$base/api/foundation/projects/$ProjectId").project.revision
        $result.worldLaw = (Invoke-RestMethod -Method Post "$base/api/foundation/projects/$ProjectId/world-law?revision=$revision&apply=true" -ContentType 'application/json' -Body '{}') | ConvertTo-Json -Depth 3 -Compress
        Start-Sleep -Seconds 3
    }
    # The editor draws only on change, so frames are requested to time the map at rest.
    Invoke-RestMethod -Method Post "$base/api/host/redraw?frames=400" | Out-Null
    Start-Sleep -Seconds 12
    $result.editing = Invoke-RestMethod "$base/api/host/metrics"
    $project = (Invoke-RestMethod "$base/api/foundation/projects/$ProjectId").project
    try {
        $publish = Measure-Command { $package = Invoke-RestMethod -Method Post "$base/api/foundation/projects/$ProjectId/publish?revision=$($project.revision)" -ContentType 'application/json' -Body '{}' -TimeoutSec 600 }
        $result.publishSeconds = [math]::Round($publish.TotalSeconds, 1)
    } catch { $result.publishRefused = $true; $package = $null }
    $result.editorMemoryMb = [math]::Round((Get-Process -Id $editor.Id).WorkingSet64 / 1MB)
    if ($package) {
        $play = Invoke-RestMethod -Method Post "$base/api/foundation/packages/$($package.id)/play" -ContentType 'application/json' -Body '{}'
        $session = $play.session.id
        Invoke-RestMethod -Method Post "$base/api/host/play?sessionId=$session" | Out-Null
        $width = $project.spaces[0].width; $depth = $project.spaces[0].depth
        foreach ($step in 1..8) {
            $body = @{ type = 'moveTo'; x = [math]::Round($width * (.3 + .05 * $step), 1); z = [math]::Round($depth * (.3 + .05 * ($step % 3)), 1) } | ConvertTo-Json -Compress
            Invoke-RestMethod -Method Post "$base/api/foundation/sessions/$session/input" -ContentType 'application/json' -Body $body | Out-Null
            Start-Sleep -Seconds 3
        }
        $result.play = Invoke-RestMethod "$base/api/host/metrics"
        if ($Screenshot) {
            $tile = $project.placements | Where-Object { $_.prefabId -like '*road*' } | Select-Object -First 1
            $body = @{ type = 'moveTo'; x = $tile.x; z = $tile.z } | ConvertTo-Json -Compress
            Invoke-RestMethod -Method Post "$base/api/foundation/sessions/$session/input" -ContentType 'application/json' -Body $body | Out-Null
            Start-Sleep -Seconds 8
            Invoke-WebRequest -UseBasicParsing "$base/api/host/screenshot" -OutFile $Screenshot
        }
        $result.editorMemoryMb = [math]::Round((Get-Process -Id $editor.Id).WorkingSet64 / 1MB)
    }
} finally {
    if ($editor -and -not $editor.HasExited) { [void]$editor.CloseMainWindow(); if (-not $editor.WaitForExit(20000)) { Stop-Process -Id $editor.Id -Force } }
    Remove-Item Env:\THEEND_PROJECTS_ROOT -ErrorAction SilentlyContinue
    foreach ($name in $settings) { $saved = Join-Path $work $name; if (Test-Path -LiteralPath $saved) { Copy-Item -LiteralPath $saved (Join-Path $userData $name) -Force } }
    Remove-Item -LiteralPath $store, $live -Recurse -Force -ErrorAction SilentlyContinue
}
$text = $result | ConvertTo-Json -Depth 8
if ($OutFile) { [IO.File]::WriteAllText($OutFile, $text, (New-Object Text.UTF8Encoding($false))) } else { Write-Output $text }
if ((Get-Hash) -ne $before) { throw 'The original project changed.' }
Write-Output 'Original project unchanged.'
