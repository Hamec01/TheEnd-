$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'composer-root.ps1')
$composerRoot = Get-ComposerRoot
$viteScript = Join-Path $composerRoot 'node_modules/vite/bin/vite.js'
if (-not (Test-Path -LiteralPath $viteScript)) { throw "Asset Composer dependencies not found: $viteScript" }
$nodeExe = (Get-Command node).Source
& $nodeExe $viteScript --config (Join-Path $composerRoot 'vite.config.ts') --host 127.0.0.1 --port 5175 --strictPort
exit $LASTEXITCODE
