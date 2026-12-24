# Makes Asset Composer ready for the editor's panel. run-project-editor.ps1 calls it at every start; it can be run by hand too.
#   1. no Composer on this computer: offers to download it beside the game (once; -Download asks nothing);
#   2. new pictures of the game go into Composer's pack (tools/sync-composer-sprites.py);
#   3. the panel is built again when Composer's sources or packs changed (-Force: always).
# The editor works without Composer, so nothing here stops it: a failure is a warning and the last good panel stays.
param([switch]$Download, [switch]$Force)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'composer-root.ps1')
$repository = 'https://github.com/Hamec01/asset-composer.git'
$root = Get-ComposerRoot
$workspace = Split-Path (Split-Path $root)

# git, pnpm and vite write progress to stderr, which PowerShell 5.1 would take for an error.
function Invoke-Tool([string]$exe, [string[]]$arguments, [string]$directory) {
    $previous = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
    Push-Location -LiteralPath $directory
    try { & $exe @arguments | Out-Host; return $LASTEXITCODE } finally { Pop-Location; $ErrorActionPreference = $previous }
}

if (-not (Test-Path -LiteralPath (Join-Path $root 'package.json'))) {
    $declined = Join-Path $PSScriptRoot 'output/composer-declined.txt'
    if (-not $Download) {
        if (Test-Path -LiteralPath $declined) { Write-Output 'Asset Composer is not installed. To install it: engine\prepare-composer.ps1 -Download'; exit 0 }
        Add-Type -AssemblyName PresentationFramework
        $answer = [System.Windows.MessageBox]::Show("Asset Composer is not on this computer. Download it now (about 2 GB) to`n$workspace`n`nThe editor also works without it.", 'THE END - Editor', 'YesNo', 'Question')
        if ($answer -ne 'Yes') {
            New-Item -ItemType Directory -Force (Split-Path $declined) | Out-Null
            Set-Content -LiteralPath $declined 'Delete this file to be asked about Asset Composer again.'
            exit 0
        }
    }
    if ((Test-Path -LiteralPath $workspace) -and (Get-ChildItem -LiteralPath $workspace -Force | Select-Object -First 1)) { Write-Warning "Asset Composer was not downloaded: $workspace is not empty."; exit 1 }
    if (-not (Get-Command git -ErrorAction SilentlyContinue)) { Write-Warning 'Asset Composer was not downloaded: git is not installed.'; exit 1 }
    # Some of its paths are longer than Windows allows by default.
    if ((Invoke-Tool 'git' @('clone', '-c', 'core.longpaths=true', $repository, $workspace) (Split-Path $PSScriptRoot)) -ne 0) { Write-Warning 'Asset Composer was not downloaded, see above.'; exit 1 }
}

# New pictures first: the panel is built with their list.
if (Get-Command python -ErrorAction SilentlyContinue) {
    $env:PYTHONIOENCODING = 'utf-8'; $savedRoot = $env:THEEND_ASSET_COMPOSER_ROOT; $env:THEEND_ASSET_COMPOSER_ROOT = $root
    try { if ((Invoke-Tool 'python' @((Join-Path $PSScriptRoot 'tools/sync-composer-sprites.py')) $PSScriptRoot) -ne 0) { Write-Warning 'New pictures of the game were not copied into Asset Composer, see above.' } }
    finally { $env:THEEND_ASSET_COMPOSER_ROOT = $savedRoot }
} else { Write-Warning 'Python is not installed: new pictures of the game were not copied into Asset Composer.' }

$panel = Join-Path $root 'dist/theend'; $index = Join-Path $panel 'index.html'
function Test-PanelOld {
    if ($Force -or -not (Test-Path -LiteralPath $index)) { return $true }
    $built = (Get-Item -LiteralPath $index).LastWriteTimeUtc
    # What goes into the build: the code and the lists of the packs. Pictures are read from disk and need no build.
    $sources = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Recurse -File)
    $sources += @('index.html', 'vite.config.ts', 'package.json') | ForEach-Object { Get-Item -LiteralPath (Join-Path $root $_) }
    $sources += @(Get-ChildItem -LiteralPath (Join-Path $root 'public/asset-packs') -Directory | ForEach-Object { Get-ChildItem -LiteralPath $_.FullName -Filter '*.json' -File } | Where-Object Name -ne 'asset-composer-project.json')
    return @($sources | Where-Object { $_.LastWriteTimeUtc -gt $built }).Count -gt 0
}
if (-not (Test-PanelOld)) { Write-Output 'Asset Composer is up to date.'; exit 0 }
$node = (Get-Command node -ErrorAction SilentlyContinue).Source
if (-not $node) { Write-Warning 'Asset Composer panel was not rebuilt: node is not installed.'; exit 1 }
$vite = Join-Path $root 'node_modules/vite/bin/vite.js'
if (-not (Test-Path -LiteralPath $vite)) {
    Write-Output 'Installing what Asset Composer is built with (first time only)...'
    $env:ELECTRON_SKIP_BINARY_DOWNLOAD = '1' # its separate desktop version is not needed here
    $install = @('install', '--frozen-lockfile', '--filter', '@workspace/asset-composer...')
    $code = if (Get-Command pnpm.cmd -ErrorAction SilentlyContinue) { Invoke-Tool 'pnpm.cmd' $install $workspace } else { Invoke-Tool 'npx.cmd' (@('--yes', 'pnpm@10.14.0') + $install) $workspace }
    if ($code -ne 0) { Write-Warning 'Asset Composer panel was not rebuilt: its packages were not installed, see above.'; exit 1 }
}

Write-Output 'Building the Asset Composer panel...'
# Built aside and put in place only when whole: a broken build must not take the working panel away.
$started = (Get-Date).ToUniversalTime()
$next = Join-Path $PSScriptRoot 'output/composer-panel'
$env:THEEND_EMBED = '1'
try { $code = Invoke-Tool $node @($vite, 'build', '--config', (Join-Path $root 'vite.config.ts'), '--outDir', $next, '--emptyOutDir', '--logLevel', 'error') $root }
finally { Remove-Item Env:\THEEND_EMBED }
if ($code -ne 0 -or -not (Test-Path -LiteralPath (Join-Path $next 'index.html'))) { Write-Warning 'Asset Composer panel was not rebuilt, see above. The editor uses the last good one.'; exit 1 }
# A source saved while the build ran must count as newer than the build.
(Get-Item -LiteralPath (Join-Path $next 'index.html')).LastWriteTimeUtc = $started
try {
    # File by file, the page last: Composer's own dev server may hold the folder, so it cannot be renamed. File names carry a hash
    # of what is in them, so the old page works until the new one is there.
    New-Item -ItemType Directory -Force (Join-Path $panel 'assets') | Out-Null
    Copy-Item -Path (Join-Path $next 'assets/*') -Destination (Join-Path $panel 'assets') -Recurse -Force
    Copy-Item -LiteralPath (Join-Path $next 'index.html') -Destination $index -Force
}
catch { Write-Warning "The new Asset Composer panel was not put in place: $($_.Exception.Message)"; exit 1 }
$current = @(Get-ChildItem -LiteralPath (Join-Path $next 'assets') -File | ForEach-Object Name)
Get-ChildItem -LiteralPath (Join-Path $panel 'assets') -File | Where-Object { $current -notcontains $_.Name } | Remove-Item -Force -ErrorAction SilentlyContinue
Write-Output 'Asset Composer panel is ready.'
exit 0
