$ErrorActionPreference = 'Stop'
$composerRoot = $env:THEEND_ASSET_COMPOSER_ROOT
if (-not $composerRoot) { $composerRoot = 'E:\vectoreditor\artifacts\asset-composer' }
$viteScript = Join-Path $composerRoot 'node_modules/vite/bin/vite.js'
if (-not (Test-Path -LiteralPath $viteScript)) { throw "Asset Composer dependencies not found: $viteScript" }
$nodeExe = (Get-Command node).Source
& $nodeExe $viteScript --config (Join-Path $composerRoot 'vite.config.ts') --host 127.0.0.1 --port 5175 --strictPort
exit $LASTEXITCODE
