# P1-001: the existing editor, scenario by scenario, on an isolated projects folder. Real worlds are never opened.
# It reports what is, so a defect does not fail the run; only a broken run does. Close your editor first. Editor settings are restored afterwards.
param([string]$Evidence)
$ErrorActionPreference = 'Stop'
$engineRoot = $PSScriptRoot
$dotnetRoot = Join-Path $engineRoot '.tools/dotnet'
$webRoot = Join-Path (Split-Path $engineRoot) 'apps/frontend/dist'
$exe = Join-Path $engineRoot 'src/TheEnd.EditorHost/bin/Debug/net10.0-windows/TheEnd.EditorHost.exe'
if (Get-Process TheEnd.EditorHost -ErrorAction SilentlyContinue) { throw 'The editor is running. Close it first: this script does not touch your windows.' }
& (Join-Path $dotnetRoot 'dotnet.exe') build (Join-Path $engineRoot 'src/TheEnd.EditorHost') --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
$userData = Join-Path $env:LOCALAPPDATA 'TheEnd'
$work = if ($Evidence) { $Evidence } else { Join-Path ([IO.Path]::GetTempPath()) ('theend-p1001-' + [Guid]::NewGuid().ToString('N')) }
New-Item -ItemType Directory -Force $work | Out-Null
$projects = Join-Path $work 'projects'; New-Item -ItemType Directory -Force $projects | Out-Null
function Get-WorldHashes { Get-ChildItem (Join-Path $userData 'projects') -Recurse -Filter project.json -ErrorAction SilentlyContinue | ForEach-Object { (Get-FileHash -LiteralPath $_.FullName).Hash } }
$before = @(Get-WorldHashes)
$settings = 'editor-settings.json', 'editor-layout-v1.xml'
foreach ($name in $settings) { $file = Join-Path $userData $name; if (Test-Path -LiteralPath $file) { Copy-Item -LiteralPath $file (Join-Path $work $name) } }
# The default layout, not the owner's: a panel they keep hidden must not change what is tested.
foreach ($name in $settings) { $file = Join-Path $userData $name; if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file } }
$env:THEEND_PROJECTS_ROOT = $projects; $env:DOTNET_ROOT = $dotnetRoot
$code = 0
try {
    foreach ($phase in 'first', 'reopen', 'final') {
        $editor = Start-Process $exe -ArgumentList @('--web-root', $webRoot) -WorkingDirectory (Split-Path $exe) -PassThru
        try {
            $ErrorActionPreference = 'Continue'
            & python (Join-Path $engineRoot 'scripts/p1-001-smoke.py') $phase $work $editor.Id
            if ($LASTEXITCODE -ne 0) { $code = 1 }
            $ErrorActionPreference = 'Stop'
        } finally {
            if (-not $editor.HasExited) {
                [void]$editor.CloseMainWindow()
                if (-not $editor.WaitForExit(15000)) { Stop-Process -Id $editor.Id -Force; Write-Output "FAIL editor did not close after $phase"; $code = 1 }
            } else { Write-Output "FAIL editor exited during $phase"; $code = 1 }
        }
    }
} finally {
    Remove-Item Env:\THEEND_PROJECTS_ROOT
    foreach ($name in $settings) {
        $saved = Join-Path $work $name; $file = Join-Path $userData $name
        if (Test-Path -LiteralPath $saved) { Copy-Item -LiteralPath $saved $file -Force } elseif (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file }
    }
}
if (Compare-Object $before @(Get-WorldHashes)) { Write-Output 'FAIL real worlds changed'; $code = 1 } else { Write-Output 'Real worlds unchanged.' }
Remove-Item -LiteralPath $projects -Recurse -Force -ErrorAction SilentlyContinue
Write-Output "Evidence: $work"
exit $code
