# Začlenění Konfigurátoru jištění a kabeláže do jiné aplikace (ElektroCAD)

Stav k 17. 12. 2026, verze **2.2.0**. Dokument popisuje, co je v exportu zdrojového kódu, jak je kód rozdělený, jaké má rozhraní a jakými způsoby ho lze začlenit do jiné aplikace. Doplňuje [README](../README.md) (funkce a ovládání) a [přehled projektu](PREHLED.md) (historie a zásady).

## 1. Obsah exportu

| Soubor / složka | Obsah |
|---|---|
| `zdrojovy-kod/` | celý repozitář ve stavu verze 2.2.0 (zdrojové kódy, data, testy, instalátor, workflow) |
| `historie-git.bundle` | repozitář včetně historie commitů (`git clone historie-git.bundle konfigurator`) |
| `knihovna/` | přeložená knihovna jádra `Kj.Core.dll` (.NET 10) se závislostí `UglyToad.PdfPig*.dll` – lze přímo odkazovat z .NET aplikace |
| `kjcore/` | nativní knihovna pro aplikace v C (pokud je v exportu sestavená pro Windows: `bin/kjcore.dll`, `lib/kjcore.lib`), hlavička `include/kjcore.h`, ukázka `examples/example.c` a dokumentace [C-API.md](C-API.md) |
| `ukazka/` | ověřená konzolová ukázka použití jádra (`Program.cs`, `Ukazka.csproj`) a její výstup |
| `INTEGRACE.md`, `README.md`, `PREHLED.md` | dokumentace |

## 2. Architektura

Kód je rozdělený na dvě vrstvy. Pro začlenění do jiné aplikace je podstatná vrstva **Kj.Core**; vrstva **Kj.App** je jen rozhraní WPF tohoto konfigurátoru.

```
Kj.Core  (knihovna .NET 10, bez UI, běží i na Linuxu – testy)
 ├─ Engine.cs     tabulky a výpočty norem: Iz (ČSN 33 2000-5-52 tab. B.52), kθ, kS, úbytek,
 │                Zs·Ia, minimální průřez, pojistky gG (brány IEC 60269-1), FV string
 ├─ Model.cs      definice soustav (NET, EARTH), druhů spotřebičů (LOAD, ACDEF, DCT), kabelů,
 │                datový model Item / Project / Workspace / Store (názvy v JSON = soubory .kjz/.kjp)
 ├─ Data.cs       databáze přístrojů a kabelů (Dev, Db), ceny (Pr), formátování čísel (Fmt), JSON
 ├─ Calc.cs       návrh obvodu: jištění, RCD, kabel, kontroly, kusovník, souhrn projektu, svorky,
 │                přiřazení artiklu spotřebiči
 ├─ Results.cs    výsledky (EvalResult, Msg, Kv, Meter, DevBlock, BomLine, Summary …)
 ├─ Scene.cs      vektorová scéna výkresu (Prim: čára, kružnice, oblouk, text …) a značky ČSN
 ├─ Schematic.cs  vícepólové schéma strany AC/DC jako scéna, rozmístění větví (Layout)
 ├─ Portal.cs     datový portál a správa artiklů (artikly, příslušenství, import, synchronizace, CSV)
 ├─ Forms.cs     definice formulářů vlastností (kategorie, pole, volby, viditelnost) a navazující úpravy (Apply)
 ├─ Api.cs       rozhraní JSON pro jiné aplikace (příkazy → odpovědi JSON); volá ho nativní knihovna kjcore
 ├─ Palette.cs   paleta barev výkresu (světlá / tmavá)
 ├─ Session.cs    zakázka s projekty, úložiště db-user.json, soubory, kusovník zakázky, CSV, ceníky
 ├─ Online.cs     katalog OEZ z PDF (PdfPig), ceny Schrack z e-shopu
 └─ Data/         devices.json (přístroje, kabely, ceny), symbols.json (bloky ČSN z výkresů DWG)

Kj.Native (NativeAOT) – nativní knihovna kjcore.dll s rozhraním C nad Kj.Core.Api (docs/C-API.md)
Kj.App   (WPF, net10.0-windows) – hlavní okno, dialog vlastností (PropertiesDialog), výkres (SheetView,
          SceneRenderer), panely, datový portál, tisk, autotest rozhraní (--selftest)
Kj.Tests (xUnit) – testy jádra a shody s verzí 1.6.0; tests/c – testy knihovny kjcore v C
```

Závislosti jádra: .NET 10 a balíček **PdfPig 0.1.9** (licence Apache 2.0, jen pro aktualizaci katalogu OEZ z PDF). Aplikace WPF navíc používá jen součásti Windows (WPF, téma Fluent, písmo Segoe Fluent Icons, tisk Windows).

## 3. Rozhraní jádra (C#)

### 3.1 Typický průběh

Ověřený příklad (`ukazka/Program.cs`, výstup v `ukazka/vystup.txt`):

```csharp
using System.Text.Json.Nodes;
using Kj.Core;

var s = new Session(@"C:\data\db-user.json");   // úložiště uživatele (ceny, správa artiklů, zakázka)
s.LoadStore();                                     // načte data, sestaví databázi s.DB

var prj = s.LoadPrj(new JsonObject { ["name"] = "Rozvaděč RH", ["code"] = "+RH",
    ["supply"] = "3f400NPE", ["earth"] = "TN-C-S", ["category"] = "domestic", ["items"] = new JsonArray() });
s.WS = new Workspace { Name = "Zakázka", Projects = { prj } };
var c = new Calc(s.DB, prj);

var it = c.MakeItem("ac", "socket");               // druh: klíč z Defs.LOAD / Defs.DCT / "pv"
it.Length = 25; prj.Items.Add(it); Layout.AutoPlace(c, it);

s.Recalc();                                         // vyhodnotí aktivní projekt → s.EV, s.SUM
var ev = s.EV[it.Id];                               // EvalResult
Console.WriteLine($"{ev.Short.Prot} {ev.Short.Rcd} {ev.Short.Cab} → {ev.Pass}");

var bom = s.BomPrj();                               // kusovník projektu (BomAgg.Rows)
var page = Schematic.Page(c, "AC", s.EV, s.SUM, s.WS.Name, 1, s.Pcode(prj), color: true, grid: true);
```

### 3.2 Hlavní třídy a metody

| Třída / metoda | Účel |
|---|---|
| `Session(storePath)`, `LoadStore()`, `SaveStore()` | úložiště uživatele (formát shodný s `db-user.json` verze 1.x) |
| `Session.LoadPrj(JsonNode)` | načtení projektu s doplněním výchozích hodnot a převodem starších formátů |
| `Session.OpenFile(path, asImport)`, `SaveWsTo(path)`, `WsJson()`, `PrjJson()` | soubory `.kjz` (zakázka) a `.kjp` (projekt) |
| `Session.Recalc()` → `EV`, `SUM` | vyhodnocení aktivního projektu (`WS.Projects[WS.Active]`) |
| `Session.BomPrj()`, `WsAgg()`, `BomCsv(A, ws)` | kusovník projektu / zakázky, export CSV |
| `Calc(db, project)` | výpočty jednoho projektu; respektuje volbu `PartSource` (jen správa artiklů) |
| `Calc.MakeItem(kind, type)`, `ItemDefaults(...)`, `NormItem(item)` | nový spotřebič s výchozími štítkovými hodnotami |
| `Calc.EvalItem(item)` → `EvalResult` | návrh a kontroly jednoho spotřebiče |
| `Calc.Recalc()` | vyhodnocení celého projektu včetně přiřazení fází a souhrnu |
| `Calc.AssignPart(item, PortalEntry)` | přiřazení artiklu spotřebiči (ruční volba); vrací `null` nebo důvod, proč nejde |
| `Engine.Conductor(CondInput)`, `Engine.Pv(PvInput)`, `Fuse.Ia(In, t)` | samostatné výpočty norem bez modelu projektu |
| `Schematic.Page(...)` → `Scene` | výkres strany AC nebo DC; `Scene.Hits` = oblasti spotřebičů pro výběr myší |
| `Schematic.Icon(sym)` | piktogram 32 × 32 pro paletu |
| `Portal.All(db)`, `Find`, `Match`, `Describe`, `Properties`, `Accessories`, `Price`, `CommercialCsv` | datový portál |
| `Session.ImportParts(...)`, `SyncDiffs()`, `SyncParts(...)`, `AddExtra(...)` | správa artiklů a doplňkové artikly projektu |
| `Online.RefreshOez(...)`, `SchrackItem(...)` | online aktualizace (jen weby výrobců, seznam `Online.Allowed`) |

### 3.3 Výsledek vyhodnocení (`EvalResult`)

| Pole | Obsah |
|---|---|
| `Pass`, `Err`, `Warn` | vyhovuje / počet chyb / upozornění |
| `Ib`, `P`, `Phase` | proud, příkon, přiřazená fáze (L1, L2, L3, L1L2L3) |
| `Msgs` | kontroly: `Msg(Cls, T, P, Std)` – stav ok/bad/warn/info, název, popis, norma (článek) |
| `Kpis`, `Meters` | klíčové hodnoty a ukazatele vytížení pro panel vyhodnocení |
| `Reco` | navržené přístroje (`DevBlock`: BMK, funkce, řádky vlastností, cena, ruční volba `Override`) |
| `Bom` | položky kusovníku spotřebiče (`BomLine`: BMK, popis, výrobce, typové a obj. číslo, množství, cena) |
| `Norm`, `DcInfo`, `Cmp` | vodiče dle norem, DC složka reziduálního proudu, srovnání výrobců |
| `R` (`AcR`), `Dc` (`DcCompute`), `Pv` (`PvResult`) | podrobné mezivýsledky (jistič, chránič, kabel, Zs, Ia …) |

Texty zpráv jsou česky a obsahují čísla článků norem; jsou shodné s verzí 1.6.0 (ověřeno testem `ParityTests`).

### 3.4 Výkres jako vektorová scéna

`Scene` obsahuje seznam `Prim` v jednotkách výkresu **1 j. = 0,25 mm** (osa Y dolů, list A3 na šířku = 1680 × 1188 j., rastr 20 j. = 5 mm). Druhy prvků: `Line`, `Circle`, `Poly`, `Arc` (koncové body, poloměr, příznak velkého oblouku a směru jako v SVG), `Rect`, `Text` (velikost, ukotvení start/middle/end, tučné, neproporcionální, natočení), `Bezier`, `GridDots`. Barvy jsou **klíče tématu** (`pen`, `paper`, `frame`, `L1`, `L2`, `L3`, `N`, `PE1`, `PE2`, `LP`, `LM` …), takže výkres lze vykreslit v libovolném grafickém systému a s vlastní paletou – vzorem je `Kj.App/SceneRenderer.cs` (WPF) a tabulky barev v `Kj.Core/Palette.cs`. Převod do SVG, DXF nebo do kreslicího jádra ElektroCADu je přímočarý: jeden prvek scény = jedna entita.

Značky ČSN (`Data/symbols.json`) jsou bloky převedené 1:1 z výkresů DWG „Značky komplet“ a „Značky pro instalace budov“: souřadnice v mm, osa Y nahoru, počátek = přípoj 1; prvky `l` (úsečka), `a` (oblouk, úhly ve stupních proti směru hodin), `c` (kružnice), `p` (lomená čára, `c` uzavřená, `f` vyplněná), `t` (text); `t`/`b` jsou x přípojů na horním / dolním okraji, `yb` je y dolního okraje.

## 4. Datové formáty

| Soubor | Formát |
|---|---|
| `Data/devices.json` | `{ date, mcb[], rcd[], fuse[], fuseHolder[], cables[], terminal[], psu[], spd[], elm[] }`; položka = `Dev` (m výrobce, s řada, code typové č., ord obj. č., In, ch, p póly, icn, dc, kind, t typ RCD, sys, size, cls, max, fuse, fam, fmt, S průřez, name, art, ver ověření, doc odkaz, price {v, cur, vat, src, url, date}) |
| `.kjz` | `{ app, ver, type: "zakazka", saved, ws: Workspace }` |
| `.kjp` | `{ app, ver, type: "projekt", saved, prj: Project }` |
| `.kja` | `{ app, ver, type: "artikly", saved, parts: LocalPart[] }` – výměna artiklů správy artiklů |
| `db-user.json` | `Store`: prices (vaše a importované ceny podle kódu), oez (online katalog), parts (správa artiklů), downloads (seznam stahování), ui, ws (rozpracovaná zakázka), recent |

Klíč artiklu v portálu je `"<seznam>|<typové číslo>"` (u kabelů název), číslo artiklu `"<zkratka výrobce>.<typové číslo>"` (např. `OEZ.LTN-16C-1`, `WM.A2C 2.5`); zkratky výrobců jsou vlastní volbou konfigurátoru, nejde o oficiální značení výrobců.

## 5. Způsoby začlenění do ElektroCADu

ElektroCAD je podle sdělení autora **nativní aplikace v jazyce C**. Pro ni je určena **varianta D – nativní knihovna `kjcore`** s rozhraním C; podrobný popis je v samostatném dokumentu [C-API.md](C-API.md). Ostatní varianty zůstávají uvedené pro úplnost.

| Varianta | Kdy | Postup | Poznámky |
|---|---|---|---|
| **A – přímý odkaz na knihovnu** | ElektroCAD je .NET (WPF, WinUI, WinForms, ASP.NET) | přidat projekt `src/Kj.Core` do řešení (nebo odkázat `knihovna/Kj.Core.dll` + PdfPig), volat `Session`/`Calc` | nejméně práce; rozhraní WPF (`Kj.App`) lze použít jako vzor nebo převzít části (dialog vlastností `PropertiesDialog` + `Forms`, `SheetView`, datový portál) |
| **B – samostatný výpočetní proces** | ElektroCAD je Electron/Node.js nebo jiný jazyk | malá konzolová aplikace nad `Kj.Core` (vzor `ukazka/`), komunikace JSON přes stdin/stdout nebo lokální HTTP; ElektroCAD posílá projekt (`.kjp` JSON), dostává výsledky, kusovník a scénu výkresu | výpočty zůstávají v jednom ověřeném kódu; vyžaduje přibalit .NET (self-contained, cca 30–70 MB) |
| **D – nativní knihovna kjcore (doporučeno pro ElektroCAD v C)** | ElektroCAD je nativní aplikace v C / C++ | linkovat `kjcore.lib`, přibalit `kjcore.dll`, volat `kj_call()` s požadavky JSON – viz [C-API.md](C-API.md) | jádro přeložené NativeAOT do strojového kódu (bez instalace .NET, cca 17 MB); výsledky bajtově shodné s řízenou implementací (ověřeno na 1 009 požadavcích z referenčních projektů) |
| **C – převod jádra do TypeScriptu** | ElektroCAD je webová / React aplikace bez .NET | převést `Engine`, `Model`, `Calc`, `Schematic`, `Portal` (cca 3 000 řádků); data `devices.json` a `symbols.json` použít beze změny | jako kontrolu správnosti použít referenční výstupy `tests/Kj.Tests/ref-1.6.0.json.gz` (výsledky 120 kombinací) a `draw-1.6.0.json.gz` (texty výkresu) – převod musí dávat stejné výsledky jako test `ParityTests` / `DrawingTests`. Původní JavaScriptová verze 1.6.0 (`src/engine.js`, `src/app.js`) je v historii gitu (commit `804d9cc`) a může převod usnadnit |

### Co při začlenění zachovat

- **Výpočty a texty kontrol** neměnit bez kontroly norem; testy `ParityTests`, `DrawingTests`, `EngineTests` je třeba v cílové aplikaci znovu spustit (u varianty C převést nebo porovnat s referenčními daty).
- **Formát souborů** `.kjz` / `.kjp` / `.kja` zachovat, aby šly zakázky přenášet mezi konfigurátorem a ElektroCADem.
- **Úložiště uživatele** (`db-user.json`) – v ElektroCADu zvolit vlastní cestu (konstruktor `Session`), aby se data obou aplikací nepřepisovala, nebo ji záměrně sdílet.
- **Značky** pocházejí z výkresů DWG uživatele (`symbols.json`); chybějící jsou kreslené podle IEC 60617.
- **Bez značky EPLAN**: rozhraní je inspirované CAD aplikacemi, ale nepoužívá název, logo ani ikony EPLAN – to platí i pro ElektroCAD.

### Rozhraní vhodná k převzetí do ElektroCADu

| Funkce | Kde |
|---|---|
| Dialog vlastností (záhlaví s BMK, tabulka Vlastnost/Hodnota s filtrem kategorií, karty Artikly a Výsledky, OK/Storno/Převzít) | `Kj.App/PropertiesDialog.cs`, definice vlastností `Kj.Core/Forms.cs` (přes C: příkazy `properties` a `item_set`) |
| Navigátor zakázky, paleta komponent, panel vyhodnocení, dolní panel zpráv/kusovníku | `Kj.App/MainWindow.Panels.cs` |
| Datový portál a správa artiklů | `Kj.App/MainWindow.Portal.cs` (UI), `Kj.Core/Portal.cs` (logika) |
| Výkres s výběrem, přesunem, vkládáním tažením a zoomem | `Kj.App/SheetView.cs`, `Kj.App/SceneRenderer.cs` |
| Tisková sestava kusovníku | `Kj.App/MainWindow.Data.cs` (`BomDocument`) |

## 6. Sestavení a testy

```bash
dotnet test tests/Kj.Tests                         # 40 testů jádra (Linux i Windows)
dotnet publish src/Kj.Native -c Release -r win-x64  # nativní knihovna kjcore.dll (jen na Windows s MSVC)
dotnet build src/Kj.Core -c Release                # jen knihovna
./build.sh                                         # instalátor a přenosná verze (Linux, NSIS)
```

```powershell
.\build.ps1                                        # totéž ve Windows
```

Autotest rozhraní na Windows: `Konfigurator.exe --selftest <složka>` (protokol `report.txt` a snímky oken).

## 7. Zdroje dat a licence

- Kód aplikace: vlastní (bez licence třetích stran kromě PdfPig – Apache 2.0, a .NET – MIT).
- Tabulky a čísla článků norem: ČSN 33 2000-4-41 ed. 3, -4-43, -5-52 ed. 2, -5-54, -7-712 ed. 2, IEC 62548, ČSN EN 50618, ČSN EN 60269-1, ČSN EN 60898-1/-2, ČSN 33 2130 ed. 3 (uvedeno v `Engine.cs` a u zpráv).
- Objednací čísla a ceny: veřejné katalogy a e-shopy výrobců (OEZ, Siemens, Eaton, Schrack, LAPP, Weidmüller – e-shop a datové listy Weidmüller, prosinec 2026); kódy sestavené z objednacího klíče jsou v datech označené `ver = "klíč"` a je nutné je před objednáním ověřit.
- Výsledky výpočtů jsou orientační návrh, který musí projektant ověřit podle platných norem a katalogů výrobců.
