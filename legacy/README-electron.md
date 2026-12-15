# Konfigurátor jištění a kabeláže

Aplikace pro návrh jištění, proudových chráničů a kabelů koncových obvodů nízkého napětí podle ČSN / IEC.
Pro Windows je to aplikace v Electronu, pro Android tablet aplikace v Capacitoru. Obě verze sdílejí stejný kód ve složce `src/`.

Verze **1.6.0**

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
| `src/` | aplikace (HTML, CSS, JS) sdílená Windows i Android verzí |
| `src/engine.js` | výpočetní jádro (čisté funkce, testovatelné v Node.js) |
| `src/csn.js` | značky převedené z DWG výkresů (generovaný soubor) |
| `src/data.js` | databáze přístrojů a kabelů |
| `main.js`, `preload.js`, `oez-parse.js` | hlavní proces Electronu (soubory, tisk do PDF, aktualizace katalogu OEZ) |
| `test/` | jednotkové testy jádra, maticový test a test rozhraní |
| `build/` | ikona, úprava exe po sestavení a instalátor NSIS |
| `android/` | projekt Capacitor pro Android |

## Windows (Electron)

```bash
npm install
npm start          # spuštění
npm run dist       # portable .exe, .zip a instalátor do dist/
npm run dist:setup # jen instalátor (…-setup.exe)
```

Instalátor (`build/installer.nsi`) se překládá programem makensis, který si stáhne electron-builder do své cache; skript `build/make-setup.js` ho najde sám, případně lze cestu zadat v proměnné `MAKENSIS`. Instaluje se jen pro aktuálního uživatele (bez práv správce) do `%LOCALAPPDATA%\Programs\Konfigurator jisteni`, se zástupcem v nabídce Start, volitelně na ploše, a s odinstalátorem v Nastavení → Aplikace. Uživatelská data v `%APPDATA%` odinstalace ponechá. Instalátor není digitálně podepsaný, takže Windows SmartScreen při prvním spuštění zobrazí varování.

## Testy

Testy rozhraní potřebují Playwright s prohlížečem Chromium:

```bash
npm install --no-save playwright && npx playwright install chromium
npm test
```

- `test/engine.test.js` ověřuje výpočty proti hodnotám tabulek norem:
  - Iz a korekce;
  - úbytek napětí;
  - Zs·Ia v TN, IT a TT;
  - pojistky gG;
  - FV string.
- `test/selftest.js` je maticový test: 5 soustav × 4 napájení × 2 kategorie × 3 druhy jištění se všemi spotřebiči. Kontroluje pravidla soustav a že ve výkresu nejsou neplatné hodnoty.
- `test/ui.test.js` ovládá aplikaci jako uživatel: lišta, menu, dialogy, klávesnice, tabletové rozlišení.

## Android (tablet)

Potřebujete Node.js 20 nebo novější, JDK 21 a Android SDK (proměnná `ANDROID_HOME`).

```bash
cd android
npm install
npm run apk        # zkopíruje ../src do www/, provede cap sync a sestaví debug APK
```

Hotové APK najdete v `android/android/app/build/outputs/apk/debug/app-debug.apk`.

## Licence a zdroje

- Ikony Lucide, licence ISC – viz `src/LICENSE-lucide.txt`.
- Katalogové údaje a ceny pocházejí z veřejných katalogů a e-shopů výrobců. Kódy sestavené z objednacího klíče je nutné před objednáním ověřit.
