# Konfigurátor jištění a kabeláže

Aplikace pro návrh jištění, proudových chráničů a kabelů koncových obvodů nízkého napětí podle ČSN / IEC.
Od verze 2.0 je celá napsaná v Rustu: výpočetní jádro (`kj-core`) i rozhraní (`kj-app`, framework Dioxus, zobrazení přes Microsoft Edge WebView2).
Původní verze 1.6 (Electron + Capacitor) je zachována ve složce `legacy/`.

Verze **2.0.0** – Windows 10/11 x64

## Funkce

- **Soustavy uzemnění** TN-C-S, TN-S, TN-C, TT a IT (ČSN 33 2000-4-41):
  - TN: Zs·Ia ≤ U0;
  - TN-C: proudový chránič nelze použít (411.4.5), vodič PEN nejméně 10 mm² Cu (ČSN 33 2000-5-54, 543.4);
  - TT: chránič je povinný a platí RA·IΔn ≤ 50 V (411.5.3);
  - IT: hlídač izolace je povinný (411.6.3); při 2. poruše Zs·Ia ≤ U/2, s vyvedeným N ≤ U0/2 (411.6.4).
- **Dimenzování vodičů** podle ČSN 33 2000-5-52 ed. 2:
  - dovolené proudy Iz z tab. B.52 s korekcemi na teplotu a seskupení (kθ, kS);
  - úbytek napětí;
  - minimální průřez;
  - volitelné předimenzování o jeden stupeň.
- **Jištění:** jističe B/C/D (ČSN EN 60898-1), pojistky gG (ČSN EN 60269-1), proudové chrániče a RCBO.
  - Typ chrániče (AC/A/F/B) se volí podle očekávané DC složky reziduálního proudu.
- **Spotřebiče AC:**
  - osvětlení, zásuvky (i 400 V CEE), sporák, ohřívač vody, elektrokotel;
  - tepelné čerpadlo, nabíjecí stanice EV;
  - motory 1f a 3f, motor s měničem, čerpadlo, ventilátor;
  - podružný rozvaděč, řídicí transformátor, zdroj 24 V DC.
- **Spotřebiče DC:** obecná zátěž, LED osvětlení, PLC, DC motor, ventilátor, cívka relé nebo ventilu.
- **FV elektrárna:**
  - string a stringové pojistky gPV;
  - kabel H1Z2Z2-K (ČSN EN 50618);
  - střídačový vývod AC.
- **Vícepólové schéma** se značkami ČSN EN 60617 v rastru 5 mm a barvami vodičů podle ČSN EN 60445.
- **Kusovník** projektu i celé zakázky s veřejnými maloobchodními cenami. Tisk, PDF a CSV.
- **Více projektů v jedné zakázce** (soubory `.kjz`) a export a import jednotlivých projektů (`.kjp`).

Výsledky jsou orientační návrh. Projektant je musí ověřit podle platných norem a katalogů výrobců.

## Struktura

| Cesta | Obsah |
|---|---|
| `crates/kj-core/` | výpočetní jádro bez závislosti na rozhraní: normy a tabulky, databáze přístrojů (`data/`), vyhodnocení spotřebičů, výběr přístrojů, kusovník, vícepólové schéma (SVG), soubory `.kjz`/`.kjp`, import ceníku CSV, zpracování katalogů OEZ a cen Schrack |
| `crates/kj-core/tests/` | test shody s verzí 1.6 (`golden.rs`) proti výstupům původního JS jádra (`fixtures/`) |
| `crates/kj-app/` | desktopová aplikace (Dioxus 0.7): stav a akce (`app.rs`), vykreslení oblastí okna (`view.rs`), formuláře dialogů (`forms.rs`), most událostí stránka → Rust (`bridge.rs`), soubory, síť a tisk do PDF (`platform.rs`) |
| `crates/kj-app/assets/` | styly (shodné s 1.6), ikona, licence ikon Lucide |
| `packaging/windows/` | instalátor NSIS a skript sestavení pro Windows |
| `tools/golden/` | generátor referenčních dat z verze 1.6 |
| `legacy/` | verze 1.6 (Electron, Capacitor) beze změn |

## Sestavení

Potřebujete aktuální stabilní Rust (`rustup`; ověřeno s verzí 1.97).

**Windows (nativně, MSVC):**

```powershell
cargo run -p kj-app                      # vývojové spuštění
cargo build --release -p kj-app          # target\release\konfigurator-jisteni.exe
```

**Linux → Windows (křížový překlad, MinGW-w64) včetně instalátoru:**

```bash
rustup target add x86_64-pc-windows-gnu
sudo apt install mingw-w64 nsis zip      # makensis lze zadat i proměnnou MAKENSIS
packaging/windows/build.sh
```

Výstupem jsou `dist/Konfigurator-jisteni-<verze>-setup.exe` (instalátor) a `dist/Konfigurator-jisteni-<verze>-win-x64.zip` (přenosná verze). Při překladu MinGW potřebuje aplikace vedle exe knihovnu `WebView2Loader.dll`; skript ji přibalí z crate `webview2-com-sys`.

Instalátor (NSIS, čeština) instaluje jen pro aktuálního uživatele (bez práv správce) do `%LOCALAPPDATA%\Programs\Konfigurator jisteni`, se zástupcem v nabídce Start, volitelně na ploše, a s odinstalátorem v Nastavení → Aplikace. Při instalaci přes verzi 1.x odstraní soubory Electronu; spustitelný soubor má stejný název, takže zástupci zůstanou platní. Kontroluje přítomnost Microsoft Edge WebView2 Runtime postupem z dokumentace Microsoftu (hodnota `pv` klíče `EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}`); ve Windows 11 je runtime součástí systému. Instalátor ani exe nejsou digitálně podepsané, Windows SmartScreen proto při prvním spuštění zobrazí varování.

**Linux (jen pro vývoj a testy):** potřebuje `libwebkit2gtk-4.1-dev`, `libgtk-3-dev` a `libxdo-dev`; `cargo run -p kj-app`.

## Data

- Nastavení, vlastní a aktualizované ceny, stažený katalog OEZ a rozpracovaná zakázka: `%APPDATA%\Konfigurátor jištění a kabeláže\db-user.json` – stejný soubor a formát jako ve verzi 1.6, data se převezmou automaticky. Proměnnou `KJ_STORE` lze použít jiný soubor.
- Mezipaměť WebView2: `%LOCALAPPDATA%\KonfiguratorJisteni\WebView2` (odinstalace ji smaže, uživatelská data ponechá).
- Soubory zakázek `.kjz` a projektů `.kjp` jsou zaměnitelné s verzí 1.6.
- Síťové požadavky (katalog OEZ, ceny a datasheety Schrack) jdou jen na weby výrobců ze seznamu povolených serverů (`kj_core::oez::ALLOWED`), se systémovým úložištěm certifikátů a s proxy z proměnných prostředí.

## Testy

```bash
cargo test -p kj-core          # jednotkové testy + shoda s verzí 1.6 (golden)
cargo test -p kj-app           # stav aplikace: vkládání, dialog, mazání/zpět, uložení a otevření, CSV, vykreslení všech pohledů
cargo test -p kj-app -- --ignored   # síťový test cen Schrack (vyžaduje internet)
```

- `crates/kj-core/tests/golden.rs` porovnává vyhodnocení, výběr přístrojů, kusovník a SVG schéma s výstupy původního JS jádra pro všechny kombinace soustavy, napájení, kategorie a druhu jištění se všemi spotřebiči a pro 160 náhodně sestavených projektů.
- Zpracování katalogových PDF OEZ dává stejný výsledek jako pdf.js ve verzi 1.6 (303 jističů a 50 chráničů/RCBO z 6 katalogů).
- Pro test v reálném okně lze proměnnou `KJ_SELFTEST=<soubor.js>` spustit skript ve stránce aplikace; výsledek se zapíše do `KJ_SELFTEST_OUT` a aplikace se ukončí. `KJ_DEBUG=1` vypisuje zprávy mostu událostí.

## Licence a zdroje

- Ikony Lucide, licence ISC – viz `crates/kj-app/assets/LICENSE-lucide.txt`; seznam knihoven třetích stran je v distribuci v souboru `THIRD-PARTY.txt`.
- Katalogové údaje a ceny pocházejí z veřejných katalogů a e-shopů výrobců. Kódy sestavené z objednacího klíče je nutné před objednáním ověřit.
