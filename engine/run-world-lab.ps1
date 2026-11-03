$ErrorActionPreference = 'Stop'
$engineRoot = $PSScriptRoot
$localDotnet = Join-Path $engineRoot '.tools/dotnet/dotnet.exe'
if (Test-Path -LiteralPath $localDotnet) { $dotnetExe = $localDotnet }
else { $dotnetExe = (Get-Command dotnet -ErrorAction Stop).Source }
& $dotnetExe run --project (Join-Path $engineRoot 'src/TheEnd.WorldLab/TheEnd.WorldLab.csproj')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
