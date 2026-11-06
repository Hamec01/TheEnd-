# P0-008: the whole way through the real editor, on an isolated projects folder, closing and reopening the editor between phases.
# Real worlds are never opened. Close your editor first. Editor settings are restored afterwards.
param([string]$Evidence)
$ErrorActionPreference = 'Stop'
$engineRoot = $PSScriptRoot
$dotnetRoot = Join-Path $engineRoot '.tools/dotnet'
$webRoot = Join-Path (Split-Path $engineRoot) 'apps/frontend/dist'
$exe = Join-Path $engineRoot 'src/TheEnd.EditorHost/bin/Debug/net10.0-windows/TheEnd.EditorHost.exe'
if (Get-Process TheEnd.EditorHost -ErrorAction SilentlyContinue) { throw 'The editor is running. Close it first: this script does not touch your window.' }
& (Join-Path $dotnetRoot 'dotnet.exe') build (Join-Path $engineRoot 'src/TheEnd.EditorHost') --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

$userData = Join-Path $env:LOCALAPPDATA 'TheEnd'
$work = if ($Evidence) { $Evidence } else { Join-Path ([IO.Path]::GetTempPath()) ('theend-p0008-' + [Guid]::NewGuid().ToString('N')) }
New-Item -ItemType Directory -Force $work | Out-Null
$projects = Join-Path $work 'projects'; New-Item -ItemType Directory -Force $projects | Out-Null
function Get-WorldHashes { Get-ChildItem (Join-Path $userData 'projects') -Recurse -Filter project.json -ErrorAction SilentlyContinue | ForEach-Object { (Get-FileHash $_.FullName).Hash + ' ' + $_.FullName } }
$before = @(Get-WorldHashes)
$crashLog = Join-Path $userData 'editor-crash.log'
$crashBefore = if (Test-Path -LiteralPath $crashLog) { (Get-Item -LiteralPath $crashLog).Length } else { 0 }
$settings = 'editor-settings.json', 'editor-layout-v1.xml'
foreach ($name in $settings) { $file = Join-Path $userData $name; if (Test-Path -LiteralPath $file) { Copy-Item -LiteralPath $file (Join-Path $work $name) } }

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

$env:THEEND_PROJECTS_ROOT = $projects
$env:DOTNET_ROOT = $dotnetRoot
$env:THEEND_QUIET_WINDOW = '1' # The window stays behind the author's programs.
$env:THEEND_SETTINGS_ROOT = Join-Path $work 'editor-settings' # The author's layout and settings are not touched at all.
$code = 0
try {
    foreach ($phase in 'author', 'reopen', 'load') {
        $editor = Start-Process $exe -ArgumentList @('--web-root', $webRoot) -WorkingDirectory (Split-Path $exe) -PassThru
        try {
            $ErrorActionPreference = 'Continue'
            & python (Join-Path $engineRoot 'scripts/p0-008-slice.py') $phase $work $editor.Id
            if ($LASTEXITCODE -ne 0) { $code = 1 }
            $ErrorActionPreference = 'Stop'
        } finally {
            if (-not $editor.HasExited) {
                Close-EditorGracefully $editor
                if (-not $editor.WaitForExit(15000)) { Stop-Process -Id $editor.Id -Force; Write-Output "FAIL editor did not close after $phase"; $code = 1 }
            } else { Write-Output "FAIL editor exited during $phase"; $code = 1 }
        }
        if ($code -ne 0) { break }
    }
} finally {
    Remove-Item Env:\THEEND_PROJECTS_ROOT
    foreach ($name in $settings) {
        $saved = Join-Path $work $name; $file = Join-Path $userData $name
        if (Test-Path -LiteralPath $saved) { Copy-Item -LiteralPath $saved $file -Force } elseif (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file }
    }
}
$crashAfter = if (Test-Path -LiteralPath $crashLog) { (Get-Item -LiteralPath $crashLog).Length } else { 0 }
if ($crashAfter -ne $crashBefore) { Write-Output 'FAIL the editor logged a crash:'; Get-Content -LiteralPath $crashLog -Tail 12 -Encoding UTF8; $code = 1 } else { Write-Output 'No crashes logged.' }
if (Compare-Object $before @(Get-WorldHashes)) { Write-Output 'FAIL real worlds changed'; $code = 1 } else { Write-Output 'Real worlds unchanged.' }
Remove-Item -LiteralPath $projects -Recurse -Force -ErrorAction SilentlyContinue
Write-Output "Evidence: $work"
exit $code
