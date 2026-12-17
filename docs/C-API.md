# Nativní knihovna kjcore – rozhraní C pro ElektroCAD

Stav k 17. 12. 2026, knihovna **2.2.0**, ABI **1**. Dokument popisuje nativní knihovnu jádra Konfigurátoru jištění a kabeláže určenou pro aplikace psané v jazyce C (případně C++ nebo v jiném jazyce, který umí volat funkce C). Obecný popis architektury, datových formátů a zásad začlenění je v [INTEGRACE.md](INTEGRACE.md).

## 1. Co knihovna je

Knihovna `kjcore` je jádro konfigurátoru (projekt `src/Kj.Core`: výpočty podle norem, návrh jištění a kabelů, kusovník, výkres jako vektorová scéna, datový portál a správa artiklů) přeložené technologií **.NET NativeAOT** do strojového kódu. Výsledkem je běžná nativní knihovna s exporty v konvenci C:

| Platforma | Soubory | Stav ověření |
|---|---|---|
| Windows x64 | `bin/kjcore.dll` (16,7 MB), `lib/kjcore.lib` (import knihovna pro MSVC), `bin/kjcore.pdb` (ladicí symboly) | sestaveno a otestováno ve workflow GitHub Actions (Windows Server, MSVC, `ci/native.ps1`) – 17. 12. 2026 vše prošlo |
| Linux x64 | `kjcore.so` (pro linkování přejmenovat na `libkjcore.so`) | sestaveno a otestováno gcc v kontejneru vývoje |

Ověřená fakta o NativeAOT (zdroje: Microsoft Learn – [Building native libraries](https://learn.microsoft.com/dotnet/core/deploying/native-aot/libraries), [Native code interop with Native AOT](https://learn.microsoft.com/dotnet/core/deploying/native-aot/interop), [Native AOT deployment](https://learn.microsoft.com/dotnet/core/deploying/native-aot/)):

- Knihovna **nevyžaduje nainstalovaný .NET** – runtime, garbage collector i vestavěná data (`devices.json`, `symbols.json`) jsou součástí DLL.
- Exportované funkce jsou označené `UnmanagedCallersOnly`; volat je lze z libovolného vlákna, runtime se inicializuje při prvním volání.
- Uvolnění knihovny NativeAOT z procesu (`FreeLibrary`, `dlclose`) **není podporováno**. Knihovnu proto načtěte jednou na celou dobu běhu ElektroCADu.
- Sestavení pro Windows musí proběhnout **na Windows** s nainstalovaným MSVC (sada „Desktop development with C++“); křížový překlad mezi operačními systémy NativeAOT nepodporuje.

## 2. Princip rozhraní

Rozhraní je záměrně úzké: **jedna obecná funkce přijímá požadavek JSON a vrací odpověď JSON**. Výhody pro aplikaci v C:

- žádné struktury C sdílené přes hranici knihovny → žádné problémy se zarovnáním, verzemi struktur a vlastnictvím vnořených ukazatelů;
- nové příkazy nemění ABI (ABI se zvýší jen při nekompatibilní změně funkcí v hlavičce);
- stejný formát projektu jako soubory konfigurátoru `.kjp`, takže zakázky lze přenášet mezi oběma aplikacemi.

```
požadavek:  {"cmd":"evaluate","project":{…}}
odpověď:    {"ok":true,"result":{…}}      nebo      {"ok":false,"error":"text chyby česky"}
```

Knihovna je vůči projektu **bezstavová**: projekt drží ElektroCAD (např. jako text JSON ve svém dokumentu), předává ho v každém požadavku a příkazy, které projekt mění, vrací upravený projekt v `result.project`. Stav knihovny tvoří jen úložiště uživatele (ceny, správa artiklů) zvolené ve `kj_open`.

## 3. Funkce (include/kjcore.h)

| Funkce | Popis |
|---|---|
| `int kj_abi(void)` | verze ABI (1); porovnejte s makrem `KJ_ABI` |
| `const char* kj_version(void)` | verze knihovny, např. `"2.2.0"`; neuvolňovat |
| `kj_handle kj_open(const char* store_path)` | otevře instanci nad úložištěm; `NULL`/`""` = výchozí úložiště konfigurátoru; vrací 0 při chybě |
| `const char* kj_last_error(void)` | text chyby posledního `kj_open` ve vlákně; neuvolňovat |
| `void kj_close(kj_handle h)` | zavře instanci; neplatný nebo již zavřený handle se ignoruje |
| `char* kj_call(kj_handle h, const char* request_json)` | provede požadavek; vrací vždy řetězec s odpovědí, uvolnit `kj_free` |
| `char* kj_cmd(kj_handle h, const char* cmd, const char* params_json)` | totéž s odděleným názvem příkazu; `params_json` je objekt JSON nebo `NULL` |
| `void kj_free(char* s)` | uvolní řetězec vrácený knihovnou; `NULL` se ignoruje |
| `char* kj_json_get(const char* json, const char* path)` | hodnota na tečkové cestě jako text JSON, nebo `NULL`; uvolnit `kj_free` |
| `char* kj_json_get_string(const char* json, const char* path)` | hodnota jako prostý text (řetězec bez uvozovek, číslo, `true`/`false`), nebo `NULL` |
| `int kj_json_get_number(const char* json, const char* path, double* out)` | číslo na cestě; 1 = úspěch |
| `int kj_json_count(const char* json, const char* path)` | počet prvků pole / vlastností objektu, −1 pokud chybí |

Cesta pro `kj_json_*` je tečková s čísly indexů: `"result.items.0.messages.2.text"`. Funkce každým voláním znovu rozebírají celý text JSON, jsou proto vhodné pro jednotlivé hodnoty. Pro procházení velkých výsledků (výkres má stovky až tisíce prvků) doporučuji v ElektroCADu vlastní parser JSON v C, např. **cJSON** (MIT) nebo **yyjson** (MIT) – doporučení, ne podmínka.

### Pravidla

1. **Kódování:** všechny řetězce jsou UTF-8 ukončené nulou. Na Windows nepředávejte cesty v kódové stránce ANSI – převeďte je z `wchar_t` přes `WideCharToMultiByte(CP_UTF8, …)`.
2. **Paměť:** řetězce z `kj_call`, `kj_cmd` a `kj_json_get*` uvolňujte výhradně `kj_free` (knihovna má vlastní alokátor; `free()` z CRT ElektroCADu by poškodil haldu). `kj_version` a `kj_last_error` se neuvolňují.
3. **Chyby:** žádná funkce nepropustí výjimku přes hranici C; chyba vstupu, neznámý příkaz, neplatný JSON nebo neexistující spotřebič vrátí `{"ok":false,"error":"…"}`. Výjimkou jsou chyby, které ukončí každý proces (nedostatek paměti, přetečení zásobníku).
4. **Vlákna:** volání jedné instance jsou serializována zámkem, lze je tedy volat z více vláken. Pro paralelní výpočty otevřete více instancí; nenechávejte ale dvě instance zapisovat do **stejného** souboru úložiště.
5. **Doba volání:** vyhodnocení projektu trvá řádově jednotky milisekund (orientačně: 1 009 požadavků z referenční sady – vyhodnocení, výkresy AC/DC, kusovníky – za cca 4 s v jednom vlákně v kontejneru vývoje). První volání je delší o inicializaci runtime a načtení databáze. Volání z vlákna uživatelského rozhraní je tedy přijatelné; import artiklů a práci s úložištěm je vhodné volat mimo něj.
6. **Úložiště:** doporučuji pro ElektroCAD vlastní soubor, např. `%APPDATA%\ElektroCAD\kj-db-user.json`, aby se nepřepisovala data samostatného konfigurátoru. Chcete-li sdílet ceny a správu artiklů s konfigurátorem, předejte `NULL` (výchozí `%APPDATA%\Konfigurátor jištění\db-user.json`) – v tom případě nespouštějte oba programy nad úložištěm současně. Knihovna při ukládání nemění rozpracovanou zakázku konfigurátoru uloženou v témže souboru.

## 4. Příkazy

Parametry se předávají jako vlastnosti objektu požadavku vedle `cmd`. `project` je objekt projektu (obsah `prj` souboru `.kjp`) nebo celý soubor `.kjp` (`{"app":…,"prj":{…}}`).

### 4.1 Informace a číselníky

| `cmd` | Parametry | `result` |
|---|---|---|
| `version` | – | `{app, version, abi, data_date, devices, cables, store, parts}` |
| `definitions` | – | `networks[]` (key, label, short, phases, u, u0, n, pe), `earthing[]`, `ac_loads[]` (key, label, categories, symbol, bmk, default_power_kw, default_phases), `dc_loads[]`, `pv`, `protection[]`, `install_methods[]`, `portal_groups[]`, `units` (drawing_unit_mm 0,25; grid; page_w; page_h) |
| `colors` | `dark` (bool) | slovník klíč barvy → `#rrggbb` (paleta výkresu, světlá / tmavá) |
| `icon` | `sym` (např. `motor`, `socket`, `light`) | scéna značky (formát jako `schematic`) |

### 4.2 Projekt a spotřebiče

| `cmd` | Parametry | `result` |
|---|---|---|
| `project_new` | `settings` – výchozí vlastnosti projektu, např. `{"name","code","category","supply","earth","prot","ik","zs0"}` | nový projekt (doplněné výchozí hodnoty, `id`) |
| `project_normalize` | `project` | projekt po kontrole a doplnění (stejně jako při otevření souboru) |
| `project_set` | `project`, `key`, `value` | `{project}` |
| `item_new` | `project`, `kind` (`ac`/`dc`/`pv`), `type` (klíč z `ac_loads` / `dc_loads`), volitelně `x`, `y`, `name` | `{project, item_id}`; bez `x`,`y` se spotřebič umístí automaticky do další volné větve |
| `item_set` | `project`, `item_id`, `key`, `value` (číslo, text nebo bool) | `{project}`; navazující úpravy jako v dialogu vlastností (např. změna `loadType` nastaví charakteristiku, dovolený úbytek a cos φ; změna druhu vynuluje ruční volby přístrojů) |
| `item_remove` | `project`, `item_id` | `{project}` |
| `item_duplicate` | `project`, `item_id` | `{project, item_id}` |
| `item_move` | `project`, `item_id`, `x`, `y` | `{project}`; souřadnice se přichytí na rastr |
| `properties` | `project`, volitelně `item_id` (bez něj vlastnosti projektu) | formulář vlastností – viz 4.3 |

Hlavní pole projektu: `id, code, name, note, category, supply, earth, ra, ik, zs0, beta, mfrMode, manufacturer, prot, terminals, psu, spd, partSource, extra[], seq, items[]`. Hlavní pole spotřebiče: `id, num, kind, type, x, y, name, phase, network, loadType, power, cosphi, length, installMethod, temp, grouping, cableFamily, maxDrop, prot, tripChar, rcdDemand, selBr, selRcd, selCab` a pro DC / FV `dcType, U, dcProt, pmax, voc, isc, ns, np, …`. Úplné definice jsou ve `src/Kj.Core/Model.cs` (`Project`, `Item`). Doporučený postup je **neměnit pole přímo, ale přes `item_set` / `project_set`**, aby se provedly navazující úpravy a kontroly.

### 4.3 Formulář vlastností

`properties` vrací vše potřebné k vykreslení dialogu vlastností v ElektroCADu (tabulka Vlastnost / Hodnota po kategoriích):

```json
{ "kind": "ac",
  "header": { "bmk": "-XD1", "full_bmk": "=AC+P1-XD1", "function": "Zásuvkový okruh", "page": "=AC+P1/1  Hlavní rozvod AC" },
  "sections": [
    { "title": "Spotřebič", "fields": [
        { "key": "loadType", "label": "Druh spotřebiče", "type": "sel", "value": "socket", "visible": true, "enabled": true,
          "help": "", "options": [ { "value": "socket", "text": "Zásuvkový okruh" }, … ] }, … ] },
    { "title": "Vedení a prostředí", "fields": [
        { "key": "length", "label": "Délka vedení L [m]", "type": "num", "value": "20", "visible": true, "enabled": true,
          "help": "", "step": 1, "min": 0 }, … ] },
    { "title": "Jištění a ochrana", … } ] }
```

(výňatek ze skutečného výstupu knihovny)

Pole `type`: `num` (číslo), `txt` (text), `sel` (rozbalovací výběr z `options`), `rad` (přepínač z `options`), `chk` (zaškrtávací pole, hodnota `true`/`false`). Po každé změně hodnoty (`item_set`) si formulář znovu načtěte – viditelnost a nabídky polí závisí na ostatních hodnotách.

### 4.4 Výpočet, kusovník, výkres

| `cmd` | Parametry | `result` |
|---|---|---|
| `evaluate` | `project` | `items[]`, `summary`, `bom` – viz níže |
| `bom_csv` | `project` | `{csv}` – kusovník CSV (UTF-8 s BOM, oddělovač `;`) stejný jako v konfigurátoru |
| `schematic` | `project`, `page` (`AC`/`DC`), volitelně `title`, `color` (bool, barevné fáze), `grid` (bool) | scéna výkresu – viz 4.5 |

`items[]` (jeden prvek na spotřebič): `id, bmk, name, kind, type, page, icon, pass, errors, warnings, ib` [A], `p_kw` [kW], `phase, protection` (např. `"B16 1P"`), `rcd, cable` (např. `"CYKY-J 3x2,5"`), `du` [%], `messages[]` (`cls` ok/warn/err/info, `title`, `text`, `standard` – článek normy), `kpis[]`, `meters[]` (využití: `label, value, max, text, state`), `devices[]` (navržené přístroje: `bmk, function, price_vat, rows[]{label,value,cls,url}, documents[]{label,url}, override{key,value,options[]}`), `bom[]`.

`summary`: `supply, count_ac, count_dc, count_pv, failing, errors, warnings, p_ac_kw, beta, main_breaker_a, i_max_a, phase_currents{L1,L2,L3}, dc_buses[]{u,i,source_min_a}, price_vat, price_state`.

`bom`: `rows[]{pos, bmk, description, manufacturer, type_no, order_no, qty, unit, price_vat, price_state, verification}`, `known_vat`, `missing_prices`.

Ruční volbu přístroje provedete přes `item_set` s klíčem `devices[].override.key` (`selBr` jistič, `selRcd` chránič, `selCab` kabel) a hodnotou z `override.options[].value` (např. `"PL7-B2/1"`, `"none"`, `"2.5"`); prázdná hodnota vrací automatický návrh.

### 4.5 Scéna výkresu

```json
{ "w": 1680, "h": 1200,
  "prims": [ {"k":"line","x1":..,"y1":..,"x2":..,"y2":..,"stroke":"pen","sw":1.4,"dash":[6,3]},
             {"k":"circle","cx":..,"cy":..,"r":..,"stroke":"L1","fill":"paper"},
             {"k":"rect","x":..,"y":..,"w":..,"h":..},
             {"k":"poly","pts":[x0,y0,x1,y1,…],"closed":true},
             {"k":"arc","x1":..,"y1":..,"x2":..,"y2":..,"r":..,"large":false,"clockwise":true},
             {"k":"bezier","x1":..,"y1":..,"c1x":..,"c1y":..,"c2x":..,"c2y":..,"x2":..,"y2":..},
             {"k":"grid","x":..,"y":..,"w":..,"h":..,"step":20},
             {"k":"text","x":..,"y":..,"text":"-F1","size":11,"anchor":"start|middle|end","bold":false,"mono":false,"rot":-90,"fill":"pen"} ],
  "hits": [ {"id":"<item_id>","x":..,"y":..,"w":..,"h":..,"pass":true} ] }
```

- Jednotky: **1 j. = 0,25 mm**, osa Y dolů, počátek vlevo nahoře; list A3 na šířku.
- Barvy (`stroke`, `fill`) jsou **klíče palety** (`pen`, `paper`, `frame`, `L1`, `L2`, `L3`, `N`, `PE1`, `PE2`, `LP`, `LM` …); hodnoty vrací příkaz `colors`. ElektroCAD tak může použít vlastní barvy hladin.
- `arc` odpovídá oblouku SVG (`A r r 0 large clockwise x2 y2`), `text.y` je účaří, `rot` je natočení ve stupních kolem bodu `x,y`.
- `hits` jsou obdélníky spotřebičů pro výběr myší, přesun (`item_move`) a otevření vlastností.

Převod na entity ElektroCADu je přímočarý (jeden prvek = jedna entita: úsečka, kružnice, oblouk, lomená čára, text). Vzorem vykreslení je `src/Kj.App/SceneRenderer.cs`.

### 4.6 Datový portál a správa artiklů

| `cmd` | Parametry | `result` |
|---|---|---|
| `portal_search` | `query` (fulltext, prázdný = vše), volitelně `mfr`, `group`, `limit` (200), `offset` | `{total, entries[]}`; položka: `key, list, manufacturer, group, article_no, type_no, order_no, description, price_vat, price_state, in_parts, symbol` |
| `portal_manufacturers` | – | `[{mfr, count, groups[]{group,count}}]` |
| `portal_entry` | `key` | položka s detailem: navíc `properties[]{label,value}`, `documents[]{label,url}`, `accessories[]` |
| `portal_assign` | `project`, `item_id`, `key` | `{project}`; přiřadí konkrétní artikl spotřebiči (nevhodný artikl → chyba s důvodem) |
| `portal_insert` | `project`, `key`, `qty`, volitelně `bmk`, `note` | `{project, extra_id}`; samostatná položka kusovníku |
| `parts_list` | – | artikly ve správě artiklů: `[{key, note, imported, updated, entry}]` |
| `parts_import` | `keys[]`, `mode` (`new`/`update`/`both`), `accessories` (bool) | `{added, updated, skipped}`; ukládá úložiště |
| `parts_remove` | `keys[]` | `{count}`; ukládá úložiště |
| `parts_sync_diffs` | – | `[{key, in_portal, diffs[]}]` – rozdíly proti portálu |
| `parts_sync` | `keys[]` | `{updated}`; ukládá úložiště |
| `commercial_csv` | `keys[]` | `{csv}` – obchodní data artiklů |
| `set_price` | `code`, `price` (Kč bez DPH; 0 = smazat vlastní cenu) | `{code}`; ukládá úložiště |

Klíč artiklu je `"<seznam>|<typové číslo>"` (např. `mcb|LTE-16B-1`), číslo artiklu `"<zkratka výrobce>.<typové číslo>"` (např. `OEZ.LTE-16B-1`).

## 5. Použití v ElektroCADu

### 5.1 Překlad a linkování (MSVC)

```bat
cl /nologo /W4 /utf-8 /I kjcore\include elektrocad.c kjcore\lib\kjcore.lib
copy kjcore\bin\kjcore.dll vystup\
```

V projektu Visual Studia: *C/C++ → Additional Include Directories* = `kjcore\include`, *Linker → Input → Additional Dependencies* = `kjcore.lib`, `kjcore.dll` kopírovat k `ElektroCAD.exe` (např. krokem *Post-Build Event*). Pro jiný překladač než MSVC (MinGW, clang) lze místo `kjcore.lib` použít dynamické načtení `LoadLibraryW` + `GetProcAddress`; v tom případě definujte `KJCORE_NO_DLLIMPORT`.

### 5.2 Minimální příklad

```c
#include "kjcore.h"

kj_handle h = kj_open("C:\\Users\\…\\AppData\\Roaming\\ElektroCAD\\kj-db-user.json");
char* r = kj_cmd(h, "project_new", "{\"settings\":{\"name\":\"RD\",\"earth\":\"TN-C-S\",\"supply\":\"3f400NPE\"}}");
char* prj = kj_json_get(r, "result");            /* projekt jako text JSON */
kj_free(r);
/* … item_new, item_set, evaluate, schematic – viz examples/c/example.c … */
kj_free(prj);
kj_close(h);
```

Úplná ukázka s ošetřením chyb je v `examples/c/example.c` (nový projekt → spotřebič → změna vlastnosti → vyhodnocení s výpisem kontrol → výkres → vyhledání a přiřazení artiklu → kusovník CSV → uložení `.kjp`). Ověřený výstup ukázky (Linux, gcc):

```
kjcore 2.2.0, ABI 1
spotřebič přidán, id …
jištění: B13 1P, kabel: CYKY-J 3x2,5, vyhovuje: true, hlášení: 10, řádků kusovníku: 8
  - 10,53 A ≤ 13 A
  - 13 A ≤ 27,0 A (kθ 1,00, kS 1,00); I2 ≤ 1,45·Iz splněno pro MCB
  - 3,13 % ≤ 5,0 % (ρ = 0,0225 Ω·mm²/m)
  …
výkres AC: 1680 x 1200, primitiv: 223, aktivních oblastí: 1
portál: OEZ.LTE-16B-1  Jistič B16 1P, 6 kA
přiřazen artikl mcb|LTE-16B-1
kusovník uložen do kusovnik.csv (1368 B)
ukázka chyby: neznámý příkaz neexistuje
hotovo
```

### 5.3 Doporučené rozdělení práce

| ElektroCAD (C) | kjcore |
|---|---|
| dokument, ukládání (projekt jako JSON v dokumentu nebo soubor `.kjp`), undo/redo (uchovávat předchozí text projektu) | výpočty, kontroly a texty hlášení podle norem |
| uživatelské rozhraní: dialog vlastností z `properties`, seznam výsledků z `evaluate`, okno portálu z `portal_search` | návrh přístrojů a kabelů, přiřazení artiklů, kusovník |
| vykreslení scény `schematic` vlastním grafickým jádrem, výběr přes `hits` | rozmístění a kreslení schématu, značky ČSN |

## 6. Ověření

| Test | Co ověřuje | Kde |
|---|---|---|
| `tests/c/smoke.c` | okrajové vstupy (`NULL`, neplatný JSON, neplatný handle, volání po zavření), pomocné funkce JSON včetně UTF-8, 200 opakovaných volání, 4 vlákna × 20 volání nad jednou instancí, druhá instance | Linux gcc i Windows MSVC – prošlo |
| `tests/c/replay.c` + `tests/Kj.Replay` + `tests/c/make_requests.py` | **shodu nativní knihovny s řízenou implementací** na 1 009 požadavcích: 200 referenčních projektů verze 1.6.0 × (vyhodnocení, výkres AC, výkres DC, kusovník, vlastnosti) + portál a číselníky; výstupy musí být bajtově shodné | Linux i Windows – bajtová shoda, 0 chybových odpovědí |
| `tests/Kj.Tests/ApiTests.cs` | rozhraní JSON v řízeném kódu (stejný kód volá knihovna) | `dotnet test` |
| `examples/c/example.c` | typický průběh | Linux gcc i Windows MSVC – prošlo |

Sestavení ručně:

```powershell
# Windows (PowerShell, nainstalované .NET SDK 10 a Visual Studio s C++):
dotnet publish src\Kj.Native -c Release -r win-x64 -o dist\kjcore\bin
# nebo vše včetně testů v C a balíku ZIP:
.\ci\native.ps1
```

```bash
# Linux (potřebuje clang a zlib1g-dev):
dotnet publish src/Kj.Native -c Release -r linux-x64 -o dist/kjcore
```

## 7. Omezení a rizika

- **Architektura:** sestavuje se pro **x64**. Pro ARM64 (Windows on ARM) lze použít `-r win-arm64` – NativeAOT tuto platformu podporuje, sestavení ale nebylo ověřeno (předpoklad). 32bitová verze se nesestavuje.
- **Velikost:** DLL má 16,7 MB (runtime + vestavěná databáze přístrojů a značek); ladicí symboly `.pdb` se k uživatelům distribuovat nemusí.
- **Jeden výrobce dat:** databáze přístrojů je vestavěná v DLL – aktualizace dat = nová verze DLL. Ceny a artikly uživatele jsou v úložišti mimo DLL.
- **Online funkce** konfigurátoru (aktualizace katalogu OEZ z PDF, ceny z e-shopu) rozhraní C zatím nezpřístupňuje; data z nich, uložená v úložišti, ale knihovna používá.
- **Kompatibilita ABI:** při změně funkcí v `kjcore.h` se zvýší `KJ_ABI`; nové příkazy JSON ABI nemění. ElektroCAD by měl při startu ověřit `kj_abi() == KJ_ABI`.
- **Výsledky** jsou orientační návrh, který musí projektant ověřit podle platných norem a katalogů výrobců (stejně jako v konfigurátoru).
