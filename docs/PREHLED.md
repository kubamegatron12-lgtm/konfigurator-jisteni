# Konfigurátor jištění a kabeláže – souhrnný přehled projektu

Stav k 17. 12. 2026, verze **2.2.0**. Dokument shrnuje vše podstatné o aplikaci, aby šlo v jiném chatu pokračovat ve vývoji bez znalosti předchozí konverzace.

## 1. Co aplikace dělá

Konfigurátor navrhuje jištění, proudové chrániče a kabely koncových obvodů nízkého napětí podle ČSN / IEC. Uživatel vloží do projektu spotřebiče, aplikace pro každý obvod dimenzuje vodič, navrhne jistič nebo pojistku a proudový chránič a zkontroluje podmínky samočinného odpojení. Výsledek nakreslí do vícepólového schématu a sestaví kusovník s cenami. Výsledky jsou orientační návrh, který musí projektant ověřit podle platných norem a katalogů výrobců.

Jde o konfigurátor, ne o nástroj pro tvorbu projektové dokumentace; uživatel si výslovně přál zachovat základní funkce a dokumentační funkce nepřidávat.

## 2. Platforma (od verze 2.0)

| | |
|---|---|
| Technologie | C#, WPF, .NET 10 (LTS, podpora do 11/2028), téma Fluent (tmavé / světlé) |
| Cíl | Windows 10/11 x64, běhové prostředí .NET je součástí aplikace (self-contained) |
| Výstupy | `Konfigurator-jisteni-2.0.0-setup.exe` (NSIS), `Konfigurator-jisteni-2.0.0-portable.exe` (jeden soubor) |
| Ukončeno | Electron 33 (verze 1.x) a APK pro Android – na přání uživatele: aplikace má běžet nativně ve Windows, bez webových zbytků |

Aplikace neobsahuje Chromium, WebView ani HTML. Ikony rozhraní jsou systémové (Segoe Fluent Icons / Segoe MDL2 Assets), výkres kreslí vlastní vektorový prvek (`SheetView`), tisk a PDF jdou přes tiskový systém Windows (*Microsoft Print to PDF*), datasheety se otevírají ve výchozím prohlížeči.

## 3. Struktura

| Cesta | Obsah |
|---|---|
| `src/Kj.Core/Engine.cs` | tabulky a výpočty norem (Iz tab. B.52, kθ, kS, úbytek, Zs·Ia, pojistky gG, FV string) |
| `src/Kj.Core/Model.cs` | definice (`NET`, `EARTH`, `LOAD`, `ACDEF`, `DCT`, `HUM`, `FAM`, `PROT`), `Item`, `Project`, `Workspace`, `Store` (názvy v JSON shodné s verzí 1.x) |
| `src/Kj.Core/Calc.cs` | návrh a kontroly obvodů AC/DC/FV, ruční volba, souhrn projektu, kusovník |
| `src/Kj.Core/Forms.cs`, `Api.cs`, `Palette.cs` | formuláře vlastností a navazující úpravy; rozhraní JSON pro jiné aplikace (příkazy → odpovědi); paleta barev výkresu |
| `src/Kj.Core/Results.cs` | výsledky vyhodnocení (zprávy, KPI, ukazatele, navržené přístroje, kusovník) |
| `src/Kj.Core/Scene.cs`, `Schematic.cs` | výkres jako vektorová scéna (rozměry v j. 0,25 mm, rastr 20 j. = 5 mm), značky ČSN z `Data/symbols.json` |
| `src/Kj.Core/Session.cs` | zakázka a projekty, soubory `.kjz`/`.kjp`, úložiště `db-user.json`, kusovník zakázky, CSV, import ceníku |
| `src/Kj.Core/Portal.cs` | datový portál: artikly (klíč seznam|kód), číslo artiklu (zkratka výrobce.typ), popisy, vlastnosti, příslušenství, náhledy, import do správy artiklů, synchronizace, obchodní data CSV, .kja |
| `src/Kj.Core/Online.cs` | katalog OEZ Minia z PDF (PdfPig), ceny Schrack z e-shopu; přístup jen na weby výrobců |
| `src/Kj.Core/Data/` | `devices.json` (přístroje a kabely, ceny; skupiny terminal, psu, spd, elm = Weidmüller), `symbols.json` (bloky převedené 1:1 z DWG uživatele) |
| `src/Kj.Native/` | nativní knihovna `kjcore` (NativeAOT) s rozhraním C nad `Kj.Core.Api`; hlavička `include/kjcore.h`, ukázka `examples/c/`, testy `tests/c/`, popis `docs/C-API.md` |
| `src/Kj.App/` | WPF: `MainWindow*` (okno, lišta, navigátor, paleta, panely, správa výrobků, aktualizace, tisk, autotest), `PropertiesDialog`, `SheetView`, `SceneRenderer`, `Theme`, `UiKit` |
| `tests/Kj.Tests/` | xUnit: jádro, shoda výsledků a výkresu s verzí 1.6.0, soubory, CSV, parser OEZ |
| `installer/installer.nsi` | instalátor NSIS (Unicode, čeština, pro aktuálního uživatele) |
| `build.sh`, `build.ps1` | testy, publikace a sestavení instalátoru a přenosné verze do `dist/` |
| `.github/workflows/windows.yml` | Windows runner: testy, sestavení, autotest rozhraní, artefakty (instalátor, přenosná verze, snímky) |

## 4. Rozhraní

- **Hlavní okno:** nabídka (Soubor, Úpravy, Zobrazení, Vložit, Data, Nápověda), nástrojová lišta (zakázka, výběr projektu, tlačítko Projekt se souhrnem soustavy, vlastnosti, odstranit, zpět/znovu, zoom, Zprávy s odznakem, Seznam, Kusovník, Vyhodnocení, hledání), vlevo navigátor zakázky s filtrem a paleta Komponenty, uprostřed záložky stran `=AC…/1`, `=DC…/2` (a Správa výrobků, Aktualizace a ceníky), dole panel Správa zpráv / Seznam spotřebičů / Kusovník / Vodiče dle norem / DC složka / Srovnání výrobců, vpravo Vlastnosti a vyhodnocení, stavový řádek se souřadnicemi.
- **Dialog vlastností** (inspirovaný dialogem vlastností CAD, bez grafiky EPLAN): záhlaví se zobrazeným a úplným BMK, popisem funkce a stranou; skupina *Vlastnosti* s filtrem *Kategorie* a tabulkou *Vlastnost / Hodnota* (kategorie jako řádky, nápovědy pod hodnotou); karty *Artikly* a *Výsledky*; tlačítka OK, Storno, Převzít; průběžný výsledek návrhu ve spodní liště.
- **Ovládání:** vkládání klepnutím nebo tažením z palety, přesun tažením (rastr 5 mm) i šipkami, dvojklik/Enter vlastnosti, Delete, Ctrl+D, Ctrl+Z/Ctrl+Y (všechny úpravy), Ctrl+kolečko zoom, prostřední tlačítko posun, Ctrl+N/O/S/P.

## 5. Data uživatele a soubory

- Instalovaná verze: `%APPDATA%\Konfigurátor jištění a kabeláže\db-user.json` – stejné místo a formát jako verze 1.x (rozpracovaná zakázka, vlastní a importované ceny, online katalog OEZ, nastavení).
- Přenosná verze (`…-portable.exe`): složka `Konfigurator-data` vedle exe; při prvním spuštění převezme data z profilu uživatele.
- Soubory `.kjz` (zakázka) a `.kjp` (projekt) jsou kompatibilní s verzí 1.x; instalátor je přiřadí aplikaci (otevření dvojklikem).
- Chyby se zapisují do `chyby.log` ve složce dat.

## 6. Testy a ověření

| Test | Výsledek 2.0.0 |
|---|---|
| `EngineTests` – 17 testů jádra proti tabulkám norem | prošlo |
| `ParityTests` – výsledky návrhu proti verzi 1.6.0 (120 kombinací, 2 820 spotřebičů, všechny texty kontrol, kusovník, ceny, poloha) | prošlo, bez rozdílu |
| `DrawingTests` – výkres proti 1.6.0 (texty, poloha, rozměr listu; 80 kombinací), pravidla soustav (120 kombinací), soubory, CSV, OEZ | prošlo |
| Autotest rozhraní na Windows (GitHub Actions, windows-latest) | prošlo: vložení všech spotřebičů, výkres AC/DC, panely, dialogy vlastností AC/DC/FV/projekt/zakázka včetně úprav a převzetí, správa výrobků, aktualizace, světlé téma, zpět/znovu, uložení a otevření, CSV a tisková sestava |

Ručně na fyzickém počítači s Windows a na monitoru s vysokým DPI aplikace testována nebyla; instalátor v CI vzniká, ale jeho instalace se tam nespouští.

## 7. Historie verzí

| Verze | Hlavní změny |
|---|---|
| 1.0–1.6 | webový konfigurátor, Electron pro Windows, APK pro Android; vícepólové schéma, zakázky, soustavy uzemnění, značky z DWG (podrobně v historii gitu) |
| 2.2 | datový portál (výrobci, vyhledávání, detail artiklu, seznam stahování, obchodní data CSV), správa artiklů (import jen nové / jen aktualizovat / obojí s příslušenstvím, synchronizace, .kja), vložení artiklu do projektu (Project.extra) nebo spotřebiči (ruční volba, i tažením do výkresu), volba projektu partSource = local; stará „Správa výrobků“ nahrazena portálem; specifikace podle podkladu uživatele o datovém portálu, bez značky EPLAN |
| 2.1 | výrobce Weidmüller: řadové svorky A2C do kusovníku (-X1, -X2), zdroje PRO ECO II 24 V, přepěťové ochrany VPU PV II pro FV, elektronické jističe maxGUARD pro 24 V DC; volby v projektu (terminals, psu, spd) a u DC spotřebiče (dcProt); objednací čísla z e-shopu a datových listů Weidmüller, ceny chybí |
| 2.0 | nativní aplikace WPF/.NET 10 pro Windows, převod jádra a výkresu do C# beze změny výsledků, dialog vlastností Vlastnost/Hodnota s kategoriemi, Zpět/Znovu pro všechny úpravy, asociace souborů, přenosná verze s daty vedle exe; ukončen Electron a Android |

## 8. Zásady a omezení

- Nepoužívat značku, logo, název ani ikony EPLAN.
- Značky brát z DWG výkresů uživatele, chybějící kreslit podle IEC 60617; S-čísla IEC 60617 neuvádět.
- Čísla článků a tabulek norem uvádět jen ověřená.
- Ceny a objednací kódy z veřejných katalogů; kódy z objednacího klíče ověřit před objednáním.
- Chybí digitální podpis (SmartScreen zobrazí varování).
- Online aktualizace vyžaduje přístup na oez.cz a schrack.com.
- Weidmüller: web weidmueller.com odmítá automatické stahování (Akamai), objednací čísla byla ověřena přes výsledky vyhledávání na eshop.weidmueller.com, datasheet.weidmueller.com a catalog.weidmueller.com. Ceny Weidmüller nejsou veřejně dostupné – doplnit importem ceníku CSV nebo ručně. Weidmüller nabízí i jističe řady MCB 1077 (např. 2480810000); do výběru jištění vedení nejsou zařazené, dokud se neověří jejich norma (UL 1077 / ČSN EN 60898-1).
