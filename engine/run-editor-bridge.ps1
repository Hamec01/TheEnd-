$ErrorActionPreference = 'Stop'
if (-not $env:THEEND_PYTHON) {
    $bundledPython = Join-Path $env:USERPROFILE '.cache/codex-runtimes/codex-primary-runtime/dependencies/python/python.exe'
    if (Test-Path -LiteralPath $bundledPython) { $env:THEEND_PYTHON = $bundledPython }
    else { $env:THEEND_PYTHON = (Get-Command python).Source }
}
$dotnetExe = Join-Path $PSScriptRoot '.tools/dotnet/dotnet.exe'
if (-not (Test-Path -LiteralPath $dotnetExe)) { $dotnetExe = (Get-Command dotnet).Source }
& $dotnetExe run --project (Join-Path $PSScriptRoot 'src/TheEnd.EditorBridge/TheEnd.EditorBridge.csproj') --no-launch-profile
exit $LASTEXITCODE
