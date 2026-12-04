# Sestaví aplikaci Makra a nainstaluje ji pro aktuálního uživatele.
# Po instalaci ji najdeš v nabídce Start nebo ve vyhledávání Windows pod názvem "Makra".
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot

$msbuild = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe"
Write-Host "Sestavuji…" -ForegroundColor Cyan
& $msbuild (Join-Path $root "src\Makra.csproj") /nologo /v:m /p:Configuration=Release |
    Where-Object { $_ -notmatch "MSB3644|MSB3270" }
if ($LASTEXITCODE -ne 0) { throw "Sestavení selhalo." }

$target = Join-Path $env:LOCALAPPDATA "Programs\Makra"
$exe = Join-Path $target "Makra.exe"
New-Item -ItemType Directory -Force $target | Out-Null

# běžící Makra je potřeba zavřít, jinak nejde soubor přepsat
$running = Get-Process Makra -ErrorAction SilentlyContinue
if ($running) {
    Write-Host "Zavírám běžící Makra…" -ForegroundColor Yellow
    $running | ForEach-Object { $_.CloseMainWindow() | Out-Null }
    Start-Sleep -Seconds 2
    Get-Process Makra -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Milliseconds 300
}

Copy-Item (Join-Path $root "build\Makra.exe") $exe -Force

# zástupce v nabídce Start (= najde se i přes vyhledávání)
$lnk = Join-Path ([Environment]::GetFolderPath("Programs")) "Makra.lnk"
$shell = New-Object -ComObject WScript.Shell
$s = $shell.CreateShortcut($lnk)
$s.TargetPath = $exe
$s.WorkingDirectory = $target
$s.Description = "Nahrávání a přehrávání maker myši a klávesnice"
$s.IconLocation = "$exe,0"
$s.Save()

Write-Host ""
Write-Host "Hotovo!" -ForegroundColor Green
Write-Host "  Aplikace:  $exe"
Write-Host "  Zástupce:  $lnk"
Write-Host "  Spuštění:  stiskni Win a napiš 'Makra'"
