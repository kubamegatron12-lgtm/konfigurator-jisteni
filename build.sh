#!/usr/bin/env bash
# Sestavení nativní aplikace pro Windows x64 (lze spustit na Linuxu i ve Windows s Git Bash):
#   dist/Konfigurator-jisteni-<verze>-setup.exe     instalátor (NSIS)
#   dist/Konfigurator-jisteni-<verze>-portable.exe  přenosná verze v jednom souboru
# Potřebuje .NET SDK 10 s podporou Windows Desktop (EnableWindowsTargeting) a NSIS 3 (makensis).
set -euo pipefail
cd "$(dirname "$0")"
VERSION=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' src/Kj.App/Kj.App.csproj | head -1)
V4="$VERSION.0"
DOTNET=${DOTNET:-dotnet}
MAKENSIS=${MAKENSIS:-makensis}
rm -rf dist && mkdir -p dist
echo "• testy"
"$DOTNET" test tests/Kj.Tests -c Release --nologo -v q
echo "• aplikace pro instalátor (složka dist/app)"
"$DOTNET" publish src/Kj.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o dist/app --nologo -v q
echo "• přenosná verze (jeden soubor)"
"$DOTNET" publish src/Kj.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o dist/portable --nologo -v q
cp dist/portable/Konfigurator.exe "dist/Konfigurator-jisteni-$VERSION-portable.exe"
echo "• instalátor"
LC_ALL=C.UTF-8 "$MAKENSIS" -V2 -INPUTCHARSET UTF8 -DVERSION="$VERSION" -DVERSION4="$V4" -DSRC="$(pwd)/dist/app" \
  -DOUT="$(pwd)/dist/Konfigurator-jisteni-$VERSION-setup.exe" -DICON="$(pwd)/assets/icon.ico" installer/installer.nsi
( cd dist && sha256sum Konfigurator-jisteni-*.exe | tee SHA256SUMS.txt )
ls -la dist/*.exe
