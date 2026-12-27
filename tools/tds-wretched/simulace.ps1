# Vyzkouší makro na simulované hře, na skutečnou myš ani hru nesahá.
#   .\tools\tds-wretched\simulace.ps1 cesta\k\makru.makro              všechny scénáře najednou, asi 8 minut
#   .\tools\tds-wretched\simulace.ps1 cesta\k\makru.makro "zpoždění"   jen scénáře s tímto textem v názvu
param([Parameter(Mandatory = $true)][string]$Makro, [string]$Scenar = "")
$ErrorActionPreference = "Stop"
$root = Split-Path (Split-Path $PSScriptRoot)
$app = Join-Path $root "build\Makra.exe"
if (-not (Test-Path $app)) { throw "Chybí $app. Nejdřív spusť testy.ps1, ten aplikaci sestaví." }
$makroPlne = (Resolve-Path $Makro).Path
$out = Join-Path $root "build\simulace-wretched"
New-Item -ItemType Directory -Force $out | Out-Null
Copy-Item $app $out -Force
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /optimize /platform:x64 "/r:$out\Makra.exe" /r:System.Drawing.dll /r:System.Core.dll "/out:$out\Simulator.exe" (Join-Path $PSScriptRoot "Simulator.cs")
if ($LASTEXITCODE -ne 0) { throw "Simulátor se nepodařilo přeložit." }
[Console]::OutputEncoding = [Text.Encoding]::UTF8
& "$out\Simulator.exe" $makroPlne $out $Scenar
$kod = $LASTEXITCODE
"Podrobné záznamy: $out\log*.txt"
exit $kod
