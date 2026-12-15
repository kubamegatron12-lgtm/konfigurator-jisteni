#!/usr/bin/env bash
# Sestaví Windows verzi (x86_64) z Linuxu: křížový překlad (MinGW-w64), složka aplikace, ZIP a instalátor NSIS.
# Požadavky: rustup target add x86_64-pc-windows-gnu; balík mingw-w64; makensis (NSIS 3) v PATH nebo v proměnné MAKENSIS;
# python3 a zip. Výstup: dist/Konfigurator-jisteni-<verze>-setup.exe a dist/Konfigurator-jisteni-<verze>-win-x64.zip
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
cd "$ROOT"
TARGET=x86_64-pc-windows-gnu
VERSION="$(grep -m1 '^version' Cargo.toml | sed -E 's/.*"(.*)".*/\1/')"
VERSION4="$(echo "$VERSION.0.0.0" | cut -d. -f1-4)"
APPEXE="Konfigurátor jištění a kabeláže.exe"

cargo build --release --locked --target "$TARGET" -p kj-app

WV2DIR="$(cargo metadata --format-version 1 --locked | python3 -c 'import json,sys,os; m=json.load(sys.stdin); p=[x for x in m["packages"] if x["name"]=="webview2-com-sys"][0]; print(os.path.dirname(p["manifest_path"]))')"
STAGE="$ROOT/dist/win-x64"
rm -rf "$STAGE" && mkdir -p "$STAGE"
cp "target/$TARGET/release/konfigurator-jisteni.exe" "$STAGE/$APPEXE"
cp "$WV2DIR/x64/WebView2Loader.dll" "$STAGE/"
cp crates/kj-app/assets/LICENSE-lucide.txt "$STAGE/"
python3 packaging/third_party.py "$TARGET" > "$STAGE/THIRD-PARTY.txt"

ZIP="$ROOT/dist/Konfigurator-jisteni-$VERSION-win-x64.zip"
rm -f "$ZIP" && (cd "$STAGE" && zip -q -9 -r "$ZIP" .)

MAKENSIS="${MAKENSIS:-makensis}"
OUT="$ROOT/dist/Konfigurator-jisteni-$VERSION-setup.exe"
LC_ALL=C.UTF-8 "$MAKENSIS" -V2 -INPUTCHARSET UTF8 "-DVERSION=$VERSION" "-DVERSION4=$VERSION4" "-DSRC=$STAGE" "-DOUT=$OUT" \
  "-DICON=$ROOT/crates/kj-app/assets/icon.ico" packaging/windows/installer.nsi
ls -la "$OUT" "$ZIP"
