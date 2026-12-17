# Konfigurátor jištění a kabeláže

Nativní aplikace pro Windows 10/11 (x64) pro návrh jištění, proudových chráničů a kabelů koncových obvodů nízkého napětí podle ČSN / IEC. Uživatel vloží do projektu spotřebiče, aplikace pro každý obvod dimenzuje vodič, navrhne jistič nebo pojistku a proudový chránič a zkontroluje podmínky samočinného odpojení. Výsledek nakreslí do vícepólového schématu a sestaví kusovník s cenami.

Výsledky jsou orientační návrh, který musí projektant ověřit podle platných norem a katalogů výrobců.

## Verze 2.0 – nativní aplikace

Od verze 2.0 je aplikace napsaná v C# nad WPF a .NET 10 (LTS). Neobsahuje Electron, Chromium, WebView ani jiné webové komponenty: rozhraní tvoří nativní ovládací prvky Windows (téma Fluent, tmavé i světlé), výkres se kreslí vlastním vektorovým prvkem a tisk používá tiskový systém Windows. Běhové prostředí .NET je součástí aplikace, nic dalšího se neinstaluje. Verze pro Android byla ukončena.

| Výstup | Popis |
|---|---|
| `Konfigurator-jisteni-<verze>-setup.exe` | instalátor pro aktuálního uživatele (bez práv správce), zástupce v nabídce Start, volitelně na ploše, asociace souborů `.kjz` a `.kjp`, odinstalace v Nastavení → Aplikace |
| `Konfigurator-jisteni-<verze>-portable.exe` | přenosná verze v jednom souboru; data ukládá do složky `Konfigurator-data` vedle sebe (při prvním spuštění převezme data z instalované verze) |

Výpočty, texty kontrol, kusovník i výkres jsou převedené z verze 1.6.0 beze změny (položky Weidmüller přidané ve verzi 2.1 se při porovnání vypínají). Automatické testy to ověřují porovnáním s referenčními výstupy původní aplikace (viz Testy).

## Funkce

- **Soustavy uzemnění** TN-C-S, TN-S, TN-C, TT a IT (ČSN 33 2000-4-41): Zs·Ia ≤ U0, v TN-C bez RCD a s PEN ≥ 10 mm² Cu, v TT povinný chránič a RA·IΔn ≤ 50 V, v IT hlídač izolace a mez při 2. poruše.
- **Dimenzování vodičů** podle ČSN 33 2000-5-52 ed. 2 (tab. B.52, korekce kθ a kS, úbytek napětí, minimální průřez, předimenzování o stupeň, Al přepočtem).
- **Jištění**: jističe B/C/D, pojistky gG (závitové i válcové v odpínačích), proudové chrániče a RCBO; typ chrániče podle DC složky reziduálního proudu. Ruční volba přístrojů s kontrolou.
- **Spotřebiče AC, DC a FV elektrárna** (string, gPV, H1Z2Z2-K, přepěťová ochrana, odpojovač, střídač, AC vývod).
- **Výkres**: vícepólové schéma ve výkresovém listu s rámem a razítkem, rastr 5 mm, barvy vodičů podle ČSN EN 60445, značky převzaté 1:1 z výkresů DWG uživatele.
- **Zakázka** (`.kjz`) s více projekty, import a export projektu (`.kjp`), kusovník projektu i zakázky (tisk, PDF, CSV).
- **Weidmüller** (od verze 2.1): řadové svorky A2C (PUSH IN) do kusovníku podle vodičů a průřezu kabelu – průchozí, modré pro N, PE, koncové desky a držáky; napájecí zdroje PRO ECO II 24 V DC podle součtu proudů DC přípojnice + 25 %; přepěťové ochrany VPU PV II 3 pro FV podle Voc,max; elektronické jističe maxGUARD (AMG ELM) pro obvody 24 V DC s napájecím modulem AMG FIM-0. Objednací čísla jsou z e-shopu a datových listů Weidmüller (12/2026), ceny zatím chybí (lze zadat nebo importovat). Použití Weidmüller se volí ve vlastnostech projektu (Příslušenství rozvaděče) a u DC spotřebiče (Jištění vedení).
- **Datový portál** (od verze 2.2, Data → Datový portál, Ctrl+Shift+D; jako záložka nebo v samostatném okně): artikly všech výrobců na jednom místě – dlaždice výrobců, vyhledávání (typové i objednací číslo, popis), filtry (výrobce, skupina produktů, datový list, cena, ověřené kódy, ve správě artiklů), seznam artiklů s nabídkou akcí, detail artiklu (vlastnosti, náhled značky ČSN, dokumenty, příslušenství), **seznam stahování** pro hromadné operace, **obchodní data** (CSV: výrobce, číslo artiklu, typové a objednací číslo, skupina, popis, cena, dokument) a načtení seznamu artiklů z CSV.
- **Vložení artiklu**: do projektu jako doplňková položka kusovníku (BMK, množství, poznámka; dolní panel Doplňkové artikly), nebo vybranému spotřebiči jako ruční volba jističe, pojistky, chrániče, kabelu či elektronického jističe – s kontrolou, zda artikl do obvodu patří. Řádek artiklu lze také přetáhnout na větev spotřebiče ve výkresu.
- **Správa artiklů**: vlastní databáze artiklů importovaných z portálu (typ importu *jen nové / jen aktualizovat / obojí*, volitelně s příslušenstvím), **synchronizace** s aktuálními daty portálu (objednací číslo, cena, technická data), poznámky, výměnný soubor `.kja`. Volba projektu „navrhovat jen z artiklů správy artiklů“ omezí automatický návrh na schválené artikly.
- **Katalogy** OEZ, Eaton, Schrack, Siemens, Weidmüller; aktualizace katalogu OEZ Minia z oficiálních PDF a cen Schrack z e-shopu výrobce; import ceníku CSV; vlastní ceny.

### Ovládání

| Akce | Ovládání |
|---|---|
| vložit spotřebič | klepnutí v paletě Komponenty, přetažení do výkresu, nebo nabídka Vložit |
| vlastnosti | dvojklik na spotřebič, Enter, nebo tlačítko na liště |
| přesun | tažení myší (přichytává na rastr 5 mm), šipky (Shift = 20 mm) |
| odstranit / duplikovat | Delete / Ctrl+D |
| zpět / znovu | Ctrl+Z / Ctrl+Y (všechny úpravy) |
| zoom | Ctrl + kolečko, Ctrl+plus/minus, Ctrl+0 celá stránka; posun prostředním tlačítkem |
| soubory | Ctrl+N nová zakázka, Ctrl+O otevřít, Ctrl+S uložit, Ctrl+P tisk kusovníku |

Dialog vlastností má kartu s údaji o označení (zobrazené a úplné BMK, popis funkce, strana), tabulku *Vlastnost / Hodnota* s filtrem *Kategorie* a u spotřebičů karty *Artikly* a *Výsledky*; tlačítka OK, Storno a Převzít.

## Struktura

| Cesta | Obsah |
|---|---|
| `src/Kj.Core/` | výpočetní jádro a model (knihovna .NET bez UI): `Engine.cs` tabulky a výpočty norem, `Calc.cs` návrh a kontroly obvodů, `Model.cs` definice a datový model, `Schematic.cs` a `Scene.cs` výkres jako vektorová scéna, `Session.cs` zakázka, soubory, kusovník, CSV, `Online.cs` katalogy výrobců, `Data/` databáze přístrojů a značky ČSN |
| `src/Kj.App/` | aplikace WPF: hlavní okno, dialog vlastností, výkresový prvek `SheetView`, panely, tisk, autotest rozhraní |
| `tests/Kj.Tests/` | testy jádra a shody s verzí 1.6.0 (`ref-1.6.0.json.gz`, `draw-1.6.0.json.gz`) |
| `installer/installer.nsi` | instalátor NSIS |
| `build.sh`, `build.ps1` | sestavení instalátoru a přenosné verze |
| `.github/workflows/windows.yml` | sestavení, testy a autotest rozhraní na Windows runneru, artefakty ke stažení |

Soubory zakázek a projektů i uložená data uživatele mají stejný formát jako ve verzi 1.x; instalovaná verze používá stejné umístění dat (`%APPDATA%\Konfigurátor jištění a kabeláže\db-user.json`), takže rozpracovaná zakázka, vlastní ceny a aktualizované katalogy zůstanou zachované.

## Začlenění do jiné aplikace

Popis architektury, rozhraní jádra `Kj.Core`, datových formátů a variant začlenění (např. do aplikace ElektroCAD) je v [docs/INTEGRACE.md](docs/INTEGRACE.md). Pro aplikace v jazyce C je k dispozici nativní knihovna **kjcore** (`kjcore.dll`, hlavička `include/kjcore.h`) s rozhraním popsaným v [docs/C-API.md](docs/C-API.md).

## Sestavení

Ve Windows (PowerShell, potřebuje .NET SDK 10 a NSIS 3):

```powershell
.\build.ps1
```

V Linuxu (potřebuje .NET SDK 10 s podporou Windows Desktop a `makensis`):

```bash
./build.sh
```

Výstupy jsou ve složce `dist/`. Vývoj ve Visual Studiu 2022/2026: otevřete `KonfiguratorJisteni.sln`, spouštěcí projekt `Kj.App`.

## Testy

```bash
dotnet test tests/Kj.Tests
```

| Test | Rozsah |
|---|---|
| `EngineTests` | 17 jednotkových testů jádra proti tabulkám norem (Iz a korekce, úbytek, Zs·Ia v TN/IT/TT, gG, FV string) |
| `ParityTests` | výsledky návrhu shodné s verzí 1.6.0: 5 soustav × 4 napájení × 2 kategorie × 3 druhy jištění se všemi spotřebiči (120 kombinací, 2 820 spotřebičů – vyhovění, Ib, jištění, chránič, kabel, ΔU, všechny texty kontrol, kusovník, ceny, poloha, souhrn) |
| `PortalTests` | portál (artikly, vyhledávání, číslo artiklu, příslušenství, náhledy), import do správy artiklů ve všech režimech, synchronizace, návrh jen ze správy artiklů, vložení a přiřazení artiklu, obchodní data, .kja, seznam z CSV |
| `WeidmullerTests` | objednací čísla Weidmüller, výběr svorek (1f, 3f, TN-C/PEN, velké průřezy, DC), zdroje 24 V, přepěťové ochrany FV, elektronické jističe maxGUARD, vypnutí voleb |
| `DrawingTests` | výkres shodný s verzí 1.6.0 (texty a jejich poloha, rozměr listu; 80 kombinací), pravidla soustav ve výkresu, TT s velkým RA, migrace projektu v1.5, uložení a otevření zakázky, import ceníku CSV, parser katalogu OEZ |

Autotest rozhraní na Windows: `Konfigurator.exe --selftest <složka>` projde hlavní funkce (vložení všech spotřebičů, výkres AC/DC, panely, dialogy vlastností, datový portál, správa artiklů, téma, zpět/znovu, uložení a otevření, kusovník a tisková sestava), uloží snímky oken a protokol `report.txt`. Používá dočasné úložiště a data uživatele nemění. Workflow `windows.yml` ho spouští při každém odeslání změn.

## Zásady a omezení

- Rozhraní je inspirované CAD aplikacemi, ale nepoužívá značku, logo, název ani ikony EPLAN; ikony jsou systémové (Segoe Fluent Icons) a značky ve výkresu pocházejí z výkresů uživatele nebo jsou nakreslené podle IEC 60617.
- Čísla článků a tabulek norem jsou uváděna jen ověřená; S-čísla IEC 60617 se neuvádějí.
- Ceny a objednací kódy pocházejí z veřejných katalogů a e-shopů výrobců; kódy sestavené z objednacího klíče je nutné před objednáním ověřit.
- Instalátor ani aplikace nejsou digitálně podepsané, takže Windows SmartScreen zobrazí varování (*Další informace → Přesto spustit*).
- Datasheety se otevírají ve výchozím prohlížeči PDF nebo webovém prohlížeči (aplikace sama webový obsah nezobrazuje).
- PDF kusovníku vzniká tiskem na tiskárnu *Microsoft Print to PDF*, která je součástí Windows.
