# TDS – Wretched Front

Makro pro Tower Defense Simulator, mapa Wretched Front, Hardcore. Postaví 19 věží v pořadí z videa, po prohře dá
Restart Match a hraje znovu, dokud ho nezastavíš. Potřebuje Makru 1.3 (krok „Srovnat polohu“).

Hra musí být na celou obrazovku. Sloty: 1 Farm, 2 Boomerang, 3 Crook Boss, 4 Minigunner. Pro každou obrazovku je jiné makro:

| Obrazovka | Makro v Makře | Obrázky |
|---|---|---|
| 3840×2160 | TDS – Wretched Front | `obrazky/` |
| 1920×1280 | TDS – Wretched Front (1920×1280) | `obrazky-1920x1280/` |

## Použití

1. Vejdi do mapy a na nic nesahej. Makro spusť, když vidíš READY a bránu před sebou.
2. Makro sklopí a oddálí kameru, dojde na místo a dorovná ho podle obrázku mapy.
3. Můžeš ho spustit i uprostřed zápasu, když postava stojí na místě z videa.

Postava občas v náhodnou chvíli skočí, aby hra nevyhodila hráče za nečinnost. Skáče mezi věžemi, při čekání na peníze
i po dostavění, nikdy s věží v ruce.

Nikdy neklikne na Return To Lobby, Restart Wave, Sell ani zámek rychlosti. Tikety neutrácí.

## Soubory

| Soubor | K čemu je |
|---|---|
| `generator.py` | složí makro: `python tools/tds-wretched/generator.py vystup.makro [1920x1280]` |
| `obrazky*/` | výřezy z videa, podle kterých se makro dívá |
| `kontrola.ps1` | ověří všechny barvy, čísla a obrázky na snímcích z videa |
| `simulace.ps1` | zahraje makro na simulované hře i s poruchami, obrazovku pozná podle názvu makra |

Když hra změní vzhled, natoč nové video, uprav časy a oblasti ve `VYREZY`, pusť `generator.py --vyrezy` a pak `kontrola.ps1`.
Snímky připrav přesně příkazem ze začátku `kontrola.ps1`, jinak budou mít posunuté barvy.
