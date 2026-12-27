# Makro TDS – Wretched Front a krok „Srovnat polohu“

**Záměr:** makro, které samo hraje Tower Defense Simulator (mapa Wretched Front, Hardcore) podle videa a po prohře dá Restart Match.
Nejspíš kvůli gemům. Důležitá je spolehlivost bez dozoru.

## Co makro dělá

1. Ověří, že ve slotech 1–4 jsou Farm, Boomerang, Crook Boss a Minigunner. Jinak se zastaví.
2. Když postava nestojí na místě z videa: kamera shora, oddálit, dojít (S, D, S, D, S) a **srovnat polohu**. Po restartu se jen ověří.
3. Postaví 2 farmy, dá READY a pak staví a vylepšuje v pořadí z videa: 9× Farm, 1× Boomerang, 3× Crook Boss, 6× Minigunner.
4. Konec zápasu hlídá na pozadí, klikne na Restart Match a začne znovu. Bez limitu.

## Meze

- Nikdy neklikne na Return To Lobby, Restart Wave, Sell, zámek rychlosti ani na nic za tikety nebo Robux.
- Hraje jen v okně hry. Věž, která nejde postavit, se po omezeném počtu pokusů přeskočí.
- Když se hra nehýbe (stojí odpočet vlny), makro se zastaví.
- Vynechané zbytečné kroky z videa: farma zrušená klávesou Q, 4 stisky E bez účinku, Minigunner bez peněz, klikání naprázdno.
- Hodnoty platí pro 3840×2160 a hru na celou obrazovku. `tools/tds` se nemění.

## Přístupy

| Přístup | Proč ano / ne |
|---|---|
| Přehrát chůzi jen podle času | Chyba 0,1 s posune mapu asi o 65 bodů, skoro o půl farmy. |
| Zkoušet krátké kroky a čekat na shodu obrázku | Shoda neříká, kterým směrem jít. |
| **Nový krok „Srovnat polohu“ (vybráno)** | Najde obrázek na obrazovce, z posunu pozná směr i délku a postavu dorovná. |

## Srovnat polohu

- Krok má oblast, obrázek, nejmenší shodu, povolenou odchylku v bodech, nejdelší čas a co potom (jako ostatní čekání).
- Hledá obrázek do vzdálenosti 600 bodů od původního místa. Mapa vpravo = D, vlevo = A, dole = S, nahoře = W.
- Délku stisku počítá z rychlosti chůze a tu si po každém kroku opraví podle skutečného posunu.
- Hotovo je, až dvě měření po sobě sedí. Bez nalezeného obrázku nikdy nikam nejde.
- `IScreen` se nemění, hledání je v samostatném rozhraní `IImageFinder`, aby `tools/tds/Simulator.cs` šel dál přeložit.
