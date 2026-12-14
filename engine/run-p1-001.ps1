# P1-001: the existing editor, scenario by scenario, on an isolated projects folder. Real worlds are never opened.
# It reports what is, so a defect does not fail the run; only a broken run does. Close your editor first. It starts from the default layout in its own folder.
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
function Close-EditorGracefully($proc) {
    if (-not $proc -or $proc.HasExited) { return }
    try {
        $req = [System.Net.WebRequest]::Create('http://127.0.0.1:5388/api/host/close')
        $req.Method = 'POST'; $req.Timeout = 2000
        $req.GetResponse().Close()
        if ($proc.WaitForExit(3000)) { return }
    } catch { }
    try {
        Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes -ErrorAction SilentlyContinue
        $auto = [Windows.Automation.AutomationElement]
        $tree = [Windows.Automation.TreeScope]
        $byPid = New-Object Windows.Automation.PropertyCondition($auto::ProcessIdProperty, $proc.Id)
        $windows = $auto::RootElement.FindAll($tree::Children, $byPid)
        $mainWin = $null; $maxArea = -1.0
        foreach ($w in $windows) {
            $rect = $w.Current.BoundingRectangle
            $area = [double]$rect.Width * [double]$rect.Height
            if ($area -gt $maxArea) { $maxArea = $area; $mainWin = $w }
        }
        if ($mainWin) {
            $pattern = $null
            if ($mainWin.TryGetCurrentPattern([Windows.Automation.WindowPattern]::Pattern, [ref]$pattern)) {
                $pattern.Close()
                return
            }
        }
    } catch { }
    [void]$proc.CloseMainWindow()
}

$env:THEEND_PROJECTS_ROOT = $projects; $env:DOTNET_ROOT = $dotnetRoot
$env:THEEND_QUIET_WINDOW = '1' # The window stays behind the author's programs.
$env:THEEND_SETTINGS_ROOT = Join-Path $work 'editor-settings' # The author's layout and settings are not touched at all.
$env:THEEND_WEBVIEW_ROOT = Join-Path $work 'webview' # Composer's projects of the author (browser profile) are not touched.
$env:THEEND_COMPOSER_EXPORTS = Join-Path $work 'composer-exports' # Exports from the Composer panel go here, not into the author's packs.
$code = 0
try {
    foreach ($phase in 'first', 'reopen', 'final', 'damaged') {
        # A crash that left a broken file: the next start must cope and must not repair anything on its own.
        if ($phase -eq 'damaged') { Get-ChildItem $projects -Recurse -Filter project.json | ForEach-Object { [IO.File]::WriteAllText($_.FullName, '{ broken') } }
        $editor = Start-Process $exe -ArgumentList @('--web-root', $webRoot) -WorkingDirectory (Split-Path $exe) -PassThru
        try {
            $ErrorActionPreference = 'Continue'
            & python (Join-Path $engineRoot 'scripts/p1-001-smoke.py') $phase $work $editor.Id
            if ($LASTEXITCODE -ne 0) { $code = 1 }
            $ErrorActionPreference = 'Stop'
        } finally {
            if (-not $editor.HasExited) {
                Close-EditorGracefully $editor
                if (-not $editor.WaitForExit(15000)) { Stop-Process -Id $editor.Id -Force; Write-Output "FAIL editor did not close after $phase"; $code = 1 }
            } else { Write-Output "FAIL editor exited during $phase"; $code = 1 }
        }
    }
} finally {
    Remove-Item Env:\THEEND_PROJECTS_ROOT, Env:\THEEND_SETTINGS_ROOT, Env:\THEEND_QUIET_WINDOW, Env:\THEEND_WEBVIEW_ROOT, Env:\THEEND_COMPOSER_EXPORTS
}
if (Compare-Object $before @(Get-WorldHashes)) { Write-Output 'FAIL real worlds changed'; $code = 1 } else { Write-Output 'Real worlds unchanged.' }
Remove-Item -LiteralPath $projects -Recurse -Force -ErrorAction SilentlyContinue
Write-Output "Evidence: $work"
exit $code
