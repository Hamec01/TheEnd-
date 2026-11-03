param([ValidateSet('zone-editor', 'village-scenario')][string]$Page = 'zone-editor')
$ErrorActionPreference = 'Stop'
$workspaceRoot = Split-Path -Parent $PSScriptRoot
$logDirectory = Join-Path $PSScriptRoot 'output/editor-services'
New-Item -ItemType Directory -Force -Path $logDirectory | Out-Null
function Test-EditorUrl([string]$Url, [string]$Marker) {
    try { return (Invoke-WebRequest -Uri $Url -TimeoutSec 2 -UseBasicParsing).Content.Contains($Marker) }
    catch { return $false }
}
if (-not (Test-EditorUrl 'http://127.0.0.1:3000/api/health' '"backend":"online"')) {
    if (Get-NetTCPConnection -State Listen -LocalPort 3000 -ErrorAction SilentlyContinue) { throw 'Backend on port 3000 is unavailable or unhealthy. Check its health endpoint before opening the editor.' }
    $backendNode = (Get-Command node).Source
    $backendRunner = Join-Path $workspaceRoot 'node_modules/ts-node-dev/lib/bin.js'
    Start-Process $backendNode -ArgumentList @("`"$backendRunner`"", '--respawn', '--transpile-only', '--prefer-ts-exts', 'src/main.ts') -WorkingDirectory (Join-Path $workspaceRoot 'apps/backend') -WindowStyle Hidden -RedirectStandardOutput (Join-Path $logDirectory 'backend.log') -RedirectStandardError (Join-Path $logDirectory 'backend-error.log') | Out-Null
}
if (-not (Test-EditorUrl 'http://127.0.0.1:5387/health' 'TheEnd.EditorBridge')) {
    if (Get-NetTCPConnection -State Listen -LocalPort 5387 -ErrorAction SilentlyContinue) { throw 'Port 5387 is occupied by another service.' }
    $bridgeScript = Join-Path $PSScriptRoot 'run-editor-bridge.ps1'
    Start-Process powershell.exe -ArgumentList @('-NoProfile', '-File', "`"$bridgeScript`"") -WorkingDirectory $workspaceRoot -WindowStyle Hidden -RedirectStandardOutput (Join-Path $logDirectory 'bridge.log') -RedirectStandardError (Join-Path $logDirectory 'bridge-error.log') | Out-Null
}
if (-not (Test-EditorUrl 'http://127.0.0.1:5173/admin/zone-editor' '/@vite/client')) {
    if (Get-NetTCPConnection -State Listen -LocalPort 5173 -ErrorAction SilentlyContinue) { throw 'Port 5173 is occupied by another service.' }
    $nodeExe = (Get-Command node).Source
    $viteScript = Join-Path $workspaceRoot 'node_modules/vite/bin/vite.js'
    Start-Process $nodeExe -ArgumentList @("`"$viteScript`"", '--host', '127.0.0.1', '--port', '5173', '--strictPort') -WorkingDirectory (Join-Path $workspaceRoot 'apps/frontend') -WindowStyle Hidden -RedirectStandardOutput (Join-Path $logDirectory 'frontend.log') -RedirectStandardError (Join-Path $logDirectory 'frontend-error.log') | Out-Null
}
$editorReady = $false
for ($attempt = 0; $attempt -lt 60; $attempt++) {
    if ((Test-EditorUrl 'http://127.0.0.1:3000/api/health' '"backend":"online"') -and (Test-EditorUrl 'http://127.0.0.1:5387/health' 'TheEnd.EditorBridge') -and (Test-EditorUrl 'http://127.0.0.1:5173/admin/zone-editor' '/@vite/client')) { $editorReady = $true; break }
    Start-Sleep -Milliseconds 500
}
if (-not $editorReady) { throw "Editor services did not start. See $logDirectory" }
if (-not (Test-EditorUrl 'http://127.0.0.1:5175' 'Asset Composer IDE')) {
    if (Get-NetTCPConnection -State Listen -LocalPort 5175 -ErrorAction SilentlyContinue) { Write-Warning 'Port 5175 is occupied. Asset Composer was not started.' }
    else {
        $composerScript = Join-Path $PSScriptRoot 'run-asset-composer.ps1'
        Start-Process powershell.exe -ArgumentList @('-NoProfile', '-File', "`"$composerScript`"") -WorkingDirectory $workspaceRoot -WindowStyle Hidden -RedirectStandardOutput (Join-Path $logDirectory 'composer.log') -RedirectStandardError (Join-Path $logDirectory 'composer-error.log') | Out-Null
    }
}
Start-Process "http://127.0.0.1:5173/admin/$Page"
