# Makra

Jednoduchá aplikace pro Windows 11 na nahrávání a přehrávání maker: pohyby myši, kliky, kolečko a klávesnice.

## Stažení

Hotový **Makra.exe** je v [Releases](https://github.com/nacelnik028/macro_recorder/releases/latest). Stačí ho stáhnout a spustit,
nic se neinstaluje (potřebuje jen .NET Framework 4.8, který je součástí Windows 10 i 11).

Při prvním spuštění může Windows ukázat modré okno SmartScreen („Systém Windows ochránil váš počítač“), protože EXE
není digitálně podepsané. Klikni na **Další informace → Přesto spustit**.

## Ovládání

| Klávesa | Co dělá |
|---|---|
| **F9** | spustí / zastaví nahrávání (funguje i když je okno schované) |
| **F10** | přehraje vybrané makro (znovu F10 = zastavit) |
| **Esc** | okamžitě zastaví přehrávání |

- Po nahrání se makro uloží jako „Makro 1“, „Makro 2“… Kliknutím na název ho přejmenuješ.
- Kroky jde upravit dvojklikem: pozice kliku (tlačítko **Zaměřit**), klávesa, pauza, text atd.
- **Přidat krok** umí vložit klik, klávesu (i Ctrl+C apod.), napsání textu, pauzu nebo kolečko.
- **⋯** → odstranit všechny pohyby myši, zrušit pauzy, duplikovat nebo smazat makro.
- **Ctrl+Z** vrátí poslední úpravu kroků.
- Makra jsou uložená v `%APPDATA%\Makra\makra` (JSON soubory).

## Instalace / aktualizace

```powershell
powershell -ExecutionPolicy Bypass -File .\instalovat.ps1
```

Sestaví aplikaci (vestavěným .NET Frameworkem ve Windows, nic se nestahuje), zkopíruje ji do
`%LOCALAPPDATA%\Programs\Makra` a vytvoří zástupce v nabídce Start. Pak stačí Win → „Makra“.

Odinstalace: `odinstalovat.ps1` (uložená makra zůstanou).

## Omezení

- Hry s anti-cheatem často simulovaný vstup ignorují.
- Pro ovládání programů spuštěných jako správce musí i Makra běžet jako správce.
