# Šablona promptu pro další makro

Zkopíruj text v rámečku, doplň hranaté závorky a co neplatí, smaž. Je pro AI, která vidí soubory v tomhle počítači
(třeba Claude Code).

**Jak natočit video:** celé jedno kolo od začátku až po restart, na celou obrazovku a se zobrazenými klávesami. Kameru si nastav
hned na začátku a před důležitým klikem vteřinu počkej.

```text
Udělej mi makro do mé aplikace Makra, které bude hrát hru stejně jako já ve videu. Chci, aby bylo co nejspolehlivější.

VIDEO: [cesta k videu]
HRA: [např. Roblox – Tower Defense Simulator, mapa ...]
CO MÁ MAKRO DĚLAT: [např. postavit věže jako ve videu, počkat na konec zápasu, kliknout na Restart a začít znovu]
KOLIKRÁT: [např. 40 zápasů]
KDE HRA STOJÍ, KDYŽ MAKRO PUSTÍM: [např. na začátku mapy, je vidět READY]
CO SE MŮŽE POKAŽDÉ LIŠIT: [např. natočení kamery, rychlost peněz, výhra/prohra]
NA CO NESMÍ KLIKNOUT: [např. nákup za Robux, odchod do lobby, prodej věže]
CO SMÍ UTRATIT: [např. nic / 1 tiket za zápas]
ROZLIŠENÍ: obrazovka [3840×2160], video [1920×1080], hra na celou obrazovku

O APLIKACI
- Projekt: %USERPROFILE%\Documents\PC\projekty\macro. Nejdřív si přečti README.md, src/Models.cs (formát maker) a src/Player.cs (přehrávání).
- Vzor je ve složce tools/tds: generátor makra, výřezy z videa a simulovaná hra na zkoušení. Začni jejím README.md. Pro novou hru si udělej vlastní složku vedle, tools/tds neměň.
- Uložená makra jsou v %APPDATA%\Makra\makra. Můžeš si je přečíst, ale neměň je a nemaž.
- Výsledek mi dej jako soubor .makro, načtu ho v Makře tlačítkem Import.
- Když makru chybí nějaká funkce, můžeš ji do aplikace přidat. Napiš k ní testy a pusť testy.ps1. Aplikace je WPF, .NET Framework 4.8, jen C# 5.

JAK MÁ MAKRO FUNGOVAT
1. Projdi celé video po snímcích a vypiš si každý klik, klávesu, místo a čas. Souřadnice přepočítej z videa na obrazovku.
2. Nespoléhej na pevné časy. Před každým krokem čekej na to, co je na obrazovce: barvu, obrázek nebo číslo.
3. Po každé důležité akci ověř, že se povedla. Když ne, zkus ji znovu, ale s omezeným počtem pokusů.
4. Rozděl makro na pojmenované značky, ať se umí vrátit a pokračovat i zprostředka.
5. Konec zápasu hlídej pořád na pozadí.
6. Před každým klikem k místu dojeď myší pár malými pohyby a chvilku počkej. Roblox jinak o poloze kurzoru neví a klik se ztratí.
7. Když tlačítko nereaguje, zkus kliknout na jiné místo toho samého tlačítka.
8. Při delším čekání občas zmáčkni mezerník v náhodných intervalech kvůli AFK, ale nikdy při pokládání věže.
9. Než makro potvrdí cokoli za peníze nebo tikety, ověří text i cenu. Když nesedí, zastaví se a nic nepotvrdí.
10. Makro smí běžet jen v okně hry.

OVĚŘENÍ
- Zkontroluj barvy a obrázky na snímcích z videa: musí sedět, kde mají, a nikde jinde.
- Vyzkoušej makro na simulované hře se skutečným přehrávačem Makry (rozhraní IInputSink a IScreen). Zkus i ztracené kliky, zpoždění, přepnutí do jiného okna, nečitelná čísla a spuštění uprostřed zápasu.
- Řekni mi, co jsi ověřil a co se ukáže až ve skutečné hře.

PRAVIDLA
- Piš česky, stručně a jednoduše.
- Než začneš, řekni mi, jak jsi to pochopil, a zeptej se na nejasnosti.
- Nezavírej Makru ani hru bez zeptání. Když zrovna nějaké makro hraje, na nic nesahej.
- Když se něco zasekne, nejdřív si přečti %APPDATA%\Makra\posledni-prehravani.txt.
```
