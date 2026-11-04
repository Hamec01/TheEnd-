# One command for everything that can be verified. Each section runs even if an earlier one failed; the summary says what passed.
#   powershell -NoProfile -ExecutionPolicy Bypass -File engine\verify.ps1
#   -Live      also runs the real editor window, with and without the web panel and Composer (opens a window; close your editor first)
#   -Composer  also runs Asset Composer types and tests from THEEND_ASSET_COMPOSER_ROOT or E:\vectoreditor\artifacts\asset-composer
#   -Bench     also runs the benchmark scenes in Release and saves the JSON next to the log
#   -UserWorlds lets check.ps1 read real worlds (see check.ps1)
param([switch]$Live, [switch]$Composer, [switch]$Bench, [switch]$UserWorlds)
$engine = $PSScriptRoot
$repo = Split-Path $engine
$dotnet = Join-Path $engine '.tools/dotnet/dotnet.exe'
$composerRoot = if ($env:THEEND_ASSET_COMPOSER_ROOT) { $env:THEEND_ASSET_COMPOSER_ROOT } else { 'E:\vectoreditor\artifacts\asset-composer' }
$out = Join-Path ([IO.Path]::GetTempPath()) ('theend-verify-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Force $out | Out-Null
$ps = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File')
$results = New-Object System.Collections.ArrayList

function Invoke-Section([string]$name, [string]$directory, [string]$exe, [string[]]$arguments) {
    $log = Join-Path $out (($name -replace '[^a-zA-Z0-9]+', '-') + '.log')
    $started = Get-Date
    Push-Location $directory
    try {
        $previous = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
        & $exe @arguments *>&1 | Out-File -LiteralPath $log -Encoding utf8
        $code = $LASTEXITCODE
        $ErrorActionPreference = $previous
    } catch { $code = 1; $_ | Out-String | Add-Content -LiteralPath $log } finally { Pop-Location }
    $seconds = [math]::Round(((Get-Date) - $started).TotalSeconds)
    $status = if ($code -eq 0) { 'PASS' } else { 'FAIL' }
    [void]$results.Add([pscustomobject]@{ Section = $name; Status = $status; Seconds = $seconds; Log = $log })
    Write-Output ("{0,-4}  {1,4} s  {2}" -f $status, $seconds, $name)
}

$checkArguments = $ps + @((Join-Path $engine 'check.ps1')); if ($UserWorlds) { $checkArguments += '-UserWorlds' }
Invoke-Section 'engine contracts boundaries build checks' $engine 'powershell' $checkArguments
Invoke-Section 'frontend types' (Join-Path $repo 'apps/frontend') 'npx.cmd' @('tsc', '--noEmit', '-p', 'tsconfig.json')
Invoke-Section 'frontend tests' (Join-Path $repo 'apps/frontend') 'npx.cmd' @('vitest', 'run')
Invoke-Section 'backend types' (Join-Path $repo 'apps/backend') 'npx.cmd' @('tsc', '-p', 'tsconfig.json', '--noEmit')
Invoke-Section 'backend tests' (Join-Path $repo 'apps/backend') 'npx.cmd' @('vitest', 'run', 'src')
Invoke-Section 'old rules tests' (Join-Path $repo 'packages/rpg-domain') 'npx.cmd' @('vitest', 'run', 'src')
Invoke-Section 'old content validation' $repo 'npm.cmd' @('run', 'content:validate', '--workspace', '@theend/backend')
if ($Composer) {
    Invoke-Section 'composer types' $composerRoot 'npx.cmd' @('tsc', '-p', 'tsconfig.json', '--noEmit')
    Invoke-Section 'composer tests' $composerRoot 'npx.cmd' @('vitest', 'run')
}
if ($Live) {
    # The web panel checks the wire format strictly: an old build refuses projects with newer fields.
    Invoke-Section 'web panel build' (Join-Path $repo 'apps/frontend') 'npm.cmd' @('run', 'build')
    $slice = Join-Path $engine 'run-e2e-slice.ps1'
    Invoke-Section 'live editor' $engine 'powershell' ($ps + @($slice))
    Invoke-Section 'live editor without web panel' $engine 'powershell' ($ps + @($slice, '-NoWebPanel'))
    Invoke-Section 'editor smoke matrix' $engine 'powershell' ($ps + @((Join-Path $engine 'run-p1-001.ps1')))
    Invoke-Section 'live editor without composer' $engine 'powershell' ($ps + @($slice, '-NoComposer'))
    Invoke-Section 'author to player slice with restarts' $engine 'powershell' ($ps + @((Join-Path $engine 'run-p0-008.ps1')))
}
if ($Bench) {
    Invoke-Section 'benchmark scenes' $engine $dotnet @('run', '--project', 'src/TheEnd.Tools', '-c', 'Release', '--', 'benchmark-game')
}

$failed = @($results | Where-Object Status -eq 'FAIL')
Write-Output ''
Write-Output ("{0} sections, {1} failed. Logs: {2}" -f $results.Count, $failed.Count, $out)
foreach ($item in $failed) { Write-Output ("FAILED: {0} -> {1}" -f $item.Section, $item.Log) }
$notRun = @(); if (-not $Live) { $notRun += 'live editor (-Live)' }; if (-not $Composer) { $notRun += 'Asset Composer (-Composer)' }; if (-not $Bench) { $notRun += 'benchmarks (-Bench)' }
if ($notRun.Count -gt 0) { Write-Output ('Not run: ' + ($notRun -join ', ')) }
if ($failed.Count -gt 0) { exit 1 }
exit 0
