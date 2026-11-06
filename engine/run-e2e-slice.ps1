# End-to-end slice in the real editor window, on an isolated projects folder. Real worlds are never opened.
# Editor settings are restored afterwards; the frame cache in %LOCALAPPDATA%\TheEnd\cache may grow.
# -NoWebPanel starts the editor as if the React build did not exist; -NoComposer as if the Asset Composer folder did not.
param([switch]$NoWebPanel, [switch]$NoComposer)
$ErrorActionPreference = 'Stop'
$engineRoot = $PSScriptRoot
$dotnetRoot = Join-Path $engineRoot '.tools/dotnet'
$webRoot = if ($NoWebPanel) { Join-Path ([IO.Path]::GetTempPath()) 'theend-no-web-panel' } else { Join-Path (Split-Path $engineRoot) 'apps/frontend/dist' }
$exe = Join-Path $engineRoot 'src/TheEnd.EditorHost/bin/Debug/net10.0-windows/TheEnd.EditorHost.exe'
if (Get-Process TheEnd.EditorHost -ErrorAction SilentlyContinue) { throw 'The editor is running. Close it first: this script does not touch your window.' }
& (Join-Path $dotnetRoot 'dotnet.exe') build (Join-Path $engineRoot 'src/TheEnd.EditorHost') --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

$userData = Join-Path $env:LOCALAPPDATA 'TheEnd'
$work = Join-Path ([IO.Path]::GetTempPath()) ('theend-e2e-' + [Guid]::NewGuid().ToString('N'))
$projects = Join-Path $work 'projects'; New-Item -ItemType Directory -Force $projects | Out-Null
function Get-WorldHashes { Get-ChildItem (Join-Path $userData 'projects') -Recurse -Filter project.json -ErrorAction SilentlyContinue | ForEach-Object { (Get-FileHash $_.FullName).Hash + ' ' + $_.FullName } }
$before = @(Get-WorldHashes)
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
if ($NoComposer) { $env:THEEND_COMPOSER_PACKS = Join-Path $work 'no-composer' }
$editor = $null; $code = 1
try {
    $editor = Start-Process $exe -ArgumentList @('--web-root', $webRoot) -WorkingDirectory (Split-Path $exe) -PassThru
    $ErrorActionPreference = 'Continue'
    & python (Join-Path $engineRoot 'scripts/e2e-slice.py') $work $editor.Id $(if ($NoComposer) { 'no-composer' })
    $code = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'
    if ($editor.HasExited) { Write-Output 'FAIL editor exited during the scenario'; $code = 1 }
} finally {
    if ($editor -and -not $editor.HasExited) {
        Close-EditorGracefully $editor
        if (-not $editor.WaitForExit(15000)) { Stop-Process -Id $editor.Id -Force }
    }
    Remove-Item Env:\THEEND_PROJECTS_ROOT
    if ($NoComposer) { Remove-Item Env:\THEEND_COMPOSER_PACKS }
    foreach ($name in $settings) {
        $saved = Join-Path $work $name; $file = Join-Path $userData $name
        if (Test-Path -LiteralPath $saved) { Copy-Item -LiteralPath $saved $file -Force } elseif (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file }
    }
}
$after = @(Get-WorldHashes)
if (Compare-Object $before $after) { Write-Output 'FAIL real worlds changed'; $code = 1 } else { Write-Output 'Real worlds unchanged.' }
Remove-Item -LiteralPath $projects -Recurse -Force
Write-Output "Evidence: $work"
exit $code
