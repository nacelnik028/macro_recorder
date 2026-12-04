# Odebere aplikaci Makra (program a zástupce ve Startu).
# Uložená makra ve složce %APPDATA%\Makra zůstanou – smaž je ručně, pokud je nechceš.
$target = Join-Path $env:LOCALAPPDATA "Programs\Makra"
$lnk = Join-Path ([Environment]::GetFolderPath("Programs")) "Makra.lnk"

Get-Process Makra -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 300
if (Test-Path $lnk) { Remove-Item $lnk -Force }
if (Test-Path $target) { Remove-Item $target -Recurse -Force }

Write-Host "Makra byla odinstalována." -ForegroundColor Green
Write-Host "Tvoje makra zůstala ve složce: $(Join-Path $env:APPDATA 'Makra')"
