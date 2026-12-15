# Keeps one PowerShell alive for a whole check run: reads one JSON request a line, runs ui-control.ps1, answers with one JSON line.
# JSON goes as plain ASCII (\uXXXX) both ways, so the console code page cannot spoil Russian names.
$ErrorActionPreference = 'Stop'
$global:UiControlTabs = @{ '' = '' } # not empty, so that it counts as present
$control = Join-Path $PSScriptRoot 'ui-control.ps1'
while ($null -ne ($line = [Console]::In.ReadLine())) {
    $request = ConvertFrom-Json $line; $arguments = @{}
    foreach ($field in $request.PSObject.Properties) { $arguments[$field.Name] = $field.Value }
    # As with a separate process, an error gives an empty answer, not the end of the run.
    try { $text = (@(& $control @arguments) -join "`n").Trim() } catch { $text = '' }
    $ascii = [regex]::Replace((ConvertTo-Json @{ answer = [string]$text } -Compress), '[^\x00-\x7f]', { param($m) '\u{0:x4}' -f [int][char]$m.Value })
    [Console]::Out.WriteLine($ascii); [Console]::Out.Flush()
}
