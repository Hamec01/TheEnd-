param([switch]$UserWorlds) # -UserWorlds also reads real worlds in %LOCALAPPDATA%\TheEnd\projects; opening one may compact its history.
$ErrorActionPreference = 'Stop'
if ($UserWorlds) { $env:THEEND_CHECK_USER_WORLDS = '1' }
$engineRoot = $PSScriptRoot
$dotnetExe = Join-Path $engineRoot '.tools/dotnet/dotnet.exe'
if (-not (Test-Path -LiteralPath $dotnetExe)) { $dotnetExe = (Get-Command dotnet).Source }
Push-Location $engineRoot
try {
    & python scripts/generate-foundation-contracts.py --check
    if ($LASTEXITCODE -ne 0) { throw 'Foundation generated contracts are stale.' }
    & python scripts/check-architecture.py
    if ($LASTEXITCODE -ne 0) { throw 'Module boundaries violated.' }
    & node scripts/generate-foundation-fixtures.cjs
    if ($LASTEXITCODE -ne 0) { throw 'Foundation fixtures failed.' }
    & node scripts/generate-parity-fixtures.cjs
    if ($LASTEXITCODE -ne 0) { throw 'Could not execute original TypeScript sources.' }
    & $dotnetExe build TheEnd.Engine.slnx --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    & $dotnetExe run --project tests/TheEnd.Checks --no-build
    if ($LASTEXITCODE -ne 0) { throw 'Checks failed.' }
} finally { Pop-Location }
