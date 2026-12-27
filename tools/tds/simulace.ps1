# Vyzkouší makro na simulované hře, na skutečnou myš ani hru nesahá.
#   .\tools\tds\simulace.ps1 cesta\k\makru.makro              všechny scénáře najednou, 1 až 3 minuty
#   .\tools\tds\simulace.ps1 cesta\k\makru.makro "zpozdeni"   jen scénáře s tímto textem v názvu
# Makro bez tiketů hraje na 1x, proto mu dej víc času: -Sekund 230
param([Parameter(Mandatory = $true)][string]$Makro, [string]$Scenar = "", [int]$Sekund = 0)
$ErrorActionPreference = "Stop"
$root = Split-Path (Split-Path $PSScriptRoot)
$app = Join-Path $root "build\Makra.exe"
if (-not (Test-Path $app)) { throw "Chybí $app. Nejdřív spusť testy.ps1, ten aplikaci sestaví." }
$makroPlne = (Resolve-Path $Makro).Path
$out = Join-Path $root "build\simulace"
New-Item -ItemType Directory -Force $out | Out-Null
Copy-Item $app $out -Force
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /nowarn:0169,0649 /platform:x64 "/r:$out\Makra.exe" /r:System.Drawing.dll /r:System.Core.dll "/out:$out\Simulator.exe" (Join-Path $PSScriptRoot "Simulator.cs")
if ($LASTEXITCODE -ne 0) { throw "Simulátor se nepodařilo přeložit." }
& "$out\Simulator.exe" $makroPlne $out $Sekund $Scenar
"Podrobné záznamy: $out\log*.txt"
