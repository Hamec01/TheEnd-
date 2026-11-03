$ErrorActionPreference = 'Stop'
$pythonExe = $env:THEEND_PYTHON
if (-not $pythonExe) {
    $bundledPython = Join-Path $env:USERPROFILE '.cache/codex-runtimes/codex-primary-runtime/dependencies/python/python.exe'
    if (Test-Path -LiteralPath $bundledPython) { $pythonExe = $bundledPython }
    else { $pythonExe = (Get-Command python).Source }
}
& $pythonExe -m unittest discover -s (Join-Path $PSScriptRoot 'tests') -p test_sprite_pipeline.py -v
if ($LASTEXITCODE -ne 0) { throw 'Sprite pipeline checks failed.' }
