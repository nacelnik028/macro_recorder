# Wretched Front a „Srovnat polohu“ – postup

**Goal:** makro pro Wretched Front, které se samo srovná do polohy z videa, a k tomu nový krok v Makře.

**Architecture:** `ImagePattern.Find` najde posun předlohy, `IImageFinder` ho dá přehrávači, `Player` podle něj mačká W/A/S/D.
Makro skládá `tools/tds-wretched/generator.py`, zkouší ho simulátor se skutečným přehrávačem a kontrola nad snímky z videa.

**Tech Stack:** WPF, .NET Framework 4.8, C# 5; Python s Pillow.

**Spec:** ../specs/2026-12-27-wretched-front-design.md

## Global Constraints

- Jen C# 5, žádné stahování. `tools/tds` a uložená makra beze změny.
- Texty česky a stručně.

## Review Focus

- Obrázek není vidět (jiné okno, dialog): postava se nesmí hnout.
- Postavu něco blokuje: krok skončí časovým limitem, netočí se donekonečna.
- Rychlost chůze je jiná než čekaná: krok se ji naučí.
- Během srovnávání skončí zápas nebo se přepne okno: klávesa se pustí.
- Stará Makra krok nezná a při načtení ho zahodí: makro se zastaví s vysvětlením.

## Úkoly

- [x] 1. `ImagePattern.Find(int[] px, int w, int h, int areaW, int areaH, int baseX, int baseY) : ImageShift` (testy `Najde_posunuty_obrazek`, `Hledani_nezmate_jiny_obrazek`)
- [x] 2. `ActionKind.Align = 16`, `IImageFinder.Locate(...)`, `Player.Align` (testy `AlignTests`)
- [x] 3. Dialog kroku, nabídka Přidat krok, texty, README (testy v `UiTests`, `StorageTests`)
- [x] 4. `tools/tds-wretched`: výřezy, generátor, README
- [x] 5. `Kontrola.cs`: každá podmínka makra na snímcích z videa přes skutečný kód Makry
- [x] 6. `Simulator.cs`: celé zápasy, ztracené kliky, zpoždění, přepnutí okna, nečitelná čísla, spuštění uprostřed
- [x] 7. `testy.ps1`, předání `.makro`
