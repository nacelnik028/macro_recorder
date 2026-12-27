# Sestaví aplikaci i testy a testy spustí. Volitelně jen část: .\testy.ps1 Recorder
param([string]$Filtr = "")
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$msbuild = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe"
foreach ($proj in "src\Makra.csproj", "tests\MakraTesty.csproj") {
    & $msbuild (Join-Path $root $proj) /nologo /v:m /p:Configuration=Release |
        Where-Object { $_ -notmatch "MSB3644|MSB3270" }
    if ($LASTEXITCODE -ne 0) { throw "Sestavení $proj selhalo." }
}
[Console]::OutputEncoding = [Text.Encoding]::UTF8
& (Join-Path $root "build\testy\MakraTesty.exe") $Filtr
exit $LASTEXITCODE
