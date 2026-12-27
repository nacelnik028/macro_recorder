# Makro pro Tower Defense Simulator

Vzor, jak podle videa sestavit složité makro a vyzkoušet ho dřív, než se pustí do skutečné hry.

| Soubor | K čemu je |
|---|---|
| `generator.py` | Složí makro „TDS – Unknown Garden“ z hodnot změřených na videu. |
| `obrazky/` | Výřezy z videa, podle kterých makro pozná, co je na obrazovce. |
| `Simulator.cs` | Zjednodušená hra. Makro v ní přehrává skutečný přehrávač z Makry. |
| `simulace.ps1` | Přeloží simulátor a pustí v něm makro. |
| [sablona-promptu.md](sablona-promptu.md) | Text pro AI, když chceš podobné makro pro jinou mapu nebo hru. |

## Sestavení makra

Potřebuje Python s balíčkem Pillow. Spouští se ze složky projektu.

```powershell
python tools\tds\generator.py build\tds.makro
```

Tohle makro hraje na 2× a každý zápas stojí 1 Timescale Ticket. Varianta na 1× bez tiketů:

```powershell
python tools\tds\generator.py build\tds-bez-tiketu.makro bez
```

Hotový soubor načte Makra tlačítkem **Import**.

## Zkouška na simulované hře

Nejdřív musí být sestavená aplikace (`testy.ps1`). Simulace nehýbe myší a na hru nesahá.

```powershell
powershell -ExecutionPolicy Bypass -File .\tools\tds\simulace.ps1 build\tds.makro
```

Všech 16 scénářů běží najednou, asi 2 minuty. U každého se vypíše, jestli věže stojí na správných místech („OK za … s“),
rychlost a počet tiketů. Za makro jen část názvu scénáře spustí vybrané scénáře. Makru bez tiketů přidej čas: `-Sekund 230`.

U makra s tikety se tři scénáře mají zastavit samy a vypsat „RESTART NEPROBEHL“, protože hra v nich nabídne něco jiného
než 1 tiket: „okno s jinou cenou“, „dosly tikety, jine okno“ a „dosly tikety, nabidka Robuxu“.

## Jiná mapa nebo hra

- V `generator.py` změň místa, barvy, ceny a seznam věží `T`, v `obrazky/` vyměň výřezy.
- Hodnoty platí pro obrazovku 3840×2160 a video 1920×1080.
- `Simulator.cs` má stejná místa a ceny napsané zvlášť, uprav je také.
- Před každým klikem musí makro k místu dojet myší. Roblox zná polohu kurzoru jen z pohybu a klik by se jinak ztratil.
