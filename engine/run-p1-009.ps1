# P1-009: what the editor costs at each size of a world: the data path without a window, then the real window. On isolated folders; real worlds are never opened.
# Usage: run-p1-009.ps1 [-Out folder]. Close your editor first; its windows stay behind other programs.
param([string]$Out)
$ErrorActionPreference = 'Stop'
$engineRoot = $PSScriptRoot
$dotnetRoot = Join-Path $engineRoot '.tools/dotnet'; $dotnet = Join-Path $dotnetRoot 'dotnet.exe'
$webRoot = Join-Path (Split-Path $engineRoot) 'apps/frontend/dist'
$exe = Join-Path $engineRoot 'src/TheEnd.EditorHost/bin/Debug/net10.0-windows/TheEnd.EditorHost.exe'
if (Get-Process TheEnd.EditorHost -ErrorAction SilentlyContinue) { throw 'The editor is running. Close it first.' }
$work = if ($Out) { $Out } else { Join-Path ([IO.Path]::GetTempPath()) ('theend-p1009-' + [Guid]::NewGuid().ToString('N')) }
New-Item -ItemType Directory -Force $work | Out-Null
& $dotnet build (Join-Path $engineRoot 'src/TheEnd.EditorHost') --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
[Console]::OutputEncoding = New-Object Text.UTF8Encoding($false) # Otherwise the Russian names in the output are read in the console's code page.
$json = & $dotnet run --project (Join-Path $engineRoot 'src/TheEnd.Tools') -c Release -- benchmark-editor
if ($LASTEXITCODE -ne 0) { throw 'Data path measurement failed.' }
[IO.File]::WriteAllText((Join-Path $work 'editor-data-path.json'), ($json -join "`n"), (New-Object Text.UTF8Encoding($false)))
$env:DOTNET_ROOT = $dotnetRoot; $env:THEEND_QUIET_WINDOW = '1'
foreach ($size in 100, 1000, 5000) {
    $folder = Join-Path $work "run-$size"; New-Item -ItemType Directory -Force (Join-Path $folder 'projects') | Out-Null
    $env:THEEND_PROJECTS_ROOT = Join-Path $folder 'projects'; $env:THEEND_SETTINGS_ROOT = Join-Path $folder 'settings'
    $editor = Start-Process $exe -ArgumentList @('--web-root', $webRoot) -WorkingDirectory (Split-Path $exe) -PassThru
    try {
        $ErrorActionPreference = 'Continue'
        & python (Join-Path $engineRoot 'scripts/measure-editor.py') $work $editor.Id $size
        $ErrorActionPreference = 'Stop'
        $memory = [math]::Round((Get-Process -Id $editor.Id).WorkingSet64 / 1MB)
        $file = Join-Path $work "editor-$size.json"
        if (Test-Path -LiteralPath $file) { $data = Get-Content -LiteralPath $file -Raw -Encoding UTF8 | ConvertFrom-Json; $data | Add-Member memoryMb $memory -Force; [IO.File]::WriteAllText($file, ($data | ConvertTo-Json -Depth 5), (New-Object Text.UTF8Encoding($false))) }
    } finally {
        if (-not $editor.HasExited) { [void]$editor.CloseMainWindow(); if (-not $editor.WaitForExit(20000)) { Stop-Process -Id $editor.Id -Force } }
        Remove-Item Env:\THEEND_PROJECTS_ROOT, Env:\THEEND_SETTINGS_ROOT -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath (Join-Path $folder 'projects') -Recurse -Force -ErrorAction SilentlyContinue
    }
}
Write-Output "Measurements: $work"
