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

Všechny tři klávesy jde v **Nastavení** změnit nebo úplně vypnout. Každé makro navíc může mít **vlastní klávesu**,
která ho přehraje odkudkoli.

### Přehrávání

- **Kolikrát přehrát**: 1 až 999 999krát, nebo **Neomezeně**, dokud makro nezastavíš.
- **Pauza mezi opakováními** a rychlost 0,25× až 10×.

### Kroky

- Psaní se nahraje jako jeden krok „Napsat text“, zkratka (Ctrl+C) nebo držená klávesa taky jako jeden.
  Pro hry jde spojování psaní v Nastavení vypnout.
- Dvojklikem krok upravíš: pozici kliku (tlačítko **Zaměřit**), klávesu, pauzu, text a tempo psaní.
- **Přidat krok** umí vložit klik, klávesu, text, pauzu, kolečko, čekání na barvu, číslo nebo obrázek, srovnání polohy, značku a skok.
- Ke každému kroku jde napsat poznámku, k čemu je.
- Pauza před krokem může být pokaždé trochu jiná: v úpravě kroku vyplň **Náhodně přidat až**.
- **Otočení kamery** ve hrách: když hra při držení pravého tlačítka drží kurzor na místě, nahraje se skutečný posun myši.
  „Odstranit všechny pohyby myši“ tyhle kroky nechá být.
- Kroky přetáhneš myší, **Ctrl+C / Ctrl+X / Ctrl+V** je přenese i do jiného makra, **Ctrl+Z / Ctrl+Y** vrátí a zopakuje úpravu.
- **⋯** → odstranit všechny pohyby myši, zrušit pauzy, duplikovat, exportovat nebo smazat makro.

### Čekání na obrazovku

Makro může počkat, až na obrazovce něco nastane:

- **Čekat na barvu**: v jednom bodě nebo kdekoli v oblasti. Nastavíš, jak přesně musí sedět.
- **Čekat na číslo**: přečte číslo ve vybrané oblasti (třeba peníze ve hře) a čeká, až bude aspoň nebo nejvýš tolik, kolik zadáš.
  Oblast vyber těsně kolem čísla. Hned po vybrání aplikace ukáže, co přečetla.
- **Čekat na obrázek**: porovnává vybrané místo s obrázkem a čeká, až bude stejné.
- **Srovnat polohu** (hry s kamerou shora): najde kus mapy na obrazovce a krátkými stisky W, A, S, D dovede postavu tam, kde mapa sedí s obrázkem. Když mapu nevidí, nikam nejde.

U každého čekání zvolíš, jak dlouho nejvýš čekat a co potom: zastavit makro, pokračovat, nebo skočit na značku.

### Značky, skoky a hlídání

- **Značka** pojmenuje část makra. **Skočit na značku** v ní pokračuje, takže jde krok zkusit znovu nebo část přeskočit.
  Skoku jde omezit počet opakování.
- **Hlídat pořád na pozadí** (volba u každého čekání): makro jde dál a kdykoli podmínka nastane, skočí na zvolenou značku.
  Hodí se třeba na konec zápasu, který může přijít kdykoli.
- **Hrát jen v okně**: když přepneš do jiného programu, makro pustí klávesy a počká, až se vrátíš.
- **⋯ → Co se dělo při posledním přehrávání** otevře záznam, ve kterém je vidět, na co makro čekalo a co přečetlo.
  Napsaný text se do něj neukládá.
- **Fotka při zastavení**: když se makro samo zastaví, uloží fotku celé obrazovky. Otevřeš ji tlačítkem **Ukázat fotku** ve zprávě
  o zastavení. Když ho zastavíš sám, fotka se neuloží.

### Seznam maker

- Hledání nad seznamem (Ctrl+F) funguje i bez háčků a čárek.
- Smazané makro najdeš v **Koši** a jde vrátit.
- **Export** uloží makro do souboru `.makro`, **Import** ho načte třeba na jiném počítači. Cizí makro si před spuštěním projdi,
  může dělat cokoli, co jde udělat myší a klávesnicí.
- Po zavření může aplikace zůstat běžet u hodin (Nastavení → Okno).

### Kde jsou data

Všechno je v `%APPDATA%\Makra`: makra v `makra` (JSON soubory), smazaná v `kos` a soubory, které nešly načíst, v `poskozene`.
Záznam posledního přehrávání je v `posledni-prehravani.txt`, pět posledních fotek obrazovky ze zastavení ve složce `zastaveni`.
Fotka ukazuje všechno, co bylo zrovna vidět na všech monitorech. Zůstává jen v počítači, před posláním si ji prohlédni.

**Pozor na hesla:** co při nahrávání napíšeš, uloží se do souboru v čitelné podobě.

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
- Čekání na barvu, číslo a obrázek čte to, co je na obrazovce vidět. Zakryté nebo minimalizované okno nevidí.
- Čekání na číslo čte jen číslice na jednom řádku. Drobné písmo (pod 20 bodů) přečíst nemusí, pak čeká dál.
- Místa na obrazovce platí pro rozlišení, ve kterém makro vzniklo.

## Vývoj

```powershell
powershell -ExecutionPolicy Bypass -File .\testy.ps1
```

Sestaví aplikaci i testy a testy spustí. Stačí k tomu Windows, nic dalšího se neinstaluje. Testy pracují ve vlastní dočasné složce,
uložených maker se nedotknou a nic neklikají ani nepíšou.

Ve složce [tools/tds](tools/tds/README.md) je vzor, jak složité makro sestavit skriptem a vyzkoušet na simulované hře.
