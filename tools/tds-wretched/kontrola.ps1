# Zkontroluje všechny podmínky makra na snímcích z videa stejným kódem, jakým se Makra dívá na obrazovku.
# Snímky si připrav takto (video 3840×2160):  ffmpeg -i video.mp4 -vf fps=2 -q:v 2 snimky\%05d.jpg
#   .\tools\tds-wretched\kontrola.ps1 cesta\k\makru.makro slozka-se-snimky
param([Parameter(Mandatory = $true)][string]$Makro, [Parameter(Mandatory = $true)][string]$Snimky, [string]$Fps = "2")
$ErrorActionPreference = "Stop"
$root = Split-Path (Split-Path $PSScriptRoot)
$app = Join-Path $root "build\Makra.exe"
if (-not (Test-Path $app)) { throw "Chybí $app. Nejdřív spusť testy.ps1, ten aplikaci sestaví." }
$out = Join-Path $root "build\kontrola"
New-Item -ItemType Directory -Force $out | Out-Null
Copy-Item $app $out -Force
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /optimize /platform:x64 "/r:$out\Makra.exe" /r:System.Drawing.dll /r:System.Core.dll "/out:$out\Kontrola.exe" (Join-Path $PSScriptRoot "Kontrola.cs")
if ($LASTEXITCODE -ne 0) { throw "Kontrolu se nepodařilo přeložit." }
[Console]::OutputEncoding = [Text.Encoding]::UTF8
& "$out\Kontrola.exe" (Resolve-Path $Makro).Path (Resolve-Path $Snimky).Path $out $Fps
"Výsledek: $out\kontrola.txt"
