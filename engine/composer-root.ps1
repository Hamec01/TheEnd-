# Where Asset Composer is. The same order as ComposerPackLibrary.ComposerRoot and tools/sync-composer-sprites.py:
# the THEEND_ASSET_COMPOSER_ROOT variable, then the folder beside the game's, then the old place.
function Get-ComposerRoot {
    if ($env:THEEND_ASSET_COMPOSER_ROOT) { return $env:THEEND_ASSET_COMPOSER_ROOT }
    $saved = [Environment]::GetEnvironmentVariable('THEEND_ASSET_COMPOSER_ROOT', 'User')
    if ($saved) { return $saved }
    $beside = Join-Path (Split-Path (Split-Path $PSScriptRoot)) 'asset-composer\artifacts\asset-composer'
    $old = 'E:\vectoreditor\artifacts\asset-composer'
    if (-not (Test-Path -LiteralPath $beside) -and (Test-Path -LiteralPath $old)) { return $old }
    return $beside
}
